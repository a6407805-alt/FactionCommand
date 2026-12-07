using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using FactionCommand.Core;
using FactionCommand.Factions;
using FactionCommand.Turns;
using FactionCommand.Menu;
using FactionCommand.World;

namespace FactionCommand.Units
{
    public enum OtsWeaponMode
    {
        Rifle = 0,
        Grenade = 1
    }

    /// <summary>
    /// Third-Person Manual Aim View ([5] 3RD PERSON) for EVERY friendly unit: infantry (over the shoulder),
    /// tanks, walkers and ships (chase cam over the turret), air gunships (flight chase cam) and orbital units
    /// (high chase cam that can look straight down at the Air and Ground layers).
    /// The center reticle aims the unit's weapon; LMB fires it. Infantry can also lob grenades along a live
    /// parabolic arc. Layer rules (LayerCombatRules) decide who can hit whom; each unit gets a fixed number of
    /// manual shots per Battle Round. Transatmospheric lifters climb/descend layers with [E]/[Q].
    /// (Class name kept from the infantry-only version so existing scene/HUD references keep working.)
    /// </summary>
    public class InfantryThirdPersonAimSystem : MonoBehaviour
    {
        public static InfantryThirdPersonAimSystem Instance { get; private set; }

        public bool IsActive { get; private set; }
        public OtsWeaponMode WeaponMode { get; private set; } = OtsWeaponMode.Rifle;
        public TacticalUnitController ActiveTrooper { get; private set; }
        public Vector3 CurrentAimPoint { get; private set; }
        public TacticalUnitController AimedEnemy { get; private set; }
        /// <summary>An enemy under the reticle that layer rules forbid this unit from hitting (e.g. ground unit aiming at orbit).</summary>
        public TacticalUnitController OutOfReachEnemy { get; private set; }
        public string OutOfReachReason { get; private set; } = "";
        public ManualWeaponSpec Weapon => LayerCombatRules.GetManualWeapon(ActiveTrooper);
        public int ShotsRemaining => ActiveTrooper == null ? 0 : Mathf.Max(0, Weapon.ShotsPerRound - ActiveTrooper.ManualShotsUsedThisRound);
        public bool CanUseGrenades => ActiveTrooper != null && ActiveTrooper.Profile.unitClass == UnitClass.Infantry;
        public float AimDistanceMeters { get; private set; }
        public float YawDeg { get; private set; }
        public float PitchDeg { get; private set; } = 6f;
        public float ShoulderDistance { get; private set; } = 1.65f;
        public float TargetShoulderDistance { get; private set; } = 1.65f;

        public event Action<string> OnOtsFeedback;
        public event Action<OtsWeaponMode> OnWeaponModeChanged;

        private Transform _arcRoot;
        private readonly List<Transform> _arcDots = new List<Transform>(20);
        private Transform _blastRing;
        private Material _matArcDot;
        private Material _matBlastRing;
        private Material _matGrenade;
        private Material _matExplosion;
        private int _blastSalt;
        private Material _matSpark;
        private float _fireCooldown;
        private UnitDomainLayer _lastRigLayer;
        private Vector3 _grenadeLandPos;
        private readonly List<Vector3> _lastArcPoints = new List<Vector3>(24);

        private struct CameraRig
        {
            public float SideOffset, UpOffset, DefaultDistance, MinDistance, MaxDistance, MinPitch, MaxPitch, Fov, ZoomFov;
        }

        private static CameraRig GetRig(TacticalUnitController u)
        {
            UnitDomainLayer layer = u.Profile.domainLayer;
            if (layer == UnitDomainLayer.Space)
                return new CameraRig { SideOffset = 0f, UpOffset = 0.72f, DefaultDistance = 4.6f, MinDistance = 2.8f, MaxDistance = 9f, MinPitch = -10f, MaxPitch = 86f, Fov = 58f, ZoomFov = 30f };
            if (layer == UnitDomainLayer.Air)
                return new CameraRig { SideOffset = 0f, UpOffset = 0.42f, DefaultDistance = 2.8f, MinDistance = 1.8f, MaxDistance = 6f, MinPitch = -18f, MaxPitch = 70f, Fov = 56f, ZoomFov = 34f };
            switch (u.Profile.unitClass)
            {
                case UnitClass.Infantry:
                    return new CameraRig { SideOffset = 0.26f, UpOffset = 0.06f, DefaultDistance = 1.05f, MinDistance = 0.65f, MaxDistance = 1.85f, MinPitch = -26f, MaxPitch = 44f, Fov = 52f, ZoomFov = 36f };
                case UnitClass.Walker:
                    return new CameraRig { SideOffset = 0.46f, UpOffset = 0.22f, DefaultDistance = 2.2f, MinDistance = 1.4f, MaxDistance = 3.8f, MinPitch = -24f, MaxPitch = 40f, Fov = 54f, ZoomFov = 36f };
                default: // Tank, Naval, grounded lifter
                    return new CameraRig { SideOffset = 0f, UpOffset = 0.46f, DefaultDistance = 2.6f, MinDistance = 1.6f, MaxDistance = 4.6f, MinPitch = -20f, MaxPitch = 38f, Fov = 55f, ZoomFov = 36f };
            }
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
            if (_arcRoot != null) return;

            _arcRoot = new GameObject("OtsGrenadeArcPreview").transform;
            _arcRoot.SetParent(transform, false);

            _matArcDot    = FactionCommandPalette.CreateUrpLit("GrenadeArcDot",   FactionCommandPalette.BrassBright,   0.1f, 0.5f, FactionCommandPalette.BrassBright * 2.6f);
            _matBlastRing = FactionCommandPalette.CreateUrpLit("GrenadeBlastRng", FactionCommandPalette.SignalCrimson, 0.1f, 0.5f, FactionCommandPalette.SignalCrimson * 2.4f);
            _matGrenade   = FactionCommandPalette.CreateUrpLit("FragGrenadeMat",  FactionCommandPalette.HexLavaGlow,   0.4f, 0.6f, FactionCommandPalette.HexLavaGlow * 2.2f);
            _matExplosion = FactionCommandPalette.CreateUrpLit("GrenadeBlastMat", FactionCommandPalette.HexLavaGlow,   0.1f, 0.4f, FactionCommandPalette.HexLavaGlow * 3.4f);
            _matSpark     = FactionCommandPalette.CreateUrpLit("RifleSparkMat",   FactionCommandPalette.HaloBlue,      0.1f, 0.5f, FactionCommandPalette.HaloBlue * 3.2f);

            for (int i = 0; i < 18; i++)
            {
                GameObject dot = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                dot.name = $"ArcDot_{i}";
                Destroy(dot.GetComponent<Collider>());
                dot.transform.SetParent(_arcRoot, false);
                dot.transform.localScale = Vector3.one * 0.085f;
                MeshRenderer mr = dot.GetComponent<MeshRenderer>();
                mr.sharedMaterial = _matArcDot;
                mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                _arcDots.Add(dot.transform);
            }

            // Sleek hollow 16-segment glowing blast-radius ring (never a solid pancake!)
            var ringRoot = new GameObject("BlastRadiusRing").transform;
            ringRoot.SetParent(_arcRoot, false);
            const int segs = 16;
            const float ringR = 2.15f;
            for (int i = 0; i < segs; i++)
            {
                float a = (i / (float)segs) * Mathf.PI * 2f;
                GameObject seg = GameObject.CreatePrimitive(PrimitiveType.Cube);
                Destroy(seg.GetComponent<Collider>());
                seg.transform.SetParent(ringRoot, false);
                seg.transform.localPosition = new Vector3(Mathf.Cos(a) * ringR, 0.04f, Mathf.Sin(a) * ringR);
                seg.transform.localRotation = Quaternion.Euler(0f, -a * Mathf.Rad2Deg, 0f);
                seg.transform.localScale = new Vector3(0.09f, 0.05f, 0.78f);
                MeshRenderer rmr = seg.GetComponent<MeshRenderer>();
                rmr.sharedMaterial = _matBlastRing;
                rmr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            }
            _blastRing = ringRoot;

            _arcRoot.gameObject.SetActive(false);
        }

        public void EnterThirdPerson(TacticalUnitController trooper, InfiniteHexWorld world)
        {
            EnsureInitialized();
            ActiveTrooper = trooper;
            if (ActiveTrooper == null) return;

            IsActive = true;
            WeaponMode = OtsWeaponMode.Rifle;
            CameraRig rig = GetRig(ActiveTrooper);
            ShoulderDistance = rig.DefaultDistance;
            TargetShoulderDistance = rig.DefaultDistance;
            _lastRigLayer = ActiveTrooper.CurrentLayer;

            // Aim initially straight toward the nearest visible enemy for an iconic over-the-shoulder opening shot!
            TacticalUnitController enemy = FindBestAimEnemy(world, ActiveTrooper);
            if (enemy != null)
            {
                Vector3 toEnemy = enemy.transform.position - ActiveTrooper.transform.position;
                YawDeg = Mathf.Atan2(toEnemy.x, toEnemy.z) * Mathf.Rad2Deg;
                float flat = new Vector2(toEnemy.x, toEnemy.z).magnitude;
                PitchDeg = Mathf.Clamp(Mathf.Atan2(-toEnemy.y, Mathf.Max(0.1f, flat)) * Mathf.Rad2Deg, rig.MinPitch, rig.MaxPitch);
            }
            else
            {
                YawDeg = ActiveTrooper.transform.eulerAngles.y;
                PitchDeg = ActiveTrooper.Profile.domainLayer == UnitDomainLayer.Space ? 55f
                         : (ActiveTrooper.Profile.domainLayer == UnitDomainLayer.Air ? 25f : 6f);
            }

            ActiveTrooper.SetManualAim(YawDeg, PitchDeg);
            _arcRoot.gameObject.SetActive(false);
            OnWeaponModeChanged?.Invoke(WeaponMode);
            OnOtsFeedback?.Invoke(BuildControlsHint(ActiveTrooper));
        }

        private static string BuildControlsHint(TacticalUnitController u)
        {
            string layer = LayerCombatRules.LayerLabel(u.Profile.domainLayer);
            string weapon = LayerCombatRules.GetManualWeapon(u).Label;
            string extra = u.Profile.unitClass == UnitClass.Infantry ? " · [G] GRENADE ARC · [C] COVER" : "";
            if (u.Profile.canTransitLayers) extra += " · [E] CLIMB LAYER · [Q] DESCEND LAYER";
            return $"3RD PERSON: {u.DisplayName.ToUpperInvariant()} [{layer}] — [RMB/WASD] AIM {weapon} · [LMB] FIRE · [TAB] NEXT UNIT{extra}";
        }

        public void ExitThirdPerson()
        {
            IsActive = false;
            if (_arcRoot != null) _arcRoot.gameObject.SetActive(false);
        }

        public void SetWeaponMode(OtsWeaponMode mode)
        {
            if (mode == OtsWeaponMode.Grenade && !CanUseGrenades)
            {
                OnOtsFeedback?.Invoke("Only infantry can throw grenades.");
                mode = OtsWeaponMode.Rifle;
            }
            WeaponMode = mode;
            EnsureInitialized();
            if (_arcRoot != null) _arcRoot.gameObject.SetActive(IsActive && WeaponMode == OtsWeaponMode.Grenade);
            OnWeaponModeChanged?.Invoke(WeaponMode);
            OnOtsFeedback?.Invoke(WeaponMode == OtsWeaponMode.Grenade
                ? "GRENADE ARC MODE — Aim parabolic trajectory with [RMB/WASD], [LMB] to THROW FRAG!"
                : $"MANUAL {Weapon.Label} — Align crosshair with [RMB/WASD], [LMB] to FIRE!");
        }

        public void ToggleWeaponMode()
        {
            SetWeaponMode(WeaponMode == OtsWeaponMode.Rifle ? OtsWeaponMode.Grenade : OtsWeaponMode.Rifle);
        }

        public void FireOrThrowPrimary(InfiniteHexWorld world)
        {
            if (!IsActive || ActiveTrooper == null || _fireCooldown > 0f) return;
            if (ActiveTrooper.IsTransiting)
            {
                OnOtsFeedback?.Invoke("WEAPONS OFFLINE DURING LAYER TRANSIT");
                return;
            }

            // Simultaneous turns: the shot you line up becomes a planned order that resolves after everyone is READY.
            SimultaneousTurnManager turns = SimultaneousTurnManager.Instance;
            if (turns != null && turns.IsMatchActive)
            {
                _fireCooldown = 0.25f;
                if (!turns.CapturesOrders)
                {
                    OnOtsFeedback?.Invoke("ORDERS ARE LOCKED WHILE THE TURN RESOLVES");
                    return;
                }
                if (TryGetPlannedLaunch(out Vector3 origin, out Vector3 dir, out float speed, out TurnOrderKind kind))
                    turns.QueueManualShot(ActiveTrooper, kind, origin, dir, speed, kind == TurnOrderKind.Shoot ? AimedEnemy : null);
                return;
            }

            if (ShotsRemaining <= 0)
            {
                OnOtsFeedback?.Invoke($"{ActiveTrooper.DisplayName.ToUpperInvariant()} HAS NO MANUAL SHOTS LEFT THIS ROUND — END TURN TO RELOAD");
                return;
            }
            if (!ActiveTrooper.TryConsumeAction(out string apErr))
            {
                OnOtsFeedback?.Invoke(apErr);
                return;
            }
            if (WeaponMode == OtsWeaponMode.Rifle)
                ExecuteManualWeaponShot(world);
            else
                ExecuteManualGrenadeThrow(world);
        }

        /// <summary>
        /// Where the current aim would launch a round from, and in which direction (simultaneous-turn planning and the
        /// ballistic aim preview). Rifle: from the muzzle towards the reticle. Grenade: the same lob the arc preview uses.
        /// </summary>
        public bool TryGetPlannedLaunch(out Vector3 origin, out Vector3 direction, out float speed, out TurnOrderKind kind)
        {
            origin = Vector3.zero; direction = Vector3.forward; speed = 0f; kind = TurnOrderKind.Shoot;
            if (!IsActive || ActiveTrooper == null) return false;
            if (WeaponMode == OtsWeaponMode.Grenade && CanUseGrenades)
            {
                Quaternion aimRot = Quaternion.Euler(PitchDeg, YawDeg, 0f);
                origin = ActiveTrooper.transform.position + Vector3.up * 1.18f + aimRot * new Vector3(0.28f, 0.08f, 0.35f);
                direction = Quaternion.Euler(Mathf.Clamp(PitchDeg - 26f, -58f, 18f), YawDeg, 0f) * Vector3.forward;
                speed = TurnUnitAdapter.GrenadeThrowSpeed;
                kind = TurnOrderKind.Grenade;
                return true;
            }
            origin = SimultaneousTurnManager.MuzzleWorld(ActiveTrooper);
            Vector3 d = CurrentAimPoint - origin;
            if (d.sqrMagnitude < 0.01f) d = Quaternion.Euler(PitchDeg, YawDeg, 0f) * Vector3.forward;
            direction = d.normalized;
            kind = TurnOrderKind.Shoot;
            return true;
        }

        /// <summary>Updates OTS camera placement directly behind the trooper's right shoulder, handles manual aim &amp; grenade arc.</summary>
        public void DriveCameraAndAim(Camera cam, float dt)
        {
            if (!IsActive || ActiveTrooper == null || cam == null) return;

            // [TAB] / NEXT re-selects another friendly unit: hop the camera onto it.
            InfiniteHexWorld worldRef = InfiniteHexWorld.Instance;
            if (worldRef != null && worldRef.SelectedUnit != null && worldRef.SelectedUnit != ActiveTrooper
                && worldRef.SelectedUnit.TeamId == ActiveTrooper.TeamId && IsThirdPersonCapable(worldRef.SelectedUnit))
            {
                EnterThirdPerson(worldRef.SelectedUnit, worldRef);
            }

            if (_fireCooldown > 0f) _fireCooldown = Mathf.Max(0f, _fireCooldown - dt);

            float sens = GameSettings.CameraSensitivity;
            Keyboard kb = Keyboard.current;
            Mouse mouse = Mouse.current;
            CameraRig rig = GetRig(ActiveTrooper);
            if (ActiveTrooper.CurrentLayer != _lastRigLayer)
            {
                // A lifter changed layer: re-frame with that layer's chase distance.
                _lastRigLayer = ActiveTrooper.CurrentLayer;
                TargetShoulderDistance = rig.DefaultDistance;
            }

            // Manual Over-the-Shoulder Aiming: RMB Drag OR WASD / Arrow Keys
            if (mouse != null)
            {
                if (mouse.rightButton.isPressed)
                {
                    Vector2 d = mouse.delta.ReadValue();
                    YawDeg += d.x * 0.20f * sens;
                    PitchDeg = Mathf.Clamp(PitchDeg - d.y * 0.16f * sens, rig.MinPitch, rig.MaxPitch);
                }

                // Scroll wheel smoothly zooms between normal OTS (1.65m) and tight ADS precision shoulder zoom (0.95m)!
                float scroll = mouse.scroll.ReadValue().y;
                if (Mathf.Abs(scroll) > 0.01f)
                {
                    float notches = Mathf.Sign(scroll) * Mathf.Clamp(Mathf.Abs(scroll) / 120f, 0.7f, 3.0f);
                    float zoomStep = (rig.MaxDistance - rig.MinDistance) * 0.14f;
                    TargetShoulderDistance = Mathf.Clamp(TargetShoulderDistance - notches * zoomStep, rig.MinDistance, rig.MaxDistance);
                }
            }

            if (kb != null)
            {
                float turnSpeed = 58f * sens * dt;
                if (kb.aKey.isPressed || kb.leftArrowKey.isPressed)  YawDeg -= turnSpeed;
                if (kb.dKey.isPressed || kb.rightArrowKey.isPressed) YawDeg += turnSpeed;
                if (kb.wKey.isPressed || kb.upArrowKey.isPressed)    PitchDeg = Mathf.Clamp(PitchDeg - turnSpeed * 0.65f, rig.MinPitch, rig.MaxPitch);
                if (kb.sKey.isPressed || kb.downArrowKey.isPressed)  PitchDeg = Mathf.Clamp(PitchDeg + turnSpeed * 0.65f, rig.MinPitch, rig.MaxPitch);

                if (kb.gKey.wasPressedThisFrame && CanUseGrenades) ToggleWeaponMode();
                if (ActiveTrooper.Profile.canTransitLayers && worldRef != null)
                {
                    if (kb.eKey.wasPressedThisFrame) worldRef.ExecuteSelectedUnitAction("ASCEND");
                    else if (kb.qKey.wasPressedThisFrame) worldRef.ExecuteSelectedUnitAction("DESCEND");
                }
                if (CanUseGrenades && kb.cKey.wasPressedThisFrame && InfiniteHexWorld.Instance != null)
                {
                    string action = ActiveTrooper.Stance == UnitStance.InCover ? "STAND" : "COVER";
                    InfiniteHexWorld.Instance.ExecuteSelectedUnitAction(action);
                }
                if (CanUseGrenades && kb.zKey.wasPressedThisFrame && InfiniteHexWorld.Instance != null)
                {
                    string action = ActiveTrooper.Stance == UnitStance.ProneInCover ? "STAND" : "PRONE";
                    InfiniteHexWorld.Instance.ExecuteSelectedUnitAction(action);
                }
            }

            ShoulderDistance = Mathf.Lerp(ShoulderDistance, TargetShoulderDistance, 1f - Mathf.Exp(-14f * dt));

            // Camera pivot height follows the unit class (and infantry stance: standing / cover / prone).
            float stanceHeight = ActiveTrooper.ThirdPersonPivotHeight;
            PitchDeg = Mathf.Clamp(PitchDeg, rig.MinPitch, rig.MaxPitch); // rig changes when a lifter changes layer

            Quaternion aimRot = Quaternion.Euler(PitchDeg, YawDeg, 0f);
            Vector3 pivot = ActiveTrooper.transform.position + Vector3.up * stanceHeight;
            Vector3 rightShoulderOffset = aimRot * new Vector3(rig.SideOffset, rig.UpOffset, -ShoulderDistance);
            Vector3 camPos = pivot + rightShoulderOffset;

            // Keep camera cleanly above the unit's feet (ground units) so it never dips into terrain.
            if (ActiveTrooper.Profile.domainLayer != UnitDomainLayer.Air && ActiveTrooper.Profile.domainLayer != UnitDomainLayer.Space)
                camPos.y = Mathf.Max(camPos.y, ActiveTrooper.transform.position.y + 0.30f);

            cam.transform.position = camPos;
            Vector3 lookTarget = pivot + aimRot * (Vector3.forward * 24f) + aimRot * new Vector3(rig.SideOffset * 0.9f, 0.02f, 0f);
            cam.transform.LookAt(lookTarget);

            // FOV tightens smoothly as the scroll wheel zooms in.
            float ads01 = Mathf.InverseLerp(rig.DefaultDistance, rig.MinDistance, ShoulderDistance);
            cam.fieldOfView = Mathf.Lerp(rig.Fov, rig.ZoomFov, ads01);
            cam.nearClipPlane = 0.08f;

            // Rotate infantry trooper & rifle directly along manual aim!
            ActiveTrooper.SetManualAim(YawDeg, PitchDeg);

            // Compute exact 3D crosshair aim point (ignoring the active trooper's own collider!)
            Ray centerRay = cam.ViewportPointToRay(new Vector3(0.5f, 0.5f, 0f));
            AimedEnemy = null;
            OutOfReachEnemy = null;
            OutOfReachReason = "";
            float reach = Weapon.MaxRange;
            CurrentAimPoint = centerRay.GetPoint(Mathf.Min(28f, reach));
            AimDistanceMeters = Mathf.Min(28f, reach);

            RaycastHit[] hits = Physics.RaycastAll(centerRay, reach);
            Array.Sort(hits, (a, b) => a.distance.CompareTo(b.distance));
            for (int i = 0; i < hits.Length; i++)
            {
                if (hits[i].distance < 0.65f) continue;
                TacticalUnitController hitUnit = hits[i].collider.GetComponentInParent<TacticalUnitController>();
                if (hitUnit == ActiveTrooper) continue;
                CurrentAimPoint = hits[i].point;
                AimDistanceMeters = hits[i].distance;
                if (hitUnit != null && hitUnit.TeamId != ActiveTrooper.TeamId)
                {
                    if (LayerCombatRules.CanAttack(ActiveTrooper, hitUnit, out string why))
                        AimedEnemy = hitUnit;
                    else
                    {
                        OutOfReachEnemy = hitUnit;
                        OutOfReachReason = why;
                    }
                }
                break;
            }

            // Update live 3D Parabolic Grenade Trajectory Arc when in Grenade Mode!
            if (WeaponMode == OtsWeaponMode.Grenade)
                UpdateGrenadeArcPreview(cam, aimRot);

            // Primary Left-Click fires rifle or throws grenade!
            if (mouse != null && mouse.leftButton.wasPressedThisFrame)
            {
                if (EventSystem.current == null || !EventSystem.current.IsPointerOverGameObject())
                    FireOrThrowPrimary(InfiniteHexWorld.Instance);
            }
        }

        private void UpdateGrenadeArcPreview(Camera cam, Quaternion aimRot)
        {
            if (_arcRoot == null) return;
            if (!_arcRoot.gameObject.activeSelf) _arcRoot.gameObject.SetActive(true);

            // Launch cleanly over chest-high bunker cover and ignore immediate cover lip in first 3 steps!
            Vector3 start = ActiveTrooper.transform.position + Vector3.up * 1.18f + aimRot * new Vector3(0.28f, 0.08f, 0.35f);
            Quaternion lobRot = Quaternion.Euler(Mathf.Clamp(PitchDeg - 26f, -58f, 18f), YawDeg, 0f);
            Vector3 velocity = lobRot * Vector3.forward * 9.8f;
            const float gravity = 11.4f;

            _lastArcPoints.Clear();
            _lastArcPoints.Add(start);
            Vector3 prev = start;
            Vector3 landPos = start + velocity * 1.4f;
            bool landed = false;

            const int simSteps = 40;
            const float dtStep = 0.055f;
            for (int i = 1; i <= simSteps; i++)
            {
                float t = i * dtStep;
                Vector3 p = start + velocity * t + 0.5f * Vector3.down * gravity * t * t;
                Vector3 seg = p - prev;
                if (i >= 4 && Physics.Raycast(prev, seg.normalized, out RaycastHit hit, seg.magnitude))
                {
                    if (hit.collider.GetComponentInParent<TacticalUnitController>() != ActiveTrooper)
                    {
                        landPos = hit.point + Vector3.up * 0.06f;
                        _lastArcPoints.Add(landPos);
                        landed = true;
                        break;
                    }
                }
                _lastArcPoints.Add(p);
                prev = p;
                if (p.y < -6f) break;
            }
            if (!landed && _lastArcPoints.Count > 0) landPos = _lastArcPoints[_lastArcPoints.Count - 1];
            _grenadeLandPos = landPos;

            // Place the 18 glowing arc dots evenly along the simulated parabolic trajectory!
            int totalPts = _lastArcPoints.Count;
            for (int i = 0; i < _arcDots.Count; i++)
            {
                float frac = (i + 1) / (float)(_arcDots.Count + 1);
                float idxF = frac * (totalPts - 1);
                int idx0 = Mathf.Clamp(Mathf.FloorToInt(idxF), 0, totalPts - 1);
                int idx1 = Mathf.Clamp(idx0 + 1, 0, totalPts - 1);
                _arcDots[i].position = Vector3.Lerp(_lastArcPoints[idx0], _lastArcPoints[idx1], idxF - idx0);
                float sz = Mathf.Lerp(0.055f, 0.095f, frac);
                _arcDots[i].localScale = Vector3.one * sz;
            }

            if (_blastRing != null)
            {
                _blastRing.position = _grenadeLandPos + Vector3.up * 0.04f;
                float pulse = 1f + 0.06f * Mathf.Sin(Time.unscaledTime * 7f);
                _blastRing.localScale = new Vector3(pulse, 1f, pulse);
            }
        }

        private void ExecuteManualWeaponShot(InfiniteHexWorld world)
        {
            ManualWeaponSpec w = Weapon;
            _fireCooldown = w.Cooldown;
            ActiveTrooper.ConsumeManualShot();
            ActiveTrooper.FireWeaponAt(CurrentAimPoint);
            SpawnImpactSpark(CurrentAimPoint, w.SplashRadius > 0f ? Mathf.Max(0.5f, w.SplashRadius * 0.6f) : 0.24f);
            string left = $"[{ShotsRemaining}/{w.ShotsPerRound} SHOTS LEFT]";

            if (OutOfReachEnemy != null && AimedEnemy == null)
            {
                OnOtsFeedback?.Invoke($"{w.Label} CAN'T REACH {OutOfReachEnemy.DisplayName.ToUpperInvariant()}: {OutOfReachReason} {left}");
                return;
            }

            string msg;
            if (AimedEnemy != null)
                msg = $"DIRECT HIT ({w.Label})! {AimedEnemy.ApplyHazardDamage(w.Damage, w.Label)}";
            else
            {
                Vector2Int hitHex = HexMath.WorldToHex(CurrentAimPoint);
                msg = $"{w.Label} FIRED AT HEX ({hitHex.x}, {hitHex.y}) ({AimDistanceMeters:0.0}m)";
            }

            // Splash (orbital lance, tank shells, deck guns) hits other enemies near the impact that layer rules allow.
            if (w.SplashRadius > 0f && world != null)
            {
                int splashed = 0;
                for (int i = 0; i < world.Units.Count; i++)
                {
                    TacticalUnitController u = world.Units[i];
                    if (u == null || u == AimedEnemy || u.TeamId == ActiveTrooper.TeamId) continue;
                    if (!LayerCombatRules.CanAttack(ActiveTrooper, u)) continue;
                    if (Vector3.Distance(u.transform.position, CurrentAimPoint) <= w.SplashRadius)
                    {
                        u.ApplyHazardDamage(w.SplashDamage, w.Label + " SPLASH");
                        splashed++;
                    }
                }
                if (splashed > 0) msg += $" +{splashed} SPLASHED (-{w.SplashDamage} HP)";

                // Explosive rounds crater the ground and wreck cover at the impact.
                ExplosionTerraform.ApplyImpact(CurrentAimPoint, ExplosionTerraform.TierForSplash(w.SplashRadius), ++_blastSalt, world);
                if (ActiveTrooper.Profile.domainLayer == UnitDomainLayer.Space)
                    FindFirstObjectByType<WarTableBackdrop>()?.AddCameraShake(0.45f);
            }
            OnOtsFeedback?.Invoke($"{msg} {left}");
        }

        private void ExecuteManualGrenadeThrow(InfiniteHexWorld world)
        {
            _fireCooldown = 1.15f;
            ActiveTrooper.ConsumeManualShot();
            var pathCopy = new List<Vector3>(_lastArcPoints);
            Vector3 impact = _grenadeLandPos;
            if (pathCopy.Count < 2) return;
            OnOtsFeedback?.Invoke($"FRAG GRENADE THROWN! Detonating at ({HexMath.WorldToHex(impact).x}, {HexMath.WorldToHex(impact).y})...");
            StartCoroutine(GrenadeFlightAndDetonate(pathCopy, impact, world));
        }

        private IEnumerator GrenadeFlightAndDetonate(List<Vector3> arc, Vector3 impact, InfiniteHexWorld world)
        {
            GameObject gren = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            gren.name = "ThrownFragGrenade";
            Destroy(gren.GetComponent<Collider>());
            gren.transform.localScale = Vector3.one * 0.18f;
            gren.GetComponent<Renderer>().sharedMaterial = _matGrenade;

            for (int i = 0; i < arc.Count - 1; i++)
            {
                Vector3 a = arc[i];
                Vector3 b = arc[i + 1];
                float t = 0f;
                while (t < 1f)
                {
                    t += Time.deltaTime * 22f;
                    gren.transform.position = Vector3.Lerp(a, b, t);
                    yield return null;
                }
            }
            Destroy(gren);

            // Detonate with fiery 3D blast sphere + shockwave + camera shake + area splash damage!
            WarTableBackdrop backdrop = FindFirstObjectByType<WarTableBackdrop>();
            backdrop?.AddCameraShake(0.65f);

            int hits = 0;
            if (world != null)
            {
                for (int i = 0; i < world.Units.Count; i++)
                {
                    TacticalUnitController u = world.Units[i];
                    if (u == null || u.TeamId == ActiveTrooper.TeamId) continue;
                    if (!LayerCombatRules.CanAttack(ActiveTrooper, u)) continue;
                    if (Vector3.Distance(u.transform.position, impact) <= 2.8f)
                    {
                        u.ApplyHazardDamage(4, "FRAG GRENADE BLAST");
                        hits++;
                    }
                }
            }

            // Grenades blow away the cover prop on the hex they land in (no crater).
            if (world != null) ExplosionTerraform.ApplyImpact(impact, BlastTier.Grenade, ++_blastSalt, world);

            OnOtsFeedback?.Invoke(hits > 0
                ? $"GRENADE DETONATED — {hits} ENEMY UNIT(S) BLASTED (-4 HP)!"
                : $"GRENADE DETONATED AT HEX ({HexMath.WorldToHex(impact).x}, {HexMath.WorldToHex(impact).y})!");

            GameObject blast = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            blast.name = "GrenadeExplosion";
            Destroy(blast.GetComponent<Collider>());
            blast.transform.position = impact + Vector3.up * 0.35f;
            blast.GetComponent<Renderer>().sharedMaterial = _matExplosion;

            float bt = 0f;
            while (bt < 0.48f)
            {
                bt += Time.deltaTime;
                float f = bt / 0.48f;
                float rad = Mathf.Sin(f * Mathf.PI) * 3.2f;
                blast.transform.localScale = Vector3.one * Mathf.Max(0.1f, rad);
                yield return null;
            }
            Destroy(blast);
        }

        private void SpawnImpactSpark(Vector3 pos, float size = 0.24f)
        {
            GameObject sp = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            sp.name = "RifleImpactSpark";
            Destroy(sp.GetComponent<Collider>());
            sp.transform.position = pos;
            sp.transform.localScale = Vector3.one * size;
            sp.GetComponent<Renderer>().sharedMaterial = _matSpark;
            Destroy(sp, 0.18f);
        }

        /// <summary>Every friendly unit can use the 3rd-person view except an Underground rig while it is burrowed.</summary>
        public static bool IsThirdPersonCapable(TacticalUnitController u)
        {
            if (u == null || u.Profile == null) return false;
            return !(u.Profile.domainLayer == UnitDomainLayer.Subterranean && u.Stance == UnitStance.Burrowed);
        }

        private static TacticalUnitController FindBestAimEnemy(InfiniteHexWorld world, TacticalUnitController shooter)
        {
            if (world == null || shooter == null) return null;
            Vector3 from = shooter.transform.position;
            TacticalUnitController best = null;
            float bestDist = float.MaxValue;
            for (int i = 0; i < world.Units.Count; i++)
            {
                TacticalUnitController u = world.Units[i];
                if (u == null || u.TeamId == shooter.TeamId) continue;
                if (!LayerCombatRules.CanAttack(shooter, u)) continue;
                float d = Vector3.Distance(from, u.transform.position);
                if (d < bestDist) { bestDist = d; best = u; }
            }
            return best;
        }
    }
}
