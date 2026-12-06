using System;
using System.Collections.Generic;
using UnityEngine;
using FactionCommand.Core;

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

    /// <summary>
    /// Dynamic tabletop Weather, incremental Turn-Based Wind Direction, Building/Volcano Smog Plumes,
    /// and LOCALIZED Drifting 3D Storm Clouds that rain/snow ONLY on the hex tiles directly underneath each cloud!
    /// Uses real 3D meshes with baked URP Lit materials (zero pink particles in standalone builds).
    /// </summary>
    public class WeatherAndWindSystem : MonoBehaviour
    {
        public static WeatherAndWindSystem Instance { get; private set; }

        public bool IsActive => _active;
        public WeatherType CurrentWeather { get; private set; } = WeatherType.Clear;
        public float WindAngleDeg { get; private set; } = 35f;
        public float TargetWindAngleDeg { get; private set; } = 35f;
        public float WindStrength { get; private set; } = 0.55f; // 0.25..1.0
        public Vector3 WindVector => new Vector3(Mathf.Sin(WindAngleDeg * Mathf.Deg2Rad), 0f, Mathf.Cos(WindAngleDeg * Mathf.Deg2Rad));
        public int WindKnots => Mathf.RoundToInt(Mathf.Lerp(8f, 98f, WindStrength));

        public int VisionPenalty
        {
            get
            {
                switch (CurrentWeather)
                {
                    case WeatherType.Rainstorm: return 1;
                    case WeatherType.SmogHaze:  return 1;
                    case WeatherType.Sandstorm: return 2;
                    case WeatherType.Blizzard:  return 2;
                    default:                    return 0;
                }
            }
        }

        public event Action OnWeatherOrWindChanged;

        private bool _active;
        private long _seed;
        private WorldBiomePreset _preset;
        private Vector3 _focus;

        private Transform _cloudsRoot;
        private Transform _smogRoot;
        private Material _matSmog;
        private Material _matRain;
        private Material _matSand;
        private Material _matSnow;
        private Material _matCloudRain;
        private Material _matCloudClear;
        private Material _matCloudSand;
        private Material _matCloudSnow;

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

        private sealed class CloudDrop
        {
            public Transform Tf;
            public MeshRenderer Mr;
            public Vector2 LocalOffsetXZ;
            public float YOffset;
            public float FallSpeed;
        }

        private sealed class StormCloudCell
        {
            public Transform Root;
            public MeshRenderer[] CanopyRenderers;
            public Vector2 OffsetXZ; // Relative to _focus, wraps smoothly across ±24m as clouds sail downwind!
            public float Altitude;
            public float Radius;
            public bool IsPrecipitating;
            public List<CloudDrop> Drops;
        }

        private readonly List<StormCloudCell> _clouds = new List<StormCloudCell>(6);
        private const float CloudArenaHalf = 22f;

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

            _cloudsRoot = new GameObject("LocalizedStormClouds").transform;
            _cloudsRoot.SetParent(transform, false);
            _smogRoot = new GameObject("BuildingSmogPlumes").transform;
            _smogRoot.SetParent(transform, false);

            _matSmog       = FactionCommandPalette.CreateUrpLit("SmogPuffMat",   FactionCommandPalette.SmogCloud,       0.02f, 0.08f);
            _matRain       = FactionCommandPalette.CreateUrpLit("WeatherRainMat",FactionCommandPalette.WeatherRain,     0.10f, 0.65f, FactionCommandPalette.WeatherRain * 0.85f);
            _matSand       = FactionCommandPalette.CreateUrpLit("WeatherSandMat",FactionCommandPalette.WeatherSand,     0.05f, 0.15f);
            _matSnow       = FactionCommandPalette.CreateUrpLit("WeatherSnowMat",FactionCommandPalette.WeatherSnow,     0.05f, 0.45f, FactionCommandPalette.WeatherSnow * 0.50f);
            _matCloudRain  = FactionCommandPalette.CreateUrpLit("CloudRainMat",  FactionCommandPalette.PanelRaised,     0.04f, 0.22f, FactionCommandPalette.HaloBlue * 0.14f);
            _matCloudClear = FactionCommandPalette.CreateUrpLit("CloudClearMat", FactionCommandPalette.IvoryLight,      0.02f, 0.22f);
            _matCloudSand  = FactionCommandPalette.CreateUrpLit("CloudSandMat",  FactionCommandPalette.HexSandWall,     0.04f, 0.14f);
            _matCloudSnow  = FactionCommandPalette.CreateUrpLit("CloudSnowMat",  FactionCommandPalette.SeasonWinterGrass, 0.04f, 0.28f);

            // Spawn 6 distinct drifting 3D storm clouds — visibly raining over specific tiles while neighbors stay dry!
            Vector2[] initialOffsets =
            {
                new Vector2( 4.2f,  1.8f),  // Right over the eastern flank (visibly raining on those hexes!)
                new Vector2(-5.4f, -1.6f),  // Over the western ravine edge
                new Vector2( 0.8f,  7.5f),  // Over the northern mountain ridge
                new Vector2(11.5f, -6.5f),  // Far southeast
                new Vector2(-12.5f, 5.5f),  // Far northwest
                new Vector2( 7.5f, 11.5f)   // Far northeast
            };

            var rng = new System.Random(8842);
            for (int c = 0; c < initialOffsets.Length; c++)
            {
                var cell = new StormCloudCell
                {
                    OffsetXZ = initialOffsets[c],
                    Altitude = 9.4f + (c % 3) * 0.95f,
                    Radius = 3.2f + (c % 2) * 0.9f,
                    Drops = new List<CloudDrop>(14)
                };

                var cRoot = new GameObject($"StormCloud_{c}").transform;
                cRoot.SetParent(_cloudsRoot, false);
                cell.Root = cRoot;

                // Fluffy 5-sphere multi-puff cumulus cloud canopy
                Vector3[] puffOffsets =
                {
                    new Vector3( 0.0f, 0.35f,  0.0f),
                    new Vector3(-1.35f, 0.05f,  0.35f),
                    new Vector3( 1.40f, 0.10f, -0.25f),
                    new Vector3( 0.25f, 0.00f,  1.20f),
                    new Vector3(-0.35f, -0.05f, -1.15f)
                };
                Vector3[] puffScales =
                {
                    new Vector3(3.1f, 1.35f, 2.7f),
                    new Vector3(2.4f, 1.05f, 2.2f),
                    new Vector3(2.5f, 1.10f, 2.3f),
                    new Vector3(2.1f, 0.95f, 2.0f),
                    new Vector3(2.2f, 0.95f, 2.1f)
                };
                cell.CanopyRenderers = new MeshRenderer[puffOffsets.Length];
                for (int p = 0; p < puffOffsets.Length; p++)
                {
                    GameObject puff = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                    puff.name = $"CloudPuff_{p}";
                    Destroy(puff.GetComponent<Collider>());
                    puff.transform.SetParent(cRoot, false);
                    puff.transform.localPosition = puffOffsets[p];
                    puff.transform.localScale = puffScales[p];
                    MeshRenderer mr = puff.GetComponent<MeshRenderer>();
                    mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                    mr.receiveShadows = false;
                    cell.CanopyRenderers[p] = mr;
                }

                // 14 localized raindrops / snowflakes falling strictly INSIDE this cloud's footprint!
                for (int d = 0; d < 14; d++)
                {
                    GameObject dropGo = GameObject.CreatePrimitive(PrimitiveType.Cube);
                    dropGo.name = $"CloudDrop_{c}_{d}";
                    Destroy(dropGo.GetComponent<Collider>());
                    dropGo.transform.SetParent(cRoot, false);
                    MeshRenderer mr = dropGo.GetComponent<MeshRenderer>();
                    mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                    mr.receiveShadows = false;

                    float ang = (float)(rng.NextDouble() * Mathf.PI * 2.0);
                    float rad = Mathf.Sqrt((float)rng.NextDouble()) * (cell.Radius * 0.82f);
                    cell.Drops.Add(new CloudDrop
                    {
                        Tf = dropGo.transform,
                        Mr = mr,
                        LocalOffsetXZ = new Vector2(Mathf.Cos(ang) * rad, Mathf.Sin(ang) * rad),
                        YOffset = -(float)(rng.NextDouble() * 11.5),
                        FallSpeed = 7.5f + (float)(rng.NextDouble() * 4.5)
                    });
                }

                _clouds.Add(cell);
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

            WindAngleDeg = (HexMath.HashHex(seed, 17, 29, 1u) % 360u);
            TargetWindAngleDeg = WindAngleDeg;
            WindStrength = 0.48f + HexMath.Hash01(seed, 19, 31, 2u) * 0.36f;

            switch (preset)
            {
                case WorldBiomePreset.DesertCanyon: CurrentWeather = WeatherType.Sandstorm; break;
                case WorldBiomePreset.FrozenPeaks:  CurrentWeather = WeatherType.Blizzard;  break;
                case WorldBiomePreset.Archipelago:  CurrentWeather = WeatherType.Rainstorm; break;
                default:                            CurrentWeather = WeatherType.Rainstorm; break;
            }

            _cloudsRoot.gameObject.SetActive(true);
            _smogRoot.gameObject.SetActive(true);
            ApplyWeatherVisuals();
            OnWeatherOrWindChanged?.Invoke();
        }

        public void Deactivate()
        {
            _active = false;
            if (_cloudsRoot != null) _cloudsRoot.gameObject.SetActive(false);
            if (_smogRoot != null) _smogRoot.gameObject.SetActive(false);
        }

        public void SetFocus(Vector3 worldFocus) => _focus = worldFocus;
        public void ReapplyVisuals() => ApplyWeatherVisuals();

        /// <summary>Queries the LOCAL weather directly overhead hex (q, r) — some tiles rain under clouds while others are dry!</summary>
        public LocalTileWeather GetLocalTileWeather(int q, int r)
        {
            if (!_active || CurrentWeather == WeatherType.Clear) return LocalTileWeather.Dry;
            Vector3 wp = HexMath.HexToWorld(q, r, 0f);
            for (int i = 0; i < _clouds.Count; i++)
            {
                StormCloudCell cell = _clouds[i];
                if (!cell.IsPrecipitating) continue;
                float cx = _focus.x + cell.OffsetXZ.x;
                float cz = _focus.z + cell.OffsetXZ.y;
                float dx = wp.x - cx;
                float dz = wp.z - cz;
                if (dx * dx + dz * dz <= cell.Radius * cell.Radius)
                {
                    switch (CurrentWeather)
                    {
                        case WeatherType.Rainstorm: return LocalTileWeather.Raining;
                        case WeatherType.Blizzard:  return LocalTileWeather.Snowing;
                        case WeatherType.Sandstorm: return LocalTileWeather.SandSquall;
                        case WeatherType.SmogHaze:  return LocalTileWeather.AshCloud;
                    }
                }
            }
            return LocalTileWeather.Dry;
        }

        /// <summary>Returns the Fog-of-War vision penalty ONLY if this hex is currently under a localized storm cloud!</summary>
        public int GetLocalVisionPenalty(int q, int r)
        {
            LocalTileWeather local = GetLocalTileWeather(q, r);
            switch (local)
            {
                case LocalTileWeather.Raining:
                case LocalTileWeather.AshCloud:   return 1;
                case LocalTileWeather.Snowing:
                case LocalTileWeather.SandSquall: return 2;
                default:                          return 0;
            }
        }

        public string LocalWeatherLabel(int q, int r)
        {
            switch (GetLocalTileWeather(q, r))
            {
                case LocalTileWeather.Raining:    return "RAINING UNDER STORM CLOUD (-1 VIS)";
                case LocalTileWeather.Snowing:    return "SNOW SQUALL CLOUD (-2 VIS)";
                case LocalTileWeather.SandSquall: return "SAND SQUALL CELL (-2 VIS)";
                case LocalTileWeather.AshCloud:   return "VOLCANIC ASH CLOUD (-1 VIS)";
                default:                          return "CLEAR & DRY (BETWEEN CLOUDS)";
            }
        }

        public void AdvanceTurnWindAndWeather(int battleRound)
        {
            if (!_active) return;

            uint h = HexMath.HashHex(_seed, battleRound, 77, 909u);
            float stepDeg = 25f + (h % 41u);
            float dirSign = ((h >> 8) & 1u) == 0 ? 1f : -1f;
            TargetWindAngleDeg = (TargetWindAngleDeg + stepDeg * dirSign + 360f) % 360f;
            WindStrength = Mathf.Clamp(WindStrength + (HexMath.Hash01(_seed, battleRound, 83, 913u) - 0.5f) * 0.35f, 0.25f, 1.0f);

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
            OnWeatherOrWindChanged?.Invoke();
        }

        public void ForceWeatherAndWindBoost(WeatherType weather, float minWindStrength)
        {
            if (!_active) return;
            CurrentWeather = weather;
            WindStrength = Mathf.Max(WindStrength, Mathf.Clamp01(minWindStrength));
            ApplyWeatherVisuals();
            OnWeatherOrWindChanged?.Invoke();
        }

        public void ApplySeasonWeatherShift(WorldSeason season)
        {
            if (!_active) return;
            switch (season)
            {
                case WorldSeason.Winter:
                    CurrentWeather = WeatherType.Blizzard;
                    WindStrength = Mathf.Max(WindStrength, 0.65f);
                    break;
                case WorldSeason.Fall:
                    CurrentWeather = WeatherType.Rainstorm;
                    WindStrength = Mathf.Max(WindStrength, 0.70f);
                    break;
                case WorldSeason.Summer:
                    CurrentWeather = WeatherType.Clear;
                    break;
                default:
                    CurrentWeather = WeatherType.Rainstorm;
                    break;
            }
            ApplyWeatherVisuals();
            OnWeatherOrWindChanged?.Invoke();
        }

        public void CycleWeatherManual()
        {
            CurrentWeather = (WeatherType)(((int)CurrentWeather + 1) % 5);
            TargetWindAngleDeg = (TargetWindAngleDeg + 35f) % 360f;
            ApplyWeatherVisuals();
            OnWeatherOrWindChanged?.Invoke();
        }

        public void RegisterChunkSmog(Vector2Int chunkCoord, List<Vector3> buildingOrigins)
        {
            EnsureInitialized();
            UnregisterChunkSmog(chunkCoord);
            if (buildingOrigins == null || buildingOrigins.Count == 0) return;

            var list = new List<SmogPuff>();
            int limit = Mathf.Min(buildingOrigins.Count, 5);
            for (int b = 0; b < limit; b++)
            {
                Vector3 origin = buildingOrigins[b];
                Vector2Int hex = HexMath.WorldToHex(origin);
                for (int p = 0; p < 7; p++)
                {
                    GameObject puff = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                    puff.name = $"Smog_{chunkCoord.x}_{chunkCoord.y}_{b}_{p}";
                    Destroy(puff.GetComponent<Collider>());
                    puff.transform.SetParent(_smogRoot, false);
                    MeshRenderer mr = puff.GetComponent<MeshRenderer>();
                    mr.sharedMaterial = _matSmog;
                    mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;

                    list.Add(new SmogPuff
                    {
                        Tf = puff.transform,
                        Mr = mr,
                        Origin = origin,
                        OriginHex = hex,
                        Phase = p / 7f,
                        Speed = 0.28f + (p % 2) * 0.04f,
                        MaxRise = 2.4f + (b % 2) * 0.55f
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

        private void ApplyWeatherVisuals()
        {
            if (!_active) return;

            Material cloudMat = _matCloudClear;
            Material dropMat = _matRain;
            Vector3 dropScale = new Vector3(0.036f, 0.85f, 0.036f);
            Color fogCol = FactionCommandPalette.AmbientSky;
            float fogDens = 0.006f;

            switch (CurrentWeather)
            {
                case WeatherType.Clear:
                    cloudMat = _matCloudClear;
                    fogCol = FactionCommandPalette.AmbientSky;
                    fogDens = 0.0055f;
                    break;
                case WeatherType.Rainstorm:
                    cloudMat = _matCloudRain;
                    dropMat = _matRain;
                    dropScale = new Vector3(0.038f, 0.88f, 0.038f);
                    fogCol = FactionCommandPalette.AmbientSky;
                    fogDens = 0.0085f;
                    break;
                case WeatherType.Sandstorm:
                    cloudMat = _matCloudSand;
                    dropMat = _matSand;
                    dropScale = new Vector3(0.06f, 0.05f, 0.65f);
                    fogCol = FactionCommandPalette.HexSandWall;
                    fogDens = 0.013f;
                    break;
                case WeatherType.Blizzard:
                    cloudMat = _matCloudSnow;
                    dropMat = _matSnow;
                    dropScale = new Vector3(0.13f, 0.13f, 0.13f);
                    fogCol = FactionCommandPalette.AmbientSky;
                    fogDens = 0.012f;
                    break;
                case WeatherType.SmogHaze:
                    cloudMat = _matSmog;
                    dropMat = _matSmog;
                    dropScale = new Vector3(0.08f, 0.05f, 0.36f);
                    fogCol = FactionCommandPalette.SmogCloud;
                    fogDens = 0.012f;
                    break;
            }

            RenderSettings.fogColor = fogCol;
            RenderSettings.fogDensity = fogDens;
            Camera cam = Camera.main;
            if (cam != null) cam.backgroundColor = fogCol;

            for (int c = 0; c < _clouds.Count; c++)
            {
                StormCloudCell cell = _clouds[c];
                // In Clear weather only 3 fair-weather clouds drift with NO rain; in storm weather 4 clouds rain locally while 2 stay dry!
                bool showCloud = CurrentWeather != WeatherType.Clear || c < 3;
                cell.IsPrecipitating = CurrentWeather != WeatherType.Clear && (c < 4);
                cell.Root.gameObject.SetActive(showCloud);

                Material activeCanopyMat = cell.IsPrecipitating ? cloudMat : _matCloudClear;
                for (int p = 0; p < cell.CanopyRenderers.Length; p++)
                    cell.CanopyRenderers[p].sharedMaterial = activeCanopyMat;

                for (int d = 0; d < cell.Drops.Count; d++)
                {
                    cell.Drops[d].Tf.gameObject.SetActive(cell.IsPrecipitating);
                    cell.Drops[d].Mr.sharedMaterial = dropMat;
                    cell.Drops[d].Tf.localScale = dropScale;
                }
            }
        }

        private void Update()
        {
            if (!_active) return;

            float dt = Time.deltaTime;
            WindAngleDeg = Mathf.LerpAngle(WindAngleDeg, TargetWindAngleDeg, 1f - Mathf.Exp(-2.5f * dt));
            Vector3 windDir = WindVector;
            float smogBoost = CurrentWeather == WeatherType.SmogHaze ? 1.25f : 1.0f;
            HexFogOfWarSystem fogSys = HexFogOfWarSystem.Instance;

            // 1. Animate industrial building & volcano smog plumes curving downwind (hidden inside Unexplored Fog!)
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
                    float drift = Mathf.Pow(t, 1.35f) * (1.2f + WindStrength * 2.8f);
                    float swirl = Mathf.Sin(Time.time * 2.2f + i) * 0.11f * t;
                    Vector3 side = new Vector3(-windDir.z, 0f, windDir.x);

                    sp.Tf.position = sp.Origin + Vector3.up * rise + windDir * drift + side * swirl;
                    float radius = Mathf.Sin(t * Mathf.PI) * (0.16f + t * 0.28f) * smogBoost;
                    sp.Tf.localScale = new Vector3(radius * 1.15f, radius * 0.85f, radius * 1.15f);
                }
            }

            // 2. Sail localized 3D Storm Clouds across the map along WindVector, raining ONLY directly beneath each cloud!
            float cloudDriftSpeed = 0.65f + WindStrength * 1.65f;
            Quaternion dropTilt = Quaternion.LookRotation(windDir, Vector3.up) * Quaternion.Euler(18f * WindStrength, 0f, 0f);

            for (int c = 0; c < _clouds.Count; c++)
            {
                StormCloudCell cell = _clouds[c];
                if (!cell.Root.gameObject.activeSelf) continue;

                cell.OffsetXZ.x += windDir.x * cloudDriftSpeed * dt;
                cell.OffsetXZ.y += windDir.z * cloudDriftSpeed * dt;

                if (cell.OffsetXZ.x > CloudArenaHalf) cell.OffsetXZ.x -= CloudArenaHalf * 2f;
                else if (cell.OffsetXZ.x < -CloudArenaHalf) cell.OffsetXZ.x += CloudArenaHalf * 2f;
                if (cell.OffsetXZ.y > CloudArenaHalf) cell.OffsetXZ.y -= CloudArenaHalf * 2f;
                else if (cell.OffsetXZ.y < -CloudArenaHalf) cell.OffsetXZ.y += CloudArenaHalf * 2f;

                float bob = Mathf.Sin(Time.time * 0.7f + c * 1.4f) * 0.25f;
                cell.Root.position = new Vector3(_focus.x + cell.OffsetXZ.x, cell.Altitude + bob, _focus.z + cell.OffsetXZ.y);

                if (!cell.IsPrecipitating) continue;

                float fallMult = CurrentWeather == WeatherType.Rainstorm ? 1.85f
                               : (CurrentWeather == WeatherType.SmogHaze ? 0.35f : 0.75f);
                for (int d = 0; d < cell.Drops.Count; d++)
                {
                    CloudDrop drop = cell.Drops[d];
                    drop.YOffset -= drop.FallSpeed * fallMult * dt;
                    if (drop.YOffset < -cell.Altitude) drop.YOffset = -0.55f;

                    float fallFrac = Mathf.Abs(drop.YOffset) / cell.Altitude;
                    float windLean = fallFrac * (1.2f + WindStrength * 2.2f);
                    drop.Tf.localPosition = new Vector3(
                        drop.LocalOffsetXZ.x + windDir.x * windLean,
                        drop.YOffset,
                        drop.LocalOffsetXZ.y + windDir.z * windLean);
                    drop.Tf.rotation = dropTilt;
                }
            }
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
            string wName = CurrentWeather == WeatherType.Clear ? "CLEAR SKIES" : $"{CurrentWeather.ToString().ToUpperInvariant()} CLOUDS";
            return $"SEASON: {sName}  ·  SKY: {wName}  ·  WIND: {CompassLabel()} {Mathf.RoundToInt(TargetWindAngleDeg):000}° ({WindKnots} KT)";
        }
    }
}
