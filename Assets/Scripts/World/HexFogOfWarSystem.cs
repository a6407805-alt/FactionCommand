using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using FactionCommand.Core;
using FactionCommand.Factions;
using FactionCommand.Turns;
using FactionCommand.Units;

namespace FactionCommand.World
{
    public enum HexVisibilityState
    {
        Unexplored = 0,
        Explored = 1,
        Visible = 2
    }

    /// <summary>Whose fog of war the map shows.</summary>
    public enum FogViewMode
    {
        /// <summary>Only what the selected unit itself can see (falls back to Commander when nothing is selected).</summary>
        Unit = 0,
        /// <summary>Every friendly unit's vision combined, plus recon satellites.</summary>
        Commander = 1
    }

    /// <summary>
    /// 3-State Tabletop Hex Fog of War (Unexplored Shroud, Explored Memory, Active Vision), per unit.
    /// Every unit has its own fog of war; Commander view combines them. Vision comes from the pure
    /// FactionCommand.Turns.VisionRules (also used by the turn resolver): standard infantry radius 4, tanks 1.5x,
    /// air 2x, orbital 5x, +1 hex per 2 terrain levels for ground units, ridges/forest/buildings block a ground
    /// unit's line of sight, and local weather cuts range. Burrowed units are blind and have no position fix
    /// until they surface, but their sonar detects other underground units. Enemy units outside the shown
    /// view's vision are hidden.
    /// </summary>
    public class HexFogOfWarSystem : MonoBehaviour
    {
        public static HexFogOfWarSystem Instance { get; private set; }

        public bool FogEnabled { get; private set; } = true;

        /// <summary>GUESS: per-unit view is the default; [V] or the HUD VIEW button switches to Commander.</summary>
        // Commander view (all friendly units combined) by default: Unit view on its own hid most of the board.
        public FogViewMode ViewMode { get; private set; } = FogViewMode.Commander;

        /// <summary>The friendly unit whose own fog is shown (null = Commander view is shown).</summary>
        public TacticalUnitController ViewedUnit { get; private set; }

        /// <summary>The view actually on screen (Unit mode with nothing selected shows Commander).</summary>
        public FogViewMode EffectiveViewMode => ViewMode == FogViewMode.Unit && ViewedUnit != null ? FogViewMode.Unit : FogViewMode.Commander;

        /// <summary>Enemy underground units the team's sonar currently hears.</summary>
        public int SonarContactCount => _sonarContacts.Count;

        // Commander (team) vision and memory.
        private readonly HashSet<Vector2Int> _explored = new HashSet<Vector2Int>();
        private readonly HashSet<Vector2Int> _visible = new HashSet<Vector2Int>();
        // Each unit's own vision and memory.
        private readonly Dictionary<int, HashSet<Vector2Int>> _unitVisible = new Dictionary<int, HashSet<Vector2Int>>();
        private readonly Dictionary<int, HashSet<Vector2Int>> _unitExplored = new Dictionary<int, HashSet<Vector2Int>>();
        // Last hex where each friendly unit knew where it was (surface units always do; burrowed units don't).
        private readonly Dictionary<int, Vector2Int> _lastFix = new Dictionary<int, Vector2Int>();
        private readonly HashSet<int> _sonarContacts = new HashSet<int>();

        // What GetVisibility answers for (the view on screen).
        private HashSet<Vector2Int> _shownVisible;
        private HashSet<Vector2Int> _shownExplored;

        private GameObject _fogMeshObj;
        private MeshFilter _mf;
        private MeshRenderer _mr;
        private Material _matUnexplored;
        private Material _matExplored;
        private Mesh _fogMesh;
        private readonly Dictionary<long, float> _topYCache = new Dictionary<long, float>(8192);
        private readonly List<Vector3> _fogVerts = new List<Vector3>(16384);
        private readonly List<Vector3> _fogNorms = new List<Vector3>(16384);
        private readonly List<int> _fogTrisUnexplored = new List<int>(16384);
        private readonly List<int> _fogTrisExplored = new List<int>(4096);

        private static long PackHex(int q, int r) => ((long)q << 32) | (uint)r;

        public void InvalidateHeightCache() => _topYCache.Clear();

        private float GetCachedTopY(long seed, WorldBiomePreset preset, int q, int r)
        {
            long k = PackHex(q, r);
            if (_topYCache.TryGetValue(k, out float y)) return y;
            y = HexMath.SampleTile(seed, preset, q, r).TopY;
            _topYCache[k] = y;
            return y;
        }

        private static readonly Vector2[] UnitHex = BuildUnitHex();

        private static readonly Vector2Int[] EdgeNeighborDirs =
        {
            new Vector2Int( 1,  0),
            new Vector2Int( 0,  1),
            new Vector2Int(-1,  1),
            new Vector2Int(-1,  0),
            new Vector2Int( 0, -1),
            new Vector2Int( 1, -1)
        };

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
            _shownVisible = _visible;
            _shownExplored = _explored;
        }

        private void EnsureInitialized()
        {
            if (_shownVisible == null) { _shownVisible = _visible; _shownExplored = _explored; }
            if (_fogMeshObj != null) return;
            _fogMeshObj = new GameObject("HexFogOfWarShroud");
            _fogMeshObj.transform.SetParent(transform, false);
            _mf = _fogMeshObj.AddComponent<MeshFilter>();
            _mr = _fogMeshObj.AddComponent<MeshRenderer>();
            _mr.shadowCastingMode = ShadowCastingMode.Off;
            _mr.receiveShadows = false;

            _matUnexplored = FactionCommandPalette.CreateUrpLitTextured("FogShroudMat", FactionCommandPalette.BattleFogShroud, "HexTextures/Tex_SandCarved_Albedo", "HexTextures/Tex_SandCarved_Normal", 0.02f, 0.08f, 0.45f, 0.35f);
            _matExplored   = FactionCommandPalette.CreateUrpLit("FogExploredMat", FactionCommandPalette.BattleFogExplored, 0f, 0.14f);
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
            _unitVisible.Clear();
            _unitExplored.Clear();
            _lastFix.Clear();
            _sonarContacts.Clear();
            _topYCache.Clear();
            _shownVisible = _visible;
            _shownExplored = _explored;
            ExploreEntirePlayableMap(HexMath.ActiveMapBounds);
            _fogMeshObj.SetActive(FogEnabled);
        }

        /// <summary>
        /// Marks every hex inside the playable square map as Explored (terrain geography known corner-to-corner
        /// with zero black corner triangles, while enemy units &amp; live recon remain hidden outside active vision).
        /// </summary>
        public void ExploreEntirePlayableMap(MapBounds bounds)
        {
            if (!bounds.enabled) return;
            for (int row = bounds.minR; row <= bounds.maxR; row++)
            {
                for (int col = bounds.minCol; col <= bounds.maxCol; col++)
                {
                    MapBounds.OffsetToAxial(col, row, out int q, out int r);
                    _explored.Add(new Vector2Int(q, r));
                }
            }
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

        /// <summary>Switches between the selected unit's own fog and the combined Commander fog. Call RefreshFog after.</summary>
        public FogViewMode ToggleViewMode()
        {
            ViewMode = ViewMode == FogViewMode.Unit ? FogViewMode.Commander : FogViewMode.Unit;
            return ViewMode;
        }

        public void SetViewMode(FogViewMode mode) => ViewMode = mode;

        /// <summary>Which friendly unit's own fog Unit view shows. Non-friendly or null falls back to Commander. Call RefreshFog after.</summary>
        public void SetViewedUnit(TacticalUnitController unit)
        {
            ViewedUnit = unit != null && unit.TeamId == InfiniteHexWorld.LocalTeamId ? unit : null;
        }

        /// <summary>Visibility of a hex in the view on screen.</summary>
        public HexVisibilityState GetVisibility(int q, int r)
        {
            if (!FogEnabled) return HexVisibilityState.Visible;
            var c = new Vector2Int(q, r);
            if (_shownVisible != null && _shownVisible.Contains(c)) return HexVisibilityState.Visible;
            if (_shownExplored != null && _shownExplored.Contains(c)) return HexVisibilityState.Explored;
            return HexVisibilityState.Unexplored;
        }

        /// <summary>Visibility of a hex to the whole team (Commander view), whatever is on screen.</summary>
        public HexVisibilityState GetTeamVisibility(int q, int r)
        {
            if (!FogEnabled) return HexVisibilityState.Visible;
            var c = new Vector2Int(q, r);
            if (_visible.Contains(c)) return HexVisibilityState.Visible;
            if (_explored.Contains(c)) return HexVisibilityState.Explored;
            return HexVisibilityState.Unexplored;
        }

        /// <summary>
        /// Burrowed units don't know where they are: they keep the hex where they last had a surface fix.
        /// Returns false while the unit is burrowed; fix is the last known hex and drift how far it has gone since.
        /// </summary>
        public bool TryGetPositionFix(TacticalUnitController u, out Vector2Int fix, out int driftHexes)
        {
            fix = u != null ? u.AnchorHex : default;
            driftHexes = 0;
            if (u == null) return false;
            bool burrowed = u.Stance == UnitStance.Burrowed && u.Profile.domainLayer == UnitDomainLayer.Subterranean;
            if (!burrowed) return true;
            if (_lastFix.TryGetValue(u.UnitId, out Vector2Int last))
            {
                fix = last;
                driftHexes = HexKey.Distance(TurnUnitAdapter.ToKey(last), TurnUnitAdapter.ToKey(u.AnchorHex));
            }
            return false;
        }

        /// <summary>One-line HUD status for the view on screen.</summary>
        public string HudSummary()
        {
            if (!FogEnabled) return "FOG OF WAR: OFF";
            if (EffectiveViewMode == FogViewMode.Commander)
                return $"FOG: COMMANDER VIEW (ALL UNITS){(SonarContactCount > 0 ? $" · SONAR CONTACTS: {SonarContactCount}" : "")}";
            TacticalUnitController u = ViewedUnit;
            string name = u.DisplayName.ToUpperInvariant();
            if (!TryGetPositionFix(u, out Vector2Int fix, out int drift))
            {
                int heard = 0;
                foreach (int id in _sonarContacts) if (_unitSonarHeard.Contains((u.UnitId, id))) heard++;
                return $"FOG: {name} · BURROWED: NO VISION · NO POSITION FIX (LAST ({fix.x},{fix.y}){(drift > 0 ? $", ~{drift} HEX DRIFT" : "")}) · SURFACE TO LOCATE · SONAR CONTACTS: {heard}";
            }
            int radius = VisionRules.Radius(HexVisionMap.From(u), _lastMap);
            return $"FOG: {name} ONLY · VISION {radius} HEX";
        }

        private readonly HashSet<(int listener, int contact)> _unitSonarHeard = new HashSet<(int, int)>();
        private HexVisionMap _lastMap;

        public void RefreshFog(IReadOnlyList<TacticalUnitController> units, IEnumerable<Vector2Int> activeChunks, long seed, WorldBiomePreset preset)
        {
            EnsureInitialized();
            _visible.Clear();
            _sonarContacts.Clear();
            _unitSonarHeard.Clear();
            var map = new HexVisionMap(seed, preset);
            _lastMap = map;

            var friendlyViews = new List<VisionUnit>();
            if (units != null)
            {
                var liveIds = new HashSet<int>();

                // 1. Each friendly unit's own vision (VisionRules: class/altitude multiplier, height bonus, line of sight, weather).
                for (int i = 0; i < units.Count; i++)
                {
                    TacticalUnitController u = units[i];
                    if (u == null || u.TeamId != InfiniteHexWorld.LocalTeamId) continue;
                    VisionUnit vu = HexVisionMap.From(u);
                    friendlyViews.Add(vu);
                    liveIds.Add(u.UnitId);

                    if (!VisionRules.IsHiddenUnderground(vu)) _lastFix[u.UnitId] = u.AnchorHex; // on the surface: knows where it is

                    if (!_unitVisible.TryGetValue(u.UnitId, out HashSet<Vector2Int> mine))
                        _unitVisible[u.UnitId] = mine = new HashSet<Vector2Int>();
                    if (!_unitExplored.TryGetValue(u.UnitId, out HashSet<Vector2Int> memory))
                        _unitExplored[u.UnitId] = memory = new HashSet<Vector2Int>();
                    mine.Clear();
                    foreach (HexKey k in VisionRules.VisibleHexes(vu, map))
                    {
                        var h = TurnUnitAdapter.ToHex(k);
                        mine.Add(h);
                        memory.Add(h);
                        _visible.Add(h);
                        _explored.Add(h);
                    }
                }

                // Forget units that are gone.
                var stale = new List<int>();
                foreach (int id in _unitVisible.Keys) if (!liveIds.Contains(id)) stale.Add(id);
                foreach (int id in stale) { _unitVisible.Remove(id); _unitExplored.Remove(id); _lastFix.Remove(id); }
            }

            // 1b. Player-deployed Orbital Recon Satellites grant +5 vision around their hex (Commander view only).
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

            // 2. Choose the view on screen.
            if (ViewedUnit != null && (ViewedUnit.TeamId != InfiniteHexWorld.LocalTeamId || !_unitVisible.ContainsKey(ViewedUnit.UnitId)))
                ViewedUnit = null;
            bool unitView = EffectiveViewMode == FogViewMode.Unit;
            _shownVisible = unitView ? _unitVisible[ViewedUnit.UnitId] : _visible;
            _shownExplored = unitView ? _unitExplored[ViewedUnit.UnitId] : _explored;

            // 3. Show or hide enemy units: eyes for surface units, sonar for burrowed ones.
            if (units != null)
            {
                VisionUnit viewer = unitView ? HexVisionMap.From(ViewedUnit) : default;
                for (int i = 0; i < units.Count; i++)
                {
                    TacticalUnitController u = units[i];
                    if (u == null) continue;
                    if (u.TeamId == InfiniteHexWorld.LocalTeamId) { u.SetFogVisibility(true); continue; }

                    VisionUnit target = HexVisionMap.From(u);
                    if (VisionRules.IsHiddenUnderground(target))
                    {
                        foreach (VisionUnit f in friendlyViews)
                        {
                            if (!VisionRules.UnitDetects(f, target, map)) continue;
                            _sonarContacts.Add(u.UnitId);
                            _unitSonarHeard.Add((f.unitId, u.UnitId));
                        }
                    }

                    bool show;
                    if (!FogEnabled) show = true;
                    else if (unitView) show = VisionRules.UnitDetects(viewer, target, map);
                    else
                    {
                        show = VisionRules.TeamDetects(friendlyViews, InfiniteHexWorld.LocalTeamId, target, map)
                               || (!VisionRules.IsHiddenUnderground(target) && SatelliteCovers(u.AnchorHex));
                    }
                    u.SetFogVisibility(show);
                }
            }

            if (!FogEnabled || activeChunks == null)
            {
                _fogMeshObj.SetActive(false);
                return;
            }

            // 4. Rebuild batched 3D Fog-of-War shroud caps across loaded chunks using pooled lists & cached heights.
            _fogMeshObj.SetActive(true);
            _fogVerts.Clear();
            _fogNorms.Clear();
            _fogTrisUnexplored.Clear();
            _fogTrisExplored.Clear();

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
                        if (HexMath.ActiveMapBounds.enabled && !HexMath.ActiveMapBounds.ContainsHex(q, r)) continue;
                        var coord = new Vector2Int(q, r);
                        if (_shownVisible.Contains(coord)) continue;

                        bool isExplored = _shownExplored.Contains(coord);
                        if (!isExplored)
                        {
                            float topY = GetCachedTopY(seed, preset, q, r);
                            float centerY = topY + 1.85f;
                            float skirtY = topY - 2.4f;
                            AddSmoothFogHex(_fogVerts, _fogNorms, _fogTrisUnexplored, coord, topY, centerY, skirtY, HexMath.HexRadius * 1.005f, seed, preset);
                        }
                    }
                }
            }

            _fogMesh.Clear();
            _fogMesh.subMeshCount = 2;
            _fogMesh.SetVertices(_fogVerts);
            _fogMesh.SetNormals(_fogNorms);
            _fogMesh.SetTriangles(_fogTrisUnexplored, 0, calculateBounds: false);
            _fogMesh.SetTriangles(_fogTrisExplored, 1, calculateBounds: false);
            _fogMesh.RecalculateBounds();
        }

        private static bool SatelliteCovers(Vector2Int hex)
        {
            foreach (Vector2Int sat in HexMath.PlayerDeployedSatellites)
                if (HexKey.Distance(TurnUnitAdapter.ToKey(sat), TurnUnitAdapter.ToKey(hex)) <= 5) return true;
            return false;
        }

        private void AddSmoothFogHex(List<Vector3> verts, List<Vector3> norms, List<int> tris,
            Vector2Int coord, float tileTopY, float centerY, float skirtY, float r, long seed, WorldBiomePreset preset)
        {
            Vector3 c = HexMath.HexToWorld(coord.x, coord.y, 0f);
            float[] cornerY = new float[6];
            bool[] edgeExposed = new bool[6];
            bool[] edgeMapBorder = new bool[6];

            for (int e = 0; e < 6; e++)
            {
                Vector2Int nb = coord + EdgeNeighborDirs[e];
                edgeMapBorder[e] = HexMath.ActiveMapBounds.enabled && !HexMath.ActiveMapBounds.ContainsHex(nb.x, nb.y);
                edgeExposed[e] = !edgeMapBorder[e] && (_shownVisible.Contains(nb) || _shownExplored.Contains(nb));
            }

            for (int v = 0; v < 6; v++)
            {
                int prevEdge = (v + 5) % 6;
                int nextEdge = v;
                Vector2Int nbA = coord + EdgeNeighborDirs[prevEdge];
                Vector2Int nbB = coord + EdgeNeighborDirs[nextEdge];
                bool expA = edgeExposed[prevEdge];
                bool expB = edgeExposed[nextEdge];
                float topA = edgeMapBorder[prevEdge] ? tileTopY : GetCachedTopY(seed, preset, nbA.x, nbA.y);
                float topB = edgeMapBorder[nextEdge] ? tileTopY : GetCachedTopY(seed, preset, nbB.x, nbB.y);
                if (expA || expB)
                {
                    // Symmetric corner height across all 3 hexes meeting at vertex v (zero seam cracks!)
                    float tMax = Mathf.Max(tileTopY, Mathf.Max(topA, topB));
                    cornerY[v] = Mathf.Min(centerY, tMax + 0.08f);
                }
                else
                {
                    float yA = topA + 1.85f;
                    float yB = topB + 1.85f;
                    cornerY[v] = (centerY + yA + yB) / 3f;
                }
            }

            int centerIdx = verts.Count;
            verts.Add(new Vector3(c.x, centerY, c.z));
            norms.Add(Vector3.up);
            for (int v = 0; v < 6; v++)
            {
                Vector2 p = UnitHex[v] * r;
                verts.Add(new Vector3(c.x + p.x, cornerY[v], c.z + p.y));
                norms.Add(Vector3.up);
            }
            for (int i = 0; i < 6; i++)
            {
                int n = (i + 1) % 6;
                tris.Add(centerIdx);
                tris.Add(centerIdx + 1 + n);
                tris.Add(centerIdx + 1 + i);

                if (edgeExposed[i] || edgeMapBorder[i])
                {
                    Vector2 p0 = UnitHex[i] * r;
                    Vector2 p1 = UnitHex[n] * r;
                    Vector3 sideN = new Vector3(p0.x + p1.x, 0.30f, p0.y + p1.y).normalized;
                    int s = verts.Count;
                    verts.Add(new Vector3(c.x + p0.x, cornerY[i], c.z + p0.y));
                    verts.Add(new Vector3(c.x + p1.x, cornerY[n], c.z + p1.y));
                    verts.Add(new Vector3(c.x + p1.x, skirtY,     c.z + p1.y));
                    verts.Add(new Vector3(c.x + p0.x, skirtY,     c.z + p0.y));
                    norms.Add(sideN); norms.Add(sideN); norms.Add(sideN); norms.Add(sideN);
                    tris.Add(s); tris.Add(s + 1); tris.Add(s + 2);
                    tris.Add(s); tris.Add(s + 2); tris.Add(s + 3);
                }
            }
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
                tris.Add(idx); tris.Add(idx + 1); tris.Add(idx + 2);
                tris.Add(idx); tris.Add(idx + 2); tris.Add(idx + 3);
            }
        }
    }
}
