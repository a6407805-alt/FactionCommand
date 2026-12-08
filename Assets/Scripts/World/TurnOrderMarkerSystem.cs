using System.Collections.Generic;
using UnityEngine;
using FactionCommand.Core;
using FactionCommand.Turns;
using FactionCommand.Units;

namespace FactionCommand.World
{
    /// <summary>
    /// Clickable/hoverable 3D handle attached to every persistent planning marker (Part F2).
    /// Hovering displays order details; clicking cancels that order (or un-holds a held unit).
    /// </summary>
    public sealed class OrderMarkerHandle : MonoBehaviour
    {
        public int orderId = -1;
        public int unitId = -1;
        public bool isHoldShield;
        public string tooltipText = "";
    }

    /// <summary>
    /// Persistent visual planning markers on the war table until all commanders press Ready (Part F2):
    ///   - Move order: brass path line + 3D destination flag/beacon
    ///   - Attack order: crimson trajectory line + 3D crosshair target marker
    ///   - Build / Bridge / Road order: holographic/ghost structure silhouette on target hex
    ///   - Held unit (Part F4): small shield emblem floating above the unit
    /// </summary>
    public sealed class TurnOrderMarkerSystem : MonoBehaviour
    {
        public static TurnOrderMarkerSystem Instance { get; private set; }

        public string HoveredTooltip { get; private set; } = "";
        public bool HasHoveredMarker => !string.IsNullOrEmpty(HoveredTooltip);

        private Transform _root;
        private Material _matMoveFlag;
        private Material _matAttackCrosshair;
        private Material _matBuildGhost;
        private Material _matHoldShield;
        private readonly List<GameObject> _markers = new List<GameObject>(64);

        private void Awake()
        {
            if (Instance != null && Instance != this) { Destroy(gameObject); return; }
            Instance = this;
        }

        private void OnDestroy()
        {
            if (Instance == this) Instance = null;
        }

        private void EnsureInitialized()
        {
            if (_root != null) return;
            _root = new GameObject("PersistentOrderMarkers").transform;
            _root.SetParent(transform, false);
            _matMoveFlag        = FactionCommandPalette.CreateUrpLit("OrderMoveFlagMat",      FactionCommandPalette.BrassBright,    0.25f, 0.55f, FactionCommandPalette.BrassBright * 1.4f);
            _matAttackCrosshair = FactionCommandPalette.CreateUrpLit("OrderAttackCrossMat",   FactionCommandPalette.SignalCrimson,  0.20f, 0.50f, FactionCommandPalette.SignalCrimson * 1.9f);
            _matBuildGhost      = FactionCommandPalette.CreateUrpLit("OrderBuildGhostMat",    FactionCommandPalette.TacticalTeal,   0.15f, 0.65f, FactionCommandPalette.TacticalTeal * 1.4f);
            _matHoldShield      = FactionCommandPalette.CreateUrpLit("OrderHoldShieldMat",    FactionCommandPalette.ConfirmEmerald, 0.30f, 0.55f, FactionCommandPalette.ConfirmEmerald * 1.2f);
        }

        public void Rebuild(InfiniteHexWorld world, IReadOnlyList<TurnOrder> orders, UnitWalkthroughState walkthrough)
        {
            EnsureInitialized();
            ClearMarkers();
            if (world == null) return;

            if (orders != null)
            {
                for (int i = 0; i < orders.Count; i++)
                {
                    TurnOrder o = orders[i];
                    if (o == null) continue;
                    TacticalUnitController u = world.FindUnitById(o.unitId);
                    string uName = u != null ? u.DisplayName : $"Unit #{o.unitId}";

                    if (o.kind == TurnOrderKind.Move && o.path != null && o.path.Count > 0)
                    {
                        HexKey dst = o.path[o.path.Count - 1];
                        HexTileData tile = HexMath.SampleTile(world.ActiveSeed, world.ActivePreset, dst.q, dst.r);
                        float y = u != null ? HexMath.GetDomainWorldY(u.Profile.domainLayer, tile.TopY) : tile.TopY;
                        Vector3 pos = HexMath.HexToWorld(dst.q, dst.r, y + 0.12f);
                        SpawnMoveFlag(pos, o.orderId, o.unitId, $"{uName}: MOVE to ({dst.q},{dst.r}) [{o.path.Count} hex] — Click to cancel");
                    }
                    else if (o.IsAttack)
                    {
                        Vector3 pos;
                        string tgtName;
                        TacticalUnitController tgt = o.intendedTargetUnitId >= 0 ? world.FindUnitById(o.intendedTargetUnitId) : null;
                        if (tgt != null)
                        {
                            pos = TurnUnitAdapter.BodyCentre(tgt) + Vector3.up * 0.35f;
                            tgtName = tgt.DisplayName;
                        }
                        else
                        {
                            HexTileData tile = HexMath.SampleTile(world.ActiveSeed, world.ActivePreset, o.intendedTargetHex.q, o.intendedTargetHex.r);
                            pos = HexMath.HexToWorld(o.intendedTargetHex.q, o.intendedTargetHex.r, tile.TopY + 0.45f);
                            tgtName = $"({o.intendedTargetHex.q},{o.intendedTargetHex.r})";
                        }
                        string wType = o.kind == TurnOrderKind.Grenade ? "GRENADE" : "ATTACK";
                        SpawnAttackCrosshair(pos, o.orderId, o.unitId, $"{uName}: {wType} {tgtName} — Click to cancel");
                    }
                    else if (o.kind == TurnOrderKind.Build || o.kind == TurnOrderKind.LayRoad || o.kind == TurnOrderKind.RaidRoad)
                    {
                        HexTileData tile = HexMath.SampleTile(world.ActiveSeed, world.ActivePreset, o.buildSite.q, o.buildSite.r);
                        Vector3 pos = HexMath.HexToWorld(o.buildSite.q, o.buildSite.r, tile.TopY);
                        string what = o.kind == TurnOrderKind.Build
                            ? (BaseBuildingRules.Spec((BaseBuildingType)o.buildingType)?.label ?? "BUILDING")
                            : (o.kind == TurnOrderKind.LayRoad ? "ROAD WORK" : "RAID ROAD");
                        SpawnBuildGhost(pos, o, what, $"{uName}: {what} at ({o.buildSite.q},{o.buildSite.r}) — Click to cancel");
                    }
                }
            }

            if (walkthrough != null)
            {
                foreach (int uid in walkthrough.HeldUnitIds)
                {
                    TacticalUnitController u = world.FindUnitById(uid);
                    if (u == null) continue;
                    Vector3 top = u.transform.position + Vector3.up * 1.45f;
                    SpawnHoldShield(top, uid, $"{u.DisplayName}: HOLDING POSITION (this turn only) — Click to resume");
                }
            }
        }

        public void UpdateHover(Ray ray)
        {
            HoveredTooltip = "";
            float hitR = FactionCommandBalanceConfig.Active.OrderMarkerHoverRadius;
            if (Physics.Raycast(ray, out RaycastHit hit, 280f))
            {
                OrderMarkerHandle mh = hit.collider.GetComponentInParent<OrderMarkerHandle>();
                if (mh != null)
                {
                    HoveredTooltip = mh.tooltipText;
                    return;
                }
            }
            // Fallback radial check so thin lines/markers stay easy to hover
            float best = hitR * hitR;
            for (int i = 0; i < _markers.Count; i++)
            {
                GameObject go = _markers[i];
                if (go == null) continue;
                OrderMarkerHandle mh = go.GetComponent<OrderMarkerHandle>();
                if (mh == null) continue;
                Vector3 toP = go.transform.position - ray.origin;
                float proj = Vector3.Dot(toP, ray.direction);
                if (proj < 0f) continue;
                float sqDist = (toP - ray.direction * proj).sqrMagnitude;
                if (sqDist < best)
                {
                    best = sqDist;
                    HoveredTooltip = mh.tooltipText;
                }
            }
        }

        public bool TryHandleMarkerLeftClick(Ray ray, SimultaneousTurnManager turns, InfiniteHexWorld world)
        {
            if (turns == null) return false;
            OrderMarkerHandle found = null;
            if (Physics.Raycast(ray, out RaycastHit hit, 280f))
                found = hit.collider.GetComponentInParent<OrderMarkerHandle>();

            if (found == null) return false;
            if (found.isHoldShield)
            {
                TacticalUnitController u = world != null ? world.FindUnitById(found.unitId) : null;
                if (u != null)
                {
                    turns.UnholdUnitThisTurn(u);
                    return true;
                }
                return false;
            }
            if (found.orderId >= 0)
                return turns.CancelOrderById(found.orderId);
            return false;
        }

        private void ClearMarkers()
        {
            for (int i = 0; i < _markers.Count; i++)
                if (_markers[i] != null) Destroy(_markers[i]);
            _markers.Clear();
            HoveredTooltip = "";
        }

        private GameObject CreateHandleRoot(string name, Vector3 pos, int orderId, int unitId, bool hold, string tooltip)
        {
            var go = new GameObject(name);
            go.transform.SetParent(_root, false);
            go.transform.position = pos;
            var h = go.AddComponent<OrderMarkerHandle>();
            h.orderId = orderId;
            h.unitId = unitId;
            h.isHoldShield = hold;
            h.tooltipText = tooltip;
            var col = go.AddComponent<SphereCollider>();
            col.radius = 0.55f;
            col.isTrigger = false;
            _markers.Add(go);
            return go;
        }

        private void SpawnMoveFlag(Vector3 pos, int orderId, int unitId, string tooltip)
        {
            GameObject root = CreateHandleRoot($"MoveFlag_{orderId}", pos, orderId, unitId, false, tooltip);
            AddPrim(PrimitiveType.Cylinder, root.transform, new Vector3(0f, 0.55f, 0f), new Vector3(0.06f, 0.55f, 0.06f), _matMoveFlag);
            AddPrim(PrimitiveType.Cube,     root.transform, new Vector3(0.24f, 0.96f, 0f), new Vector3(0.45f, 0.24f, 0.04f), _matMoveFlag);
            AddPrim(PrimitiveType.Cylinder, root.transform, new Vector3(0f, 0.03f, 0f), new Vector3(0.75f, 0.02f, 0.75f), _matMoveFlag);
        }

        private void SpawnAttackCrosshair(Vector3 pos, int orderId, int unitId, string tooltip)
        {
            GameObject root = CreateHandleRoot($"AttackCross_{orderId}", pos, orderId, unitId, false, tooltip);
            AddPrim(PrimitiveType.Cube, root.transform, new Vector3(0f, 0.15f, 0f), new Vector3(0.95f, 0.07f, 0.12f), _matAttackCrosshair);
            AddPrim(PrimitiveType.Cube, root.transform, new Vector3(0f, 0.15f, 0f), new Vector3(0.12f, 0.07f, 0.95f), _matAttackCrosshair);
            AddPrim(PrimitiveType.Sphere, root.transform, new Vector3(0f, 0.15f, 0f), new Vector3(0.24f, 0.24f, 0.24f), _matAttackCrosshair);
        }

        private void SpawnBuildGhost(Vector3 pos, TurnOrder o, string what, string tooltip)
        {
            GameObject root = CreateHandleRoot($"BuildGhost_{o.orderId}", pos, o.orderId, o.unitId, false, tooltip);
            if (o.kind == TurnOrderKind.Build && (BaseBuildingType)o.buildingType == BaseBuildingType.Bridge)
            {
                AddPrim(PrimitiveType.Cube, root.transform, new Vector3(0f, 0.20f, 0f), new Vector3(1.55f, 0.12f, 0.60f), _matBuildGhost);
            }
            else if (o.kind == TurnOrderKind.LayRoad || o.kind == TurnOrderKind.RaidRoad)
            {
                AddPrim(PrimitiveType.Cylinder, root.transform, new Vector3(0f, 0.08f, 0f), new Vector3(1.1f, 0.04f, 1.1f), _matBuildGhost);
            }
            else
            {
                AddPrim(PrimitiveType.Cube, root.transform, new Vector3(0f, 0.42f, 0f), new Vector3(0.95f, 0.84f, 0.95f), _matBuildGhost);
                AddPrim(PrimitiveType.Cube, root.transform, new Vector3(0f, 0.88f, 0f), new Vector3(1.06f, 0.10f, 1.06f), _matBuildGhost);
            }
        }

        private void SpawnHoldShield(Vector3 pos, int unitId, string tooltip)
        {
            GameObject root = CreateHandleRoot($"HoldShield_{unitId}", pos, -1, unitId, true, tooltip);
            AddPrim(PrimitiveType.Cube, root.transform, Vector3.zero, new Vector3(0.36f, 0.44f, 0.08f), _matHoldShield);
            AddPrim(PrimitiveType.Cube, root.transform, new Vector3(0f, -0.22f, 0f), new Vector3(0.22f, 0.14f, 0.08f), _matHoldShield);
        }

        private static void AddPrim(PrimitiveType type, Transform parent, Vector3 localPos, Vector3 localScale, Material mat)
        {
            GameObject p = GameObject.CreatePrimitive(type);
            Destroy(p.GetComponent<Collider>());
            p.transform.SetParent(parent, false);
            p.transform.localPosition = localPos;
            p.transform.localScale = localScale;
            p.GetComponent<MeshRenderer>().sharedMaterial = mat;
        }
    }
}
