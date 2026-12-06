using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using FactionCommand.Core;

namespace FactionCommand.World
{
    /// <summary>
    /// High-Altitude Orbital / Space Layer (Y = 28.0m — WAY higher than Air &amp; Mountains!).
    /// Streams 3D Solar-Panel Satellites, tumbling Space Junk Debris fields, Orbital Asteroids,
    /// and a crisp holographic Orbital Hex Grid around the active camera focus.
    /// </summary>
    public class OrbitalLayerSystem : MonoBehaviour
    {
        public static OrbitalLayerSystem Instance { get; private set; }

        private bool _active;
        private long _seed;
        private Vector3 _focus;
        private Vector2Int _lastCenterHex = new Vector2Int(int.MinValue, int.MinValue);
        private BattlefieldCameraLayer _cameraLayer = BattlefieldCameraLayer.Ground;

        private Transform _root;
        private Transform _obstaclesRoot;
        private GameObject _gridObj;
        private MeshFilter _gridMf;
        private Mesh _gridMesh;

        private Material _matGrid;
        private Material _matSatMetal;
        private Material _matSatSolar;
        private Material _matSatBeacon;
        private Material _matJunk;
        private Material _matJunkDark;
        private Material _matDebrisWarn;
        private Material _matPlayerGold;
        private Material _matAsteroid;

        private readonly Dictionary<Vector2Int, Transform> _spawnedObstacles = new Dictionary<Vector2Int, Transform>();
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
            if (_root != null) return;

            _root = new GameObject("OrbitalExosphereLayer").transform;
            _root.SetParent(transform, false);

            _obstaclesRoot = new GameObject("OrbitalObstacles").transform;
            _obstaclesRoot.SetParent(_root, false);

            _matGrid      = FactionCommandPalette.CreateUrpLit("OrbitalGridMat",   FactionCommandPalette.OrbitalGrid,    0.1f, 0.5f, FactionCommandPalette.OrbitalGrid * 1.4f);
            _matSatMetal  = FactionCommandPalette.CreateUrpLit("SatMetalMat",      FactionCommandPalette.IvoryLight,     0.75f, 0.65f);
            _matSatSolar  = FactionCommandPalette.CreateUrpLit("SatSolarMat",      FactionCommandPalette.SatSolarBlue,   0.45f, 0.80f, FactionCommandPalette.HaloBlue * 0.45f);
            _matSatBeacon = FactionCommandPalette.CreateUrpLit("SatBeaconMat",     FactionCommandPalette.TacticalTeal,   0.1f, 0.5f, FactionCommandPalette.TacticalTeal * 2.8f);
            _matJunk       = FactionCommandPalette.CreateUrpLit("SpaceJunkMat",     FactionCommandPalette.SpaceJunkMetal, 0.68f, 0.35f);
            _matJunkDark   = FactionCommandPalette.CreateUrpLit("SpaceJunkDark",    FactionCommandPalette.CommandSteel,   0.72f, 0.28f);
            _matDebrisWarn = FactionCommandPalette.CreateUrpLit("DebrisWarnMat",    FactionCommandPalette.BrassBright,    0.20f, 0.50f, FactionCommandPalette.BrassGold * 1.4f);
            _matPlayerGold = FactionCommandPalette.CreateUrpLit("PlayerSatGold",    FactionCommandPalette.BrassGold,      0.78f, 0.65f, FactionCommandPalette.BrassGold * 0.45f);
            _matAsteroid   = FactionCommandPalette.CreateUrpLit("AsteroidRockMat",  FactionCommandPalette.AsteroidRock,   0.12f, 0.18f);

            _gridObj = new GameObject("OrbitalHexGrid");
            _gridObj.transform.SetParent(_root, false);
            _gridMf = _gridObj.AddComponent<MeshFilter>();
            MeshRenderer mr = _gridObj.AddComponent<MeshRenderer>();
            mr.sharedMaterial = _matGrid;
            mr.shadowCastingMode = ShadowCastingMode.Off;
            mr.receiveShadows = false;
            _gridMesh = new Mesh { name = "OrbitalHexGridMesh", indexFormat = IndexFormat.UInt32 };
            _gridMf.sharedMesh = _gridMesh;

            _root.gameObject.SetActive(false);
        }

        public void InitializeForWorld(long seed)
        {
            EnsureInitialized();
            ClearObstacles();
            _seed = seed;
            _active = true;
            _focus = Vector3.zero;
            _lastCenterHex = new Vector2Int(int.MinValue, int.MinValue);
            SetCameraLayer(_cameraLayer);
            RefreshAroundFocus(force: true);
        }

        public void Deactivate()
        {
            _active = false;
            if (_root != null) _root.gameObject.SetActive(false);
        }

        public void SetFocus(Vector3 worldFocus) => _focus = worldFocus;

        public void SetCameraLayer(BattlefieldCameraLayer layer)
        {
            _cameraLayer = layer;
            if (!_active || _root == null) return;

            // Show full Orbital Layer & Grid in Orbital View; keep subtle obstacles visible overhead in Air View; hide in Ground/Underground!
            bool showObstacles = (layer == BattlefieldCameraLayer.Orbital || layer == BattlefieldCameraLayer.Air);
            bool showGrid = (layer == BattlefieldCameraLayer.Orbital);

            _root.gameObject.SetActive(showObstacles);
            if (_gridObj != null) _gridObj.SetActive(showGrid);
            if (showObstacles) RefreshAroundFocus(force: true);
        }

        private void Update()
        {
            if (!_active || _root == null || !_root.gameObject.activeSelf) return;

            RefreshAroundFocus(force: false);

            float dt = Time.deltaTime;
            int idx = 0;
            foreach (KeyValuePair<Vector2Int, Transform> kvp in _spawnedObstacles)
            {
                if (kvp.Value == null) continue;
                float spin = 14f + (idx % 4) * 7f;
                kvp.Value.Rotate(Vector3.up, spin * dt, Space.Self);
                idx++;
            }
        }

        private void RefreshAroundFocus(bool force)
        {
            Vector2Int centerHex = HexMath.WorldToHex(_focus);
            if (!force && HexMath.HexDistance(centerHex, _lastCenterHex) < 2) return;
            _lastCenterHex = centerHex;

            const int radius = 9;

            // Remove far obstacles
            var toRemove = new List<Vector2Int>();
            foreach (KeyValuePair<Vector2Int, Transform> kvp in _spawnedObstacles)
            {
                if (HexMath.HexDistance(centerHex, kvp.Key) > radius + 2)
                    toRemove.Add(kvp.Key);
            }
            for (int i = 0; i < toRemove.Count; i++)
            {
                if (_spawnedObstacles[toRemove[i]] != null) Destroy(_spawnedObstacles[toRemove[i]].gameObject);
                _spawnedObstacles.Remove(toRemove[i]);
            }

            // Spawn Satellites, Space Junk, Asteroids + build holographic Orbital Hex Grid rings
            var verts = new List<Vector3>(4096);
            var norms = new List<Vector3>(4096);
            var tris = new List<int>(8192);

            for (int dq = -radius; dq <= radius; dq++)
            {
                int rMin = Mathf.Max(-radius, -dq - radius);
                int rMax = Mathf.Min(radius, -dq + radius);
                for (int dr = rMin; dr <= rMax; dr++)
                {
                    var h = new Vector2Int(centerHex.x + dq, centerHex.y + dr);
                    Vector3 wp = HexMath.HexToWorld(h.x, h.y, HexMath.OrbitalLayerAltitude);

                    if (HexMath.HexDistance(centerHex, h) <= 7)
                        AddThinHexRing(verts, norms, tris, wp + Vector3.down * 0.42f, HexMath.HexRadius * 0.88f, HexMath.HexRadius * 0.94f);

                    if (_spawnedObstacles.ContainsKey(h)) continue;
                    OrbitalObstacleType obs = HexMath.SampleOrbitalObstacle(_seed, h.x, h.y);
                    if (obs == OrbitalObstacleType.None) continue;

                    Transform obj = BuildObstacle(obs, h, wp);
                    _spawnedObstacles[h] = obj;
                }
            }

            _gridMesh.Clear();
            _gridMesh.SetVertices(verts);
            _gridMesh.SetNormals(norms);
            _gridMesh.SetTriangles(tris, 0, calculateBounds: false);
            _gridMesh.RecalculateBounds();
        }

        public void ForceRebuildHex(Vector2Int hex)
        {
            if (_spawnedObstacles.TryGetValue(hex, out Transform old) && old != null)
                Destroy(old.gameObject);
            _spawnedObstacles.Remove(hex);
            if (_active) RefreshAroundFocus(force: true);
        }

        private Transform BuildObstacle(OrbitalObstacleType type, Vector2Int hex, Vector3 worldPos)
        {
            var root = new GameObject($"Orbital_{type}_{hex.x}_{hex.y}").transform;
            root.SetParent(_obstaclesRoot, false);
            root.position = worldPos;
            uint h = HexMath.HashHex(_seed, hex.x, hex.y, 71u);
            root.rotation = Quaternion.Euler(0f, h % 360u, 0f);

            switch (type)
            {
                case OrbitalObstacleType.PlayerSatellite:
                    // Gleaming Player-Deployed Recon Satellite (BrassGold bus + glowing teal solar array + recon beacon!)
                    Part(PrimitiveType.Cylinder, "PlayerSatBus", Vector3.zero, new Vector3(0.62f, 0.48f, 0.62f), _matPlayerGold, root);
                    Part(PrimitiveType.Cube, "PlayerSolarL", new Vector3(-1.20f, 0f, 0f), new Vector3(1.62f, 0.05f, 0.62f), _matSatSolar, root);
                    Part(PrimitiveType.Cube, "PlayerSolarR", new Vector3( 1.20f, 0f, 0f), new Vector3(1.62f, 0.05f, 0.62f), _matSatSolar, root);
                    Part(PrimitiveType.Cylinder, "ReconDish", new Vector3(0f, 0.48f, 0.10f), new Vector3(0.52f, 0.09f, 0.52f), _matSatMetal, root).transform.localRotation = Quaternion.Euler(26f, 0f, 0f);
                    Part(PrimitiveType.Sphere, "ReconBeacon", new Vector3(0f, 0.72f, 0f), Vector3.one * 0.24f, _matSatBeacon, root);
                    break;

                case OrbitalObstacleType.Satellite:
                    // Rare Ancient Relay Satellite
                    Part(PrimitiveType.Cylinder, "SatBus", Vector3.zero, new Vector3(0.52f, 0.40f, 0.52f), _matSatMetal, root);
                    Part(PrimitiveType.Cube, "SolarWingL", new Vector3(-1.05f, 0f, 0f), new Vector3(1.40f, 0.05f, 0.52f), _matSatSolar, root);
                    Part(PrimitiveType.Cube, "SolarWingR", new Vector3( 1.05f, 0f, 0f), new Vector3(1.40f, 0.05f, 0.52f), _matSatSolar, root);
                    Part(PrimitiveType.Sphere, "Beacon", new Vector3(0f, 0.58f, 0f), Vector3.one * 0.16f, _matDebrisWarn, root);
                    break;

                case OrbitalObstacleType.DerelictHulk:
                    // Massive snapped warship wreckage hulk floating dark in orbit — impassable large obstacle!
                    GameObject spine = Part(PrimitiveType.Cube, "HulkSpine", new Vector3(0f, 0f, 0f), new Vector3(1.05f, 0.52f, 1.85f), _matJunkDark, root);
                    spine.transform.localRotation = Quaternion.Euler(14f, 0f, -22f);
                    GameObject ribA = Part(PrimitiveType.Cube, "HulkRibA", new Vector3(-0.48f, 0.26f, 0.42f), new Vector3(0.55f, 0.22f, 0.72f), _matJunk, root);
                    ribA.transform.localRotation = Quaternion.Euler(-20f, 18f, 32f);
                    GameObject ribB = Part(PrimitiveType.Cube, "HulkRibB", new Vector3(0.52f, -0.18f, -0.55f), new Vector3(0.68f, 0.16f, 0.65f), _matJunk, root);
                    ribB.transform.localRotation = Quaternion.Euler(28f, -35f, -15f);
                    Part(PrimitiveType.Cylinder, "DeadEngine", new Vector3(0.10f, -0.08f, -0.95f), new Vector3(0.45f, 0.30f, 0.45f), _matDebrisWarn, root).transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
                    break;

                case OrbitalObstacleType.DebrisCloud:
                    // Dense swirling shrapnel & fractured hull micro-debris field to avoid!
                    for (int s = 0; s < 7; s++)
                    {
                        float ang = (s / 7f) * Mathf.PI * 2f + (h % 10u) * 0.3f;
                        float rad = 0.25f + (s % 3) * 0.28f;
                        float yOff = ((s % 3) - 1) * 0.28f;
                        Vector3 pos = new Vector3(Mathf.Cos(ang) * rad, yOff, Mathf.Sin(ang) * rad);
                        Vector3 scl = (s % 2 == 0) ? new Vector3(0.46f, 0.08f, 0.32f) : new Vector3(0.24f, 0.20f, 0.26f);
                        GameObject shard = Part(s % 3 == 0 ? PrimitiveType.Sphere : PrimitiveType.Cube, $"Debris_{s}", pos, scl,
                            s == 0 ? _matDebrisWarn : (s % 2 == 0 ? _matJunk : _matJunkDark), root);
                        shard.transform.localRotation = Quaternion.Euler(s * 37f, s * 53f, s * 29f);
                    }
                    break;

                case OrbitalObstacleType.SpaceJunk:
                    // Tumbling derelict plates, sheared truss beams, broken fuel canisters
                    GameObject plateA = Part(PrimitiveType.Cube, "HullPlateA", new Vector3(-0.34f, 0.14f, 0.22f), new Vector3(0.95f, 0.09f, 0.56f), _matJunk, root);
                    plateA.transform.localRotation = Quaternion.Euler(24f, 35f, -18f);
                    GameObject plateB = Part(PrimitiveType.Cube, "HullPlateB", new Vector3(0.40f, -0.15f, -0.24f), new Vector3(0.72f, 0.11f, 0.42f), _matJunkDark, root);
                    plateB.transform.localRotation = Quaternion.Euler(-32f, -20f, 40f);
                    GameObject girder = Part(PrimitiveType.Cube, "TrussBeam", new Vector3(0.05f, 0.24f, -0.10f), new Vector3(0.11f, 0.11f, 1.45f), _matSatMetal, root);
                    girder.transform.localRotation = Quaternion.Euler(15f, 55f, 28f);
                    Part(PrimitiveType.Cylinder, "FuelPod", new Vector3(-0.18f, -0.12f, 0.18f), new Vector3(0.22f, 0.36f, 0.22f), _matDebrisWarn, root).transform.localRotation = Quaternion.Euler(45f, 12f, 60f);
                    break;

                case OrbitalObstacleType.Asteroid:
                    // Jagged iron-rock orbital asteroid cluster
                    GameObject rockA = Part(PrimitiveType.Sphere, "RockMain", Vector3.zero, new Vector3(1.18f, 0.90f, 1.08f), _matAsteroid, root);
                    rockA.transform.localRotation = Quaternion.Euler(18f, 42f, 12f);
                    Part(PrimitiveType.Cube, "RockCrag", new Vector3(0.38f, 0.22f, 0.26f), new Vector3(0.60f, 0.48f, 0.54f), _matAsteroid, root).transform.localRotation = Quaternion.Euler(35f, 15f, 44f);
                    Part(PrimitiveType.Sphere, "RockMoon", new Vector3(-0.56f, -0.18f, -0.36f), new Vector3(0.44f, 0.36f, 0.44f), _matJunkDark, root);
                    break;
            }
            return root;
        }

        private void ClearObstacles()
        {
            foreach (KeyValuePair<Vector2Int, Transform> kvp in _spawnedObstacles)
                if (kvp.Value != null) Destroy(kvp.Value.gameObject);
            _spawnedObstacles.Clear();
        }

        private static GameObject Part(PrimitiveType type, string name, Vector3 pos, Vector3 scale, Material mat, Transform parent)
        {
            GameObject go = GameObject.CreatePrimitive(type);
            go.name = name;
            Destroy(go.GetComponent<Collider>());
            go.transform.SetParent(parent, false);
            go.transform.localPosition = pos;
            go.transform.localScale = scale;
            MeshRenderer mr = go.GetComponent<MeshRenderer>();
            mr.sharedMaterial = mat;
            mr.shadowCastingMode = ShadowCastingMode.Off;
            return go;
        }

        private static void AddThinHexRing(List<Vector3> verts, List<Vector3> norms, List<int> tris, Vector3 c, float rIn, float rOut)
        {
            for (int i = 0; i < 6; i++)
            {
                int n = (i + 1) % 6;
                int idx = verts.Count;
                verts.Add(new Vector3(c.x + UnitHex[i].x * rIn,  c.y, c.z + UnitHex[i].y * rIn));
                verts.Add(new Vector3(c.x + UnitHex[n].x * rIn,  c.y, c.z + UnitHex[n].y * rIn));
                verts.Add(new Vector3(c.x + UnitHex[n].x * rOut, c.y, c.z + UnitHex[n].y * rOut));
                verts.Add(new Vector3(c.x + UnitHex[i].x * rOut, c.y, c.z + UnitHex[i].y * rOut));
                norms.Add(Vector3.up); norms.Add(Vector3.up); norms.Add(Vector3.up); norms.Add(Vector3.up);
                tris.Add(idx); tris.Add(idx + 1); tris.Add(idx + 2);
                tris.Add(idx); tris.Add(idx + 2); tris.Add(idx + 3);
            }
        }
    }
}
