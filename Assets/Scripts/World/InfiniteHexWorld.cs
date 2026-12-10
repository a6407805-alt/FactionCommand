using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using FactionCommand.Core;
using FactionCommand.Factions;
using FactionCommand.Turns;
using FactionCommand.Units;

namespace FactionCommand.World
{
    /// <summary>
    /// Streams an infinite Minecraft-seeded Heroscape-style 3D hex world (using Blender-sculpted FBX tiles & props)
    /// and manages the 4-slot hex architecture:
    ///   Slot 1: Base Hex Tile (Grass/Sand/Water/Rock/Snow)
    ///   Slot 2: 3D Terrain / Cover Prop (PineForest/Boulder/RuinedBuilding)
    ///   Slot 3: Multi-Domain Animated Units (Ground / Air / Space + variable hex footprints)
    ///   Slot 4: Tactical Overlays (Objectives, Hex Hover Cursor, Selection Rings)
    /// </summary>
    public class InfiniteHexWorld : MonoBehaviour
    {
        public static InfiniteHexWorld Instance { get; private set; }
        /// <summary>The team this machine commands (0 offline; your lobby slot in multiplayer). Set by SimultaneousTurnManager.</summary>
        public static int LocalTeamId = 0;

        public string ActiveSeedText { get; private set; } = "REACH-2552";
        public long ActiveSeed { get; private set; }
        public WorldBiomePreset ActivePreset { get; private set; } = WorldBiomePreset.Balanced;
        public bool IsWorldActive { get; private set; }
        public int LoadedChunkCount => _chunks.Count;
        public HexTileData HoveredTile { get; private set; }
        public bool HasHoveredTile { get; private set; }
        public HexTileData SelectedTile { get; private set; }
        public bool HasSelectedTile { get; private set; }

        public readonly HexOccupancyGrid Occupancy = new HexOccupancyGrid();
        public readonly List<TacticalUnitController> Units = new List<TacticalUnitController>();
        public readonly List<TacticalUnitController> SelectedUnits = new List<TacticalUnitController>();
        public TacticalUnitController SelectedUnit { get; private set; }
        public string LastActionFeedback { get; private set; } = "Click a unit to select, drag to box-select, right-click to move/attack, F1-F5 camera layers.";
        public BattlefieldCameraLayer ActiveCameraLayer { get; private set; } = BattlefieldCameraLayer.Ground;

        public event Action<HexTileData> OnHoveredTileChanged;
        public event Action<HexTileData> OnTileClicked;
        public event Action<TacticalUnitController, string> OnUnitSelectionOrFeedbackChanged;
        public event Action<BattlefieldCameraLayer> OnCameraLayerChanged;

        private const int StreamRadiusChunks = 5; // Expanded 11x11 chunk preload around focus (Parts A5 & C4)
        private const int MaxChunksPerFrame = 6;
        private const int MaxSeasonRebuildsPerFrame = 2; // Smooth staggered chunk rebuilds on season shifts (zero Ready freeze!)

        private Transform _chunksRoot;
        private Transform _unitsRoot;
        private Transform _hoverRing;
        private Transform _selectedTileRing;
        private LineRenderer _pathPreviewLine;
        private Material _matPathPreviewNormal;
        private Material _matPathPreviewBonus;
        private Material[] _chunkMaterials;
        private Color[] _defaultChunkTints;
        private float _riverFlowUvOffset;
        private WeatherAndWindSystem _weather;
        private HexFogOfWarSystem _fog;
        private NaturalDisasterSystem _disasters;
        private ArtilleryStrikeSystem _artillery;
        private int _artilleryBarrageCount;
        private OrbitalLayerSystem _orbital;
        private UndergroundXRaySystem _xray;
        private InfantryThirdPersonAimSystem _ots;
        private SimultaneousTurnManager _turns;
        private MatchEconomyAndVictorySystem _economy;
        private BaseBuildingSystem _bases;
        public int MatchPointsBudget { get; set; } = 1000;
        public string PlayerFactionName { get; set; } = "Vanguard Coalition";
        public string EnemyFactionName { get; set; } = "Obsidian Directorate";
        private int _nextUnitId = 1;
        private bool _fogDirty;
        private readonly Dictionary<Vector2Int, GameObject> _chunks = new Dictionary<Vector2Int, GameObject>();
        private readonly Queue<Vector2Int> _buildQueue = new Queue<Vector2Int>();
        private readonly HashSet<Vector2Int> _queuedSet = new HashSet<Vector2Int>();
        private readonly Queue<Vector2Int> _rebuildQueue = new Queue<Vector2Int>();
        private readonly HashSet<Vector2Int> _rebuildQueuedSet = new HashSet<Vector2Int>();

        private Vector2Int _lastCenterChunk = new Vector2Int(int.MinValue, int.MinValue);
        private Vector2Int _lastHoveredHex = new Vector2Int(int.MinValue, int.MinValue);
        private Vector2 _lastHoverMousePos = new Vector2(float.NaN, float.NaN);
        private Vector3 _lastHoverCamPos = new Vector3(float.NaN, float.NaN, float.NaN);
        private Vector3 _streamFocus;

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(gameObject);
                return;
            }
            Instance = this;
        }

        private void EnsureInitialized()
        {
            if (_chunksRoot != null) return;
            _chunksRoot = new GameObject("InfiniteHexChunks").transform;
            _chunksRoot.SetParent(transform, false);

            _unitsRoot = new GameObject("TacticalUnits").transform;
            _unitsRoot.SetParent(transform, false);

            _chunkMaterials = new Material[HexChunkBuilder.SubmeshCount];
            _chunkMaterials[HexChunkBuilder.MatWater]      = FactionCommandPalette.CreateUrpLitTextured("HexWater",      FactionCommandPalette.HexWater,      "HexTextures/Tex_WaterRipples_Albedo", "HexTextures/Tex_WaterRipples_Normal", 0.04f, 0.38f, 1.65f, 1.85f);
            _chunkMaterials[HexChunkBuilder.MatSandTop]    = FactionCommandPalette.CreateUrpLitTextured("HexSandTop",    FactionCommandPalette.IvoryLight,    "HexTextures/Tex_SandCarved_Albedo",   "HexTextures/Tex_SandCarved_Normal",   0.02f, 0.20f, 1.10f, 1.1f);
            _chunkMaterials[HexChunkBuilder.MatSandWall]   = FactionCommandPalette.CreateUrpLitTextured("HexSandWall",   FactionCommandPalette.HexSandTop,    "HexTextures/Tex_SandCarved_Albedo",   "HexTextures/Tex_SandCarved_Normal",   0.04f, 0.16f, 0.90f, 1.1f);
            _chunkMaterials[HexChunkBuilder.MatGrassTop]   = FactionCommandPalette.CreateUrpLitTextured("HexGrassTop",   FactionCommandPalette.IvoryLight,    "HexTextures/Tex_GrassFlock_Albedo",   "HexTextures/Tex_GrassFlock_Normal",   0.01f, 0.14f, 1.25f, 1.3f);
            _chunkMaterials[HexChunkBuilder.MatEarthWall]  = FactionCommandPalette.CreateUrpLitTextured("HexEarthWall",  FactionCommandPalette.IvoryLight,    "HexTextures/Tex_EarthCliff_Albedo",   "HexTextures/Tex_EarthCliff_Normal",   0.02f, 0.12f, 1.15f, 1.2f);
            _chunkMaterials[HexChunkBuilder.MatRockTop]    = FactionCommandPalette.CreateUrpLitTextured("HexRockTop",    FactionCommandPalette.IvoryLight,    "HexTextures/Tex_RockSlate_Albedo",    "HexTextures/Tex_RockSlate_Normal",    0.08f, 0.28f, 1.30f, 1.1f);
            _chunkMaterials[HexChunkBuilder.MatRockWall]   = FactionCommandPalette.CreateUrpLitTextured("HexRockWall",   FactionCommandPalette.HexRockTop,    "HexTextures/Tex_RockSlate_Albedo",    "HexTextures/Tex_RockSlate_Normal",    0.10f, 0.22f, 1.10f, 1.1f);
            _chunkMaterials[HexChunkBuilder.MatSnowTop]    = FactionCommandPalette.CreateUrpLit("HexSnowTop", FactionCommandPalette.HexSnowTop, 0.04f, 0.50f);
            _chunkMaterials[HexChunkBuilder.MatTreeTrunk]  = FactionCommandPalette.CreateUrpLitTextured("HexTreeTrunk",  FactionCommandPalette.HexTreeTrunk,  "HexTextures/Tex_EarthCliff_Albedo",   "HexTextures/Tex_EarthCliff_Normal",   0.02f, 0.12f, 0.90f, 1.6f);
            _chunkMaterials[HexChunkBuilder.MatPineDark]   = FactionCommandPalette.CreateUrpLitTextured("HexPineDark",   FactionCommandPalette.HexPineLight,  "HexTextures/Tex_PineFlock_Albedo",    "HexTextures/Tex_PineFlock_Normal",    0.01f, 0.16f, 1.35f, 1.6f);
            _chunkMaterials[HexChunkBuilder.MatPineLight]  = FactionCommandPalette.CreateUrpLitTextured("HexPineLight",  FactionCommandPalette.IvoryLight,    "HexTextures/Tex_PineFlock_Albedo",    "HexTextures/Tex_PineFlock_Normal",    0.01f, 0.20f, 1.35f, 1.6f);
            _chunkMaterials[HexChunkBuilder.MatForestBase]  = FactionCommandPalette.CreateUrpLit("HexForestBase", FactionCommandPalette.HexForestBase, 0.18f, 0.38f);
            _chunkMaterials[HexChunkBuilder.MatObjective]   = FactionCommandPalette.CreateUrpLit("HexObjective",  FactionCommandPalette.TacticalTeal,  0.10f, 0.50f, FactionCommandPalette.TacticalTeal * 1.9f);
            _chunkMaterials[HexChunkBuilder.MatRavineFloor] = FactionCommandPalette.CreateUrpLitTextured("HexRavineFloor", FactionCommandPalette.HexRavineFloor, "HexTextures/Tex_SandCarved_Albedo", "HexTextures/Tex_SandCarved_Normal",  0.06f, 0.22f, 1.30f, 1.2f);
            _chunkMaterials[HexChunkBuilder.MatRavineWall]  = FactionCommandPalette.CreateUrpLitTextured("HexRavineWall",  FactionCommandPalette.HexRavineWall,  "HexTextures/Tex_EarthCliff_Albedo", "HexTextures/Tex_EarthCliff_Normal",  0.06f, 0.24f, 1.25f, 1.2f);
            _chunkMaterials[HexChunkBuilder.MatDuneTop]     = FactionCommandPalette.CreateUrpLitTextured("HexDuneTop",     FactionCommandPalette.HexDuneGold,    "HexTextures/Tex_SandCarved_Albedo", "HexTextures/Tex_SandCarved_Normal", 0.03f, 0.24f, 1.25f, 1.3f);
            _chunkMaterials[HexChunkBuilder.MatDeepOcean]   = FactionCommandPalette.CreateUrpLitTextured("HexDeepOcean",   FactionCommandPalette.HexDeepOcean,   "HexTextures/Tex_WaterRipples_Albedo", "HexTextures/Tex_WaterRipples_Normal", 0.05f, 0.40f, 1.50f, 1.65f);
            _chunkMaterials[HexChunkBuilder.MatSwampTop]    = FactionCommandPalette.CreateUrpLitTextured("HexSwampTop",    FactionCommandPalette.HexSwampTop,    "HexTextures/Tex_GrassFlock_Albedo", "HexTextures/Tex_GrassFlock_Normal", 0.06f, 0.42f, 1.15f, 1.3f);
            _chunkMaterials[HexChunkBuilder.MatBadlandsTop] = FactionCommandPalette.CreateUrpLitTextured("HexBadlandsTop", FactionCommandPalette.HexBadlandsTop, "HexTextures/Tex_RockSlate_Albedo",  "HexTextures/Tex_RockSlate_Normal",  0.04f, 0.18f, 1.25f, 1.2f);
            _chunkMaterials[HexChunkBuilder.MatVolcanoRock] = FactionCommandPalette.CreateUrpLitTextured("HexVolcanoRock", FactionCommandPalette.HexVolcanoRock, "HexTextures/Tex_RockSlate_Albedo",  "HexTextures/Tex_RockSlate_Normal",  0.14f, 0.24f, 1.40f, 1.2f);
            _chunkMaterials[HexChunkBuilder.MatLavaGlow]    = FactionCommandPalette.CreateUrpLit("HexLavaGlow",   FactionCommandPalette.HexLavaGlow,   0.08f, 0.40f, FactionCommandPalette.HexLavaGlow * 2.5f);
            _chunkMaterials[HexChunkBuilder.MatFrozenIce]   = FactionCommandPalette.CreateUrpLitTextured("HexFrozenIce",   FactionCommandPalette.HexFrozenIce,   "HexTextures/Tex_WaterRipples_Albedo", "HexTextures/Tex_WaterRipples_Normal", 0.06f, 0.55f, 0.90f, 1.2f);
            _chunkMaterials[HexChunkBuilder.MatTunnelEarth]  = FactionCommandPalette.CreateUrpLitTextured("HexTunnelEarth",  FactionCommandPalette.HexTunnelEarth,  "HexTextures/Tex_EarthCliff_Albedo", "HexTextures/Tex_EarthCliff_Normal", 0.02f, 0.10f, 1.20f, 1.4f);
            _chunkMaterials[HexChunkBuilder.MatConcrete]     = FactionCommandPalette.CreateUrpLit("BldConcrete",     FactionCommandPalette.BldConcrete,     0.08f, 0.30f);
            _chunkMaterials[HexChunkBuilder.MatSteelDark]    = FactionCommandPalette.CreateUrpLit("BldSteelDark",    FactionCommandPalette.BldSteelDark,    0.58f, 0.48f);
            _chunkMaterials[HexChunkBuilder.MatBrickRed]     = FactionCommandPalette.CreateUrpLit("BldBrickRed",     FactionCommandPalette.BldBrickRed,     0.05f, 0.22f);
            _chunkMaterials[HexChunkBuilder.MatSandbagTan]   = FactionCommandPalette.CreateUrpLit("CoverSandbagTan", FactionCommandPalette.CoverSandbagTan, 0.02f, 0.16f);
            _chunkMaterials[HexChunkBuilder.MatTimberLog]    = FactionCommandPalette.CreateUrpLit("CoverTimberLog",  FactionCommandPalette.CoverTimberLog,  0.02f, 0.16f);
            _chunkMaterials[HexChunkBuilder.MatWindowGlow]   = FactionCommandPalette.CreateUrpLit("BldWindowGlow",           FactionCommandPalette.BldWindowGlow,   0.10f, 0.55f, FactionCommandPalette.BldWindowGlow * 2.2f);
            _chunkMaterials[HexChunkBuilder.MatHazardYellow] = FactionCommandPalette.CreateUrpLit("BldHazardYellow",         FactionCommandPalette.BldHazardYellow, 0.22f, 0.42f);
            _chunkMaterials[HexChunkBuilder.MatMeadowTop]    = FactionCommandPalette.CreateUrpLitTextured("HexMeadowTop",    FactionCommandPalette.HexMeadowTop,    "HexTextures/Tex_GrassFlock_Albedo",   "HexTextures/Tex_GrassFlock_Normal",   0.01f, 0.16f, 1.2f, 1.3f);
            _chunkMaterials[HexChunkBuilder.MatHillsTop]     = FactionCommandPalette.CreateUrpLitTextured("HexHillsTop",     FactionCommandPalette.HexHillsTop,     "HexTextures/Tex_GrassFlock_Albedo",   "HexTextures/Tex_GrassFlock_Normal",   0.02f, 0.16f, 1.2f, 1.2f);
            _chunkMaterials[HexChunkBuilder.MatPineForestTop]= FactionCommandPalette.CreateUrpLitTextured("HexPineForestTop",FactionCommandPalette.HexPineForestTop,"HexTextures/Tex_PineFlock_Albedo",    "HexTextures/Tex_PineFlock_Normal",    0.01f, 0.15f, 1.3f, 1.4f);
            _chunkMaterials[HexChunkBuilder.MatDesertTop]    = FactionCommandPalette.CreateUrpLitTextured("HexDesertTop",    FactionCommandPalette.HexDesertTop,    "HexTextures/Tex_SandCarved_Albedo",   "HexTextures/Tex_SandCarved_Normal",   0.01f, 0.16f, 1.0f, 1.1f);
            _chunkMaterials[HexChunkBuilder.MatSavannaTop]   = FactionCommandPalette.CreateUrpLitTextured("HexSavannaTop",   FactionCommandPalette.HexSavannaTop,   "HexTextures/Tex_GrassFlock_Albedo",   "HexTextures/Tex_GrassFlock_Normal",   0.01f, 0.14f, 1.1f, 1.2f);
            _chunkMaterials[HexChunkBuilder.MatRiverWater]   = FactionCommandPalette.CreateUrpLitTextured("HexRiverWater",   FactionCommandPalette.HexRiverWater,   "HexTextures/Tex_WaterRipples_Albedo", "HexTextures/Tex_WaterRipples_Normal", 0.04f, 0.36f, 1.65f, 1.85f);
            _chunkMaterials[HexChunkBuilder.MatLakeWater]    = FactionCommandPalette.CreateUrpLitTextured("HexLakeWater",    FactionCommandPalette.HexLakeWater,    "HexTextures/Tex_WaterRipples_Albedo", "HexTextures/Tex_WaterRipples_Normal", 0.04f, 0.38f, 1.60f, 1.80f);
            _chunkMaterials[HexChunkBuilder.MatMarshTop]     = FactionCommandPalette.CreateUrpLitTextured("HexMarshTop",     FactionCommandPalette.HexMarshTop,     "HexTextures/Tex_GrassFlock_Albedo",   "HexTextures/Tex_GrassFlock_Normal",   0.04f, 0.35f, 1.1f, 1.3f);
            _chunkMaterials[HexChunkBuilder.MatCoastBeach]   = FactionCommandPalette.CreateUrpLitTextured("HexCoastBeach",   FactionCommandPalette.HexCoastBeach,   "HexTextures/Tex_SandCarved_Albedo",   "HexTextures/Tex_SandCarved_Normal",   0.02f, 0.22f, 1.0f, 1.1f);
            _chunkMaterials[HexChunkBuilder.MatMangroveTop]  = FactionCommandPalette.CreateUrpLitTextured("HexMangroveTop",  FactionCommandPalette.HexMangroveTop,  "HexTextures/Tex_GrassFlock_Albedo",   "HexTextures/Tex_GrassFlock_Normal",   0.04f, 0.32f, 1.2f, 1.3f);
            _chunkMaterials[HexChunkBuilder.MatSnowPlains]   = FactionCommandPalette.CreateUrpLit("HexSnowPlains",   FactionCommandPalette.HexSnowPlains,   0.02f, 0.48f);
            _chunkMaterials[HexChunkBuilder.MatTundraTop]    = FactionCommandPalette.CreateUrpLitTextured("HexTundraTop",    FactionCommandPalette.HexTundraTop,    "HexTextures/Tex_RockSlate_Albedo",    "HexTextures/Tex_RockSlate_Normal",    0.04f, 0.22f, 1.1f, 1.1f);
            _chunkMaterials[HexChunkBuilder.MatTaigaTop]     = FactionCommandPalette.CreateUrpLitTextured("HexTaigaTop",     FactionCommandPalette.HexTaigaTop,     "HexTextures/Tex_PineFlock_Albedo",    "HexTextures/Tex_PineFlock_Normal",    0.02f, 0.28f, 1.2f, 1.4f);
            _chunkMaterials[HexChunkBuilder.MatGlacierIce]   = FactionCommandPalette.CreateUrpLitTextured("HexGlacierIce",   FactionCommandPalette.HexGlacierIce,   "HexTextures/Tex_WaterRipples_Albedo", "HexTextures/Tex_WaterRipples_Normal", 0.08f, 0.60f, 0.90f, 1.1f);
            _chunkMaterials[HexChunkBuilder.MatFrozenLake]   = FactionCommandPalette.CreateUrpLitTextured("HexFrozenLake",   FactionCommandPalette.HexFrozenLake,   "HexTextures/Tex_WaterRipples_Albedo", "HexTextures/Tex_WaterRipples_Normal", 0.06f, 0.56f, 0.85f, 1.1f);
            _chunkMaterials[HexChunkBuilder.MatMountainTop]  = FactionCommandPalette.CreateUrpLitTextured("HexMountainTop",  FactionCommandPalette.HexMountainTop,  "HexTextures/Tex_RockSlate_Albedo",    "HexTextures/Tex_RockSlate_Normal",    0.10f, 0.25f, 1.35f, 1.1f);
            _chunkMaterials[HexChunkBuilder.MatVolcanicSlope]= FactionCommandPalette.CreateUrpLitTextured("HexVolcSlope",    FactionCommandPalette.HexVolcanicSlope,"HexTextures/Tex_RockSlate_Albedo",    "HexTextures/Tex_RockSlate_Normal",    0.12f, 0.20f, 1.35f, 1.2f);
            _chunkMaterials[HexChunkBuilder.MatJungleTop]    = FactionCommandPalette.CreateUrpLitTextured("HexJungleTop",    FactionCommandPalette.HexJungleTop,    "HexTextures/Tex_PineFlock_Albedo",    "HexTextures/Tex_PineFlock_Normal",    0.02f, 0.24f, 1.35f, 1.5f);
            _chunkMaterials[HexChunkBuilder.MatTropicalBeach]= FactionCommandPalette.CreateUrpLitTextured("HexTropBeach",    FactionCommandPalette.HexTropicalBeach,"HexTextures/Tex_SandCarved_Albedo",   "HexTextures/Tex_SandCarved_Normal",   0.02f, 0.22f, 0.9f, 1.1f);
            _chunkMaterials[HexChunkBuilder.MatCoralShallows]= FactionCommandPalette.CreateUrpLitTextured("HexCoralShallows",FactionCommandPalette.HexCoralShallows,"HexTextures/Tex_WaterRipples_Albedo", "HexTextures/Tex_WaterRipples_Normal", 0.04f, 0.36f, 1.50f, 1.65f);
            _chunkMaterials[HexChunkBuilder.MatRuinsTop]     = FactionCommandPalette.CreateUrpLitTextured("HexRuinsTop",     FactionCommandPalette.HexRuinsTop,     "HexTextures/Tex_RockSlate_Albedo",    "HexTextures/Tex_RockSlate_Normal",    0.05f, 0.20f, 1.2f, 1.2f);
            _chunkMaterials[HexChunkBuilder.MatBattleScar]   = FactionCommandPalette.CreateUrpLitTextured("HexBattleScar",   FactionCommandPalette.HexBattleScar,   "HexTextures/Tex_EarthCliff_Albedo",   "HexTextures/Tex_EarthCliff_Normal",   0.04f, 0.12f, 1.3f, 1.3f);
            _chunkMaterials[HexChunkBuilder.MatCrystalTop]   = FactionCommandPalette.CreateUrpLitTextured("HexCrystalTop",   FactionCommandPalette.HexCrystalTop,   "HexTextures/Tex_RockSlate_Albedo",    "HexTextures/Tex_RockSlate_Normal",    0.18f, 0.45f, 1.2f, 1.1f);
            _chunkMaterials[HexChunkBuilder.MatCrystalGlow]  = FactionCommandPalette.CreateUrpLit("HexCrystalGlow",  FactionCommandPalette.HexCrystalGlow,  0.25f, 0.72f, FactionCommandPalette.HexCrystalGlow * 0.90f);
            _chunkMaterials[HexChunkBuilder.MatFarmlandTop]  = FactionCommandPalette.CreateUrpLitTextured("HexFarmlandTop",  FactionCommandPalette.HexFarmlandTop,  "HexTextures/Tex_GrassFlock_Albedo",   "HexTextures/Tex_GrassFlock_Normal",   0.01f, 0.16f, 1.2f, 1.3f);
            _chunkMaterials[HexChunkBuilder.MatBridgeDeck]   = FactionCommandPalette.CreateUrpLit("HexBridgeDeck",   FactionCommandPalette.HexBridgeDeck,   0.08f, 0.24f);
            _chunkMaterials[HexChunkBuilder.MatNaturalPath]  = FactionCommandPalette.CreateUrpLitTextured("HexNaturalPath", FactionCommandPalette.HexNaturalPath, "HexTextures/Tex_SandCarved_Albedo", "HexTextures/Tex_SandCarved_Normal", 0.02f, 0.14f, 1.1f, 1.2f);

            _defaultChunkTints = new Color[_chunkMaterials.Length];
            for (int i = 0; i < _chunkMaterials.Length; i++)
                _defaultChunkTints[i] = _chunkMaterials[i] != null && _chunkMaterials[i].HasProperty("_BaseColor")
                    ? _chunkMaterials[i].GetColor("_BaseColor")
                    : FactionCommandPalette.IvoryLight;

            _weather = FindFirstObjectByType<WeatherAndWindSystem>();
            if (_weather == null) _weather = new GameObject("WeatherAndWindSystem").AddComponent<WeatherAndWindSystem>();

            _fog = FindFirstObjectByType<HexFogOfWarSystem>();
            if (_fog == null) _fog = new GameObject("HexFogOfWarSystem").AddComponent<HexFogOfWarSystem>();

            _disasters = FindFirstObjectByType<NaturalDisasterSystem>();
            if (_disasters == null) _disasters = new GameObject("NaturalDisasterSystem").AddComponent<NaturalDisasterSystem>();

            _artillery = FindFirstObjectByType<ArtilleryStrikeSystem>();
            if (_artillery == null) _artillery = new GameObject("ArtilleryStrikeSystem").AddComponent<ArtilleryStrikeSystem>();

            _orbital = FindFirstObjectByType<OrbitalLayerSystem>();
            if (_orbital == null) _orbital = new GameObject("OrbitalLayerSystem").AddComponent<OrbitalLayerSystem>();

            _xray = FindFirstObjectByType<UndergroundXRaySystem>();
            if (_xray == null) _xray = new GameObject("UndergroundXRaySystem").AddComponent<UndergroundXRaySystem>();

            _ots = FindFirstObjectByType<InfantryThirdPersonAimSystem>();
            if (_ots == null) _ots = new GameObject("InfantryThirdPersonAimSystem").AddComponent<InfantryThirdPersonAimSystem>();
            _ots.OnOtsFeedback += NotifyFeedback;

            _turns = FindFirstObjectByType<SimultaneousTurnManager>();
            if (_turns == null) _turns = new GameObject("SimultaneousTurnManager").AddComponent<SimultaneousTurnManager>();
            _turns.Initialize(this);

            _economy = FindFirstObjectByType<MatchEconomyAndVictorySystem>();
            if (_economy == null) _economy = new GameObject("MatchEconomyAndVictorySystem").AddComponent<MatchEconomyAndVictorySystem>();

            _bases = FindFirstObjectByType<BaseBuildingSystem>();
            if (_bases == null) _bases = new GameObject("BaseBuildingSystem").AddComponent<BaseBuildingSystem>();
            _bases.Bind(this);
            BaseBuildingSystem.BuildingModelOverride = TryCreateRosterBuildingVisual;

            BuildHoverCursor();
        }

        private GameObject TryCreateRosterBuildingVisual(BaseBuildingType type, int teamId, bool complete)
        {
            if (!complete) return null; // Keep procedural construction scaffold until finished
            BaseBuildingSpec spec = BaseBuildingRules.Spec(type);
            if (spec == null || string.IsNullOrEmpty(spec.fbxResourcePath)) return null;
            GameObject prefab = Resources.Load<GameObject>(spec.fbxResourcePath);
            if (prefab == null) return null;
            GameObject inst = Instantiate(prefab);
            inst.name = $"AAA_{type}";
            foreach (Collider c in inst.GetComponentsInChildren<Collider>(true)) Destroy(c);
            Material[] mats = new[]
            {
                _chunkMaterials[HexChunkBuilder.MatConcrete],
                _chunkMaterials[HexChunkBuilder.MatSteelDark],
                _chunkMaterials[HexChunkBuilder.MatBrickRed],
                _chunkMaterials[HexChunkBuilder.MatWindowGlow]
            };
            foreach (MeshRenderer mr in inst.GetComponentsInChildren<MeshRenderer>(true))
            {
                MeshFilter mf = mr.GetComponent<MeshFilter>();
                int sub = (mf != null && mf.sharedMesh != null) ? mf.sharedMesh.subMeshCount : mats.Length;
                var sm = new Material[Mathf.Max(1, sub)];
                for (int i = 0; i < sm.Length; i++) sm[i] = mats[Mathf.Clamp(i, 0, mats.Length - 1)];
                mr.sharedMaterials = sm;
            }
            return inst;
        }

        public void LoadWorld(string seedText, WorldBiomePreset preset)
        {
            EnsureInitialized();
            ClearChunks();

            ActiveSeedText = string.IsNullOrWhiteSpace(seedText) ? "REACH-2552" : seedText.Trim();
            ActiveSeed = HexMath.ParseSeed(ActiveSeedText);
            ActivePreset = preset;
            IsWorldActive = true;
            HasHoveredTile = false;
            HasSelectedTile = false;
            InvalidateHover();
            _streamFocus = Vector3.zero;
            _lastCenterChunk = new Vector2Int(int.MinValue, int.MinValue);

            HexMath.ClearMutations();
            HexMath.ConfigureFixedMap(ActiveSeed, ActivePreset, GameSettings.ActiveMapSize);
            // Predetermine starting Season deterministically from the seed (respecting theme presets)
            HexMath.ActiveSeason = DetermineSeedSeason(ActiveSeed, preset);
            ApplySeasonMaterials(HexMath.ActiveSeason);

            _chunksRoot.gameObject.SetActive(true);
            _unitsRoot.gameObject.SetActive(true);
            if (_hoverRing != null) _hoverRing.gameObject.SetActive(true);

            _weather?.InitializeForWorld(ActiveSeed, ActivePreset);
            _fog?.ResetForNewWorld();
            _disasters?.ResetForWorld();
            _artillery?.ResetForWorld();
            _artilleryBarrageCount = 0;
            _orbital?.InitializeForWorld(ActiveSeed);
            _xray?.InitializeForWorld(ActiveSeed, ActivePreset);

            UpdateStreamingCenter(Vector3.zero, immediateCoreRadius: 3);
            SpawnCombinedArmsShowcase();
            SetCameraLayer(BattlefieldCameraLayer.Ground);
            RefreshFogOfWar();
        }

        public void HideWorld()
        {
            IsWorldActive = false;
            HasSelectedTile = false;
            if (_chunksRoot != null) _chunksRoot.gameObject.SetActive(false);
            if (_unitsRoot != null) _unitsRoot.gameObject.SetActive(false);
            if (_hoverRing != null) _hoverRing.gameObject.SetActive(false);
            if (_selectedTileRing != null) _selectedTileRing.gameObject.SetActive(false);
            if (_pathPreviewLine != null) _pathPreviewLine.gameObject.SetActive(false);
            _weather?.Deactivate();
            _fog?.HideFog();
            _orbital?.Deactivate();
            _xray?.SetXRayActive(false);
            _ots?.ExitThirdPerson();
        }

        public void SetStreamingFocus(Vector3 worldFocus)
        {
            _streamFocus = worldFocus;
            _weather?.SetFocus(worldFocus);
            _orbital?.SetFocus(worldFocus);
            _xray?.SetFocus(worldFocus);
        }

        public bool IsFogEnabled => _fog == null || _fog.FogEnabled;
        public WeatherAndWindSystem Weather => _weather;
        public HexFogOfWarSystem Fog => _fog;
        public NaturalDisasterSystem Disasters => _disasters;
        public OrbitalLayerSystem Orbital => _orbital;
        public UndergroundXRaySystem XRay => _xray;
        public InfantryThirdPersonAimSystem OtsAim => _ots;
        public SimultaneousTurnManager Turns => _turns;
        public MatchEconomyAndVictorySystem Economy => _economy;
        public BaseBuildingSystem Bases => _bases;

        /// <summary>Building the player picked from the BUILD menu; the next map click places it (None = not placing).</summary>
        public BaseBuildingType PendingBuild { get; private set; } = BaseBuildingType.None;
        public bool PendingRoadLay { get; private set; }
        public bool PendingRoadRaid { get; private set; }

        public static bool IsBuilder(TacticalUnitController u)
            => u != null && u.Profile != null && (string.Equals(u.Profile.role, "Builder", StringComparison.OrdinalIgnoreCase)
                || u.Profile.roleTag == (int)UnitRoleTag.Builder);

        public static bool IsRoadLayer(TacticalUnitController u)
            => u != null && u.Profile != null && string.Equals(u.Profile.rosterId, "log_road_layer", StringComparison.OrdinalIgnoreCase);

        public static bool CanLayRoads(TacticalUnitController u) => IsBuilder(u) || IsRoadLayer(u);

        public static bool IsCombatEngineer(TacticalUnitController u)
            => u != null && u.Profile != null && (string.Equals(u.Profile.role, "CombatEngineer", StringComparison.OrdinalIgnoreCase)
                || u.Profile.roleTag == (int)UnitRoleTag.CombatEngineer);

        public static bool CanPlaceBuildings(TacticalUnitController u) => IsBuilder(u) || IsCombatEngineer(u);

        public void BeginRoadPlacement()
        {
            if (!CanLayRoads(SelectedUnit) || SelectedUnit.TeamId != LocalTeamId)
            { NotifyFeedback("Select a Builder or Road-Layer first."); return; }
            PendingBuild = BaseBuildingType.None;
            PendingRoadRaid = false;
            PendingRoadLay = true;
            NotifyFeedback($"LAY ROAD: click a hex on or adjacent to {SelectedUnit.DisplayName} (right-click / ESC cancels).");
        }

        public void BeginRoadRaid()
        {
            if (SelectedUnit == null || SelectedUnit.TeamId != LocalTeamId) return;
            PendingBuild = BaseBuildingType.None;
            PendingRoadLay = false;
            PendingRoadRaid = true;
            NotifyFeedback($"RAID ENEMY ROAD: click the adjacent enemy road hex (right-click / ESC cancels).");
        }

        public void BeginBuildPlacement(BaseBuildingType type)
        {
            PendingRoadLay = false;
            PendingRoadRaid = false;
            if (!CanPlaceBuildings(SelectedUnit) || SelectedUnit.TeamId != LocalTeamId)
            { NotifyFeedback("Select a Builder or Combat Engineer first."); return; }
            BaseBuildingSpec spec = BaseBuildingRules.Spec(type);
            if (spec != null && spec.requiresCombatEngineer && !IsCombatEngineer(SelectedUnit))
            { NotifyFeedback($"{spec.label} can only be built by a Combat Engineer."); return; }
            PendingBuild = type;
            NotifyFeedback($"PLACE {(spec != null ? spec.label : "BUILDING")}: click a hex on or next to {SelectedUnit.DisplayName} (right-click / ESC cancels).");
        }

        public void CancelBuildPlacement()
        {
            if (PendingBuild == BaseBuildingType.None && !PendingRoadLay && !PendingRoadRaid) return;
            PendingBuild = BaseBuildingType.None;
            PendingRoadLay = false;
            PendingRoadRaid = false;
            NotifyFeedback("Placement cancelled.");
        }

        /// <summary>Forces the next frame to re-sample the hovered hex (camera layer, world or seed changed).</summary>
        private void InvalidateHover()
        {
            _lastHoverMousePos = new Vector2(float.NaN, float.NaN);
            _lastHoverCamPos = new Vector3(float.NaN, float.NaN, float.NaN);
            _lastHoveredHex = new Vector2Int(int.MinValue, int.MinValue);
        }

        public void SetCameraLayer(BattlefieldCameraLayer layer)
        {
            ActiveCameraLayer = layer;
            InvalidateHover();
            bool xrayMode = (layer == BattlefieldCameraLayer.Underground);
            bool otsMode = (layer == BattlefieldCameraLayer.ThirdPerson);

            _weather?.SetCameraLayer(layer);
            _weather?.ReapplyVisuals();
            _orbital?.SetCameraLayer(layer);
            _xray?.SetXRayActive(xrayMode);

            if (xrayMode) ApplyXRayDimSurfaceMaterials();
            else RestoreSurfaceMaterialsForSeason(HexMath.ActiveSeason);

            if (otsMode)
            {
                // Any friendly unit can go 3rd person (ground, air, orbit); fall back to infantry, then any friendly unit.
                TacticalUnitController trooper = (SelectedUnit != null && SelectedUnit.TeamId == LocalTeamId && InfantryThirdPersonAimSystem.IsThirdPersonCapable(SelectedUnit))
                    ? SelectedUnit
                    : Units.Find(u => u != null && u.TeamId == LocalTeamId && u.Profile.unitClass == UnitClass.Infantry)
                      ?? Units.Find(u => u != null && u.TeamId == LocalTeamId && InfantryThirdPersonAimSystem.IsThirdPersonCapable(u));
                if (trooper != null)
                {
                    SelectUnit(trooper, $"3RD PERSON: {trooper.DisplayName.ToUpperInvariant()} — [RMB/WASD] AIM · [LMB] FIRE · [TAB] NEXT UNIT");
                    _ots?.EnterThirdPerson(trooper, this);
                }
                if (_hoverRing != null) _hoverRing.gameObject.SetActive(false);
            }
            else
            {
                _ots?.ExitThirdPerson();
                if (_hoverRing != null && IsWorldActive) _hoverRing.gameObject.SetActive(true);
                var backdrop = FindFirstObjectByType<FactionCommand.Menu.WarTableBackdrop>();
                backdrop?.SetBattleCameraLayer(layer);
            }

            // Enforce strict per-unit layer visibility across all 5 camera views:
            // Orbital units hidden outside [4] ORBITAL; burrowed Underground units hidden inside [4] ORBITAL!
            for (int i = 0; i < Units.Count; i++)
                if (Units[i] != null) Units[i].SetCameraLayerVisibility(layer);

            OnCameraLayerChanged?.Invoke(layer);
            if (HasHoveredTile) OnHoveredTileChanged?.Invoke(HoveredTile);
        }

        private void ApplyXRayDimSurfaceMaterials()
        {
            if (_chunkMaterials == null) return;
            Color dim = FactionCommandPalette.XRaySurfaceDim;
            for (int i = 0; i < _chunkMaterials.Length; i++)
            {
                if (i == HexChunkBuilder.MatLavaGlow || i == HexChunkBuilder.MatTunnelEarth || i == HexChunkBuilder.MatObjective)
                    continue;
                SetMatTint(_chunkMaterials[i], dim);
            }
        }

        private void RestoreSurfaceMaterialsForSeason(WorldSeason season)
        {
            if (_chunkMaterials == null || _chunkMaterials.Length < HexChunkBuilder.SubmeshCount) return;
            if (_defaultChunkTints != null)
            {
                for (int i = 0; i < _chunkMaterials.Length && i < _defaultChunkTints.Length; i++)
                    SetMatTint(_chunkMaterials[i], _defaultChunkTints[i]);
            }
            ApplySeasonMaterials(season);
        }

        public void CycleSeason()
        {
            WorldSeason next = (WorldSeason)(((int)HexMath.ActiveSeason + 1) % 4);
            SetSeason(next, applyWeatherShift: true);
        }

        public void SetSeason(WorldSeason season, bool applyWeatherShift)
        {
            HexMath.ActiveSeason = season;
            ApplySeasonMaterials(season);
            if (applyWeatherShift) _weather?.ApplySeasonWeatherShift(season);

            // Stagger chunk mesh + MeshCollider rebuilds across frames (closest to camera first) so Ready NEVER freezes!
            EnqueueStaggeredChunkRebuilds(_chunks.Keys);
            NotifyFeedback($"SEASON SHIFTED TO {season.ToString().ToUpperInvariant()} — Terrain, trees & water terraforming!");
        }

        private void EnqueueStaggeredChunkRebuilds(IEnumerable<Vector2Int> chunks)
        {
            if (chunks == null) return;
            _fog?.InvalidateHeightCache();
            Vector2Int focusHex = HexMath.WorldToHex(_streamFocus);
            Vector2Int focusChunk = new Vector2Int(HexMath.FloorDiv(focusHex.x, HexMath.ChunkSize), HexMath.FloorDiv(focusHex.y, HexMath.ChunkSize));
            var sorted = new List<Vector2Int>();
            foreach (Vector2Int cc in chunks)
            {
                if (_chunks.ContainsKey(cc) && _rebuildQueuedSet.Add(cc))
                    sorted.Add(cc);
            }
            sorted.Sort((a, b) =>
            {
                int da = (a.x - focusChunk.x) * (a.x - focusChunk.x) + (a.y - focusChunk.y) * (a.y - focusChunk.y);
                int db = (b.x - focusChunk.x) * (b.x - focusChunk.x) + (b.y - focusChunk.y) * (b.y - focusChunk.y);
                return da.CompareTo(db);
            });
            for (int i = 0; i < sorted.Count; i++)
                _rebuildQueue.Enqueue(sorted[i]);
        }

        public void TriggerNaturalDisaster()
        {
            _disasters?.TriggerNextDisaster(_streamFocus, this);
        }

        /// <summary>HUD ARTILLERY button: shells the hovered hex (or the camera focus) and terraforms on every impact.</summary>
        public void CallArtilleryStrike()
        {
            if (_artillery == null) return;
            Vector2Int target = HasHoveredTile ? new Vector2Int(HoveredTile.Q, HoveredTile.R) : HexMath.WorldToHex(_streamFocus);
            _artilleryBarrageCount++;
            NotifyFeedback($"ARTILLERY INBOUND ON HEX ({target.x}, {target.y})!");
            _artillery.CallBarrage(target, _artilleryBarrageCount, this, attackerTeam: 0);
        }

        /// <summary>Spawns a Player-Deployed Recon Satellite on the hovered open Orbital hex (or near the Sovereign Cruiser), granting +5 Fog-of-War vision!</summary>
        public bool DeployPlayerSatelliteAtFocusOrHover()
        {
            Vector2Int target = HasHoveredTile
                ? new Vector2Int(HoveredTile.Q, HoveredTile.R)
                : HexMath.WorldToHex(_streamFocus);

            // If target hex is already occupied by an obstacle or Space unit, pick the nearest clear adjacent hex
            if (HexMath.SampleOrbitalObstacle(ActiveSeed, target.x, target.y) != OrbitalObstacleType.None ||
                Occupancy.GetOccupant(target.x, target.y, UnitDomainLayer.Space) != null)
            {
                bool found = false;
                for (int r = 1; r <= 4 && !found; r++)
                {
                    for (int d = 0; d < 6; d++)
                    {
                        Vector2Int cand = target + HexMath.AxialDirections[d] * r;
                        if (HexMath.SampleOrbitalObstacle(ActiveSeed, cand.x, cand.y) == OrbitalObstacleType.None &&
                            Occupancy.GetOccupant(cand.x, cand.y, UnitDomainLayer.Space) == null)
                        {
                            target = cand;
                            found = true;
                            break;
                        }
                    }
                }
                if (!found)
                {
                    NotifyFeedback("ORBITAL DEPLOY FAILED: No clear orbital hex nearby (blocked by Space Junk / Debris).");
                    return false;
                }
            }

            HexMath.PlayerDeployedSatellites.Add(target);
            _orbital?.ForceRebuildHex(target);
            RefreshFogOfWar();
            NotifyFeedback($"PLAYER RECON SATELLITE DEPLOYED IN ORBIT AT ({target.x}, {target.y}) — +5 PERMANENT ORBITAL VISION!");
            if (HasHoveredTile) OnHoveredTileChanged?.Invoke(HoveredTile);
            return true;
        }

        public void NotifyTunnelHexMutated(Vector2Int hex)
        {
            var cc = new Vector2Int(HexMath.FloorDiv(hex.x, HexMath.ChunkSize), HexMath.FloorDiv(hex.y, HexMath.ChunkSize));
            if (_chunks.ContainsKey(cc))
                RebuildChunkInPlace(cc);
            _xray?.MarkDirty();
        }

        public void RebuildChunksAndUnits(HashSet<Vector2Int> affectedChunks)
        {
            if (affectedChunks != null && affectedChunks.Count > 0)
            {
                _fog?.InvalidateHeightCache();
                if (affectedChunks.Count > 6)
                {
                    EnqueueStaggeredChunkRebuilds(affectedChunks);
                }
                else
                {
                    foreach (Vector2Int cc in affectedChunks)
                    {
                        if (_chunks.ContainsKey(cc))
                            RebuildChunkInPlace(cc);
                    }
                }
            }
            // Snap non-moving units to updated elevations after Earthquakes / Volcanoes / Tsunamis!
            for (int i = 0; i < Units.Count; i++)
            {
                if (Units[i] != null && !Units[i].IsMoving)
                    Units[i].SnapToHex(Units[i].AnchorHex, ActiveSeed, ActivePreset);
            }
            MarkFogDirty();
            if (HasHoveredTile)
            {
                HoveredTile = HexMath.SampleTile(ActiveSeed, ActivePreset, HoveredTile.Q, HoveredTile.R);
                OnHoveredTileChanged?.Invoke(HoveredTile);
            }
        }

        private void RebuildChunkInPlace(Vector2Int cc)
        {
            if (!_chunks.TryGetValue(cc, out GameObject go) || go == null) return;
            var smogPoints = new List<Vector3>();
            var usedSlots = new List<int>(16);
            Mesh newMesh = HexChunkBuilder.BuildChunkMesh(ActiveSeed, ActivePreset, cc.x, cc.y, smogPoints, usedSlots);

            MeshFilter mf = go.GetComponent<MeshFilter>();
            if (mf.sharedMesh != null) Destroy(mf.sharedMesh);
            mf.sharedMesh = newMesh;

            MeshRenderer mr = go.GetComponent<MeshRenderer>();
            if (mr != null) mr.sharedMaterials = BuildCompactMaterials(usedSlots);

            MeshCollider mc = go.GetComponent<MeshCollider>();
            if (mc != null) mc.sharedMesh = newMesh;

            _weather?.RegisterChunkSmog(cc, smogPoints);
        }

        private Material[] BuildCompactMaterials(List<int> usedSlots)
        {
            var mats = new Material[usedSlots.Count];
            for (int i = 0; i < usedSlots.Count; i++)
                mats[i] = _chunkMaterials[usedSlots[i]];
            return mats;
        }

        private void ApplySeasonMaterials(WorldSeason season)
        {
            if (_chunkMaterials == null || _chunkMaterials.Length < HexChunkBuilder.SubmeshCount) return;
            Color grassTint, pineDark, pineLight;
            switch (season)
            {
                case WorldSeason.Summer:
                    grassTint = FactionCommandPalette.IvoryLight;
                    pineDark  = FactionCommandPalette.HexPineLight;
                    pineLight = FactionCommandPalette.IvoryLight;
                    break;
                case WorldSeason.Fall:
                    grassTint = FactionCommandPalette.SeasonFallGrass;
                    pineDark  = FactionCommandPalette.SeasonFallPineA;
                    pineLight = FactionCommandPalette.SeasonFallPineB;
                    break;
                case WorldSeason.Winter:
                    grassTint = FactionCommandPalette.SeasonWinterGrass;
                    pineDark  = FactionCommandPalette.SeasonWinterPine;
                    pineLight = FactionCommandPalette.HexSnowTop;
                    break;
                default: // Spring
                    grassTint = FactionCommandPalette.SeasonSpringGrass;
                    pineDark  = FactionCommandPalette.SeasonSpringPine;
                    pineLight = FactionCommandPalette.IvoryLight;
                    break;
            }
            SetMatTint(_chunkMaterials[HexChunkBuilder.MatGrassTop], grassTint);
            SetMatTint(_chunkMaterials[HexChunkBuilder.MatPineDark], pineDark);
            SetMatTint(_chunkMaterials[HexChunkBuilder.MatPineLight], pineLight);
        }

        private static void SetMatTint(Material m, Color c)
        {
            if (m == null) return;
            if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", c);
            if (m.HasProperty("_Color")) m.SetColor("_Color", c);
        }

        public void ToggleFogOfWar()
        {
            if (_fog == null) return;
            _fog.SetFogEnabled(!_fog.FogEnabled, Units, _chunks.Keys, ActiveSeed, ActivePreset);
            NotifyFeedback(_fog.FogEnabled ? "FOG OF WAR ENABLED — Unscouted terrain & hostiles shrouded." : "FOG OF WAR DISABLED — Full battlefield intelligence visible.");
            if (HasHoveredTile) OnHoveredTileChanged?.Invoke(HoveredTile);
        }

        public void CycleWeather()
        {
            if (_weather == null) return;
            _weather.CycleWeatherManual();
            RefreshFogOfWar();
            NotifyFeedback($"WEATHER SHIFTED: {_weather.HudSummary()}");
        }

        public int CountReadyPlayerUnits(out int totalPlayerUnits)
        {
            totalPlayerUnits = 0;
            int ready = 0;
            for (int i = 0; i < Units.Count; i++)
            {
                if (Units[i] == null || Units[i].TeamId != 0) continue;
                totalPlayerUnits++;
                if (Units[i].CanActThisTurn) ready++;
            }
            return ready;
        }

        public void AdvanceBattleTurn(int battleRound)
        {
            // New Battle Round: refresh every unit's turn Action Point (1/1 AP), move, layer change, and manual shots.
            for (int i = 0; i < Units.Count; i++)
            {
                if (Units[i] == null) continue;
                Units[i].ResetRoundBudgets();
                Units[i].RefreshTurnActions();
            }

            // Season & baseline climate are predetermined by the map seed (no forced mid-match season flips / chunk reloads!)
            if (_weather != null)
            {
                _weather.AdvanceTurnWindAndWeather(battleRound);
                MarkFogDirty();
                NotifyFeedback($"TURN {battleRound} STARTED — ALL UNITS REFRESHED (1/1 AP) · {HexMath.ActiveSeason.ToString().ToUpperInvariant()} · WIND: {_weather.CompassLabel()} {Mathf.RoundToInt(_weather.TargetWindAngleDeg):000}°");
            }
            _disasters?.AdvanceDisastersForNewTurn(battleRound, _streamFocus, this);
            ResolveTurnEndBiomeAndWeatherHazards(battleRound);
            if (_turns == null || !_turns.IsMatchActive)
            {
                if (_economy != null)
                {
                    if (_economy.EvaluateEndOfTurn(this, battleRound, out string ecoReport))
                        NotifyFeedback(_economy.VictorySummary);
                    else if (!string.IsNullOrEmpty(ecoReport))
                        NotifyFeedback(ecoReport);
                }
            }
        }

        /// <summary>Checks if expanding molten lava engulfed any Ground/Naval/Underground unit, applies damage, and evacuates to safety.</summary>
        public void ResolveLavaHazardOnUnits()
        {
            for (int i = 0; i < Units.Count; i++)
            {
                TacticalUnitController u = Units[i];
                if (u == null) continue;
                if (u.Profile.domainLayer == UnitDomainLayer.Air || u.Profile.domainLayer == UnitDomainLayer.Space) continue;

                HexTileData tile = HexMath.SampleTile(ActiveSeed, ActivePreset, u.AnchorHex.x, u.AnchorHex.y);
                if (!tile.IsLavaHazard) continue;

                string dmgMsg = u.ApplyHazardDamage(2, "SPREADING LAVA");
                for (int d = 0; d < 6; d++)
                {
                    Vector2Int escape = u.AnchorHex + HexMath.AxialDirections[d];
                    if (Occupancy.CanPlaceUnit(u, escape, u.Facing, ActiveSeed, ActivePreset, out _))
                    {
                        Occupancy.RegisterUnit(u, escape, u.Facing);
                        u.MoveToHex(escape, ActiveSeed, ActivePreset);
                        dmgMsg += $" Retreated to ({escape.x},{escape.y})!";
                        break;
                    }
                }
                NotifyFeedback(dmgMsg);
            }
        }

        /// <summary>Applies per-turn hazards for Pass 1 biomes (Coral Shallows, Frozen Lake cracking, Volcanic Slope heat) and the 9 weather fronts.</summary>
        public void ResolveTurnEndBiomeAndWeatherHazards(int battleRound)
        {
            BalanceTuning tuning = FactionCommandBalanceConfig.Active;
            var chunksDirty = new HashSet<Vector2Int>();

            for (int i = Units.Count - 1; i >= 0; i--)
            {
                TacticalUnitController u = Units[i];
                if (u == null || u.CurrentWounds <= 0) continue;

                Vector2Int hx = u.AnchorHex;
                HexTileData tile = HexMath.SampleTile(ActiveSeed, ActivePreset, hx.x, hx.y);
                BiomeSpec bSpec = BiomeRules.GetSpec((int)tile.Biome);
                UnitDomainLayer layer = u.Profile.domainLayer;

                if (bSpec.cracksUnderHeavyUnit && layer == UnitDomainLayer.Ground &&
                    (u.Profile.unitClass == UnitClass.Tank || u.Profile.unitClass == UnitClass.Walker || u.Profile.footprint != UnitFootprint.SingleHex))
                {
                    HexMath.ApplyMutation(hx, new HexTileMutation { HasBiomeOverride = true, BiomeOverride = HexBiome.Lake });
                    chunksDirty.Add(new Vector2Int(HexMath.FloorDiv(hx.x, HexMath.ChunkSize), HexMath.FloorDiv(hx.y, HexMath.ChunkSize)));
                    string cMsg = u.ApplyHazardDamage(2, "CRACKED FROZEN LAKE");
                    if (u.CurrentWounds <= 0) { DestroyUnit(u); NotifyFeedback(cMsg); continue; }
                    NotifyFeedback(cMsg);
                }

                if (bSpec.navalHullHazard && layer == UnitDomainLayer.Naval)
                {
                    string nMsg = u.ApplyHazardDamage(1, "CORAL REEF HULL SCRAPE");
                    if (u.CurrentWounds <= 0) { DestroyUnit(u); NotifyFeedback(nMsg); continue; }
                    NotifyFeedback(nMsg);
                }

                if (bSpec.heatHazard && tile.Biome == HexBiome.VolcanicSlope && layer == UnitDomainLayer.Ground)
                {
                    bool adjLava = false;
                    for (int d = 0; d < 6 && !adjLava; d++)
                    {
                        Vector2Int nb = hx + HexMath.AxialDirections[d];
                        if (HexMath.SampleTile(ActiveSeed, ActivePreset, nb.x, nb.y).IsLavaHazard) adjLava = true;
                    }
                    if (adjLava)
                    {
                        string hMsg = u.ApplyHazardDamage(1, "VOLCANIC THERMAL HEAT");
                        if (u.CurrentWounds <= 0) { DestroyUnit(u); NotifyFeedback(hMsg); continue; }
                        NotifyFeedback(hMsg);
                    }
                }

                if (_weather != null && _weather.IsActive && layer != UnitDomainLayer.Space && layer != UnitDomainLayer.Subterranean)
                {
                    WeatherFrontKind fk = _weather.GetFrontAt(hx.x, hx.y);
                    if (WeatherFrontField.HasLightningRisk(fk))
                    {
                        float roll = HexMath.Hash01(ActiveSeed, battleRound * 31 + u.UnitId, hx.x ^ hx.y, 1777u);
                        if (roll < tuning.ThunderstormStrikeChance)
                        {
                            string lMsg = u.ApplyHazardDamage(tuning.ThunderstormLightningDamage, "LIGHTNING STRIKE");
                            if (u.CurrentWounds <= 0) { DestroyUnit(u); NotifyFeedback(lMsg); continue; }
                            NotifyFeedback(lMsg);
                        }
                    }
                    if (fk == WeatherFrontKind.Hail)
                    {
                        int dmg = 0;
                        if (layer == UnitDomainLayer.Air) dmg = WeatherFrontField.AircraftDamagePerTurn(fk, tuning);
                        else if (u.Profile.unitClass == UnitClass.Infantry) dmg = WeatherFrontField.InfantryDamagePerTurn(fk, false, tuning);
                        else if (u.Profile.unitClass == UnitClass.Tank && u.Profile.unitCostValue <= 45) dmg = WeatherFrontField.LightVehicleDamagePerTurn(fk, tuning);
                        if (dmg > 0)
                        {
                            string haMsg = u.ApplyHazardDamage(dmg, "HAIL STORM");
                            if (u.CurrentWounds <= 0) { DestroyUnit(u); NotifyFeedback(haMsg); continue; }
                            NotifyFeedback(haMsg);
                        }
                    }
                    if (fk == WeatherFrontKind.Heatwave && layer == UnitDomainLayer.Ground && u.Profile.unitClass == UnitClass.Infantry)
                    {
                        bool hasRelief = tile.HasForest || bSpec.isShadeOrWater;
                        for (int d = 0; d < 6 && !hasRelief; d++)
                        {
                            Vector2Int nb = hx + HexMath.AxialDirections[d];
                            HexTileData nt = HexMath.SampleTile(ActiveSeed, ActivePreset, nb.x, nb.y);
                            if (nt.HasForest || BiomeRules.GetSpec((int)nt.Biome).isShadeOrWater) hasRelief = true;
                        }
                        int hdmg = WeatherFrontField.InfantryDamagePerTurn(fk, hasRelief, tuning);
                        if (hdmg > 0)
                        {
                            string hwMsg = u.ApplyHazardDamage(hdmg, "DESERT HEATWAVE");
                            if (u.CurrentWounds <= 0) { DestroyUnit(u); NotifyFeedback(hwMsg); continue; }
                            NotifyFeedback(hwMsg);
                        }
                    }
                }
            }

            if (chunksDirty.Count > 0)
                RebuildChunksAndUnits(chunksDirty);
        }

        /// <summary>Constructs biome-matched 3D Deployable Cover on an open hex and rebuilds its chunk immediately.</summary>
        public bool DeployBiomeCoverAtHex(Vector2Int hex, out string coverLabel)
        {
            coverLabel = "";
            HexTileData cur = HexMath.SampleTile(ActiveSeed, ActivePreset, hex.x, hex.y);
            if (cur.HasBuilding || cur.CoverType != DeployableCoverType.None || cur.IsImpassableForGround)
                return false;

            DeployableCoverType chosen = HexMath.SelectBiomeCover(cur.Biome, ActiveSeed, hex.x, hex.y);
            HexMath.StampDeployableCover(hex, chosen);
            var dirty = new HashSet<Vector2Int>
            {
                new Vector2Int(HexMath.FloorDiv(hex.x, HexMath.ChunkSize), HexMath.FloorDiv(hex.y, HexMath.ChunkSize))
            };
            RebuildChunksAndUnits(dirty);
            coverLabel = HexMath.CoverTypeLabel(chosen);
            return true;
        }

        public void MarkFogDirty() => _fogDirty = true;

        public void RefreshFogOfWar()
        {
            _fogDirty = false;
            _fog?.RefreshFog(Units, _chunks.Keys, ActiveSeed, ActivePreset);
        }

        private void Update()
        {
            if (!IsWorldActive) return;

            // Animate flowing river surface UVs aligned with downhill directional UVs (Part A2)
            if (_chunkMaterials != null && _chunkMaterials.Length > HexChunkBuilder.MatRiverWater && _chunkMaterials[HexChunkBuilder.MatRiverWater] != null)
            {
                _riverFlowUvOffset = (_riverFlowUvOffset - Time.deltaTime * 0.42f) % 10f;
                Material rm = _chunkMaterials[HexChunkBuilder.MatRiverWater];
                if (rm.HasProperty("_BaseMap")) rm.SetTextureOffset("_BaseMap", new Vector2(0f, _riverFlowUvOffset));
                if (rm.HasProperty("_BumpMap")) rm.SetTextureOffset("_BumpMap", new Vector2(0f, _riverFlowUvOffset));
            }

            UpdateStreamingCenter(_streamFocus, immediateCoreRadius: 0);

            int built = 0;
            while (_buildQueue.Count > 0 && built < MaxChunksPerFrame)
            {
                Vector2Int cc = _buildQueue.Dequeue();
                _queuedSet.Remove(cc);
                if (_chunks.ContainsKey(cc)) continue;
                CreateChunkObject(cc);
                built++;
            }

            int rebuilt = 0;
            while (_rebuildQueue.Count > 0 && rebuilt < MaxSeasonRebuildsPerFrame)
            {
                Vector2Int cc = _rebuildQueue.Dequeue();
                _rebuildQueuedSet.Remove(cc);
                if (!_chunks.ContainsKey(cc)) continue;
                RebuildChunkInPlace(cc);
                rebuilt++;
            }

            if (built > 0 || rebuilt > 0 || _fogDirty)
                RefreshFogOfWar();

            UpdateHexHover();
            HandleMouseAndTabSelection();
        }

        // ------------------------------------------------------------------ Multi-Domain Selection & Orders
        private void HandleMouseAndTabSelection()
        {
            Keyboard kb = Keyboard.current;
            if (kb != null && kb.tabKey.wasPressedThisFrame)
                CycleSelectedPlayerUnit();
            if (kb != null && kb.vKey.wasPressedThisFrame && ActiveCameraLayer != BattlefieldCameraLayer.ThirdPerson)
                ToggleFogViewMode();

            // In Third-Person Over-the-Shoulder View, LMB fires rifle / throws grenade directly via InfantryThirdPersonAimSystem!
            if (ActiveCameraLayer == BattlefieldCameraLayer.ThirdPerson) return;

            Mouse mouse = Mouse.current;
            if (mouse != null && mouse.rightButton.wasPressedThisFrame && (PendingBuild != BaseBuildingType.None || PendingRoadLay || PendingRoadRaid)) { CancelBuildPlacement(); return; }
            if (mouse == null || !mouse.leftButton.wasPressedThisFrame) return;
            if (EventSystem.current != null && EventSystem.current.IsPointerOverGameObject()) return;

            Camera cam = Camera.main;
            if (cam == null) return;

            // Make sure the clicked hex is current even if the mouse hasn't moved since the last sample.
            InvalidateHover();
            UpdateHexHover();

            bool inMatch = _turns != null && _turns.IsMatchActive;

            if (PendingRoadLay && HasHoveredTile && CanLayRoads(SelectedUnit))
            {
                Vector2Int site = new Vector2Int(HoveredTile.Q, HoveredTile.R);
                if (inMatch && _turns.QueueLayRoad(SelectedUnit, site)) PendingRoadLay = false;
                else if (!inMatch && _bases != null && _bases.StartLayRoad(SelectedUnit.TeamId, site, IsRoadLayer(SelectedUnit), IsBuilder(SelectedUnit), SelectedUnit.VeterancyRank >= 3, out string rMsg))
                {
                    PendingRoadLay = false;
                    NotifyFeedback(rMsg);
                }
                return;
            }
            if (PendingRoadRaid && HasHoveredTile && SelectedUnit != null)
            {
                Vector2Int site = new Vector2Int(HoveredTile.Q, HoveredTile.R);
                if (inMatch && _turns.QueueRaidRoad(SelectedUnit, site)) PendingRoadRaid = false;
                else if (!inMatch && _bases != null && _bases.DamageRoadAt(site, FactionCommandBalanceConfig.Active.RoadRaidDamage, out string dmgMsg))
                {
                    PendingRoadRaid = false;
                    NotifyFeedback(dmgMsg);
                }
                return;
            }

            if (PendingBuild != BaseBuildingType.None)
            {
                if (HasHoveredTile && CanPlaceBuildings(SelectedUnit))
                {
                    Vector2Int site = new Vector2Int(HoveredTile.Q, HoveredTile.R);
                    if (inMatch && _turns.QueueBuild(SelectedUnit, PendingBuild, site)) PendingBuild = BaseBuildingType.None;
                    else if (!inMatch && _bases != null && _bases.StartConstruction(SelectedUnit.TeamId, PendingBuild, site, IsCombatEngineer(SelectedUnit), SelectedUnit.VeterancyRank >= 3, out string msg))
                    {
                        PendingBuild = BaseBuildingType.None;
                        NotifyFeedback(msg);
                    }
                }
                return;
            }
            if (inMatch && _turns.Phase == TurnLoopPhase.PickingStart)
            {
                if (HasHoveredTile) _turns.TryPickStart(new Vector2Int(HoveredTile.Q, HoveredTile.R));
                return;
            }

            // UnitSelectionController (Pass 2 Part F1) drives box/single/double-click, control groups, marker clicks & right-click orders when active
            if (UnitSelectionController.Instance != null && UnitSelectionController.Instance.IsHandlingBattleInput)
                return;

            Ray ray = cam.ScreenPointToRay(mouse.position.ReadValue());
            // 1. Check direct click on any 3D unit (Ground, Air, or Space!)
            if (Physics.Raycast(ray, out RaycastHit hit, 260f))
            {
                TacticalUnitController clickedUnit = hit.collider.GetComponentInParent<TacticalUnitController>();
                if (clickedUnit != null)
                {
                    if (clickedUnit.TeamId == LocalTeamId)
                    {
                        SelectUnit(clickedUnit, $"SELECTED {clickedUnit.DisplayName.ToUpperInvariant()} ({clickedUnit.Profile.domainLayer} · {FootprintText(clickedUnit.Profile.footprint)})");
                        return;
                    }
                    else if (SelectedUnit != null && SelectedUnit.TeamId == LocalTeamId)
                    {
                        if (inMatch)
                        {
                            // Planned, not fired: resolves with everyone else's orders after READY.
                            _turns.QueueShootAt(SelectedUnit, clickedUnit);
                            return;
                        }
                        if (!LayerCombatRules.CanAttack(SelectedUnit, clickedUnit, out string why))
                        {
                            NotifyFeedback($"{SelectedUnit.DisplayName} CAN'T HIT {clickedUnit.DisplayName}: {why}");
                            return;
                        }
                        SelectedUnit.FireWeaponAt(clickedUnit.transform.position);
                        NotifyFeedback($"{SelectedUnit.DisplayName} FIRING ON {clickedUnit.DisplayName}!");
                        return;
                    }
                }
            }

            // 2. Turn-based MOVE / 45° DIG order (every move / dig / entry = 1 Action = 1 Turn for that unit!)
            if (SelectedUnit != null && SelectedUnit.TeamId == LocalTeamId && HasHoveredTile)
            {
                Vector2Int dest = new Vector2Int(HoveredTile.Q, HoveredTile.R);
                if (dest == SelectedUnit.AnchorHex) return;

                if (inMatch)
                {
                    QueuePlannedMove(SelectedUnit, dest);
                    return;
                }

                if (SelectedUnit.IsTransiting)
                {
                    NotifyFeedback($"{SelectedUnit.DisplayName} is mid-transit between layers.");
                    return;
                }
                if (SelectedUnit.Profile.canTransitLayers && SelectedUnit.LayerShiftUsedThisRound)
                {
                    NotifyFeedback($"{SelectedUnit.DisplayName} used this round's move to change layer — END TURN to move again.");
                    return;
                }
                if (!SelectedUnit.CanActThisTurn)
                {
                    NotifyFeedback($"{SelectedUnit.DisplayName.ToUpperInvariant()} HAS 0/1 ACTIONS LEFT THIS TURN — PRESS TAB OR CLICK END TURN!");
                    return;
                }

                if (SelectedUnit.Profile.domainLayer == UnitDomainLayer.Subterranean)
                {
                    if (SelectedUnit.Stance == UnitStance.Burrowed)
                    {
                        // Underground Mole: strictly digs 1 adjacent hex at 45° Up / Flat 0° / 45° Down (1 Action!)
                        if (Occupancy.GetOccupant(dest.x, dest.y, UnitDomainLayer.Subterranean) != null)
                        {
                            NotifyFeedback($"BLOCKED: ANOTHER UNDERGROUND UNIT ALREADY OCCUPIES ({dest.x},{dest.y}).");
                            return;
                        }
                        if (SelectedUnit.TryDigAdjacentAt45Deg(dest, SelectedUnit.PreferredDigSlope, ActiveSeed, ActivePreset, out string digMsg))
                        {
                            SelectedUnit.TryConsumeAction(out _);
                            Occupancy.RegisterUnit(SelectedUnit, dest, SelectedUnit.Facing);
                            RefreshFogOfWar();
                            NotifyFeedback(digMsg);
                            OnHoveredTileChanged?.Invoke(HoveredTile);
                        }
                        else
                        {
                            NotifyFeedback(digMsg);
                        }
                    }
                    else
                    {
                        // Surface Mole moves on surface like a ground rig (1 Action) until it clicks ENTER TILE!
                        if (Occupancy.FindTraversablePath(SelectedUnit, dest, ActiveSeed, ActivePreset, out List<Vector2Int> surfPath, out string sReason))
                        {
                            SelectedUnit.TryConsumeAction(out _);
                            Occupancy.RegisterUnit(SelectedUnit, dest, SelectedUnit.Facing);
                            SelectedUnit.MoveAlongPath(surfPath, ActiveSeed, ActivePreset);
                            RefreshFogOfWar();
                            NotifyFeedback($"{SelectedUnit.DisplayName} ROLLED ON SURFACE TO ({dest.x},{dest.y}) [1 ACTION USED] — CLICK 'ENTER TILE' NEXT TURN TO DIG!");
                            OnHoveredTileChanged?.Invoke(HoveredTile);
                        }
                        else
                        {
                            NotifyFeedback(sReason);
                        }
                    }
                }
                else if (Occupancy.FindTraversablePath(SelectedUnit, dest, ActiveSeed, ActivePreset, out List<Vector2Int> path, out string reason))
                {
                    SelectedUnit.TryConsumeAction(out _);
                    Occupancy.RegisterUnit(SelectedUnit, dest, SelectedUnit.Facing);
                    SelectedUnit.MoveAlongPath(path, ActiveSeed, ActivePreset);
                    SelectedUnit.MarkMovedThisRound();
                    RefreshFogOfWar();
                    NotifyFeedback($"{SelectedUnit.DisplayName} MOVED ({path.Count} HEXES) TO ({dest.x}, {dest.y}) [1 ACTION USED]");
                    OnHoveredTileChanged?.Invoke(HoveredTile);
                }
                else
                {
                    NotifyFeedback(reason);
                }
            }
        }

        public void CycleSelectedPlayerUnit()
        {
            var friendly = Units.FindAll(u => u != null && u.TeamId == LocalTeamId);
            if (friendly.Count == 0) return;
            int idx = friendly.IndexOf(SelectedUnit);
            TacticalUnitController next = friendly[(idx + 1) % friendly.Count];
            SelectUnit(next, $"SELECTED {next.DisplayName.ToUpperInvariant()} ({next.Profile.domainLayer} · {FootprintText(next.Profile.footprint)})");
        }

        public void SelectUnit(TacticalUnitController unit, string message)
        {
            SelectedUnits.Clear();
            if (unit != null) SelectedUnits.Add(unit);
            for (int i = 0; i < Units.Count; i++)
                if (Units[i] != null) Units[i].SetSelected(Units[i] == unit);
            SelectedUnit = unit;
            if (_fog != null)
            {
                _fog.SetViewedUnit(unit);
                RefreshFogOfWar();
            }
            NotifyFeedback(message);
        }

        public void SelectGroup(IReadOnlyList<TacticalUnitController> group, string message)
        {
            SelectedUnits.Clear();
            var set = new HashSet<TacticalUnitController>();
            if (group != null)
            {
                for (int i = 0; i < group.Count; i++)
                    if (group[i] != null && group[i].CurrentWounds > 0 && set.Add(group[i]))
                        SelectedUnits.Add(group[i]);
            }
            SelectedUnit = SelectedUnits.Count > 0 ? SelectedUnits[0] : null;
            for (int i = 0; i < Units.Count; i++)
                if (Units[i] != null) Units[i].SetSelected(set.Contains(Units[i]));
            if (_fog != null)
            {
                _fog.SetViewedUnit(SelectedUnit);
                RefreshFogOfWar();
            }
            NotifyFeedback(message);
        }

        public void IssueGroupMoveOrder(Vector2Int dest)
        {
            if (SelectedUnits.Count == 0 && SelectedUnit != null) SelectedUnits.Add(SelectedUnit);
            if (SelectedUnits.Count == 0) return;

            bool inMatch = _turns != null && _turns.IsMatchActive;
            int issued = 0;
            for (int i = 0; i < SelectedUnits.Count; i++)
            {
                TacticalUnitController u = SelectedUnits[i];
                if (u == null || u.TeamId != LocalTeamId || u.CurrentWounds <= 0) continue;
                Vector2Int targetHex = dest;
                if (i > 0)
                {
                    foreach (Vector2Int cand in HexRing(dest, i <= 6 ? 1 : 2))
                    {
                        if (Occupancy.FindTraversablePath(u, cand, ActiveSeed, ActivePreset, out _, out _))
                        { targetHex = cand; break; }
                    }
                }
                if (targetHex == u.AnchorHex) continue;
                if (inMatch)
                {
                    QueuePlannedMove(u, targetHex);
                    issued++;
                }
                else if (u.CanActThisTurn && Occupancy.FindTraversablePath(u, targetHex, ActiveSeed, ActivePreset, out List<Vector2Int> p, out string why))
                {
                    u.TryConsumeAction(out _);
                    Occupancy.RegisterUnit(u, targetHex, u.Facing);
                    u.MoveAlongPath(p, ActiveSeed, ActivePreset);
                    u.MarkMovedThisRound();
                    issued++;
                }
                else if (i == 0 && !u.CanActThisTurn)
                {
                    NotifyFeedback($"{u.DisplayName.ToUpperInvariant()} HAS 0/1 ACTIONS LEFT THIS TURN.");
                }
            }
            if (!inMatch && issued > 0) RefreshFogOfWar();
        }

        public void IssueGroupAttackOrder(TacticalUnitController target)
        {
            if (target == null) return;
            if (SelectedUnits.Count == 0 && SelectedUnit != null) SelectedUnits.Add(SelectedUnit);
            bool inMatch = _turns != null && _turns.IsMatchActive;
            for (int i = 0; i < SelectedUnits.Count; i++)
            {
                TacticalUnitController u = SelectedUnits[i];
                if (u == null || u.TeamId != LocalTeamId || u.CurrentWounds <= 0) continue;
                if (inMatch) _turns.QueueShootAt(u, target);
                else if (LayerCombatRules.CanAttack(u, target, out string why) && u.TryConsumeAction(out _))
                {
                    u.FireWeaponAt(target.transform.position);
                    NotifyFeedback($"{u.DisplayName} FIRING ON {target.DisplayName}!");
                }
                else if (i == 0 && !string.IsNullOrEmpty(why))
                    NotifyFeedback(why);
            }
        }

        /// <summary>[V] / HUD VIEW: switch between the selected unit's own fog and the combined Commander fog.</summary>
        public void ToggleFogViewMode()
        {
            if (_fog == null) return;
            FogViewMode mode = _fog.ToggleViewMode();
            _fog.SetViewedUnit(SelectedUnit);
            RefreshFogOfWar();
            NotifyFeedback(mode == FogViewMode.Commander
                ? "COMMANDER VIEW — every unit's vision combined."
                : (SelectedUnit != null ? $"UNIT VIEW — only what {SelectedUnit.DisplayName.ToUpperInvariant()} can see." : "UNIT VIEW — select a unit to see its own fog of war."));
            if (HasHoveredTile) OnHoveredTileChanged?.Invoke(HoveredTile);
        }

        public void ExecuteSelectedUnitAction(string actionKey)
        {
            if (SelectedUnit == null)
            {
                NotifyFeedback("Select a unit first (click a unit or press TAB).");
                return;
            }

            // Free angle-selection buttons (do NOT spend your turn action — choosing 45° angle prepares your next dig!)
            if (actionKey == "CYCLE_DIG_ANGLE")
            {
                if (SelectedUnit.Profile.domainLayer == UnitDomainLayer.Subterranean)
                {
                    SelectedUnit.PreferredDigSlope = SelectedUnit.PreferredDigSlope == -1 ? 0 : (SelectedUnit.PreferredDigSlope == 0 ? 1 : -1);
                    NotifyFeedback($"{SelectedUnit.DisplayName} DRILL ANGLE SET TO {SelectedUnit.DigSlopeLabel} — Click any adjacent hex to dig (1 Action)!");
                }
                return;
            }

            if (_turns != null && _turns.IsMatchActive)
            {
                QueuePlannedAction(actionKey);
                return;
            }

            if (!SelectedUnit.TryConsumeAction(out string apErr))
            {
                NotifyFeedback(apErr);
                return;
            }

            switch (actionKey)
            {
                case "FIRE":
                {
                    TacticalUnitController target = FindNearestEnemy(SelectedUnit);
                    Vector3 aimPos = target != null
                        ? target.transform.position
                        : (HasHoveredTile ? HexMath.HexToWorld(HoveredTile.Q, HoveredTile.R, HoveredTile.TopY) : SelectedUnit.transform.position + SelectedUnit.transform.forward * 6f);
                    SelectedUnit.FireWeaponAt(aimPos);
                    string wLabel = SelectedUnit.Profile.unitClass == UnitClass.Space ? "ORBITAL BARRAGE" : "WEAPON FIRE";
                    NotifyFeedback($"{SelectedUnit.DisplayName}: {wLabel}" + (target != null ? $" -> {target.DisplayName} [1 ACTION USED]!" : " [1 ACTION USED]!"));
                    break;
                }
                case "COVER":
                {
                    string extraCov = DeployBiomeCoverAtHex(SelectedUnit.AnchorHex, out string covName)
                        ? $" — DEPLOYED {covName}!"
                        : "";
                    NotifyFeedback(SelectedUnit.SetStanceAction(UnitStance.InCover, ActiveSeed, ActivePreset) + extraCov + " [1 ACTION USED]");
                    break;
                }
                case "PRONE":
                    NotifyFeedback(SelectedUnit.SetStanceAction(UnitStance.ProneInCover, ActiveSeed, ActivePreset) + " [1 ACTION USED]");
                    break;
                case "BRACE":
                    NotifyFeedback(SelectedUnit.SetStanceAction(UnitStance.Braced, ActiveSeed, ActivePreset) + " [1 ACTION USED]");
                    break;
                case "OVERWATCH":
                    NotifyFeedback(SelectedUnit.SetStanceAction(UnitStance.HoverOverwatch, ActiveSeed, ActivePreset) + " [1 ACTION USED]");
                    break;
                case "STAND":
                    NotifyFeedback(SelectedUnit.SetStanceAction(UnitStance.Standing, ActiveSeed, ActivePreset) + " [1 ACTION USED]");
                    break;
                case "ENTER_TILE":
                    NotifyFeedback(SelectedUnit.EnterTileAtSurface(ActiveSeed, ActivePreset));
                    RefreshFogOfWar();
                    break;
                case "BURROW":
                case "DIG_DOWN":
                    NotifyFeedback(SelectedUnit.StepBurrowLayer(-1, ActiveSeed, ActivePreset) + " [1 ACTION USED]");
                    RefreshFogOfWar();
                    break;
                case "SURFACE":
                case "DIG_UP":
                    NotifyFeedback(SelectedUnit.StepBurrowLayer(+1, ActiveSeed, ActivePreset) + " [1 ACTION USED]");
                    RefreshFogOfWar();
                    break;
                case "BROADSIDE":
                    NotifyFeedback(SelectedUnit.SetStanceAction(UnitStance.NavalBroadside, ActiveSeed, ActivePreset) + " [1 ACTION USED]");
                    break;
                case "ASCEND":
                case "DESCEND":
                {
                    SelectedUnit.TryShiftLayer(actionKey == "ASCEND" ? +1 : -1, Occupancy, out string layerMsg);
                    NotifyFeedback(layerMsg);
                    RefreshFogOfWar();
                    break;
                }
            }

            if (HasHoveredTile) OnHoveredTileChanged?.Invoke(HoveredTile);
        }

        // ------------------------------------------------------------------ Simultaneous-turn planning helpers
        /// <summary>Plans a move (found with the same pathfinding as a live move) instead of moving now.</summary>
        private void QueuePlannedMove(TacticalUnitController unit, Vector2Int dest)
        {
            var path = new List<Vector2Int>();
            string reason;
            bool ok;
            if (unit.Profile.domainLayer == UnitDomainLayer.Subterranean)
            {
                ok = Occupancy.FindMole3DPath(unit, dest, ActiveSeed, ActivePreset, out List<(Vector2Int hex, int layer)> molePath, out reason);
                if (ok) foreach (var step in molePath) if (path.Count == 0 || path[path.Count - 1] != step.hex) path.Add(step.hex);
                if (path.Count > 0 && path[0] == unit.AnchorHex) path.RemoveAt(0);
            }
            else
            {
                ok = Occupancy.FindTraversablePath(unit, dest, ActiveSeed, ActivePreset, out path, out reason);
            }
            if (!ok || path == null || path.Count == 0) { NotifyFeedback(reason); return; }
            _turns.QueueMove(unit, path);
        }

        /// <summary>HUD action buttons and hotkeys become queued orders during a match.</summary>
        private void QueuePlannedAction(string actionKey)
        {
            switch (actionKey)
            {
                case "FIRE":
                {
                    TacticalUnitController target = FindNearestEnemy(SelectedUnit);
                    if (target == null) { NotifyFeedback($"{SelectedUnit.DisplayName}: no enemy in reach to target."); return; }
                    _turns.QueueShootAt(SelectedUnit, target);
                    return;
                }
                case "COVER":     _turns.QueueStance(SelectedUnit, UnitStance.InCover); return;
                case "PRONE":     _turns.QueueStance(SelectedUnit, UnitStance.ProneInCover); return;
                case "BRACE":     _turns.QueueStance(SelectedUnit, UnitStance.Braced); return;
                case "OVERWATCH": _turns.QueueStance(SelectedUnit, UnitStance.HoverOverwatch); return;
                case "STAND":     _turns.QueueStance(SelectedUnit, UnitStance.Standing); return;
                case "BROADSIDE": _turns.QueueStance(SelectedUnit, UnitStance.NavalBroadside); return;
                case "ASCEND":    _turns.QueueLayerShift(SelectedUnit, +1); return;
                case "DESCEND":   _turns.QueueLayerShift(SelectedUnit, -1); return;
                default:
                    NotifyFeedback($"{actionKey} isn't a turn order yet: burrow and dig steps are a follow-up.");
                    return;
            }
        }

        public void PostFeedback(string msg) => NotifyFeedback(msg);

        public TacticalUnitController FindUnitById(int unitId)
            => unitId < 0 ? null : Units.Find(u => u != null && u.UnitId == unitId);

        public void FocusCameraOn(Vector3 worldPoint)
        {
            FindFirstObjectByType<FactionCommand.Menu.WarTableBackdrop>()?.FocusBattleCamera(worldPoint);
            SetStreamingFocus(worldPoint);
        }

        /// <summary>Removes every unit (showcase included) before a match's start-location pick.</summary>
        public void ClearUnitsForMatch()
        {
            EnsureInitialized();
            _ots?.ExitThirdPerson();
            Occupancy.Clear();
            Units.Clear();
            SelectedUnit = null;
            _nextUnitId = 1;
            for (int i = _unitsRoot.childCount - 1; i >= 0; i--)
                Destroy(_unitsRoot.GetChild(i).gameObject);
            RefreshFogOfWar();
        }

        /// <summary>A start hex must be dry, walkable ground (no water, ravine, lava or sheer peak).</summary>
        /// <summary>
        /// Clears every prop (trees, rocks, cover, ruins) within radius of a start hex so each commander gets open ground
        /// for a base. Deterministic, so every machine clears the same hexes when the starts are revealed.
        /// </summary>
        public void ClearBaseSite(Vector2Int center, int radius)
        {
            var dirty = new HashSet<Vector2Int>();
            for (int dq = -radius; dq <= radius; dq++)
            {
                int rMin = Mathf.Max(-radius, -dq - radius);
                int rMax = Mathf.Min(radius, -dq + radius);
                for (int dr = rMin; dr <= rMax; dr++)
                {
                    var h = new Vector2Int(center.x + dq, center.y + dr);
                    HexTileData before = HexMath.SampleTile(ActiveSeed, ActivePreset, h.x, h.y);
                    if (before.HasBuilding)
                    {
                        // Multi-hex buildings sit on their anchor + neighbours: clear the whole footprint, not just this hex.
                        Vector2Int a = before.BuildingAnchorHex;
                        HexMath.StampClearedProps(a);
                        dirty.Add(new Vector2Int(HexMath.FloorDiv(a.x, HexMath.ChunkSize), HexMath.FloorDiv(a.y, HexMath.ChunkSize)));
                        for (int d = 0; d < 6; d++)
                        {
                            Vector2Int n = a + HexMath.AxialDirections[d];
                            HexMath.StampClearedProps(n);
                            dirty.Add(new Vector2Int(HexMath.FloorDiv(n.x, HexMath.ChunkSize), HexMath.FloorDiv(n.y, HexMath.ChunkSize)));
                        }
                    }
                    HexMath.StampClearedProps(h);
                    dirty.Add(new Vector2Int(HexMath.FloorDiv(h.x, HexMath.ChunkSize), HexMath.FloorDiv(h.y, HexMath.ChunkSize)));
                }
            }
            RebuildChunksAndUnits(dirty);
        }

        public bool IsValidStartHex(Vector2Int hex, out string reason)
        {
            HexTileData tile = HexMath.SampleTile(ActiveSeed, ActivePreset, hex.x, hex.y);
            if (tile.IsWaterNavigable || tile.Biome == HexBiome.FrozenIce) { reason = "that's water"; return false; }
            if (tile.IsLavaHazard) { reason = "that's lava"; return false; }
            if (tile.IsImpassableForGround) { reason = $"{tile.Biome.ToString().ToLowerInvariant()} is impassable for ground units"; return false; }
            reason = "";
            return true;
        }

        /// <summary>
        /// Match Start (Section 1): Each side begins ONLY with:
        ///   1. Command Center at Tier 1 on their start hex (base site already cleared)
        ///   2. One unarmed Builder unit
        ///   3. Starting wood / stone / gold stockpile (handled by BaseBuildingSystem)
        ///   4. Optionally two basic Assault Rifle infantry (GameSettings.StartWithBasicInfantry, default ON).
        /// Everything else must be built and produced by the player.
        /// </summary>
        public List<TacticalUnitController> SpawnStartingArmy(int teamId, Vector2Int center)
        {
            EnsureInitialized();
            bool vanguard = teamId % 2 == 0;
            string tag = vanguard ? "vanguard" : "obsidian";
            string side = vanguard
                ? (string.IsNullOrWhiteSpace(PlayerFactionName) ? "Vanguard" : PlayerFactionName.Split(' ')[0])
                : (string.IsNullOrWhiteSpace(EnemyFactionName) ? "Obsidian" : EnemyFactionName.Split(' ')[0]);
            int facing = vanguard ? 0 : 3;
            var spawned = new List<TacticalUnitController>();

            void Add(UnitProfile p, Vector2Int offset)
            {
                TacticalUnitController u = SpawnUnitNear(p, teamId, center + offset, facing);
                if (u != null) spawned.Add(u);
            }

            // 1. Command Center Tier 1 (20 HP Regicide target + Upgradeable T1..T5 HQ)
            TacticalUnitController hq = SpawnUnitNear(new UnitProfile
            {
                id = $"{tag}-hq-t{teamId}", name = $"{side} Command Center T1", role = "HQ",
                unitClass = UnitClass.Walker, domainLayer = UnitDomainLayer.Ground,
                footprint = UnitFootprint.SingleHex, canFireWeapon = true,
                wounds = 20, popCost = 0, targetClass = (int)UnitTargetClass.Armor
            }, teamId, center, facing);
            if (hq != null)
            {
                spawned.Add(hq);
                _economy?.RegisterTeamHq(teamId, hq);
                _bases?.RegisterCommandCenter(teamId, hq.AnchorHex);
            }

            // 2. One Builder unit (Logistics Bay, unarmed)
            RosterUnitSpec builderSpec = RosterCatalogRules.GetById("log_builder");
            UnitProfile builderProfile = builderSpec != null
                ? UnitProfile.FromRosterSpec(builderSpec, $"{tag}-t{teamId}", side)
                : new UnitProfile { id = $"{tag}-builder-t{teamId}", rosterId = "log_builder", name = $"{side} Builder", role = "Builder", unitClass = UnitClass.Infantry, domainLayer = UnitDomainLayer.Ground, footprint = UnitFootprint.SingleHex, canTakeCover = true, canFireWeapon = false };
            Add(builderProfile, new Vector2Int(1, 0));

            // 3. Optional two basic Assault Rifle infantry for early defense (toggleable, default ON)
            if (GameSettings.StartWithBasicInfantry)
            {
                RosterUnitSpec rifleSpec = RosterCatalogRules.GetById("inf_assault_rifle");
                Vector2Int[] offsets = { new Vector2Int(0, 1), new Vector2Int(-1, 1) };
                for (int i = 0; i < offsets.Length; i++)
                {
                    UnitProfile infProfile = rifleSpec != null
                        ? UnitProfile.FromRosterSpec(rifleSpec, $"{tag}-t{teamId}-{i + 1}", side)
                        : new UnitProfile { id = $"{tag}-rifle-{i + 1}-t{teamId}", rosterId = "inf_assault_rifle", name = $"{side} Assault Rifleman", unitClass = UnitClass.Infantry, domainLayer = UnitDomainLayer.Ground, footprint = UnitFootprint.SingleHex, canTakeCover = true, canGoProne = true, canFireWeapon = true };
                    Add(infProfile, offsets[i]);
                }
            }

            if (teamId == LocalTeamId && spawned.Count > 1)
                SelectUnit(spawned[1], $"{side.ToUpperInvariant()} COMMAND CENTER T1 + BUILDER{(GameSettings.StartWithBasicInfantry ? " + 2 RIFLEMEN" : "")} DEPLOYED AT ({center.x}, {center.y})!");
            RefreshFogOfWar();
            return spawned;
        }

        public TacticalUnitController SpawnReinforcementUnit(UnitProfile profile, int teamId, Vector2Int originHex, int facing)
        {
            TacticalUnitController u = SpawnUnitNear(profile, teamId, originHex, facing);
            if (u != null)
            {
                u.SetCameraLayerVisibility(ActiveCameraLayer);
                RefreshFogOfWar();
                if (teamId == LocalTeamId)
                    SelectUnit(u, $"REINFORCEMENT DEPLOYED: {u.DisplayName.ToUpperInvariant()} AT ({u.AnchorHex.x}, {u.AnchorHex.y})!");
            }
            return u;
        }

        /// <summary>Spawns a unit on the nearest hex (up to 4 rings out) where it can legally stand.</summary>
        private TacticalUnitController SpawnUnitNear(UnitProfile profile, int teamId, Vector2Int desired, int facing)
        {
            var go = new GameObject(profile.name);
            go.transform.SetParent(_unitsRoot, false);
            TacticalUnitController ctrl = go.AddComponent<TacticalUnitController>();
            ctrl.Initialize(profile, teamId, desired, facing, ActiveSeed, ActivePreset);

            for (int radius = 0; radius <= 4; radius++)
            {
                foreach (Vector2Int cand in HexRing(desired, radius))
                {
                    if (!Occupancy.CanPlaceUnit(ctrl, cand, facing, ActiveSeed, ActivePreset, out _)) continue;
                    ctrl.SnapToHex(cand, ActiveSeed, ActivePreset);
                    Occupancy.RegisterUnit(ctrl, cand, facing);
                    ctrl.AssignUnitId(_nextUnitId++);
                    Units.Add(ctrl);
                    return ctrl;
                }
            }
            Debug.LogWarning($"[InfiniteHexWorld] No legal hex for {profile.name} near ({desired.x},{desired.y}); skipped.");
            Destroy(go);
            return null;
        }

        private static IEnumerable<Vector2Int> HexRing(Vector2Int center, int radius)
        {
            if (radius == 0) { yield return center; yield break; }
            Vector2Int h = center + HexMath.AxialDirections[4] * radius;
            for (int side = 0; side < 6; side++)
            {
                for (int step = 0; step < radius; step++)
                {
                    yield return h;
                    h += HexMath.AxialDirections[side];
                }
            }
        }

        /// <summary>Removes a unit destroyed in turn resolution.</summary>
        public void DestroyUnit(TacticalUnitController unit)
        {
            if (unit == null) return;
            Occupancy.UnregisterUnit(unit);
            Units.Remove(unit);
            if (SelectedUnit == unit) SelectedUnit = null;
            if (_ots != null && _ots.IsActive && _ots.ActiveTrooper == unit) SetCameraLayer(BattlefieldCameraLayer.Ground);
            unit.gameObject.SetActive(false);
            Destroy(unit.gameObject, 0.1f);
            RefreshFogOfWar();
        }

        /// <summary>Nearest enemy that altitude-layer rules let this shooter hit (e.g. nothing below orbit can target orbit).</summary>
        private TacticalUnitController FindNearestEnemy(TacticalUnitController shooter)
        {
            Vector3 from = shooter.transform.position;
            TacticalUnitController best = null;
            float bestDist = float.MaxValue;
            for (int i = 0; i < Units.Count; i++)
            {
                TacticalUnitController u = Units[i];
                if (u == null || u.TeamId == shooter.TeamId) continue;
                if (!LayerCombatRules.CanAttack(shooter, u)) continue;
                float d = Vector3.Distance(from, u.transform.position);
                if (d < bestDist) { bestDist = d; best = u; }
            }
            return best;
        }

        public void NotifyFeedback(string msg)
        {
            LastActionFeedback = msg;
            OnUnitSelectionOrFeedbackChanged?.Invoke(SelectedUnit, msg);
        }

        public static string FootprintText(UnitFootprint fp)
        {
            switch (fp)
            {
                case UnitFootprint.DualHex2:     return "2-HEX";
                case UnitFootprint.TriangleHex3: return "3-HEX";
                case UnitFootprint.RingHex7:     return "7-HEX";
                default:                         return "1-HEX";
            }
        }

        // ------------------------------------------------------------------ Spawn Multi-Domain Combined Arms Showcase
        private void SpawnCombinedArmsShowcase()
        {
            Occupancy.Clear();
            Units.Clear();
            SelectedUnit = null;
            _nextUnitId = 1;
            for (int i = _unitsRoot.childCount - 1; i >= 0; i--)
                Destroy(_unitsRoot.GetChild(i).gameObject);

            // 1. Player Infantry right on (-1, 0) beside the guaranteed Ruined Bunker cover prop!
            TacticalUnitController inf = SpawnUnit(new UnitProfile
            {
                id = "vanguard-infantry", name = "Vanguard Riflemen", unitClass = UnitClass.Infantry,
                domainLayer = UnitDomainLayer.Ground, footprint = UnitFootprint.SingleHex,
                canTakeCover = true, canGoProne = true, canFireWeapon = true
            }, 0, new Vector2Int(-1, 0), 0);

            // 2. Player Heavy Tank (2-hex Ground footprint — cannot overlap Infantry on Ground!)
            SpawnUnit(new UnitProfile
            {
                id = "bastion-tank", name = "Bastion Heavy Tank", unitClass = UnitClass.Tank,
                domainLayer = UnitDomainLayer.Ground, footprint = UnitFootprint.DualHex2,
                canTakeCover = false, canGoProne = false, canFireWeapon = true
            }, 0, new Vector2Int(-3, 0), 0);

            // 3. Player Siege Walker (Ground)
            SpawnUnit(new UnitProfile
            {
                id = "aegis-walker", name = "Aegis Siege Walker", unitClass = UnitClass.Walker,
                domainLayer = UnitDomainLayer.Ground, footprint = UnitFootprint.SingleHex,
                canTakeCover = false, canGoProne = false, canFireWeapon = true
            }, 0, new Vector2Int(-2, 2), 0);

            // 4. Player Air Gunship hovering DIRECTLY ABOVE Infantry on (-1, 0) — Air overlaps Ground!
            SpawnUnit(new UnitProfile
            {
                id = "valkyrie-gunship", name = "Valkyrie Gunship", unitClass = UnitClass.Air,
                domainLayer = UnitDomainLayer.Air, footprint = UnitFootprint.SingleHex,
                canTakeCover = false, canGoProne = false, canFireWeapon = true
            }, 0, new Vector2Int(-1, 0), 0);

            // 5. Player Space Cruiser cruising high overhead on (-2, 0) — Space overlaps Air & Ground!
            SpawnUnit(new UnitProfile
            {
                id = "sovereign-cruiser", name = "Sovereign Cruiser", unitClass = UnitClass.Space,
                domainLayer = UnitDomainLayer.Space, footprint = UnitFootprint.TriangleHex3,
                canTakeCover = false, canGoProne = false, canFireWeapon = true
            }, 0, new Vector2Int(-2, 0), 0);

            // 6. Player Naval Destroyer patrolling the southern showcase bay at (-2, -3)!
            SpawnUnit(new UnitProfile
            {
                id = "trident-destroyer", name = "Trident Aegis Destroyer", unitClass = UnitClass.Naval,
                domainLayer = UnitDomainLayer.Naval, footprint = UnitFootprint.DualHex2,
                canTakeCover = false, canGoProne = false, canFireWeapon = true
            }, 0, new Vector2Int(-2, -3), 0);

            // 7. Player Underground Mole Drill starts ON THE SURFACE at (0,0) — click 'ENTER TILE' (1 Action), then dig 45° into adjacent tiles!
            SpawnUnit(new UnitProfile
            {
                id = "termite-drill", name = "Termite Siege Drill", unitClass = UnitClass.Underground,
                domainLayer = UnitDomainLayer.Subterranean, footprint = UnitFootprint.SingleHex,
                canTakeCover = false, canGoProne = false, canFireWeapon = true, canBurrow = true
            }, 0, new Vector2Int(0, 0), 0);

            // 8. Player Lancer Orbital Lifter: spawns on the GROUND, then climbs Ground -> Air -> Orbit one layer per round ([E]/[Q] or LIFT/LAND).
            SpawnUnit(new UnitProfile
            {
                id = "lancer-lifter", name = "Lancer Orbital Lifter", role = "Orbital", unitClass = UnitClass.Space,
                domainLayer = UnitDomainLayer.Ground, footprint = UnitFootprint.SingleHex,
                canTakeCover = false, canGoProne = false, canFireWeapon = true, canTransitLayers = true
            }, 0, new Vector2Int(-1, 2), 0);

            // Enemy units across the valley
            SpawnUnit(new UnitProfile
            {
                id = "obsidian-reavers", name = "Obsidian Reavers", unitClass = UnitClass.Infantry,
                domainLayer = UnitDomainLayer.Ground, footprint = UnitFootprint.SingleHex,
                canTakeCover = true, canGoProne = true, canFireWeapon = true
            }, 1, new Vector2Int(3, 0), 3);

            // Enemy Air interceptor so orbital + ground anti-air fire has an Air-layer target.
            SpawnUnit(new UnitProfile
            {
                id = "obsidian-harrier", name = "Obsidian Harrier", unitClass = UnitClass.Air,
                domainLayer = UnitDomainLayer.Air, footprint = UnitFootprint.SingleHex,
                canTakeCover = false, canGoProne = false, canFireWeapon = true
            }, 1, new Vector2Int(2, 1), 3);

            SpawnUnit(new UnitProfile
            {
                id = "obsidian-walker", name = "Wraith Construct", unitClass = UnitClass.Walker,
                domainLayer = UnitDomainLayer.Ground, footprint = UnitFootprint.SingleHex,
                canTakeCover = false, canGoProne = false, canFireWeapon = true
            }, 1, new Vector2Int(3, -1), 3);

            // Hidden flanker concealed in the Fog of War until friendly units scout forward!
            SpawnUnit(new UnitProfile
            {
                id = "obsidian-flanker", name = "Obsidian Recon Pack", unitClass = UnitClass.Infantry,
                domainLayer = UnitDomainLayer.Ground, footprint = UnitFootprint.SingleHex,
                canTakeCover = true, canGoProne = true, canFireWeapon = true
            }, 1, new Vector2Int(6, 1), 3);

            // Start Infantry crouched in cover behind the ruined bunker so the 4-slot tile shines immediately!
            if (inf != null)
            {
                inf.SetStanceAction(UnitStance.InCover, ActiveSeed, ActivePreset);
                SelectUnit(inf, "Vanguard Riflemen in cover at (-1,0) — Valkyrie Gunship hovering overhead!");
            }
        }

        private TacticalUnitController SpawnUnit(UnitProfile profile, int teamId, Vector2Int hex, int facing)
        {
            var go = new GameObject(profile.name);
            go.transform.SetParent(_unitsRoot, false);
            TacticalUnitController ctrl = go.AddComponent<TacticalUnitController>();
            ctrl.Initialize(profile, teamId, hex, facing, ActiveSeed, ActivePreset);
            Occupancy.RegisterUnit(ctrl, hex, facing);
            ctrl.AssignUnitId(_nextUnitId++);
            Units.Add(ctrl);
            return ctrl;
        }

        // ------------------------------------------------------------------ Infinite Chunk Streaming
        private void UpdateStreamingCenter(Vector3 worldFocus, int immediateCoreRadius)
        {
            Vector2Int hex = HexMath.WorldToHex(worldFocus);
            Vector2Int centerChunk = new Vector2Int(
                HexMath.FloorDiv(hex.x, HexMath.ChunkSize),
                HexMath.FloorDiv(hex.y, HexMath.ChunkSize));

            if (centerChunk == _lastCenterChunk) return;
            _lastCenterChunk = centerChunk;

            var toRemove = new List<Vector2Int>();
            foreach (KeyValuePair<Vector2Int, GameObject> kvp in _chunks)
            {
                int dx = Mathf.Abs(kvp.Key.x - centerChunk.x);
                int dy = Mathf.Abs(kvp.Key.y - centerChunk.y);
                if (dx > StreamRadiusChunks + 1 || dy > StreamRadiusChunks + 1)
                    toRemove.Add(kvp.Key);
            }
            for (int i = 0; i < toRemove.Count; i++)
            {
                Vector2Int k = toRemove[i];
                GameObject go = _chunks[k];
                if (go != null)
                {
                    MeshFilter mf = go.GetComponent<MeshFilter>();
                    if (mf != null && mf.sharedMesh != null) Destroy(mf.sharedMesh);
                    Destroy(go);
                }
                _chunks.Remove(k);
                _weather?.UnregisterChunkSmog(k);
                _fogDirty = true;
            }

            for (int ring = 0; ring <= StreamRadiusChunks; ring++)
            {
                for (int dx = -ring; dx <= ring; dx++)
                {
                    for (int dy = -ring; dy <= ring; dy++)
                    {
                        if (Mathf.Max(Mathf.Abs(dx), Mathf.Abs(dy)) != ring) continue;
                        var cc = new Vector2Int(centerChunk.x + dx, centerChunk.y + dy);
                        if (_chunks.ContainsKey(cc) || !ChunkOverlapsMapBounds(cc)) continue;

                        if (ring <= immediateCoreRadius || ring <= 2) CreateChunkObject(cc);
                        else if (_queuedSet.Add(cc)) _buildQueue.Enqueue(cc);
                    }
                }
            }
        }

        private static WorldSeason DetermineSeedSeason(long seed, WorldBiomePreset preset)
        {
            if (preset == WorldBiomePreset.FrozenPeaks) return WorldSeason.Winter;
            if (preset == WorldBiomePreset.DesertCanyon || preset == WorldBiomePreset.VolcanicCaldera) return WorldSeason.Summer;
            return (WorldSeason)(HexMath.HashHex(seed, 13, 37, 401u) % 4u);
        }

        private void OnApplicationQuit()
        {
#if UNITY_STANDALONE_WIN && !UNITY_EDITOR
            // Avoid Windows HID/iCUE driver shutdown hangs that can leave FactionCommand.exe locking files during launcher updates.
            try { System.Diagnostics.Process.GetCurrentProcess().Kill(); } catch { }
#endif
        }

        private static bool ChunkOverlapsMapBounds(Vector2Int cc)
        {
            if (!HexMath.ActiveMapBounds.enabled) return true;
            int q0 = cc.x * HexMath.ChunkSize;
            int r0 = cc.y * HexMath.ChunkSize;
            for (int dq = 0; dq < HexMath.ChunkSize; dq += 2)
                for (int dr = 0; dr < HexMath.ChunkSize; dr += 2)
                    if (HexMath.ActiveMapBounds.ContainsHex(q0 + dq, r0 + dr)) return true;
            for (int dq = 0; dq < HexMath.ChunkSize; dq++)
            {
                if (HexMath.ActiveMapBounds.ContainsHex(q0 + dq, r0) ||
                    HexMath.ActiveMapBounds.ContainsHex(q0 + dq, r0 + HexMath.ChunkSize - 1))
                    return true;
            }
            return false;
        }

        private void CreateChunkObject(Vector2Int cc)
        {
            var go = new GameObject($"HexChunk_{cc.x}_{cc.y}");
            go.transform.SetParent(_chunksRoot, false);

            var smogPoints = new List<Vector3>();
            var usedSlots = new List<int>(16);
            Mesh mesh = HexChunkBuilder.BuildChunkMesh(ActiveSeed, ActivePreset, cc.x, cc.y, smogPoints, usedSlots);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            go.AddComponent<MeshRenderer>().sharedMaterials = BuildCompactMaterials(usedSlots);
            go.AddComponent<MeshCollider>().sharedMesh = mesh;

            _chunks[cc] = go;
            _weather?.RegisterChunkSmog(cc, smogPoints);
            _fogDirty = true;
        }

        private void ClearChunks()
        {
            _buildQueue.Clear();
            _queuedSet.Clear();
            _rebuildQueue.Clear();
            _rebuildQueuedSet.Clear();
            foreach (KeyValuePair<Vector2Int, GameObject> kvp in _chunks)
            {
                _weather?.UnregisterChunkSmog(kvp.Key);
                if (kvp.Value == null) continue;
                MeshFilter mf = kvp.Value.GetComponent<MeshFilter>();
                if (mf != null && mf.sharedMesh != null) Destroy(mf.sharedMesh);
                Destroy(kvp.Value);
            }
            _chunks.Clear();
        }

        private void UpdateHexHover()
        {
            Camera cam = Camera.main;
            // In Third-Person Over-the-Shoulder View, LMB fires rifle / throws grenade directly via InfantryThirdPersonAimSystem!
            if (ActiveCameraLayer == BattlefieldCameraLayer.ThirdPerson) return;

            Mouse mouse = Mouse.current;
            if (cam == null || mouse == null) return;

            Vector2 mPos = mouse.position.ReadValue();
            Vector3 cPos = cam.transform.position;
            // NaN sentinels never compare greater than anything, so treat "never sampled" as moved explicitly.
            // (Without this, hover never ran, no hex was ever hovered, and map clicks did nothing.)
            bool neverSampled = float.IsNaN(_lastHoverMousePos.x) || float.IsNaN(_lastHoverCamPos.x);
            bool pointerMoved = neverSampled
                || (mPos - _lastHoverMousePos).sqrMagnitude > 1f
                || (cPos - _lastHoverCamPos).sqrMagnitude > 0.002f;
            if (pointerMoved)
            {
                _lastHoverMousePos = mPos;
                _lastHoverCamPos = cPos;

                if (TryScreenRayToHex(cam.ScreenPointToRay(mPos), out Vector2Int hex))
                {
                    if (hex != _lastHoveredHex)
                    {
                        _lastHoveredHex = hex;
                        HoveredTile = HexMath.SampleTile(ActiveSeed, ActivePreset, hex.x, hex.y);
                        HasHoveredTile = true;
                        UpdateHoverPathPreview(hex);
                        OnHoveredTileChanged?.Invoke(HoveredTile);
                    }
                }
            }

            if (_hoverRing != null && HasHoveredTile)
            {
                float ringY = ActiveCameraLayer == BattlefieldCameraLayer.Orbital ? HexMath.OrbitalLayerAltitude - 0.35f
                            : (ActiveCameraLayer == BattlefieldCameraLayer.Air ? HexMath.AirLayerAltitude - 0.25f : HoveredTile.TopY + 0.08f);
                _hoverRing.position = HexMath.HexToWorld(HoveredTile.Q, HoveredTile.R, ringY);
                float s = 1f + 0.03f * Mathf.Sin(Time.unscaledTime * 5f);
                _hoverRing.localScale = new Vector3(s, 1f, s);
            }
        }

        public bool TryScreenRayToHex(Ray ray, out Vector2Int hex)
        {
            hex = default;
            Vector3 hitPoint;
            if (ActiveCameraLayer == BattlefieldCameraLayer.Orbital)
            {
                Plane orbitPlane = new Plane(Vector3.up, Vector3.up * HexMath.OrbitalLayerAltitude);
                if (!orbitPlane.Raycast(ray, out float enter)) return false;
                hitPoint = ray.GetPoint(enter);
            }
            else if (ActiveCameraLayer == BattlefieldCameraLayer.Air)
            {
                Plane airPlane = new Plane(Vector3.up, Vector3.up * HexMath.AirLayerAltitude);
                if (!airPlane.Raycast(ray, out float enter)) return false;
                hitPoint = ray.GetPoint(enter);
            }
            else if (Physics.Raycast(ray, out RaycastHit hit, 280f))
            {
                hitPoint = hit.point;
            }
            else
            {
                Plane plane = new Plane(Vector3.up, Vector3.up * 0.6f);
                if (!plane.Raycast(ray, out float enter)) return false;
                hitPoint = ray.GetPoint(enter);
            }
            hex = HexMath.WorldToHex(hitPoint);
            return true;
        }

        public void InspectTileAtHex(Vector2Int hex)
        {
            SelectedTile = HexMath.SampleTile(ActiveSeed, ActivePreset, hex.x, hex.y);
            HasSelectedTile = true;
            if (_selectedTileRing != null)
            {
                _selectedTileRing.gameObject.SetActive(true);
                _selectedTileRing.position = HexMath.HexToWorld(hex.x, hex.y, SelectedTile.TopY + 0.09f);
            }
            OnTileClicked?.Invoke(SelectedTile);
        }

        public void ClearSelectedTile()
        {
            HasSelectedTile = false;
            if (_selectedTileRing != null) _selectedTileRing.gameObject.SetActive(false);
        }

        private void UpdateHoverPathPreview(Vector2Int destHex)
        {
            if (_pathPreviewLine == null) return;
            if (SelectedUnit == null || SelectedUnit.TeamId != LocalTeamId || SelectedUnit.CurrentWounds <= 0 || destHex == SelectedUnit.AnchorHex)
            {
                _pathPreviewLine.gameObject.SetActive(false);
                return;
            }
            if (!Occupancy.FindTraversablePath(SelectedUnit, destHex, ActiveSeed, ActivePreset, out List<Vector2Int> path, out _))
            {
                _pathPreviewLine.gameObject.SetActive(false);
                return;
            }
            _pathPreviewLine.gameObject.SetActive(true);
            bool usesBonus = false;
            _pathPreviewLine.positionCount = path.Count + 1;
            Vector3 startPos = HexMath.HexToWorld(SelectedUnit.AnchorHex.x, SelectedUnit.AnchorHex.y,
                HexMath.GetDomainWorldY(SelectedUnit.Profile.domainLayer, HexMath.SampleTile(ActiveSeed, ActivePreset, SelectedUnit.AnchorHex.x, SelectedUnit.AnchorHex.y).TopY) + 0.14f);
            _pathPreviewLine.SetPosition(0, startPos);
            for (int i = 0; i < path.Count; i++)
            {
                HexTileData st = HexMath.SampleTile(ActiveSeed, ActivePreset, path[i].x, path[i].y);
                if (st.HasNaturalPath || st.RoadTier == 1 || st.RoadTier == 2) usesBonus = true;
                float y = HexMath.GetDomainWorldY(SelectedUnit.Profile.domainLayer, st.TopY) + 0.14f;
                _pathPreviewLine.SetPosition(i + 1, HexMath.HexToWorld(path[i].x, path[i].y, y));
            }
            _pathPreviewLine.sharedMaterial = usesBonus ? _matPathPreviewBonus : _matPathPreviewNormal;
        }

        private void BuildHoverCursor()
        {
            var go = new GameObject("HexHoverCursor");
            go.transform.SetParent(transform, false);
            _hoverRing = go.transform;

            var mesh = new Mesh { name = "HoverHexRing" };
            var verts = new List<Vector3>();
            var norms = new List<Vector3>();
            var tris = new List<int>();

            float rIn = HexMath.HexRadius * 0.80f;
            float rOut = HexMath.HexRadius * 0.96f;
            for (int i = 0; i < 6; i++)
            {
                float a0 = (60f * i - 30f) * Mathf.Deg2Rad;
                float a1 = (60f * ((i + 1) % 6) - 30f) * Mathf.Deg2Rad;
                Vector3 i0 = new Vector3(Mathf.Cos(a0) * rIn, 0f, Mathf.Sin(a0) * rIn);
                Vector3 i1 = new Vector3(Mathf.Cos(a1) * rIn, 0f, Mathf.Sin(a1) * rIn);
                Vector3 o0 = new Vector3(Mathf.Cos(a0) * rOut, 0f, Mathf.Sin(a0) * rOut);
                Vector3 o1 = new Vector3(Mathf.Cos(a1) * rOut, 0f, Mathf.Sin(a1) * rOut);
                int idx = verts.Count;
                verts.Add(i0); verts.Add(i1); verts.Add(o1); verts.Add(o0);
                norms.Add(Vector3.up); norms.Add(Vector3.up); norms.Add(Vector3.up); norms.Add(Vector3.up);
                tris.Add(idx); tris.Add(idx + 1); tris.Add(idx + 2);
                tris.Add(idx); tris.Add(idx + 2); tris.Add(idx + 3);
            }
            mesh.SetVertices(verts);
            mesh.SetNormals(norms);
            mesh.SetTriangles(tris, 0);
            mesh.RecalculateBounds();

            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            go.AddComponent<MeshRenderer>().sharedMaterial = FactionCommandPalette.CreateUrpLit(
                "HexCursorMat", FactionCommandPalette.BrassBright, 0.1f, 0.5f, FactionCommandPalette.BrassBright * 2.2f);
            go.SetActive(false);

            // Selected tile pin ring + live A* path preview line
            var selGo = new GameObject("HexSelectedCursor");
            selGo.transform.SetParent(transform, false);
            selGo.AddComponent<MeshFilter>().sharedMesh = mesh;
            selGo.AddComponent<MeshRenderer>().sharedMaterial = FactionCommandPalette.CreateUrpLit(
                "HexSelectedMat", FactionCommandPalette.TacticalTeal, 0.1f, 0.5f, FactionCommandPalette.TacticalTeal * 2.4f);
            selGo.SetActive(false);
            _selectedTileRing = selGo.transform;

            var pathGo = new GameObject("AStarPathPreview");
            pathGo.transform.SetParent(transform, false);
            _pathPreviewLine = pathGo.AddComponent<LineRenderer>();
            _pathPreviewLine.useWorldSpace = true;
            _pathPreviewLine.startWidth = 0.14f;
            _pathPreviewLine.endWidth = 0.10f;
            _pathPreviewLine.numCapVertices = 2;
            _pathPreviewLine.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            _pathPreviewLine.receiveShadows = false;
            _matPathPreviewNormal = FactionCommandPalette.CreateUrpLit("PathPreviewNormal", FactionCommandPalette.TacticalTeal, 0.1f, 0.4f, FactionCommandPalette.TacticalTeal * 1.4f);
            _matPathPreviewBonus = FactionCommandPalette.CreateUrpLit("PathPreviewBonus", FactionCommandPalette.ConfirmEmerald, 0.1f, 0.5f, FactionCommandPalette.ConfirmEmerald * 1.8f);
            _pathPreviewLine.sharedMaterial = _matPathPreviewNormal;
            pathGo.SetActive(false);
        }
    }
}
