using System;
using System.Collections.Generic;

// Pure C# (no UnityEngine) so the simultaneous-turn rules can be unit tested outside Unity
// (see Tools/TurnSimTests) and so the host can resolve a turn without touching scene objects.
namespace FactionCommand.Turns
{
    [Serializable]
    public struct SimVec3
    {
        public float x;
        public float y;
        public float z;

        public SimVec3(float x, float y, float z) { this.x = x; this.y = y; this.z = z; }

        public static readonly SimVec3 Zero = new SimVec3(0f, 0f, 0f);
        public static SimVec3 operator +(SimVec3 a, SimVec3 b) => new SimVec3(a.x + b.x, a.y + b.y, a.z + b.z);
        public static SimVec3 operator -(SimVec3 a, SimVec3 b) => new SimVec3(a.x - b.x, a.y - b.y, a.z - b.z);
        public static SimVec3 operator *(SimVec3 a, float s) => new SimVec3(a.x * s, a.y * s, a.z * s);
        public static SimVec3 operator *(float s, SimVec3 a) => new SimVec3(a.x * s, a.y * s, a.z * s);
        public float Length => (float)Math.Sqrt(x * x + y * y + z * z);
        public float SqrLength => x * x + y * y + z * z;
        public SimVec3 Normalized { get { float l = Length; return l > 1e-6f ? this * (1f / l) : Zero; } }
        public static float Dot(SimVec3 a, SimVec3 b) => a.x * b.x + a.y * b.y + a.z * b.z;
        public static float Distance(SimVec3 a, SimVec3 b) => (a - b).Length;
        public override string ToString() => $"({x:0.00}, {y:0.00}, {z:0.00})";
    }

    /// <summary>Axial hex coordinate (q, r), serializable by Unity's JsonUtility.</summary>
    [Serializable]
    public struct HexKey : IEquatable<HexKey>
    {
        public int q;
        public int r;

        public HexKey(int q, int r) { this.q = q; this.r = r; }

        public bool Equals(HexKey other) => q == other.q && r == other.r;
        public override bool Equals(object obj) => obj is HexKey h && Equals(h);
        public override int GetHashCode() => (q * 73856093) ^ (r * 19349663);
        public static bool operator ==(HexKey a, HexKey b) => a.Equals(b);
        public static bool operator !=(HexKey a, HexKey b) => !a.Equals(b);
        public override string ToString() => $"({q}, {r})";

        public static int Distance(HexKey a, HexKey b)
        {
            int dq = a.q - b.q;
            int dr = a.r - b.r;
            return (Math.Abs(dq) + Math.Abs(dr) + Math.Abs(dq + dr)) / 2;
        }
    }

    /// <summary>Mirrors FactionCommand.Factions.UnitDomainLayer values (kept as ints so this file has no Unity dependency).</summary>
    public static class SimLayer
    {
        public const int Ground = 0, Air = 1, Space = 2, Naval = 3, Subterranean = 4;

        /// <summary>Ground and Naval share the surface plane; Air and Orbit stack above it; tunnels below.</summary>
        public static int Plane(int layer)
        {
            if (layer == Naval) return Ground;
            return layer;
        }
    }

    public enum TurnOrderKind
    {
        Move = 0,
        ShiftLayer = 1,
        Stance = 2,
        Shoot = 3,
        Grenade = 4,
        Hold = 5,
        Build = 6,   // a Builder starts a base building on buildSite (resolved after moves)
        LayRoad = 7, // Builder / Road-Layer lays or upgrades a road tile
        RaidRoad = 8 // Combat unit raids/damages an enemy road tile
    }

    /// <summary>One planned action. Nothing happens when it's queued: it runs when every player is READY.</summary>
    [Serializable]
    public class TurnOrder
    {
        public int orderId;
        public int playerId;
        public int unitId;
        public TurnOrderKind kind;

        // Move: hexes stepped through, start excluded, last = destination.
        public List<HexKey> path = new List<HexKey>();
        // ShiftLayer: +1 climb, -1 descend.
        public int layerDirection;
        // Stance: FactionCommand.Units.UnitStance value.
        public int stance;
        // Build: BaseBuildingType value and the hex to build on (must be within BaseBuildingRules.BuilderReach after moves).
        public int buildingType;
        public HexKey buildSite;

        // Shoot / Grenade (manual aim): launch point relative to the unit's position, and launch direction.
        // The resolver flies the round from wherever the unit is when it fires, so a unit that moved first
        // fires from its new hex with the same aim.
        public SimVec3 muzzleOffset;
        public SimVec3 aimDirection;
        /// <summary>Grenades: throw speed in m/s (0 = weapon default). Bullets always use the weapon's muzzle speed.</summary>
        public float launchSpeed;
        /// <summary>The enemy the reticle was on when the order was given (-1 = shot at ground / no target).</summary>
        public int intendedTargetUnitId = -1;
        /// <summary>Where that enemy was when the order was given; if it has moved away the shot is a conflict.</summary>
        public HexKey intendedTargetHex;

        public bool isRedo;

        public TurnOrder Clone()
        {
            var c = (TurnOrder)MemberwiseClone();
            c.path = new List<HexKey>(path ?? new List<HexKey>());
            return c;
        }

        public bool IsAttack => kind == TurnOrderKind.Shoot || kind == TurnOrderKind.Grenade;
        public bool IsMovementPhase => kind == TurnOrderKind.Move || kind == TurnOrderKind.ShiftLayer || kind == TurnOrderKind.Stance || kind == TurnOrderKind.Build || kind == TurnOrderKind.LayRoad || kind == TurnOrderKind.RaidRoad;
    }

    [Serializable]
    public class PlayerTurnPlan
    {
        public int playerId;
        public int teamId;
        public int turnNumber;
        public List<TurnOrder> orders = new List<TurnOrder>();
    }

    /// <summary>
    /// Ballistic profile of one weapon. Rounds are flown step by step with gravity, air drag and wind,
    /// so bullet drop, travel time and wind drift all come out of the same simulation.
    /// DESIGN GUESS v1: every number here is a tuning placeholder for the owner to adjust.
    /// </summary>
    [Serializable]
    public class WeaponBallistics
    {
        public string label = "RIFLE";
        public int damage = 2;
        public float splashRadius;
        public int splashDamage;
        /// <summary>Muzzle speed in m/s (tabletop-scaled, far below real-world speeds so drop and travel time read on a hex board).</summary>
        public float muzzleSpeed = 140f;
        /// <summary>1 = full gravity. Beams use 0.</summary>
        public float gravityScale = 1f;
        /// <summary>Linear drag towards the moving air, per second. Higher = slows faster and drifts more with wind.</summary>
        public float drag = 0.08f;
        /// <summary>Seconds of aiming before the round leaves the barrel. A second shot from the same unit waits for the first plus this.</summary>
        public float windupSeconds = 0.6f;
        public float maxRange = 85f;
        public float maxFlightSeconds = 3.5f;
        /// <summary>Beams (orbital lance) travel in a straight line almost instantly and ignore wind.</summary>
        public bool isBeam;
        public int shotsPerTurn = 3;

        /// <summary>Which target class this weapon is specialized against (universal damage-table bonus).</summary>
        public UnitTargetClass specialty;
        /// <summary>True for hand grenades and thrown explosives.</summary>
        public bool isGrenade;
        /// <summary>Turns of burn-over-time inflicted on hit (Flamethrower).</summary>
        public int burnTurns;

        public WeaponBallistics Clone() => (WeaponBallistics)MemberwiseClone();
    }

    /// <summary>A unit as the resolver sees it: a snapshot taken from the war table when the turn resolves.</summary>
    [Serializable]
    public class SimUnit
    {
        public int unitId;
        public int teamId;
        public int ownerPlayerId;
        public string name = "";
        public string rosterId = "";
        public int unitClass;   // FactionCommand.Factions.UnitClass value
        public int layer;       // SimLayer value
        public int targetClass; // UnitTargetClass value
        public int weaponSpecialty; // UnitTargetClass value
        public int unitCostValue = 100;
        public int veterancyXp;
        public int veterancyRank; // 0..3
        public int rank3Perk;     // Rank3Perk value
        public float skillModifier;
        public bool firstHitResistUsed;
        public int burnTurnsRemaining;
        public bool canFireWeapon = true;
        public bool isCombatEngineer;
        public bool burrowed;
        public HexKey hex;
        public SimVec3 position;
        public float hitRadius = 0.6f;
        public int hp = 10;
        public int maxHp = 10;
        public WeaponBallistics primary = new WeaponBallistics();
        public WeaponBallistics grenade; // null = no grenades

        // Filled in while resolving.
        [NonSerialized] public bool alive = true;
        [NonSerialized] public bool movedThisTurn;
        [NonSerialized] public float firstDamagedAt = -1f;

        public SimUnit Clone()
        {
            var c = (SimUnit)MemberwiseClone();
            c.primary = primary?.Clone();
            c.grenade = grenade?.Clone();
            return c;
        }
    }

    /// <summary>Wind and weather the rounds fly through. The host builds it from WeatherAndWindSystem and sends it with the results.</summary>
    [Serializable]
    public class BattleEnvironment
    {
        /// <summary>
        /// Map-wide breeze in m/s (x = east, z = north). The live game leaves this at 0: wind lives in the jet streams.
        /// Kept for tests and for a future "calm vs breezy" setting.
        /// </summary>
        public float windX;
        public float windZ;
        /// <summary>Jet-stream lanes: the moving air inside them pushes rounds and carries aircraft.</summary>
        public JetStreamField jetStream = new JetStreamField();
        /// <summary>FactionCommand.World.WeatherType value: 0 Clear, 1 Rainstorm, 2 Sandstorm, 3 Blizzard, 4 SmogHaze.</summary>
        public int weather;
        /// <summary>Optional fixed map bounds: rounds reaching the perimeter border wall stop there (Part C2).</summary>
        public MapBounds mapBounds;
        public float gravity = 9.81f;

        public SimVec3 Wind => new SimVec3(windX, 0f, windZ);

        /// <summary>Air velocity at a point: the breeze plus any jet stream the point is inside.</summary>
        public SimVec3 WindAt(SimVec3 p)
        {
            SimVec3 w = Wind;
            if (jetStream != null && jetStream.enabled) w = w + jetStream.WindAt(p);
            return w;
        }

        /// <summary>Muzzle-speed multiplier from firing down a jet stream (1 = no boost).</summary>
        public float LaunchMultiplier(SimVec3 origin, SimVec3 direction)
            => jetStream != null && jetStream.enabled ? jetStream.LaunchMultiplier(origin, direction) : 1f;

        /// <summary>DESIGN GUESS v1: heavy weather thickens the air (more drag) and gusts harder (stronger wind push).</summary>
        public float DragMultiplier
        {
            get
            {
                switch (weather)
                {
                    case 1: return 1.35f; // rain
                    case 2: return 1.6f;  // sand
                    case 3: return 1.45f; // snow
                    case 4: return 1.1f;  // smog
                    default: return 1f;
                }
            }
        }

        public float WindMultiplier
        {
            get
            {
                switch (weather)
                {
                    case 2: return 1.5f;  // sandstorm gusts
                    case 3: return 1.3f;  // blizzard
                    case 1: return 1.1f;
                    default: return 1f;
                }
            }
        }
    }

    public enum ResolutionEventKind
    {
        Moved = 0,
        LayerShifted = 1,
        StanceChanged = 2,
        Fired = 3,
        Impact = 4,
        Damaged = 5,
        Killed = 6,
        OrderCancelled = 7,
        Conflict = 8,
        RedoApplied = 9,
        BuildStarted = 10, // hex = site, intValue = BaseBuildingType, playerId = who ordered it
        VeterancyUp = 11,  // intValue = new rank (1..3)
        OrbitalCrash = 12,
        BurnDamage = 13,
        Captured = 14,
        RoadStarted = 15,
        RoadDamaged = 16
    }

    /// <summary>One thing that happened while resolving. Clients play these back in order as animation.</summary>
    [Serializable]
    public class ResolutionEvent
    {
        public int seq;
        public ResolutionEventKind kind;
        public float time;
        public int unitId = -1;
        public int targetUnitId = -1;
        public int orderId = -1;
        public int playerId = -1;
        public List<HexKey> path = new List<HexKey>();
        public HexKey hex;
        public int intValue;
        public int amount;
        public int hpAfter;
        public SimVec3 point;
        /// <summary>Fired: the round's flight path (downsampled) for tracer playback.</summary>
        public List<SimVec3> trajectory = new List<SimVec3>();
        public float flightSeconds;
        /// <summary>Fired / Impact: the weapon's blast radius (0 = bullet), so playback knows whether to crater the ground.</summary>
        public float splashRadius;
        public string text = "";
    }

    public enum ConflictReason
    {
        ShooterDown = 0,     // the unit was killed before its action came up
        ShooterHit = 1,      // the unit was hit before its action came up (DESIGN GUESS: being hit cancels its remaining attacks)
        TargetDown = 2,      // the enemy it aimed at was already destroyed
        TargetMoved = 3,     // the enemy it aimed at moved away during the movement step
        HexContested = 4,    // another unit reached the destination hex first
        TargetHidden = 5     // no unit on the shooter's team can see the target any more (fog of war / line of sight)
    }

    /// <summary>The resolver paused here: this player redoes one order before the turn carries on.</summary>
    [Serializable]
    public class ConflictInfo
    {
        public int conflictId;
        public int playerId;
        public int unitId;
        public int orderId;
        public ConflictReason reason;
        public float time;
        public string text = "";
        /// <summary>Units the player may give the replacement order to.</summary>
        public List<int> eligibleUnitIds = new List<int>();
        /// <summary>True when the replacement must be a Move (or Hold); false when it must be an attack (or Hold).</summary>
        public bool movementRedo;
        public int redosLeftAfterThis;
    }

    /// <summary>Ground height lookup so rounds stop when they hit terrain. The Unity side samples the hex map.</summary>
    public interface ITerrainQuery
    {
        float GroundHeightAt(float x, float z);
    }

    /// <summary>Where a unit stands in world space when it sits on a hex at a given layer.</summary>
    public interface IHexPositioner
    {
        SimVec3 PositionFor(SimUnit unit, HexKey hex, int layer);
    }

    /// <summary>Optional reverse lookup from world point to axial hex for exact hex-ring blast resolution.</summary>
    public interface IHexCoordinateLookup
    {
        HexKey HexAt(SimVec3 worldPos);
    }

    public sealed class FlatTerrain : ITerrainQuery
    {
        public float Height;
        public FlatTerrain(float height = 0f) { Height = height; }
        public float GroundHeightAt(float x, float z) => Height;
    }
}
