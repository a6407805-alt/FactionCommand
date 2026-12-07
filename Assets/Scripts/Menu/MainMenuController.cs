using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Text;
using TMPro;
using UnityEngine;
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

        // v0.1.15 Match Economy, Planning Timer, Reinforcements & Victory HUD
        private TextMeshProUGUI _stageEconomyText;
        private GameObject _reinforcePanel;
        private GameObject _scenarioPanel;
        private GameObject _buildPanel;         // BUILD drawer (Builder / Combat Engineer selected)
        private GameObject _unitActionRow;      // FIRE / COVER / PRONE / READY / NEXT
        private GameObject _combatLogPanel;     // End-of-turn fog-limited combat log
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
        private UnityEngine.UI.Button _btnCombatLog;
        private UnityEngine.UI.Button _btnHqUpgrade;
        private string _stageMatchupBase = "";  // "A vs B · N PTS" without the seed, so NEW SEED can refresh the banner
        private UnityEngine.UI.Button _btnReinforce;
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
        private TextMeshProUGUI _stageTitleText;
        private TextMeshProUGUI _stageMatchupText;
        private TextMeshProUGUI _stagePhaseText;
        private TextMeshProUGUI _stageWeatherText;
        private TextMeshProUGUI _stageDisasterText;
        private GameObject _stageDisasterPanel;
        private TextMeshProUGUI _stageTurnText;
        private TextMeshProUGUI _hexInspectorText;
        private TextMeshProUGUI _unitTitleText;
        private TextMeshProUGUI _unitMetaText;
        private TextMeshProUGUI _unitFeedbackText;
        private UnityEngine.UI.Button _btnUnitFire;
        private UnityEngine.UI.Button _btnUnitCover;
        private UnityEngine.UI.Button _btnUnitProne;
        private UnityEngine.UI.Button _btnUnitStand;
        private UnityEngine.UI.Button _btnFogToggle;
        private UnityEngine.UI.Button _btnFogView;
        private UnityEngine.UI.Button[] _layerViewButtons = new UnityEngine.UI.Button[5];
        private TextMeshProUGUI _layerTelemetryText;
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
            _hexWorld.OnHoveredTileChanged += UpdateHexInspector;
            _hexWorld.OnCameraLayerChanged += UpdateLayerViewButtons;
            _hexWorld.OnUnitSelectionOrFeedbackChanged += UpdateUnitCommandCard;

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
                _hexWorld.OnHoveredTileChanged -= UpdateHexInspector;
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
                RefreshMatchEconomyAndVictoryHud();

            Keyboard kb = Keyboard.current;
            if (kb != null)
            {
                if (kb.escapeKey.wasPressedThisFrame)
                    HandleEscapeKey();
                else if (ActiveScreen == MenuScreen.TabletopStaging && !IsPaused)
                {
                    if (kb.digit1Key.wasPressedThisFrame) SwitchBattleCameraLayer(BattlefieldCameraLayer.Underground);
                    else if (kb.digit2Key.wasPressedThisFrame) SwitchBattleCameraLayer(BattlefieldCameraLayer.Ground);
                    else if (kb.digit3Key.wasPressedThisFrame) SwitchBattleCameraLayer(BattlefieldCameraLayer.Air);
                    else if (kb.digit4Key.wasPressedThisFrame) SwitchBattleCameraLayer(BattlefieldCameraLayer.Orbital);
                    else if (kb.digit5Key.wasPressedThisFrame) SwitchBattleCameraLayer(BattlefieldCameraLayer.ThirdPerson);
                    else if (kb.f1Key.wasPressedThisFrame) ToggleScenarioDrawer();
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
                // ESC first backs out of BUILD placement / the build drawer, then opens the pause menu.
                if (!IsPaused && _hexWorld != null && _hexWorld.PendingBuild != BaseBuildingType.None) { _hexWorld.CancelBuildPlacement(); return; }
                if (!IsPaused && _buildPanel != null && _buildPanel.activeSelf) { _buildPanel.SetActive(false); return; }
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

            // Minecraft-style World Seed row with Randomize button
            RectTransform seedRow = CreateRow(card, 46f, 10f);
            _skirmishSeedField = MenuUiKit.CreateInputField(seedRow, "WORLD SEED (INFINITE MAP)", _worldSeedText, "Type any word or number...", val =>
            {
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
            UnityEngine.UI.Button go = MenuUiKit.CreateButton("StartSkirmishBtn", row, "DEPLOY TO INFINITE MAP", () =>
            {
                string seed = (_skirmishSeedField != null && !string.IsNullOrWhiteSpace(_skirmishSeedField.text)) ? _skirmishSeedField.text.Trim() : _worldSeedText;
                _worldSeedText = seed;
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

        // ==================================================================== TABLETOP STAGING HUD
        private MenuUiKit.MenuPageAnimator BuildTabletopStagingHud(Transform parent)
        {
            RectTransform root = MenuUiKit.CreateRect("TabletopStagingHud", parent);
            MenuUiKit.StretchFill(root);

            UnityEngine.UI.Image topBar = MenuUiKit.CreatePanel("PhaseBar", root, FactionCommandPalette.UiPanelScrim, FactionCommandPalette.UiBorderBrass, 1.5f);
            topBar.rectTransform.anchorMin = new Vector2(0.5f, 1f);
            topBar.rectTransform.anchorMax = new Vector2(0.5f, 1f);
            topBar.rectTransform.pivot = new Vector2(0.5f, 1f);
            topBar.rectTransform.anchoredPosition = new Vector2(0f, -10f);
            topBar.rectTransform.sizeDelta = new Vector2(1260f, 126f);

            UnityEngine.UI.VerticalLayoutGroup tVlg = topBar.gameObject.AddComponent<UnityEngine.UI.VerticalLayoutGroup>();
            tVlg.padding = new RectOffset(20, 20, 6, 6);
            tVlg.spacing = 2f;
            tVlg.childControlWidth = true;
            tVlg.childControlHeight = true;

            _stageTitleText = MenuUiKit.CreateText("StageTitle", topBar.transform, "SKIRMISH", 18f, FactionCommandPalette.BrassGold, FontStyles.Bold, TextAlignmentOptions.Center);
            _stageMatchupText = MenuUiKit.CreateText("StageMatchup", topBar.transform, "", 12f, FactionCommandPalette.MutedAsh, FontStyles.Normal, TextAlignmentOptions.Center);
            _stagePhaseText = MenuUiKit.CreateText("StagePhase", topBar.transform, "", 14f, FactionCommandPalette.HaloIce, FontStyles.Bold, TextAlignmentOptions.Center);
            _stageEconomyText = MenuUiKit.CreateText("StageEconomy", topBar.transform, "VP: YOU 0/15 · ENEMY 0/15   |   HQ: 20/20 vs 20/20   |   RP: 150 (+50/T)   |   COMBAT: DETERMINISTIC", 12f, FactionCommandPalette.BrassBright, FontStyles.Bold, TextAlignmentOptions.Center);
            _stageWeatherText = MenuUiKit.CreateText("StageWeather", topBar.transform, "SEASON: SPRING  ·  WEATHER: CLEAR  ·  WIND: NE 045° (18 KT)  ·  FOG OF WAR: ACTIVE", 11.5f, FactionCommandPalette.ConfirmEmerald, FontStyles.Bold, TextAlignmentOptions.Center);

            // Live Natural Disaster Alert Banner (only visible when an Earthquake / Tsunami / Volcano / Hurricane / Wildfire / Tornado strikes!)
            UnityEngine.UI.Image disPanel = MenuUiKit.CreatePanel("DisasterBanner", root, FactionCommandPalette.WithAlpha(FactionCommandPalette.SignalCrimson, 0.88f), FactionCommandPalette.BrassBright, 1.5f);
            disPanel.rectTransform.anchorMin = new Vector2(0.5f, 1f);
            disPanel.rectTransform.anchorMax = new Vector2(0.5f, 1f);
            disPanel.rectTransform.pivot = new Vector2(0.5f, 1f);
            disPanel.rectTransform.anchoredPosition = new Vector2(0f, -142f);
            disPanel.rectTransform.sizeDelta = new Vector2(960f, 36f);
            _stageDisasterText = MenuUiKit.CreateText("DisasterText", disPanel.transform, "", 14f, FactionCommandPalette.IvoryLight, FontStyles.Bold, TextAlignmentOptions.Center);
            MenuUiKit.StretchFill(_stageDisasterText.rectTransform, 14f, 4f, 14f, 4f);
            _stageDisasterPanel = disPanel.gameObject;
            _stageDisasterPanel.SetActive(false);

            // Conflict / redo banner: shown when one of your orders broke during resolution.
            UnityEngine.UI.Image redoPanel = MenuUiKit.CreatePanel("RedoBanner", root, FactionCommandPalette.UiPanelScrim, FactionCommandPalette.BrassBright, 2f);
            redoPanel.rectTransform.anchorMin = new Vector2(0.5f, 1f);
            redoPanel.rectTransform.anchorMax = new Vector2(0.5f, 1f);
            redoPanel.rectTransform.pivot = new Vector2(0.5f, 1f);
            redoPanel.rectTransform.anchoredPosition = new Vector2(0f, -172f);
            redoPanel.rectTransform.sizeDelta = new Vector2(1100f, 64f);
            UnityEngine.UI.HorizontalLayoutGroup rHlg = redoPanel.gameObject.AddComponent<UnityEngine.UI.HorizontalLayoutGroup>();
            rHlg.padding = new RectOffset(16, 12, 8, 8);
            rHlg.spacing = 10f;
            rHlg.childControlWidth = true;
            rHlg.childControlHeight = true;
            rHlg.childForceExpandWidth = false;
            _redoText = MenuUiKit.CreateText("RedoText", redoPanel.transform, "", 13f, FactionCommandPalette.BrassBright, FontStyles.Bold);
            _redoText.gameObject.AddComponent<UnityEngine.UI.LayoutElement>().flexibleWidth = 1f;
            UnityEngine.UI.Button holdBtn = MenuUiKit.CreateButton("RedoHoldBtn", redoPanel.transform, "HOLD", () => _hexWorld?.Turns?.ToggleReady(), primary: false, height: 44f, fontSize: 13f);
            holdBtn.GetComponent<UnityEngine.UI.LayoutElement>().preferredWidth = 110f;
            _redoPanel = redoPanel.gameObject;
            _redoPanel.SetActive(false);

            UnityEngine.UI.Image botBar = MenuUiKit.CreatePanel("BottomBar", root, FactionCommandPalette.UiPanelScrim, FactionCommandPalette.UiBorderTeal, 1.5f);
            botBar.rectTransform.anchorMin = new Vector2(0.5f, 0f);
            botBar.rectTransform.anchorMax = new Vector2(0.5f, 0f);
            botBar.rectTransform.pivot = new Vector2(0.5f, 0f);
            botBar.rectTransform.anchoredPosition = new Vector2(0f, 16f);
            botBar.rectTransform.sizeDelta = new Vector2(1564f, 64f);

            UnityEngine.UI.HorizontalLayoutGroup bHlg = botBar.gameObject.AddComponent<UnityEngine.UI.HorizontalLayoutGroup>();
            bHlg.padding = new RectOffset(10, 10, 8, 8);
            bHlg.spacing = 5f;
            bHlg.childControlWidth = true;
            bHlg.childControlHeight = true;
            bHlg.childForceExpandWidth = false;

            _stageTurnText = MenuUiKit.CreateText("TurnInfo", botBar.transform, "ROUND 1 · CP: 1 · SCROLL ZOOM · WASD PAN", 11.5f, FactionCommandPalette.IvoryLight, FontStyles.Bold);
            _stageTurnText.gameObject.AddComponent<UnityEngine.UI.LayoutElement>().flexibleWidth = 1f;

            void SizeBtn(UnityEngine.UI.Button b, float w)
            {
                var le = b.GetComponent<UnityEngine.UI.LayoutElement>();
                le.minWidth = w;
                le.preferredWidth = w;
            }

            _btnReinforce = MenuUiKit.CreateButton("ReinforceBtn", botBar.transform, "PRODUCE", () =>
            {
                if (_reinforcePanel == null) return;
                bool open = !_reinforcePanel.activeSelf;
                _reinforcePanel.SetActive(open);
                if (open) RefreshProductionDrawer();
                if (open && _scenarioPanel != null) _scenarioPanel.SetActive(false);
            }, primary: false, height: 46f, fontSize: 10.5f);
            SizeBtn(_btnReinforce, 96f);

            _btnCombatLog = MenuUiKit.CreateButton("CombatLogBtn", botBar.transform, "LOG", () =>
            {
                if (_combatLogPanel == null) return;
                _combatLogPanel.SetActive(!_combatLogPanel.activeSelf);
            }, primary: false, height: 46f, fontSize: 10.5f);
            SizeBtn(_btnCombatLog, 62f);

            _btnSkipReplay = MenuUiKit.CreateButton("SkipReplayBtn", botBar.transform, "SKIP REPLAY", () =>
            {
                _hexWorld?.Turns?.SkipReplay();
            }, primary: true, height: 46f, fontSize: 10.5f);
            SizeBtn(_btnSkipReplay, 108f);
            _btnSkipReplay.gameObject.SetActive(false);

            _btnFogView = MenuUiKit.CreateButton("FogViewBtn", botBar.transform, "FOG VIEW: UNIT", () =>
            {
                _hexWorld?.ToggleFogViewMode();
                UpdateWeatherAndFogHud();
            }, primary: false, height: 46f, fontSize: 11f);
            SizeBtn(_btnFogView, 106f);

            // Sandbox / scenario tools live in their own drawer so the bar only holds real turn actions.
            UnityEngine.UI.Button scenarioBtn = MenuUiKit.CreateButton("ScenarioBtn", botBar.transform, "SCENARIO [F1]", ToggleScenarioDrawer,
                primary: false, height: 46f, fontSize: 11f);
            SizeBtn(scenarioBtn, 120f);

            UnityEngine.UI.Button undoBtn = MenuUiKit.CreateButton("UndoOrderBtn", botBar.transform, "UNDO", () => _hexWorld?.Turns?.UndoLastOrder(),
                primary: false, height: 46f, fontSize: 11f);
            SizeBtn(undoBtn, 72f);

            // Simultaneous turns: plan, then READY (also refreshes 1-action turn economy on round advance!)
            _btnReady = MenuUiKit.CreateButton("ReadyBtn", botBar.transform, "READY / END TURN", () =>
            {
                if (_hexWorld?.Turns != null && _hexWorld.Turns.IsMatchActive) _hexWorld.Turns.ToggleReady();
                else EndFullBattleTurn();
            }, primary: true, height: 46f, fontSize: 12f);
            SizeBtn(_btnReady, 148f);

            UnityEngine.UI.Button pauseBtn = MenuUiKit.CreateButton("PauseBtn", botBar.transform, "MENU (ESC)", () => TogglePause(true), primary: false, height: 46f, fontSize: 11f);
            SizeBtn(pauseBtn, 102f);

            // Scenario drawer (right side, toggled by SCENARIO / F1): world-editing tools that aren't part of a normal turn.
            UnityEngine.UI.Image scenCard = MenuUiKit.CreatePanel("ScenarioDrawer", root, FactionCommandPalette.UiPanelScrim, FactionCommandPalette.UiBorderTeal, 1.5f);
            scenCard.rectTransform.anchorMin = new Vector2(1f, 0.5f);
            scenCard.rectTransform.anchorMax = new Vector2(1f, 0.5f);
            scenCard.rectTransform.pivot = new Vector2(1f, 0.5f);
            scenCard.rectTransform.anchoredPosition = new Vector2(-18f, 40f);
            scenCard.rectTransform.sizeDelta = new Vector2(286f, 340f);
            UnityEngine.UI.VerticalLayoutGroup svlg = scenCard.gameObject.AddComponent<UnityEngine.UI.VerticalLayoutGroup>();
            svlg.padding = new RectOffset(14, 14, 12, 12);
            svlg.spacing = 6f;
            svlg.childControlWidth = true;
            svlg.childControlHeight = true;
            svlg.childForceExpandHeight = false;
            TextMeshProUGUI sHdr = MenuUiKit.CreateText("ScenarioHdr", scenCard.transform, "SCENARIO TOOLS", 14f, FactionCommandPalette.BrassGold, FontStyles.Bold, TextAlignmentOptions.Center);
            sHdr.gameObject.AddComponent<UnityEngine.UI.LayoutElement>().preferredHeight = 24f;

            UnityEngine.UI.Button seasonBtn = MenuUiKit.CreateButton("SeasonBtn", scenCard.transform, "SEASON", () =>
            {
                _hexWorld?.CycleSeason();
                UpdateWeatherAndFogHud();
            }, primary: false, height: 38f, fontSize: 12f);

            UnityEngine.UI.Button disasterBtn = MenuUiKit.CreateButton("DisasterBtn", scenCard.transform, "DISASTER!", () =>
            {
                _hexWorld?.TriggerNaturalDisaster();
                UpdateWeatherAndFogHud();
            }, primary: false, height: 38f, fontSize: 12f);

            UnityEngine.UI.Button artilleryBtn = MenuUiKit.CreateButton("ArtilleryBtn", scenCard.transform, "ARTILLERY", () =>
            {
                _hexWorld?.CallArtilleryStrike();
            }, primary: false, height: 38f, fontSize: 12f);

            _btnFogToggle = MenuUiKit.CreateButton("FogToggleBtn", scenCard.transform, "FOG: ON", () =>
            {
                _hexWorld?.ToggleFogOfWar();
                UpdateWeatherAndFogHud();
            }, primary: false, height: 38f, fontSize: 12f);

            UnityEngine.UI.Button weatherBtn = MenuUiKit.CreateButton("WeatherBtn", scenCard.transform, "WEATHER", () =>
            {
                _hexWorld?.CycleWeather();
                UpdateWeatherAndFogHud();
            }, primary: false, height: 38f, fontSize: 12f);

            UnityEngine.UI.Button rerollBtn = MenuUiKit.CreateButton("RerollSeedBtn", scenCard.transform, "NEW SEED", () =>
            {
                SimultaneousTurnManager turns = _hexWorld != null ? _hexWorld.Turns : null;
                if (turns != null && turns.IsNetworked)
                {
                    _hexWorld.PostFeedback("NEW SEED is off in multiplayer: the host's seed is shared by everyone.");
                    return;
                }
                _worldSeedText = HexMath.GenerateRandomSeedWord();
                _hexWorld?.LoadWorld(_worldSeedText, (WorldBiomePreset)_skirmishPresetIndex);
                BeginTurnLoop(networked: false);
                RefreshStageMatchupText();
                UpdateLayerViewButtons(BattlefieldCameraLayer.Ground);
                UpdatePhaseDisplay();
            }, primary: false, height: 38f, fontSize: 12f);

            _scenarioPanel = scenCard.gameObject;
            _scenarioPanel.SetActive(false);

            // BUILD drawer (opens from a selected Builder or Combat Engineer): filtered cleanly by unit role & category!
            UnityEngine.UI.Image buildCard = MenuUiKit.CreatePanel("BuildDrawer", root, FactionCommandPalette.UiPanelScrim, FactionCommandPalette.UiBorderBrass, 1.5f);
            buildCard.rectTransform.anchorMin = new Vector2(1f, 0f);
            buildCard.rectTransform.anchorMax = new Vector2(1f, 0f);
            buildCard.rectTransform.pivot = new Vector2(1f, 0f);
            buildCard.rectTransform.anchoredPosition = new Vector2(-20f, 280f);
            buildCard.rectTransform.sizeDelta = new Vector2(540f, 380f);
            UnityEngine.UI.VerticalLayoutGroup bvlg = buildCard.gameObject.AddComponent<UnityEngine.UI.VerticalLayoutGroup>();
            bvlg.padding = new RectOffset(14, 14, 10, 10);
            bvlg.spacing = 4f;
            bvlg.childControlWidth = true;
            bvlg.childControlHeight = true;
            bvlg.childForceExpandHeight = false;
            TextMeshProUGUI bHdr = MenuUiKit.CreateText("BuildHdr", buildCard.transform, "BUILD  ·  WOOD / STONE / GOLD  ·  TURNS", 12.5f, FactionCommandPalette.BrassGold, FontStyles.Bold, TextAlignmentOptions.Center);
            bHdr.gameObject.AddComponent<UnityEngine.UI.LayoutElement>().preferredHeight = 20f;
            RectTransform bFilterRow = CreateRow(buildCard.transform, 32f, 6f);
            MenuUiKit.CreateButton("BuildPrevCat", bFilterRow, "< PREV", () => { _selectedBuildGroupIdx--; RebuildBuildDrawerItems(); }, primary: false, height: 30f, fontSize: 11f).GetComponent<UnityEngine.UI.LayoutElement>().preferredWidth = 86f;
            _buildFilterLabel = MenuUiKit.CreateText("BuildFilterLbl", bFilterRow, "EXTRACTORS & HOUSES", 12f, FactionCommandPalette.HaloIce, FontStyles.Bold, TextAlignmentOptions.Center);
            _buildFilterLabel.gameObject.AddComponent<UnityEngine.UI.LayoutElement>().flexibleWidth = 1f;
            MenuUiKit.CreateButton("BuildNextCat", bFilterRow, "NEXT >", () => { _selectedBuildGroupIdx++; RebuildBuildDrawerItems(); }, primary: false, height: 30f, fontSize: 11f).GetComponent<UnityEngine.UI.LayoutElement>().preferredWidth = 86f;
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

            // Right-side Production Drawer grouped by built Production Facilities (Barracks / Vehicle Factory / Airfield / Shipyard / Orbital / Logistics / Support)
            UnityEngine.UI.Image reinfCard = MenuUiKit.CreatePanel("ReinforcementsDrawer", root, FactionCommandPalette.UiPanelScrim, FactionCommandPalette.UiBorderBrass, 1.5f);
            reinfCard.rectTransform.anchorMin = new Vector2(1f, 0.5f);
            reinfCard.rectTransform.anchorMax = new Vector2(1f, 0.5f);
            reinfCard.rectTransform.pivot = new Vector2(1f, 0.5f);
            reinfCard.rectTransform.anchoredPosition = new Vector2(-18f, 40f);
            reinfCard.rectTransform.sizeDelta = new Vector2(360f, 460f);
            UnityEngine.UI.VerticalLayoutGroup rvlg = reinfCard.gameObject.AddComponent<UnityEngine.UI.VerticalLayoutGroup>();
            rvlg.padding = new RectOffset(12, 12, 10, 10);
            rvlg.spacing = 4f;
            rvlg.childControlWidth = true;
            rvlg.childControlHeight = true;
            rvlg.childForceExpandHeight = false;

            TextMeshProUGUI rHdr = MenuUiKit.CreateText("ReinforceHdr", reinfCard.transform, "PRODUCE UNITS BY FACILITY", 13.5f, FactionCommandPalette.BrassGold, FontStyles.Bold, TextAlignmentOptions.Center);
            rHdr.gameObject.AddComponent<UnityEngine.UI.LayoutElement>().preferredHeight = 20f;
            RectTransform pRow = CreateRow(reinfCard.transform, 32f, 6f);
            MenuUiKit.CreateButton("ProdPrevBtn", pRow, "<", () => { _selectedProdFacilityIdx = Wrap(_selectedProdFacilityIdx - 1, ProductionFacilities.Length); RefreshProductionDrawer(); }, primary: false, height: 30f, fontSize: 12f).GetComponent<UnityEngine.UI.LayoutElement>().preferredWidth = 42f;
            _prodFacilityLabel = MenuUiKit.CreateText("ProdFacLbl", pRow, "BARRACKS", 11.5f, FactionCommandPalette.HaloIce, FontStyles.Bold, TextAlignmentOptions.Center);
            _prodFacilityLabel.gameObject.AddComponent<UnityEngine.UI.LayoutElement>().flexibleWidth = 1f;
            MenuUiKit.CreateButton("ProdNextBtn", pRow, ">", () => { _selectedProdFacilityIdx = Wrap(_selectedProdFacilityIdx + 1, ProductionFacilities.Length); RefreshProductionDrawer(); }, primary: false, height: 30f, fontSize: 12f).GetComponent<UnityEngine.UI.LayoutElement>().preferredWidth = 42f;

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

            // End-of-Turn Fog-Limited Combat Log Panel
            UnityEngine.UI.Image logCard = MenuUiKit.CreatePanel("CombatLogPanel", root, FactionCommandPalette.UiPanelScrim, FactionCommandPalette.UiBorderTeal, 1.5f);
            logCard.rectTransform.anchorMin = new Vector2(0f, 1f);
            logCard.rectTransform.anchorMax = new Vector2(0f, 1f);
            logCard.rectTransform.pivot = new Vector2(0f, 1f);
            logCard.rectTransform.anchoredPosition = new Vector2(20f, -148f);
            logCard.rectTransform.sizeDelta = new Vector2(430f, 220f);
            UnityEngine.UI.VerticalLayoutGroup logVlg = logCard.gameObject.AddComponent<UnityEngine.UI.VerticalLayoutGroup>();
            logVlg.padding = new RectOffset(12, 12, 8, 8);
            logVlg.spacing = 4f;
            logVlg.childControlWidth = true;
            logVlg.childControlHeight = true;
            logVlg.childForceExpandHeight = false;
            RectTransform logHdrRow = CreateRow(logCard.transform, 24f, 6f);
            TextMeshProUGUI logHdr = MenuUiKit.CreateText("CombatLogHdr", logHdrRow, "COMBAT LOG (FOG-LIMITED)", 12f, FactionCommandPalette.BrassBright, FontStyles.Bold);
            logHdr.gameObject.AddComponent<UnityEngine.UI.LayoutElement>().flexibleWidth = 1f;
            MenuUiKit.CreateButton("CloseLogBtn", logHdrRow, "X", () => _combatLogPanel?.SetActive(false), primary: false, height: 22f, fontSize: 11f).GetComponent<UnityEngine.UI.LayoutElement>().preferredWidth = 34f;
            _combatLogText = MenuUiKit.CreateText("CombatLogText", logCard.transform, "No observed combat events yet this match.", 11.5f, FactionCommandPalette.IvoryLight, FontStyles.Normal, TextAlignmentOptions.TopLeft);
            _combatLogText.gameObject.AddComponent<UnityEngine.UI.LayoutElement>().flexibleHeight = 1f;
            _combatLogPanel = logCard.gameObject;
            _combatLogPanel.SetActive(false);

            // Victory / Defeat Modal Overlay (Objective Dominance / Regicide HQ Destroyed / Total Annihilation!)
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
            UnityEngine.UI.Button rematchBtn = MenuUiKit.CreateButton("RematchBtn", vBtns, "PLAY REMATCH", () =>
            {
                _victoryOverlay.SetActive(false);
                EnterTabletopStaging(_stageTitleText != null ? _stageTitleText.text : "SKIRMISH",
                    $"{GetFactionName(_skirmishPlayerFactionIndex)}  vs  {GetFactionName(_skirmishAiFactionIndex)}  ·  {PointLimits[_skirmishPointsIndex]} PTS",
                    HexMath.GenerateRandomSeedWord(), (WorldBiomePreset)_skirmishPresetIndex);
            }, primary: true, height: 48f, fontSize: 16f);
            rematchBtn.GetComponent<UnityEngine.UI.LayoutElement>().flexibleWidth = 1f;
            UnityEngine.UI.Button menuBtn = MenuUiKit.CreateButton("VictoryMenuBtn", vBtns, "MAIN MENU", () =>
            {
                _victoryOverlay.SetActive(false);
                _hexWorld?.Turns?.EndMatch();
                _hexWorld?.HideWorld();
                ShowScreen(MenuScreen.Main);
            }, primary: false, height: 48f, fontSize: 16f);
            menuBtn.GetComponent<UnityEngine.UI.LayoutElement>().flexibleWidth = 1f;
            _victoryOverlay = vScrim.gameObject;
            _victoryOverlay.SetActive(false);

            // Left-side 5-View Camera Switcher ([4] ORBITAL / [3] AIR / [2] GROUND / [1] UNDERGROUND / [5] 3RD PERSON OTS)
            UnityEngine.UI.Image layerPanel = MenuUiKit.CreatePanel("LayerSwitcherPanel", root, FactionCommandPalette.UiPanelScrim, FactionCommandPalette.UiBorderTeal, 1.5f);
            layerPanel.rectTransform.anchorMin = new Vector2(0f, 0.5f);
            layerPanel.rectTransform.anchorMax = new Vector2(0f, 0.5f);
            layerPanel.rectTransform.pivot = new Vector2(0f, 0.5f);
            layerPanel.rectTransform.anchoredPosition = new Vector2(20f, 36f);
            layerPanel.rectTransform.sizeDelta = new Vector2(214f, 246f);

            UnityEngine.UI.VerticalLayoutGroup lVlg = layerPanel.gameObject.AddComponent<UnityEngine.UI.VerticalLayoutGroup>();
            lVlg.padding = new RectOffset(12, 12, 10, 10);
            lVlg.spacing = 6f;
            lVlg.childControlWidth = true;
            lVlg.childControlHeight = true;
            lVlg.childForceExpandHeight = false;

            TextMeshProUGUI lHdr = MenuUiKit.CreateText("LayerHdr", layerPanel.transform, "CAMERA  (KEYS 1-5)", 13f, FactionCommandPalette.BrassBright, FontStyles.Bold, TextAlignmentOptions.Center);
            lHdr.gameObject.AddComponent<UnityEngine.UI.LayoutElement>().preferredHeight = 20f;

            _layerViewButtons[(int)BattlefieldCameraLayer.Orbital] = MenuUiKit.CreateButton("BtnLayerOrbital", layerPanel.transform, "4  ORBIT",
                () => SwitchBattleCameraLayer(BattlefieldCameraLayer.Orbital), primary: false, height: 36f, fontSize: 12f);
            _layerViewButtons[(int)BattlefieldCameraLayer.Air] = MenuUiKit.CreateButton("BtnLayerAir", layerPanel.transform, "3  AIR",
                () => SwitchBattleCameraLayer(BattlefieldCameraLayer.Air), primary: false, height: 36f, fontSize: 12f);
            _layerViewButtons[(int)BattlefieldCameraLayer.Ground] = MenuUiKit.CreateButton("BtnLayerGround", layerPanel.transform, "2  GROUND",
                () => SwitchBattleCameraLayer(BattlefieldCameraLayer.Ground), primary: false, height: 36f, fontSize: 12f);
            _layerViewButtons[(int)BattlefieldCameraLayer.Underground] = MenuUiKit.CreateButton("BtnLayerUnderground", layerPanel.transform, "1  UNDERGROUND",
                () => SwitchBattleCameraLayer(BattlefieldCameraLayer.Underground), primary: false, height: 36f, fontSize: 12f);
            _layerViewButtons[(int)BattlefieldCameraLayer.ThirdPerson] = MenuUiKit.CreateButton("BtnLayerOts", layerPanel.transform, "5  3RD PERSON",
                () => SwitchBattleCameraLayer(BattlefieldCameraLayer.ThirdPerson), primary: false, height: 38f, fontSize: 12f);

            // (The per-layer description paragraph was removed: the highlighted button already says which layer is active.)

            // Center Over-the-Shoulder Third-Person Crosshair Reticle + Grenade Toggle (active ONLY in [5] 3RD PERSON OTS!)
            RectTransform retRoot = MenuUiKit.CreateRect("OtsReticleRoot", root);
            MenuUiKit.StretchFill(retRoot);
            _otsReticleRoot = retRoot.gameObject;

            var retParts = new List<UnityEngine.UI.Image>(5);
            retParts.Add(CreateReticleTick(retRoot, "Dot",   Vector2.zero,       new Vector2(4f, 4f)));
            retParts.Add(CreateReticleTick(retRoot, "Top",   new Vector2(0f, 16f), new Vector2(2f, 12f)));
            retParts.Add(CreateReticleTick(retRoot, "Bot",   new Vector2(0f,-16f), new Vector2(2f, 12f)));
            retParts.Add(CreateReticleTick(retRoot, "Left",  new Vector2(-18f, 0f), new Vector2(12f, 2f)));
            retParts.Add(CreateReticleTick(retRoot, "Right", new Vector2( 18f, 0f), new Vector2(12f, 2f)));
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
            otsBar.rectTransform.anchoredPosition = new Vector2(0f, 94f);
            otsBar.rectTransform.sizeDelta = new Vector2(470f, 52f);
            UnityEngine.UI.HorizontalLayoutGroup oHlg = otsBar.gameObject.AddComponent<UnityEngine.UI.HorizontalLayoutGroup>();
            oHlg.padding = new RectOffset(10, 10, 6, 6);
            oHlg.spacing = 8f;
            oHlg.childControlWidth = true;
            oHlg.childControlHeight = true;

            UnityEngine.UI.Button fireOtsBtn = MenuUiKit.CreateButton("BtnOtsFire", otsBar.transform, "[LMB] FIRE / THROW",
                () => _hexWorld?.OtsAim?.FireOrThrowPrimary(_hexWorld), primary: true, height: 38f, fontSize: 12f);
            fireOtsBtn.GetComponent<UnityEngine.UI.LayoutElement>().flexibleWidth = 1f;

            _btnOtsGrenade = MenuUiKit.CreateButton("BtnOtsGrenade", otsBar.transform, "[G] AIM GRENADE ARC",
                () => { _hexWorld?.OtsAim?.ToggleWeaponMode(); UpdateOtsReticleHud(); }, primary: false, height: 38f, fontSize: 12f);
            _btnOtsGrenade.GetComponent<UnityEngine.UI.LayoutElement>().flexibleWidth = 1f;

            _otsReticleRoot.SetActive(false);

            // Orbital Satellite Deployment Bar (visible ONLY in [4] ORBITAL view so players can spawn Recon Satellites!)
            UnityEngine.UI.Image orbBar = MenuUiKit.CreatePanel("OrbitalDeployBar", root, FactionCommandPalette.UiPanelScrim, FactionCommandPalette.UiBorderTeal, 1.5f);
            orbBar.rectTransform.anchorMin = new Vector2(0.5f, 0f);
            orbBar.rectTransform.anchorMax = new Vector2(0.5f, 0f);
            orbBar.rectTransform.pivot = new Vector2(0.5f, 0f);
            orbBar.rectTransform.anchoredPosition = new Vector2(0f, 94f);
            orbBar.rectTransform.sizeDelta = new Vector2(360f, 52f);
            UnityEngine.UI.HorizontalLayoutGroup orbHlg = orbBar.gameObject.AddComponent<UnityEngine.UI.HorizontalLayoutGroup>();
            orbHlg.padding = new RectOffset(10, 10, 6, 6);
            orbHlg.childControlWidth = true;
            orbHlg.childControlHeight = true;
            MenuUiKit.CreateButton("BtnDeploySat", orbBar.transform, "DEPLOY RECON SATELLITE (+5 VIS)",
                () => _hexWorld?.DeployPlayerSatelliteAtFocusOrHover(), primary: true, height: 38f, fontSize: 12f);
            _orbitalDeployPanel = orbBar.gameObject;
            _orbitalDeployPanel.SetActive(false);

            // Bottom-left Live 4-Slot Hex Tile Inspector card
            UnityEngine.UI.Image hexCard = MenuUiKit.CreatePanel("HexInspectorCard", root, FactionCommandPalette.UiPanelScrim, FactionCommandPalette.UiBorderTeal, 1f);
            hexCard.rectTransform.anchorMin = new Vector2(0f, 0f);
            hexCard.rectTransform.anchorMax = new Vector2(0f, 0f);
            hexCard.rectTransform.pivot = new Vector2(0f, 0f);
            hexCard.rectTransform.anchoredPosition = new Vector2(20f, 96f);
            hexCard.rectTransform.sizeDelta = new Vector2(510f, 176f);

            _hexInspectorText = MenuUiKit.CreateText("HexInspectorText", hexCard.transform,
                "Hover a hex to inspect it.", 13f, FactionCommandPalette.HaloIce, FontStyles.Bold, TextAlignmentOptions.TopLeft);
            MenuUiKit.StretchFill(_hexInspectorText.rectTransform, 14f, 10f, 14f, 10f);

            // Bottom-right Selected Unit Action & Domain Command Card
            UnityEngine.UI.Image unitCard = MenuUiKit.CreatePanel("UnitCommandCard", root, FactionCommandPalette.UiPanelScrim, FactionCommandPalette.UiBorderBrass, 1.5f);
            unitCard.rectTransform.anchorMin = new Vector2(1f, 0f);
            unitCard.rectTransform.anchorMax = new Vector2(1f, 0f);
            unitCard.rectTransform.pivot = new Vector2(1f, 0f);
            unitCard.rectTransform.anchoredPosition = new Vector2(-20f, 96f);
            unitCard.rectTransform.sizeDelta = new Vector2(520f, 174f);

            UnityEngine.UI.VerticalLayoutGroup uVlg = unitCard.gameObject.AddComponent<UnityEngine.UI.VerticalLayoutGroup>();
            uVlg.padding = new RectOffset(16, 16, 10, 10);
            uVlg.spacing = 6f;
            uVlg.childControlWidth = true;
            uVlg.childControlHeight = true;
            uVlg.childForceExpandHeight = false;

            _unitTitleText = MenuUiKit.CreateText("UnitTitle", unitCard.transform, "NO UNIT SELECTED", 16f, FactionCommandPalette.BrassBright, FontStyles.Bold);
            _unitTitleText.gameObject.AddComponent<UnityEngine.UI.LayoutElement>().preferredHeight = 22f;

            _unitMetaText = MenuUiKit.CreateText("UnitMeta", unitCard.transform, "Click a unit or press TAB to select one.", 12f, FactionCommandPalette.HaloIce, FontStyles.Bold);
            _unitMetaText.gameObject.AddComponent<UnityEngine.UI.LayoutElement>().preferredHeight = 18f;

            _unitFeedbackText = MenuUiKit.CreateText("UnitFeedback", unitCard.transform, "", 12f, FactionCommandPalette.MutedAsh);
            _unitFeedbackText.gameObject.AddComponent<UnityEngine.UI.LayoutElement>().preferredHeight = 32f;

            RectTransform actRow = CreateRow(unitCard.transform, 42f, 8f);
            _unitActionRow = actRow.gameObject;
            _btnUnitFire = MenuUiKit.CreateButton("BtnFire", actRow, "FIRE", () =>
            {
                // Road-Layer lays/upgrades roads; Builders & Combat Engineers open BUILD; HQ upgrades HQ; combat units fire.
                if (_hexWorld != null && _hexWorld.SelectedUnit != null && InfiniteHexWorld.IsRoadLayer(_hexWorld.SelectedUnit))
                {
                    _hexWorld.BeginRoadPlacement();
                    return;
                }
                if (_hexWorld != null && _hexWorld.SelectedUnit != null && InfiniteHexWorld.CanPlaceBuildings(_hexWorld.SelectedUnit))
                {
                    if (_buildPanel == null) return;
                    bool open = !_buildPanel.activeSelf;
                    if (open) RebuildBuildDrawerItems();
                    _buildPanel.SetActive(open);
                    if (open && _scenarioPanel != null) _scenarioPanel.SetActive(false);
                    if (open && _reinforcePanel != null) _reinforcePanel.SetActive(false);
                    return;
                }
                if (_hexWorld != null && _hexWorld.SelectedUnit != null && string.Equals(_hexWorld.SelectedUnit.Profile?.role, "HQ", StringComparison.OrdinalIgnoreCase))
                {
                    if (_hexWorld.Bases != null && _hexWorld.Bases.TryUpgradeCommandCenter(InfiniteHexWorld.LocalTeamId, out string upgMsg))
                    {
                        _hexWorld.PostFeedback(upgMsg);
                        RefreshMatchEconomyAndVictoryHud();
                    }
                    else if (_hexWorld.Bases != null && _hexWorld.Bases.GetCommandCenter(InfiniteHexWorld.LocalTeamId) is CommandCenterState cc)
                    {
                        var (w, s, g) = CommandCenterState.UpgradeCostForTier(cc.tier + 1, FactionCommandBalanceConfig.Active);
                        _hexWorld.PostFeedback(cc.tier >= 5 ? "Command Center is Tier 5 (MAX)." : $"HQ Upgrade to T{cc.tier + 1} needs {w}W {s}S {g}G.");
                    }
                    return;
                }
                _hexWorld?.ExecuteSelectedUnitAction("FIRE");
            }, primary: true, height: 38f, fontSize: 13f);
            _btnUnitFire.GetComponent<UnityEngine.UI.LayoutElement>().flexibleWidth = 1f;

            _btnUnitCover = MenuUiKit.CreateButton("BtnCover", actRow, "COVER", () =>
            {
                TacticalUnitController u = _hexWorld?.SelectedUnit;
                if (u == null) return;
                if (string.Equals(u.Profile?.role, "HQ", StringComparison.OrdinalIgnoreCase))
                {
                    _selectedHqCornerIdx = (_selectedHqCornerIdx + 1) % 4;
                    UpdateUnitCommandCard(u, $"Selected Command Center Corner {_selectedHqCornerIdx + 1}/4 for customization.");
                    return;
                }
                if (u.Profile.canTransitLayers)
                    _hexWorld.ExecuteSelectedUnitAction("ASCEND");
                else if (u.Profile.domainLayer == UnitDomainLayer.Subterranean)
                    _hexWorld.ExecuteSelectedUnitAction(u.Stance == UnitStance.Burrowed ? "CYCLE_DIG_ANGLE" : "ENTER_TILE");
                else if (u.Profile.domainLayer == UnitDomainLayer.Naval)
                    _hexWorld.ExecuteSelectedUnitAction("BROADSIDE");
                else if (u.Profile.canTakeCover) _hexWorld.ExecuteSelectedUnitAction("COVER");
                else if (u.Profile.domainLayer == UnitDomainLayer.Ground) _hexWorld.ExecuteSelectedUnitAction("BRACE");
                else _hexWorld.ExecuteSelectedUnitAction("OVERWATCH");
            }, primary: false, height: 38f, fontSize: 12f);
            _btnUnitCover.GetComponent<UnityEngine.UI.LayoutElement>().flexibleWidth = 1f;

            _btnUnitProne = MenuUiKit.CreateButton("BtnProne", actRow, "PRONE", () =>
            {
                TacticalUnitController u = _hexWorld?.SelectedUnit;
                if (u != null && InfiniteHexWorld.IsBuilder(u))
                {
                    _hexWorld.BeginRoadPlacement();
                    return;
                }
                if (u != null && string.Equals(u.Profile?.role, "HQ", StringComparison.OrdinalIgnoreCase))
                {
                    CommandCenterState cc = _hexWorld?.Bases?.GetCommandCenter(u.TeamId);
                    if (cc != null && cc.tier >= 3)
                    {
                        UnitTargetClass next = (UnitTargetClass)(((int)cc.cornerTurrets[_selectedHqCornerIdx] + 1) % 5);
                        if (_hexWorld.Bases.SetCommandCenterCornerTurret(u.TeamId, _selectedHqCornerIdx, next, out string cMsg))
                            UpdateUnitCommandCard(u, cMsg);
                    }
                    else _hexWorld.PostFeedback("Upgrade Command Center to Tier 3 to customize corner turrets.");
                    return;
                }
                if (u != null && u.Profile.canTransitLayers)
                    _hexWorld.ExecuteSelectedUnitAction("DESCEND");
                else if (u != null && u.Profile.domainLayer == UnitDomainLayer.Subterranean)
                    _hexWorld.ExecuteSelectedUnitAction("CYCLE_DIG_ANGLE");
                else
                    _hexWorld?.ExecuteSelectedUnitAction("PRONE");
            }, primary: false, height: 38f, fontSize: 12f);
            _btnUnitProne.GetComponent<UnityEngine.UI.LayoutElement>().flexibleWidth = 1f;

            _btnUnitStand = MenuUiKit.CreateButton("BtnStand", actRow, "READY", () =>
            {
                TacticalUnitController u = _hexWorld?.SelectedUnit;
                if (u != null && !InfiniteHexWorld.IsBuilder(u) && !InfiniteHexWorld.IsRoadLayer(u)
                    && _hexWorld.Bases != null && _hexWorld.Bases.HasEnemyRoadNear(u.TeamId, u.AnchorHex, out _))
                {
                    _hexWorld.BeginRoadRaid();
                    return;
                }
                _hexWorld?.ExecuteSelectedUnitAction("STAND");
            }, primary: false, height: 38f, fontSize: 12f);
            _btnUnitStand.GetComponent<UnityEngine.UI.LayoutElement>().preferredWidth = 88f;

            UnityEngine.UI.Button nextUnitBtn = MenuUiKit.CreateButton("BtnNextUnit", actRow, "NEXT", () => _hexWorld?.CycleSelectedPlayerUnit(), primary: false, height: 38f, fontSize: 12f);
            nextUnitBtn.GetComponent<UnityEngine.UI.LayoutElement>().preferredWidth = 74f;
            _unitActionRow.SetActive(false); // shown once a unit is selected

            return root.gameObject.AddComponent<MenuUiKit.MenuPageAnimator>();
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

            string visTag = vis == HexVisibilityState.Visible ? "VISIBLE" : "EXPLORED MEMORY";
            string unitsLine = (vis == HexVisibilityState.Visible && _hexWorld != null)
                ? _hexWorld.Occupancy.DescribeHexOccupants(tile.Q, tile.R)
                : "NO LIVE RECON (LAST KNOWN TERRAIN)";
            string overlayLine = tile.HasObjective ? "STRATEGIC OBJECTIVE BEACON" : tile.CoverLabel;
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
                stratumLine = $"LOCAL AIR/SKY: {skyLine}";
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
            string disasterLine = string.IsNullOrEmpty(disasterNote) ? "" : $"\n{(string.IsNullOrEmpty(bldEcoNote) ? "6" : "7")}. HAZARD: {disasterNote}";

            _hexInspectorText.text =
                $"HEX ({tile.Q}, {tile.R})  ·  [{visTag}]  ·  1. TILE: {tile.Biome.ToString().ToUpperInvariant()} (LV {tile.Elevation})\n" +
                $"2. TERRAIN: {tile.TerrainPropLabel}\n" +
                $"3. UNITS: {unitsLine}\n" +
                $"4. STATUS: {overlayLine}\n" +
                $"5. {stratumLine}{bldEcoNote}{disasterLine}" +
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
            if (_layerTelemetryText != null)
            {
                switch (active)
                {
                    case BattlefieldCameraLayer.Underground:
                        string depthStr = UndergroundXRaySystem.Instance != null ? UndergroundXRaySystem.Instance.DepthReadout() : "DEPTH: -1 TILE (-1.7m)";
                        _layerTelemetryText.text = $"UNDERGROUND X-RAY\n{depthStr}\nTunnels & magma revealed";
                        break;
                    case BattlefieldCameraLayer.Air:
                        _layerTelemetryText.text = $"AIR CLOUD DECK (10.6m)\nPer-tile clouds, rain,\nsmog & wind currents";
                        break;
                    case BattlefieldCameraLayer.Orbital:
                        _layerTelemetryText.text = $"LOW ORBIT (28.0m)\nDense space junk, debris,\nhulks & rare satellites";
                        break;
                    case BattlefieldCameraLayer.ThirdPerson:
                        _layerTelemetryText.text = "3RD PERSON (ANY UNIT)\n[RMB/WASD] Aim · [LMB] Fire\n[TAB] Next · [E]/[Q] Lifter Layer";
                        break;
                    default:
                        _layerTelemetryText.text = "GROUND SURFACE VIEW\nInfantry, tanks, walkers,\ntrees, rocks & ramps";
                        break;
                }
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
            if (_unitFeedbackText != null) _unitFeedbackText.text = feedback ?? "";
            UpdateWeatherAndFogHud(); // the fog line follows the selected unit's own view
            if (_unitActionRow != null && _unitActionRow.activeSelf != (unit != null)) _unitActionRow.SetActive(unit != null);
            if (unit == null)
            {
                if (_buildPanel != null && _buildPanel.activeSelf) _buildPanel.SetActive(false);
                if (_unitTitleText != null) _unitTitleText.text = "NO UNIT SELECTED";
                if (_unitMetaText != null) _unitMetaText.text = "Click a unit or press TAB to select one.";
                return;
            }
            string apTag = unit.CanActThisTurn ? $"AP: {unit.ActionsRemaining}/1" : "AP: 0/1 (ACTED)";
            bool isBuilder = InfiniteHexWorld.CanPlaceBuildings(unit);
            bool isHq = string.Equals(unit.Profile?.role, "HQ", StringComparison.OrdinalIgnoreCase);
            if (!isBuilder && _buildPanel != null && _buildPanel.activeSelf) _buildPanel.SetActive(false);

            string star = string.IsNullOrEmpty(unit.StarBadgeText) ? "" : $"  {unit.StarBadgeText}";
            if (_unitTitleText != null) _unitTitleText.text = $"{unit.DisplayName.ToUpperInvariant()}{star}   [{apTag} · {unit.CurrentWounds}/{unit.MaxWounds} HP]";
            if (_unitMetaText != null)
            {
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
                _unitMetaText.text = $"{unit.Profile.domainLayer.ToString().ToUpperInvariant()} · {HexOccupancyGrid.TraversalLimitLabel(unit.Profile)}{extra}";
            }
            if (_btnUnitFire != null)
            {
                TextMeshProUGUI lbl = _btnUnitFire.GetComponentInChildren<TextMeshProUGUI>();
                if (lbl != null)
                    lbl.text = isHq ? "UPGRADE HQ"
                             : (InfiniteHexWorld.IsRoadLayer(unit) ? "LAY ROAD"
                             : (InfiniteHexWorld.IsCombatEngineer(unit) ? "DEFENSES"
                             : (isBuilder ? "BUILD"
                             : (unit.Profile.unitClass == UnitClass.Space ? "BARRAGE" : "FIRE"))));
            }
            if (_btnUnitCover != null)
            {
                _btnUnitCover.interactable = isHq || !(unit.Profile.canTransitLayers && unit.Profile.domainLayer == UnitDomainLayer.Space);
                TextMeshProUGUI lbl = _btnUnitCover.GetComponentInChildren<TextMeshProUGUI>();
                if (lbl != null)
                {
                    if (isHq)
                        lbl.text = $"CORNER {_selectedHqCornerIdx + 1}/4";
                    else if (unit.Profile.canTransitLayers)
                        lbl.text = unit.Profile.domainLayer == UnitDomainLayer.Air ? "TO ORBIT" : "LIFT OFF";
                    else if (unit.Profile.domainLayer == UnitDomainLayer.Subterranean)
                        lbl.text = unit.Stance == UnitStance.Burrowed ? unit.DigSlopeLabel : "ENTER TILE";
                    else if (unit.Profile.domainLayer == UnitDomainLayer.Naval)
                        lbl.text = "BROADSIDE";
                    else if (unit.Profile.canTakeCover)
                    {
                        bool openTile = _hexWorld != null && !HexMath.SampleTile(_hexWorld.ActiveSeed, _hexWorld.ActivePreset, unit.AnchorHex.x, unit.AnchorHex.y).HasCoverTerrain;
                        lbl.text = openTile ? "DEPLOY COVER" : "TAKE COVER";
                    }
                    else if (unit.Profile.domainLayer == UnitDomainLayer.Ground) lbl.text = "HULL DOWN";
                    else lbl.text = "OVERWATCH";
                }
            }
            if (_btnUnitProne != null)
            {
                bool isMole = unit.Profile.domainLayer == UnitDomainLayer.Subterranean;
                bool isLifter = unit.Profile.canTransitLayers;
                bool isRoadBuilder = InfiniteHexWorld.IsBuilder(unit);
                CommandCenterState ccHq = isHq ? _hexWorld?.Bases?.GetCommandCenter(unit.TeamId) : null;
                _btnUnitProne.interactable = isRoadBuilder || (isHq && ccHq != null && ccHq.tier >= 3) || isMole || isLifter || unit.Profile.canGoProne;
                TextMeshProUGUI pLbl = _btnUnitProne.GetComponentInChildren<TextMeshProUGUI>();
                if (pLbl != null)
                {
                    if (isRoadBuilder)
                        pLbl.text = "LAY ROAD";
                    else if (isHq)
                        pLbl.text = ccHq != null && ccHq.tier >= 3 ? $"C{_selectedHqCornerIdx + 1}: {ccHq.cornerTurrets[_selectedHqCornerIdx]}" : "TURRETS T3+";
                    else
                        pLbl.text = isLifter ? (unit.Profile.domainLayer == UnitDomainLayer.Space ? "DE-ORBIT" : "LAND")
                                  : (isMole ? "45° ANGLE" : "PRONE");
                }
            }
            if (_btnUnitStand != null)
            {
                bool canRaidRoad = !InfiniteHexWorld.IsBuilder(unit) && !InfiniteHexWorld.IsRoadLayer(unit)
                    && _hexWorld?.Bases != null && _hexWorld.Bases.HasEnemyRoadNear(unit.TeamId, unit.AnchorHex, out _);
                TextMeshProUGUI sLbl = _btnUnitStand.GetComponentInChildren<TextMeshProUGUI>();
                if (sLbl != null) sLbl.text = canRaidRoad ? "RAID ROAD" : "READY";
            }
            UpdatePhaseDisplay();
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
            if (_stageTitleText != null) _stageTitleText.text = title;
            _stageMatchupBase = matchup;
            RefreshStageMatchupText();
            UpdateLayerViewButtons(BattlefieldCameraLayer.Ground);
            UpdatePhaseDisplay();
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
                }
                turns.OnStatusChanged += UpdatePhaseDisplay;
                turns.OnCombatLogUpdated += HandleCombatLogUpdated;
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

        private void UpdatePhaseDisplay()
        {
            SimultaneousTurnManager turns = _hexWorld != null ? _hexWorld.Turns : null;
            if (turns != null && turns.IsMatchActive)
            {
                if (_stagePhaseText != null) _stagePhaseText.text = turns.StatusLine;
                if (_stageTurnText != null)
                    _stageTurnText.text = $"TURN {turns.TurnNumber} · ORDERS: {turns.PlannedOrders.Count} · {turns.DetailLine}";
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
                return;
            }
            if (_btnSkipReplay != null && _btnSkipReplay.gameObject.activeSelf) _btnSkipReplay.gameObject.SetActive(false);
            if (_redoPanel != null && _redoPanel.activeSelf) _redoPanel.SetActive(false);

            string[] labels = { "COMMAND", "MOVEMENT", "SHOOTING", "CHARGE", "FIGHT" };
            var sb = new StringBuilder();
            for (int i = 0; i < labels.Length; i++)
            {
                if (i > 0) sb.Append("   ›   ");
                if (i == (int)_currentPhase) sb.Append($"[ {labels[i]} ]");
                else sb.Append(labels[i]);
            }
            if (_stagePhaseText != null) _stagePhaseText.text = sb.ToString();
            int totalU = 0;
            int readyU = _hexWorld != null ? _hexWorld.CountReadyPlayerUnits(out totalU) : 0;
            if (_stageTurnText != null) _stageTurnText.text = $"TURN {_battleTurn} · READY: {readyU}/{totalU} · CP: {_commandPoints} · SEED: {_worldSeedText}";
            UpdateWeatherAndFogHud();
        }

        private void UpdateWeatherAndFogHud()
        {
            bool fogOn = _hexWorld == null || _hexWorld.IsFogEnabled;
            if (_btnFogToggle != null)
            {
                TextMeshProUGUI lbl = _btnFogToggle.GetComponentInChildren<TextMeshProUGUI>();
                if (lbl != null) lbl.text = fogOn ? "FOG: ON" : "FOG: OFF";
            }
            HexFogOfWarSystem fogSys = HexFogOfWarSystem.Instance;
            if (_btnFogView != null)
            {
                TextMeshProUGUI lbl = _btnFogView.GetComponentInChildren<TextMeshProUGUI>();
                if (lbl != null) lbl.text = fogSys != null && fogSys.ViewMode == FogViewMode.Commander ? "FOG VIEW: CMDR" : "FOG VIEW: UNIT";
                _btnFogView.interactable = fogOn; // nothing to switch between while fog is off
            }
            if (_stageWeatherText != null)
            {
                WeatherAndWindSystem wSys = _hexWorld != null && _hexWorld.Weather != null ? _hexWorld.Weather : WeatherAndWindSystem.Instance;
                NaturalDisasterSystem dCountSys = _hexWorld != null && _hexWorld.Disasters != null ? _hexWorld.Disasters : NaturalDisasterSystem.Instance;
                string wSummary = wSys != null
                    ? wSys.HudSummary()
                    : "SEASON: SPRING  ·  WEATHER: CLEAR  ·  WIND: NE 045° (18 KT)";
                string dTag = (dCountSys != null && dCountSys.ActiveDisasterCount > 0)
                    ? $"  ·  ACTIVE DISASTERS: {dCountSys.ActiveDisasterCount} (1 TILE/TURN)"
                    : "";
                string fogTag = fogSys != null ? fogSys.HudSummary() : $"FOG OF WAR: {(fogOn ? "ACTIVE" : "OFF")}";
                _stageWeatherText.text = $"{wSummary}{dTag}  ·  {fogTag}";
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
            if (_stageEconomyText != null && eco != null)
            {
                string line = eco.BuildScoreboardSummary(InfiniteHexWorld.LocalTeamId);
                BaseBuildingSystem bases = _hexWorld != null ? _hexWorld.Bases : BaseBuildingSystem.Instance;
                if (bases != null)
                {
                    ResourceStock st = bases.GetStock(InfiniteHexWorld.LocalTeamId);
                    ResourceIncome inc = bases.GetLastIncome(InfiniteHexWorld.LocalTeamId);
                    line += $"   |   WOOD {st.wood} (+{inc.wood})  STONE {st.stone} (+{inc.stone})  GOLD {st.gold} (+{inc.gold})";
                }
                if (turns != null && turns.HasActivePlanningTimer)
                {
                    int sec = Mathf.CeilToInt(turns.PlanningSecondsRemaining);
                    line += $"   |   TIMER: {sec / 60:00}:{sec % 60:00}";
                }
                _stageEconomyText.text = line;
            }
            if (_btnReinforce != null && eco != null)
            {
                TextMeshProUGUI lbl = _btnReinforce.GetComponentInChildren<TextMeshProUGUI>();
                if (lbl != null) lbl.text = $"REINF ({eco.GetRp(InfiniteHexWorld.LocalTeamId)})";
            }
            if (_victoryOverlay != null && eco != null)
            {
                if (eco.MatchEnded && !_victoryOverlay.activeSelf)
                {
                    bool won = eco.WinningTeamId == InfiniteHexWorld.LocalTeamId;
                    if (_victoryTitleText != null)
                    {
                        _victoryTitleText.text = eco.WinningTeamId < 0 ? "MUTUAL DESTRUCTION" : (won ? "COMMAND VICTORY" : "COMMAND DEFEAT");
                        _victoryTitleText.color = won ? FactionCommandPalette.ConfirmEmerald : FactionCommandPalette.SignalCrimson;
                    }
                    if (_victoryBodyText != null)
                    {
                        _victoryBodyText.text = $"{eco.VictorySummary}\n\n" +
                            $"FINAL SCORE — YOU: {eco.GetVp(InfiniteHexWorld.LocalTeamId)}/{eco.TargetVp} VP  ·  ENEMY: {eco.GetVp(InfiniteHexWorld.LocalTeamId == 0 ? 1 : 0)}/{eco.TargetVp} VP\n" +
                            $"BUILDINGS CONTROLLED: {eco.CountControlledBuildings(InfiniteHexWorld.LocalTeamId)}  ·  REINFORCEMENT POINTS: {eco.GetRp(InfiniteHexWorld.LocalTeamId)} RP";
                    }
                    _victoryOverlay.SetActive(true);
                }
                else if (!eco.MatchEnded && _victoryOverlay.activeSelf)
                {
                    _victoryOverlay.SetActive(false);
                }
            }
        }

        private void RefreshStageMatchupText()
        {
            if (_stageMatchupText != null) _stageMatchupText.text = $"{_stageMatchupBase}   ·   SEED: {_worldSeedText}";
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
