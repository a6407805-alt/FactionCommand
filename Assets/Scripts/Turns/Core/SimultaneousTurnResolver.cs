using System;
using System.Collections.Generic;

namespace FactionCommand.Turns
{
    public enum ResolveStatus
    {
        Complete = 0,
        AwaitingRedo = 1
    }

    [Serializable]
    public class UnitFinalState
    {
        public int unitId;
        public HexKey hex;
        public int layer;
        public int hp;
        public bool alive;
        public int veterancyXp;
        public int veterancyRank;
        public int burnTurnsRemaining;
        public bool firstHitResistUsed;
    }

    /// <summary>
    /// Resolves every player's planned orders together once all of them pressed READY.
    ///
    /// Order of resolution:
    ///   1. Movement step at t = 0: stance changes, then layer changes, then hex moves (shortest path first;
    ///      ties broken by the shared seed). A move into a hex that someone else already holds is a conflict.
    ///   2. Attack timeline: each unit's shots fire one after another, each after its weapon's aim time
    ///      (windup). Every round is flown through gravity, drag, wind and weather, so it lands after its real
    ///      flight time. Events run strictly in time order; an impact at the same moment as a trigger pull lands first.
    ///
    /// Conflicts: when an order comes up and something earlier broke it (its unit was hit or killed, its target is
    /// dead or moved, its destination is taken), resolution pauses and that player redoes just that order:
    /// another unit attacks, the same unit retargets, or they hold. Everything resolved before the pause stays.
    ///
    /// DESIGN GUESSES v1 (owner to confirm) are marked "GUESS" below.
    /// </summary>
    public sealed class SimultaneousTurnResolver
    {
        /// <summary>GUESS: each player gets 2 redos per turn; after that a broken order is simply cancelled.</summary>
        public const int MaxRedosPerPlayerPerTurn = 2;

        public readonly List<SimUnit> Units = new List<SimUnit>();
        public readonly List<ResolutionEvent> Events = new List<ResolutionEvent>();
        public ConflictInfo PendingConflict { get; private set; }
        public bool IsComplete => _stage == Stage.Done && PendingConflict == null;
        public float Now => _now;
        public BattleEnvironment Environment => _env;

        /// <summary>
        /// Map the vision rules read (terrain height, forest/building sight blocks, weather). When set, an aimed shot
        /// whose target no unit on the shooter's team can see at the moment of firing becomes a TargetHidden conflict.
        /// Null = no vision checks (old behaviour; tests that don't care about fog).
        /// </summary>
        public IVisionMap Vision { get; set; }

        /// <summary>False = Deterministic Tactical Math (no RNG); True = Classic Stat/Dice Rolls (Two-Roll Hit + Scatter).</summary>
        public bool UseDiceRolls { get; set; }

        /// <summary>Universal Friendly Fire across ALL weapons (rifles, shells, grenades, artillery). True per finalized spec.</summary>
        public bool FriendlyFireOnAllWeapons { get; set; } = true;

        /// <summary>Tunable balance parameters (universal damage multipliers, blast falloff, two-roll scatter, veterancy XP).</summary>
        public BalanceTuning Tuning { get; set; } = BalanceTuning.Default;

        /// <summary>Map of unitId -> (x, z) drop grenade scheduled at fire-pull timing if thrower dies mid-windup.</summary>
        private readonly HashSet<int> _droppedLiveGrenadeUnitIds = new HashSet<int>();

        private static readonly HexKey[] AxialDirs =
        {
            new HexKey(1, 0), new HexKey(0, 1), new HexKey(-1, 1),
            new HexKey(-1, 0), new HexKey(0, -1), new HexKey(1, -1)
        };

        private enum Stage { Movement, Attacks, Done }

        private sealed class Scheduled
        {
            public bool isImpact;
            public bool isDroppedGrenade;
            public float time;
            public float pinPullTime;
            public double tiebreak;
            public int seq;
            public TurnOrder order;
            public SimUnit shooter;
            public WeaponBallistics weapon;
            public BallisticResult flight;
        }

        private readonly Dictionary<int, SimUnit> _byId = new Dictionary<int, SimUnit>();
        private readonly BattleEnvironment _env;
        private readonly ITerrainQuery _terrain;
        private readonly IHexPositioner _positioner;
        private readonly Random _rng;
        private readonly List<TurnOrder> _movementOrders = new List<TurnOrder>();
        private readonly List<Scheduled> _queue = new List<Scheduled>();
        private readonly Dictionary<(int plane, HexKey hex), int> _claims = new Dictionary<(int, HexKey), int>();
        private readonly HashSet<HexKey> _buildSitesThisTurn = new HashSet<HexKey>();
        private readonly Dictionary<int, int> _redosUsed = new Dictionary<int, int>();
        private readonly Dictionary<int, int> _shotsCommitted = new Dictionary<int, int>(); // unitId -> shots fired or scheduled
        private readonly Dictionary<int, double> _tiebreaks = new Dictionary<int, double>();
        private readonly List<TurnOrder> _pendingAttackOrders = new List<TurnOrder>();
        private Stage _stage = Stage.Movement;
        private int _moveCursor;
        private float _now;
        private int _eventSeq;
        private int _scheduleSeq;
        private int _nextConflictId = 1;
        private int _nextRedoOrderId = 1_000_000;

        public SimultaneousTurnResolver(IEnumerable<SimUnit> units, IEnumerable<PlayerTurnPlan> plans, BattleEnvironment env,
                                        ITerrainQuery terrain, IHexPositioner positioner, int seed)
        {
            _env = env ?? new BattleEnvironment();
            _terrain = terrain;
            _positioner = positioner;
            _rng = new Random(seed);

            foreach (SimUnit u in units)
            {
                if (u == null || u.hp <= 0) continue;
                SimUnit c = u.Clone();
                c.alive = true;
                c.movedThisTurn = false;
                c.firstDamagedAt = -1f;
                Units.Add(c);
                _byId[c.unitId] = c;
                _claims[(SimLayer.Plane(c.layer), c.hex)] = c.unitId;
            }

            // Gather orders in a fixed order (player, then order id) so tie-breaks don't depend on arrival order.
            var all = new List<TurnOrder>();
            if (plans != null)
            {
                foreach (PlayerTurnPlan p in plans)
                {
                    if (p?.orders == null) continue;
                    foreach (TurnOrder o in p.orders)
                    {
                        if (o == null) continue;
                        if (!_byId.TryGetValue(o.unitId, out SimUnit owner)) continue;
                        if (owner.ownerPlayerId != p.playerId) continue; // you can only order your own units
                        TurnOrder copy = o.Clone();
                        copy.playerId = p.playerId;
                        all.Add(copy);
                    }
                }
            }
            all.Sort((a, b) => a.playerId != b.playerId ? a.playerId.CompareTo(b.playerId) : a.orderId.CompareTo(b.orderId));
            foreach (TurnOrder o in all) _tiebreaks[o.orderId] = _rng.NextDouble();

            // GUESS: one movement-step order of each kind per unit (the planner enforces this too).
            var seen = new HashSet<(int, TurnOrderKind)>();
            foreach (TurnOrder o in all)
            {
                if (o.IsMovementPhase)
                {
                    if (!seen.Add((o.unitId, o.kind))) continue;
                    if (o.kind == TurnOrderKind.Move && (o.path == null || o.path.Count == 0)) continue;
                    _movementOrders.Add(o);
                }
                else if (o.IsAttack)
                {
                    _pendingAttackOrders.Add(o);
                }
            }

            // Stance first, then layer changes, then moves: shortest path first, ties by seed.
            _movementOrders.Sort((a, b) =>
            {
                int ka = MovementRank(a), kb = MovementRank(b);
                if (ka != kb) return ka.CompareTo(kb);
                if (a.kind == TurnOrderKind.Move)
                {
                    int la = a.path.Count, lb = b.path.Count;
                    if (la != lb) return la.CompareTo(lb);
                }
                return _tiebreaks[a.orderId].CompareTo(_tiebreaks[b.orderId]);
            });
        }

        private static int MovementRank(TurnOrder o)
        {
            switch (o.kind)
            {
                case TurnOrderKind.Stance: return 0;
                case TurnOrderKind.ShiftLayer: return 1;
                case TurnOrderKind.Build: return 3; // after every move, so a builder can walk to the site and build the same turn
                case TurnOrderKind.LayRoad: return 4;
                case TurnOrderKind.RaidRoad: return 4;
                default: return 2;
            }
        }

        /// <summary>Commander-view spotting at this moment of the turn: can any living unit on the team see the target?</summary>
        public bool TeamCanSee(int teamId, SimUnit target)
        {
            if (target == null) return false;
            var viewers = new List<VisionUnit>(Units.Count);
            foreach (SimUnit v in Units) if (v.alive && v.teamId == teamId) viewers.Add(VisionUnit.From(v));
            return VisionRules.TeamDetects(viewers, teamId, VisionUnit.From(target), Vision);
        }

        public SimUnit GetUnit(int unitId) => _byId.TryGetValue(unitId, out SimUnit u) ? u : null;

        public int RedosLeft(int playerId)
            => MaxRedosPerPlayerPerTurn - (_redosUsed.TryGetValue(playerId, out int n) ? n : 0);

        /// <summary>Runs until the turn is done or a conflict needs a player's redo.</summary>
        public ResolveStatus Run()
        {
            if (PendingConflict != null) return ResolveStatus.AwaitingRedo;

            if (_stage == Stage.Movement)
            {
                while (_moveCursor < _movementOrders.Count)
                {
                    TurnOrder o = _movementOrders[_moveCursor++];
                    if (!ApplyMovementOrder(o)) return ResolveStatus.AwaitingRedo;
                }
                _stage = Stage.Attacks;
                ScheduleInitialAttacks();
            }

            if (_stage == Stage.Attacks)
            {
                while (_queue.Count > 0)
                {
                    Scheduled next = PopNext();
                    _now = next.time;
                    if (next.isImpact) ApplyImpact(next);
                    else if (!ApplyFire(next)) return ResolveStatus.AwaitingRedo;
                }
                _stage = Stage.Done;
            }
            return ResolveStatus.Complete;
        }

        // ------------------------------------------------------------------ Movement step
        private bool ApplyMovementOrder(TurnOrder o)
        {
            SimUnit u = GetUnit(o.unitId);
            if (u == null || !u.alive) return true;

            switch (o.kind)
            {
                case TurnOrderKind.Stance:
                {
                    u.burrowed = o.stance == 5; // UnitStance.Burrowed
                    var ev = Add(ResolutionEventKind.StanceChanged, u, o);
                    ev.intValue = o.stance;
                    return true;
                }
                case TurnOrderKind.ShiftLayer:
                {
                    if (u.movedThisTurn) { Cancel(o, u, "already moved this turn"); return true; }
                    int next = AdjacentLayer(u.layer, o.layerDirection);
                    if (next < 0) { Cancel(o, u, "no layer that way"); return true; }
                    _claims.Remove((SimLayer.Plane(u.layer), u.hex));
                    u.layer = next;
                    _claims[(SimLayer.Plane(u.layer), u.hex)] = u.unitId;
                    if (_positioner != null) u.position = _positioner.PositionFor(u, u.hex, u.layer);
                    u.movedThisTurn = true;
                    var ev = Add(ResolutionEventKind.LayerShifted, u, o);
                    ev.intValue = o.layerDirection;
                    ev.hex = u.hex;
                    return true;
                }
                case TurnOrderKind.Move:
                    return TryMove(u, o);
                case TurnOrderKind.Build:
                {
                    // Terrain, territory and cost are checked when the order is given and again on playback;
                    // here: the builder must still be in reach, and only the first build on a hex this turn goes ahead.
                    if (HexKey.Distance(u.hex, o.buildSite) > BaseBuildingRules.BuilderReach) { Cancel(o, u, "builder is out of reach of the site"); return true; }
                    if (!_buildSitesThisTurn.Add(o.buildSite)) { Cancel(o, u, "another builder took that hex first"); return true; }
                    var ev = Add(ResolutionEventKind.BuildStarted, u, o);
                    ev.hex = o.buildSite;
                    ev.intValue = o.buildingType;
                    BaseBuildingSpec spec = BaseBuildingRules.Spec((BaseBuildingType)o.buildingType);
                    ev.text = $"{u.name} starts a {(spec != null ? spec.label : "BUILDING")} at {o.buildSite}";
                    return true;
                }
                case TurnOrderKind.LayRoad:
                {
                    if (HexKey.Distance(u.hex, o.buildSite) > BaseBuildingRules.BuilderReach) { Cancel(o, u, "road unit is out of reach of the site"); return true; }
                    var ev = Add(ResolutionEventKind.RoadStarted, u, o);
                    ev.hex = o.buildSite;
                    ev.intValue = o.buildingType;
                    ev.text = $"{u.name} lays road at {o.buildSite}";
                    return true;
                }
                case TurnOrderKind.RaidRoad:
                {
                    if (HexKey.Distance(u.hex, o.buildSite) > BaseBuildingRules.BuilderReach) { Cancel(o, u, "too far to raid road"); return true; }
                    var ev = Add(ResolutionEventKind.RoadDamaged, u, o);
                    ev.hex = o.buildSite;
                    ev.amount = Tuning != null ? Tuning.RoadRaidDamage : 6;
                    ev.text = $"{u.name} raids enemy supply road at {o.buildSite}!";
                    return true;
                }
            }
            return true;
        }

        private bool TryMove(SimUnit u, TurnOrder o)
        {
            if (u.movedThisTurn) { Cancel(o, u, "already moved this turn"); return true; }
            HexKey dest = o.path[o.path.Count - 1];
            int plane = SimLayer.Plane(u.layer);
            if (_claims.TryGetValue((plane, dest), out int holder) && holder != u.unitId && GetUnit(holder) is SimUnit h && h.alive)
            {
                // Someone got there first (or never left). GUESS: only the unit that moved can redo its move.
                return RaiseConflict(o, u, ConflictReason.HexContested,
                    $"{u.name} can't reach {dest}: {h.name} is already there.", movementRedo: true, eligible: new List<int> { u.unitId });
            }

            // Aircraft moving with a jet stream are carried extra hexes along it (each must be free).
            var fullPath = new List<HexKey>(o.path);
            List<HexKey> carried = JetStreamRules.CarryPath(_env.jetStream, u, u.hex, o.path, _positioner,
                hx => !(_claims.TryGetValue((plane, hx), out int other) && other != u.unitId && GetUnit(other) is SimUnit ou && ou.alive));
            fullPath.AddRange(carried);
            dest = fullPath[fullPath.Count - 1];

            _claims.Remove((plane, u.hex));
            u.hex = dest;
            _claims[(plane, dest)] = u.unitId;
            if (_positioner != null) u.position = _positioner.PositionFor(u, dest, u.layer);
            u.movedThisTurn = true;
            var ev = Add(ResolutionEventKind.Moved, u, o);
            ev.path = fullPath;
            ev.hex = dest;
            ev.amount = carried.Count;
            if (carried.Count > 0) ev.text = $"{u.name} rides the jet stream +{carried.Count} hex{(carried.Count == 1 ? "" : "es")}.";
            return true;
        }

        private static int AdjacentLayer(int layer, int dir)
        {
            if (dir > 0)
            {
                if (layer == SimLayer.Ground) return SimLayer.Air;
                if (layer == SimLayer.Air) return SimLayer.Space;
            }
            else if (dir < 0)
            {
                if (layer == SimLayer.Space) return SimLayer.Air;
                if (layer == SimLayer.Air) return SimLayer.Ground;
            }
            return -1;
        }

        // ------------------------------------------------------------------ Attack timeline
        private void ScheduleInitialAttacks()
        {
            var perUnitClock = new Dictionary<int, float>();
            foreach (TurnOrder o in _pendingAttackOrders)
            {
                SimUnit u = GetUnit(o.unitId);
                if (u == null || !u.alive || !u.canFireWeapon) continue;
                WeaponBallistics w = WeaponFor(u, o.kind);
                if (w == null) continue;
                int maxShots = Math.Max(1, w.shotsPerTurn);
                if (u.veterancyRank >= 3 && (u.rank3Perk == (int)Rank3Perk.FasterReload || u.rank3Perk == (int)Rank3Perk.FasterMountedReload))
                    maxShots += 1;
                if (u.veterancyRank >= 3 && u.rank3Perk == (int)Rank3Perk.FasterFireRate)
                    maxShots += 2;
                int used = _shotsCommitted.TryGetValue(u.unitId, out int n) ? n : 0;
                if (used >= maxShots) continue; // over the per-turn shot budget
                _shotsCommitted[u.unitId] = used + 1;

                float clock = perUnitClock.TryGetValue(u.unitId, out float c) ? c : 0f;
                float windup = Math.Max(0.05f, w.windupSeconds);
                clock += windup;
                perUnitClock[u.unitId] = clock;
                float pinFraction = Tuning != null ? Tuning.GrenadePinPullFraction : 0.35f;
                float pinTime = (o.kind == TurnOrderKind.Grenade || w.isGrenade)
                    ? clock - windup * (1f - pinFraction)
                    : float.MaxValue;
                Enqueue(new Scheduled { isImpact = false, time = clock, pinPullTime = pinTime, order = o, shooter = u, weapon = w,
                                        tiebreak = _tiebreaks.TryGetValue(o.orderId, out double tb) ? tb : 0.5 });
            }
            _pendingAttackOrders.Clear();
        }

        private static WeaponBallistics WeaponFor(SimUnit u, TurnOrderKind kind)
            => kind == TurnOrderKind.Grenade ? u.grenade : u.primary;

        private bool ApplyFire(Scheduled s)
        {
            SimUnit u = s.shooter;
            TurnOrder o = s.order;

            if (!u.canFireWeapon)
            {
                Cancel(o, u, $"{u.name} is unarmed and cannot fire.");
                return true;
            }
            if (!u.alive)
            {
                // Section 7: If thrower pulled the grenade pin before dying, the live grenade still detonates at death pos!
                if ((o.kind == TurnOrderKind.Grenade || s.weapon.isGrenade) && _now >= s.pinPullTime && _droppedLiveGrenadeUnitIds.Add(u.unitId))
                    ScheduleDroppedGrenade(u, o, s.weapon, s.tiebreak);
                return ShooterKnockedOut(s, ConflictReason.ShooterDown, $"{u.name} was destroyed before its {s.weapon.label} could fire.");
            }
            if (u.firstDamagedAt >= 0f && u.firstDamagedAt <= s.time)
                return ShooterKnockedOut(s, ConflictReason.ShooterHit, $"{u.name} was hit before its {s.weapon.label} shot and lost its aim.");

            SimUnit target = null;
            if (o.intendedTargetUnitId >= 0)
            {
                target = GetUnit(o.intendedTargetUnitId);
                if (target == null || !target.alive)
                    return TargetConflict(s, ConflictReason.TargetDown, $"{u.name}'s target {(target != null ? target.name : "")} is already destroyed.");
                if (target.hex != o.intendedTargetHex)
                    return TargetConflict(s, ConflictReason.TargetMoved, $"{u.name}'s target {target.name} moved to {target.hex} before the shot.");
                if (Vision != null && !TeamCanSee(u.teamId, target))
                    return TargetConflict(s, ConflictReason.TargetHidden, $"{u.name}'s target {target.name} is out of sight: no friendly unit can see it.");
            }

            SimVec3 origin = u.position + o.muzzleOffset;
            bool isGrenade = o.kind == TurnOrderKind.Grenade || s.weapon.isGrenade;
            float speed = (isGrenade && o.launchSpeed > 0f) ? o.launchSpeed : s.weapon.muzzleSpeed;
            SimVec3 dir = o.aimDirection.Normalized;
            if (dir.SqrLength < 0.5f) dir = new SimVec3(0f, 0f, 1f);

            // Section 9: Two-roll dice accuracy (Hit Roll -> Scatter Roll if miss) feeds overshoot & friendly fire!
            string scatterNote = "";
            if (UseDiceRolls && !s.weapon.isBeam)
            {
                float rangeM = target != null ? SimVec3.Distance(origin, target.position) : s.weapon.maxRange * 0.5f;
                bool inCover = target != null && Vision != null && Vision.SightBlockAt(target.hex) > 0;
                AccuracyRollResult acc = CombatBalanceRules.EvaluateTwoRollAccuracy(u, target, rangeM, inCover, isGrenade, _rng, Tuning);
                if (!acc.hitRollPassed)
                {
                    dir = CombatBalanceRules.ApplyAngularScatter(dir, acc.scatterYawDeg, acc.scatterPitchDeg);
                    if (isGrenade) speed *= (1f + acc.speedJitter);
                    scatterNote = $" [SCATTER {acc.scatterYawDeg:+0.0;-0.0}°]";
                }
            }

            SimUnit shooter = u;
            WeaponBallistics effectiveW = s.weapon.Clone();
            if (u.veterancyRank >= 3 && (u.rank3Perk == (int)Rank3Perk.LongerRange || u.rank3Perk == (int)Rank3Perk.LongerLockOnRange))
                effectiveW.maxRange *= 1.25f;

            // Section 6 & 8: Direct-fire shots can overshoot and hit anyone (friend or foe) along the ballistic line!
            BallisticsSolver.TargetFilter hitFilter = FriendlyFireOnAllWeapons
                ? (BallisticsSolver.TargetFilter)(c => SimCombatRules.CanPhysicallyReach(shooter, c))
                : (c => c.teamId != shooter.teamId && SimCombatRules.CanAttack(shooter, c));

            BallisticResult flight = BallisticsSolver.Fly(origin, dir * speed, effectiveW, _env, Units, u.unitId, hitFilter, _terrain);

            var ev = Add(ResolutionEventKind.Fired, u, o);
            ev.point = flight.impactPoint;
            ev.trajectory = flight.trajectory;
            ev.flightSeconds = flight.flightSeconds;
            ev.targetUnitId = flight.hitUnit ? flight.hitUnitId : -1;
            ev.intValue = (int)o.kind;
            ev.splashRadius = effectiveW.splashRadius;
            string boost = flight.launchMultiplier > 1.001f ? $", jet stream +{(flight.launchMultiplier - 1f) * 100f:0}% speed" : "";
            ev.text = $"{u.name} fires {effectiveW.label}{boost}{scatterNote} (drop {flight.dropMetres:0.0} m, drift {FormatSigned(flight.driftMetres)} m)";

            Enqueue(new Scheduled { isImpact = true, time = s.time + flight.flightSeconds, order = o, shooter = u,
                                    weapon = effectiveW, flight = flight, tiebreak = s.tiebreak });
            return true;
        }

        private void ScheduleDroppedGrenade(SimUnit thrower, TurnOrder o, WeaponBallistics weapon, double tiebreak)
        {
            float fuse = Tuning != null ? Tuning.GrenadeDropFuseSeconds : 0.90f;
            var flight = new BallisticResult
            {
                hitUnit = false,
                hitUnitId = -1,
                hitGround = true,
                impactPoint = thrower.position,
                flightSeconds = fuse,
                trajectory = new List<SimVec3> { thrower.position }
            };
            var droppedEv = Add(ResolutionEventKind.Fired, thrower, o);
            droppedEv.point = thrower.position;
            droppedEv.flightSeconds = fuse;
            droppedEv.intValue = (int)TurnOrderKind.Grenade;
            droppedEv.splashRadius = weapon.splashRadius;
            droppedEv.text = $"{thrower.name} dropped a live {weapon.label} at {thrower.hex}!";

            Enqueue(new Scheduled
            {
                isImpact = true,
                isDroppedGrenade = true,
                time = _now + fuse,
                order = o,
                shooter = thrower,
                weapon = weapon,
                flight = flight,
                tiebreak = tiebreak
            });
        }

        private void ApplyImpact(Scheduled s)
        {
            var ev = Add(ResolutionEventKind.Impact, s.shooter, s.order);
            ev.point = s.flight.impactPoint;
            ev.targetUnitId = s.flight.hitUnit ? s.flight.hitUnitId : -1;
            ev.intValue = (int)s.order.kind;
            ev.splashRadius = s.weapon.splashRadius;
            ev.hex = ResolveImpactHex(s.flight.impactPoint, s.flight.hitUnit ? GetUnit(s.flight.hitUnitId) : null);

            bool isExplosive = s.weapon.splashRadius > 0f && (s.weapon.splashDamage > 0 || s.isDroppedGrenade);
            SimUnit direct = s.flight.hitUnit ? GetUnit(s.flight.hitUnitId) : null;
            UnitTargetClass specialty = (UnitTargetClass)s.shooter.weaponSpecialty;
            if ((int)s.weapon.specialty != 0 || specialty == UnitTargetClass.Infantry)
                specialty = s.weapon.specialty;

            if (direct != null && direct.alive && !s.isDroppedGrenade)
            {
                bool isFriendly = direct.teamId == s.shooter.teamId;
                int dmg = ComputeTacticalDamage(s.shooter, direct, s.weapon.damage, specialty, isSplash: isExplosive, out string modNote);
                if (dmg > 0)
                {
                    if (isFriendly) modNote = "FRIENDLY FIRE · " + modNote;
                    Damage(direct, dmg, s, modNote);
                    if (s.weapon.burnTurns > 0 && direct.alive)
                        direct.burnTurnsRemaining = Math.Max(direct.burnTurnsRemaining, s.weapon.burnTurns + (s.shooter.rank3Perk == (int)Rank3Perk.ExtraBurnTurn ? 1 : 0));
                    if (isExplosive && direct.alive)
                        ApplyBlastKnockback(direct, s.flight.impactPoint, s);
                }
                else
                {
                    var miss = Add(ResolutionEventKind.OrderCancelled, direct, s.order);
                    miss.text = $"{s.shooter.name}'s {s.weapon.label} deflected by {direct.name}'s cover/armor ({modNote})";
                }
            }

            if (isExplosive)
            {
                BalanceTuning tuning = Tuning ?? BalanceTuning.Default;
                int maxBlastHexRing = (s.shooter.veterancyRank >= 3 && s.shooter.rank3Perk == (int)Rank3Perk.LargerBlastRadius) ? 2 : 1;
                float baseSplash = s.weapon.splashDamage > 0 ? s.weapon.splashDamage : s.weapon.damage;

                for (int i = 0; i < Units.Count; i++)
                {
                    SimUnit v = Units[i];
                    if (!v.alive || (v == direct && !s.isDroppedGrenade)) continue;
                    // Launcher Rank-3 NoSelfSplash perk prevents damaging self with own splash
                    if (v == s.shooter && s.shooter.veterancyRank >= 3 && s.shooter.rank3Perk == (int)Rank3Perk.NoSelfSplash) continue;

                    bool friendlyFire = v.teamId == s.shooter.teamId;
                    if (!FriendlyFireOnAllWeapons && !friendlyFire && !SimCombatRules.CanAttack(s.shooter, v)) continue;
                    if (friendlyFire && v.layer != SimLayer.Ground && v.layer != SimLayer.Naval) continue;

                    int hexDist = HexKey.Distance(v.hex, ev.hex);
                    float worldDist = SimVec3.Distance(v.position, s.flight.impactPoint);
                    if (hexDist > maxBlastHexRing && worldDist > s.weapon.splashRadius + v.hitRadius * 0.5f) continue;

                    // Section 7: Full damage on target hex (dist 0), falloff on 6 neighboring hexes (dist 1), none beyond (unless LargeBlast perk ring 2)
                    float ringMult = hexDist == 0 ? tuning.BlastCenterMult
                                   : (hexDist == 1 ? tuning.BlastNeighborHexMult
                                   : (maxBlastHexRing >= 2 ? tuning.BlastOuterRingPerkMult : 0f));
                    if (ringMult <= 0f) continue;

                    int rawSplash = Math.Max(1, (int)Math.Round(baseSplash * ringMult, MidpointRounding.AwayFromZero));
                    int scaledSplash = ComputeScaledHitDamage(s.shooter, v, rawSplash, specialty);
                    string tag = friendlyFire ? "FRIENDLY FIRE!" : (hexDist == 0 ? "BLAST CENTER" : "BLAST FALLOFF");
                    Damage(v, scaledSplash, s, tag);
                    if (s.weapon.burnTurns > 0 && v.alive)
                        v.burnTurnsRemaining = Math.Max(v.burnTurnsRemaining, s.weapon.burnTurns);
                    if (v.alive)
                        ApplyBlastKnockback(v, s.flight.impactPoint, s);
                }
            }
        }

        private HexKey ResolveImpactHex(SimVec3 impactPoint, SimUnit direct)
        {
            if (direct != null) return direct.hex;
            if (_positioner is IHexCoordinateLookup lookup) return lookup.HexAt(impactPoint);
            // Pointy-top HexRadius = 1 fallback
            const float sqrt3 = 1.7320508f;
            float fq = (sqrt3 / 3f * impactPoint.x - (1f / 3f) * impactPoint.z);
            float fr = (2f / 3f) * impactPoint.z;
            float fs = -fq - fr;
            int rq = (int)Math.Round(fq), rr = (int)Math.Round(fr), rs = (int)Math.Round(fs);
            float dq = Math.Abs(rq - fq), dr = Math.Abs(rr - fr), ds = Math.Abs(rs - fs);
            if (dq > dr && dq > ds) rq = -rr - rs;
            else if (dr > ds) rr = -rq - rs;
            return new HexKey(rq, rr);
        }

        private int ComputeTacticalDamage(SimUnit shooter, SimUnit target, int baseDamage, UnitTargetClass specialty, bool isSplash, out string modNote)
        {
            int dmg = Math.Max(1, baseDamage);
            bool highGround = (shooter.position.y - target.position.y) >= 1.15f;
            bool inCover = !isSplash && Vision != null && Vision.SightBlockAt(target.hex) > 0;

            if (UseDiceRolls)
            {
                // Two-Roll accuracy already evaluated miss/scatter at firing time; still apply cover save + universal multipliers + veterancy!
                if (inCover && _rng.Next(1, 7) >= 5)
                {
                    modNote = "COVER SAVE";
                    return 0;
                }
                if (highGround) dmg += 1;
                dmg = ComputeScaledHitDamage(shooter, target, dmg, specialty);
                float mult = CombatBalanceRules.DamageMultiplier(specialty, (UnitTargetClass)target.targetClass, Tuning);
                string specTag = mult > 1.05f ? " · SPECIALTY +50%" : (mult < 0.95f ? " · MISMATCH -40%" : "");
                modNote = (highGround ? "HIGH GROUND +1" : "DIRECT HIT") + specTag;
                return dmg;
            }
            else
            {
                if (highGround) dmg += 1;
                if (inCover && dmg > 1) dmg -= 1;
                dmg = ComputeScaledHitDamage(shooter, target, dmg, specialty);
                float mult = CombatBalanceRules.DamageMultiplier(specialty, (UnitTargetClass)target.targetClass, Tuning);
                string specTag = mult > 1.05f ? " · SPECIALTY +50%" : (mult < 0.95f ? " · MISMATCH -40%" : "");
                modNote = (highGround && inCover ? "HIGH GROUND +1 · COVER -1"
                        : (highGround ? "HIGH GROUND +1"
                        : (inCover ? "COVER -1" : "DIRECT HIT"))) + specTag;
                return dmg;
            }
        }

        private int ComputeScaledHitDamage(SimUnit shooter, SimUnit target, int dmg, UnitTargetClass specialty)
        {
            BalanceTuning tuning = Tuning ?? BalanceTuning.Default;
            float bonusExtra = 1f;
            if (shooter.veterancyRank >= 3 && shooter.rank3Perk == (int)Rank3Perk.BonusArmorDamage && target.targetClass == (int)UnitTargetClass.Armor)
                bonusExtra = 1.35f;
            bonusExtra *= VeterancyRules.DamageMultiplier(shooter.veterancyRank, tuning);

            int afterSpec = CombatBalanceRules.ApplyDamageMultiplier(dmg, specialty, (UnitTargetClass)target.targetClass, tuning, bonusExtra);
            bool firstHit = !target.firstHitResistUsed;
            float incomingScale = VeterancyRules.IncomingDamageScale(target.veterancyRank, (Rank3Perk)target.rank3Perk, firstHit, tuning);
            if (firstHit && target.veterancyRank >= 3 && target.rank3Perk == (int)Rank3Perk.FirstHitResistance)
                target.firstHitResistUsed = true;
            return Math.Max(1, (int)Math.Round(afterSpec * incomingScale, MidpointRounding.AwayFromZero));
        }

        private void ApplyBlastKnockback(SimUnit v, SimVec3 blastCenter, Scheduled s)
        {
            if (v == null || !v.alive || v.layer != SimLayer.Ground) return;
            SimVec3 push = new SimVec3(v.position.x - blastCenter.x, 0f, v.position.z - blastCenter.z);
            if (push.SqrLength < 0.01f) push = new SimVec3(1f, 0f, 0f);
            push = push.Normalized;

            // Pick the axial neighbor hex most aligned with the blast push direction
            int bestDir = 0;
            float bestDot = -2f;
            const float sqrt3 = 1.7320508f;
            for (int i = 0; i < 6; i++)
            {
                float dx = sqrt3 * (AxialDirs[i].q + AxialDirs[i].r * 0.5f);
                float dz = 1.5f * AxialDirs[i].r;
                float len = (float)Math.Sqrt(dx * dx + dz * dz);
                float dot = (dx / len) * push.x + (dz / len) * push.z;
                if (dot > bestDot) { bestDot = dot; bestDir = i; }
            }

            HexKey dest = new HexKey(v.hex.q + AxialDirs[bestDir].q, v.hex.r + AxialDirs[bestDir].r);
            int plane = SimLayer.Plane(v.layer);
            if (_claims.TryGetValue((plane, dest), out int other) && other != v.unitId && GetUnit(other) is SimUnit ou && ou.alive)
                return; // Blocked by another unit

            float oldY = v.position.y;
            _claims.Remove((plane, v.hex));
            v.hex = dest;
            _claims[(plane, dest)] = v.unitId;
            if (_positioner != null) v.position = _positioner.PositionFor(v, dest, v.layer);

            float newY = _terrain != null ? _terrain.GroundHeightAt(v.position.x, v.position.z) : v.position.y;
            float drop = oldY - newY;
            if (drop >= 1.2f)
                Damage(v, 2, s, "KNOCKED OFF CLIFF (+2 FALL DMG)");
            else if (newY <= 0.16f)
                Damage(v, 3, s, "BLASTED INTO WATER/HAZARD (+3 DMG)");
        }

        private void Damage(SimUnit v, int amount, Scheduled s, string note = "")
        {
            amount = Math.Max(1, amount);
            v.hp = Math.Max(0, v.hp - amount);
            if (v.firstDamagedAt < 0f) v.firstDamagedAt = _now;
            var ev = Add(ResolutionEventKind.Damaged, v, s.order);
            ev.targetUnitId = s.shooter.unitId;
            ev.amount = amount;
            ev.hpAfter = v.hp;
            string tag = string.IsNullOrEmpty(note) ? "" : $" [{note}]";
            ev.text = $"{v.name} takes {amount} from {s.weapon.label}{tag} ({v.hp}/{v.maxHp})";
            bool killed = v.hp <= 0;
            if (killed)
            {
                v.alive = false;
                foreach (var key in new List<(int, HexKey)>(_claims.Keys))
                    if (_claims[key] == v.unitId) _claims.Remove(key);
                var k = Add(ResolutionEventKind.Killed, v, s.order);
                k.targetUnitId = s.shooter.unitId;
                k.text = $"{v.name} destroyed by {s.shooter.name}";
            }

            // Section 10: Award combat XP against enemies (no XP for friendly fire; independent of victim rank).
            if (s.shooter != null && s.shooter.unitId != v.unitId && s.shooter.teamId != v.teamId)
            {
                var vs = new VeterancyState
                {
                    xp = s.shooter.veterancyXp,
                    rank = s.shooter.veterancyRank,
                    unitCostValue = s.shooter.unitCostValue,
                    perk = (Rank3Perk)s.shooter.rank3Perk
                };
                bool leveled = VeterancyRules.AwardCombatXp(ref vs, amount, killed, Tuning);
                s.shooter.veterancyXp = vs.xp;
                if (leveled)
                {
                    s.shooter.veterancyRank = vs.rank;
                    var vev = Add(ResolutionEventKind.VeterancyUp, s.shooter, s.order);
                    vev.intValue = vs.rank;
                    string perkNote = vs.rank >= 3 ? $" — UNLOCKED {VeterancyRules.PerkDisplayName(vs.perk)}" : "";
                    vev.text = $"{s.shooter.name} promoted to RANK {vs.rank}{perkNote}!";
                }
            }
        }

        private bool ShooterKnockedOut(Scheduled s, ConflictReason reason, string text)
        {
            // GUESS: a unit that's hit or killed loses every attack it still had planned this turn.
            for (int i = _queue.Count - 1; i >= 0; i--)
            {
                Scheduled q = _queue[i];
                if (!q.isImpact && q.shooter == s.shooter)
                {
                    _queue.RemoveAt(i);
                    Cancel(q.order, s.shooter, "unit knocked out of the fight");
                }
            }
            return RaiseConflict(s.order, s.shooter, reason, text, movementRedo: false, eligible: EligibleAttackers(s.order.playerId, null));
        }

        private bool TargetConflict(Scheduled s, ConflictReason reason, string text)
            => RaiseConflict(s.order, s.shooter, reason, text, movementRedo: false, eligible: EligibleAttackers(s.order.playerId, s.shooter));

        /// <summary>
        /// GUESS: a redo can go to any of the player's units that is alive, unhurt and hasn't fired or got a shot
        /// lined up this turn, plus (for a target problem) the same unit, which may retarget.
        /// </summary>
        private List<int> EligibleAttackers(int playerId, SimUnit alsoAllow)
        {
            var list = new List<int>();
            foreach (SimUnit u in Units)
            {
                if (u.ownerPlayerId != playerId || !u.alive || u.firstDamagedAt >= 0f) continue;
                if (u.primary == null) continue;
                bool idle = !_shotsCommitted.ContainsKey(u.unitId);
                if (idle || u == alsoAllow) list.Add(u.unitId);
            }
            return list;
        }

        private bool RaiseConflict(TurnOrder o, SimUnit u, ConflictReason reason, string text, bool movementRedo, List<int> eligible)
        {
            int left = RedosLeft(o.playerId);
            if (left <= 0 || eligible == null || eligible.Count == 0)
            {
                Cancel(o, u, left <= 0 ? text + " No redos left this turn: order cancelled." : text + " No unit can take over: order cancelled.");
                return true;
            }

            PendingConflict = new ConflictInfo
            {
                conflictId = _nextConflictId++,
                playerId = o.playerId,
                unitId = u.unitId,
                orderId = o.orderId,
                reason = reason,
                time = _now,
                text = text,
                eligibleUnitIds = eligible,
                movementRedo = movementRedo,
                redosLeftAfterThis = left - 1
            };
            var ev = Add(ResolutionEventKind.Conflict, u, o);
            ev.intValue = (int)reason;
            ev.text = text;
            return false;
        }

        /// <summary>
        /// The conflicted player's answer. Pass null (or a Hold order) to skip. Returns false with a reason if the
        /// replacement isn't allowed; the conflict then stays open so the player can try again.
        /// </summary>
        public bool SubmitRedo(int conflictId, TurnOrder replacement, out string error)
        {
            error = "";
            ConflictInfo c = PendingConflict;
            if (c == null || c.conflictId != conflictId) { error = "That conflict is no longer open."; return false; }

            if (replacement == null || replacement.kind == TurnOrderKind.Hold)
            {
                UseRedo(c.playerId);
                PendingConflict = null;
                var ev = Add(ResolutionEventKind.RedoApplied, GetUnit(c.unitId), null);
                ev.playerId = c.playerId;
                ev.text = "Held position.";
                return true;
            }

            SimUnit u = GetUnit(replacement.unitId);
            if (u == null || !u.alive || u.ownerPlayerId != c.playerId) { error = "Pick one of your own surviving units."; return false; }
            if (!c.eligibleUnitIds.Contains(u.unitId)) { error = $"{u.name} can't take over this turn."; return false; }

            TurnOrder o = replacement.Clone();
            o.playerId = c.playerId;
            o.orderId = _nextRedoOrderId++;
            o.isRedo = true;

            if (c.movementRedo)
            {
                if (o.kind != TurnOrderKind.Move || o.path == null || o.path.Count == 0) { error = "Give a new move, or hold."; return false; }
                UseRedo(c.playerId);
                PendingConflict = null;
                var ev = Add(ResolutionEventKind.RedoApplied, u, o);
                ev.text = $"{u.name} takes another route.";
                // May conflict again (uses another redo) or succeed; either way resolution carries on from here.
                TryMove(u, o);
                return true;
            }

            if (!o.IsAttack) { error = "Give an attack order, or hold."; return false; }
            WeaponBallistics w = WeaponFor(u, o.kind);
            if (w == null) { error = $"{u.name} has no {(o.kind == TurnOrderKind.Grenade ? "grenades" : "weapon")}."; return false; }
            int used = _shotsCommitted.TryGetValue(u.unitId, out int n) ? n : 0;
            if (u.unitId != c.unitId && used >= Math.Max(1, u.primary?.shotsPerTurn ?? 1)) { error = $"{u.name} has no shots left."; return false; }

            UseRedo(c.playerId);
            PendingConflict = null;
            _shotsCommitted[u.unitId] = used + (u.unitId == c.unitId ? 0 : 1);
            _tiebreaks[o.orderId] = _rng.NextDouble();
            Enqueue(new Scheduled { isImpact = false, time = _now + Math.Max(0.05f, w.windupSeconds), order = o, shooter = u,
                                    weapon = w, tiebreak = _tiebreaks[o.orderId] });
            var applied = Add(ResolutionEventKind.RedoApplied, u, o);
            applied.text = $"{u.name} lines up a new {w.label} shot.";
            return true;
        }

        private static string FormatSigned(float v)
        {
            double r = Math.Round(v, 1);
            if (Math.Abs(r) < 0.05) return "0.0";
            return (r > 0 ? "+" : "") + r.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture);
        }

        private void UseRedo(int playerId)
            => _redosUsed[playerId] = (_redosUsed.TryGetValue(playerId, out int n) ? n : 0) + 1;

        public List<UnitFinalState> FinalStates()
        {
            var list = new List<UnitFinalState>(Units.Count);
            foreach (SimUnit u in Units)
                list.Add(new UnitFinalState
                {
                    unitId = u.unitId, hex = u.hex, layer = u.layer, hp = u.hp, alive = u.alive,
                    veterancyXp = u.veterancyXp, veterancyRank = u.veterancyRank,
                    burnTurnsRemaining = u.burnTurnsRemaining, firstHitResistUsed = u.firstHitResistUsed
                });
            return list;
        }

        // ------------------------------------------------------------------ Helpers
        private void Enqueue(Scheduled s)
        {
            s.seq = _scheduleSeq++;
            _queue.Add(s);
        }

        private Scheduled PopNext()
        {
            int best = 0;
            for (int i = 1; i < _queue.Count; i++)
                if (Earlier(_queue[i], _queue[best])) best = i;
            Scheduled s = _queue[best];
            _queue.RemoveAt(best);
            return s;
        }

        private static bool Earlier(Scheduled a, Scheduled b)
        {
            if (Math.Abs(a.time - b.time) > 1e-5f) return a.time < b.time;
            if (a.isImpact != b.isImpact) return a.isImpact; // landing rounds count before trigger pulls at the same instant
            if (a.tiebreak != b.tiebreak) return a.tiebreak < b.tiebreak;
            return a.seq < b.seq;
        }

        private void Cancel(TurnOrder o, SimUnit u, string why)
        {
            var ev = Add(ResolutionEventKind.OrderCancelled, u, o);
            ev.text = why;
        }

        private ResolutionEvent Add(ResolutionEventKind kind, SimUnit u, TurnOrder o)
        {
            var ev = new ResolutionEvent
            {
                seq = _eventSeq++,
                kind = kind,
                time = _now,
                unitId = u != null ? u.unitId : -1,
                orderId = o != null ? o.orderId : -1,
                playerId = o != null ? o.playerId : (u != null ? u.ownerPlayerId : -1),
                hex = u != null ? u.hex : default,
                hpAfter = u != null ? u.hp : 0
            };
            Events.Add(ev);
            return ev;
        }
    }

    /// <summary>Same altitude-layer rules as FactionCommand.Units.LayerCombatRules, on resolver snapshots.</summary>
    public static class SimCombatRules
    {
        public static bool CanAttack(SimUnit attacker, SimUnit target)
        {
            if (attacker == null || target == null || attacker == target) return false;
            if (!attacker.canFireWeapon) return false;
            if (attacker.teamId == target.teamId) return false;
            return CanPhysicallyReach(attacker, target);
        }

        /// <summary>Reachability check ignoring team so physical projectiles / friendly fire hit friend or foe along the ray.</summary>
        public static bool CanPhysicallyReach(SimUnit attacker, SimUnit target)
        {
            if (attacker == null || target == null || attacker == target) return false;
            if (!attacker.canFireWeapon) return false;
            if (attacker.layer == SimLayer.Subterranean && attacker.burrowed) return false;
            if (target.layer == SimLayer.Subterranean && target.burrowed) return false;
            bool antiOrbital = attacker.weaponSpecialty == (int)UnitTargetClass.Orbital;
            if (target.layer == SimLayer.Space && attacker.layer != SimLayer.Space && !antiOrbital) return false;
            return true;
        }
    }
}
