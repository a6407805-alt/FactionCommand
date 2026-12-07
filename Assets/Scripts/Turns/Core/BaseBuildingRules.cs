using System;
using System.Collections.Generic;

namespace FactionCommand.Turns
{
    /// <summary>What a tile yields when worked by a matching building.</summary>
    public enum ResourceKind
    {
        None = 0,
        Production = 1, // plains / grass / sand / swamp: feeds the existing RP pool (unit production)
        Wood = 2,       // forests
        Stone = 3,      // highlands, badlands, ravines, snow peaks
        Gold = 4        // rare veins in rocky ground
    }

    /// <summary>Buildings a Builder unit can place on a hex. Values are sent over the network: append only.</summary>
    public enum BaseBuildingType
    {
        None = 0,
        LumberCamp = 1, // works Wood tiles
        Quarry = 2,     // works Stone tiles
        GoldMine = 3,   // must sit on a Gold vein; works Gold tiles
        Workshop = 4,   // works Production tiles (adds RP)
        Outpost = 5,    // no yield; pushes your territory out
        Barracks = 6    // no yield; reinforcements deploy here
    }

    /// <summary>Cost, build time, territory and yield for one building type.</summary>
    public sealed class BaseBuildingSpec
    {
        public BaseBuildingType type;
        public string label;
        public int woodCost;
        public int stoneCost;
        public int goldCost;
        public int buildTurns;
        public int territoryRadius;
        public int workRadius;          // tiles this close (and inside your territory) are worked
        public ResourceKind works;      // ResourceKind.None = no tile yield
        public int flatYield;           // added on top of worked tiles
        public bool needsGoldVein;
        public string blurb;
    }

    /// <summary>A team's stockpile. Production is tracked by the existing RP economy, not here.</summary>
    [Serializable]
    public struct ResourceStock
    {
        public int wood;
        public int stone;
        public int gold;

        public ResourceStock(int wood, int stone, int gold) { this.wood = wood; this.stone = stone; this.gold = gold; }

        public bool CanAfford(BaseBuildingSpec s) => s != null && wood >= s.woodCost && stone >= s.stoneCost && gold >= s.goldCost;

        public ResourceStock Minus(BaseBuildingSpec s) => new ResourceStock(wood - s.woodCost, stone - s.stoneCost, gold - s.goldCost);

        public override string ToString() => $"WOOD {wood} · STONE {stone} · GOLD {gold}";
    }

    /// <summary>One placed building, under construction or finished.</summary>
    [Serializable]
    public sealed class PlacedBuilding
    {
        public int teamId;
        public BaseBuildingType type;
        public HexKey hex;
        public int turnsLeft; // 0 = finished
        public bool Complete => turnsLeft <= 0;
    }

    /// <summary>One turn's income for a team.</summary>
    public struct ResourceIncome
    {
        public int wood;
        public int stone;
        public int gold;
        public int production;
        public override string ToString() => $"+{wood} WOOD · +{stone} STONE · +{gold} GOLD · +{production} PROD";
    }

    /// <summary>
    /// Pure base-building rules (no UnityEngine), unit tested by Tools/TurnSimTests.
    ///  - Every tile has a resource decided by its terrain.
    ///  - Your Command HQ and finished buildings claim territory around them. A tile claimed by two teams belongs to nobody.
    ///  - A finished resource building works every tile of its resource inside its work radius AND your territory:
    ///    +1 per worked tile, plus a flat bonus. More territory and more buildings = more income.
    ///  - Builders place buildings; a building costs wood/stone/gold up front and finishes after a few turns.
    /// All numbers are GUESS v1 values for the owner to tune.
    /// </summary>
    public static class BaseBuildingRules
    {
        /// <summary>GUESS: stockpile each team starts the match with.</summary>
        public static readonly ResourceStock StartingStock = new ResourceStock(120, 60, 20);

        /// <summary>GUESS: territory radius around a Command HQ.</summary>
        public const int HqTerritoryRadius = 3;

        /// <summary>GUESS: share of rocky tiles that hold a gold vein.</summary>
        public const float GoldVeinChance = 0.07f;

        /// <summary>GUESS: how far (hexes) a Builder can reach to place a building — its own hex or a neighbour.</summary>
        public const int BuilderReach = 1;

        // HexBiome values (mirrors FactionCommand.World.HexBiome).
        private const int Water = 0, Sand = 1, Grass = 2, Forest = 3, Highland = 4, SnowPeak = 5, Ravine = 6, SandDune = 7,
                          DeepOcean = 8, Swamp = 9, Badlands = 10, Volcano = 11, LavaFlow = 12, FrozenIce = 13;

        private static readonly BaseBuildingSpec[] Specs =
        {
            new BaseBuildingSpec { type = BaseBuildingType.LumberCamp, label = "LUMBER CAMP", woodCost = 20, stoneCost = 0,  goldCost = 0,  buildTurns = 2, territoryRadius = 2, workRadius = 2, works = ResourceKind.Wood,       flatYield = 2, blurb = "Works nearby forest tiles for wood." },
            new BaseBuildingSpec { type = BaseBuildingType.Quarry,     label = "QUARRY",      woodCost = 30, stoneCost = 0,  goldCost = 0,  buildTurns = 2, territoryRadius = 2, workRadius = 2, works = ResourceKind.Stone,      flatYield = 2, blurb = "Works nearby rocky tiles for stone." },
            new BaseBuildingSpec { type = BaseBuildingType.GoldMine,   label = "GOLD MINE",   woodCost = 20, stoneCost = 30, goldCost = 0,  buildTurns = 3, territoryRadius = 1, workRadius = 1, works = ResourceKind.Gold,       flatYield = 3, needsGoldVein = true, blurb = "Must be built on a gold vein." },
            new BaseBuildingSpec { type = BaseBuildingType.Workshop,   label = "WORKSHOP",    woodCost = 30, stoneCost = 20, goldCost = 0,  buildTurns = 3, territoryRadius = 2, workRadius = 2, works = ResourceKind.Production, flatYield = 10, blurb = "Works nearby plains for production (RP)." },
            new BaseBuildingSpec { type = BaseBuildingType.Outpost,    label = "OUTPOST",     woodCost = 40, stoneCost = 40, goldCost = 10, buildTurns = 3, territoryRadius = 4, workRadius = 0, works = ResourceKind.None,       flatYield = 0, blurb = "Claims a wide ring of territory." },
            new BaseBuildingSpec { type = BaseBuildingType.Barracks,   label = "BARRACKS",    woodCost = 60, stoneCost = 40, goldCost = 20, buildTurns = 4, territoryRadius = 2, workRadius = 0, works = ResourceKind.None,       flatYield = 0, blurb = "Reinforcements deploy here." },
        };

        public static IReadOnlyList<BaseBuildingSpec> AllSpecs => Specs;

        public static BaseBuildingSpec Spec(BaseBuildingType type)
        {
            foreach (BaseBuildingSpec s in Specs) if (s.type == type) return s;
            return null;
        }

        /// <summary>GUESS: production tiles yield this many RP each when worked (RP is on a bigger scale than wood/stone/gold).</summary>
        public const int ProductionPerTile = 5;

        /// <summary>
        /// Resource of a tile from its terrain. goldRoll is a seeded 0..1 roll for the hex (same on every machine).
        /// Water, lava, volcanoes and ice yield nothing.
        /// </summary>
        public static ResourceKind ResourceForTerrain(int biome, bool hasForest, float goldRoll)
        {
            if (hasForest || biome == Forest) return ResourceKind.Wood;
            switch (biome)
            {
                case Highland:
                case Badlands:
                case Ravine:
                case SnowPeak:
                    return goldRoll < GoldVeinChance ? ResourceKind.Gold : ResourceKind.Stone;
                case Grass:
                case Sand:
                case SandDune:
                case Swamp:
                    return ResourceKind.Production;
                default:
                    return ResourceKind.None;
            }
        }

        /// <summary>Hexes within radius of a centre (including the centre).</summary>
        public static IEnumerable<HexKey> HexesInRange(HexKey c, int radius)
        {
            for (int dq = -radius; dq <= radius; dq++)
            {
                int rMin = Math.Max(-radius, -dq - radius);
                int rMax = Math.Min(radius, -dq + radius);
                for (int dr = rMin; dr <= rMax; dr++)
                    yield return new HexKey(c.q + dq, c.r + dr);
            }
        }

        /// <summary>
        /// Who owns each claimed tile. Sources are HQs (HqTerritoryRadius) and finished buildings (their spec radius).
        /// A tile claimed by more than one team belongs to nobody (contested) and is left out of the result.
        /// </summary>
        public static Dictionary<HexKey, int> ComputeTerritory(IEnumerable<(int teamId, HexKey hex)> hqs, IEnumerable<PlacedBuilding> buildings)
        {
            var claims = new Dictionary<HexKey, int>();
            var contested = new HashSet<HexKey>();

            void Claim(int team, HexKey centre, int radius)
            {
                foreach (HexKey h in HexesInRange(centre, radius))
                {
                    if (contested.Contains(h)) continue;
                    if (claims.TryGetValue(h, out int owner))
                    {
                        if (owner != team) { claims.Remove(h); contested.Add(h); }
                    }
                    else claims[h] = team;
                }
            }

            if (hqs != null) foreach (var (team, hex) in hqs) Claim(team, hex, HqTerritoryRadius);
            if (buildings != null)
                foreach (PlacedBuilding b in buildings)
                {
                    if (b == null || !b.Complete) continue;
                    BaseBuildingSpec s = Spec(b.type);
                    if (s != null) Claim(b.teamId, b.hex, s.territoryRadius);
                }
            return claims;
        }

        /// <summary>
        /// Income for one team this turn: each finished resource building works matching tiles inside its work radius that
        /// the team owns (+1 each, production tiles give ProductionPerTile RP), plus its flat yield. A tile is only worked
        /// once per team even if two buildings reach it.
        /// </summary>
        public static ResourceIncome ComputeIncome(int teamId, IEnumerable<PlacedBuilding> buildings, Dictionary<HexKey, int> territory, Func<HexKey, ResourceKind> resourceAt)
        {
            var income = new ResourceIncome();
            if (buildings == null || resourceAt == null) return income;
            var worked = new HashSet<(HexKey, ResourceKind)>();
            foreach (PlacedBuilding b in buildings)
            {
                if (b == null || b.teamId != teamId || !b.Complete) continue;
                BaseBuildingSpec s = Spec(b.type);
                if (s == null || s.works == ResourceKind.None) continue;
                Add(ref income, s.works, s.flatYield);
                foreach (HexKey h in HexesInRange(b.hex, s.workRadius))
                {
                    if (territory == null || !territory.TryGetValue(h, out int owner) || owner != teamId) continue;
                    if (resourceAt(h) != s.works) continue;
                    if (!worked.Add((h, s.works))) continue;
                    Add(ref income, s.works, s.works == ResourceKind.Production ? ProductionPerTile : 1);
                }
            }
            return income;
        }

        private static void Add(ref ResourceIncome inc, ResourceKind kind, int amount)
        {
            switch (kind)
            {
                case ResourceKind.Wood: inc.wood += amount; break;
                case ResourceKind.Stone: inc.stone += amount; break;
                case ResourceKind.Gold: inc.gold += amount; break;
                case ResourceKind.Production: inc.production += amount; break;
            }
        }

        /// <summary>
        /// Can this team start this building here? Terrain checks (water, lava, existing props) are done by the caller and
        /// passed in as siteResource / siteBuildable. Rules: in reach of the builder, inside own territory or next to it,
        /// not on another building, gold mines on gold veins, and affordable.
        /// </summary>
        public static bool CanPlace(int teamId, BaseBuildingType type, HexKey site, HexKey builderHex, ResourceStock stock,
            bool siteBuildable, ResourceKind siteResource, IEnumerable<PlacedBuilding> buildings, Dictionary<HexKey, int> territory, out string why)
        {
            why = "";
            BaseBuildingSpec s = Spec(type);
            if (s == null) { why = "unknown building"; return false; }
            if (HexKey.Distance(site, builderHex) > BuilderReach) { why = "too far: the builder must stand on or next to the site"; return false; }
            if (!siteBuildable) { why = "can't build on that terrain"; return false; }
            if (buildings != null)
                foreach (PlacedBuilding b in buildings)
                    if (b != null && b.hex == site) { why = "there's already a building there"; return false; }
            if (territory != null && territory.TryGetValue(site, out int owner) && owner != teamId) { why = "that hex is enemy territory"; return false; }
            if (s.needsGoldVein && siteResource != ResourceKind.Gold) { why = "a gold mine needs a gold vein"; return false; }
            if (!stock.CanAfford(s)) { why = $"need {s.woodCost} wood, {s.stoneCost} stone, {s.goldCost} gold"; return false; }
            return true;
        }

        /// <summary>Counts every unfinished building down by one turn. Returns the ones that finished this turn.</summary>
        public static List<PlacedBuilding> AdvanceConstruction(IEnumerable<PlacedBuilding> buildings)
        {
            var finished = new List<PlacedBuilding>();
            if (buildings == null) return finished;
            foreach (PlacedBuilding b in buildings)
            {
                if (b == null || b.Complete) continue;
                b.turnsLeft--;
                if (b.Complete) finished.Add(b);
            }
            return finished;
        }
    }
}
