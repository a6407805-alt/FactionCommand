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
        public const int MatFrozenIce    = 21;
        public const int MatTunnelEarth  = 22;
        public const int MatConcrete     = 23;
        public const int MatSteelDark    = 24;
        public const int MatBrickRed     = 25;
        public const int MatSandbagTan   = 26;
        public const int MatTimberLog    = 27;
        public const int MatWindowGlow   = 28;
        public const int MatHazardYellow = 29;
        public const int SubmeshCount    = 30;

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

        // 7 Blender-sculpted 3D Architectural Building Types (1-Hex, 2-Hex, and 3-Hex multi-tile!)
        private static CachedMeshData _bldWatchtower;
        private static CachedMeshData _bldFuelSilo;
        private static CachedMeshData _bldBunkerFort;
        private static CachedMeshData _bldFactory2Hex;
        private static CachedMeshData _bldBarracks2Hex;
        private static CachedMeshData _bldCitadel3Hex;
        private static CachedMeshData _bldPowerPlant3Hex;
        private static CachedMeshData _bldHouseCottage;
        private static CachedMeshData _bldHouseTownhouse;
        private static CachedMeshData _bldHouseVilla;

        // 7 Blender-sculpted Biome-Matched Deployable Cover Variations!
        private static CachedMeshData _covSandbags;
        private static CachedMeshData _covOverturnedLogs;
        private static CachedMeshData _covSnowPile;
        private static CachedMeshData _covRockPile;
        private static CachedMeshData _covBrickPile;
        private static CachedMeshData _covSandPile;
        private static CachedMeshData _covBarricade;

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

            _bldWatchtower     = LoadMeshData("HexMeshes/Building_Watchtower");
            _bldFuelSilo       = LoadMeshData("HexMeshes/Building_FuelSilo");
            _bldBunkerFort     = LoadMeshData("HexMeshes/Building_BunkerFort");
            _bldFactory2Hex    = LoadMeshData("HexMeshes/Building_FactoryHall_2Hex");
            _bldBarracks2Hex   = LoadMeshData("HexMeshes/Building_Barracks_2Hex");
            _bldCitadel3Hex    = LoadMeshData("HexMeshes/Building_CitadelHQ_3Hex");
            _bldPowerPlant3Hex = LoadMeshData("HexMeshes/Building_PowerPlant_3Hex");
            _bldHouseCottage   = LoadMeshData("HexMeshes/Building_House_Cottage");
            _bldHouseTownhouse = LoadMeshData("HexMeshes/Building_House_Townhouse");
            _bldHouseVilla     = LoadMeshData("HexMeshes/Building_House_Villa");

            _covSandbags       = LoadMeshData("HexMeshes/Cover_Sandbags");
            _covOverturnedLogs = LoadMeshData("HexMeshes/Cover_OverturnedLogs");
            _covSnowPile       = LoadMeshData("HexMeshes/Cover_SnowPile");
            _covRockPile       = LoadMeshData("HexMeshes/Cover_RockPile");
            _covBrickPile      = LoadMeshData("HexMeshes/Cover_BrickPile");
            _covSandPile       = LoadMeshData("HexMeshes/Cover_SandPile");
            _covBarricade      = LoadMeshData("HexMeshes/Cover_Barricade");
        }

        private static CachedMeshData GetBuildingMesh(HexBuildingType type)
        {
            switch (type)
            {
                case HexBuildingType.Watchtower:      return _bldWatchtower;
                case HexBuildingType.FuelSilo:        return _bldFuelSilo;
                case HexBuildingType.BunkerFort:      return _bldBunkerFort;
                case HexBuildingType.FactoryHall2Hex: return _bldFactory2Hex;
                case HexBuildingType.Barracks2Hex:    return _bldBarracks2Hex;
                case HexBuildingType.CitadelHQ3Hex:   return _bldCitadel3Hex;
                case HexBuildingType.PowerPlant3Hex:  return _bldPowerPlant3Hex;
                case HexBuildingType.HouseCottage:    return _bldHouseCottage;
                case HexBuildingType.HouseTownhouse:  return _bldHouseTownhouse;
                case HexBuildingType.HouseVilla:      return _bldHouseVilla;
                default:                              return _buildingProp;
            }
        }

        private static CachedMeshData GetCoverMesh(DeployableCoverType cover)
        {
            switch (cover)
            {
                case DeployableCoverType.Sandbags:       return _covSandbags;
                case DeployableCoverType.OverturnedLogs: return _covOverturnedLogs;
                case DeployableCoverType.SnowPile:       return _covSnowPile;
                case DeployableCoverType.RockPile:       return _covRockPile;
                case DeployableCoverType.BrickPile:      return _covBrickPile;
                case DeployableCoverType.SandPile:       return _covSandPile;
                case DeployableCoverType.Barricade:      return _covBarricade;
                default:                                 return _buildingProp;
            }
        }

        private static int[] GetCoverSlotMap(DeployableCoverType cover)
        {
            switch (cover)
            {
                case DeployableCoverType.Sandbags:       return new[] { MatSandbagTan, MatTimberLog, MatSteelDark };
                case DeployableCoverType.OverturnedLogs: return new[] { MatTimberLog, MatPineDark, MatRockTop };
                case DeployableCoverType.SnowPile:       return new[] { MatSnowTop, MatFrozenIce, MatTimberLog };
                case DeployableCoverType.RockPile:       return new[] { MatRockTop, MatRockWall, MatConcrete };
                case DeployableCoverType.BrickPile:      return new[] { MatBrickRed, MatEarthWall, MatConcrete };
                case DeployableCoverType.SandPile:       return new[] { MatDuneTop, MatTimberLog, MatSandWall };
                case DeployableCoverType.Barricade:      return new[] { MatConcrete, MatSteelDark, MatHazardYellow };
                default:                                 return new[] { MatConcrete, MatEarthWall, MatPineDark };
            }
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

        public static Mesh BuildChunkMesh(long seed, WorldBiomePreset preset, int chunkQ, int chunkR, List<Vector3> outBuildingSmogPoints = null, List<int> outUsedMaterialSlots = null)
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
                    bool isFlatWater = false;
                    switch (tile.Biome)
                    {
                        case HexBiome.Water:     topMat = MatWater;       wallMat = MatWater;       isFlatWater = true; break;
                        case HexBiome.DeepOcean: topMat = MatDeepOcean;   wallMat = MatDeepOcean;   isFlatWater = true; break;
                        case HexBiome.FrozenIce: topMat = MatFrozenIce;   wallMat = MatFrozenIce;   isFlatWater = true; break;
                        case HexBiome.Ravine:    topMat = MatRavineFloor; wallMat = MatRavineWall;  break;
                        case HexBiome.SandDune:  topMat = MatDuneTop;     wallMat = MatSandWall;    break;
                        case HexBiome.Sand:      topMat = MatSandTop;     wallMat = MatSandWall;    break;
                        case HexBiome.Swamp:     topMat = MatSwampTop;    wallMat = MatEarthWall;   break;
                        case HexBiome.Badlands:  topMat = MatBadlandsTop; wallMat = MatEarthWall;   break;
                        case HexBiome.Volcano:   topMat = MatVolcanoRock; wallMat = MatVolcanoRock; break;
                        case HexBiome.LavaFlow:  topMat = MatLavaGlow;    wallMat = MatVolcanoRock; break;
                        case HexBiome.Highland:  topMat = MatRockTop;     wallMat = MatRockWall;    break;
                        case HexBiome.SnowPeak:  topMat = MatSnowTop;     wallMat = MatRockWall;    break;
                        default:                 topMat = MatGrassTop;    wallMat = MatEarthWall;   break;
                    }

                    // STACKABLE INTERLOCKING COMBINED HEX TILES:
                    // Adjacent same-elevation, same-biome tiles seamlessly fuse into ONE LARGE multi-hex plate,
                    // while every exposed cliff edge builds discrete stacked interlocking hex tiles (1 tile per elevation layer)!
                    AddStackableCombinedHexTile(verts, norms, uvs, tris[topMat], tris[wallMat],
                        seed, preset, tile, center, topY, isFlatWater);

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
                    if (tile.IsRampPass && !isFlatWater && tile.Biome != HexBiome.Volcano && tile.Biome != HexBiome.LavaFlow && (tile.Elevation >= 5 || tile.Elevation <= -1)
                        && IsRampStep(seed, preset, q, r, tile.Elevation))
                    {
                        AddHexTopCap(verts, norms, uvs, tris[MatSandWall], center, topY + 0.025f, HexMath.HexRadius * 0.32f);
                    }

                    // 3D Road & Highway Network (connected road arms between adjacent road hexes!)
                    if (tile.RoadTier > 0 && !isFlatWater)
                    {
                        int roadMat = tile.RoadTier == 2 ? MatSteelDark : (tile.RoadTier == 3 ? MatTunnelEarth : MatSandbagTan);
                        AddHexTopCap(verts, norms, uvs, tris[roadMat], center, topY + 0.024f, HexMath.HexRadius * 0.44f);
                        if (tile.RoadTier == 2)
                            AddHexTopCap(verts, norms, uvs, tris[MatHazardYellow], center, topY + 0.029f, HexMath.HexRadius * 0.14f);
                        for (int dirIdx = 0; dirIdx < 6; dirIdx++)
                        {
                            Vector2Int nbCoord = new Vector2Int(q, r) + HexMath.AxialDirections[dirIdx];
                            HexTileData nbTile = HexMath.SampleTile(seed, preset, nbCoord.x, nbCoord.y);
                            if (nbTile.RoadTier <= 0) continue;
                            Vector3 nbWorld = HexMath.HexToWorld(nbCoord.x, nbCoord.y, topY);
                            Vector3 dir3 = (new Vector3(nbWorld.x - center.x, 0f, nbWorld.z - center.z)).normalized;
                            Vector3 side3 = new Vector3(-dir3.z, 0f, dir3.x) * 0.24f;
                            Vector3 edgeMid = new Vector3(center.x, topY + 0.024f, center.z) + dir3 * (HexMath.HexRadius * 0.86f);
                            Vector3 hub = new Vector3(center.x, topY + 0.024f, center.z);
                            AddQuad(verts, norms, uvs, tris[roadMat],
                                hub - side3, hub + side3, edgeMid + side3, edgeMid - side3);
                        }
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
                        // Multi-Hex & 1-Hex 3D Buildings: render once from the Anchor hex, centered cleanly over all footprint tiles!
                        if (tile.IsBuildingAnchor)
                        {
                            CachedMeshData bMesh = GetBuildingMesh(tile.BuildingType) ?? _buildingProp;
                            int[] bldMap = { MatConcrete, MatSteelDark, MatBrickRed, MatWindowGlow };
                            if (tile.BuildingType == HexBuildingType.FuelSilo)
                                bldMap = new[] { MatConcrete, MatSteelDark, MatHazardYellow, MatWindowGlow };

                            Vector3 bPos = new Vector3(center.x, topY, center.z);
                            Quaternion bRot = Quaternion.Euler(0f, -60f * tile.BuildingDir, 0f);

                            if (tile.BuildingFootprintSize == 2)
                            {
                                Vector2Int p1 = tile.BuildingAnchorHex + HexMath.AxialDirections[tile.BuildingDir];
                                Vector3 c1 = HexMath.HexToWorld(p1.x, p1.y, topY);
                                bPos = (new Vector3(center.x, topY, center.z) + c1) * 0.5f;
                                bRot = Quaternion.Euler(0f, -60f * tile.BuildingDir, 0f);
                            }
                            else if (tile.BuildingFootprintSize == 3)
                            {
                                Vector2Int p1 = tile.BuildingAnchorHex + HexMath.AxialDirections[tile.BuildingDir];
                                Vector2Int p2 = tile.BuildingAnchorHex + HexMath.AxialDirections[(tile.BuildingDir + 1) % 6];
                                Vector3 c1 = HexMath.HexToWorld(p1.x, p1.y, topY);
                                Vector3 c2 = HexMath.HexToWorld(p2.x, p2.y, topY);
                                bPos = (new Vector3(center.x, topY, center.z) + c1 + c2) / 3f;
                                // Exact 3-fold bastion alignment over the 3 triangular hex centers!
                                bRot = Quaternion.Euler(0f, 60f - 60f * tile.BuildingDir, 0f);
                            }

                            if (bMesh != null)
                                AppendMesh(verts, norms, uvs, tris, bMesh, bPos, bRot, bldMap);
                            else
                                AddFallbackBunker(verts, norms, uvs, tris[MatConcrete], center, topY);

                            // Industrial buildings emit authentic downwind smoke / steam plumes!
                            if (tile.BuildingType == HexBuildingType.FuelSilo)
                                outBuildingSmogPoints?.Add(bPos + Vector3.up * 1.55f);
                            else if (tile.BuildingType == HexBuildingType.FactoryHall2Hex)
                                outBuildingSmogPoints?.Add(bPos + bRot * new Vector3(-1.10f, 2.10f, 0f));
                            else if (tile.BuildingType == HexBuildingType.PowerPlant3Hex)
                                outBuildingSmogPoints?.Add(bPos + Vector3.up * 2.05f);
                            else if (tile.BuildingType == HexBuildingType.HouseCottage || tile.BuildingType == HexBuildingType.HouseVilla)
                                outBuildingSmogPoints?.Add(bPos + Vector3.up * 1.15f);
                        }
                    }
                    else if (tile.CoverType != DeployableCoverType.None)
                    {
                        CachedMeshData cMesh = GetCoverMesh(tile.CoverType) ?? _buildingProp;
                        int[] covMap = GetCoverSlotMap(tile.CoverType);
                        if (cMesh != null)
                            AppendMesh(verts, norms, uvs, tris, cMesh, new Vector3(center.x, topY, center.z), hexRot, covMap);
                        else
                            AddFallbackBunker(verts, norms, uvs, tris[MatConcrete], center, topY);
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

            // Compact chunk submeshes to ONLY non-empty material slots (cuts draw calls from 30/chunk down to ~7-10/chunk!)
            var mesh = new Mesh
            {
                name = $"HexChunk_{chunkQ}_{chunkR}",
                indexFormat = IndexFormat.UInt32
            };
            mesh.SetVertices(verts);
            mesh.SetNormals(norms);
            mesh.SetUVs(0, uvs);

            if (outUsedMaterialSlots != null)
            {
                outUsedMaterialSlots.Clear();
                for (int i = 0; i < SubmeshCount; i++)
                    if (tris[i].Count > 0) outUsedMaterialSlots.Add(i);

                mesh.subMeshCount = outUsedMaterialSlots.Count;
                for (int s = 0; s < outUsedMaterialSlots.Count; s++)
                    mesh.SetTriangles(tris[outUsedMaterialSlots[s]], s, calculateBounds: false);
            }
            else
            {
                mesh.subMeshCount = SubmeshCount;
                for (int i = 0; i < SubmeshCount; i++)
                    mesh.SetTriangles(tris[i], i, calculateBounds: false);
            }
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

        // Maps each pointy-top hex edge i (between corner i at 60*i-30 deg and corner i+1 at 60*i+30 deg)
        // to the exact matching AxialDirection neighbor!
        // Edge 0 (0 deg, +X): (+1, 0)   | Edge 1 (60 deg, +X+Z): (0, +1)  | Edge 2 (120 deg, -X+Z): (-1, +1)
        // Edge 3 (180 deg, -X): (-1, 0) | Edge 4 (240 deg, -X-Z): (0, -1) | Edge 5 (300 deg, +X-Z): (+1, -1)
        private static readonly Vector2Int[] EdgeNeighborDirs =
        {
            new Vector2Int( 1,  0),
            new Vector2Int( 0,  1),
            new Vector2Int(-1,  1),
            new Vector2Int(-1,  0),
            new Vector2Int( 0, -1),
            new Vector2Int( 1, -1)
        };

        /// <summary>
        /// Builds a stackable interlocking hex tile that seamlessly COMBINES with adjacent same-elevation, same-biome
        /// hexes into one unified large plate, while rendering discrete countable STACKED tile layers along every
        /// exposed cliff face (each elevation layer = 1 beveled interlocking tile!).
        /// </summary>
        private static void AddStackableCombinedHexTile(
            List<Vector3> verts, List<Vector3> norms, List<Vector2> uvs,
            List<int> topTris, List<int> wallTris,
            long seed, WorldBiomePreset preset, HexTileData tile, Vector3 c, float topY, bool isFlatWater)
        {
            const float fullR = HexMath.HexRadius * 1.003f;   // Flush join when combined into one large tile plate!
            const float innerR = HexMath.HexRadius * 0.905f;  // Bevel inner edge on exposed borders
            const float outerR = HexMath.HexRadius * 0.992f;  // Stackable tile outer rim
            const float grooveR = HexMath.HexRadius * 0.938f; // Crisp interlocking horizontal seam between stacked tiles!

            // 1. Center top cap shared by all 6 wedges
            int centerIdx = verts.Count;
            verts.Add(new Vector3(c.x, topY, c.z));
            norms.Add(Vector3.up);
            uvs.Add(new Vector2(c.x * 0.18f, c.z * 0.18f)); // World-space continuous UV so combined plates tile seamlessly!

            for (int i = 0; i < 6; i++)
            {
                int n = (i + 1) % 6;
                Vector2Int nbCoord = new Vector2Int(tile.Q + EdgeNeighborDirs[i].x, tile.R + EdgeNeighborDirs[i].y);
                HexTileData nb = HexMath.SampleTile(seed, preset, nbCoord.x, nbCoord.y);

                bool nbIsWater = (nb.Biome == HexBiome.Water || nb.Biome == HexBiome.DeepOcean || nb.Biome == HexBiome.FrozenIce);
                bool samePlate = (isFlatWater && nbIsWater && nb.Biome == tile.Biome)
                              || (!isFlatWater && !nbIsWater && nb.Elevation == tile.Elevation && SamePlateGroup(tile.Biome, nb.Biome));

                if (samePlate)
                {
                    // Seamless flush weld into ONE LARGE COMBINED PLATE (world-space UVs keep grass/rock/sand continuous!)
                    Vector2 p0 = UnitHex[i] * fullR;
                    Vector2 p1 = UnitHex[n] * fullR;
                    int v0 = verts.Count;
                    verts.Add(new Vector3(c.x + p0.x, topY, c.z + p0.y));
                    verts.Add(new Vector3(c.x + p1.x, topY, c.z + p1.y));
                    norms.Add(Vector3.up); norms.Add(Vector3.up);
                    uvs.Add(new Vector2((c.x + p0.x) * 0.18f, (c.z + p0.y) * 0.18f));
                    uvs.Add(new Vector2((c.x + p1.x) * 0.18f, (c.z + p1.y) * 0.18f));
                    topTris.Add(centerIdx);
                    topTris.Add(v0 + 1);
                    topTris.Add(v0);
                }
                else
                {
                    // Exposed border edge: crisp Heroscape top cap + chamfered bevel rim!
                    Vector2 pi0 = UnitHex[i] * innerR;
                    Vector2 pi1 = UnitHex[n] * innerR;
                    int v0 = verts.Count;
                    verts.Add(new Vector3(c.x + pi0.x, topY, c.z + pi0.y));
                    verts.Add(new Vector3(c.x + pi1.x, topY, c.z + pi1.y));
                    norms.Add(Vector3.up); norms.Add(Vector3.up);
                    uvs.Add(new Vector2((c.x + pi0.x) * 0.18f, (c.z + pi0.y) * 0.18f));
                    uvs.Add(new Vector2((c.x + pi1.x) * 0.18f, (c.z + pi1.y) * 0.18f));
                    topTris.Add(centerIdx);
                    topTris.Add(v0 + 1);
                    topTris.Add(v0);

                    float bevelDrop = isFlatWater ? 0.03f : 0.065f;
                    Vector2 po0 = UnitHex[i] * outerR;
                    Vector2 po1 = UnitHex[n] * outerR;
                    AddQuad(verts, norms, uvs, isFlatWater ? topTris : wallTris,
                        new Vector3(c.x + pi0.x, topY,             c.z + pi0.y),
                        new Vector3(c.x + pi1.x, topY,             c.z + pi1.y),
                        new Vector3(c.x + po1.x, topY - bevelDrop, c.z + po1.y),
                        new Vector3(c.x + po0.x, topY - bevelDrop, c.z + po0.y));

                    // Build discrete STACKED INTERLOCKING HEX TILES down the exposed cliff face (1 visible tile per layer!)
                    if (!isFlatWater)
                    {
                        float nbTopY = nb.TopY;
                        int nbLv = nbIsWater ? 0 : nb.Elevation;
                        if (tile.Elevation > nbLv)
                        {
                            int bottomLv = Mathf.Max(nbLv, tile.Elevation - 16);
                            for (int lv = tile.Elevation; lv > bottomLv; lv--)
                            {
                                float layerTop = (lv == tile.Elevation) ? (topY - bevelDrop) : (lv * HexMath.StepHeight);
                                float layerBot = (lv - 1) * HexMath.StepHeight;
                                float lipY = Mathf.Max(layerBot + 0.06f, layerTop - 0.055f);
                                float grooveY = layerBot + 0.055f;

                                Vector2 pg0 = UnitHex[i] * grooveR;
                                Vector2 pg1 = UnitHex[n] * grooveR;

                                // Upper chamfer onto stacked tile face (for lower layers below top)
                                if (lv < tile.Elevation)
                                {
                                    AddQuad(verts, norms, uvs, wallTris,
                                        new Vector3(c.x + pg0.x, layerTop, c.z + pg0.y),
                                        new Vector3(c.x + pg1.x, layerTop, c.z + pg1.y),
                                        new Vector3(c.x + po1.x, lipY,     c.z + po1.y),
                                        new Vector3(c.x + po0.x, lipY,     c.z + po0.y));
                                }

                                // Solid vertical face of this individual stacked tile!
                                float faceTop = (lv == tile.Elevation) ? layerTop : lipY;
                                AddQuad(verts, norms, uvs, wallTris,
                                    new Vector3(c.x + po0.x, faceTop, c.z + po0.y),
                                    new Vector3(c.x + po1.x, faceTop, c.z + po1.y),
                                    new Vector3(c.x + po1.x, grooveY, c.z + po1.y),
                                    new Vector3(c.x + po0.x, grooveY, c.z + po0.y));

                                // Crisp interlocking undercut seam between stacked tile lv and lv-1!
                                AddQuad(verts, norms, uvs, wallTris,
                                    new Vector3(c.x + po0.x, grooveY,  c.z + po0.y),
                                    new Vector3(c.x + po1.x, grooveY,  c.z + po1.y),
                                    new Vector3(c.x + pg1.x, layerBot, c.z + pg1.y),
                                    new Vector3(c.x + pg0.x, layerBot, c.z + pg0.y));
                            }

                            // Seal bedrock base if neighbor drops slightly below bottomLv
                            float sealedY = bottomLv * HexMath.StepHeight;
                            if (sealedY > nbTopY - 0.35f)
                            {
                                AddQuad(verts, norms, uvs, wallTris,
                                    new Vector3(c.x + po0.x, sealedY,        c.z + po0.y),
                                    new Vector3(c.x + po1.x, sealedY,        c.z + po1.y),
                                    new Vector3(c.x + po1.x, nbTopY - 0.35f, c.z + po1.y),
                                    new Vector3(c.x + po0.x, nbTopY - 0.35f, c.z + po0.y));
                            }
                        }
                    }
                }
            }
        }

        private static bool SamePlateGroup(HexBiome a, HexBiome b)
        {
            if (a == b) return true;
            // Grass & Forest share the exact same green grass base plate so forests blend cleanly onto large grass plateaus!
            if ((a == HexBiome.Grass && b == HexBiome.Forest) || (a == HexBiome.Forest && b == HexBiome.Grass))
                return true;
            return false;
        }

        /// <summary>
        /// A ramp pad is only drawn where the ramp actually climbs: the hex has a neighbour exactly one level up or down.
        /// Flat stretches of a ramp band (e.g. across a canyon floor) stay unmarked, so the floor isn't covered in dots.
        /// </summary>
        private static bool IsRampStep(long seed, WorldBiomePreset preset, int q, int r, int elevation)
        {
            for (int i = 0; i < 6; i++)
            {
                Vector2Int nb = new Vector2Int(q, r) + HexMath.AxialDirections[i];
                HexTileData n = HexMath.SampleTile(seed, preset, nb.x, nb.y);
                if (!n.IsRampPass) continue;
                if (Mathf.Abs(n.Elevation - elevation) == 1) return true;
            }
            return false;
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
