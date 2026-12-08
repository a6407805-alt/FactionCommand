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

    /// <summary>Buildings placed on a hex by a Builder or Combat Engineer. Values are sent over the network: append only.</summary>
    public enum BaseBuildingType
    {
        None = 0,
        LumberCamp = 1, // Lumber Mill: works Wood (Forest) tiles
        Quarry = 2,     // works Stone tiles
        GoldMine = 3,   // must sit on a Gold vein; works Gold tiles
        Workshop = 4,   // works Production tiles (adds RP)
        Outpost = 5,    // no yield; pushes your territory out
        Barracks = 6,   // trains Infantry (6 types)

        // Production facilities (one per branch)
        VehicleFactory = 7,
        Airfield = 8,
        Shipyard = 9,
        OrbitalBay = 10,
        LogisticsBay = 11,
        SupportBay = 12,

        // Builder-placed upgradable 4-tier Houses (pop cap)
        HouseTent = 13,
        HouseBasic = 14,
        HouseNicer = 15,
        HouseSkyscraper = 16,

        // Combat Engineer field constructions (1 tile each)
        FieldWall = 17,
        Watchtower = 18,
        RadarStation = 19,
        ArtilleryBattery = 20,
        MissileBattery = 21,

        // 15 Standard Turrets: 3 classes (Light/Med/Heavy) x 5 target types (Infantry/Armor/Air/Naval/Orbital)
        TurretLightInfantry = 22,
        TurretLightArmor = 23,
        TurretLightAir = 24,
        TurretLightNaval = 25,
        TurretLightOrbital = 26,
        TurretMedInfantry = 27,
        TurretMedArmor = 28,
        TurretMedAir = 29,
        TurretMedNaval = 30,
        TurretMedOrbital = 31,
        TurretHeavyInfantry = 32,
        TurretHeavyArmor = 33,
        TurretHeavyAir = 34,
        TurretHeavyNaval = 35,
        TurretHeavyOrbital = 36,

        // Spanning structures (Part A2 — Builder or Combat Engineer)
        Bridge = 37
    }

    public enum BuildingCategory
    {
        Extractor = 0,
        House = 1,
        Production = 2,
        FieldDefense = 3,
        Turret = 4
    }

    /// <summary>Cost, build time, territory, pop cap, role gating, and yield for one building type.</summary>
    public sealed class BaseBuildingSpec
    {
        public BaseBuildingType type;
        public string label;
        public BuildingCategory category;
        public int woodCost;
        public int stoneCost;
        public int goldCost;
        public int buildTurns;
        public int territoryRadius;
        public int workRadius;          // tiles this close (and inside your territory) are worked
        public ResourceKind works;      // ResourceKind.None = no tile yield
        public int flatYield;           // added on top of worked tiles
        public bool needsGoldVein;
        public bool requiresMatchingTerrain;
        public bool requiresCombatEngineer;
        public int popCapBonus;
        public BaseBuildingType upgradesFrom;
        public int turretTier;          // 0 = not turret, 1..3 = Light/Med/Heavy
        public UnitTargetClass turretSpecialty;
        public string fbxResourcePath;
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
        public bool CanAfford(int w, int st, int g) => wood >= w && stone >= st && gold >= g;

        public ResourceStock Minus(BaseBuildingSpec s) => new ResourceStock(wood - s.woodCost, stone - s.stoneCost, gold - s.goldCost);
        public ResourceStock Minus(int w, int st, int g) => new ResourceStock(wood - w, stone - st, gold - g);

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

    /// <summary>
    /// 5-Tier Command Center HQ (Section 3):
    ///   Tier 1: Bare command center
    ///   Tier 2: Four walls + a watchtower on each corner
    ///   Tier 3: Corner towers become Light turrets
    ///   Tier 4: Medium turrets
    ///   Tier 5: Heavy turrets
    /// Each of the 4 corner slots is player-selectable from the 5 target classes.
    /// </summary>
    [Serializable]
    public sealed class CommandCenterState
    {
        public const int MinTier = 1;
        public const int MaxTier = 5;

        public int teamId;
        public HexKey hex;
        public int tier = 1;
        public UnitTargetClass[] cornerTurrets =
        {
            UnitTargetClass.Infantry,
            UnitTargetClass.Armor,
            UnitTargetClass.Air,
            UnitTargetClass.Orbital
        };

        public int ActiveTurretTier => tier >= 5 ? 3 : (tier == 4 ? 2 : (tier == 3 ? 1 : 0));

        public string TierSummary
        {
            get
            {
                switch (tier)
                {
                    case 1: return "T1: BARE COMMAND CENTER";
                    case 2: return "T2: 4 WALLS + CORNER WATCHTOWERS";
                    case 3: return "T3: LIGHT CORNER TURRETS";
                    case 4: return "T4: MEDIUM CORNER TURRETS";
                    default: return "T5: HEAVY CORNER TURRETS";
                }
            }
        }

        public string FbxResourcePath => $"RosterMeshes/Buildings/Bld_CommandCenter_T{Math.Max(1, Math.Min(5, tier))}";

        public static (int wood, int stone, int gold) UpgradeCostForTier(int nextTier, BalanceTuning tuning = null)
        {
            tuning ??= BalanceTuning.Default;
            switch (nextTier)
            {
                case 2: return (tuning.CcT2WoodCost, tuning.CcT2StoneCost, tuning.CcT2GoldCost);
                case 3: return (tuning.CcT3WoodCost, tuning.CcT3StoneCost, tuning.CcT3GoldCost);
                case 4: return (tuning.CcT4WoodCost, tuning.CcT4StoneCost, tuning.CcT4GoldCost);
                case 5: return (tuning.CcT5WoodCost, tuning.CcT5StoneCost, tuning.CcT5GoldCost);
                default: return (0, 0, 0);
            }
        }

        public bool TryUpgrade(ref ResourceStock stock, BalanceTuning tuning, out string feedback)
        {
            if (tier >= MaxTier) { feedback = "Command Center is already Tier 5 (maximum)."; return false; }
            int next = tier + 1;
            var (w, st, g) = UpgradeCostForTier(next, tuning);
            if (!stock.CanAfford(w, st, g))
            {
                feedback = $"Need {w}W {st}S {g}G to upgrade Command Center to Tier {next}.";
                return false;
            }
            stock = stock.Minus(w, st, g);
            tier = next;
            feedback = $"Command Center upgraded to {TierSummary}!";
            return true;
        }

        public void SetCornerTurret(int cornerIndex, UnitTargetClass targetClass)
        {
            if (cornerTurrets == null || cornerTurrets.Length != 4)
                cornerTurrets = new UnitTargetClass[4];
            int idx = ((cornerIndex % 4) + 4) % 4;
            cornerTurrets[idx] = targetClass;
        }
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
    ///  - Every tile has a resource decided by its terrain (ResourceForTerrain).
    ///  - Lumber Mill / Quarry / Gold Mine must be placed on matching resource tiles.
    ///  - Builders place extractors, 4-tier upgradable Houses (pop cap), and 7 production buildings.
    ///  - Combat Engineers place field defenses and the 15 modular turrets (3 tiers x 5 classes).
    /// </summary>
    public static class BaseBuildingRules
    {
        /// <summary>TUNABLE GUESS: stockpile each team starts the match with.</summary>
        public static ResourceStock StartingStock => new ResourceStock(
            BalanceTuning.Default.StartingWood,
            BalanceTuning.Default.StartingStone,
            BalanceTuning.Default.StartingGold);

        /// <summary>TUNABLE GUESS: territory radius around a Command HQ.</summary>
        public const int HqTerritoryRadius = 3;

        /// <summary>TUNABLE GUESS: share of rocky tiles that hold a gold vein.</summary>
        public const float GoldVeinChance = 0.07f;

        /// <summary>TUNABLE GUESS: how far (hexes) a Builder/Engineer can reach to place a building.</summary>
        public const int BuilderReach = 1;

        // HexBiome values (mirrors FactionCommand.World.HexBiome).
        private const int Water = 0, Sand = 1, Grass = 2, Forest = 3, Highland = 4, SnowPeak = 5, Ravine = 6, SandDune = 7,
                          DeepOcean = 8, Swamp = 9, Badlands = 10, Volcano = 11, LavaFlow = 12, FrozenIce = 13;

        private static BaseBuildingSpec B(
            BaseBuildingType type, string label, BuildingCategory cat,
            int w, int st, int g, int turns, int terrR, int workR,
            ResourceKind works, int flat, bool goldVein, bool matchTerrain, bool engOnly,
            int popBonus, BaseBuildingType upgFrom, int tTier, UnitTargetClass tSpec, string fbx, string blurb) => new BaseBuildingSpec
        {
            type = type, label = label, category = cat,
            woodCost = w, stoneCost = st, goldCost = g, buildTurns = turns,
            territoryRadius = terrR, workRadius = workR, works = works, flatYield = flat,
            needsGoldVein = goldVein, requiresMatchingTerrain = matchTerrain, requiresCombatEngineer = engOnly,
            popCapBonus = popBonus, upgradesFrom = upgFrom, turretTier = tTier, turretSpecialty = tSpec,
            fbxResourcePath = fbx, blurb = blurb
        };

        private static readonly BaseBuildingSpec[] Specs =
        {
            // Resource extractors (terrain-gated per Section 3 & 4)
            B(BaseBuildingType.LumberCamp, "LUMBER MILL", BuildingCategory.Extractor, 20, 0, 0, 2, 2, 2, ResourceKind.Wood, 2, false, true, false, 0, BaseBuildingType.None, 0, UnitTargetClass.Infantry, "RosterMeshes/Buildings/Bld_LumberMill", "Place on Forest tiles -> harvests Wood."),
            B(BaseBuildingType.Quarry, "QUARRY", BuildingCategory.Extractor, 30, 0, 0, 2, 2, 2, ResourceKind.Stone, 2, false, true, false, 0, BaseBuildingType.None, 0, UnitTargetClass.Infantry, "RosterMeshes/Buildings/Bld_Quarry", "Place on Rocky/Mountain tiles -> harvests Stone."),
            B(BaseBuildingType.GoldMine, "GOLD MINE", BuildingCategory.Extractor, 20, 30, 0, 3, 1, 1, ResourceKind.Gold, 3, true, true, false, 0, BaseBuildingType.None, 0, UnitTargetClass.Infantry, "RosterMeshes/Buildings/Bld_GoldMine", "Must be built on a rare Gold Vein."),
            B(BaseBuildingType.Workshop, "WORKSHOP", BuildingCategory.Extractor, 30, 20, 0, 3, 2, 2, ResourceKind.Production, 10, false, false, false, 0, BaseBuildingType.None, 0, UnitTargetClass.Infantry, "RosterMeshes/Buildings/Bld_LumberMill", "Works plains/grass for extra Production (RP)."),
            B(BaseBuildingType.Outpost, "OUTPOST", BuildingCategory.Extractor, 40, 40, 10, 3, 4, 0, ResourceKind.None, 0, false, false, false, 0, BaseBuildingType.None, 0, UnitTargetClass.Infantry, "RosterMeshes/Buildings/Bld_Def_Watchtower", "Claims a wide ring of territory."),

            // 4-Tier Houses (Tent -> Basic -> Nicer -> Skyscraper, pop cap increases faster each tier toward 250 ceiling)
            B(BaseBuildingType.HouseTent, "TENT (HOUSE T1)", BuildingCategory.House, 25, 0, 0, 1, 1, 0, ResourceKind.None, 0, false, false, false, 10, BaseBuildingType.None, 0, UnitTargetClass.Infantry, "RosterMeshes/Buildings/Bld_House_T1_Tent", "+10 Pop Cap (wood)."),
            B(BaseBuildingType.HouseBasic, "BASIC HOUSE (T2)", BuildingCategory.House, 40, 25, 0, 2, 1, 0, ResourceKind.None, 0, false, false, false, 25, BaseBuildingType.HouseTent, 0, UnitTargetClass.Infantry, "RosterMeshes/Buildings/Bld_House_T2_Basic", "Upgrades Tent -> +25 Pop Cap."),
            B(BaseBuildingType.HouseNicer, "NICER HOUSE (T3)", BuildingCategory.House, 35, 70, 10, 2, 1, 0, ResourceKind.None, 0, false, false, false, 45, BaseBuildingType.HouseBasic, 0, UnitTargetClass.Infantry, "RosterMeshes/Buildings/Bld_House_T3_Nicer", "Upgrades Basic -> +45 Pop Cap."),
            B(BaseBuildingType.HouseSkyscraper, "SKYSCRAPER (T4)", BuildingCategory.House, 30, 110, 50, 3, 2, 0, ResourceKind.None, 0, false, false, false, 80, BaseBuildingType.HouseNicer, 0, UnitTargetClass.Infantry, "RosterMeshes/Buildings/Bld_House_T4_Skyscraper", "Upgrades Nicer -> +80 Pop Cap."),

            // 7 Production Facilities (one per branch)
            B(BaseBuildingType.Barracks, "BARRACKS", BuildingCategory.Production, 50, 30, 10, 2, 2, 0, ResourceKind.None, 0, false, false, false, 0, BaseBuildingType.None, 0, UnitTargetClass.Infantry, "RosterMeshes/Buildings/Bld_Barracks", "Trains the 6 armed Infantry types."),
            B(BaseBuildingType.VehicleFactory, "VEHICLE FACTORY", BuildingCategory.Production, 40, 75, 20, 3, 2, 0, ResourceKind.None, 0, false, false, false, 0, BaseBuildingType.None, 0, UnitTargetClass.Armor, "RosterMeshes/Buildings/Bld_VehicleFactory", "Produces Light/Med/Heavy Armor & Artillery."),
            B(BaseBuildingType.Airfield, "AIRFIELD", BuildingCategory.Production, 45, 70, 30, 3, 2, 0, ResourceKind.None, 0, false, false, false, 0, BaseBuildingType.None, 0, UnitTargetClass.Air, "RosterMeshes/Buildings/Bld_Airfield", "Produces Fighters, Attack, Bombers, Helis & Drones."),
            B(BaseBuildingType.Shipyard, "SHIPYARD", BuildingCategory.Production, 60, 80, 30, 3, 2, 0, ResourceKind.None, 0, false, false, false, 0, BaseBuildingType.None, 0, UnitTargetClass.Naval, "RosterMeshes/Buildings/Bld_Shipyard", "Produces Patrol Boats through Carriers & Subs."),
            B(BaseBuildingType.OrbitalBay, "ORBITAL BAY", BuildingCategory.Production, 30, 110, 60, 4, 2, 0, ResourceKind.None, 0, false, false, false, 0, BaseBuildingType.None, 0, UnitTargetClass.Orbital, "RosterMeshes/Buildings/Bld_OrbitalBay", "Launches Orbital Fighters, Strike Platforms, Drop Pods, Sats & Stations."),
            B(BaseBuildingType.LogisticsBay, "LOGISTICS BAY", BuildingCategory.Production, 55, 35, 10, 2, 2, 0, ResourceKind.None, 0, false, false, false, 0, BaseBuildingType.None, 0, UnitTargetClass.Infantry, "RosterMeshes/Buildings/Bld_LogisticsBay", "Produces unarmed Builders, Drillers, Tunnel & Cargo Haulers."),
            B(BaseBuildingType.SupportBay, "SUPPORT BAY", BuildingCategory.Production, 45, 45, 20, 2, 2, 0, ResourceKind.None, 0, false, false, false, 0, BaseBuildingType.None, 0, UnitTargetClass.Infantry, "RosterMeshes/Buildings/Bld_SupportBay", "Trains Medics, Mechanics, Combat Engineers, APC & Support Ships."),

            // Combat Engineer Field Defenses (5)
            B(BaseBuildingType.FieldWall, "FORTIFIED WALL", BuildingCategory.FieldDefense, 10, 25, 0, 1, 0, 0, ResourceKind.None, 0, false, false, true, 0, BaseBuildingType.None, 0, UnitTargetClass.Infantry, "RosterMeshes/Buildings/Bld_Def_Wall", "Blocks ground movement & gives cover."),
            B(BaseBuildingType.Watchtower, "WATCHTOWER", BuildingCategory.FieldDefense, 25, 25, 0, 1, 1, 0, ResourceKind.None, 0, false, false, true, 0, BaseBuildingType.None, 0, UnitTargetClass.Infantry, "RosterMeshes/Buildings/Bld_Def_Watchtower", "Elevated scout post (+vision)."),
            B(BaseBuildingType.RadarStation, "RADAR STATION", BuildingCategory.FieldDefense, 15, 40, 20, 2, 1, 0, ResourceKind.None, 0, false, false, true, 0, BaseBuildingType.None, 0, UnitTargetClass.Air, "RosterMeshes/Buildings/Bld_Def_RadarStation", "Detects stealth, air & orbital threats."),
            B(BaseBuildingType.ArtilleryBattery, "ARTILLERY BATTERY", BuildingCategory.FieldDefense, 15, 65, 25, 3, 1, 0, ResourceKind.None, 0, false, false, true, 0, BaseBuildingType.None, 0, UnitTargetClass.Armor, "RosterMeshes/Buildings/Bld_Def_ArtilleryBattery", "Fixed long-range siege gun emplacement."),
            B(BaseBuildingType.MissileBattery, "MISSILE BATTERY", BuildingCategory.FieldDefense, 10, 70, 35, 3, 1, 0, ResourceKind.None, 0, false, false, true, 0, BaseBuildingType.None, 0, UnitTargetClass.Air, "RosterMeshes/Buildings/Bld_Def_MissileBattery", "Fixed anti-air / cruise missile battery."),

            // 15 Standard Turrets (Light / Med / Heavy x Infantry / Armor / Air / Naval / Orbital)
            B(BaseBuildingType.TurretLightInfantry, "LIGHT ANTI-INFANTRY TURRET", BuildingCategory.Turret, 15, 25, 5, 1, 1, 0, ResourceKind.None, 0, false, false, true, 0, BaseBuildingType.None, 1, UnitTargetClass.Infantry, "RosterMeshes/Buildings/Bld_Turret_Light_Infantry", "Light turret vs Infantry (+50%)."),
            B(BaseBuildingType.TurretLightArmor, "LIGHT ANTI-ARMOR TURRET", BuildingCategory.Turret, 10, 30, 10, 1, 1, 0, ResourceKind.None, 0, false, false, true, 0, BaseBuildingType.None, 1, UnitTargetClass.Armor, "RosterMeshes/Buildings/Bld_Turret_Light_Armor", "Light turret vs Armor (+50%)."),
            B(BaseBuildingType.TurretLightAir, "LIGHT ANTI-AIR TURRET", BuildingCategory.Turret, 10, 30, 10, 1, 1, 0, ResourceKind.None, 0, false, false, true, 0, BaseBuildingType.None, 1, UnitTargetClass.Air, "RosterMeshes/Buildings/Bld_Turret_Light_Air", "Light AA turret vs Aircraft (+50%)."),
            B(BaseBuildingType.TurretLightNaval, "LIGHT ANTI-NAVAL TURRET", BuildingCategory.Turret, 10, 30, 10, 1, 1, 0, ResourceKind.None, 0, false, false, true, 0, BaseBuildingType.None, 1, UnitTargetClass.Naval, "RosterMeshes/Buildings/Bld_Turret_Light_Naval", "Light coastal gun vs Ships (+50%)."),
            B(BaseBuildingType.TurretLightOrbital, "LIGHT ORBITAL DEFENSE TURRET", BuildingCategory.Turret, 10, 35, 20, 2, 1, 0, ResourceKind.None, 0, false, false, true, 0, BaseBuildingType.None, 1, UnitTargetClass.Orbital, "RosterMeshes/Buildings/Bld_Turret_Light_Orbital", "Light ground-to-orbit defense laser."),

            B(BaseBuildingType.TurretMedInfantry, "MEDIUM ANTI-INFANTRY TURRET", BuildingCategory.Turret, 20, 45, 15, 2, 1, 0, ResourceKind.None, 0, false, false, true, 0, BaseBuildingType.TurretLightInfantry, 2, UnitTargetClass.Infantry, "RosterMeshes/Buildings/Bld_Turret_Med_Infantry", "Medium dual-autocannon vs Infantry."),
            B(BaseBuildingType.TurretMedArmor, "MEDIUM ANTI-ARMOR TURRET", BuildingCategory.Turret, 15, 55, 20, 2, 1, 0, ResourceKind.None, 0, false, false, true, 0, BaseBuildingType.TurretLightArmor, 2, UnitTargetClass.Armor, "RosterMeshes/Buildings/Bld_Turret_Med_Armor", "Medium AT cannon vs Armor."),
            B(BaseBuildingType.TurretMedAir, "MEDIUM ANTI-AIR TURRET", BuildingCategory.Turret, 15, 55, 20, 2, 1, 0, ResourceKind.None, 0, false, false, true, 0, BaseBuildingType.TurretLightAir, 2, UnitTargetClass.Air, "RosterMeshes/Buildings/Bld_Turret_Med_Air", "Medium radar flak vs Aircraft."),
            B(BaseBuildingType.TurretMedNaval, "MEDIUM ANTI-NAVAL TURRET", BuildingCategory.Turret, 15, 55, 20, 2, 1, 0, ResourceKind.None, 0, false, false, true, 0, BaseBuildingType.TurretLightNaval, 2, UnitTargetClass.Naval, "RosterMeshes/Buildings/Bld_Turret_Med_Naval", "Medium coastal battery vs Ships."),
            B(BaseBuildingType.TurretMedOrbital, "MEDIUM ORBITAL DEFENSE TURRET", BuildingCategory.Turret, 15, 65, 35, 2, 1, 0, ResourceKind.None, 0, false, false, true, 0, BaseBuildingType.TurretLightOrbital, 2, UnitTargetClass.Orbital, "RosterMeshes/Buildings/Bld_Turret_Med_Orbital", "Medium orbital interceptor cannon."),

            B(BaseBuildingType.TurretHeavyInfantry, "HEAVY ANTI-INFANTRY TURRET", BuildingCategory.Turret, 25, 70, 30, 3, 1, 0, ResourceKind.None, 0, false, false, true, 0, BaseBuildingType.TurretMedInfantry, 3, UnitTargetClass.Infantry, "RosterMeshes/Buildings/Bld_Turret_Heavy_Infantry", "Heavy gatling bunker vs Infantry."),
            B(BaseBuildingType.TurretHeavyArmor, "HEAVY ANTI-ARMOR TURRET", BuildingCategory.Turret, 20, 85, 40, 3, 1, 0, ResourceKind.None, 0, false, false, true, 0, BaseBuildingType.TurretMedArmor, 3, UnitTargetClass.Armor, "RosterMeshes/Buildings/Bld_Turret_Heavy_Armor", "Heavy twin-railgun vs Armor."),
            B(BaseBuildingType.TurretHeavyAir, "HEAVY ANTI-AIR TURRET", BuildingCategory.Turret, 20, 85, 40, 3, 1, 0, ResourceKind.None, 0, false, false, true, 0, BaseBuildingType.TurretMedAir, 3, UnitTargetClass.Air, "RosterMeshes/Buildings/Bld_Turret_Heavy_Air", "Heavy long-range SAM dome vs Air."),
            B(BaseBuildingType.TurretHeavyNaval, "HEAVY ANTI-NAVAL TURRET", BuildingCategory.Turret, 20, 85, 40, 3, 1, 0, ResourceKind.None, 0, false, false, true, 0, BaseBuildingType.TurretMedNaval, 3, UnitTargetClass.Naval, "RosterMeshes/Buildings/Bld_Turret_Heavy_Naval", "Heavy coastal railgun vs Capitals."),
            B(BaseBuildingType.TurretHeavyOrbital, "HEAVY ORBITAL DEFENSE TURRET", BuildingCategory.Turret, 20, 95, 60, 3, 1, 0, ResourceKind.None, 0, false, false, true, 0, BaseBuildingType.TurretMedOrbital, 3, UnitTargetClass.Orbital, "RosterMeshes/Buildings/Bld_Turret_Heavy_Orbital", "Heavy planetary MAC accelerator."),

            // Bridge (Part A2 — spans one River or dry Ravine hex for Ground movement; blocked on Lava/Volcano/Ocean)
            B(BaseBuildingType.Bridge, "BRIDGE", BuildingCategory.FieldDefense, BalanceTuning.Default.BridgeWoodCost, BalanceTuning.Default.BridgeStoneCost, 0, BalanceTuning.Default.BridgeBuildTurns, 0, 0, ResourceKind.None, 0, false, false, false, 0, BaseBuildingType.None, 0, UnitTargetClass.Infantry, "", "Spans one River or dry Ravine tile for Ground crossing.")
        };

        public static IReadOnlyList<BaseBuildingSpec> AllSpecs => Specs;

        public static BaseBuildingSpec Spec(BaseBuildingType type)
        {
            foreach (BaseBuildingSpec s in Specs) if (s.type == type) return s;
            return null;
        }

        public static BaseBuildingType TurretTypeFor(int tier, UnitTargetClass specialty)
        {
            int t = Math.Max(1, Math.Min(3, tier));
            int s = Math.Max(0, Math.Min(4, (int)specialty));
            return (BaseBuildingType)((int)BaseBuildingType.TurretLightInfantry + (t - 1) * 5 + s);
        }

        /// <summary>TUNABLE GUESS: production tiles yield this many RP each when worked.</summary>
        public const int ProductionPerTile = 5;

        /// <summary>
        /// Resource of a tile from its terrain (Part B: delegates to BiomeRules across all 38 biomes).
        /// </summary>
        public static ResourceKind ResourceForTerrain(int biome, bool hasForest, float goldRoll)
            => BiomeRules.ResourceForBiome(biome, hasForest, goldRoll, GoldVeinChance);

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

        public static Dictionary<HexKey, int> ComputeTerritory(IEnumerable<(int teamId, HexKey hex)> hqs, IEnumerable<PlacedBuilding> buildings)
        {
            var claims = new Dictionary<HexKey, int>();
            var contested = new HashSet<HexKey>();

            void Claim(int team, HexKey centre, int radius)
            {
                if (radius <= 0)
                {
                    if (!contested.Contains(centre))
                    {
                        if (claims.TryGetValue(centre, out int o) && o != team) { claims.Remove(centre); contested.Add(centre); }
                        else claims[centre] = team;
                    }
                    return;
                }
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

        public static int ComputePopCap(int teamId, IEnumerable<PlacedBuilding> buildings, BalanceTuning tuning = null)
        {
            tuning ??= BalanceTuning.Default;
            int cap = Math.Max(1, tuning.BasePopCap);
            if (buildings != null)
            {
                foreach (PlacedBuilding b in buildings)
                {
                    if (b == null || b.teamId != teamId || !b.Complete) continue;
                    switch (b.type)
                    {
                        case BaseBuildingType.HouseTent: cap += tuning.HouseTentPopBonus; break;
                        case BaseBuildingType.HouseBasic: cap += tuning.HouseBasicPopBonus; break;
                        case BaseBuildingType.HouseNicer: cap += tuning.HouseNicerPopBonus; break;
                        case BaseBuildingType.HouseSkyscraper: cap += tuning.HouseSkyscraperPopBonus; break;
                        default:
                            BaseBuildingSpec s = Spec(b.type);
                            if (s != null && s.popCapBonus > 0) cap += s.popCapBonus;
                            break;
                    }
                }
            }
            return Math.Min(Math.Max(1, tuning.MaxTotalPopCap), cap);
        }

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

        /// <summary>Backward-compatible placement check (defaults isCombatEngineer = true for callers without role context).</summary>
        public static bool CanPlace(int teamId, BaseBuildingType type, HexKey site, HexKey builderHex, ResourceStock stock,
            bool siteBuildable, ResourceKind siteResource, IEnumerable<PlacedBuilding> buildings, Dictionary<HexKey, int> territory, out string why)
            => CanPlace(teamId, type, site, builderHex, stock, siteBuildable, siteResource, buildings, territory, isCombatEngineer: true, siteIsBridgeable: false, out why);

        public static bool CanPlace(int teamId, BaseBuildingType type, HexKey site, HexKey builderHex, ResourceStock stock,
            bool siteBuildable, ResourceKind siteResource, IEnumerable<PlacedBuilding> buildings, Dictionary<HexKey, int> territory,
            bool isCombatEngineer, out string why)
            => CanPlace(teamId, type, site, builderHex, stock, siteBuildable, siteResource, buildings, territory, isCombatEngineer, siteIsBridgeable: false, out why);

        public static bool CanPlace(int teamId, BaseBuildingType type, HexKey site, HexKey builderHex, ResourceStock stock,
            bool siteBuildable, ResourceKind siteResource, IEnumerable<PlacedBuilding> buildings, Dictionary<HexKey, int> territory,
            bool isCombatEngineer, bool siteIsBridgeable, out string why)
        {
            why = "";
            BaseBuildingSpec s = Spec(type);
            if (s == null) { why = "unknown building"; return false; }
            if (s.requiresCombatEngineer && !isCombatEngineer) { why = "requires a Combat Engineer"; return false; }
            if (HexKey.Distance(site, builderHex) > BuilderReach) { why = "too far: the unit must stand on or next to the site"; return false; }
            if (type == BaseBuildingType.Bridge)
            {
                if (!siteIsBridgeable) { why = "bridges must be placed on a River or dry Ravine tile"; return false; }
            }
            else if (!siteBuildable)
            {
                why = "can't build on that terrain";
                return false;
            }

            PlacedBuilding existing = null;
            if (buildings != null)
                foreach (PlacedBuilding b in buildings)
                    if (b != null && b.hex == site) { existing = b; break; }

            if (existing != null)
            {
                bool validUpgrade = s.upgradesFrom != BaseBuildingType.None
                    && existing.teamId == teamId
                    && existing.Complete
                    && existing.type == s.upgradesFrom;
                if (!validUpgrade)
                {
                    why = s.upgradesFrom != BaseBuildingType.None
                        ? $"must upgrade an existing completed {Spec(s.upgradesFrom)?.label ?? s.upgradesFrom.ToString()}"
                        : "there's already a building there";
                    return false;
                }
            }
            else if (s.upgradesFrom != BaseBuildingType.None)
            {
                why = $"must upgrade a completed {Spec(s.upgradesFrom)?.label ?? s.upgradesFrom.ToString()} on that hex";
                return false;
            }

            if (territory != null && territory.TryGetValue(site, out int owner) && owner != teamId) { why = "that hex is enemy territory"; return false; }
            if (s.needsGoldVein && siteResource != ResourceKind.Gold) { why = "a gold mine needs a gold vein"; return false; }
            if (s.requiresMatchingTerrain && siteResource != s.works)
            {
                why = $"must be placed on a {s.works.ToString().ToLowerInvariant()} tile";
                return false;
            }
            if (!stock.CanAfford(s)) { why = $"need {s.woodCost} wood, {s.stoneCost} stone, {s.goldCost} gold"; return false; }
            return true;
        }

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
