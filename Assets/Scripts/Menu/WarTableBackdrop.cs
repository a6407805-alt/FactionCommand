using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using FactionCommand.Core;
using FactionCommand.Units;
using FactionCommand.World;

namespace FactionCommand.Menu
{
    /// <summary>
    /// Halo & Universe-at-War inspired 3D orbital command vista + holographic war table.
    /// Features a textured rotating planet horizon, tilted orbital ring structure, cruising fleet silhouettes,
    /// starfield, foreground tabletop battlefield, and smooth cinematic camera swoops per menu screen.
    /// </summary>
    public class WarTableBackdrop : MonoBehaviour
    {
        public bool InteractiveCamera { get; set; }

        private Camera _cam;
        private Light _keyLight;
        private Transform _tableRoot;
        private Transform _orbitalRoot;
        private Transform _battleSkyDome;
        private Transform _planet;
        private Transform _orbitalRing;
        private Transform _fleetPivot;
        private Transform[] _objectiveRings;

        // Current & target camera spherical coordinates (smooth damped swoops between menu pages!)
        private float _orbitAngle = 18f;
        private float _pitch = 12f;
        private float _distance = 22f;
        private Vector3 _focus = new Vector3(0f, 3.2f, 2f);

        private float _targetOrbitBase = 18f;
        private float _targetPitch = 12f;
        private float _targetDistance = 22f;
        private float _battleTargetDistance = 29f;
        private float _battleTargetFocusY = 1.4f;
        private float _battleTargetPitch = 35f;
        private float _layerSwoopTimer;
        private float _shakeIntensity;
        private Vector3 _targetFocus = new Vector3(0f, 3.2f, 2f);
        private float _idleDriftSpeed = 1.6f;

        public void AddCameraShake(float intensity) => _shakeIntensity = Mathf.Max(_shakeIntensity, intensity);

        /// <summary>Pans the battle camera over a world point instantly (e.g. start hex pick).</summary>
        public void FocusBattleCamera(Vector3 worldPoint)
        {
            float x = worldPoint.x, z = worldPoint.z;
            if (HexMath.ActiveMapBounds.enabled) HexMath.ActiveMapBounds.ClampWorld(ref x, ref z, 8f);
            _focus.x = x;
            _focus.z = z;
            _targetFocus.x = x;
            _targetFocus.z = z;
            InfiniteHexWorld.Instance?.SetStreamingFocus(_focus);
        }

        /// <summary>Smoothly glides the battle camera toward a world point (walkthrough jumps &amp; minimap clicks).</summary>
        public void FocusBattleCameraSmooth(Vector3 worldPoint)
        {
            float x = worldPoint.x, z = worldPoint.z;
            if (HexMath.ActiveMapBounds.enabled) HexMath.ActiveMapBounds.ClampWorld(ref x, ref z, 8f);
            _targetFocus.x = x;
            _targetFocus.z = z;
        }

        public Rect GetCameraViewWorldRect()
        {
            if (_cam == null) return new Rect(_focus.x - 10f, _focus.z - 8f, 20f, 16f);
            float halfH = Mathf.Max(6f, _distance * Mathf.Tan(_cam.fieldOfView * 0.5f * Mathf.Deg2Rad) * 1.15f);
            float halfW = halfH * Mathf.Max(1.0f, _cam.aspect);
            return new Rect(_focus.x - halfW, _focus.z - halfH, halfW * 2f, halfH * 2f);
        }

        public void SetBattleCameraLayer(BattlefieldCameraLayer layer, bool instant = false)
        {
            if (_battleSkyDome != null && InteractiveCamera)
                _battleSkyDome.gameObject.SetActive(layer != BattlefieldCameraLayer.Orbital && layer != BattlefieldCameraLayer.Underground);
            switch (layer)
            {
                case BattlefieldCameraLayer.Underground:
                    _battleTargetFocusY = 0.6f;
                    _battleTargetPitch = 40f;
                    _battleTargetDistance = 23f;
                    break;
                case BattlefieldCameraLayer.Air:
                    _battleTargetFocusY = HexMath.AirLayerAltitude;
                    _battleTargetPitch = 28f;
                    _battleTargetDistance = 25f;
                    break;
                case BattlefieldCameraLayer.Orbital:
                    _battleTargetFocusY = HexMath.OrbitalLayerAltitude;
                    _battleTargetPitch = 32f;
                    _battleTargetDistance = 27f;
                    break;
                default: // Ground
                    _battleTargetFocusY = 1.4f;
                    _battleTargetPitch = 35f;
                    _battleTargetDistance = 29f;
                    break;
            }
            if (instant)
            {
                _focus.y = _battleTargetFocusY;
                _pitch = _battleTargetPitch;
                _distance = _battleTargetDistance;
                _layerSwoopTimer = 0f;
            }
            else
            {
                _layerSwoopTimer = 0.65f;
            }
        }

        private void Awake()
        {
            BuildScene();
        }

        public void SetMenuCameraPreset(MenuScreen screen)
        {
            bool inBattle = (screen == MenuScreen.TabletopStaging);
            InteractiveCamera = inBattle;

            if (_tableRoot != null) _tableRoot.gameObject.SetActive(!inBattle);
            if (_orbitalRoot != null) _orbitalRoot.gameObject.SetActive(!inBattle);
            BattlefieldCameraLayer curLayer = InfiniteHexWorld.Instance != null ? InfiniteHexWorld.Instance.ActiveCameraLayer : BattlefieldCameraLayer.Ground;
            if (_battleSkyDome != null)
                _battleSkyDome.gameObject.SetActive(inBattle && curLayer != BattlefieldCameraLayer.Orbital && curLayer != BattlefieldCameraLayer.Underground);

            if (inBattle)
            {
                RenderSettings.ambientSkyColor = FactionCommandPalette.BattleAmbientSky;
                RenderSettings.ambientEquatorColor = FactionCommandPalette.BattleAmbientEquator;
                RenderSettings.ambientGroundColor = FactionCommandPalette.BattleAmbientGround;
                RenderSettings.ambientIntensity = 1.25f;
                RenderSettings.fog = true;
                RenderSettings.fogMode = FogMode.Linear;
                if (WeatherAndWindSystem.Instance != null && WeatherAndWindSystem.Instance.IsActive)
                    WeatherAndWindSystem.Instance.ReapplyVisuals();
                else
                {
                    if (_cam != null) _cam.backgroundColor = FactionCommandPalette.BattleHorizonMist;
                    RenderSettings.fogColor = FactionCommandPalette.BattleHorizonMist;
                }
                RenderSettings.fogStartDistance = _distance + 18f;
                RenderSettings.fogEndDistance = _distance + 58f;
            }
            else
            {
                RenderSettings.ambientSkyColor = FactionCommandPalette.AmbientSky;
                RenderSettings.ambientEquatorColor = FactionCommandPalette.AmbientEquator;
                RenderSettings.ambientGroundColor = FactionCommandPalette.AmbientGround;
                RenderSettings.ambientIntensity = 1.0f;
                RenderSettings.fog = true;
                RenderSettings.fogMode = FogMode.ExponentialSquared;
                RenderSettings.fogColor = FactionCommandPalette.FogTint;
                RenderSettings.fogDensity = 0.0045f;
                if (_cam != null) _cam.backgroundColor = FactionCommandPalette.CosmicAbyss;
            }
            DynamicGI.UpdateEnvironment();
            if (_keyLight != null)
            {
                _keyLight.intensity = inBattle ? 1.85f : 1.25f;
                _keyLight.transform.rotation = inBattle ? Quaternion.Euler(48f, 36f, 0f) : Quaternion.Euler(36f, 38f, 0f);
            }

            switch (screen)
            {
                case MenuScreen.Main:
                    // Halo: Reach left-rail framing: shift focus left so the planet, orbital ring & war table shine cleanly on the right 72%
                    _targetOrbitBase = -14f;
                    _targetPitch = 14f;
                    _targetDistance = 24f;
                    _targetFocus = new Vector3(-5.8f, 4.4f, 4.0f);
                    _idleDriftSpeed = 0.7f;
                    break;
                case MenuScreen.Campaign:
                    _targetOrbitBase = -28f;
                    _targetPitch = 8f;
                    _targetDistance = 21f;
                    _targetFocus = new Vector3(-4.2f, 5.8f, 6.5f);
                    _idleDriftSpeed = 0.6f;
                    break;
                case MenuScreen.Multiplayer:
                    _targetOrbitBase = 24f;
                    _targetPitch = 16f;
                    _targetDistance = 24f;
                    _targetFocus = new Vector3(-3.0f, 4.5f, 3.5f);
                    _idleDriftSpeed = 0.9f;
                    break;
                case MenuScreen.Skirmish:
                    _targetOrbitBase = 20f;
                    _targetPitch = 34f;
                    _targetDistance = 19.5f;
                    _targetFocus = new Vector3(-3.5f, 1.0f, 0f);
                    _idleDriftSpeed = 2.2f;
                    break;
                case MenuScreen.Factions:
                    _targetOrbitBase = -32f;
                    _targetPitch = 26f;
                    _targetDistance = 16.5f;
                    _targetFocus = new Vector3(-4.2f, 1.1f, -0.5f);
                    _idleDriftSpeed = 1.8f;
                    break;
                case MenuScreen.Settings:
                    _targetOrbitBase = -18f;
                    _targetPitch = 24f;
                    _targetDistance = 23.5f;
                    _targetFocus = new Vector3(-4.0f, 2.4f, 0f);
                    _idleDriftSpeed = 0.6f;
                    break;
                case MenuScreen.TabletopStaging:
                    _orbitAngle = 24f;
                    _focus = new Vector3(0f, 1.4f, 0f);
                    SetBattleCameraLayer(InfiniteHexWorld.Instance != null ? InfiniteHexWorld.Instance.ActiveCameraLayer : BattlefieldCameraLayer.Ground, instant: true);
                    InfiniteHexWorld.Instance?.SetStreamingFocus(_focus);
                    break;
            }
        }

        private void Update()
        {
            if (_cam == null) return;
            float dt = Time.unscaledDeltaTime;

            // Animate orbital background elements
            if (_planet != null) _planet.Rotate(Vector3.up, 1.1f * dt, Space.Self);
            if (_orbitalRing != null) _orbitalRing.Rotate(Vector3.up, 2.8f * dt, Space.Self);
            if (_fleetPivot != null) _fleetPivot.Rotate(Vector3.up, 2.2f * dt, Space.Self);

            if (InteractiveCamera && InfantryThirdPersonAimSystem.Instance != null && InfantryThirdPersonAimSystem.Instance.IsActive)
            {
                InfantryThirdPersonAimSystem.Instance.DriveCameraAndAim(_cam, dt);
                if (_shakeIntensity > 0.005f)
                {
                    _cam.transform.position += new Vector3(
                        Mathf.Sin(Time.unscaledTime * 53f) * _shakeIntensity * 0.14f,
                        Mathf.Cos(Time.unscaledTime * 61f) * _shakeIntensity * 0.12f,
                        0f);
                    _shakeIntensity = Mathf.Max(0f, _shakeIntensity - dt * 1.4f);
                }
                return;
            }

            if (_cam.fieldOfView != 44f)
            {
                _cam.fieldOfView = Mathf.Lerp(_cam.fieldOfView, 44f, 1f - Mathf.Exp(-10f * dt));
                _cam.nearClipPlane = 0.2f;
            }

            if (!InteractiveCamera)
            {
                float smooth = 1f - Mathf.Exp(-3.2f * dt);
                _targetOrbitBase += _idleDriftSpeed * dt;
                _orbitAngle = Mathf.LerpAngle(_orbitAngle, _targetOrbitBase, smooth);
                _pitch = Mathf.Lerp(_pitch, _targetPitch, smooth);
                _distance = Mathf.Lerp(_distance, _targetDistance, smooth);
                _focus = Vector3.Lerp(_focus, _targetFocus, smooth);
            }
            else
            {
                HandleInteractiveCamera(dt);
            }

            Quaternion rot = Quaternion.Euler(_pitch, _orbitAngle, 0f);
            Vector3 offset = rot * new Vector3(0f, 0f, -_distance);
            Vector3 shakeOffset = Vector3.zero;
            if (_shakeIntensity > 0.005f)
            {
                shakeOffset = new Vector3(
                    Mathf.Sin(Time.unscaledTime * 53f) * _shakeIntensity * 0.45f,
                    Mathf.Cos(Time.unscaledTime * 61f) * _shakeIntensity * 0.35f,
                    Mathf.Sin(Time.unscaledTime * 47f) * _shakeIntensity * 0.45f);
                _shakeIntensity = Mathf.Max(0f, _shakeIntensity - dt * 1.15f);
            }
            _cam.transform.position = _focus + offset + shakeOffset;
            _cam.transform.LookAt(_focus + shakeOffset * 0.35f);
            if (_battleSkyDome != null && _battleSkyDome.gameObject.activeSelf)
                _battleSkyDome.position = _cam.transform.position;

            if (_objectiveRings != null)
            {
                float pulse = 0.88f + 0.12f * Mathf.Sin(Time.unscaledTime * 2.4f);
                for (int i = 0; i < _objectiveRings.Length; i++)
                {
                    if (_objectiveRings[i] != null)
                        _objectiveRings[i].localScale = new Vector3(2.2f * pulse, 0.04f, 2.2f * pulse);
                }
            }
        }

        private void HandleInteractiveCamera(float dt)
        {
            float sens = GameSettings.CameraSensitivity;
            Keyboard kb = Keyboard.current;
            Mouse mouse = Mouse.current;

            Vector3 forward = Quaternion.Euler(0f, _orbitAngle, 0f) * Vector3.forward;
            Vector3 right = Quaternion.Euler(0f, _orbitAngle, 0f) * Vector3.right;
            float boost = (kb != null && kb.leftShiftKey.isPressed) ? 2.6f : 1f;
            float panSpeed = (9f + _distance * 0.58f) * boost * sens * dt;

            if (kb != null)
            {
                Vector3 panDelta = Vector3.zero;
                if (kb.wKey.isPressed || kb.upArrowKey.isPressed)    panDelta += forward * panSpeed;
                if (kb.sKey.isPressed || kb.downArrowKey.isPressed)  panDelta -= forward * panSpeed;
                if (kb.dKey.isPressed || kb.rightArrowKey.isPressed) panDelta += right * panSpeed;
                if (kb.aKey.isPressed || kb.leftArrowKey.isPressed)  panDelta -= right * panSpeed;
                if (panDelta.sqrMagnitude > 0f)
                {
                    _focus += panDelta;
                    _targetFocus.x = _focus.x;
                    _targetFocus.z = _focus.z;
                }
                if (kb.qKey.isPressed) _orbitAngle -= 58f * sens * dt;
                if (kb.eKey.isPressed) _orbitAngle += 58f * sens * dt;
                if (kb.equalsKey.isPressed || kb.numpadPlusKey.isPressed)
                    _battleTargetDistance = Mathf.Clamp(_battleTargetDistance * Mathf.Exp(-1.6f * sens * dt), 4.5f, 54f);
                if (kb.minusKey.isPressed || kb.numpadMinusKey.isPressed)
                    _battleTargetDistance = Mathf.Clamp(_battleTargetDistance * Mathf.Exp(1.6f * sens * dt), 4.5f, 54f);
            }

            if (mouse != null)
            {
                if (mouse.rightButton.isPressed && (kb != null && (kb.leftAltKey.isPressed || kb.rightAltKey.isPressed) || mouse.middleButton.isPressed))
                {
                    Vector2 delta = mouse.delta.ReadValue();
                    _orbitAngle += delta.x * 0.24f * sens;
                    _pitch = Mathf.Clamp(_pitch - delta.y * 0.20f * sens, 14f, 78f);
                }
                else if (mouse.middleButton.isPressed)
                {
                    Vector2 delta = mouse.delta.ReadValue();
                    _orbitAngle += delta.x * 0.24f * sens;
                    _pitch = Mathf.Clamp(_pitch - delta.y * 0.20f * sens, 14f, 78f);
                }
                float scroll = mouse.scroll.ReadValue().y;
                if (Mathf.Abs(scroll) > 0.01f)
                {
                    float notches = Mathf.Sign(scroll) * Mathf.Clamp(Mathf.Abs(scroll) / 120f, 0.85f, 4.5f);
                    _battleTargetDistance = Mathf.Clamp(_battleTargetDistance * Mathf.Pow(0.76f, notches * Mathf.Clamp(sens, 0.6f, 2.2f)), 4.5f, 54f);
                }
            }

            // Smooth camera jump toward _targetFocus (used by Walkthrough & Minimap clicks)
            float jumpLerp = 1f - Mathf.Exp(-FactionCommand.Core.FactionCommandBalanceConfig.Active.CameraJumpSpeed * dt);
            _focus.x = Mathf.Lerp(_focus.x, _targetFocus.x, jumpLerp);
            _focus.z = Mathf.Lerp(_focus.z, _targetFocus.z, jumpLerp);

            // Keep camera pan/zoom nicely framed inside the playable square map without showing empty grey void past edges
            if (HexMath.ActiveMapBounds.enabled)
            {
                float edgePad = Mathf.Clamp(_distance * 0.42f, 8f, 22f);
                float fx = _focus.x, fz = _focus.z;
                HexMath.ActiveMapBounds.ClampWorld(ref fx, ref fz, edgePad);
                _focus.x = fx; _focus.z = fz;
                float tx = _targetFocus.x, tz = _targetFocus.z;
                HexMath.ActiveMapBounds.ClampWorld(ref tx, ref tz, edgePad);
                _targetFocus.x = tx; _targetFocus.z = tz;
            }

            // Part C2: Permanent seamless distance fog obscuring any outer map edge before it can be seen
            bool isOrbital = InfiniteHexWorld.Instance != null && InfiniteHexWorld.Instance.ActiveCameraLayer == BattlefieldCameraLayer.Orbital;
            RenderSettings.fogMode = FogMode.Linear;
            RenderSettings.fogStartDistance = _distance + (isOrbital ? 42f : 18f);
            RenderSettings.fogEndDistance = _distance + (isOrbital ? 110f : 58f);

            _distance = Mathf.Lerp(_distance, _battleTargetDistance, 1f - Mathf.Exp(-14f * dt));
            _focus.y = Mathf.Lerp(_focus.y, _battleTargetFocusY, 1f - Mathf.Exp(-8.5f * dt));
            if (_layerSwoopTimer > 0f)
            {
                _layerSwoopTimer = Mathf.Max(0f, _layerSwoopTimer - dt);
                _pitch = Mathf.Lerp(_pitch, _battleTargetPitch, 1f - Mathf.Exp(-8.5f * dt));
            }

            InfiniteHexWorld.Instance?.SetStreamingFocus(_focus);
            WeatherAndWindSystem.Instance?.SetFocus(_focus);
        }

        private void BuildScene()
        {
            _cam = Camera.main;
            if (_cam == null)
            {
                var camGo = new GameObject("Main Camera");
                camGo.tag = "MainCamera";
                _cam = camGo.AddComponent<Camera>();
                camGo.AddComponent<AudioListener>();
            }
            _cam.clearFlags = CameraClearFlags.SolidColor;
            _cam.backgroundColor = FactionCommandPalette.CosmicAbyss;
            _cam.fieldOfView = 44f;
            _cam.nearClipPlane = 0.2f;
            _cam.farClipPlane = 600f;

            UniversalAdditionalCameraData camData = _cam.GetUniversalAdditionalCameraData();
            if (camData != null) camData.renderPostProcessing = true;

            RenderSettings.skybox = null;
            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = FactionCommandPalette.AmbientSky;
            RenderSettings.ambientEquatorColor = FactionCommandPalette.AmbientEquator;
            RenderSettings.ambientGroundColor = FactionCommandPalette.AmbientGround;
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.ExponentialSquared;
            RenderSettings.fogColor = FactionCommandPalette.FogTint;
            RenderSettings.fogDensity = 0.0045f;

            SetupLighting();
            SetupPostProcessing();
            BuildBattleSkyDome();
            BuildOrbitalVista();
            BuildWarTableGeometry();
            if (!InteractiveCamera) SetMenuCameraPreset(MenuScreen.Main);
            else SetMenuCameraPreset(MenuScreen.TabletopStaging);
        }

        private void BuildBattleSkyDome()
        {
            var skyGo = new GameObject("BattleSkyDome");
            skyGo.transform.SetParent(transform, false);
            _battleSkyDome = skyGo.transform;

            const int lon = 32;
            const int lat = 16;
            const float radius = 420f;
            var verts = new System.Collections.Generic.List<Vector3>();
            var norms = new System.Collections.Generic.List<Vector3>();
            var uvs = new System.Collections.Generic.List<Vector2>();
            var tris = new System.Collections.Generic.List<int>();

            for (int y = 0; y <= lat; y++)
            {
                float v = y / (float)lat;
                float phi = (v - 0.5f) * Mathf.PI;
                float cosP = Mathf.Cos(phi);
                float sinP = Mathf.Sin(phi);
                for (int x = 0; x <= lon; x++)
                {
                    float u = x / (float)lon;
                    float theta = u * Mathf.PI * 2f;
                    Vector3 n = new Vector3(cosP * Mathf.Cos(theta), sinP, cosP * Mathf.Sin(theta));
                    verts.Add(n * radius);
                    norms.Add(-n);
                    uvs.Add(new Vector2(u, v));
                }
            }
            for (int y = 0; y < lat; y++)
            {
                for (int x = 0; x < lon; x++)
                {
                    int i0 = y * (lon + 1) + x;
                    int i1 = i0 + 1;
                    int i2 = i0 + (lon + 1);
                    int i3 = i2 + 1;
                    // Inward-facing triangles
                    tris.Add(i0); tris.Add(i1); tris.Add(i2);
                    tris.Add(i1); tris.Add(i3); tris.Add(i2);
                }
            }

            var mesh = new Mesh { name = "BattleSkyDomeMesh" };
            mesh.SetVertices(verts);
            mesh.SetNormals(norms);
            mesh.SetUVs(0, uvs);
            mesh.SetTriangles(tris, 0);
            mesh.RecalculateBounds();

            var tex = new Texture2D(128, 128, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Repeat };
            for (int py = 0; py < 128; py++)
            {
                float vy = py / 127f;
                float elev = Mathf.Clamp01((vy - 0.46f) / 0.50f);
                Color baseCol = Color.Lerp(FactionCommandPalette.BattleHorizonMist, FactionCommandPalette.BattleSkyZenith, Mathf.Pow(elev, 0.72f));
                for (int px = 0; px < 128; px++)
                {
                    float u = px / 127f;
                    float cloudBand = Mathf.PerlinNoise(u * 6.0f + 2.3f, vy * 14.0f + 5.1f) * (1f - Mathf.Abs(elev - 0.28f) * 3.0f);
                    Color c = cloudBand > 0.36f ? Color.Lerp(baseCol, FactionCommandPalette.IvoryLight, Mathf.Clamp01((cloudBand - 0.36f) * 0.65f)) : baseCol;
                    tex.SetPixel(px, py, c);
                }
            }
            tex.Apply();

            Material mat = FactionCommandPalette.CreateUrpLit("BattleSkyDomeMat", Color.black, 0f, 0f, FactionCommandPalette.IvoryLight);
            if (mat != null)
            {
                if (mat.HasProperty("_BaseMap")) mat.SetTexture("_BaseMap", tex);
                if (mat.HasProperty("_EmissionMap")) mat.SetTexture("_EmissionMap", tex);
            }

            skyGo.AddComponent<MeshFilter>().sharedMesh = mesh;
            MeshRenderer mr = skyGo.AddComponent<MeshRenderer>();
            mr.sharedMaterial = mat;
            mr.shadowCastingMode = ShadowCastingMode.Off;
            mr.receiveShadows = false;
            skyGo.SetActive(false);
        }

        private void SetupLighting()
        {
            Light existingKey = FindFirstObjectByType<Light>();
            if (existingKey == null)
            {
                var lightGo = new GameObject("Directional Key Light");
                existingKey = lightGo.AddComponent<Light>();
                existingKey.type = LightType.Directional;
            }
            existingKey.color = FactionCommandPalette.KeyLightWarm;
            existingKey.intensity = 1.25f;
            existingKey.shadows = LightShadows.Soft;
            existingKey.transform.rotation = Quaternion.Euler(36f, 38f, 0f);
            _keyLight = existingKey;

            var rimGo = new GameObject("Orbital Halo Rim Light");
            rimGo.transform.SetParent(transform, false);
            Light rim = rimGo.AddComponent<Light>();
            rim.type = LightType.Point;
            rim.color = FactionCommandPalette.HaloBlue;
            rim.intensity = 24f;
            rim.range = 48f;
            rim.shadows = LightShadows.None;
            rimGo.transform.position = new Vector3(-12f, 10f, 14f);

            var warmGo = new GameObject("Command Lamp Fill");
            warmGo.transform.SetParent(transform, false);
            Light warm = warmGo.AddComponent<Light>();
            warm.type = LightType.Point;
            warm.color = FactionCommandPalette.BrassBright;
            warm.intensity = 16f;
            warm.range = 32f;
            warm.shadows = LightShadows.None;
            warmGo.transform.position = new Vector3(10f, 8f, -6f);
        }

        private void SetupPostProcessing()
        {
            Volume existing = FindFirstObjectByType<Volume>();
            if (existing == null)
            {
                var volGo = new GameObject("Global Post Volume");
                existing = volGo.AddComponent<Volume>();
                existing.isGlobal = true;
            }
            existing.priority = 10f;

            VolumeProfile profile = ScriptableObject.CreateInstance<VolumeProfile>();
            Tonemapping tm = profile.Add<Tonemapping>(true);
            tm.mode.Override(TonemappingMode.ACES);

            Bloom bloom = profile.Add<Bloom>(true);
            bloom.intensity.Override(0.45f);
            bloom.threshold.Override(1.0f);
            bloom.scatter.Override(0.68f);

            Vignette vig = profile.Add<Vignette>(true);
            vig.intensity.Override(0.28f);
            vig.smoothness.Override(0.4f);
            vig.color.Override(FactionCommandPalette.CosmicAbyss);

            ColorAdjustments ca = profile.Add<ColorAdjustments>(true);
            ca.saturation.Override(10f);
            ca.contrast.Override(8f);

            existing.sharedProfile = profile;
        }

        private void BuildOrbitalVista()
        {
            _orbitalRoot = new GameObject("OrbitalVista").transform;
            _orbitalRoot.SetParent(transform, false);

            // 1. Procedural planet texture (deep ocean, continents, atmospheric swirls)
            Texture2D planetTex = BuildPlanetTexture(256, 128);
            Material matPlanet = FactionCommandPalette.CreateUrpLit("OrbitalPlanetMat", FactionCommandPalette.IvoryLight, 0.05f, 0.25f, FactionCommandPalette.AtmosphereRim * 0.28f);
            if (matPlanet != null && matPlanet.HasProperty("_BaseMap")) matPlanet.SetTexture("_BaseMap", planetTex);

            GameObject planetGo = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            planetGo.name = "OrbitalPlanet";
            planetGo.transform.SetParent(_orbitalRoot, false);
            planetGo.transform.position = new Vector3(16f, 14f, 88f);
            planetGo.transform.localScale = new Vector3(54f, 54f, 54f);
            planetGo.GetComponent<Renderer>().sharedMaterial = matPlanet;
            Destroy(planetGo.GetComponent<Collider>());
            _planet = planetGo.transform;

            // 2. Iconic Halo-inspired tilted orbital ring megastructure
            var ringPivot = new GameObject("OrbitalRingPivot").transform;
            ringPivot.SetParent(_orbitalRoot, false);
            ringPivot.position = new Vector3(36f, 16f, 74f);
            ringPivot.rotation = Quaternion.Euler(26f, -22f, 32f);

            _orbitalRing = new GameObject("OrbitalRing").transform;
            _orbitalRing.SetParent(ringPivot, false);

            Material matRingMetal = FactionCommandPalette.CreateUrpLit("RingMetal", FactionCommandPalette.CommandSteel, 0.7f, 0.55f);
            Material matRingGlow = FactionCommandPalette.CreateUrpLit("RingGlow", FactionCommandPalette.HaloBlue, 0.1f, 0.5f, FactionCommandPalette.HaloBlue * 2.1f);
            Material matRingBrass = FactionCommandPalette.CreateUrpLit("RingBrass", FactionCommandPalette.BrassGold, 0.7f, 0.5f, FactionCommandPalette.BrassGold * 0.5f);

            const int segments = 48;
            const float radius = 34f;
            for (int i = 0; i < segments; i++)
            {
                float angle = (i / (float)segments) * Mathf.PI * 2f;
                Vector3 pos = new Vector3(Mathf.Cos(angle) * radius, 0f, Mathf.Sin(angle) * radius);
                Quaternion rot = Quaternion.LookRotation(new Vector3(-Mathf.Sin(angle), 0f, Mathf.Cos(angle)), Vector3.up);

                GameObject seg = GameObject.CreatePrimitive(PrimitiveType.Cube);
                seg.name = $"RingSeg_{i}";
                seg.transform.SetParent(_orbitalRing, false);
                seg.transform.localPosition = pos;
                seg.transform.localRotation = rot;
                seg.transform.localScale = new Vector3(2.4f, 1.3f, 4.65f);
                seg.GetComponent<Renderer>().sharedMaterial = (i % 6 == 0) ? matRingBrass : matRingMetal;
                Destroy(seg.GetComponent<Collider>());

                // Luminous inner band on the ring
                GameObject band = GameObject.CreatePrimitive(PrimitiveType.Cube);
                band.name = $"RingGlow_{i}";
                band.transform.SetParent(seg.transform, false);
                band.transform.localPosition = new Vector3(-0.52f, 0f, 0f);
                band.transform.localScale = new Vector3(0.08f, 0.32f, 0.96f);
                band.GetComponent<Renderer>().sharedMaterial = matRingGlow;
                Destroy(band.GetComponent<Collider>());
            }

            // 3. Orbiting command fleet silhouettes
            _fleetPivot = new GameObject("OrbitalFleet").transform;
            _fleetPivot.SetParent(_orbitalRoot, false);
            _fleetPivot.position = new Vector3(-10f, 12f, 62f);

            Material matEngine = FactionCommandPalette.CreateUrpLit("CruiserEngine", FactionCommandPalette.TacticalTeal, 0.1f, 0.4f, FactionCommandPalette.TacticalTeal * 2.6f);
            Vector3[] shipOffsets =
            {
                new Vector3(22f, 2f, -18f),
                new Vector3(26f, 0.5f, -23f),
                new Vector3(18f, 3.8f, -21f),
                new Vector3(-24f, 4f, -16f)
            };
            for (int i = 0; i < shipOffsets.Length; i++)
            {
                Transform ship = new GameObject($"Cruiser_{i + 1}").transform;
                ship.SetParent(_fleetPivot, false);
                ship.localPosition = shipOffsets[i];
                ship.localRotation = Quaternion.Euler(0f, -65f, 0f);

                GameObject hull = GameObject.CreatePrimitive(PrimitiveType.Cube);
                hull.transform.SetParent(ship, false);
                hull.transform.localScale = new Vector3(0.9f, 0.45f, 3.8f);
                hull.GetComponent<Renderer>().sharedMaterial = matRingMetal;
                Destroy(hull.GetComponent<Collider>());

                GameObject bridge = GameObject.CreatePrimitive(PrimitiveType.Cube);
                bridge.transform.SetParent(ship, false);
                bridge.transform.localPosition = new Vector3(0f, 0.35f, -0.7f);
                bridge.transform.localScale = new Vector3(0.45f, 0.35f, 1.1f);
                bridge.GetComponent<Renderer>().sharedMaterial = matRingBrass;
                Destroy(bridge.GetComponent<Collider>());

                GameObject engine = GameObject.CreatePrimitive(PrimitiveType.Cube);
                engine.transform.SetParent(ship, false);
                engine.transform.localPosition = new Vector3(0f, 0f, -2.0f);
                engine.transform.localScale = new Vector3(0.55f, 0.25f, 0.22f);
                engine.GetComponent<Renderer>().sharedMaterial = matEngine;
                Destroy(engine.GetComponent<Collider>());
            }

            // 4. Crisp starfield dome
            BuildStarfield();
        }

        private void BuildStarfield()
        {
            var starsRoot = new GameObject("Starfield").transform;
            starsRoot.SetParent(_orbitalRoot, false);

            Material matStarBlue = FactionCommandPalette.CreateUrpLit("StarBlue", FactionCommandPalette.HaloIce, 0f, 0f, FactionCommandPalette.HaloIce * 2.2f);
            Material matStarWarm = FactionCommandPalette.CreateUrpLit("StarWarm", FactionCommandPalette.BrassBright, 0f, 0f, FactionCommandPalette.BrassBright * 1.8f);

            var rng = new System.Random(4026);
            for (int i = 0; i < 110; i++)
            {
                float theta = (float)(rng.NextDouble() * Mathf.PI * 2.0);
                float phi = (float)(rng.NextDouble() * 1.15 - 0.15);
                float dist = 140f + (float)(rng.NextDouble() * 80.0);
                Vector3 pos = new Vector3(
                    Mathf.Cos(theta) * Mathf.Cos(phi) * dist,
                    Mathf.Sin(phi) * dist + 14f,
                    Mathf.Sin(theta) * Mathf.Cos(phi) * dist);

                GameObject star = GameObject.CreatePrimitive(PrimitiveType.Quad);
                star.name = $"Star_{i}";
                star.transform.SetParent(starsRoot, false);
                star.transform.position = pos;
                star.transform.LookAt(Vector3.zero);
                float s = 0.28f + (float)(rng.NextDouble() * 0.45);
                star.transform.localScale = new Vector3(s, s, s);
                star.GetComponent<Renderer>().sharedMaterial = (i % 4 == 0) ? matStarWarm : matStarBlue;
                Destroy(star.GetComponent<Collider>());
            }
        }

        private static Texture2D BuildPlanetTexture(int w, int h)
        {
            var tex = new Texture2D(w, h, TextureFormat.RGB24, true);
            for (int y = 0; y < h; y++)
            {
                float v = y / (float)h;
                float polar = Mathf.Abs(v - 0.5f) * 2f;
                for (int x = 0; x < w; x++)
                {
                    float u = x / (float)w;
                    float n1 = Mathf.PerlinNoise(u * 6f + 1.3f, v * 4f + 2.7f);
                    float n2 = Mathf.PerlinNoise(u * 14f + 4.1f, v * 10f + 0.9f);
                    float land = n1 * 0.65f + n2 * 0.35f;
                    float clouds = Mathf.PerlinNoise(u * 9f + 7.2f, v * 7f + 5.1f);

                    Color col = Color.Lerp(FactionCommandPalette.PlanetOcean, FactionCommandPalette.PlanetLand, Mathf.SmoothStep(0.46f, 0.58f, land));
                    if (clouds > 0.56f)
                        col = Color.Lerp(col, FactionCommandPalette.PlanetCloud, (clouds - 0.56f) * 1.8f);
                    if (polar > 0.78f)
                        col = Color.Lerp(col, FactionCommandPalette.HaloIce, (polar - 0.78f) * 3.2f);
                    tex.SetPixel(x, y, col);
                }
            }
            tex.Apply();
            return tex;
        }

        private void BuildWarTableGeometry()
        {
            _tableRoot = new GameObject("WarTableDiorama").transform;
            _tableRoot.SetParent(transform, false);

            Material matBoard = FactionCommandPalette.CreateUrpLit("BoardSlate", FactionCommandPalette.WarboardSlate, 0.12f, 0.28f);
            Material matSteel = FactionCommandPalette.CreateUrpLit("TableFrame", FactionCommandPalette.CommandSteel, 0.5f, 0.45f);
            Material matBrass = FactionCommandPalette.CreateUrpLit("BrassTrim", FactionCommandPalette.BrassGold, 0.78f, 0.62f);
            Material matStone = FactionCommandPalette.CreateUrpLit("TerrainStone", FactionCommandPalette.TerrainStone, 0.1f, 0.22f);
            Material matTrim  = FactionCommandPalette.CreateUrpLit("TerrainTrim", FactionCommandPalette.TerrainTrim, 0.28f, 0.35f);
            Material matGrid  = FactionCommandPalette.CreateUrpLit("HoloGrid", FactionCommandPalette.TealDim, 0.1f, 0.2f, FactionCommandPalette.HaloBlue * 0.45f);
            Material matObj   = FactionCommandPalette.CreateUrpLit("ObjectiveRing", FactionCommandPalette.TacticalTeal, 0.1f, 0.4f, FactionCommandPalette.TacticalTeal * 1.9f);
            Material matAlpha = FactionCommandPalette.CreateUrpLit("SquadAlpha", FactionCommandPalette.SquadAlpha, 0.35f, 0.45f);
            Material matBeta  = FactionCommandPalette.CreateUrpLit("SquadBeta", FactionCommandPalette.SquadBeta, 0.35f, 0.45f);
            Material matBase  = FactionCommandPalette.CreateUrpLit("MiniBase", FactionCommandPalette.VoidInk, 0.2f, 0.35f);

            CreateBox("WarboardMat", new Vector3(0f, -0.25f, 0f), new Vector3(22f, 0.5f, 15f), matBoard);
            CreateBox("FrameNorth", new Vector3(0f, -0.1f, 7.9f), new Vector3(23.6f, 0.9f, 0.8f), matSteel);
            CreateBox("FrameSouth", new Vector3(0f, -0.1f, -7.9f), new Vector3(23.6f, 0.9f, 0.8f), matSteel);
            CreateBox("FrameEast", new Vector3(11.4f, -0.1f, 0f), new Vector3(0.8f, 0.9f, 15f), matSteel);
            CreateBox("FrameWest", new Vector3(-11.4f, -0.1f, 0f), new Vector3(0.8f, 0.9f, 15f), matSteel);

            CreateBox("BrassRailNorth", new Vector3(0f, 0.38f, 7.55f), new Vector3(22.4f, 0.08f, 0.12f), matBrass);
            CreateBox("BrassRailSouth", new Vector3(0f, 0.38f, -7.55f), new Vector3(22.4f, 0.08f, 0.12f), matBrass);
            CreateBox("BrassRailEast", new Vector3(11.05f, 0.38f, 0f), new Vector3(0.12f, 0.08f, 15.2f), matBrass);
            CreateBox("BrassRailWest", new Vector3(-11.05f, 0.38f, 0f), new Vector3(0.12f, 0.08f, 15.2f), matBrass);

            for (int x = -10; x <= 10; x += 2)
                CreateBox($"GridX_{x}", new Vector3(x, 0.01f, 0f), new Vector3(0.03f, 0.01f, 14.8f), matGrid);
            for (int z = -6; z <= 6; z += 2)
                CreateBox($"GridZ_{z}", new Vector3(0f, 0.01f, z), new Vector3(21.8f, 0.01f, 0.03f), matGrid);

            BuildBastionRuins(new Vector3(0.4f, 0f, 0.3f), matStone, matTrim, matBrass);
            BuildCoverCluster(new Vector3(-5.2f, 0f, -2.6f), 15f, matStone, matTrim);
            BuildCoverCluster(new Vector3(5.6f, 0f, 2.8f), -160f, matStone, matTrim);
            BuildCoverCluster(new Vector3(-4.8f, 0f, 3.6f), -35f, matStone, matTrim);
            BuildCoverCluster(new Vector3(5.2f, 0f, -3.4f), 140f, matStone, matTrim);

            Vector3[] objPos = { new Vector3(-6.2f, 0.03f, 0.6f), new Vector3(0.4f, 0.03f, -4.4f), new Vector3(6.6f, 0.03f, -0.4f) };
            _objectiveRings = new Transform[objPos.Length];
            for (int i = 0; i < objPos.Length; i++)
            {
                GameObject ring = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                ring.name = $"ObjectiveMarker_{i + 1}";
                ring.transform.SetParent(_tableRoot, false);
                ring.transform.position = objPos[i];
                ring.transform.localScale = new Vector3(2.2f, 0.04f, 2.2f);
                ring.GetComponent<Renderer>().sharedMaterial = matObj;
                Destroy(ring.GetComponent<Collider>());
                _objectiveRings[i] = ring.transform;
            }

            SpawnSquad("VanguardSquad", new Vector3(-6.8f, 0f, -1.6f), 25f, matAlpha, matBrass, matBase, includeWalker: true);
            SpawnSquad("ObsidianSquad", new Vector3(6.8f, 0f, 1.6f), -155f, matBeta, matObj, matBase, includeWalker: true);
        }

        private void BuildBastionRuins(Vector3 center, Material stone, Material trim, Material brass)
        {
            var root = new GameObject("CentralBastion").transform;
            root.SetParent(_tableRoot, false);
            root.position = center;

            CreateBox("Plinth", new Vector3(0f, 0.12f, 0f), new Vector3(4.6f, 0.24f, 3.8f), trim, root);
            CreateBox("WallNorth", new Vector3(0f, 1.15f, 1.55f), new Vector3(3.8f, 1.9f, 0.32f), stone, root);
            CreateBox("WallWest", new Vector3(-1.85f, 0.95f, 0.1f), new Vector3(0.32f, 1.5f, 2.9f), stone, root);
            CreateBox("WallEastLow", new Vector3(1.85f, 0.65f, -0.5f), new Vector3(0.32f, 0.9f, 1.8f), stone, root);
            CreateBox("BeaconPillar", new Vector3(-1.2f, 1.6f, 1.0f), new Vector3(0.45f, 2.8f, 0.45f), trim, root);
            CreateBox("BeaconCap", new Vector3(-1.2f, 3.05f, 1.0f), new Vector3(0.56f, 0.14f, 0.56f), brass, root);
        }

        private void BuildCoverCluster(Vector3 pos, float yaw, Material stone, Material trim)
        {
            var root = new GameObject("TacticalCover").transform;
            root.SetParent(_tableRoot, false);
            root.position = pos;
            root.rotation = Quaternion.Euler(0f, yaw, 0f);

            CreateBox("BarricadeA", new Vector3(0f, 0.42f, 0f), new Vector3(2.2f, 0.84f, 0.36f), stone, root);
            CreateBox("BarricadeCap", new Vector3(0f, 0.86f, 0f), new Vector3(2.3f, 0.08f, 0.42f), trim, root);
            CreateBox("Crate", new Vector3(1.1f, 0.35f, -0.65f), new Vector3(0.75f, 0.7f, 0.75f), trim, root);
        }

        private void SpawnSquad(string name, Vector3 anchor, float yaw, Material bodyMat, Material accentMat, Material baseMat, bool includeWalker)
        {
            var squad = new GameObject(name).transform;
            squad.SetParent(_tableRoot, false);
            squad.position = anchor;
            squad.rotation = Quaternion.Euler(0f, yaw, 0f);

            Vector3[] offsets =
            {
                new Vector3(-1.1f, 0f, 0.6f),
                new Vector3(-0.35f, 0f, 1.05f),
                new Vector3(0.45f, 0f, 0.9f),
                new Vector3(-0.75f, 0f, -0.45f),
                new Vector3(0.35f, 0f, -0.35f)
            };

            for (int i = 0; i < offsets.Length; i++)
            {
                Transform unit = new GameObject($"Trooper_{i + 1}").transform;
                unit.SetParent(squad, false);
                unit.localPosition = offsets[i];

                CreateCylinder("Base", new Vector3(0f, 0.05f, 0f), new Vector3(0.62f, 0.05f, 0.62f), baseMat, unit);
                CreateBox("Torso", new Vector3(0f, 0.56f, 0f), new Vector3(0.28f, 0.44f, 0.2f), bodyMat, unit);
                CreateBox("Pauldrons", new Vector3(0f, 0.72f, 0f), new Vector3(0.46f, 0.18f, 0.24f), accentMat, unit);
                CreateSphere("Helmet", new Vector3(0f, 0.92f, 0.02f), new Vector3(0.2f, 0.2f, 0.2f), bodyMat, unit);
                CreateBox("Weapon", new Vector3(0.18f, 0.56f, 0.22f), new Vector3(0.08f, 0.08f, 0.48f), baseMat, unit);
            }

            if (includeWalker)
            {
                Transform walker = new GameObject("SiegeWalker").transform;
                walker.SetParent(squad, false);
                walker.localPosition = new Vector3(-0.2f, 0f, -1.75f);

                CreateCylinder("WalkerBase", new Vector3(0f, 0.06f, 0f), new Vector3(1.45f, 0.06f, 1.45f), baseMat, walker);
                CreateBox("LegL", new Vector3(-0.36f, 0.45f, 0f), new Vector3(0.24f, 0.8f, 0.32f), baseMat, walker);
                CreateBox("LegR", new Vector3(0.36f, 0.45f, 0f), new Vector3(0.24f, 0.8f, 0.32f), baseMat, walker);
                CreateBox("Hull", new Vector3(0f, 1.25f, 0f), new Vector3(1.1f, 0.95f, 0.88f), bodyMat, walker);
                CreateBox("Crest", new Vector3(0f, 1.76f, 0.05f), new Vector3(0.8f, 0.14f, 0.62f), accentMat, walker);
                CreateBox("CannonArm", new Vector3(0.75f, 1.2f, 0.35f), new Vector3(0.24f, 0.26f, 1.15f), accentMat, walker);
                CreateBox("ClawArm", new Vector3(-0.74f, 1.12f, 0.22f), new Vector3(0.28f, 0.32f, 0.72f), baseMat, walker);
            }
        }

        private GameObject CreateBox(string name, Vector3 localPos, Vector3 scale, Material mat, Transform parent = null)
        {
            GameObject go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = name;
            go.transform.SetParent(parent != null ? parent : _tableRoot, false);
            go.transform.localPosition = localPos;
            go.transform.localScale = scale;
            go.GetComponent<Renderer>().sharedMaterial = mat;
            return go;
        }

        private GameObject CreateCylinder(string name, Vector3 localPos, Vector3 scale, Material mat, Transform parent)
        {
            GameObject go = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            go.name = name;
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            go.transform.localScale = scale;
            go.GetComponent<Renderer>().sharedMaterial = mat;
            return go;
        }

        private GameObject CreateSphere(string name, Vector3 localPos, Vector3 scale, Material mat, Transform parent)
        {
            GameObject go = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            go.name = name;
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            go.transform.localScale = scale;
            go.GetComponent<Renderer>().sharedMaterial = mat;
            return go;
        }
    }
}
