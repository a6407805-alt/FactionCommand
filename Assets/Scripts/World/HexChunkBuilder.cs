using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace FactionCommand.World
{
    /// <summary>
    /// Builds a single multi-submesh procedural Mesh for a 10x10 Heroscape-inspired hex chunk:
    /// beveled hex tops, earthy stepped cliff sides, glossy water hexes, clustered 3D pine trees on hex bases,
    /// tactical rock boulders, and glowing objective rings.
    /// </summary>
    public static class HexChunkBuilder
    {
        // Submesh material slots (matched in InfiniteHexWorld.ChunkMaterials)
        public const int MatWater      = 0;
        public const int MatSandTop    = 1;
        public const int MatSandWall   = 2;
        public const int MatGrassTop   = 3;
        public const int MatEarthWall  = 4;
        public const int MatRockTop    = 5;
        public const int MatRockWall   = 6;
        public const int MatSnowTop    = 7;
        public const int MatTreeTrunk  = 8;
        public const int MatPineDark   = 9;
        public const int MatPineLight  = 10;
        public const int MatForestBase = 11;
        public const int MatObjective  = 12;
        public const int SubmeshCount  = 13;

        private static readonly Vector2[] UnitHex = BuildUnitPointyHex();

        private static Vector2[] BuildUnitPointyHex()
        {
            var pts = new Vector2[6];
            for (int i = 0; i < 6; i++)
            {
                float angleDeg = 60f * i - 30f;
                float rad = angleDeg * Mathf.Deg2Rad;
                pts[i] = new Vector2(Mathf.Cos(rad), Mathf.Sin(rad));
            }
            return pts;
        }

        public static Mesh BuildChunkMesh(long seed, WorldBiomePreset preset, int chunkQ, int chunkR)
        {
            var verts = new List<Vector3>(8192);
            var norms = new List<Vector3>(8192);
            var uvs   = new List<Vector2>(8192);
            var tris  = new List<int>[SubmeshCount];
            for (int i = 0; i < SubmeshCount; i++) tris[i] = new List<int>(1024);

            int qStart = chunkQ * HexMath.ChunkSize;
            int rStart = chunkR * HexMath.ChunkSize;

            for (int dq = 0; dq < HexMath.ChunkSize; dq++)
            {
                for (int dr = 0; dr < HexMath.ChunkSize; dr++)
                {
                    int q = qStart + dq;
                    int r = rStart + dr;
                    HexTileData tile = HexMath.SampleTile(seed, preset, q, r);
                    Vector3 center = HexMath.HexToWorld(q, r, 0f);
                    float topY = tile.TopY;
                    float baseY = -0.35f;

                    int topMat, wallMat;
                    switch (tile.Biome)
                    {
                        case HexBiome.Water:    topMat = MatWater;   wallMat = MatWater;     break;
                        case HexBiome.Sand:     topMat = MatSandTop; wallMat = MatSandWall;  break;
                        case HexBiome.Highland: topMat = MatRockTop; wallMat = MatRockWall;  break;
                        case HexBiome.SnowPeak: topMat = MatSnowTop; wallMat = MatRockWall;  break;
                        default:                topMat = MatGrassTop; wallMat = MatEarthWall; break;
                    }

                    // Heroscape-style beveled hexagonal prism (inset top cap + crisp chamfer + vertical cliff skirt)
                    float outerR = HexMath.HexRadius * 0.965f;
                    float innerR = HexMath.HexRadius * 0.865f;
                    float bevelY = tile.Biome == HexBiome.Water ? topY - 0.03f : topY - 0.075f;

                    AddHexTopCap(verts, norms, uvs, tris[topMat], center, topY, innerR);
                    AddHexBevelRing(verts, norms, uvs, tris[wallMat], center, topY, innerR, bevelY, outerR);

                    if (tile.Biome != HexBiome.Water)
                    {
                        AddHexSkirt(verts, norms, uvs, tris[wallMat], center, bevelY, baseY, outerR);
                    }

                    if (tile.HasForest)
                    {
                        AddForestCluster(verts, norms, uvs, tris, center, topY, tile.TreeVariant, seed, q, r);
                    }
                    else if (tile.HasBoulder)
                    {
                        AddBoulder(verts, norms, uvs, tris[MatRockTop], center, topY, seed, q, r);
                    }
                    else if (tile.HasObjective)
                    {
                        AddObjectiveRing(verts, norms, uvs, tris[MatObjective], center, topY + 0.025f);
                    }
                }
            }

            var mesh = new Mesh
            {
                name = $"HexChunk_{chunkQ}_{chunkR}",
                indexFormat = verts.Count > 65000 ? IndexFormat.UInt32 : IndexFormat.UInt16,
                subMeshCount = SubmeshCount
            };
            mesh.SetVertices(verts);
            mesh.SetNormals(norms);
            mesh.SetUVs(0, uvs);
            for (int i = 0; i < SubmeshCount; i++)
                mesh.SetTriangles(tris[i], i, calculateBounds: false);
            mesh.RecalculateBounds();
            return mesh;
        }

        private static void AddHexTopCap(List<Vector3> verts, List<Vector3> norms, List<Vector2> uvs, List<int> tri, Vector3 c, float y, float r)
        {
            int centerIdx = verts.Count;
            verts.Add(new Vector3(c.x, y, c.z));
            norms.Add(Vector3.up);
            uvs.Add(new Vector2(0.5f, 0.5f));

            for (int i = 0; i < 6; i++)
            {
                Vector2 p = UnitHex[i] * r;
                verts.Add(new Vector3(c.x + p.x, y, c.z + p.y));
                norms.Add(Vector3.up);
                uvs.Add(new Vector2(0.5f + UnitHex[i].x * 0.5f, 0.5f + UnitHex[i].y * 0.5f));
            }

            for (int i = 0; i < 6; i++)
            {
                int a = centerIdx + 1 + i;
                int b = centerIdx + 1 + ((i + 1) % 6);
                tri.Add(centerIdx);
                tri.Add(b);
                tri.Add(a);
            }
        }

        private static void AddHexBevelRing(List<Vector3> verts, List<Vector3> norms, List<Vector2> uvs, List<int> tri,
            Vector3 c, float topY, float innerR, float botY, float outerR)
        {
            for (int i = 0; i < 6; i++)
            {
                int next = (i + 1) % 6;
                Vector3 ti0 = new Vector3(c.x + UnitHex[i].x * innerR, topY, c.z + UnitHex[i].y * innerR);
                Vector3 ti1 = new Vector3(c.x + UnitHex[next].x * innerR, topY, c.z + UnitHex[next].y * innerR);
                Vector3 bo0 = new Vector3(c.x + UnitHex[i].x * outerR, botY, c.z + UnitHex[i].y * outerR);
                Vector3 bo1 = new Vector3(c.x + UnitHex[next].x * outerR, botY, c.z + UnitHex[next].y * outerR);
                AddQuad(verts, norms, uvs, tri, ti0, ti1, bo1, bo0);
            }
        }

        private static void AddHexSkirt(List<Vector3> verts, List<Vector3> norms, List<Vector2> uvs, List<int> tri,
            Vector3 c, float topY, float botY, float r)
        {
            for (int i = 0; i < 6; i++)
            {
                int next = (i + 1) % 6;
                Vector3 t0 = new Vector3(c.x + UnitHex[i].x * r, topY, c.z + UnitHex[i].y * r);
                Vector3 t1 = new Vector3(c.x + UnitHex[next].x * r, topY, c.z + UnitHex[next].y * r);
                Vector3 b0 = new Vector3(c.x + UnitHex[i].x * r, botY, c.z + UnitHex[i].y * r);
                Vector3 b1 = new Vector3(c.x + UnitHex[next].x * r, botY, c.z + UnitHex[next].y * r);
                AddQuad(verts, norms, uvs, tri, t0, t1, b1, b0);
            }
        }

        private static void AddForestCluster(List<Vector3> verts, List<Vector3> norms, List<Vector2> uvs, List<int>[] tris,
            Vector3 c, float topY, int variant, long seed, int q, int r)
        {
            // Heroscape-style raised dark-teal hex forest base rim
            AddHexBevelRing(verts, norms, uvs, tris[MatForestBase], c, topY + 0.08f, HexMath.HexRadius * 0.72f, topY, HexMath.HexRadius * 0.80f);

            // 2 or 3 stylized layered pine trees per forest hex
            int count = (variant == 0) ? 2 : 3;
            for (int i = 0; i < count; i++)
            {
                float ang = (i * (Mathf.PI * 2f / count)) + HexMath.Hash01(seed, q, r, (uint)(800 + i)) * 1.2f;
                float dist = count == 2 ? 0.28f : 0.34f;
                Vector3 basePos = new Vector3(c.x + Mathf.Cos(ang) * dist, topY + 0.04f, c.z + Mathf.Sin(ang) * dist);
                float scale = 0.82f + HexMath.Hash01(seed, q, r, (uint)(850 + i)) * 0.45f;
                int leafMat = (i % 2 == 0) ? MatPineDark : MatPineLight;

                // Trunk
                AddCone(verts, norms, uvs, tris[MatTreeTrunk], basePos, 0.09f * scale, 0.05f * scale, 0.38f * scale, 5);
                // Three stacked conifer tiers
                AddCone(verts, norms, uvs, tris[leafMat], basePos + Vector3.up * (0.28f * scale), 0.34f * scale, 0.02f, 0.56f * scale, 6);
                AddCone(verts, norms, uvs, tris[leafMat], basePos + Vector3.up * (0.60f * scale), 0.26f * scale, 0.01f, 0.52f * scale, 6);
                AddCone(verts, norms, uvs, tris[leafMat], basePos + Vector3.up * (0.88f * scale), 0.17f * scale, 0.005f, 0.44f * scale, 6);
            }
        }

        private static void AddBoulder(List<Vector3> verts, List<Vector3> norms, List<Vector2> uvs, List<int> tri,
            Vector3 c, float topY, long seed, int q, int r)
        {
            float scale = 0.32f + HexMath.Hash01(seed, q, r, 601u) * 0.24f;
            Vector3 pos = new Vector3(c.x, topY, c.z);
            AddCone(verts, norms, uvs, tri, pos, scale * 1.15f, scale * 0.65f, scale * 0.72f, 6);
            AddHexTopCap(verts, norms, uvs, tri, pos, topY + scale * 0.72f, scale * 0.65f);
        }

        private static void AddObjectiveRing(List<Vector3> verts, List<Vector3> norms, List<Vector2> uvs, List<int> tri, Vector3 c, float y)
        {
            AddHexBevelRing(verts, norms, uvs, tri, c, y + 0.03f, HexMath.HexRadius * 0.55f, y, HexMath.HexRadius * 0.76f);
        }

        private static void AddCone(List<Vector3> verts, List<Vector3> norms, List<Vector2> uvs, List<int> tri,
            Vector3 baseCenter, float botR, float topR, float height, int sides)
        {
            for (int i = 0; i < sides; i++)
            {
                float a0 = (i / (float)sides) * Mathf.PI * 2f;
                float a1 = ((i + 1) / (float)sides) * Mathf.PI * 2f;
                Vector3 b0 = baseCenter + new Vector3(Mathf.Cos(a0) * botR, 0f, Mathf.Sin(a0) * botR);
                Vector3 b1 = baseCenter + new Vector3(Mathf.Cos(a1) * botR, 0f, Mathf.Sin(a1) * botR);
                Vector3 t0 = baseCenter + new Vector3(Mathf.Cos(a0) * topR, height, Mathf.Sin(a0) * topR);
                Vector3 t1 = baseCenter + new Vector3(Mathf.Cos(a1) * topR, height, Mathf.Sin(a1) * topR);
                AddQuad(verts, norms, uvs, tri, t0, t1, b1, b0);
            }
        }

        private static void AddQuad(List<Vector3> verts, List<Vector3> norms, List<Vector2> uvs, List<int> tri,
            Vector3 a, Vector3 b, Vector3 c, Vector3 d)
        {
            int idx = verts.Count;
            Vector3 n = Vector3.Cross(b - a, d - a).normalized;
            verts.Add(a); verts.Add(b); verts.Add(c); verts.Add(d);
            norms.Add(n); norms.Add(n); norms.Add(n); norms.Add(n);
            uvs.Add(new Vector2(0f, 1f));
            uvs.Add(new Vector2(1f, 1f));
            uvs.Add(new Vector2(1f, 0f));
            uvs.Add(new Vector2(0f, 0f));
            tri.Add(idx); tri.Add(idx + 1); tri.Add(idx + 2);
            tri.Add(idx); tri.Add(idx + 2); tri.Add(idx + 3);
        }
    }
}
