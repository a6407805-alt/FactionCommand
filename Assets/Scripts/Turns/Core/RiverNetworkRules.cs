using System;
using System.Collections.Generic;

namespace FactionCommand.Turns
{
    public struct RiverTileInfo
    {
        public int flow;
        public int flowDirIndex;   // 0..5 axial direction pointing downstream (-1 = mouth/sink)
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
    /// Deterministic seeded river flow network (Part A2):
    ///  - Springs form at high elevation tiles (&gt;= RiverSourceMinElevation), spaced across the fixed map.
    ///  - Each river flows downhill step-by-step to the lowest strictly-lower (or gently carved equal) neighbor
    ///    until reaching Ocean/Lake, merging into an existing river (tributary), or hitting MapBounds.
    ///  - Accumulates upstream flow per hex for wider downstream rivers, naval passability thresholds, and fords.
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

            // Deterministic highest-elevation + seeded sort so sources spread across mountain ranges
            candidates.Sort((a, b) =>
            {
                int cmp = b.elev.CompareTo(a.elev);
                return cmp != 0 ? cmp : a.hash.CompareTo(b.hash);
            });

            var sources = new List<HexKey>();
            int minSpacing = Math.Max(4, tuning.RiverSourceMinSpacing);
            int maxRivers = Math.Max(4, (bounds.WidthHexes * bounds.HeightHexes) / 480);
            for (int i = 0; i < candidates.Count && sources.Count < maxRivers; i++)
            {
                HexKey h = candidates[i].hex;
                if (HexKey.Distance(h, new HexKey(0, 0)) <= 4) continue; // keep start anchor clean
                bool tooClose = false;
                for (int s = 0; s < sources.Count; s++)
                {
                    if (HexKey.Distance(h, sources[s]) < minSpacing) { tooClose = true; break; }
                }
                if (!tooClose) sources.Add(h);
            }

            // Trace each river downhill, recording segments and merging tributaries!
            var accumFlow = new Dictionary<HexKey, int>();
            var flowDir = new Dictionary<HexKey, int>();
            var chanElev = new Dictionary<HexKey, int>();
            var maxStepFromSource = new Dictionary<HexKey, int>();

            for (int s = 0; s < sources.Count; s++)
            {
                var path = new List<HexKey>();
                var inPath = new HashSet<HexKey>();
                HexKey cur = sources[s];
                int curElev = Math.Max(1, elevSampler(cur));
                int prevDir = -1;

                for (int step = 0; step < 96; step++)
                {
                    if (bounds.enabled && !bounds.ContainsHex(cur)) break;
                    if (isWaterSinkSampler != null && isWaterSinkSampler(cur) && step > 0) break;

                    path.Add(cur);
                    inPath.Add(cur);

                    if (!chanElev.TryGetValue(cur, out int prevChan) || curElev < prevChan)
                        chanElev[cur] = curElev;

                    // If we joined an existing river channel cleanly, transfer accumulated upstream flow downstream & stop tracing!
                    if (step > 0 && accumFlow.ContainsKey(cur))
                    {
                        PropagateAdditionalFlow(cur, step, accumFlow, flowDir);
                        break;
                    }

                    // Pick best downhill neighbor (tie-broken deterministically + gentle momentum so rivers don't zigzag crazily)
                    int bestDir = -1;
                    HexKey bestNb = default;
                    float bestScore = float.MaxValue;
                    int bestElev = curElev;

                    for (int d = 0; d < 6; d++)
                    {
                        var nb = new HexKey(cur.q + AxialDirs[d].q, cur.r + AxialDirs[d].r);
                        if (inPath.Contains(nb)) continue;
                        if (bounds.enabled && !bounds.ContainsHex(nb))
                        {
                            // Reaching map edge cleanly exits!
                            bestDir = d;
                            bestNb = nb;
                            bestElev = 0;
                            bestScore = -999f;
                            break;
                        }
                        if (isWaterSinkSampler != null && isWaterSinkSampler(nb))
                        {
                            bestDir = d;
                            bestNb = nb;
                            bestElev = 0;
                            bestScore = -500f;
                            break;
                        }
                        int ne = elevSampler(nb);
                        // Prefer strictly lower or equal elevation; small penalty for going uphill unless forced out of pocket
                        float uphillPenalty = ne > curElev ? (ne - curElev) * 18f : 0f;
                        float momentum = (prevDir >= 0 && d == prevDir) ? -0.45f : 0f;
                        float jitter = (Hash(seed, nb.q, nb.r, 577u) % 100u) * 0.002f;
                        float score = ne + uphillPenalty + momentum + jitter;
                        if (score < bestScore)
                        {
                            bestScore = score;
                            bestDir = d;
                            bestNb = nb;
                            bestElev = ne;
                        }
                    }

                    if (bestDir < 0) break;
                    flowDir[cur] = bestDir;
                    prevDir = bestDir;
                    if (bounds.enabled && !bounds.ContainsHex(bestNb)) break;
                    if (isWaterSinkSampler != null && isWaterSinkSampler(bestNb)) break;

                    cur = bestNb;
                    curElev = Math.Min(curElev, Math.Max(0, bestElev));
                }

                if (path.Count >= 4)
                {
                    data.Paths.Add(path);
                    for (int i = 0; i < path.Count; i++)
                    {
                        HexKey k = path[i];
                        accumFlow.TryGetValue(k, out int f);
                        accumFlow[k] = f + 1;
                        if (!maxStepFromSource.TryGetValue(k, out int prevS) || i > prevS)
                            maxStepFromSource[k] = i;
                    }
                }
            }

            // Pass 2: Hydrological channel widening (1-hex mountain headwaters -> 2-hex valley midstream -> 2-3 hex lower estuaries)
            var widthTiers = new Dictionary<HexKey, int>(accumFlow.Count * 2);
            var centerlineKeys = new List<HexKey>(accumFlow.Keys);
            for (int c = 0; c < centerlineKeys.Count; c++)
            {
                HexKey h = centerlineKeys[c];
                int f = accumFlow[h];
                int step = maxStepFromSource.TryGetValue(h, out int st) ? st : 0;
                int el = chanElev.TryGetValue(h, out int ce) ? ce : 1;
                int effFlow = f + (step / 8);

                int wTier = 1;
                if (effFlow >= tuning.RiverEstuaryFlowThreshold || (el <= 1 && effFlow >= tuning.RiverWideFlowThreshold))
                    wTier = 3;
                else if (effFlow >= tuning.RiverWideFlowThreshold || (el <= 3 && step >= 7))
                    wTier = 2;

                widthTiers[h] = wTier;
            }

            // Expand widened valley & estuary tiles laterally onto lowest non-cliff adjacent hexes
            var widenedFlanks = new List<(HexKey flank, HexKey center, int flow, int dir, int elev, int wTier)>();
            var claimedFlanks = new HashSet<HexKey>();
            for (int c = 0; c < centerlineKeys.Count; c++)
            {
                HexKey h = centerlineKeys[c];
                int wTier = widthTiers[h];
                if (wTier < 2) continue;

                int dir = flowDir.TryGetValue(h, out int fd) ? fd : 0;
                int el = chanElev.TryGetValue(h, out int ce) ? ce : 1;
                int f = accumFlow[h];
                int flanksNeeded = wTier >= 3 ? 2 : 1;

                // Score lateral neighbor hexes (prefer lowest valley floor perpendicular to flow, never climb steep cliffs)
                var lateralCands = new List<(HexKey nb, float score)>(6);
                for (int d = 0; d < 6; d++)
                {
                    if (d == dir || d == (dir + 3) % 6) continue;
                    var nb = new HexKey(h.q + AxialDirs[d].q, h.r + AxialDirs[d].r);
                    if (bounds.enabled && !bounds.ContainsHex(nb)) continue;
                    if (HexKey.Distance(nb, new HexKey(0, 0)) <= 2) continue; // keep start hex dry
                    if (accumFlow.ContainsKey(nb) || claimedFlanks.Contains(nb)) continue;
                    if (isWaterSinkSampler != null && isWaterSinkSampler(nb)) continue;

                    int ne = elevSampler(nb);
                    if (ne > el + 1) continue; // never carve laterally up into steep mountain/cliff walls
                    float jitter = (Hash(seed, nb.q, nb.r, 1733u) % 100u) * 0.002f;
                    lateralCands.Add((nb, ne + jitter));
                }

                lateralCands.Sort((a, b) => a.score.CompareTo(b.score));
                int added = 0;
                for (int i = 0; i < lateralCands.Count && added < flanksNeeded; i++)
                {
                    HexKey flank = lateralCands[i].nb;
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
                    if (isWaterSinkSampler != null && isWaterSinkSampler(nb)) continue;
                    int ne = elevSampler(nb);
                    if (ne < minDryBank) minDryBank = ne;
                }
                int surf = minDryBank < int.MaxValue ? Math.Max(0, Math.Min(el - 1, minDryBank - 1)) : Math.Max(0, el - 1);
                waterSurfaceElev[h] = surf;
            }

            // Harmonize widened flank water surface with centerline so 2-3 hex wide rivers stay completely flat across their width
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

        private static void PropagateAdditionalFlow(HexKey junction, int delta,
            Dictionary<HexKey, int> accumFlow, Dictionary<HexKey, int> flowDir)
        {
            HexKey cur = junction;
            var guard = new HashSet<HexKey>();
            for (int step = 0; step < 96 && guard.Add(cur); step++)
            {
                if (!accumFlow.TryGetValue(cur, out int curFlow)) break;
                accumFlow[cur] = curFlow + Math.Max(1, delta / 3);
                if (!flowDir.TryGetValue(cur, out int dir) || dir < 0 || dir >= 6) break;
                cur = new HexKey(cur.q + AxialDirs[dir].q, cur.r + AxialDirs[dir].r);
            }
        }

        public static bool IsPassableForGround(RiverTileInfo info, bool hasBridge)
            => hasBridge || info.isFord;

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
