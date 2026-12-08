using System;
using System.Collections.Generic;

namespace FactionCommand.Turns
{
    /// <summary>
    /// Wind as jet streams (owner's rework, 2026-12-06): instead of a map-wide breeze, wind lives in straight lanes
    /// that repeat across the map, all flowing one way. Inside a lane:
    ///   - a round fired WITH the stream leaves the barrel faster (and the moving air carries it along);
    ///   - an aircraft that moves WITH the stream is carried extra hexes along it.
    /// Outside the lanes the air is still. Values marked GUESS are placeholders for the owner to tune.
    /// </summary>
    [Serializable]
    public class JetStreamField
    {
        public bool enabled;
        /// <summary>Unit direction the streams flow, on the ground plane (x = east, z = north).</summary>
        public float dirX;
        public float dirZ = 1f;
        /// <summary>Distance between neighbouring lanes, centre to centre (metres).</summary>
        public float period = 30f;
        /// <summary>Where the lane centres sit across the flow (metres along the perpendicular).</summary>
        public float phase;
        /// <summary>Half the lane width (metres).</summary>
        public float halfWidth = 3f;
        /// <summary>Air speed inside a lane (m/s).</summary>
        public float speed = 10f;
        /// <summary>0..1 storm strength: scales the launch boost and how far aircraft are carried.</summary>
        public float strength01 = 0.5f;

        /// <summary>GUESS: a round fired straight down a full-strength stream leaves 35% faster.</summary>
        public const float MaxLaunchBoost = 0.35f;
        /// <summary>GUESS: "with the stream" means within about 60 degrees of its flow.</summary>
        public const float WithStreamDot = 0.5f;

        public SimVec3 Direction => new SimVec3(dirX, 0f, dirZ).Normalized;
        private SimVec3 Across => new SimVec3(-Direction.z, 0f, Direction.x);

        /// <summary>Signed distance from (x, z) to the nearest lane centre line; |result| ≤ period / 2.</summary>
        public float DistanceToNearestLane(float x, float z)
        {
            if (period <= 0.01f) return float.MaxValue;
            float s = x * Across.x + z * Across.z - phase;
            float m = s - (float)Math.Floor(s / period) * period; // 0..period
            return m <= period * 0.5f ? m : m - period;
        }

        /// <summary>Smooth fade from 1.0 at the lane center down to 0.0 at |dist| &gt;= halfWidth.</summary>
        public float EdgeWeight01(float x, float z)
        {
            if (!enabled || halfWidth <= 0.001f) return 0f;
            float d = Math.Abs(DistanceToNearestLane(x, z));
            if (d >= halfWidth) return 0f;
            float t = 1f - d / halfWidth;
            return t * t * (3f - 2f * t);
        }

        public bool Contains(float x, float z)
            => enabled && Math.Abs(DistanceToNearestLane(x, z)) <= halfWidth;

        /// <summary>
        /// Smooth directional aircraft movement budget inside a jet stream (Part D3):
        ///   - Aligned downwind (dot = +1): baseMove * JetAlignedMultiplier (x2)
        ///   - Perpendicular (dot = 0):     baseMove - JetPerpendicularPenalty (-0.5)
        ///   - Opposed (dot = -1):          baseMove - JetOpposedPenalty (-1.0)
        /// Blended smoothly across [-1..+1] and faded toward lane edges (no hard angle thresholds).
        /// </summary>
        public float AircraftMoveBudget(float baseMoveHexes, float x, float z, SimVec3 heading, BalanceTuning tuning = null)
        {
            tuning ??= BalanceTuning.Default;
            float w = EdgeWeight01(x, z);
            if (w <= 0f) return baseMoveHexes;

            float dot = Alignment(heading);
            float alignedTarget = baseMoveHexes * tuning.JetAlignedMultiplier;
            float perpTarget = baseMoveHexes - tuning.JetPerpendicularPenalty;
            float opposedTarget = baseMoveHexes - tuning.JetOpposedPenalty;

            float insideTarget = dot >= 0f
                ? perpTarget + (alignedTarget - perpTarget) * dot
                : perpTarget + (opposedTarget - perpTarget) * (-dot);

            float blended = baseMoveHexes + (insideTarget - baseMoveHexes) * w;
            return Math.Max(1f, blended);
        }

        /// <summary>Air velocity at a point: the stream's flow inside a lane, still air outside.</summary>
        public SimVec3 WindAt(SimVec3 p) => Contains(p.x, p.z) ? Direction * speed : SimVec3.Zero;

        /// <summary>How well a direction of travel lines up with the flow (1 = straight downstream).</summary>
        public float Alignment(SimVec3 travel)
        {
            SimVec3 flat = new SimVec3(travel.x, 0f, travel.z).Normalized;
            return flat.SqrLength < 1e-6f ? 0f : SimVec3.Dot(flat, Direction);
        }

        /// <summary>Muzzle-speed multiplier for a round launched at origin in the given direction.</summary>
        public float LaunchMultiplier(SimVec3 origin, SimVec3 direction)
        {
            if (!Contains(origin.x, origin.z)) return 1f;
            float a = Alignment(direction);
            if (a <= WithStreamDot) return 1f;
            float t = (a - WithStreamDot) / (1f - WithStreamDot);
            return 1f + MaxLaunchBoost * Clamp01(strength01) * t;
        }

        /// <summary>GUESS: aircraft riding a stream are carried 1 extra hex, 2 in a strong one (strength ≥ 0.75).</summary>
        public int CarryHexes => !enabled ? 0 : (strength01 >= 0.75f ? 2 : 1);

        public JetStreamField Clone() => (JetStreamField)MemberwiseClone();

        private static float Clamp01(float v) => v < 0f ? 0f : (v > 1f ? 1f : v);
    }

    public static class JetStreamRules
    {
        public static readonly HexKey[] AxialDirections =
        {
            new HexKey(1, 0), new HexKey(1, -1), new HexKey(0, -1),
            new HexKey(-1, 0), new HexKey(-1, 1), new HexKey(0, 1)
        };

        /// <summary>
        /// Extra hexes an aircraft is carried after its planned move. It qualifies if it ends inside a lane and its last
        /// step went with the stream. Each extra hex is the neighbour that best follows the flow, and it must be free.
        /// </summary>
        public static List<HexKey> CarryPath(JetStreamField field, SimUnit unit, HexKey from, IList<HexKey> path,
                                             IHexPositioner positioner, Func<HexKey, bool> isFree)
        {
            var extra = new List<HexKey>();
            if (field == null || !field.enabled || positioner == null || path == null || path.Count == 0) return extra;
            if (unit.layer != SimLayer.Air) return extra;

            HexKey dest = path[path.Count - 1];
            HexKey prev = path.Count >= 2 ? path[path.Count - 2] : from;
            if (prev == dest) return extra;
            SimVec3 destPos = positioner.PositionFor(unit, dest, unit.layer);
            if (!field.Contains(destPos.x, destPos.z)) return extra;
            SimVec3 step = destPos - positioner.PositionFor(unit, prev, unit.layer);
            if (field.Alignment(step) <= 0.3f) return extra; // GUESS: roughly with the stream, not across or against it

            HexKey cur = dest;
            SimVec3 curPos = destPos;
            for (int i = 0; i < field.CarryHexes; i++)
            {
                HexKey best = cur;
                float bestDot = 0.5f;
                SimVec3 bestPos = curPos;
                foreach (HexKey d in AxialDirections)
                {
                    var n = new HexKey(cur.q + d.q, cur.r + d.r);
                    SimVec3 np = positioner.PositionFor(unit, n, unit.layer);
                    float dot = field.Alignment(np - curPos);
                    if (dot > bestDot) { bestDot = dot; best = n; bestPos = np; }
                }
                if (best == cur || (isFree != null && !isFree(best))) break;
                extra.Add(best);
                cur = best;
                curPos = bestPos;
            }
            return extra;
        }
    }
}
