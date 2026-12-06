using UnityEngine;
using FactionCommand.Factions;

namespace FactionCommand.Units
{
    /// <summary>Per-unit manual-aim weapon used by the Third-Person view (damage, splash, shots per Battle Round).</summary>
    public struct ManualWeaponSpec
    {
        public string Label;
        public int Damage;
        public float SplashRadius;   // 0 = single target only
        public int SplashDamage;
        public float Cooldown;       // real-time seconds between trigger pulls
        public int ShotsPerRound;    // manual shots allowed each Battle Round (reset in AdvanceBattleTurn)
        public float MaxRange;       // raycast reach in metres
    }

    /// <summary>
    /// Altitude-layer combat rules (Ground / Air / Orbit) shared by the Third-Person aim view, click-to-fire and the FIRE button.
    ///
    /// DESIGN GUESS v1 (owner to confirm):
    ///   • Orbit (Space) can hit every layer: Orbit, Air, Ground, Naval and surfaced Underground rigs.
    ///   • Air can hit Air, Ground and Naval, but NOT Orbit.
    ///   • Ground and Naval can hit Ground, Naval and Air (anti-air), but NOT Orbit.
    ///   • Underground rigs can only shoot (and be shot) while SURFACED.
    ///   • Nothing below Orbit can reach Orbit, so an orbital unit is only threatened by other orbital units.
    /// </summary>
    public static class LayerCombatRules
    {
        public static bool CanAttack(TacticalUnitController attacker, TacticalUnitController target, out string reason)
        {
            reason = "";
            if (attacker == null || target == null) { reason = "NO TARGET"; return false; }
            if (attacker == target) { reason = "CANNOT TARGET SELF"; return false; }
            if (attacker.TeamId == target.TeamId) { reason = "FRIENDLY UNIT"; return false; }
            if (attacker.IsTransiting) { reason = "WEAPONS OFFLINE DURING LAYER TRANSIT"; return false; }

            UnitDomainLayer from = attacker.Profile.domainLayer;
            UnitDomainLayer to = target.Profile.domainLayer;

            if (from == UnitDomainLayer.Subterranean && attacker.Stance == UnitStance.Burrowed)
            { reason = "SURFACE FIRST — BURROWED RIGS CANNOT FIRE"; return false; }
            if (to == UnitDomainLayer.Subterranean && target.Stance == UnitStance.Burrowed)
            { reason = "TARGET IS BURROWED UNDERGROUND"; return false; }

            if (to == UnitDomainLayer.Space && from != UnitDomainLayer.Space)
            { reason = "ORBIT OUT OF REACH — ONLY ORBITAL UNITS CAN HIT ORBIT"; return false; }

            return true;
        }

        public static bool CanAttack(TacticalUnitController attacker, TacticalUnitController target)
            => CanAttack(attacker, target, out _);

        public static string LayerLabel(UnitDomainLayer layer)
        {
            switch (layer)
            {
                case UnitDomainLayer.Space:        return "ORBIT";
                case UnitDomainLayer.Air:          return "AIR";
                case UnitDomainLayer.Naval:        return "NAVAL";
                case UnitDomainLayer.Subterranean: return "UNDERGROUND";
                default:                           return "GROUND";
            }
        }

        /// <summary>DESIGN GUESS v1 numbers until the 5-phase rules engine and faction weapon profiles drive damage.</summary>
        public static ManualWeaponSpec GetManualWeapon(TacticalUnitController unit)
        {
            UnitClass cls = unit != null && unit.Profile != null ? unit.Profile.unitClass : UnitClass.Infantry;
            UnitDomainLayer layer = unit != null && unit.Profile != null ? unit.Profile.domainLayer : UnitDomainLayer.Ground;

            // A transatmospheric lifter fights with whatever its current layer allows.
            if (unit != null && unit.Profile != null && unit.Profile.canTransitLayers)
            {
                switch (layer)
                {
                    case UnitDomainLayer.Space:
                        return new ManualWeaponSpec { Label = "ORBITAL LANCE", Damage = 5, SplashRadius = 2.4f, SplashDamage = 2, Cooldown = 1.4f, ShotsPerRound = 1, MaxRange = 150f };
                    case UnitDomainLayer.Air:
                        return new ManualWeaponSpec { Label = "NOSE AUTOCANNON", Damage = 3, Cooldown = 0.7f, ShotsPerRound = 2, MaxRange = 110f };
                    default:
                        return new ManualWeaponSpec { Label = "POINT-DEFENCE GUN", Damage = 1, Cooldown = 0.6f, ShotsPerRound = 2, MaxRange = 70f };
                }
            }

            switch (cls)
            {
                case UnitClass.Space:
                    return new ManualWeaponSpec { Label = "ORBITAL LANCE", Damage = 6, SplashRadius = 2.8f, SplashDamage = 3, Cooldown = 1.6f, ShotsPerRound = 1, MaxRange = 150f };
                case UnitClass.Air:
                    return new ManualWeaponSpec { Label = "GUNSHIP CANNONS", Damage = 3, Cooldown = 0.6f, ShotsPerRound = 2, MaxRange = 110f };
                case UnitClass.Tank:
                    return new ManualWeaponSpec { Label = "MAIN CANNON", Damage = 5, SplashRadius = 1.2f, SplashDamage = 1, Cooldown = 1.2f, ShotsPerRound = 1, MaxRange = 95f };
                case UnitClass.Walker:
                    return new ManualWeaponSpec { Label = "ARM CANNON", Damage = 4, Cooldown = 0.9f, ShotsPerRound = 2, MaxRange = 90f };
                case UnitClass.Naval:
                    return new ManualWeaponSpec { Label = "DECK GUNS", Damage = 4, SplashRadius = 1.4f, SplashDamage = 1, Cooldown = 1.1f, ShotsPerRound = 2, MaxRange = 100f };
                case UnitClass.Underground:
                    return new ManualWeaponSpec { Label = "BREACH CHARGE", Damage = 4, Cooldown = 1.0f, ShotsPerRound = 1, MaxRange = 40f };
                default:
                    return new ManualWeaponSpec { Label = "RIFLE BURST", Damage = 2, Cooldown = 0.42f, ShotsPerRound = 3, MaxRange = 85f };
            }
        }

        /// <summary>Next layer up (+1) or down (-1) for transatmospheric units: Ground ⇄ Air ⇄ Orbit. Returns false at the ends.</summary>
        public static bool TryGetAdjacentLayer(UnitDomainLayer current, int direction, out UnitDomainLayer next)
        {
            next = current;
            if (direction > 0)
            {
                if (current == UnitDomainLayer.Ground) { next = UnitDomainLayer.Air; return true; }
                if (current == UnitDomainLayer.Air)    { next = UnitDomainLayer.Space; return true; }
            }
            else if (direction < 0)
            {
                if (current == UnitDomainLayer.Space) { next = UnitDomainLayer.Air; return true; }
                if (current == UnitDomainLayer.Air)   { next = UnitDomainLayer.Ground; return true; }
            }
            return false;
        }
    }
}
