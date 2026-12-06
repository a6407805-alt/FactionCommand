using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using FactionCommand.Core;
using FactionCommand.Factions;
using FactionCommand.Menu;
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

        private readonly List<ActiveBoardDisaster> _activeDisasters = new List<ActiveBoardDisaster>();
        private Transform _vfxRoot;
        private int _manualCycleIdx;
        private float _bannerTimer;

        private Material _matLava;
        private Material _matWave;
        private Material _matFunnel;
        private Material _matAsh;
        private Material _matTornado;
        private Material _matDebris;
        private Material _matForecast;

        private const int DisasterTypeCount = 6;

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
            _matDebris   = FactionCommandPalette.CreateUrpLit("DisasterDebris",   FactionCommandPalette.TornadoDebris,   0.05f, 0.25f);
            _matForecast = FactionCommandPalette.CreateUrpLit("DisasterForecast", FactionCommandPalette.SignalCrimson,   0.10f, 0.50f, FactionCommandPalette.SignalCrimson * 2.5f);
        }

        public void ResetForWorld()
        {
            EnsureInitialized();
            StopAllCoroutines();
            for (int i = _vfxRoot.childCount - 1; i >= 0; i--)
                Destroy(_vfxRoot.GetChild(i).gameObject);
            _activeDisasters.Clear();
            ActiveDisasterBanner = "";
            _bannerTimer = 0f;
            _manualCycleIdx = 0;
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

            // 3. Spawn a new season-weighted disaster if the board has room (< 2 active)
            if (_activeDisasters.Count < 2 && battleRound >= 2)
                MaybeSpawnTurnDisaster(battleRound, focusWorldPos, world);

            if (hitMessages.Count > 0)
                Announce(string.Join("  ·  ", hitMessages));
            else if (_activeDisasters.Count > 0)
                Announce($"TURN {battleRound}: {_activeDisasters.Count} ACTIVE DISASTER(S) ADVANCED 1 TILE!");
        }

        public void MaybeSpawnTurnDisaster(int battleRound, Vector3 focusWorldPos, InfiniteHexWorld world)
        {
            if (world == null) return;
            uint roll = HexMath.HashHex(world.ActiveSeed, battleRound, 419, 991u) % 100u;
            if (roll > 48u) return;

            NaturalDisasterType type;
            switch (HexMath.ActiveSeason)
            {
                case WorldSeason.Summer:
                    type = (roll < 14u) ? NaturalDisasterType.Wildfire
                         : (roll < 26u ? NaturalDisasterType.Hurricane
                         : (roll < 38u ? NaturalDisasterType.Tornado : NaturalDisasterType.VolcanicEruption));
                    break;
                case WorldSeason.Fall:
                    type = (roll < 22u) ? NaturalDisasterType.Hurricane : NaturalDisasterType.Tsunami;
                    break;
                case WorldSeason.Winter:
                    type = (roll < 24u) ? NaturalDisasterType.Earthquake : NaturalDisasterType.VolcanicEruption;
                    break;
                default: // Spring
                    type = (roll < 18u) ? NaturalDisasterType.Tornado
                         : (roll < 30u ? NaturalDisasterType.Tsunami
                         : (roll < 40u ? NaturalDisasterType.Earthquake : NaturalDisasterType.Hurricane));
                    break;
            }
            SpawnTurnBasedDisaster(type, focusWorldPos, world);
        }

        public void SpawnTurnBasedDisaster(NaturalDisasterType type, Vector3 focusWorldPos, InfiniteHexWorld world)
        {
            if (world == null) return;
            EnsureInitialized();

            Vector2Int centerHex = HexMath.WorldToHex(focusWorldPos);
            Vector2Int windStep = WeatherAndWindSystem.Instance != null
                ? WeatherAndWindSystem.Instance.WindAxialStep
                : HexMath.AxialDirections[0];

            // Pick a dramatic starting hex 3–4 tiles away from focus so it marches across the battlefield turn by turn!
            Vector2Int startHex;
            int turns;
            if (type == NaturalDisasterType.VolcanicEruption)
            {
                startHex = HexMath.HexDistance(centerHex, new Vector2Int(8, 5)) <= 12
                    ? new Vector2Int(8, 5)
                    : centerHex + new Vector2Int(3, 2);
                turns = 5;
                WeatherAndWindSystem.Instance?.ForceWeatherAndWindBoost(WeatherType.SmogHaze, 0.85f);
            }
            else if (type == NaturalDisasterType.Tsunami)
            {
                startHex = centerHex - windStep * 3;
                turns = 5;
                WeatherAndWindSystem.Instance?.ForceWeatherAndWindBoost(WeatherType.Rainstorm, 0.88f);
            }
            else if (type == NaturalDisasterType.Hurricane)
            {
                startHex = centerHex - windStep * 3;
                turns = 5;
                WeatherAndWindSystem.Instance?.ForceWeatherAndWindBoost(WeatherType.Rainstorm, 1.0f);
            }
            else if (type == NaturalDisasterType.Tornado)
            {
                startHex = centerHex - windStep * 2 + HexMath.AxialDirections[1];
                turns = 6;
                WeatherAndWindSystem.Instance?.ForceWeatherAndWindBoost(WeatherType.Rainstorm, 0.82f);
            }
            else if (type == NaturalDisasterType.Wildfire)
            {
                startHex = centerHex + new Vector2Int(2, -1);
                turns = 5;
                WeatherAndWindSystem.Instance?.ForceWeatherAndWindBoost(WeatherType.SmogHaze, 0.78f);
            }
            else // Earthquake
            {
                startHex = centerHex - windStep * 2 + new Vector2Int(0, 2);
                turns = 4;
            }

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

        /// <summary>Terraforms ONLY the exact hex tile(s) entered during THIS turn step!</summary>
        private List<Vector2Int> ApplySingleTurnTileTerraform(ActiveBoardDisaster d, InfiniteHexWorld world, HashSet<Vector2Int> chunks)
        {
            var struck = new List<Vector2Int>();
            Vector2Int h = d.CurrentHex;
            HexTileData cur = HexMath.SampleTile(world.ActiveSeed, world.ActivePreset, h.x, h.y);

            switch (d.Type)
            {
                case NaturalDisasterType.Tornado:
                    // Scours ONLY this hex tile as the funnel steps onto it!
                    ScourTornadoTile(h, cur, chunks);
                    struck.Add(h);
                    break;

                case NaturalDisasterType.Hurricane:
                    // Eye + immediate 1-ring strips forests & floods lowlands (Lv <= 2) tile-by-tile!
                    struck.Add(h);
                    ApplyHurricaneToTile(h, cur, chunks);
                    for (int i = 0; i < 6; i++)
                    {
                        Vector2Int nb = h + HexMath.AxialDirections[i];
                        HexTileData nt = HexMath.SampleTile(world.ActiveSeed, world.ActivePreset, nb.x, nb.y);
                        ApplyHurricaneToTile(nb, nt, chunks);
                        struck.Add(nb);
                    }
                    break;

                case NaturalDisasterType.Tsunami:
                    // 5-hex-wide tidal wave row perpendicular to step direction floods low hexes (Lv <= 2)!
                    int dirIdx = IndexOfAxial(d.StepDir);
                    Vector2Int sideA = HexMath.AxialDirections[(dirIdx + 1) % 6];
                    Vector2Int sideB = HexMath.AxialDirections[(dirIdx + 4) % 6];
                    Vector2Int[] row = { h, h + sideA, h + sideA * 2, h + sideB, h + sideB * 2 };
                    for (int i = 0; i < row.Length; i++)
                    {
                        HexTileData rt = HexMath.SampleTile(world.ActiveSeed, world.ActivePreset, row[i].x, row[i].y);
                        if (rt.Elevation <= 1 && rt.Biome != HexBiome.DeepOcean && rt.Biome != HexBiome.Volcano)
                            MutateHex(row[i], new HexTileMutation { ElevationDelta = -rt.Elevation, HasBiomeOverride = true, BiomeOverride = HexBiome.Water, StripProps = true }, chunks);
                        else if (rt.Elevation == 2 && rt.Biome != HexBiome.Volcano)
                            MutateHex(row[i], new HexTileMutation { ElevationDelta = -1, HasBiomeOverride = true, BiomeOverride = HexBiome.Swamp, StripProps = true }, chunks);
                        struck.Add(row[i]);
                    }
                    break;

                case NaturalDisasterType.Earthquake:
                    // Extends canyon rift 1 hex per turn (gentle -2 Lv drop + flanking +1 Lv ridge!)
                    MutateHex(h, new HexTileMutation { ElevationDelta = -2, HasBiomeOverride = true, BiomeOverride = HexBiome.Ravine, StripProps = true }, chunks);
                    int qIdx = IndexOfAxial(d.StepDir);
                    Vector2Int flank = h + HexMath.AxialDirections[(qIdx + 2) % 6];
                    MutateHex(flank, new HexTileMutation { ElevationDelta = 1, HasBiomeOverride = true, BiomeOverride = HexBiome.Highland }, chunks);
                    struck.Add(h);
                    break;

                case NaturalDisasterType.Wildfire:
                    // Scorches this hex tile + 1 adjacent forest tile into Badlands ash!
                    if (cur.Biome != HexBiome.Water && cur.Biome != HexBiome.DeepOcean)
                        MutateHex(h, new HexTileMutation { StripProps = true, HasBiomeOverride = true, BiomeOverride = HexBiome.Badlands }, chunks);
                    struck.Add(h);
                    break;

                case NaturalDisasterType.VolcanicEruption:
                    if (d.StepsTaken == 0)
                        MutateHex(h, new HexTileMutation { ElevationDelta = 2, HasBiomeOverride = true, BiomeOverride = HexBiome.Volcano, StripProps = true }, chunks);
                    else
                        MutateHex(h, new HexTileMutation { HasBiomeOverride = true, BiomeOverride = HexBiome.LavaFlow, StripProps = true }, chunks);
                    struck.Add(h);
                    break;
            }
            return struck;
        }

        private static void ScourTornadoTile(Vector2Int h, HexTileData cur, HashSet<Vector2Int> chunks)
        {
            if (cur.Biome == HexBiome.Water || cur.Biome == HexBiome.DeepOcean || cur.Biome == HexBiome.Volcano || cur.Biome == HexBiome.LavaFlow)
                return;
            if (cur.HasBuilding)
                MutateHex(h, new HexTileMutation { StripProps = true, HasBiomeOverride = true, BiomeOverride = HexBiome.Badlands }, chunks);
            else if (cur.HasForest)
                MutateHex(h, new HexTileMutation { StripProps = true, HasBiomeOverride = true, BiomeOverride = HexBiome.Grass }, chunks);
            else if (cur.Biome == HexBiome.SandDune)
                MutateHex(h, new HexTileMutation { ElevationDelta = -1, HasBiomeOverride = true, BiomeOverride = HexBiome.Sand, StripProps = true }, chunks);
            else if (cur.Elevation >= 4)
                MutateHex(h, new HexTileMutation { ElevationDelta = -1, StripProps = true }, chunks);
            else
                MutateHex(h, new HexTileMutation { StripProps = true }, chunks);
        }

        private static void ApplyHurricaneToTile(Vector2Int h, HexTileData cur, HashSet<Vector2Int> chunks)
        {
            if (cur.Biome == HexBiome.DeepOcean || cur.Biome == HexBiome.Volcano || cur.Biome == HexBiome.LavaFlow) return;
            if (cur.Elevation <= 1 && cur.Biome != HexBiome.Water)
                MutateHex(h, new HexTileMutation { ElevationDelta = -cur.Elevation, HasBiomeOverride = true, BiomeOverride = HexBiome.Water, StripProps = true }, chunks);
            else if (cur.Elevation == 2 || cur.HasForest || cur.HasBuilding)
                MutateHex(h, new HexTileMutation { StripProps = true, HasBiomeOverride = (cur.Elevation <= 2), BiomeOverride = HexBiome.Swamp }, chunks);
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
