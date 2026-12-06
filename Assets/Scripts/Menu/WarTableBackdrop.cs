using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using FactionCommand.Core;

namespace FactionCommand.Menu
{
    /// <summary>
    /// Builds and lights the live 3D tabletop command diorama behind the Main Menu and during Tabletop Staging.
    /// Applies URP lighting, gradient ambient, skybox tint, and Global Volume (ACES, Bloom, Vignette, Color Adjustments).
    /// </summary>
    public class WarTableBackdrop : MonoBehaviour
    {
        public bool InteractiveCamera { get; set; }

        private Camera _cam;
        private Transform _tableRoot;
        private Transform[] _objectiveRings;
        private float _orbitAngle = 28f;
        private float _pitch = 38f;
        private float _distance = 20f;
        private Vector3 _focus = new Vector3(0f, 0.4f, 0f);

        private void Awake()
        {
            BuildScene();
        }

        private void Update()
        {
            if (_cam == null) return;

            float dt = Time.unscaledDeltaTime;
            if (!InteractiveCamera)
            {
                _orbitAngle += 4.2f * dt;
                _pitch = Mathf.Lerp(_pitch, 34f, dt * 3f);
                _distance = Mathf.Lerp(_distance, 21f, dt * 3f);
                _focus = Vector3.Lerp(_focus, new Vector3(-2.0f, 0.6f, 0f), dt * 3f);
            }
            else
            {
                HandleInteractiveCamera(dt);
            }

            Quaternion rot = Quaternion.Euler(_pitch, _orbitAngle, 0f);
            Vector3 offset = rot * new Vector3(0f, 0f, -_distance);
            _cam.transform.position = _focus + offset;
            _cam.transform.LookAt(_focus);

            if (_objectiveRings != null)
            {
                float pulse = 0.85f + 0.15f * Mathf.Sin(Time.unscaledTime * 2.2f);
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
            float panSpeed = 12f * sens * dt;

            if (kb != null)
            {
                if (kb.wKey.isPressed || kb.upArrowKey.isPressed) _focus += forward * panSpeed;
                if (kb.sKey.isPressed || kb.downArrowKey.isPressed) _focus -= forward * panSpeed;
                if (kb.dKey.isPressed || kb.rightArrowKey.isPressed) _focus += right * panSpeed;
                if (kb.aKey.isPressed || kb.leftArrowKey.isPressed) _focus -= right * panSpeed;
                if (kb.qKey.isPressed) _orbitAngle -= 55f * sens * dt;
                if (kb.eKey.isPressed) _orbitAngle += 55f * sens * dt;
            }

            if (mouse != null)
            {
                if (mouse.rightButton.isPressed)
                {
                    Vector2 delta = mouse.delta.ReadValue();
                    _orbitAngle += delta.x * 0.22f * sens;
                    _pitch = Mathf.Clamp(_pitch - delta.y * 0.18f * sens, 18f, 75f);
                }
                float scroll = mouse.scroll.ReadValue().y;
                if (Mathf.Abs(scroll) > 0.01f)
                {
                    _distance = Mathf.Clamp(_distance - scroll * 0.012f * sens, 9f, 36f);
                }
            }

            _focus.x = Mathf.Clamp(_focus.x, -11f, 11f);
            _focus.z = Mathf.Clamp(_focus.z, -8f, 8f);
        }

        private void BuildScene()
        {
            // Camera
            _cam = Camera.main;
            if (_cam == null)
            {
                var camGo = new GameObject("Main Camera");
                camGo.tag = "MainCamera";
                _cam = camGo.AddComponent<Camera>();
                camGo.AddComponent<AudioListener>();
            }
            _cam.clearFlags = CameraClearFlags.SolidColor;
            _cam.backgroundColor = FactionCommandPalette.VoidInk;
            _cam.fieldOfView = 42f;
            _cam.nearClipPlane = 0.2f;
            _cam.farClipPlane = 200f;

            UniversalAdditionalCameraData camData = _cam.GetUniversalAdditionalCameraData();
            if (camData != null) camData.renderPostProcessing = true;

            // Environment lighting (gradient + palette fog — no default skybox)
            RenderSettings.skybox = null;
            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = FactionCommandPalette.AmbientSky;
            RenderSettings.ambientEquatorColor = FactionCommandPalette.AmbientEquator;
            RenderSettings.ambientGroundColor = FactionCommandPalette.AmbientGround;
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.ExponentialSquared;
            RenderSettings.fogColor = FactionCommandPalette.FogTint;
            RenderSettings.fogDensity = 0.014f;

            SetupLighting();
            SetupPostProcessing();
            BuildWarTableGeometry();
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
            existingKey.transform.rotation = Quaternion.Euler(44f, 32f, 0f);

            // Rim accent light (cool teal fill from opposite angle)
            var rimGo = new GameObject("Tactical Rim Light");
            rimGo.transform.SetParent(transform, false);
            Light rim = rimGo.AddComponent<Light>();
            rim.type = LightType.Point;
            rim.color = FactionCommandPalette.TacticalTeal;
            rim.intensity = 14f;
            rim.range = 32f;
            rim.shadows = LightShadows.None;
            rimGo.transform.position = new Vector3(-9f, 7f, -6f);

            // Warm table lamp accent
            var warmGo = new GameObject("Command Lamp Fill");
            warmGo.transform.SetParent(transform, false);
            Light warm = warmGo.AddComponent<Light>();
            warm.type = LightType.Point;
            warm.color = FactionCommandPalette.BrassBright;
            warm.intensity = 16f;
            warm.range = 30f;
            warm.shadows = LightShadows.None;
            warmGo.transform.position = new Vector3(8f, 8f, 5f);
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
            bloom.intensity.Override(0.32f);
            bloom.threshold.Override(1.05f);
            bloom.scatter.Override(0.65f);

            Vignette vig = profile.Add<Vignette>(true);
            vig.intensity.Override(0.24f);
            vig.smoothness.Override(0.35f);
            vig.color.Override(FactionCommandPalette.VoidInk);

            ColorAdjustments ca = profile.Add<ColorAdjustments>(true);
            ca.saturation.Override(8f);
            ca.contrast.Override(7f);

            existing.sharedProfile = profile;
        }

        private void BuildWarTableGeometry()
        {
            _tableRoot = new GameObject("WarTableDiorama").transform;
            _tableRoot.SetParent(transform, false);

            Material matBoard = FactionCommandPalette.CreateUrpLit("BoardSlate", FactionCommandPalette.WarboardSlate, 0.1f, 0.25f);
            Material matSteel = FactionCommandPalette.CreateUrpLit("TableFrame", FactionCommandPalette.CommandSteel, 0.45f, 0.45f);
            Material matBrass = FactionCommandPalette.CreateUrpLit("BrassTrim", FactionCommandPalette.BrassGold, 0.78f, 0.62f);
            Material matStone = FactionCommandPalette.CreateUrpLit("TerrainStone", FactionCommandPalette.TerrainStone, 0.08f, 0.22f);
            Material matTrim  = FactionCommandPalette.CreateUrpLit("TerrainTrim", FactionCommandPalette.TerrainTrim, 0.25f, 0.35f);
            Material matGrid  = FactionCommandPalette.CreateUrpLit("HoloGrid", FactionCommandPalette.TealDim, 0.1f, 0.2f, FactionCommandPalette.TacticalTeal * 0.55f);
            Material matObj   = FactionCommandPalette.CreateUrpLit("ObjectiveRing", FactionCommandPalette.TacticalTeal, 0.1f, 0.4f, FactionCommandPalette.TacticalTeal * 1.8f);
            Material matAlpha = FactionCommandPalette.CreateUrpLit("SquadAlpha", FactionCommandPalette.SquadAlpha, 0.35f, 0.45f);
            Material matBeta  = FactionCommandPalette.CreateUrpLit("SquadBeta", FactionCommandPalette.SquadBeta, 0.35f, 0.45f);
            Material matBase  = FactionCommandPalette.CreateUrpLit("MiniBase", FactionCommandPalette.VoidInk, 0.2f, 0.35f);

            // Recessed warboard surface (22 x 15 tabletop footprint)
            CreateBox("WarboardMat", new Vector3(0f, -0.25f, 0f), new Vector3(22f, 0.5f, 15f), matBoard);

            // Outer steel table frame + brass accent rail
            CreateBox("FrameNorth", new Vector3(0f, -0.1f, 7.9f), new Vector3(23.6f, 0.9f, 0.8f), matSteel);
            CreateBox("FrameSouth", new Vector3(0f, -0.1f, -7.9f), new Vector3(23.6f, 0.9f, 0.8f), matSteel);
            CreateBox("FrameEast", new Vector3(11.4f, -0.1f, 0f), new Vector3(0.8f, 0.9f, 15f), matSteel);
            CreateBox("FrameWest", new Vector3(-11.4f, -0.1f, 0f), new Vector3(0.8f, 0.9f, 15f), matSteel);

            CreateBox("BrassRailNorth", new Vector3(0f, 0.38f, 7.55f), new Vector3(22.4f, 0.08f, 0.12f), matBrass);
            CreateBox("BrassRailSouth", new Vector3(0f, 0.38f, -7.55f), new Vector3(22.4f, 0.08f, 0.12f), matBrass);
            CreateBox("BrassRailEast", new Vector3(11.05f, 0.38f, 0f), new Vector3(0.12f, 0.08f, 15.2f), matBrass);
            CreateBox("BrassRailWest", new Vector3(-11.05f, 0.38f, 0f), new Vector3(0.12f, 0.08f, 15.2f), matBrass);

            // Subtle holographic measurement grid inlays (2-unit spacing)
            for (int x = -10; x <= 10; x += 2)
                CreateBox($"GridX_{x}", new Vector3(x, 0.01f, 0f), new Vector3(0.03f, 0.01f, 14.8f), matGrid);
            for (int z = -6; z <= 6; z += 2)
                CreateBox($"GridZ_{z}", new Vector3(0f, 0.01f, z), new Vector3(21.8f, 0.01f, 0.03f), matGrid);

            // Centerpiece ruined bastion & tactical cover pieces
            BuildBastionRuins(new Vector3(0.4f, 0f, 0.3f), matStone, matTrim, matBrass);
            BuildCoverCluster(new Vector3(-5.2f, 0f, -2.6f), 15f, matStone, matTrim);
            BuildCoverCluster(new Vector3(5.6f, 0f, 2.8f), -160f, matStone, matTrim);
            BuildCoverCluster(new Vector3(-4.8f, 0f, 3.6f), -35f, matStone, matTrim);
            BuildCoverCluster(new Vector3(5.2f, 0f, -3.4f), 140f, matStone, matTrim);

            // 3 Objective markers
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

            // Stylized tabletop miniature squads (Vanguard Alpha vs Obsidian Beta)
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

                // Round 32mm-style tabletop base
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
