using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using FactionCommand.Core;

namespace FactionCommand.World
{
    /// <summary>
    /// Streams an infinite Minecraft-seeded Heroscape-style 3D hex world around the active camera focus.
    /// Dynamically builds and recycles 10x10 hex chunks with zero border wall, highlights the hovered hex tile,
    /// and places starter tabletop squads cleanly onto dry terrain near the origin.
    /// </summary>
    public class InfiniteHexWorld : MonoBehaviour
    {
        public static InfiniteHexWorld Instance { get; private set; }

        public string ActiveSeedText { get; private set; } = "REACH-2552";
        public long ActiveSeed { get; private set; }
        public WorldBiomePreset ActivePreset { get; private set; } = WorldBiomePreset.Balanced;
        public bool IsWorldActive { get; private set; }
        public int LoadedChunkCount => _chunks.Count;
        public HexTileData HoveredTile { get; private set; }
        public bool HasHoveredTile { get; private set; }

        public event Action<HexTileData> OnHoveredTileChanged;

        private const int StreamRadiusChunks = 3; // 7x7 chunks = 4,900 live beveled 3D hexes around camera
        private const int MaxChunksPerFrame = 3;

        private Transform _chunksRoot;
        private Transform _squadsRoot;
        private Transform _hoverRing;
        private Material[] _chunkMaterials;
        private readonly Dictionary<Vector2Int, GameObject> _chunks = new Dictionary<Vector2Int, GameObject>();
        private readonly Queue<Vector2Int> _buildQueue = new Queue<Vector2Int>();
        private readonly HashSet<Vector2Int> _queuedSet = new HashSet<Vector2Int>();

        private Vector2Int _lastCenterChunk = new Vector2Int(int.MinValue, int.MinValue);
        private Vector2Int _lastHoveredHex = new Vector2Int(int.MinValue, int.MinValue);
        private Vector3 _streamFocus;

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
            if (_chunksRoot != null) return;
            _chunksRoot = new GameObject("InfiniteHexChunks").transform;
            _chunksRoot.SetParent(transform, false);

            _squadsRoot = new GameObject("TabletopSquads").transform;
            _squadsRoot.SetParent(transform, false);

            _chunkMaterials = new Material[HexChunkBuilder.SubmeshCount];
            _chunkMaterials[HexChunkBuilder.MatWater]      = FactionCommandPalette.CreateUrpLit("HexWater",      FactionCommandPalette.HexWater,      0.15f, 0.78f, FactionCommandPalette.HexWaterGlow * 0.45f);
            _chunkMaterials[HexChunkBuilder.MatSandTop]    = FactionCommandPalette.CreateUrpLit("HexSandTop",    FactionCommandPalette.HexSandTop,    0.04f, 0.18f);
            _chunkMaterials[HexChunkBuilder.MatSandWall]   = FactionCommandPalette.CreateUrpLit("HexSandWall",   FactionCommandPalette.HexSandWall,   0.05f, 0.15f);
            _chunkMaterials[HexChunkBuilder.MatGrassTop]   = FactionCommandPalette.CreateUrpLit("HexGrassTop",   FactionCommandPalette.HexGrassTop,   0.02f, 0.16f);
            _chunkMaterials[HexChunkBuilder.MatEarthWall]  = FactionCommandPalette.CreateUrpLit("HexEarthWall",  FactionCommandPalette.HexEarthWall,  0.04f, 0.12f);
            _chunkMaterials[HexChunkBuilder.MatRockTop]    = FactionCommandPalette.CreateUrpLit("HexRockTop",    FactionCommandPalette.HexRockTop,    0.10f, 0.25f);
            _chunkMaterials[HexChunkBuilder.MatRockWall]   = FactionCommandPalette.CreateUrpLit("HexRockWall",   FactionCommandPalette.HexRockWall,   0.12f, 0.20f);
            _chunkMaterials[HexChunkBuilder.MatSnowTop]    = FactionCommandPalette.CreateUrpLit("HexSnowTop",    FactionCommandPalette.HexSnowTop,    0.05f, 0.42f);
            _chunkMaterials[HexChunkBuilder.MatTreeTrunk]  = FactionCommandPalette.CreateUrpLit("HexTreeTrunk",  FactionCommandPalette.HexTreeTrunk,  0.02f, 0.12f);
            _chunkMaterials[HexChunkBuilder.MatPineDark]   = FactionCommandPalette.CreateUrpLit("HexPineDark",   FactionCommandPalette.HexPineDark,   0.02f, 0.18f);
            _chunkMaterials[HexChunkBuilder.MatPineLight]  = FactionCommandPalette.CreateUrpLit("HexPineLight",  FactionCommandPalette.HexPineLight,  0.02f, 0.22f);
            _chunkMaterials[HexChunkBuilder.MatForestBase] = FactionCommandPalette.CreateUrpLit("HexForestBase", FactionCommandPalette.HexForestBase, 0.15f, 0.30f);
            _chunkMaterials[HexChunkBuilder.MatObjective]  = FactionCommandPalette.CreateUrpLit("HexObjective",  FactionCommandPalette.TacticalTeal,  0.10f, 0.50f, FactionCommandPalette.TacticalTeal * 1.9f);

            BuildHoverCursor();
        }

        public void LoadWorld(string seedText, WorldBiomePreset preset)
        {
            EnsureInitialized();
            ClearChunks();

            ActiveSeedText = string.IsNullOrWhiteSpace(seedText) ? "REACH-2552" : seedText.Trim();
            ActiveSeed = HexMath.ParseSeed(ActiveSeedText);
            ActivePreset = preset;
            IsWorldActive = true;
            _streamFocus = Vector3.zero;
            _lastCenterChunk = new Vector2Int(int.MinValue, int.MinValue);

            _chunksRoot.gameObject.SetActive(true);
            _squadsRoot.gameObject.SetActive(true);
            if (_hoverRing != null) _hoverRing.gameObject.SetActive(true);

            // Synchronously build the immediate 3x3 center chunks so the first frame is 100% populated immediately
            UpdateStreamingCenter(Vector3.zero, immediateCoreRadius: 1);
            SpawnStarterSquadsOnHexes();
        }

        public void HideWorld()
        {
            IsWorldActive = false;
            if (_chunksRoot != null) _chunksRoot.gameObject.SetActive(false);
            if (_squadsRoot != null) _squadsRoot.gameObject.SetActive(false);
            if (_hoverRing != null) _hoverRing.gameObject.SetActive(false);
        }

        public void SetStreamingFocus(Vector3 worldFocus)
        {
            _streamFocus = worldFocus;
        }

        private void Update()
        {
            if (!IsWorldActive) return;

            UpdateStreamingCenter(_streamFocus, immediateCoreRadius: 0);

            int built = 0;
            while (_buildQueue.Count > 0 && built < MaxChunksPerFrame)
            {
                Vector2Int cc = _buildQueue.Dequeue();
                _queuedSet.Remove(cc);
                if (_chunks.ContainsKey(cc)) continue;
                CreateChunkObject(cc);
                built++;
            }

            UpdateHexHover();
        }

        private void UpdateStreamingCenter(Vector3 worldFocus, int immediateCoreRadius)
        {
            Vector2Int hex = HexMath.WorldToHex(worldFocus);
            Vector2Int centerChunk = new Vector2Int(
                HexMath.FloorDiv(hex.x, HexMath.ChunkSize),
                HexMath.FloorDiv(hex.y, HexMath.ChunkSize));

            if (centerChunk == _lastCenterChunk) return;
            _lastCenterChunk = centerChunk;

            // Unload chunks outside StreamRadiusChunks + 1
            var toRemove = new List<Vector2Int>();
            foreach (KeyValuePair<Vector2Int, GameObject> kvp in _chunks)
            {
                int dx = Mathf.Abs(kvp.Key.x - centerChunk.x);
                int dy = Mathf.Abs(kvp.Key.y - centerChunk.y);
                if (dx > StreamRadiusChunks + 1 || dy > StreamRadiusChunks + 1)
                    toRemove.Add(kvp.Key);
            }
            for (int i = 0; i < toRemove.Count; i++)
            {
                Vector2Int k = toRemove[i];
                GameObject go = _chunks[k];
                if (go != null)
                {
                    MeshFilter mf = go.GetComponent<MeshFilter>();
                    if (mf != null && mf.sharedMesh != null) Destroy(mf.sharedMesh);
                    Destroy(go);
                }
                _chunks.Remove(k);
            }

            // Enqueue missing chunks in radial order (closest first)
            for (int ring = 0; ring <= StreamRadiusChunks; ring++)
            {
                for (int dx = -ring; dx <= ring; dx++)
                {
                    for (int dy = -ring; dy <= ring; dy++)
                    {
                        if (Mathf.Max(Mathf.Abs(dx), Mathf.Abs(dy)) != ring) continue;
                        var cc = new Vector2Int(centerChunk.x + dx, centerChunk.y + dy);
                        if (_chunks.ContainsKey(cc)) continue;

                        if (ring <= immediateCoreRadius)
                        {
                            CreateChunkObject(cc);
                        }
                        else if (_queuedSet.Add(cc))
                        {
                            _buildQueue.Enqueue(cc);
                        }
                    }
                }
            }
        }

        private void CreateChunkObject(Vector2Int cc)
        {
            var go = new GameObject($"HexChunk_{cc.x}_{cc.y}");
            go.transform.SetParent(_chunksRoot, false);

            Mesh mesh = HexChunkBuilder.BuildChunkMesh(ActiveSeed, ActivePreset, cc.x, cc.y);
            MeshFilter mf = go.AddComponent<MeshFilter>();
            mf.sharedMesh = mesh;

            MeshRenderer mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterials = _chunkMaterials;

            MeshCollider mc = go.AddComponent<MeshCollider>();
            mc.sharedMesh = mesh;

            _chunks[cc] = go;
        }

        private void ClearChunks()
        {
            _buildQueue.Clear();
            _queuedSet.Clear();
            foreach (KeyValuePair<Vector2Int, GameObject> kvp in _chunks)
            {
                if (kvp.Value == null) continue;
                MeshFilter mf = kvp.Value.GetComponent<MeshFilter>();
                if (mf != null && mf.sharedMesh != null) Destroy(mf.sharedMesh);
                Destroy(kvp.Value);
            }
            _chunks.Clear();
        }

        private void UpdateHexHover()
        {
            Camera cam = Camera.main;
            Mouse mouse = Mouse.current;
            if (cam == null || mouse == null) return;

            Ray ray = cam.ScreenPointToRay(mouse.position.ReadValue());
            Vector3 hitPoint;
            if (Physics.Raycast(ray, out RaycastHit hit, 250f))
            {
                hitPoint = hit.point;
            }
            else
            {
                Plane plane = new Plane(Vector3.up, Vector3.up * 0.6f);
                if (!plane.Raycast(ray, out float enter)) return;
                hitPoint = ray.GetPoint(enter);
            }

            Vector2Int hex = HexMath.WorldToHex(hitPoint);
            if (hex != _lastHoveredHex)
            {
                _lastHoveredHex = hex;
                HoveredTile = HexMath.SampleTile(ActiveSeed, ActivePreset, hex.x, hex.y);
                HasHoveredTile = true;
                if (_hoverRing != null)
                {
                    _hoverRing.position = HexMath.HexToWorld(hex.x, hex.y, HoveredTile.TopY + 0.05f);
                }
                OnHoveredTileChanged?.Invoke(HoveredTile);
            }

            if (_hoverRing != null)
            {
                float s = 1f + 0.03f * Mathf.Sin(Time.unscaledTime * 5f);
                _hoverRing.localScale = new Vector3(s, 1f, s);
            }
        }

        private void BuildHoverCursor()
        {
            var go = new GameObject("HexHoverCursor");
            go.transform.SetParent(transform, false);
            _hoverRing = go.transform;

            var mesh = new Mesh { name = "HoverHexRing" };
            var verts = new List<Vector3>();
            var norms = new List<Vector3>();
            var tris = new List<int>();

            float rIn = HexMath.HexRadius * 0.80f;
            float rOut = HexMath.HexRadius * 0.96f;
            for (int i = 0; i < 6; i++)
            {
                float a0 = (60f * i - 30f) * Mathf.Deg2Rad;
                float a1 = (60f * ((i + 1) % 6) - 30f) * Mathf.Deg2Rad;
                Vector3 i0 = new Vector3(Mathf.Cos(a0) * rIn, 0f, Mathf.Sin(a0) * rIn);
                Vector3 i1 = new Vector3(Mathf.Cos(a1) * rIn, 0f, Mathf.Sin(a1) * rIn);
                Vector3 o0 = new Vector3(Mathf.Cos(a0) * rOut, 0f, Mathf.Sin(a0) * rOut);
                Vector3 o1 = new Vector3(Mathf.Cos(a1) * rOut, 0f, Mathf.Sin(a1) * rOut);
                int idx = verts.Count;
                verts.Add(i0); verts.Add(i1); verts.Add(o1); verts.Add(o0);
                norms.Add(Vector3.up); norms.Add(Vector3.up); norms.Add(Vector3.up); norms.Add(Vector3.up);
                tris.Add(idx); tris.Add(idx + 2); tris.Add(idx + 1);
                tris.Add(idx); tris.Add(idx + 3); tris.Add(idx + 2);
            }
            mesh.SetVertices(verts);
            mesh.SetNormals(norms);
            mesh.SetTriangles(tris, 0);
            mesh.RecalculateBounds();

            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            go.AddComponent<MeshRenderer>().sharedMaterial = FactionCommandPalette.CreateUrpLit(
                "HexCursorMat", FactionCommandPalette.BrassBright, 0.1f, 0.5f, FactionCommandPalette.BrassBright * 2.2f);
            go.SetActive(false);
        }

        private void SpawnStarterSquadsOnHexes()
        {
            for (int i = _squadsRoot.childCount - 1; i >= 0; i--)
                Destroy(_squadsRoot.GetChild(i).gameObject);

            Material matAlpha = FactionCommandPalette.CreateUrpLit("HexSquadAlpha", FactionCommandPalette.SquadAlpha, 0.35f, 0.45f);
            Material matBeta  = FactionCommandPalette.CreateUrpLit("HexSquadBeta",  FactionCommandPalette.SquadBeta,  0.35f, 0.45f);
            Material matBrass = FactionCommandPalette.CreateUrpLit("HexSquadBrass", FactionCommandPalette.BrassGold,  0.72f, 0.58f);
            Material matBase  = FactionCommandPalette.CreateUrpLit("HexSquadBase",  FactionCommandPalette.VoidInk,    0.20f, 0.35f);
            Material matTeal  = FactionCommandPalette.CreateUrpLit("HexSquadTeal",  FactionCommandPalette.TacticalTeal, 0.2f, 0.45f, FactionCommandPalette.TacticalTeal * 1.4f);

            Vector2Int[] alphaHexes = { new Vector2Int(-3, 0), new Vector2Int(-2, 1), new Vector2Int(-3, 1) };
            Vector2Int[] betaHexes  = { new Vector2Int(3, 0),  new Vector2Int(2, -1), new Vector2Int(3, -1) };

            for (int i = 0; i < alphaHexes.Length; i++)
                SpawnMiniatureOnHex($"AlphaUnit_{i + 1}", alphaHexes[i], 60f, matAlpha, matBrass, matBase, isWalker: i == 0);

            for (int i = 0; i < betaHexes.Length; i++)
                SpawnMiniatureOnHex($"BetaUnit_{i + 1}", betaHexes[i], -120f, matBeta, matTeal, matBase, isWalker: i == 0);
        }

        private void SpawnMiniatureOnHex(string name, Vector2Int coord, float yaw, Material bodyMat, Material accentMat, Material baseMat, bool isWalker)
        {
            HexTileData tile = HexMath.SampleTile(ActiveSeed, ActivePreset, coord.x, coord.y);
            Vector3 pos = HexMath.HexToWorld(coord.x, coord.y, tile.TopY);

            Transform root = new GameObject(name).transform;
            root.SetParent(_squadsRoot, false);
            root.position = pos;
            root.rotation = Quaternion.Euler(0f, yaw, 0f);

            if (isWalker)
            {
                MakePart(PrimitiveType.Cylinder, "Base", new Vector3(0f, 0.05f, 0f), new Vector3(1.15f, 0.05f, 1.15f), baseMat, root);
                MakePart(PrimitiveType.Cube, "LegL", new Vector3(-0.28f, 0.36f, 0f), new Vector3(0.20f, 0.62f, 0.26f), baseMat, root);
                MakePart(PrimitiveType.Cube, "LegR", new Vector3(0.28f, 0.36f, 0f), new Vector3(0.20f, 0.62f, 0.26f), baseMat, root);
                MakePart(PrimitiveType.Cube, "Hull", new Vector3(0f, 1.0f, 0f), new Vector3(0.88f, 0.76f, 0.72f), bodyMat, root);
                MakePart(PrimitiveType.Cube, "Crest", new Vector3(0f, 1.42f, 0.04f), new Vector3(0.64f, 0.12f, 0.48f), accentMat, root);
                MakePart(PrimitiveType.Cube, "Cannon", new Vector3(0.58f, 0.96f, 0.28f), new Vector3(0.20f, 0.22f, 0.92f), accentMat, root);
            }
            else
            {
                MakePart(PrimitiveType.Cylinder, "Base", new Vector3(0f, 0.04f, 0f), new Vector3(0.66f, 0.04f, 0.66f), baseMat, root);
                MakePart(PrimitiveType.Cube, "Torso", new Vector3(0f, 0.48f, 0f), new Vector3(0.28f, 0.42f, 0.20f), bodyMat, root);
                MakePart(PrimitiveType.Cube, "Pauldrons", new Vector3(0f, 0.64f, 0f), new Vector3(0.46f, 0.17f, 0.24f), accentMat, root);
                MakePart(PrimitiveType.Sphere, "Helmet", new Vector3(0f, 0.82f, 0.02f), new Vector3(0.20f, 0.20f, 0.20f), bodyMat, root);
                MakePart(PrimitiveType.Cube, "Rifle", new Vector3(0.18f, 0.50f, 0.20f), new Vector3(0.08f, 0.08f, 0.46f), baseMat, root);
            }
        }

        private static void MakePart(PrimitiveType type, string name, Vector3 pos, Vector3 scale, Material mat, Transform parent)
        {
            GameObject go = GameObject.CreatePrimitive(type);
            go.name = name;
            go.transform.SetParent(parent, false);
            go.transform.localPosition = pos;
            go.transform.localScale = scale;
            go.GetComponent<Renderer>().sharedMaterial = mat;
            Destroy(go.GetComponent<Collider>());
        }
    }
}
