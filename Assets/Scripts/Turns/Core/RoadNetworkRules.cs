using System;
using System.Collections.Generic;

namespace FactionCommand.Turns
{
    public enum RoadTier
    {
        None = 0,
        DirtRoad = 1,     // Tier 1: Stone/Dirt military road (Builder or Road-Layer)
        PavedHighway = 2, // Tier 2: Upgraded logistics highway (Road-Layer only)
        Damaged = 3       // Raided / blast-wrecked road (slows movement & breaks supply bonus until repaired)
    }

    [Serializable]
    public sealed class RoadTileRecord
    {
        public HexKey hex;
        public int ownerTeamId;
        public RoadTier tier;
        public RoadTier targetTier;
        public int turnsLeft;
        public int hp;
        public int maxHp;

        public bool Complete => turnsLeft <= 0 && tier != RoadTier.None;
    }

    /// <summary>
    /// Roads &amp; Logistics Network rules (Section 5).
    /// - Builders can lay Tier-1 roads early (moderate stone cost &amp; 2 turns) or repair damaged roads.
    /// - Dedicated Road-Layers (Logistics Bay) lay Tier-1 faster &amp; cheaper, and upgrade T1 -> T2 Paved Highways.
    /// - Linked roads boost movement speed for ALL units; enemies can raid/wreck roads to cut supply lines.
    /// </summary>
    public static class RoadNetworkRules
    {
        public static bool CanLayRoad(
            int teamId,
            HexKey site,
            HexKey unitHex,
            bool isRoadLayer,
            bool isBuilder,
            bool hasRoadPerk,
            ResourceStock stock,
            bool siteBuildable,
            RoadTileRecord existing,
            BalanceTuning tuning,
            out RoadTier targetTier,
            out int stoneCost,
            out int buildTurns,
            out string why)
        {
            tuning ??= BalanceTuning.Default;
            targetTier = RoadTier.DirtRoad;
            stoneCost = 0;
            buildTurns = 1;
            why = "";

            if (!isRoadLayer && !isBuilder) { why = "requires a Builder or Road-Layer"; return false; }
            if (HexKey.Distance(site, unitHex) > BaseBuildingRules.BuilderReach) { why = "unit must be on or adjacent to the tile"; return false; }
            if (!siteBuildable) { why = "cannot lay roads on water, lava, or sheer cliff"; return false; }

            if (existing != null && existing.turnsLeft > 0)
            {
                why = "road work is already underway on that tile";
                return false;
            }

            if (existing == null || existing.tier == RoadTier.None || existing.tier == RoadTier.Damaged)
            {
                targetTier = RoadTier.DirtRoad;
                stoneCost = isRoadLayer ? tuning.RoadLayerT1StoneCost : tuning.BuilderRoadStoneCost;
                buildTurns = isRoadLayer ? tuning.RoadLayerT1Turns : tuning.BuilderRoadTurns;
            }
            else if (existing.tier == RoadTier.DirtRoad)
            {
                if (!isRoadLayer) { why = "only a Road-Layer can upgrade to a Paved Highway"; return false; }
                targetTier = RoadTier.PavedHighway;
                stoneCost = tuning.RoadLayerT2StoneCost;
                buildTurns = tuning.RoadLayerT2Turns;
            }
            else
            {
                why = "tile already has a Tier-2 Paved Highway";
                return false;
            }

            if (hasRoadPerk && isRoadLayer)
            {
                stoneCost = Math.Max(1, (int)Math.Round(stoneCost * tuning.RoadPerkCostMultiplier, MidpointRounding.AwayFromZero));
                buildTurns = 1;
            }

            if (stock.stone < stoneCost)
            {
                why = $"need {stoneCost} Stone to lay {targetTier}";
                return false;
            }
            return true;
        }

        public static List<RoadTileRecord> AdvanceRoadConstruction(IEnumerable<RoadTileRecord> roads, BalanceTuning tuning = null)
        {
            tuning ??= BalanceTuning.Default;
            var finished = new List<RoadTileRecord>();
            if (roads == null) return finished;
            foreach (RoadTileRecord r in roads)
            {
                if (r == null || r.turnsLeft <= 0) continue;
                r.turnsLeft--;
                if (r.turnsLeft <= 0)
                {
                    r.tier = r.targetTier != RoadTier.None ? r.targetTier : RoadTier.DirtRoad;
                    r.maxHp = r.tier == RoadTier.PavedHighway ? tuning.RoadT2MaxHp : tuning.RoadT1MaxHp;
                    r.hp = r.maxHp;
                    finished.Add(r);
                }
            }
            return finished;
        }

        /// <summary>Applies raid/blast damage to a road tile. Returns true if road state changed.</summary>
        public static bool DamageRoad(RoadTileRecord r, int damage, BalanceTuning tuning = null)
        {
            if (r == null || r.tier == RoadTier.None || damage <= 0) return false;
            tuning ??= BalanceTuning.Default;
            r.hp = Math.Max(0, r.hp - damage);
            if (r.hp > 0) return true;

            if (r.tier == RoadTier.PavedHighway)
            {
                r.tier = RoadTier.Damaged;
                r.maxHp = Math.Max(2, tuning.RoadT1MaxHp / 2);
                r.hp = r.maxHp;
            }
            else
            {
                r.tier = RoadTier.None;
                r.turnsLeft = 0;
                r.hp = 0;
            }
            return true;
        }

        public static float MovementStepCost(RoadTier tier, BalanceTuning tuning = null)
        {
            tuning ??= BalanceTuning.Default;
            switch (tier)
            {
                case RoadTier.DirtRoad:     return tuning.RoadT1MoveCost;
                case RoadTier.PavedHighway: return tuning.RoadT2MoveCost;
                case RoadTier.Damaged:      return tuning.RoadDamagedMoveCost;
                default:                    return 1.0f;
            }
        }

        public static string RoadLabel(RoadTier tier)
        {
            switch (tier)
            {
                case RoadTier.DirtRoad:     return "STONE ROAD (2.0x MOVE)";
                case RoadTier.PavedHighway: return "PAVED HIGHWAY (2.8x MOVE)";
                case RoadTier.Damaged:      return "RAIDED ROAD (DAMAGED)";
                default:                    return "NONE";
            }
        }
    }
}
