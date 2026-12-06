using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using FactionCommand.Core;
using FactionCommand.Factions;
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
    /// Over-the-Shoulder Third-Person Infantry Tactical Aiming View ([5] 3RD PERSON).
    /// Places an intimate camera directly behind the infantry trooper's right shoulder, letting players
    /// manually aim rifles through a live center reticle or aim &amp; hurl grenades along a real-time
    /// 3D parabolic trajectory arc with blast radius preview and impact detonation.
    /// </summary>
    public class InfantryThirdPersonAimSystem : MonoBehaviour
    {
        public static InfantryThirdPersonAimSystem Instance { get; private set; }

        public bool IsActive { get; private set; }
        public OtsWeaponMode WeaponMode { get; private set; } = OtsWeaponMode.Rifle;
        public TacticalUnitController ActiveTrooper { get; private set; }
        public Vector3 CurrentAimPoint { get; private set; }
        public TacticalUnitController AimedEnemy { get; private set; }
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
        private Material _matSpark;
        private float _fireCooldown;
        private Vector3 _grenadeLandPos;
        private readonly List<Vector3> _lastArcPoints = new List<Vector3>(24);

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
            ShoulderDistance = 1.65f;
            TargetShoulderDistance = 1.65f;

            // Aim initially straight toward the nearest visible enemy for an iconic over-the-shoulder opening shot!
            TacticalUnitController enemy = FindBestAimEnemy(world, ActiveTrooper.transform.position);
            if (enemy != null)
            {
                Vector3 toEnemy = enemy.transform.position - ActiveTrooper.transform.position;
                YawDeg = Mathf.Atan2(toEnemy.x, toEnemy.z) * Mathf.Rad2Deg;
                PitchDeg = 5f;
            }
            else
            {
                YawDeg = ActiveTrooper.transform.eulerAngles.y;
                PitchDeg = 6f;
            }

            ActiveTrooper.SetManualAim(YawDeg, PitchDeg);
            _arcRoot.gameObject.SetActive(false);
            OnWeaponModeChanged?.Invoke(WeaponMode);
            OnOtsFeedback?.Invoke($"3RD-PERSON OTS LOCKED ON {ActiveTrooper.DisplayName.ToUpperInvariant()} — [RMB/WASD] AIM · [LMB] FIRE · [G] GRENADE ARC · [C] COVER");
        }

        public void ExitThirdPerson()
        {
            IsActive = false;
            if (_arcRoot != null) _arcRoot.gameObject.SetActive(false);
        }

        public void SetWeaponMode(OtsWeaponMode mode)
        {
            WeaponMode = mode;
            EnsureInitialized();
            if (_arcRoot != null) _arcRoot.gameObject.SetActive(IsActive && WeaponMode == OtsWeaponMode.Grenade);
            OnWeaponModeChanged?.Invoke(WeaponMode);
            OnOtsFeedback?.Invoke(WeaponMode == OtsWeaponMode.Grenade
                ? "GRENADE ARC MODE — Aim parabolic trajectory with [RMB/WASD], [LMB] to THROW FRAG!"
                : "MANUAL RIFLE MODE — Align crosshair with [RMB/WASD], [LMB] to FIRE!");
        }

        public void ToggleWeaponMode()
        {
            SetWeaponMode(WeaponMode == OtsWeaponMode.Rifle ? OtsWeaponMode.Grenade : OtsWeaponMode.Rifle);
        }

        public void FireOrThrowPrimary(InfiniteHexWorld world)
        {
            if (!IsActive || ActiveTrooper == null || _fireCooldown > 0f) return;
            if (WeaponMode == OtsWeaponMode.Rifle)
                ExecuteManualRifleShot(world);
            else
                ExecuteManualGrenadeThrow(world);
        }

        /// <summary>Updates OTS camera placement directly behind the trooper's right shoulder, handles manual aim &amp; grenade arc.</summary>
        public void DriveCameraAndAim(Camera cam, float dt)
        {
            if (!IsActive || ActiveTrooper == null || cam == null) return;

            if (_fireCooldown > 0f) _fireCooldown = Mathf.Max(0f, _fireCooldown - dt);

            float sens = GameSettings.CameraSensitivity;
            Keyboard kb = Keyboard.current;
            Mouse mouse = Mouse.current;

            // Manual Over-the-Shoulder Aiming: RMB Drag OR WASD / Arrow Keys
            if (mouse != null)
            {
                if (mouse.rightButton.isPressed)
                {
                    Vector2 d = mouse.delta.ReadValue();
                    YawDeg += d.x * 0.20f * sens;
                    PitchDeg = Mathf.Clamp(PitchDeg - d.y * 0.16f * sens, -26f, 44f);
                }

                // Scroll wheel smoothly zooms between normal OTS (1.65m) and tight ADS precision shoulder zoom (0.95m)!
                float scroll = mouse.scroll.ReadValue().y;
                if (Mathf.Abs(scroll) > 0.01f)
                {
                    float notches = Mathf.Sign(scroll) * Mathf.Clamp(Mathf.Abs(scroll) / 120f, 0.7f, 3.0f);
                    TargetShoulderDistance = Mathf.Clamp(TargetShoulderDistance - notches * 0.22f, 0.95f, 2.55f);
                }
            }

            if (kb != null)
            {
                float turnSpeed = 58f * sens * dt;
                if (kb.aKey.isPressed || kb.leftArrowKey.isPressed)  YawDeg -= turnSpeed;
                if (kb.dKey.isPressed || kb.rightArrowKey.isPressed) YawDeg += turnSpeed;
                if (kb.wKey.isPressed || kb.upArrowKey.isPressed)    PitchDeg = Mathf.Clamp(PitchDeg - turnSpeed * 0.65f, -26f, 44f);
                if (kb.sKey.isPressed || kb.downArrowKey.isPressed)  PitchDeg = Mathf.Clamp(PitchDeg + turnSpeed * 0.65f, -26f, 44f);

                if (kb.gKey.wasPressedThisFrame) ToggleWeaponMode();
                if (kb.cKey.wasPressedThisFrame && InfiniteHexWorld.Instance != null)
                {
                    string action = ActiveTrooper.Stance == UnitStance.InCover ? "STAND" : "COVER";
                    InfiniteHexWorld.Instance.ExecuteSelectedUnitAction(action);
                }
                if (kb.zKey.wasPressedThisFrame && InfiniteHexWorld.Instance != null)
                {
                    string action = ActiveTrooper.Stance == UnitStance.ProneInCover ? "STAND" : "PRONE";
                    InfiniteHexWorld.Instance.ExecuteSelectedUnitAction(action);
                }
            }

            ShoulderDistance = Mathf.Lerp(ShoulderDistance, TargetShoulderDistance, 1f - Mathf.Exp(-14f * dt));

            // Adjust shoulder camera height intimately for Standing / Crouched Cover / Prone!
            float stanceHeight = ActiveTrooper.Stance == UnitStance.ProneInCover ? 0.44f
                               : (ActiveTrooper.Stance == UnitStance.InCover ? 0.72f : 0.94f);

            Quaternion aimRot = Quaternion.Euler(PitchDeg, YawDeg, 0f);
            Vector3 pivot = ActiveTrooper.transform.position + Vector3.up * stanceHeight;
            Vector3 rightShoulderOffset = aimRot * new Vector3(0.46f, 0.14f, -ShoulderDistance);
            Vector3 camPos = pivot + rightShoulderOffset;

            // Keep camera cleanly above ground level
            camPos.y = Mathf.Max(camPos.y, ActiveTrooper.transform.position.y + 0.30f);

            cam.transform.position = camPos;
            Vector3 lookTarget = pivot + aimRot * (Vector3.forward * 24f) + aimRot * new Vector3(0.42f, 0.02f, 0f);
            cam.transform.LookAt(lookTarget);

            // Dynamic intimate FOV (tightens smoothly when zooming ADS with scroll wheel!)
            float ads01 = Mathf.InverseLerp(1.65f, 0.95f, ShoulderDistance);
            cam.fieldOfView = Mathf.Lerp(52f, 36f, ads01);
            cam.nearClipPlane = 0.08f;

            // Rotate infantry trooper & rifle directly along manual aim!
            ActiveTrooper.SetManualAim(YawDeg, PitchDeg);

            // Compute exact 3D crosshair aim point (ignoring the active trooper's own collider!)
            Ray centerRay = cam.ViewportPointToRay(new Vector3(0.5f, 0.5f, 0f));
            AimedEnemy = null;
            CurrentAimPoint = centerRay.GetPoint(28f);
            AimDistanceMeters = 28f;

            RaycastHit[] hits = Physics.RaycastAll(centerRay, 85f);
            Array.Sort(hits, (a, b) => a.distance.CompareTo(b.distance));
            for (int i = 0; i < hits.Length; i++)
            {
                if (hits[i].distance < 0.65f) continue;
                TacticalUnitController hitUnit = hits[i].collider.GetComponentInParent<TacticalUnitController>();
                if (hitUnit == ActiveTrooper) continue;
                CurrentAimPoint = hits[i].point;
                AimDistanceMeters = hits[i].distance;
                if (hitUnit != null && hitUnit.TeamId != ActiveTrooper.TeamId)
                    AimedEnemy = hitUnit;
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

        private void ExecuteManualRifleShot(InfiniteHexWorld world)
        {
            _fireCooldown = 0.42f;
            ActiveTrooper.FireWeaponAt(CurrentAimPoint);
            SpawnImpactSpark(CurrentAimPoint);

            if (AimedEnemy != null)
            {
                string dmg = AimedEnemy.ApplyHazardDamage(2, "MANUAL RIFLE BURST");
                OnOtsFeedback?.Invoke($"DIRECT HIT! {dmg}");
            }
            else
            {
                Vector2Int hitHex = HexMath.WorldToHex(CurrentAimPoint);
                OnOtsFeedback?.Invoke($"RIFLE BURST FIRED AT HEX ({hitHex.x}, {hitHex.y}) ({AimDistanceMeters:0.0}m)");
            }
        }

        private void ExecuteManualGrenadeThrow(InfiniteHexWorld world)
        {
            _fireCooldown = 1.15f;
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
                    if (Vector3.Distance(u.transform.position, impact) <= 2.8f)
                    {
                        u.ApplyHazardDamage(4, "FRAG GRENADE BLAST");
                        hits++;
                    }
                }
            }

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

        private void SpawnImpactSpark(Vector3 pos)
        {
            GameObject sp = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            sp.name = "RifleImpactSpark";
            Destroy(sp.GetComponent<Collider>());
            sp.transform.position = pos;
            sp.transform.localScale = Vector3.one * 0.24f;
            sp.GetComponent<Renderer>().sharedMaterial = _matSpark;
            Destroy(sp, 0.18f);
        }

        private static TacticalUnitController FindBestAimEnemy(InfiniteHexWorld world, Vector3 from)
        {
            if (world == null) return null;
            TacticalUnitController best = null;
            float bestDist = float.MaxValue;
            for (int i = 0; i < world.Units.Count; i++)
            {
                TacticalUnitController u = world.Units[i];
                if (u == null || u.TeamId == 0) continue;
                float d = Vector3.Distance(from, u.transform.position);
                if (d < bestDist) { bestDist = d; best = u; }
            }
            return best;
        }
    }
}
