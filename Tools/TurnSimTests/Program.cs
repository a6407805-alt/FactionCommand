using System;
using System.Collections.Generic;
using System.Linq;
using FactionCommand.Turns;

// Plain assert-style tests for the turn resolver, ballistics and start-pick rules.
internal static class Program
{
    private static int _failures;

    private sealed class FlatPositioner : IHexPositioner
    {
        public SimVec3 PositionFor(SimUnit unit, HexKey hex, int layer)
        {
            float y = layer == SimLayer.Air ? 9f : layer == SimLayer.Space ? 17f : 0.9f;
            return new SimVec3(hex.q * 2f, y, hex.r * 2f);
        }
    }

    private static readonly FlatPositioner Pos = new FlatPositioner();
    private static readonly FlatTerrain Ground = new FlatTerrain(0f);

    private static int Main()
    {
        Run("Bullet drops more over longer range", BulletDrop);
        Run("Crosswind pushes rounds sideways; storms push harder", WindDrift);
        Run("Grenade outruns a sniper's second shot: conflict and redo with another unit", SniperGrenade);
        Run("Shooter killed first: conflict, then hold", ShooterKilledThenHold);
        Run("No unit left to take over: order just cancels", NoReplacementCancels);
        Run("Target moved away during movement step: conflict, retarget with same unit", TargetMovedRetarget);
        Run("Two units moving into one hex: second one redoes its move", MoveContested);
        Run("Redo budget runs out: further conflicts just cancel", RedoBudget);
        Run("Ground units can't hit orbit", OrbitRule);
        Run("Still-air aim assist lands on target with no wind", AimAssist);
        Run("Start picks too close must re-pick", StartPicks);
        Run("Vision radius: infantry 6, tank 1.5x, air 2x, orbit 5x, burrowed blind", VisionRadii);
        Run("Higher ground sees further", VisionHeight);
        Run("A ridge blocks a ground unit's line of sight but not an air unit's", VisionRidge);
        Run("Sonar hears burrowed units; eyes don't", VisionSonar);
        Run("Target nobody can see: TargetHidden conflict; a teammate's spotting lets the shot go", VisionInResolver);
        Run("Jet streams repeat across the map as lanes", JetLanes);
        Run("Bullets fired down a jet stream fly faster; not against it", JetBullets);
        Run("Aircraft moving with a jet stream get carried an extra hex", JetAircraft);
        Run("Tile resources come from terrain (forest wood, rock stone, rare gold, plains production)", TileResources);
        Run("Territory: HQ + finished buildings claim hexes; overlapping claims are contested", Territory);
        Run("Income: buildings work their resource tiles inside your territory", Income);
        Run("Placement rules: reach, terrain, enemy land, gold veins, cost", Placement);
        Run("Build order: builder walks next to the site and builds the same turn; one build per hex", BuildOrder);
        Console.WriteLine(_failures == 0 ? "ALL TESTS PASSED" : $"{_failures} FAILURE(S)");
        return _failures == 0 ? 0 : 1;
    }

    private static void Run(string name, Action test)
    {
        try { test(); Console.WriteLine("PASS  " + name); }
        catch (Exception ex) { _failures++; Console.WriteLine("FAIL  " + name + "\n      " + ex.Message); }
    }

    private static void Check(bool cond, string msg) { if (!cond) throw new Exception(msg); }

    // ------------------------------------------------------------------ fixtures
    private static WeaponBallistics Rifle() => new WeaponBallistics { label = "RIFLE", damage = 2, muzzleSpeed = 140f, drag = 0.08f, windupSeconds = 0.6f, maxRange = 85f, shotsPerTurn = 3 };
    private static WeaponBallistics SniperRifle() => new WeaponBallistics { label = "SNIPER", damage = 6, muzzleSpeed = 220f, drag = 0.05f, windupSeconds = 1.4f, maxRange = 150f, shotsPerTurn = 2 };
    private static WeaponBallistics Frag() => new WeaponBallistics { label = "FRAG", damage = 4, splashRadius = 2.2f, splashDamage = 4, muzzleSpeed = 12f, drag = 0.25f, windupSeconds = 0.8f, maxRange = 40f, shotsPerTurn = 3 };

    private static SimUnit Unit(int id, int team, int q, int r, WeaponBallistics w, int hp = 10, int layer = SimLayer.Ground, WeaponBallistics grenade = null, string name = null)
    {
        var u = new SimUnit { unitId = id, teamId = team, ownerPlayerId = team + 1, name = name ?? $"U{id}", layer = layer, hex = new HexKey(q, r), hp = hp, maxHp = hp, primary = w, grenade = grenade, hitRadius = 0.6f };
        u.position = Pos.PositionFor(u, u.hex, layer);
        return u;
    }

    private static int _oid = 1;
    private static TurnOrder ShootAt(SimUnit shooter, SimUnit target, BattleEnvironment env, TurnOrderKind kind = TurnOrderKind.Shoot)
    {
        WeaponBallistics w = kind == TurnOrderKind.Grenade ? shooter.grenade : shooter.primary;
        var o = new TurnOrder { orderId = _oid++, playerId = shooter.ownerPlayerId, unitId = shooter.unitId, kind = kind, intendedTargetUnitId = target.unitId, intendedTargetHex = target.hex, muzzleOffset = new SimVec3(0, 0.3f, 0) };
        SimVec3 origin = shooter.position + o.muzzleOffset;
        o.aimDirection = BallisticsSolver.SolveStillAirAim(origin, target.position, w, env);
        if (kind == TurnOrderKind.Grenade) o.launchSpeed = w.muzzleSpeed;
        return o;
    }

    private static PlayerTurnPlan Plan(int player, params TurnOrder[] orders)
        => new PlayerTurnPlan { playerId = player, teamId = player - 1, orders = orders.ToList() };

    // ------------------------------------------------------------------ tests
    private static void BulletDrop()
    {
        var env = new BattleEnvironment();
        var w = Rifle();
        var o = new SimVec3(0, 50, 0);
        BallisticResult near = BallisticsSolver.Fly(o, new SimVec3(0, 0, 1) * w.muzzleSpeed, w, env, null, -1, null, null);
        float hNear, hFar;
        BallisticsSolver.HeightAtHorizontalDistance(o, new SimVec3(0, 0, 1) * w.muzzleSpeed, w, env, 20f, out hNear);
        BallisticsSolver.HeightAtHorizontalDistance(o, new SimVec3(0, 0, 1) * w.muzzleSpeed, w, env, 80f, out hFar);
        Console.WriteLine($"      rifle drop at 20 m: {50 - hNear:0.00} m, at 80 m: {50 - hFar:0.00} m");
        Check(50 - hNear > 0.05f, "expected some drop at 20 m");
        Check((50 - hFar) > 4f * (50 - hNear), "drop should grow faster than distance");
        Check(near.flightSeconds > 0f, "flight time");
    }

    private static void WindDrift()
    {
        var w = Frag();
        var o = new SimVec3(0, 1.5f, 0);
        SimVec3 v = new SimVec3(0, 0.5f, 1).Normalized * w.muzzleSpeed;
        BallisticResult calm = BallisticsSolver.Fly(o, v, w, new BattleEnvironment(), null, -1, null, Ground);
        BallisticResult breeze = BallisticsSolver.Fly(o, v, w, new BattleEnvironment { windX = 10f }, null, -1, null, Ground);
        BallisticResult storm = BallisticsSolver.Fly(o, v, w, new BattleEnvironment { windX = 10f, weather = 2 }, null, -1, null, Ground);
        Console.WriteLine($"      grenade drift calm {calm.impactPoint.x:0.00} m, 10 m/s crosswind {breeze.impactPoint.x:0.00} m, same wind in sandstorm {storm.impactPoint.x:0.00} m");
        Check(Math.Abs(calm.impactPoint.x) < 0.01f, "no drift in still air");
        Check(breeze.impactPoint.x > 0.3f, "crosswind should push the grenade downwind (+x)");
        Check(storm.impactPoint.x > breeze.impactPoint.x, "sandstorm should push harder");
        Check(breeze.driftMetres > 0f, "drift reported to the right of aim");
    }

    private static void SniperGrenade()
    {
        var env = new BattleEnvironment();
        SimUnit sniper = Unit(1, 0, 0, 0, SniperRifle(), hp: 4, name: "Sniper");
        SimUnit spotter = Unit(2, 0, -2, 0, Rifle(), name: "Spotter");
        SimUnit grenadier = Unit(10, 1, 4, 0, Rifle(), hp: 10, grenade: Frag(), name: "Grenadier");
        SimUnit other = Unit(11, 1, 6, 1, Rifle(), name: "Other");
        var units = new List<SimUnit> { sniper, spotter, grenadier, other };

        // Sniper plans two shots at the grenadier; grenadier throws a grenade at the sniper.
        var p1 = Plan(1, ShootAt(sniper, grenadier, env), ShootAt(sniper, grenadier, env));
        var p2 = Plan(2, ShootAt(grenadier, sniper, env, TurnOrderKind.Grenade));
        var r = new SimultaneousTurnResolver(units, new[] { p1, p2 }, env, Ground, Pos, 42);
        ResolveStatus st = r.Run();
        Dump(r);
        Check(st == ResolveStatus.AwaitingRedo, "expected the sniper's second shot to be a conflict");
        Check(r.PendingConflict.playerId == 1, "conflict belongs to the sniper's player");
        Check(r.PendingConflict.reason == ConflictReason.ShooterDown || r.PendingConflict.reason == ConflictReason.ShooterHit, "sniper was hit by the grenade first");
        Check(r.Events.Count(e => e.kind == ResolutionEventKind.Fired && e.unitId == 1) == 1, "sniper's first shot fired before the grenade landed");
        Check(r.PendingConflict.eligibleUnitIds.Contains(2), "spotter can take over");
        Check(!r.PendingConflict.eligibleUnitIds.Contains(1), "hit sniper can't take over");

        // Redo: the spotter shoots the grenadier instead.
        r.GetUnit(10); // grenadier is still where it was
        TurnOrder redo = ShootAt(r.GetUnit(2), r.GetUnit(10), env);
        Check(r.SubmitRedo(r.PendingConflict.conflictId, redo, out string err), "redo rejected: " + err);
        st = r.Run();
        Dump(r);
        Check(st == ResolveStatus.Complete, "turn should complete after the redo");
        Check(r.Events.Any(e => e.kind == ResolutionEventKind.Fired && e.unitId == 2), "spotter fired");
        Check(r.RedosLeft(1) == SimultaneousTurnResolver.MaxRedosPerPlayerPerTurn - 1, "one redo used");
    }

    private static void ShooterKilledThenHold()
    {
        var env = new BattleEnvironment();
        SimUnit a = Unit(1, 0, 0, 0, SniperRifle(), hp: 2, name: "Slow");
        SimUnit b = Unit(10, 1, 5, 0, new WeaponBallistics { label = "PISTOL", damage = 5, muzzleSpeed = 120f, windupSeconds = 0.3f, maxRange = 60f, shotsPerTurn = 2 }, name: "Quick");
        SimUnit reserve = Unit(2, 0, -3, 0, Rifle(), name: "Reserve");
        var r = new SimultaneousTurnResolver(new[] { a, reserve, b }, new[] { Plan(1, ShootAt(a, b, env)), Plan(2, ShootAt(b, a, env)) }, env, Ground, Pos, 7);
        Check(r.Run() == ResolveStatus.AwaitingRedo, "expected conflict");
        Check(r.PendingConflict.reason == ConflictReason.ShooterDown, "slow shooter was killed first, got " + r.PendingConflict.reason);
        Check(r.Events.Any(e => e.kind == ResolutionEventKind.Killed && e.unitId == 1), "kill event");
        Check(r.SubmitRedo(r.PendingConflict.conflictId, null, out _), "hold accepted");
        Check(r.Run() == ResolveStatus.Complete, "completes");
        Check(!r.GetUnit(1).alive, "dead stays dead");
    }

    private static void TargetMovedRetarget()
    {
        var env = new BattleEnvironment();
        SimUnit shooter = Unit(1, 0, 0, 0, Rifle(), name: "Rifle");
        SimUnit runner = Unit(10, 1, 5, 0, Rifle(), name: "Runner");
        TurnOrder shot = ShootAt(shooter, runner, env);
        var move = new TurnOrder { orderId = _oid++, playerId = 2, unitId = 10, kind = TurnOrderKind.Move, path = new List<HexKey> { new HexKey(5, 1), new HexKey(5, 2) } };
        var r = new SimultaneousTurnResolver(new[] { shooter, runner }, new[] { Plan(1, shot), Plan(2, move) }, env, Ground, Pos, 3);
        Check(r.Run() == ResolveStatus.AwaitingRedo, "expected conflict");
        Check(r.PendingConflict.reason == ConflictReason.TargetMoved, "target moved");
        Check(r.PendingConflict.eligibleUnitIds.Contains(1), "same unit may retarget");
        TurnOrder retarget = ShootAt(r.GetUnit(1), r.GetUnit(10), env);
        Check(r.SubmitRedo(r.PendingConflict.conflictId, retarget, out string err), err);
        Check(r.Run() == ResolveStatus.Complete, "completes");
        Check(r.GetUnit(10).hp < 10, "retargeted shot hits the runner at its new hex");
    }

    private static void MoveContested()
    {
        var env = new BattleEnvironment();
        SimUnit a = Unit(1, 0, 0, 0, Rifle(), name: "A");
        SimUnit b = Unit(10, 1, 4, 0, Rifle(), name: "B");
        var ma = new TurnOrder { orderId = _oid++, unitId = 1, kind = TurnOrderKind.Move, path = new List<HexKey> { new HexKey(1, 0), new HexKey(2, 0) } };
        var mb = new TurnOrder { orderId = _oid++, unitId = 10, kind = TurnOrderKind.Move, path = new List<HexKey> { new HexKey(3, 0), new HexKey(2, 0), new HexKey(2, 0) } };
        var r = new SimultaneousTurnResolver(new[] { a, b }, new[] { Plan(1, ma), Plan(2, mb) }, env, Ground, Pos, 5);
        Check(r.Run() == ResolveStatus.AwaitingRedo, "expected a move conflict");
        Check(r.PendingConflict.movementRedo && r.PendingConflict.unitId == 10, "longer path loses");
        var alt = new TurnOrder { unitId = 10, kind = TurnOrderKind.Move, path = new List<HexKey> { new HexKey(3, 1) } };
        Check(r.SubmitRedo(r.PendingConflict.conflictId, alt, out string err), err);
        Check(r.Run() == ResolveStatus.Complete, "completes");
        Check(r.GetUnit(10).hex == new HexKey(3, 1) && r.GetUnit(1).hex == new HexKey(2, 0), "final hexes");
    }

    private static void NoReplacementCancels()
    {
        var env = new BattleEnvironment();
        SimUnit a = Unit(1, 0, 0, 0, SniperRifle(), hp: 2, name: "Lone");
        SimUnit b = Unit(10, 1, 5, 0, new WeaponBallistics { label = "PISTOL", damage = 5, muzzleSpeed = 120f, windupSeconds = 0.3f, maxRange = 60f, shotsPerTurn = 2 }, name: "Quick");
        var r = new SimultaneousTurnResolver(new[] { a, b }, new[] { Plan(1, ShootAt(a, b, env)), Plan(2, ShootAt(b, a, env)) }, env, Ground, Pos, 7);
        Check(r.Run() == ResolveStatus.Complete, "no unit can take over, so no redo prompt");
        Check(r.Events.Any(e => e.kind == ResolutionEventKind.OrderCancelled && e.unitId == 1), "order cancelled");
    }

    private static void RedoBudget()
    {
        var env = new BattleEnvironment();
        SimUnit t = Unit(10, 1, 6, 0, Rifle(), name: "Target");
        var mv = new TurnOrder { orderId = _oid++, unitId = 10, kind = TurnOrderKind.Move, path = new List<HexKey> { new HexKey(6, 3) } };
        var shooters = new List<SimUnit>();
        var orders = new List<TurnOrder>();
        for (int i = 0; i < 4; i++) { var s = Unit(1 + i, 0, 0, i * 2, Rifle()); shooters.Add(s); orders.Add(ShootAt(s, t, env)); }
        var units = new List<SimUnit>(shooters) { t };
        var r = new SimultaneousTurnResolver(units, new[] { Plan(1, orders.ToArray()), Plan(2, mv) }, env, Ground, Pos, 9);
        int conflicts = 0;
        while (r.Run() == ResolveStatus.AwaitingRedo) { conflicts++; r.SubmitRedo(r.PendingConflict.conflictId, null, out _); }
        int cancelled = r.Events.Count(e => e.kind == ResolutionEventKind.OrderCancelled);
        Console.WriteLine($"      {conflicts} redo prompts, {cancelled} orders cancelled");
        Check(conflicts == SimultaneousTurnResolver.MaxRedosPerPlayerPerTurn, "only the allowed number of redo prompts");
        Check(cancelled == 4 - conflicts, "rest cancelled");
    }

    private static void OrbitRule()
    {
        var env = new BattleEnvironment();
        SimUnit g = Unit(1, 0, 0, 0, Rifle());
        SimUnit orbit = Unit(10, 1, 0, 0, Rifle(), layer: SimLayer.Space);
        Check(!SimCombatRules.CanAttack(g, orbit), "ground can't hit orbit");
        Check(SimCombatRules.CanAttack(orbit, g), "orbit can hit ground");
    }

    private static void AimAssist()
    {
        var env = new BattleEnvironment();
        var w = Rifle();
        var origin = new SimVec3(0, 1, 0);
        var target = new SimVec3(0, 1, 70);
        SimVec3 dir = BallisticsSolver.SolveStillAirAim(origin, target, w, env);
        BallisticsSolver.HeightAtHorizontalDistance(origin, dir * w.muzzleSpeed, w, env, 70f, out float y);
        Console.WriteLine($"      aim-assisted height error at 70 m: {y - 1f:0.000} m");
        Check(Math.Abs(y - 1f) < 0.1f, "aim assist should land within 10 cm");
        Check(dir.y > 0f, "aims slightly up to beat drop");
    }

    private static void StartPicks()
    {
        var picks = new List<StartPick>
        {
            new StartPick { playerId = 1, hex = new HexKey(0, 0) },
            new StartPick { playerId = 2, hex = new HexKey(3, 0) },
            new StartPick { playerId = 3, hex = new HexKey(20, 0) }
        };
        List<int> repick = StartLocationRules.FindRepicks(picks, 8);
        Check(repick.Contains(1) && repick.Contains(2) && !repick.Contains(3), "players 1 and 2 re-pick");
        picks[0].hex = new HexKey(-10, 0);
        picks[2].locked = true;
        picks[1].hex = new HexKey(15, 0); // too close to locked player 3 only
        repick = StartLocationRules.FindRepicks(picks, 8);
        Check(repick.Count == 1 && repick[0] == 2, "only the new pick next to a locked one re-picks");
    }

    private static JetStreamField EastStream(float strength = 0.6f)
        => new JetStreamField { enabled = true, dirX = 1f, dirZ = 0f, period = 20f, phase = 0f, halfWidth = 3f, speed = 15f, strength01 = strength };

    private static void JetLanes()
    {
        var f = EastStream();
        Check(f.Contains(0f, 0f) && f.Contains(50f, 2f), "lane through z=0 everywhere along x");
        Check(!f.Contains(0f, 10f), "between lanes is still air");
        Check(f.Contains(-7f, 20.5f) && f.Contains(3f, -39f), "lanes repeat every period");
        Check(f.WindAt(new SimVec3(0, 5, 0)).x > 14f && f.WindAt(new SimVec3(0, 5, 10)).SqrLength == 0f, "wind only inside lanes");
    }

    private static void JetBullets()
    {
        var env = new BattleEnvironment { jetStream = EastStream() };
        var w = Rifle();
        var o = new SimVec3(0, 5, 0);
        BallisticResult with = BallisticsSolver.Fly(o, new SimVec3(1, 0, 0) * w.muzzleSpeed, w, env, null, -1, null, null);
        BallisticResult against = BallisticsSolver.Fly(o, new SimVec3(-1, 0, 0) * w.muzzleSpeed, w, env, null, -1, null, null);
        BallisticResult outside = BallisticsSolver.Fly(new SimVec3(0, 5, 10), new SimVec3(1, 0, 0) * w.muzzleSpeed, w, env, null, -1, null, null);
        float hWith, hOut;
        BallisticsSolver.HeightAtHorizontalDistance(o, new SimVec3(1, 0, 0) * w.muzzleSpeed, w, env, 80f, out hWith);
        BallisticsSolver.HeightAtHorizontalDistance(new SimVec3(0, 5, 10), new SimVec3(1, 0, 0) * w.muzzleSpeed, w, env, 80f, out hOut);
        Console.WriteLine($"      launch boost with stream x{with.launchMultiplier:0.00}, against x{against.launchMultiplier:0.00}; drop at 80 m with stream {5 - hWith:0.00} m vs still air {5 - hOut:0.00} m");
        Check(with.launchMultiplier > 1.15f, "downstream round leaves faster");
        Check(Math.Abs(against.launchMultiplier - 1f) < 1e-4f, "no boost against the stream");
        Check(Math.Abs(outside.launchMultiplier - 1f) < 1e-4f, "no boost outside a lane");
        Check(5 - hWith < 5 - hOut, "faster round drops less over the same distance");
    }

    private static void JetAircraft()
    {
        var env = new BattleEnvironment { jetStream = new JetStreamField { enabled = true, dirX = 1f, dirZ = 0f, period = 40f, halfWidth = 3f, speed = 15f, strength01 = 0.5f } };
        SimUnit jet = Unit(1, 0, 0, 0, Rifle(), layer: SimLayer.Air, name: "Gunship");
        SimUnit tank = Unit(2, 0, 0, 3, Rifle(), name: "Tank");
        SimUnit enemy = Unit(10, 1, 20, 10, Rifle());
        var mJet = new TurnOrder { orderId = _oid++, unitId = 1, kind = TurnOrderKind.Move, path = new List<HexKey> { new HexKey(1, 0), new HexKey(2, 0) } };
        var mAcross = new TurnOrder { orderId = _oid++, unitId = 2, kind = TurnOrderKind.Move, path = new List<HexKey> { new HexKey(1, 3), new HexKey(2, 3) } };
        var r = new SimultaneousTurnResolver(new[] { jet, tank, enemy }, new[] { Plan(1, mJet, mAcross) }, env, Ground, Pos, 1);
        Check(r.Run() == ResolveStatus.Complete, "completes");
        Console.WriteLine($"      gunship planned (2,0), ended {r.GetUnit(1).hex}; ground tank ended {r.GetUnit(2).hex}");
        Check(r.GetUnit(1).hex == new HexKey(3, 0), "gunship carried one hex downstream");
        Check(r.GetUnit(2).hex == new HexKey(2, 3), "ground units aren't carried");
        Check(r.Events.Any(e => e.kind == ResolutionEventKind.Moved && e.unitId == 1 && e.amount == 1), "move event reports the carry");

        // Flying against the stream: no carry.
        SimUnit jet2 = Unit(3, 0, 5, 0, Rifle(), layer: SimLayer.Air);
        var back = new TurnOrder { orderId = _oid++, unitId = 3, kind = TurnOrderKind.Move, path = new List<HexKey> { new HexKey(4, 0) } };
        var r2 = new SimultaneousTurnResolver(new[] { jet2, enemy }, new[] { Plan(1, back) }, env, Ground, Pos, 1);
        r2.Run();
        Check(r2.GetUnit(3).hex == new HexKey(4, 0), "no carry flying upstream");
    }

    private static void Dump(SimultaneousTurnResolver r)
    {
        foreach (var e in r.Events)
            Console.WriteLine($"      t={e.time:0.00}s {e.kind,-14} unit {e.unitId,3} {e.text}");
        Console.WriteLine("      --");
    }

    // ------------------------------------------------------------------ vision (fog of war rework)
    private static VisionUnit Eye(int id, int team, int q, int r, int unitClass = 0, int layer = SimLayer.Ground, bool burrowed = false)
        => new VisionUnit { unitId = id, teamId = team, unitClass = unitClass, layer = layer, burrowed = burrowed, hex = new HexKey(q, r), alive = true };

    private static void VisionRadii()
    {
        var map = new FlatVisionMap();
        Check(VisionRules.Radius(Eye(1, 0, 0, 0, unitClass: 0), map) == 6, "infantry should see 6");
        Check(VisionRules.Radius(Eye(1, 0, 0, 0, unitClass: 1), map) == 9, "tank should see 9 (1.5x)");
        Check(VisionRules.Radius(Eye(1, 0, 0, 0, unitClass: 3, layer: SimLayer.Air), map) == 12, "air should see 12 (2x)");
        Check(VisionRules.Radius(Eye(1, 0, 0, 0, unitClass: 4, layer: SimLayer.Space), map) == 30, "orbit should see 30 (5x)");
        Check(VisionRules.Radius(Eye(1, 0, 0, 0, unitClass: 0, layer: SimLayer.Space), map) == 30, "a lifter in orbit sees like orbit");
        Check(VisionRules.Radius(Eye(1, 0, 0, 0, unitClass: 6, layer: SimLayer.Subterranean, burrowed: true), map) == 0, "burrowed should be blind");
        Check(VisionRules.VisibleHexes(Eye(1, 0, 0, 0, unitClass: 6, layer: SimLayer.Subterranean, burrowed: true), map).Count == 0, "burrowed sees no hexes");
        Check(VisionRules.Radius(Eye(1, 0, 0, 0, unitClass: 6, layer: SimLayer.Subterranean, burrowed: false), map) == 6, "surfaced mole sees like infantry");
        map.WeatherPenalty = 2;
        Check(VisionRules.Radius(Eye(1, 0, 0, 0, unitClass: 0), map) == 4, "weather cuts infantry to 4");
        Check(VisionRules.Radius(Eye(1, 0, 0, 0, unitClass: 4, layer: SimLayer.Space), map) == 30, "orbit ignores weather");
    }

    private static void VisionHeight()
    {
        var map = new FlatVisionMap();
        map.Elevation[new HexKey(0, 0)] = 6;
        Check(VisionRules.Radius(Eye(1, 0, 0, 0), map) == 9, "infantry on Lv 6 should see 6 + 3");
        Check(VisionRules.Radius(Eye(1, 0, 0, 0, unitClass: 3, layer: SimLayer.Air), map) == 12, "air gets no extra from the ground under it");
    }

    private static void VisionRidge()
    {
        var map = new FlatVisionMap();
        map.Elevation[new HexKey(2, 0)] = 3; // ridge between viewer at (0,0) and target at (4,0)
        var target = new HexKey(4, 0);
        Check(!VisionRules.HasLineOfSight(new HexKey(0, 0), target, map), "ridge should block ground sight");
        Check(!VisionRules.VisibleHexes(Eye(1, 0, 0, 0), map).Contains(target), "hex behind ridge should stay fogged");
        Check(VisionRules.VisibleHexes(Eye(1, 0, 0, 0), map).Contains(new HexKey(2, 0)), "the ridge itself is visible");
        Check(VisionRules.VisibleHexes(Eye(2, 0, 0, 0, unitClass: 3, layer: SimLayer.Air), map).Contains(target), "air looks over the ridge");
        map.Elevation[new HexKey(0, 0)] = 5; // climb above the ridge
        Check(VisionRules.HasLineOfSight(new HexKey(0, 0), target, map), "from higher ground the ridge no longer blocks");
        var forest = new FlatVisionMap();
        forest.Blocks[new HexKey(2, 0)] = 2;
        Check(!VisionRules.HasLineOfSight(new HexKey(0, 0), target, forest), "a building blocks sight on flat ground");
        var wall = new FlatVisionMap();
        wall.Elevation[new HexKey(1, 0)] = 9;
        Check(VisionRules.VisibleHexes(Eye(3, 0, 0, 0), wall).Contains(new HexKey(2, 0)), "hexes within 2 are always visible, even behind a cliff");
    }

    private static void VisionSonar()
    {
        var map = new FlatVisionMap();
        VisionUnit mole = Eye(1, 0, 0, 0, unitClass: 6, layer: SimLayer.Subterranean, burrowed: true);
        VisionUnit enemyMole = Eye(2, 1, 5, 0, unitClass: 6, layer: SimLayer.Subterranean, burrowed: true);
        VisionUnit farMole = Eye(3, 1, 9, 0, unitClass: 6, layer: SimLayer.Subterranean, burrowed: true);
        VisionUnit tank = Eye(4, 1, 2, 0, unitClass: 1);
        VisionUnit scout = Eye(5, 0, 4, 0, unitClass: 0);
        Check(VisionRules.UnitDetects(mole, enemyMole, map), "sonar should hear a burrowed unit 5 hexes away");
        Check(!VisionRules.UnitDetects(mole, farMole, map), "sonar range is 6");
        Check(!VisionRules.UnitDetects(mole, tank, map), "burrowed unit can't see surface units");
        Check(!VisionRules.UnitDetects(scout, enemyMole, map), "eyes can't find a burrowed unit");
    }

    private static void VisionInResolver()
    {
        var env = new BattleEnvironment();
        var map = new FlatVisionMap();
        // Sniper at (0,0), target at (8,0): beyond the sniper's own 6-hex sight.
        SimUnit sniper = Unit(1, 0, 0, 0, SniperRifle(), name: "Sniper");
        SimUnit target = Unit(10, 1, 8, 0, Rifle(), name: "Target");
        var r = new SimultaneousTurnResolver(new[] { sniper, target }, new[] { Plan(1, ShootAt(sniper, target, env)) }, env, Ground, Pos, 7) { Vision = map };
        Check(r.Run() == ResolveStatus.AwaitingRedo, "unseen target should raise a conflict");
        Check(r.PendingConflict.reason == ConflictReason.TargetHidden, "reason should be TargetHidden, got " + r.PendingConflict.reason);

        // Same shot with a spotter standing next to the target: team vision lets it fire.
        SimUnit spotter = Unit(2, 0, 6, 0, Rifle(), name: "Spotter");
        var r2 = new SimultaneousTurnResolver(new[] { sniper, spotter, target }, new[] { Plan(1, ShootAt(sniper, target, env)) }, env, Ground, Pos, 7) { Vision = map };
        Check(r2.Run() == ResolveStatus.Complete, "spotted target should resolve without conflict");
        Check(r2.Events.Any(e => e.kind == ResolutionEventKind.Fired), "sniper should fire");
    }

    // ------------------------------------------------------------------ base building
    private static void TileResources()
    {
        Check(BaseBuildingRules.ResourceForTerrain(2, true, 0.5f) == ResourceKind.Wood, "forest tile gives wood");
        Check(BaseBuildingRules.ResourceForTerrain(4, false, 0.5f) == ResourceKind.Stone, "highland gives stone");
        Check(BaseBuildingRules.ResourceForTerrain(4, false, 0.01f) == ResourceKind.Gold, "low roll on rock is a gold vein");
        Check(BaseBuildingRules.ResourceForTerrain(2, false, 0.01f) == ResourceKind.Production, "grass is production, never gold");
        Check(BaseBuildingRules.ResourceForTerrain(0, false, 0.5f) == ResourceKind.None, "water yields nothing");
    }

    private static void Territory()
    {
        var hqs = new List<(int, HexKey)> { (0, new HexKey(0, 0)), (1, new HexKey(6, 0)) };
        var t = BaseBuildingRules.ComputeTerritory(hqs, null);
        Check(!t.ContainsKey(new HexKey(3, 0)), "(3,0) is 3 hexes from both HQs: contested, nobody owns it");
        Check(t[new HexKey(2, 0)] == 0 && t[new HexKey(4, 0)] == 1, "each side owns its own half");
        var outpost = new PlacedBuilding { teamId = 0, type = BaseBuildingType.Outpost, hex = new HexKey(-3, 0), turnsLeft = 0 };
        var unfinished = new PlacedBuilding { teamId = 0, type = BaseBuildingType.Outpost, hex = new HexKey(0, -6), turnsLeft = 2 };
        t = BaseBuildingRules.ComputeTerritory(hqs, new[] { outpost, unfinished });
        Check(t.TryGetValue(new HexKey(-7, 0), out int o7) && o7 == 0, "a finished outpost claims 4 rings out");
        Check(!t.ContainsKey(new HexKey(0, -6)), "an unfinished building claims nothing yet");
    }

    private static void Income()
    {
        var hqs = new List<(int, HexKey)> { (0, new HexKey(0, 0)) };
        var camp = new PlacedBuilding { teamId = 0, type = BaseBuildingType.LumberCamp, hex = new HexKey(1, 0), turnsLeft = 0 };
        var building = new PlacedBuilding { teamId = 0, type = BaseBuildingType.Quarry, hex = new HexKey(-1, 0), turnsLeft = 2 };
        var list = new List<PlacedBuilding> { camp, building };
        var terr = BaseBuildingRules.ComputeTerritory(hqs, list);
        // Forest on (2,0) and (3,0): (2,0) is in our territory, (3,0) is in camp's work radius and inside the camp's own territory too.
        Func<HexKey, ResourceKind> res = h => (h == new HexKey(2, 0) || h == new HexKey(3, 0)) ? ResourceKind.Wood : ResourceKind.Production;
        ResourceIncome inc = BaseBuildingRules.ComputeIncome(0, list, terr, res);
        Check(inc.wood == 2 + 2, "lumber camp: flat 2 + 2 forest tiles, got " + inc.wood);
        Check(inc.stone == 0, "an unfinished quarry yields nothing");
        Check(inc.production == 0, "no workshop, no production");
        var finished = BaseBuildingRules.AdvanceConstruction(list);
        Check(finished.Count == 0 && building.turnsLeft == 1, "quarry needs one more turn");
        finished = BaseBuildingRules.AdvanceConstruction(list);
        Check(finished.Count == 1 && finished[0] == building, "quarry finishes");
    }

    private static void Placement()
    {
        var terr = new Dictionary<HexKey, int> { { new HexKey(0, 0), 0 }, { new HexKey(1, 0), 1 } };
        var stock = BaseBuildingRules.StartingStock;
        var none = new List<PlacedBuilding>();
        Check(BaseBuildingRules.CanPlace(0, BaseBuildingType.LumberCamp, new HexKey(0, 0), new HexKey(0, 1), stock, true, ResourceKind.Wood, none, terr, out _), "next to the builder, own land: ok");
        Check(!BaseBuildingRules.CanPlace(0, BaseBuildingType.LumberCamp, new HexKey(0, 3), new HexKey(0, 0), stock, true, ResourceKind.Wood, none, terr, out _), "too far");
        Check(!BaseBuildingRules.CanPlace(0, BaseBuildingType.LumberCamp, new HexKey(1, 0), new HexKey(0, 0), stock, true, ResourceKind.Wood, none, terr, out _), "enemy land");
        Check(!BaseBuildingRules.CanPlace(0, BaseBuildingType.GoldMine, new HexKey(0, 0), new HexKey(0, 0), stock, true, ResourceKind.Stone, none, terr, out _), "gold mine off a vein");
        Check(!BaseBuildingRules.CanPlace(0, BaseBuildingType.Workshop, new HexKey(0, 0), new HexKey(0, 0), stock, false, ResourceKind.Production, none, terr, out _), "unbuildable terrain");
        Check(!BaseBuildingRules.CanPlace(0, BaseBuildingType.Barracks, new HexKey(0, 0), new HexKey(0, 0), new ResourceStock(10, 10, 0), true, ResourceKind.Production, none, terr, out _), "can't afford");
    }

    private static void BuildOrder()
    {
        var env = new BattleEnvironment();
        SimUnit builder = Unit(1, 0, 0, 0, Rifle(), name: "Builder");
        SimUnit builder2 = Unit(2, 0, 5, 0, Rifle(), name: "Builder2");
        var move = new TurnOrder { orderId = _oid++, playerId = 1, unitId = 1, kind = TurnOrderKind.Move, path = new List<HexKey> { new HexKey(1, 0), new HexKey(2, 0) } };
        var build = new TurnOrder { orderId = _oid++, playerId = 1, unitId = 1, kind = TurnOrderKind.Build, buildingType = (int)BaseBuildingType.Quarry, buildSite = new HexKey(3, 0) };
        var build2 = new TurnOrder { orderId = _oid++, playerId = 1, unitId = 2, kind = TurnOrderKind.Build, buildingType = (int)BaseBuildingType.LumberCamp, buildSite = new HexKey(4, 0) };
        SimUnit builder3 = Unit(3, 0, 0, 4, Rifle(), name: "Builder3");
        var far = new TurnOrder { orderId = _oid++, playerId = 1, unitId = 3, kind = TurnOrderKind.Build, buildingType = (int)BaseBuildingType.Workshop, buildSite = new HexKey(9, 0) };
        var r = new SimultaneousTurnResolver(new[] { builder, builder2, builder3 }, new[] { Plan(1, move, build, build2, far) }, env, Ground, Pos, 3);
        Check(r.Run() == ResolveStatus.Complete, "build turn resolves");
        var starts = r.Events.Where(e => e.kind == ResolutionEventKind.BuildStarted).ToList();
        Check(starts.Count == 2, "two builds start, got " + starts.Count);
        Check(starts.Any(e => e.hex == new HexKey(3, 0) && e.intValue == (int)BaseBuildingType.Quarry), "builder walked to (2,0) then built at (3,0)");
        Check(r.Events.Any(e => e.kind == ResolutionEventKind.OrderCancelled && e.orderId == far.orderId), "out-of-reach build cancels");
        var same = new TurnOrder { orderId = _oid++, playerId = 1, unitId = 2, kind = TurnOrderKind.Build, buildingType = (int)BaseBuildingType.Workshop, buildSite = new HexKey(4, 1) };
        var same2 = new TurnOrder { orderId = _oid++, playerId = 1, unitId = 1, kind = TurnOrderKind.Build, buildingType = (int)BaseBuildingType.Outpost, buildSite = new HexKey(4, 1) };
        SimUnit b1 = Unit(1, 0, 4, 0, Rifle()); SimUnit b2 = Unit(2, 0, 5, 1, Rifle());
        var r2 = new SimultaneousTurnResolver(new[] { b1, b2 }, new[] { Plan(1, same, same2) }, env, Ground, Pos, 3);
        r2.Run();
        Check(r2.Events.Count(e => e.kind == ResolutionEventKind.BuildStarted) == 1, "only one build per hex per turn");
    }
}
