using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Text;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.UI;
using FactionCommand.Core;
using FactionCommand.Factions;
using FactionCommand.Networking;
using FactionCommand.Turns;
using FactionCommand.Units;
using FactionCommand.World;

namespace FactionCommand.Menu
{
    public enum MenuScreen
    {
        Main,
        Campaign,
        Multiplayer,
        Skirmish,
        Factions,
        Settings,
        TabletopStaging
    }

    /// <summary>
    /// Halo & Universe-at-War inspired central Main Menu and animated sub-pages:
    ///   Central Stack: CAMPAIGN -> MULTIPLAYER -> SKIRMISH -> SETTINGS
    /// Clicking any word triggers a smooth slide/fade page transition + 3D orbital camera swoop into the matching
    /// Mission, Faction/Skirmish, Hamachi/Radmin VPN Multiplayer, or Settings page.
    /// </summary>
    public class MainMenuController : MonoBehaviour
    {
        public MenuScreen ActiveScreen { get; private set; } = MenuScreen.Main;
        public bool IsPaused { get; private set; }

        private WarTableBackdrop _backdrop;
        private VpnNetworkSession _vpn;
        private InfiniteHexWorld _hexWorld;
        private MenuAudioSynth _audio;
        private MenuMusicPlayer _music;
        private UnityEngine.Canvas _canvas;

        private readonly Dictionary<MenuScreen, MenuUiKit.MenuPageAnimator> _pages = new Dictionary<MenuScreen, MenuUiKit.MenuPageAnimator>();
        private GameObject _pauseOverlay;
        private MenuScreen _settingsReturnScreen = MenuScreen.Main;
        // True while Settings is open from the in-battle pause menu: the battle world, its camera and the match stay alive.
        private bool _settingsOverBattle;

        // Campaign mission definitions
        private sealed class MissionInfo
        {
            public string Code;
            public string Title;
            public string Briefing;
            public string Objective;
            public int Points;
        }

        private static readonly MissionInfo[] CampaignMissions =
        {
            new MissionInfo { Code = "OP-01", Title = "IRON BRIDGEHEAD", Briefing = "Establish a forward landing zone across the shattered orbital viaduct before enemy armor locks down the crossings.", Objective = "Capture and hold 2 of 3 Bridgehead Beacons by Battle Round 4.", Points = 500 },
            new MissionInfo { Code = "OP-02", Title = "ASHEN REFINERY", Briefing = "Secure the promethium silos under heavy crossfire. Industrial gantries offer elevated firing lanes and hard cover.", Objective = "Control the Central Refinery Core and eliminate opposing Vanguard units.", Points = 1000 },
            new MissionInfo { Code = "OP-03", Title = "SHATTERED BASTION", Briefing = "Breach the outer fortress ring using combined-arms firepower and close-quarters assault squads.", Objective = "Break the Bastion garrison and hold the Inner Sanctum.", Points = 1000 },
            new MissionInfo { Code = "OP-04", Title = "ORBITAL RELAY", Briefing = "Defend the uplink spire while your custom faction transmits fleet targeting coordinates to orbit.", Objective = "Keep the Relay Spire contested or controlled for 3 consecutive turns.", Points = 1500 },
            new MissionInfo { Code = "OP-05", Title = "CITADEL CORE", Briefing = "Full-scale tabletop showdown at the planetary command hub. Bring your heaviest walkers and elite detachments.", Objective = "Destroy the enemy Warlord and score the highest Objective Control.", Points = 2000 }
        };

        private static readonly string[] Difficulties = { "RECRUIT", "VETERAN", "COMMANDER", "BRUTAL" };
        private static readonly int[] PointLimits = { 500, 1000, 1500, 2000 };
        private static readonly string[] RulesModes = { "5-PHASE TABLETOP STANDARD", "STREAMLINED TACTICAL" };

        private int _campaignMissionIndex;
        private int _campaignDiffIndex = 1;
        private int _campaignFactionIndex;
        private TextMeshProUGUI _campaignBriefingText;
        private TextMeshProUGUI _campaignFactionRuleText;

        private int _skirmishPlayerFactionIndex;
        private int _skirmishAiFactionIndex = 1;
        private int _skirmishPointsIndex = 1;
        private int _skirmishPresetIndex;
        private int _skirmishRulesIndex;
        private string _worldSeedText = "REACH-2552";
        private bool _userEditedSeed;
        private TMP_InputField _skirmishSeedField;
        private TMP_InputField _mpSeedField;
        private TextMeshProUGUI _skirmishPreviewText;

        // Multiplayer UI refs
        private int _mpFactionIndex;
        private int _mpPointsIndex = 1;
        private int _mpMaxPlayers = 2;
        private bool _mpLocalReady;
        private TMP_InputField _mpHostIpField;
        private TMP_InputField _mpPortField;
        private TMP_InputField _mpNameField;
        private TextMeshProUGUI _mpVpnAdaptersText;
        private TextMeshProUGUI _mpStatusText;
        private TextMeshProUGUI _mpRosterText;
        private UnityEngine.UI.Button _mpLaunchButton;
        private UnityEngine.UI.Button _mpReadyButton;
        private UnityEngine.UI.Button _mpDisconnectButton;

        // Halo: Reach left-rail hover description
        private TextMeshProUGUI _reachTipTitle;
        private TextMeshProUGUI _reachTipBody;
        private bool _screenshotPending;
        private bool _screenshotWorldMode;
        private string _screenshotPath;
        private float _screenshotTimer;
        // Factions browser ref
        private TextMeshProUGUI _factionsListText;

        // Pass 2 HUD refs (Parts F1-F7)
        private TextMeshProUGUI _topResourceBarText;
        private GameObject _hamburgerMenuPanel;
        private GameObject _playersDetailPanel;
        private TextMeshProUGUI _playersDetailText;
        private RectTransform _readyStripRoot;
        private readonly List<GameObject> _readyStripItems = new List<GameObject>();
        private GameObject _hexInspectorPanel;
        private GameObject _unitDetailPanel;
        private GameObject _econDetailPanel;
        private TextMeshProUGUI _econDetailText;
        private TextMeshProUGUI _unitDetailStatsText;
        private TacticalMinimapController _minimapController;
        private RectTransform _boxSelectRect;
        private GameObject _markerTooltipPanel;
        private TextMeshProUGUI _markerTooltipText;
        private UnitSelectionController _selectionCtrl;

        // Walkthrough & Context Command Grid (Parts F1 & F4)
        private GameObject _contextGridRoot;
        private Transform _contextGridButtonsRoot;
        private TextMeshProUGUI _walkthroughPromptText;
        private UnityEngine.UI.Button _btnWalkNext;
        private UnityEngine.UI.Button _btnWalkHold;
        private UnityEngine.UI.Button _btnWalkSkip;
        private TextMeshProUGUI _walkNextLabel;

        private GameObject _reinforcePanel;
        private GameObject _scenarioPanel;
        private GameObject _buildPanel;
        private GameObject _combatLogPanel;
        private TextMeshProUGUI _combatLogText;
        private TextMeshProUGUI _prodFacilityLabel;
        private TextMeshProUGUI _buildFilterLabel;
        private Transform _prodListRoot;
        private Transform _buildListRoot;
        private int _selectedProdFacilityIdx;
        private int _selectedBuildGroupIdx;
        private int _selectedHqCornerIdx;
        private bool _wasBuiltForEngineer;
        private UnityEngine.UI.Button _btnSkipReplay;
        private string _stageMatchupBase = "";
        private GameObject _victoryOverlay;
        private TextMeshProUGUI _victoryTitleText;
        private TextMeshProUGUI _victoryBodyText;

        private static readonly BaseBuildingType[] ProductionFacilities =
        {
            BaseBuildingType.Barracks,
            BaseBuildingType.VehicleFactory,
            BaseBuildingType.Airfield,
            BaseBuildingType.Shipyard,
            BaseBuildingType.OrbitalBay,
            BaseBuildingType.LogisticsBay,
            BaseBuildingType.SupportBay
        };

        // Settings refs
        private TextMeshProUGUI _setDisplayVal;
        private TextMeshProUGUI _setResVal;
        private TextMeshProUGUI _setQualityVal;
        private TextMeshProUGUI _setVsyncVal;
        private TextMeshProUGUI _setFpsVal;
        private TextMeshProUGUI _setEdgeVal;
        private UnityEngine.UI.Slider _setMasterSlider;
        private UnityEngine.UI.Slider _setMusicSlider;
        private UnityEngine.UI.Slider _setSfxSlider;
        private UnityEngine.UI.Slider _setCamSlider;
        private TMP_InputField _setNameField;
        private TMP_InputField _setPortField;

        // Tabletop Staging HUD refs
        private TextMeshProUGUI _stageDisasterText;
        private GameObject _stageDisasterPanel;
        private TextMeshProUGUI _hexInspectorText;
        private UnityEngine.UI.Button _btnFogToggle;
        private UnityEngine.UI.Button[] _layerViewButtons = new UnityEngine.UI.Button[5];
        private GameObject _otsReticleRoot;
        private UnityEngine.UI.Image[] _otsReticleParts;
        private TextMeshProUGUI _otsReticleLabel;
        private UnityEngine.UI.Button _btnOtsGrenade;
        private GameObject _orbitalDeployPanel;
        private int _battleTurn = 1;
        // Simultaneous-turn HUD (READY button, redo banner)
        private UnityEngine.UI.Button _btnReady;
        private GameObject _redoPanel;
        private TextMeshProUGUI _redoText;
        private bool _pendingNetworkMatch;
        private SimultaneousTurnManager _turnsHooked;
        private int _commandPoints = 1;
        private TurnPhase _currentPhase = TurnPhase.Command;

        private void Awake()
        {
            GameSettings.Load();
            _backdrop = FindFirstObjectByType<WarTableBackdrop>();
            if (_backdrop == null)
                _backdrop = new GameObject("WarTableBackdrop").AddComponent<WarTableBackdrop>();

            _vpn = FindFirstObjectByType<VpnNetworkSession>();
            if (_vpn == null)
                _vpn = new GameObject("VpnNetworkSession").AddComponent<VpnNetworkSession>();

            _hexWorld = FindFirstObjectByType<InfiniteHexWorld>();
            if (_hexWorld == null)
                _hexWorld = new GameObject("InfiniteHexWorld").AddComponent<InfiniteHexWorld>();
            _hexWorld.OnHoveredTileChanged += HandleHoveredTileChanged;
            _hexWorld.OnTileClicked += HandleTileClicked;
            _hexWorld.OnCameraLayerChanged += UpdateLayerViewButtons;
            _hexWorld.OnUnitSelectionOrFeedbackChanged += UpdateUnitCommandCard;

            _selectionCtrl = _hexWorld.gameObject.GetComponent<UnitSelectionController>() ?? _hexWorld.gameObject.AddComponent<UnitSelectionController>();
            _selectionCtrl.Bind(_hexWorld, _backdrop);
            _selectionCtrl.OnWalkthroughAdvanceRequested += () => AdvanceWalkthrough(jumpCamera: true);
            _selectionCtrl.OnWalkthroughActionTaken += RefreshWalkthroughHud;

            _audio = FindFirstObjectByType<MenuAudioSynth>();
            if (_audio == null)
                _audio = new GameObject("MenuAudioSynth").AddComponent<MenuAudioSynth>();
            MenuUiKit.Audio = _audio;

            _music = FindFirstObjectByType<MenuMusicPlayer>();
            if (_music == null)
                _music = new GameObject("MenuMusicPlayer").AddComponent<MenuMusicPlayer>();

            _vpn.OnLobbyUpdated += RefreshMultiplayerUi;
            _vpn.OnMatchLaunched += HandleMultiplayerMatchLaunched;

            BuildAllUi();
            ShowScreen(MenuScreen.Main, instant: true);

            string[] args = Environment.GetCommandLineArgs();
            for (int i = 0; i < args.Length - 1; i++)
            {
                if (string.Equals(args[i], "--screenshot", StringComparison.OrdinalIgnoreCase))
                {
                    _screenshotPending = true;
                    _screenshotWorldMode = false;
                    _screenshotPath = args[i + 1];
                    _screenshotTimer = 1.6f;
                    break;
                }
                if (string.Equals(args[i], "--screenshot-world", StringComparison.OrdinalIgnoreCase))
                {
                    _screenshotPending = true;
                    _screenshotWorldMode = true;
                    _screenshotPath = args[i + 1];
                    _screenshotTimer = 1.8f;
                    WorldBiomePreset cliPreset = WorldBiomePreset.Balanced;
                    for (int j = 0; j < args.Length - 1; j++)
                    {
                        if (string.Equals(args[j], "--preset", StringComparison.OrdinalIgnoreCase))
                        {
                            string pv = args[j + 1].ToLowerInvariant();
                            if (pv == "desert") cliPreset = WorldBiomePreset.DesertCanyon;
                            else if (pv == "frozen") cliPreset = WorldBiomePreset.FrozenPeaks;
                            else if (pv == "volcano") cliPreset = WorldBiomePreset.VolcanicCaldera;
                        }
                    }
                    EnterTabletopStaging("SKIRMISH — INFINITE HEX FRONTIER", "VANGUARD COALITION  vs  OBSIDIAN DIRECTORATE  ·  1000 PTS", "REACH-2552", cliPreset);
                    // Optional --layer <underground|ground|air|orbital> for multi-stratum screenshot verification!
                    for (int j = 0; j < args.Length; j++)
                    {
                        if (j + 1 < args.Length && string.Equals(args[j], "--layer", StringComparison.OrdinalIgnoreCase))
                        {
                            string lv = args[j + 1].ToLowerInvariant();
                            BattlefieldCameraLayer cl = lv == "underground" ? BattlefieldCameraLayer.Underground
                                : (lv == "air" ? BattlefieldCameraLayer.Air
                                : (lv == "orbital" ? BattlefieldCameraLayer.Orbital
                                : (lv == "thirdperson" ? BattlefieldCameraLayer.ThirdPerson : BattlefieldCameraLayer.Ground)));
                            _hexWorld?.SetCameraLayer(cl);
                            if (cl != BattlefieldCameraLayer.ThirdPerson)
                                _backdrop?.SetBattleCameraLayer(cl, instant: true);
                            UpdateLayerViewButtons(cl);
                        }
                        if (string.Equals(args[j], "--grenade", StringComparison.OrdinalIgnoreCase))
                        {
                            _hexWorld?.OtsAim?.SetWeaponMode(OtsWeaponMode.Grenade);
                        }
                        if (string.Equals(args[j], "--disaster", StringComparison.OrdinalIgnoreCase))
                        {
                            _hexWorld?.Disasters?.SpawnTurnBasedDisaster(NaturalDisasterType.Tornado, Vector3.zero, _hexWorld);
                            UpdateWeatherAndFogHud();
                        }
                        if (string.Equals(args[j], "--advance-turn", StringComparison.OrdinalIgnoreCase))
                        {
                            EndFullBattleTurn();
                        }
                        if (string.Equals(args[j], "--reinforce", StringComparison.OrdinalIgnoreCase))
                        {
                            _hexWorld?.Turns?.TryPickStart(new Vector2Int(0, 0));
                            if (_reinforcePanel != null) _reinforcePanel.SetActive(true);
                            RefreshMatchEconomyAndVictoryHud();
                            // Re-apply active camera layer (e.g. ThirdPerson) now that units have deployed!
                            if (_hexWorld != null && _hexWorld.ActiveCameraLayer == BattlefieldCameraLayer.ThirdPerson)
                                _hexWorld.SetCameraLayer(BattlefieldCameraLayer.ThirdPerson);
                        }
                    }
                    break;
                }
            }
        }

        private void OnDestroy()
        {
            if (_vpn != null)
            {
                _vpn.OnLobbyUpdated -= RefreshMultiplayerUi;
                _vpn.OnMatchLaunched -= HandleMultiplayerMatchLaunched;
            }
            if (_hexWorld != null)
            {
                _hexWorld.OnHoveredTileChanged -= HandleHoveredTileChanged;
                _hexWorld.OnTileClicked -= HandleTileClicked;
                _hexWorld.OnCameraLayerChanged -= UpdateLayerViewButtons;
                _hexWorld.OnUnitSelectionOrFeedbackChanged -= UpdateUnitCommandCard;
            }
        }

        private void Update()
        {
            if (_screenshotPending)
            {
                _screenshotTimer -= Time.unscaledDeltaTime;
                if (_screenshotTimer <= 0f)
                {
                    _screenshotPending = false;
                    StartCoroutine(CaptureScreenshotAndQuit(_screenshotPath));
                }
            }

            if (ActiveScreen == MenuScreen.TabletopStaging && _stageDisasterPanel != null)
            {
                NaturalDisasterSystem dSys = _hexWorld != null && _hexWorld.Disasters != null ? _hexWorld.Disasters : NaturalDisasterSystem.Instance;
                string msg = dSys != null ? dSys.ActiveDisasterBanner : "";
                bool show = !string.IsNullOrEmpty(msg);
                if (_stageDisasterPanel.activeSelf != show) _stageDisasterPanel.SetActive(show);
                if (show && _stageDisasterText != null) _stageDisasterText.text = "DISASTER ALERT: " + msg;
            }

            if (ActiveScreen == MenuScreen.TabletopStaging && _otsReticleRoot != null && _otsReticleRoot.activeSelf)
                UpdateOtsReticleHud();

            if (ActiveScreen == MenuScreen.TabletopStaging)
            {
                RefreshMatchEconomyAndVictoryHud();
                RefreshOrderMarkerTooltip();
                RefreshWalkthroughPulse();
            }

            if (_selectionCtrl != null)
                _selectionCtrl.IsHandlingBattleInput = ActiveScreen == MenuScreen.TabletopStaging && !IsPaused;

            Keyboard kb = Keyboard.current;
            if (kb != null)
            {
                bool typingInInput = EventSystem.current?.currentSelectedGameObject?.GetComponent<TMP_InputField>() != null;
                if (kb.escapeKey.wasPressedThisFrame)
                    HandleEscapeKey();
                else if (ActiveScreen == MenuScreen.TabletopStaging && !IsPaused && !typingInInput)
                {
                    if (kb.f1Key.wasPressedThisFrame) SwitchBattleCameraLayer(BattlefieldCameraLayer.Underground);
                    else if (kb.f2Key.wasPressedThisFrame) SwitchBattleCameraLayer(BattlefieldCameraLayer.Ground);
                    else if (kb.f3Key.wasPressedThisFrame) SwitchBattleCameraLayer(BattlefieldCameraLayer.Air);
                    else if (kb.f4Key.wasPressedThisFrame) SwitchBattleCameraLayer(BattlefieldCameraLayer.Orbital);
                    else if (kb.f5Key.wasPressedThisFrame) SwitchBattleCameraLayer(BattlefieldCameraLayer.ThirdPerson);
                    else if (kb.iKey.wasPressedThisFrame) ToggleDetailPanel(_hexInspectorPanel);
                    else if (kb.uKey.wasPressedThisFrame) ToggleDetailPanel(_unitDetailPanel);
                    else if (kb.eKey.wasPressedThisFrame) ToggleDetailPanel(_econDetailPanel);
                    else if (kb.pKey.wasPressedThisFrame) { if (_reinforcePanel != null) { bool o = !_reinforcePanel.activeSelf; _reinforcePanel.SetActive(o); if (o) RefreshProductionDrawer(); } }
                    else if (kb.lKey.wasPressedThisFrame) ToggleDetailPanel(_combatLogPanel);
                    else if (kb.f10Key.wasPressedThisFrame) ToggleScenarioDrawer();
                }
            }
        }

        private System.Collections.IEnumerator CaptureScreenshotAndQuit(string outputPath)
        {
            yield return new WaitForEndOfFrame();
            try
            {
                string dir = Path.GetDirectoryName(outputPath);
                if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
                Texture2D tex = ScreenCapture.CaptureScreenshotAsTexture();
                File.WriteAllBytes(outputPath, tex.EncodeToPNG());
                Destroy(tex);
            }
            catch (Exception ex)
            {
                UnityEngine.Debug.LogError("[MainMenuController] Screenshot capture failed: " + ex);
            }
            Application.Quit();
        }

        private void HandleEscapeKey()
        {
            if (ActiveScreen == MenuScreen.Settings)
            {
                CloseSettings();
                return;
            }

            if (ActiveScreen == MenuScreen.TabletopStaging)
            {
                // ESC first backs out of BUILD placement / the build drawer / pinned hex inspector, then opens pause menu.
                if (!IsPaused && _hexWorld != null && _hexWorld.PendingBuild != BaseBuildingType.None) { _hexWorld.CancelBuildPlacement(); return; }
                if (!IsPaused && _buildPanel != null && _buildPanel.activeSelf) { _buildPanel.SetActive(false); return; }
                if (!IsPaused && _hexInspectorPanel != null && _hexInspectorPanel.activeSelf) { _hexInspectorPanel.SetActive(false); _hexWorld?.ClearSelectedTile(); return; }
                TogglePause(!IsPaused);
                return;
            }

            if (ActiveScreen != MenuScreen.Main)
            {
                _audio?.PlayBack();
                ShowScreen(MenuScreen.Main);
            }
        }

        private void BuildAllUi()
        {
            _canvas = MenuUiKit.CreateRootCanvas("FactionCommandUI");

            _pages[MenuScreen.Main] = BuildCentralMainMenu(_canvas.transform);
            _pages[MenuScreen.Campaign] = BuildCampaignScreen(_canvas.transform);
            _pages[MenuScreen.Multiplayer] = BuildMultiplayerScreen(_canvas.transform);
            _pages[MenuScreen.Skirmish] = BuildSkirmishScreen(_canvas.transform);
            _pages[MenuScreen.Factions] = BuildFactionsScreen(_canvas.transform);
            _pages[MenuScreen.Settings] = BuildSettingsScreen(_canvas.transform);
            _pages[MenuScreen.TabletopStaging] = BuildTabletopStagingHud(_canvas.transform);

            _pauseOverlay = BuildPauseOverlay(_canvas.transform);
            _pauseOverlay.SetActive(false);
        }

        // ==================================================================== HALO: REACH LEFT-RAIL MAIN MENU
        private MenuUiKit.MenuPageAnimator BuildCentralMainMenu(Transform parent)
        {
            RectTransform root = MenuUiKit.CreateRect("ReachMainMenu", parent);
            MenuUiKit.StretchFill(root);

            // Sleek Halo: Reach left vertical smoked-glass rail (leaves the entire right 74% open for the 3D vista!)
            UnityEngine.UI.Image rail = MenuUiKit.CreatePanel("ReachLeftRail", root, FactionCommandPalette.ReachRailBg);
            rail.rectTransform.anchorMin = new Vector2(0f, 0f);
            rail.rectTransform.anchorMax = new Vector2(0f, 1f);
            rail.rectTransform.pivot = new Vector2(0f, 0.5f);
            rail.rectTransform.sizeDelta = new Vector2(490f, 0f);

            // Crisp vertical Halo: Reach right-edge divider line
            UnityEngine.UI.Image rightEdge = MenuUiKit.CreatePanel("RailRightDivider", rail.transform, FactionCommandPalette.WithAlpha(FactionCommandPalette.HaloBlue, 0.52f));
            rightEdge.rectTransform.anchorMin = new Vector2(1f, 0f);
            rightEdge.rectTransform.anchorMax = new Vector2(1f, 1f);
            rightEdge.rectTransform.pivot = new Vector2(1f, 0.5f);
            rightEdge.rectTransform.sizeDelta = new Vector2(2f, 0f);

            // Inner vertical layout inside the left rail
            RectTransform stack = MenuUiKit.CreateRect("ReachStack", rail.transform);
            MenuUiKit.StretchFill(stack, 0f, 28f, 4f, 44f);
            UnityEngine.UI.VerticalLayoutGroup vlg = stack.gameObject.AddComponent<UnityEngine.UI.VerticalLayoutGroup>();
            vlg.spacing = 6f;
            vlg.childAlignment = TextAnchor.UpperLeft;
            vlg.childControlWidth = true;
            vlg.childControlHeight = true;
            vlg.childForceExpandWidth = true;
            vlg.childForceExpandHeight = false;

            // Top-left wordmark block
            RectTransform headerBox = MenuUiKit.CreateRect("TitleBlock", stack);
            headerBox.gameObject.AddComponent<UnityEngine.UI.LayoutElement>().preferredHeight = 132f;
            UnityEngine.UI.VerticalLayoutGroup hVlg = headerBox.gameObject.AddComponent<UnityEngine.UI.VerticalLayoutGroup>();
            hVlg.padding = new RectOffset(28, 24, 0, 8);
            hVlg.spacing = 4f;
            hVlg.childControlWidth = true;
            hVlg.childControlHeight = true;
            hVlg.childForceExpandHeight = false;

            TextMeshProUGUI kicker = MenuUiKit.CreateText("Kicker", headerBox, "ORBITAL TABLETOP WARGAME", 12f, FactionCommandPalette.HaloBlue, FontStyles.Bold);
            kicker.characterSpacing = 6f;
            kicker.gameObject.AddComponent<UnityEngine.UI.LayoutElement>().preferredHeight = 20f;

            TextMeshProUGUI titleTop = MenuUiKit.CreateText("TitleTop", headerBox, "FACTION", 42f, FactionCommandPalette.IvoryLight, FontStyles.Bold);
            titleTop.characterSpacing = 7f;
            titleTop.gameObject.AddComponent<UnityEngine.UI.LayoutElement>().preferredHeight = 44f;

            TextMeshProUGUI titleSub = MenuUiKit.CreateText("TitleSub", headerBox, "COMMAND", 32f, FactionCommandPalette.BrassGold, FontStyles.Bold);
            titleSub.characterSpacing = 8f;
            titleSub.gameObject.AddComponent<UnityEngine.UI.LayoutElement>().preferredHeight = 36f;

            UnityEngine.UI.Image ruleTop = MenuUiKit.CreatePanel("HeaderRule", headerBox, FactionCommandPalette.WithAlpha(FactionCommandPalette.BrassGold, 0.75f));
            ruleTop.gameObject.AddComponent<UnityEngine.UI.LayoutElement>().preferredHeight = 2f;

            RectTransform topGap = MenuUiKit.CreateRect("TopGap", stack);
            topGap.gameObject.AddComponent<UnityEngine.UI.LayoutElement>().preferredHeight = 18f;

            // EXACT HALO: REACH LEFT-RAIL ORDER PER USER MARKUP:
            // CAMPAIGN -> MULTIPLAYER -> SKIRMISH -> SETTINGS -> [divider] -> CUSTOM FACTIONS -> QUIT
            MenuUiKit.CreateReachMenuItem("ItemCampaign", stack, "CAMPAIGN",
                () => { RefreshCampaignPreview(); ShowScreen(MenuScreen.Campaign); },
                () => SetReachTip("CAMPAIGN OPERATIONS", "Deploy your chosen faction across five escalating narrative war-table missions."));

            MenuUiKit.CreateReachMenuItem("ItemMultiplayer", stack, "MULTIPLAYER",
                () => { _vpn.RefreshAdapters(); RefreshMultiplayerUi(); ShowScreen(MenuScreen.Multiplayer); },
                () => SetReachTip("HAMACHI / RADMIN VPN MULTIPLAYER", "Host or join direct TCP/IP tabletop battles over Radmin VPN (26.x.x.x), Hamachi (25.x.x.x), or LAN."));

            MenuUiKit.CreateReachMenuItem("ItemSkirmish", stack, "SKIRMISH",
                () => { RefreshSkirmishPreview(); ShowScreen(MenuScreen.Skirmish); },
                () => SetReachTip("SKIRMISH BATTLE", "Configure custom faction vs. faction matchups, army point limits (500-2000 PTS), and battlefield tables."));

            MenuUiKit.CreateReachMenuItem("ItemSettings", stack, "SETTINGS",
                () => OpenSettings(MenuScreen.Main),
                () => SetReachTip("SETTINGS & CONTROLS", "Adjust windowed/fullscreen display, resolution, graphics quality, audio levels, and default VPN port."));

            // Subtle Reach horizontal divider before utility items
            RectTransform sepWrap = MenuUiKit.CreateRect("SeparatorWrap", stack);
            sepWrap.gameObject.AddComponent<UnityEngine.UI.LayoutElement>().preferredHeight = 22f;
            UnityEngine.UI.Image sepLine = MenuUiKit.CreatePanel("SepLine", sepWrap, FactionCommandPalette.WithAlpha(FactionCommandPalette.HaloBlue, 0.30f));
            sepLine.rectTransform.anchorMin = new Vector2(0f, 0.5f);
            sepLine.rectTransform.anchorMax = new Vector2(1f, 0.5f);
            sepLine.rectTransform.offsetMin = new Vector2(26f, -0.5f);
            sepLine.rectTransform.offsetMax = new Vector2(-26f, 0.5f);

            MenuUiKit.CreateReachMenuItem("ItemCustomFactions", stack, "CUSTOM FACTIONS",
                () => { RefreshFactionsText(); ShowScreen(MenuScreen.Factions); },
                () => SetReachTip("CUSTOM FACTION PACKS", $"Browse {FactionLoader.GetAll().Count} loaded faction(s) and drop your own .glb + faction.json armies into your local Factions folder."),
                height: 50f, fontSize: 22f);

            MenuUiKit.CreateReachMenuItem("ItemQuit", stack, "QUIT",
                QuitGame,
                () => SetReachTip("EXIT TO DESKTOP", "Close FactionCommand and shut down any active local VPN lobby."),
                height: 46f, fontSize: 20f, muted: true);

            // Flexible spacer pushes the Reach live tooltip & telemetry cleanly to the bottom of the left rail
            RectTransform flex = MenuUiKit.CreateRect("FlexSpacer", stack);
            flex.gameObject.AddComponent<UnityEngine.UI.LayoutElement>().flexibleHeight = 1f;

            // Live Halo: Reach hover briefing card at bottom of left rail
            RectTransform tipWrap = MenuUiKit.CreateRect("TipWrap", stack);
            tipWrap.gameObject.AddComponent<UnityEngine.UI.LayoutElement>().preferredHeight = 148f;
            UnityEngine.UI.Image tipCard = MenuUiKit.CreatePanel("ReachTipCard", tipWrap, FactionCommandPalette.WithAlpha(FactionCommandPalette.CommandSteel, 0.55f), FactionCommandPalette.WithAlpha(FactionCommandPalette.HaloBlue, 0.25f), 1f);
            MenuUiKit.StretchFill(tipCard.rectTransform, 24f, 6f, 24f, 6f);

            UnityEngine.UI.VerticalLayoutGroup tipVlg = tipCard.gameObject.AddComponent<UnityEngine.UI.VerticalLayoutGroup>();
            tipVlg.padding = new RectOffset(16, 16, 12, 12);
            tipVlg.spacing = 6f;
            tipVlg.childControlWidth = true;
            tipVlg.childControlHeight = true;
            tipVlg.childForceExpandHeight = false;

            _reachTipTitle = MenuUiKit.CreateText("TipTitle", tipCard.transform, "CAMPAIGN OPERATIONS", 13f, FactionCommandPalette.HaloIce, FontStyles.Bold);
            _reachTipTitle.characterSpacing = 3f;
            _reachTipTitle.gameObject.AddComponent<UnityEngine.UI.LayoutElement>().preferredHeight = 20f;

            _reachTipBody = MenuUiKit.CreateText("TipBody", tipCard.transform, "Deploy your chosen faction across five escalating narrative war-table missions.", 13f, FactionCommandPalette.MutedAsh);
            _reachTipBody.gameObject.AddComponent<UnityEngine.UI.LayoutElement>().preferredHeight = 62f;

            TextMeshProUGUI telemetry = MenuUiKit.CreateText("Telemetry", tipCard.transform,
                $"v{Application.version}  ·  FACTIONS: {FactionLoader.GetAll().Count}  ·  IP: {_vpn.PrimaryHostAddress()}",
                11f, FactionCommandPalette.ConfirmEmerald, FontStyles.Bold);
            telemetry.gameObject.AddComponent<UnityEngine.UI.LayoutElement>().preferredHeight = 18f;

            return root.gameObject.AddComponent<MenuUiKit.MenuPageAnimator>();
        }

        private void SetReachTip(string title, string body)
        {
            if (_reachTipTitle != null) _reachTipTitle.text = title;
            if (_reachTipBody != null) _reachTipBody.text = body;
        }

        // ==================================================================== CAMPAIGN (MISSIONS + FACTION)
        private MenuUiKit.MenuPageAnimator BuildCampaignScreen(Transform parent)
        {
            RectTransform card = CreateSubMenuCard("CampaignScreen", parent, "CAMPAIGN OPERATIONS",
                "Select a theater mission, choose your faction, and deploy to the orbital war table.", 980f, 760f);

            MenuUiKit.CreateSettingCycler(card, "SELECT MISSION",
                () => $"{CampaignMissions[_campaignMissionIndex].Code} — {CampaignMissions[_campaignMissionIndex].Title}",
                d =>
                {
                    _campaignMissionIndex = Wrap(_campaignMissionIndex + d, CampaignMissions.Length);
                    RefreshCampaignPreview();
                });

            MenuUiKit.CreateSettingCycler(card, "COMMAND FACTION",
                () => GetFactionName(_campaignFactionIndex),
                d =>
                {
                    _campaignFactionIndex = Wrap(_campaignFactionIndex + d, Math.Max(1, FactionLoader.GetAll().Count));
                    RefreshCampaignPreview();
                });

            MenuUiKit.CreateSettingCycler(card, "DIFFICULTY",
                () => Difficulties[_campaignDiffIndex],
                d => _campaignDiffIndex = Wrap(_campaignDiffIndex + d, Difficulties.Length));

            // Mission Briefing Dossier Box
            UnityEngine.UI.Image dossier = MenuUiKit.CreatePanel("MissionDossier", card, FactionCommandPalette.WithAlpha(FactionCommandPalette.CosmicAbyss, 0.74f), FactionCommandPalette.UiBorderTeal, 1f);
            dossier.gameObject.AddComponent<UnityEngine.UI.LayoutElement>().preferredHeight = 190f;
            _campaignBriefingText = MenuUiKit.CreateText("BriefingText", dossier.transform, "", 16f, FactionCommandPalette.IvoryLight, FontStyles.Normal, TextAlignmentOptions.TopLeft);
            MenuUiKit.StretchFill(_campaignBriefingText.rectTransform, 20f, 16f, 20f, 16f);

            // Faction Army Rule Box
            UnityEngine.UI.Image facBox = MenuUiKit.CreatePanel("FactionRuleBox", card, FactionCommandPalette.WithAlpha(FactionCommandPalette.CommandSteel, 0.72f), FactionCommandPalette.UiBorderBrass, 1f);
            facBox.gameObject.AddComponent<UnityEngine.UI.LayoutElement>().preferredHeight = 100f;
            _campaignFactionRuleText = MenuUiKit.CreateText("FactionRuleText", facBox.transform, "", 15f, FactionCommandPalette.HaloIce, FontStyles.Normal, TextAlignmentOptions.TopLeft);
            MenuUiKit.StretchFill(_campaignFactionRuleText.rectTransform, 20f, 14f, 20f, 14f);

            CreateActionRow(card, "DEPLOY MISSION", () =>
            {
                MissionInfo m = CampaignMissions[_campaignMissionIndex];
                EnterTabletopStaging($"CAMPAIGN {m.Code} — {m.Title}",
                    $"{GetFactionName(_campaignFactionIndex)}  vs  AI ({Difficulties[_campaignDiffIndex]})  ·  {m.Points} PTS",
                    $"CAMPAIGN-{m.Code}", (WorldBiomePreset)(_campaignMissionIndex % HexMath.PresetNames.Length));
            }, () => ShowScreen(MenuScreen.Main));

            RefreshCampaignPreview();
            return card.parent.gameObject.AddComponent<MenuUiKit.MenuPageAnimator>();
        }

        private void RefreshCampaignPreview()
        {
            MissionInfo m = CampaignMissions[_campaignMissionIndex];
            if (_campaignBriefingText != null)
            {
                _campaignBriefingText.text =
                    $"OPERATION: {m.Code} — {m.Title}   ({m.Points} PTS)\n\n" +
                    $"{m.Briefing}\n\n" +
                    $"PRIMARY OBJECTIVE: {m.Objective}";
            }
            if (_campaignFactionRuleText != null)
            {
                FactionDefinition fac = GetFaction(_campaignFactionIndex);
                int units = fac.units != null ? fac.units.Count : 0;
                _campaignFactionRuleText.text =
                    $"FACTION: {fac.name.ToUpperInvariant()}  ({units} unit datasheet(s))\n" +
                    $"ARMY RULE — {fac.armyRuleName}: {fac.armyRuleDescription}";
            }
        }

        // ==================================================================== SKIRMISH (FACTION SELECT + INFINITE SEED)
        private MenuUiKit.MenuPageAnimator BuildSkirmishScreen(Transform parent)
        {
            RectTransform card = CreateSubMenuCard("SkirmishScreen", parent, "SKIRMISH — INFINITE HEX WORLD",
                "Enter any Minecraft-style seed to generate an infinite Heroscape-style 3D hex battlefield.", 1000f, 890f);

            MenuUiKit.CreateSettingCycler(card, "YOUR FACTION",
                () => GetFactionName(_skirmishPlayerFactionIndex),
                d =>
                {
                    _skirmishPlayerFactionIndex = Wrap(_skirmishPlayerFactionIndex + d, Math.Max(1, FactionLoader.GetAll().Count));
                    RefreshSkirmishPreview();
                });

            MenuUiKit.CreateSettingCycler(card, "OPPONENT FACTION (AI)",
                () => GetFactionName(_skirmishAiFactionIndex),
                d =>
                {
                    _skirmishAiFactionIndex = Wrap(_skirmishAiFactionIndex + d, Math.Max(1, FactionLoader.GetAll().Count));
                    RefreshSkirmishPreview();
                });

            MenuUiKit.CreateSettingCycler(card, "ARMY POINTS LIMIT",
                () => PointLimits[_skirmishPointsIndex] + " PTS",
                d => _skirmishPointsIndex = Wrap(_skirmishPointsIndex + d, PointLimits.Length));

            MenuUiKit.CreateSettingCycler(card, "WORLD BIOME PRESET",
                () => HexMath.PresetNames[_skirmishPresetIndex],
                d => _skirmishPresetIndex = Wrap(_skirmishPresetIndex + d, HexMath.PresetNames.Length));

            MenuUiKit.CreateSettingCycler(card, "MAP SIZE (FIXED WALLED BORDER)",
                () => GameSettings.MapSizeNames[GameSettings.MapSizeIndex],
                d =>
                {
                    GameSettings.MapSizeIndex = Wrap(GameSettings.MapSizeIndex + d, GameSettings.MapSizeNames.Length);
                    GameSettings.Save();
                });

            // World Seed row with automatic fresh random seed per match + optional manual override
            RectTransform seedRow = CreateRow(card, 46f, 10f);
            _skirmishSeedField = MenuUiKit.CreateInputField(seedRow, "MATCH SEED (RANDOMIZED PER MATCH)", _worldSeedText, "Leave default or type custom seed...", val =>
            {
                _userEditedSeed = true;
                _worldSeedText = string.IsNullOrWhiteSpace(val) ? HexMath.GenerateRandomSeedWord() : val.Trim();
            });
            _skirmishSeedField.transform.parent.gameObject.GetComponent<UnityEngine.UI.LayoutElement>().flexibleWidth = 1f;

            UnityEngine.UI.Button randBtn = MenuUiKit.CreateButton("RandomSeedBtn", seedRow, "RANDOM SEED", () =>
            {
                _worldSeedText = HexMath.GenerateRandomSeedWord();
                if (_skirmishSeedField != null) _skirmishSeedField.text = _worldSeedText;
            }, primary: false, height: 44f, fontSize: 14f);
            randBtn.GetComponent<UnityEngine.UI.LayoutElement>().preferredWidth = 175f;

            MenuUiKit.CreateSettingCycler(card, "COMBAT RESOLUTION",
                () => GameSettings.CombatRulesNames[GameSettings.CombatRulesMode],
                d =>
                {
                    GameSettings.CombatRulesMode = Wrap(GameSettings.CombatRulesMode + d, GameSettings.CombatRulesNames.Length);
                    GameSettings.Save();
                });

            MenuUiKit.CreateSettingCycler(card, "PLANNING TURN TIMER",
                () => GameSettings.PlanningTimerSeconds <= 0 ? "OFF (UNLIMITED)" : $"{GameSettings.PlanningTimerSeconds} SECONDS",
                d =>
                {
                    GameSettings.PlanningTimerIndex = Wrap(GameSettings.PlanningTimerIndex + d, GameSettings.PlanningTimerOptions.Length);
                    GameSettings.Save();
                });

            MenuUiKit.CreateSettingCycler(card, "STARTING INFANTRY (2)",
                () => GameSettings.StartWithBasicInfantry ? "ON (HQ + BUILDER + 2 RIFLEMEN)" : "OFF (HQ + BUILDER ONLY)",
                d =>
                {
                    GameSettings.StartWithBasicInfantry = !GameSettings.StartWithBasicInfantry;
                    GameSettings.Save();
                });

            UnityEngine.UI.Image previewBox = MenuUiKit.CreatePanel("SkirmishFactionPreview", card, FactionCommandPalette.WithAlpha(FactionCommandPalette.CosmicAbyss, 0.74f), FactionCommandPalette.UiBorderTeal, 1f);
            previewBox.gameObject.AddComponent<UnityEngine.UI.LayoutElement>().preferredHeight = 112f;
            _skirmishPreviewText = MenuUiKit.CreateText("SkirmishPreviewText", previewBox.transform, "", 14f, FactionCommandPalette.IvoryLight, FontStyles.Normal, TextAlignmentOptions.TopLeft);
            MenuUiKit.StretchFill(_skirmishPreviewText.rectTransform, 18f, 10f, 18f, 10f);

            RectTransform row = CreateRow(card, 54f, 12f);
            UnityEngine.UI.Button go = MenuUiKit.CreateButton("StartSkirmishBtn", row, "DEPLOY TO WALLED MAP", () =>
            {
                string seed = _userEditedSeed && _skirmishSeedField != null && !string.IsNullOrWhiteSpace(_skirmishSeedField.text)
                    ? _skirmishSeedField.text.Trim()
                    : HexMath.GenerateRandomSeedWord();
                _worldSeedText = seed;
                _userEditedSeed = false;
                if (_skirmishSeedField != null) _skirmishSeedField.text = seed;
                if (_hexWorld != null)
                {
                    _hexWorld.MatchPointsBudget = PointLimits[_skirmishPointsIndex];
                    _hexWorld.PlayerFactionName = GetFactionName(_skirmishPlayerFactionIndex);
                    _hexWorld.EnemyFactionName = GetFactionName(_skirmishAiFactionIndex);
                }
                EnterTabletopStaging($"SKIRMISH — {HexMath.PresetNames[_skirmishPresetIndex]}",
                    $"{GetFactionName(_skirmishPlayerFactionIndex)}  vs  {GetFactionName(_skirmishAiFactionIndex)}  ·  {PointLimits[_skirmishPointsIndex]} PTS",
                    seed, (WorldBiomePreset)_skirmishPresetIndex);
            }, primary: true, height: 50f, fontSize: 18f);
            go.GetComponent<UnityEngine.UI.LayoutElement>().flexibleWidth = 1f;

            UnityEngine.UI.Button packsBtn = MenuUiKit.CreateButton("SkirmishFactionsBtn", row, "MANAGE FACTIONS", () =>
            {
                RefreshFactionsText();
                ShowScreen(MenuScreen.Factions);
            }, primary: false, height: 50f, fontSize: 15f);
            packsBtn.GetComponent<UnityEngine.UI.LayoutElement>().preferredWidth = 220f;

            UnityEngine.UI.Button back = MenuUiKit.CreateButton("BackSkirmishBtn", row, "BACK", () => ShowScreen(MenuScreen.Main), primary: false, height: 50f, fontSize: 16f, isBack: true);
            back.GetComponent<UnityEngine.UI.LayoutElement>().preferredWidth = 140f;

            RefreshSkirmishPreview();
            return card.parent.gameObject.AddComponent<MenuUiKit.MenuPageAnimator>();
        }

        private void RefreshSkirmishPreview()
        {
            if (_skirmishPreviewText == null) return;
            FactionDefinition p = GetFaction(_skirmishPlayerFactionIndex);
            FactionDefinition a = GetFaction(_skirmishAiFactionIndex);
            _skirmishPreviewText.text =
                $"PLAYER ARMY — {p.name.ToUpperInvariant()} ({(p.units != null ? p.units.Count : 0)} datasheets)\n" +
                $"   Rule: {p.armyRuleName} — {p.armyRuleDescription}\n\n" +
                $"OPPONENT ARMY — {a.name.ToUpperInvariant()} ({(a.units != null ? a.units.Count : 0)} datasheets)\n" +
                $"   Rule: {a.armyRuleName} — {a.armyRuleDescription}";
        }

        // ==================================================================== MULTIPLAYER (HAMACHI / RADMIN VPN)
        private MenuUiKit.MenuPageAnimator BuildMultiplayerScreen(Transform parent)
        {
            RectTransform card = CreateSubMenuCard("MultiplayerScreen", parent, "MULTIPLAYER — HAMACHI / RADMIN VPN",
                "Direct TCP/IP hosting with zero cloud servers. Connect over Radmin VPN (26.x.x.x), Hamachi (25.x.x.x), or LAN.", 1220f, 880f);

            UnityEngine.UI.Image vpnBox = MenuUiKit.CreatePanel("VpnBox", card, FactionCommandPalette.WithAlpha(FactionCommandPalette.CommandSteel, 0.9f), FactionCommandPalette.UiBorderTeal, 1f);
            vpnBox.gameObject.AddComponent<UnityEngine.UI.LayoutElement>().preferredHeight = 54f;
            UnityEngine.UI.HorizontalLayoutGroup vpnHlg = vpnBox.gameObject.AddComponent<UnityEngine.UI.HorizontalLayoutGroup>();
            vpnHlg.padding = new RectOffset(16, 12, 8, 8);
            vpnHlg.spacing = 12f;
            vpnHlg.childControlWidth = true;
            vpnHlg.childControlHeight = true;
            vpnHlg.childForceExpandWidth = false;

            _mpVpnAdaptersText = MenuUiKit.CreateText("VpnText", vpnBox.transform, "DETECTED IPS: SCANNING...", 15f, FactionCommandPalette.ConfirmEmerald, FontStyles.Bold);
            _mpVpnAdaptersText.gameObject.AddComponent<UnityEngine.UI.LayoutElement>().flexibleWidth = 1f;

            UnityEngine.UI.Button copyBtn = MenuUiKit.CreateButton("CopyIpBtn", vpnBox.transform, "COPY PRIMARY IP", () =>
            {
                GUIUtility.systemCopyBuffer = _vpn.PrimaryHostAddress();
                if (_mpStatusText != null) _mpStatusText.text = $"COPIED {_vpn.PrimaryHostAddress()} TO CLIPBOARD";
            }, primary: false, height: 36f, fontSize: 13f);
            copyBtn.GetComponent<UnityEngine.UI.LayoutElement>().preferredWidth = 175f;

            UnityEngine.UI.Button rescanBtn = MenuUiKit.CreateButton("RescanBtn", vpnBox.transform, "RESCAN", () =>
            {
                _vpn.RefreshAdapters();
                RefreshMultiplayerUi();
            }, primary: false, height: 36f, fontSize: 13f);
            rescanBtn.GetComponent<UnityEngine.UI.LayoutElement>().preferredWidth = 105f;

            _mpNameField = MenuUiKit.CreateInputField(card, "COMMANDER NAME", GameSettings.CommanderName, "Enter commander callsign...", val =>
            {
                GameSettings.CommanderName = string.IsNullOrWhiteSpace(val) ? "Commander" : val.Trim();
                GameSettings.Save();
                PushLocalMpUpdate();
            });

            MenuUiKit.CreateSettingCycler(card, "YOUR FACTION",
                () => GetFactionName(_mpFactionIndex),
                d =>
                {
                    _mpFactionIndex = Wrap(_mpFactionIndex + d, Math.Max(1, FactionLoader.GetAll().Count));
                    PushLocalMpUpdate();
                });

            RectTransform cols = CreateRow(card, 298f, 18f);

            UnityEngine.UI.Image hostCol = MenuUiKit.CreatePanel("HostColumn", cols, FactionCommandPalette.WithAlpha(FactionCommandPalette.CommandSteel, 0.72f), FactionCommandPalette.UiBorderBrass, 1f);
            hostCol.gameObject.AddComponent<UnityEngine.UI.LayoutElement>().flexibleWidth = 1f;
            UnityEngine.UI.VerticalLayoutGroup hostVlg = hostCol.gameObject.AddComponent<UnityEngine.UI.VerticalLayoutGroup>();
            hostVlg.padding = new RectOffset(18, 18, 14, 14);
            hostVlg.spacing = 10f;
            hostVlg.childControlWidth = true;
            hostVlg.childControlHeight = true;
            hostVlg.childForceExpandHeight = false;

            TextMeshProUGUI hostHdr = MenuUiKit.CreateText("HostTitle", hostCol.transform, "HOST VPN / LAN MATCH", 17f, FactionCommandPalette.BrassBright, FontStyles.Bold);
            hostHdr.gameObject.AddComponent<UnityEngine.UI.LayoutElement>().preferredHeight = 26f;

            _mpPortField = MenuUiKit.CreateInputField(hostCol.transform, "TCP PORT", GameSettings.DefaultMultiplayerPort.ToString(), "7777", val =>
            {
                if (int.TryParse(val, out int p))
                {
                    GameSettings.DefaultMultiplayerPort = Mathf.Clamp(p, 1024, 65535);
                    GameSettings.Save();
                }
            });

            MenuUiKit.CreateSettingCycler(hostCol.transform, "ARMY POINTS",
                () => PointLimits[_mpPointsIndex] + " PTS",
                d =>
                {
                    _mpPointsIndex = Wrap(_mpPointsIndex + d, PointLimits.Length);
                    _vpn.PointsLimit = PointLimits[_mpPointsIndex];
                });

            MenuUiKit.CreateSettingCycler(hostCol.transform, "MAX PLAYERS",
                () => _mpMaxPlayers + " PLAYERS",
                d =>
                {
                    _mpMaxPlayers = _mpMaxPlayers == 2 ? 4 : 2;
                    _vpn.MaxPlayers = _mpMaxPlayers;
                });

            _mpSeedField = MenuUiKit.CreateInputField(hostCol.transform, "WORLD SEED", _worldSeedText, "REACH-2552", val =>
            {
                _worldSeedText = string.IsNullOrWhiteSpace(val) ? HexMath.GenerateRandomSeedWord() : val.Trim();
                _vpn.WorldSeed = _worldSeedText;
            });

            MenuUiKit.CreateButton("BtnStartHost", hostCol.transform, "START HOSTING", () =>
            {
                int port = ParsePort(_mpPortField.text);
                _vpn.PointsLimit = PointLimits[_mpPointsIndex];
                _vpn.MaxPlayers = _mpMaxPlayers;
                _vpn.WorldSeed = (_mpSeedField != null && !string.IsNullOrWhiteSpace(_mpSeedField.text)) ? _mpSeedField.text.Trim() : _worldSeedText;
                _vpn.BiomePreset = _skirmishPresetIndex;
                FactionDefinition fac = GetFaction(_mpFactionIndex);
                _vpn.StartHost(port, GameSettings.CommanderName, fac.id, fac.name);
            }, primary: true, height: 46f, fontSize: 16f);

            UnityEngine.UI.Image joinCol = MenuUiKit.CreatePanel("JoinColumn", cols, FactionCommandPalette.WithAlpha(FactionCommandPalette.CommandSteel, 0.72f), FactionCommandPalette.UiBorderTeal, 1f);
            joinCol.gameObject.AddComponent<UnityEngine.UI.LayoutElement>().flexibleWidth = 1f;
            UnityEngine.UI.VerticalLayoutGroup joinVlg = joinCol.gameObject.AddComponent<UnityEngine.UI.VerticalLayoutGroup>();
            joinVlg.padding = new RectOffset(18, 18, 14, 14);
            joinVlg.spacing = 10f;
            joinVlg.childControlWidth = true;
            joinVlg.childControlHeight = true;
            joinVlg.childForceExpandHeight = false;

            TextMeshProUGUI joinHdr = MenuUiKit.CreateText("JoinTitle", joinCol.transform, "JOIN FRIEND BY IP", 17f, FactionCommandPalette.HaloIce, FontStyles.Bold);
            joinHdr.gameObject.AddComponent<UnityEngine.UI.LayoutElement>().preferredHeight = 26f;

            _mpHostIpField = MenuUiKit.CreateInputField(joinCol.transform, "HOST IP", GameSettings.LastHostIp, "26.x.x.x (Radmin) or 25.x.x.x (Hamachi)", val =>
            {
                GameSettings.LastHostIp = (val ?? "").Trim();
                GameSettings.Save();
            });

            TextMeshProUGUI hint = MenuUiKit.CreateText("Hint", joinCol.transform,
                "Tip: Right-click the host in Radmin VPN or Hamachi -> Copy IPv4 Address, paste above, and press CONNECT.",
                13f, FactionCommandPalette.MutedAsh);
            hint.gameObject.AddComponent<UnityEngine.UI.LayoutElement>().preferredHeight = 46f;

            MenuUiKit.CreateButton("BtnConnect", joinCol.transform, "CONNECT TO HOST", () =>
            {
                string ip = (_mpHostIpField.text ?? "").Trim();
                int port = ParsePort(_mpPortField.text);
                GameSettings.LastHostIp = ip;
                GameSettings.Save();
                _mpLocalReady = false;
                FactionDefinition fac = GetFaction(_mpFactionIndex);
                _vpn.JoinHost(ip, port, GameSettings.CommanderName, fac.id, fac.name);
            }, primary: false, height: 46f, fontSize: 16f);

            UnityEngine.UI.Image rosterBox = MenuUiKit.CreatePanel("RosterBox", card, FactionCommandPalette.WithAlpha(FactionCommandPalette.CosmicAbyss, 0.78f), FactionCommandPalette.UiBorderTeal, 1f);
            rosterBox.gameObject.AddComponent<UnityEngine.UI.LayoutElement>().preferredHeight = 140f;
            UnityEngine.UI.VerticalLayoutGroup rVlg = rosterBox.gameObject.AddComponent<UnityEngine.UI.VerticalLayoutGroup>();
            rVlg.padding = new RectOffset(16, 16, 10, 10);
            rVlg.spacing = 6f;
            rVlg.childControlWidth = true;
            rVlg.childControlHeight = true;

            _mpStatusText = MenuUiKit.CreateText("MpStatus", rosterBox.transform, "STATUS: OFFLINE", 15f, FactionCommandPalette.BrassBright, FontStyles.Bold);
            _mpStatusText.gameObject.AddComponent<UnityEngine.UI.LayoutElement>().preferredHeight = 24f;

            _mpRosterText = MenuUiKit.CreateText("MpRoster", rosterBox.transform, "Start hosting or enter a friend's Hamachi / Radmin VPN IP to form a lobby.", 14f, FactionCommandPalette.IvoryLight);
            _mpRosterText.gameObject.AddComponent<UnityEngine.UI.LayoutElement>().flexibleHeight = 1f;

            RectTransform actions = CreateRow(card, 52f, 12f);
            _mpLaunchButton = MenuUiKit.CreateButton("BtnLaunchMp", actions, "LAUNCH MULTIPLAYER MATCH", () => _vpn.HostLaunchMatch(), primary: true, height: 48f, fontSize: 16f);
            _mpLaunchButton.GetComponent<UnityEngine.UI.LayoutElement>().flexibleWidth = 1f;

            _mpReadyButton = MenuUiKit.CreateButton("BtnReadyMp", actions, "TOGGLE READY", () =>
            {
                _mpLocalReady = !_mpLocalReady;
                PushLocalMpUpdate();
            }, primary: false, height: 48f, fontSize: 15f);
            _mpReadyButton.GetComponent<UnityEngine.UI.LayoutElement>().preferredWidth = 190f;

            _mpDisconnectButton = MenuUiKit.CreateButton("BtnLeaveMp", actions, "DISCONNECT", () => _vpn.Shutdown(), primary: false, height: 48f, fontSize: 15f, isBack: true);
            _mpDisconnectButton.GetComponent<UnityEngine.UI.LayoutElement>().preferredWidth = 165f;

            UnityEngine.UI.Button backBtn = MenuUiKit.CreateButton("BtnBackMp", actions, "BACK", () => ShowScreen(MenuScreen.Main), primary: false, height: 48f, fontSize: 15f, isBack: true);
            backBtn.GetComponent<UnityEngine.UI.LayoutElement>().preferredWidth = 135f;

            RefreshMultiplayerUi();
            return card.parent.gameObject.AddComponent<MenuUiKit.MenuPageAnimator>();
        }

        private void RefreshMultiplayerUi()
        {
            if (_mpVpnAdaptersText != null)
            {
                if (_vpn.DetectedAdapters.Count == 0)
                {
                    _mpVpnAdaptersText.text = "NO ACTIVE VPN / LAN ADAPTER DETECTED (START RADMIN VPN OR HAMACHI)";
                }
                else
                {
                    var sb = new StringBuilder("DETECTED IPS:  ");
                    for (int i = 0; i < _vpn.DetectedAdapters.Count && i < 3; i++)
                    {
                        if (i > 0) sb.Append("   |   ");
                        sb.Append(_vpn.DetectedAdapters[i].Display);
                    }
                    _mpVpnAdaptersText.text = sb.ToString();
                }
            }

            if (_mpStatusText != null) _mpStatusText.text = "STATUS: " + _vpn.StatusText;

            if (_mpRosterText != null)
            {
                if (_vpn.Players.Count == 0)
                {
                    _mpRosterText.text = "No players in lobby. Start hosting or enter a friend's Hamachi / Radmin VPN IP to connect.";
                }
                else
                {
                    var sb = new StringBuilder();
                    for (int i = 0; i < _vpn.Players.Count; i++)
                    {
                        LobbyPlayerState p = _vpn.Players[i];
                        string roleTag = p.isHost ? "[HOST]" : "[CLIENT]";
                        string readyTag = p.isReady ? "READY" : "NOT READY";
                        sb.AppendLine($"{roleTag}  {p.commanderName}  —  {p.factionName}  ({readyTag})");
                    }
                    _mpRosterText.text = sb.ToString().TrimEnd();
                }
            }

            if (_mpLaunchButton != null) _mpLaunchButton.interactable = _vpn.Role == NetworkRole.Host;
            if (_mpReadyButton != null) _mpReadyButton.interactable = _vpn.Role == NetworkRole.Client;
            if (_mpDisconnectButton != null) _mpDisconnectButton.interactable = _vpn.Role != NetworkRole.Offline;
        }

        private void PushLocalMpUpdate()
        {
            if (_vpn.Role == NetworkRole.Offline) return;
            FactionDefinition fac = GetFaction(_mpFactionIndex);
            _vpn.UpdateLocalSelection(GameSettings.CommanderName, fac.id, fac.name, _vpn.Role == NetworkRole.Host || _mpLocalReady);
        }

        private void HandleMultiplayerMatchLaunched()
        {
            _pendingNetworkMatch = true;
            string summary = _vpn.Players.Count >= 2
                ? $"{_vpn.Players[0].commanderName} ({_vpn.Players[0].factionName})  vs  {_vpn.Players[1].commanderName} ({_vpn.Players[1].factionName})"
                : $"{GameSettings.CommanderName} ({GetFactionName(_mpFactionIndex)})  ·  VPN MATCH";
            EnterTabletopStaging($"VPN MULTIPLAYER — INFINITE HEX WORLD", $"{summary}  ·  {_vpn.PointsLimit} PTS",
                _vpn.WorldSeed, (WorldBiomePreset)Mathf.Clamp(_vpn.BiomePreset, 0, HexMath.PresetNames.Length - 1));
        }

        // ==================================================================== CUSTOM FACTIONS BROWSER
        private MenuUiKit.MenuPageAnimator BuildFactionsScreen(Transform parent)
        {
            RectTransform card = CreateSubMenuCard("FactionsScreen", parent, "LOADED FACTIONS",
                "Drop custom faction folders (faction.json + standard .glb models) into %LOCALAPPDATA%\\FactionCommand\\Factions.", 960f, 760f);

            UnityEngine.UI.Image box = MenuUiKit.CreatePanel("FactionsBox", card, FactionCommandPalette.WithAlpha(FactionCommandPalette.CosmicAbyss, 0.78f), FactionCommandPalette.UiBorderTeal, 1f);
            box.gameObject.AddComponent<UnityEngine.UI.LayoutElement>().preferredHeight = 420f;
            _factionsListText = MenuUiKit.CreateText("FactionsText", box.transform, "", 15f, FactionCommandPalette.IvoryLight, FontStyles.Normal, TextAlignmentOptions.TopLeft);
            MenuUiKit.StretchFill(_factionsListText.rectTransform, 18f, 14f, 18f, 14f);

            RectTransform row = CreateRow(card, 52f, 12f);
            UnityEngine.UI.Button openBtn = MenuUiKit.CreateButton("OpenFactionsBtn", row, "OPEN FACTIONS FOLDER", () =>
            {
                Directory.CreateDirectory(FactionLoader.UserFactionsDirectory);
                Process.Start(new ProcessStartInfo("explorer.exe", "\"" + FactionLoader.UserFactionsDirectory + "\"") { UseShellExecute = true });
            }, primary: true, height: 48f, fontSize: 15f);
            openBtn.GetComponent<UnityEngine.UI.LayoutElement>().flexibleWidth = 1f;

            UnityEngine.UI.Button reloadBtn = MenuUiKit.CreateButton("ReloadFactionsBtn", row, "RELOAD PACKS", () =>
            {
                FactionLoader.GetAll(forceReload: true);
                RefreshFactionsText();
                RefreshSkirmishPreview();
                RefreshCampaignPreview();
            }, primary: false, height: 48f, fontSize: 15f);
            reloadBtn.GetComponent<UnityEngine.UI.LayoutElement>().preferredWidth = 200f;

            UnityEngine.UI.Button backBtn = MenuUiKit.CreateButton("BackFactionsBtn", row, "BACK", () => ShowScreen(MenuScreen.Main), primary: false, height: 48f, fontSize: 15f, isBack: true);
            backBtn.GetComponent<UnityEngine.UI.LayoutElement>().preferredWidth = 140f;

            RefreshFactionsText();
            return card.parent.gameObject.AddComponent<MenuUiKit.MenuPageAnimator>();
        }

        private void RefreshFactionsText()
        {
            if (_factionsListText == null) return;
            IReadOnlyList<FactionDefinition> list = FactionLoader.GetAll();
            var sb = new StringBuilder();
            for (int i = 0; i < list.Count; i++)
            {
                FactionDefinition f = list[i];
                string src = f.IsBuiltIn ? "CORE" : "CUSTOM PACK";
                int units = f.units != null ? f.units.Count : 0;
                sb.AppendLine($"•  {f.name.ToUpperInvariant()}  [{src} · v{f.version} · {units} unit(s)]");
                sb.AppendLine($"   Rule: {f.armyRuleName} — {f.armyRuleDescription}");
                sb.AppendLine();
            }
            _factionsListText.text = sb.ToString().TrimEnd();
        }

        // ==================================================================== SETTINGS MENU
        private MenuUiKit.MenuPageAnimator BuildSettingsScreen(Transform parent)
        {
            RectTransform card = CreateSubMenuCard("SettingsScreen", parent, "SETTINGS",
                "Display, graphics, audio, tactical camera, and VPN multiplayer defaults.", 940f, 820f);

            _setDisplayVal = MenuUiKit.CreateSettingCycler(card, "DISPLAY MODE",
                () => GameSettings.DisplayModeNames[GameSettings.DisplayMode],
                d => { GameSettings.DisplayMode = Wrap(GameSettings.DisplayMode + d, GameSettings.DisplayModeNames.Length); GameSettings.Apply(true); GameSettings.Save(); });

            _setResVal = MenuUiKit.CreateSettingCycler(card, "RESOLUTION",
                () => GameSettings.ResolutionLabel(),
                d =>
                {
                    int len = GameSettings.Resolutions().Length;
                    int idx = GameSettings.ResolutionIndex + 1;
                    idx = Wrap(idx + d, len + 1);
                    GameSettings.ResolutionIndex = idx - 1;
                    GameSettings.Apply(true);
                    GameSettings.Save();
                });

            _setQualityVal = MenuUiKit.CreateSettingCycler(card, "GRAPHICS QUALITY",
                () => GameSettings.QualityLabel(),
                d =>
                {
                    int count = Math.Max(1, QualitySettings.names.Length);
                    int cur = GameSettings.Quality < 0 ? QualitySettings.GetQualityLevel() : GameSettings.Quality;
                    GameSettings.Quality = Wrap(cur + d, count);
                    GameSettings.Apply(false);
                    GameSettings.Save();
                });

            _setVsyncVal = MenuUiKit.CreateSettingCycler(card, "V-SYNC",
                () => GameSettings.VSync ? "ON" : "OFF",
                _ => { GameSettings.VSync = !GameSettings.VSync; GameSettings.Apply(false); GameSettings.Save(); });

            _setFpsVal = MenuUiKit.CreateSettingCycler(card, "FRAME RATE CAP",
                () => GameSettings.VSync ? "MANAGED BY V-SYNC" : GameSettings.FrameCapLabel(),
                d => { GameSettings.FrameCapIndex = Wrap(GameSettings.FrameCapIndex + d, GameSettings.FrameCaps.Length); GameSettings.Apply(false); GameSettings.Save(); });

            _setMasterSlider = MenuUiKit.CreateSettingSlider(card, "MASTER VOLUME", 0f, 1f, GameSettings.MasterVolume,
                v => $"{Mathf.RoundToInt(v * 100f)}%", v => { GameSettings.MasterVolume = v; GameSettings.Apply(false); GameSettings.Save(); }, out _);

            _setMusicSlider = MenuUiKit.CreateSettingSlider(card, "MUSIC VOLUME", 0f, 1f, GameSettings.MusicVolume,
                v => $"{Mathf.RoundToInt(v * 100f)}%", v => { GameSettings.MusicVolume = v; GameSettings.Apply(false); GameSettings.Save(); }, out _);

            _setSfxSlider = MenuUiKit.CreateSettingSlider(card, "SFX VOLUME", 0f, 1f, GameSettings.SfxVolume,
                v => $"{Mathf.RoundToInt(v * 100f)}%", v => { GameSettings.SfxVolume = v; GameSettings.Apply(false); GameSettings.Save(); }, out _);

            _setCamSlider = MenuUiKit.CreateSettingSlider(card, "CAMERA SENSITIVITY", 0.25f, 3f, GameSettings.CameraSensitivity,
                v => $"{v:0.00}x", v => { GameSettings.CameraSensitivity = v; GameSettings.Save(); }, out _);

            _setEdgeVal = MenuUiKit.CreateSettingCycler(card, "EDGE SCROLLING",
                () => GameSettings.EdgeScroll ? "ENABLED" : "DISABLED",
                _ => { GameSettings.EdgeScroll = !GameSettings.EdgeScroll; GameSettings.Save(); });

            _setNameField = MenuUiKit.CreateInputField(card, "DEFAULT COMMANDER NAME", GameSettings.CommanderName, "Commander", val =>
            {
                GameSettings.CommanderName = string.IsNullOrWhiteSpace(val) ? "Commander" : val.Trim();
                GameSettings.Save();
            });

            _setPortField = MenuUiKit.CreateInputField(card, "DEFAULT VPN / LAN PORT", GameSettings.DefaultMultiplayerPort.ToString(), "7777", val =>
            {
                if (int.TryParse(val, out int p))
                {
                    GameSettings.DefaultMultiplayerPort = Mathf.Clamp(p, 1024, 65535);
                    GameSettings.Save();
                }
            });

            RectTransform row = CreateRow(card, 52f, 12f);
            UnityEngine.UI.Button applyBtn = MenuUiKit.CreateButton("ApplySettingsBtn", row, "APPLY & SAVE", () =>
            {
                GameSettings.Apply(true);
                GameSettings.Save();
                CloseSettings();
            }, primary: true, height: 48f, fontSize: 16f);
            applyBtn.GetComponent<UnityEngine.UI.LayoutElement>().flexibleWidth = 1f;

            UnityEngine.UI.Button resetBtn = MenuUiKit.CreateButton("ResetSettingsBtn", row, "RESET DEFAULTS", () =>
            {
                GameSettings.ResetDefaults();
                RefreshSettingsWidgets();
            }, primary: false, height: 48f, fontSize: 14f);
            resetBtn.GetComponent<UnityEngine.UI.LayoutElement>().preferredWidth = 195f;

            UnityEngine.UI.Button backBtn = MenuUiKit.CreateButton("BackSettingsBtn", row, "BACK", CloseSettings, primary: false, height: 48f, fontSize: 15f, isBack: true);
            backBtn.GetComponent<UnityEngine.UI.LayoutElement>().preferredWidth = 135f;

            return card.parent.gameObject.AddComponent<MenuUiKit.MenuPageAnimator>();
        }

        private void RefreshSettingsWidgets()
        {
            if (_setDisplayVal != null) _setDisplayVal.text = GameSettings.DisplayModeNames[GameSettings.DisplayMode];
            if (_setResVal != null) _setResVal.text = GameSettings.ResolutionLabel();
            if (_setQualityVal != null) _setQualityVal.text = GameSettings.QualityLabel();
            if (_setVsyncVal != null) _setVsyncVal.text = GameSettings.VSync ? "ON" : "OFF";
            if (_setFpsVal != null) _setFpsVal.text = GameSettings.VSync ? "MANAGED BY V-SYNC" : GameSettings.FrameCapLabel();
            if (_setEdgeVal != null) _setEdgeVal.text = GameSettings.EdgeScroll ? "ENABLED" : "DISABLED";
            if (_setMasterSlider != null) _setMasterSlider.value = GameSettings.MasterVolume;
            if (_setMusicSlider != null) _setMusicSlider.value = GameSettings.MusicVolume;
            if (_setSfxSlider != null) _setSfxSlider.value = GameSettings.SfxVolume;
            if (_setCamSlider != null) _setCamSlider.value = GameSettings.CameraSensitivity;
            if (_setNameField != null) _setNameField.text = GameSettings.CommanderName;
            if (_setPortField != null) _setPortField.text = GameSettings.DefaultMultiplayerPort.ToString();
        }

        // ==================================================================== TABLETOP STAGING HUD (PASS 2)
        private MenuUiKit.MenuPageAnimator BuildTabletopStagingHud(Transform parent)
        {
            RectTransform root = MenuUiKit.CreateRect("TabletopStagingHud", parent);
            MenuUiKit.StretchFill(root);

            // 1. Box-selection overlay rectangle (Part F1)
            UnityEngine.UI.Image boxImg = MenuUiKit.CreatePanel("BoxSelectOverlay", root,
                FactionCommandPalette.WithAlpha(FactionCommandPalette.TacticalTeal, 0.20f), FactionCommandPalette.TacticalTeal, 1.5f);
            boxImg.raycastTarget = false;
            _boxSelectRect = boxImg.rectTransform;
            boxImg.gameObject.SetActive(false);
            if (_selectionCtrl != null) _selectionCtrl.BoxSelectRect = _boxSelectRect;

            // 2. Always-Visible Top Bar: Hamburger (F5) + Resources & Split Pop Ticker (F3) + Live Player Ready Strip (F5)
            UnityEngine.UI.Image topBar = MenuUiKit.CreatePanel("TopCommandBar", root, FactionCommandPalette.UiPanelScrim, FactionCommandPalette.UiBorderBrass, 1.5f);
            topBar.raycastTarget = true;
            topBar.rectTransform.anchorMin = new Vector2(0f, 1f);
            topBar.rectTransform.anchorMax = new Vector2(1f, 1f);
            topBar.rectTransform.pivot = new Vector2(0.5f, 1f);
            topBar.rectTransform.offsetMin = new Vector2(12f, -54f);
            topBar.rectTransform.offsetMax = new Vector2(-12f, -8f);

            UnityEngine.UI.HorizontalLayoutGroup topHlg = topBar.gameObject.AddComponent<UnityEngine.UI.HorizontalLayoutGroup>();
            topHlg.padding = new RectOffset(8, 10, 5, 5);
            topHlg.spacing = 10f;
            topHlg.childControlWidth = true;
            topHlg.childControlHeight = true;
            topHlg.childForceExpandWidth = false;

            UnityEngine.UI.Button hbgBtn = MenuUiKit.CreateButton("BtnHamburger", topBar.transform, "≡ MENU", () =>
            {
                if (_hamburgerMenuPanel != null) _hamburgerMenuPanel.SetActive(!_hamburgerMenuPanel.activeSelf);
            }, primary: false, height: 34f, fontSize: 12f);
            hbgBtn.GetComponent<UnityEngine.UI.LayoutElement>().preferredWidth = 88f;

            _topResourceBarText = MenuUiKit.CreateText("TopResourcesText", topBar.transform,
                "WOOD 120 (+0)  ·  STONE 60 (+0)  ·  GOLD 20 (+0)   ||   COMBAT 0/200  ·  LOGISTICS 0/50 (B:0/10)  ·  CAP 0/30   ||   TURN 1",
                12.5f, FactionCommandPalette.BrassBright, FontStyles.Bold, TextAlignmentOptions.MidlineLeft);
            _topResourceBarText.gameObject.AddComponent<UnityEngine.UI.LayoutElement>().flexibleWidth = 1f;

            RectTransform readyStrip = MenuUiKit.CreateRect("PlayerReadyStrip", topBar.transform);
            readyStrip.gameObject.AddComponent<UnityEngine.UI.LayoutElement>().preferredWidth = 370f;
            UnityEngine.UI.HorizontalLayoutGroup rsHlg = readyStrip.gameObject.AddComponent<UnityEngine.UI.HorizontalLayoutGroup>();
            rsHlg.spacing = 6f;
            rsHlg.childControlWidth = true;
            rsHlg.childControlHeight = true;
            rsHlg.childForceExpandWidth = true;
            _readyStripRoot = readyStrip;

            // 3. Top-Left Hamburger Dropdown Menu (Part F5)
            UnityEngine.UI.Image hbgDrop = MenuUiKit.CreatePanel("HamburgerDropdown", root, FactionCommandPalette.UiPanelScrim, FactionCommandPalette.UiBorderTeal, 1.5f);
            hbgDrop.raycastTarget = true;
            hbgDrop.rectTransform.anchorMin = new Vector2(0f, 1f);
            hbgDrop.rectTransform.anchorMax = new Vector2(0f, 1f);
            hbgDrop.rectTransform.pivot = new Vector2(0f, 1f);
            hbgDrop.rectTransform.anchoredPosition = new Vector2(12f, -60f);
            hbgDrop.rectTransform.sizeDelta = new Vector2(252f, 366f);
            UnityEngine.UI.VerticalLayoutGroup hdVlg = hbgDrop.gameObject.AddComponent<UnityEngine.UI.VerticalLayoutGroup>();
            hdVlg.padding = new RectOffset(10, 10, 10, 10);
            hdVlg.spacing = 5f;
            hdVlg.childControlWidth = true;
            hdVlg.childControlHeight = true;
            hdVlg.childForceExpandHeight = false;

            MenuUiKit.CreateButton("HbgPlayers",   hbgDrop.transform, "PLAYERS DETAIL",       () => { ToggleDetailPanel(_playersDetailPanel); _hamburgerMenuPanel?.SetActive(false); }, primary: false, height: 34f, fontSize: 11.5f);
            MenuUiKit.CreateButton("HbgEconomy",   hbgDrop.transform, "ECONOMY & VP [E]",     () => { ToggleDetailPanel(_econDetailPanel); _hamburgerMenuPanel?.SetActive(false); }, primary: false, height: 34f, fontSize: 11.5f);
            MenuUiKit.CreateButton("HbgHex",       hbgDrop.transform, "HEX INSPECTOR [I]",    () => { ToggleDetailPanel(_hexInspectorPanel); _hamburgerMenuPanel?.SetActive(false); }, primary: false, height: 34f, fontSize: 11.5f);
            MenuUiKit.CreateButton("HbgUnit",      hbgDrop.transform, "UNIT STAT CARD [U]",   () => { ToggleDetailPanel(_unitDetailPanel); _hamburgerMenuPanel?.SetActive(false); }, primary: false, height: 34f, fontSize: 11.5f);
            MenuUiKit.CreateButton("HbgProduce",   hbgDrop.transform, "FACILITY PRODUCE [P]", () => { if (_reinforcePanel != null) { bool o = !_reinforcePanel.activeSelf; _reinforcePanel.SetActive(o); if (o) RefreshProductionDrawer(); } _hamburgerMenuPanel?.SetActive(false); }, primary: false, height: 34f, fontSize: 11.5f);
            MenuUiKit.CreateButton("HbgLog",       hbgDrop.transform, "COMBAT LOG [L]",       () => { ToggleDetailPanel(_combatLogPanel); _hamburgerMenuPanel?.SetActive(false); }, primary: false, height: 34f, fontSize: 11.5f);
            MenuUiKit.CreateButton("HbgScenario",  hbgDrop.transform, "SCENARIO TOOLS [F10]", () => { ToggleScenarioDrawer(); _hamburgerMenuPanel?.SetActive(false); }, primary: false, height: 34f, fontSize: 11.5f);
            MenuUiKit.CreateButton("HbgSettings",  hbgDrop.transform, "SETTINGS",             () => { _hamburgerMenuPanel?.SetActive(false); OpenSettings(MenuScreen.TabletopStaging); }, primary: false, height: 34f, fontSize: 11.5f);
            MenuUiKit.CreateButton("HbgPause",     hbgDrop.transform, "PAUSE / MAIN MENU",    () => { _hamburgerMenuPanel?.SetActive(false); TogglePause(true); }, primary: true, height: 34f, fontSize: 11.5f);
            _hamburgerMenuPanel = hbgDrop.gameObject;
            _hamburgerMenuPanel.SetActive(false);

            // 4. Bottom-Left Tactical Minimap + Compact F1-F5 Layer Bar (Parts F1 & F6)
            UnityEngine.UI.Image mmFrame = MenuUiKit.CreatePanel("MinimapFrame", root, FactionCommandPalette.BattleFogHorizon, FactionCommandPalette.UiBorderTeal, 1.5f);
            mmFrame.raycastTarget = true;
            mmFrame.rectTransform.anchorMin = new Vector2(0f, 0f);
            mmFrame.rectTransform.anchorMax = new Vector2(0f, 0f);
            mmFrame.rectTransform.pivot = new Vector2(0f, 0f);
            mmFrame.rectTransform.anchoredPosition = new Vector2(14f, 14f);
            mmFrame.rectTransform.sizeDelta = new Vector2(246f, 246f);

            RectTransform mmRawRt = MenuUiKit.CreateRect("MinimapRaw", mmFrame.transform);
            MenuUiKit.StretchFill(mmRawRt, 5f, 5f, 5f, 5f);
            RawImage mmRaw = mmRawRt.gameObject.AddComponent<RawImage>();
            _minimapController = mmRawRt.gameObject.AddComponent<TacticalMinimapController>();
            _minimapController.Initialize(mmRaw, _hexWorld, _backdrop);

            // Compact camera layer strip right above minimap (F1-F5 so 0-9 stay free for control groups!)
            UnityEngine.UI.Image camStrip = MenuUiKit.CreatePanel("CameraLayerStrip", root, FactionCommandPalette.UiPanelScrim, FactionCommandPalette.UiBorderTeal, 1f);
            camStrip.rectTransform.anchorMin = new Vector2(0f, 0f);
            camStrip.rectTransform.anchorMax = new Vector2(0f, 0f);
            camStrip.rectTransform.pivot = new Vector2(0f, 0f);
            camStrip.rectTransform.anchoredPosition = new Vector2(14f, 266f);
            camStrip.rectTransform.sizeDelta = new Vector2(246f, 30f);
            UnityEngine.UI.HorizontalLayoutGroup camHlg = camStrip.gameObject.AddComponent<UnityEngine.UI.HorizontalLayoutGroup>();
            camHlg.padding = new RectOffset(3, 3, 3, 3);
            camHlg.spacing = 3f;
            camHlg.childControlWidth = true;
            camHlg.childControlHeight = true;
            camHlg.childForceExpandWidth = true;

            _layerViewButtons[(int)BattlefieldCameraLayer.Underground] = MenuUiKit.CreateButton("CamF1", camStrip.transform, "F1 SUB", () => SwitchBattleCameraLayer(BattlefieldCameraLayer.Underground), primary: false, height: 24f, fontSize: 9f);
            _layerViewButtons[(int)BattlefieldCameraLayer.Ground]      = MenuUiKit.CreateButton("CamF2", camStrip.transform, "F2 GND", () => SwitchBattleCameraLayer(BattlefieldCameraLayer.Ground),      primary: false, height: 24f, fontSize: 9f);
            _layerViewButtons[(int)BattlefieldCameraLayer.Air]         = MenuUiKit.CreateButton("CamF3", camStrip.transform, "F3 AIR", () => SwitchBattleCameraLayer(BattlefieldCameraLayer.Air),         primary: false, height: 24f, fontSize: 9f);
            _layerViewButtons[(int)BattlefieldCameraLayer.Orbital]     = MenuUiKit.CreateButton("CamF4", camStrip.transform, "F4 ORB", () => SwitchBattleCameraLayer(BattlefieldCameraLayer.Orbital),     primary: false, height: 24f, fontSize: 9f);
            _layerViewButtons[(int)BattlefieldCameraLayer.ThirdPerson] = MenuUiKit.CreateButton("CamF5", camStrip.transform, "F5 OTS", () => SwitchBattleCameraLayer(BattlefieldCameraLayer.ThirdPerson), primary: false, height: 24f, fontSize: 9f);
            for (int i = 0; i < _layerViewButtons.Length; i++)
            {
                if (_layerViewButtons[i] == null) continue;
                TextMeshProUGUI lTxt = _layerViewButtons[i].GetComponentInChildren<TextMeshProUGUI>();
                if (lTxt != null)
                {
                    lTxt.textWrappingMode = TextWrappingModes.NoWrap;
                    lTxt.characterSpacing = 0f;
                    lTxt.alignment = TextAlignmentOptions.Center;
                    MenuUiKit.StretchFill(lTxt.rectTransform, 4f, 1f, 2f, 1f);
                }
            }

            // 5. Bottom-Right Unit Walkthrough, Context Command Grid & Ready Button (Parts F1 & F4)
            RectTransform brDock = MenuUiKit.CreateRect("BottomRightDock", root);
            brDock.anchorMin = new Vector2(1f, 0f);
            brDock.anchorMax = new Vector2(1f, 0f);
            brDock.pivot = new Vector2(1f, 0f);
            brDock.anchoredPosition = new Vector2(-14f, 14f);
            brDock.sizeDelta = new Vector2(610f, 152f);
            UnityEngine.UI.VerticalLayoutGroup brVlg = brDock.gameObject.AddComponent<UnityEngine.UI.VerticalLayoutGroup>();
            brVlg.spacing = 6f;
            brVlg.childAlignment = TextAnchor.LowerRight;
            brVlg.childControlWidth = true;
            brVlg.childControlHeight = true;
            brVlg.childForceExpandHeight = false;

            // Context-sensitive hotkey action bar (only shown when 1+ units selected)
            UnityEngine.UI.Image ctxCard = MenuUiKit.CreatePanel("ContextCommandGrid", brDock, FactionCommandPalette.UiPanelScrim, FactionCommandPalette.UiBorderTeal, 1.5f);
            ctxCard.raycastTarget = true;
            ctxCard.gameObject.AddComponent<UnityEngine.UI.LayoutElement>().preferredHeight = 46f;
            UnityEngine.UI.HorizontalLayoutGroup ctxHlg = ctxCard.gameObject.AddComponent<UnityEngine.UI.HorizontalLayoutGroup>();
            ctxHlg.padding = new RectOffset(8, 8, 5, 5);
            ctxHlg.spacing = 5f;
            ctxHlg.childControlWidth = true;
            ctxHlg.childControlHeight = true;
            ctxHlg.childForceExpandWidth = false;
            _contextGridRoot = ctxCard.gameObject;
            _contextGridButtonsRoot = ctxCard.transform;
            _contextGridRoot.SetActive(false);

            // Persistent Walkthrough + READY strip (Part F4)
            UnityEngine.UI.Image walkCard = MenuUiKit.CreatePanel("WalkthroughDock", brDock, FactionCommandPalette.UiPanelScrim, FactionCommandPalette.UiBorderBrass, 1.5f);
            walkCard.raycastTarget = true;
            walkCard.gameObject.AddComponent<UnityEngine.UI.LayoutElement>().preferredHeight = 74f;
            UnityEngine.UI.VerticalLayoutGroup wkVlg = walkCard.gameObject.AddComponent<UnityEngine.UI.VerticalLayoutGroup>();
            wkVlg.padding = new RectOffset(10, 10, 6, 6);
            wkVlg.spacing = 4f;
            wkVlg.childControlWidth = true;
            wkVlg.childControlHeight = true;

            _walkthroughPromptText = MenuUiKit.CreateText("WalkthroughPrompt", walkCard.transform,
                "PICK START HEX ON MAP", 11.5f, FactionCommandPalette.HaloIce, FontStyles.Bold, TextAlignmentOptions.MidlineLeft);
            _walkthroughPromptText.gameObject.AddComponent<UnityEngine.UI.LayoutElement>().preferredHeight = 18f;

            RectTransform wkRow = CreateRow(walkCard.transform, 38f, 6f);
            _btnWalkNext = MenuUiKit.CreateButton("BtnWalkNext", wkRow, "NEXT [N]", () => AdvanceWalkthrough(jumpCamera: true), primary: false, height: 36f, fontSize: 11f);
            _btnWalkNext.GetComponent<UnityEngine.UI.LayoutElement>().preferredWidth = 108f;
            _walkNextLabel = _btnWalkNext.GetComponentInChildren<TextMeshProUGUI>();

            _btnWalkHold = MenuUiKit.CreateButton("BtnWalkHold", wkRow, "HOLD [H]", () =>
            {
                if (_hexWorld?.SelectedUnit != null) _hexWorld.Turns?.HoldUnitThisTurn(_hexWorld.SelectedUnit);
                AdvanceWalkthrough(jumpCamera: true);
            }, primary: false, height: 36f, fontSize: 11f);
            _btnWalkHold.GetComponent<UnityEngine.UI.LayoutElement>().preferredWidth = 96f;

            _btnWalkSkip = MenuUiKit.CreateButton("BtnWalkSkip", wkRow, "SKIP [K]", () =>
            {
                if (_hexWorld?.SelectedUnit != null) _hexWorld.Turns?.SkipUnitThisTurn(_hexWorld.SelectedUnit);
                AdvanceWalkthrough(jumpCamera: true);
            }, primary: false, height: 36f, fontSize: 11f);
            _btnWalkSkip.GetComponent<UnityEngine.UI.LayoutElement>().preferredWidth = 92f;

            _btnSkipReplay = MenuUiKit.CreateButton("SkipReplayBtn", wkRow, "SKIP REPLAY", () => _hexWorld?.Turns?.SkipReplay(), primary: false, height: 36f, fontSize: 10.5f);
            _btnSkipReplay.GetComponent<UnityEngine.UI.LayoutElement>().preferredWidth = 104f;
            _btnSkipReplay.gameObject.SetActive(false);

            _btnReady = MenuUiKit.CreateButton("ReadyBtn", wkRow, "READY", () =>
            {
                if (_hexWorld?.Turns != null && _hexWorld.Turns.IsMatchActive) _hexWorld.Turns.ToggleReady();
                else EndFullBattleTurn();
            }, primary: true, height: 36f, fontSize: 13f);
            _btnReady.GetComponent<UnityEngine.UI.LayoutElement>().flexibleWidth = 1f;

            // 6. Floating Marker Hover Tooltip (Part F2)
            UnityEngine.UI.Image ttCard = MenuUiKit.CreatePanel("MarkerTooltip", root, FactionCommandPalette.UiPanelScrim, FactionCommandPalette.BrassBright, 1f);
            ttCard.raycastTarget = false;
            ttCard.rectTransform.anchorMin = Vector2.zero;
            ttCard.rectTransform.anchorMax = Vector2.zero;
            ttCard.rectTransform.pivot = new Vector2(0f, 0f);
            ttCard.rectTransform.sizeDelta = new Vector2(360f, 34f);
            _markerTooltipText = MenuUiKit.CreateText("MarkerTooltipText", ttCard.transform, "", 11.5f, FactionCommandPalette.BrassBright, FontStyles.Bold, TextAlignmentOptions.MidlineLeft);
            MenuUiKit.StretchFill(_markerTooltipText.rectTransform, 10f, 4f, 10f, 4f);
            _markerTooltipPanel = ttCard.gameObject;
            _markerTooltipPanel.SetActive(false);

            // 7. Situational Alerts & Overlays (Disaster, Redo, OTS Reticle, Orbital Deploy)
            UnityEngine.UI.Image disPanel = MenuUiKit.CreatePanel("DisasterBanner", root, FactionCommandPalette.WithAlpha(FactionCommandPalette.SignalCrimson, 0.88f), FactionCommandPalette.BrassBright, 1.5f);
            disPanel.rectTransform.anchorMin = new Vector2(0.5f, 1f);
            disPanel.rectTransform.anchorMax = new Vector2(0.5f, 1f);
            disPanel.rectTransform.pivot = new Vector2(0.5f, 1f);
            disPanel.rectTransform.anchoredPosition = new Vector2(0f, -62f);
            disPanel.rectTransform.sizeDelta = new Vector2(820f, 34f);
            _stageDisasterText = MenuUiKit.CreateText("DisasterText", disPanel.transform, "", 13f, FactionCommandPalette.IvoryLight, FontStyles.Bold, TextAlignmentOptions.Center);
            MenuUiKit.StretchFill(_stageDisasterText.rectTransform, 12f, 4f, 12f, 4f);
            _stageDisasterPanel = disPanel.gameObject;
            _stageDisasterPanel.SetActive(false);

            UnityEngine.UI.Image redoPanel = MenuUiKit.CreatePanel("RedoBanner", root, FactionCommandPalette.UiPanelScrim, FactionCommandPalette.BrassBright, 2f);
            redoPanel.rectTransform.anchorMin = new Vector2(0.5f, 1f);
            redoPanel.rectTransform.anchorMax = new Vector2(0.5f, 1f);
            redoPanel.rectTransform.pivot = new Vector2(0.5f, 1f);
            redoPanel.rectTransform.anchoredPosition = new Vector2(0f, -102f);
            redoPanel.rectTransform.sizeDelta = new Vector2(960f, 56f);
            UnityEngine.UI.HorizontalLayoutGroup rHlg = redoPanel.gameObject.AddComponent<UnityEngine.UI.HorizontalLayoutGroup>();
            rHlg.padding = new RectOffset(14, 12, 8, 8);
            rHlg.spacing = 10f;
            rHlg.childControlWidth = true;
            rHlg.childControlHeight = true;
            rHlg.childForceExpandWidth = false;
            _redoText = MenuUiKit.CreateText("RedoText", redoPanel.transform, "", 12.5f, FactionCommandPalette.BrassBright, FontStyles.Bold);
            _redoText.gameObject.AddComponent<UnityEngine.UI.LayoutElement>().flexibleWidth = 1f;
            UnityEngine.UI.Button holdRedoBtn = MenuUiKit.CreateButton("RedoHoldBtn", redoPanel.transform, "HOLD", () => _hexWorld?.Turns?.ToggleReady(), primary: false, height: 38f, fontSize: 12f);
            holdRedoBtn.GetComponent<UnityEngine.UI.LayoutElement>().preferredWidth = 100f;
            _redoPanel = redoPanel.gameObject;
            _redoPanel.SetActive(false);

            // 8. On-Demand Toggleable Detail Panels (Part F7 — all hidden by default!)
            // 8a. Hex Inspector [I] or Click Any Hex
            UnityEngine.UI.Image hexPanel = MenuUiKit.CreatePanel("HexInspectorDrawer", root, FactionCommandPalette.UiPanelScrim, FactionCommandPalette.UiBorderTeal, 1.5f);
            hexPanel.rectTransform.anchorMin = new Vector2(0f, 0f);
            hexPanel.rectTransform.anchorMax = new Vector2(0f, 0f);
            hexPanel.rectTransform.pivot = new Vector2(0f, 0f);
            hexPanel.rectTransform.anchoredPosition = new Vector2(14f, 304f);
            hexPanel.rectTransform.sizeDelta = new Vector2(490f, 224f);
            _hexInspectorText = MenuUiKit.CreateText("HexInspectorText", hexPanel.transform, "Click any hexagon to inspect terrain, path/road bonus, defense & yield.", 11.5f, FactionCommandPalette.HaloIce, FontStyles.Bold, TextAlignmentOptions.TopLeft);
            MenuUiKit.StretchFill(_hexInspectorText.rectTransform, 12f, 10f, 36f, 10f);
            UnityEngine.UI.Button hexCloseBtn = MenuUiKit.CreateButton("CloseHexBtn", hexPanel.transform, "X", () => { _hexInspectorPanel?.SetActive(false); _hexWorld?.ClearSelectedTile(); }, primary: false, height: 22f, fontSize: 11f);
            RectTransform hcRt = hexCloseBtn.GetComponent<RectTransform>();
            hcRt.anchorMin = new Vector2(1f, 1f); hcRt.anchorMax = new Vector2(1f, 1f); hcRt.pivot = new Vector2(1f, 1f);
            hcRt.anchoredPosition = new Vector2(-6f, -6f); hcRt.sizeDelta = new Vector2(26f, 22f);
            TextMeshProUGUI hcTxt = hexCloseBtn.GetComponentInChildren<TextMeshProUGUI>();
            if (hcTxt != null) { hcTxt.alignment = TextAlignmentOptions.Center; MenuUiKit.StretchFill(hcTxt.rectTransform, 2f, 1f, 2f, 1f); }
            _hexInspectorPanel = hexPanel.gameObject;
            _hexInspectorPanel.SetActive(false);

            // 8b. Detailed Unit Stat Card [U]
            UnityEngine.UI.Image unitPanel = MenuUiKit.CreatePanel("UnitDetailDrawer", root, FactionCommandPalette.UiPanelScrim, FactionCommandPalette.UiBorderBrass, 1.5f);
            unitPanel.rectTransform.anchorMin = new Vector2(1f, 0f);
            unitPanel.rectTransform.anchorMax = new Vector2(1f, 0f);
            unitPanel.rectTransform.pivot = new Vector2(1f, 0f);
            unitPanel.rectTransform.anchoredPosition = new Vector2(-14f, 174f);
            unitPanel.rectTransform.sizeDelta = new Vector2(460f, 168f);
            _unitDetailStatsText = MenuUiKit.CreateText("UnitDetailText", unitPanel.transform, "No unit selected.", 12f, FactionCommandPalette.IvoryLight, FontStyles.Normal, TextAlignmentOptions.TopLeft);
            MenuUiKit.StretchFill(_unitDetailStatsText.rectTransform, 12f, 10f, 12f, 10f);
            _unitDetailPanel = unitPanel.gameObject;
            _unitDetailPanel.SetActive(false);

            // 8c. Full Economy / VP / HQ Breakdown [E]
            UnityEngine.UI.Image ecoPanel = MenuUiKit.CreatePanel("EconomyDetailDrawer", root, FactionCommandPalette.UiPanelScrim, FactionCommandPalette.UiBorderBrass, 1.5f);
            ecoPanel.rectTransform.anchorMin = new Vector2(0.5f, 1f);
            ecoPanel.rectTransform.anchorMax = new Vector2(0.5f, 1f);
            ecoPanel.rectTransform.pivot = new Vector2(0.5f, 1f);
            ecoPanel.rectTransform.anchoredPosition = new Vector2(0f, -64f);
            ecoPanel.rectTransform.sizeDelta = new Vector2(680f, 150f);
            _econDetailText = MenuUiKit.CreateText("EconDetailText", ecoPanel.transform, "", 12.5f, FactionCommandPalette.IvoryLight, FontStyles.Bold, TextAlignmentOptions.TopLeft);
            MenuUiKit.StretchFill(_econDetailText.rectTransform, 14f, 10f, 14f, 10f);
            _econDetailPanel = ecoPanel.gameObject;
            _econDetailPanel.SetActive(false);

            // 8d. Players Detail List (from Hamburger menu, Part F5)
            UnityEngine.UI.Image plyPanel = MenuUiKit.CreatePanel("PlayersDetailDrawer", root, FactionCommandPalette.UiPanelScrim, FactionCommandPalette.UiBorderTeal, 1.5f);
            plyPanel.rectTransform.anchorMin = new Vector2(0f, 1f);
            plyPanel.rectTransform.anchorMax = new Vector2(0f, 1f);
            plyPanel.rectTransform.pivot = new Vector2(0f, 1f);
            plyPanel.rectTransform.anchoredPosition = new Vector2(276f, -60f);
            plyPanel.rectTransform.sizeDelta = new Vector2(460f, 220f);
            _playersDetailText = MenuUiKit.CreateText("PlayersDetailText", plyPanel.transform, "", 12.5f, FactionCommandPalette.IvoryLight, FontStyles.Normal, TextAlignmentOptions.TopLeft);
            MenuUiKit.StretchFill(_playersDetailText.rectTransform, 14f, 10f, 14f, 10f);
            _playersDetailPanel = plyPanel.gameObject;
            _playersDetailPanel.SetActive(false);

            // 8e. Scenario Drawer [F10]
            UnityEngine.UI.Image scenCard = MenuUiKit.CreatePanel("ScenarioDrawer", root, FactionCommandPalette.UiPanelScrim, FactionCommandPalette.UiBorderTeal, 1.5f);
            scenCard.rectTransform.anchorMin = new Vector2(1f, 0.5f);
            scenCard.rectTransform.anchorMax = new Vector2(1f, 0.5f);
            scenCard.rectTransform.pivot = new Vector2(1f, 0.5f);
            scenCard.rectTransform.anchoredPosition = new Vector2(-14f, 40f);
            scenCard.rectTransform.sizeDelta = new Vector2(266f, 330f);
            UnityEngine.UI.VerticalLayoutGroup svlg = scenCard.gameObject.AddComponent<UnityEngine.UI.VerticalLayoutGroup>();
            svlg.padding = new RectOffset(12, 12, 10, 10);
            svlg.spacing = 6f;
            svlg.childControlWidth = true;
            svlg.childControlHeight = true;
            svlg.childForceExpandHeight = false;
            TextMeshProUGUI sHdr = MenuUiKit.CreateText("ScenarioHdr", scenCard.transform, "SCENARIO TOOLS", 13f, FactionCommandPalette.BrassGold, FontStyles.Bold, TextAlignmentOptions.Center);
            sHdr.gameObject.AddComponent<UnityEngine.UI.LayoutElement>().preferredHeight = 22f;

            MenuUiKit.CreateButton("SeasonBtn",    scenCard.transform, "CYCLE SEASON",  () => _hexWorld?.CycleSeason(),             primary: false, height: 36f, fontSize: 11.5f);
            MenuUiKit.CreateButton("DisasterBtn",  scenCard.transform, "DISASTER!",     () => _hexWorld?.TriggerNaturalDisaster(),   primary: false, height: 36f, fontSize: 11.5f);
            MenuUiKit.CreateButton("ArtilleryBtn", scenCard.transform, "ARTILLERY",     () => _hexWorld?.CallArtilleryStrike(),      primary: false, height: 36f, fontSize: 11.5f);
            _btnFogToggle = MenuUiKit.CreateButton("FogToggleBtn", scenCard.transform, "FOG: ON", () => { _hexWorld?.ToggleFogOfWar(); UpdateWeatherAndFogHud(); }, primary: false, height: 36f, fontSize: 11.5f);
            MenuUiKit.CreateButton("WeatherBtn",   scenCard.transform, "NEXT WEATHER",  () => _hexWorld?.CycleWeather(),            primary: false, height: 36f, fontSize: 11.5f);
            MenuUiKit.CreateButton("RerollSeedBtn",scenCard.transform, "NEW SEED",      () =>
            {
                SimultaneousTurnManager turns = _hexWorld != null ? _hexWorld.Turns : null;
                if (turns != null && turns.IsNetworked) { _hexWorld.PostFeedback("NEW SEED is off in multiplayer."); return; }
                _worldSeedText = HexMath.GenerateRandomSeedWord();
                _hexWorld?.LoadWorld(_worldSeedText, (WorldBiomePreset)_skirmishPresetIndex);
                BeginTurnLoop(networked: false);
                UpdateLayerViewButtons(BattlefieldCameraLayer.Ground);
                UpdatePhaseDisplay();
            }, primary: false, height: 36f, fontSize: 11.5f);
            _scenarioPanel = scenCard.gameObject;
            _scenarioPanel.SetActive(false);

            // 8f. BUILD Drawer (opened via Builder/Engineer Build action)
            UnityEngine.UI.Image buildCard = MenuUiKit.CreatePanel("BuildDrawer", root, FactionCommandPalette.UiPanelScrim, FactionCommandPalette.UiBorderBrass, 1.5f);
            buildCard.rectTransform.anchorMin = new Vector2(1f, 0f);
            buildCard.rectTransform.anchorMax = new Vector2(1f, 0f);
            buildCard.rectTransform.pivot = new Vector2(1f, 0f);
            buildCard.rectTransform.anchoredPosition = new Vector2(-14f, 174f);
            buildCard.rectTransform.sizeDelta = new Vector2(540f, 360f);
            UnityEngine.UI.VerticalLayoutGroup bvlg = buildCard.gameObject.AddComponent<UnityEngine.UI.VerticalLayoutGroup>();
            bvlg.padding = new RectOffset(14, 14, 10, 10);
            bvlg.spacing = 4f;
            bvlg.childControlWidth = true;
            bvlg.childControlHeight = true;
            bvlg.childForceExpandHeight = false;
            TextMeshProUGUI bHdr = MenuUiKit.CreateText("BuildHdr", buildCard.transform, "CONSTRUCT  ·  WOOD / STONE / GOLD  ·  TURNS", 12f, FactionCommandPalette.BrassGold, FontStyles.Bold, TextAlignmentOptions.Center);
            bHdr.gameObject.AddComponent<UnityEngine.UI.LayoutElement>().preferredHeight = 20f;
            RectTransform bFilterRow = CreateRow(buildCard.transform, 30f, 6f);
            UnityEngine.UI.LayoutElement bFilterLe = bFilterRow.GetComponent<UnityEngine.UI.LayoutElement>();
            if (bFilterLe != null) { bFilterLe.minHeight = 30f; bFilterLe.flexibleHeight = 0f; }
            MenuUiKit.CreateButton("BuildPrevCat", bFilterRow, "< PREV", () => { _selectedBuildGroupIdx--; RebuildBuildDrawerItems(); }, primary: false, height: 28f, fontSize: 11f).GetComponent<UnityEngine.UI.LayoutElement>().preferredWidth = 86f;
            _buildFilterLabel = MenuUiKit.CreateText("BuildFilterLbl", bFilterRow, "EXTRACTORS & HOUSES", 11.5f, FactionCommandPalette.HaloIce, FontStyles.Bold, TextAlignmentOptions.Center);
            _buildFilterLabel.textWrappingMode = TextWrappingModes.NoWrap;
            _buildFilterLabel.gameObject.AddComponent<UnityEngine.UI.LayoutElement>().flexibleWidth = 1f;
            MenuUiKit.CreateButton("BuildNextCat", bFilterRow, "NEXT >", () => { _selectedBuildGroupIdx++; RebuildBuildDrawerItems(); }, primary: false, height: 28f, fontSize: 11f).GetComponent<UnityEngine.UI.LayoutElement>().preferredWidth = 86f;
            RectTransform buildListRect = MenuUiKit.CreateRect("BuildListRoot", buildCard.transform);
            buildListRect.gameObject.AddComponent<UnityEngine.UI.LayoutElement>().flexibleHeight = 1f;
            UnityEngine.UI.VerticalLayoutGroup blVlg = buildListRect.gameObject.AddComponent<UnityEngine.UI.VerticalLayoutGroup>();
            blVlg.spacing = 4f;
            blVlg.childControlWidth = true;
            blVlg.childControlHeight = true;
            blVlg.childForceExpandHeight = false;
            _buildListRoot = buildListRect;
            _buildPanel = buildCard.gameObject;
            RebuildBuildDrawerItems();
            _buildPanel.SetActive(false);

            // 8g. Production Drawer [P]
            UnityEngine.UI.Image reinfCard = MenuUiKit.CreatePanel("ReinforcementsDrawer", root, FactionCommandPalette.UiPanelScrim, FactionCommandPalette.UiBorderBrass, 1.5f);
            reinfCard.rectTransform.anchorMin = new Vector2(1f, 0.5f);
            reinfCard.rectTransform.anchorMax = new Vector2(1f, 0.5f);
            reinfCard.rectTransform.pivot = new Vector2(1f, 0.5f);
            reinfCard.rectTransform.anchoredPosition = new Vector2(-14f, 40f);
            reinfCard.rectTransform.sizeDelta = new Vector2(360f, 440f);
            UnityEngine.UI.VerticalLayoutGroup rvlg = reinfCard.gameObject.AddComponent<UnityEngine.UI.VerticalLayoutGroup>();
            rvlg.padding = new RectOffset(12, 12, 10, 10);
            rvlg.spacing = 4f;
            rvlg.childControlWidth = true;
            rvlg.childControlHeight = true;
            rvlg.childForceExpandHeight = false;
            TextMeshProUGUI rHdr = MenuUiKit.CreateText("ReinforceHdr", reinfCard.transform, "PRODUCE UNITS BY FACILITY [P]", 13f, FactionCommandPalette.BrassGold, FontStyles.Bold, TextAlignmentOptions.Center);
            rHdr.gameObject.AddComponent<UnityEngine.UI.LayoutElement>().preferredHeight = 20f;
            RectTransform pRow = CreateRow(reinfCard.transform, 32f, 6f);
            UnityEngine.UI.LayoutElement pRowLe = pRow.GetComponent<UnityEngine.UI.LayoutElement>();
            if (pRowLe != null) { pRowLe.minHeight = 32f; pRowLe.flexibleHeight = 0f; }
            UnityEngine.UI.Button prevBtn = MenuUiKit.CreateButton("ProdPrevBtn", pRow, "<", () => { _selectedProdFacilityIdx = Wrap(_selectedProdFacilityIdx - 1, ProductionFacilities.Length); RefreshProductionDrawer(); }, primary: false, height: 28f, fontSize: 12f);
            prevBtn.GetComponent<UnityEngine.UI.LayoutElement>().preferredWidth = 42f;
            TextMeshProUGUI prevTxt = prevBtn.GetComponentInChildren<TextMeshProUGUI>();
            if (prevTxt != null) { prevTxt.alignment = TextAlignmentOptions.Center; prevTxt.textWrappingMode = TextWrappingModes.NoWrap; MenuUiKit.StretchFill(prevTxt.rectTransform, 4f, 2f, 4f, 2f); }
            _prodFacilityLabel = MenuUiKit.CreateText("ProdFacLbl", pRow, "BARRACKS", 11.5f, FactionCommandPalette.HaloIce, FontStyles.Bold, TextAlignmentOptions.Center);
            _prodFacilityLabel.textWrappingMode = TextWrappingModes.NoWrap;
            _prodFacilityLabel.gameObject.AddComponent<UnityEngine.UI.LayoutElement>().flexibleWidth = 1f;
            UnityEngine.UI.Button nextBtn = MenuUiKit.CreateButton("ProdNextBtn", pRow, ">", () => { _selectedProdFacilityIdx = Wrap(_selectedProdFacilityIdx + 1, ProductionFacilities.Length); RefreshProductionDrawer(); }, primary: false, height: 28f, fontSize: 12f);
            nextBtn.GetComponent<UnityEngine.UI.LayoutElement>().preferredWidth = 42f;
            TextMeshProUGUI nextTxt = nextBtn.GetComponentInChildren<TextMeshProUGUI>();
            if (nextTxt != null) { nextTxt.alignment = TextAlignmentOptions.Center; nextTxt.textWrappingMode = TextWrappingModes.NoWrap; MenuUiKit.StretchFill(nextTxt.rectTransform, 4f, 2f, 4f, 2f); }
            RectTransform prodListRect = MenuUiKit.CreateRect("ProdListRoot", reinfCard.transform);
            prodListRect.gameObject.AddComponent<UnityEngine.UI.LayoutElement>().flexibleHeight = 1f;
            UnityEngine.UI.VerticalLayoutGroup plVlg = prodListRect.gameObject.AddComponent<UnityEngine.UI.VerticalLayoutGroup>();
            plVlg.spacing = 4f;
            plVlg.childControlWidth = true;
            plVlg.childControlHeight = true;
            plVlg.childForceExpandHeight = false;
            _prodListRoot = prodListRect;
            _reinforcePanel = reinfCard.gameObject;
            RefreshProductionDrawer();
            _reinforcePanel.SetActive(false);

            // 8h. Combat Log [L]
            UnityEngine.UI.Image logCard = MenuUiKit.CreatePanel("CombatLogPanel", root, FactionCommandPalette.UiPanelScrim, FactionCommandPalette.UiBorderTeal, 1.5f);
            logCard.rectTransform.anchorMin = new Vector2(0f, 1f);
            logCard.rectTransform.anchorMax = new Vector2(0f, 1f);
            logCard.rectTransform.pivot = new Vector2(0f, 1f);
            logCard.rectTransform.anchoredPosition = new Vector2(14f, -64f);
            logCard.rectTransform.sizeDelta = new Vector2(430f, 210f);
            UnityEngine.UI.VerticalLayoutGroup logVlg = logCard.gameObject.AddComponent<UnityEngine.UI.VerticalLayoutGroup>();
            logVlg.padding = new RectOffset(12, 12, 8, 8);
            logVlg.spacing = 4f;
            logVlg.childControlWidth = true;
            logVlg.childControlHeight = true;
            logVlg.childForceExpandHeight = false;
            RectTransform logHdrRow = CreateRow(logCard.transform, 24f, 6f);
            TextMeshProUGUI logHdr = MenuUiKit.CreateText("CombatLogHdr", logHdrRow, "COMBAT LOG [L] (FOG-LIMITED)", 12f, FactionCommandPalette.BrassBright, FontStyles.Bold);
            logHdr.gameObject.AddComponent<UnityEngine.UI.LayoutElement>().flexibleWidth = 1f;
            MenuUiKit.CreateButton("CloseLogBtn", logHdrRow, "X", () => _combatLogPanel?.SetActive(false), primary: false, height: 22f, fontSize: 11f).GetComponent<UnityEngine.UI.LayoutElement>().preferredWidth = 34f;
            _combatLogText = MenuUiKit.CreateText("CombatLogText", logCard.transform, "No observed combat events yet this match.", 11.5f, FactionCommandPalette.IvoryLight, FontStyles.Normal, TextAlignmentOptions.TopLeft);
            _combatLogText.gameObject.AddComponent<UnityEngine.UI.LayoutElement>().flexibleHeight = 1f;
            _combatLogPanel = logCard.gameObject;
            _combatLogPanel.SetActive(false);

            // 9. OTS Reticle & Orbital Satellite Strip & Victory Overlay
            RectTransform retRoot = MenuUiKit.CreateRect("OtsReticleRoot", root);
            MenuUiKit.StretchFill(retRoot);
            _otsReticleRoot = retRoot.gameObject;
            var retParts = new List<UnityEngine.UI.Image>(5)
            {
                CreateReticleTick(retRoot, "Dot", Vector2.zero, new Vector2(4f, 4f)),
                CreateReticleTick(retRoot, "Top", new Vector2(0f, 16f), new Vector2(2f, 12f)),
                CreateReticleTick(retRoot, "Bot", new Vector2(0f,-16f), new Vector2(2f, 12f)),
                CreateReticleTick(retRoot, "Left", new Vector2(-18f, 0f), new Vector2(12f, 2f)),
                CreateReticleTick(retRoot, "Right", new Vector2(18f, 0f), new Vector2(12f, 2f))
            };
            _otsReticleParts = retParts.ToArray();
            _otsReticleLabel = MenuUiKit.CreateText("OtsReticleLabel", retRoot, "MANUAL RIFLE AIM", 12f, FactionCommandPalette.TacticalTeal, FontStyles.Bold, TextAlignmentOptions.Center);
            _otsReticleLabel.rectTransform.anchorMin = new Vector2(0.5f, 0.5f);
            _otsReticleLabel.rectTransform.anchorMax = new Vector2(0.5f, 0.5f);
            _otsReticleLabel.rectTransform.pivot = new Vector2(0.5f, 1f);
            _otsReticleLabel.rectTransform.anchoredPosition = new Vector2(0f, -34f);
            _otsReticleLabel.rectTransform.sizeDelta = new Vector2(720f, 56f);
            UnityEngine.UI.Image otsBar = MenuUiKit.CreatePanel("OtsActionStrip", retRoot, FactionCommandPalette.UiPanelScrim, FactionCommandPalette.UiBorderBrass, 1.5f);
            otsBar.rectTransform.anchorMin = new Vector2(0.5f, 0f);
            otsBar.rectTransform.anchorMax = new Vector2(0.5f, 0f);
            otsBar.rectTransform.pivot = new Vector2(0.5f, 0f);
            otsBar.rectTransform.anchoredPosition = new Vector2(0f, 24f);
            otsBar.rectTransform.sizeDelta = new Vector2(470f, 48f);
            UnityEngine.UI.HorizontalLayoutGroup oHlg = otsBar.gameObject.AddComponent<UnityEngine.UI.HorizontalLayoutGroup>();
            oHlg.padding = new RectOffset(10, 10, 5, 5);
            oHlg.spacing = 8f;
            oHlg.childControlWidth = true;
            oHlg.childControlHeight = true;
            MenuUiKit.CreateButton("BtnOtsFire", otsBar.transform, "[LMB] FIRE / THROW", () => _hexWorld?.OtsAim?.FireOrThrowPrimary(_hexWorld), primary: true, height: 36f, fontSize: 12f).GetComponent<UnityEngine.UI.LayoutElement>().flexibleWidth = 1f;
            _btnOtsGrenade = MenuUiKit.CreateButton("BtnOtsGrenade", otsBar.transform, "[G] AIM GRENADE ARC", () => { _hexWorld?.OtsAim?.ToggleWeaponMode(); UpdateOtsReticleHud(); }, primary: false, height: 36f, fontSize: 12f);
            _btnOtsGrenade.GetComponent<UnityEngine.UI.LayoutElement>().flexibleWidth = 1f;
            _otsReticleRoot.SetActive(false);

            UnityEngine.UI.Image orbBar = MenuUiKit.CreatePanel("OrbitalDeployBar", root, FactionCommandPalette.UiPanelScrim, FactionCommandPalette.UiBorderTeal, 1.5f);
            orbBar.rectTransform.anchorMin = new Vector2(0.5f, 0f);
            orbBar.rectTransform.anchorMax = new Vector2(0.5f, 0f);
            orbBar.rectTransform.pivot = new Vector2(0.5f, 0f);
            orbBar.rectTransform.anchoredPosition = new Vector2(0f, 24f);
            orbBar.rectTransform.sizeDelta = new Vector2(340f, 48f);
            UnityEngine.UI.HorizontalLayoutGroup orbHlg = orbBar.gameObject.AddComponent<UnityEngine.UI.HorizontalLayoutGroup>();
            orbHlg.padding = new RectOffset(8, 8, 5, 5);
            orbHlg.childControlWidth = true;
            orbHlg.childControlHeight = true;
            MenuUiKit.CreateButton("BtnDeploySat", orbBar.transform, "DEPLOY RECON SATELLITE (+5 VIS)", () => _hexWorld?.DeployPlayerSatelliteAtFocusOrHover(), primary: true, height: 36f, fontSize: 11.5f);
            _orbitalDeployPanel = orbBar.gameObject;
            _orbitalDeployPanel.SetActive(false);

            UnityEngine.UI.Image vScrim = MenuUiKit.CreatePanel("VictoryOverlay", root, FactionCommandPalette.UiOverlayDim);
            vScrim.raycastTarget = true;
            MenuUiKit.StretchFill(vScrim.rectTransform);
            UnityEngine.UI.Image vCard = MenuUiKit.CreatePanel("VictoryCard", vScrim.transform, FactionCommandPalette.UiPanelScrim, FactionCommandPalette.BrassBright, 2f);
            vCard.rectTransform.anchorMin = new Vector2(0.5f, 0.5f);
            vCard.rectTransform.anchorMax = new Vector2(0.5f, 0.5f);
            vCard.rectTransform.pivot = new Vector2(0.5f, 0.5f);
            vCard.rectTransform.sizeDelta = new Vector2(620f, 320f);
            UnityEngine.UI.VerticalLayoutGroup vVlg = vCard.gameObject.AddComponent<UnityEngine.UI.VerticalLayoutGroup>();
            vVlg.padding = new RectOffset(32, 32, 28, 28);
            vVlg.spacing = 14f;
            vVlg.childControlWidth = true;
            vVlg.childControlHeight = true;
            vVlg.childForceExpandHeight = false;
            _victoryTitleText = MenuUiKit.CreateText("VictoryTitle", vCard.transform, "VICTORY", 30f, FactionCommandPalette.BrassBright, FontStyles.Bold, TextAlignmentOptions.Center);
            _victoryTitleText.gameObject.AddComponent<UnityEngine.UI.LayoutElement>().preferredHeight = 44f;
            _victoryBodyText = MenuUiKit.CreateText("VictoryBody", vCard.transform, "", 16f, FactionCommandPalette.IvoryLight, FontStyles.Normal, TextAlignmentOptions.Center);
            _victoryBodyText.gameObject.AddComponent<UnityEngine.UI.LayoutElement>().preferredHeight = 96f;
            RectTransform vBtns = CreateRow(vCard.transform, 52f, 14f);
            MenuUiKit.CreateButton("RematchBtn", vBtns, "PLAY REMATCH", () =>
            {
                _victoryOverlay.SetActive(false);
                EnterTabletopStaging("SKIRMISH", _stageMatchupBase, HexMath.GenerateRandomSeedWord(), (WorldBiomePreset)_skirmishPresetIndex);
            }, primary: true, height: 48f, fontSize: 16f).GetComponent<UnityEngine.UI.LayoutElement>().flexibleWidth = 1f;
            MenuUiKit.CreateButton("VictoryMenuBtn", vBtns, "MAIN MENU", () =>
            {
                _victoryOverlay.SetActive(false);
                _hexWorld?.Turns?.EndMatch();
                _hexWorld?.HideWorld();
                ShowScreen(MenuScreen.Main);
            }, primary: false, height: 48f, fontSize: 16f).GetComponent<UnityEngine.UI.LayoutElement>().flexibleWidth = 1f;
            _victoryOverlay = vScrim.gameObject;
            _victoryOverlay.SetActive(false);

            return root.gameObject.AddComponent<MenuUiKit.MenuPageAnimator>();
        }

        private static void ToggleDetailPanel(GameObject panel)
        {
            if (panel != null) panel.SetActive(!panel.activeSelf);
        }

        private void HandleHoveredTileChanged(HexTileData tile)
        {
            if (_hexWorld != null && _hexWorld.HasSelectedTile) return;
            UpdateHexInspector(tile);
        }

        private void HandleTileClicked(HexTileData tile)
        {
            if (_hexInspectorPanel != null) _hexInspectorPanel.SetActive(true);
            UpdateHexInspector(tile);
        }

        private void UpdateHexInspector(HexTileData tile)
        {
            if (_hexInspectorText == null) return;
            HexVisibilityState vis = HexFogOfWarSystem.Instance != null
                ? HexFogOfWarSystem.Instance.GetVisibility(tile.Q, tile.R)
                : HexVisibilityState.Visible;

            if (vis == HexVisibilityState.Unexplored)
            {
                _hexInspectorText.text =
                    $"HEX ({tile.Q}, {tile.R})  ·  [UNEXPLORED SHROUD]\n" +
                    $"FOG OF WAR ACTIVE — Advance Infantry, Air, or Space units to scout this sector.";
                return;
            }

            BiomeSpec spec = BiomeRules.GetSpec((int)tile.Biome);
            string visTag = vis == HexVisibilityState.Visible ? "VISIBLE" : "EXPLORED MEMORY";
            string unitsLine = (vis == HexVisibilityState.Visible && _hexWorld != null)
                ? _hexWorld.Occupancy.DescribeHexOccupants(tile.Q, tile.R)
                : "NO LIVE RECON (LAST KNOWN TERRAIN)";

            // Rich Movement, Road & Natural Path stats breakdown
            string routeNote;
            if (tile.RoadTier == 2) routeNote = "PAVED HIGHWAY (+185% SPEED · 0.35 COST)";
            else if (tile.RoadTier == 1) routeNote = "STONE ROAD (+100% SPEED · 0.50 COST)";
            else if (tile.RoadTier == 3) routeNote = "DAMAGED ROAD (1.15 COST)";
            else if (tile.HasNaturalPath) routeNote = "NATURAL PATH (+54% SPEED · 0.65 COST)";
            else if (tile.HasBridge) routeNote = "BRIDGE CROSSING (1.00 COST)";
            else if (tile.IsFord) routeNote = "RIVER FORD (GROUND PASSABLE)";
            else if (tile.IsImpassableForGround) routeNote = tile.IsWaterNavigable ? "NAVAL / AIR ONLY (GROUND BLOCKED)" : "GROUND IMPASSABLE";
            else routeNote = $"GND {spec.groundMoveCost:0.0} / INF {spec.infantryMoveCost:0.0}";

            // Defense & Vision stats
            string defNote = tile.CoverLabel;
            if (spec.visionBonus != 0 || spec.sightBlockLevels > 0 || spec.productionMultiplier > 1.01f)
            {
                string visMod = spec.visionBonus != 0 ? $" · VIS {(spec.visionBonus > 0 ? "+" : "")}{spec.visionBonus}" : "";
                string blkMod = spec.sightBlockLevels > 0 ? $" · SIGHT BLOCK +{spec.sightBlockLevels}LV" : "";
                string prodMod = spec.productionMultiplier > 1.01f ? $" · YIELD {spec.productionMultiplier:0.0}x" : "";
                defNote += $"{visMod}{blkMod}{prodMod}";
            }

            WeatherAndWindSystem wSys = _hexWorld != null && _hexWorld.Weather != null ? _hexWorld.Weather : WeatherAndWindSystem.Instance;
            string skyLine = wSys != null ? wSys.LocalWeatherLabel(tile.Q, tile.R) : "CLEAR & DRY";

            BattlefieldCameraLayer camLayer = _hexWorld != null ? _hexWorld.ActiveCameraLayer : BattlefieldCameraLayer.Ground;
            string stratumLine;
            if (camLayer == BattlefieldCameraLayer.Orbital)
            {
                OrbitalObstacleType obs = HexMath.SampleOrbitalObstacle(_hexWorld.ActiveSeed, tile.Q, tile.R);
                stratumLine = $"ORBITAL (28m): {HexMath.OrbitalObstacleLabel(obs)}";
            }
            else if (camLayer == BattlefieldCameraLayer.Underground)
            {
                string subStatus = tile.IsLavaHazard ? "SUBSURFACE MAGMA POCKET (IMPASSABLE)"
                                 : (tile.Biome == HexBiome.DeepOcean ? "OCEAN TRENCH FLOOR (IMPASSABLE)"
                                 : (tile.HasTunnelMound ? "CARVED TUNNEL CONDUIT (-1 TILE DEPTH)" : "DIGGABLE SUBSTRATE (-1 TILE DEPTH)"));
                stratumLine = $"X-RAY (-1 TILE / -1.7m): {subStatus}";
            }
            else
            {
                stratumLine = $"WEATHER/SKY: {skyLine}";
            }

            NaturalDisasterSystem dSys = _hexWorld != null && _hexWorld.Disasters != null ? _hexWorld.Disasters : NaturalDisasterSystem.Instance;
            string disasterNote = dSys != null ? dSys.DescribeDisasterAtHex(new Vector2Int(tile.Q, tile.R)) : null;
            string bldEcoNote = "";
            if (tile.HasBuilding && tile.BuildingType != HexBuildingType.None)
            {
                int rp = MatchEconomyAndVictorySystem.BuildingRpIncome(tile.BuildingType);
                string own = _hexWorld?.Economy != null ? _hexWorld.Economy.DescribeBuildingOwnership(tile.BuildingAnchorHex) : "NEUTRAL";
                string vpBonus = tile.BuildingType == HexBuildingType.CitadelHQ3Hex ? " + 1 VP/T" : "";
                bldEcoNote = $"\n6. ECONOMY: +{rp} RP/TURN{vpBonus} · {own}";
            }
            string disasterLine = string.IsNullOrEmpty(disasterNote) ? "" : $"\n7. HAZARD: {disasterNote}";

            _hexInspectorText.text =
                $"HEX ({tile.Q}, {tile.R}) · {spec.name.ToUpperInvariant()} (LV {tile.Elevation}) · [{visTag}]\n" +
                $"1. MOVE/PATH: {routeNote} · PROPS: {tile.TerrainPropLabel}\n" +
                $"2. COMBAT/STATS: {defNote}\n" +
                $"3. UNITS: {unitsLine}\n" +
                $"4. {stratumLine}{bldEcoNote}{disasterLine}" +
                BaseLine(tile);
        }

        /// <summary>Tile resource, who owns the territory, and any player-built building on it.</summary>
        private string BaseLine(HexTileData tile)
        {
            BaseBuildingSystem bases = _hexWorld != null ? _hexWorld.Bases : null;
            if (bases == null) return "";
            var hex = new Vector2Int(tile.Q, tile.R);
            int owner = bases.OwnerOf(hex);
            string own = owner < 0 ? "UNCLAIMED" : (owner == InfiniteHexWorld.LocalTeamId ? "YOUR TERRITORY" : "ENEMY TERRITORY");
            string line = $"\n6. RESOURCE: {BaseBuildingSystem.ResourceLabel(bases.ResourceAt(hex))}  ·  {own}";
            PlacedBuilding b = bases.BuildingAt(hex);
            if (b != null)
            {
                BaseBuildingSpec spec = BaseBuildingRules.Spec(b.type);
                line += $"  ·  {(spec != null ? spec.label : "BUILDING")} {(b.Complete ? "(DONE)" : $"({b.turnsLeft} TURN(S) LEFT)")}";
            }
            RoadTileRecord rd = bases.RoadAt(hex);
            if (rd != null)
            {
                string roadStatus = rd.Complete ? RoadNetworkRules.RoadLabel(rd.tier) : $"{RoadNetworkRules.RoadLabel(rd.targetTier)} ({rd.turnsLeft}T)";
                line += $"  ·  ROAD: {roadStatus} [{rd.hp}/{rd.maxHp} HP]";
            }
            if (_hexWorld.PendingRoadLay && _hexWorld.SelectedUnit != null)
            {
                bool ok = bases.CanLayRoad(_hexWorld.SelectedUnit.TeamId, hex, _hexWorld.SelectedUnit.AnchorHex,
                    InfiniteHexWorld.IsRoadLayer(_hexWorld.SelectedUnit), InfiniteHexWorld.IsBuilder(_hexWorld.SelectedUnit),
                    _hexWorld.SelectedUnit.VeterancyRank >= 3, out RoadTier rt, out int rCost, out int rTurns, out string rWhy);
                line += ok ? $"  ·  CAN LAY {RoadNetworkRules.RoadLabel(rt)} ({rCost}S, {rTurns}T)" : $"  ·  NO ROAD: {rWhy}";
            }
            else if (_hexWorld.PendingRoadRaid && _hexWorld.SelectedUnit != null)
            {
                bool enemyRoad = rd != null && rd.Complete && rd.tier != RoadTier.None && rd.tier != RoadTier.Damaged && rd.ownerTeamId != _hexWorld.SelectedUnit.TeamId;
                line += enemyRoad ? "  ·  LMB: RAID ROAD" : "  ·  NO ENEMY ROAD HERE";
            }
            else if (_hexWorld.PendingBuild != BaseBuildingType.None && _hexWorld.SelectedUnit != null)
            {
                bool ok = bases.CanPlace(_hexWorld.SelectedUnit.TeamId, _hexWorld.PendingBuild, hex, _hexWorld.SelectedUnit.AnchorHex, out string why);
                line += ok ? "  ·  CAN BUILD HERE" : $"  ·  CAN'T BUILD: {why}";
            }
            return line;
        }

        private void SwitchBattleCameraLayer(BattlefieldCameraLayer layer)
        {
            _hexWorld?.SetCameraLayer(layer);
            UpdateLayerViewButtons(layer);
        }

        private void UpdateLayerViewButtons(BattlefieldCameraLayer active)
        {
            for (int i = 0; i < _layerViewButtons.Length; i++)
            {
                if (_layerViewButtons[i] == null) continue;
                bool isActive = (i == (int)active);
                Color bg = isActive ? FactionCommandPalette.BrassGold : FactionCommandPalette.UiCardFill;
                MenuUiKit.SetButtonColors(_layerViewButtons[i], bg,
                    isActive ? FactionCommandPalette.BrassBright : FactionCommandPalette.UiCardHover);
                TextMeshProUGUI txt = _layerViewButtons[i].GetComponentInChildren<TextMeshProUGUI>();
                if (txt != null)
                    txt.color = isActive ? FactionCommandPalette.VoidInk : FactionCommandPalette.IvoryLight;
            }
            if (_otsReticleRoot != null)
            {
                bool showOts = (active == BattlefieldCameraLayer.ThirdPerson);
                _otsReticleRoot.SetActive(showOts);
                if (showOts) UpdateOtsReticleHud();
            }
            if (_orbitalDeployPanel != null)
                _orbitalDeployPanel.SetActive(active == BattlefieldCameraLayer.Orbital);
        }

        private static UnityEngine.UI.Image CreateReticleTick(Transform parent, string name, Vector2 anchoredPos, Vector2 size)
        {
            UnityEngine.UI.Image img = MenuUiKit.CreatePanel(name, parent, FactionCommandPalette.TacticalTeal);
            img.raycastTarget = false;
            img.rectTransform.anchorMin = new Vector2(0.5f, 0.5f);
            img.rectTransform.anchorMax = new Vector2(0.5f, 0.5f);
            img.rectTransform.pivot = new Vector2(0.5f, 0.5f);
            img.rectTransform.anchoredPosition = anchoredPos;
            img.rectTransform.sizeDelta = size;
            return img;
        }

        private void UpdateOtsReticleHud()
        {
            InfantryThirdPersonAimSystem ots = _hexWorld != null ? _hexWorld.OtsAim : InfantryThirdPersonAimSystem.Instance;
            if (ots == null) return;
            bool isGrenade = ots.WeaponMode == OtsWeaponMode.Grenade;
            bool hasLock = ots.AimedEnemy != null;
            bool outOfReach = !hasLock && ots.OutOfReachEnemy != null;
            string weaponLabel = ots.ActiveTrooper != null ? ots.Weapon.Label : "RIFLE BURST";
            string shots = ots.ActiveTrooper != null ? $"{ots.ShotsRemaining}/{ots.Weapon.ShotsPerRound} SHOTS" : "";

            Color retCol = hasLock ? FactionCommandPalette.SignalCrimson
                         : (outOfReach ? FactionCommandPalette.MutedAsh
                         : (isGrenade ? FactionCommandPalette.BrassBright : FactionCommandPalette.TacticalTeal));
            if (_otsReticleParts != null)
            {
                for (int i = 0; i < _otsReticleParts.Length; i++)
                    if (_otsReticleParts[i] != null) _otsReticleParts[i].color = retCol;
            }
            if (_otsReticleLabel != null)
            {
                _otsReticleLabel.color = retCol;
                if (isGrenade)
                    _otsReticleLabel.text = $"GRENADE ARC AIM  ·  [LMB] THROW FRAG  ·  [G] SWITCH TO RIFLE  ·  {shots}";
                else if (hasLock)
                    _otsReticleLabel.text = $"TARGET LOCK: {ots.AimedEnemy.DisplayName.ToUpperInvariant()} ({ots.AimDistanceMeters:0.0}m)  ·  [LMB] {weaponLabel}  ·  {shots}";
                else if (outOfReach)
                    _otsReticleLabel.text = $"{ots.OutOfReachEnemy.DisplayName.ToUpperInvariant()}: {ots.OutOfReachReason}";
                else
                    _otsReticleLabel.text = $"MANUAL {weaponLabel} ({ots.AimDistanceMeters:0.0}m)  ·  [RMB/WASD] AIM  ·  {shots}";

                // Planning: show where the round will really land with this turn's wind and weather.
                SimultaneousTurnManager turns = _hexWorld != null ? _hexWorld.Turns : null;
                if (turns != null && turns.CapturesOrders && !string.IsNullOrEmpty(turns.AimPreviewText))
                    _otsReticleLabel.text += "\n" + turns.AimPreviewText + "  ·  [LMB] PLAN SHOT";
            }
            if (_btnOtsGrenade != null)
            {
                _btnOtsGrenade.gameObject.SetActive(ots.CanUseGrenades);
                TextMeshProUGUI lbl = _btnOtsGrenade.GetComponentInChildren<TextMeshProUGUI>();
                if (lbl != null) lbl.text = isGrenade ? "[G] SWITCH TO RIFLE" : "[G] AIM GRENADE ARC";
            }
        }

        private void UpdateUnitCommandCard(TacticalUnitController unit, string feedback)
        {
            UpdateWeatherAndFogHud();
            bool hasSelection = unit != null || (_hexWorld != null && _hexWorld.SelectedUnits.Count > 0);
            if (!hasSelection || !InfiniteHexWorld.CanPlaceBuildings(unit))
            {
                if (_buildPanel != null && _buildPanel.activeSelf) _buildPanel.SetActive(false);
            }

            if (_unitDetailStatsText != null)
            {
                if (unit == null)
                {
                    _unitDetailStatsText.text = string.IsNullOrEmpty(feedback)
                        ? "NO UNIT SELECTED\nLMB click or drag-box a unit, or use [N] to step through units needing orders."
                        : $"FEEDBACK: {feedback}\nLMB click a unit or press [N] to continue.";
                }
                else
                {
                    string apTag = unit.CanActThisTurn ? $"AP: {unit.ActionsRemaining}/1" : "AP: 0/1 (ACTED)";
                    bool isHq = string.Equals(unit.Profile?.role, "HQ", StringComparison.OrdinalIgnoreCase);
                    string star = string.IsNullOrEmpty(unit.StarBadgeText) ? "" : $"  {unit.StarBadgeText}";
                    string extra = unit.Profile.domainLayer == UnitDomainLayer.Subterranean ? $" · {unit.BurrowDepthLabel}" : "";
                    string airWx = LayerCombatRules.AirWeatherLabel(LayerCombatRules.AirWeatherSeverity(unit));
                    if (!string.IsNullOrEmpty(airWx)) extra += $" · {airWx}";
                    if (unit.OrbitalState.requiresFuel)
                        extra += $" · FUEL {unit.OrbitalState.fuel}/{unit.OrbitalState.maxFuel}";
                    else if (unit.OrbitalState.isSpaceStation)
                        extra += unit.OrbitalState.deorbitCountdown > 0 ? $" · DEORBIT {unit.OrbitalState.deorbitCountdown}T!" : $" · SUPPLY {unit.OrbitalState.supplyTurnsRemaining}T";
                    if (unit.VeterancyRank >= 3 && unit.Profile.rank3Perk > 0)
                        extra += $" · {VeterancyRules.PerkDisplayName((Rank3Perk)unit.Profile.rank3Perk)}";
                    if (isHq && _hexWorld?.Bases?.GetCommandCenter(unit.TeamId) is CommandCenterState cc)
                        extra = cc.tier >= 3
                            ? $" · {cc.TierSummary} [{cc.cornerTurrets[0]}/{cc.cornerTurrets[1]}/{cc.cornerTurrets[2]}/{cc.cornerTurrets[3]}]"
                            : $" · {cc.TierSummary}";

                    int selCount = _hexWorld != null ? _hexWorld.SelectedUnits.Count : 1;
                    string grpNote = selCount > 1 ? $"  (+{selCount - 1} IN GROUP)" : "";
                    string fbLine = string.IsNullOrEmpty(feedback) ? "" : $"\nSTATUS: {feedback}";
                    _unitDetailStatsText.text =
                        $"{unit.DisplayName.ToUpperInvariant()}{star}{grpNote}   [{apTag} · {unit.CurrentWounds}/{unit.MaxWounds} HP]\n" +
                        $"LAYER: {unit.Profile.domainLayer.ToString().ToUpperInvariant()} · MOVE: {HexOccupancyGrid.TraversalLimitLabel(unit.Profile)}{extra}\n" +
                        $"HEX: ({unit.AnchorHex.x}, {unit.AnchorHex.y}) · STANCE: {unit.Stance.ToString().ToUpperInvariant()}{fbLine}";
                }
            }

            RebuildContextCommandGrid(unit);
            RefreshWalkthroughHud();
            UpdatePhaseDisplay();
        }

        private void RebuildContextCommandGrid(TacticalUnitController u)
        {
            if (_contextGridRoot == null || _contextGridButtonsRoot == null) return;
            for (int i = _contextGridButtonsRoot.childCount - 1; i >= 0; i--)
                Destroy(_contextGridButtonsRoot.GetChild(i).gameObject);

            IReadOnlyList<TacticalUnitController> group = _hexWorld?.SelectedUnits;
            int count = group != null ? group.Count : (u != null ? 1 : 0);
            if (count <= 0 || u == null)
            {
                _contextGridRoot.SetActive(false);
                return;
            }
            _contextGridRoot.SetActive(true);

            if (count > 1)
            {
                AddGridBtn($"GROUP ({count})", () => { }, primary: false);
                AddGridBtn("ATTACK", () => _hexWorld?.ExecuteSelectedUnitAction("FIRE"), primary: true);
                AddGridBtn("HOLD [H]", () =>
                {
                    if (_hexWorld?.Turns != null && group != null)
                        for (int i = 0; i < group.Count; i++) _hexWorld.Turns.HoldUnitThisTurn(group[i]);
                    AdvanceWalkthrough(jumpCamera: true);
                }, primary: false);
                AddGridBtn("CLEAR [DEL]", () =>
                {
                    if (_hexWorld?.Turns != null && group != null)
                        for (int i = 0; i < group.Count; i++) _hexWorld.Turns.ClearOrdersFor(group[i]);
                    RefreshWalkthroughHud();
                }, primary: false);
                AddGridBtn("INFO [U]", () => ToggleDetailPanel(_unitDetailPanel), primary: false);
                return;
            }

            bool isBuilder = InfiniteHexWorld.CanPlaceBuildings(u);
            bool isEng = InfiniteHexWorld.IsCombatEngineer(u);
            bool isRoadLayer = InfiniteHexWorld.IsRoadLayer(u);
            bool isHq = string.Equals(u.Profile?.role, "HQ", StringComparison.OrdinalIgnoreCase);

            if (isHq)
            {
                AddGridBtn("UPGRADE HQ", () =>
                {
                    if (_hexWorld?.Bases != null)
                    {
                        _hexWorld.Bases.TryUpgradeCommandCenter(u.TeamId, out string msg);
                        _hexWorld.PostFeedback(msg);
                        RefreshMatchEconomyAndVictoryHud();
                        RebuildContextCommandGrid(u);
                    }
                }, primary: true);
                CommandCenterState ccHq = _hexWorld?.Bases?.GetCommandCenter(u.TeamId);
                AddGridBtn($"CORNER {_selectedHqCornerIdx + 1}/4", () =>
                {
                    _selectedHqCornerIdx = (_selectedHqCornerIdx + 1) % 4;
                    RebuildContextCommandGrid(u);
                }, primary: false);
                if (ccHq != null && ccHq.tier >= 3)
                {
                    AddGridBtn($"C{_selectedHqCornerIdx + 1}: {ccHq.cornerTurrets[_selectedHqCornerIdx]}", () =>
                    {
                        if (_hexWorld?.Bases != null)
                        {
                            CommandCenterState cur = _hexWorld.Bases.GetCommandCenter(u.TeamId);
                            UnitTargetClass nextCls = (UnitTargetClass)(((int)cur.cornerTurrets[_selectedHqCornerIdx] + 1) % 5);
                            _hexWorld.Bases.SetCommandCenterCornerTurret(u.TeamId, _selectedHqCornerIdx, nextCls, out string msg);
                            _hexWorld.PostFeedback(msg);
                            RebuildContextCommandGrid(u);
                        }
                    }, primary: false);
                }
            }
            else if (isRoadLayer)
            {
                AddGridBtn("LAY ROAD", () => _hexWorld?.BeginRoadPlacement(), primary: true);
            }
            else if (isBuilder)
            {
                AddGridBtn(isEng ? "DEFENSES" : "BUILD", () =>
                {
                    if (_buildPanel == null) return;
                    bool open = !_buildPanel.activeSelf;
                    _buildPanel.SetActive(open);
                    if (open) RebuildBuildDrawerItems();
                }, primary: true);
                AddGridBtn("BRIDGE", () => _hexWorld?.BeginBuildPlacement(BaseBuildingType.Bridge), primary: false);
                if (!isEng) AddGridBtn("LAY ROAD", () => _hexWorld?.BeginRoadPlacement(), primary: false);
            }
            else
            {
                AddGridBtn(u.Profile.unitClass == UnitClass.Space ? "BARRAGE" : "FIRE [LMB]", () => _hexWorld?.ExecuteSelectedUnitAction("FIRE"), primary: true);
                if (_hexWorld?.Bases != null && _hexWorld.Bases.HasEnemyRoadNear(u.TeamId, u.AnchorHex, out _))
                    AddGridBtn("RAID ROAD", () => _hexWorld?.BeginRoadRaid(), primary: false);

                if (u.Profile.canTransitLayers)
                {
                    AddGridBtn(u.Profile.domainLayer == UnitDomainLayer.Air ? "TO ORBIT" : "LIFT OFF", () => _hexWorld?.ExecuteSelectedUnitAction("ASCEND"), primary: false);
                    AddGridBtn(u.Profile.domainLayer == UnitDomainLayer.Space ? "DE-ORBIT" : "LAND", () => _hexWorld?.ExecuteSelectedUnitAction("DESCEND"), primary: false);
                }
                else if (u.Profile.domainLayer == UnitDomainLayer.Subterranean)
                {
                    AddGridBtn(u.Stance == UnitStance.Burrowed ? u.DigSlopeLabel : "ENTER TILE", () => _hexWorld?.ExecuteSelectedUnitAction(u.Stance == UnitStance.Burrowed ? "DIG_DOWN" : "ENTER_TILE"), primary: false);
                    AddGridBtn("45° ANGLE", () => _hexWorld?.ExecuteSelectedUnitAction("CYCLE_DIG_ANGLE"), primary: false);
                }
                else
                {
                    string secLbl = u.Profile.domainLayer == UnitDomainLayer.Naval ? "BROADSIDE"
                        : (u.Profile.canTakeCover ? (_hexWorld != null && !HexMath.SampleTile(_hexWorld.ActiveSeed, _hexWorld.ActivePreset, u.AnchorHex.x, u.AnchorHex.y).HasCoverTerrain ? "DEPLOY COVER" : "TAKE COVER")
                        : (u.Profile.domainLayer == UnitDomainLayer.Ground ? "HULL DOWN" : "OVERWATCH"));
                    string secKey = u.Profile.domainLayer == UnitDomainLayer.Naval ? "BROADSIDE"
                        : (u.Profile.canTakeCover ? "COVER"
                        : (u.Profile.domainLayer == UnitDomainLayer.Ground ? "BRACE" : "OVERWATCH"));
                    AddGridBtn(secLbl, () => _hexWorld?.ExecuteSelectedUnitAction(secKey), primary: false);
                    if (u.Profile.canGoProne) AddGridBtn("PRONE", () => _hexWorld?.ExecuteSelectedUnitAction("PRONE"), primary: false);
                }
            }

            if (u.Profile.unitClass == UnitClass.Infantry)
                AddGridBtn("GRENADE [G]", () => { _hexWorld?.OtsAim?.ToggleWeaponMode(); UpdateOtsReticleHud(); }, primary: false);

            AddGridBtn("CLEAR [DEL]", () => { _hexWorld?.Turns?.ClearOrdersFor(u); RefreshWalkthroughHud(); }, primary: false);
            AddGridBtn("INFO [U]", () => ToggleDetailPanel(_unitDetailPanel), primary: false);
        }

        private void AddGridBtn(string label, Action onClick, bool primary)
        {
            UnityEngine.UI.Button btn = MenuUiKit.CreateButton("Ctx_" + label, _contextGridButtonsRoot, label, onClick, primary: primary, height: 34f, fontSize: 10.5f);
            UnityEngine.UI.LayoutElement le = btn.GetComponent<UnityEngine.UI.LayoutElement>();
            if (le != null) { le.minWidth = 68f; le.flexibleWidth = 1f; }
        }

        private void AdvanceWalkthrough(bool jumpCamera)
        {
            SimultaneousTurnManager turns = _hexWorld?.Turns;
            if (turns == null) { RefreshWalkthroughHud(); return; }
            TacticalUnitController next = turns.GetNextWalkthroughUnit(_hexWorld?.SelectedUnit);
            if (next != null)
            {
                _hexWorld?.SelectGroup(new List<TacticalUnitController> { next }, "NEXT UNIT");
                if (jumpCamera) _backdrop?.FocusBattleCameraSmooth(next.transform.position);
            }
            RefreshWalkthroughHud();
        }

        private void RefreshWalkthroughHud()
        {
            if (_walkthroughPromptText == null) return;
            SimultaneousTurnManager turns = _hexWorld?.Turns;
            if (turns == null || !turns.IsMatchActive)
            {
                _walkthroughPromptText.text = "MATCH INACTIVE";
                if (_walkNextLabel != null) _walkNextLabel.text = "NEXT [N]";
                return;
            }
            if (turns.Phase == TurnLoopPhase.PickingStart || turns.Phase == TurnLoopPhase.WaitingForStarts)
            {
                _walkthroughPromptText.text = turns.DetailLine;
                if (_walkNextLabel != null) _walkNextLabel.text = "PICK HEX";
                return;
            }
            if (turns.Phase != TurnLoopPhase.Planning && turns.Phase != TurnLoopPhase.WaitingForPlayers)
            {
                _walkthroughPromptText.text = turns.StatusLine;
                return;
            }

            List<int> ids = turns.LocalWalkthroughUnitIds();
            int remaining = turns.Walkthrough.RemainingCount(ids);
            int total = ids.Count;
            bool allDone = remaining == 0 && total > 0;
            if (allDone)
            {
                _walkthroughPromptText.color = FactionCommandPalette.ConfirmEmerald;
                _walkthroughPromptText.text = $"ALL {total} UNITS HANDLED — CLICK READY OR REVIEW [N]";
            }
            else
            {
                _walkthroughPromptText.color = FactionCommandPalette.HaloIce;
                string curName = _hexWorld?.SelectedUnit != null ? _hexWorld.SelectedUnit.DisplayName.ToUpperInvariant() : "NONE";
                _walkthroughPromptText.text = $"{remaining}/{total} NEED ORDERS  ·  ACTIVE: {curName}  ·  RMB MOVE/ATK  ·  [H] HOLD  ·  [K] SKIP";
            }
            if (_walkNextLabel != null) _walkNextLabel.text = remaining > 0 ? $"NEXT [N] ({remaining})" : "NEXT [N]";
            if (_btnWalkHold != null) _btnWalkHold.interactable = _hexWorld?.SelectedUnit != null;
            if (_btnWalkSkip != null) _btnWalkSkip.interactable = _hexWorld?.SelectedUnit != null;
        }

        private void RefreshWalkthroughPulse()
        {
            if (_btnReady == null) return;
            SimultaneousTurnManager turns = _hexWorld?.Turns;
            if (turns == null || !turns.IsMatchActive) return;

            bool ready = turns.IsPlayerReady(turns.LocalPlayerId);
            TextMeshProUGUI rTxt = _btnReady.GetComponentInChildren<TextMeshProUGUI>();
            if (turns.Phase != TurnLoopPhase.Planning && turns.Phase != TurnLoopPhase.WaitingForPlayers && turns.Phase != TurnLoopPhase.RedoPrompt)
            {
                MenuUiKit.SetButtonColors(_btnReady, FactionCommandPalette.UiCardFill, FactionCommandPalette.UiCardHover);
                if (rTxt != null) rTxt.color = FactionCommandPalette.IvoryLight;
                return;
            }
            if (ready)
            {
                MenuUiKit.SetButtonColors(_btnReady, FactionCommandPalette.ConfirmEmerald, FactionCommandPalette.TacticalTeal);
                if (rTxt != null) rTxt.color = FactionCommandPalette.VoidInk;
                return;
            }

            List<int> ids = turns.LocalWalkthroughUnitIds();
            if (turns.Walkthrough.AllUnitsHandled(ids))
            {
                float p = 0.5f + 0.5f * Mathf.Sin(Time.unscaledTime * 5f);
                Color baseCol = Color.Lerp(FactionCommandPalette.BrassGold, FactionCommandPalette.BrassBright, p);
                MenuUiKit.SetButtonColors(_btnReady, baseCol, FactionCommandPalette.BrassBright);
                if (rTxt != null) rTxt.color = FactionCommandPalette.VoidInk;
            }
            else
            {
                MenuUiKit.SetButtonColors(_btnReady, FactionCommandPalette.BrassGold, FactionCommandPalette.BrassBright);
                if (rTxt != null) rTxt.color = FactionCommandPalette.VoidInk;
            }
        }

        private void RefreshOrderMarkerTooltip()
        {
            if (_markerTooltipPanel == null || _markerTooltipText == null) return;
            TurnOrderMarkerSystem markers = TurnOrderMarkerSystem.Instance;
            bool show = markers != null && markers.HasHoveredMarker;
            if (_markerTooltipPanel.activeSelf != show) _markerTooltipPanel.SetActive(show);
            if (!show) return;

            _markerTooltipText.text = markers.HoveredTooltip;
            if (Mouse.current != null && _markerTooltipPanel.transform is RectTransform rt)
            {
                Vector2 mPos = Mouse.current.position.ReadValue();
                float sx = Screen.width > 0 ? 1920f / Screen.width : 1f;
                float sy = Screen.height > 0 ? 1080f / Screen.height : 1f;
                rt.anchoredPosition = new Vector2(Mathf.Clamp(mPos.x * sx + 16f, 12f, 1540f), Mathf.Clamp(mPos.y * sy + 18f, 12f, 1020f));
            }
        }

        private GameObject BuildPauseOverlay(Transform parent)
        {
            UnityEngine.UI.Image scrim = MenuUiKit.CreatePanel("PauseOverlay", parent, FactionCommandPalette.UiOverlayDim);
            scrim.raycastTarget = true;
            MenuUiKit.StretchFill(scrim.rectTransform);

            UnityEngine.UI.Image card = MenuUiKit.CreatePanel("PauseCard", scrim.transform, FactionCommandPalette.UiPanelScrim, FactionCommandPalette.UiBorderBrass, 2f);
            card.rectTransform.anchorMin = new Vector2(0.5f, 0.5f);
            card.rectTransform.anchorMax = new Vector2(0.5f, 0.5f);
            card.rectTransform.pivot = new Vector2(0.5f, 0.5f);
            card.rectTransform.sizeDelta = new Vector2(460f, 360f);

            UnityEngine.UI.VerticalLayoutGroup vlg = card.gameObject.AddComponent<UnityEngine.UI.VerticalLayoutGroup>();
            vlg.padding = new RectOffset(32, 32, 28, 28);
            vlg.spacing = 14f;
            vlg.childControlWidth = true;
            vlg.childControlHeight = true;
            vlg.childForceExpandHeight = false;

            TextMeshProUGUI hdr = MenuUiKit.CreateText("PauseHeader", card.transform, "COMMAND PAUSED", 28f, FactionCommandPalette.BrassGold, FontStyles.Bold, TextAlignmentOptions.Center);
            hdr.gameObject.AddComponent<UnityEngine.UI.LayoutElement>().preferredHeight = 42f;

            MenuUiKit.CreateButton("ResumeBtn", card.transform, "RESUME TABLETOP", () => TogglePause(false), primary: true, height: 52f, fontSize: 18f);
            MenuUiKit.CreateButton("PauseSettingsBtn", card.transform, "SETTINGS", () =>
            {
                _pauseOverlay.SetActive(false);
                OpenSettings(MenuScreen.TabletopStaging);
            }, primary: false, height: 50f, fontSize: 17f);
            MenuUiKit.CreateButton("ReturnMainBtn", card.transform, "RETURN TO MAIN MENU", () =>
            {
                TogglePause(false);
                ShowScreen(MenuScreen.Main);
            }, primary: false, height: 50f, fontSize: 17f, isBack: true);
            MenuUiKit.CreateButton("QuitFromPauseBtn", card.transform, "QUIT GAME", QuitGame, primary: false, height: 46f, fontSize: 16f, isBack: true);

            return scrim.gameObject;
        }

        // ==================================================================== ANIMATED NAVIGATION
        public void ShowScreen(MenuScreen target, bool instant = false)
        {
            MenuScreen previous = ActiveScreen;
            ActiveScreen = target;
            IsPaused = false;
            Time.timeScale = 1f;
            if (_pauseOverlay != null) _pauseOverlay.SetActive(false);

            // Forward from Main slides old screen left & new screen in from right; returning to Main reverses cleanly
            bool goingBackToMain = (target == MenuScreen.Main && previous != MenuScreen.Main);
            float outX = goingBackToMain ? 160f : -160f;
            float inX = goingBackToMain ? -160f : 160f;

            foreach (KeyValuePair<MenuScreen, MenuUiKit.MenuPageAnimator> kvp in _pages)
            {
                if (kvp.Value == null) continue;
                if (kvp.Key == target) kvp.Value.Show(instant, inX);
                else kvp.Value.Hide(instant || kvp.Key != previous, outX);
            }

            bool keepBattleAlive = _settingsOverBattle &&
                (target == MenuScreen.Settings || (target == MenuScreen.TabletopStaging && previous == MenuScreen.Settings));

            if (_backdrop != null)
            {
                if (!keepBattleAlive) _backdrop.SetMenuCameraPreset(target);
                else _backdrop.InteractiveCamera = target == MenuScreen.TabletopStaging;
            }
            if (_music != null && !keepBattleAlive)
                _music.OnScreenChanged(target);
            if (_hexWorld != null && target != MenuScreen.TabletopStaging && !keepBattleAlive)
                _hexWorld.HideWorld();
            if (_hexWorld != null && target != MenuScreen.TabletopStaging && target != MenuScreen.Settings)
                _hexWorld.Turns?.EndMatch();
        }

        private void OpenSettings(MenuScreen returnTo)
        {
            _settingsReturnScreen = returnTo;
            _settingsOverBattle = returnTo == MenuScreen.TabletopStaging;
            RefreshSettingsWidgets();
            ShowScreen(MenuScreen.Settings);
        }

        private void CloseSettings()
        {
            _audio?.PlayBack();
            bool backToBattle = _settingsOverBattle;
            ShowScreen(_settingsReturnScreen);
            _settingsOverBattle = false;
            // Opened from the pause menu: land back on the pause menu, not mid-battle.
            if (backToBattle) TogglePause(true);
        }

        private void EnterTabletopStaging(string title, string matchup, string seed, WorldBiomePreset preset)
        {
            _battleTurn = 1;
            _commandPoints = 1;
            _currentPhase = TurnPhase.Command;
            _worldSeedText = string.IsNullOrWhiteSpace(seed) ? HexMath.GenerateRandomSeedWord() : seed.Trim();
            _hexWorld?.LoadWorld(_worldSeedText, preset);
            BeginTurnLoop(_pendingNetworkMatch);
            _pendingNetworkMatch = false;
            _stageMatchupBase = matchup;
            UpdateLayerViewButtons(BattlefieldCameraLayer.Ground);
            UpdatePhaseDisplay();
            RefreshMatchEconomyAndVictoryHud();
            _minimapController?.ForceRefresh();
            ShowScreen(MenuScreen.TabletopStaging);
        }

        private void EndFullBattleTurn()
        {
            _battleTurn++;
            _commandPoints++;
            _currentPhase = TurnPhase.Command;
            _hexWorld?.AdvanceBattleTurn(_battleTurn);
            UpdatePhaseDisplay();
        }

        private void AdvanceTurnPhase()
        {
            int next = ((int)_currentPhase + 1) % 5;
            if (next == 0)
            {
                _battleTurn++;
                _commandPoints++;
                _hexWorld?.AdvanceBattleTurn(_battleTurn);
            }
            _currentPhase = (TurnPhase)next;
            UpdatePhaseDisplay();
        }

        /// <summary>Starts the simultaneous-turn match: lobby players online, you vs an AI commander offline.</summary>
        private void BeginTurnLoop(bool networked)
        {
            SimultaneousTurnManager turns = _hexWorld != null ? _hexWorld.Turns : null;
            if (turns == null) return;
            if (_turnsHooked != turns)
            {
                if (_turnsHooked != null)
                {
                    _turnsHooked.OnStatusChanged -= UpdatePhaseDisplay;
                    _turnsHooked.OnCombatLogUpdated -= HandleCombatLogUpdated;
                    _turnsHooked.OnPlanningTurnStarted -= HandlePlanningTurnStarted;
                }
                turns.OnStatusChanged += UpdatePhaseDisplay;
                turns.OnCombatLogUpdated += HandleCombatLogUpdated;
                turns.OnPlanningTurnStarted += HandlePlanningTurnStarted;
                _turnsHooked = turns;
            }

            var players = new List<TurnPlayer>();
            int localId = 1;
            if (networked && _vpn != null && _vpn.Role != NetworkRole.Offline && _vpn.Players.Count > 0)
            {
                var lobby = new List<LobbyPlayerState>(_vpn.Players);
                lobby.Sort((a, b) => a.playerId.CompareTo(b.playerId));
                for (int i = 0; i < lobby.Count; i++)
                    players.Add(new TurnPlayer { playerId = lobby[i].playerId, teamId = i, name = lobby[i].commanderName });
                localId = _vpn.LocalPlayerId;
            }
            else
            {
                networked = false;
                players.Add(new TurnPlayer { playerId = 1, teamId = 0, name = GameSettings.CommanderName });
                players.Add(new TurnPlayer { playerId = 2, teamId = 1, name = "Obsidian AI", isAI = true });
            }
            turns.BeginMatch(players, localId, networked);
        }

        private void HandlePlanningTurnStarted() => AdvanceWalkthrough(jumpCamera: true);

        private void UpdatePhaseDisplay()
        {
            SimultaneousTurnManager turns = _hexWorld != null ? _hexWorld.Turns : null;
            if (turns != null && turns.IsMatchActive)
            {
                if (_btnReady != null)
                {
                    TextMeshProUGUI lbl = _btnReady.GetComponentInChildren<TextMeshProUGUI>();
                    if (lbl != null) lbl.text = turns.ReadyButtonLabel;
                    _btnReady.interactable = turns.Phase == TurnLoopPhase.Planning || turns.Phase == TurnLoopPhase.WaitingForPlayers || turns.Phase == TurnLoopPhase.RedoPrompt;
                }
                bool redo = turns.Phase == TurnLoopPhase.RedoPrompt;
                if (_redoPanel != null && _redoPanel.activeSelf != redo) _redoPanel.SetActive(redo);
                if (redo && _redoText != null) _redoText.text = turns.DetailLine;
                if (_btnSkipReplay != null) _btnSkipReplay.gameObject.SetActive(turns.Phase == TurnLoopPhase.Resolving);
                UpdateWeatherAndFogHud();
                RefreshReadyStrip();
                RefreshWalkthroughHud();
                return;
            }
            if (_btnSkipReplay != null && _btnSkipReplay.gameObject.activeSelf) _btnSkipReplay.gameObject.SetActive(false);
            if (_redoPanel != null && _redoPanel.activeSelf) _redoPanel.SetActive(false);
            UpdateWeatherAndFogHud();
            RefreshReadyStrip();
            RefreshWalkthroughHud();
        }

        private void UpdateWeatherAndFogHud()
        {
            bool fogOn = _hexWorld == null || _hexWorld.IsFogEnabled;
            if (_btnFogToggle != null)
            {
                TextMeshProUGUI lbl = _btnFogToggle.GetComponentInChildren<TextMeshProUGUI>();
                if (lbl != null) lbl.text = fogOn ? "FOG: ON" : "FOG: OFF";
            }
            if (_stageDisasterPanel != null && _stageDisasterText != null)
            {
                NaturalDisasterSystem dSys = _hexWorld != null && _hexWorld.Disasters != null ? _hexWorld.Disasters : NaturalDisasterSystem.Instance;
                string msg = dSys != null ? dSys.ActiveDisasterBanner : "";
                bool show = !string.IsNullOrEmpty(msg);
                _stageDisasterPanel.SetActive(show);
                if (show) _stageDisasterText.text = "DISASTER ALERT: " + msg;
            }
        }

        private void RefreshMatchEconomyAndVictoryHud()
        {
            MatchEconomyAndVictorySystem eco = _hexWorld != null ? _hexWorld.Economy : MatchEconomyAndVictorySystem.Instance;
            SimultaneousTurnManager turns = _hexWorld != null ? _hexWorld.Turns : null;
            BaseBuildingSystem bases = _hexWorld != null ? _hexWorld.Bases : BaseBuildingSystem.Instance;
            int localTeam = InfiniteHexWorld.LocalTeamId;

            if (_topResourceBarText != null)
            {
                ResourceStock st = bases != null ? bases.GetStock(localTeam) : default;
                ResourceIncome inc = bases != null ? bases.GetLastIncome(localTeam) : default;
                PopCapSnapshot pop = bases != null && _hexWorld != null
                    ? bases.GetPopSnapshot(localTeam, _hexWorld.Units)
                    : default;

                int turnNum = turns != null && turns.IsMatchActive ? turns.TurnNumber : _battleTurn;
                WeatherAndWindSystem wSys = _hexWorld != null && _hexWorld.Weather != null ? _hexWorld.Weather : WeatherAndWindSystem.Instance;
                string wxShort = wSys != null ? wSys.HudSummary() : "CLEAR";
                string timerPart = (turns != null && turns.HasActivePlanningTimer)
                    ? $" · {Mathf.CeilToInt(turns.PlanningSecondsRemaining) / 60:00}:{Mathf.CeilToInt(turns.PlanningSecondsRemaining) % 60:00}"
                    : "";

                _topResourceBarText.text =
                    $"WOOD {st.wood} (+{inc.wood}) · STONE {st.stone} (+{inc.stone}) · GOLD {st.gold} (+{inc.gold})   ||   " +
                    $"COMBAT {pop.combatSupportUsed}/{pop.combatSupportMax} · LOG {pop.logisticsEngUsed}/{pop.logisticsEngMax} (B:{pop.buildersUsed}/{pop.buildersMax}) · CAP {pop.totalUsed}/{pop.effectiveTotalCap}   ||   " +
                    $"TURN {turnNum}{timerPart} · {wxShort}";
            }

            if (_econDetailText != null && eco != null)
            {
                string sbSummary = eco.BuildScoreboardSummary(localTeam);
                ResourceStock st = bases != null ? bases.GetStock(localTeam) : default;
                ResourceIncome inc = bases != null ? bases.GetLastIncome(localTeam) : default;
                _econDetailText.text = $"{sbSummary}\nSTOCK: WOOD {st.wood} (+{inc.wood}/T) · STONE {st.stone} (+{inc.stone}/T) · GOLD {st.gold} (+{inc.gold}/T)\n" +
                    $"CONTROLLED BUILDINGS: {eco.CountControlledBuildings(localTeam)} · RP: {eco.GetRp(localTeam)} · SEED: {_worldSeedText}";
            }

            if (_victoryOverlay != null && eco != null)
            {
                if (eco.MatchEnded && !_victoryOverlay.activeSelf)
                {
                    bool won = eco.WinningTeamId == localTeam;
                    if (_victoryTitleText != null)
                    {
                        _victoryTitleText.text = eco.WinningTeamId < 0 ? "MUTUAL DESTRUCTION" : (won ? "COMMAND VICTORY" : "COMMAND DEFEAT");
                        _victoryTitleText.color = won ? FactionCommandPalette.ConfirmEmerald : FactionCommandPalette.SignalCrimson;
                    }
                    if (_victoryBodyText != null)
                    {
                        _victoryBodyText.text = $"{eco.VictorySummary}\n\n" +
                            $"FINAL SCORE — YOU: {eco.GetVp(localTeam)}/{eco.TargetVp} VP  ·  ENEMY: {eco.GetVp(localTeam == 0 ? 1 : 0)}/{eco.TargetVp} VP\n" +
                            $"BUILDINGS CONTROLLED: {eco.CountControlledBuildings(localTeam)}  ·  REINFORCEMENT POINTS: {eco.GetRp(localTeam)} RP";
                    }
                    _victoryOverlay.SetActive(true);
                }
                else if (!eco.MatchEnded && _victoryOverlay.activeSelf)
                {
                    _victoryOverlay.SetActive(false);
                }
            }
        }

        private void RefreshReadyStrip()
        {
            SimultaneousTurnManager turns = _hexWorld != null ? _hexWorld.Turns : null;
            MatchEconomyAndVictorySystem eco = _hexWorld != null ? _hexWorld.Economy : MatchEconomyAndVictorySystem.Instance;

            if (_readyStripRoot != null)
            {
                for (int i = _readyStripItems.Count - 1; i >= 0; i--)
                    if (_readyStripItems[i] != null) Destroy(_readyStripItems[i]);
                _readyStripItems.Clear();

                if (turns != null && turns.IsMatchActive && turns.Players != null)
                {
                    for (int i = 0; i < turns.Players.Count; i++)
                    {
                        TurnPlayer p = turns.Players[i];
                        bool rdy = turns.IsPlayerReady(p.playerId);
                        Color bg = rdy ? FactionCommandPalette.WithAlpha(FactionCommandPalette.ConfirmEmerald, 0.35f) : FactionCommandPalette.UiCardFill;
                        Color border = rdy ? FactionCommandPalette.ConfirmEmerald : FactionCommandPalette.UiBorderTeal;
                        UnityEngine.UI.Image badge = MenuUiKit.CreatePanel($"PBadge_{p.playerId}", _readyStripRoot, bg, border, 1f);
                        badge.gameObject.AddComponent<UnityEngine.UI.LayoutElement>().flexibleWidth = 1f;
                        string state = rdy ? "● READY" : (p.isAI ? "○ AI" : "○ PLAN");
                        string shortName = string.IsNullOrEmpty(p.name) ? $"P{p.playerId}" : (p.name.Length > 10 ? p.name.Substring(0, 10) : p.name);
                        TextMeshProUGUI lbl = MenuUiKit.CreateText("Lbl", badge.transform, $"{shortName} {state}", 10f,
                            rdy ? FactionCommandPalette.ConfirmEmerald : FactionCommandPalette.IvoryLight, FontStyles.Bold, TextAlignmentOptions.Center);
                        MenuUiKit.StretchFill(lbl.rectTransform, 3f, 2f, 3f, 2f);
                        _readyStripItems.Add(badge.gameObject);
                    }
                }
            }

            if (_playersDetailText != null && turns != null && turns.Players != null)
            {
                var sb = new StringBuilder();
                for (int i = 0; i < turns.Players.Count; i++)
                {
                    TurnPlayer p = turns.Players[i];
                    bool rdy = turns.IsPlayerReady(p.playerId);
                    int vp = eco != null ? eco.GetVp(p.teamId) : 0;
                    int hqHp = eco != null ? eco.GetHqHp(p.teamId, out int maxHp) : 0;
                    sb.AppendLine($"{p.name} (TEAM {p.teamId + 1}{(p.isAI ? " AI" : "")}) — {(rdy ? "READY" : "PLANNING")} · {vp} VP · HQ {hqHp} HP");
                }
                _playersDetailText.text = sb.ToString().TrimEnd();
            }
        }

        private void ToggleScenarioDrawer()
        {
            if (_scenarioPanel == null) return;
            bool open = !_scenarioPanel.activeSelf;
            _scenarioPanel.SetActive(open);
            if (open && _reinforcePanel != null) _reinforcePanel.SetActive(false);
        }

        private void HandleCombatLogUpdated(List<string> lines)
        {
            if (_combatLogText == null) return;
            if (lines == null || lines.Count == 0)
            {
                _combatLogText.text = "Turn resolved — no observed combat incidents.";
                return;
            }
            var sb = new StringBuilder();
            int start = Math.Max(0, lines.Count - 10);
            for (int i = start; i < lines.Count; i++) sb.Append("• ").AppendLine(lines[i]);
            _combatLogText.text = sb.ToString();
            if (_combatLogPanel != null) _combatLogPanel.SetActive(true);
        }

        private void RebuildBuildDrawerItems()
        {
            if (_buildListRoot == null) return;
            for (int i = _buildListRoot.childCount - 1; i >= 0; i--) Destroy(_buildListRoot.GetChild(i).gameObject);

            bool eng = InfiniteHexWorld.IsCombatEngineer(_hexWorld?.SelectedUnit);
            if (eng != _wasBuiltForEngineer) { _selectedBuildGroupIdx = 0; _wasBuiltForEngineer = eng; }

            var items = new List<BaseBuildingSpec>();
            if (!eng)
            {
                string[] titles = { "EXTRACTORS & HOUSES (BUILDER)", "PRODUCTION BUILDINGS (BUILDER)" };
                int g = Wrap(_selectedBuildGroupIdx, titles.Length);
                if (_buildFilterLabel != null) _buildFilterLabel.text = titles[g];
                foreach (BaseBuildingSpec s in BaseBuildingRules.AllSpecs)
                {
                    if (s.requiresCombatEngineer) continue;
                    bool isProd = s.category == BuildingCategory.Production;
                    if ((g == 0 && !isProd) || (g == 1 && isProd)) items.Add(s);
                }
            }
            else
            {
                string[] titles = { "FIELD DEFENSES (ENGINEER)", "LIGHT TURRETS (ENGINEER)", "MEDIUM TURRETS (ENGINEER)", "HEAVY TURRETS (ENGINEER)" };
                int g = Wrap(_selectedBuildGroupIdx, titles.Length);
                if (_buildFilterLabel != null) _buildFilterLabel.text = titles[g];
                foreach (BaseBuildingSpec s in BaseBuildingRules.AllSpecs)
                {
                    if (!s.requiresCombatEngineer) continue;
                    if ((g == 0 && s.category == BuildingCategory.FieldDefense)
                        || (g == 1 && s.turretTier == 1)
                        || (g == 2 && s.turretTier == 2)
                        || (g == 3 && s.turretTier == 3))
                        items.Add(s);
                }
            }

            int shown = 0;
            foreach (BaseBuildingSpec spec in items)
            {
                if (shown++ >= 9) break;
                BaseBuildingType t = spec.type;
                MenuUiKit.CreateButton($"Build_{t}", _buildListRoot,
                    $"{spec.label}  ({spec.woodCost}W {spec.stoneCost}S {spec.goldCost}G · {spec.buildTurns}T) — {spec.blurb}", () =>
                    {
                        _hexWorld?.BeginBuildPlacement(t);
                        if (_buildPanel != null) _buildPanel.SetActive(false);
                    }, primary: false, height: 30f, fontSize: 10.5f);
            }
        }

        private void RefreshProductionDrawer()
        {
            if (_prodListRoot == null) return;
            for (int i = _prodListRoot.childCount - 1; i >= 0; i--) Destroy(_prodListRoot.GetChild(i).gameObject);

            BaseBuildingType fac = ProductionFacilities[Wrap(_selectedProdFacilityIdx, ProductionFacilities.Length)];
            BaseBuildingSpec facSpec = BaseBuildingRules.Spec(fac);
            BaseBuildingSystem bases = _hexWorld?.Bases ?? BaseBuildingSystem.Instance;
            bool built = bases != null && bases.HasCompletedBuilding(InfiniteHexWorld.LocalTeamId, fac, out _);
            if (_prodFacilityLabel != null)
            {
                string status = built ? "BUILT" : "NOT BUILT";
                _prodFacilityLabel.text = $"{(facSpec != null ? facSpec.label : fac.ToString().ToUpperInvariant())} [{status}]";
            }

            List<RosterUnitSpec> list = RosterCatalogRules.UnitsForBuilding(fac);
            int maxRows = Mathf.Min(list.Count, 12);
            float btnH = maxRows > 8 ? 26f : 31f;
            for (int i = 0; i < maxRows; i++)
            {
                RosterUnitSpec spec = list[i];
                string rid = spec.id;
                string costStr = $"{spec.costRp}RP" + (spec.woodCost > 0 ? $" {spec.woodCost}W" : "") + (spec.stoneCost > 0 ? $" {spec.stoneCost}S" : "") + (spec.goldCost > 0 ? $" {spec.goldCost}G" : "");
                UnityEngine.UI.Button btn = MenuUiKit.CreateButton($"Prod_{rid}", _prodListRoot, $"{spec.displayName}  [{costStr} · POP {spec.popCost}]", () =>
                {
                    if (_hexWorld?.Economy != null)
                    {
                        _hexWorld.Economy.TryProduceUnit(_hexWorld, InfiniteHexWorld.LocalTeamId, rid, out string msg);
                        _hexWorld.PostFeedback(msg);
                        RefreshMatchEconomyAndVictoryHud();
                        RefreshProductionDrawer();
                    }
                }, primary: false, height: btnH, fontSize: 10f);
                btn.interactable = built;
            }
        }

        private void TogglePause(bool pause)
        {
            IsPaused = pause;
            Time.timeScale = pause ? 0f : 1f;
            if (_pauseOverlay != null) _pauseOverlay.SetActive(pause);
            if (_backdrop != null) _backdrop.InteractiveCamera = !pause && ActiveScreen == MenuScreen.TabletopStaging;
        }

        private void QuitGame()
        {
            _vpn?.Shutdown();
#if UNITY_EDITOR
            UnityEditor.EditorApplication.isPlaying = false;
#else
            Application.Quit();
#endif
        }

        // ==================================================================== HELPERS
        private RectTransform CreateSubMenuCard(string name, Transform parent, string title, string subtitle, float width, float height)
        {
            RectTransform root = MenuUiKit.CreateRect(name, parent);
            MenuUiKit.StretchFill(root);

            // Halo: Reach style left-anchored drawer panel so the 3D orbital backdrop stays alive on the right
            UnityEngine.UI.Image card = MenuUiKit.CreatePanel("Card", root, FactionCommandPalette.UiPanelScrim, FactionCommandPalette.UiBorderTeal, 1.5f);
            card.rectTransform.anchorMin = new Vector2(0f, 0.5f);
            card.rectTransform.anchorMax = new Vector2(0f, 0.5f);
            card.rectTransform.pivot = new Vector2(0f, 0.5f);
            card.rectTransform.anchoredPosition = new Vector2(56f, 0f);
            card.rectTransform.sizeDelta = new Vector2(width, height);

            UnityEngine.UI.VerticalLayoutGroup vlg = card.gameObject.AddComponent<UnityEngine.UI.VerticalLayoutGroup>();
            vlg.padding = new RectOffset(36, 36, 26, 26);
            vlg.spacing = 11f;
            vlg.childControlWidth = true;
            vlg.childControlHeight = true;
            vlg.childForceExpandWidth = true;
            vlg.childForceExpandHeight = false;

            TextMeshProUGUI hdr = MenuUiKit.CreateText("Header", card.transform, title, 30f, FactionCommandPalette.HaloIce, FontStyles.Bold);
            hdr.characterSpacing = 5f;
            hdr.gameObject.AddComponent<UnityEngine.UI.LayoutElement>().preferredHeight = 40f;

            TextMeshProUGUI sub = MenuUiKit.CreateText("Subtitle", card.transform, subtitle, 14f, FactionCommandPalette.MutedAsh);
            sub.gameObject.AddComponent<UnityEngine.UI.LayoutElement>().preferredHeight = 32f;

            UnityEngine.UI.Image line = MenuUiKit.CreatePanel("Rule", card.transform, FactionCommandPalette.BrassGold);
            line.gameObject.AddComponent<UnityEngine.UI.LayoutElement>().preferredHeight = 2f;

            return card.rectTransform;
        }

        private static RectTransform CreateRow(Transform parent, float height, float spacing)
        {
            RectTransform row = MenuUiKit.CreateRect("ActionRow", parent);
            row.gameObject.AddComponent<UnityEngine.UI.LayoutElement>().preferredHeight = height;
            UnityEngine.UI.HorizontalLayoutGroup hlg = row.gameObject.AddComponent<UnityEngine.UI.HorizontalLayoutGroup>();
            hlg.spacing = spacing;
            hlg.childControlWidth = true;
            hlg.childControlHeight = true;
            hlg.childForceExpandWidth = false;
            hlg.childForceExpandHeight = true;
            return row;
        }

        private static void CreateActionRow(Transform parent, string primaryLabel, Action onPrimary, Action onBack)
        {
            RectTransform row = CreateRow(parent, 54f, 14f);
            UnityEngine.UI.Button go = MenuUiKit.CreateButton("PrimaryAction", row, primaryLabel, onPrimary, primary: true, height: 50f, fontSize: 17f);
            go.GetComponent<UnityEngine.UI.LayoutElement>().flexibleWidth = 1f;

            UnityEngine.UI.Button back = MenuUiKit.CreateButton("BackAction", row, "BACK", onBack, primary: false, height: 50f, fontSize: 16f, isBack: true);
            back.GetComponent<UnityEngine.UI.LayoutElement>().preferredWidth = 155f;
        }

        private static FactionDefinition GetFaction(int index)
        {
            IReadOnlyList<FactionDefinition> all = FactionLoader.GetAll();
            if (all.Count == 0) return new FactionDefinition { id = "none", name = "No Factions Loaded" };
            return all[Mathf.Clamp(index, 0, all.Count - 1)];
        }

        private static string GetFactionName(int index) => GetFaction(index).name.ToUpperInvariant();

        private static int Wrap(int value, int length) => length <= 0 ? 0 : ((value % length) + length) % length;

        private static int ParsePort(string text) => int.TryParse(text, out int p) ? Mathf.Clamp(p, 1024, 65535) : GameSettings.DefaultMultiplayerPort;
    }
}
