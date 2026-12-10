using System;
using System.Collections.Generic;
using System.Linq;
using FactionCommand.Turns;

// Plain assert-style tests for the turn resolver, ballistics and start-pick rules.
internal static class Program
{
    private static int _failures;

    private sealed class FlatPositioner : IHexPositioner, IHexCoordinateLookup
    {
        public SimVec3 PositionFor(SimUnit unit, HexKey hex, int layer)
        {
            float y = layer == SimLayer.Air ? 9f : layer == SimLayer.Space ? 17f : 0.9f;
            return new SimVec3(hex.q * 2f, y, hex.r * 2f);
        }

        public HexKey HexAt(SimVec3 pos)
            => new HexKey((int)Math.Round(pos.x * 0.5f), (int)Math.Round(pos.z * 0.5f));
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
        Run("Roster catalog: all 7 branches present, Logistics Bay unarmed, cut underground omitted", RosterGroupingAndLogistics);
        Run("Terrain extractors, 4-tier house pop cap, 5-tier Command Center & 15 turrets", BuildingsHousesAndCommandCenter);
        Run("Universal bonus-damage table favors specialty and never locks out targets", UniversalDamageTable);
        Run("Friendly fire applies to direct-fire rifles and tank shells", DirectFireFriendlyFire);
        Run("Direct-fire missed/scattered shots overshoot to units behind the target", DirectFireOvershoot);
        Run("Two-roll dice accuracy tightens with veterancy and widens on move/suppression", TwoRollAccuracyAndScatter);
        Run("Grenade dead-thrower timing drops live grenade at death hex + 1-hex blast falloff", GrenadeTimingAndHexFalloff);
        Run("Veterancy 3 ranks: cost-scaled thresholds, no rank farming, Rank-3 perks", VeterancyProgressionAndPerks);
        Run("Fog-limited replay filter & end-of-turn combat log hide unseen enemy actions", ReplayAndCombatLogFiltering);
        Run("Orbital fuel burn, Airfield refuel, permanent satellite & Space Station crash countdown", OrbitalFuelAndStationCrash);
        Run("Roads network: Builder & Road-Layer build/upgrade, speed bonus, raid & blast damage", RoadsNetworkRulesTest);
        Run("Population cap split: 250 total, 200 Combat/Support, 50 Logistics/Eng, 10 Builder cap", SplitPopCapTest);
        Run("Fixed map bounds & impassable border wall stop projectiles and clip vision", MapBoundsAndWallTest);
        Run("River network traces downhill deterministically, merges tributaries, fords & Bridges", RiverNetworkAndBridgeTest);
        Run("Full 38-biome rule table (resources, movement, cover, hazards)", FullBiomeRulesTest);
        Run("Jet stream directional speed dot product (2x aligned, -0.5 perp, -1 opposed)", JetStreamDirectionalSpeedTest);
        Run("Nine fixed-size oval weather fronts drift with wind & enforce biome/hazard rules", NineWeatherFrontsTest);
        Run("Civilization-style unit walkthrough (Hold per turn, Skip cycles back, Order marks acted)", UnitWalkthroughStateTest);
        Run("Horizon fog margin & parallel jet-stream invariance (Part C2 & D3)", HorizonMarginAndParallelJetTest);
        Run("Natural overland path network generates deterministic connected trails with movement bonus", NaturalPathNetworkTest);
        Run("Multi-tile hydrological rivers widen downstream to 2-3 hexes with flat cross-sections", MultiTileWideRiverTest);
        Run("Natural disasters spawn randomly across map and never on armies or bases", DisasterSpawnSafeRandomTest);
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

    // ------------------------------------------------------------------ v0.1.21 Design Spec Tests
    private static void RosterGroupingAndLogistics()
    {
        Check(RosterCatalogRules.UnitsForBuilding(BaseBuildingType.Barracks).Count == 6, "6 Barracks infantry");
        Check(RosterCatalogRules.UnitsForBuilding(BaseBuildingType.VehicleFactory).Count == 13, "13 Vehicle Factory units");
        Check(RosterCatalogRules.UnitsForBuilding(BaseBuildingType.Airfield).Count == 10, "10 Airfield units");
        Check(RosterCatalogRules.UnitsForBuilding(BaseBuildingType.Shipyard).Count == 7, "7 Shipyard ships");
        Check(RosterCatalogRules.UnitsForBuilding(BaseBuildingType.OrbitalBay).Count == 6, "6 Orbital Bay units");
        var logistics = RosterCatalogRules.UnitsForBuilding(BaseBuildingType.LogisticsBay);
        Check(logistics.Count == 13, "13 Logistics Bay unarmed haulers");
        Check(logistics.All(u => !u.canFireWeapon), "ALL Logistics Bay units must have canFireWeapon = false");
        Check(RosterCatalogRules.UnitsForBuilding(BaseBuildingType.SupportBay).Count == 8, "8 Support Bay units");
        Check(RosterCatalogRules.All.All(u => !u.id.Contains("sapper") && !u.id.Contains("tunnel_guard")), "cut underground roles omitted");
    }

    private static void BuildingsHousesAndCommandCenter()
    {
        var terr = new Dictionary<HexKey, int> { { new HexKey(0, 0), 0 } };
        var stock = new ResourceStock(1000, 1000, 1000);
        var list = new List<PlacedBuilding>();

        Check(!BaseBuildingRules.CanPlace(0, BaseBuildingType.LumberCamp, new HexKey(0, 0), new HexKey(0, 0), stock, true, ResourceKind.Production, list, terr, false, out _), "Lumber Mill gated to Wood");
        Check(BaseBuildingRules.CanPlace(0, BaseBuildingType.LumberCamp, new HexKey(0, 0), new HexKey(0, 0), stock, true, ResourceKind.Wood, list, terr, false, out _), "Lumber Mill allowed on Wood");
        Check(!BaseBuildingRules.CanPlace(0, BaseBuildingType.FieldWall, new HexKey(0, 0), new HexKey(0, 0), stock, true, ResourceKind.Production, list, terr, false, out _), "Builder cannot place Engineer defense");
        Check(BaseBuildingRules.CanPlace(0, BaseBuildingType.FieldWall, new HexKey(0, 0), new HexKey(0, 0), stock, true, ResourceKind.Production, list, terr, true, out _), "Combat Engineer places defense");

        // 4-tier house upgrade & pop cap progression
        int basePop = BaseBuildingRules.ComputePopCap(0, list);
        list.Add(new PlacedBuilding { teamId = 0, type = BaseBuildingType.HouseTent, hex = new HexKey(1, 0), turnsLeft = 0 });
        int p1 = BaseBuildingRules.ComputePopCap(0, list);
        Check(BaseBuildingRules.CanPlace(0, BaseBuildingType.HouseBasic, new HexKey(1, 0), new HexKey(0, 0), stock, true, ResourceKind.Production, list, terr, false, out _), "Tent upgrades to Basic");
        list[0].type = BaseBuildingType.HouseSkyscraper;
        int p4 = BaseBuildingRules.ComputePopCap(0, list);
        Check(p1 > basePop && p4 > p1, $"House pop cap scales up cleanly ({basePop} -> {p1} -> {p4})");

        // 5-tier Command Center & corner turrets
        var cc = new CommandCenterState { teamId = 0 };
        for (int t = 2; t <= 5; t++) Check(cc.TryUpgrade(ref stock, BalanceTuning.Default, out _), $"upgrade HQ to T{t}");
        Check(cc.tier == 5 && !cc.TryUpgrade(ref stock, BalanceTuning.Default, out _), "caps at Tier 5");
        cc.SetCornerTurret(2, UnitTargetClass.Orbital);
        Check(cc.cornerTurrets[2] == UnitTargetClass.Orbital, "corner turret customizable");
        Check(BaseBuildingRules.AllSpecs.Count(s => s.category == BuildingCategory.Turret) == 15, "all 15 standard turrets present");
    }

    private static void UniversalDamageTable()
    {
        float same = CombatBalanceRules.DamageMultiplier(UnitTargetClass.Armor, UnitTargetClass.Armor);
        float mismatch = CombatBalanceRules.DamageMultiplier(UnitTargetClass.Infantry, UnitTargetClass.Armor);
        Check(same > 1.2f, "specialty match grants bonus multiplier");
        Check(mismatch > 0f && mismatch < 1.0f, "mismatch reduces damage but never locks out (never 0)");
        Check(CombatBalanceRules.ApplyDamageMultiplier(5, UnitTargetClass.Infantry, UnitTargetClass.Orbital) >= 1, "at least 1 damage dealt");
    }

    private static void DirectFireFriendlyFire()
    {
        var env = new BattleEnvironment();
        SimUnit shooter = Unit(1, 0, 0, 0, Rifle(), name: "Rifleman");
        SimUnit ally = Unit(2, 0, 2, 0, Rifle(), name: "UnluckyAlly");
        SimUnit enemy = Unit(10, 1, 4, 0, Rifle(), name: "Enemy");
        var order = ShootAt(shooter, enemy, env);
        var r = new SimultaneousTurnResolver(new[] { shooter, ally, enemy }, new[] { Plan(1, order) }, env, Ground, Pos, 42);
        r.Run();
        Check(r.GetUnit(2).hp < 10 && r.GetUnit(10).hp == 10, "ally blocking the line of fire gets hit by friendly fire");
    }

    private static void DirectFireOvershoot()
    {
        var env = new BattleEnvironment();
        SimUnit shooter = Unit(1, 0, 0, 0, Rifle(), name: "Shooter");
        SimUnit front = Unit(10, 1, 2, 0, Rifle(), name: "Front"); front.hitRadius = 0.35f;
        SimUnit behind = Unit(11, 1, 4, 0, Rifle(), name: "Behind");
        behind.position = new SimVec3(behind.position.x, behind.position.y, 1.0f); // line passes z=0.50 at Front (missing 0.35f radius) -> hits Behind!
        SimVec3 overAim = BallisticsSolver.SolveStillAirAim(shooter.position + new SimVec3(0f, 0.3f, 0f), behind.position, shooter.primary, env);
        var order = new TurnOrder { orderId = _oid++, playerId = 1, unitId = 1, kind = TurnOrderKind.Shoot, muzzleOffset = new SimVec3(0f, 0.3f, 0f), aimDirection = overAim };
        var r = new SimultaneousTurnResolver(new[] { shooter, front, behind }, new[] { Plan(1, order) }, env, Ground, Pos, 11) { FriendlyFireOnAllWeapons = true };
        r.Run();
        Check(r.GetUnit(10).hp == 10 && r.GetUnit(11).hp < 10, $"direct-fire shot past front unit continues along ray and hits unit behind (front={r.GetUnit(10).hp}, behind={r.GetUnit(11).hp})");
    }

    private static void TwoRollAccuracyAndScatter()
    {
        var rookie = Unit(1, 0, 0, 0, Rifle()); rookie.veterancyRank = 0; rookie.movedThisTurn = true; rookie.firstDamagedAt = 0.2f;
        var vet = Unit(2, 0, 0, 0, Rifle()); vet.veterancyRank = 3;
        var tgt = Unit(10, 1, 8, 0, Rifle());
        float rookieMissSpread = 0f, vetMissSpread = 0f;
        int rookieMisses = 0, vetMisses = 0;
        var rng1 = new Random(100);
        var rng2 = new Random(100);
        for (int i = 0; i < 200; i++)
        {
            var r1 = CombatBalanceRules.EvaluateTwoRollAccuracy(rookie, tgt, 16f, true, false, rng1);
            if (!r1.hitRollPassed) { rookieMisses++; rookieMissSpread += Math.Abs(r1.scatterYawDeg); }
            var r2 = CombatBalanceRules.EvaluateTwoRollAccuracy(vet, tgt, 16f, true, false, rng2);
            if (!r2.hitRollPassed) { vetMisses++; vetMissSpread += Math.Abs(r2.scatterYawDeg); }
        }
        Check(vetMisses < rookieMisses, $"veteran should hit more often (vet misses {vetMisses} vs rookie {rookieMisses})");
        Check((vetMissSpread / Math.Max(1, vetMisses)) < (rookieMissSpread / Math.Max(1, rookieMisses)), "veteran scatter cone should be tighter on misses");
    }

    private static void GrenadeTimingAndHexFalloff()
    {
        var env = new BattleEnvironment();
        // Grenadier at (0,0) pulls pin (0.8s windup -> pin pulled at ~0.28s) and is killed at ~0.68s by Sniper (0.6s windup)
        WeaponBallistics fastRifle = new WeaponBallistics { label = "FAST RIFLE", damage = 10, muzzleSpeed = 200f, drag = 0.04f, windupSeconds = 0.6f, maxRange = 100f, shotsPerTurn = 1 };
        WeaponBallistics grenade = new WeaponBallistics { label = "FRAG GRENADE", damage = 8, splashRadius = 2.5f, splashDamage = 8, muzzleSpeed = 12f, drag = 0.25f, windupSeconds = 1.1f, maxRange = 40f, shotsPerTurn = 1, isGrenade = true };
        SimUnit thrower = Unit(1, 0, 0, 0, Rifle(), hp: 8, grenade: grenade, name: "Grenadier");
        SimUnit throwerBuddy = Unit(2, 0, 0, 1, Rifle(), hp: 10, name: "Squadmate"); // neighbor at (0,1), off the sniper's line
        SimUnit farAlly = Unit(3, 0, 0, 2, Rifle(), hp: 10, name: "FarAlly");
        SimUnit sniper = Unit(10, 1, 4, 0, fastRifle, hp: 10, name: "Sniper");

        TurnOrder gOrder = ShootAt(thrower, sniper, env, TurnOrderKind.Grenade);
        TurnOrder sOrder = ShootAt(sniper, thrower, env, TurnOrderKind.Shoot);
        var r = new SimultaneousTurnResolver(new[] { thrower, throwerBuddy, farAlly, sniper }, new[] { Plan(1, gOrder), Plan(2, sOrder) }, env, Ground, Pos, 9);
        ResolveStatus st = r.Run();
        while (st == ResolveStatus.AwaitingRedo)
        {
            r.SubmitRedo(r.PendingConflict.conflictId, null, out _);
            st = r.Run();
        }
        Check(!r.GetUnit(1).alive, "sniper kills grenadier mid-throw");
        Check(r.GetUnit(2).hp < 10 && r.GetUnit(2).hp >= 4, $"neighboring squadmate takes falloff blast from dropped grenade (hp={r.GetUnit(2).hp})");
        Check(r.GetUnit(3).hp == 10, "unit 2 hexes away takes zero blast damage");
    }

    private static void VeterancyProgressionAndPerks()
    {
        var cheap = new VeterancyState { unitCostValue = 80, perk = Rank3Perk.NoSelfSplash };
        var costly = new VeterancyState { unitCostValue = 300, perk = Rank3Perk.ExtraToughness };
        for (int i = 0; i < 4; i++)
        {
            VeterancyRules.AwardCombatXp(ref cheap, 5, true);
            VeterancyRules.AwardCombatXp(ref costly, 5, true);
        }
        Check(cheap.rank == 3 && costly.rank < cheap.rank, $"expensive unit levels slower (cheap={cheap.rank}, costly={costly.rank})");
        Check(VeterancyRules.DamageMultiplier(3) > VeterancyRules.DamageMultiplier(0), "rank 3 deals more damage");
        Check(VeterancyRules.IncomingDamageScale(3, Rank3Perk.ExtraToughness, true) < VeterancyRules.IncomingDamageScale(0, Rank3Perk.None, true), "rank 3 reduces incoming damage");
    }

    private static void ReplayAndCombatLogFiltering()
    {
        var map = new Dictionary<int, int> { { 1, 0 }, { 10, 1 }, { 11, 1 } };
        var visibleHexes = new HashSet<HexKey> { new HexKey(0, 0), new HexKey(2, 0) };
        var evs = new[]
        {
            new ResolutionEvent { kind = ResolutionEventKind.Moved, unitId = 10, hex = new HexKey(10, 10), text = "Hidden enemy moved" },
            new ResolutionEvent { kind = ResolutionEventKind.Killed, unitId = 10, targetUnitId = 1, hex = new HexKey(2, 0), text = "Visible kill" }
        };
        var visible = ReplayFilterRules.FilterEventsForTeam(evs, 0, id => map.TryGetValue(id, out int t) ? t : -1, h => visibleHexes.Contains(h));
        Check(visible.Count == 1 && visible[0].kind == ResolutionEventKind.Killed, "fog-hidden enemy move must be filtered out of replay");
        var log = ReplayFilterRules.BuildEndOfTurnLog(evs, 0, id => map.TryGetValue(id, out int t) ? t : -1, h => visibleHexes.Contains(h));
        Check(log.Count == 1 && log[0] == "Visible kill", "combat log is also strictly fog-limited");
    }

    private static void OrbitalFuelAndStationCrash()
    {
        var fighter = OrbitalUnitState.FromRosterSpec(RosterCatalogRules.GetById("orb_fighter_light"));
        for (int i = 0; i < 3; i++)
            OrbitalLogisticsRules.StepEndOfTurn(ref fighter, SimLayer.Space, false, false, false, BalanceTuning.Default, out _, out bool ret, out _);
        Check(fighter.fuel == 1, "fighter burns 1 fuel/turn in orbit");
        OrbitalLogisticsRules.StepEndOfTurn(ref fighter, SimLayer.Space, false, false, false, BalanceTuning.Default, out _, out bool mustReturn, out _);
        Check(mustReturn && fighter.fuel == 0, "empty fuel forces return to air");
        OrbitalLogisticsRules.StepEndOfTurn(ref fighter, SimLayer.Air, true, false, false, BalanceTuning.Default, out _, out _, out _);
        OrbitalLogisticsRules.StepEndOfTurn(ref fighter, SimLayer.Air, true, false, false, BalanceTuning.Default, out _, out _, out _);
        Check(fighter.fuel == fighter.maxFuel, "fighter refuels in Air near Airfield/Orbital Bay");

        var sat = OrbitalUnitState.FromRosterSpec(RosterCatalogRules.GetById("orb_recon_satellite"));
        OrbitalLogisticsRules.StepEndOfTurn(ref sat, SimLayer.Space, false, false, false, BalanceTuning.Default, out _, out bool satRet, out bool satCrash);
        Check(!satRet && !satCrash, "Recon Satellite stays in orbit permanently with zero fuel");

        var station = OrbitalUnitState.FromRosterSpec(RosterCatalogRules.GetById("orb_space_station"));
        bool crashed = false;
        for (int t = 0; t < 12; t++)
        {
            OrbitalLogisticsRules.StepEndOfTurn(ref station, SimLayer.Space, false, false, false, BalanceTuning.Default, out _, out _, out bool cNow);
            if (cNow) { crashed = true; break; }
        }
        Check(crashed && station.crashed, "unsupplied Space Station counts down and crashes onto terrain");
    }

    private static void RoadsNetworkRulesTest()
    {
        var stock = new ResourceStock(100, 100, 100);
        var site = new HexKey(2, 0);
        var unitHex = new HexKey(1, 0);
        RoadTileRecord road = null;

        // Builder lays T1 (10S, 2T)
        Check(RoadNetworkRules.CanLayRoad(0, site, unitHex, false, true, false, stock, true, road, BalanceTuning.Default, out RoadTier tB, out int cB, out int nB, out _), "Builder can lay T1 road");
        Check(tB == RoadTier.DirtRoad && cB == 10 && nB == 2, $"Builder cost/turns = {cB}S/{nB}T");
        // Builder cannot upgrade completed T1 -> T2
        var doneT1 = new RoadTileRecord { hex = site, ownerTeamId = 0, tier = RoadTier.DirtRoad, targetTier = RoadTier.DirtRoad, turnsLeft = 0, hp = 6, maxHp = 6 };
        Check(!RoadNetworkRules.CanLayRoad(0, site, unitHex, false, true, false, stock, true, doneT1, BalanceTuning.Default, out _, out _, out _, out _), "Builder cannot upgrade T1 -> T2");

        // Road-Layer lays T1 cheaper/faster (6S, 1T), and upgrades T1 -> T2 (10S, 1T), and Rank-3 perk lowers stone cost by 40%
        Check(RoadNetworkRules.CanLayRoad(0, site, unitHex, true, false, false, stock, true, null, BalanceTuning.Default, out RoadTier tR1, out int cR1, out int nR1, out _), "Road-Layer lays T1");
        Check(tR1 == RoadTier.DirtRoad && cR1 == 6 && nR1 == 1, $"Road-Layer T1 = {cR1}S/{nR1}T");
        Check(RoadNetworkRules.CanLayRoad(0, site, unitHex, true, false, false, stock, true, doneT1, BalanceTuning.Default, out RoadTier tR2, out int cR2, out int nR2, out _), "Road-Layer upgrades T1->T2");
        Check(tR2 == RoadTier.PavedHighway && cR2 == 10 && nR2 == 1, $"Road-Layer T2 = {cR2}S/{nR2}T");
        Check(RoadNetworkRules.CanLayRoad(0, site, unitHex, true, false, true, stock, true, doneT1, BalanceTuning.Default, out _, out int cPerk, out int nPerk, out _), "Rank-3 perk Road-Layer");
        Check(cPerk < cR2 && nPerk == 1, $"Rank-3 perk reduces stone cost ({cPerk} < {cR2})");

        // Advance construction -> T2 Highway finished, check step costs, then damage -> Damaged -> None
        var underWork = new RoadTileRecord { hex = site, ownerTeamId = 0, tier = RoadTier.DirtRoad, targetTier = RoadTier.PavedHighway, turnsLeft = 1, hp = 6, maxHp = 6 };
        var completedRoads = RoadNetworkRules.AdvanceRoadConstruction(new[] { underWork }, BalanceTuning.Default);
        Check(completedRoads.Count == 1 && underWork.tier == RoadTier.PavedHighway && underWork.hp == BalanceTuning.Default.RoadT2MaxHp, "Road-Layer T2 upgrade completes in 1 turn");
        Check(RoadNetworkRules.MovementStepCost(RoadTier.DirtRoad, BalanceTuning.Default) == 0.50f, "T1 step cost = 0.50");
        Check(RoadNetworkRules.MovementStepCost(RoadTier.PavedHighway, BalanceTuning.Default) == 0.35f, "T2 step cost = 0.35");
        Check(RoadNetworkRules.MovementStepCost(RoadTier.Damaged, BalanceTuning.Default) == 1.15f, "Damaged road slows movement");

        Check(RoadNetworkRules.DamageRoad(underWork, BalanceTuning.Default.RoadT2MaxHp, BalanceTuning.Default) && underWork.tier == RoadTier.Damaged, "Raid/blast drops Paved Highway to Damaged");
        Check(RoadNetworkRules.DamageRoad(underWork, 6, BalanceTuning.Default) && underWork.tier == RoadTier.None, "Second hit clears damaged road completely");

        // Resolver LayRoad + RaidRoad orders
        var env = new BattleEnvironment();
        SimUnit roadLayer = Unit(1, 0, 1, 0, Rifle(), name: "Road-Layer");
        SimUnit raider = Unit(2, 1, 3, 0, Rifle(), name: "Raider");
        var layOrder = new TurnOrder { orderId = _oid++, playerId = 1, unitId = 1, kind = TurnOrderKind.LayRoad, buildSite = new HexKey(2, 0) };
        var raidOrder = new TurnOrder { orderId = _oid++, playerId = 2, unitId = 2, kind = TurnOrderKind.RaidRoad, buildSite = new HexKey(2, 0) };
        var res = new SimultaneousTurnResolver(new[] { roadLayer, raider }, new[] { Plan(1, layOrder), Plan(2, raidOrder) }, env, Ground, Pos, 7);
        Check(res.Run() == ResolveStatus.Complete, "LayRoad & RaidRoad resolve cleanly");
        Check(res.Events.Any(e => e.kind == ResolutionEventKind.RoadStarted && e.hex == new HexKey(2, 0)), "RoadStarted event emitted");
        Check(res.Events.Any(e => e.kind == ResolutionEventKind.RoadDamaged && e.hex == new HexKey(2, 0)), "RoadDamaged event emitted");
    }

    private static void SplitPopCapTest()
    {
        var buildings = new List<PlacedBuilding>();
        int baseCap = PopulationCapRules.ComputeEffectiveTotalCap(0, buildings, BalanceTuning.Default);
        Check(baseCap == 30, $"Base pop cap = {baseCap}");

        buildings.Add(new PlacedBuilding { teamId = 0, type = BaseBuildingType.HouseSkyscraper, hex = new HexKey(0, 0), turnsLeft = 0 }); // +80 -> 110
        buildings.Add(new PlacedBuilding { teamId = 0, type = BaseBuildingType.HouseSkyscraper, hex = new HexKey(1, 0), turnsLeft = 0 }); // +80 -> 190
        buildings.Add(new PlacedBuilding { teamId = 0, type = BaseBuildingType.HouseSkyscraper, hex = new HexKey(2, 0), turnsLeft = 0 }); // +80 -> 270 -> clamped 250!
        int capped = PopulationCapRules.ComputeEffectiveTotalCap(0, buildings, BalanceTuning.Default);
        Check(capped == 250, $"House-scaled pop cap ceiling clamped at 250 (got {capped})");

        // Pool limits: Combat/Support max 200, Logistics/Eng max 50, Builder max 10
        var snapFullCombat = new PopCapSnapshot
        {
            totalUsed = 200, effectiveTotalCap = 250, hardTotalCeiling = 250,
            combatSupportUsed = 200, combatSupportMax = 200,
            logisticsEngUsed = 0, logisticsEngMax = 50, buildersUsed = 0, buildersMax = 10
        };
        Check(!PopulationCapRules.CanAddUnit(snapFullCombat, UnitRoleTag.Combat, 1, out _), "Combat pool hard-capped at 200");
        Check(PopulationCapRules.CanAddUnit(snapFullCombat, UnitRoleTag.Logistics, 1, out _), "Logistics pool still open when Combat at 200");

        var snapFullLog = new PopCapSnapshot
        {
            totalUsed = 50, effectiveTotalCap = 250, hardTotalCeiling = 250,
            combatSupportUsed = 0, combatSupportMax = 200,
            logisticsEngUsed = 50, logisticsEngMax = 50, buildersUsed = 1, buildersMax = 10
        };
        Check(!PopulationCapRules.CanAddUnit(snapFullLog, UnitRoleTag.Logistics, 1, out _), "Logistics+Eng pool hard-capped at 50");
        Check(!PopulationCapRules.CanAddUnit(snapFullLog, UnitRoleTag.Builder, 1, out _), "Builder also blocked when Logistics+Eng at 50");
        Check(PopulationCapRules.CanAddUnit(snapFullLog, UnitRoleTag.Support, 1, out _), "Combat/Support still open when Logistics at 50");

        var snapMaxBuilders = new PopCapSnapshot
        {
            totalUsed = 20, effectiveTotalCap = 250, hardTotalCeiling = 250,
            combatSupportUsed = 10, combatSupportMax = 200,
            logisticsEngUsed = 10, logisticsEngMax = 50, buildersUsed = 10, buildersMax = 10
        };
        Check(!PopulationCapRules.CanAddUnit(snapMaxBuilders, UnitRoleTag.Builder, 1, out _), "Builders hard-capped at 10");
        Check(PopulationCapRules.CanAddUnit(snapMaxBuilders, UnitRoleTag.Logistics, 1, out _), "Non-builder Logistics allowed at 10 Builders");
    }

    private sealed class BoundedFlatVisionMap : IBoundedVisionMap
    {
        public MapBounds Bounds;
        public int ElevationAt(HexKey hex) => 0;
        public int SightBlockAt(HexKey hex) => 0;
        public int WeatherPenaltyAt(HexKey hex) => 0;
        public bool IsInBounds(HexKey hex) => Bounds.ContainsHex(hex);
    }

    private static void MapBoundsAndWallTest()
    {
        MapBounds sm = MapBounds.ForPreset(MapSizePreset.Small, BalanceTuning.Default);
        MapBounds md = MapBounds.ForPreset(MapSizePreset.Medium, BalanceTuning.Default);
        MapBounds lg = MapBounds.ForPreset(MapSizePreset.Large, BalanceTuning.Default);
        Check(sm.WidthHexes == 61 && md.WidthHexes == 101 && lg.WidthHexes == 151, $"Map sizes: {sm.WidthHexes}/{md.WidthHexes}/{lg.WidthHexes}");
        Check(sm.ContainsHex(0, 0) && !sm.ContainsHex(200, 0), "Hex bounds filter out-of-wall coords");

        // Projectile stops at the Border Wall even when beam range exceeds map width
        var env = new BattleEnvironment { mapBounds = sm };
        var beam = new WeaponBallistics { label = "ORBITAL", isBeam = true, muzzleSpeed = 3000f, maxRange = 400f, damage = 5 };
        BallisticResult hitWall = BallisticsSolver.Fly(new SimVec3(sm.maxWorldX - 2f, 5f, 0f), new SimVec3(3000f, 0f, 0f), beam, env, null, -1, null, new FlatTerrain(-5f));
        Check(hitWall.hitGround && hitWall.impactPoint.x <= sm.maxWorldX + 0.01f, $"Beam stops at border wall (impact.x={hitWall.impactPoint.x:0.00}, wallX={sm.maxWorldX:0.00})");

        // Bounded vision clips strictly at map wall
        var vmap = new BoundedFlatVisionMap { Bounds = sm };
        var unitOnEdge = new VisionUnit { unitId = 1, teamId = 0, unitClass = 0, layer = SimLayer.Ground, hex = new HexKey(sm.maxCol, 0), alive = true };
        var vis = VisionRules.VisibleHexes(unitOnEdge, vmap);
        Check(vis.Count > 0 && vis.All(h => sm.ContainsHex(h)), "Bounded vision never leaks outside border wall");
    }

    private static void RiverNetworkAndBridgeTest()
    {
        MapBounds bounds = MapBounds.ForPreset(MapSizePreset.Small, BalanceTuning.Default);
        int Elev(HexKey h)
        {
            // Sloping valley descending southward toward lake at r = -12
            if (h.r <= -12) return 0;
            return Math.Max(1, (h.r + 12) / 2);
        }
        bool Sink(HexKey h) => h.r <= -12;

        RiverNetworkData r1 = RiverNetworkRules.Generate(12345L, bounds, Elev, Sink, BalanceTuning.Default);
        RiverNetworkData r2 = RiverNetworkRules.Generate(12345L, bounds, Elev, Sink, BalanceTuning.Default);
        Check(r1.Tiles.Count > 10 && r1.Tiles.Count == r2.Tiles.Count, $"Deterministic river network generated {r1.Tiles.Count} river tiles");
        Check(r1.Tiles.Values.Any(t => t.isFord), "River network places crossable natural fords");

        // Bridge placement: allowed on River, rejected on open grass
        var stock = new ResourceStock(200, 200, 200);
        var terr = new Dictionary<HexKey, int> { { new HexKey(0, 0), 0 } };
        Check(!BaseBuildingRules.CanPlace(0, BaseBuildingType.Bridge, new HexKey(1, 0), new HexKey(0, 0), stock, true, ResourceKind.Production, null, terr, false, false, out _), "Bridge blocked on normal dry land");
        Check(BaseBuildingRules.CanPlace(0, BaseBuildingType.Bridge, new HexKey(1, 0), new HexKey(0, 0), stock, false, ResourceKind.None, null, terr, false, true, out _), "Bridge allowed by Builder on River/Ravine site");
    }

    private static void FullBiomeRulesTest()
    {
        for (int b = 0; b < BiomeRules.BiomeCount; b++)
        {
            BiomeSpec sp = BiomeRules.GetSpec(b);
            Check(sp.id == b && !string.IsNullOrEmpty(sp.name), $"Biome {b} ({sp?.name}) valid");
        }
        Check(BaseBuildingRules.ResourceForTerrain(BiomeRules.CrystalField, false, 0.99f) == ResourceKind.Gold, "Crystal Field always yields Gold");
        Check(BiomeRules.GetSpec(BiomeRules.Farmland).productionMultiplier >= 2.0f, "Farmland doubles Production yield");
        Check(BiomeRules.GetSpec(BiomeRules.Mangrove).blocksHeavyVehicles && !BiomeRules.GetSpec(BiomeRules.Mangrove).navalPassable, "Mangrove blocks heavy armor & ships");
        Check(BiomeRules.GetSpec(BiomeRules.Glacier).requiresIcebreakerForNaval, "Glacier requires Icebreaker class for Naval");
        Check(BiomeRules.GetSpec(BiomeRules.CoralShallows).navalHullHazard, "Coral Shallows inflicts naval hull hazard");
        Check(BiomeRules.GetSpec(BiomeRules.FrozenLake).cracksUnderHeavyUnit, "Frozen Lake risks cracking under heavy units");
    }

    private static void JetStreamDirectionalSpeedTest()
    {
        var js = new JetStreamField { enabled = true, dirX = 1f, dirZ = 0f, period = 30f, phase = 0f, halfWidth = 3f, speed = 12f, strength01 = 0.8f };
        float baseMove = 6f;
        float aligned = js.AircraftMoveBudget(baseMove, 0f, 0f, new SimVec3(1f, 0f, 0f), BalanceTuning.Default);
        float perp = js.AircraftMoveBudget(baseMove, 0f, 0f, new SimVec3(0f, 0f, 1f), BalanceTuning.Default);
        float opposed = js.AircraftMoveBudget(baseMove, 0f, 0f, new SimVec3(-1f, 0f, 0f), BalanceTuning.Default);
        float edge = js.AircraftMoveBudget(baseMove, 0f, 3.0f, new SimVec3(1f, 0f, 0f), BalanceTuning.Default);

        Check(Math.Abs(aligned - 12f) < 0.01f, $"Aligned aircraft speed 2x ({aligned:0.00})");
        Check(Math.Abs(perp - 5.5f) < 0.01f, $"Perpendicular penalty -0.5 ({perp:0.00})");
        Check(Math.Abs(opposed - 5.0f) < 0.01f, $"Opposed penalty -1.0 ({opposed:0.00})");
        Check(Math.Abs(edge - baseMove) < 0.01f, $"Edge fades smoothly back to base ({edge:0.00})");
    }

    private static void NineWeatherFrontsTest()
    {
        MapBounds bounds = MapBounds.ForPreset(MapSizePreset.Small, BalanceTuning.Default);
        var wf = new WeatherFrontField();
        var volcs = new[] { new HexKey(5, 5) };
        wf.Initialize(42L, bounds, 0, 0, volcs, BalanceTuning.Default);
        Check(wf.Fronts.Count >= 3, $"Spawned {wf.Fronts.Count} fixed-size fronts");
        float origMaj = wf.Fronts[0].radiusMajor, origMin = wf.Fronts[0].radiusMinor;
        float x0 = wf.Fronts[0].centerX, z0 = wf.Fronts[0].centerZ;
        wf.AdvanceTurn(42L, 2, 1f, 0f, bounds, 0, 0, volcs, BalanceTuning.Default);
        if (wf.Fronts.Count > 0 && wf.Fronts[0].id == 1)
        {
            Check(Math.Abs(wf.Fronts[0].radiusMajor - origMaj) < 0.001f && Math.Abs(wf.Fronts[0].radiusMinor - origMin) < 0.001f, "Weather front maintains exact fixed size across drift");
            Check(wf.Fronts[0].centerX > x0 && Math.Abs(wf.Fronts[0].centerZ - z0) < 0.001f, "Weather front drifts strictly downwind");
        }
        // Biome restrictions
        Check(!WeatherFrontField.IsAllowedInBiome(WeatherFrontKind.Sandstorm, BiomeRules.Grass, false), "Sandstorm restricted to dry biomes");
        Check(WeatherFrontField.IsAllowedInBiome(WeatherFrontKind.Sandstorm, BiomeRules.Desert, false), "Sandstorm active on Desert");
        Check(WeatherFrontField.IsAllowedInBiome(WeatherFrontKind.Heatwave, BiomeRules.SandDune, false) && !WeatherFrontField.IsAllowedInBiome(WeatherFrontKind.Heatwave, BiomeRules.Badlands, false), "Heatwave restricted to desert-type biomes");
        Check(WeatherFrontField.IsAllowedInBiome(WeatherFrontKind.AshFall, BiomeRules.Grass, true) && !WeatherFrontField.IsAllowedInBiome(WeatherFrontKind.AshFall, BiomeRules.Grass, false), "Ash Fall restricted to volcanic proximity");
        Check(WeatherFrontField.GroundsAircraft(WeatherFrontKind.Blizzard), "Blizzard grounds aircraft");
        Check(WeatherFrontField.VisionPenalty(WeatherFrontKind.Fog) > WeatherFrontField.VisionPenalty(WeatherFrontKind.Rain), "Fog drops vision sharper than Rain");
        Check(WeatherFrontField.InfantryDamagePerTurn(WeatherFrontKind.Heatwave, false, BalanceTuning.Default) > 0 && WeatherFrontField.InfantryDamagePerTurn(WeatherFrontKind.Heatwave, true, BalanceTuning.Default) == 0, "Heatwave harms exposed infantry, safe near shade/water");
    }

    private static void UnitWalkthroughStateTest()
    {
        var wt = new UnitWalkthroughState();
        var ids = new List<int> { 10, 20, 30 };
        wt.BeginNewTurn();
        Check(wt.RemainingCount(ids) == 3, "Start of turn: all 3 units pending");

        int first = wt.GetNextPendingUnit(ids);
        Check(first == 10, "Walkthrough picks unit 10");
        wt.SkipUnit(10);
        int second = wt.GetNextPendingUnit(ids, 10);
        Check(second == 20, "Skipping 10 visits 20 first");
        wt.MarkHeld(20);
        Check(wt.IsHeld(20) && wt.RemainingCount(ids) == 2, "Holding 20 removes it from this turn's walkthrough");

        int third = wt.GetNextPendingUnit(ids, 20);
        Check(third == 30, "Next un-skipped unit is 30");
        wt.MarkActed(30);
        int revisitSkipped = wt.GetNextPendingUnit(ids, 30);
        Check(revisitSkipped == 10, "Skipped unit 10 cycles back after 20/30 handled");

        wt.MarkActed(10);
        Check(wt.AllUnitsHandled(ids), "All units handled -> ready to end turn");

        wt.BeginNewTurn();
        Check(!wt.IsHeld(20) && wt.RemainingCount(ids) == 3, "Hold does NOT carry over to next turn");
    }

    private static void HorizonMarginAndParallelJetTest()
    {
        MapBounds small = MapBounds.ForPreset(MapSizePreset.Small, BalanceTuning.Default);
        Check(!small.ContainsHex(31, 0), "Hex 31 outside playable Small bounds");
        Check(small.ContainsHexWithMargin(31, 0, 24), "Hex 31 inside 24-hex horizon fog margin");
        Check(!small.ContainsHexWithMargin(56, 0, 24), "Hex 56 outside playable+horizon margin");

        var js = new JetStreamField { enabled = true, dirX = 0.6f, dirZ = 0.8f, period = 30f, phase = 4f, halfWidth = 3f, speed = 12f, strength01 = 0.7f };
        // Moving arbitrarily far along the parallel jet flow direction must preserve exact distance to lane centre (no radial convergence!)
        SimVec3 flow = js.Direction;
        float d0 = js.DistanceToNearestLane(5f, -3f);
        float d1 = js.DistanceToNearestLane(5f + flow.x * 120f, -3f + flow.z * 120f);
        float d2 = js.DistanceToNearestLane(5f - flow.x * 120f, -3f - flow.z * 120f);
        Check(Math.Abs(d0 - d1) < 0.001f && Math.Abs(d0 - d2) < 0.001f, $"Jet stream lanes stay strictly parallel along flow (d0={d0:0.000}, d1={d1:0.000}, d2={d2:0.000})");
    }

    private static void NaturalPathNetworkTest()
    {
        MapBounds bounds = MapBounds.ForPreset(MapSizePreset.Small, BalanceTuning.Default);
        NaturalPathNetwork net1 = NaturalPathRules.Generate(
            12345L,
            bounds,
            h => Math.Abs(((h.q % 4) + 4) % 4 - 2),
            h => Math.Abs(h.q + h.r) % 11 != 5,
            h => h.q == 6 && h.r == 0,
            BalanceTuning.Default);
        NaturalPathNetwork net2 = NaturalPathRules.Generate(
            12345L,
            bounds,
            h => Math.Abs(((h.q % 4) + 4) % 4 - 2),
            h => Math.Abs(h.q + h.r) % 11 != 5,
            h => h.q == 6 && h.r == 0,
            BalanceTuning.Default);

        Check(net1.Count > 25, $"Generated {net1.Count} connected natural trail hexes across map");
        Check(net1.Count == net2.Count && net1.PathHexes.SetEquals(net2.PathHexes), "Natural path generation is 100% seed-deterministic");
        Check(BalanceTuning.Default.NaturalPathStepCost < 1.0f && BalanceTuning.Default.RoadT1MoveCost < BalanceTuning.Default.NaturalPathStepCost,
            $"Natural Path ({BalanceTuning.Default.NaturalPathStepCost:0.00}) beats open ground (1.00) while paved roads ({BalanceTuning.Default.RoadT1MoveCost:0.00}) stay fastest");
    }

    private static void MultiTileWideRiverTest()
    {
        MapBounds bounds = MapBounds.ForPreset(MapSizePreset.Small, BalanceTuning.Default);
        // Sloping mountain ridge on west -> broad valley floor -> sea on east
        Func<HexKey, int> elev = h => Math.Max(0, 10 - (h.q + 15) / 2);
        Func<HexKey, bool> isSea = h => h.q >= 16;

        RiverNetworkData net = RiverNetworkRules.Generate(2026L, bounds, elev, isSea, BalanceTuning.Default);
        Check(net.Tiles.Count > 20, $"Generated {net.Tiles.Count} river tiles");

        int wideCount = 0;
        int estuaryCount = 0;
        foreach (var kv in net.Tiles)
        {
            RiverTileInfo info = kv.Value;
            if (info.widthTier >= 2) wideCount++;
            if (info.widthTier >= 3) estuaryCount++;
            if (info.widthTier >= 2)
                Check(info.isWide && info.isNavalPassable && !info.isFord, "Widened 2-3 hex river tiles are naval-passable and never fords");
        }
        Check(wideCount > 0, $"Rivers widen laterally downstream into multi-hex channels (wide={wideCount}, estuary={estuaryCount})");

        // Zero dead-end invariant: EVERY river path must exit off the map edge, enter a water sink, or merge into another river!
        Check(net.Paths.Count > 0, "At least one river path generated");
        for (int p = 0; p < net.Paths.Count; p++)
        {
            List<HexKey> path = net.Paths[p];
            HexKey end = path[path.Count - 1];
            MapBounds.AxialToOffset(end.q, end.r, out int col, out int row);
            bool onEdge = col <= bounds.minCol || col >= bounds.maxCol || row <= bounds.minR || row >= bounds.maxR;
            bool touchesSea = false;
            bool mergesRiver = false;
            for (int d = 0; d < 6; d++)
            {
                var nb = new HexKey(end.q + RiverNetworkRules.AxialDirs[d].q, end.r + RiverNetworkRules.AxialDirs[d].r);
                if (isSea(nb)) touchesSea = true;
            }
            for (int o = 0; o < net.Paths.Count; o++)
                if (o != p && net.Paths[o].Contains(end)) mergesRiver = true;
            Check(onEdge || touchesSea || mergesRiver, $"River path {p} must exit cleanly (not dead-end at ({end.q},{end.r}))");
        }
    }

    private static void DisasterSpawnSafeRandomTest()
    {
        MapBounds bounds = MapBounds.ForPreset(MapSizePreset.Small, BalanceTuning.Default);
        var units = new List<HexKey> { new HexKey(0, 0), new HexKey(4, -2), new HexKey(-12, 8) };
        var bases = new List<HexKey> { new HexKey(1, 0), new HexKey(-14, 9) };
        int minUnit = BalanceTuning.Default.DisasterMinUnitBufferHexes;
        int minBase = BalanceTuning.Default.DisasterMinBaseBufferHexes;

        var distinct = new HashSet<HexKey>();
        for (ulong i = 1; i <= 40; i++)
        {
            bool ok = DisasterSpawnRules.TryPickRandomSafeSpawn(
                i * 0x9E3779B97F4A7C15UL, bounds, units, bases, minUnit, minBase, null, out HexKey pick);
            Check(ok, $"Found safe random disaster spawn #{i}");
            Check(bounds.ContainsHex(pick), $"Disaster spawn ({pick.q},{pick.r}) stays inside playable MapBounds");
            for (int u = 0; u < units.Count; u++)
                Check(HexKey.Distance(pick, units[u]) >= minUnit, $"Disaster spawn respects unit buffer ({minUnit} hexes)");
            for (int b = 0; b < bases.Count; b++)
                Check(HexKey.Distance(pick, bases[b]) >= minBase, $"Disaster spawn respects base buffer ({minBase} hexes)");
            distinct.Add(pick);
        }
        Check(distinct.Count >= 25, $"Spawns spread randomly across map ({distinct.Count} unique locations in 40 draws)");
    }
}
