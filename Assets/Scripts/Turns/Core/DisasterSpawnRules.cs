using System;
using System.Collections.Generic;

namespace FactionCommand.Turns
{
    /// <summary>
    /// Pure-C# map-wide random natural disaster spawn selector:
    ///  - Picks uniformly across the entire playable square MapBounds (never anchored on camera focus).
    ///  - Enforces safe exclusion buffers around every live unit and every player/AI base building
    ///    so disasters never materialize directly on top of armies or HQs.
    ///  - Optionally prefers biome-matching tiles (e.g., volcanoes for eruptions, coasts for tsunamis,
    ///    forests/plains for wildfires) while still staying strictly outside the safe buffer.
    /// </summary>
    public static class DisasterSpawnRules
    {
        public static bool TryPickRandomSafeSpawn(
            ulong entropySeed,
            MapBounds bounds,
            IReadOnlyList<HexKey> unitHexes,
            IReadOnlyList<HexKey> baseHexes,
            int minUnitDist,
            int minBaseDist,
            Func<HexKey, bool> preferredBiomePredicate,
            out HexKey chosen)
        {
            chosen = default;
            int minCol = bounds.enabled ? bounds.minCol + 2 : -24;
            int maxCol = bounds.enabled ? bounds.maxCol - 2 : 24;
            int minR = bounds.enabled ? bounds.minR + 2 : -24;
            int maxR = bounds.enabled ? bounds.maxR - 2 : 24;
            int spanCol = Math.Max(1, maxCol - minCol + 1);
            int spanR = Math.Max(1, maxR - minR + 1);

            ulong state = entropySeed ^ 0x9E3779B97F4A7C15UL;
            if (state == 0UL) state = 0x517CC1B727220A95UL;

            bool hasFallback = false;
            HexKey fallback = default;

            // Sample up to 96 random map-wide candidates; prefer biome-matching safe tiles, else any safe tile
            const int maxSamples = 96;
            for (int attempt = 0; attempt < maxSamples; attempt++)
            {
                state = NextU64(state);
                int col = minCol + (int)(state % (ulong)spanCol);
                state = NextU64(state);
                int row = minR + (int)(state % (ulong)spanR);
                MapBounds.OffsetToAxial(col, row, out int q, out int r);
                var cand = new HexKey(q, r);

                if (bounds.enabled && !bounds.ContainsHex(cand)) continue;
                if (!IsOutsideSafeBuffers(cand, unitHexes, baseHexes, minUnitDist, minBaseDist)) continue;

                if (preferredBiomePredicate == null || preferredBiomePredicate(cand))
                {
                    chosen = cand;
                    return true;
                }
                if (!hasFallback)
                {
                    fallback = cand;
                    hasFallback = true;
                }
            }

            if (hasFallback)
            {
                chosen = fallback;
                return true;
            }
            return false;
        }

        public static bool IsOutsideSafeBuffers(
            HexKey cand,
            IReadOnlyList<HexKey> unitHexes,
            IReadOnlyList<HexKey> baseHexes,
            int minUnitDist,
            int minBaseDist)
        {
            if (unitHexes != null && minUnitDist > 0)
            {
                for (int i = 0; i < unitHexes.Count; i++)
                    if (HexKey.Distance(cand, unitHexes[i]) < minUnitDist) return false;
            }
            if (baseHexes != null && minBaseDist > 0)
            {
                for (int i = 0; i < baseHexes.Count; i++)
                    if (HexKey.Distance(cand, baseHexes[i]) < minBaseDist) return false;
            }
            return true;
        }

        private static ulong NextU64(ulong x)
        {
            unchecked
            {
                x ^= x << 13;
                x ^= x >> 7;
                x ^= x << 17;
                return x;
            }
        }
    }
}
