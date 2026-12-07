using System;

namespace FactionCommand.Turns
{
    /// <summary>
    /// Five canonical target classes shared across weapon specialties, modular turrets,
    /// and the universal bonus-damage table. Matches Requirement 3 &amp; 5.
    /// </summary>
    public enum UnitTargetClass
    {
        Infantry = 0,
        Armor = 1,
        Air = 2,
        Naval = 3,
        Orbital = 4
    }

    /// <summary>Outcome of the two-roll dice accuracy system (Hit Roll + Scatter Roll).</summary>
    public struct AccuracyRollResult
    {
        public bool hitRollPassed;
        public float hitChance;
        public float roll;
        public float scatterYawDeg;
        public float scatterPitchDeg;
        public float speedJitter;
    }

    /// <summary>
    /// Universal weapon bonus-damage lookup and two-roll accuracy/scatter math.
    /// Every weapon can hit any target class in reach (no zero lockouts); specialties grant bonus damage,
    /// mismatched classes take reduced damage, and missed shots scatter physically along a perturbed ray.
    /// </summary>
    public static class CombatBalanceRules
    {
        // Matrix indexed by [weaponSpecialty, targetClass]:
        //   1 = Specialty Match (uses SpecialtyBonusMult)
        //   0 = Neutral (uses NeutralDamageMult)
        //  -1 = Strong Mismatch (uses MismatchDamageMult)
        private static readonly int[,] MatchTier =
        {
            // Target:     Inf  Arm  Air  Nav  Orb
            /* Inf spec */ {  1,  -1,   0,  -1,  -1 },
            /* Arm spec */ { -1,   1,  -1,   0,  -1 },
            /* Air spec */ {  0,   0,   1,   0,   0 },
            /* Nav spec */ {  0,   0,   0,   1,  -1 },
            /* Orb spec */ {  0,   0,   0,   0,   1 },
        };

        /// <summary>
        /// Universal damage multiplier keyed by (weapon specialty class, target class).
        /// Never returns 0 (every weapon can damage any target class it reaches).
        /// </summary>
        public static float DamageMultiplier(UnitTargetClass weaponSpecialty, UnitTargetClass targetClass, BalanceTuning tuning = null)
        {
            tuning ??= BalanceTuning.Default;
            int w = Math.Max(0, Math.Min(4, (int)weaponSpecialty));
            int t = Math.Max(0, Math.Min(4, (int)targetClass));
            int tier = MatchTier[w, t];
            if (tier > 0) return Math.Max(1.0f, tuning.SpecialtyBonusMult);
            if (tier < 0) return Math.Max(0.25f, tuning.MismatchDamageMult);
            return Math.Max(0.5f, tuning.NeutralDamageMult);
        }

        public static int ApplyDamageMultiplier(int baseDamage, UnitTargetClass weaponSpecialty, UnitTargetClass targetClass,
            BalanceTuning tuning = null, float extraBonusMult = 1f)
        {
            if (baseDamage <= 0) return 0;
            float mult = DamageMultiplier(weaponSpecialty, targetClass, tuning) * Math.Max(0.25f, extraBonusMult);
            return Math.Max(1, (int)Math.Round(baseDamage * mult, MidpointRounding.AwayFromZero));
        }

        /// <summary>
        /// Two-roll accuracy system (Section 9):
        ///   Roll 1: Hit roll based on skill, veterancy, range, target cover, movement &amp; suppression.
        ///   Roll 2: If Roll 1 fails, scatter roll produces angular yaw/pitch error (and speed jitter for grenades),
        ///           feeding physical overshoot / friendly fire through BallisticsSolver!
        /// </summary>
        public static AccuracyRollResult EvaluateTwoRollAccuracy(SimUnit shooter, SimUnit intendedTarget, float rangeMetres,
            bool targetInCover, bool isGrenade, Random rng, BalanceTuning tuning = null)
        {
            tuning ??= BalanceTuning.Default;
            var res = new AccuracyRollResult { hitChance = 1f, hitRollPassed = true };
            if (rng == null || shooter == null) return res;

            float hexDist = Math.Max(0f, rangeMetres / 1.73205f);
            float chance = tuning.BaseHitChance + shooter.skillModifier;

            // Extra-Long-Range Artillery Rank-3 perk waives long-range accuracy drop-off
            float rangePenalty = shooter.rank3Perk == (int)Rank3Perk.TighterMaxRangeAccuracy
                ? tuning.HitChancePerHexRangePenalty * 0.25f
                : tuning.HitChancePerHexRangePenalty;
            chance -= hexDist * rangePenalty;

            if (targetInCover && !isGrenade) chance -= tuning.CoverHitPenalty;

            // Helicopters with Rank-3 HoverFireNoPenalty ignore movement penalty
            if (shooter.movedThisTurn && shooter.rank3Perk != (int)Rank3Perk.HoverFireNoPenalty)
                chance -= tuning.MovedHitPenalty;

            // Suppressed (hit earlier in this simultaneous turn)
            if (shooter.firstDamagedAt >= 0f) chance -= tuning.SuppressedHitPenalty;

            // Drop Pod orbital precision perk
            if (shooter.rank3Perk == (int)Rank3Perk.TighterDropZone && isGrenade) chance += 0.12f;

            // Veterancy boosts hit rate
            chance += Math.Max(0, shooter.veterancyRank) * tuning.VetHitBonusPerStar;

            // Target Fighter Rank-3 evasion penalty
            if (intendedTarget != null && intendedTarget.rank3Perk == (int)Rank3Perk.BetterEvasion)
                chance -= tuning.FighterEvasionPerkPenalty;

            chance = Clamp(chance, 0.12f, 0.96f);
            float hitRoll = (float)rng.NextDouble();
            res.hitChance = chance;
            res.roll = hitRoll;

            if (hitRoll <= chance)
            {
                res.hitRollPassed = true;
                return res;
            }

            // Roll 1 failed -> Roll 2 determines physical scatter vector
            res.hitRollPassed = false;
            float spread = tuning.BaseScatterDegrees;
            if (shooter.movedThisTurn && shooter.rank3Perk != (int)Rank3Perk.HoverFireNoPenalty)
                spread *= tuning.MovedScatterMult;
            if (shooter.firstDamagedAt >= 0f)
                spread *= tuning.SuppressedScatterMult;

            float vetTighten = 1f - Math.Max(0, shooter.veterancyRank) * tuning.VetScatterReductionPerStar;
            if (shooter.rank3Perk == (int)Rank3Perk.TighterSpread) vetTighten *= 0.65f;
            if (shooter.rank3Perk == (int)Rank3Perk.TighterMaxRangeAccuracy) vetTighten *= 0.60f;
            spread *= Math.Max(0.25f, vetTighten);

            // Guarantee an errant miss diverges outside a narrow bullseye using two independent [-1..1] draws
            float u1 = (float)(rng.NextDouble() * 2.0 - 1.0);
            float u2 = (float)(rng.NextDouble() * 2.0 - 1.0);
            if (Math.Abs(u1) < 0.25f) u1 = u1 >= 0f ? 0.35f : -0.35f;

            res.scatterYawDeg = u1 * spread;
            res.scatterPitchDeg = u2 * (isGrenade ? spread * 0.85f : spread * 0.45f);
            res.speedJitter = isGrenade ? (float)(rng.NextDouble() * 2.0 - 1.0) * tuning.GrenadeScatterSpeedJitter : 0f;
            return res;
        }

        /// <summary>Applies horizontal yaw and vertical pitch perturbation in degrees to a normalized aim direction.</summary>
        public static SimVec3 ApplyAngularScatter(SimVec3 aimDir, float yawDeg, float pitchDeg)
        {
            SimVec3 dir = aimDir.Normalized;
            if (dir.SqrLength < 1e-6f) dir = new SimVec3(0f, 0f, 1f);
            double yaw = yawDeg * Math.PI / 180.0;
            double pitch = pitchDeg * Math.PI / 180.0;

            SimVec3 flatRight = new SimVec3(dir.z, 0f, -dir.x).Normalized;
            if (flatRight.SqrLength < 1e-6f) flatRight = new SimVec3(1f, 0f, 0f);
            SimVec3 up = new SimVec3(
                flatRight.y * dir.z - flatRight.z * dir.y,
                flatRight.z * dir.x - flatRight.x * dir.z,
                flatRight.x * dir.y - flatRight.y * dir.x
            ).Normalized;

            SimVec3 perturbed = dir + flatRight * (float)Math.Sin(yaw) + up * (float)Math.Sin(pitch);
            return perturbed.Normalized;
        }

        private static float Clamp(float v, float min, float max) => v < min ? min : (v > max ? max : v);
    }
}
