using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using FactionCommand.Core;

namespace FactionCommand.World
{
    /// <summary>
    /// Underground X-Ray Vision Layer:
    /// When the commander switches to [1] UNDERGROUND view, renders a glowing subterranean X-Ray hex grid
    /// at exact tile depth (-1 TILE = -1.65m sub-surface, or -2 TILES = -3.30m deep crust),
    /// glowing carved Tunnel Conduits where burrowing rigs dug, Magma Pockets under Volcanoes/Lava,
    /// and Ocean Trench Bedrock under Deep Ocean!
    /// </summary>
    public class UndergroundXRaySystem : MonoBehaviour
    {
        public static UndergroundXRaySystem Instance { get; private set; }

        public int ActiveDepthTiles { get; private set; } = 1; // 1 = -1 TILE (-1.65m), 2 = -2 TILES (-3.30m)
        public bool IsXRayActive { get; private set; }

        private long _seed;
        private WorldBiomePreset _preset;
        private Vector3 _focus;
        private Vector2Int _lastCenter = new Vector2Int(int.MinValue, int.MinValue);

        private GameObject _meshObj;
        private MeshFilter _mf;
        private MeshRenderer _mr;
        private Mesh _mesh;

        private Material _matGridAmber;
        private Material _matTunnelCyan;
        private Material _matMagmaDanger;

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
            if (Instance == null) Instance = this;
            if (_meshObj != null) return;

            _meshObj = new GameObject("UndergroundXRayStratum");
            _meshObj.transform.SetParent(transform, false);
            _mf = _meshObj.AddComponent<MeshFilter>();
            _mr = _meshObj.AddComponent<MeshRenderer>();
            _mr.shadowCastingMode = ShadowCastingMode.Off;
            _mr.receiveShadows = false;

            _matGridAmber   = FactionCommandPalette.CreateUrpLit("XRayGridAmber",   FactionCommandPalette.XRayGridAmber, 0.1f, 0.5f, FactionCommandPalette.XRayGridAmber * 1.8f);
            _matTunnelCyan  = FactionCommandPalette.CreateUrpLit("XRayTunnelCyan",  FactionCommandPalette.TacticalTeal,  0.1f, 0.5f, FactionCommandPalette.TacticalTeal * 2.4f);
            _matMagmaDanger = FactionCommandPalette.CreateUrpLit("XRayMagmaDanger", FactionCommandPalette.HexLavaGlow,   0.1f, 0.4f, FactionCommandPalette.HexLavaGlow * 2.8f);
            _mr.sharedMaterials = new[] { _matGridAmber, _matTunnelCyan, _matMagmaDanger };

            _mesh = new Mesh { name = "UndergroundXRayMesh", indexFormat = IndexFormat.UInt32 };
            _mf.sharedMesh = _mesh;
            _meshObj.SetActive(false);
        }

        public void InitializeForWorld(long seed, WorldBiomePreset preset)
        {
            EnsureInitialized();
            _seed = seed;
            _preset = preset;
            _focus = Vector3.zero;
            ActiveDepthTiles = 1;
            _lastCenter = new Vector2Int(int.MinValue, int.MinValue);
            SetXRayActive(false);
        }

        public void SetFocus(Vector3 worldFocus) => _focus = worldFocus;

        public void SetXRayActive(bool active)
        {
            EnsureInitialized();
            IsXRayActive = active;
            _meshObj.SetActive(active);
            if (active) RebuildXRayMesh(force: true);
        }

        public void SetDepthTiles(int depthTiles)
        {
            ActiveDepthTiles = Mathf.Clamp(depthTiles, 1, 2);
            if (IsXRayActive) RebuildXRayMesh(force: true);
        }

        public string DepthReadout()
        {
            float meters = ActiveDepthTiles * HexMath.UndergroundTileDepthUnit;
            return $"DEPTH: -{ActiveDepthTiles} TILE ({meters:0.0}m SUB-SURFACE)";
        }

        public void MarkDirty()
        {
            _lastCenter = new Vector2Int(int.MinValue, int.MinValue);
            if (IsXRayActive) RebuildXRayMesh(force: true);
        }

        private void Update()
        {
            if (!IsXRayActive) return;
            RebuildXRayMesh(force: false);
        }

        private void RebuildXRayMesh(bool force)
        {
            Vector2Int centerHex = HexMath.WorldToHex(_focus);
            if (!force && HexMath.HexDistance(centerHex, _lastCenter) < 2) return;
            _lastCenter = centerHex;

            var verts = new List<Vector3>(8192);
            var norms = new List<Vector3>(8192);
            var trisAmber = new List<int>(8192);
            var trisTunnel = new List<int>(4096);
            var trisMagma = new List<int>(2048);

            const int radius = 9;
            float depthOffset = ActiveDepthTiles * HexMath.UndergroundTileDepthUnit;

            for (int dq = -radius; dq <= radius; dq++)
            {
                int rMin = Mathf.Max(-radius, -dq - radius);
                int rMax = Mathf.Min(radius, -dq + radius);
                for (int dr = rMin; dr <= rMax; dr++)
                {
                    int q = centerHex.x + dq;
                    int r = centerHex.y + dr;
                    HexTileData tile = HexMath.SampleTile(_seed, _preset, q, r);
                    Vector3 wp = HexMath.HexToWorld(q, r, 0f);
                    // X-Ray overlay projects glowing subterranean depth rings right above the dimmed surface cutout
                    // PLUS vertical depth pillars down to -1 TILE depth so the subterranean stratum reads like true X-Ray!
                    float xrayY = tile.TopY + 0.14f;

                    if (tile.IsLavaHazard)
                    {
                        AddHexCap(verts, norms, trisMagma, wp, xrayY + 0.04f, HexMath.HexRadius * 0.78f);
                    }
                    else if (tile.HasTunnelMound)
                    {
                        // Bright cyan glowing tunnel conduit + vertical depth shaft!
                        AddHexRing(verts, norms, trisTunnel, wp, xrayY + 0.06f, HexMath.HexRadius * 0.35f, HexMath.HexRadius * 0.88f);
                        AddHexCap(verts, norms, trisTunnel, wp, xrayY - depthOffset * 0.25f, HexMath.HexRadius * 0.42f);
                    }
                    else if (tile.Biome != HexBiome.DeepOcean)
                    {
                        // Subterranean rock strata X-Ray grid outline
                        AddHexRing(verts, norms, trisAmber, wp, xrayY, HexMath.HexRadius * 0.84f, HexMath.HexRadius * 0.94f);
                    }
                }
            }

            _mesh.Clear();
            _mesh.subMeshCount = 3;
            _mesh.SetVertices(verts);
            _mesh.SetNormals(norms);
            _mesh.SetTriangles(trisAmber, 0, calculateBounds: false);
            _mesh.SetTriangles(trisTunnel, 1, calculateBounds: false);
            _mesh.SetTriangles(trisMagma, 2, calculateBounds: false);
            _mesh.RecalculateBounds();
        }

        private static void AddHexCap(List<Vector3> verts, List<Vector3> norms, List<int> tris, Vector3 c, float y, float r)
        {
            int center = verts.Count;
            verts.Add(new Vector3(c.x, y, c.z));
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
        }

        private static void AddHexRing(List<Vector3> verts, List<Vector3> norms, List<int> tris, Vector3 c, float y, float rIn, float rOut)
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
                tris.Add(idx); tris.Add(idx + 1); tris.Add(idx + 2);
                tris.Add(idx); tris.Add(idx + 2); tris.Add(idx + 3);
            }
        }
    }
}
