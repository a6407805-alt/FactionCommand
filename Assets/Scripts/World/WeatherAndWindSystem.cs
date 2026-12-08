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
            _jetVisualDirty = true;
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
        private Transform _windCurrentsRoot;
        private Transform _smogRoot;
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
        private Material _matWindArrow;

        private Mesh _meshCloudFair;
        private Mesh _meshCloudRain;
        private Mesh _meshCloudStorm;
        private Quaternion _cloudMeshRot = Quaternion.identity;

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
        private readonly List<TileCloudVisual> _cloudPool = new List<TileCloudVisual>(160);
        // Jet-stream lane visuals: Air camera layer only, weaving around dense cloud formations inside MapBounds.
        private readonly List<LineRenderer> _jetLines = new List<LineRenderer>(96);
        private Material _matJetEdge;
        private bool _jetVisualDirty = true;
        private Vector3 _jetVisualFocus = new Vector3(float.MaxValue, 0f, float.MaxValue);
        private const int JetLanesShown = 5;
        private const float JetLaneHalfLength = 70f;
        private const float JetGroundSampleStep = 0.5f;
        private const float JetGroundClearance = 0.22f;
        private const float JetChevronSpacing = 9f;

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
            _windCurrentsRoot = new GameObject("JetStreamLanes").transform;
            _windCurrentsRoot.SetParent(transform, false);
            _smogRoot = new GameObject("BuildingSmogPlumes").transform;
            _smogRoot.SetParent(transform, false);

            _matSmog       = FactionCommandPalette.CreateUrpLit("SmogPuffMat",   FactionCommandPalette.SmogCloud,         0.02f, 0.08f);
            _matRain       = FactionCommandPalette.CreateUrpLit("WeatherRainMat",FactionCommandPalette.WeatherRain,       0.10f, 0.65f, FactionCommandPalette.WeatherRain * 0.90f);
            _matSand       = FactionCommandPalette.CreateUrpLit("WeatherSandMat",FactionCommandPalette.WeatherSand,       0.05f, 0.15f);
            _matSnow       = FactionCommandPalette.CreateUrpLit("WeatherSnowMat",FactionCommandPalette.WeatherSnow,       0.05f, 0.45f, FactionCommandPalette.WeatherSnow * 0.50f);
            _matHail       = FactionCommandPalette.CreateUrpLit("WeatherHailMat",FactionCommandPalette.WeatherHail,       0.10f, 0.75f, FactionCommandPalette.WeatherHail * 0.65f);
            _matLightning  = FactionCommandPalette.CreateUrpLit("LightningMat",  FactionCommandPalette.HaloIce,           0.10f, 0.80f, FactionCommandPalette.HaloIce * 3.0f);
            _matCloudRain       = FactionCommandPalette.CreateUrpLit("CloudRainMat",       FactionCommandPalette.PanelRaised,       0.04f, 0.22f, FactionCommandPalette.HaloBlue * 0.16f);
            _matCloudRainUnder  = FactionCommandPalette.CreateUrpLit("CloudRainUnderMat",  FactionCommandPalette.WarboardSlate,     0.05f, 0.16f);
            _matCloudClear      = FactionCommandPalette.CreateUrpLit("CloudClearMat",      FactionCommandPalette.IvoryLight,        0.02f, 0.24f);
            _matCloudClearUnder = FactionCommandPalette.CreateUrpLit("CloudClearUnderMat", FactionCommandPalette.MutedAsh,          0.03f, 0.18f);
            _matCloudSand       = FactionCommandPalette.CreateUrpLit("CloudSandMat",       FactionCommandPalette.HexSandWall,       0.04f, 0.14f);
            _matCloudSnow       = FactionCommandPalette.CreateUrpLit("CloudSnowMat",       FactionCommandPalette.SeasonWinterGrass, 0.04f, 0.28f);
            _matWindArrow       = FactionCommandPalette.CreateUrpLit("WindCurrentMat",     FactionCommandPalette.WindCurrent,       0.08f, 0.50f, FactionCommandPalette.WindCurrent * 2.2f);
            _matJetEdge         = FactionCommandPalette.CreateUrpLit("JetStreamEdgeMat",   FactionCommandPalette.WindCurrent,       0.05f, 0.40f, FactionCommandPalette.WindCurrent * 1.1f);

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
                FactionCommandPalette.CreateUrpLit("WxRainOvl",    FactionCommandPalette.WeatherRain,     0.05f, 0.55f, FactionCommandPalette.WeatherRain * 0.45f),
                FactionCommandPalette.CreateUrpLit("WxStormOvl",   FactionCommandPalette.WeatherThunder,  0.08f, 0.50f, FactionCommandPalette.HaloBlue * 0.65f),
                FactionCommandPalette.CreateUrpLit("WxHailOvl",    FactionCommandPalette.WeatherHail,     0.05f, 0.70f, FactionCommandPalette.WeatherHail * 0.50f),
                FactionCommandPalette.CreateUrpLit("WxSnowOvl",    FactionCommandPalette.WeatherSnow,     0.02f, 0.45f, FactionCommandPalette.WeatherSnow * 0.30f),
                FactionCommandPalette.CreateUrpLit("WxBlizzOvl",   FactionCommandPalette.WeatherBlizzard, 0.02f, 0.60f, FactionCommandPalette.WeatherBlizzard * 0.50f),
                FactionCommandPalette.CreateUrpLit("WxFogOvl",     FactionCommandPalette.WeatherFogTint,  0.02f, 0.25f, FactionCommandPalette.WeatherFogTint * 0.35f),
                FactionCommandPalette.CreateUrpLit("WxSandOvl",    FactionCommandPalette.WeatherSand,     0.02f, 0.20f, FactionCommandPalette.WeatherSand * 0.35f),
                FactionCommandPalette.CreateUrpLit("WxHeatOvl",    FactionCommandPalette.WeatherHeatTint, 0.05f, 0.30f, FactionCommandPalette.WeatherHeatTint * 0.75f),
                FactionCommandPalette.CreateUrpLit("WxAshOvl",     FactionCommandPalette.WeatherAshTint,  0.02f, 0.15f, FactionCommandPalette.HexLavaGlow * 0.35f),
            };
            _weatherOverlayMr.sharedMaterials = _weatherOverlayMats;
            _weatherOverlayObj.SetActive(false);

            // Load real Blender-sculpted 3D cumulus & storm cloud FBXs!
            _meshCloudFair  = LoadBlenderCloudMesh("HexMeshes/HexCloud_Fair",  out Quaternion rotA);
            _meshCloudRain  = LoadBlenderCloudMesh("HexMeshes/HexCloud_Rain",  out _);
            _meshCloudStorm = LoadBlenderCloudMesh("HexMeshes/HexCloud_Storm", out _);
            _cloudMeshRot   = rotA;

            // Pool 160 per-tile Blender 3D cloud objects (covers expanded 13-hex view radius smoothly!)
            var rng = new System.Random(4409);
            for (int i = 0; i < 160; i++)
            {
                var root = new GameObject($"HexCloudTile_{i}");
                root.transform.SetParent(_cloudsRoot, false);

                GameObject meshObj;
                MeshFilter mf;
                MeshRenderer mr;
                if (_meshCloudFair != null)
                {
                    meshObj = new GameObject("BlenderCloud3D");
                    meshObj.transform.SetParent(root.transform, false);
                    meshObj.transform.localPosition = Vector3.zero;
                    meshObj.transform.localRotation = _cloudMeshRot * Quaternion.Euler(0f, 0f, (i * 60) % 360);
                    meshObj.transform.localScale = Vector3.one * 1.15f;
                    mf = meshObj.AddComponent<MeshFilter>();
                    mf.sharedMesh = _meshCloudFair;
                    mr = meshObj.AddComponent<MeshRenderer>();
                }
                else
                {
                    meshObj = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                    Destroy(meshObj.GetComponent<Collider>());
                    meshObj.transform.SetParent(root.transform, false);
                    meshObj.transform.localScale = new Vector3(1.55f, 0.72f, 1.50f);
                    mf = meshObj.GetComponent<MeshFilter>();
                    mr = meshObj.GetComponent<MeshRenderer>();
                }
                mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                mr.receiveShadows = false;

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
                    CloudMf = mf,
                    CloudMr = mr,
                    Drops = drops,
                    DropMrs = dropMrs,
                    DropY = dropY
                });
            }

            _cloudsRoot.gameObject.SetActive(false);
            _windCurrentsRoot.gameObject.SetActive(false);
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

            switch (preset)
            {
                case WorldBiomePreset.DesertCanyon: CurrentWeather = WeatherType.Sandstorm; break;
                case WorldBiomePreset.FrozenPeaks:  CurrentWeather = WeatherType.Blizzard;  break;
                case WorldBiomePreset.Archipelago:  CurrentWeather = WeatherType.Rainstorm; break;
                default:                            CurrentWeather = WeatherType.Rainstorm; break;
            }

            _smogRoot.gameObject.SetActive(true);
            SetCameraLayer(_cameraLayer);
            ApplyWeatherVisuals();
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
            if (_weatherOverlayObj != null) _weatherOverlayObj.SetActive(layer != BattlefieldCameraLayer.Underground);

            // Part D1: Jet-stream lanes render ONLY on the Air camera layer!
            if (_windCurrentsRoot != null)
                _windCurrentsRoot.gameObject.SetActive(layer == BattlefieldCameraLayer.Air);
            _jetVisualDirty = true;

            if (_smogRoot != null)
                _smogRoot.gameObject.SetActive(layer != BattlefieldCameraLayer.Underground);

            RefreshPerTileClouds();
        }

        public void Deactivate()
        {
            _active = false;
            if (_cloudsRoot != null) _cloudsRoot.gameObject.SetActive(false);
            if (_windCurrentsRoot != null) _windCurrentsRoot.gameObject.SetActive(false);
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
            _jetVisualDirty = true;
            ApplyWeatherVisuals();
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

            const int scanR = 13;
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

                    Material cMatTop = _matCloudClear;
                    Material cMatUnder = _matCloudClearUnder;
                    Material dMat = _matRain;
                    Mesh cMesh = _meshCloudFair;
                    Vector3 dScale = new Vector3(0.04f, 0.85f, 0.04f);
                    bool precip = ct != HexCloudType.FairCloud;

                    switch (ct)
                    {
                        case HexCloudType.RainCloud:
                            cMatTop = _matCloudRain; cMatUnder = _matCloudRainUnder;
                            dMat = _matRain; dScale = new Vector3(0.04f, 0.88f, 0.04f);
                            cMesh = ((HexMath.HashHex(_seed, q, r, 73u) % 3u) == 0u && _meshCloudStorm != null) ? _meshCloudStorm : _meshCloudRain;
                            break;
                        case HexCloudType.SnowCloud:
                            cMatTop = _matCloudSnow; cMatUnder = _matCloudClearUnder;
                            dMat = _matSnow; dScale = new Vector3(0.14f, 0.14f, 0.14f);
                            cMesh = _meshCloudRain;
                            break;
                        case HexCloudType.SandCloud:
                            cMatTop = _matCloudSand; cMatUnder = _matCloudRainUnder;
                            dMat = _matSand; dScale = new Vector3(0.06f, 0.05f, 0.55f);
                            cMesh = _meshCloudRain;
                            break;
                        case HexCloudType.SmogCloud:
                            cMatTop = _matSmog; cMatUnder = _matCloudRainUnder;
                            dMat = _matSmog; dScale = new Vector3(0.09f, 0.06f, 0.35f);
                            cMesh = _meshCloudStorm != null ? _meshCloudStorm : _meshCloudRain;
                            break;
                    }

                    bool showCanopy = (_cameraLayer == BattlefieldCameraLayer.Air || _cameraLayer == BattlefieldCameraLayer.Orbital);
                    if (vis.CloudMf != null && cMesh != null) vis.CloudMf.sharedMesh = cMesh;
                    if (vis.CloudMr != null)
                    {
                        vis.CloudMr.enabled = showCanopy;
                        vis.CloudMr.sharedMaterials = (cMesh != null && cMesh.subMeshCount >= 2)
                            ? new[] { cMatTop, cMatUnder }
                            : new[] { cMatTop };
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

        private void ApplyWeatherVisuals()
        {
            if (!_active) return;

            Color fogCol = FactionCommandPalette.AmbientSky;
            float fogDens = 0.0055f;
            if (_cameraLayer == BattlefieldCameraLayer.Orbital)
            {
                fogCol = FactionCommandPalette.CosmicAbyss;
                fogDens = 0.0022f;
            }
            else if (_cameraLayer == BattlefieldCameraLayer.Underground)
            {
                fogCol = FactionCommandPalette.VoidInk;
                fogDens = 0.0090f;
            }
            else
            {
                switch (CurrentWeather)
                {
                    case WeatherType.Rainstorm: fogCol = FactionCommandPalette.AmbientSky;  fogDens = 0.0075f; break;
                    case WeatherType.Sandstorm: fogCol = FactionCommandPalette.HexSandWall; fogDens = 0.0110f; break;
                    case WeatherType.Blizzard:  fogCol = FactionCommandPalette.AmbientSky;  fogDens = 0.0105f; break;
                    case WeatherType.SmogHaze:  fogCol = FactionCommandPalette.SmogCloud;   fogDens = 0.0105f; break;
                }
            }

            RenderSettings.fogColor = fogCol;
            RenderSettings.fogDensity = fogDens;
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

            // 3. Jet-stream lanes: static, redrawn only when the camera pans a few metres or the streams change.
            if (_windCurrentsRoot != null && _windCurrentsRoot.gameObject.activeSelf)
            {
                Vector3 f = _focus; f.y = 0f;
                Vector3 last = _jetVisualFocus; last.y = 0f;
                if (_jetVisualDirty || (f - last).sqrMagnitude > 36f)
                    RedrawJetStreams();
            }
        }

        private LineRenderer JetLine(int index, float width)
        {
            while (_jetLines.Count <= index)
            {
                var go = new GameObject($"JetStreamLine_{_jetLines.Count}");
                go.transform.SetParent(_windCurrentsRoot, false);
                LineRenderer lr = go.AddComponent<LineRenderer>();
                lr.useWorldSpace = true;
                lr.numCapVertices = 1;
                lr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                lr.receiveShadows = false;
                _jetLines.Add(lr);
            }
            LineRenderer l = _jetLines[index];
            l.gameObject.SetActive(true);
            l.widthMultiplier = width;
            return l;
        }

        private void RedrawJetStreams()
        {
            _jetVisualDirty = false;
            _jetVisualFocus = _focus;
            int used = 0;
            JetStreamField js = JetStream;
            // Part D1: Render jet streams ONLY when camera is on Air layer!
            if (_cameraLayer == BattlefieldCameraLayer.Air && js != null && js.enabled && js.period > 0.1f)
            {
                Vector3 dir = new Vector3(js.dirX, 0f, js.dirZ).normalized;
                Vector3 across = new Vector3(-dir.z, 0f, dir.x);
                Vector3 focus = new Vector3(_focus.x, 0f, _focus.z);
                float along0 = Vector3.Dot(focus, dir);
                float acrossFocus = Vector3.Dot(focus, across);
                int k0 = Mathf.FloorToInt((acrossFocus - js.phase) / js.period);
                float edgeWidth = 0.075f;
                int samples = 44;
                float yAir = HexMath.AirLayerAltitude + 0.35f;
                float bendStrength = FactionCommandBalanceConfig.Active.JetCloudBendStrength;
                MapBounds bounds = HexMath.ActiveMapBounds;

                Vector3 BendForClouds(Vector3 rawPos)
                {
                    // Part D2: Sample cloud density slightly left/right across the flow and push stream toward clearest gap!
                    float dPlus = GetCloudDensityAtWorld(rawPos.x + across.x * 2.2f, rawPos.z + across.z * 2.2f);
                    float dMinus = GetCloudDensityAtWorld(rawPos.x - across.x * 2.2f, rawPos.z - across.z * 2.2f);
                    float dHere = GetCloudDensityAtWorld(rawPos.x, rawPos.z);
                    float cloudPush = Mathf.Clamp((dMinus - dPlus) * (dHere > 0.56f ? 2.2f : 1.0f), -1.2f, 1.2f);
                    Vector3 shifted = rawPos + across * (cloudPush * bendStrength);
                    if (bounds.enabled)
                    {
                        float sx = shifted.x, sz = shifted.z;
                        bounds.ClampWorld(ref sx, ref sz, 1.5f);
                        shifted.x = sx; shifted.z = sz;
                    }
                    shifted.y = yAir;
                    return shifted;
                }

                for (int lane = -JetLanesShown / 2; lane <= JetLanesShown / 2; lane++)
                {
                    float centre = js.phase + (k0 + lane) * js.period;
                    for (int side = -1; side <= 1; side += 2)
                    {
                        LineRenderer lr = JetLine(used++, edgeWidth);
                        lr.sharedMaterial = _matJetEdge;
                        lr.positionCount = samples;
                        for (int i = 0; i < samples; i++)
                        {
                            float a = along0 - JetLaneHalfLength + 2f * JetLaneHalfLength * i / (samples - 1);
                            Vector3 raw = dir * a + across * (centre + side * js.halfWidth);
                            lr.SetPosition(i, BendForClouds(raw));
                        }
                    }

                    float startA = Mathf.Ceil((along0 - JetLaneHalfLength) / JetChevronSpacing) * JetChevronSpacing;
                    float wing = Mathf.Min(js.halfWidth * 0.55f, 1.1f);
                    for (float a = startA; a <= along0 + JetLaneHalfLength; a += JetChevronSpacing)
                    {
                        Vector3 centerRaw = dir * a + across * centre;
                        if (bounds.enabled && !bounds.ContainsWorld(centerRaw.x, centerRaw.z)) continue;
                        LineRenderer ch = JetLine(used++, edgeWidth * 1.6f);
                        ch.sharedMaterial = _matWindArrow;
                        Vector3 tip = BendForClouds(centerRaw);
                        Vector3 l = tip - dir * wing + across * wing;
                        Vector3 r = tip - dir * wing - across * wing;
                        l.y = yAir; r.y = yAir;
                        ch.positionCount = 3;
                        ch.SetPosition(0, l);
                        ch.SetPosition(1, tip);
                        ch.SetPosition(2, r);
                    }
                }
            }
            for (int i = used; i < _jetLines.Count; i++) _jetLines[i].gameObject.SetActive(false);
        }

        /// <summary>Rebuilds batched opaque hex overlay rings on every tile inside an active weather front (Part E2).</summary>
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
            var visited = new HashSet<Vector2Int>();
            const float rIn = HexMath.HexRadius * 0.68f;
            const float rOut = HexMath.HexRadius * 0.85f;

            for (int f = 0; f < FrontField.Fronts.Count; f++)
            {
                WeatherFront wf = FrontField.Fronts[f];
                int slot = Mathf.Clamp((int)wf.kind - 1, 0, 8);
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
                        if (!visited.Add(h)) continue;

                        Vector3 wp = HexMath.HexToWorld(h.x, h.y, 0f);
                        if (!wf.ContainsWorld(wp.x, wp.z)) continue;
                        HexTileData tile = HexMath.SampleTile(_seed, _preset, h.x, h.y);
                        if (!WeatherFrontField.IsAllowedInBiome(wf.kind, (int)tile.Biome, IsNearVolcano(h.x, h.y))) continue;

                        float y = tile.TopY + 0.045f;
                        for (int edge = 0; edge < 6; edge++)
                        {
                            float a0 = (60f * edge - 30f) * Mathf.Deg2Rad;
                            float a1 = (60f * ((edge + 1) % 6) - 30f) * Mathf.Deg2Rad;
                            int idx = verts.Count;
                            verts.Add(new Vector3(wp.x + Mathf.Cos(a0) * rIn,  y, wp.z + Mathf.Sin(a0) * rIn));
                            verts.Add(new Vector3(wp.x + Mathf.Cos(a1) * rIn,  y, wp.z + Mathf.Sin(a1) * rIn));
                            verts.Add(new Vector3(wp.x + Mathf.Cos(a1) * rOut, y, wp.z + Mathf.Sin(a1) * rOut));
                            verts.Add(new Vector3(wp.x + Mathf.Cos(a0) * rOut, y, wp.z + Mathf.Sin(a0) * rOut));
                            norms.Add(Vector3.up); norms.Add(Vector3.up); norms.Add(Vector3.up); norms.Add(Vector3.up);
                            subTris[slot].Add(idx); subTris[slot].Add(idx + 2); subTris[slot].Add(idx + 1);
                            subTris[slot].Add(idx); subTris[slot].Add(idx + 3); subTris[slot].Add(idx + 2);
                        }
                    }
                }
            }

            _weatherOverlayMesh.Clear();
            _weatherOverlayMesh.subMeshCount = 9;
            _weatherOverlayMesh.SetVertices(verts);
            _weatherOverlayMesh.SetNormals(norms);
            for (int i = 0; i < 9; i++) _weatherOverlayMesh.SetTriangles(subTris[i], i, calculateBounds: false);
            _weatherOverlayMesh.RecalculateBounds();
        }

        /// <summary>
        /// Flight altitude in Air view; just above the terrain in Ground / 3rd-person view. On the ground it takes the
        /// highest tile top under the point and half a step either way along the line, so a segment that crosses a
        /// terrace edge stays above the upper tile instead of clipping into its wall.
        /// </summary>
        private float JetHeight(Vector3 p, bool air, Vector3 dir, float step)
        {
            if (air) return HexMath.AirLayerAltitude + 0.3f;
            float h = TileTopAt(p);
            h = Mathf.Max(h, TileTopAt(p - dir * (step * 0.5f)));
            h = Mathf.Max(h, TileTopAt(p + dir * (step * 0.5f)));
            return h + JetGroundClearance;
        }

        private float TileTopAt(Vector3 p)
        {
            Vector2Int hex = HexMath.WorldToHex(p);
            return HexMath.SampleTile(_seed, _preset, hex.x, hex.y).TopY;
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
