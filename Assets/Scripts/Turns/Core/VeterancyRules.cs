using System;

namespace FactionCommand.Turns
{
    /// <summary>Unit-specific perks unlocked at Veterancy Rank 3 (matches Section 10 spec).</summary>
    public enum Rank3Perk
    {
        None = 0,
        FasterReload = 1,              // SMG
        TighterSpread = 2,             // Assault Rifle
        NoSelfSplash = 3,              // Launcher
        LongerRange = 4,               // Sniper
        ExtraBurnTurn = 5,             // Flamethrower
        WiderFalloff = 6,              // Shotgun
        ExtraMoveRange = 7,            // Motorcycle / Quad
        FasterMountedReload = 8,       // Car / Gun Truck
        HealWhileMoving = 9,           // Ambulance
        FirstHitResistance = 10,       // Humvee / MRAP
        ExtraPassengerCap = 11,        // APC
        FasterTurretTraverse = 12,     // Light Tank
        ExtraToughness = 13,           // Heavy Tank
        FasterFireRate = 14,           // Minigun AA
        LongerLockOnRange = 15,        // Missile AA
        FasterReposition = 16,         // Light Artillery (mortar MRAP)
        LargerBlastRadius = 17,        // Heavy Artillery
        TighterMaxRangeAccuracy = 18,  // Extra-Long-Range Artillery
        BetterEvasion = 19,            // Fighters
        BonusArmorDamage = 20,         // Attack Aircraft
        ExtraBombPerPass = 21,         // Bombers
        HoverFireNoPenalty = 22,       // Helicopters
        WiderVisionRadius = 23,        // Drones
        FasterNavalSpeed = 24,         // Patrol Boat
        BetterSubDetection = 25,       // Destroyers / Frigates
        ExtraShipArmor = 26,           // Cruisers / Battleships
        FasterAircraftLaunch = 27,     // Carriers
        HarderToDetect = 28,           // Submarines
        RepairTwoShips = 29,           // Repair Ship
        ClearMinesMoving = 30,         // Minesweeper
        ExtendedDetection = 31,        // Radar Picket
        FasterRefuelTurnaround = 32,   // Orbital Fighters
        ShorterStrikeCooldown = 33,    // Strike Platform
        TighterDropZone = 34,          // Drop Pods
        JamResistant = 35,             // Satellites
        DigOneTurnFaster = 36,         // Driller
        ExtraCargoCapacity = 37,       // Tunnel/Cargo Transport & Haulers
        BuildOneTierFaster = 38,       // Builder
        WiderHealRadius = 39,          // Medic
        HalfRepairTime = 40,           // Mechanic
        FasterFieldDefenseBuild = 41,  // Combat Engineer
        FasterCheaperRoads = 42,       // Road-Layer
    }

    public struct VeterancyState
    {
        public int xp;
        public int rank;          // 0..3
        public int unitCostValue; // unit cost/value used to scale XP thresholds
        public Rank3Perk perk;
    }

    /// <summary>
    /// Halo Wars-style 3-rank per-match veterancy system (Section 10).
    /// XP comes purely from damage dealt + flat kill bonus (no extra XP for killing higher-ranked units).
    /// Thresholds scale with the unit's own cost/value so expensive units level slower than cheap ones.
    /// </summary>
    public static class VeterancyRules
    {
        public const int MaxRank = 3;

        public static int XpRequiredForRank(int unitCostValue, int targetRank, BalanceTuning tuning = null)
        {
            if (targetRank <= 0) return 0;
            tuning ??= BalanceTuning.Default;
            int cost = Math.Max(40, unitCostValue);
            float ratio = targetRank == 1 ? tuning.Rank1CostRatio
                        : targetRank == 2 ? tuning.Rank2CostRatio
                        : tuning.Rank3CostRatio;
            return Math.Max(40, (int)Math.Round(cost * ratio, MidpointRounding.AwayFromZero));
        }

        public static int ComputeRank(int xp, int unitCostValue, BalanceTuning tuning = null)
        {
            if (xp >= XpRequiredForRank(unitCostValue, 3, tuning)) return 3;
            if (xp >= XpRequiredForRank(unitCostValue, 2, tuning)) return 2;
            if (xp >= XpRequiredForRank(unitCostValue, 1, tuning)) return 1;
            return 0;
        }

        /// <summary>
        /// Awards XP from damage dealt and kill event. Intentionally ignores target's veterancy rank
        /// so high-rank enemies cannot be farmed for accelerated XP.
        /// Returns true if the unit leveled up to a higher rank.
        /// </summary>
        public static bool AwardCombatXp(ref VeterancyState state, int damageDealt, bool killedTarget, BalanceTuning tuning = null)
        {
            tuning ??= BalanceTuning.Default;
            int oldRank = state.rank;
            int gain = Math.Max(0, damageDealt) * Math.Max(1, tuning.XpPerDamageDealt);
            if (killedTarget) gain += Math.Max(0, tuning.XpPerKillBonus);
            state.xp += gain;
            state.rank = ComputeRank(state.xp, state.unitCostValue, tuning);
            return state.rank > oldRank;
        }

        public static float DamageMultiplier(int rank, BalanceTuning tuning = null)
        {
            tuning ??= BalanceTuning.Default;
            int r = Math.Max(0, Math.Min(MaxRank, rank));
            return 1f + r * Math.Max(0f, tuning.VetDamageBonusPerStar);
        }

        public static float MaxHpMultiplier(int rank, BalanceTuning tuning = null)
        {
            tuning ??= BalanceTuning.Default;
            int r = Math.Max(0, Math.Min(MaxRank, rank));
            return 1f + r * Math.Max(0f, tuning.VetMaxHpBonusPerStar);
        }

        /// <summary>Returns incoming-damage multiplier after star toughness + Rank-3 armor perks.</summary>
        public static float IncomingDamageScale(int rank, Rank3Perk perk, bool isFirstHit, BalanceTuning tuning = null)
        {
            tuning ??= BalanceTuning.Default;
            int r = Math.Max(0, Math.Min(MaxRank, rank));
            float reduction = r * Math.Max(0f, tuning.VetToughnessBonusPerStar);
            if (r >= 3 && (perk == Rank3Perk.ExtraToughness || perk == Rank3Perk.ExtraShipArmor))
                reduction += 0.15f;
            if (r >= 3 && perk == Rank3Perk.FirstHitResistance && isFirstHit)
                reduction += 0.45f;
            return Math.Max(0.30f, 1f - reduction);
        }

        public static string PerkDisplayName(Rank3Perk perk)
        {
            switch (perk)
            {
                case Rank3Perk.FasterReload:            return "Rapid Reload (+1 Shot)";
                case Rank3Perk.TighterSpread:           return "Precision Grouping";
                case Rank3Perk.NoSelfSplash:            return "Blast Shielded";
                case Rank3Perk.LongerRange:             return "Extended Barrel (+25% Range)";
                case Rank3Perk.ExtraBurnTurn:           return "Napalm Residue (+1 Burn Turn)";
                case Rank3Perk.WiderFalloff:            return "Wider Buckshot Spread";
                case Rank3Perk.ExtraMoveRange:          return "Turbo Drivetrain (+2 Hex Move)";
                case Rank3Perk.FasterMountedReload:     return "Linked Ammo Feed (+1 Shot)";
                case Rank3Perk.HealWhileMoving:         return "Mobile Triage";
                case Rank3Perk.FirstHitResistance:      return "Reactive Armor (First Hit Resisted)";
                case Rank3Perk.ExtraPassengerCap:       return "Extended Troop Bay (+1 Cap)";
                case Rank3Perk.FasterTurretTraverse:    return "Gyro Stabilizer (+25% Shots/Speed)";
                case Rank3Perk.ExtraToughness:          return "Composite Plating (+Armor)";
                case Rank3Perk.FasterFireRate:          return "Overclocked Barrels (+2 Shots)";
                case Rank3Perk.LongerLockOnRange:       return "Extended Seeker (+25% Range)";
                case Rank3Perk.FasterReposition:        return "Shoot & Scoot";
                case Rank3Perk.LargerBlastRadius:       return "Shaped Charge (+1 Ring Splash)";
                case Rank3Perk.TighterMaxRangeAccuracy: return "Ballistic Computer (Zero Range Drop)";
                case Rank3Perk.BetterEvasion:           return "Ace Evasion (-18% Hit)";
                case Rank3Perk.BonusArmorDamage:        return "Depleted Rounds (+35% vs Armor)";
                case Rank3Perk.ExtraBombPerPass:        return "Heavy Payload (+1 Bomb Pass)";
                case Rank3Perk.HoverFireNoPenalty:      return "Hover Stabilizers (No Move Penalty)";
                case Rank3Perk.WiderVisionRadius:       return "Wideband Optics (+3 Vision)";
                case Rank3Perk.FasterNavalSpeed:        return "Hydrofoil Boost (+2 Hex Move)";
                case Rank3Perk.BetterSubDetection:      return "Deep Sonar Array";
                case Rank3Perk.ExtraShipArmor:          return "Belt Citadel Armor (+Armor)";
                case Rank3Perk.FasterAircraftLaunch:    return "Deck Catapults";
                case Rank3Perk.HarderToDetect:          return "Silent Running";
                case Rank3Perk.RepairTwoShips:          return "Dual Drydock Cranes";
                case Rank3Perk.ClearMinesMoving:        return "Sweeper Paravanes";
                case Rank3Perk.ExtendedDetection:       return "AEW Long-Range Array (+3 Vision)";
                case Rank3Perk.FasterRefuelTurnaround:  return "Quick Turnaround (-1 Refuel Turn)";
                case Rank3Perk.ShorterStrikeCooldown:   return "Capacitor Bank (-1 Cooldown)";
                case Rank3Perk.TighterDropZone:         return "Pinpoint Retro-Thrusters";
                case Rank3Perk.JamResistant:            return "ECCM Hardened Bus";
                case Rank3Perk.DigOneTurnFaster:        return "Tungsten Bore (+1 Tunnel Speed)";
                case Rank3Perk.ExtraCargoCapacity:      return "Heavy Haulage (+2 Cargo)";
                case Rank3Perk.BuildOneTierFaster:      return "Master Prefab (-1 Build Turn)";
                case Rank3Perk.WiderHealRadius:         return "Field Triage (+1 Heal Radius)";
                case Rank3Perk.HalfRepairTime:          return "Arc-Torch Overdrive (-50% Repair)";
                case Rank3Perk.FasterFieldDefenseBuild: return "Rapid Entrenchment (-1 Defense Build Turn)";
                case Rank3Perk.FasterCheaperRoads:      return "Rapid Paving (-40% Road Stone Cost & 1T Lay)";
                default:                                return "Veteran Training";
            }
        }
    }
}
