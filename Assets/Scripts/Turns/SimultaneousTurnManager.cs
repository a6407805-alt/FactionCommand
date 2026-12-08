using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using FactionCommand.Core;
using FactionCommand.Factions;
using FactionCommand.Networking;
using FactionCommand.Units;
using FactionCommand.World;

namespace FactionCommand.Turns
{
    public enum TurnLoopPhase
    {
        Inactive = 0,
        PickingStart = 1,       // click a hex to choose where your army deploys
        WaitingForStarts = 2,   // your pick is in; waiting for the other players
        Planning = 3,           // give orders, then press READY
        WaitingForPlayers = 4,  // you're READY; waiting for the others (you can still un-ready)
        Resolving = 5,          // everyone's orders are playing out
        RedoPrompt = 6,         // one of your orders broke: give one replacement order (or hold)
        WaitingForRedo = 7      // another player is redoing an order
    }

    [Serializable]
    public class TurnPlayer
    {
        public int playerId;
        public int teamId;
        public string name = "";
        public bool isAI;
    }

    /// <summary>
    /// Civ-style simultaneous turns for the war table:
    ///   pick a start hex → everyone plans orders → READY → the host resolves all orders together →
    ///   conflicts pause resolution so the affected player redoes that order → results play back on every PC.
    /// Offline (skirmish / campaign) this machine is the host and runs a simple AI for the other team.
    /// Online the VPN lobby host resolves; clients send picks, plans and redos and play back the host's results.
    /// </summary>
    public class SimultaneousTurnManager : MonoBehaviour
    {
        public static SimultaneousTurnManager Instance { get; private set; }

        public TurnLoopPhase Phase { get; private set; } = TurnLoopPhase.Inactive;
        public int TurnNumber { get; private set; } = 1;
        public int LocalPlayerId { get; private set; } = 1;
        public int LocalTeamId { get; private set; }
        public bool IsNetworked { get; private set; }
        public bool IsHost => !IsNetworked || (_net != null && _net.Role == NetworkRole.Host);
        public bool IsMatchActive => Phase != TurnLoopPhase.Inactive;
        /// <summary>True while clicks and shots should become queued orders instead of happening right away.</summary>
        public bool CapturesOrders => Phase == TurnLoopPhase.Planning || Phase == TurnLoopPhase.RedoPrompt;
        public ConflictInfo LocalConflict { get; private set; }
        public string StatusLine { get; private set; } = "";
        public string DetailLine { get; private set; } = "";
        public IReadOnlyList<TurnOrder> PlannedOrders => _myOrders;
        public IReadOnlyList<TurnPlayer> Players => _players;
        public int MinStartDistance { get; set; } = StartLocationRules.DefaultMinDistance;
        public float PlanningSecondsRemaining { get; private set; }
        public bool HasActivePlanningTimer => Phase == TurnLoopPhase.Planning && GameSettings.PlanningTimerSeconds > 0;

        /// <summary>Raised whenever the phase, status text or order list changes (the HUD listens).</summary>
        public event Action OnStatusChanged;
        public event Action OnPlanningTurnStarted;
        public event Action<List<string>> OnCombatLogUpdated;

        public UnitWalkthroughState Walkthrough { get; } = new UnitWalkthroughState();
        public bool IsPlayerReady(int playerId) => _readyPlayers.Contains(playerId);

        public List<string> LastTurnCombatLog { get; } = new List<string>();
        public bool IsReplaying => Phase == TurnLoopPhase.Resolving && _playbackRoutine != null;

        public void SkipReplay()
        {
            if (Phase == TurnLoopPhase.Resolving)
                _skipReplayRequested = true;
        }

        private InfiniteHexWorld _world;
        private VpnNetworkSession _net;
        private readonly List<TurnPlayer> _players = new List<TurnPlayer>();
        private readonly List<TurnOrder> _myOrders = new List<TurnOrder>();
        private int _orderCounter;
        private HexKey? _myStartPick;
        private bool _restoreFogAfterPick;

        // Host-only state
        private readonly Dictionary<int, StartPick> _startPicks = new Dictionary<int, StartPick>();
        private readonly Dictionary<int, PlayerTurnPlan> _plans = new Dictionary<int, PlayerTurnPlan>();
        private SimultaneousTurnResolver _resolver;
        private int _sentEventCount;
        private int _resolvingTurn;

        // Playback state (every machine)
        private readonly Queue<ResolutionEvent> _playback = new Queue<ResolutionEvent>();
        private readonly List<ResolutionEvent> _turnEventsHistory = new List<ResolutionEvent>();
        private ConflictInfo _incomingConflict;
        private List<UnitFinalState> _incomingFinals;
        private bool _turnCompleteReceived;
        private bool _skipReplayRequested;
        private Coroutine _playbackRoutine;
        private float _lastPlaybackTime;
        private readonly HashSet<int> _readyPlayers = new HashSet<int>();

        // Visuals
        private readonly Dictionary<int, LineRenderer> _orderGhosts = new Dictionary<int, LineRenderer>();
        private LineRenderer _aimPreview;
        private Transform _startMarker;
        private Material _matMoveGhost, _matShotGhost, _matAimPreview, _matStartMarker, _matTracer, _matBlast;
        private Transform _visualRoot;

        // ================================================================== Lifecycle
        private void Awake()
        {
            Instance = this;
        }

        public void Initialize(InfiniteHexWorld world)
        {
            _world = world;
            if (_visualRoot != null) return;
            _visualRoot = new GameObject("TurnOrderVisuals").transform;
            _visualRoot.SetParent(transform, false);
            _matMoveGhost = FactionCommandPalette.CreateUrpLit("TurnMoveGhost", FactionCommandPalette.BrassBright, 0.1f, 0.4f, FactionCommandPalette.BrassBright * 1.8f);
            _matShotGhost = FactionCommandPalette.CreateUrpLit("TurnShotGhost", FactionCommandPalette.SignalCrimson, 0.1f, 0.4f, FactionCommandPalette.SignalCrimson * 1.8f);
            _matAimPreview = FactionCommandPalette.CreateUrpLit("TurnAimPreview", FactionCommandPalette.TacticalTeal, 0.1f, 0.4f, FactionCommandPalette.TacticalTeal * 2.2f);
            _matStartMarker = FactionCommandPalette.CreateUrpLit("TurnStartMarker", FactionCommandPalette.ConfirmEmerald, 0.1f, 0.4f, FactionCommandPalette.ConfirmEmerald * 2.0f);
            _matTracer = FactionCommandPalette.CreateUrpLit("TurnTracer", FactionCommandPalette.BrassBright, 0.1f, 0.4f, FactionCommandPalette.BrassBright * 3.0f);
            _matBlast = FactionCommandPalette.CreateUrpLit("TurnBlast", FactionCommandPalette.HexLavaGlow, 0.1f, 0.4f, FactionCommandPalette.HexLavaGlow * 3.2f);

            _aimPreview = CreateLine("AimPreview", _matAimPreview, 0.035f);
            _aimPreview.gameObject.SetActive(false);
        }

        private void OnDestroy()
        {
            if (_net != null) _net.OnGameMessage -= HandleNetMessage;
            if (Instance == this) Instance = null;
        }

        /// <summary>Starts a match: everyone picks a start hex, then turn 1 planning begins.</summary>
        public void BeginMatch(List<TurnPlayer> players, int localPlayerId, bool networked)
        {
            EndMatch();
            _net = VpnNetworkSession.Instance;
            IsNetworked = networked && _net != null && _net.Role != NetworkRole.Offline;
            if (_net != null)
            {
                _net.OnGameMessage -= HandleNetMessage;
                if (IsNetworked) _net.OnGameMessage += HandleNetMessage;
            }

            _players.Clear();
            _players.AddRange(players);
            _players.Sort((a, b) => a.playerId.CompareTo(b.playerId));
            LocalPlayerId = localPlayerId;
            TurnPlayer me = _players.Find(p => p.playerId == localPlayerId);
            LocalTeamId = me != null ? me.teamId : 0;
            InfiniteHexWorld.LocalTeamId = LocalTeamId;
            TurnNumber = 1;
            _orderCounter = 0;

            _world?.ClearUnitsForMatch();
            _world?.Economy?.ResetForMatch(MatchEconomyAndVictorySystem.DefaultTargetVp);
            _world?.Bases?.ResetForMatch();
            // With no units yet, fog of war would hide the whole map: lift it while everyone picks.
            _restoreFogAfterPick = _world != null && _world.IsFogEnabled;
            if (_restoreFogAfterPick) _world.ToggleFogOfWar();
            SetPhase(TurnLoopPhase.PickingStart,
                "PICK YOUR START: click a hex to deploy your army",
                $"Starts must be at least {MinStartDistance} hexes apart. Picks are revealed together.");
        }

        public void EndMatch()
        {
            if (_playbackRoutine != null) StopCoroutine(_playbackRoutine);
            _playbackRoutine = null;
            _playback.Clear();
            _plans.Clear();
            _startPicks.Clear();
            _readyPlayers.Clear();
            _resolver = null;
            _myStartPick = null;
            LocalConflict = null;
            ClearOrders();
            if (_startMarker != null) _startMarker.gameObject.SetActive(false);
            if (_aimPreview != null) _aimPreview.gameObject.SetActive(false);
            if (_net != null) _net.OnGameMessage -= HandleNetMessage;
            RestoreFog();
            InfiniteHexWorld.LocalTeamId = 0;
            Phase = TurnLoopPhase.Inactive;
            StatusLine = "";
            DetailLine = "";
            OnStatusChanged?.Invoke();
        }

        private void RestoreFog()
        {
            if (_restoreFogAfterPick && _world != null && !_world.IsFogEnabled) _world.ToggleFogOfWar();
            _restoreFogAfterPick = false;
        }

        private void SetPhase(TurnLoopPhase phase, string status, string detail = "")
        {
            Phase = phase;
            StatusLine = status;
            DetailLine = detail;
            OnStatusChanged?.Invoke();
        }

        private void Feedback(string msg) => _world?.PostFeedback(msg);

        private TurnPlayer PlayerForTeam(int teamId) => _players.Find(p => p.teamId == teamId);
        private int OwnerOf(TacticalUnitController u) { TurnPlayer p = PlayerForTeam(u.TeamId); return p != null ? p.playerId : -1; }
        private string PlayerName(int playerId) { TurnPlayer p = _players.Find(x => x.playerId == playerId); return p != null ? p.name : $"Player {playerId}"; }

        // ================================================================== Start location pick
        /// <summary>World click while picking a start. Returns true if the click was used.</summary>
        public bool TryPickStart(Vector2Int hex)
        {
            if (Phase != TurnLoopPhase.PickingStart || _world == null) return false;
            if (!_world.IsValidStartHex(hex, out string why))
            {
                Feedback($"Can't start at ({hex.x}, {hex.y}): {why}");
                return true;
            }
            _myStartPick = new HexKey(hex.x, hex.y);
            ShowStartMarker(hex);
            SetPhase(TurnLoopPhase.WaitingForStarts, "START PICKED: waiting for the other commanders", $"Your pick ({hex.x}, {hex.y}) stays secret until everyone has picked.");
            var msg = new StartPickMsg { playerId = LocalPlayerId, hex = _myStartPick.Value };
            if (IsHost) HostReceiveStartPick(msg);
            else _net.SendGameMessageToHost(JsonUtility.ToJson(msg));
            return true;
        }

        private void HostReceiveStartPick(StartPickMsg msg)
        {
            if (_startPicks.TryGetValue(msg.playerId, out StartPick existing) && existing.locked) return;
            _startPicks[msg.playerId] = new StartPick { playerId = msg.playerId, hex = msg.hex };

            foreach (TurnPlayer p in _players)
                if (!p.isAI && !_startPicks.ContainsKey(p.playerId)) return; // still waiting on a human

            // AI players pick last, far from everyone who has picked.
            foreach (TurnPlayer p in _players)
                if (p.isAI && !_startPicks.ContainsKey(p.playerId))
                    _startPicks[p.playerId] = new StartPick { playerId = p.playerId, hex = ChooseAiStart(p) };

            var picks = new List<StartPick>(_startPicks.Values);
            picks.Sort((a, b) => a.playerId.CompareTo(b.playerId));
            List<int> repick = StartLocationRules.FindRepicks(picks, MinStartDistance);
            foreach (StartPick sp in picks)
                if (!repick.Contains(sp.playerId)) sp.locked = true;
            foreach (int pid in repick)
            {
                _startPicks.Remove(pid);
                TurnPlayer ai = _players.Find(x => x.playerId == pid && x.isAI);
                if (ai != null) _startPicks[pid] = new StartPick { playerId = pid, hex = ChooseAiStart(ai), locked = true };
            }
            repick.RemoveAll(pid => _players.Exists(x => x.playerId == pid && x.isAI));

            var reveal = new StartRevealMsg { picks = picks, repick = repick, final = repick.Count == 0 };
            if (reveal.final)
            {
                reveal.picks = new List<StartPick>(_startPicks.Values);
                reveal.picks.Sort((a, b) => a.playerId.CompareTo(b.playerId));
            }
            if (IsNetworked) _net.BroadcastGameMessage(JsonUtility.ToJson(reveal));
            ApplyStartReveal(reveal);
        }

        private HexKey ChooseAiStart(TurnPlayer ai)
        {
            // Look outward from the first locked or human pick in seeded directions for a valid, distant hex.
            HexKey anchor = new HexKey(0, 0);
            foreach (StartPick sp in _startPicks.Values) { anchor = sp.hex; break; }
            var rng = new System.Random(unchecked((int)(_world != null ? _world.ActiveSeed : 1) ^ (ai.playerId * 7919)));
            int dist = MinStartDistance + 4;
            for (int attempt = 0; attempt < 60; attempt++)
            {
                double ang = rng.NextDouble() * Math.PI * 2.0;
                int q = anchor.q + (int)Math.Round(Math.Cos(ang) * dist);
                int r = anchor.r + (int)Math.Round(Math.Sin(ang) * dist);
                var cand = new HexKey(q, r);
                bool farEnough = true;
                foreach (StartPick sp in _startPicks.Values)
                    if (sp.playerId != ai.playerId && HexKey.Distance(sp.hex, cand) < MinStartDistance) { farEnough = false; break; }
                if (farEnough && _world != null && _world.IsValidStartHex(new Vector2Int(q, r), out _)) return cand;
                if (attempt % 12 == 11) dist += 2;
            }
            return new HexKey(anchor.q + dist, anchor.r);
        }

        private void ApplyStartReveal(StartRevealMsg reveal)
        {
            if (!reveal.final)
            {
                if (reveal.repick.Contains(LocalPlayerId))
                {
                    _myStartPick = null;
                    if (_startMarker != null) _startMarker.gameObject.SetActive(false);
                    SetPhase(TurnLoopPhase.PickingStart, "START TOO CLOSE: pick again",
                             $"Another commander picked within {MinStartDistance} hexes of you. Click a new start hex.");
                }
                else
                {
                    SetPhase(TurnLoopPhase.WaitingForStarts, "START ACCEPTED: waiting while others re-pick", "");
                }
                return;
            }

            if (_startMarker != null) _startMarker.gameObject.SetActive(false);
            RestoreFog();
            // Clear open ground for each commander's base first (same hexes on every machine).
            foreach (StartPick sp in reveal.picks)
                _world.ClearBaseSite(TurnUnitAdapter.ToHex(sp.hex), BaseBuildingRules.HqTerritoryRadius);
            // Every machine spawns armies in the same order (by player id) so unit ids match everywhere.
            foreach (StartPick sp in reveal.picks)
            {
                TurnPlayer p = _players.Find(x => x.playerId == sp.playerId);
                if (p == null) continue;
                _world.SpawnStartingArmy(p.teamId, TurnUnitAdapter.ToHex(sp.hex));
            }
            _world.Bases?.RecomputeTerritory(_world.Economy); // HQs now exist: draw starting territory
            StartPicked(reveal.picks.Find(x => x.playerId == LocalPlayerId));
            BeginPlanning();
        }

        private void StartPicked(StartPick mine)
        {
            if (mine == null || _world == null) return;
            Vector3 focus = HexMath.HexToWorld(mine.hex.q, mine.hex.r, 0f);
            _world.FocusCameraOn(focus);
        }

        // ================================================================== Planning
        private void BeginPlanning()
        {
            ClearOrders();
            Walkthrough.BeginNewTurn();
            LocalConflict = null;
            _readyPlayers.Clear();
            _plans.Clear();
            _turnEventsHistory.Clear();
            _skipReplayRequested = false;
            _turnCompleteReceived = false;
            _incomingFinals = null;
            _incomingConflict = null;
            PlanningSecondsRemaining = GameSettings.PlanningTimerSeconds;
            RebuildGhosts();
            SetPhase(TurnLoopPhase.Planning, $"TURN {TurnNumber}: PLAN YOUR ORDERS, THEN PRESS READY",
                     "Right-click to move/attack. Use [H] Hold, [K] Skip, [N] Next Unit. Click Ready when done.");
            OnPlanningTurnStarted?.Invoke();
        }

        private int NextOrderId() => LocalPlayerId * 100000 + (++_orderCounter);

        private bool CanOrder(TacticalUnitController u, out string why)
        {
            why = "";
            if (!CapturesOrders) { why = "Orders are locked while the turn resolves."; return false; }
            if (u == null) { why = "Select a unit first."; return false; }
            if (u.TeamId != LocalTeamId) { why = "That's not your unit."; return false; }
            if (Phase == TurnLoopPhase.RedoPrompt && LocalConflict != null && !LocalConflict.eligibleUnitIds.Contains(u.UnitId))
            { why = $"{u.DisplayName} can't take over: pick a highlighted unit, or HOLD."; return false; }
            return true;
        }

        private int CountAttacks(int unitId) => _myOrders.FindAll(o => o.unitId == unitId && o.IsAttack).Count;

        public bool QueueMove(TacticalUnitController u, List<Vector2Int> path)
        {
            if (!CanOrder(u, out string why)) { Feedback(why); return false; }
            if (path == null || path.Count == 0) return false;
            if (Phase == TurnLoopPhase.RedoPrompt && (LocalConflict == null || !LocalConflict.movementRedo))
            { Feedback("This redo needs an attack order, or HOLD."); return false; }

            // GUESS: one move per unit per turn; re-issuing a move replaces the old one; a layer change uses the move.
            _myOrders.RemoveAll(o => o.unitId == u.UnitId && (o.kind == TurnOrderKind.Move || o.kind == TurnOrderKind.ShiftLayer));
            var order = new TurnOrder { orderId = NextOrderId(), playerId = LocalPlayerId, unitId = u.UnitId, kind = TurnOrderKind.Move };
            foreach (Vector2Int h in path) order.path.Add(TurnUnitAdapter.ToKey(h));
            int carry = PredictJetStreamCarry(u, order.path).Count;
            string ride = carry > 0 ? $"  ·  JET STREAM +{carry}" : "";
            return AddOrder(order, $"{u.DisplayName}: MOVE {path.Count} HEX{(path.Count == 1 ? "" : "ES")} to ({path[path.Count - 1].x}, {path[path.Count - 1].y}){ride}");
        }

        public bool QueueLayerShift(TacticalUnitController u, int direction)
        {
            if (!CanOrder(u, out string why)) { Feedback(why); return false; }
            if (Phase == TurnLoopPhase.RedoPrompt) { Feedback("Redo with a move or an attack, or HOLD."); return false; }
            if (u.Profile == null || !u.Profile.canTransitLayers) { Feedback($"{u.DisplayName} cannot change altitude layers."); return false; }
            _myOrders.RemoveAll(o => o.unitId == u.UnitId && (o.kind == TurnOrderKind.Move || o.kind == TurnOrderKind.ShiftLayer));
            var order = new TurnOrder { orderId = NextOrderId(), playerId = LocalPlayerId, unitId = u.UnitId, kind = TurnOrderKind.ShiftLayer, layerDirection = direction };
            return AddOrder(order, $"{u.DisplayName}: {(direction > 0 ? "CLIMB" : "DESCEND")} ONE LAYER (uses its move)");
        }

        public bool QueueStance(TacticalUnitController u, UnitStance stance)
        {
            if (!CanOrder(u, out string why)) { Feedback(why); return false; }
            if (Phase == TurnLoopPhase.RedoPrompt) { Feedback("Redo with a move or an attack, or HOLD."); return false; }
            _myOrders.RemoveAll(o => o.unitId == u.UnitId && o.kind == TurnOrderKind.Stance);
            var order = new TurnOrder { orderId = NextOrderId(), playerId = LocalPlayerId, unitId = u.UnitId, kind = TurnOrderKind.Stance, stance = (int)stance };
            return AddOrder(order, $"{u.DisplayName}: {stance.ToString().ToUpperInvariant()}");
        }

        /// <summary>A Builder or Combat Engineer starts a base building/defense on a hex next to it.</summary>
        public bool QueueBuild(TacticalUnitController builder, BaseBuildingType type, Vector2Int site)
        {
            if (!CanOrder(builder, out string why)) { Feedback(why); return false; }
            if (Phase == TurnLoopPhase.RedoPrompt) { Feedback("Redo with a move or an attack, or HOLD."); return false; }
            if (!InfiniteHexWorld.CanPlaceBuildings(builder)) { Feedback($"{builder.DisplayName} isn't a Builder or Combat Engineer."); return false; }
            BaseBuildingSystem bases = _world != null ? _world.Bases : null;
            if (bases == null) return false;

            Vector2Int from = builder.AnchorHex;
            TurnOrder plannedMove = _myOrders.Find(o => o.unitId == builder.UnitId && o.kind == TurnOrderKind.Move && o.path != null && o.path.Count > 0);
            if (plannedMove != null) from = TurnUnitAdapter.ToHex(plannedMove.path[plannedMove.path.Count - 1]);

            if (!bases.CanPlace(builder.TeamId, type, site, from, InfiniteHexWorld.IsCombatEngineer(builder), out string reason))
            { Feedback($"CAN'T BUILD THERE: {reason}"); return false; }
            BaseBuildingSpec spec = BaseBuildingRules.Spec(type);
            _myOrders.RemoveAll(o => o.unitId == builder.UnitId && o.kind == TurnOrderKind.Build);
            var order = new TurnOrder { orderId = NextOrderId(), playerId = LocalPlayerId, unitId = builder.UnitId, kind = TurnOrderKind.Build, buildingType = (int)type, buildSite = TurnUnitAdapter.ToKey(site) };
            return AddOrder(order, $"{builder.DisplayName}: BUILD {spec.label} at ({site.x}, {site.y})  ·  {spec.woodCost}W {spec.stoneCost}S {spec.goldCost}G  ·  {spec.buildTurns} turns");
        }

        public bool QueueLayRoad(TacticalUnitController unit, Vector2Int site)
        {
            if (!CanOrder(unit, out string why)) { Feedback(why); return false; }
            if (Phase == TurnLoopPhase.RedoPrompt) { Feedback("Redo with a move or an attack, or HOLD."); return false; }
            if (!InfiniteHexWorld.CanLayRoads(unit)) { Feedback($"{unit.DisplayName} cannot lay roads."); return false; }
            BaseBuildingSystem bases = _world != null ? _world.Bases : null;
            if (bases == null) return false;

            Vector2Int from = unit.AnchorHex;
            TurnOrder plannedMove = _myOrders.Find(o => o.unitId == unit.UnitId && o.kind == TurnOrderKind.Move && o.path != null && o.path.Count > 0);
            if (plannedMove != null) from = TurnUnitAdapter.ToHex(plannedMove.path[plannedMove.path.Count - 1]);

            bool isRl = InfiniteHexWorld.IsRoadLayer(unit), isB = InfiniteHexWorld.IsBuilder(unit);
            if (!bases.CanLayRoad(unit.TeamId, site, from, isRl, isB, unit.VeterancyRank >= 3, out RoadTier target, out int stoneCost, out int turns, out string reason))
            { Feedback($"CAN'T LAY ROAD: {reason}"); return false; }
            _myOrders.RemoveAll(o => o.unitId == unit.UnitId && o.kind == TurnOrderKind.LayRoad);
            var order = new TurnOrder { orderId = NextOrderId(), playerId = LocalPlayerId, unitId = unit.UnitId, kind = TurnOrderKind.LayRoad, buildingType = (int)target, buildSite = TurnUnitAdapter.ToKey(site) };
            return AddOrder(order, $"{unit.DisplayName}: LAY {target} at ({site.x}, {site.y}) (-{stoneCost} Stone · {turns}T)");
        }

        public bool QueueRaidRoad(TacticalUnitController unit, Vector2Int site)
        {
            if (!CanOrder(unit, out string why)) { Feedback(why); return false; }
            if (Phase == TurnLoopPhase.RedoPrompt) { Feedback("Redo with a move or an attack, or HOLD."); return false; }
            BaseBuildingSystem bases = _world != null ? _world.Bases : null;
            if (bases == null) return false;
            Vector2Int from = unit.AnchorHex;
            TurnOrder plannedMove = _myOrders.Find(o => o.unitId == unit.UnitId && o.kind == TurnOrderKind.Move && o.path != null && o.path.Count > 0);
            if (plannedMove != null) from = TurnUnitAdapter.ToHex(plannedMove.path[plannedMove.path.Count - 1]);
            if (HexMath.HexDistance(from, site) > 1) { Feedback("Unit must stand on or adjacent to the road to raid it."); return false; }
            _myOrders.RemoveAll(o => o.unitId == unit.UnitId && o.kind == TurnOrderKind.RaidRoad);
            var order = new TurnOrder { orderId = NextOrderId(), playerId = LocalPlayerId, unitId = unit.UnitId, kind = TurnOrderKind.RaidRoad, buildSite = TurnUnitAdapter.ToKey(site) };
            return AddOrder(order, $"{unit.DisplayName}: RAID ROAD at ({site.x}, {site.y})");
        }

        /// <summary>Click-to-fire on an enemy: aim assist accounts for drop in still air; the wind still pushes the round.</summary>
        public bool QueueShootAt(TacticalUnitController shooter, TacticalUnitController target)
        {
            if (!CanOrder(shooter, out string why)) { Feedback(why); return false; }
            if (target == null) return false;
            if (!LayerCombatRules.CanAttack(shooter, target, out string reason)) { Feedback($"{shooter.DisplayName} CAN'T HIT {target.DisplayName}: {reason}"); return false; }
            if (!TeamCanSee(shooter.TeamId, target)) { Feedback($"{target.DisplayName} ISN'T SPOTTED: no unit of yours can see it."); return false; }
            WeaponBallistics w = TurnUnitAdapter.PrimaryBallistics(shooter);
            Vector3 muzzle = MuzzleWorld(shooter);
            Vector3 aimAt = TurnUnitAdapter.BodyCentre(target);
            SimVec3 dir = BallisticsSolver.SolveStillAirAim(TurnUnitAdapter.ToSim(muzzle), TurnUnitAdapter.ToSim(aimAt), w, new BattleEnvironment());
            return QueueManualShot(shooter, TurnOrderKind.Shoot, muzzle, TurnUnitAdapter.ToUnity(dir), 0f, target);
        }

        /// <summary>Third-person manual aim: the exact launch point and direction the player lined up.</summary>
        public bool QueueManualShot(TacticalUnitController shooter, TurnOrderKind kind, Vector3 muzzleWorld, Vector3 direction, float launchSpeed, TacticalUnitController aimedEnemy)
        {
            if (!CanOrder(shooter, out string why)) { Feedback(why); return false; }
            if (Phase == TurnLoopPhase.RedoPrompt && LocalConflict != null && LocalConflict.movementRedo)
            { Feedback("This redo needs a new move, or HOLD."); return false; }
            WeaponBallistics w = kind == TurnOrderKind.Grenade ? TurnUnitAdapter.GrenadeBallistics(shooter) : TurnUnitAdapter.PrimaryBallistics(shooter);
            if (w == null) { Feedback($"{shooter.DisplayName} has no grenades."); return false; }
            int budget = TurnUnitAdapter.PrimaryBallistics(shooter).shotsPerTurn;
            if (Phase == TurnLoopPhase.Planning && CountAttacks(shooter.UnitId) >= budget)
            { Feedback($"{shooter.DisplayName} already has {budget} shot(s) planned this turn."); return false; }

            var order = new TurnOrder
            {
                orderId = NextOrderId(),
                playerId = LocalPlayerId,
                unitId = shooter.UnitId,
                kind = kind,
                muzzleOffset = TurnUnitAdapter.ToSim(muzzleWorld - TurnUnitAdapter.BodyCentre(shooter)),
                aimDirection = TurnUnitAdapter.ToSim(direction.normalized),
                launchSpeed = launchSpeed,
                intendedTargetUnitId = aimedEnemy != null ? aimedEnemy.UnitId : -1,
                intendedTargetHex = aimedEnemy != null ? TurnUnitAdapter.ToKey(aimedEnemy.AnchorHex) : default
            };
            string tgt = aimedEnemy != null ? $" at {aimedEnemy.DisplayName}" : " (manual aim)";
            return AddOrder(order, $"{shooter.DisplayName}: {w.label}{tgt}  ·  aim {w.windupSeconds:0.0}s");
        }

        /// <summary>
        /// Extra hexes a jet stream would carry this aircraft after the planned path, judged on the map as it is now
        /// (the host decides for real at resolution, when other units may be in the way).
        /// </summary>
        private List<HexKey> PredictJetStreamCarry(TacticalUnitController u, List<HexKey> path)
        {
            if (_world == null || u == null || u.Profile == null || u.Profile.domainLayer != UnitDomainLayer.Air) return new List<HexKey>();
            BattleEnvironment env = TurnUnitAdapter.CurrentEnvironment();
            var byId = new Dictionary<int, TacticalUnitController> { [u.UnitId] = u };
            var positioner = new WorldHexPositioner(_world.ActiveSeed, _world.ActivePreset, byId);
            SimUnit snap = TurnUnitAdapter.Snapshot(u, LocalPlayerId);
            return JetStreamRules.CarryPath(env.jetStream, snap, snap.hex, path, positioner,
                hx => { TacticalUnitController occ = _world.Occupancy.GetOccupant(hx.q, hx.r, UnitDomainLayer.Air); return occ == null || occ == u; });
        }

        public static Vector3 MuzzleWorld(TacticalUnitController u)
            => u.MuzzlePoint != null ? u.MuzzlePoint.position : u.transform.position + Vector3.up * 0.7f;

        private bool AddOrder(TurnOrder order, string label)
        {
            if (Phase == TurnLoopPhase.RedoPrompt)
            {
                SubmitRedo(order, hold: false);
                return true;
            }
            _myOrders.Add(order);
            Walkthrough.MarkActed(order.unitId);
            RebuildGhosts();
            Feedback($"ORDER QUEUED: {label}  [{_myOrders.Count} order{(_myOrders.Count == 1 ? "" : "s")}]");
            OnStatusChanged?.Invoke();
            return true;
        }

        public bool CancelOrderById(int orderId)
        {
            if (Phase != TurnLoopPhase.Planning) return false;
            int idx = _myOrders.FindIndex(o => o.orderId == orderId);
            if (idx < 0) return false;
            int uid = _myOrders[idx].unitId;
            _myOrders.RemoveAt(idx);
            if (!_myOrders.Exists(o => o.unitId == uid))
                Walkthrough.ClearActed(uid);
            RebuildGhosts();
            Feedback($"Order cancelled. [{_myOrders.Count} remaining]");
            OnStatusChanged?.Invoke();
            return true;
        }

        public void HoldUnitThisTurn(TacticalUnitController u)
        {
            if (u == null || u.TeamId != LocalTeamId || Phase != TurnLoopPhase.Planning) return;
            Walkthrough.MarkHeld(u.UnitId);
            RebuildGhosts();
            Feedback($"{u.DisplayName}: HOLDING POSITION THIS TURN.");
            OnStatusChanged?.Invoke();
        }

        public void UnholdUnitThisTurn(TacticalUnitController u)
        {
            if (u == null || u.TeamId != LocalTeamId || Phase != TurnLoopPhase.Planning) return;
            Walkthrough.UnmarkHeld(u.UnitId);
            RebuildGhosts();
            Feedback($"{u.DisplayName}: RESUMED (needs orders).");
            OnStatusChanged?.Invoke();
        }

        public void SkipUnitThisTurn(TacticalUnitController u)
        {
            if (u == null || u.TeamId != LocalTeamId || Phase != TurnLoopPhase.Planning) return;
            Walkthrough.SkipUnit(u.UnitId);
            Feedback($"{u.DisplayName}: SKIPPED (will revisit this turn).");
            OnStatusChanged?.Invoke();
        }

        public List<int> LocalWalkthroughUnitIds()
        {
            var ids = new List<int>();
            if (_world == null) return ids;
            for (int i = 0; i < _world.Units.Count; i++)
            {
                TacticalUnitController u = _world.Units[i];
                if (u != null && u.TeamId == LocalTeamId && u.CurrentWounds > 0)
                    ids.Add(u.UnitId);
            }
            return ids;
        }

        public TacticalUnitController GetNextWalkthroughUnit(TacticalUnitController current)
        {
            List<int> ids = LocalWalkthroughUnitIds();
            int nextId = Walkthrough.GetNextPendingUnit(ids, current != null ? current.UnitId : -1);
            return nextId >= 0 ? _world?.FindUnitById(nextId) : null;
        }

        /// <summary>Removes every order for one unit (the HUD's CLEAR button on the selected unit).</summary>
        public void ClearOrdersFor(TacticalUnitController u)
        {
            if (u == null || Phase != TurnLoopPhase.Planning) return;
            int removed = _myOrders.RemoveAll(o => o.unitId == u.UnitId);
            Walkthrough.ClearActed(u.UnitId);
            Walkthrough.UnmarkHeld(u.UnitId);
            RebuildGhosts();
            Feedback(removed > 0 ? $"Cleared {removed} order(s) for {u.DisplayName}." : $"{u.DisplayName} has no orders.");
            OnStatusChanged?.Invoke();
        }

        public void UndoLastOrder()
        {
            if (Phase != TurnLoopPhase.Planning || _myOrders.Count == 0) return;
            _myOrders.RemoveAt(_myOrders.Count - 1);
            RebuildGhosts();
            Feedback($"Last order removed. [{_myOrders.Count} left]");
            OnStatusChanged?.Invoke();
        }

        private void ClearOrders()
        {
            _myOrders.Clear();
            RebuildGhosts();
        }

        // ================================================================== READY
        public string ReadyButtonLabel
        {
            get
            {
                switch (Phase)
                {
                    case TurnLoopPhase.Planning: return "READY";
                    case TurnLoopPhase.WaitingForPlayers: return "UN-READY";
                    case TurnLoopPhase.RedoPrompt: return "HOLD";
                    case TurnLoopPhase.PickingStart: return "CLICK MAP";
                    default: return "RESOLVING...";
                }
            }
        }

        /// <summary>The HUD's READY button: ready up, un-ready, or hold during a redo.</summary>
        public void ToggleReady()
        {
            switch (Phase)
            {
                case TurnLoopPhase.Planning:
                {
                    var plan = new PlayerTurnPlan { playerId = LocalPlayerId, teamId = LocalTeamId, turnNumber = TurnNumber, orders = new List<TurnOrder>(_myOrders) };
                    SetPhase(TurnLoopPhase.WaitingForPlayers, "READY: waiting for the other commanders", $"{_myOrders.Count} order(s) locked in. Press UN-READY to change them.");
                    if (IsHost) HostReceivePlan(plan);
                    else _net.SendGameMessageToHost(JsonUtility.ToJson(new TurnPlanMsg { plan = plan }));
                    break;
                }
                case TurnLoopPhase.WaitingForPlayers:
                {
                    if (IsHost) HostReceiveUnready(LocalPlayerId);
                    else _net.SendGameMessageToHost(JsonUtility.ToJson(new UnreadyMsg { playerId = LocalPlayerId, turnNumber = TurnNumber }));
                    SetPhase(TurnLoopPhase.Planning, $"TURN {TurnNumber}: PLAN YOUR ORDERS, THEN PRESS READY", "Un-readied: change your orders and press READY again.");
                    break;
                }
                case TurnLoopPhase.RedoPrompt:
                    SubmitRedo(null, hold: true);
                    break;
            }
        }

        // ================================================================== Host: collect plans and resolve
        private void HostReceivePlan(PlayerTurnPlan plan)
        {
            if (_resolver != null || plan == null || plan.turnNumber != TurnNumber) return;
            _plans[plan.playerId] = plan;
            _readyPlayers.Add(plan.playerId);
            BroadcastReadyState();

            foreach (TurnPlayer p in _players)
                if (!p.isAI && !_plans.ContainsKey(p.playerId)) return;

            foreach (TurnPlayer p in _players)
                if (p.isAI) _plans[p.playerId] = BuildAiPlan(p);

            HostResolve();
        }

        private void HostReceiveUnready(int playerId)
        {
            if (_resolver != null) return; // too late: resolution has started
            _plans.Remove(playerId);
            _readyPlayers.Remove(playerId);
            BroadcastReadyState();
        }

        private void BroadcastReadyState()
        {
            var msg = new ReadyStateMsg { turnNumber = TurnNumber, readyPlayerIds = new List<int>(_readyPlayers) };
            if (IsNetworked) _net.BroadcastGameMessage(JsonUtility.ToJson(msg));
            ApplyReadyState(msg);
        }

        private void ApplyReadyState(ReadyStateMsg msg)
        {
            _readyPlayers.Clear();
            foreach (int id in msg.readyPlayerIds) _readyPlayers.Add(id);
            if (Phase == TurnLoopPhase.WaitingForPlayers)
            {
                var waiting = new List<string>();
                foreach (TurnPlayer p in _players)
                    if (!p.isAI && !_readyPlayers.Contains(p.playerId)) waiting.Add(p.name);
                DetailLine = waiting.Count > 0 ? "Waiting for: " + string.Join(", ", waiting) : "Everyone is ready.";
                OnStatusChanged?.Invoke();
            }
        }

        private void HostResolve()
        {
            var units = new List<SimUnit>();
            var byId = new Dictionary<int, TacticalUnitController>();
            foreach (TacticalUnitController u in _world.Units)
            {
                if (u == null) continue;
                byId[u.UnitId] = u;
                units.Add(TurnUnitAdapter.Snapshot(u, OwnerOf(u)));
            }
            BattleEnvironment env = TurnUnitAdapter.CurrentEnvironment();
            var terrain = new HexTerrainQuery(_world.ActiveSeed, _world.ActivePreset);
            var positioner = new WorldHexPositioner(_world.ActiveSeed, _world.ActivePreset, byId);
            int seed = unchecked((int)(_world.ActiveSeed ^ (_world.ActiveSeed >> 32)) * 31 + TurnNumber);
            _resolver = new SimultaneousTurnResolver(units, _plans.Values, env, terrain, positioner, seed);
            _resolver.UseDiceRolls = (GameSettings.CombatRulesMode == 1);
            _resolver.Tuning = FactionCommandBalanceConfig.Active;
            _resolver.FriendlyFireOnAllWeapons = true;
            // Fog of war feeds the resolver: a shot whose target nobody on the shooter's team can see becomes a conflict.
            // The host's map and weather decide (host-authoritative), so every PC gets the same result.
            _resolver.Vision = new HexVisionMap(_world.ActiveSeed, _world.ActivePreset);
            _sentEventCount = 0;
            _resolvingTurn = TurnNumber;
            HostRunAndBroadcast();
        }

        private void HostRunAndBroadcast()
        {
            if (_resolver == null) return;
            ResolveStatus status = _resolver.Run();

            // AI players never stall the table: they hold on a conflict.
            int guard = 0;
            while (status == ResolveStatus.AwaitingRedo && guard++ < 64)
            {
                ConflictInfo c = _resolver.PendingConflict;
                TurnPlayer owner = _players.Find(p => p.playerId == c.playerId);
                if (owner == null || !owner.isAI) break;
                _resolver.SubmitRedo(c.conflictId, null, out _);
                status = _resolver.Run();
            }

            var msg = new TurnEventsMsg { turnNumber = _resolvingTurn, environment = _resolver.Environment };
            for (int i = _sentEventCount; i < _resolver.Events.Count; i++) msg.events.Add(_resolver.Events[i]);
            _sentEventCount = _resolver.Events.Count;
            if (status == ResolveStatus.AwaitingRedo)
            {
                msg.hasConflict = true;
                msg.conflict = _resolver.PendingConflict;
            }
            else
            {
                msg.complete = true;
                msg.finals = _resolver.FinalStates();
                _resolver = null;
            }
            if (IsNetworked) _net.BroadcastGameMessage(JsonUtility.ToJson(msg));
            ApplyTurnEvents(msg);
        }

        private void HostReceiveRedo(RedoMsg msg)
        {
            if (_resolver == null || _resolver.PendingConflict == null) return;
            if (_resolver.PendingConflict.playerId != msg.playerId) return;
            TurnOrder order = msg.hold ? null : msg.order;
            if (!_resolver.SubmitRedo(msg.conflictId, order, out string error))
            {
                var rej = new RedoRejectedMsg { playerId = msg.playerId, conflictId = msg.conflictId, error = error };
                if (msg.playerId == LocalPlayerId) ApplyRedoRejected(rej);
                else _net.SendGameMessageToPlayer(msg.playerId, JsonUtility.ToJson(rej));
                return;
            }
            HostRunAndBroadcast();
        }

        // ================================================================== Simple AI (offline opponent)
        /// <summary>GUESS v1 AI: every unit with a target in reach takes one aim-assisted shot at the nearest enemy it can hit.</summary>
        /// <summary>Commander-view spotting with the same rules the resolver uses (VisionRules).</summary>
        private bool TeamCanSee(int teamId, TacticalUnitController target, HexVisionMap map = null)
        {
            if (target == null) return false;
            map = map ?? new HexVisionMap(_world.ActiveSeed, _world.ActivePreset);
            var viewers = new List<VisionUnit>();
            foreach (TacticalUnitController v in _world.Units)
                if (v != null && v.TeamId == teamId) viewers.Add(HexVisionMap.From(v));
            return VisionRules.TeamDetects(viewers, teamId, HexVisionMap.From(target), map);
        }

        private PlayerTurnPlan BuildAiPlan(TurnPlayer ai)
        {
            var plan = new PlayerTurnPlan { playerId = ai.playerId, teamId = ai.teamId, turnNumber = TurnNumber };
            var aiMap = new HexVisionMap(_world.ActiveSeed, _world.ActivePreset);
            int counter = 0;
            foreach (TacticalUnitController u in _world.Units)
            {
                if (u == null || u.TeamId != ai.teamId) continue;
                if (InfiniteHexWorld.IsBuilder(u))
                {
                    TurnOrder build = PlanAiBuild(ai, u, ref counter);
                    if (build != null) plan.orders.Add(build);
                    continue;
                }
                WeaponBallistics w = TurnUnitAdapter.PrimaryBallistics(u);
                TacticalUnitController best = null;
                float bestD = float.MaxValue;
                foreach (TacticalUnitController e in _world.Units)
                {
                    if (e == null || e.TeamId == ai.teamId || !LayerCombatRules.CanAttack(u, e)) continue;
                    if (!TeamCanSee(ai.teamId, e, aiMap)) continue; // the AI plays by the fog of war too
                    float d = Vector3.Distance(u.transform.position, e.transform.position);
                    if (d < bestD && d <= w.maxRange * 0.85f) { bestD = d; best = e; }
                }
                if (best == null) continue;
                Vector3 muzzle = MuzzleWorld(u);
                SimVec3 dir = BallisticsSolver.SolveStillAirAim(TurnUnitAdapter.ToSim(muzzle), TurnUnitAdapter.ToSim(TurnUnitAdapter.BodyCentre(best)), w, new BattleEnvironment());
                plan.orders.Add(new TurnOrder
                {
                    orderId = ai.playerId * 100000 + TurnNumber * 100 + (++counter),
                    playerId = ai.playerId,
                    unitId = u.UnitId,
                    kind = TurnOrderKind.Shoot,
                    muzzleOffset = TurnUnitAdapter.ToSim(muzzle - TurnUnitAdapter.BodyCentre(u)),
                    aimDirection = dir,
                    intendedTargetUnitId = best.UnitId,
                    intendedTargetHex = TurnUnitAdapter.ToKey(best.AnchorHex)
                });
            }
            return plan;
        }

        /// <summary>Simple AI economy: its Builder puts down the first affordable resource building that fits a tile in reach.</summary>
        private TurnOrder PlanAiBuild(TurnPlayer ai, TacticalUnitController builder, ref int counter)
        {
            BaseBuildingSystem bases = _world.Bases;
            if (bases == null) return null;
            BaseBuildingType[] wishList = { BaseBuildingType.LumberCamp, BaseBuildingType.Quarry, BaseBuildingType.Workshop, BaseBuildingType.GoldMine, BaseBuildingType.Barracks, BaseBuildingType.Outpost };
            var sites = new List<Vector2Int> { builder.AnchorHex };
            for (int d = 0; d < 6; d++) sites.Add(builder.AnchorHex + HexMath.AxialDirections[d]);
            foreach (BaseBuildingType type in wishList)
            {
                BaseBuildingSpec spec = BaseBuildingRules.Spec(type);
                foreach (Vector2Int site in sites)
                {
                    if (spec.works != ResourceKind.None && bases.ResourceAt(site) != spec.works) continue;
                    if (!bases.CanPlace(ai.teamId, type, site, builder.AnchorHex, out _)) continue;
                    return new TurnOrder
                    {
                        orderId = ai.playerId * 100000 + TurnNumber * 100 + (++counter),
                        playerId = ai.playerId,
                        unitId = builder.UnitId,
                        kind = TurnOrderKind.Build,
                        buildingType = (int)type,
                        buildSite = TurnUnitAdapter.ToKey(site)
                    };
                }
            }
            return null;
        }

        // ================================================================== Redo
        private void SubmitRedo(TurnOrder order, bool hold)
        {
            if (LocalConflict == null) return;
            var msg = new RedoMsg { playerId = LocalPlayerId, conflictId = LocalConflict.conflictId, hold = hold || order == null, order = order ?? new TurnOrder() };
            SetPhase(TurnLoopPhase.Resolving, "REDO SENT: resolving", hold ? "You held." : "Replacement order sent.");
            LocalConflict = null;
            ClearOrders();
            if (IsHost) HostReceiveRedo(msg);
            else _net.SendGameMessageToHost(JsonUtility.ToJson(msg));
        }

        private void ApplyRedoRejected(RedoRejectedMsg msg)
        {
            if (msg.playerId != LocalPlayerId || _pendingLocalConflictCopy == null) return;
            LocalConflict = _pendingLocalConflictCopy;
            SetPhase(TurnLoopPhase.RedoPrompt, "REDO REJECTED: " + msg.error, LocalConflict.text);
        }

        private ConflictInfo _pendingLocalConflictCopy;

        // ================================================================== Network
        private void HandleNetMessage(int fromPlayerId, string type, string json)
        {
            try
            {
                switch (type)
                {
                    case "startPick":
                        if (IsHost) { var m = JsonUtility.FromJson<StartPickMsg>(json); m.playerId = fromPlayerId; HostReceiveStartPick(m); }
                        break;
                    case "startReveal":
                        if (!IsHost) ApplyStartReveal(JsonUtility.FromJson<StartRevealMsg>(json));
                        break;
                    case "turnPlan":
                        if (IsHost) { var m = JsonUtility.FromJson<TurnPlanMsg>(json); m.plan.playerId = fromPlayerId; HostReceivePlan(m.plan); }
                        break;
                    case "unready":
                        if (IsHost) HostReceiveUnready(fromPlayerId);
                        break;
                    case "readyState":
                        if (!IsHost) ApplyReadyState(JsonUtility.FromJson<ReadyStateMsg>(json));
                        break;
                    case "turnEvents":
                        if (!IsHost) ApplyTurnEvents(JsonUtility.FromJson<TurnEventsMsg>(json));
                        break;
                    case "redo":
                        if (IsHost) { var m = JsonUtility.FromJson<RedoMsg>(json); m.playerId = fromPlayerId; HostReceiveRedo(m); }
                        break;
                    case "redoRejected":
                        if (!IsHost) ApplyRedoRejected(JsonUtility.FromJson<RedoRejectedMsg>(json));
                        break;
                }
            }
            catch (Exception ex)
            {
                Debug.LogError($"[SimultaneousTurnManager] Bad '{type}' message from player {fromPlayerId}: {ex}");
            }
        }

        // ================================================================== Playback (every machine)
        private void ApplyTurnEvents(TurnEventsMsg msg)
        {
            if (msg.turnNumber != TurnNumber) return;
            if (Phase == TurnLoopPhase.Planning || Phase == TurnLoopPhase.WaitingForPlayers)
            {
                ClearOrders();
                _lastPlaybackTime = 0f;
                SetPhase(TurnLoopPhase.Resolving, $"TURN {TurnNumber}: RESOLVING ALL ORDERS", "Moves first, then every shot in the order it lands.");
            }
            else if (Phase == TurnLoopPhase.WaitingForRedo)
            {
                SetPhase(TurnLoopPhase.Resolving, $"TURN {TurnNumber}: RESOLVING ALL ORDERS", "Redo received: resolution carries on.");
            }
            foreach (ResolutionEvent ev in msg.events)
            {
                _playback.Enqueue(ev);
                _turnEventsHistory.Add(ev);
            }
            if (msg.hasConflict) _incomingConflict = msg.conflict;
            if (msg.complete) { _turnCompleteReceived = true; _incomingFinals = msg.finals; }
            if (_playbackRoutine == null) _playbackRoutine = StartCoroutine(PlaybackRoutine());
        }

        private bool IsEventVisibleToLocalPlayer(ResolutionEvent ev)
        {
            if (ev == null) return false;
            return ReplayFilterRules.IsEventVisibleToTeam(
                ev,
                LocalTeamId,
                id =>
                {
                    TacticalUnitController unit = _world != null ? _world.FindUnitById(id) : null;
                    return unit != null ? unit.TeamId : -1;
                },
                hk =>
                {
                    HexFogOfWarSystem fog = HexFogOfWarSystem.Instance;
                    if (fog == null || !fog.FogEnabled) return true;
                    return fog.GetVisibility(hk.q, hk.r) == HexVisibilityState.Visible;
                });
        }

        private IEnumerator PlaybackRoutine()
        {
            while (true)
            {
                while (_playback.Count > 0)
                {
                    ResolutionEvent ev = _playback.Dequeue();
                    if (_skipReplayRequested)
                    {
                        ApplyEventImmediate(ev);
                        continue;
                    }
                    bool visible = IsEventVisibleToLocalPlayer(ev);
                    if (!visible)
                    {
                        ApplyEventImmediate(ev);
                        continue;
                    }
                    EventPriority prio = ReplayFilterRules.ClassifyPriority(ev);
                    float maxGap = prio == EventPriority.High ? 0.55f : (prio == EventPriority.Medium ? 0.35f : 0.10f);
                    float gap = Mathf.Clamp(ev.time - _lastPlaybackTime, 0f, maxGap);
                    if (gap > 0.01f) yield return new WaitForSeconds(gap);
                    _lastPlaybackTime = Mathf.Max(_lastPlaybackTime, ev.time);
                    if (prio == EventPriority.High && _world != null)
                    {
                        TacticalUnitController focusU = _world.FindUnitById(ev.unitId);
                        Vector3 camTarget = focusU != null ? focusU.transform.position : TurnUnitAdapter.ToUnity(ev.point);
                        if (camTarget.sqrMagnitude > 0.01f) _world.FocusCameraOn(camTarget);
                    }
                    yield return PlayEvent(ev);
                }

                if (_incomingConflict != null)
                {
                    _skipReplayRequested = false;
                    ConflictInfo c = _incomingConflict;
                    _incomingConflict = null;
                    if (c.playerId == LocalPlayerId)
                    {
                        LocalConflict = c;
                        _pendingLocalConflictCopy = c;
                        ClearOrders();
                        SetPhase(TurnLoopPhase.RedoPrompt, $"CONFLICT: REDO ONE ORDER ({c.redosLeftAfterThis} more redo{(c.redosLeftAfterThis == 1 ? "" : "s")} left after this)",
                                 c.text + (c.movementRedo ? "  Click a new hex for this unit, or HOLD." : "  Give an attack order to a highlighted unit, or HOLD."));
                        HighlightEligible(c);
                    }
                    else
                    {
                        SetPhase(TurnLoopPhase.WaitingForRedo, $"{PlayerName(c.playerId).ToUpperInvariant()} IS REDOING AN ORDER", c.text);
                    }
                    _playbackRoutine = null;
                    yield break; // resumes when the next batch of events arrives
                }

                if (_turnCompleteReceived)
                {
                    _skipReplayRequested = false;
                    FinishTurn();
                    _playbackRoutine = null;
                    yield break;
                }

                _playbackRoutine = null;
                yield break;
            }
        }

        private void ApplyEventImmediate(ResolutionEvent ev)
        {
            TacticalUnitController u = _world != null ? _world.FindUnitById(ev.unitId) : null;
            if (ev.kind == ResolutionEventKind.Impact)
            {
                Vector3 p = TurnUnitAdapter.ToUnity(ev.point);
                bool grenade = (TurnOrderKind)ev.intValue == TurnOrderKind.Grenade;
                if (grenade || ev.splashRadius > 0f)
                {
                    BlastTier tier = grenade ? BlastTier.Grenade : ExplosionTerraform.TierForSplash(ev.splashRadius);
                    ExplosionTerraform.ApplyImpact(p, tier, TurnNumber * 1000 + ev.seq, _world.ActiveSeed, _world.ActivePreset, _world);
                }
            }
            else if (ev.kind == ResolutionEventKind.BuildStarted && u != null && _world.Bases != null)
            {
                _world.Bases.StartConstruction(u.TeamId, (BaseBuildingType)ev.intValue, TurnUnitAdapter.ToHex(ev.hex),
                    InfiniteHexWorld.IsCombatEngineer(u), u.VeterancyRank >= 3, out _);
            }
            else if (ev.kind == ResolutionEventKind.RoadStarted && u != null && _world.Bases != null)
            {
                _world.Bases.StartLayRoad(u.TeamId, TurnUnitAdapter.ToHex(ev.hex), InfiniteHexWorld.IsRoadLayer(u), InfiniteHexWorld.IsBuilder(u), u.VeterancyRank >= 3, out _);
            }
            else if (ev.kind == ResolutionEventKind.RoadDamaged && _world.Bases != null)
            {
                _world.Bases.DamageRoadAt(TurnUnitAdapter.ToHex(ev.hex), Mathf.Max(1, ev.amount), out _);
            }
        }

        private IEnumerator PlayEvent(ResolutionEvent ev)
        {
            TacticalUnitController u = _world.FindUnitById(ev.unitId);
            switch (ev.kind)
            {
                case ResolutionEventKind.Moved:
                {
                    if (u == null) break;
                    var path = new List<Vector2Int>();
                    foreach (HexKey h in ev.path) path.Add(TurnUnitAdapter.ToHex(h));
                    Vector2Int dest = path[path.Count - 1];
                    _world.Occupancy.RegisterUnit(u, dest, u.Facing);
                    if (!string.IsNullOrEmpty(ev.text)) Feedback(ev.text); // e.g. riding a jet stream
                    if (u.Profile.domainLayer == UnitDomainLayer.Subterranean
                        && _world.Occupancy.FindMole3DPath(u, dest, _world.ActiveSeed, _world.ActivePreset, out List<(Vector2Int hex, int layer)> molePath, out _))
                        u.MoveAlongMole3DPath(molePath, _world.ActiveSeed, _world.ActivePreset);
                    else
                        u.MoveAlongPath(path, _world.ActiveSeed, _world.ActivePreset);
                    u.MarkMovedThisRound();
                    float timeout = 6f;
                    while (u != null && u.IsMoving && timeout > 0f) { timeout -= Time.deltaTime; yield return null; }
                    _world.RefreshFogOfWar();
                    break;
                }
                case ResolutionEventKind.LayerShifted:
                {
                    if (u == null) break;
                    u.TryShiftLayer(ev.intValue, _world.Occupancy, out string msg);
                    Feedback(msg);
                    float timeout = 5f;
                    while (u != null && u.IsTransiting && timeout > 0f) { timeout -= Time.deltaTime; yield return null; }
                    _world.RefreshFogOfWar();
                    break;
                }
                case ResolutionEventKind.StanceChanged:
                    if (u != null)
                    {
                        UnitStance st = (UnitStance)ev.intValue;
                        if (st == UnitStance.InCover) _world.DeployBiomeCoverAtHex(u.AnchorHex, out _);
                        Feedback(u.SetStanceAction(st, _world.ActiveSeed, _world.ActivePreset));
                    }
                    break;
                case ResolutionEventKind.Fired:
                {
                    if (u != null)
                    {
                        if ((TurnOrderKind)ev.intValue == TurnOrderKind.Shoot) u.FireWeaponAt(TurnUnitAdapter.ToUnity(ev.point));
                        else u.SetManualAim(Quaternion.LookRotation(Flat(TurnUnitAdapter.ToUnity(ev.point) - u.transform.position)).eulerAngles.y, 0f);
                    }
                    StartCoroutine(FlyProjectile(ev));
                    Feedback(ev.text);
                    break;
                }
                case ResolutionEventKind.Impact:
                {
                    Vector3 p = TurnUnitAdapter.ToUnity(ev.point);
                    bool grenade = (TurnOrderKind)ev.intValue == TurnOrderKind.Grenade;
                    SpawnBlast(p, grenade || ev.splashRadius > 0f ? Mathf.Max(0.6f, ev.splashRadius * 0.7f) : 0.22f);
                    if (grenade || ev.splashRadius > 0f)
                    {
                        // Craters and wrecked cover, same order and salt on every machine.
                        BlastTier tier = grenade ? BlastTier.Grenade : ExplosionTerraform.TierForSplash(ev.splashRadius);
                        ExplosionTerraform.ApplyImpact(p, tier, TurnNumber * 1000 + ev.seq, _world.ActiveSeed, _world.ActivePreset, _world);
                    }
                    break;
                }
                case ResolutionEventKind.Damaged:
                    if (u != null) { u.SetWoundsFromTurn(ev.hpAfter); Feedback(ev.text); }
                    break;
                case ResolutionEventKind.Killed:
                    if (u != null) { Feedback(ev.text.ToUpperInvariant()); _world.DestroyUnit(u); }
                    yield return new WaitForSeconds(0.35f);
                    break;
                case ResolutionEventKind.Conflict:
                    Feedback("CONFLICT: " + ev.text);
                    break;
                case ResolutionEventKind.OrderCancelled:
                case ResolutionEventKind.RedoApplied:
                case ResolutionEventKind.VeterancyUp:
                case ResolutionEventKind.Captured:
                case ResolutionEventKind.OrbitalCrash:
                case ResolutionEventKind.BurnDamage:
                    if (!string.IsNullOrEmpty(ev.text)) Feedback(ev.text);
                    break;
                case ResolutionEventKind.BuildStarted:
                {
                    if (u == null || _world.Bases == null) break;
                    _world.Bases.StartConstruction(u.TeamId, (BaseBuildingType)ev.intValue, TurnUnitAdapter.ToHex(ev.hex),
                        InfiniteHexWorld.IsCombatEngineer(u), u.VeterancyRank >= 3, out string msg);
                    if (u.TeamId == LocalTeamId) Feedback(msg);
                    break;
                }
                case ResolutionEventKind.RoadStarted:
                {
                    if (u == null || _world.Bases == null) break;
                    _world.Bases.StartLayRoad(u.TeamId, TurnUnitAdapter.ToHex(ev.hex), InfiniteHexWorld.IsRoadLayer(u), InfiniteHexWorld.IsBuilder(u), u.VeterancyRank >= 3, out string rMsg);
                    if (u.TeamId == LocalTeamId) Feedback(rMsg);
                    break;
                }
                case ResolutionEventKind.RoadDamaged:
                {
                    if (_world.Bases == null) break;
                    if (_world.Bases.DamageRoadAt(TurnUnitAdapter.ToHex(ev.hex), Mathf.Max(1, ev.amount), out string dmgMsg))
                        Feedback(dmgMsg);
                    break;
                }
            }
        }

        private static Vector3 Flat(Vector3 v) { v.y = 0f; return v.sqrMagnitude < 1e-4f ? Vector3.forward : v; }

        private void FinishTurn()
        {
            // Snap any drift between the playback and the host's final state (hp, hex, deaths, veterancy, burn).
            if (_incomingFinals != null)
            {
                foreach (UnitFinalState f in _incomingFinals)
                {
                    TacticalUnitController u = _world.FindUnitById(f.unitId);
                    if (u == null) continue;
                    if (!f.alive) { _world.DestroyUnit(u); continue; }
                    u.SyncFromFinalState(f);
                    Vector2Int hex = TurnUnitAdapter.ToHex(f.hex);
                    if (u.AnchorHex != hex && !u.IsMoving)
                    {
                        _world.Occupancy.RegisterUnit(u, hex, u.Facing);
                        u.SnapToHex(hex, _world.ActiveSeed, _world.ActivePreset);
                    }
                }
            }
            _world.RefreshFogOfWar();

            // End-of-turn Flamethrower burn ticks + Orbital Fuel / Refuel / Space Station Crash loop!
            ProcessEndOfTurnStatusAndOrbital();

            // Base buildings: finish construction, recompute territory, pay wood/stone/gold (+ production RP).
            if (_world.Bases != null)
            {
                string baseReport = _world.Bases.EndOfTurn(_world.Economy, LocalTeamId);
                if (!string.IsNullOrEmpty(baseReport)) Feedback(baseReport);
            }

            // Build strictly fog-limited end-of-turn combat log (shown whether replay was watched or skipped).
            LastTurnCombatLog.Clear();
            LastTurnCombatLog.AddRange(ReplayFilterRules.BuildEndOfTurnLog(
                _turnEventsHistory,
                LocalTeamId,
                id =>
                {
                    TacticalUnitController unit = _world != null ? _world.FindUnitById(id) : null;
                    return unit != null ? unit.TeamId : -1;
                },
                hk =>
                {
                    HexFogOfWarSystem fog = HexFogOfWarSystem.Instance;
                    if (fog == null || !fog.FogEnabled) return true;
                    return fog.GetVisibility(hk.q, hk.r) == HexVisibilityState.Visible;
                }));
            OnCombatLogUpdated?.Invoke(LastTurnCombatLog);

            // Score captured Buildings (RP income), Objective Beacons (+3 VP), Command HQ Regicide & Total Annihilation!
            if (_world.Economy != null)
            {
                bool ended = _world.Economy.EvaluateEndOfTurn(_world, TurnNumber, out string ecoReport);
                if (!string.IsNullOrEmpty(ecoReport)) Feedback(ecoReport);
                if (ended)
                {
                    SetPhase(TurnLoopPhase.Resolving, _world.Economy.VictorySummary, "Use the Victory menu to play a Rematch or return to Main Menu.");
                    return;
                }
            }

            if (CheckForWinner()) return;

            TurnNumber++;
            _world.AdvanceBattleTurn(TurnNumber);
            BeginPlanning();
        }

        private void ProcessEndOfTurnStatusAndOrbital()
        {
            if (_world == null) return;
            BalanceTuning tuning = FactionCommandBalanceConfig.Active;
            var snapshot = new List<TacticalUnitController>(_world.Units);
            foreach (TacticalUnitController u in snapshot)
            {
                if (u == null) continue;
                // 1. Flamethrower burn-over-time tick
                if (u.BurnTurnsRemaining > 0)
                {
                    u.BurnTurnsRemaining--;
                    int burnDmg = 2;
                    int nextHp = Mathf.Max(0, u.CurrentWounds - burnDmg);
                    u.SetWoundsFromTurn(nextHp);
                    string bMsg = $"{u.DisplayName} takes {burnDmg} BURN damage ({nextHp}/{u.MaxWounds})";
                    _turnEventsHistory.Add(new ResolutionEvent
                    {
                        kind = ResolutionEventKind.BurnDamage,
                        unitId = u.UnitId,
                        hex = TurnUnitAdapter.ToKey(u.AnchorHex),
                        amount = burnDmg,
                        hpAfter = nextHp,
                        text = bMsg
                    });
                    if (nextHp <= 0)
                    {
                        _turnEventsHistory.Add(new ResolutionEvent
                        {
                            kind = ResolutionEventKind.Killed,
                            unitId = u.UnitId,
                            hex = TurnUnitAdapter.ToKey(u.AnchorHex),
                            text = $"{u.DisplayName} succumbed to burn injuries!"
                        });
                        _world.DestroyUnit(u);
                        continue;
                    }
                }

                // 2. Orbital fuel / Airfield-Bay refuel / Space Station Shuttle resupply & deorbit crash loop
                if (!u.OrbitalState.requiresFuel && !u.OrbitalState.isSpaceStation && !u.OrbitalState.isPermanentSatellite) continue;

                bool atRefuel = _world.Bases != null && _world.Bases.HasRefuelFacilityNear(u.TeamId, u.AnchorHex, 2);
                bool shuttleNearby = false;
                if (u.OrbitalState.isSpaceStation)
                {
                    foreach (TacticalUnitController other in snapshot)
                    {
                        if (other == null || other.TeamId != u.TeamId || other.Profile == null) continue;
                        if (other.Profile.domainLayer != UnitDomainLayer.Space) continue;
                        if (string.Equals(other.Profile.rosterId, "log_orbital_cargo_shuttle", StringComparison.OrdinalIgnoreCase)
                            && HexMath.HexDistance(u.AnchorHex, other.AnchorHex) <= 1)
                        { shuttleNearby = true; break; }
                    }
                }

                bool fasterRefuel = u.VeterancyRank >= 3 && u.Profile.rank3Perk == (int)Rank3Perk.FasterRefuelTurnaround;
                OrbitalLogisticsRules.StepEndOfTurn(
                    ref u.OrbitalState,
                    (int)u.Profile.domainLayer,
                    atRefuel,
                    shuttleNearby,
                    fasterRefuel,
                    tuning,
                    out string orbMsg,
                    out bool mustReturnToAir,
                    out bool crashedThisTurn);

                if (mustReturnToAir && u.Profile.domainLayer == UnitDomainLayer.Space)
                    u.TryShiftLayer(-1, _world.Occupancy, out _);

                if (!string.IsNullOrEmpty(orbMsg))
                {
                    string prefixed = $"{u.DisplayName}: {orbMsg}";
                    if (u.TeamId == LocalTeamId || crashedThisTurn) Feedback(prefixed);
                    if (crashedThisTurn)
                    {
                        HexTileData groundTile = HexMath.SampleTile(_world.ActiveSeed, _world.ActivePreset, u.AnchorHex.x, u.AnchorHex.y);
                        Vector3 crashWorld = HexMath.HexToWorld(u.AnchorHex.x, u.AnchorHex.y, groundTile.TopY);
                        ExplosionTerraform.ApplyImpact(crashWorld, BlastTier.Orbital, TurnNumber * 777 + u.UnitId, _world.ActiveSeed, _world.ActivePreset, _world);
                        SpawnBlast(crashWorld, 3.2f);
                        foreach (TacticalUnitController victim in new List<TacticalUnitController>(_world.Units))
                        {
                            if (victim == null || victim == u) continue;
                            if (victim.Profile.domainLayer == UnitDomainLayer.Space || victim.Profile.domainLayer == UnitDomainLayer.Subterranean) continue;
                            int dist = HexMath.HexDistance(victim.AnchorHex, u.AnchorHex);
                            if (dist > 1) continue;
                            int dmg = Mathf.Max(1, Mathf.RoundToInt(tuning.SpaceStationCrashDamage * (dist == 0 ? 1f : tuning.BlastNeighborHexMult)));
                            int rem = Mathf.Max(0, victim.CurrentWounds - dmg);
                            victim.SetWoundsFromTurn(rem);
                            if (rem <= 0) _world.DestroyUnit(victim);
                        }
                        _turnEventsHistory.Add(new ResolutionEvent
                        {
                            kind = ResolutionEventKind.OrbitalCrash,
                            unitId = u.UnitId,
                            hex = TurnUnitAdapter.ToKey(u.AnchorHex),
                            point = TurnUnitAdapter.ToSim(crashWorld),
                            splashRadius = 3.2f,
                            text = prefixed
                        });
                        _world.DestroyUnit(u);
                    }
                    else if (u.TeamId == LocalTeamId && orbMsg.Contains("WARNING"))
                    {
                        _turnEventsHistory.Add(new ResolutionEvent
                        {
                            kind = ResolutionEventKind.OrbitalCrash,
                            unitId = u.UnitId,
                            hex = TurnUnitAdapter.ToKey(u.AnchorHex),
                            text = prefixed
                        });
                    }
                }
            }
        }

        private bool CheckForWinner()
        {
            var teamsAlive = new HashSet<int>();
            foreach (TacticalUnitController u in _world.Units) if (u != null) teamsAlive.Add(u.TeamId);
            if (teamsAlive.Count > 1) return false;
            bool iWon = teamsAlive.Contains(LocalTeamId);
            TurnPlayer winner = teamsAlive.Count == 1 ? PlayerForTeam(new List<int>(teamsAlive)[0]) : null;
            SetPhase(TurnLoopPhase.Resolving, iWon ? "VICTORY: the enemy is destroyed" : (winner != null ? $"DEFEAT: {winner.name} holds the field" : "MUTUAL DESTRUCTION"),
                     "Return to the menu to start a new match.");
            return true;
        }

        // ================================================================== Visuals
        private void Update()
        {
            UpdateAimPreview();
            if (HasActivePlanningTimer && Time.timeScale > 0f)
            {
                PlanningSecondsRemaining = Mathf.Max(0f, PlanningSecondsRemaining - Time.unscaledDeltaTime);
                if (PlanningSecondsRemaining <= 0f)
                    ToggleReady();
            }
        }

        /// <summary>
        /// While planning in 3rd person, draws where the round will really go with the current wind and weather
        /// (bullet drop, travel and drift), so the player can hold over and lead into the wind.
        /// </summary>
        private void UpdateAimPreview()
        {
            if (_aimPreview == null) return;
            InfantryThirdPersonAimSystem ots = _world != null ? _world.OtsAim : null;
            bool show = CapturesOrders && ots != null && ots.IsActive && ots.ActiveTrooper != null;
            if (!show || !ots.TryGetPlannedLaunch(out Vector3 origin, out Vector3 dir, out float speed, out TurnOrderKind kind))
            {
                if (_aimPreview.gameObject.activeSelf) _aimPreview.gameObject.SetActive(false);
                return;
            }
            WeaponBallistics w = kind == TurnOrderKind.Grenade ? TurnUnitAdapter.GrenadeBallistics(ots.ActiveTrooper) : TurnUnitAdapter.PrimaryBallistics(ots.ActiveTrooper);
            if (w == null) return;
            BallisticResult r = BallisticsSolver.Fly(TurnUnitAdapter.ToSim(origin), TurnUnitAdapter.ToSim(dir.normalized * (speed > 0f ? speed : w.muzzleSpeed)), w,
                                                     TurnUnitAdapter.CurrentEnvironment(), null, -1, null,
                                                     new HexTerrainQuery(_world.ActiveSeed, _world.ActivePreset), 32);
            _aimPreview.gameObject.SetActive(true);
            _aimPreview.positionCount = r.trajectory.Count;
            for (int i = 0; i < r.trajectory.Count; i++) _aimPreview.SetPosition(i, TurnUnitAdapter.ToUnity(r.trajectory[i]));
            string jet = r.launchMultiplier > 1.001f ? $" · JET STREAM +{(r.launchMultiplier - 1f) * 100f:0}% SPEED" : "";
            AimPreviewText = $"{w.label}: {r.distanceTravelled:0}m · DROP {r.dropMetres:0.0}m · DRIFT {(r.driftMetres >= 0 ? "R" : "L")} {Mathf.Abs(r.driftMetres):0.0}m · {r.flightSeconds:0.00}s FLIGHT{jet}";
        }

        /// <summary>Drop / drift readout for the 3rd-person reticle while planning.</summary>
        public string AimPreviewText { get; private set; } = "";

        private void RebuildGhosts()
        {
            foreach (var kv in _orderGhosts) if (kv.Value != null) Destroy(kv.Value.gameObject);
            _orderGhosts.Clear();
            if (_world == null || _visualRoot == null) return;

            TurnOrderMarkerSystem ms = TurnOrderMarkerSystem.Instance ?? gameObject.GetComponent<TurnOrderMarkerSystem>() ?? gameObject.AddComponent<TurnOrderMarkerSystem>();
            ms.Rebuild(_world, _myOrders, Walkthrough);

            BattleEnvironment env = TurnUnitAdapter.CurrentEnvironment();
            var terrain = new HexTerrainQuery(_world.ActiveSeed, _world.ActivePreset);
            foreach (TurnOrder o in _myOrders)
            {
                TacticalUnitController u = _world.FindUnitById(o.unitId);
                if (u == null) continue;
                if (o.kind == TurnOrderKind.Move)
                {
                    LineRenderer lr = CreateLine($"MoveGhost_{o.orderId}", _matMoveGhost, 0.07f);
                    lr.positionCount = o.path.Count + 1;
                    lr.SetPosition(0, u.transform.position + Vector3.up * 0.25f);
                    for (int i = 0; i < o.path.Count; i++)
                    {
                        HexTileData tile = HexMath.SampleTile(_world.ActiveSeed, _world.ActivePreset, o.path[i].q, o.path[i].r);
                        float y = HexMath.GetDomainWorldY(u.Profile.domainLayer, tile.TopY) + 0.25f;
                        lr.SetPosition(i + 1, HexMath.HexToWorld(o.path[i].q, o.path[i].r, y));
                    }
                    _orderGhosts[o.orderId] = lr;

                    // Aircraft riding a jet stream: show the extra carry in the stream's colour.
                    List<HexKey> carry = PredictJetStreamCarry(u, o.path);
                    if (carry.Count > 0)
                    {
                        LineRenderer cl = CreateLine($"CarryGhost_{o.orderId}", _matAimPreview, 0.07f);
                        cl.positionCount = carry.Count + 1;
                        cl.SetPosition(0, lr.GetPosition(lr.positionCount - 1));
                        for (int i = 0; i < carry.Count; i++)
                        {
                            HexTileData tile = HexMath.SampleTile(_world.ActiveSeed, _world.ActivePreset, carry[i].q, carry[i].r);
                            float y = HexMath.GetDomainWorldY(u.Profile.domainLayer, tile.TopY) + 0.25f;
                            cl.SetPosition(i + 1, HexMath.HexToWorld(carry[i].q, carry[i].r, y));
                        }
                        _orderGhosts[-500000 - o.orderId] = cl;
                    }
                }
                else if (o.IsAttack)
                {
                    WeaponBallistics w = o.kind == TurnOrderKind.Grenade ? TurnUnitAdapter.GrenadeBallistics(u) : TurnUnitAdapter.PrimaryBallistics(u);
                    if (w == null) continue;
                    // Fly from the unit's planned end hex if it also moves this turn.
                    Vector3 basePos = TurnUnitAdapter.BodyCentre(u);
                    TurnOrder move = _myOrders.Find(m => m.unitId == u.UnitId && m.kind == TurnOrderKind.Move);
                    if (move != null && move.path.Count > 0)
                    {
                        HexKey end = move.path[move.path.Count - 1];
                        HexTileData tile = HexMath.SampleTile(_world.ActiveSeed, _world.ActivePreset, end.q, end.r);
                        basePos = HexMath.HexToWorld(end.q, end.r, HexMath.GetDomainWorldY(u.Profile.domainLayer, tile.TopY) + TurnUnitAdapter.BodyCentreHeight(u));
                    }
                    SimVec3 origin = TurnUnitAdapter.ToSim(basePos) + o.muzzleOffset;
                    float speed = o.kind == TurnOrderKind.Grenade && o.launchSpeed > 0f ? o.launchSpeed : w.muzzleSpeed;
                    BallisticResult r = BallisticsSolver.Fly(origin, o.aimDirection.Normalized * speed, w, env, null, -1, null, terrain, 24);
                    LineRenderer lr = CreateLine($"ShotGhost_{o.orderId}", _matShotGhost, 0.03f);
                    lr.positionCount = r.trajectory.Count;
                    for (int i = 0; i < r.trajectory.Count; i++) lr.SetPosition(i, TurnUnitAdapter.ToUnity(r.trajectory[i]));
                    _orderGhosts[o.orderId] = lr;
                }
            }
        }

        private void HighlightEligible(ConflictInfo c)
        {
            if (c == null || _world == null) return;
            foreach (int id in c.eligibleUnitIds)
            {
                TacticalUnitController u = _world.FindUnitById(id);
                if (u == null) continue;
                LineRenderer lr = CreateLine($"Eligible_{id}", _matAimPreview, 0.05f);
                lr.loop = true;
                lr.positionCount = 24;
                Vector3 c0 = u.transform.position + Vector3.up * 0.12f;
                for (int i = 0; i < 24; i++)
                {
                    float a = i / 24f * Mathf.PI * 2f;
                    lr.SetPosition(i, c0 + new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)) * 0.9f);
                }
                _orderGhosts[-1000 - id] = lr;
            }
            // Select the first one so the player can act right away.
            TacticalUnitController first = _world.FindUnitById(c.movementRedo ? c.unitId : (c.eligibleUnitIds.Count > 0 ? c.eligibleUnitIds[0] : -1));
            if (first != null) _world.SelectUnit(first, $"REDO: {first.DisplayName} selected");
        }

        private LineRenderer CreateLine(string name, Material mat, float width)
        {
            var go = new GameObject(name);
            go.transform.SetParent(_visualRoot, false);
            LineRenderer lr = go.AddComponent<LineRenderer>();
            lr.sharedMaterial = mat;
            lr.widthMultiplier = width;
            lr.numCapVertices = 2;
            lr.useWorldSpace = true;
            lr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            lr.receiveShadows = false;
            return lr;
        }

        private void ShowStartMarker(Vector2Int hex)
        {
            if (_startMarker == null)
            {
                GameObject m = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                m.name = "StartPickMarker";
                Destroy(m.GetComponent<Collider>());
                m.GetComponent<Renderer>().sharedMaterial = _matStartMarker;
                m.transform.SetParent(_visualRoot, false);
                _startMarker = m.transform;
            }
            HexTileData tile = HexMath.SampleTile(_world.ActiveSeed, _world.ActivePreset, hex.x, hex.y);
            _startMarker.position = HexMath.HexToWorld(hex.x, hex.y, tile.TopY + 1.2f);
            _startMarker.localScale = new Vector3(0.35f, 1.2f, 0.35f);
            _startMarker.gameObject.SetActive(true);
        }

        private IEnumerator FlyProjectile(ResolutionEvent ev)
        {
            if (ev.trajectory == null || ev.trajectory.Count < 2) yield break;
            GameObject p = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            p.name = "TurnProjectile";
            Destroy(p.GetComponent<Collider>());
            p.GetComponent<Renderer>().sharedMaterial = (TurnOrderKind)ev.intValue == TurnOrderKind.Grenade ? _matBlast : _matTracer;
            p.transform.SetParent(_visualRoot, false);
            p.transform.localScale = Vector3.one * ((TurnOrderKind)ev.intValue == TurnOrderKind.Grenade ? 0.14f : 0.07f);
            // Real flight time, clamped so slow lobs don't drag and fast bullets are still visible.
            float dur = Mathf.Clamp(ev.flightSeconds, 0.12f, 2.2f);
            float t = 0f;
            int n = ev.trajectory.Count;
            while (t < dur && p != null)
            {
                t += Time.deltaTime;
                float f = Mathf.Clamp01(t / dur) * (n - 1);
                int i0 = Mathf.Clamp(Mathf.FloorToInt(f), 0, n - 1);
                int i1 = Mathf.Min(i0 + 1, n - 1);
                p.transform.position = Vector3.Lerp(TurnUnitAdapter.ToUnity(ev.trajectory[i0]), TurnUnitAdapter.ToUnity(ev.trajectory[i1]), f - i0);
                yield return null;
            }
            if (p != null) Destroy(p);
        }

        private void SpawnBlast(Vector3 pos, float size)
        {
            GameObject b = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            b.name = "TurnImpact";
            Destroy(b.GetComponent<Collider>());
            b.GetComponent<Renderer>().sharedMaterial = _matBlast;
            b.transform.SetParent(_visualRoot, false);
            b.transform.position = pos;
            b.transform.localScale = Vector3.one * size;
            StartCoroutine(FadeBlast(b.transform, size));
        }

        private IEnumerator FadeBlast(Transform b, float size)
        {
            float t = 0f;
            while (t < 0.45f && b != null)
            {
                t += Time.deltaTime;
                b.localScale = Vector3.one * Mathf.Lerp(size, size * 1.8f, t / 0.45f) * (1f - t / 0.6f);
                yield return null;
            }
            if (b != null) Destroy(b.gameObject);
        }
    }
}
