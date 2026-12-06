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

namespace FactionCommand.Menu
{
    public enum MenuScreen
    {
        Main,
        Campaign,
        Skirmish,
        Multiplayer,
        Factions,
        Settings,
        TabletopStaging
    }

    /// <summary>
    /// Controls the entire FactionCommand front-end shell:
    /// Main Menu, Campaign, Skirmish, Hamachi/Radmin VPN Multiplayer, Custom Factions browser,
    /// Settings (also reachable anytime via Esc), and the live 5-Phase Tabletop Staging preview.
    /// </summary>
    public class MainMenuController : MonoBehaviour
    {
        public MenuScreen ActiveScreen { get; private set; } = MenuScreen.Main;
        public bool IsPaused { get; private set; }

        private WarTableBackdrop _backdrop;
        private VpnNetworkSession _vpn;
        private UnityEngine.Canvas _canvas;

        private readonly Dictionary<MenuScreen, GameObject> _screens = new Dictionary<MenuScreen, GameObject>();
        private GameObject _pauseOverlay;
        private GameObject _settingsPanel;
        private MenuScreen _settingsReturnScreen = MenuScreen.Main;
        private UnityEngine.UI.Image _fadeScrim;
        private float _fadeAlpha;

        // Campaign state
        private static readonly string[] CampaignSectors =
        {
            "SECTOR 01 — IRON BRIDGEHEAD (RECON)",
            "SECTOR 02 — ASHEN REFINERY (HOLD OBJECTIVES)",
            "SECTOR 03 — SHATTERED BASTION (SIEGE BREAK)",
            "SECTOR 04 — ORBITAL RELAY (VIP EXTRACTION)",
            "SECTOR 05 — CITADEL CORE (GRAND ASSAULT)"
        };
        private static readonly string[] Difficulties = { "RECRUIT", "VETERAN", "COMMANDER", "BRUTAL" };
        private static readonly string[] BattleMaps = { "Shattered Bastion", "Foundry Crossing", "Obsidian Quarry", "Relay Outpost" };
        private static readonly int[] PointLimits = { 500, 1000, 1500, 2000 };
        private static readonly string[] RulesModes = { "5-PHASE TABLETOP STANDARD", "STREAMLINED TACTICAL" };

        private int _campaignSectorIndex;
        private int _campaignDiffIndex = 1;
        private int _campaignFactionIndex;

        private int _skirmishPlayerFactionIndex;
        private int _skirmishAiFactionIndex = 1;
        private int _skirmishPointsIndex = 1;
        private int _skirmishMapIndex;
        private int _skirmishRulesIndex;

        // Multiplayer UI dynamic refs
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

        // Factions browser refs
        private TextMeshProUGUI _factionsListText;

        // Settings dynamic refs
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
        private TextMeshProUGUI _stageTurnText;
        private int _battleTurn = 1;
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

            _vpn.OnLobbyUpdated += RefreshMultiplayerUi;
            _vpn.OnMatchLaunched += HandleMultiplayerMatchLaunched;

            BuildAllUi();
            ShowScreen(MenuScreen.Main, instant: true);
        }

        private void OnDestroy()
        {
            if (_vpn != null)
            {
                _vpn.OnLobbyUpdated -= RefreshMultiplayerUi;
                _vpn.OnMatchLaunched -= HandleMultiplayerMatchLaunched;
            }
        }

        private void Update()
        {
            if (_fadeScrim != null && _fadeAlpha > 0f)
            {
                _fadeAlpha = Mathf.Max(0f, _fadeAlpha - Time.unscaledDeltaTime * 3.4f);
                _fadeScrim.color = FactionCommandPalette.WithAlpha(FactionCommandPalette.VoidInk, _fadeAlpha);
                _fadeScrim.gameObject.SetActive(_fadeAlpha > 0.005f);
            }

            Keyboard kb = Keyboard.current;
            if (kb != null && kb.escapeKey.wasPressedThisFrame)
            {
                HandleEscapeKey();
            }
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
                TogglePause(!IsPaused);
                return;
            }

            if (ActiveScreen != MenuScreen.Main)
            {
                ShowScreen(MenuScreen.Main);
            }
        }

        private void BuildAllUi()
        {
            _canvas = MenuUiKit.CreateRootCanvas("FactionCommandUI");

            _screens[MenuScreen.Main] = BuildMainMenuScreen(_canvas.transform);
            _screens[MenuScreen.Campaign] = BuildCampaignScreen(_canvas.transform);
            _screens[MenuScreen.Skirmish] = BuildSkirmishScreen(_canvas.transform);
            _screens[MenuScreen.Multiplayer] = BuildMultiplayerScreen(_canvas.transform);
            _screens[MenuScreen.Factions] = BuildFactionsScreen(_canvas.transform);
            _screens[MenuScreen.TabletopStaging] = BuildTabletopStagingHud(_canvas.transform);

            _settingsPanel = BuildSettingsScreen(_canvas.transform);
            _screens[MenuScreen.Settings] = _settingsPanel;

            _pauseOverlay = BuildPauseOverlay(_canvas.transform);
            _pauseOverlay.SetActive(false);

            // Transition fade scrim (0.3s unscaled crossfade)
            _fadeScrim = MenuUiKit.CreatePanel("TransitionFade", _canvas.transform, FactionCommandPalette.VoidInk);
            MenuUiKit.StretchFill(_fadeScrim.rectTransform);
            _fadeScrim.gameObject.SetActive(false);
        }

        // ==================================================================== MAIN MENU
        private GameObject BuildMainMenuScreen(Transform parent)
        {
            RectTransform root = MenuUiKit.CreateRect("MainMenuScreen", parent);
            MenuUiKit.StretchFill(root);

            // Left command rail scrim
            UnityEngine.UI.Image rail = MenuUiKit.CreatePanel("CommandRail", root, FactionCommandPalette.UiPanelScrim, FactionCommandPalette.UiBorderTeal, 1.5f);
            rail.rectTransform.anchorMin = new Vector2(0f, 0f);
            rail.rectTransform.anchorMax = new Vector2(0f, 1f);
            rail.rectTransform.pivot = new Vector2(0f, 0.5f);
            rail.rectTransform.sizeDelta = new Vector2(540f, 0f);

            RectTransform content = MenuUiKit.CreateRect("Content", rail.transform);
            MenuUiKit.StretchFill(content, 48f, 44f, 44f, 54f);
            UnityEngine.UI.VerticalLayoutGroup vlg = content.gameObject.AddComponent<UnityEngine.UI.VerticalLayoutGroup>();
            vlg.spacing = 14f;
            vlg.childControlWidth = true;
            vlg.childControlHeight = true;
            vlg.childForceExpandWidth = true;
            vlg.childForceExpandHeight = false;

            TextMeshProUGUI tag = MenuUiKit.CreateText("Tag", content, "TURN-BASED TABLETOP WARGAME  ·  UNITY 6", 13f, FactionCommandPalette.TacticalTeal, FontStyles.Bold);
            tag.gameObject.AddComponent<UnityEngine.UI.LayoutElement>().preferredHeight = 22f;

            TextMeshProUGUI title1 = MenuUiKit.CreateText("TitleTop", content, "FACTION", 64f, FactionCommandPalette.IvoryLight, FontStyles.Bold);
            title1.gameObject.AddComponent<UnityEngine.UI.LayoutElement>().preferredHeight = 62f;

            TextMeshProUGUI title2 = MenuUiKit.CreateText("TitleSub", content, "COMMAND", 48f, FactionCommandPalette.BrassGold, FontStyles.Bold);
            title2.gameObject.AddComponent<UnityEngine.UI.LayoutElement>().preferredHeight = 52f;

            UnityEngine.UI.Image divider = MenuUiKit.CreatePanel("Divider", content, FactionCommandPalette.BrassGold);
            divider.gameObject.AddComponent<UnityEngine.UI.LayoutElement>().preferredHeight = 3f;

            TextMeshProUGUI motto = MenuUiKit.CreateText("Motto", content, "Import custom .glb factions. Command 5-phase tabletop battles solo or over Hamachi & Radmin VPN.", 15f, FactionCommandPalette.MutedAsh);
            motto.gameObject.AddComponent<UnityEngine.UI.LayoutElement>().preferredHeight = 56f;

            MenuUiKit.CreateButton("BtnCampaign", content, "CAMPAIGN", () => ShowScreen(MenuScreen.Campaign), primary: true, height: 60f, fontSize: 22f);
            MenuUiKit.CreateButton("BtnSkirmish", content, "SKIRMISH", () => ShowScreen(MenuScreen.Skirmish), primary: false, height: 56f, fontSize: 20f);
            MenuUiKit.CreateButton("BtnMultiplayer", content, "MULTIPLAYER  (HAMACHI / RADMIN VPN)", () =>
            {
                _vpn.RefreshAdapters();
                RefreshMultiplayerUi();
                ShowScreen(MenuScreen.Multiplayer);
            }, primary: false, height: 56f, fontSize: 18f);
            MenuUiKit.CreateButton("BtnFactions", content, "CUSTOM FACTIONS", () =>
            {
                RefreshFactionsText();
                ShowScreen(MenuScreen.Factions);
            }, primary: false, height: 52f, fontSize: 18f);
            MenuUiKit.CreateButton("BtnSettings", content, "SETTINGS", () => OpenSettings(MenuScreen.Main), primary: false, height: 52f, fontSize: 18f);
            MenuUiKit.CreateButton("BtnQuit", content, "QUIT", QuitGame, primary: false, height: 48f, fontSize: 17f);

            // Version + VPN pill bottom-right
            UnityEngine.UI.Image footer = MenuUiKit.CreatePanel("FooterPill", root, FactionCommandPalette.UiPanelScrim, FactionCommandPalette.UiBorderTeal, 1f);
            footer.rectTransform.anchorMin = new Vector2(1f, 0f);
            footer.rectTransform.anchorMax = new Vector2(1f, 0f);
            footer.rectTransform.pivot = new Vector2(1f, 0f);
            footer.rectTransform.anchoredPosition = new Vector2(-28f, 24f);
            footer.rectTransform.sizeDelta = new Vector2(420f, 44f);
            TextMeshProUGUI footTxt = MenuUiKit.CreateText("FooterText", footer.transform,
                $"v{Application.version}  ·  PRIMARY IP: {_vpn.PrimaryHostAddress()}", 13f, FactionCommandPalette.TacticalTeal, FontStyles.Bold, TextAlignmentOptions.Center);
            MenuUiKit.StretchFill(footTxt.rectTransform, 10f, 4f, 10f, 4f);

            return root.gameObject;
        }

        // ==================================================================== CAMPAIGN
        private GameObject BuildCampaignScreen(Transform parent)
        {
            RectTransform card = CreateSubMenuCard("CampaignScreen", parent, "SECTOR CAMPAIGN", "Lead your custom or core faction across five escalating war-table operations.");

            var factions = FactionLoader.GetAll();
            MenuUiKit.CreateSettingCycler(card, "OPERATION SECTOR",
                () => CampaignSectors[_campaignSectorIndex],
                d => _campaignSectorIndex = Wrap(_campaignSectorIndex + d, CampaignSectors.Length));

            MenuUiKit.CreateSettingCycler(card, "DIFFICULTY",
                () => Difficulties[_campaignDiffIndex],
                d => _campaignDiffIndex = Wrap(_campaignDiffIndex + d, Difficulties.Length));

            MenuUiKit.CreateSettingCycler(card, "PLAYER FACTION",
                () => GetFactionName(_campaignFactionIndex),
                d => _campaignFactionIndex = Wrap(_campaignFactionIndex + d, Math.Max(1, FactionLoader.GetAll().Count)));

            TextMeshProUGUI briefing = MenuUiKit.CreateText("Briefing", card,
                "Campaign rules: Persistent roster across sectors, Command Point carry-over bonuses, and full 5-phase turn structure (Command -> Movement -> Shooting -> Charge -> Fight).",
                15f, FactionCommandPalette.MutedAsh);
            briefing.gameObject.AddComponent<UnityEngine.UI.LayoutElement>().preferredHeight = 64f;

            CreateActionRow(card, "DEPLOY CAMPAIGN", () =>
            {
                EnterTabletopStaging("CAMPAIGN: " + CampaignSectors[_campaignSectorIndex],
                    $"{GetFactionName(_campaignFactionIndex)}  vs  AI ({Difficulties[_campaignDiffIndex]})  ·  1000 PTS");
            }, () => ShowScreen(MenuScreen.Main));

            return card.parent.gameObject;
        }

        // ==================================================================== SKIRMISH
        private GameObject BuildSkirmishScreen(Transform parent)
        {
            RectTransform card = CreateSubMenuCard("SkirmishScreen", parent, "SKIRMISH MATCH", "Configure a standalone tabletop battle between any loaded factions.");

            MenuUiKit.CreateSettingCycler(card, "YOUR FACTION",
                () => GetFactionName(_skirmishPlayerFactionIndex),
                d => _skirmishPlayerFactionIndex = Wrap(_skirmishPlayerFactionIndex + d, Math.Max(1, FactionLoader.GetAll().Count)));

            MenuUiKit.CreateSettingCycler(card, "OPPONENT FACTION (AI)",
                () => GetFactionName(_skirmishAiFactionIndex),
                d => _skirmishAiFactionIndex = Wrap(_skirmishAiFactionIndex + d, Math.Max(1, FactionLoader.GetAll().Count)));

            MenuUiKit.CreateSettingCycler(card, "ARMY POINTS LIMIT",
                () => PointLimits[_skirmishPointsIndex] + " PTS",
                d => _skirmishPointsIndex = Wrap(_skirmishPointsIndex + d, PointLimits.Length));

            MenuUiKit.CreateSettingCycler(card, "BATTLEFIELD TABLE",
                () => BattleMaps[_skirmishMapIndex].ToUpperInvariant(),
                d => _skirmishMapIndex = Wrap(_skirmishMapIndex + d, BattleMaps.Length));

            MenuUiKit.CreateSettingCycler(card, "TURN RULESET",
                () => RulesModes[_skirmishRulesIndex],
                d => _skirmishRulesIndex = Wrap(_skirmishRulesIndex + d, RulesModes.Length));

            CreateActionRow(card, "START SKIRMISH", () =>
            {
                EnterTabletopStaging($"SKIRMISH — {BattleMaps[_skirmishMapIndex].ToUpperInvariant()}",
                    $"{GetFactionName(_skirmishPlayerFactionIndex)}  vs  {GetFactionName(_skirmishAiFactionIndex)}  ·  {PointLimits[_skirmishPointsIndex]} PTS");
            }, () => ShowScreen(MenuScreen.Main));

            return card.parent.gameObject;
        }

        // ==================================================================== MULTIPLAYER (HAMACHI / RADMIN VPN)
        private GameObject BuildMultiplayerScreen(Transform parent)
        {
            RectTransform root = MenuUiKit.CreateRect("MultiplayerScreen", parent);
            MenuUiKit.StretchFill(root);

            UnityEngine.UI.Image panel = MenuUiKit.CreatePanel("MpCard", root, FactionCommandPalette.UiPanelScrim, FactionCommandPalette.UiBorderBrass, 2f);
            panel.rectTransform.anchorMin = new Vector2(0.5f, 0.5f);
            panel.rectTransform.anchorMax = new Vector2(0.5f, 0.5f);
            panel.rectTransform.pivot = new Vector2(0.5f, 0.5f);
            panel.rectTransform.sizeDelta = new Vector2(1240f, 820f);

            RectTransform inner = MenuUiKit.CreateRect("Inner", panel.transform);
            MenuUiKit.StretchFill(inner, 36f, 28f, 36f, 28f);
            UnityEngine.UI.VerticalLayoutGroup vlg = inner.gameObject.AddComponent<UnityEngine.UI.VerticalLayoutGroup>();
            vlg.spacing = 12f;
            vlg.childControlWidth = true;
            vlg.childControlHeight = true;
            vlg.childForceExpandHeight = false;

            TextMeshProUGUI hdr = MenuUiKit.CreateText("Header", inner, "MULTIPLAYER — HAMACHI / RADMIN VPN / LAN", 30f, FactionCommandPalette.BrassGold, FontStyles.Bold);
            hdr.gameObject.AddComponent<UnityEngine.UI.LayoutElement>().preferredHeight = 40f;

            TextMeshProUGUI sub = MenuUiKit.CreateText("Sub", inner,
                "Direct TCP/IP hosting with zero cloud servers. Both players join the same Radmin VPN (26.x.x.x) or Hamachi (25.x.x.x) network, host starts the lobby, and friends connect via IP.",
                14f, FactionCommandPalette.MutedAsh);
            sub.gameObject.AddComponent<UnityEngine.UI.LayoutElement>().preferredHeight = 36f;

            // Detected VPN bar
            UnityEngine.UI.Image vpnBox = MenuUiKit.CreatePanel("VpnBox", inner, FactionCommandPalette.WithAlpha(FactionCommandPalette.CommandSteel, 0.9f), FactionCommandPalette.UiBorderTeal, 1f);
            vpnBox.gameObject.AddComponent<UnityEngine.UI.LayoutElement>().preferredHeight = 56f;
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
            }, primary: false, height: 38f, fontSize: 14f);
            copyBtn.GetComponent<UnityEngine.UI.LayoutElement>().preferredWidth = 175f;

            UnityEngine.UI.Button rescanBtn = MenuUiKit.CreateButton("RescanBtn", vpnBox.transform, "RESCAN", () =>
            {
                _vpn.RefreshAdapters();
                RefreshMultiplayerUi();
            }, primary: false, height: 38f, fontSize: 14f);
            rescanBtn.GetComponent<UnityEngine.UI.LayoutElement>().preferredWidth = 110f;

            // Player Identity + Faction
            _mpNameField = MenuUiKit.CreateInputField(inner, "COMMANDER NAME", GameSettings.CommanderName, "Enter commander callsign...", val =>
            {
                GameSettings.CommanderName = string.IsNullOrWhiteSpace(val) ? "Commander" : val.Trim();
                GameSettings.Save();
                PushLocalMpUpdate();
            });

            MenuUiKit.CreateSettingCycler(inner, "YOUR FACTION",
                () => GetFactionName(_mpFactionIndex),
                d =>
                {
                    _mpFactionIndex = Wrap(_mpFactionIndex + d, Math.Max(1, FactionLoader.GetAll().Count));
                    PushLocalMpUpdate();
                });

            // Two-column Host / Join layout
            RectTransform cols = CreateRow(inner, 250f, 18f);

            // Left: HOST
            UnityEngine.UI.Image hostCol = MenuUiKit.CreatePanel("HostColumn", cols, FactionCommandPalette.WithAlpha(FactionCommandPalette.CommandSteel, 0.72f), FactionCommandPalette.UiBorderBrass, 1f);
            hostCol.gameObject.AddComponent<UnityEngine.UI.LayoutElement>().flexibleWidth = 1f;
            UnityEngine.UI.VerticalLayoutGroup hostVlg = hostCol.gameObject.AddComponent<UnityEngine.UI.VerticalLayoutGroup>();
            hostVlg.padding = new RectOffset(18, 18, 14, 14);
            hostVlg.spacing = 10f;
            hostVlg.childControlWidth = true;
            hostVlg.childControlHeight = true;
            hostVlg.childForceExpandHeight = false;

            TextMeshProUGUI hostHdr = MenuUiKit.CreateText("HostTitle", hostCol.transform, "HOST VPN / LAN MATCH", 18f, FactionCommandPalette.BrassBright, FontStyles.Bold);
            hostHdr.gameObject.AddComponent<UnityEngine.UI.LayoutElement>().preferredHeight = 28f;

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

            MenuUiKit.CreateButton("BtnStartHost", hostCol.transform, "START HOSTING", () =>
            {
                int port = ParsePort(_mpPortField.text);
                _vpn.PointsLimit = PointLimits[_mpPointsIndex];
                _vpn.MaxPlayers = _mpMaxPlayers;
                var fac = GetFaction(_mpFactionIndex);
                _vpn.StartHost(port, GameSettings.CommanderName, fac.id, fac.name);
            }, primary: true, height: 48f, fontSize: 17f);

            // Right: JOIN
            UnityEngine.UI.Image joinCol = MenuUiKit.CreatePanel("JoinColumn", cols, FactionCommandPalette.WithAlpha(FactionCommandPalette.CommandSteel, 0.72f), FactionCommandPalette.UiBorderTeal, 1f);
            joinCol.gameObject.AddComponent<UnityEngine.UI.LayoutElement>().flexibleWidth = 1f;
            UnityEngine.UI.VerticalLayoutGroup joinVlg = joinCol.gameObject.AddComponent<UnityEngine.UI.VerticalLayoutGroup>();
            joinVlg.padding = new RectOffset(18, 18, 14, 14);
            joinVlg.spacing = 10f;
            joinVlg.childControlWidth = true;
            joinVlg.childControlHeight = true;
            joinVlg.childForceExpandHeight = false;

            TextMeshProUGUI joinHdr = MenuUiKit.CreateText("JoinTitle", joinCol.transform, "JOIN FRIEND BY IP", 18f, FactionCommandPalette.TacticalTeal, FontStyles.Bold);
            joinHdr.gameObject.AddComponent<UnityEngine.UI.LayoutElement>().preferredHeight = 28f;

            _mpHostIpField = MenuUiKit.CreateInputField(joinCol.transform, "HOST IP", GameSettings.LastHostIp, "26.x.x.x (Radmin) or 25.x.x.x (Hamachi)", val =>
            {
                GameSettings.LastHostIp = (val ?? "").Trim();
                GameSettings.Save();
            });

            TextMeshProUGUI hint = MenuUiKit.CreateText("Hint", joinCol.transform,
                "Tip: Right-click the host's PC in Radmin VPN or Hamachi -> Copy IPv4 Address, paste above, and click CONNECT.",
                13f, FactionCommandPalette.MutedAsh);
            hint.gameObject.AddComponent<UnityEngine.UI.LayoutElement>().preferredHeight = 50f;

            MenuUiKit.CreateButton("BtnConnect", joinCol.transform, "CONNECT TO HOST", () =>
            {
                string ip = (_mpHostIpField.text ?? "").Trim();
                int port = ParsePort(_mpPortField.text);
                GameSettings.LastHostIp = ip;
                GameSettings.Save();
                _mpLocalReady = false;
                var fac = GetFaction(_mpFactionIndex);
                _vpn.JoinHost(ip, port, GameSettings.CommanderName, fac.id, fac.name);
            }, primary: false, height: 48f, fontSize: 17f);

            // Lobby Status & Connected Roster
            UnityEngine.UI.Image rosterBox = MenuUiKit.CreatePanel("RosterBox", inner, FactionCommandPalette.WithAlpha(FactionCommandPalette.VoidInk, 0.78f), FactionCommandPalette.UiBorderTeal, 1f);
            rosterBox.gameObject.AddComponent<UnityEngine.UI.LayoutElement>().preferredHeight = 148f;
            UnityEngine.UI.VerticalLayoutGroup rVlg = rosterBox.gameObject.AddComponent<UnityEngine.UI.VerticalLayoutGroup>();
            rVlg.padding = new RectOffset(16, 16, 10, 10);
            rVlg.spacing = 6f;
            rVlg.childControlWidth = true;
            rVlg.childControlHeight = true;

            _mpStatusText = MenuUiKit.CreateText("MpStatus", rosterBox.transform, "STATUS: OFFLINE", 15f, FactionCommandPalette.BrassBright, FontStyles.Bold);
            _mpStatusText.gameObject.AddComponent<UnityEngine.UI.LayoutElement>().preferredHeight = 26f;

            _mpRosterText = MenuUiKit.CreateText("MpRoster", rosterBox.transform, "Start hosting or enter a friend's Hamachi / Radmin VPN IP to form a lobby.", 14f, FactionCommandPalette.IvoryLight);
            _mpRosterText.gameObject.AddComponent<UnityEngine.UI.LayoutElement>().flexibleHeight = 1f;

            // Bottom action bar
            RectTransform actions = CreateRow(inner, 54f, 12f);
            _mpLaunchButton = MenuUiKit.CreateButton("BtnLaunchMp", actions, "LAUNCH MULTIPLAYER MATCH", () => _vpn.HostLaunchMatch(), primary: true, height: 50f, fontSize: 17f);
            _mpLaunchButton.GetComponent<UnityEngine.UI.LayoutElement>().flexibleWidth = 1f;

            _mpReadyButton = MenuUiKit.CreateButton("BtnReadyMp", actions, "TOGGLE READY", () =>
            {
                _mpLocalReady = !_mpLocalReady;
                PushLocalMpUpdate();
            }, primary: false, height: 50f, fontSize: 16f);
            _mpReadyButton.GetComponent<UnityEngine.UI.LayoutElement>().preferredWidth = 200f;

            _mpDisconnectButton = MenuUiKit.CreateButton("BtnLeaveMp", actions, "DISCONNECT", () => _vpn.Shutdown(), primary: false, height: 50f, fontSize: 16f);
            _mpDisconnectButton.GetComponent<UnityEngine.UI.LayoutElement>().preferredWidth = 170f;

            UnityEngine.UI.Button backBtn = MenuUiKit.CreateButton("BtnBackMp", actions, "BACK", () => ShowScreen(MenuScreen.Main), primary: false, height: 50f, fontSize: 16f);
            backBtn.GetComponent<UnityEngine.UI.LayoutElement>().preferredWidth = 140f;

            RefreshMultiplayerUi();
            return root.gameObject;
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
            string summary = _vpn.Players.Count >= 2
                ? $"{_vpn.Players[0].commanderName} ({_vpn.Players[0].factionName})  vs  {_vpn.Players[1].commanderName} ({_vpn.Players[1].factionName})"
                : $"{GameSettings.CommanderName} ({GetFactionName(_mpFactionIndex)})  ·  VPN MATCH";
            EnterTabletopStaging($"VPN MULTIPLAYER — {_vpn.MapName.ToUpperInvariant()}", $"{summary}  ·  {_vpn.PointsLimit} PTS");
        }

        // ==================================================================== FACTIONS BROWSER
        private GameObject BuildFactionsScreen(Transform parent)
        {
            RectTransform card = CreateSubMenuCard("FactionsScreen", parent, "LOADED FACTIONS",
                "Drop custom faction folders (faction.json + standard .glb models) into %LOCALAPPDATA%\\FactionCommand\\Factions.");

            UnityEngine.UI.Image box = MenuUiKit.CreatePanel("FactionsBox", card, FactionCommandPalette.WithAlpha(FactionCommandPalette.VoidInk, 0.78f), FactionCommandPalette.UiBorderTeal, 1f);
            box.gameObject.AddComponent<UnityEngine.UI.LayoutElement>().preferredHeight = 360f;
            _factionsListText = MenuUiKit.CreateText("FactionsText", box.transform, "", 15f, FactionCommandPalette.IvoryLight, FontStyles.Normal, TextAlignmentOptions.TopLeft);
            MenuUiKit.StretchFill(_factionsListText.rectTransform, 18f, 14f, 18f, 14f);

            RectTransform row = CreateRow(card, 54f, 12f);
            UnityEngine.UI.Button openBtn = MenuUiKit.CreateButton("OpenFactionsBtn", row, "OPEN FACTIONS FOLDER", () =>
            {
                Directory.CreateDirectory(FactionLoader.UserFactionsDirectory);
                Process.Start(new ProcessStartInfo("explorer.exe", "\"" + FactionLoader.UserFactionsDirectory + "\"") { UseShellExecute = true });
            }, primary: true, height: 50f, fontSize: 16f);
            openBtn.GetComponent<UnityEngine.UI.LayoutElement>().flexibleWidth = 1f;

            UnityEngine.UI.Button reloadBtn = MenuUiKit.CreateButton("ReloadFactionsBtn", row, "RELOAD PACKS", () =>
            {
                FactionLoader.GetAll(forceReload: true);
                RefreshFactionsText();
            }, primary: false, height: 50f, fontSize: 16f);
            reloadBtn.GetComponent<UnityEngine.UI.LayoutElement>().preferredWidth = 210f;

            UnityEngine.UI.Button backBtn = MenuUiKit.CreateButton("BackFactionsBtn", row, "BACK", () => ShowScreen(MenuScreen.Main), primary: false, height: 50f, fontSize: 16f);
            backBtn.GetComponent<UnityEngine.UI.LayoutElement>().preferredWidth = 150f;

            RefreshFactionsText();
            return card.parent.gameObject;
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
        private GameObject BuildSettingsScreen(Transform parent)
        {
            RectTransform card = CreateSubMenuCard("SettingsScreen", parent, "SETTINGS",
                "Display, graphics, audio, tactical camera, and VPN multiplayer defaults (saved automatically).");

            _setDisplayVal = MenuUiKit.CreateSettingCycler(card, "DISPLAY MODE",
                () => GameSettings.DisplayModeNames[GameSettings.DisplayMode],
                d => { GameSettings.DisplayMode = Wrap(GameSettings.DisplayMode + d, GameSettings.DisplayModeNames.Length); GameSettings.Apply(true); GameSettings.Save(); });

            _setResVal = MenuUiKit.CreateSettingCycler(card, "RESOLUTION",
                () => GameSettings.ResolutionLabel(),
                d =>
                {
                    int len = GameSettings.Resolutions().Length;
                    int idx = GameSettings.ResolutionIndex + 1; // 0 = DESKTOP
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

            RectTransform row = CreateRow(card, 54f, 12f);
            UnityEngine.UI.Button applyBtn = MenuUiKit.CreateButton("ApplySettingsBtn", row, "APPLY & SAVE", () =>
            {
                GameSettings.Apply(true);
                GameSettings.Save();
                CloseSettings();
            }, primary: true, height: 50f, fontSize: 17f);
            applyBtn.GetComponent<UnityEngine.UI.LayoutElement>().flexibleWidth = 1f;

            UnityEngine.UI.Button resetBtn = MenuUiKit.CreateButton("ResetSettingsBtn", row, "RESET DEFAULTS", () =>
            {
                GameSettings.ResetDefaults();
                RefreshSettingsWidgets();
            }, primary: false, height: 50f, fontSize: 15f);
            resetBtn.GetComponent<UnityEngine.UI.LayoutElement>().preferredWidth = 200f;

            UnityEngine.UI.Button backBtn = MenuUiKit.CreateButton("BackSettingsBtn", row, "BACK", CloseSettings, primary: false, height: 50f, fontSize: 16f);
            backBtn.GetComponent<UnityEngine.UI.LayoutElement>().preferredWidth = 140f;

            return card.parent.gameObject;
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
        private GameObject BuildTabletopStagingHud(Transform parent)
        {
            RectTransform root = MenuUiKit.CreateRect("TabletopStagingHud", parent);
            MenuUiKit.StretchFill(root);

            // Top tactical phase bar
            UnityEngine.UI.Image topBar = MenuUiKit.CreatePanel("PhaseBar", root, FactionCommandPalette.UiPanelScrim, FactionCommandPalette.UiBorderBrass, 1.5f);
            topBar.rectTransform.anchorMin = new Vector2(0.5f, 1f);
            topBar.rectTransform.anchorMax = new Vector2(0.5f, 1f);
            topBar.rectTransform.pivot = new Vector2(0.5f, 1f);
            topBar.rectTransform.anchoredPosition = new Vector2(0f, -18f);
            topBar.rectTransform.sizeDelta = new Vector2(1180f, 88f);

            UnityEngine.UI.VerticalLayoutGroup tVlg = topBar.gameObject.AddComponent<UnityEngine.UI.VerticalLayoutGroup>();
            tVlg.padding = new RectOffset(22, 22, 10, 10);
            tVlg.spacing = 4f;
            tVlg.childControlWidth = true;
            tVlg.childControlHeight = true;

            _stageTitleText = MenuUiKit.CreateText("StageTitle", topBar.transform, "SKIRMISH", 20f, FactionCommandPalette.BrassGold, FontStyles.Bold, TextAlignmentOptions.Center);
            _stageMatchupText = MenuUiKit.CreateText("StageMatchup", topBar.transform, "", 14f, FactionCommandPalette.MutedAsh, FontStyles.Normal, TextAlignmentOptions.Center);
            _stagePhaseText = MenuUiKit.CreateText("StagePhase", topBar.transform, "", 16f, FactionCommandPalette.TacticalTeal, FontStyles.Bold, TextAlignmentOptions.Center);

            // Bottom command bar
            UnityEngine.UI.Image botBar = MenuUiKit.CreatePanel("BottomBar", root, FactionCommandPalette.UiPanelScrim, FactionCommandPalette.UiBorderTeal, 1.5f);
            botBar.rectTransform.anchorMin = new Vector2(0.5f, 0f);
            botBar.rectTransform.anchorMax = new Vector2(0.5f, 0f);
            botBar.rectTransform.pivot = new Vector2(0.5f, 0f);
            botBar.rectTransform.anchoredPosition = new Vector2(0f, 18f);
            botBar.rectTransform.sizeDelta = new Vector2(960f, 66f);

            UnityEngine.UI.HorizontalLayoutGroup bHlg = botBar.gameObject.AddComponent<UnityEngine.UI.HorizontalLayoutGroup>();
            bHlg.padding = new RectOffset(18, 18, 8, 8);
            bHlg.spacing = 14f;
            bHlg.childControlWidth = true;
            bHlg.childControlHeight = true;
            bHlg.childForceExpandWidth = false;

            _stageTurnText = MenuUiKit.CreateText("TurnInfo", botBar.transform, "BATTLE ROUND 1  ·  CP: 1  ·  WASD PAN · RMB ORBIT · SCROLL ZOOM", 14f, FactionCommandPalette.IvoryLight, FontStyles.Bold);
            _stageTurnText.gameObject.AddComponent<UnityEngine.UI.LayoutElement>().flexibleWidth = 1f;

            UnityEngine.UI.Button nextPhase = MenuUiKit.CreateButton("NextPhaseBtn", botBar.transform, "NEXT PHASE  >", AdvanceTurnPhase, primary: true, height: 48f, fontSize: 16f);
            nextPhase.GetComponent<UnityEngine.UI.LayoutElement>().preferredWidth = 190f;

            UnityEngine.UI.Button pauseBtn = MenuUiKit.CreateButton("PauseBtn", botBar.transform, "MENU (ESC)", () => TogglePause(true), primary: false, height: 48f, fontSize: 15f);
            pauseBtn.GetComponent<UnityEngine.UI.LayoutElement>().preferredWidth = 150f;

            return root.gameObject;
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
            }, primary: false, height: 50f, fontSize: 17f);
            MenuUiKit.CreateButton("QuitFromPauseBtn", card.transform, "QUIT GAME", QuitGame, primary: false, height: 46f, fontSize: 16f);

            return scrim.gameObject;
        }

        // ==================================================================== NAVIGATION & FLOW
        public void ShowScreen(MenuScreen target, bool instant = false)
        {
            ActiveScreen = target;
            IsPaused = false;
            Time.timeScale = 1f;
            if (_pauseOverlay != null) _pauseOverlay.SetActive(false);

            foreach (KeyValuePair<MenuScreen, GameObject> kvp in _screens)
            {
                if (kvp.Value != null) kvp.Value.SetActive(kvp.Key == target);
            }

            if (_backdrop != null)
                _backdrop.InteractiveCamera = (target == MenuScreen.TabletopStaging);

            if (!instant && _fadeScrim != null)
            {
                _fadeAlpha = 0.72f;
                _fadeScrim.color = FactionCommandPalette.WithAlpha(FactionCommandPalette.VoidInk, _fadeAlpha);
                _fadeScrim.gameObject.SetActive(true);
            }
        }

        private void OpenSettings(MenuScreen returnTo)
        {
            _settingsReturnScreen = returnTo;
            RefreshSettingsWidgets();
            ShowScreen(MenuScreen.Settings);
        }

        private void CloseSettings()
        {
            ShowScreen(_settingsReturnScreen);
        }

        private void EnterTabletopStaging(string title, string matchup)
        {
            _battleTurn = 1;
            _commandPoints = 1;
            _currentPhase = TurnPhase.Command;
            if (_stageTitleText != null) _stageTitleText.text = title;
            if (_stageMatchupText != null) _stageMatchupText.text = matchup;
            UpdatePhaseDisplay();
            ShowScreen(MenuScreen.TabletopStaging);
        }

        private void AdvanceTurnPhase()
        {
            int next = ((int)_currentPhase + 1) % 5;
            if (next == 0)
            {
                _battleTurn++;
                _commandPoints++;
            }
            _currentPhase = (TurnPhase)next;
            UpdatePhaseDisplay();
        }

        private void UpdatePhaseDisplay()
        {
            string[] labels = { "COMMAND", "MOVEMENT", "SHOOTING", "CHARGE", "FIGHT" };
            var sb = new StringBuilder();
            for (int i = 0; i < labels.Length; i++)
            {
                if (i > 0) sb.Append("   ›   ");
                if (i == (int)_currentPhase) sb.Append($"[ {labels[i]} ]");
                else sb.Append(labels[i]);
            }
            if (_stagePhaseText != null) _stagePhaseText.text = sb.ToString();
            if (_stageTurnText != null) _stageTurnText.text = $"BATTLE ROUND {_battleTurn}  ·  CP: {_commandPoints}  ·  WASD PAN · RMB ORBIT · SCROLL ZOOM";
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
        private RectTransform CreateSubMenuCard(string name, Transform parent, string title, string subtitle)
        {
            RectTransform root = MenuUiKit.CreateRect(name, parent);
            MenuUiKit.StretchFill(root);

            UnityEngine.UI.Image card = MenuUiKit.CreatePanel("Card", root, FactionCommandPalette.UiPanelScrim, FactionCommandPalette.UiBorderBrass, 2f);
            card.rectTransform.anchorMin = new Vector2(0.5f, 0.5f);
            card.rectTransform.anchorMax = new Vector2(0.5f, 0.5f);
            card.rectTransform.pivot = new Vector2(0.5f, 0.5f);
            card.rectTransform.sizeDelta = new Vector2(880f, 780f);

            UnityEngine.UI.VerticalLayoutGroup vlg = card.gameObject.AddComponent<UnityEngine.UI.VerticalLayoutGroup>();
            vlg.padding = new RectOffset(36, 36, 28, 28);
            vlg.spacing = 12f;
            vlg.childControlWidth = true;
            vlg.childControlHeight = true;
            vlg.childForceExpandWidth = true;
            vlg.childForceExpandHeight = false;

            TextMeshProUGUI hdr = MenuUiKit.CreateText("Header", card.transform, title, 32f, FactionCommandPalette.BrassGold, FontStyles.Bold);
            hdr.gameObject.AddComponent<UnityEngine.UI.LayoutElement>().preferredHeight = 42f;

            TextMeshProUGUI sub = MenuUiKit.CreateText("Subtitle", card.transform, subtitle, 15f, FactionCommandPalette.MutedAsh);
            sub.gameObject.AddComponent<UnityEngine.UI.LayoutElement>().preferredHeight = 36f;

            UnityEngine.UI.Image line = MenuUiKit.CreatePanel("Rule", card.transform, FactionCommandPalette.UiBorderTeal);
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
            RectTransform row = CreateRow(parent, 56f, 14f);
            UnityEngine.UI.Button go = MenuUiKit.CreateButton("PrimaryAction", row, primaryLabel, onPrimary, primary: true, height: 52f, fontSize: 18f);
            go.GetComponent<UnityEngine.UI.LayoutElement>().flexibleWidth = 1f;

            UnityEngine.UI.Button back = MenuUiKit.CreateButton("BackAction", row, "BACK", onBack, primary: false, height: 52f, fontSize: 17f);
            back.GetComponent<UnityEngine.UI.LayoutElement>().preferredWidth = 160f;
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
