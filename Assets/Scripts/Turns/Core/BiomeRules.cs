using System;

namespace FactionCommand.Turns
{
    public enum BiomeCategory
    {
        Temperate = 0,
        Dry = 1,
        Wet = 2,
        Cold = 3,
        Highland = 4,
        Tropical = 5,
        Special = 6
    }

    public sealed class BiomeSpec
    {
        public int id;
        public string name;
        public BiomeCategory category;
        public ResourceKind resource;
        public float productionMultiplier = 1f;
        public float groundMoveCost = 1.0f;
        public float infantryMoveCost = 1.0f;
        public int sightBlockLevels;
        public int visionBonus;
        public int coverBonus;
        public bool blocksGround;
        public bool blocksHeavyVehicles;
        public bool navalPassable;
        public bool requiresIcebreakerForNaval;
        public bool navalHullHazard;
        public bool cracksUnderHeavyUnit;
        public bool heatHazard;
        public bool isDryBiome;
        public bool isDesertBiome;
        public bool isShadeOrWater;
        public bool isBuildable = true;
        public bool isLandingZone;
        public bool allowRandomRocksAndCover = true;
    }

    /// <summary>
    /// Authoritative biome &amp; terrain rule table covering all 38 FactionCommand biomes (Part B).
    /// Indices 0..13 preserve exact existing HexBiome enum values; 14..37 are append-only additions.
    /// </summary>
    public static class BiomeRules
    {
        // Existing HexBiome enum values (0..13 — NEVER renumber)
        public const int Water = 0;
        public const int Sand = 1;
        public const int Grass = 2;
        public const int Forest = 3;
        public const int Highland = 4;
        public const int SnowPeak = 5;
        public const int Ravine = 6;
        public const int SandDune = 7;
        public const int DeepOcean = 8;
        public const int Swamp = 9;
        public const int Badlands = 10;
        public const int Volcano = 11;
        public const int LavaFlow = 12;
        public const int FrozenIce = 13;

        // Appended Part B biomes (14..37)
        public const int Meadow = 14;
        public const int Hills = 15;
        public const int PineForest = 16;
        public const int Desert = 17;
        public const int Savanna = 18;
        public const int River = 19;
        public const int Lake = 20;
        public const int Marsh = 21;
        public const int CoastBeach = 22;
        public const int Mangrove = 23;
        public const int SnowPlains = 24;
        public const int Tundra = 25;
        public const int Taiga = 26;
        public const int Glacier = 27;
        public const int FrozenLake = 28;
        public const int Mountain = 29;
        public const int VolcanicSlope = 30;
        public const int Jungle = 31;
        public const int TropicalBeach = 32;
        public const int CoralShallows = 33;
        public const int Ruins = 34;
        public const int BattlefieldScar = 35;
        public const int CrystalField = 36;
        public const int Farmland = 37;

        public const int BiomeCount = 38;

        private static readonly BiomeSpec[] Specs = BuildSpecs();

        private static BiomeSpec[] BuildSpecs()
        {
            var s = new BiomeSpec[BiomeCount];
            BiomeSpec Add(int id, string name, BiomeCategory cat, ResourceKind res,
                float prodMul = 1f, float move = 1f, float infMove = -1f, int sightBlk = 0, int visBonus = 0, int cover = 0,
                bool blkGnd = false, bool blkHvy = false, bool nav = false, bool iceBrk = false, bool hullHaz = false,
                bool crack = false, bool heat = false, bool dry = false, bool desert = false, bool shade = false,
                bool buildable = true, bool lz = false, bool props = true)
            {
                return s[id] = new BiomeSpec
                {
                    id = id, name = name, category = cat, resource = res,
                    productionMultiplier = prodMul,
                    groundMoveCost = move,
                    infantryMoveCost = infMove > 0f ? infMove : move,
                    sightBlockLevels = sightBlk,
                    visionBonus = visBonus,
                    coverBonus = cover,
                    blocksGround = blkGnd,
                    blocksHeavyVehicles = blkHvy,
                    navalPassable = nav,
                    requiresIcebreakerForNaval = iceBrk,
                    navalHullHazard = hullHaz,
                    cracksUnderHeavyUnit = crack,
                    heatHazard = heat,
                    isDryBiome = dry,
                    isDesertBiome = desert,
                    isShadeOrWater = shade,
                    isBuildable = buildable,
                    isLandingZone = lz,
                    allowRandomRocksAndCover = props
                };
            }

            // 0..13 (Existing)
            Add(Water,     "COASTAL WATER",  BiomeCategory.Wet,       ResourceKind.None,       1f, 1.0f, -1f, 0, 0, 0, blkGnd: true, nav: true, shade: true, buildable: false, props: false);
            Add(Sand,      "DESERT SAND",    BiomeCategory.Dry,       ResourceKind.Production, 1f, 1.0f, -1f, 0, 0, 0, dry: true, desert: true, lz: true);
            Add(Grass,     "GRASSLAND",      BiomeCategory.Temperate, ResourceKind.Production, 1f, 1.0f);
            Add(Forest,    "DECIDUOUS FOREST", BiomeCategory.Temperate, ResourceKind.Wood,    1f, 1.15f, -1f, sightBlk: 1, cover: 1, shade: true);
            Add(Highland,  "ROCKY HIGHLAND", BiomeCategory.Highland,  ResourceKind.Stone,      1f, 1.15f, -1f, 0, visBonus: 1);
            Add(SnowPeak,  "SNOW PEAK",      BiomeCategory.Highland,  ResourceKind.Stone,      1f, 1.35f, -1f, 0, visBonus: 2);
            Add(Ravine,    "CANYON RAVINE",  BiomeCategory.Dry,       ResourceKind.Stone,      1f, 1.15f, -1f, 0, 0, 0, dry: true, props: false);
            Add(SandDune,  "SAND DUNES",     BiomeCategory.Dry,       ResourceKind.None,       1f, 1.35f, -1f, sightBlk: 1, cover: 1, dry: true, desert: true);
            Add(DeepOcean, "DEEP OCEAN",     BiomeCategory.Wet,       ResourceKind.None,       1f, 1.0f, -1f, 0, 0, 0, blkGnd: true, nav: true, shade: true, buildable: false, props: false);
            Add(Swamp,     "SWAMP",          BiomeCategory.Wet,       ResourceKind.Wood,       0.5f, 1.65f, 1.45f, sightBlk: 1, cover: 1, blkHvy: false, shade: true);
            Add(Badlands,  "BADLANDS",       BiomeCategory.Dry,       ResourceKind.Stone,      1f, 1.15f, 1.35f, 0, 0, 0, dry: true);
            Add(Volcano,   "VOLCANO CRATER", BiomeCategory.Highland,  ResourceKind.None,       1f, 99f, -1f, 0, 0, 0, blkGnd: true, heat: true, buildable: false, props: false);
            Add(LavaFlow,  "LAVA FLOW",      BiomeCategory.Highland,  ResourceKind.None,       1f, 99f, -1f, 0, 0, 0, blkGnd: true, heat: true, buildable: false, props: false);
            Add(FrozenIce, "FROZEN ICE",     BiomeCategory.Cold,      ResourceKind.None,       1f, 1.10f, -1f, 0, 0, 0, iceBrk: true, crack: false, buildable: false, props: false);

            // 14..37 (Part B additions)
            Add(Meadow,        "MEADOW",            BiomeCategory.Temperate, ResourceKind.Production, 1.25f, 1.0f);
            Add(Hills,         "ROLLING HILLS",     BiomeCategory.Temperate, ResourceKind.Stone,      1f,    1.10f, -1f, 0, visBonus: 1);
            Add(PineForest,    "PINE FOREST",       BiomeCategory.Temperate, ResourceKind.Wood,       1f,    1.30f, -1f, sightBlk: 2, cover: 2, shade: true);
            Add(Desert,        "ARID DESERT",       BiomeCategory.Dry,       ResourceKind.None,       1f,    0.95f, -1f, 0, 0, 0, dry: true, desert: true);
            Add(Savanna,       "SAVANNA",           BiomeCategory.Dry,       ResourceKind.Production, 1f,    0.95f, -1f, 0, 0, 0, dry: true);
            Add(River,         "FLOWING RIVER",     BiomeCategory.Wet,       ResourceKind.None,       1f,    1.0f,  -1f, 0, 0, 0, blkGnd: true, nav: true, shade: true, buildable: false, props: false);
            Add(Lake,          "INLAND LAKE",       BiomeCategory.Wet,       ResourceKind.None,       1f,    1.0f,  -1f, 0, 0, 0, blkGnd: true, nav: true, shade: true, buildable: false, props: false);
            Add(Marsh,         "WET MARSH",         BiomeCategory.Wet,       ResourceKind.None,       1f,    1.30f, -1f, 0, 0, 1, shade: true);
            Add(CoastBeach,    "COASTAL BEACH",     BiomeCategory.Wet,       ResourceKind.Production, 1f,    1.05f, -1f, 0, 0, 0, shade: true, lz: true);
            Add(Mangrove,      "MANGROVE THICKET",  BiomeCategory.Wet,       ResourceKind.Wood,       1f,    1.55f, 1.35f, sightBlk: 1, cover: 2, blkHvy: true, nav: false, shade: true, buildable: false);
            Add(SnowPlains,    "SNOW PLAINS",       BiomeCategory.Cold,      ResourceKind.Production, 0.5f,  1.15f);
            Add(Tundra,        "FROZEN TUNDRA",     BiomeCategory.Cold,      ResourceKind.Stone,      1f,    1.20f);
            Add(Taiga,         "FROSTED TAIGA",     BiomeCategory.Cold,      ResourceKind.Wood,       1f,    1.25f, -1f, sightBlk: 1, cover: 2, shade: true);
            Add(Glacier,       "GLACIER ICE FIELD", BiomeCategory.Cold,      ResourceKind.None,       1f,    1.35f, -1f, 0, 0, 0, iceBrk: true, crack: false, buildable: false);
            Add(FrozenLake,    "FROZEN LAKE",       BiomeCategory.Cold,      ResourceKind.None,       1f,    1.05f, -1f, 0, 0, 0, crack: true, buildable: false, props: false);
            Add(Mountain,      "STEEP MOUNTAIN",    BiomeCategory.Highland,  ResourceKind.Stone,      1f,    1.45f, -1f, 0, visBonus: 2);
            Add(VolcanicSlope, "VOLCANIC SLOPE",    BiomeCategory.Highland,  ResourceKind.Stone,      1f,    1.30f, -1f, 0, visBonus: 1, heat: true, dry: true);
            Add(Jungle,        "TROPICAL JUNGLE",   BiomeCategory.Tropical,  ResourceKind.Wood,       1f,    1.45f, -1f, sightBlk: 2, cover: 2, shade: true);
            Add(TropicalBeach, "TROPICAL BEACH",    BiomeCategory.Tropical,  ResourceKind.Production, 1f,    1.0f,  -1f, 0, 0, 0, shade: true, lz: true);
            Add(CoralShallows, "CORAL SHALLOWS",    BiomeCategory.Tropical,  ResourceKind.None,       1f,    1.0f,  -1f, 0, 0, 0, blkGnd: true, nav: true, hullHaz: true, shade: true, buildable: false, props: false);
            Add(Ruins,         "ANCIENT RUINS",     BiomeCategory.Special,   ResourceKind.None,       1f,    1.15f, -1f, sightBlk: 1, cover: 2, props: false);
            Add(BattlefieldScar, "BATTLEFIELD SCAR",BiomeCategory.Special,   ResourceKind.None,       1f,    1.25f, -1f, 0, 0, 1, dry: true, props: false);
            Add(CrystalField,  "CRYSTAL FIELD",     BiomeCategory.Special,   ResourceKind.Gold,       1f,    1.10f);
            Add(Farmland,      "FERTILE FARMLAND",  BiomeCategory.Special,   ResourceKind.Production, 2.0f,  0.95f, -1f, 0, 0, 0, props: false);
            return s;
        }

        public static BiomeSpec GetSpec(int biomeId)
        {
            if (biomeId >= 0 && biomeId < Specs.Length && Specs[biomeId] != null) return Specs[biomeId];
            return Specs[Grass];
        }

        public static ResourceKind ResourceForBiome(int biomeId, bool hasForest, float goldRoll, float goldChance = 0.07f)
        {
            if (hasForest) return ResourceKind.Wood;
            if (biomeId == CrystalField) return ResourceKind.Gold;
            BiomeSpec spec = GetSpec(biomeId);
            if (spec.resource == ResourceKind.Stone)
                return goldRoll < goldChance ? ResourceKind.Gold : ResourceKind.Stone;
            return spec.resource;
        }

        public static bool IsBridgeableSite(int biomeId) => biomeId == River || biomeId == Ravine;
    }
}
