using System;
using System.Collections.Generic;

namespace FactionCommand.Turns
{
    public sealed class NaturalPathNetwork
    {
        public readonly HashSet<HexKey> PathHexes = new HashSet<HexKey>();

        public int Count => PathHexes.Count;

        public bool IsPath(int q, int r) => PathHexes.Contains(new HexKey(q, r));
        public bool IsPath(HexKey h) => PathHexes.Contains(h);
    }

    /// <summary>
    /// Deterministic overland natural-trail generator (pure C#, no UnityEngine).
    /// Connects regional map hubs across passable land &amp; river fords along gentle ±1 slopes,
    /// naturally branching along shared trunk trails so ground units move faster overland.
    /// </summary>
    public static class NaturalPathRules
    {
        private static readonly HexKey[] Dirs =
        {
            new HexKey(1, 0), new HexKey(0, 1), new HexKey(-1, 1),
            new HexKey(-1, 0), new HexKey(0, -1), new HexKey(1, -1)
        };

        public static NaturalPathNetwork Generate(
            long seed,
            MapBounds bounds,
            Func<HexKey, int> elevationOf,
            Func<HexKey, bool> isTraversableLand,
            Func<HexKey, bool> isRiverFord,
            BalanceTuning tuning = null)
        {
            var net = new NaturalPathNetwork();
            if (!bounds.enabled || elevationOf == null || isTraversableLand == null) return net;
            tuning ??= BalanceTuning.Default;

            int spacing = Math.Max(10, tuning.NaturalPathHubSpacing);
            var hubs = new List<HexKey>();

            bool CanUse(HexKey k) => bounds.ContainsHex(k) && (isTraversableLand(k) || (isRiverFord != null && isRiverFord(k)));

            HexKey SnapHub(HexKey raw)
            {
                if (CanUse(raw)) return raw;
                for (int rad = 1; rad <= 4; rad++)
                {
                    for (int d = 0; d < 6; d++)
                    {
                        var c = new HexKey(raw.q + Dirs[d].q * rad, raw.r + Dirs[d].r * rad);
                        if (CanUse(c)) return c;
                    }
                }
                return raw;
            }

            HexKey centerHub = SnapHub(new HexKey(0, 0));
            if (CanUse(centerHub)) hubs.Add(centerHub);

            int minCol = bounds.minCol + 4;
            int maxCol = bounds.maxCol - 4;
            int minR = bounds.minR + 4;
            int maxR = bounds.maxR - 4;

            for (int r = minR; r <= maxR; r += spacing)
            {
                for (int col = minCol; col <= maxCol; col += spacing)
                {
                    uint h = Hash(seed, col, r);
                    int jCol = col + (int)(h % 5u) - 2;
                    int jR = r + (int)((h >> 4) % 5u) - 2;
                    MapBounds.OffsetToAxial(jCol, jR, out int q, out int row);
                    HexKey cand = SnapHub(new HexKey(q, row));
                    if (!CanUse(cand)) continue;
                    bool tooClose = false;
                    for (int i = 0; i < hubs.Count; i++)
                        if (HexKey.Distance(cand, hubs[i]) < 7) { tooClose = true; break; }
                    if (!tooClose) hubs.Add(cand);
                }
            }

            if (hubs.Count < 2) return net;

            // Connect each hub to up to 2 nearest unlinked hubs within regional range
            int maxPairDist = (int)(spacing * 1.85f);
            for (int i = 0; i < hubs.Count; i++)
            {
                HexKey a = hubs[i];
                var cands = new List<(HexKey hub, int dist)>();
                for (int j = i + 1; j < hubs.Count; j++)
                {
                    int dist = HexKey.Distance(a, hubs[j]);
                    if (dist <= maxPairDist) cands.Add((hubs[j], dist));
                }
                cands.Sort((x, y) => x.dist.CompareTo(y.dist));
                int links = Math.Min(2, cands.Count);
                for (int k = 0; k < links; k++)
                    CarveAStarTrail(a, cands[k].hub, bounds, elevationOf, isTraversableLand, isRiverFord, net);
            }

            return net;
        }

        private static void CarveAStarTrail(
            HexKey start,
            HexKey goal,
            MapBounds bounds,
            Func<HexKey, int> elevationOf,
            Func<HexKey, bool> isTraversableLand,
            Func<HexKey, bool> isRiverFord,
            NaturalPathNetwork net)
        {
            var open = new List<HexKey> { start };
            var cameFrom = new Dictionary<HexKey, HexKey>();
            var gScore = new Dictionary<HexKey, float> { [start] = 0f };
            var fScore = new Dictionary<HexKey, float> { [start] = HexKey.Distance(start, goal) * 0.45f };
            var closed = new HashSet<HexKey>();

            int expanded = 0;
            while (open.Count > 0 && expanded < 1400)
            {
                int bestIdx = 0;
                float bestF = fScore[open[0]];
                for (int i = 1; i < open.Count; i++)
                {
                    float f = fScore[open[i]];
                    if (f < bestF) { bestF = f; bestIdx = i; }
                }

                HexKey cur = open[bestIdx];
                if (cur == goal)
                {
                    HexKey step = goal;
                    while (true)
                    {
                        if (isTraversableLand(step)) net.PathHexes.Add(step);
                        if (step == start) break;
                        if (!cameFrom.TryGetValue(step, out step)) break;
                    }
                    return;
                }

                open.RemoveAt(bestIdx);
                closed.Add(cur);
                expanded++;

                int curEl = elevationOf(cur);
                for (int d = 0; d < 6; d++)
                {
                    var nb = new HexKey(cur.q + Dirs[d].q, cur.r + Dirs[d].r);
                    if (closed.Contains(nb) || !bounds.ContainsHex(nb)) continue;
                    bool ford = isRiverFord != null && isRiverFord(nb);
                    bool land = isTraversableLand(nb);
                    if (!land && !ford) continue;

                    int nbEl = elevationOf(nb);
                    int slope = Math.Abs(nbEl - curEl);
                    if (slope > 1) continue;

                    float stepCost = net.PathHexes.Contains(nb) ? 0.45f
                                   : (ford ? 0.85f : 1.0f + slope * 0.35f);
                    float tentativeG = gScore[cur] + stepCost;
                    if (!gScore.TryGetValue(nb, out float prevG) || tentativeG < prevG)
                    {
                        cameFrom[nb] = cur;
                        gScore[nb] = tentativeG;
                        fScore[nb] = tentativeG + HexKey.Distance(nb, goal) * 0.45f;
                        if (!open.Contains(nb)) open.Add(nb);
                    }
                }
            }
        }

        private static uint Hash(long seed, int col, int row)
        {
            unchecked
            {
                ulong h = (ulong)seed ^ 0x517CC1B727220A95UL;
                h ^= (ulong)(uint)col * 0xBF58476D1CE4E5B9UL;
                h ^= (ulong)(uint)row * 0x94D049BB133111EBUL;
                h ^= h >> 30;
                h *= 0xBF58476D1CE4E5B9UL;
                h ^= h >> 27;
                return (uint)(h & 0xFFFFFFFFUL);
            }
        }
    }
}
