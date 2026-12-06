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

    /// <summary>
    /// Dynamic tabletop Weather, incremental Turn-Based Wind Direction, and Building Smog Plume engine.
    /// Uses real 3D mesh puffs/streaks with baked URP Lit materials (zero pink particles in standalone builds).
    /// Wind rotates incrementally every Battle Round deterministically by seed + turn, visibly bending
    /// building smog plumes and angled weather precipitation downwind.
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

        private Transform _weatherRoot;
        private Transform _smogRoot;
        private Material _matSmog;
        private Material _matRain;
        private Material _matSand;
        private Material _matSnow;

        // Building smog emitters per chunk (pooled lightweight puff transforms drifting downwind!)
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

        // Camera-following 3D weather precipitation pool (rain streaks / snow / sandstorm dust)
        private sealed class PrecipItem
        {
            public Transform Tf;
            public MeshRenderer Mr;
            public Vector3 LocalPos;
            public float FallSpeed;
        }
        private readonly List<PrecipItem> _precip = new List<PrecipItem>(90);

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
            if (_weatherRoot != null) return;

            _weatherRoot = new GameObject("WeatherPrecipitation").transform;
            _weatherRoot.SetParent(transform, false);
            _smogRoot = new GameObject("BuildingSmogPlumes").transform;
            _smogRoot.SetParent(transform, false);

            _matSmog = FactionCommandPalette.CreateUrpLit("SmogPuffMat", FactionCommandPalette.SmogCloud, 0.02f, 0.08f);
            _matRain = FactionCommandPalette.CreateUrpLit("WeatherRainMat", FactionCommandPalette.WeatherRain, 0.1f, 0.6f, FactionCommandPalette.WeatherRain * 0.65f);
            _matSand = FactionCommandPalette.CreateUrpLit("WeatherSandMat", FactionCommandPalette.WeatherSand, 0.05f, 0.15f);
            _matSnow = FactionCommandPalette.CreateUrpLit("WeatherSnowMat", FactionCommandPalette.WeatherSnow, 0.05f, 0.4f, FactionCommandPalette.WeatherSnow * 0.45f);

            var rng = new System.Random(8842);
            for (int i = 0; i < 85; i++)
            {
                GameObject go = GameObject.CreatePrimitive(PrimitiveType.Cube);
                go.name = $"Precip_{i}";
                Destroy(go.GetComponent<Collider>());
                go.transform.SetParent(_weatherRoot, false);
                MeshRenderer mr = go.GetComponent<MeshRenderer>();
                mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                mr.receiveShadows = false;
                _precip.Add(new PrecipItem
                {
                    Tf = go.transform,
                    Mr = mr,
                    LocalPos = new Vector3((float)(rng.NextDouble() * 34.0 - 17.0), (float)(rng.NextDouble() * 14.0), (float)(rng.NextDouble() * 34.0 - 17.0)),
                    FallSpeed = 6f + (float)(rng.NextDouble() * 5.0)
                });
            }
            _weatherRoot.gameObject.SetActive(false);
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

            // Deterministic initial wind & biome-appropriate starting weather
            WindAngleDeg = (HexMath.HashHex(seed, 17, 29, 1u) % 360u);
            TargetWindAngleDeg = WindAngleDeg;
            WindStrength = 0.52f + HexMath.Hash01(seed, 19, 31, 2u) * 0.40f;

            switch (preset)
            {
                case WorldBiomePreset.DesertCanyon: CurrentWeather = WeatherType.Sandstorm; break;
                case WorldBiomePreset.FrozenPeaks:  CurrentWeather = WeatherType.Blizzard;  break;
                case WorldBiomePreset.Archipelago:  CurrentWeather = WeatherType.Rainstorm; break;
                default:                            CurrentWeather = WeatherType.Rainstorm; break;
            }

            _smogRoot.gameObject.SetActive(true);
            ApplyWeatherVisuals();
            OnWeatherOrWindChanged?.Invoke();
        }

        public void Deactivate()
        {
            _active = false;
            if (_weatherRoot != null) _weatherRoot.gameObject.SetActive(false);
            if (_smogRoot != null) _smogRoot.gameObject.SetActive(false);
        }

        public void SetFocus(Vector3 worldFocus) => _focus = worldFocus;
        public void ReapplyVisuals() => ApplyWeatherVisuals();

        /// <summary>Called at the start of every Battle Round: incrementally shifts wind direction and evolves weather.</summary>
        public void AdvanceTurnWindAndWeather(int battleRound)
        {
            if (!_active) return;

            // Incremental shift (+25° to +65° clockwise or counter-clockwise) deterministic per seed + turn
            uint h = HexMath.HashHex(_seed, battleRound, 77, 909u);
            float stepDeg = 25f + (h % 41u);
            float dirSign = ((h >> 8) & 1u) == 0 ? 1f : -1f;
            TargetWindAngleDeg = (TargetWindAngleDeg + stepDeg * dirSign + 360f) % 360f;
            WindStrength = Mathf.Clamp(WindStrength + (HexMath.Hash01(_seed, battleRound, 83, 913u) - 0.5f) * 0.35f, 0.25f, 1.0f);

            // Season-aware natural weather transition!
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
                    WindStrength = Mathf.Max(WindStrength, 0.68f);
                    break;
                case WorldSeason.Fall:
                    CurrentWeather = WeatherType.Rainstorm;
                    WindStrength = Mathf.Max(WindStrength, 0.72f);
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
            // Cap to 4 active smog-belching buildings per chunk to keep infinite streaming buttery smooth
            int limit = Mathf.Min(buildingOrigins.Count, 4);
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
                        MaxRise = 2.1f + (b % 2) * 0.45f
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

            bool hasPrecip = CurrentWeather != WeatherType.Clear;
            if (_weatherRoot != null) _weatherRoot.gameObject.SetActive(hasPrecip);

            Material pMat = _matRain;
            Vector3 pScale = new Vector3(0.035f, 0.72f, 0.035f);
            Color fogCol = FactionCommandPalette.AmbientEquator;
            float fogDens = 0.008f;

            switch (CurrentWeather)
            {
                case WeatherType.Clear:
                    fogCol = FactionCommandPalette.AmbientSky;
                    fogDens = 0.0065f;
                    break;
                case WeatherType.Rainstorm:
                    pMat = _matRain;
                    pScale = new Vector3(0.032f, 0.78f, 0.032f);
                    fogCol = FactionCommandPalette.AmbientSky;
                    fogDens = 0.011f;
                    break;
                case WeatherType.Sandstorm:
                    pMat = _matSand;
                    pScale = new Vector3(0.055f, 0.045f, 0.62f);
                    fogCol = FactionCommandPalette.HexSandWall;
                    fogDens = 0.018f;
                    break;
                case WeatherType.Blizzard:
                    pMat = _matSnow;
                    pScale = new Vector3(0.11f, 0.11f, 0.11f);
                    fogCol = FactionCommandPalette.AmbientSky;
                    fogDens = 0.016f;
                    break;
                case WeatherType.SmogHaze:
                    pMat = _matSmog;
                    pScale = new Vector3(0.07f, 0.05f, 0.34f);
                    fogCol = FactionCommandPalette.SmogCloud;
                    fogDens = 0.015f;
                    break;
            }

            RenderSettings.fogColor = fogCol;
            RenderSettings.fogDensity = fogDens;
            Camera cam = Camera.main;
            if (cam != null) cam.backgroundColor = fogCol;

            for (int i = 0; i < _precip.Count; i++)
            {
                _precip[i].Mr.sharedMaterial = pMat;
                _precip[i].Tf.localScale = pScale;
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

            // Animate rising industrial building smog plumes bending smoothly along WindVector (hidden in Unexplored Fog!)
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

            // Animate camera-following wind-driven weather precipitation
            if (CurrentWeather != WeatherType.Clear && _weatherRoot != null && _weatherRoot.gameObject.activeSelf)
            {
                float windPush = (CurrentWeather == WeatherType.Sandstorm ? 14f : 7f) * WindStrength;
                Vector3 vel = windDir * windPush;
                Quaternion tilt = Quaternion.LookRotation(windDir, Vector3.up) * Quaternion.Euler(22f * WindStrength, 0f, 0f);

                for (int i = 0; i < _precip.Count; i++)
                {
                    PrecipItem it = _precip[i];
                    float fall = CurrentWeather == WeatherType.Rainstorm ? it.FallSpeed * 2.4f
                               : (CurrentWeather == WeatherType.SmogHaze ? it.FallSpeed * 0.35f : it.FallSpeed * 0.85f);
                    it.LocalPos.x += vel.x * dt;
                    it.LocalPos.z += vel.z * dt;
                    it.LocalPos.y -= fall * dt;

                    if (it.LocalPos.y < -1f) it.LocalPos.y += 15f;
                    if (it.LocalPos.x > 17f) it.LocalPos.x -= 34f;
                    else if (it.LocalPos.x < -17f) it.LocalPos.x += 34f;
                    if (it.LocalPos.z > 17f) it.LocalPos.z -= 34f;
                    else if (it.LocalPos.z < -17f) it.LocalPos.z += 34f;

                    it.Tf.position = new Vector3(_focus.x + it.LocalPos.x, it.LocalPos.y, _focus.z + it.LocalPos.z);
                    it.Tf.rotation = tilt;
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
            string wName = CurrentWeather.ToString().ToUpperInvariant();
            string pen = VisionPenalty > 0 ? $" (-{VisionPenalty} VIS)" : "";
            return $"SEASON: {sName}  ·  WEATHER: {wName}{pen}  ·  WIND: {CompassLabel()} {Mathf.RoundToInt(TargetWindAngleDeg):000}° ({WindKnots} KT)";
        }
    }
}
