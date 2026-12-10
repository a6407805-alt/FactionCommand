using System;
using System.Collections.Generic;
using UnityEngine;
using FactionCommand.Core;
using FactionCommand.Turns;

namespace FactionCommand.World
{
    public enum WeatherType
    {
        Clear = 0,
        Rainstorm = 1,
        Sandstorm = 2,
        Blizzard = 3,
        SmogHaze = 4
    }

    public enum LocalTileWeather
    {
        Dry = 0,
        Raining = 1,
        Snowing = 2,
        SandSquall = 3,
        AshCloud = 4
    }

    public enum HexCloudType
    {
        None = 0,
        FairCloud = 1,
        RainCloud = 2,
        SnowCloud = 3,
        SandCloud = 4,
        SmogCloud = 5
    }

    /// <summary>
    /// Per-Tile Atmospheric Cloud Deck (at Air Unit altitude Y = 10.6m), Localized Rain/Snow dropping ONLY onto
    /// the exact ground hex below each rain-cloud tile, Building/Volcano Smog Plumes, and 3D Wind Current Streamers!
    /// </summary>
    public class WeatherAndWindSystem : MonoBehaviour
    {
        public static WeatherAndWindSystem Instance { get; private set; }

        public bool IsActive => _active;
        public WeatherType CurrentWeather { get; private set; } = WeatherType.Clear;
        public WeatherFrontField FrontField { get; } = new WeatherFrontField();
        public float WindAngleDeg { get; private set; } = 35f;
        public float TargetWindAngleDeg { get; private set; } = 35f;
        public float WindStrength { get; private set; } = 0.55f;
        public Vector3 WindVector => new Vector3(Mathf.Sin(WindAngleDeg * Mathf.Deg2Rad), 0f, Mathf.Cos(WindAngleDeg * Mathf.Deg2Rad));
        public int WindKnots => Mathf.RoundToInt(Mathf.Lerp(8f, 98f, WindStrength));

        public event Action OnWeatherOrWindChanged;

        private bool _active;
        private long _seed;
        private WorldBiomePreset _preset;
        private Vector3 _focus;
        private Vector2Int _cloudHexShift; // STRICT TURN-BASED: Clouds shift exact integer hex tiles ONLY on turn advance!
        private Vector2Int _lastCloudCenter;
        private bool _hasCloudCenter;
        private BattlefieldCameraLayer _cameraLayer = BattlefieldCameraLayer.Ground;

        public Vector2Int WindAxialStep => QuantizeWindToAxialDir(TargetWindAngleDeg);

        /// <summary>
        /// Jet streams: lanes of fast air flowing along the wind's hex direction, repeating across the map. Bullets fired
        /// down a lane leave faster and aircraft moving with one are carried extra hexes (see Turns/Core/JetStreams.cs).
        /// Rebuilt from the seed each Battle Round, so every machine gets the same lanes.
        /// </summary>
        public JetStreamField JetStream { get; private set; } = new JetStreamField();

        /// <summary>GUESS: lanes are about 2 hexes wide and 9 hexes apart; air speed 6..18 m/s with wind strength.</summary>
        private int _jetRound = 1;

        private void RebuildJetStreams(int battleRound)
        {
            _jetRound = battleRound;
            Vector2Int step = WindAxialStep;
            Vector3 dir = HexMath.HexToWorld(step.x, step.y, 0f).normalized;
            float hexSpacing = HexMath.HexToWorld(1, 0, 0f).magnitude;
            float period = hexSpacing * 9f;
            // Lanes drift sideways by one hex every round, from a seeded start.
            float phase = HexMath.Hash01(_seed, 41, 43, 1201u) * period + battleRound * hexSpacing;
            JetStream = new JetStreamField
            {
                enabled = true,
                dirX = dir.x,
                dirZ = dir.z,
                period = period,
                phase = phase,
                halfWidth = hexSpacing * 1.0f,
                speed = Mathf.Lerp(6f, 18f, WindStrength),
                strength01 = WindStrength
            };
        }

        public string JetStreamLabel => JetStream != null && JetStream.enabled
            ? $"JET STREAMS: {CompassLabel()} {JetStream.speed:0} M/S{(JetStream.CarryHexes >= 2 ? " (STRONG: AIRCRAFT +2)" : "")}"
            : "JET STREAMS: CALM";

        public static Vector2Int QuantizeWindToAxialDir(float angleDeg)
        {
            Vector3 w = new Vector3(Mathf.Sin(angleDeg * Mathf.Deg2Rad), 0f, Mathf.Cos(angleDeg * Mathf.Deg2Rad));
            int best = 0;
            float bestDot = -2f;
            for (int i = 0; i < 6; i++)
            {
                Vector3 dir = HexMath.HexToWorld(HexMath.AxialDirections[i].x, HexMath.AxialDirections[i].y, 0f).normalized;
                float d = Vector3.Dot(w, dir);
                if (d > bestDot) { bestDot = d; best = i; }
            }
            return HexMath.AxialDirections[best];
        }

        private Transform _cloudsRoot;
        private Transform _smogRoot;
        private GameObject _allCloudsObj;
        private MeshFilter _allCloudsMf;
        private MeshRenderer _allCloudsMr;
        private Mesh _allCloudsMesh;
        private Material[] _allCloudsMats;
        private GameObject _weatherOverlayObj;
        private MeshFilter _weatherOverlayMf;
        private MeshRenderer _weatherOverlayMr;
        private Mesh _weatherOverlayMesh;
        private Material[] _weatherOverlayMats;

        private Material _matSmog;
        private Material _matRain;
        private Material _matSand;
        private Material _matSnow;
        private Material _matHail;
        private Material _matLightning;
        private Material _matCloudRain;
        private Material _matCloudRainUnder;
        private Material _matCloudClear;
        private Material _matCloudClearUnder;
        private Material _matCloudSand;
        private Material _matCloudSnow;

        private Mesh _meshCloudFair;
        private Mesh _meshCloudRain;
        private Mesh _meshCloudStorm;
        private Quaternion _cloudMeshRot = Quaternion.identity;

        private sealed class CachedCloudMesh
        {
            public Vector3[] Verts;
            public Vector3[] Norms;
            public int[][] SubTris;
        }
        private CachedCloudMesh _cachedCloudFair;
        private CachedCloudMesh _cachedCloudRain;
        private CachedCloudMesh _cachedCloudStorm;
        private bool _allCloudsDirty = true;

        private sealed class SmogPuff
        {
            public Transform Tf;
            public MeshRenderer Mr;
            public Vector3 Origin;
            public Vector2Int OriginHex;
            public float Phase;
            public float Speed;
            public float MaxRise;
        }
        private readonly Dictionary<Vector2Int, List<SmogPuff>> _chunkSmog = new Dictionary<Vector2Int, List<SmogPuff>>();

        private sealed class TileCloudVisual
        {
            public GameObject Root;
            public MeshFilter CloudMf;
            public MeshRenderer CloudMr;
            public Transform[] Drops;
            public MeshRenderer[] DropMrs;
            public float[] DropY;
            public Vector2Int BoundHex;
            public HexCloudType CloudType;
        }
        private readonly List<TileCloudVisual> _cloudPool = new List<TileCloudVisual>(260);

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
            if (Instance == null) Instance = this;
            if (_cloudsRoot != null) return;

            _cloudsRoot = new GameObject("PerTileHexClouds").transform;
            _cloudsRoot.SetParent(transform, false);
            _smogRoot = new GameObject("BuildingSmogPlumes").transform;
            _smogRoot.SetParent(transform, false);

            _matSmog       = FactionCommandPalette.CreateUrpLit("SmogPuffMat",   FactionCommandPalette.SmogCloud,         0.02f, 0.08f);
            _matRain       = FactionCommandPalette.CreateUrpLit("WeatherRainMat",FactionCommandPalette.WeatherRain,       0.10f, 0.65f, FactionCommandPalette.WeatherRain * 0.90f);
            _matSand       = FactionCommandPalette.CreateUrpLit("WeatherSandMat",FactionCommandPalette.WeatherSand,       0.05f, 0.15f);
            _matSnow       = FactionCommandPalette.CreateUrpLit("WeatherSnowMat",FactionCommandPalette.WeatherSnow,       0.05f, 0.45f, FactionCommandPalette.WeatherSnow * 0.50f);
            _matHail       = FactionCommandPalette.CreateUrpLit("WeatherHailMat",FactionCommandPalette.WeatherHail,       0.10f, 0.75f, FactionCommandPalette.WeatherHail * 0.65f);
            _matLightning  = FactionCommandPalette.CreateUrpLit("LightningMat",  FactionCommandPalette.HaloIce,           0.10f, 0.80f, FactionCommandPalette.HaloIce * 3.0f);
            _matCloudRain       = FactionCommandPalette.CreateUrpLit("CloudRainMat",       FactionCommandPalette.MutedAsh,          0.02f, 0.24f, FactionCommandPalette.BattleHorizonMist * 0.14f);
            _matCloudRainUnder  = FactionCommandPalette.CreateUrpLit("CloudRainUnderMat",  FactionCommandPalette.BattleFogExplored, 0.04f, 0.18f);
            _matCloudClear      = FactionCommandPalette.CreateUrpLit("CloudClearMat",      FactionCommandPalette.IvoryLight,        0.02f, 0.24f, FactionCommandPalette.IvoryLight * 0.12f);
            _matCloudClearUnder = FactionCommandPalette.CreateUrpLit("CloudClearUnderMat", FactionCommandPalette.MutedAsh,          0.03f, 0.18f);
            _matCloudSand       = FactionCommandPalette.CreateUrpLit("CloudSandMat",       FactionCommandPalette.HexSandWall,       0.04f, 0.14f);
            _matCloudSnow       = FactionCommandPalette.CreateUrpLit("CloudSnowMat",       FactionCommandPalette.SeasonWinterGrass, 0.04f, 0.28f);

            // Batched single-draw-per-material whole-map cloud canopy (ZERO cloud cap / ZERO edge cutoff!)
            _allCloudsObj = new GameObject("AllMapCloudsBatch");
            _allCloudsObj.transform.SetParent(transform, false);
            _allCloudsMf = _allCloudsObj.AddComponent<MeshFilter>();
            _allCloudsMr = _allCloudsObj.AddComponent<MeshRenderer>();
            _allCloudsMr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            _allCloudsMr.receiveShadows = false;
            _allCloudsMesh = new Mesh { name = "AllMapCloudsMesh", indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 };
            _allCloudsMf.sharedMesh = _allCloudsMesh;
            _allCloudsMats = new[]
            {
                _matCloudClear, _matCloudClearUnder,
                _matCloudRain, _matCloudRainUnder,
                _matCloudSnow, _matCloudSand, _matSmog
            };
            _allCloudsMr.sharedMaterials = _allCloudsMats;
            _allCloudsObj.SetActive(false);

            // Ground weather front overlay markers (opaque URP Lit ring/tile indicators per weather type)
            _weatherOverlayObj = new GameObject("WeatherFrontOverlays");
            _weatherOverlayObj.transform.SetParent(transform, false);
            _weatherOverlayMf = _weatherOverlayObj.AddComponent<MeshFilter>();
            _weatherOverlayMr = _weatherOverlayObj.AddComponent<MeshRenderer>();
            _weatherOverlayMr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            _weatherOverlayMr.receiveShadows = false;
            _weatherOverlayMesh = new Mesh { name = "WeatherFrontOverlayMesh", indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 };
            _weatherOverlayMf.sharedMesh = _weatherOverlayMesh;
            _weatherOverlayMats = new[]
            {
                FactionCommandPalette.CreateUrpLit("WxRainOvl",    FactionCommandPalette.WeatherRain,     0.05f, 0.50f, FactionCommandPalette.WeatherRain * 0.16f),
                FactionCommandPalette.CreateUrpLit("WxStormOvl",   FactionCommandPalette.WeatherThunder,  0.08f, 0.45f, FactionCommandPalette.HaloBlue * 0.25f),
                FactionCommandPalette.CreateUrpLit("WxHailOvl",    FactionCommandPalette.WeatherHail,     0.05f, 0.55f, FactionCommandPalette.WeatherHail * 0.16f),
                FactionCommandPalette.CreateUrpLit("WxSnowOvl",    FactionCommandPalette.WeatherSnow,     0.02f, 0.40f, FactionCommandPalette.WeatherSnow * 0.12f),
                FactionCommandPalette.CreateUrpLit("WxBlizzOvl",   FactionCommandPalette.WeatherBlizzard, 0.02f, 0.50f, FactionCommandPalette.WeatherBlizzard * 0.18f),
                FactionCommandPalette.CreateUrpLit("WxFogOvl",     FactionCommandPalette.WeatherFogTint,  0.02f, 0.25f, FactionCommandPalette.WeatherFogTint * 0.12f),
                FactionCommandPalette.CreateUrpLit("WxSandOvl",    FactionCommandPalette.WeatherSand,     0.02f, 0.20f, FactionCommandPalette.WeatherSand * 0.14f),
                FactionCommandPalette.CreateUrpLit("WxHeatOvl",    FactionCommandPalette.WeatherHeatTint, 0.05f, 0.30f, FactionCommandPalette.WeatherHeatTint * 0.28f),
                FactionCommandPalette.CreateUrpLit("WxAshOvl",     FactionCommandPalette.WeatherAshTint,  0.02f, 0.15f, FactionCommandPalette.HexLavaGlow * 0.18f),
            };
            _weatherOverlayMr.sharedMaterials = _weatherOverlayMats;
            _weatherOverlayObj.SetActive(false);

            // Load real Blender-sculpted 3D cumulus & storm cloud FBXs and cache vertex/index arrays ONCE (zero per-turn GC allocations!)
            _meshCloudFair  = LoadBlenderCloudMesh("HexMeshes/HexCloud_Fair",  out Quaternion rotA);
            _meshCloudRain  = LoadBlenderCloudMesh("HexMeshes/HexCloud_Rain",  out _);
            _meshCloudStorm = LoadBlenderCloudMesh("HexMeshes/HexCloud_Storm", out _);
            _cloudMeshRot   = rotA;
            _cachedCloudFair  = CacheCloudMeshData(_meshCloudFair);
            _cachedCloudRain  = CacheCloudMeshData(_meshCloudRain);
            _cachedCloudStorm = CacheCloudMeshData(_meshCloudStorm);

            // Pool precipitation drops around focus + render ALL map clouds together in _allCloudsObj!
            var rng = new System.Random(4409);
            for (int i = 0; i < 260; i++)
            {
                var root = new GameObject($"HexPrecipTile_{i}");
                root.transform.SetParent(_cloudsRoot, false);

                // 3 localized rain/snow streaks dropping strictly INSIDE this 1 hex tile!
                var drops = new Transform[3];
                var dropMrs = new MeshRenderer[3];
                var dropY = new float[3];
                Vector2[] dropXZ = { new Vector2(-0.32f, 0.24f), new Vector2(0.30f, -0.20f), new Vector2(0.02f, -0.35f) };
                for (int d = 0; d < 3; d++)
                {
                    GameObject dg = GameObject.CreatePrimitive(PrimitiveType.Cube);
                    Destroy(dg.GetComponent<Collider>());
                    dg.transform.SetParent(root.transform, false);
                    dg.transform.localPosition = new Vector3(dropXZ[d].x, -2f - d * 2.8f, dropXZ[d].y);
                    MeshRenderer dmr = dg.GetComponent<MeshRenderer>();
                    dmr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                    dmr.receiveShadows = false;
                    drops[d] = dg.transform;
                    dropMrs[d] = dmr;
                    dropY[d] = -(float)(rng.NextDouble() * 8.5 + 0.6);
                }

                root.SetActive(false);
                _cloudPool.Add(new TileCloudVisual
                {
                    Root = root,
                    Drops = drops,
                    DropMrs = dropMrs,
                    DropY = dropY
                });
            }

            _cloudsRoot.gameObject.SetActive(false);
        }

        public void InitializeForWorld(long seed, WorldBiomePreset preset)
        {
            if (Instance == null) Instance = this;
            EnsureInitialized();
            ClearAllSmog();
            _seed = seed;
            _preset = preset;
            _active = true;
            _focus = Vector3.zero;
            _cloudHexShift = Vector2Int.zero;
            _hasCloudCenter = false;

            WindAngleDeg = (HexMath.HashHex(seed, 17, 29, 1u) % 360u);
            TargetWindAngleDeg = WindAngleDeg;
            WindStrength = 0.48f + HexMath.Hash01(seed, 19, 31, 2u) * 0.36f;
            RebuildJetStreams(1);

            FrontField.Initialize(seed, HexMath.ActiveMapBounds, (int)HexMath.ActiveSeason, (int)preset, HexMath.VolcanoHexes, FactionCommandBalanceConfig.Active);

            // Predetermine starting weather deterministically from seed + predetermined season + preset
            uint wxRoll = HexMath.HashHex(seed, 53, 71, 619u) % 100u;
            if (preset == WorldBiomePreset.DesertCanyon)
                CurrentWeather = wxRoll < 55u ? WeatherType.Sandstorm : WeatherType.Clear;
            else if (preset == WorldBiomePreset.FrozenPeaks || HexMath.ActiveSeason == WorldSeason.Winter)
                CurrentWeather = wxRoll < 65u ? WeatherType.Blizzard : WeatherType.Clear;
            else if (preset == WorldBiomePreset.StormShattered || preset == WorldBiomePreset.Archipelago)
                CurrentWeather = wxRoll < 70u ? WeatherType.Rainstorm : WeatherType.SmogHaze;
            else if (HexMath.ActiveSeason == WorldSeason.Summer)
                CurrentWeather = wxRoll < 55u ? WeatherType.Clear : (wxRoll < 80u ? WeatherType.Rainstorm : WeatherType.SmogHaze);
            else if (HexMath.ActiveSeason == WorldSeason.Fall)
                CurrentWeather = wxRoll < 55u ? WeatherType.Rainstorm : (wxRoll < 80u ? WeatherType.Clear : WeatherType.SmogHaze);
            else
                CurrentWeather = wxRoll < 50u ? WeatherType.Clear : WeatherType.Rainstorm;

            _smogRoot.gameObject.SetActive(true);
            SetCameraLayer(_cameraLayer);
            ApplyWeatherVisuals();
            RebuildAllMapCloudsMeshIfVisible();
            RefreshPerTileClouds();
            RebuildWeatherOverlays();
            OnWeatherOrWindChanged?.Invoke();
        }

        public void SetCameraLayer(BattlefieldCameraLayer layer)
        {
            _cameraLayer = layer;
            if (!_active) return;

            bool showClouds = layer != BattlefieldCameraLayer.Underground;
            if (_cloudsRoot != null) _cloudsRoot.gameObject.SetActive(showClouds);
            bool showAllClouds = layer == BattlefieldCameraLayer.Air || layer == BattlefieldCameraLayer.Orbital;
            if (_allCloudsObj != null) _allCloudsObj.SetActive(showAllClouds);
            if (showAllClouds && _allCloudsDirty) RebuildAllMapCloudsMesh();
            if (_weatherOverlayObj != null) _weatherOverlayObj.SetActive(layer != BattlefieldCameraLayer.Underground);

            if (_smogRoot != null)
                _smogRoot.gameObject.SetActive(layer != BattlefieldCameraLayer.Underground);

            RefreshPerTileClouds();
        }

        public void Deactivate()
        {
            _active = false;
            if (_cloudsRoot != null) _cloudsRoot.gameObject.SetActive(false);
            if (_allCloudsObj != null) _allCloudsObj.SetActive(false);
            if (_smogRoot != null) _smogRoot.gameObject.SetActive(false);
            if (_weatherOverlayObj != null) _weatherOverlayObj.SetActive(false);
        }

        public void SetFocus(Vector3 worldFocus) => _focus = worldFocus;
        public void ReapplyVisuals() => ApplyWeatherVisuals();

        private bool IsNearVolcano(int q, int r)
        {
            int maxR = FactionCommandBalanceConfig.Active.AshFallVolcanoRadius;
            var hk = new HexKey(q, r);
            for (int i = 0; i < HexMath.VolcanoHexes.Count; i++)
                if (HexKey.Distance(hk, HexMath.VolcanoHexes[i]) <= maxR) return true;
            return false;
        }

        public WeatherFrontKind GetFrontAt(int q, int r)
        {
            if (!_active) return WeatherFrontKind.Clear;
            if (HexMath.ActiveMapBounds.enabled && !HexMath.ActiveMapBounds.ContainsHex(q, r)) return WeatherFrontKind.Clear;
            HexTileData t = HexMath.SampleTile(_seed, _preset, q, r);
            Vector3 wp = HexMath.HexToWorld(q, r, 0f);
            return FrontField.SampleAt(wp.x, wp.z, (int)t.Biome, IsNearVolcano(q, r));
        }

        /// <summary>Shared continuous cloud-density field used both by cloud spawning and jet-stream cloud-avoidance bending (Part D2).</summary>
        public float GetCloudDensityAtWorld(float worldX, float worldZ)
        {
            float shiftX = worldX - (_cloudHexShift.x + _cloudHexShift.y * 0.5f) * 1.7320508f;
            float shiftZ = worldZ - _cloudHexShift.y * 1.5f;
            float sx = shiftX * 0.085f;
            float sz = shiftZ * 0.085f;
            float n1 = Mathf.PerlinNoise(sx + 17.3f + (_seed & 0xFF) * 0.13f, sz + 29.1f + ((_seed >> 8) & 0xFF) * 0.17f);
            float n2 = Mathf.PerlinNoise(sx * 2.1f + 5.4f, sz * 2.1f - 8.2f);
            return n1 * 0.72f + n2 * 0.28f;
        }

        public HexCloudType GetHexCloudType(int q, int r)
        {
            if (!_active) return HexCloudType.None;
            if (HexMath.ActiveMapBounds.enabled && !HexMath.ActiveMapBounds.ContainsHex(q, r)) return HexCloudType.None;

            WeatherFrontKind fk = GetFrontAt(q, r);
            if (fk != WeatherFrontKind.Clear)
            {
                switch (fk)
                {
                    case WeatherFrontKind.Rain:
                    case WeatherFrontKind.Thunderstorm:
                    case WeatherFrontKind.Hail:      return HexCloudType.RainCloud;
                    case WeatherFrontKind.Snow:
                    case WeatherFrontKind.Blizzard:  return HexCloudType.SnowCloud;
                    case WeatherFrontKind.Sandstorm: return HexCloudType.SandCloud;
                    case WeatherFrontKind.AshFall:   return HexCloudType.SmogCloud;
                    case WeatherFrontKind.Fog:       return HexCloudType.FairCloud;
                    case WeatherFrontKind.Heatwave:  return HexCloudType.None;
                }
            }

            Vector3 wp = HexMath.HexToWorld(q, r, 0f);
            float density = GetCloudDensityAtWorld(wp.x, wp.z);
            return density > 0.68f ? HexCloudType.FairCloud : HexCloudType.None;
        }

        public int GetAirCloudSeverity(int q, int r)
        {
            WeatherFrontKind fk = GetFrontAt(q, r);
            if (fk != WeatherFrontKind.Clear)
                return WeatherFrontField.AirSeverity(fk);
            return GetHexCloudType(q, r) == HexCloudType.FairCloud ? 1 : 0;
        }

        public LocalTileWeather GetLocalTileWeather(int q, int r)
        {
            WeatherFrontKind fk = GetFrontAt(q, r);
            switch (fk)
            {
                case WeatherFrontKind.Rain:
                case WeatherFrontKind.Thunderstorm:
                case WeatherFrontKind.Hail:      return LocalTileWeather.Raining;
                case WeatherFrontKind.Snow:
                case WeatherFrontKind.Blizzard:  return LocalTileWeather.Snowing;
                case WeatherFrontKind.Sandstorm: return LocalTileWeather.SandSquall;
                case WeatherFrontKind.AshFall:   return LocalTileWeather.AshCloud;
                default:                         return LocalTileWeather.Dry;
            }
        }

        public int GetLocalVisionPenalty(int q, int r)
        {
            WeatherFrontKind fk = GetFrontAt(q, r);
            return WeatherFrontField.VisionPenalty(fk);
        }

        public string LocalWeatherLabel(int q, int r)
        {
            WeatherFrontKind fk = GetFrontAt(q, r);
            if (fk != WeatherFrontKind.Clear)
                return WeatherFrontField.DisplayName(fk);
            HexCloudType ct = GetHexCloudType(q, r);
            return ct == HexCloudType.FairCloud ? "FAIR CLOUD OVERHEAD (DRY · AIR COVER)" : "CLEAR & DRY TILE (OPEN SKY)";
        }

        public void AdvanceTurnWindAndWeather(int battleRound)
        {
            if (!_active) return;

            uint h = HexMath.HashHex(_seed, battleRound, 77, 909u);
            float stepDeg = 25f + (h % 41u);
            float dirSign = ((h >> 8) & 1u) == 0 ? 1f : -1f;
            TargetWindAngleDeg = (TargetWindAngleDeg + stepDeg * dirSign + 360f) % 360f;
            WindStrength = Mathf.Clamp(WindStrength + (HexMath.Hash01(_seed, battleRound, 83, 913u) - 0.5f) * 0.35f, 0.25f, 1.0f);

            int tileStep = WindStrength > 0.78f ? 2 : 1;
            _cloudHexShift += WindAxialStep * tileStep;
            _hasCloudCenter = false;
            RebuildJetStreams(battleRound);

            Vector3 wv = new Vector3(Mathf.Sin(TargetWindAngleDeg * Mathf.Deg2Rad), 0f, Mathf.Cos(TargetWindAngleDeg * Mathf.Deg2Rad));
            FrontField.AdvanceTurn(_seed, battleRound, wv.x, wv.z, HexMath.ActiveMapBounds, (int)HexMath.ActiveSeason, (int)_preset, HexMath.VolcanoHexes, FactionCommandBalanceConfig.Active);

            if (battleRound % 2 == 0)
            {
                float r = HexMath.Hash01(_seed, battleRound, 97, 955u);
                if (HexMath.ActiveSeason == WorldSeason.Winter || _preset == WorldBiomePreset.FrozenPeaks)
                    CurrentWeather = r < 0.68f ? WeatherType.Blizzard : WeatherType.Clear;
                else if (_preset == WorldBiomePreset.DesertCanyon)
                    CurrentWeather = r < 0.58f ? WeatherType.Sandstorm : (r < 0.85f ? WeatherType.Clear : WeatherType.SmogHaze);
                else if (HexMath.ActiveSeason == WorldSeason.Summer)
                    CurrentWeather = r < 0.48f ? WeatherType.Clear : (r < 0.78f ? WeatherType.SmogHaze : WeatherType.Rainstorm);
                else if (HexMath.ActiveSeason == WorldSeason.Fall)
                {
                    WindStrength = Mathf.Clamp(WindStrength + 0.18f, 0.35f, 1.0f);
                    CurrentWeather = r < 0.55f ? WeatherType.Rainstorm : WeatherType.SmogHaze;
                }
                else
                    CurrentWeather = (WeatherType)(HexMath.HashHex(_seed, battleRound, 101, 977u) % 5u);
            }

            ApplyWeatherVisuals();
            RebuildAllMapCloudsMeshIfVisible();
            RefreshPerTileClouds();
            RebuildWeatherOverlays();
            OnWeatherOrWindChanged?.Invoke();
        }

        public void ForceWeatherAndWindBoost(WeatherType weather, float minWindStrength)
        {
            if (!_active) return;
            CurrentWeather = weather;
            WindStrength = Mathf.Max(WindStrength, Mathf.Clamp01(minWindStrength));
            JetStream.speed = Mathf.Lerp(6f, 18f, WindStrength);
            JetStream.strength01 = WindStrength;
            ApplyWeatherVisuals();
            RebuildAllMapCloudsMeshIfVisible();
            RefreshPerTileClouds();
            OnWeatherOrWindChanged?.Invoke();
        }

        public void ApplySeasonWeatherShift(WorldSeason season)
        {
            if (!_active) return;
            switch (season)
            {
                case WorldSeason.Winter: CurrentWeather = WeatherType.Blizzard;  WindStrength = Mathf.Max(WindStrength, 0.65f); break;
                case WorldSeason.Fall:   CurrentWeather = WeatherType.Rainstorm; WindStrength = Mathf.Max(WindStrength, 0.70f); break;
                case WorldSeason.Summer: CurrentWeather = WeatherType.Clear;     break;
                default:                 CurrentWeather = WeatherType.Rainstorm; break;
            }
            ApplyWeatherVisuals();
            RebuildAllMapCloudsMeshIfVisible();
            RefreshPerTileClouds();
            OnWeatherOrWindChanged?.Invoke();
        }

        public void CycleWeatherManual()
        {
            CurrentWeather = (WeatherType)(((int)CurrentWeather + 1) % 5);
            TargetWindAngleDeg = (TargetWindAngleDeg + 35f) % 360f;
            Vector3 wv = new Vector3(Mathf.Sin(TargetWindAngleDeg * Mathf.Deg2Rad), 0f, Mathf.Cos(TargetWindAngleDeg * Mathf.Deg2Rad));
            FrontField.AdvanceTurn(_seed, _jetRound + 1, wv.x, wv.z, HexMath.ActiveMapBounds, (int)HexMath.ActiveSeason, (int)_preset, HexMath.VolcanoHexes, FactionCommandBalanceConfig.Active);
            RebuildJetStreams(_jetRound);
            ApplyWeatherVisuals();
            RebuildAllMapCloudsMeshIfVisible();
            RefreshPerTileClouds();
            RebuildWeatherOverlays();
            OnWeatherOrWindChanged?.Invoke();
        }

        public void RegisterChunkSmog(Vector2Int chunkCoord, List<Vector3> buildingOrigins)
        {
            EnsureInitialized();
            UnregisterChunkSmog(chunkCoord);
            if (buildingOrigins == null || buildingOrigins.Count == 0) return;

            var list = new List<SmogPuff>();
            int limit = Mathf.Min(buildingOrigins.Count, 3);
            for (int b = 0; b < limit; b++)
            {
                Vector3 origin = buildingOrigins[b];
                Vector2Int hex = HexMath.WorldToHex(origin);
                for (int p = 0; p < 4; p++)
                {
                    GameObject puff = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                    puff.name = $"Smog_{chunkCoord.x}_{chunkCoord.y}_{b}_{p}";
                    Destroy(puff.GetComponent<Collider>());
                    puff.transform.SetParent(_smogRoot, false);
                    MeshRenderer mr = puff.GetComponent<MeshRenderer>();
                    mr.sharedMaterial = _matSmog;
                    mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                    mr.receiveShadows = false;

                    list.Add(new SmogPuff
                    {
                        Tf = puff.transform,
                        Mr = mr,
                        Origin = origin,
                        OriginHex = hex,
                        Phase = p / 4f,
                        Speed = 0.24f + (p % 2) * 0.04f,
                        MaxRise = 4.6f + (b % 2) * 1.4f // Rises high toward Air layer!
                    });
                }
            }
            _chunkSmog[chunkCoord] = list;
        }

        public void UnregisterChunkSmog(Vector2Int chunkCoord)
        {
            if (!_chunkSmog.TryGetValue(chunkCoord, out List<SmogPuff> list)) return;
            for (int i = 0; i < list.Count; i++)
                if (list[i].Tf != null) Destroy(list[i].Tf.gameObject);
            _chunkSmog.Remove(chunkCoord);
        }

        private void ClearAllSmog()
        {
            foreach (KeyValuePair<Vector2Int, List<SmogPuff>> kvp in _chunkSmog)
            {
                for (int i = 0; i < kvp.Value.Count; i++)
                    if (kvp.Value[i].Tf != null) Destroy(kvp.Value[i].Tf.gameObject);
            }
            _chunkSmog.Clear();
        }

        private void RefreshPerTileClouds()
        {
            if (!_active || _cloudPool.Count == 0) return;

            Vector2Int centerHex = HexMath.WorldToHex(_focus);
            _lastCloudCenter = centerHex;
            _hasCloudCenter = true;
            int used = 0;
            // Air View shows full atmospheric cloud tiles; Ground View shows slightly tighter/cleaner high deck so ground stays readable!
            float cloudScale = _cameraLayer == BattlefieldCameraLayer.Air ? 1.05f
                             : (_cameraLayer == BattlefieldCameraLayer.Orbital ? 0.92f : 0.78f);

            const int scanR = 17;
            for (int dq = -scanR; dq <= scanR && used < _cloudPool.Count; dq++)
            {
                int rMin = Mathf.Max(-scanR, -dq - scanR);
                int rMax = Mathf.Min(scanR, -dq + scanR);
                for (int dr = rMin; dr <= rMax && used < _cloudPool.Count; dr++)
                {
                    int q = centerHex.x + dq;
                    int r = centerHex.y + dr;
                    if (HexMath.ActiveMapBounds.enabled && !HexMath.ActiveMapBounds.ContainsHex(q, r)) continue;
                    HexCloudType ct = GetHexCloudType(q, r);
                    if (ct == HexCloudType.None) continue;

                    TileCloudVisual vis = _cloudPool[used++];
                    vis.BoundHex = new Vector2Int(q, r);
                    vis.CloudType = ct;
                    vis.Root.SetActive(true);

                    Vector3 wp = HexMath.HexToWorld(q, r, HexMath.AirLayerAltitude);
                    vis.Root.transform.position = wp;
                    vis.Root.transform.localScale = Vector3.one * cloudScale;

                    Material dMat = _matRain;
                    Vector3 dScale = new Vector3(0.018f, 0.48f, 0.018f);
                    bool precip = ct != HexCloudType.FairCloud;

                    switch (ct)
                    {
                        case HexCloudType.RainCloud:  dMat = _matRain; dScale = new Vector3(0.018f, 0.48f, 0.018f); break;
                        case HexCloudType.SnowCloud:  dMat = _matSnow; dScale = new Vector3(0.14f, 0.14f, 0.14f); break;
                        case HexCloudType.SandCloud:  dMat = _matSand; dScale = new Vector3(0.06f, 0.05f, 0.55f); break;
                        case HexCloudType.SmogCloud:  dMat = _matSmog; dScale = new Vector3(0.09f, 0.06f, 0.35f); break;
                    }
                    for (int d = 0; d < vis.Drops.Length; d++)
                    {
                        vis.Drops[d].gameObject.SetActive(precip);
                        vis.DropMrs[d].sharedMaterial = dMat;
                        vis.Drops[d].localScale = dScale;
                    }
                }
            }

            for (int i = used; i < _cloudPool.Count; i++)
                _cloudPool[i].Root.SetActive(false);
        }

        private void RebuildAllMapCloudsMeshIfVisible()
        {
            _allCloudsDirty = true;
            if (_cameraLayer == BattlefieldCameraLayer.Air || _cameraLayer == BattlefieldCameraLayer.Orbital)
                RebuildAllMapCloudsMesh();
        }

        private static CachedCloudMesh CacheCloudMeshData(Mesh m)
        {
            if (m == null || !m.isReadable) return null;
            int sc = m.subMeshCount;
            var sub = new int[sc][];
            for (int s = 0; s < sc; s++) sub[s] = m.GetTriangles(s);
            return new CachedCloudMesh
            {
                Verts = m.vertices,
                Norms = m.normals,
                SubTris = sub
            };
        }

        /// <summary>Merges EVERY cloud tile across the entire map into one batched GPU mesh using pre-cached arrays (zero per-tile allocations).</summary>
        private void RebuildAllMapCloudsMesh()
        {
            if (!_active || _allCloudsMesh == null) return;
            _allCloudsDirty = false;
            MapBounds b = HexMath.ActiveMapBounds;
            int minCol = b.enabled ? b.minCol : -25;
            int maxCol = b.enabled ? b.maxCol : 25;
            int minR = b.enabled ? b.minR : -25;
            int maxR = b.enabled ? b.maxR : 25;

            var verts = new List<Vector3>(32768);
            var norms = new List<Vector3>(32768);
            var subTris = new List<int>[7];
            for (int i = 0; i < 7; i++) subTris[i] = new List<int>(4096);

            Quaternion[] preRot = new Quaternion[6];
            for (int rIdx = 0; rIdx < 6; rIdx++)
                preRot[rIdx] = _cloudMeshRot * Quaternion.Euler(0f, 0f, rIdx * 60f);

            for (int row = minR; row <= maxR; row++)
            {
                for (int col = minCol; col <= maxCol; col++)
                {
                    MapBounds.OffsetToAxial(col, row, out int q, out int r);
                    HexCloudType ct = GetHexCloudType(q, r);
                    if (ct == HexCloudType.None) continue;

                    CachedCloudMesh src = _cachedCloudFair;
                    int topSlot = 0, underSlot = 1;
                    switch (ct)
                    {
                        case HexCloudType.RainCloud:
                            topSlot = 2; underSlot = 3;
                            src = ((HexMath.HashHex(_seed, q, r, 73u) % 3u) == 0u && _cachedCloudStorm != null) ? _cachedCloudStorm : _cachedCloudRain;
                            break;
                        case HexCloudType.SnowCloud:
                            topSlot = 4; underSlot = 1; src = _cachedCloudRain; break;
                        case HexCloudType.SandCloud:
                            topSlot = 5; underSlot = 3; src = _cachedCloudRain; break;
                        case HexCloudType.SmogCloud:
                            topSlot = 6; underSlot = 3; src = _cachedCloudStorm != null ? _cachedCloudStorm : _cachedCloudRain; break;
                    }
                    if (src == null) continue;

                    Vector3 wp = HexMath.HexToWorld(q, r, HexMath.AirLayerAltitude);
                    Quaternion rot = preRot[HexMath.HashHex(_seed, q, r, 31u) % 6u];
                    Vector3[] sv = src.Verts;
                    Vector3[] sn = src.Norms;
                    int baseIdx = verts.Count;
                    for (int i = 0; i < sv.Length; i++)
                    {
                        verts.Add(wp + rot * (sv[i] * 1.18f));
                        norms.Add(rot * (i < sn.Length ? sn[i] : Vector3.up));
                    }
                    int sc = src.SubTris.Length;
                    for (int s = 0; s < sc; s++)
                    {
                        int dstSlot = s == 0 ? topSlot : underSlot;
                        int[] st = src.SubTris[s];
                        List<int> dst = subTris[dstSlot];
                        for (int t = 0; t < st.Length; t++) dst.Add(baseIdx + st[t]);
                    }
                }
            }

            _allCloudsMesh.Clear();
            _allCloudsMesh.subMeshCount = 7;
            _allCloudsMesh.SetVertices(verts);
            _allCloudsMesh.SetNormals(norms);
            for (int i = 0; i < 7; i++) _allCloudsMesh.SetTriangles(subTris[i], i, calculateBounds: false);
            _allCloudsMesh.RecalculateBounds();
        }

        private void ApplyWeatherVisuals()
        {
            if (!_active) return;

            Color fogCol = FactionCommandPalette.BattleHorizonMist;
            if (_cameraLayer == BattlefieldCameraLayer.Orbital)
                fogCol = FactionCommandPalette.CosmicAbyss;
            else if (_cameraLayer == BattlefieldCameraLayer.Underground)
                fogCol = FactionCommandPalette.VoidInk;
            else
            {
                switch (CurrentWeather)
                {
                    case WeatherType.Sandstorm: fogCol = Color.Lerp(FactionCommandPalette.BattleHorizonMist, FactionCommandPalette.HexSandWall, 0.30f); break;
                    case WeatherType.SmogHaze:  fogCol = Color.Lerp(FactionCommandPalette.BattleHorizonMist, FactionCommandPalette.SmogCloud, 0.30f); break;
                    case WeatherType.Blizzard:  fogCol = Color.Lerp(FactionCommandPalette.BattleHorizonMist, FactionCommandPalette.WeatherBlizzard, 0.25f); break;
                }
            }

            RenderSettings.fogMode = _cameraLayer == BattlefieldCameraLayer.Underground ? FogMode.ExponentialSquared : FogMode.Linear;
            RenderSettings.fogColor = fogCol;
            if (_cameraLayer == BattlefieldCameraLayer.Underground) RenderSettings.fogDensity = 0.0090f;
            Camera cam = Camera.main;
            if (cam != null) cam.backgroundColor = fogCol;
        }

        private void Update()
        {
            if (!_active) return;

            float dt = Time.deltaTime;
            WindAngleDeg = Mathf.LerpAngle(WindAngleDeg, TargetWindAngleDeg, 1f - Mathf.Exp(-2.5f * dt));
            Vector3 windDir = WindVector;

            // STRICT TURN-BASED: Clouds NEVER drift during your turn — only refresh pool when camera pans to a new hex!
            Vector2Int curFocusHex = HexMath.WorldToHex(_focus);
            if (!_hasCloudCenter || HexMath.HexDistance(curFocusHex, _lastCloudCenter) >= 2)
            {
                _lastCloudCenter = curFocusHex;
                _hasCloudCenter = true;
                RefreshPerTileClouds();
            }

            // 1. Animate industrial building & volcano smog plumes rising toward Air altitude & bending downwind
            if (_smogRoot != null && _smogRoot.gameObject.activeSelf)
            {
                float smogBoost = CurrentWeather == WeatherType.SmogHaze ? 1.25f : 1.0f;
                HexFogOfWarSystem fogSys = HexFogOfWarSystem.Instance;
                foreach (KeyValuePair<Vector2Int, List<SmogPuff>> kvp in _chunkSmog)
                {
                    List<SmogPuff> list = kvp.Value;
                    for (int i = 0; i < list.Count; i++)
                    {
                        SmogPuff sp = list[i];
                        if (sp.Tf == null) continue;
                        bool visible = fogSys == null || fogSys.GetVisibility(sp.OriginHex.x, sp.OriginHex.y) != HexVisibilityState.Unexplored;
                        if (sp.Mr != null && sp.Mr.enabled != visible) sp.Mr.enabled = visible;
                        if (!visible) continue;

                        sp.Phase = (sp.Phase + dt * sp.Speed) % 1f;
                        float t = sp.Phase;
                        float rise = t * sp.MaxRise * smogBoost;
                        float drift = Mathf.Pow(t, 1.35f) * (1.2f + WindStrength * 3.0f);
                        float swirl = Mathf.Sin(Time.time * 2.2f + i) * 0.12f * t;
                        Vector3 side = new Vector3(-windDir.z, 0f, windDir.x);

                        sp.Tf.position = sp.Origin + Vector3.up * rise + windDir * drift + side * swirl;
                        float radius = Mathf.Sin(t * Mathf.PI) * (0.16f + t * 0.30f) * smogBoost;
                        sp.Tf.localScale = new Vector3(radius * 1.15f, radius * 0.85f, radius * 1.15f);
                    }
                }
            }

            // 2. Animate localized rain/snow dropping strictly under each raining hex cloud tile!
            if (_cloudsRoot != null && _cloudsRoot.gameObject.activeSelf)
            {
                Quaternion dropTilt = Quaternion.LookRotation(windDir, Vector3.up) * Quaternion.Euler(16f * WindStrength, 0f, 0f);
                float fallSpeed = CurrentWeather == WeatherType.Rainstorm ? 11.5f
                                : (CurrentWeather == WeatherType.SmogHaze ? 3.0f : 5.2f);
                for (int i = 0; i < _cloudPool.Count; i++)
                {
                    TileCloudVisual vis = _cloudPool[i];
                    if (!vis.Root.activeSelf || vis.CloudType == HexCloudType.FairCloud) continue;
                    for (int d = 0; d < vis.Drops.Length; d++)
                    {
                        vis.DropY[d] -= fallSpeed * dt;
                        if (vis.DropY[d] < -9.5f) vis.DropY[d] = -0.45f;
                        Vector3 lp = vis.Drops[d].localPosition;
                        lp.y = vis.DropY[d];
                        vis.Drops[d].localPosition = lp;
                        vis.Drops[d].rotation = dropTilt;
                    }
                }
            }
        }

        /// <summary>Rebuilds batched opaque inset hex markers on every tile inside an active weather front (Part E2).</summary>
        public void RebuildWeatherOverlays()
        {
            if (_weatherOverlayMesh == null || FrontField.Fronts.Count == 0)
            {
                _weatherOverlayMesh?.Clear();
                return;
            }
            var verts = new List<Vector3>(4096);
            var norms = new List<Vector3>(4096);
            var subTris = new List<int>[9];
            for (int i = 0; i < 9; i++) subTris[i] = new List<int>(512);

            MapBounds b = HexMath.ActiveMapBounds;
            var tileKinds = new Dictionary<Vector2Int, WeatherFrontKind>(512);
            var tileWorlds = new Dictionary<Vector2Int, (float topY, Vector3 wp)>(512);
            for (int f = 0; f < FrontField.Fronts.Count; f++)
            {
                WeatherFront wf = FrontField.Fronts[f];
                int rHex = Mathf.CeilToInt(Mathf.Max(wf.radiusMajor, wf.radiusMinor) / 1.5f) + 1;
                Vector2Int cHex = HexMath.WorldToHex(new Vector3(wf.centerX, 0f, wf.centerZ));
                for (int dq = -rHex; dq <= rHex; dq++)
                {
                    int rMin = Mathf.Max(-rHex, -dq - rHex);
                    int rMax = Mathf.Min(rHex, -dq + rHex);
                    for (int dr = rMin; dr <= rMax; dr++)
                    {
                        var h = new Vector2Int(cHex.x + dq, cHex.y + dr);
                        if (b.enabled && !b.ContainsHex(h.x, h.y)) continue;
                        if (tileKinds.ContainsKey(h)) continue;
                        Vector3 wp = HexMath.HexToWorld(h.x, h.y, 0f);
                        if (!wf.ContainsWorld(wp.x, wp.z)) continue;
                        HexTileData tile = HexMath.SampleTile(_seed, _preset, h.x, h.y);
                        if (!WeatherFrontField.IsAllowedInBiome(wf.kind, (int)tile.Biome, IsNearVolcano(h.x, h.y))) continue;
                        tileKinds[h] = wf.kind;
                        tileWorlds[h] = (tile.TopY, wp);
                    }
                }
            }

            Vector2Int[] edgeDirs =
            {
                new Vector2Int(1, 0), new Vector2Int(0, 1), new Vector2Int(-1, 1),
                new Vector2Int(-1, 0), new Vector2Int(0, -1), new Vector2Int(1, -1)
            };
            const float rIn = HexMath.HexRadius * 0.89f;
            const float rOut = HexMath.HexRadius * 0.96f;

            foreach (KeyValuePair<Vector2Int, WeatherFrontKind> kv in tileKinds)
            {
                Vector2Int h = kv.Key;
                WeatherFrontKind kind = kv.Value;
                int slot = Mathf.Clamp((int)kind - 1, 0, 8);
                (float topY, Vector3 wp) info = tileWorlds[h];
                float y = info.topY + 0.032f;

                // Clean perimeter contour border around each active weather front (no noisy interior dots)
                for (int edge = 0; edge < 6; edge++)
                {
                    Vector2Int nb = h + edgeDirs[edge];
                    if (tileKinds.TryGetValue(nb, out WeatherFrontKind nbKind) && nbKind == kind) continue;
                    float a0 = (60f * edge - 30f) * Mathf.Deg2Rad;
                    float a1 = (60f * ((edge + 1) % 6) - 30f) * Mathf.Deg2Rad;
                    int idx = verts.Count;
                    verts.Add(new Vector3(info.wp.x + Mathf.Cos(a0) * rIn,  y, info.wp.z + Mathf.Sin(a0) * rIn));
                    verts.Add(new Vector3(info.wp.x + Mathf.Cos(a1) * rIn,  y, info.wp.z + Mathf.Sin(a1) * rIn));
                    verts.Add(new Vector3(info.wp.x + Mathf.Cos(a1) * rOut, y, info.wp.z + Mathf.Sin(a1) * rOut));
                    verts.Add(new Vector3(info.wp.x + Mathf.Cos(a0) * rOut, y, info.wp.z + Mathf.Sin(a0) * rOut));
                    norms.Add(Vector3.up); norms.Add(Vector3.up); norms.Add(Vector3.up); norms.Add(Vector3.up);
                    subTris[slot].Add(idx); subTris[slot].Add(idx + 1); subTris[slot].Add(idx + 2);
                    subTris[slot].Add(idx); subTris[slot].Add(idx + 2); subTris[slot].Add(idx + 3);
                }
            }

            _weatherOverlayMesh.Clear();
            _weatherOverlayMesh.subMeshCount = 9;
            _weatherOverlayMesh.SetVertices(verts);
            _weatherOverlayMesh.SetNormals(norms);
            for (int i = 0; i < 9; i++) _weatherOverlayMesh.SetTriangles(subTris[i], i, calculateBounds: false);
            _weatherOverlayMesh.RecalculateBounds();
        }

        private static Mesh LoadBlenderCloudMesh(string resourcePath, out Quaternion rot)
        {
            rot = Quaternion.identity;
            GameObject prefab = Resources.Load<GameObject>(resourcePath);
            if (prefab != null)
            {
                MeshFilter mf = prefab.GetComponentInChildren<MeshFilter>();
                if (mf != null && mf.sharedMesh != null)
                {
                    rot = mf.transform.rotation;
                    return mf.sharedMesh;
                }
            }
            return Resources.Load<Mesh>(resourcePath);
        }

        public string CompassLabel()
        {
            string[] dirs = { "N", "NE", "E", "SE", "S", "SW", "W", "NW" };
            int idx = Mathf.RoundToInt(((TargetWindAngleDeg % 360f + 360f) % 360f) / 45f) % 8;
            return dirs[idx];
        }

        public string HudSummary()
        {
            string sName = HexMath.ActiveSeason.ToString().ToUpperInvariant();
            string wName = CurrentWeather == WeatherType.Clear ? "CLEAR SKIES" : $"{CurrentWeather.ToString().ToUpperInvariant()} TILES";
            return $"SEASON: {sName}  ·  SKY: {wName}  ·  {JetStreamLabel}";
        }
    }
}
