using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using FactionCommand.Core;
using FactionCommand.Factions;
using FactionCommand.Menu;
using FactionCommand.Turns;
using FactionCommand.Units;

namespace FactionCommand.World
{
    public enum NaturalDisasterType
    {
        VolcanicEruption = 0,
        Earthquake = 1,
        Tsunami = 2,
        Hurricane = 3,
        Wildfire = 4,
        Tornado = 5
    }

    /// <summary>
    /// 100% TURN-BASED, TILE-BY-TILE Natural Disasters engine!
    /// Every disaster (Tornado, Hurricane, Tsunami, Earthquake, Wildfire, Volcanic Eruption) spawns as a
    /// persistent 3D board entity anchored on exact hex tile(s) with a glowing Next-Turn Forecast Ring.
    /// During your turn, disasters stay parked on their current hexes so you can plan around them;
    /// when a Turn advances, every active disaster steps discretely 1 hex tile forward along the wind/track,
    /// terraforming ONLY the tiles it enters that turn and damaging units caught in its path!
    /// </summary>
    public class NaturalDisasterSystem : MonoBehaviour
    {
        public static NaturalDisasterSystem Instance { get; private set; }

        public string ActiveDisasterBanner { get; private set; } = "";
        public int ActiveDisasterCount => _activeDisasters.Count;

        /// <summary>True when an active Hurricane or Tornado sits within <paramref name="radius"/> hexes (air units are debuffed there).</summary>
        public bool IsStormNear(Vector2Int hex, int radius)
        {
            for (int i = 0; i < _activeDisasters.Count; i++)
            {
                ActiveBoardDisaster d = _activeDisasters[i];
                if (d == null) continue;
                if (d.Type != NaturalDisasterType.Hurricane && d.Type != NaturalDisasterType.Tornado) continue;
                if (HexMath.HexDistance(d.CurrentHex, hex) <= radius) return true;
            }
            return false;
        }
        public event Action<string> OnDisasterEvent;

        private sealed class ActiveBoardDisaster
        {
            public NaturalDisasterType Type;
            public Vector2Int CurrentHex;
            public Vector2Int StepDir;
            public int TurnsRemaining;
            public int StepsTaken;
            public Transform VisualRoot;
            public Transform ForecastRing;
            public Vector3 TargetWorldPos;
        }

        private sealed class FlyingBlockDebris
        {
            public Transform Tf;
            public Vector3 Vel;
            public Vector3 Spin;
            public float Life;
            public float FloorY;
        }

        private readonly List<ActiveBoardDisaster> _activeDisasters = new List<ActiveBoardDisaster>();
        private readonly List<FlyingBlockDebris> _flyingDebris = new List<FlyingBlockDebris>();
        private readonly List<Vector2Int> _footprintBuf = new List<Vector2Int>(4);
        private Transform _vfxRoot;
        private int _manualCycleIdx;
        private int _turnsSinceLastRandomDisaster = 5;
        private float _bannerTimer;

        private Material _matLava;
        private Material _matWave;
        private Material _matFunnel;
        private Material _matAsh;
        private Material _matTornado;
        private Material _matDebris;
        private Material _matDebrisBrick;
        private Material _matDebrisTimber;
        private Material _matDebrisRock;
        private Material _matDebrisConcrete;
        private Material _matForecast;

        private const int DisasterTypeCount = 6;
        private const int MaxFlyingDebrisBlocks = 48;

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
            _vfxRoot = new GameObject("TurnBasedDisasters").transform;
            _vfxRoot.SetParent(transform, false);

            _matLava     = FactionCommandPalette.CreateUrpLit("DisasterLava",     FactionCommandPalette.HexLavaGlow,     0.10f, 0.35f, FactionCommandPalette.HexLavaGlow * 2.6f);
            _matWave     = FactionCommandPalette.CreateUrpLit("DisasterWave",     FactionCommandPalette.TsunamiFoam,     0.15f, 0.85f, FactionCommandPalette.TsunamiFoam * 1.1f);
            _matFunnel   = FactionCommandPalette.CreateUrpLit("DisasterFunnel",   FactionCommandPalette.HurricaneFunnel, 0.05f, 0.20f);
            _matAsh      = FactionCommandPalette.CreateUrpLit("DisasterAsh",      FactionCommandPalette.SmogCloud,       0.02f, 0.10f);
            _matTornado  = FactionCommandPalette.CreateUrpLit("DisasterTornado",  FactionCommandPalette.TornadoFunnel,   0.02f, 0.15f);
            _matDebris         = FactionCommandPalette.CreateUrpLit("DisasterDebris",   FactionCommandPalette.TornadoDebris,  0.05f, 0.25f);
            _matDebrisBrick    = FactionCommandPalette.CreateUrpLit("DebrisBrick",      FactionCommandPalette.BldBrickRed,    0.05f, 0.20f);
            _matDebrisTimber   = FactionCommandPalette.CreateUrpLit("DebrisTimber",     FactionCommandPalette.CoverTimberLog, 0.02f, 0.16f);
            _matDebrisRock     = FactionCommandPalette.CreateUrpLit("DebrisRock",       FactionCommandPalette.HexRockTop,     0.08f, 0.25f);
            _matDebrisConcrete = FactionCommandPalette.CreateUrpLit("DebrisConcrete",   FactionCommandPalette.BldConcrete,    0.08f, 0.28f);
            _matForecast       = FactionCommandPalette.CreateUrpLit("DisasterForecast", FactionCommandPalette.SignalCrimson,  0.10f, 0.50f, FactionCommandPalette.SignalCrimson * 2.5f);
        }

        public void ResetForWorld()
        {
            EnsureInitialized();
            StopAllCoroutines();
            for (int i = _vfxRoot.childCount - 1; i >= 0; i--)
                Destroy(_vfxRoot.GetChild(i).gameObject);
            _activeDisasters.Clear();
            _flyingDebris.Clear();
            ActiveDisasterBanner = "";
            _bannerTimer = 0f;
            _manualCycleIdx = 0;
            _turnsSinceLastRandomDisaster = 2;
        }

        private void Update()
        {
            float dt = Time.deltaTime;
            if (_bannerTimer > 0f)
            {
                _bannerTimer -= Time.unscaledDeltaTime;
                if (_bannerTimer <= 0f)
                {
                    ActiveDisasterBanner = "";
                    OnDisasterEvent?.Invoke("");
                }
            }

            // Ambient in-place animation ONLY (spin funnel / smooth glide after turn step — NEVER advances hexes in real time!)
            for (int i = 0; i < _activeDisasters.Count; i++)
            {
                ActiveBoardDisaster d = _activeDisasters[i];
                if (d.VisualRoot == null) continue;

                // Smoothly glide onto the newly stepped hex right after Turn End, then stay locked on that hex!
                d.VisualRoot.position = Vector3.Lerp(d.VisualRoot.position, d.TargetWorldPos, 1f - Mathf.Exp(-10f * dt));

                if (d.Type == NaturalDisasterType.Tornado || d.Type == NaturalDisasterType.Hurricane)
                    d.VisualRoot.Rotate(Vector3.up, (d.Type == NaturalDisasterType.Tornado ? 380f : 220f) * dt, Space.Self);
                else if (d.Type == NaturalDisasterType.Wildfire || d.Type == NaturalDisasterType.VolcanicEruption)
                {
                    float pulse = 1f + 0.12f * Mathf.Sin(Time.time * 7f + i);
                    d.VisualRoot.localScale = new Vector3(1f, pulse, 1f);
                }

                if (d.ForecastRing != null)
                {
                    float rp = 1f + 0.06f * Mathf.Sin(Time.unscaledTime * 6f + i);
                    d.ForecastRing.localScale = new Vector3(rp, 1f, rp);
                }
            }

            // Worms-inspired flying shattered block/brick/timber/rock debris chunks with gravity + bounce!
            for (int i = _flyingDebris.Count - 1; i >= 0; i--)
            {
                FlyingBlockDebris fb = _flyingDebris[i];
                fb.Life -= dt;
                if (fb.Life <= 0f || fb.Tf == null)
                {
                    if (fb.Tf != null) Destroy(fb.Tf.gameObject);
                    _flyingDebris.RemoveAt(i);
                    continue;
                }
                fb.Vel.y -= 16.5f * dt;
                Vector3 p = fb.Tf.position + fb.Vel * dt;
                if (p.y < fb.FloorY)
                {
                    p.y = fb.FloorY;
                    fb.Vel.y = Mathf.Abs(fb.Vel.y) * 0.34f;
                    fb.Vel.x *= 0.68f;
                    fb.Vel.z *= 0.68f;
                }
                fb.Tf.position = p;
                fb.Tf.Rotate(fb.Spin * dt, Space.Self);
                if (fb.Life < 0.45f)
                    fb.Tf.localScale *= Mathf.Clamp01(fb.Life / 0.45f + 0.05f);
            }
        }

        /// <summary>Spawns the next Turn-Based Disaster on the board on demand (HUD DISASTER! button).</summary>
        public void TriggerNextDisaster(Vector3 focusWorldPos, InfiniteHexWorld world)
        {
            NaturalDisasterType type = (NaturalDisasterType)(_manualCycleIdx % DisasterTypeCount);
            _manualCycleIdx++;
            SpawnTurnBasedDisaster(type, focusWorldPos, world);
        }

        /// <summary>
        /// Called ONCE per Battle Round / Turn End:
        /// 1. Steps EVERY active disaster 1 exact hex tile forward (terraforming ONLY the tiles entered this turn!),
        /// 2. Advances active downhill LavaFlow 1 tile,
        /// 3. Optionally spawns a new season-weighted disaster if fewer than 2 are currently active.
        /// </summary>
        public void AdvanceDisastersForNewTurn(int battleRound, Vector3 focusWorldPos, InfiniteHexWorld world)
        {
            if (world == null) return;
            EnsureInitialized();

            var affectedChunks = new HashSet<Vector2Int>();
            var hitMessages = new List<string>();
            Vector2Int windStep = WeatherAndWindSystem.Instance != null
                ? WeatherAndWindSystem.Instance.WindAxialStep
                : HexMath.AxialDirections[0];

            // 1. Step every persistent board disaster 1 exact hex tile forward!
            for (int i = _activeDisasters.Count - 1; i >= 0; i--)
            {
                ActiveBoardDisaster d = _activeDisasters[i];
                d.TurnsRemaining--;
                if (d.TurnsRemaining <= 0)
                {
                    if (d.VisualRoot != null) Destroy(d.VisualRoot.gameObject);
                    if (d.ForecastRing != null) Destroy(d.ForecastRing.gameObject);
                    _activeDisasters.RemoveAt(i);
                    continue;
                }

                // Update direction slightly with turn-based wind / tornado wobble
                d.StepDir = ComputeNextStepDir(d, world.ActiveSeed, battleRound, windStep);
                d.CurrentHex += d.StepDir;
                d.StepsTaken++;

                // Dissipate cleanly if a disaster marches off the edge of the playable square map
                if (HexMath.ActiveMapBounds.enabled && !HexMath.ActiveMapBounds.ContainsHex(d.CurrentHex.x, d.CurrentHex.y))
                {
                    if (d.VisualRoot != null) Destroy(d.VisualRoot.gameObject);
                    if (d.ForecastRing != null) Destroy(d.ForecastRing.gameObject);
                    _activeDisasters.RemoveAt(i);
                    continue;
                }

                // Terraform ONLY the hex tile(s) stepped onto THIS turn!
                List<Vector2Int> struckHexes = ApplySingleTurnTileTerraform(d, world, affectedChunks);

                // Reposition 3D disaster visual onto new CurrentHex and update Next-Turn Forecast Ring!
                HexTileData newTile = HexMath.SampleTile(world.ActiveSeed, world.ActivePreset, d.CurrentHex.x, d.CurrentHex.y);
                d.TargetWorldPos = HexMath.HexToWorld(d.CurrentHex.x, d.CurrentHex.y, newTile.TopY);
                if (d.Type == NaturalDisasterType.Tsunami && d.VisualRoot != null)
                {
                    Vector3 fwd = HexMath.HexToWorld(d.StepDir.x, d.StepDir.y, 0f).normalized;
                    if (fwd.sqrMagnitude > 0.01f) d.VisualRoot.rotation = Quaternion.LookRotation(fwd, Vector3.up);
                }
                UpdateForecastRing(d, world);

                // Apply turn-based hazard damage to any unit standing on a struck tile!
                ApplyDisasterDamageToUnits(d.Type, struckHexes, world, hitMessages);
            }

            if (affectedChunks.Count > 0)
            {
                world.RebuildChunksAndUnits(affectedChunks);
                ShakeCamera(0.55f);
            }

            // 2. Spread active molten lava strictly 1 tile downhill per turn
            SpreadActiveLavaOneTile(focusWorldPos, world);

            // 3. RARE, RANDOM, NOT FREQUENT: At most 1 random disaster at a time, minimum 5-turn cooldown, low 14% chance!
            if (_activeDisasters.Count == 0)
            {
                _turnsSinceLastRandomDisaster++;
                if (battleRound >= 4 && _turnsSinceLastRandomDisaster >= 5)
                    MaybeSpawnTurnDisaster(battleRound, focusWorldPos, world);
            }
            else
            {
                _turnsSinceLastRandomDisaster = 0;
            }

            if (hitMessages.Count > 0)
                Announce(string.Join("  ·  ", hitMessages));
            else if (_activeDisasters.Count > 0)
                Announce($"TURN {battleRound}: {_activeDisasters.Count} DEVASTATING DISASTER(S) TORE THROUGH 1 TILE!");
        }

        public void MaybeSpawnTurnDisaster(int battleRound, Vector3 focusWorldPos, InfiniteHexWorld world)
        {
            if (world == null) return;
            // Infrequent (~14% chance when cooldown is satisfied), so every natural disaster is a rare, dramatic event!
            uint roll = HexMath.HashHex(world.ActiveSeed, battleRound, 419, 991u) % 100u;
            if (roll >= 14u) return;

            _turnsSinceLastRandomDisaster = 0;
            uint pick = HexMath.HashHex(world.ActiveSeed, battleRound, 733, 419u) % 100u;
            NaturalDisasterType type;
            switch (HexMath.ActiveSeason)
            {
                case WorldSeason.Summer:
                    type = (pick < 30u) ? NaturalDisasterType.Wildfire
                         : (pick < 55u ? NaturalDisasterType.Hurricane
                         : (pick < 80u ? NaturalDisasterType.Tornado : NaturalDisasterType.VolcanicEruption));
                    break;
                case WorldSeason.Fall:
                    type = (pick < 50u) ? NaturalDisasterType.Hurricane : NaturalDisasterType.Tsunami;
                    break;
                case WorldSeason.Winter:
                    type = (pick < 55u) ? NaturalDisasterType.Earthquake : NaturalDisasterType.VolcanicEruption;
                    break;
                default: // Spring
                    type = (pick < 32u) ? NaturalDisasterType.Tornado
                         : (pick < 56u ? NaturalDisasterType.Tsunami
                         : (pick < 80u ? NaturalDisasterType.Earthquake : NaturalDisasterType.Hurricane));
                    break;
            }
            SpawnTurnBasedDisaster(type, focusWorldPos, world);
        }

        public void SpawnTurnBasedDisaster(NaturalDisasterType type, Vector3 focusWorldPos, InfiniteHexWorld world)
        {
            if (world == null) return;
            EnsureInitialized();

            // Totally random across the entire playable square map — never anchored on camera focus or spawned on armies/bases!
            Vector2Int windStep = WeatherAndWindSystem.Instance != null
                ? WeatherAndWindSystem.Instance.WindAxialStep
                : HexMath.AxialDirections[0];

            var unitHexes = new List<HexKey>(world.Units != null ? world.Units.Count : 0);
            if (world.Units != null)
            {
                for (int i = 0; i < world.Units.Count; i++)
                {
                    TacticalUnitController u = world.Units[i];
                    if (u != null && u.CurrentWounds > 0)
                        unitHexes.Add(new HexKey(u.AnchorHex.x, u.AnchorHex.y));
                }
            }

            var baseHexes = new List<HexKey>();
            if (world.Bases != null && world.Bases.Buildings != null)
            {
                for (int i = 0; i < world.Bases.Buildings.Count; i++)
                {
                    PlacedBuilding b = world.Bases.Buildings[i];
                    if (b != null) baseHexes.Add(b.hex);
                }
            }

            BalanceTuning tuning = FactionCommandBalanceConfig.Active;
            int minUnitBuf = Mathf.Max(1, tuning.DisasterMinUnitBufferHexes);
            int minBaseBuf = Mathf.Max(1, tuning.DisasterMinBaseBufferHexes);

            ulong entropy = (ulong)System.DateTime.UtcNow.Ticks
                ^ ((ulong)_manualCycleIdx * 0x9E3779B97F4A7C15UL)
                ^ ((ulong)world.ActiveSeed * 0xBF58476D1CE4E5B9UL)
                ^ ((ulong)_activeDisasters.Count * 0x94D049BB133111EBUL);

            Func<HexKey, bool> biomePref = null;
            int turns;
            if (type == NaturalDisasterType.VolcanicEruption)
            {
                turns = 5;
                biomePref = h =>
                {
                    HexTileData td = HexMath.SampleTile(world.ActiveSeed, world.ActivePreset, h.q, h.r);
                    return td.Biome == HexBiome.Volcano || td.Biome == HexBiome.VolcanicSlope || td.Biome == HexBiome.LavaFlow || td.Biome == HexBiome.Mountain;
                };
                WeatherAndWindSystem.Instance?.ForceWeatherAndWindBoost(WeatherType.SmogHaze, 0.85f);
            }
            else if (type == NaturalDisasterType.Tsunami)
            {
                turns = 5;
                biomePref = h =>
                {
                    HexTileData td = HexMath.SampleTile(world.ActiveSeed, world.ActivePreset, h.q, h.r);
                    return td.Biome == HexBiome.Water || td.Biome == HexBiome.DeepOcean || td.Biome == HexBiome.CoastBeach || td.Biome == HexBiome.TropicalBeach;
                };
                WeatherAndWindSystem.Instance?.ForceWeatherAndWindBoost(WeatherType.Rainstorm, 0.88f);
            }
            else if (type == NaturalDisasterType.Hurricane)
            {
                turns = 5;
                WeatherAndWindSystem.Instance?.ForceWeatherAndWindBoost(WeatherType.Rainstorm, 1.0f);
            }
            else if (type == NaturalDisasterType.Tornado)
            {
                turns = 6;
                WeatherAndWindSystem.Instance?.ForceWeatherAndWindBoost(WeatherType.Rainstorm, 0.82f);
            }
            else if (type == NaturalDisasterType.Wildfire)
            {
                turns = 5;
                biomePref = h =>
                {
                    HexTileData td = HexMath.SampleTile(world.ActiveSeed, world.ActivePreset, h.q, h.r);
                    return td.HasForest || td.Biome == HexBiome.Grass || td.Biome == HexBiome.Savanna || td.Biome == HexBiome.Meadow;
                };
                WeatherAndWindSystem.Instance?.ForceWeatherAndWindBoost(WeatherType.SmogHaze, 0.78f);
            }
            else // Earthquake
            {
                turns = 4;
            }

            if (!DisasterSpawnRules.TryPickRandomSafeSpawn(
                    entropy, HexMath.ActiveMapBounds, unitHexes, baseHexes, minUnitBuf, minBaseBuf, biomePref, out HexKey chosenKey))
            {
                // Entire map saturated by units/bases: skip spawning rather than dropping directly onto a player's army or base!
                return;
            }
            Vector2Int startHex = new Vector2Int(chosenKey.q, chosenKey.r);

            var d = new ActiveBoardDisaster
            {
                Type = type,
                CurrentHex = startHex,
                StepDir = windStep,
                TurnsRemaining = turns,
                StepsTaken = 0
            };

            var affectedChunks = new HashSet<Vector2Int>();
            List<Vector2Int> struck = ApplySingleTurnTileTerraform(d, world, affectedChunks);

            HexTileData tile = HexMath.SampleTile(world.ActiveSeed, world.ActivePreset, startHex.x, startHex.y);
            Vector3 worldPos = HexMath.HexToWorld(startHex.x, startHex.y, tile.TopY);
            d.TargetWorldPos = worldPos;
            d.VisualRoot = BuildDisasterVisual(type, worldPos, windStep);
            d.ForecastRing = BuildForecastRing();
            UpdateForecastRing(d, world);

            _activeDisasters.Add(d);
            if (affectedChunks.Count > 0)
                world.RebuildChunksAndUnits(affectedChunks);

            var hitMsgs = new List<string>();
            ApplyDisasterDamageToUnits(type, struck, world, hitMsgs);
            ShakeCamera(0.75f);

            string extra = hitMsgs.Count > 0 ? " · " + string.Join(" · ", hitMsgs) : "";
            Announce($"{type.ToString().ToUpperInvariant()} SPAWNED AT ({startHex.x},{startHex.y}) [{turns} TURNS] — MOVES 1 TILE PER TURN!{extra}");
        }

        /// <summary>Returns a live inspector string if hex (q, r) currently holds a disaster or lies in its next-turn path.</summary>
        public string DescribeDisasterAtHex(Vector2Int hex)
        {
            for (int i = 0; i < _activeDisasters.Count; i++)
            {
                ActiveBoardDisaster d = _activeDisasters[i];
                if (d.CurrentHex == hex)
                    return $"ACTIVE {d.Type.ToString().ToUpperInvariant()} HERE ({d.TurnsRemaining} TURNS LEFT)";
                if (d.CurrentHex + d.StepDir == hex)
                    return $"NEXT-TURN DANGER: {d.Type.ToString().ToUpperInvariant()} MOVING HERE NEXT TURN!";
            }
            return "";
        }

        private Vector2Int ComputeNextStepDir(ActiveBoardDisaster d, long seed, int turn, Vector2Int windStep)
        {
            if (d.Type == NaturalDisasterType.Tornado)
            {
                // Tornado weaves ±1 axial hex direction deterministically per turn while generally following wind!
                int curIdx = IndexOfAxial(d.StepDir);
                uint h = HexMath.HashHex(seed, d.CurrentHex.x + turn, d.CurrentHex.y, 823u);
                int turnDelta = (h % 3u == 0u) ? 1 : (h % 3u == 1u ? -1 : 0);
                return HexMath.AxialDirections[(curIdx + turnDelta + 6) % 6];
            }
            if (d.Type == NaturalDisasterType.Hurricane || d.Type == NaturalDisasterType.Wildfire || d.Type == NaturalDisasterType.Tsunami)
                return windStep;
            return d.StepDir;
        }

        private static int IndexOfAxial(Vector2Int dir)
        {
            for (int i = 0; i < 6; i++)
                if (HexMath.AxialDirections[i] == dir) return i;
            return 0;
        }

        /// <summary>
        /// Worms-inspired devastating tile/block destruction:
        /// Wherever a natural disaster touches, it physically shatters stacked tiles, collapses whole 1/2/3-hex
        /// buildings into brick rubble piles, snaps pine forests into overturned timber logs, fractures boulders
        /// into rock scree, strips cover, and launches flying 3D debris blocks!
        /// </summary>
        private List<Vector2Int> ApplySingleTurnTileTerraform(ActiveBoardDisaster d, InfiniteHexWorld world, HashSet<Vector2Int> chunks)
        {
            var struck = new List<Vector2Int>();
            Vector2Int h = d.CurrentHex;
            int dirIdx = IndexOfAxial(d.StepDir);
            Vector2Int flankA = HexMath.AxialDirections[(dirIdx + 1) % 6];
            Vector2Int flankB = HexMath.AxialDirections[(dirIdx + 5) % 6];

            switch (d.Type)
            {
                case NaturalDisasterType.Tornado:
                {
                    // Devastating 3-hex swirling path: deep -2 Lv center crater + 2 scoured flanks ripping buildings, trees, and rocks!
                    ShatterTouchedTile(h, NaturalDisasterType.Tornado, elevDelta: -2, biomeOverride: HexBiome.Badlands, leaveDebrisCover: true, burnToAsh: false, world, chunks, struck);
                    ShatterTouchedTile(h + flankA, NaturalDisasterType.Tornado, elevDelta: -1, biomeOverride: null, leaveDebrisCover: true, burnToAsh: false, world, chunks, struck);
                    ShatterTouchedTile(h + flankB, NaturalDisasterType.Tornado, elevDelta: -1, biomeOverride: null, leaveDebrisCover: true, burnToAsh: false, world, chunks, struck);
                    break;
                }

                case NaturalDisasterType.Hurricane:
                {
                    // Massive 7-hex storm eye: strips forests into logs, collapses buildings into brick rubble, floods coastal tiles!
                    ShatterTouchedTile(h, NaturalDisasterType.Hurricane, elevDelta: -2, biomeOverride: HexBiome.Swamp, leaveDebrisCover: true, burnToAsh: false, world, chunks, struck);
                    for (int i = 0; i < 6; i++)
                    {
                        Vector2Int nb = h + HexMath.AxialDirections[i];
                        HexTileData nt = HexMath.SampleTile(world.ActiveSeed, world.ActivePreset, nb.x, nb.y);
                        bool floodToWater = nt.Elevation <= 1 && nt.Biome != HexBiome.DeepOcean && nt.Biome != HexBiome.Volcano;
                        ShatterTouchedTile(nb, NaturalDisasterType.Hurricane,
                            elevDelta: floodToWater ? -nt.Elevation : (nt.Elevation <= 3 ? -1 : 0),
                            biomeOverride: floodToWater ? HexBiome.Water : (nt.Elevation <= 2 ? (HexBiome?)HexBiome.Swamp : null),
                            leaveDebrisCover: !floodToWater, burnToAsh: false, world, chunks, struck);
                    }
                    break;
                }

                case NaturalDisasterType.Tsunami:
                {
                    // Towering 5-hex-wide tidal wall crashing inland: floods lowlands to Water, carves high banks -2 Lv, sweeps buildings & trees!
                    Vector2Int sideA = HexMath.AxialDirections[(dirIdx + 1) % 6];
                    Vector2Int sideB = HexMath.AxialDirections[(dirIdx + 4) % 6];
                    Vector2Int[] row = { h, h + sideA, h + sideA * 2, h + sideB, h + sideB * 2 };
                    for (int i = 0; i < row.Length; i++)
                    {
                        HexTileData rt = HexMath.SampleTile(world.ActiveSeed, world.ActivePreset, row[i].x, row[i].y);
                        if (rt.Biome == HexBiome.DeepOcean || rt.Biome == HexBiome.Volcano) continue;
                        if (rt.Elevation <= 2)
                            ShatterTouchedTile(row[i], NaturalDisasterType.Tsunami, -rt.Elevation, HexBiome.Water, leaveDebrisCover: false, burnToAsh: false, world, chunks, struck);
                        else if (rt.Elevation <= 5)
                            ShatterTouchedTile(row[i], NaturalDisasterType.Tsunami, -2, HexBiome.Swamp, leaveDebrisCover: true, burnToAsh: false, world, chunks, struck);
                        else
                            ShatterTouchedTile(row[i], NaturalDisasterType.Tsunami, -1, null, leaveDebrisCover: true, burnToAsh: false, world, chunks, struck);
                    }
                    break;
                }

                case NaturalDisasterType.Earthquake:
                {
                    // Cataclysmic tectonic fissure: rips center -3 Lv into a Ravine chasm, fractures flanks -2 Lv, thrusts fault ridge +2 Lv!
                    ShatterTouchedTile(h, NaturalDisasterType.Earthquake, elevDelta: -3, biomeOverride: HexBiome.Ravine, leaveDebrisCover: false, burnToAsh: false, world, chunks, struck);
                    ShatterTouchedTile(h + flankA, NaturalDisasterType.Earthquake, elevDelta: -2, biomeOverride: HexBiome.Ravine, leaveDebrisCover: true, burnToAsh: false, world, chunks, struck);
                    Vector2Int ridge = h + HexMath.AxialDirections[(dirIdx + 2) % 6];
                    ShatterTouchedTile(ridge, NaturalDisasterType.Earthquake, elevDelta: +2, biomeOverride: HexBiome.Highland, leaveDebrisCover: true, burnToAsh: false, world, chunks, struck);
                    break;
                }

                case NaturalDisasterType.Wildfire:
                {
                    // Raging 3-hex wildfire front: incinerates trees, logs, buildings & grass into scorched Badlands ash!
                    ShatterTouchedTile(h, NaturalDisasterType.Wildfire, elevDelta: 0, biomeOverride: HexBiome.BattlefieldScar, leaveDebrisCover: false, burnToAsh: true, world, chunks, struck);
                    ShatterTouchedTile(h + flankA, NaturalDisasterType.Wildfire, elevDelta: 0, biomeOverride: HexBiome.BattlefieldScar, leaveDebrisCover: false, burnToAsh: true, world, chunks, struck);
                    ShatterTouchedTile(h + flankB, NaturalDisasterType.Wildfire, elevDelta: 0, biomeOverride: HexBiome.BattlefieldScar, leaveDebrisCover: false, burnToAsh: true, world, chunks, struck);
                    break;
                }

                case NaturalDisasterType.VolcanicEruption:
                {
                    // Explosive eruption: raises volcanic caldera + blasts all 6 surrounding tiles into molten LavaFlow & cratered rock!
                    if (d.StepsTaken == 0)
                        ShatterTouchedTile(h, NaturalDisasterType.VolcanicEruption, elevDelta: +2, biomeOverride: HexBiome.Volcano, leaveDebrisCover: false, burnToAsh: true, world, chunks, struck);
                    else
                        ShatterTouchedTile(h, NaturalDisasterType.VolcanicEruption, elevDelta: -1, biomeOverride: HexBiome.LavaFlow, leaveDebrisCover: false, burnToAsh: true, world, chunks, struck);

                    for (int i = 0; i < 6; i++)
                    {
                        Vector2Int nb = h + HexMath.AxialDirections[i];
                        bool lavaTile = (i % 2 == 0) || d.StepsTaken == 0;
                        ShatterTouchedTile(nb, NaturalDisasterType.VolcanicEruption,
                            elevDelta: -1, biomeOverride: lavaTile ? HexBiome.LavaFlow : HexBiome.BattlefieldScar,
                            leaveDebrisCover: !lavaTile, burnToAsh: true, world, chunks, struck);
                    }
                    break;
                }
            }
            return struck;
        }

        /// <summary>
        /// Shatters a single touched tile (and if it belongs to a multi-hex building, collapses the ENTIRE
        /// 2-hex or 3-hex building footprint!), transforming buildings -> BrickPile rubble, trees -> OverturnedLogs,
        /// boulders -> RockPile scree, carving stacked tile blocks, and launching flying 3D debris chunks!
        /// </summary>
        private void ShatterTouchedTile(
            Vector2Int h, NaturalDisasterType type, int elevDelta, HexBiome? biomeOverride,
            bool leaveDebrisCover, bool burnToAsh,
            InfiniteHexWorld world, HashSet<Vector2Int> chunks, List<Vector2Int> struck)
        {
            if (HexMath.ActiveMapBounds.enabled && !HexMath.ActiveMapBounds.ContainsHex(h.x, h.y)) return;
            HexTileData cur = HexMath.SampleTile(world.ActiveSeed, world.ActivePreset, h.x, h.y);
            if (cur.Biome == HexBiome.DeepOcean || (cur.Biome == HexBiome.Volcano && type != NaturalDisasterType.VolcanicEruption))
                return;
            if (type == NaturalDisasterType.Wildfire && (cur.Biome == HexBiome.Water || cur.Biome == HexBiome.FrozenIce || cur.Biome == HexBiome.River || cur.Biome == HexBiome.Lake))
                return;

            Vector3 wp = HexMath.HexToWorld(h.x, h.y, cur.TopY);

            // 1. MULTI-HEX BUILDING COLLAPSE: touching ANY tile of a 1-, 2-, or 3-hex building collapses ALL its footprint tiles!
            if (cur.HasBuilding)
            {
                HexMath.GetBuildingFootprintHexes(cur, _footprintBuf);
                for (int i = 0; i < _footprintBuf.Count; i++)
                {
                    Vector2Int bh = _footprintBuf[i];
                    HexTileData bt = HexMath.SampleTile(world.ActiveSeed, world.ActivePreset, bh.x, bh.y);
                    bool keepRubble = leaveDebrisCover && biomeOverride != HexBiome.Water && biomeOverride != HexBiome.LavaFlow && biomeOverride != HexBiome.Volcano;
                    MutateHex(bh, new HexTileMutation
                    {
                        ElevationDelta = Mathf.Min(elevDelta, -1),
                        HasBiomeOverride = biomeOverride.HasValue || burnToAsh,
                        BiomeOverride = biomeOverride ?? HexBiome.Badlands,
                        StripProps = true,
                        HasCoverOverride = keepRubble,
                        CoverOverride = keepRubble ? DeployableCoverType.BrickPile : DeployableCoverType.None
                    }, chunks);
                    if (!struck.Contains(bh)) struck.Add(bh);
                    SpawnFlyingDebrisBurst(HexMath.HexToWorld(bh.x, bh.y, bt.TopY), _matDebrisBrick, _matDebrisConcrete, 5, type);
                }
                return;
            }

            // 2. PINE FORESTS -> Toppled into Overturned Timber Logs (or incinerated to ash in Wildfire/Volcano)!
            if (cur.HasForest)
            {
                bool leaveLogs = leaveDebrisCover && !burnToAsh && biomeOverride != HexBiome.Water && biomeOverride != HexBiome.LavaFlow;
                MutateHex(h, new HexTileMutation
                {
                    ElevationDelta = elevDelta,
                    HasBiomeOverride = true,
                    BiomeOverride = biomeOverride ?? (burnToAsh ? HexBiome.Badlands : HexBiome.Grass),
                    StripProps = true,
                    HasCoverOverride = leaveLogs,
                    CoverOverride = leaveLogs ? DeployableCoverType.OverturnedLogs : DeployableCoverType.None
                }, chunks);
                if (!struck.Contains(h)) struck.Add(h);
                SpawnFlyingDebrisBurst(wp, _matDebrisTimber, burnToAsh ? _matLava : _matDebris, 4, type);
                return;
            }

            // 3. BOULDERS & ROCKS -> Shattered into Jagged Rock Pile scree + cratered elevation!
            if (cur.HasBoulder || cur.Biome == HexBiome.Highland)
            {
                bool leaveScree = leaveDebrisCover && (cur.HasBoulder || elevDelta != 0) && biomeOverride != HexBiome.Water && biomeOverride != HexBiome.LavaFlow;
                MutateHex(h, new HexTileMutation
                {
                    ElevationDelta = elevDelta != 0 ? elevDelta : -1,
                    HasBiomeOverride = biomeOverride.HasValue,
                    BiomeOverride = biomeOverride ?? cur.Biome,
                    StripProps = true,
                    HasCoverOverride = leaveScree && (HexMath.HashHex(world.ActiveSeed, h.x, h.y, 919u) % 2u == 0u),
                    CoverOverride = DeployableCoverType.RockPile
                }, chunks);
                if (!struck.Contains(h)) struck.Add(h);
                SpawnFlyingDebrisBurst(wp, _matDebrisRock, _matDebrisConcrete, 4, type);
                return;
            }

            // 4. EXISTING DEPLOYABLE COVER & STACKED TERRAIN TILES -> Blown apart & carved!
            bool hadCover = cur.CoverType != DeployableCoverType.None;
            MutateHex(h, new HexTileMutation
            {
                ElevationDelta = elevDelta,
                HasBiomeOverride = biomeOverride.HasValue,
                BiomeOverride = biomeOverride ?? cur.Biome,
                StripProps = true
            }, chunks);
            if (!struck.Contains(h)) struck.Add(h);
            if (hadCover || elevDelta != 0 || type == NaturalDisasterType.VolcanicEruption)
            {
                Material mA = (type == NaturalDisasterType.VolcanicEruption || type == NaturalDisasterType.Wildfire) ? _matLava
                            : (type == NaturalDisasterType.Tsunami ? _matWave : _matDebris);
                SpawnFlyingDebrisBurst(wp, mA, _matDebrisRock, hadCover ? 4 : 2, type);
            }
        }

        private void SpawnFlyingDebrisBurst(Vector3 origin, Material matA, Material matB, int count, NaturalDisasterType type)
        {
            if (_vfxRoot == null) return;
            for (int i = 0; i < count; i++)
            {
                // Cap total flying debris blocks for guaranteed buttery 60+ FPS even during massive Earthquakes!
                if (_flyingDebris.Count >= MaxFlyingDebrisBlocks)
                {
                    if (_flyingDebris[0].Tf != null) Destroy(_flyingDebris[0].Tf.gameObject);
                    _flyingDebris.RemoveAt(0);
                }

                GameObject blk = GameObject.CreatePrimitive(PrimitiveType.Cube);
                Destroy(blk.GetComponent<Collider>());
                blk.transform.SetParent(_vfxRoot, false);
                blk.transform.position = origin + new Vector3(UnityEngine.Random.Range(-0.45f, 0.45f), UnityEngine.Random.Range(0.25f, 0.75f), UnityEngine.Random.Range(-0.45f, 0.45f));
                float sz = UnityEngine.Random.Range(0.16f, 0.34f);
                blk.transform.localScale = new Vector3(sz * UnityEngine.Random.Range(0.8f, 1.4f), sz * UnityEngine.Random.Range(0.6f, 1.1f), sz * UnityEngine.Random.Range(0.8f, 1.4f));

                MeshRenderer mr = blk.GetComponent<MeshRenderer>();
                mr.sharedMaterial = (i % 2 == 0) ? matA : matB;
                mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                mr.receiveShadows = false;

                float upBoost = (type == NaturalDisasterType.Tornado || type == NaturalDisasterType.VolcanicEruption) ? 9.5f : 6.8f;
                Vector3 vel = new Vector3(
                    UnityEngine.Random.Range(-3.6f, 3.6f),
                    UnityEngine.Random.Range(upBoost * 0.65f, upBoost * 1.15f),
                    UnityEngine.Random.Range(-3.6f, 3.6f));
                _flyingDebris.Add(new FlyingBlockDebris
                {
                    Tf = blk.transform,
                    Vel = vel,
                    Spin = new Vector3(UnityEngine.Random.Range(-340f, 340f), UnityEngine.Random.Range(-340f, 340f), UnityEngine.Random.Range(-340f, 340f)),
                    Life = UnityEngine.Random.Range(1.2f, 2.2f),
                    FloorY = origin.y + 0.08f
                });
            }
        }

        private void ApplyDisasterDamageToUnits(NaturalDisasterType type, List<Vector2Int> struckHexes, InfiniteHexWorld world, List<string> messages)
        {
            if (world == null || struckHexes == null) return;
            for (int i = 0; i < world.Units.Count; i++)
            {
                TacticalUnitController u = world.Units[i];
                if (u == null) continue;
                if (u.Profile.domainLayer == UnitDomainLayer.Space) continue;
                if (u.Profile.domainLayer == UnitDomainLayer.Subterranean && u.Stance == UnitStance.Burrowed && type != NaturalDisasterType.Earthquake)
                    continue; // Burrowed underground moles are shielded from surface storms (only Earthquakes hit underground!)

                if (struckHexes.Contains(u.AnchorHex))
                {
                    messages.Add(u.ApplyHazardDamage(2, type.ToString().ToUpperInvariant()));
                }
            }
        }

        /// <summary>Spreads active molten lava strictly 1 hex tile downhill per turn!</summary>
        public int SpreadActiveLavaOneTile(Vector3 focusWorldPos, InfiniteHexWorld world)
        {
            if (world == null) return 0;
            EnsureInitialized();

            Vector2Int center = HexMath.WorldToHex(focusWorldPos);
            var lavaSources = new List<HexTileData>();
            const int scanRadius = 12;

            for (int dq = -scanRadius; dq <= scanRadius; dq++)
            {
                for (int dr = -scanRadius; dr <= scanRadius; dr++)
                {
                    if (HexMath.HexDistance(Vector2Int.zero, new Vector2Int(dq, dr)) > scanRadius) continue;
                    HexTileData t = HexMath.SampleTile(world.ActiveSeed, world.ActivePreset, center.x + dq, center.y + dr);
                    if (t.Biome == HexBiome.Volcano || t.Biome == HexBiome.LavaFlow)
                        lavaSources.Add(t);
                }
            }
            if (lavaSources.Count == 0) return 0;

            var newlyLava = new List<Vector2Int>();
            var newlyCooled = new List<Vector2Int>();
            var affectedChunks = new HashSet<Vector2Int>();
            const int maxPerTurn = 4;

            for (int i = 0; i < lavaSources.Count && (newlyLava.Count + newlyCooled.Count) < maxPerTurn; i++)
            {
                HexTileData src = lavaSources[i];
                Vector2Int best = Vector2Int.zero;
                int bestElev = int.MaxValue;
                bool found = false;
                bool hitsWater = false;

                for (int d = 0; d < 6; d++)
                {
                    Vector2Int nbCoord = new Vector2Int(src.Q, src.R) + HexMath.AxialDirections[d];
                    HexTileData nb = HexMath.SampleTile(world.ActiveSeed, world.ActivePreset, nbCoord.x, nbCoord.y);
                    if (nb.Biome == HexBiome.Volcano || nb.Biome == HexBiome.LavaFlow) continue;
                    if (nb.Elevation > src.Elevation) continue;
                    if (nb.Elevation < bestElev)
                    {
                        bestElev = nb.Elevation;
                        best = nbCoord;
                        found = true;
                        hitsWater = (nb.Biome == HexBiome.Water || nb.Biome == HexBiome.DeepOcean || nb.Biome == HexBiome.FrozenIce);
                    }
                }
                if (!found) continue;
                if (hitsWater) { if (!newlyCooled.Contains(best)) newlyCooled.Add(best); }
                else { if (!newlyLava.Contains(best)) newlyLava.Add(best); }
            }

            for (int i = 0; i < newlyLava.Count; i++)
                MutateHex(newlyLava[i], new HexTileMutation { HasBiomeOverride = true, BiomeOverride = HexBiome.LavaFlow, StripProps = true }, affectedChunks);
            for (int i = 0; i < newlyCooled.Count; i++)
                MutateHex(newlyCooled[i], new HexTileMutation { ElevationDelta = 1, HasBiomeOverride = true, BiomeOverride = HexBiome.Highland, StripProps = true }, affectedChunks);

            if (affectedChunks.Count > 0)
            {
                world.RebuildChunksAndUnits(affectedChunks);
                world.ResolveLavaHazardOnUnits();
            }
            return newlyLava.Count;
        }

        // ------------------------------------------------------------------ Persistent 3D Board Disaster Models + Next-Turn Ring
        private Transform BuildDisasterVisual(NaturalDisasterType type, Vector3 worldPos, Vector2Int stepDir)
        {
            var root = new GameObject($"BoardDisaster_{type}").transform;
            root.SetParent(_vfxRoot, false);
            root.position = worldPos;

            switch (type)
            {
                case NaturalDisasterType.Tornado:
                    for (int i = 0; i < 8; i++)
                    {
                        GameObject seg = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                        Destroy(seg.GetComponent<Collider>());
                        seg.transform.SetParent(root, false);
                        float r = 0.24f + i * 0.22f;
                        seg.transform.localPosition = new Vector3(Mathf.Sin(i * 0.8f) * 0.14f, 0.45f + i * 0.82f, Mathf.Cos(i * 0.8f) * 0.14f);
                        seg.transform.localScale = new Vector3(r, 0.44f, r);
                        seg.GetComponent<Renderer>().sharedMaterial = (i % 3 == 0) ? _matDebris : _matTornado;
                    }
                    break;

                case NaturalDisasterType.Hurricane:
                    for (int i = 0; i < 7; i++)
                    {
                        GameObject ring = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                        Destroy(ring.GetComponent<Collider>());
                        ring.transform.SetParent(root, false);
                        float r = 1.15f + i * 0.55f;
                        ring.transform.localPosition = new Vector3(0f, 0.65f + i * 0.90f, 0f);
                        ring.transform.localScale = new Vector3(r, 0.42f, r);
                        ring.GetComponent<Renderer>().sharedMaterial = (i % 2 == 0) ? _matFunnel : _matWave;
                    }
                    break;

                case NaturalDisasterType.Tsunami:
                    Vector3 fwd = HexMath.HexToWorld(stepDir.x, stepDir.y, 0f).normalized;
                    if (fwd.sqrMagnitude > 0.01f) root.rotation = Quaternion.LookRotation(fwd, Vector3.up);
                    for (int i = 0; i < 3; i++)
                    {
                        GameObject tier = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                        Destroy(tier.GetComponent<Collider>());
                        tier.transform.SetParent(root, false);
                        tier.transform.localRotation = Quaternion.Euler(0f, 0f, 90f);
                        tier.transform.localPosition = new Vector3(0f, 0.75f + i * 0.65f, -i * 0.40f);
                        tier.transform.localScale = new Vector3(1.1f - i * 0.22f, 4.2f, 1.1f - i * 0.22f);
                        tier.GetComponent<Renderer>().sharedMaterial = _matWave;
                    }
                    break;

                case NaturalDisasterType.Wildfire:
                case NaturalDisasterType.VolcanicEruption:
                    for (int i = 0; i < 5; i++)
                    {
                        GameObject plume = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                        Destroy(plume.GetComponent<Collider>());
                        plume.transform.SetParent(root, false);
                        plume.transform.localPosition = new Vector3((i % 2 == 0 ? 0.18f : -0.18f), 0.55f + i * 0.62f, (i % 3 == 0 ? 0.14f : -0.14f));
                        float s = 0.72f - i * 0.08f;
                        plume.transform.localScale = new Vector3(s, s * 1.3f, s);
                        plume.GetComponent<Renderer>().sharedMaterial = (i < 3) ? _matLava : _matAsh;
                    }
                    break;

                default: // Earthquake fissure dust pillar
                    for (int i = 0; i < 4; i++)
                    {
                        GameObject puff = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                        Destroy(puff.GetComponent<Collider>());
                        puff.transform.SetParent(root, false);
                        puff.transform.localPosition = new Vector3(0f, 0.45f + i * 0.55f, 0f);
                        puff.transform.localScale = Vector3.one * (0.85f - i * 0.14f);
                        puff.GetComponent<Renderer>().sharedMaterial = _matAsh;
                    }
                    break;
            }
            return root;
        }

        private Transform BuildForecastRing()
        {
            var ring = new GameObject("NextTurnDisasterForecast").transform;
            ring.SetParent(_vfxRoot, false);
            for (int i = 0; i < 6; i++)
            {
                float a = (60f * i) * Mathf.Deg2Rad;
                GameObject edge = GameObject.CreatePrimitive(PrimitiveType.Cube);
                Destroy(edge.GetComponent<Collider>());
                edge.transform.SetParent(ring, false);
                edge.transform.localPosition = new Vector3(Mathf.Cos(a) * 0.82f, 0.10f, Mathf.Sin(a) * 0.82f);
                edge.transform.localRotation = Quaternion.Euler(0f, -60f * i, 0f);
                edge.transform.localScale = new Vector3(0.08f, 0.06f, 0.90f);
                edge.GetComponent<Renderer>().sharedMaterial = _matForecast;
            }
            return ring;
        }

        private static void UpdateForecastRing(ActiveBoardDisaster d, InfiniteHexWorld world)
        {
            if (d.ForecastRing == null || world == null) return;
            Vector2Int nextHex = d.CurrentHex + d.StepDir;
            HexTileData nt = HexMath.SampleTile(world.ActiveSeed, world.ActivePreset, nextHex.x, nextHex.y);
            d.ForecastRing.position = HexMath.HexToWorld(nextHex.x, nextHex.y, nt.TopY + 0.05f);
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
    }
}
