using System;
using System.Collections.Generic;

namespace FactionCommand.Turns
{
    public struct RiverTileInfo
    {
        public int flow;
        public int flowDirIndex;   // 0..5 axial direction pointing downstream (-1 = mouth/exit)
        public int elevation;      // monotonically non-increasing channel height (1+ step below dry banks)
        public int widthTier;      // 1 = narrow headwater stream, 2 = 2-hex valley river, 3 = 2-3 hex lower estuary
        public bool isWide;        // accumulated upstream tributaries >= RiverWideFlowThreshold
        public bool isNavalPassable;
        public bool isFord;        // shallow crossable river ford
    }

    public sealed class RiverNetworkData
    {
        public readonly Dictionary<HexKey, RiverTileInfo> Tiles = new Dictionary<HexKey, RiverTileInfo>();
        public readonly List<List<HexKey>> Paths = new List<List<HexKey>>();

        public bool TryGetTile(int q, int r, out RiverTileInfo info)
            => Tiles.TryGetValue(new HexKey(q, r), out info);

        public bool IsRiver(int q, int r) => Tiles.ContainsKey(new HexKey(q, r));
    }

    /// <summary>
    /// Deterministic hydrological river network (Part A2):
    ///  - Springs form on high terrain (spaced apart) and trace via weighted hydrological Dijkstra/A*
    ///    all the way to a guaranteed exit: an Ocean/Lake sink, a confluence with an existing river
    ///    that reaches an exit, or cleanly off the side of the square map (ZERO dead-end pools!).
    ///  - Follows valleys downhill and curves around ridges; only carves a low saddle if needed to reach an exit.
    ///  - Widens smoothly from 1-hex headwaters -> 2-hex valley midstream -> 2-3 hex lower rivers/estuaries,
    ///    keeping cross-sections flat and strictly below bordering dry banks.
    /// Pure C# (no UnityEngine) so Tools/TurnSimTests tests every rule deterministically.
    /// </summary>
    public static class RiverNetworkRules
    {
        public static readonly HexKey[] AxialDirs =
        {
            new HexKey(1, 0), new HexKey(1, -1), new HexKey(0, -1),
            new HexKey(-1, 0), new HexKey(-1, 1), new HexKey(0, 1)
        };

        public static RiverNetworkData Generate(
            long seed,
            MapBounds bounds,
            Func<HexKey, int> elevSampler,
            Func<HexKey, bool> isWaterSinkSampler,
            BalanceTuning tuning = null)
        {
            var data = new RiverNetworkData();
            if (elevSampler == null) return data;
            tuning ??= BalanceTuning.Default;

            int minCol = bounds.enabled ? bounds.minCol + 3 : -24;
            int maxCol = bounds.enabled ? bounds.maxCol - 3 : 24;
            int minR = bounds.enabled ? bounds.minR + 3 : -24;
            int maxR = bounds.enabled ? bounds.maxR - 3 : 24;

            var candidates = new List<(HexKey hex, int elev, uint hash)>();
            int scanStep = bounds.WidthHexes > 90 ? 4 : 3;
            for (int row = minR; row <= maxR; row += scanStep)
            {
                for (int col = minCol; col <= maxCol; col += scanStep)
                {
                    MapBounds.OffsetToAxial(col, row, out int q, out int r);
                    var h = new HexKey(q, r);
                    if (isWaterSinkSampler != null && isWaterSinkSampler(h)) continue;
                    int e = elevSampler(h);
                    if (e >= tuning.RiverSourceMinElevation)
                    {
                        uint hs = Hash(seed, q, r, 991u);
                        if ((hs % 3u) == 0u)
                            candidates.Add((h, e, hs));
                    }
                }
            }

            // Deterministic highest-elevation + seeded sort so springs spread across mountain ranges
            candidates.Sort((a, b) =>
            {
                int cmp = b.elev.CompareTo(a.elev);
                return cmp != 0 ? cmp : a.hash.CompareTo(b.hash);
            });

            var sources = new List<HexKey>();
            int minSpacing = Math.Max(6, tuning.RiverSourceMinSpacing);
            int maxRivers = Math.Max(3, Math.Min(8, (bounds.WidthHexes * bounds.HeightHexes) / 700));
            for (int i = 0; i < candidates.Count && sources.Count < maxRivers; i++)
            {
                HexKey h = candidates[i].hex;
                if (HexKey.Distance(h, new HexKey(0, 0)) <= 5) continue;
                bool tooClose = false;
                for (int s = 0; s < sources.Count; s++)
                {
                    if (HexKey.Distance(h, sources[s]) < minSpacing) { tooClose = true; break; }
                }
                if (!tooClose) sources.Add(h);
            }

            // Cache elevation & sink lookups for fast hydrological pathfinding
            var elevCache = new Dictionary<HexKey, int>(4096);
            int GetElev(HexKey k)
            {
                if (elevCache.TryGetValue(k, out int v)) return v;
                v = elevSampler(k);
                elevCache[k] = v;
                return v;
            }
            bool IsSink(HexKey k) => isWaterSinkSampler != null && isWaterSinkSampler(k);
            bool IsOnMapEdge(HexKey k)
            {
                if (!bounds.enabled) return Math.Abs(k.q) >= 28 || Math.Abs(k.r) >= 28;
                MapBounds.AxialToOffset(k.q, k.r, out int col, out int row);
                return col <= bounds.minCol || col >= bounds.maxCol || row <= bounds.minR || row >= bounds.maxR;
            }

            // Trace each river via Weighted Hydrological Dijkstra to a GUARANTEED exit (ocean, confluence, or map edge!)
            var accumFlow = new Dictionary<HexKey, int>();
            var flowDir = new Dictionary<HexKey, int>();
            var chanElev = new Dictionary<HexKey, int>();
            var maxStepFromSource = new Dictionary<HexKey, int>();

            for (int s = 0; s < sources.Count; s++)
            {
                HexKey start = sources[s];
                if (accumFlow.ContainsKey(start)) continue;

                List<HexKey> path = FindHydrologicalPathToExit(
                    start, seed, bounds, GetElev, IsSink, IsOnMapEdge, accumFlow);

                if (path == null || path.Count < 4) continue;

                // Enforce monotonically non-increasing elevation from spring to exit
                int runningElev = Math.Max(1, GetElev(path[0]));
                bool mergedIntoExisting = false;
                int mergeIndex = path.Count;

                for (int i = 0; i < path.Count; i++)
                {
                    HexKey cur = path[i];
                    int rawE = Math.Max(0, GetElev(cur));
                    runningElev = Math.Min(runningElev, rawE);

                    if (i > 0 && accumFlow.ContainsKey(cur))
                    {
                        // Joined an existing river that already reaches an exit: propagate discharge downstream & stop!
                        PropagateAdditionalFlow(cur, i, accumFlow, flowDir);
                        mergedIntoExisting = true;
                        mergeIndex = i;
                        break;
                    }

                    if (!chanElev.TryGetValue(cur, out int prevChan) || runningElev < prevChan)
                        chanElev[cur] = runningElev;
                }

                // Store path segments and flow directions
                var finalPath = mergedIntoExisting ? path.GetRange(0, mergeIndex + 1) : path;
                data.Paths.Add(finalPath);

                for (int i = 0; i < finalPath.Count; i++)
                {
                    HexKey k = finalPath[i];
                    if (mergedIntoExisting && i == finalPath.Count - 1) break; // junction already counted in existing trunk

                    accumFlow.TryGetValue(k, out int f);
                    accumFlow[k] = f + 1;
                    if (!maxStepFromSource.TryGetValue(k, out int prevS) || i > prevS)
                        maxStepFromSource[k] = i;

                    if (i + 1 < finalPath.Count)
                    {
                        flowDir[k] = DirectionIndex(k, finalPath[i + 1]);
                    }
                    else
                    {
                        // Exit hex on map edge or ocean border: point outward toward ocean or off the map edge
                        flowDir[k] = FindExitDirection(k, bounds, IsSink);
                    }
                }
            }

            // Pass 2: Smooth hydrological widening along continuous paths (1-hex headwaters -> 2-hex valley -> 2-3 hex mouth)
            var widthTiers = new Dictionary<HexKey, int>(accumFlow.Count * 2);
            var centerlineKeys = new List<HexKey>(accumFlow.Keys);
            for (int c = 0; c < centerlineKeys.Count; c++)
            {
                HexKey h = centerlineKeys[c];
                int f = accumFlow[h];
                int step = maxStepFromSource.TryGetValue(h, out int st) ? st : 0;
                int el = chanElev.TryGetValue(h, out int ce) ? ce : 1;
                int effFlow = f + (step / 9);

                int wTier = 1;
                if (step >= 10 && (effFlow >= tuning.RiverEstuaryFlowThreshold || (el <= 1 && effFlow >= tuning.RiverWideFlowThreshold)))
                    wTier = 3;
                else if (step >= 5 && (effFlow >= tuning.RiverWideFlowThreshold || el <= 3))
                    wTier = 2;

                widthTiers[h] = wTier;
            }

            // Expand widened valley & estuary hexes cleanly along one consistent valley flank (never random dead-end blobs)
            var widenedFlanks = new List<(HexKey flank, HexKey center, int flow, int dir, int elev, int wTier)>();
            var claimedFlanks = new HashSet<HexKey>();
            for (int c = 0; c < centerlineKeys.Count; c++)
            {
                HexKey h = centerlineKeys[c];
                int wTier = widthTiers[h];
                if (wTier < 2) continue;

                int dir = flowDir.TryGetValue(h, out int fd) && fd >= 0 ? fd : 0;
                int el = chanElev.TryGetValue(h, out int ce) ? ce : 1;
                int f = accumFlow[h];
                int flanksNeeded = wTier >= 3 ? 2 : 1;

                // Strictly pick left/right perpendicular flanks relative to downstream direction so width stays sleek & uniform
                int leftDir = (dir + 1) % 6;
                int rightDir = (dir + 5) % 6;
                int[] sideDirs = { leftDir, rightDir };

                var sideCands = new List<(HexKey nb, float score)>(2);
                for (int si = 0; si < sideDirs.Length; si++)
                {
                    int d = sideDirs[si];
                    var nb = new HexKey(h.q + AxialDirs[d].q, h.r + AxialDirs[d].r);
                    if (bounds.enabled && !bounds.ContainsHex(nb)) continue;
                    if (HexKey.Distance(nb, new HexKey(0, 0)) <= 2) continue;
                    if (accumFlow.ContainsKey(nb) || claimedFlanks.Contains(nb)) continue;
                    if (IsSink(nb)) continue;

                    int ne = GetElev(nb);
                    if (ne > el + 1) continue; // never carve laterally into steep cliffs
                    // Slight preference for consistent left bank on tier-2 so river doesn't zig-zag side to side
                    float bias = si == 0 ? 0f : 0.15f;
                    sideCands.Add((nb, ne + bias));
                }

                sideCands.Sort((a, b) => a.score.CompareTo(b.score));
                int added = 0;
                for (int i = 0; i < sideCands.Count && added < flanksNeeded; i++)
                {
                    HexKey flank = sideCands[i].nb;
                    claimedFlanks.Add(flank);
                    widenedFlanks.Add((flank, h, Math.Max(f, tuning.RiverWideFlowThreshold), dir, el, wTier));
                    added++;
                }
            }

            for (int i = 0; i < widenedFlanks.Count; i++)
            {
                var wf = widenedFlanks[i];
                accumFlow[wf.flank] = wf.flow;
                flowDir[wf.flank] = wf.dir;
                chanElev[wf.flank] = wf.elev;
                widthTiers[wf.flank] = wf.wTier;
            }

            // Pass 3: Lock every river tile 1+ step below its lowest bordering dry bank while keeping wide cross-sections flat
            var waterSurfaceElev = new Dictionary<HexKey, int>(accumFlow.Count);
            foreach (KeyValuePair<HexKey, int> kv in accumFlow)
            {
                HexKey h = kv.Key;
                int el = chanElev.TryGetValue(h, out int ce) ? ce : 1;
                int minDryBank = int.MaxValue;
                for (int d = 0; d < 6; d++)
                {
                    var nb = new HexKey(h.q + AxialDirs[d].q, h.r + AxialDirs[d].r);
                    if (accumFlow.ContainsKey(nb)) continue;
                    if (IsSink(nb)) continue;
                    if (bounds.enabled && !bounds.ContainsHex(nb)) continue;
                    int ne = GetElev(nb);
                    if (ne < minDryBank) minDryBank = ne;
                }
                int surf = minDryBank < int.MaxValue ? Math.Max(0, Math.Min(el - 1, minDryBank - 1)) : Math.Max(0, el - 1);
                waterSurfaceElev[h] = surf;
            }

            // Harmonize widened flank water surface with centerline so 2-3 hex wide rivers stay flat across their width
            for (int i = 0; i < widenedFlanks.Count; i++)
            {
                var wf = widenedFlanks[i];
                int sharedSurf = Math.Min(waterSurfaceElev[wf.center], waterSurfaceElev[wf.flank]);
                waterSurfaceElev[wf.center] = sharedSurf;
                waterSurfaceElev[wf.flank] = sharedSurf;
            }

            // Finalize RiverTileInfo (wider downstream, naval passability, spaced shallow fords on narrow streams only)
            foreach (KeyValuePair<HexKey, int> kv in accumFlow)
            {
                HexKey h = kv.Key;
                int f = kv.Value;
                int dir = flowDir.TryGetValue(h, out int fd) ? fd : -1;
                int surfElev = waterSurfaceElev.TryGetValue(h, out int se) ? se : 0;
                int wTier = widthTiers.TryGetValue(h, out int wt) ? wt : 1;
                bool isWide = wTier >= 2 || f >= tuning.RiverWideFlowThreshold;
                bool isNaval = isWide || f >= tuning.RiverNavalMinFlow;
                bool ford = wTier == 1
                    && !claimedFlanks.Contains(h)
                    && f <= tuning.RiverFordMaxFlow
                    && (Hash(seed, h.q, h.r, 1213u) % (uint)Math.Max(3, tuning.RiverFordSpacing)) == 0u;

                data.Tiles[h] = new RiverTileInfo
                {
                    flow = f,
                    flowDirIndex = dir,
                    elevation = surfElev,
                    widthTier = wTier,
                    isWide = isWide,
                    isNavalPassable = isNaval,
                    isFord = ford
                };
            }

            return data;
        }

        private static List<HexKey> FindHydrologicalPathToExit(
            HexKey start,
            long seed,
            MapBounds bounds,
            Func<HexKey, int> getElev,
            Func<HexKey, bool> isSink,
            Func<HexKey, bool> isOnMapEdge,
            Dictionary<HexKey, int> existingRivers)
        {
            var gCost = new Dictionary<HexKey, float>(512);
            var cameFrom = new Dictionary<HexKey, HexKey>(512);
            var closed = new HashSet<HexKey>();
            var heap = new MinHeap();

            gCost[start] = 0f;
            heap.Push(start, 0f);

            HexKey goal = default;
            bool found = false;
            int maxExpanded = 4096;

            while (heap.Count > 0 && maxExpanded-- > 0)
            {
                HexKey cur = heap.Pop();
                if (!closed.Add(cur)) continue;

                // Goal reached: map edge, ocean/lake sink, or confluence with an existing river that exits!
                if (!cur.Equals(start) && (isOnMapEdge(cur) || isSink(cur) || existingRivers.ContainsKey(cur)))
                {
                    goal = cur;
                    found = true;
                    break;
                }

                float curG = gCost[cur];
                int curElev = Math.Max(0, getElev(cur));
                bool hasPrev = cameFrom.TryGetValue(cur, out HexKey prev);
                int prevDir = hasPrev ? DirectionIndex(prev, cur) : -1;

                for (int d = 0; d < 6; d++)
                {
                    var nb = new HexKey(cur.q + AxialDirs[d].q, cur.r + AxialDirs[d].r);
                    if (closed.Contains(nb)) continue;
                    if (bounds.enabled && !bounds.ContainsHex(nb)) continue;
                    if (HexKey.Distance(nb, new HexKey(0, 0)) <= 2) continue; // keep start anchor dry

                    int ne = Math.Max(0, getElev(nb));
                    float stepCost;
                    if (isSink(nb) || existingRivers.ContainsKey(nb))
                    {
                        stepCost = 0.25f; // strongly attract toward natural ocean sinks & river confluences
                    }
                    else
                    {
                        float uphill = ne > curElev ? (ne - curElev) * 14.0f : 0f;
                        float elevBias = ne * 0.30f;
                        float turnCost = (prevDir >= 0 && d != prevDir) ? 0.35f : 0f;
                        float meander = (Hash(seed, nb.q, nb.r, 577u) % 100u) * 0.0035f;
                        stepCost = 1.0f + uphill + elevBias + turnCost + meander;
                    }

                    float ng = curG + stepCost;
                    if (!gCost.TryGetValue(nb, out float oldG) || ng < oldG)
                    {
                        gCost[nb] = ng;
                        cameFrom[nb] = cur;
                        // Gentle distance-to-edge heuristic keeps search fast without forcing unnaturally straight lines
                        float hEdge = DistToNearestEdge(nb, bounds) * 0.35f;
                        heap.Push(nb, ng + hEdge);
                    }
                }
            }

            if (!found) return null;

            var path = new List<HexKey>();
            HexKey trace = goal;
            // If goal is an ocean sink hex itself, stop at the last river hex right before entering the ocean
            if (isSink(trace) && cameFrom.TryGetValue(trace, out HexKey beforeSink))
                trace = beforeSink;

            var guard = new HashSet<HexKey>();
            while (guard.Add(trace))
            {
                path.Add(trace);
                if (trace.Equals(start)) break;
                if (!cameFrom.TryGetValue(trace, out trace)) break;
            }
            path.Reverse();
            return path;
        }

        private static int DistToNearestEdge(HexKey h, MapBounds bounds)
        {
            if (!bounds.enabled) return Math.Max(0, 28 - Math.Max(Math.Abs(h.q), Math.Abs(h.r)));
            MapBounds.AxialToOffset(h.q, h.r, out int col, out int row);
            int dCol = Math.Min(col - bounds.minCol, bounds.maxCol - col);
            int dRow = Math.Min(row - bounds.minR, bounds.maxR - row);
            return Math.Max(0, Math.Min(dCol, dRow));
        }

        private static int DirectionIndex(HexKey from, HexKey to)
        {
            int dq = to.q - from.q;
            int dr = to.r - from.r;
            for (int d = 0; d < 6; d++)
                if (AxialDirs[d].q == dq && AxialDirs[d].r == dr) return d;
            return 0;
        }

        private static int FindExitDirection(HexKey exitHex, MapBounds bounds, Func<HexKey, bool> isSink)
        {
            for (int d = 0; d < 6; d++)
            {
                var nb = new HexKey(exitHex.q + AxialDirs[d].q, exitHex.r + AxialDirs[d].r);
                if (bounds.enabled && !bounds.ContainsHex(nb)) return d;
                if (isSink(nb)) return d;
            }
            return 0;
        }

        private static void PropagateAdditionalFlow(HexKey junction, int delta,
            Dictionary<HexKey, int> accumFlow, Dictionary<HexKey, int> flowDir)
        {
            HexKey cur = junction;
            var guard = new HashSet<HexKey>();
            for (int step = 0; step < 128 && guard.Add(cur); step++)
            {
                if (!accumFlow.TryGetValue(cur, out int curFlow)) break;
                accumFlow[cur] = curFlow + Math.Max(1, delta / 3);
                if (!flowDir.TryGetValue(cur, out int dir) || dir < 0 || dir >= 6) break;
                cur = new HexKey(cur.q + AxialDirs[dir].q, cur.r + AxialDirs[dir].r);
            }
        }

        public static bool IsPassableForGround(RiverTileInfo info, bool hasBridge)
            => hasBridge || info.isFord;

        private sealed class MinHeap
        {
            private readonly List<(HexKey key, float prio)> _items = new List<(HexKey, float)>(512);
            public int Count => _items.Count;

            public void Push(HexKey key, float prio)
            {
                _items.Add((key, prio));
                int i = _items.Count - 1;
                while (i > 0)
                {
                    int p = (i - 1) >> 1;
                    if (_items[p].prio <= _items[i].prio) break;
                    var tmp = _items[p]; _items[p] = _items[i]; _items[i] = tmp;
                    i = p;
                }
            }

            public HexKey Pop()
            {
                HexKey top = _items[0].key;
                int last = _items.Count - 1;
                _items[0] = _items[last];
                _items.RemoveAt(last);
                int i = 0;
                while (true)
                {
                    int l = (i << 1) + 1;
                    int r = l + 1;
                    int smallest = i;
                    if (l < _items.Count && _items[l].prio < _items[smallest].prio) smallest = l;
                    if (r < _items.Count && _items[r].prio < _items[smallest].prio) smallest = r;
                    if (smallest == i) break;
                    var tmp = _items[i]; _items[i] = _items[smallest]; _items[smallest] = tmp;
                    i = smallest;
                }
                return top;
            }
        }

        private static uint Hash(long seed, int q, int r, uint salt)
        {
            unchecked
            {
                ulong h = (ulong)seed ^ 0x9E3779B97F4A7C15UL;
                h ^= (ulong)(uint)q * 0xBF58476D1CE4E5B9UL;
                h ^= (ulong)(uint)r * 0x94D049BB133111EBUL;
                h ^= salt * 0xD6E8FEB86659FD93UL;
                h ^= h >> 30;
                h *= 0xBF58476D1CE4E5B9UL;
                h ^= h >> 27;
                h *= 0x94D049BB133111EBUL;
                h ^= h >> 31;
                return (uint)(h & 0xFFFFFFFFUL);
            }
        }
    }
}
