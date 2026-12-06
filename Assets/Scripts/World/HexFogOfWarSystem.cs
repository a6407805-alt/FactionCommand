using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using FactionCommand.Core;
using FactionCommand.Factions;
using FactionCommand.Units;

namespace FactionCommand.World
{
    public enum HexVisibilityState
    {
        Unexplored = 0,
        Explored = 1,
        Visible = 2
    }

    /// <summary>
    /// 3-State Tabletop Hex Fog of War (Unexplored Shroud, Explored Memory, Active Vision).
    /// Vision radius scales per friendly unit domain (Infantry 4, Tank/Walker 5, Air 7, Space 9),
    /// high-ground elevation bonus (+1 on Lv >= 4), and WeatherAndWindSystem.VisionPenalty.
    /// Automatically hides enemy units standing outside active friendly vision!
    /// </summary>
    public class HexFogOfWarSystem : MonoBehaviour
    {
        public static HexFogOfWarSystem Instance { get; private set; }

        public bool FogEnabled { get; private set; } = true;

        private readonly HashSet<Vector2Int> _explored = new HashSet<Vector2Int>();
        private readonly HashSet<Vector2Int> _visible = new HashSet<Vector2Int>();

        private GameObject _fogMeshObj;
        private MeshFilter _mf;
        private MeshRenderer _mr;
        private Material _matUnexplored;
        private Material _matExplored;
        private Mesh _fogMesh;

        private static readonly Vector2[] UnitHex = BuildUnitHex();

        private static Vector2[] BuildUnitHex()
        {
            var pts = new Vector2[6];
            for (int i = 0; i < 6; i++)
            {
                float rad = (60f * i - 30f) * Mathf.Deg2Rad;
                pts[i] = new Vector2(Mathf.Cos(rad), Mathf.Sin(rad));
            }
            return pts;
        }

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(gameObject);
                return;
            }
            Instance = this;
        }

        private void EnsureInitialized()
        {
            if (_fogMeshObj != null) return;
            _fogMeshObj = new GameObject("HexFogOfWarShroud");
            _fogMeshObj.transform.SetParent(transform, false);
            _mf = _fogMeshObj.AddComponent<MeshFilter>();
            _mr = _fogMeshObj.AddComponent<MeshRenderer>();
            _mr.shadowCastingMode = ShadowCastingMode.Off;
            _mr.receiveShadows = false;

            _matUnexplored = FactionCommandPalette.CreateUrpLit("FogShroudMat", FactionCommandPalette.FogShroud, 0f, 0.05f);
            _matExplored   = FactionCommandPalette.CreateUrpLit("FogExploredMat", FactionCommandPalette.FogExplored, 0f, 0.10f);
            _mr.sharedMaterials = new[] { _matUnexplored, _matExplored };

            _fogMesh = new Mesh { name = "FogShroudMesh", indexFormat = IndexFormat.UInt32 };
            _mf.sharedMesh = _fogMesh;
        }

        public void ResetForNewWorld()
        {
            if (Instance == null) Instance = this;
            EnsureInitialized();
            _explored.Clear();
            _visible.Clear();
            _fogMeshObj.SetActive(FogEnabled);
        }

        public void HideFog()
        {
            if (_fogMeshObj != null) _fogMeshObj.SetActive(false);
        }

        public void SetFogEnabled(bool enabled, IReadOnlyList<TacticalUnitController> units, IEnumerable<Vector2Int> activeChunks, long seed, WorldBiomePreset preset)
        {
            FogEnabled = enabled;
            EnsureInitialized();
            _fogMeshObj.SetActive(enabled);
            RefreshFog(units, activeChunks, seed, preset);
        }

        public HexVisibilityState GetVisibility(int q, int r)
        {
            if (!FogEnabled) return HexVisibilityState.Visible;
            var c = new Vector2Int(q, r);
            if (_visible.Contains(c)) return HexVisibilityState.Visible;
            if (_explored.Contains(c)) return HexVisibilityState.Explored;
            return HexVisibilityState.Unexplored;
        }

        public void RefreshFog(IReadOnlyList<TacticalUnitController> units, IEnumerable<Vector2Int> activeChunks, long seed, WorldBiomePreset preset)
        {
            EnsureInitialized();
            _visible.Clear();

            WeatherAndWindSystem weatherSys = WeatherAndWindSystem.Instance;

            // 1. Compute active vision from every friendly unit (TeamId == 0) using LOCAL cloud weather over each unit!
            if (units != null)
            {
                for (int i = 0; i < units.Count; i++)
                {
                    TacticalUnitController u = units[i];
                    if (u == null || u.TeamId != InfiniteHexWorld.LocalTeamId) continue;

                    int baseVis = GetUnitVisionRadius(u, seed, preset);
                    int localPenalty = weatherSys != null ? weatherSys.GetLocalVisionPenalty(u.AnchorHex.x, u.AnchorHex.y) : 0;
                    int radius = Mathf.Max(2, baseVis - localPenalty);

                    Vector2Int center = u.AnchorHex;
                    for (int dq = -radius; dq <= radius; dq++)
                    {
                        int rMin = Mathf.Max(-radius, -dq - radius);
                        int rMax = Mathf.Min(radius, -dq + radius);
                        for (int dr = rMin; dr <= rMax; dr++)
                        {
                            var h = new Vector2Int(center.x + dq, center.y + dr);
                            _visible.Add(h);
                            _explored.Add(h);
                        }
                    }
                }

                // 2. Toggle enemy unit visibility cleanly based on Fog of War!
                for (int i = 0; i < units.Count; i++)
                {
                    TacticalUnitController u = units[i];
                    if (u == null) continue;
                    bool show = !FogEnabled || u.TeamId == InfiniteHexWorld.LocalTeamId || _visible.Contains(u.AnchorHex);
                    u.SetFogVisibility(show);
                }
            }

            // 1b. Player-deployed Orbital Recon Satellites grant permanent +5 Fog-of-War vision around their hex!
            foreach (Vector2Int satHex in HexMath.PlayerDeployedSatellites)
            {
                const int satVis = 5;
                for (int dq = -satVis; dq <= satVis; dq++)
                {
                    int rMin = Mathf.Max(-satVis, -dq - satVis);
                    int rMax = Mathf.Min(satVis, -dq + satVis);
                    for (int dr = rMin; dr <= rMax; dr++)
                    {
                        var h = new Vector2Int(satHex.x + dq, satHex.y + dr);
                        _visible.Add(h);
                        _explored.Add(h);
                    }
                }
            }

            if (!FogEnabled || activeChunks == null)
            {
                _fogMeshObj.SetActive(false);
                return;
            }

            // 3. Rebuild batched 3D Fog-of-War shroud caps across loaded chunks
            _fogMeshObj.SetActive(true);
            var verts = new List<Vector3>(8192);
            var norms = new List<Vector3>(8192);
            var trisUnexplored = new List<int>(8192);
            var trisExplored = new List<int>(4096);

            foreach (Vector2Int cc in activeChunks)
            {
                int qStart = cc.x * HexMath.ChunkSize;
                int rStart = cc.y * HexMath.ChunkSize;
                for (int dq = 0; dq < HexMath.ChunkSize; dq++)
                {
                    for (int dr = 0; dr < HexMath.ChunkSize; dr++)
                    {
                        int q = qStart + dq;
                        int r = rStart + dr;
                        var coord = new Vector2Int(q, r);
                        if (_visible.Contains(coord)) continue;

                        bool isExplored = _explored.Contains(coord);
                        HexTileData tile = HexMath.SampleTile(seed, preset, q, r);
                        Vector3 wp = HexMath.HexToWorld(q, r, 0f);

                        if (!isExplored)
                        {
                            // Solid elevated tabletop cloud-bank shroud covering unseen terrain & props
                            float shroudY = Mathf.Max(2.45f, tile.TopY + 1.95f);
                            float skirtY = Mathf.Min(tile.TopY - 0.15f, shroudY - 1.8f);
                            AddFogHexCap(verts, norms, trisUnexplored, wp, shroudY, skirtY, HexMath.HexRadius * 1.02f);
                        }
                        else
                        {
                            // Subtle low rim around previously explored hexes (memory veil)
                            AddFogHexRing(verts, norms, trisExplored, wp, tile.TopY + 0.12f, HexMath.HexRadius * 0.72f, HexMath.HexRadius * 0.98f);
                        }
                    }
                }
            }

            _fogMesh.Clear();
            _fogMesh.subMeshCount = 2;
            _fogMesh.SetVertices(verts);
            _fogMesh.SetNormals(norms);
            _fogMesh.SetTriangles(trisUnexplored, 0, calculateBounds: false);
            _fogMesh.SetTriangles(trisExplored, 1, calculateBounds: false);
            _fogMesh.RecalculateBounds();
        }

        private static int GetUnitVisionRadius(TacticalUnitController u, long seed, WorldBiomePreset preset)
        {
            int r;
            switch (u.Profile.unitClass)
            {
                case UnitClass.Space:       r = 6; break;
                case UnitClass.Naval:       r = 6; break;
                case UnitClass.Air:         r = 5; break;
                case UnitClass.Tank:        r = 4; break;
                case UnitClass.Walker:      r = 4; break;
                case UnitClass.Underground: r = u.Stance == UnitStance.Burrowed ? 3 : 4; break;
                default:                    r = 4; break;
            }
            if (u.Profile.domainLayer == UnitDomainLayer.Ground)
            {
                HexTileData t = HexMath.SampleTile(seed, preset, u.AnchorHex.x, u.AnchorHex.y);
                if (t.Elevation >= 4) r += 1; // High-ground scout bonus
            }
            return r;
        }

        private static void AddFogHexCap(List<Vector3> verts, List<Vector3> norms, List<int> tris, Vector3 c, float y, float skirtY, float r)
        {
            int center = verts.Count;
            verts.Add(new Vector3(c.x, y + 0.18f, c.z));
            norms.Add(Vector3.up);
            for (int i = 0; i < 6; i++)
            {
                Vector2 p = UnitHex[i] * r;
                verts.Add(new Vector3(c.x + p.x, y, c.z + p.y));
                norms.Add(Vector3.up);
            }
            for (int i = 0; i < 6; i++)
            {
                tris.Add(center);
                tris.Add(center + 1 + ((i + 1) % 6));
                tris.Add(center + 1 + i);
            }

            // Soft cloud-bank side skirt so oblique camera angles see solid fog walls instead of floating discs
            for (int i = 0; i < 6; i++)
            {
                int n = (i + 1) % 6;
                Vector2 p0 = UnitHex[i] * r;
                Vector2 p1 = UnitHex[n] * r;
                Vector3 sideN = new Vector3(p0.x + p1.x, 0.25f, p0.y + p1.y).normalized;
                int s = verts.Count;
                verts.Add(new Vector3(c.x + p0.x, y,      c.z + p0.y));
                verts.Add(new Vector3(c.x + p1.x, y,      c.z + p1.y));
                verts.Add(new Vector3(c.x + p1.x, skirtY, c.z + p1.y));
                verts.Add(new Vector3(c.x + p0.x, skirtY, c.z + p0.y));
                norms.Add(sideN); norms.Add(sideN); norms.Add(sideN); norms.Add(sideN);
                tris.Add(s); tris.Add(s + 1); tris.Add(s + 2);
                tris.Add(s); tris.Add(s + 2); tris.Add(s + 3);
            }
        }

        private static void AddFogHexRing(List<Vector3> verts, List<Vector3> norms, List<int> tris, Vector3 c, float y, float rIn, float rOut)
        {
            for (int i = 0; i < 6; i++)
            {
                int n = (i + 1) % 6;
                int idx = verts.Count;
                verts.Add(new Vector3(c.x + UnitHex[i].x * rIn,  y, c.z + UnitHex[i].y * rIn));
                verts.Add(new Vector3(c.x + UnitHex[n].x * rIn,  y, c.z + UnitHex[n].y * rIn));
                verts.Add(new Vector3(c.x + UnitHex[n].x * rOut, y, c.z + UnitHex[n].y * rOut));
                verts.Add(new Vector3(c.x + UnitHex[i].x * rOut, y, c.z + UnitHex[i].y * rOut));
                norms.Add(Vector3.up); norms.Add(Vector3.up); norms.Add(Vector3.up); norms.Add(Vector3.up);
                tris.Add(idx); tris.Add(idx + 2); tris.Add(idx + 1);
                tris.Add(idx); tris.Add(idx + 3); tris.Add(idx + 2);
            }
        }
    }
}
