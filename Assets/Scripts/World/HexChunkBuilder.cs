using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace FactionCommand.World
{
    /// <summary>
    /// Builds a single multi-submesh Mesh for a 10x10 Heroscape-inspired hex chunk by baking
    /// real Blender-sculpted FBX hex tiles, notched teal forest bases with flocked pine trees,
    /// and sculpted boulders (loaded from Assets/Resources/HexMeshes/) directly into each chunk.
    /// Automatically falls back to clean procedural geometry if any FBX is missing.
    /// </summary>
    public static class HexChunkBuilder
    {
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
        public const int MatForestBase  = 11;
        public const int MatObjective   = 12;
        public const int MatRavineFloor = 13;
        public const int MatRavineWall  = 14;
        public const int MatDuneTop     = 15;
        public const int MatDeepOcean   = 16;
        public const int MatSwampTop    = 17;
        public const int MatBadlandsTop = 18;
        public const int MatVolcanoRock = 19;
        public const int MatLavaGlow    = 20;
        public const int MatFrozenIce   = 21;
        public const int MatTunnelEarth = 22;
        public const int SubmeshCount   = 23;

        private sealed class CachedMeshData
        {
            public Vector3[] Verts;
            public Vector3[] Norms;
            public Vector2[] Uvs;
            public int[][] SubTris;
        }

        private static bool _meshesLoaded;
        private static CachedMeshData _tileGrass;
        private static CachedMeshData _tileSand;
        private static CachedMeshData _tileWater;
        private static CachedMeshData _tileRock;
        private static CachedMeshData _tileSnow;
        private static CachedMeshData[] _forestProps;
        private static CachedMeshData _boulderProp;
        private static CachedMeshData _buildingProp;

        private static readonly Vector2[] UnitHex = BuildUnitPointyHex();
        private static readonly Quaternion[] HexRotations = BuildHexRotations();

        private static Vector2[] BuildUnitPointyHex()
        {
            var pts = new Vector2[6];
            for (int i = 0; i < 6; i++)
            {
                float rad = (60f * i - 30f) * Mathf.Deg2Rad;
                pts[i] = new Vector2(Mathf.Cos(rad), Mathf.Sin(rad));
            }
            return pts;
        }

        private static Quaternion[] BuildHexRotations()
        {
            var rots = new Quaternion[6];
            for (int i = 0; i < 6; i++) rots[i] = Quaternion.Euler(0f, i * 60f, 0f);
            return rots;
        }

        private static void EnsureBlenderMeshesLoaded()
        {
            if (_meshesLoaded) return;
            _meshesLoaded = true;

            _tileGrass   = LoadMeshData("HexMeshes/HexTile_Grass");
            _tileSand    = LoadMeshData("HexMeshes/HexTile_Sand");
            _tileWater   = LoadMeshData("HexMeshes/HexTile_Water");
            _tileRock    = LoadMeshData("HexMeshes/HexTile_Rock");
            _tileSnow    = LoadMeshData("HexMeshes/HexTile_Snow");
            _boulderProp  = LoadMeshData("HexMeshes/HexProp_Boulder");
            _buildingProp = LoadMeshData("HexMeshes/HexProp_Building");
            _forestProps = new[]
            {
                LoadMeshData("HexMeshes/HexProp_Forest_A"),
                LoadMeshData("HexMeshes/HexProp_Forest_B"),
                LoadMeshData("HexMeshes/HexProp_Forest_C")
            };
        }

        private static CachedMeshData LoadMeshData(string resourcePath)
        {
            Mesh m = null;
            Matrix4x4 xform = Matrix4x4.identity;

            // Load as GameObject prefab FIRST so we capture Unity's FBX Blender Z-up -> Y-up root transform (-90 deg X & scale)
            GameObject prefab = Resources.Load<GameObject>(resourcePath);
            if (prefab != null)
            {
                MeshFilter mf = prefab.GetComponentInChildren<MeshFilter>();
                if (mf != null && mf.sharedMesh != null)
                {
                    m = mf.sharedMesh;
                    xform = Matrix4x4.TRS(Vector3.zero, mf.transform.rotation, mf.transform.lossyScale);
                }
            }

            if (m == null)
            {
                m = Resources.Load<Mesh>(resourcePath);
                xform = Matrix4x4.Rotate(Quaternion.Euler(-90f, 0f, 0f));
            }
            if (m == null || !m.isReadable) return null;

            Vector3[] rawVerts = m.vertices;
            Vector3[] rawNorms = m.normals;
            Vector3[] bakedVerts = new Vector3[rawVerts.Length];
            Vector3[] bakedNorms = new Vector3[rawNorms.Length];

            // Compute inverse-transpose for normals (safe under non-uniform scale if any)
            Matrix4x4 normMat = xform.inverse.transpose;
            for (int i = 0; i < rawVerts.Length; i++)
                bakedVerts[i] = xform.MultiplyPoint3x4(rawVerts[i]);
            for (int i = 0; i < rawNorms.Length; i++)
                bakedNorms[i] = normMat.MultiplyVector(rawNorms[i]).normalized;

            var data = new CachedMeshData
            {
                Verts = bakedVerts,
                Norms = bakedNorms,
                Uvs = m.uv,
                SubTris = new int[m.subMeshCount][]
            };
            if (data.Uvs == null || data.Uvs.Length != data.Verts.Length)
                data.Uvs = new Vector2[data.Verts.Length];
            for (int s = 0; s < m.subMeshCount; s++)
                data.SubTris[s] = m.GetTriangles(s);
            return data;
        }

        public static Mesh BuildChunkMesh(long seed, WorldBiomePreset preset, int chunkQ, int chunkR, List<Vector3> outBuildingSmogPoints = null)
        {
            EnsureBlenderMeshesLoaded();

            var verts = new List<Vector3>(16384);
            var norms = new List<Vector3>(16384);
            var uvs   = new List<Vector2>(16384);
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
                    Quaternion hexRot = HexRotations[HexMath.HashHex(seed, q, r, 41u) % 6u];

                    int topMat, wallMat;
                    CachedMeshData tileMesh;
                    bool isFlatWater = false;
                    switch (tile.Biome)
                    {
                        case HexBiome.Water:     topMat = MatWater;       wallMat = MatWater;       tileMesh = _tileWater; isFlatWater = true; break;
                        case HexBiome.DeepOcean: topMat = MatDeepOcean;   wallMat = MatDeepOcean;   tileMesh = _tileWater; isFlatWater = true; break;
                        case HexBiome.FrozenIce: topMat = MatFrozenIce;   wallMat = MatFrozenIce;   tileMesh = _tileWater; isFlatWater = true; break;
                        case HexBiome.Ravine:    topMat = MatRavineFloor; wallMat = MatRavineWall;  tileMesh = _tileRock;  break;
                        case HexBiome.SandDune:  topMat = MatDuneTop;     wallMat = MatSandWall;    tileMesh = _tileSand;  break;
                        case HexBiome.Sand:      topMat = MatSandTop;     wallMat = MatSandWall;    tileMesh = _tileSand;  break;
                        case HexBiome.Swamp:     topMat = MatSwampTop;    wallMat = MatEarthWall;   tileMesh = _tileGrass; break;
                        case HexBiome.Badlands:  topMat = MatBadlandsTop; wallMat = MatEarthWall;   tileMesh = _tileRock;  break;
                        case HexBiome.Volcano:   topMat = MatVolcanoRock; wallMat = MatVolcanoRock; tileMesh = _tileRock;  break;
                        case HexBiome.LavaFlow:  topMat = MatLavaGlow;    wallMat = MatVolcanoRock; tileMesh = _tileRock;  break;
                        case HexBiome.Highland:  topMat = MatRockTop;     wallMat = MatRockWall;    tileMesh = _tileRock;  break;
                        case HexBiome.SnowPeak:  topMat = MatSnowTop;     wallMat = MatRockWall;    tileMesh = _tileSnow;  break;
                        default:                 topMat = MatGrassTop;    wallMat = MatEarthWall;   tileMesh = _tileGrass; break;
                    }

                    if (tileMesh != null)
                    {
                        int[] tileSlotMap = isFlatWater
                            ? new[] { topMat }
                            : new[] { topMat, wallMat };
                        AppendMesh(verts, norms, uvs, tris, tileMesh, new Vector3(center.x, topY, center.z), hexRot, tileSlotMap);

                        // Deep cliff skirt down to -6.20 so towering Lv 20 mountains next to Lv -8 ravines never show gaps!
                        if (!isFlatWater)
                        {
                            float skirtTop = topY - 0.48f;
                            if (skirtTop > -6.20f)
                                AddHexSkirt(verts, norms, uvs, tris[wallMat], center, skirtTop, -6.20f, HexMath.HexRadius * 0.968f);
                        }
                    }
                    else
                    {
                        float outerR = HexMath.HexRadius * 0.965f;
                        float innerR = HexMath.HexRadius * 0.865f;
                        float bevelY = isFlatWater ? topY - 0.03f : topY - 0.075f;
                        AddHexTopCap(verts, norms, uvs, tris[topMat], center, topY, innerR);
                        AddHexBevelRing(verts, norms, uvs, tris[wallMat], center, topY, innerR, bevelY, outerR);
                        if (!isFlatWater)
                            AddHexSkirt(verts, norms, uvs, tris[wallMat], center, bevelY, -6.20f, outerR);
                    }

                    // Active Volcano caldera rim + glowing magma pool + volcanic ash plume emitter!
                    if (tile.Biome == HexBiome.Volcano)
                    {
                        AddHexBevelRing(verts, norms, uvs, tris[MatVolcanoRock], center, topY + 0.65f, HexMath.HexRadius * 0.46f, topY, HexMath.HexRadius * 0.90f);
                        AddHexTopCap(verts, norms, uvs, tris[MatLavaGlow], center, topY + 0.48f, HexMath.HexRadius * 0.48f);
                        outBuildingSmogPoints?.Add(new Vector3(center.x, topY + 0.85f, center.z));
                    }
                    else if (tile.Biome == HexBiome.LavaFlow)
                    {
                        // Active spreading lava emits dark volcanic heat/smoke puffs too!
                        if ((HexMath.HashHex(seed, q, r, 613u) % 3u) == 0u)
                            outBuildingSmogPoints?.Add(new Vector3(center.x, topY + 0.35f, center.z));
                    }

                    // Subtle stone stepping-pad marker ONLY on steep ramp passes (never cluttering flat ground!)
                    if (tile.IsRampPass && !isFlatWater && tile.Biome != HexBiome.Volcano && tile.Biome != HexBiome.LavaFlow && (tile.Elevation >= 5 || tile.Elevation <= -1))
                    {
                        AddHexTopCap(verts, norms, uvs, tris[MatSandWall], center, topY + 0.025f, HexMath.HexRadius * 0.32f);
                    }

                    // Underground tunneling borehole mound left behind by burrowing units!
                    if (tile.HasTunnelMound)
                    {
                        AddHexBevelRing(verts, norms, uvs, tris[MatTunnelEarth], center, topY + 0.16f, HexMath.HexRadius * 0.34f, topY + 0.01f, HexMath.HexRadius * 0.62f);
                        AddHexTopCap(verts, norms, uvs, tris[MatRavineFloor], center, topY + 0.04f, HexMath.HexRadius * 0.36f);
                    }

                    // Blender-sculpted miniature forest cluster / boulder / objective ring
                    if (tile.HasForest)
                    {
                        CachedMeshData fp = (_forestProps != null && _forestProps.Length > 0)
                            ? _forestProps[Mathf.Clamp(tile.TreeVariant, 0, _forestProps.Length - 1)]
                            : null;
                        if (fp != null)
                        {
                            // Matches build_forest_prop slots: 0=ForestBase, 1=GrassTop, 2=RockTop, 3=TreeTrunk, 4=PineDark, 5=PineLight
                            int[] forestMap = { MatForestBase, MatGrassTop, MatRockTop, MatTreeTrunk, MatPineDark, MatPineLight };
                            AppendMesh(verts, norms, uvs, tris, fp, new Vector3(center.x, topY, center.z), hexRot, forestMap);
                        }
                    }
                    else if (tile.HasBuilding)
                    {
                        if (_buildingProp != null)
                        {
                            int[] bldMap = { MatRockTop, MatEarthWall, MatPineDark };
                            AppendMesh(verts, norms, uvs, tris, _buildingProp, new Vector3(center.x, topY, center.z), hexRot, bldMap);
                        }
                        else
                        {
                            AddFallbackBunker(verts, norms, uvs, tris[MatRockTop], center, topY);
                        }
                        outBuildingSmogPoints?.Add(new Vector3(center.x, topY + 0.62f, center.z));
                    }
                    else if (tile.HasBoulder)
                    {
                        if (_boulderProp != null)
                        {
                            int[] boulderMap = { MatRockTop, MatPineDark };
                            AppendMesh(verts, norms, uvs, tris, _boulderProp, new Vector3(center.x, topY, center.z), hexRot, boulderMap);
                        }
                    }
                    else if (tile.HasObjective)
                    {
                        AddObjectiveRing(verts, norms, uvs, tris[MatObjective], center, topY + 0.03f);
                    }
                }
            }

            var mesh = new Mesh
            {
                name = $"HexChunk_{chunkQ}_{chunkR}",
                indexFormat = IndexFormat.UInt32,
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

        private static void AppendMesh(List<Vector3> verts, List<Vector3> norms, List<Vector2> uvs, List<int>[] tris,
            CachedMeshData src, Vector3 pos, Quaternion rot, int[] slotMap)
        {
            int baseIdx = verts.Count;
            Vector3[] sv = src.Verts;
            Vector3[] sn = src.Norms;
            Vector2[] su = src.Uvs;
            int count = sv.Length;

            for (int i = 0; i < count; i++)
            {
                verts.Add(pos + rot * sv[i]);
                norms.Add(rot * sn[i]);
                uvs.Add(su[i]);
            }

            int subs = src.SubTris.Length;
            for (int s = 0; s < subs; s++)
            {
                int targetSlot = (s < slotMap.Length) ? slotMap[s] : slotMap[slotMap.Length - 1];
                List<int> dst = tris[targetSlot];
                int[] st = src.SubTris[s];
                for (int t = 0; t < st.Length; t++)
                    dst.Add(baseIdx + st[t]);
            }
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
                tri.Add(centerIdx);
                tri.Add(centerIdx + 1 + ((i + 1) % 6));
                tri.Add(centerIdx + 1 + i);
            }
        }

        private static void AddHexBevelRing(List<Vector3> verts, List<Vector3> norms, List<Vector2> uvs, List<int> tri,
            Vector3 c, float topY, float innerR, float botY, float outerR)
        {
            for (int i = 0; i < 6; i++)
            {
                int next = (i + 1) % 6;
                AddQuad(verts, norms, uvs, tri,
                    new Vector3(c.x + UnitHex[i].x * innerR, topY, c.z + UnitHex[i].y * innerR),
                    new Vector3(c.x + UnitHex[next].x * innerR, topY, c.z + UnitHex[next].y * innerR),
                    new Vector3(c.x + UnitHex[next].x * outerR, botY, c.z + UnitHex[next].y * outerR),
                    new Vector3(c.x + UnitHex[i].x * outerR, botY, c.z + UnitHex[i].y * outerR));
            }
        }

        private static void AddHexSkirt(List<Vector3> verts, List<Vector3> norms, List<Vector2> uvs, List<int> tri,
            Vector3 c, float topY, float botY, float r)
        {
            for (int i = 0; i < 6; i++)
            {
                int next = (i + 1) % 6;
                AddQuad(verts, norms, uvs, tri,
                    new Vector3(c.x + UnitHex[i].x * r, topY, c.z + UnitHex[i].y * r),
                    new Vector3(c.x + UnitHex[next].x * r, topY, c.z + UnitHex[next].y * r),
                    new Vector3(c.x + UnitHex[next].x * r, botY, c.z + UnitHex[next].y * r),
                    new Vector3(c.x + UnitHex[i].x * r, botY, c.z + UnitHex[i].y * r));
            }
        }

        private static void AddFallbackBunker(List<Vector3> verts, List<Vector3> norms, List<Vector2> uvs, List<int> tri, Vector3 c, float y)
        {
            // Compact bunker cover wall on +Z side of hex
            Vector3 p0 = new Vector3(c.x - 0.45f, y + 0.42f, c.z + 0.36f);
            Vector3 p1 = new Vector3(c.x + 0.45f, y + 0.42f, c.z + 0.36f);
            Vector3 p2 = new Vector3(c.x + 0.45f, y, c.z + 0.36f);
            Vector3 p3 = new Vector3(c.x - 0.45f, y, c.z + 0.36f);
            AddQuad(verts, norms, uvs, tri, p0, p1, p2, p3);
        }

        private static void AddObjectiveRing(List<Vector3> verts, List<Vector3> norms, List<Vector2> uvs, List<int> tri, Vector3 c, float y)
        {
            AddHexBevelRing(verts, norms, uvs, tri, c, y + 0.03f, HexMath.HexRadius * 0.55f, y, HexMath.HexRadius * 0.76f);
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
