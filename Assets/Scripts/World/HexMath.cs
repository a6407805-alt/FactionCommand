using System;
using System.Collections.Generic;
using UnityEngine;
using FactionCommand.Core;
using FactionCommand.Factions;
using FactionCommand.Turns;

namespace FactionCommand.World
{
    public enum HexBiome
    {
        Water = 0,
        Sand = 1,
        Grass = 2,
        Forest = 3,
        Highland = 4,
        SnowPeak = 5,
        Ravine = 6,
        SandDune = 7,
        DeepOcean = 8,
        Swamp = 9,
        Badlands = 10,
        Volcano = 11,
        LavaFlow = 12,
        FrozenIce = 13,
        // Appended Part B biomes (14..37 — append-only for network serialization)
        Meadow = 14,
        Hills = 15,
        PineForest = 16,
        Desert = 17,
        Savanna = 18,
        River = 19,
        Lake = 20,
        Marsh = 21,
        CoastBeach = 22,
        Mangrove = 23,
        SnowPlains = 24,
        Tundra = 25,
        Taiga = 26,
        Glacier = 27,
        FrozenLake = 28,
        Mountain = 29,
        VolcanicSlope = 30,
        Jungle = 31,
        TropicalBeach = 32,
        CoralShallows = 33,
        Ruins = 34,
        BattlefieldScar = 35,
        CrystalField = 36,
        Farmland = 37
    }

    public enum WorldSeason
    {
        Spring = 0,
        Summer = 1,
        Fall = 2,
        Winter = 3
    }

    public enum BattlefieldCameraLayer
    {
        Underground = 0,
        Ground = 1,
        Air = 2,
        Orbital = 3,
        ThirdPerson = 4
    }

    public enum OrbitalObstacleType
    {
        None = 0,
        SpaceJunk = 1,
        Satellite = 2,
        Asteroid = 3,
        DebrisCloud = 4,
        DerelictHulk = 5,
        PlayerSatellite = 6
    }

    public enum HexTerrainProp
    {
        None = 0,
        PineForest = 1,
        Boulder = 2,
        RuinedBuilding = 3,
        DeployableCover = 4
    }

    public enum HexBuildingType
    {
        None = 0,
        Watchtower = 1,       // 1-Hex Command Watchtower
        FuelSilo = 2,         // 1-Hex Twin Fuel Refinery Silo (+smog)
        BunkerFort = 3,       // 1-Hex Heavy Casemate Pillbox Fort
        FactoryHall2Hex = 4,  // 2-Hex Sawtooth Munitions Factory (+smog)
        Barracks2Hex = 5,     // 2-Hex Military Garrison Barracks & Hangar
        CitadelHQ3Hex = 6,    // 3-Hex Triangular Command Citadel Fortress
        PowerPlant3Hex = 7,   // 3-Hex Geothermal / Reactor Cooling Tower (+steam/smog)
        HouseCottage = 8,     // 1-Hex Frontier Cottage House (fits strictly inside 1 tile)
        HouseTownhouse = 9,   // 1-Hex Urban Brick Townhouse (fits strictly inside 1 tile)
        HouseVilla = 10       // 1-Hex L-Shaped Homestead Villa (fits strictly inside 1 tile)
    }

    public enum DeployableCoverType
    {
        None = 0,
        Sandbags = 1,         // Stacked burlap sandbags + ammo crate
        OverturnedLogs = 2,   // Fallen mossy timber logs + stump
        SnowPile = 3,         // Packed snowbank drift + glacial ice chunks
        RockPile = 4,         // Jagged stacked boulder cairn wall
        BrickPile = 5,        // Crumbled red masonry brick rubble wall
        SandPile = 6,         // Heaped desert sand berm + timber stakes
        Barricade = 7         // Tactical Aegis concrete jersey barriers + steel shields
    }

    public enum WorldBiomePreset
    {
        Balanced = 0,
        Archipelago = 1,
        Highlands = 2,
        DesertCanyon = 3,
        FrozenPeaks = 4,
        VolcanicCaldera = 5,
        StormShattered = 6
    }

    /// <summary>Persistent terrain mutation applied by Natural Disasters, Underground Tunneling, or Deployable Cover.</summary>
    public struct HexTileMutation
    {
        public int ElevationDelta;
        public bool HasBiomeOverride;
        public HexBiome BiomeOverride;
        public bool StripProps;
        public bool HasTunnelMound;
        public bool HasCoverOverride;
        public DeployableCoverType CoverOverride;
        public bool HasRoadOverride;
        public int RoadTier; // 0 = None, 1 = Stone/Dirt Road, 2 = Paved Highway, 3 = Damaged
        public bool HasBridgeOverride;
        public bool HasBridge;
    }

    public struct HexTileData
    {
        public int Q;
        public int R;
        public int Elevation;       // -8..-1 = ravines, 0 = water, 1..20 = extreme stepped mountain & volcano layers
        public HexBiome Biome;
        public HexTerrainProp TerrainProp; // Slot 2: 3D cover/terrain prop sharing this hex
        public bool HasForest;
        public bool HasBoulder;
        public bool HasBuilding;
        public HexBuildingType BuildingType;
        public Vector2Int BuildingAnchorHex;
        public int BuildingDir;
        public int BuildingFootprintSize; // 1, 2, or 3 tiles!
        public bool IsBuildingAnchor;
        public DeployableCoverType CoverType;
        public bool HasObjective;   // Slot 4: tactical overlay/objective marker
        public bool HasTunnelMound; // Underground burrowing trail marker
        public bool IsRampPass;     // Carved gradual access ramp up a mountain or down into a ravine
        public int RoadTier;        // 0=None, 1=Dirt/Stone Road, 2=Paved Highway, 3=Damaged
        public bool HasNaturalPath; // Seeded overland trail granting faster ground travel
        public int RiverFlow;       // Accumulated upstream flow count (>0 if River)
        public int RiverFlowDir;    // Axial direction 0..5 of downstream flow (-1 = mouth)
        public bool IsFord;         // Shallow crossable river hex
        public bool HasBridge;      // Built Bridge structure spanning this River/Ravine hex
        public int TreeVariant;

        public float TopY
        {
            get
            {
                if (Elevation < 0) return Elevation * HexMath.StepHeight;
                if (Biome == HexBiome.Water || Biome == HexBiome.DeepOcean || Biome == HexBiome.Lake ||
                    Biome == HexBiome.CoralShallows || Biome == HexBiome.FrozenIce || Biome == HexBiome.FrozenLake ||
                    Biome == HexBiome.River)
                    return Elevation * HexMath.StepHeight;
                return Mathf.Max(1, Elevation) * HexMath.StepHeight;
            }
        }

        public bool HasCoverTerrain => TerrainProp != HexTerrainProp.None || CoverType != DeployableCoverType.None || HasBuilding;
        public bool IsWaterNavigable =>
            Biome == HexBiome.Water || Biome == HexBiome.DeepOcean || Biome == HexBiome.Lake ||
            Biome == HexBiome.CoralShallows || (Biome == HexBiome.River && RiverFlow >= FactionCommandBalanceConfig.Active.RiverNavalMinFlow);
        public bool IsLavaHazard => Biome == HexBiome.LavaFlow || Biome == HexBiome.Volcano;
        public bool IsImpassableForGround =>
            Biome == HexBiome.Water || Biome == HexBiome.DeepOcean || Biome == HexBiome.Lake || Biome == HexBiome.CoralShallows ||
            Biome == HexBiome.LavaFlow || Biome == HexBiome.Volcano ||
            (Biome == HexBiome.River && !IsFord && !HasBridge);
        public bool IsImpassableForUnderground =>
            Biome == HexBiome.DeepOcean || Biome == HexBiome.LavaFlow || Biome == HexBiome.Volcano;

        public string TerrainPropLabel
        {
            get
            {
                string extra = HasTunnelMound ? " + TUNNEL BOREHOLE" : (IsRampPass ? " + GRADUAL ACCESS RAMP" : "");
                if (HasBuilding && BuildingType != HexBuildingType.None)
                    return $"{HexMath.BuildingLabel(BuildingType)} ({BuildingFootprintSize}-HEX BUILDING)" + extra;
                if (CoverType != DeployableCoverType.None)
                    return $"DEPLOYABLE COVER: {HexMath.CoverTypeLabel(CoverType)}" + extra;
                switch (TerrainProp)
                {
                    case HexTerrainProp.PineForest:      return "PINE FOREST (DENSE COVER)" + extra;
                    case HexTerrainProp.Boulder:         return "BOULDER OUTCROP (HARD COVER)" + extra;
                    case HexTerrainProp.RuinedBuilding:  return "FORTIFIED BUNKER (HEAVY COVER)" + extra;
                    case HexTerrainProp.DeployableCover: return "DEPLOYABLE COVER (+2 SAVE)" + extra;
                    default:                             return HasTunnelMound ? "UNDERGROUND TUNNEL BOREHOLE" : (IsRampPass ? "TERRACED ACCESS RAMP (MAX SLOPE ±1)" : "NONE");
                }
            }
        }

        public string CoverLabel
        {
            get
            {
                if (Biome == HexBiome.Volcano)   return "ACTIVE VOLCANO CALDERA (LETHAL LAVA HAZARD)";
                if (Biome == HexBiome.LavaFlow)  return "SPREADING MOLTEN LAVA (LETHAL HAZARD)";
                if (Biome == HexBiome.River)     return HasBridge ? "BRIDGED RIVER (GROUND TRAVERSABLE)" : (IsFord ? "RIVER FORD (SHALLOW GROUND CROSSING)" : (RiverFlow >= FactionCommandBalanceConfig.Active.RiverNavalMinFlow ? "DEEP FLOWING RIVER (NAVAL · BUILD BRIDGE)" : "FLOWING RIVER (BUILD BRIDGE TO CROSS)"));
                if (Biome == HexBiome.Ravine)    return HasBridge ? "BRIDGED RAVINE (GROUND TRAVERSABLE)" : (IsRampPass ? "RAVINE ACCESS RAMP (GROUND TRAVERSABLE)" : "DEEP RAVINE FLOOR (ENTER VIA RAMP OR BRIDGE)");
                if (Biome == HexBiome.DeepOcean) return "DEEP OCEAN (NAVAL/AIR/SPACE)";
                if (Biome == HexBiome.Water)     return "COASTAL WATER (NAVAL/AIR/SPACE)";
                if (Biome == HexBiome.Lake)      return "INLAND LAKE (NAVAL/AIR/SPACE)";
                if (Biome == HexBiome.CoralShallows) return "CORAL SHALLOWS (NAVAL HULL HAZARD)";
                if (Biome == HexBiome.FrozenIce) return "WINTER FROZEN ICE (GROUND · ICEBREAKER ONLY NAVAL)";
                if (Biome == HexBiome.FrozenLake)return "FROZEN LAKE (GROUND SHORTCUT · CRACKS UNDER HEAVY)";
                if (Biome == HexBiome.Glacier)   return "GLACIER ICE FIELD (-1 MOVE · ICEBREAKER NAVAL)";
                if (IsRampPass)                  return "SWITCHBACK RAMP (ALL GROUND UNITS CAN CLIMB)";
                if (Elevation >= 10)             return "HIGH ALPINE SUMMIT (+2 VISION · CLIMB VIA RAMP)";
                if (HasBuilding)
                {
                    string span = BuildingFootprintSize > 1 ? $" · {BuildingFootprintSize}-TILE STRUCTURE" : "";
                    return $"GARRISON HEAVY COVER (+2 SAVE{span})";
                }
                if (CoverType != DeployableCoverType.None)
                    return $"DEPLOYABLE COVER — {HexMath.CoverTypeLabel(CoverType)} (+2 SAVE)";
                if (HasForest)                   return Biome == HexBiome.PineForest || Biome == HexBiome.Jungle ? "DENSE CANOPY (+2 COVER · BLOCKS SIGHT)" : "DENSE COVER (+1 SAVE · OBSCURING)";
                if (HasBoulder)                  return "HARD COVER (+1 SAVE)";
                if (Biome == HexBiome.Mangrove)  return "MANGROVE THICKET (BLOCKS HEAVY ARMOR & SHIPS)";
                if (Biome == HexBiome.Swamp)     return "SWAMP MARSH (HEAVY SLOW · CONCEALMENT)";
                if (Biome == HexBiome.Marsh)     return "WET MARSH (SLOWS MOVEMENT · +1 COVER)";
                if (Biome == HexBiome.Badlands)  return "BADLANDS MESA (ROUGH TERRAIN · STONE)";
                if (Biome == HexBiome.SandDune)  return "SHIFTING DUNE CREST (SLOW · BLOCKS SIGHT)";
                if (Biome == HexBiome.Ruins)     return "ANCIENT RUINS (+2 HEAVY COVER · URBAN COMBAT)";
                if (Biome == HexBiome.BattlefieldScar) return "BATTLEFIELD SCAR (SCORCHED CRATER GROUND)";
                if (Biome == HexBiome.CrystalField)    return "CRYSTAL FIELD (HIGH-VALUE GOLD VEIN)";
                if (Biome == HexBiome.Farmland)        return "FERTILE FARMLAND (2x PRODUCTION YIELD)";
                if (Biome == HexBiome.VolcanicSlope)   return "VOLCANIC SLOPE (HEAT HAZARD · STONE)";
                if (Elevation >= 4)              return "HIGH GROUND (+1 TO HIT · +1 VISION)" + (HasNaturalPath && RoadTier == 0 ? " · NATURAL TRAIL (+54% MOVE)" : "");
                string baseLabel = BiomeRules.GetSpec((int)Biome).name;
                return (HasNaturalPath && RoadTier == 0) ? $"{baseLabel} · NATURAL TRAIL (+54% MOVE)" : baseLabel;
            }
        }
    }

    /// <summary>
    /// Deterministic Minecraft-style seed hashing, pointy-top axial hex coordinates,
    /// and infinite multi-octave terrain sampling.
    /// </summary>
    public static class HexMath
    {
        public const float HexRadius = 1.0f;
        public const float StepHeight = 0.62f; // Bold dramatic verticality (Lv 18 mountain = 11.2m tall, Lv -8 ravine = -5.0m deep!)
        public const float WaterSurfaceY = 0.14f;
        public const int ChunkSize = 10; // 10x10 hexes per streamed chunk
        public const float AirLayerAltitude = 10.6f;        // Exact altitude of Air units, Per-Tile Clouds, and Wind Currents!
        public const float OrbitalLayerAltitude = 28.0f;    // High Orbital layer WAY above Air & Mountains!
        public const float UndergroundTileDepthUnit = 1.65f;// One tile worth of depth underground (-1 TILE = -1.65m sub-surface)

        public static MapBounds ActiveMapBounds { get; private set; }
        public static RiverNetworkData ActiveRiverNetwork { get; private set; }
        public static NaturalPathNetwork ActiveNaturalPaths { get; private set; }
        public static readonly List<HexKey> VolcanoHexes = new List<HexKey>();

        public static void ConfigureFixedMap(long seed, WorldBiomePreset preset, MapSizePreset size)
        {
            ActiveMapBounds = MapBounds.ForPreset(size, FactionCommandBalanceConfig.Active);
            _baseTileCache.Clear();
            _tileCache.Clear();
            VolcanoHexes.Clear();
            _cacheSeed = seed;
            _cachePreset = preset;
            _cacheSeason = ActiveSeason;

            // Sample base elevation without rivers first so RiverNetworkRules traces downhill deterministically
            ActiveRiverNetwork = null;
            int step = ActiveMapBounds.WidthHexes > 110 ? 2 : 1;
            for (int r = ActiveMapBounds.minR; r <= ActiveMapBounds.maxR; r += step)
            {
                for (int col = ActiveMapBounds.minCol; col <= ActiveMapBounds.maxCol; col += step)
                {
                    MapBounds.OffsetToAxial(col, r, out int q, out int row);
                    EvaluateBaseTile(seed, preset, q, row, out _, out HexBiome b, out _, out _);
                    if (b == HexBiome.Volcano || b == HexBiome.LavaFlow)
                        VolcanoHexes.Add(new HexKey(q, row));
                }
            }

            ActiveRiverNetwork = RiverNetworkRules.Generate(
                seed,
                ActiveMapBounds,
                h => { EvaluateBaseTile(seed, preset, h.q, h.r, out int el, out _, out _, out _); return el; },
                h =>
                {
                    EvaluateBaseTile(seed, preset, h.q, h.r, out _, out HexBiome bb, out _, out _);
                    return bb == HexBiome.Water || bb == HexBiome.DeepOcean || bb == HexBiome.Lake || bb == HexBiome.CoralShallows || bb == HexBiome.FrozenLake;
                },
                FactionCommandBalanceConfig.Active);

            // Clear base cache before generating overland natural paths & sampling full tiles
            _tileCache.Clear();

            ActiveNaturalPaths = NaturalPathRules.Generate(
                seed,
                ActiveMapBounds,
                h =>
                {
                    if (ActiveRiverNetwork != null && ActiveRiverNetwork.TryGetTile(h.q, h.r, out RiverTileInfo ri))
                        return ri.elevation;
                    EvaluateBaseTile(seed, preset, h.q, h.r, out int el, out _, out _, out _);
                    return el;
                },
                h =>
                {
                    if (ActiveRiverNetwork != null && ActiveRiverNetwork.TryGetTile(h.q, h.r, out _)) return false;
                    EvaluateBaseTile(seed, preset, h.q, h.r, out _, out HexBiome bb, out _, out _);
                    return bb != HexBiome.Water && bb != HexBiome.DeepOcean && bb != HexBiome.Lake &&
                           bb != HexBiome.CoralShallows && bb != HexBiome.FrozenIce &&
                           bb != HexBiome.Volcano && bb != HexBiome.LavaFlow;
                },
                h => ActiveRiverNetwork != null && ActiveRiverNetwork.TryGetTile(h.q, h.r, out RiverTileInfo ri) && ri.isFord,
                FactionCommandBalanceConfig.Active);

            _tileCache.Clear();
        }

        private static readonly float Sqrt3 = Mathf.Sqrt(3f);

        public static WorldSeason ActiveSeason { get; set; } = WorldSeason.Spring;
        public static readonly Dictionary<Vector2Int, HexTileMutation> Mutations = new Dictionary<Vector2Int, HexTileMutation>();
        public static readonly HashSet<(int q, int r, int layer)> CarvedTunnelLayers = new HashSet<(int, int, int)>();
        public static readonly HashSet<Vector2Int> PlayerDeployedSatellites = new HashSet<Vector2Int>();

        // High-speed O(1) tile & base-terrain caches: turns 28x FBM per SampleTile into a ~5ns lookup!
        private struct CachedBaseTile
        {
            public int Elevation;
            public HexBiome Biome;
            public float Moisture;
            public bool IsRampPass;
        }
        private static readonly Dictionary<long, CachedBaseTile> _baseTileCache = new Dictionary<long, CachedBaseTile>(8192);
        private static readonly Dictionary<long, HexTileData> _tileCache = new Dictionary<long, HexTileData>(8192);
        private static long _cacheSeed = long.MinValue;
        private static WorldBiomePreset _cachePreset = (WorldBiomePreset)(-1);
        private static WorldSeason _cacheSeason = (WorldSeason)(-1);

        private static long PackHexKey(int q, int r) => ((long)q << 32) | (uint)r;

        private static void EnsureCacheValid(long seed, WorldBiomePreset preset)
        {
            if (seed != _cacheSeed || preset != _cachePreset)
            {
                _baseTileCache.Clear();
                _tileCache.Clear();
                _cacheSeed = seed;
                _cachePreset = preset;
                _cacheSeason = ActiveSeason;
            }
            else if (ActiveSeason != _cacheSeason)
            {
                _tileCache.Clear();
                _cacheSeason = ActiveSeason;
            }
        }

        public static void ClearTileCaches()
        {
            _baseTileCache.Clear();
            _tileCache.Clear();
        }

        public static void InvalidateCachedTile(Vector2Int hex)
        {
            _tileCache.Remove(PackHexKey(hex.x, hex.y));
        }

        public static void ClearMutations()
        {
            Mutations.Clear();
            CarvedTunnelLayers.Clear();
            PlayerDeployedSatellites.Clear();
            ClearTileCaches();
        }

        public static void StampTunnelLayer(Vector2Int hex, int layer)
        {
            CarvedTunnelLayers.Add((hex.x, hex.y, layer));
            StampTunnelHex(hex);
        }

        public static void ApplyMutation(Vector2Int hex, HexTileMutation delta)
        {
            Mutations.TryGetValue(hex, out HexTileMutation cur);
            cur.ElevationDelta = Mathf.Clamp(cur.ElevationDelta + delta.ElevationDelta, -8, 10);
            if (delta.HasBiomeOverride)
            {
                cur.HasBiomeOverride = true;
                cur.BiomeOverride = delta.BiomeOverride;
            }
            if (delta.StripProps)
            {
                cur.StripProps = true;
                cur.HasCoverOverride = false;
                cur.CoverOverride = DeployableCoverType.None;
            }
            if (delta.HasTunnelMound) cur.HasTunnelMound = true;
            if (delta.HasCoverOverride)
            {
                cur.HasCoverOverride = true;
                cur.CoverOverride = delta.CoverOverride;
                cur.StripProps = false;
            }
            if (delta.HasRoadOverride)
            {
                cur.HasRoadOverride = true;
                cur.RoadTier = delta.RoadTier;
            }
            Mutations[hex] = cur;
            InvalidateCachedTile(hex);
        }

        public static void StampRoad(Vector2Int hex, int roadTier)
        {
            Mutations.TryGetValue(hex, out HexTileMutation cur);
            cur.HasRoadOverride = true;
            cur.RoadTier = Mathf.Clamp(roadTier, 0, 3);
            Mutations[hex] = cur;
            InvalidateCachedTile(hex);
        }

        public static void StampBridge(Vector2Int hex, bool hasBridge = true)
        {
            Mutations.TryGetValue(hex, out HexTileMutation cur);
            cur.HasBridgeOverride = true;
            cur.HasBridge = hasBridge;
            Mutations[hex] = cur;
            InvalidateCachedTile(hex);
        }

        /// <summary>Removes forests, rocks, cover and buildings from a hex (base clearings). Terrain height is kept.</summary>
        public static void StampClearedProps(Vector2Int hex)
        {
            Mutations.TryGetValue(hex, out HexTileMutation cur);
            cur.StripProps = true;
            cur.HasCoverOverride = false;
            cur.CoverOverride = DeployableCoverType.None;
            Mutations[hex] = cur;
            InvalidateCachedTile(hex);
        }

        public static void StampDeployableCover(Vector2Int hex, DeployableCoverType cover)
        {
            Mutations.TryGetValue(hex, out HexTileMutation cur);
            cur.HasCoverOverride = true;
            cur.CoverOverride = cover;
            cur.StripProps = false;
            Mutations[hex] = cur;
            InvalidateCachedTile(hex);
        }

        /// <summary>Returns all hex coordinates belonging to a 1-, 2-, or 3-hex building footprint.</summary>
        public static void GetBuildingFootprintHexes(HexTileData tile, List<Vector2Int> outHexes)
        {
            outHexes.Clear();
            if (!tile.HasBuilding || tile.BuildingFootprintSize <= 0) return;
            Vector2Int a = tile.BuildingAnchorHex;
            outHexes.Add(a);
            if (tile.BuildingFootprintSize >= 2)
                outHexes.Add(a + AxialDirections[tile.BuildingDir]);
            if (tile.BuildingFootprintSize >= 3)
                outHexes.Add(a + AxialDirections[(tile.BuildingDir + 1) % 6]);
        }

        public static int BuildingFootprint(HexBuildingType type)
        {
            switch (type)
            {
                case HexBuildingType.None:            return 0;
                case HexBuildingType.FactoryHall2Hex:
                case HexBuildingType.Barracks2Hex:    return 2;
                case HexBuildingType.CitadelHQ3Hex:
                case HexBuildingType.PowerPlant3Hex:  return 3;
                default:                              return 1;
            }
        }

        public static string BuildingLabel(HexBuildingType type)
        {
            switch (type)
            {
                case HexBuildingType.Watchtower:      return "COMMAND WATCHTOWER";
                case HexBuildingType.FuelSilo:        return "REFINERY FUEL SILO";
                case HexBuildingType.BunkerFort:      return "CASEMATE BUNKER FORT";
                case HexBuildingType.FactoryHall2Hex: return "MUNITIONS FACTORY HALL";
                case HexBuildingType.Barracks2Hex:    return "GARRISON BARRACKS & HANGAR";
                case HexBuildingType.CitadelHQ3Hex:   return "COMMAND CITADEL HQ";
                case HexBuildingType.PowerPlant3Hex:  return "REACTOR POWER PLANT";
                case HexBuildingType.HouseCottage:    return "FRONTIER COTTAGE HOUSE";
                case HexBuildingType.HouseTownhouse:  return "URBAN BRICK TOWNHOUSE";
                case HexBuildingType.HouseVilla:      return "COURTYARD HOMESTEAD VILLA";
                default:                              return "STRUCTURE";
            }
        }

        public static string CoverTypeLabel(DeployableCoverType cover)
        {
            switch (cover)
            {
                case DeployableCoverType.Sandbags:       return "SANDBAG BREASTWORK";
                case DeployableCoverType.OverturnedLogs: return "OVERTURNED TIMBER LOGS";
                case DeployableCoverType.SnowPile:       return "PACKED SNOW PILE";
                case DeployableCoverType.RockPile:       return "JAGGED ROCK PILE";
                case DeployableCoverType.BrickPile:      return "CRUMBLED BRICK PILE";
                case DeployableCoverType.SandPile:       return "HEAPED SAND PILE";
                case DeployableCoverType.Barricade:      return "AEGIS DEPLOYABLE BARRICADE";
                default:                                 return "NONE";
            }
        }

        /// <summary>Selects an authentic biome- & season-matched Deployable Cover variation for any tile!</summary>
        public static DeployableCoverType SelectBiomeCover(HexBiome biome, long seed, int q, int r)
        {
            uint v = HashHex(seed, q, r, 557u) % 10u;
            if (ActiveSeason == WorldSeason.Winter && (biome == HexBiome.SnowPeak || biome == HexBiome.FrozenIce || (biome == HexBiome.Grass && v < 6u)))
                return v < 7u ? DeployableCoverType.SnowPile : DeployableCoverType.Barricade;

            switch (biome)
            {
                case HexBiome.SnowPeak:
                case HexBiome.FrozenIce:
                    return v < 7u ? DeployableCoverType.SnowPile : DeployableCoverType.RockPile;
                case HexBiome.Forest:
                case HexBiome.Swamp:
                    return v < 7u ? DeployableCoverType.OverturnedLogs : DeployableCoverType.Sandbags;
                case HexBiome.Sand:
                case HexBiome.SandDune:
                    return v < 5u ? DeployableCoverType.SandPile : (v < 9u ? DeployableCoverType.Sandbags : DeployableCoverType.Barricade);
                case HexBiome.Highland:
                case HexBiome.Ravine:
                case HexBiome.Volcano:
                    return v < 7u ? DeployableCoverType.RockPile : DeployableCoverType.Barricade;
                case HexBiome.Badlands:
                    return v < 6u ? DeployableCoverType.BrickPile : (v < 8u ? DeployableCoverType.RockPile : DeployableCoverType.Sandbags);
                default: // Grass / Frontier plains — rich mix of Sandbags, Brick Piles, Overturned Logs & Aegis Barricades!
                    if (v < 4u) return DeployableCoverType.Sandbags;
                    if (v < 6u) return DeployableCoverType.BrickPile;
                    if (v < 8u) return DeployableCoverType.OverturnedLogs;
                    return DeployableCoverType.Barricade;
            }
        }

        public static void StampTunnelHex(Vector2Int hex)
        {
            Mutations.TryGetValue(hex, out HexTileMutation cur);
            cur.HasTunnelMound = true;
            Mutations[hex] = cur;
            InvalidateCachedTile(hex);
        }

        public static readonly string[] PresetNames =
        {
            "BALANCED FRONTIER",
            "ARCHIPELAGO",
            "HIGHLAND MESAS",
            "DESERT CANYON",
            "FROZEN PEAKS",
            "VOLCANIC CALDERA",
            "STORM SHATTERED"
        };

        /// <summary>Minecraft-style seed parser: numeric strings keep exact value; words hash deterministically via FNV-1a.</summary>
        public static long ParseSeed(string seedText)
        {
            string s = (seedText ?? "").Trim();
            if (s.Length == 0) return 4042026L;
            if (long.TryParse(s, out long numeric)) return numeric;

            unchecked
            {
                ulong hash = 14695981039346656037UL;
                for (int i = 0; i < s.Length; i++)
                {
                    hash ^= s[i];
                    hash *= 1099511628211UL;
                }
                return (long)hash;
            }
        }

        public static string GenerateRandomSeedWord()
        {
            string[] prefixes = { "REACH", "IRON", "BASTION", "VERDANT", "OBSIDIAN", "SOLARIS", "FROST", "VANGUARD", "TERRA", "CRATER" };
            int p = UnityEngine.Random.Range(0, prefixes.Length);
            int num = UnityEngine.Random.Range(1000, 9999);
            return $"{prefixes[p]}-{num}";
        }

        public static Vector3 HexToWorld(int q, int r, float y = 0f)
        {
            float x = HexRadius * Sqrt3 * (q + r * 0.5f);
            float z = HexRadius * 1.5f * r;
            return new Vector3(x, y, z);
        }

        public static Vector2Int WorldToHex(Vector3 worldPos)
        {
            float fq = (Sqrt3 / 3f * worldPos.x - 1f / 3f * worldPos.z) / HexRadius;
            float fr = (2f / 3f * worldPos.z) / HexRadius;
            return AxialRound(fq, fr);
        }

        public static Vector2Int AxialRound(float fq, float fr)
        {
            float fs = -fq - fr;
            int rq = Mathf.RoundToInt(fq);
            int rr = Mathf.RoundToInt(fr);
            int rs = Mathf.RoundToInt(fs);

            float dq = Mathf.Abs(rq - fq);
            float dr = Mathf.Abs(rr - fr);
            float ds = Mathf.Abs(rs - fs);

            if (dq > dr && dq > ds) rq = -rr - rs;
            else if (dr > ds) rr = -rq - rs;
            return new Vector2Int(rq, rr);
        }

        public static readonly Vector2Int[] AxialDirections =
        {
            new Vector2Int(1, 0),
            new Vector2Int(1, -1),
            new Vector2Int(0, -1),
            new Vector2Int(-1, 0),
            new Vector2Int(-1, 1),
            new Vector2Int(0, 1)
        };

        public static int HexDistance(Vector2Int a, Vector2Int b)
        {
            int dq = a.x - b.x;
            int dr = a.y - b.y;
            return (Mathf.Abs(dq) + Mathf.Abs(dq + dr) + Mathf.Abs(dr)) / 2;
        }

        /// <summary>Returns every axial hex coordinate occupied by a unit footprint anchored at (q, r) with facing 0..5.</summary>
        public static List<Vector2Int> GetFootprintHexes(Vector2Int anchor, UnitFootprint footprint, int facing = 0)
        {
            int f = ((facing % 6) + 6) % 6;
            var list = new List<Vector2Int>(7) { anchor };
            switch (footprint)
            {
                case UnitFootprint.DualHex2:
                    list.Add(anchor + AxialDirections[f]);
                    break;
                case UnitFootprint.TriangleHex3:
                    list.Add(anchor + AxialDirections[f]);
                    list.Add(anchor + AxialDirections[(f + 1) % 6]);
                    break;
                case UnitFootprint.RingHex7:
                    for (int i = 0; i < 6; i++)
                        list.Add(anchor + AxialDirections[i]);
                    break;
            }
            return list;
        }

        public static float DomainAltitudeOffset(UnitDomainLayer layer)
        {
            switch (layer)
            {
                case UnitDomainLayer.Air:          return AirLayerAltitude;
                case UnitDomainLayer.Space:        return OrbitalLayerAltitude;
                case UnitDomainLayer.Naval:        return 0.04f;
                case UnitDomainLayer.Subterranean: return 0.0f;
                default:                           return 0f;
            }
        }

        /// <summary>Computes exact world Y coordinate for any unit on its vertical stratum.</summary>
        public static float GetDomainWorldY(UnitDomainLayer layer, float groundTopY, int burrowDepthTiles = 1)
        {
            switch (layer)
            {
                case UnitDomainLayer.Air:
                    // Air units fly right at Cloud & Wind Current altitude (lifting over ultra-tall summits)
                    return Mathf.Max(groundTopY + 2.2f, AirLayerAltitude);
                case UnitDomainLayer.Space:
                    // Space / Orbital units cruise WAY higher in Low Orbit above all clouds & mountains!
                    return OrbitalLayerAltitude;
                case UnitDomainLayer.Naval:
                    return groundTopY + 0.04f;
                case UnitDomainLayer.Subterranean:
                    return groundTopY;
                default:
                    return groundTopY;
            }
        }

        /// <summary>
        /// Deterministic infinite Orbital Layer obstacles per hex:
        /// Dense Space Junk, swirling Debris Clouds, jagged Asteroids, and massive Derelict Hulks to avoid;
        /// Ambient Satellites are RARE (~0.6%) unless explicitly deployed by the player!
        /// </summary>
        public static OrbitalObstacleType SampleOrbitalObstacle(long seed, int q, int r)
        {
            var coord = new Vector2Int(q, r);
            if (PlayerDeployedSatellites.Contains(coord))
                return OrbitalObstacleType.PlayerSatellite;

            // Keep Cruiser spawn footprint (-2,0), (-1,0), (-2,1) clear in orbit
            if ((q == -2 && r == 0) || (q == -1 && r == 0) || (q == -2 && r == 1))
                return OrbitalObstacleType.None;

            // A few hand-placed landmarks near the start so orbit never looks empty (was 12; trimmed to 4 — too cluttered).
            if (q == -3 && r == -1) return OrbitalObstacleType.DerelictHulk;
            if ((q == 1 && r == -1) || (q == -4 && r == 1)) return OrbitalObstacleType.SpaceJunk;
            if (q == 3 && r == 0) return OrbitalObstacleType.Asteroid;

            // Random orbit clutter: ~12.6% of hexes total (was ~41%, which choked the orbital layer).
            float roll = Hash01(seed, q, r, 1337u);
            if (roll > 0.994f) return OrbitalObstacleType.Satellite;    // ~0.6% rare ambient ancient relay satellite
            if (roll > 0.979f) return OrbitalObstacleType.DerelictHulk; // ~1.5% massive broken warship hulk (impassable)
            if (roll > 0.954f) return OrbitalObstacleType.Asteroid;     // ~2.5% orbital asteroid (impassable)
            if (roll > 0.924f) return OrbitalObstacleType.DebrisCloud;  // ~3.0% shrapnel debris field (impassable)
            if (roll > 0.874f) return OrbitalObstacleType.SpaceJunk;    // ~5.0% space junk wreckage (passable cover)
            return OrbitalObstacleType.None;
        }

        public static bool IsOrbitalObstacleImpassable(OrbitalObstacleType obs)
        {
            return obs == OrbitalObstacleType.Asteroid
                || obs == OrbitalObstacleType.DerelictHulk
                || obs == OrbitalObstacleType.DebrisCloud
                || obs == OrbitalObstacleType.Satellite
                || obs == OrbitalObstacleType.PlayerSatellite;
        }

        public static string OrbitalObstacleLabel(OrbitalObstacleType obs)
        {
            switch (obs)
            {
                case OrbitalObstacleType.PlayerSatellite: return "PLAYER RECON SATELLITE (+5 ORBITAL VISION)";
                case OrbitalObstacleType.Satellite:       return "RARE ANCIENT RELAY SATELLITE (OBSTACLE)";
                case OrbitalObstacleType.DerelictHulk:    return "DERELICT WARSHIP HULK (IMPASSABLE WRECKAGE)";
                case OrbitalObstacleType.DebrisCloud:     return "SHRAPNEL DEBRIS CLOUD (IMPASSABLE HAZARD)";
                case OrbitalObstacleType.SpaceJunk:       return "SPACE JUNK WRECKAGE (ORBITAL COVER · SLOWS CRUISERS)";
                case OrbitalObstacleType.Asteroid:        return "ORBITAL ASTEROID (IMPASSABLE OBSTACLE)";
                default:                                  return "OPEN LOW ORBIT";
            }
        }

        public static int FloorDiv(int a, int b)
        {
            int q = a / b;
            int r = a % b;
            if (r != 0 && ((a < 0) ^ (b < 0))) q--;
            return q;
        }

        /// <summary>Fast deterministic integer hash per hex coordinate + seed.</summary>
        public static uint HashHex(long seed, int q, int r, uint salt = 0u)
        {
            unchecked
            {
                ulong h = (ulong)seed ^ 0x9E3779B97F4A7C15UL;
                h ^= (ulong)(uint)q * 0xBF58476D1CE4E5B9UL;
                h ^= (ulong)(uint)r * 0x94D049BB133111EBUL;
                h ^= salt * 0xD6E8FEB86659FD93UL;
                h ^= h >> 30;
                h *= 0xBF58476D1CE4E5B9UL;
                h ^= h >> 27;
                h *= 0x94D049BB133111EBUL;
                h ^= h >> 31;
                return (uint)(h & 0xFFFFFFFFUL);
            }
        }

        public static float Hash01(long seed, int q, int r, uint salt = 0u)
        {
            return (HashHex(seed, q, r, salt) & 0x00FFFFFFu) / 16777216f;
        }

        /// <summary>Deterministic infinite value-noise FBM that works cleanly at any negative or massive coordinate.</summary>
        private static float ValueNoise2D(long seed, float x, float y, uint salt)
        {
            int x0 = Mathf.FloorToInt(x);
            int y0 = Mathf.FloorToInt(y);
            float tx = x - x0;
            float ty = y - y0;
            float sx = tx * tx * (3f - 2f * tx);
            float sy = ty * ty * (3f - 2f * ty);

            float v00 = Hash01(seed, x0, y0, salt);
            float v10 = Hash01(seed, x0 + 1, y0, salt);
            float v01 = Hash01(seed, x0, y0 + 1, salt);
            float v11 = Hash01(seed, x0 + 1, y0 + 1, salt);

            float nx0 = Mathf.Lerp(v00, v10, sx);
            float nx1 = Mathf.Lerp(v01, v11, sx);
            return Mathf.Lerp(nx0, nx1, sy);
        }

        /// <summary>
        /// Open plains: broad, low-frequency patches (~a quarter of the land) with no forests, props or district
        /// buildings, so there is clear ground to build a base on. Owner (2026-12-06): the map felt too cluttered.
        /// </summary>
        public static bool IsOpenPlain(long seed, int q, int r)
        {
            Vector3 wp = HexToWorld(q, r);
            return Fbm(seed, wp.x * 0.035f, wp.z * 0.035f, 811u, 2) > 0.60f;
        }

        /// <summary>Seeded 0..1 roll used to place rare gold veins on rocky tiles (BaseBuildingRules.ResourceForTerrain).</summary>
        public static float GoldRoll(long seed, int q, int r) => Hash01(seed, q, r, 4243u);

        private static float Fbm(long seed, float x, float y, uint salt, int octaves = 3)
        {
            float sum = 0f;
            float amp = 0.55f;
            float freq = 1f;
            float norm = 0f;
            for (int i = 0; i < octaves; i++)
            {
                sum += ValueNoise2D(seed, x * freq, y * freq, salt + (uint)(i * 37)) * amp;
                norm += amp;
                amp *= 0.48f;
                freq *= 2.07f;
            }
            return sum / norm;
        }

        /// <summary>
        /// Smoothly computes the continuous base elevation &amp; ramp corridor weight at any world point (x, z).
        /// Produces towering gradual mountains (up to Lv 20), abyssal ravines (down to Lv -8), active volcanoes,
        /// and guarantees at least 2 opposing gradual access ramps up every peak and down into every ravine!
        /// </summary>
        private static float SmoothStep01(float edge0, float edge1, float x)
        {
            float t = Mathf.Clamp01((x - edge0) / Mathf.Max(0.0001f, edge1 - edge0));
            return t * t * (3f - 2f * t);
        }

        private static void EvaluateSmoothTerrainField(long seed, WorldBiomePreset preset, int q, int r, Vector3 wp,
            out float elevF, out float moisture, out float temp, out float duneWave,
            out bool isRavine, out bool isVolcanoCenter, out bool isVolcanoSlope, out bool isRampPass, out bool isShowcaseBay,
            out bool inRavineBand)
        {
            // Broad, gentle topographic frequency so hills, mountains & canyons step smoothly ±1 stacked tile per hex (ZERO sheer pits!)
            float nx = wp.x * 0.017f;
            float nz = wp.z * 0.017f;

            float cont = Fbm(seed, nx * 0.55f, nz * 0.55f, 11u, 3);
            float detail = Fbm(seed, nx * 1.35f, nz * 1.35f, 53u, 2);
            float rawM = Fbm(seed, nx * 0.95f, nz * 0.95f, 101u, 3);
            float rawT = Fbm(seed, nx * 0.78f, nz * 0.78f, 211u, 2);
            moisture = SmoothStep01(0.24f, 0.76f, rawM);
            temp = SmoothStep01(0.24f, 0.76f, rawT);

            // Broad gradual mountain massifs rising gently 1 tile per hex up to towering snow peaks (Lv 12..16)!
            float massifRaw = Fbm(seed, nx * 0.58f + 4.2f, nz * 0.58f - 1.9f, 307u, 3);
            float mountainDome = SmoothStep01(0.54f, 0.94f, massifRaw);
            float peakBoost = Mathf.Pow(mountainDome, 1.35f);

            // Wide terraced canyons / river valleys (gradual stepped descent Lv 2 -> 1 -> 0 -> -1 -> -2 -> -3 -> -4, never vertical black shafts!)
            float faultRaw = Fbm(seed, nx * 0.52f - 2.3f, nz * 0.52f + 5.1f, 521u, 3);
            float faultDist = Mathf.Abs(faultRaw - 0.50f);

            // Dual orthogonal winding pass trails — guarantees >=2 gentle switchback paths across every range & canyon
            float rampWarp = Fbm(seed, nx * 1.1f, nz * 1.1f, 743u, 2) * 1.3f;
            float bandA = Mathf.Abs(Mathf.Sin(wp.x * 0.11f + wp.z * 0.05f + rampWarp));
            float bandB = Mathf.Abs(Mathf.Sin(wp.z * 0.11f - wp.x * 0.05f - rampWarp));
            float rampStrength = Mathf.Max(
                1f - SmoothStep01(0.03f, 0.18f, bandA),
                1f - SmoothStep01(0.03f, 0.18f, bandB));

            // Rolling wind-sculpted desert sand dune waves
            float duneWarp = Fbm(seed, nx * 1.4f, nz * 1.4f, 641u, 2) * 1.8f;
            duneWave = 0.5f + 0.5f * Mathf.Sin((wp.x * 0.24f + wp.z * 0.14f) + duneWarp);

            float elevBias = 0f;
            float mountainScale = 11.5f;
            float ravineWidth = 0.095f;
            switch (preset)
            {
                case WorldBiomePreset.Archipelago:
                    elevBias = -1.4f; moisture += 0.20f; mountainScale = 9.0f; break;
                case WorldBiomePreset.Highlands:
                    elevBias = 1.4f; mountainScale = 14.0f; break;
                case WorldBiomePreset.DesertCanyon:
                    moisture -= 0.38f; temp += 0.28f; ravineWidth = 0.115f; mountainScale = 10.0f; break;
                case WorldBiomePreset.FrozenPeaks:
                    temp -= 0.45f; elevBias = 1.0f; mountainScale = 13.5f; break;
                case WorldBiomePreset.VolcanicCaldera:
                    temp += 0.34f; elevBias = 0.8f; mountainScale = 13.0f; break;
                case WorldBiomePreset.StormShattered:
                    elevBias = -0.2f; moisture += 0.24f; ravineWidth = 0.105f; mountainScale = 12.0f; break;
            }

            // Smooth rolling hills baseline (Lv 1..4) -> terraced foothills (Lv 4..7) -> tall gradual mountains (Lv 8..15)!
            elevF = 2.0f + (cont - 0.46f) * 5.2f + (detail - 0.5f) * 0.95f + peakBoost * mountainScale + elevBias;

            // Showcase coastal naval bay (south) with wide, gentle sloped sandy beaches (Lv 0 -> Lv 1 -> Lv 2)!
            isShowcaseBay = (q >= -3 && q <= 0 && r <= -3 && r >= -5) || (q == -2 && r == -2) || (q == -1 && r == -2);
            Vector3 bayCenter = HexToWorld(-2, -3);
            float distBay = Vector3.Distance(wp, bayCenter);
            if (!isShowcaseBay && distBay < 10.5f)
            {
                float beachT = SmoothStep01(2.6f, 10.5f, distBay);
                elevF = Mathf.Lerp(0.95f, Mathf.Min(elevF, 3.2f), beachT);
            }

            // Smooth central staging valley around (0,0)
            float distOrigin = Mathf.Sqrt(wp.x * wp.x + wp.z * wp.z);
            bool inOriginSafe = distOrigin < 8.0f && !isShowcaseBay;
            if (distOrigin < 8.0f && !isShowcaseBay)
            {
                float blend = SmoothStep01(4.2f, 8.0f, distOrigin);
                elevF = Mathf.Lerp(2.0f, elevF, blend);
            }

            // Wide gradual terraced Alpine Mountain to the north-west around (-2, 9) — rises smoothly ~1 tile per hex up to Lv 11!
            Vector3 mtnW = HexToWorld(-2, 9);
            float distShowcaseMtn = Vector3.Distance(wp, mtnW);
            if (distShowcaseMtn < 16.5f && !isShowcaseBay)
            {
                float cone01 = 1f - SmoothStep01(0.5f, 16.5f, distShowcaseMtn);
                float ang = Mathf.Atan2(wp.z - mtnW.z, wp.x - mtnW.x);
                float dualRamp = Mathf.Pow(Mathf.Abs(Mathf.Cos(ang - 0.4f)), 4f);
                float mtnH = 2.0f + cone01 * (9.5f - dualRamp * 2.0f);
                elevF = Mathf.Max(elevF, mtnH);
            }

            // Wide gradual Active Volcano to the north-east around (8, 5) — rises smoothly ~1 tile per hex to glowing caldera Lv 10!
            Vector3 volcW = HexToWorld(8, 5);
            float distShowcaseVolc = Vector3.Distance(wp, volcW);
            if (distShowcaseVolc < 15.0f && !isShowcaseBay)
            {
                float cone01 = 1f - SmoothStep01(0.5f, 15.0f, distShowcaseVolc);
                float ang = Mathf.Atan2(wp.z - volcW.z, wp.x - volcW.x);
                float volcRamp = Mathf.Pow(Mathf.Abs(Mathf.Cos(ang + 0.5f)), 4f);
                float volcH = 2.0f + cone01 * (8.5f - volcRamp * 1.8f);
                elevF = Mathf.Max(elevF, volcH);
            }

            // Wide gradual terraced Canyon Ravine — softly fades near origin valley so it never chops a sheer wall!
            isRavine = false;
            inRavineBand = !inOriginSafe && !isShowcaseBay && faultDist < ravineWidth && cont > 0.34f;
            if (inRavineBand)
            {
                float originMask = SmoothStep01(7.5f, 12.5f, distOrigin);
                float depth01 = (1f - SmoothStep01(0.010f, ravineWidth, faultDist)) * originMask;
                float targetDepth = Mathf.Lerp(-4.0f, -1.2f, rampStrength * 0.65f);
                elevF = Mathf.Lerp(elevF, targetDepth, depth01);
                if (elevF < -0.35f) isRavine = true;
            }

            if (elevF > 4.5f && rampStrength > 0.45f)
            {
                float excess = elevF - 3.5f;
                elevF = 3.5f + excess * Mathf.Lerp(1f, 0.78f, (rampStrength - 0.45f) / 0.55f);
            }

            isRampPass = rampStrength > 0.86f && (elevF >= 4.5f || elevF <= -1.0f) && !isShowcaseBay;

            float volcNoise = Fbm(seed, nx * 0.55f + 11.7f, nz * 0.55f - 8.3f, 881u, 2);
            float volcThreshold = preset == WorldBiomePreset.VolcanicCaldera ? 0.65f : 0.80f;
            isVolcanoCenter = (q == 8 && r == 5) || (volcNoise > volcThreshold && elevF >= 8.5f && !inOriginSafe && !isShowcaseBay);
            isVolcanoSlope = (distShowcaseVolc > 0.5f && distShowcaseVolc < 3.4f) ||
                             (volcNoise > volcThreshold - 0.055f && elevF >= 6.5f && !inOriginSafe && !isShowcaseBay);
        }

        private static void EvaluateBaseTile(
            long seed, WorldBiomePreset preset, int q, int r,
            out int elevation, out HexBiome biome, out float moisture, out bool isRampPass)
        {
            EnsureCacheValid(seed, preset);
            long key = PackHexKey(q, r);
            if (_baseTileCache.TryGetValue(key, out CachedBaseTile cached))
            {
                elevation = cached.Elevation;
                biome = cached.Biome;
                moisture = cached.Moisture;
                isRampPass = cached.IsRampPass;
                return;
            }

            Vector3 wp = HexToWorld(q, r);
            EvaluateSmoothTerrainField(seed, preset, q, r, wp,
                out float elevF, out moisture, out float temp, out float duneWave,
                out bool isRavine, out bool isVolcanoCenter, out bool isVolcanoSlope, out isRampPass, out bool isShowcaseBay,
                out bool inRavineBand);

            // Neighbours that are open water (raw field), used to drop stray one-hex puddles and slivers.
            int wetNeighbours = 0;
            if (!isShowcaseBay && !isVolcanoCenter)
            {
                float sum = elevF * 2.5f;
                for (int i = 0; i < 6; i++)
                {
                    Vector2Int nb = new Vector2Int(q, r) + AxialDirections[i];
                    EvaluateSmoothTerrainField(seed, preset, nb.x, nb.y, HexToWorld(nb.x, nb.y),
                        out float nElev, out _, out _, out _, out _, out _, out _, out _, out _, out bool nBand);
                    sum += nElev;
                    if (nElev < WaterLevelField && !nBand) wetNeighbours++;
                }
                elevF = sum / 8.5f;
            }

            if (isShowcaseBay)
            {
                elevation = 0;
                biome = (r <= -4 || (q == -2 && r == -3)) ? HexBiome.DeepOcean : HexBiome.Water;
            }
            else if (isVolcanoCenter)
            {
                elevation = Mathf.Clamp(Mathf.RoundToInt(elevF), 6, 16);
                biome = HexBiome.Volcano;
            }
            else if (isVolcanoSlope)
            {
                elevation = Mathf.Clamp(Mathf.RoundToInt(elevF), 5, 17);
                biome = (Hash01(seed, q, r, 887u) > 0.54f && !isRampPass) ? HexBiome.LavaFlow : HexBiome.VolcanicSlope;
            }
            else if (isRavine || (inRavineBand && elevF < -0.35f))
            {
                elevation = Mathf.Clamp(Mathf.RoundToInt(elevF), -8, -1);
                biome = HexBiome.Ravine;
            }
            else if (elevF < WaterLevelField && (inRavineBand || wetNeighbours < MinWaterNeighbours))
            {
                // Inland Lake depressions or coastal/arid transition without stray sea-level slivers along canyon walls
                if (!inRavineBand && wetNeighbours == 1 && elevF < -0.15f && temp > 0.25f)
                {
                    elevation = 0;
                    biome = (temp < 0.34f || preset == WorldBiomePreset.FrozenPeaks) ? HexBiome.FrozenLake : HexBiome.Lake;
                }
                else
                {
                    elevation = 1;
                    if (inRavineBand) biome = HexBiome.Badlands;
                    else if (moisture > 0.66f && temp > 0.34f) biome = HexBiome.Marsh;
                    else biome = temp > 0.60f ? HexBiome.TropicalBeach : HexBiome.CoastBeach;
                }
            }
            else if (elevF < -0.9f)
            {
                elevation = 0;
                biome = HexBiome.DeepOcean;
            }
            else if (elevF < WaterLevelField)
            {
                elevation = 0;
                if (temp > 0.68f && elevF > -0.18f)
                    biome = HexBiome.CoralShallows;
                else
                    biome = HexBiome.Water;
            }
            else
            {
                elevation = Mathf.Clamp(Mathf.RoundToInt(elevF), 1, 20);
                if (wetNeighbours > 0 && !inRavineBand && elevF < 2.15f)
                    elevation = 1;
                float subRoll = Hash01(seed, q, r, 1511u);
                if (elevation >= 12 || (elevation >= 8 && (temp < 0.45f || preset == WorldBiomePreset.FrozenPeaks)))
                {
                    biome = (temp < 0.28f && elevation >= 9 && subRoll > 0.62f) ? HexBiome.Glacier : HexBiome.SnowPeak;
                }
                else if (elevation >= 8)
                {
                    biome = (temp > 0.66f && moisture < 0.42f) ? HexBiome.Badlands : HexBiome.Mountain;
                }
                else if (elevation >= 5)
                {
                    if (temp > 0.65f && moisture < 0.42f) biome = HexBiome.Badlands;
                    else if (subRoll < 0.04f && moisture < 0.48f) biome = HexBiome.CrystalField;
                    else biome = HexBiome.Highland;
                }
                else if (temp < 0.34f || preset == WorldBiomePreset.FrozenPeaks)
                {
                    if (elevation >= 2 && moisture < 0.44f) biome = HexBiome.Tundra;
                    else if (moisture > 0.60f) biome = HexBiome.Taiga;
                    else if (temp < 0.22f && subRoll > 0.72f) biome = HexBiome.Glacier;
                    else biome = HexBiome.SnowPlains;
                }
                else if (moisture > 0.72f && elevation <= 2)
                {
                    if (temp > 0.68f && elevation == 1) biome = HexBiome.Mangrove;
                    else if (subRoll < 0.45f) biome = HexBiome.Swamp;
                    else biome = HexBiome.Marsh;
                }
                else if (temp > 0.66f && moisture > 0.56f && elevation <= 4)
                {
                    biome = HexBiome.Jungle;
                }
                else if (moisture < 0.36f || preset == WorldBiomePreset.DesertCanyon)
                {
                    if (elevation <= 5) elevation = Mathf.Clamp(elevation + Mathf.RoundToInt((duneWave - 0.4f) * 2f), 1, 6);
                    if (duneWave > 0.56f) biome = HexBiome.SandDune;
                    else if (temp > 0.56f) biome = HexBiome.Desert;
                    else biome = HexBiome.Sand;
                }
                else if (temp > 0.56f && moisture < 0.46f)
                {
                    biome = HexBiome.Savanna;
                }
                else if (elevation == 1 && moisture < 0.54f)
                {
                    biome = temp > 0.62f ? HexBiome.TropicalBeach : HexBiome.CoastBeach;
                }
                else if (elevation >= 3)
                {
                    biome = subRoll < 0.03f ? HexBiome.CrystalField : HexBiome.Hills;
                }
                else
                {
                    float distOrig = Mathf.Sqrt(wp.x * wp.x + wp.z * wp.z);
                    if (distOrig > 4f && distOrig < 15f && moisture > 0.48f && subRoll < 0.16f && !isRampPass)
                        biome = HexBiome.Farmland;
                    else if (subRoll < 0.06f && distOrig > 5f)
                        biome = HexBiome.Ruins;
                    else if (moisture > 0.53f && subRoll > 0.55f)
                        biome = HexBiome.Meadow;
                    else
                        biome = HexBiome.Grass;
                }
            }

            if (_baseTileCache.Count > 24000) _baseTileCache.Clear();
            _baseTileCache[key] = new CachedBaseTile
            {
                Elevation = elevation,
                Biome = biome,
                Moisture = moisture,
                IsRampPass = isRampPass
            };
        }

        /// <summary>Raw terrain-field value below which a hex is open water.</summary>
        private const float WaterLevelField = 0.35f;
        /// <summary>A water hex needs at least this many water neighbours, or it becomes shore (no 1-hex puddles).</summary>
        private const int MinWaterNeighbours = 2;

        private static bool IsBuildableFoundation(HexBiome biome, int elev, bool isRampPass)
        {
            if (isRampPass) return false;
            if (elev < 1 || elev > 8) return false;
            return BiomeRules.GetSpec((int)biome).isBuildable;
        }

        /// <summary>
        /// O(1) deterministic 4x4 Building District evaluator:
        /// Each 4x4 district hosts at most one 1-Hex, 2-Hex, or 3-Hex architectural building whose entire
        /// multi-tile footprint fits cleanly inside the district with zero cross-district overlap!
        /// </summary>
        private static bool TrySampleDistrictBuilding(
            long seed, WorldBiomePreset preset, int q, int r,
            out HexBuildingType bType, out Vector2Int anchorHex, out int dirIdx, out int footprintSize, out int padElevation)
        {
            bType = HexBuildingType.None;
            anchorHex = Vector2Int.zero;
            dirIdx = 0;
            footprintSize = 0;
            padElevation = 0;

            int cellQ = FloorDiv(q, 4);
            int cellR = FloorDiv(r, 4);

            // Keep exact origin spawn hex (0,0) clear, while placing showcase multi-hex buildings in adjacent districts!
            bool isShowcaseCitadel = (cellQ == -1 && cellR == 0);
            bool isShowcaseFactory = (cellQ == 0 && cellR == 1);
            bool isShowcaseBarracks = (cellQ == 1 && cellR == 0);
            bool isShowcasePower = (cellQ == -1 && cellR == 1);
            bool isShowcaseTower = (cellQ == 0 && cellR == 0);

            uint cellHash = HashHex(seed, cellQ, cellR, 743u);
            if (!isShowcaseCitadel && !isShowcaseFactory && !isShowcaseBarracks && !isShowcasePower && !isShowcaseTower)
            {
                if ((cellHash % 100u) >= 38u) return false; // owner asked for a less cluttered map: fewer districts, more open ground
            }

            // Anchor strictly inside {1..2} x {1..2} so anchor + any axial neighbor is 100% inside this 4x4 district!
            int localAQ = isShowcaseTower ? 2 : (1 + (int)((cellHash >> 8) & 1u));
            int localAR = isShowcaseTower ? 1 : (1 + (int)((cellHash >> 9) & 1u));
            anchorHex = new Vector2Int(cellQ * 4 + localAQ, cellR * 4 + localAR);
            dirIdx = (int)((cellHash >> 10) % 6u);
            bool isShowcase = isShowcaseCitadel || isShowcaseFactory || isShowcaseBarracks || isShowcasePower || isShowcaseTower;
            if (!isShowcase && IsOpenPlain(seed, anchorHex.x, anchorHex.y)) return false; // keep open plains clear

            if (isShowcaseCitadel)       bType = HexBuildingType.CitadelHQ3Hex;
            else if (isShowcaseFactory)  bType = HexBuildingType.FactoryHall2Hex;
            else if (isShowcaseBarracks) bType = HexBuildingType.Barracks2Hex;
            else if (isShowcasePower)    bType = HexBuildingType.PowerPlant3Hex;
            else if (isShowcaseTower)    bType = HexBuildingType.Watchtower;
            else
            {
                uint typeRoll = (cellHash >> 16) % 100u;
                if (typeRoll < 12u)      bType = HexBuildingType.HouseCottage;
                else if (typeRoll < 24u) bType = HexBuildingType.HouseTownhouse;
                else if (typeRoll < 36u) bType = HexBuildingType.HouseVilla;
                else if (typeRoll < 48u) bType = HexBuildingType.CitadelHQ3Hex;
                else if (typeRoll < 58u) bType = HexBuildingType.PowerPlant3Hex;
                else if (typeRoll < 70u) bType = HexBuildingType.FactoryHall2Hex;
                else if (typeRoll < 80u) bType = HexBuildingType.Barracks2Hex;
                else if (typeRoll < 88u) bType = HexBuildingType.Watchtower;
                else if (typeRoll < 94u) bType = HexBuildingType.FuelSilo;
                else                     bType = HexBuildingType.BunkerFort;
            }

            // Quick reject if (q,r) is not even part of this district's footprint
            Vector2Int p0 = anchorHex;
            Vector2Int p1 = anchorHex + AxialDirections[dirIdx];
            Vector2Int p2 = anchorHex + AxialDirections[(dirIdx + 1) % 6];
            footprintSize = BuildingFootprint(bType);

            bool inFootprint = (q == p0.x && r == p0.y)
                || (footprintSize >= 2 && q == p1.x && r == p1.y)
                || (footprintSize >= 3 && q == p2.x && r == p2.y);
            if (!inFootprint) return false;

            // Validate terrain buildability for all footprint hexes (gracefully downgrade 3-hex -> 2-hex -> 1-hex if coast/cliff cuts in)
            EvaluateBaseTile(seed, preset, p0.x, p0.y, out int e0, out HexBiome b0, out _, out bool r0);
            if (!IsBuildableFoundation(b0, e0, r0)) return false;

            if (footprintSize >= 2)
            {
                EvaluateBaseTile(seed, preset, p1.x, p1.y, out int e1, out HexBiome b1, out _, out bool r1);
                bool ok1 = IsBuildableFoundation(b1, e1, r1) && Mathf.Abs(e1 - e0) <= 1;
                bool ok2 = false;
                if (footprintSize == 3 && ok1)
                {
                    EvaluateBaseTile(seed, preset, p2.x, p2.y, out int e2, out HexBiome b2, out _, out bool r2);
                    ok2 = IsBuildableFoundation(b2, e2, r2) && Mathf.Abs(e2 - e0) <= 1;
                }

                if (footprintSize == 3 && !ok2)
                {
                    // Downgrade cleanly to 2-hex or 1-hex if third hex hits water/cliff!
                    if (ok1)
                    {
                        bType = (cellHash & 1u) == 0u ? HexBuildingType.FactoryHall2Hex : HexBuildingType.Barracks2Hex;
                        footprintSize = 2;
                        if (q == p2.x && r == p2.y) return false;
                    }
                    else
                    {
                        bType = HexBuildingType.BunkerFort;
                        footprintSize = 1;
                        if (q != p0.x || r != p0.y) return false;
                    }
                }
                else if (footprintSize == 2 && !ok1)
                {
                    bType = HexBuildingType.FuelSilo;
                    footprintSize = 1;
                    if (q != p0.x || r != p0.y) return false;
                }
            }

            padElevation = e0;
            return true;
        }

        /// <summary>
        /// Samples dramatic yet gradually terraced Heroscape-style terrain across the infinite world:
        /// multi-hex 3D buildings (1-, 2-, and 3-tile footprints), 7 biome-matched deployable cover variations,
        /// deep ravines (Lv -8..-1) with dual access ramps, coastal bays &amp; deep oceans, rolling sand dunes,
        /// lush forests, active smoking volcanoes, and towering gradual alpine peaks (up to Lv 20).
        /// </summary>
        public static HexTileData SampleTile(long seed, WorldBiomePreset preset, int q, int r)
        {
            EnsureCacheValid(seed, preset);
            long key = PackHexKey(q, r);
            if (_tileCache.TryGetValue(key, out HexTileData cachedTile))
                return cachedTile;

            Vector3 wp = HexToWorld(q, r);
            EvaluateBaseTile(seed, preset, q, r, out int elevation, out HexBiome biome, out float moisture, out bool isRampPass);

            // Part A2: Apply seeded flowing river channel (ties into valley/ravine routes)
            int riverFlow = 0;
            int riverFlowDir = -1;
            bool isFord = false;
            if (ActiveRiverNetwork != null && ActiveRiverNetwork.TryGetTile(q, r, out RiverTileInfo rInfo)
                && biome != HexBiome.Water && biome != HexBiome.DeepOcean && biome != HexBiome.Volcano && biome != HexBiome.LavaFlow)
            {
                biome = HexBiome.River;
                int minBankElev = int.MaxValue;
                for (int i = 0; i < 6; i++)
                {
                    Vector2Int nb = new Vector2Int(q, r) + AxialDirections[i];
                    EvaluateBaseTile(seed, preset, nb.x, nb.y, out int nElev, out HexBiome nBiome, out _, out _);
                    bool nWater = nBiome == HexBiome.Water || nBiome == HexBiome.DeepOcean || nBiome == HexBiome.Lake ||
                                  nBiome == HexBiome.CoralShallows || nBiome == HexBiome.FrozenIce || nBiome == HexBiome.FrozenLake;
                    if (!nWater && !ActiveRiverNetwork.TryGetTile(nb.x, nb.y, out _))
                        if (nElev < minBankElev) minBankElev = nElev;
                }
                elevation = minBankElev < int.MaxValue ? Mathf.Max(0, minBankElev - 1) : Mathf.Max(0, rInfo.elevation - 1);
                riverFlow = rInfo.flow;
                riverFlowDir = rInfo.flowDirIndex;
                isFord = rInfo.isFord;
            }

            bool hasNaturalPath = biome != HexBiome.River && biome != HexBiome.Water && biome != HexBiome.DeepOcean &&
                                  biome != HexBiome.Lake && biome != HexBiome.CoralShallows &&
                                  biome != HexBiome.Volcano && biome != HexBiome.LavaFlow &&
                                  ActiveNaturalPaths != null && ActiveNaturalPaths.IsPath(q, r);

            // Check O(1) 4x4 Building District first — multi-hex buildings level their foundation pad to anchor elevation!
            bool hasForest = false;
            bool hasBoulder = false;
            bool hasBuilding = false;
            HexBuildingType buildingType = HexBuildingType.None;
            Vector2Int buildingAnchor = Vector2Int.zero;
            int buildingDir = 0;
            int buildingFootprint = 0;
            bool isBuildingAnchor = false;
            DeployableCoverType coverType = DeployableCoverType.None;
            HexTerrainProp terrainProp = HexTerrainProp.None;

            if (biome != HexBiome.River && TrySampleDistrictBuilding(seed, preset, q, r,
                out buildingType, out buildingAnchor, out buildingDir, out buildingFootprint, out int padElev))
            {
                elevation = padElev;
                hasBuilding = true;
                isBuildingAnchor = (q == buildingAnchor.x && r == buildingAnchor.y);
                terrainProp = HexTerrainProp.RuinedBuilding;
            }

            // Slot 2 Terrain Props: Forests (Deciduous / Pine / Taiga / Jungle), Biome-Matched Cover, and Boulders (keep ravines, water, rivers & ramps clear!)
            float distOrigin = Mathf.Sqrt(wp.x * wp.x + wp.z * wp.z);
            float nx = wp.x * 0.052f;
            float nz = wp.z * 0.052f;
            float propRoll = Hash01(seed, q, r, 709u);
            float forestNoise = Fbm(seed, nx * 1.9f, nz * 1.9f, 409u, 2);
            bool openPlain = IsOpenPlain(seed, q, r);

            if (!hasBuilding && !isRampPass && !hasNaturalPath && biome != HexBiome.River && elevation >= 1 && elevation <= 5)
            {
                if (biome == HexBiome.Taiga || biome == HexBiome.Jungle || biome == HexBiome.Mangrove)
                {
                    hasForest = true;
                    terrainProp = HexTerrainProp.PineForest;
                }
                else if ((biome == HexBiome.Grass || biome == HexBiome.Meadow || biome == HexBiome.Hills || biome == HexBiome.Swamp)
                    && !openPlain && moisture > 0.42f && forestNoise > 0.48f && propRoll < 0.24f && distOrigin > 2.2f)
                {
                    hasForest = true;
                    biome = (forestNoise > 0.62f || elevation >= 3) ? HexBiome.PineForest : HexBiome.Forest;
                    terrainProp = HexTerrainProp.PineForest;
                }
            }

            // Part A4: Exclude boulders/cover/sandbags on Ravine, Water, DeepOcean, River, Lake, CoralShallows, FrozenLake, Volcano, LavaFlow
            bool noDebrisBiome = biome == HexBiome.Ravine || biome == HexBiome.River || biome == HexBiome.Lake ||
                                 biome == HexBiome.Water || biome == HexBiome.DeepOcean || biome == HexBiome.CoralShallows ||
                                 biome == HexBiome.FrozenLake || biome == HexBiome.Volcano || biome == HexBiome.LavaFlow ||
                                 biome == HexBiome.Farmland || biome == HexBiome.Ruins;
            bool canHostProp = !hasBuilding && !isRampPass && !hasForest && !hasNaturalPath && !noDebrisBiome && BiomeRules.GetSpec((int)biome).allowRandomRocksAndCover;
            if (terrainProp == HexTerrainProp.None && canHostProp && !openPlain && elevation <= 12 && distOrigin > 1.8f)
            {
                if (propRoll > 0.93f)
                {
                    coverType = SelectBiomeCover(biome, seed, q, r);
                    terrainProp = HexTerrainProp.DeployableCover;
                }
                else if (propRoll > 0.90f && elevation <= 8)
                {
                    hasBoulder = true;
                    terrainProp = HexTerrainProp.Boulder;
                }
            }

            // Guarantee showcase biome Deployable Cover & 1-Hex Frontier Houses near origin!
            if (!hasBuilding && !hasForest && canHostProp)
            {
                if (q == -1 && r == 0)      { coverType = DeployableCoverType.Sandbags;       terrainProp = HexTerrainProp.DeployableCover; hasBoulder = false; }
                else if (q == 2 && r == -2) { coverType = DeployableCoverType.Barricade;      terrainProp = HexTerrainProp.DeployableCover; hasBoulder = false; }
                else if (q == 1 && r == -1) { coverType = DeployableCoverType.BrickPile;      terrainProp = HexTerrainProp.DeployableCover; hasBoulder = false; }
                else if (q == -2 && r == 1) { coverType = DeployableCoverType.OverturnedLogs; terrainProp = HexTerrainProp.DeployableCover; hasBoulder = false; }
                else if (q == 2 && r == 0)  { hasBuilding = true; buildingType = HexBuildingType.HouseCottage;   buildingAnchor = new Vector2Int(q, r); buildingFootprint = 1; isBuildingAnchor = true; buildingDir = 0; terrainProp = HexTerrainProp.RuinedBuilding; hasBoulder = false; }
                else if (q == 3 && r == -1) { hasBuilding = true; buildingType = HexBuildingType.HouseTownhouse; buildingAnchor = new Vector2Int(q, r); buildingFootprint = 1; isBuildingAnchor = true; buildingDir = 1; terrainProp = HexTerrainProp.RuinedBuilding; hasBoulder = false; }
                else if (q == 0 && r == 2)  { hasBuilding = true; buildingType = HexBuildingType.HouseVilla;     buildingAnchor = new Vector2Int(q, r); buildingFootprint = 1; isBuildingAnchor = true; buildingDir = 2; terrainProp = HexTerrainProp.RuinedBuilding; hasBoulder = false; }
            }

            // Apply persistent Natural Disaster, Spreading Lava, Artillery, Underground Tunnel, Roads, Bridges & Player Cover!
            bool hasTunnelMound = false;
            int roadTier = 0;
            bool hasBridge = false;
            if (Mutations.TryGetValue(new Vector2Int(q, r), out HexTileMutation mut))
            {
                elevation = Mathf.Clamp(elevation + mut.ElevationDelta, -8, 20);
                if (mut.HasBiomeOverride) biome = mut.BiomeOverride;
                if (mut.StripProps)
                {
                    hasForest = false;
                    hasBoulder = false;
                    hasBuilding = false;
                    buildingType = HexBuildingType.None;
                    buildingFootprint = 0;
                    isBuildingAnchor = false;
                    coverType = DeployableCoverType.None;
                    terrainProp = HexTerrainProp.None;
                }
                if (mut.HasCoverOverride && mut.CoverOverride != DeployableCoverType.None && !hasBuilding)
                {
                    hasForest = false;
                    hasBoulder = false;
                    coverType = mut.CoverOverride;
                    terrainProp = HexTerrainProp.DeployableCover;
                }
                hasTunnelMound = mut.HasTunnelMound;
                if (mut.HasRoadOverride) roadTier = mut.RoadTier;
                if (mut.HasBridgeOverride) hasBridge = mut.HasBridge;
            }

            // Apply live 4-Season terraforming (Winter freezes coastal water & lakes, drops snowline!)
            if (ActiveSeason == WorldSeason.Winter)
            {
                if (biome == HexBiome.Water) biome = HexBiome.FrozenIce;
                else if (biome == HexBiome.Lake) biome = HexBiome.FrozenLake;
                else if (biome == HexBiome.Highland && elevation >= 5) biome = HexBiome.SnowPeak;
                else if ((biome == HexBiome.Grass || biome == HexBiome.Meadow) && elevation >= 4 && !hasForest) biome = HexBiome.SnowPlains;

                if (coverType == DeployableCoverType.SandPile && (biome == HexBiome.SnowPeak || biome == HexBiome.SnowPlains))
                    coverType = DeployableCoverType.SnowPile;
            }
            else if (ActiveSeason == WorldSeason.Summer)
            {
                if (biome == HexBiome.SnowPeak && elevation < 13) biome = HexBiome.Highland;
                else if (biome == HexBiome.FrozenLake) biome = HexBiome.Lake;
            }

            bool hasObjective = false;
            bool canHostObj = biome != HexBiome.Water && biome != HexBiome.DeepOcean && biome != HexBiome.Lake &&
                              biome != HexBiome.River && biome != HexBiome.CoralShallows &&
                              biome != HexBiome.Volcano && biome != HexBiome.LavaFlow && elevation <= 9 && terrainProp == HexTerrainProp.None;
            if (canHostObj)
            {
                int cq = FloorDiv(q, ChunkSize);
                int cr = FloorDiv(r, ChunkSize);
                int objQ = cq * ChunkSize + (int)(HashHex(seed, cq, cr, 911u) % ChunkSize);
                int objR = cr * ChunkSize + (int)(HashHex(seed, cq, cr, 977u) % ChunkSize);
                if (q == objQ && r == objR && ((cq + cr) & 1) == 0)
                    hasObjective = true;
            }

            var result = new HexTileData
            {
                Q = q,
                R = r,
                Elevation = elevation,
                Biome = biome,
                TerrainProp = terrainProp,
                HasForest = hasForest,
                HasBoulder = hasBoulder,
                HasBuilding = hasBuilding,
                BuildingType = buildingType,
                BuildingAnchorHex = buildingAnchor,
                BuildingDir = buildingDir,
                BuildingFootprintSize = buildingFootprint,
                IsBuildingAnchor = isBuildingAnchor,
                CoverType = coverType,
                HasObjective = hasObjective,
                HasTunnelMound = hasTunnelMound,
                IsRampPass = isRampPass,
                RoadTier = roadTier,
                HasNaturalPath = hasNaturalPath,
                RiverFlow = riverFlow,
                RiverFlowDir = riverFlowDir,
                IsFord = isFord,
                HasBridge = hasBridge,
                TreeVariant = (int)(HashHex(seed, q, r, 331u) % 3u)
            };
            if (_tileCache.Count > 24000) _tileCache.Clear();
            _tileCache[key] = result;
            return result;
        }
    }
}
