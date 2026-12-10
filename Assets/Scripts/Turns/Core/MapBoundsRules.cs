using System;

namespace FactionCommand.Turns
{
    public enum MapSizePreset
    {
        Small = 0,
        Medium = 1,
        Large = 2
    }

    /// <summary>
    /// Fixed seeded rectangular offset-hex map bounds and perimeter wall framing (Part C1 &amp; C2).
    /// Uses pointy-top odd-r offset columns: col = q + FloorDiv(r, 2).
    /// Pure C# (no UnityEngine) so ballistics, vision, pathing, and minimap share exact boundaries.
    /// </summary>
    [Serializable]
    public struct MapBounds
    {
        public bool enabled;
        public MapSizePreset preset;
        public int minCol;
        public int maxCol;
        public int minR;
        public int maxR;
        public float minWorldX;
        public float maxWorldX;
        public float minWorldZ;
        public float maxWorldZ;
        public float wallHeight;

        private const float HexRadius = 1.0f;
        private const float Sqrt3 = 1.73205080757f;

        public int WidthHexes => maxCol - minCol + 1;
        public int HeightHexes => maxR - minR + 1;

        public static MapBounds ForPreset(MapSizePreset size, BalanceTuning tuning = null)
        {
            tuning ??= BalanceTuning.Default;
            int half;
            switch (size)
            {
                case MapSizePreset.Large:  half = Math.Max(20, tuning.MapLargeHalfExtent); break;
                case MapSizePreset.Medium: half = Math.Max(15, tuning.MapMediumHalfExtent); break;
                default:                   half = Math.Max(12, tuning.MapSmallHalfExtent); break;
            }
            // True 1:1 world-space square: hex row pitch (1.5) is narrower than column pitch (sqrt(3)),
            // so scale halfR by sqrt(3)/1.5 (~1.1547) to fill the square minimap corner-to-corner with zero distortion!
            int halfR = Math.Max(half, (int)Math.Round(half * (Sqrt3 / 1.5f)));
            float wxMin = HexRadius * Sqrt3 * (-half - 0.50f);
            float wxMax = HexRadius * Sqrt3 * (half + 0.95f);
            float wzMin = HexRadius * 1.5f * -halfR - 0.85f;
            float wzMax = HexRadius * 1.5f * halfR + 0.85f;
            return new MapBounds
            {
                enabled = true,
                preset = size,
                minCol = -half,
                maxCol = half,
                minR = -halfR,
                maxR = halfR,
                minWorldX = wxMin,
                maxWorldX = wxMax,
                minWorldZ = wzMin,
                maxWorldZ = wzMax,
                wallHeight = Math.Max(20f, tuning.BorderWallHeightMetres)
            };
        }

        public static int FloorDiv(int a, int b)
        {
            int q = a / b;
            int rem = a % b;
            if (rem != 0 && ((a < 0) ^ (b < 0))) q--;
            return q;
        }

        public static void AxialToOffset(int q, int r, out int col, out int row)
        {
            col = q + FloorDiv(r, 2);
            row = r;
        }

        public static void OffsetToAxial(int col, int row, out int q, out int r)
        {
            q = col - FloorDiv(row, 2);
            r = row;
        }

        public bool ContainsHex(int q, int r)
        {
            if (!enabled) return true;
            AxialToOffset(q, r, out int col, out int row);
            return col >= minCol && col <= maxCol && row >= minR && row <= maxR;
        }

        public bool ContainsHexWithMargin(int q, int r, int extraHexes)
        {
            if (!enabled) return true;
            AxialToOffset(q, r, out int col, out int row);
            return col >= minCol - extraHexes && col <= maxCol + extraHexes
                && row >= minR - extraHexes && row <= maxR + extraHexes;
        }

        public bool ContainsHex(HexKey h) => ContainsHex(h.q, h.r);

        public bool ContainsWorld(float x, float z)
        {
            if (!enabled) return true;
            return x >= minWorldX && x <= maxWorldX && z >= minWorldZ && z <= maxWorldZ;
        }

        public void ClampWorld(ref float x, ref float z, float margin = 0f)
        {
            if (!enabled) return;
            float minX = Math.Min(minWorldX + margin, (minWorldX + maxWorldX) * 0.5f);
            float maxX = Math.Max(maxWorldX - margin, (minWorldX + maxWorldX) * 0.5f);
            float minZ = Math.Min(minWorldZ + margin, (minWorldZ + maxWorldZ) * 0.5f);
            float maxZ = Math.Max(maxWorldZ - margin, (minWorldZ + maxWorldZ) * 0.5f);
            if (x < minX) x = minX;
            if (x > maxX) x = maxX;
            if (z < minZ) z = minZ;
            if (z > maxZ) z = maxZ;
        }

        public void NormalizedUV(float worldX, float worldZ, out float u, out float v)
        {
            float w = Math.Max(1f, maxWorldX - minWorldX);
            float h = Math.Max(1f, maxWorldZ - minWorldZ);
            u = Clamp01((worldX - minWorldX) / w);
            v = Clamp01((worldZ - minWorldZ) / h);
        }

        public void UvToWorld(float u, float v, out float worldX, out float worldZ)
        {
            worldX = minWorldX + Clamp01(u) * (maxWorldX - minWorldX);
            worldZ = minWorldZ + Clamp01(v) * (maxWorldZ - minWorldZ);
        }

        private static float Clamp01(float val) => val < 0f ? 0f : (val > 1f ? 1f : val);
    }
}
