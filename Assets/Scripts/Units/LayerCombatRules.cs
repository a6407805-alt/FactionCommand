using UnityEngine;
using FactionCommand.Core;
using FactionCommand.Factions;
using FactionCommand.Turns;
using FactionCommand.World;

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
            if (attacker.Profile != null && !attacker.Profile.canFireWeapon) { reason = "UNARMED (LOGISTICS / BUILDER UNIT)"; return false; }
            if (attacker.TeamId == target.TeamId) { reason = "FRIENDLY UNIT"; return false; }
            if (attacker.IsTransiting) { reason = "WEAPONS OFFLINE DURING LAYER TRANSIT"; return false; }

            UnitDomainLayer from = attacker.Profile.domainLayer;
            UnitDomainLayer to = target.Profile.domainLayer;

            if (from == UnitDomainLayer.Subterranean && attacker.Stance == UnitStance.Burrowed)
            { reason = "SURFACE FIRST — BURROWED RIGS CANNOT FIRE"; return false; }
            if (to == UnitDomainLayer.Subterranean && target.Stance == UnitStance.Burrowed)
            { reason = "TARGET IS BURROWED UNDERGROUND"; return false; }

            bool antiOrbital = attacker.Profile != null && attacker.Profile.weaponSpecialty == (int)UnitTargetClass.Orbital;
            if (to == UnitDomainLayer.Space && from != UnitDomainLayer.Space && !antiOrbital)
            { reason = "ORBIT OUT OF REACH — REQUIRES ORBITAL OR ANTI-ORBITAL WEAPON"; return false; }

            return true;
        }

        public static float GetDamageMultiplier(UnitTargetClass weaponSpecialty, UnitTargetClass targetClass)
            => CombatBalanceRules.DamageMultiplier(weaponSpecialty, targetClass, BalanceTuning.Default);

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
        /// <summary>
        /// Weather debuff for an air unit on its current hex. 0 = none, 1 = flying through fair cloud,
        /// 2 = dark cloud (rain / snow / sand / smog) or an active Hurricane / Tornado within 2 hexes.
        /// Non-air units always return 0. Air units can always fly through clouds; they just fight worse there.
        /// </summary>
        public static int AirWeatherSeverity(TacticalUnitController unit)
        {
            if (unit == null || unit.Profile == null || unit.Profile.domainLayer != UnitDomainLayer.Air) return 0;
            Vector2Int hex = unit.AnchorHex;
            int sev = 0;
            WeatherAndWindSystem w = WeatherAndWindSystem.Instance;
            if (w != null && w.IsActive) sev = w.GetAirCloudSeverity(hex.x, hex.y);
            NaturalDisasterSystem d = NaturalDisasterSystem.Instance;
            if (d != null && d.IsStormNear(hex, AirStormRadius)) sev = 2;
            return sev;
        }

        public const int AirStormRadius = 2; // GUESS: hexes around a Hurricane / Tornado that count as storm air

        public static string AirWeatherLabel(int severity)
            => severity >= 2 ? "STORM CLOUD: -1 DMG, -1 SHOT, -40% RANGE, SLOWER AIM"
             : severity == 1 ? "IN CLOUD: -20% RANGE, SLOWER AIM" : "";

        /// <summary>
        /// Part D2: Effective aircraft movement budget stacking cloud/storm AirWeatherSeverity debuff
        /// with smooth directional jet-stream acceleration/penalty (+2x with wind, -0.5 sideways, -1 against).
        /// </summary>
        public static float ComputeEffectiveAirMove(TacticalUnitController unit, Vector2Int from, Vector2Int to)
        {
            if (unit == null) return 2f;
            float budget = unit.EffectiveMoveHexes;
            int sev = AirWeatherSeverity(unit);
            if (sev >= 2) budget -= 2f;
            else if (sev == 1) budget -= 1f;

            WeatherAndWindSystem wx = WeatherAndWindSystem.Instance;
            if (wx != null && wx.IsActive && wx.JetStream != null)
            {
                Vector3 sPos = HexMath.HexToWorld(from.x, from.y, 0f);
                Vector3 dPos = HexMath.HexToWorld(to.x, to.y, 0f);
                budget = wx.JetStream.AircraftMoveBudget(budget, sPos.x, sPos.z, new SimVec3(dPos.x - sPos.x, 0f, dPos.z - sPos.z), FactionCommandBalanceConfig.Active);
            }
            return Mathf.Max(2f, budget);
        }

        public static ManualWeaponSpec GetManualWeapon(TacticalUnitController unit)
        {
            ManualWeaponSpec spec = GetBaseManualWeapon(unit);
            int sev = AirWeatherSeverity(unit);
            if (sev >= 1)
            {
                // GUESS v1: fair cloud = range x0.8 and slower trigger; dark cloud / storm = also -1 damage and -1 shot.
                spec.MaxRange *= sev >= 2 ? 0.6f : 0.8f;
                spec.Cooldown += sev >= 2 ? 0.4f : 0.2f;
                if (sev >= 2)
                {
                    spec.Damage = Mathf.Max(1, spec.Damage - 1);
                    spec.ShotsPerRound = Mathf.Max(1, spec.ShotsPerRound - 1);
                }
                spec.Label += sev >= 2 ? " (STORM CLOUD)" : " (IN CLOUD)";
            }

            // Dense Fog (Part E3): Snipers and Artillery lose effective weapon range inside a Fog front
            WeatherAndWindSystem wx = WeatherAndWindSystem.Instance;
            if (unit != null && wx != null && wx.IsActive && wx.GetFrontAt(unit.AnchorHex.x, unit.AnchorHex.y) == WeatherFrontKind.Fog)
            {
                string rId = (unit.Profile?.rosterId ?? "").ToLowerInvariant();
                if (rId.Contains("sniper") || rId.Contains("artillery") || rId.Contains("mortar") || rId.Contains("marksman"))
                {
                    spec.MaxRange *= WeatherFrontField.LongRangeMultiplier(WeatherFrontKind.Fog, FactionCommandBalanceConfig.Active);
                    spec.Label += " (FOG -RANGE)";
                }
            }
            return spec;
        }

        private static ManualWeaponSpec GetBaseManualWeapon(TacticalUnitController unit)
        {
            if (unit != null && unit.Profile != null && !string.IsNullOrEmpty(unit.Profile.rosterId))
            {
                RosterUnitSpec spec = RosterCatalogRules.GetById(unit.Profile.rosterId);
                if (spec != null)
                {
                    if (!spec.canFireWeapon)
                        return new ManualWeaponSpec { Label = spec.weaponLabel, Damage = 0, ShotsPerRound = 0, Cooldown = 1f, MaxRange = 0f };
                    float range = spec.weaponMaxRange;
                    if (unit.VeterancyRank >= 3 && (spec.rank3Perk == Rank3Perk.LongerRange || spec.rank3Perk == Rank3Perk.LongerLockOnRange))
                        range *= 1.25f;
                    int shots = spec.weaponShotsPerTurn;
                    if (unit.VeterancyRank >= 3 && (spec.rank3Perk == Rank3Perk.FasterReload || spec.rank3Perk == Rank3Perk.FasterMountedReload))
                        shots += 1;
                    if (unit.VeterancyRank >= 3 && spec.rank3Perk == Rank3Perk.FasterFireRate)
                        shots += 2;
                    return new ManualWeaponSpec
                    {
                        Label = spec.weaponLabel,
                        Damage = Mathf.Max(1, Mathf.RoundToInt(spec.weaponDamage * VeterancyRules.DamageMultiplier(unit.VeterancyRank))),
                        SplashRadius = spec.weaponSplashRadius,
                        SplashDamage = spec.weaponSplashDamage,
                        Cooldown = spec.weaponWindup,
                        ShotsPerRound = Mathf.Max(1, shots),
                        MaxRange = range
                    };
                }
            }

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
