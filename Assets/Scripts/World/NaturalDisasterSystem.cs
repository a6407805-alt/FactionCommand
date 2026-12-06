using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using FactionCommand.Core;
using FactionCommand.Menu;

namespace FactionCommand.World
{
    public enum NaturalDisasterType
    {
        VolcanicEruption = 0,
        Earthquake = 1,
        Tsunami = 2,
        Hurricane = 3,
        Wildfire = 4
    }

    /// <summary>
    /// Live Natural Disasters engine that physically TERRAFORMS the 3D hex battlefield in real time
    /// and interacts with Wind Direction and Seasons:
    ///   - Volcanic Eruption: raises a glowing obsidian volcano cone & pours molten LavaFlow downwind
    ///   - Earthquake: tears a jagged deep Ravine fault-line across the map & heaves flanking ridges upward
    ///   - Tsunami: sweeps a towering 3D tidal wave wall across the battlefield, flooding low hexes into Water/Swamp
    ///   - Hurricane: spawns a rotating 3D cyclone vortex funnel moving downwind, ripping forests & cranking wind to 98 KT
    ///   - Wildfire: ignites forests downwind (strongest in Summer/Fall), leaving scorched Badlands & rising ash
    /// </summary>
    public class NaturalDisasterSystem : MonoBehaviour
    {
        public static NaturalDisasterSystem Instance { get; private set; }

        public string ActiveDisasterBanner { get; private set; } = "";
        public event Action<string> OnDisasterEvent;

        private Transform _vfxRoot;
        private int _manualCycleIdx;
        private float _bannerTimer;
        private Material _matLava;
        private Material _matWave;
        private Material _matFunnel;
        private Material _matAsh;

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
            if (_vfxRoot != null) return;
            _vfxRoot = new GameObject("NaturalDisasterVfx").transform;
            _vfxRoot.SetParent(transform, false);

            _matLava   = FactionCommandPalette.CreateUrpLit("DisasterLava",   FactionCommandPalette.HexLavaGlow,     0.10f, 0.35f, FactionCommandPalette.HexLavaGlow * 2.6f);
            _matWave   = FactionCommandPalette.CreateUrpLit("DisasterWave",   FactionCommandPalette.TsunamiFoam,     0.15f, 0.85f, FactionCommandPalette.TsunamiFoam * 0.9f);
            _matFunnel = FactionCommandPalette.CreateUrpLit("DisasterFunnel", FactionCommandPalette.HurricaneFunnel, 0.05f, 0.20f);
            _matAsh    = FactionCommandPalette.CreateUrpLit("DisasterAsh",    FactionCommandPalette.SmogCloud,       0.02f, 0.10f);
        }

        public void ResetForWorld()
        {
            EnsureInitialized();
            StopAllCoroutines();
            for (int i = _vfxRoot.childCount - 1; i >= 0; i--)
                Destroy(_vfxRoot.GetChild(i).gameObject);
            ActiveDisasterBanner = "";
            _bannerTimer = 0f;
            _manualCycleIdx = 0;
        }

        private void Update()
        {
            if (_bannerTimer > 0f)
            {
                _bannerTimer -= Time.unscaledDeltaTime;
                if (_bannerTimer <= 0f)
                {
                    ActiveDisasterBanner = "";
                    OnDisasterEvent?.Invoke("");
                }
            }
        }

        /// <summary>Cycles through all 5 terraforming Natural Disasters on demand (HUD DISASTER button).</summary>
        public void TriggerNextDisaster(Vector3 focusWorldPos, InfiniteHexWorld world)
        {
            NaturalDisasterType type = (NaturalDisasterType)(_manualCycleIdx % 5);
            _manualCycleIdx++;
            TriggerDisaster(type, focusWorldPos, world);
        }

        /// <summary>Season-weighted automatic disaster strike on Battle Round transitions.</summary>
        public void MaybeTriggerTurnDisaster(int battleRound, Vector3 focusWorldPos, InfiniteHexWorld world)
        {
            if (world == null || battleRound < 2) return;
            uint roll = HexMath.HashHex(world.ActiveSeed, battleRound, 419, 991u) % 100u;
            if (roll > 55u) return; // ~55% chance per round so the battlefield stays thrillingly dynamic

            NaturalDisasterType type;
            switch (HexMath.ActiveSeason)
            {
                case WorldSeason.Summer:
                    type = (roll < 20u) ? NaturalDisasterType.Wildfire
                         : (roll < 38u ? NaturalDisasterType.Hurricane : NaturalDisasterType.VolcanicEruption);
                    break;
                case WorldSeason.Fall:
                    type = (roll < 26u) ? NaturalDisasterType.Hurricane : NaturalDisasterType.Tsunami;
                    break;
                case WorldSeason.Winter:
                    type = (roll < 28u) ? NaturalDisasterType.Earthquake : NaturalDisasterType.VolcanicEruption;
                    break;
                default: // Spring
                    type = (roll < 24u) ? NaturalDisasterType.Tsunami
                         : (roll < 42u ? NaturalDisasterType.Earthquake : NaturalDisasterType.Hurricane);
                    break;
            }
            TriggerDisaster(type, focusWorldPos, world);
        }

        public void TriggerDisaster(NaturalDisasterType type, Vector3 focusWorldPos, InfiniteHexWorld world)
        {
            if (world == null) return;
            EnsureInitialized();

            Vector2Int centerHex = HexMath.WorldToHex(focusWorldPos);
            Vector3 windDir = WeatherAndWindSystem.Instance != null ? WeatherAndWindSystem.Instance.WindVector : Vector3.forward;
            var affectedChunks = new HashSet<Vector2Int>();

            switch (type)
            {
                case NaturalDisasterType.VolcanicEruption:
                    ExecuteVolcanicEruption(centerHex, windDir, world, affectedChunks);
                    break;
                case NaturalDisasterType.Earthquake:
                    ExecuteEarthquake(centerHex, windDir, world, affectedChunks);
                    break;
                case NaturalDisasterType.Tsunami:
                    ExecuteTsunami(centerHex, windDir, world, affectedChunks);
                    break;
                case NaturalDisasterType.Hurricane:
                    ExecuteHurricane(centerHex, windDir, world, affectedChunks);
                    break;
                case NaturalDisasterType.Wildfire:
                    ExecuteWildfire(centerHex, windDir, world, affectedChunks);
                    break;
            }

            world.RebuildChunksAndUnits(affectedChunks);
        }

        // ------------------------------------------------------------------ 1. VOLCANIC ERUPTION
        private void ExecuteVolcanicEruption(Vector2Int center, Vector3 windDir, InfiniteHexWorld world, HashSet<Vector2Int> chunks)
        {
            // Pick a dramatic nearby rim hex (preferring the showcase volcano at (3,3) if close!)
            Vector2Int epic = HexMath.HexDistance(center, new Vector2Int(3, 3)) <= 8
                ? new Vector2Int(3, 3)
                : center + new Vector2Int(3, 2);

            MutateHex(epic, new HexTileMutation { ElevationDelta = 4, HasBiomeOverride = true, BiomeOverride = HexBiome.Volcano, StripProps = true }, chunks);

            // Pour molten LavaFlow + scorched volcanic rock downwind!
            Vector3 epicW = HexMath.HexToWorld(epic.x, epic.y, 0f);
            for (int step = 1; step <= 5; step++)
            {
                Vector3 flowPos = epicW + windDir * (step * 1.65f);
                Vector2Int fh = HexMath.WorldToHex(flowPos);
                MutateHex(fh, new HexTileMutation
                {
                    ElevationDelta = step <= 2 ? 2 : 0,
                    HasBiomeOverride = true,
                    BiomeOverride = step <= 3 ? HexBiome.LavaFlow : HexBiome.Badlands,
                    StripProps = true
                }, chunks);

                // Side flanks of the volcanic cone
                Vector2Int side = fh + HexMath.AxialDirections[step % 6];
                MutateHex(side, new HexTileMutation { ElevationDelta = 1, HasBiomeOverride = true, BiomeOverride = HexBiome.LavaFlow, StripProps = true }, chunks);
            }

            WeatherAndWindSystem.Instance?.ForceWeatherAndWindBoost(WeatherType.SmogHaze, 0.85f);
            ShakeCamera(0.75f);
            Announce("VOLCANIC ERUPTION! Molten lava flows & ash plumes carving downwind!");
            StartCoroutine(AnimateVolcanicPlume(HexMath.HexToWorld(epic.x, epic.y, 4.2f), windDir));
        }

        // ------------------------------------------------------------------ 2. EARTHQUAKE
        private void ExecuteEarthquake(Vector2Int center, Vector3 windDir, InfiniteHexWorld world, HashSet<Vector2Int> chunks)
        {
            Vector3 perp = new Vector3(-windDir.z, 0f, windDir.x).normalized;
            Vector3 baseW = HexMath.HexToWorld(center.x, center.y, 0f) + perp * 3.8f;

            // Tear a jagged 13-hex fault-line ravine across the battlefield and heave adjacent cliffs upward!
            for (int i = -6; i <= 6; i++)
            {
                Vector3 p = baseW + windDir * (i * 1.55f) + perp * Mathf.Sin(i * 0.9f) * 1.1f;
                Vector2Int riftHex = HexMath.WorldToHex(p);
                MutateHex(riftHex, new HexTileMutation
                {
                    ElevationDelta = -4,
                    HasBiomeOverride = true,
                    BiomeOverride = HexBiome.Ravine,
                    StripProps = true
                }, chunks);

                // Thrust flanking ridges upward
                Vector2Int flankA = HexMath.WorldToHex(p + perp * 1.85f);
                Vector2Int flankB = HexMath.WorldToHex(p - perp * 1.85f);
                MutateHex(flankA, new HexTileMutation { ElevationDelta = 2, HasBiomeOverride = true, BiomeOverride = HexBiome.Highland, StripProps = (i % 2 == 0) }, chunks);
                MutateHex(flankB, new HexTileMutation { ElevationDelta = 1, StripProps = (i % 3 == 0) }, chunks);
            }

            ShakeCamera(1.15f);
            Announce("MAGNITUDE 8.4 EARTHQUAKE! Deep fault-line ravine ripped across the battlefield!");
            StartCoroutine(AnimateQuakeDust(baseW, windDir));
        }

        // ------------------------------------------------------------------ 3. TSUNAMI
        private void ExecuteTsunami(Vector2Int center, Vector3 windDir, InfiniteHexWorld world, HashSet<Vector2Int> chunks)
        {
            Vector3 origin = HexMath.HexToWorld(center.x, center.y, 0f);
            Vector3 perp = new Vector3(-windDir.z, 0f, windDir.x).normalized;

            // Flood low-lying hexes (Elevation <= 2) into Water/Swamp along the sweeping tsunami front!
            for (int along = -6; along <= 6; along++)
            {
                for (int across = -4; across <= 4; across++)
                {
                    Vector3 wp = origin + windDir * (along * 1.6f) + perp * (across * 1.6f);
                    Vector2Int h = HexMath.WorldToHex(wp);
                    HexTileData cur = HexMath.SampleTile(world.ActiveSeed, world.ActivePreset, h.x, h.y);
                    if (cur.Elevation <= 1 && cur.Biome != HexBiome.DeepOcean && cur.Biome != HexBiome.Volcano)
                    {
                        MutateHex(h, new HexTileMutation { ElevationDelta = -cur.Elevation, HasBiomeOverride = true, BiomeOverride = HexBiome.Water, StripProps = true }, chunks);
                    }
                    else if (cur.Elevation == 2 && Mathf.Abs(across) <= 2 && cur.Biome != HexBiome.Volcano)
                    {
                        MutateHex(h, new HexTileMutation { ElevationDelta = -1, HasBiomeOverride = true, BiomeOverride = HexBiome.Swamp, StripProps = true }, chunks);
                    }
                }
            }

            WeatherAndWindSystem.Instance?.ForceWeatherAndWindBoost(WeatherType.Rainstorm, 0.90f);
            ShakeCamera(0.85f);
            Announce("TSUNAMI SURGE! Coastal lowlands flooded into Water & Swamp!");
            StartCoroutine(AnimateTsunamiWave(origin - windDir * 14f, windDir));
        }

        // ------------------------------------------------------------------ 4. HURRICANE
        private void ExecuteHurricane(Vector2Int center, Vector3 windDir, InfiniteHexWorld world, HashSet<Vector2Int> chunks)
        {
            Vector3 origin = HexMath.HexToWorld(center.x, center.y, 0f);
            Vector3 perp = new Vector3(-windDir.z, 0f, windDir.x).normalized;

            // Rip down forests along the cyclone corridor & saturate terrain into muddy swamp/water
            for (int step = -5; step <= 6; step++)
            {
                for (int w = -2; w <= 2; w++)
                {
                    Vector3 wp = origin + windDir * (step * 1.6f) + perp * (w * 1.5f);
                    Vector2Int h = HexMath.WorldToHex(wp);
                    HexTileData cur = HexMath.SampleTile(world.ActiveSeed, world.ActivePreset, h.x, h.y);
                    if (cur.HasForest || cur.HasBuilding)
                    {
                        MutateHex(h, new HexTileMutation { StripProps = true, HasBiomeOverride = (cur.Elevation <= 2), BiomeOverride = HexBiome.Swamp }, chunks);
                    }
                }
            }

            WeatherAndWindSystem.Instance?.ForceWeatherAndWindBoost(WeatherType.Rainstorm, 1.0f);
            ShakeCamera(0.70f);
            Announce("CATEGORY 5 HURRICANE (98 KT)! Cyclone tearing forests & flooding lowlands downwind!");
            StartCoroutine(AnimateHurricaneFunnel(origin - windDir * 11f, windDir));
        }

        // ------------------------------------------------------------------ 5. WILDFIRE
        private void ExecuteWildfire(Vector2Int center, Vector3 windDir, InfiniteHexWorld world, HashSet<Vector2Int> chunks)
        {
            Vector3 origin = HexMath.HexToWorld(center.x, center.y, 0f);
            Vector3 perp = new Vector3(-windDir.z, 0f, windDir.x).normalized;
            int burned = 0;

            for (int step = -3; step <= 6; step++)
            {
                for (int w = -3; w <= 3; w++)
                {
                    Vector3 wp = origin + windDir * (step * 1.55f) + perp * (w * 1.55f);
                    Vector2Int h = HexMath.WorldToHex(wp);
                    HexTileData cur = HexMath.SampleTile(world.ActiveSeed, world.ActivePreset, h.x, h.y);
                    if (cur.HasForest || cur.Biome == HexBiome.Grass)
                    {
                        if (cur.HasForest || (Mathf.Abs(w) <= 1 && step >= 0))
                        {
                            MutateHex(h, new HexTileMutation { StripProps = true, HasBiomeOverride = true, BiomeOverride = HexBiome.Badlands }, chunks);
                            burned++;
                        }
                    }
                }
            }

            WeatherAndWindSystem.Instance?.ForceWeatherAndWindBoost(WeatherType.SmogHaze, 0.80f);
            Announce($"WIND-DRIVEN WILDFIRE! {Mathf.Max(6, burned)} hexes scorched downwind!");
            StartCoroutine(AnimateVolcanicPlume(origin + windDir * 3f + Vector3.up * 1.6f, windDir));
        }

        private static void MutateHex(Vector2Int hex, HexTileMutation delta, HashSet<Vector2Int> affectedChunks)
        {
            HexMath.ApplyMutation(hex, delta);
            affectedChunks.Add(new Vector2Int(
                HexMath.FloorDiv(hex.x, HexMath.ChunkSize),
                HexMath.FloorDiv(hex.y, HexMath.ChunkSize)));
        }

        private void Announce(string msg)
        {
            ActiveDisasterBanner = msg;
            _bannerTimer = 8.5f;
            OnDisasterEvent?.Invoke(msg);
        }

        private static void ShakeCamera(float amount)
        {
            WarTableBackdrop backdrop = FindFirstObjectByType<WarTableBackdrop>();
            backdrop?.AddCameraShake(amount);
        }

        // ------------------------------------------------------------------ 3D Disaster Spectacle Coroutines
        private IEnumerator AnimateTsunamiWave(Vector3 startPos, Vector3 dir)
        {
            var root = new GameObject("TsunamiWaveWall").transform;
            root.SetParent(_vfxRoot, false);
            root.position = startPos;
            root.rotation = Quaternion.LookRotation(dir, Vector3.up);

            for (int i = 0; i < 3; i++)
            {
                GameObject tier = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                Destroy(tier.GetComponent<Collider>());
                tier.transform.SetParent(root, false);
                tier.transform.localRotation = Quaternion.Euler(0f, 0f, 90f);
                tier.transform.localPosition = new Vector3(0f, 0.9f + i * 0.85f, -i * 0.55f);
                tier.transform.localScale = new Vector3(1.5f - i * 0.28f, 11.5f, 1.5f - i * 0.28f);
                tier.GetComponent<Renderer>().sharedMaterial = _matWave;
            }

            float t = 0f;
            while (t < 3.6f)
            {
                t += Time.deltaTime;
                root.position = startPos + dir * (t * 8.2f);
                float hScale = Mathf.Sin(Mathf.Clamp01(t / 3.6f) * Mathf.PI);
                root.localScale = new Vector3(1f, Mathf.Max(0.15f, hScale * 1.45f), 1f);
                yield return null;
            }
            Destroy(root.gameObject);
        }

        private IEnumerator AnimateHurricaneFunnel(Vector3 startPos, Vector3 dir)
        {
            var root = new GameObject("HurricaneCyclone").transform;
            root.SetParent(_vfxRoot, false);
            root.position = startPos;

            for (int i = 0; i < 8; i++)
            {
                GameObject ring = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                Destroy(ring.GetComponent<Collider>());
                ring.transform.SetParent(root, false);
                float r = 0.7f + i * 0.62f;
                ring.transform.localPosition = new Vector3(Mathf.Sin(i * 0.8f) * 0.28f, 0.6f + i * 0.95f, Mathf.Cos(i * 0.8f) * 0.28f);
                ring.transform.localScale = new Vector3(r, 0.42f, r);
                ring.GetComponent<Renderer>().sharedMaterial = (i % 2 == 0) ? _matFunnel : _matWave;
            }

            float t = 0f;
            while (t < 5.5f)
            {
                t += Time.deltaTime;
                root.position = startPos + dir * (t * 4.4f);
                root.Rotate(Vector3.up, 340f * Time.deltaTime, Space.Self);
                yield return null;
            }
            Destroy(root.gameObject);
        }

        private IEnumerator AnimateVolcanicPlume(Vector3 origin, Vector3 windDir)
        {
            var root = new GameObject("VolcanoEruptionVfx").transform;
            root.SetParent(_vfxRoot, false);

            var bombs = new List<(Transform tf, Vector3 vel)>();
            var rng = new System.Random();
            for (int i = 0; i < 18; i++)
            {
                GameObject b = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                Destroy(b.GetComponent<Collider>());
                b.transform.SetParent(root, false);
                b.transform.position = origin;
                float s = 0.22f + (float)rng.NextDouble() * 0.42f;
                b.transform.localScale = Vector3.one * s;
                b.GetComponent<Renderer>().sharedMaterial = (i % 3 == 0) ? _matAsh : _matLava;
                Vector3 vel = windDir * (2.5f + (float)rng.NextDouble() * 4.5f)
                    + new Vector3((float)(rng.NextDouble() * 5.0 - 2.5), 5.5f + (float)rng.NextDouble() * 5.5f, (float)(rng.NextDouble() * 5.0 - 2.5));
                bombs.Add((b.transform, vel));
            }

            float t = 0f;
            while (t < 3.4f)
            {
                float dt = Time.deltaTime;
                t += dt;
                for (int i = 0; i < bombs.Count; i++)
                {
                    var item = bombs[i];
                    item.vel.y -= 9.5f * dt;
                    item.tf.position += item.vel * dt;
                    bombs[i] = item;
                }
                yield return null;
            }
            Destroy(root.gameObject);
        }

        private IEnumerator AnimateQuakeDust(Vector3 origin, Vector3 dir)
        {
            var root = new GameObject("QuakeDustVfx").transform;
            root.SetParent(_vfxRoot, false);
            var puffs = new List<Transform>();
            for (int i = -5; i <= 5; i++)
            {
                GameObject p = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                Destroy(p.GetComponent<Collider>());
                p.transform.SetParent(root, false);
                p.transform.position = origin + dir * (i * 1.5f) + Vector3.up * 0.4f;
                p.transform.localScale = Vector3.one * 0.65f;
                p.GetComponent<Renderer>().sharedMaterial = _matAsh;
                puffs.Add(p.transform);
            }

            float t = 0f;
            while (t < 2.6f)
            {
                t += Time.deltaTime;
                for (int i = 0; i < puffs.Count; i++)
                {
                    puffs[i].position += Vector3.up * (1.2f * Time.deltaTime);
                    float s = Mathf.Lerp(0.75f, 0.05f, t / 2.6f);
                    puffs[i].localScale = Vector3.one * s;
                }
                yield return null;
            }
            Destroy(root.gameObject);
        }
    }
}
