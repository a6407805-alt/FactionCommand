using System;
using System.Collections.Generic;

namespace FactionCommand.Turns
{
    public enum PopPoolKind
    {
        CombatAndSupport = 0,
        LogisticsAndEngineering = 1
    }

    public struct PopCapSnapshot
    {
        public int totalUsed;
        public int effectiveTotalCap;
        public int hardTotalCeiling;
        public int combatSupportUsed;
        public int combatSupportMax;
        public int logisticsEngUsed;
        public int logisticsEngMax;
        public int buildersUsed;
        public int buildersMax;
    }

    /// <summary>
    /// Population cap &amp; split pool rules (Section 6):
    ///   - Hard total ceiling: 250 owned units (raised from baseline 30 by building/upgrading Houses).
    ///   - Combat + non-engineer Support pool: max 200.
    ///   - Logistics + Builders + Combat Engineers pool: max 50.
    ///   - Builder hard sub-cap: max 10 (starting Builder counts toward both 10 Builders and 50 Logistics/Eng).
    /// </summary>
    public static class PopulationCapRules
    {
        public static PopPoolKind ClassifyPool(UnitRoleTag role)
        {
            switch (role)
            {
                case UnitRoleTag.Logistics:
                case UnitRoleTag.Builder:
                case UnitRoleTag.CombatEngineer:
                    return PopPoolKind.LogisticsAndEngineering;
                default:
                    return PopPoolKind.CombatAndSupport;
            }
        }

        public static int ComputeEffectiveTotalCap(int teamId, IEnumerable<PlacedBuilding> buildings, BalanceTuning tuning = null)
        {
            tuning ??= BalanceTuning.Default;
            int raw = BaseBuildingRules.ComputePopCap(teamId, buildings, tuning);
            return Math.Min(Math.Max(1, tuning.MaxTotalPopCap), raw);
        }

        public static PopCapSnapshot BuildSnapshot(
            int teamId,
            IEnumerable<(UnitRoleTag role, int popCost, bool isHq)> teamUnits,
            IEnumerable<PlacedBuilding> buildings,
            BalanceTuning tuning = null)
        {
            tuning ??= BalanceTuning.Default;
            var snap = new PopCapSnapshot
            {
                effectiveTotalCap = ComputeEffectiveTotalCap(teamId, buildings, tuning),
                hardTotalCeiling = Math.Max(1, tuning.MaxTotalPopCap),
                combatSupportMax = Math.Max(1, tuning.MaxCombatSupportPop),
                logisticsEngMax = Math.Max(1, tuning.MaxLogisticsEngPop),
                buildersMax = Math.Max(1, tuning.MaxBuilderCount)
            };

            if (teamUnits != null)
            {
                foreach (var (role, popCost, isHq) in teamUnits)
                {
                    if (isHq) continue;
                    int cost = Math.Max(1, popCost);
                    snap.totalUsed += cost;
                    if (ClassifyPool(role) == PopPoolKind.LogisticsAndEngineering)
                    {
                        snap.logisticsEngUsed += cost;
                        if (role == UnitRoleTag.Builder) snap.buildersUsed += 1;
                    }
                    else
                    {
                        snap.combatSupportUsed += cost;
                    }
                }
            }
            return snap;
        }

        public static bool CanAddUnit(PopCapSnapshot snap, UnitRoleTag role, int popCost, out string reason)
        {
            reason = "";
            int cost = Math.Max(1, popCost);

            if (snap.totalUsed + cost > snap.effectiveTotalCap)
            {
                reason = snap.effectiveTotalCap < snap.hardTotalCeiling
                    ? $"Pop Cap reached ({snap.totalUsed}/{snap.effectiveTotalCap}, max {snap.hardTotalCeiling}) — build or upgrade Houses!"
                    : $"Maximum army ceiling reached ({snap.totalUsed}/{snap.hardTotalCeiling})!";
                return false;
            }

            PopPoolKind pool = ClassifyPool(role);
            if (pool == PopPoolKind.CombatAndSupport)
            {
                if (snap.combatSupportUsed + cost > snap.combatSupportMax)
                {
                    reason = $"Combat & Support pool full ({snap.combatSupportUsed}/{snap.combatSupportMax})!";
                    return false;
                }
            }
            else
            {
                if (snap.logisticsEngUsed + cost > snap.logisticsEngMax)
                {
                    reason = $"Logistics & Engineering pool full ({snap.logisticsEngUsed}/{snap.logisticsEngMax})!";
                    return false;
                }
                if (role == UnitRoleTag.Builder && snap.buildersUsed + 1 > snap.buildersMax)
                {
                    reason = $"Builder hard cap reached ({snap.buildersUsed}/{snap.buildersMax})!";
                    return false;
                }
            }

            return true;
        }
    }
}
