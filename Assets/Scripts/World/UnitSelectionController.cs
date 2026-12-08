using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using FactionCommand.Core;
using FactionCommand.Factions;
using FactionCommand.Menu;
using FactionCommand.Turns;
using FactionCommand.Units;

namespace FactionCommand.World
{
    /// <summary>
    /// Halo Wars / StarCraft unit selection &amp; tactical control controller (Pass 2 Part F1):
    ///   - LMB single-click: select 1 friendly unit (or click an order marker to cancel it)
    ///   - LMB drag: screen-space box selection of multiple friendly units
    ///   - LMB double-click: select all visible units of the same type on screen
    ///   - Ctrl + 0..9 / 0..9: assign &amp; recall control groups (double-tap jumps camera)
    ///   - RMB (non-drag): move group to terrain hex, or attack clicked enemy
    ///   - [H] Hold Position, [K] Skip unit, [N] Next unit walkthrough
    /// </summary>
    public sealed class UnitSelectionController : MonoBehaviour
    {
        public static UnitSelectionController Instance { get; private set; }

        public bool IsHandlingBattleInput { get; set; }
        public RectTransform BoxSelectRect { get; set; }

        public event System.Action OnWalkthroughAdvanceRequested;
        public event System.Action OnWalkthroughActionTaken;

        private InfiniteHexWorld _world;
        private WarTableBackdrop _backdrop;
        private bool _lmbDown;
        private bool _isBoxDragging;
        private Vector2 _lmbStartPos;
        private float _lastClickTime = -10f;
        private TacticalUnitController _lastClickedUnit;

        private readonly Dictionary<int, List<TacticalUnitController>> _controlGroups = new Dictionary<int, List<TacticalUnitController>>();
        private int _lastGroupPressed = -1;
        private float _lastGroupTime = -10f;

        private Vector2 _rmbDownPos;
        private bool _rmbDown;

        private void Awake()
        {
            if (Instance != null && Instance != this) { Destroy(gameObject); return; }
            Instance = this;
        }

        public void Bind(InfiniteHexWorld world, WarTableBackdrop backdrop)
        {
            _world = world;
            _backdrop = backdrop;
        }

        private void Update()
        {
            if (_world == null || !_world.IsWorldActive || !IsHandlingBattleInput) return;
            if (_world.ActiveCameraLayer == BattlefieldCameraLayer.ThirdPerson) return;

            HandleControlGroupsAndWalkthroughKeys();

            Mouse mouse = Mouse.current;
            Camera cam = Camera.main;
            if (mouse == null || cam == null) return;

            Vector2 mPos = mouse.position.ReadValue();
            Ray hoverRay = cam.ScreenPointToRay(mPos);
            TurnOrderMarkerSystem.Instance?.UpdateHover(hoverRay);

            // Skip map pointer actions if cursor hovers uGUI (unless mid box-drag)
            bool overUi = EventSystem.current != null && EventSystem.current.IsPointerOverGameObject();

            if (_world.PendingBuild != BaseBuildingType.None || _world.PendingRoadLay || _world.PendingRoadRaid ||
                (_world.Turns != null && _world.Turns.Phase == TurnLoopPhase.PickingStart))
            {
                CancelBoxVisual();
                return;
            }

            float dragThresh = FactionCommandBalanceConfig.Active.BoxDragThresholdPx;

            // ---------------- Left Mouse: Marker Cancel, Single Click, Double Click, Box Drag ----------------
            if (mouse.leftButton.wasPressedThisFrame && !overUi)
            {
                _lmbDown = true;
                _isBoxDragging = false;
                _lmbStartPos = mPos;
            }
            if (_lmbDown && mouse.leftButton.isPressed)
            {
                if (!_isBoxDragging && Vector2.Distance(mPos, _lmbStartPos) >= dragThresh)
                    _isBoxDragging = true;
                if (_isBoxDragging) UpdateBoxVisual(_lmbStartPos, mPos);
            }
            if (_lmbDown && mouse.leftButton.wasReleasedThisFrame)
            {
                _lmbDown = false;
                if (_isBoxDragging)
                {
                    _isBoxDragging = false;
                    CancelBoxVisual();
                    SelectBox(_lmbStartPos, mPos, cam);
                }
                else
                {
                    CancelBoxVisual();
                    HandleLeftClick(cam.ScreenPointToRay(mPos), cam);
                }
            }

            // ---------------- Right Mouse: Terrain Move / Enemy Attack (if not Alt/Orbit-dragging) ----------------
            if (mouse.rightButton.wasPressedThisFrame && !overUi)
            {
                _rmbDown = true;
                _rmbDownPos = mPos;
            }
            if (_rmbDown && mouse.rightButton.wasReleasedThisFrame)
            {
                _rmbDown = false;
                bool dragging = Vector2.Distance(mPos, _rmbDownPos) > dragThresh;
                Keyboard kb = Keyboard.current;
                bool orbitMod = kb != null && (kb.leftAltKey.isPressed || kb.rightAltKey.isPressed);
                if (!dragging && !orbitMod && !overUi)
                    HandleRightClick(cam.ScreenPointToRay(mPos));
            }
        }

        private void HandleLeftClick(Ray ray, Camera cam)
        {
            if (TurnOrderMarkerSystem.Instance != null &&
                TurnOrderMarkerSystem.Instance.TryHandleMarkerLeftClick(ray, _world.Turns, _world))
            {
                OnWalkthroughActionTaken?.Invoke();
                return;
            }

            if (Physics.Raycast(ray, out RaycastHit hit, 280f))
            {
                TacticalUnitController u = hit.collider.GetComponentInParent<TacticalUnitController>();
                if (u != null && u.TeamId == InfiniteHexWorld.LocalTeamId)
                {
                    float now = Time.unscaledTime;
                    if (_lastClickedUnit == u && (now - _lastClickTime) <= FactionCommandBalanceConfig.Active.DoubleClickWindowSeconds)
                    {
                        SelectAllVisibleSameType(u, cam);
                        _lastClickedUnit = null;
                        _lastClickTime = -10f;
                        return;
                    }
                    _lastClickedUnit = u;
                    _lastClickTime = now;
                    _world.SelectUnit(u, $"SELECTED {u.DisplayName.ToUpperInvariant()} ({u.Profile.domainLayer})");
                    _world.InspectTileAtHex(u.AnchorHex);
                    return;
                }
            }

            // Every hexagon on the map is clickable to inspect its terrain/biome/path stats!
            if (_world.TryScreenRayToHex(ray, out Vector2Int clickedHex))
                _world.InspectTileAtHex(clickedHex);
        }

        private void SelectAllVisibleSameType(TacticalUnitController sample, Camera cam)
        {
            string rId = sample.Profile?.rosterId ?? "";
            var group = new List<TacticalUnitController>();
            for (int i = 0; i < _world.Units.Count; i++)
            {
                TacticalUnitController u = _world.Units[i];
                if (u == null || u.TeamId != InfiniteHexWorld.LocalTeamId || u.CurrentWounds <= 0) continue;
                bool same = !string.IsNullOrEmpty(rId)
                    ? string.Equals(u.Profile?.rosterId, rId, System.StringComparison.OrdinalIgnoreCase)
                    : u.Profile?.unitClass == sample.Profile?.unitClass;
                if (!same) continue;
                Vector3 sp = cam.WorldToViewportPoint(u.transform.position);
                if (sp.z > 0f && sp.x >= 0f && sp.x <= 1f && sp.y >= 0f && sp.y <= 1f)
                    group.Add(u);
            }
            if (group.Count > 0)
                _world.SelectGroup(group, $"SELECTED {group.Count}× {sample.DisplayName.ToUpperInvariant()} (ON SCREEN)");
        }

        private void SelectBox(Vector2 startPx, Vector2 endPx, Camera cam)
        {
            float minX = Mathf.Min(startPx.x, endPx.x), maxX = Mathf.Max(startPx.x, endPx.x);
            float minY = Mathf.Min(startPx.y, endPx.y), maxY = Mathf.Max(startPx.y, endPx.y);
            var group = new List<TacticalUnitController>();
            for (int i = 0; i < _world.Units.Count; i++)
            {
                TacticalUnitController u = _world.Units[i];
                if (u == null || u.TeamId != InfiniteHexWorld.LocalTeamId || u.CurrentWounds <= 0) continue;
                if (u.Profile.domainLayer == UnitDomainLayer.Space && _world.ActiveCameraLayer != BattlefieldCameraLayer.Orbital) continue;
                Vector3 sp = cam.WorldToScreenPoint(u.transform.position);
                if (sp.z > 0f && sp.x >= minX && sp.x <= maxX && sp.y >= minY && sp.y <= maxY)
                    group.Add(u);
            }
            if (group.Count > 0)
                _world.SelectGroup(group, $"BOX SELECTED {group.Count} UNIT{(group.Count == 1 ? "" : "S")}");
        }

        private void HandleRightClick(Ray ray)
        {
            if (_world.SelectedUnit == null && _world.SelectedUnits.Count == 0) return;

            if (Physics.Raycast(ray, out RaycastHit hit, 280f))
            {
                TacticalUnitController enemy = hit.collider.GetComponentInParent<TacticalUnitController>();
                if (enemy != null && enemy.TeamId != InfiniteHexWorld.LocalTeamId)
                {
                    _world.IssueGroupAttackOrder(enemy);
                    OnWalkthroughActionTaken?.Invoke();
                    return;
                }
            }

            if (_world.HasHoveredTile)
            {
                Vector2Int dest = new Vector2Int(_world.HoveredTile.Q, _world.HoveredTile.R);
                _world.IssueGroupMoveOrder(dest);
                OnWalkthroughActionTaken?.Invoke();
            }
        }

        private void HandleControlGroupsAndWalkthroughKeys()
        {
            Keyboard kb = Keyboard.current;
            if (kb == null) return;
            if (UnityEngine.EventSystems.EventSystem.current?.currentSelectedGameObject?.GetComponent<TMPro.TMP_InputField>() != null)
                return;

            bool ctrl = kb.leftCtrlKey.isPressed || kb.rightCtrlKey.isPressed;
            Key[] digitKeys =
            {
                Key.Digit0, Key.Digit1, Key.Digit2, Key.Digit3, Key.Digit4,
                Key.Digit5, Key.Digit6, Key.Digit7, Key.Digit8, Key.Digit9
            };
            for (int g = 0; g < digitKeys.Length; g++)
            {
                if (!kb[digitKeys[g]].wasPressedThisFrame) continue;
                if (ctrl)
                {
                    var snap = new List<TacticalUnitController>(_world.SelectedUnits);
                    if (snap.Count == 0 && _world.SelectedUnit != null) snap.Add(_world.SelectedUnit);
                    _controlGroups[g] = snap;
                    _world.NotifyFeedback($"CONTROL GROUP {g}: {snap.Count} UNIT(S) ASSIGNED.");
                }
                else if (_controlGroups.TryGetValue(g, out List<TacticalUnitController> grp))
                {
                    grp.RemoveAll(u => u == null || u.CurrentWounds <= 0);
                    if (grp.Count > 0)
                    {
                        _world.SelectGroup(grp, $"GROUP {g} RECALLED ({grp.Count} UNIT{(grp.Count == 1 ? "" : "S")})");
                        float now = Time.unscaledTime;
                        if (_lastGroupPressed == g && (now - _lastGroupTime) <= FactionCommandBalanceConfig.Active.DoubleClickWindowSeconds)
                            _backdrop?.FocusBattleCameraSmooth(grp[0].transform.position);
                        _lastGroupPressed = g;
                        _lastGroupTime = now;
                    }
                }
            }

            if (kb.hKey.wasPressedThisFrame && _world.SelectedUnit != null)
            {
                _world.Turns?.HoldUnitThisTurn(_world.SelectedUnit);
                OnWalkthroughAdvanceRequested?.Invoke();
            }
            else if (kb.kKey.wasPressedThisFrame && _world.SelectedUnit != null)
            {
                _world.Turns?.SkipUnitThisTurn(_world.SelectedUnit);
                OnWalkthroughAdvanceRequested?.Invoke();
            }
            else if (kb.nKey.wasPressedThisFrame)
            {
                OnWalkthroughAdvanceRequested?.Invoke();
            }
            else if (kb.deleteKey.wasPressedThisFrame && _world.SelectedUnit != null)
            {
                _world.Turns?.ClearOrdersFor(_world.SelectedUnit);
                OnWalkthroughActionTaken?.Invoke();
            }
        }

        private void UpdateBoxVisual(Vector2 startPx, Vector2 endPx)
        {
            if (BoxSelectRect == null) return;
            if (!BoxSelectRect.gameObject.activeSelf) BoxSelectRect.gameObject.SetActive(true);
            Vector2 min = Vector2.Min(startPx, endPx);
            Vector2 max = Vector2.Max(startPx, endPx);
            BoxSelectRect.anchorMin = Vector2.zero;
            BoxSelectRect.anchorMax = Vector2.zero;
            BoxSelectRect.pivot = Vector2.zero;
            BoxSelectRect.position = min;
            BoxSelectRect.sizeDelta = max - min;
        }

        private void CancelBoxVisual()
        {
            if (BoxSelectRect != null && BoxSelectRect.gameObject.activeSelf)
                BoxSelectRect.gameObject.SetActive(false);
        }
    }
}
