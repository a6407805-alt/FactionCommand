using System;
using System.Collections.Generic;
using UnityEngine;

namespace FactionCommand.Core
{
    /// <summary>
    /// Persistent player settings saved in PlayerPrefs and applied at startup.
    /// Covers display mode, resolution/aspect ratio, graphics quality, V-Sync, frame cap,
    /// audio volumes, camera controls, and multiplayer defaults (Commander Name & VPN Port).
    /// </summary>
    public static class GameSettings
    {
        private const string Prefix = "FactionCommand.Settings.v2.";

        public static readonly string[] DisplayModeNames = { "FULLSCREEN", "BORDERLESS WINDOW", "WINDOWED" };
        private static readonly FullScreenMode[] DisplayModes =
        {
            FullScreenMode.ExclusiveFullScreen,
            FullScreenMode.FullScreenWindow,
            FullScreenMode.Windowed
        };
        public static readonly int[] FrameCaps = { 30, 60, 90, 120, 144, 165, 240, 0 };
        public static readonly string[] CombatRulesNames = { "DETERMINISTIC MATH", "CLASSIC DICE ROLLS" };
        public static readonly int[] PlanningTimerOptions = { 0, 60, 90, 120 }; // 0 = OFF
        public static readonly string[] MapSizeNames = { "SMALL (61x61)", "MEDIUM (101x101)", "LARGE (151x151)" };

        public static int CombatRulesMode = 1;       // 0 = Deterministic Tactical Math, 1 = Classic Stat/Dice Rolls (Two-Roll Hit + Scatter)
        public static bool StartWithBasicInfantry = true; // Spawn 2 Assault Rifle infantry at match start alongside Command HQ + Builder
        public static int PlanningTimerIndex = 0;    // 0 = OFF, 1 = 60s, 2 = 90s, 3 = 120s
        public static int MapSizeIndex = 0;          // 0 = Small, 1 = Medium, 2 = Large
        public static FactionCommand.Turns.MapSizePreset ActiveMapSize => (FactionCommand.Turns.MapSizePreset)Mathf.Clamp(MapSizeIndex, 0, 2);
        public static int PlanningTimerSeconds => PlanningTimerOptions[Mathf.Clamp(PlanningTimerIndex, 0, PlanningTimerOptions.Length - 1)];

        public static float MasterVolume = 1f;
        public static float MusicVolume = 0.75f;
        public static float SfxVolume = 0.9f;
        public static float CameraSensitivity = 1f;
        public static bool EdgeScroll = true;

        public static int DisplayMode = 2;       // always start in Windowed mode by default
        public static int ResolutionIndex = -1;  // -1 = default 1600x900 window / desktop
        public static int Quality = -1;          // -1 = project default
        public static bool VSync = true;
        public static int FrameCapIndex = 1;     // 60 FPS when VSync is off

        public static string CommanderName = "Commander";
        public static int DefaultMultiplayerPort = 7777;
        public static string LastHostIp = "26.0.0.1";

        private static bool _loaded;

        public static event Action OnSettingsChanged;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void Boot()
        {
            Load();
            Apply(true);
        }

        public static void Load()
        {
            MasterVolume = Mathf.Clamp01(PlayerPrefs.GetFloat(Prefix + "Master", 1f));
            MusicVolume = Mathf.Clamp01(PlayerPrefs.GetFloat(Prefix + "Music", 0.75f));
            SfxVolume = Mathf.Clamp01(PlayerPrefs.GetFloat(Prefix + "Sfx", 0.9f));
            CameraSensitivity = Mathf.Clamp(PlayerPrefs.GetFloat(Prefix + "CamSens", 1f), 0.25f, 3f);
            EdgeScroll = PlayerPrefs.GetInt(Prefix + "EdgeScroll", 1) == 1;

            DisplayMode = Mathf.Clamp(PlayerPrefs.GetInt(Prefix + "DisplayMode", 2), 0, DisplayModes.Length - 1);
            ResolutionIndex = PlayerPrefs.GetInt(Prefix + "Resolution", -1);
            Quality = PlayerPrefs.GetInt(Prefix + "Quality", -1);
            VSync = PlayerPrefs.GetInt(Prefix + "VSync", 1) == 1;
            FrameCapIndex = Mathf.Clamp(PlayerPrefs.GetInt(Prefix + "FrameCap", 1), 0, FrameCaps.Length - 1);

            string fallbackName = string.IsNullOrWhiteSpace(Environment.UserName) ? "Commander" : Environment.UserName;
            CommanderName = PlayerPrefs.GetString(Prefix + "CommanderName", fallbackName);
            DefaultMultiplayerPort = Mathf.Clamp(PlayerPrefs.GetInt(Prefix + "DefaultPort", 7777), 1024, 65535);
            LastHostIp = PlayerPrefs.GetString(Prefix + "LastHostIp", "26.0.0.1");
            CombatRulesMode = Mathf.Clamp(PlayerPrefs.GetInt(Prefix + "CombatRules", 1), 0, CombatRulesNames.Length - 1);
            StartWithBasicInfantry = PlayerPrefs.GetInt(Prefix + "StartInfantry", 1) == 1;
            PlanningTimerIndex = Mathf.Clamp(PlayerPrefs.GetInt(Prefix + "PlanningTimer", 0), 0, PlanningTimerOptions.Length - 1);
            MapSizeIndex = Mathf.Clamp(PlayerPrefs.GetInt(Prefix + "MapSize", 0), 0, MapSizeNames.Length - 1);

            _loaded = true;
        }

        public static void Save()
        {
            PlayerPrefs.SetFloat(Prefix + "Master", MasterVolume);
            PlayerPrefs.SetFloat(Prefix + "Music", MusicVolume);
            PlayerPrefs.SetFloat(Prefix + "Sfx", SfxVolume);
            PlayerPrefs.SetFloat(Prefix + "CamSens", CameraSensitivity);
            PlayerPrefs.SetInt(Prefix + "EdgeScroll", EdgeScroll ? 1 : 0);

            PlayerPrefs.SetInt(Prefix + "DisplayMode", DisplayMode);
            PlayerPrefs.SetInt(Prefix + "Resolution", ResolutionIndex);
            PlayerPrefs.SetInt(Prefix + "Quality", Quality);
            PlayerPrefs.SetInt(Prefix + "VSync", VSync ? 1 : 0);
            PlayerPrefs.SetInt(Prefix + "FrameCap", FrameCapIndex);

            PlayerPrefs.SetString(Prefix + "CommanderName", CommanderName);
            PlayerPrefs.SetInt(Prefix + "DefaultPort", DefaultMultiplayerPort);
            PlayerPrefs.SetString(Prefix + "LastHostIp", LastHostIp);
            PlayerPrefs.SetInt(Prefix + "CombatRules", CombatRulesMode);
            PlayerPrefs.SetInt(Prefix + "StartInfantry", StartWithBasicInfantry ? 1 : 0);
            PlayerPrefs.SetInt(Prefix + "PlanningTimer", PlanningTimerIndex);
            PlayerPrefs.SetInt(Prefix + "MapSize", MapSizeIndex);
            PlayerPrefs.Save();
        }

        public static void ResetDefaults()
        {
            MasterVolume = 1f;
            MusicVolume = 0.75f;
            SfxVolume = 0.9f;
            CameraSensitivity = 1f;
            EdgeScroll = true;
            DisplayMode = 2;
            ResolutionIndex = -1;
            Quality = Mathf.Max(0, QualitySettings.names.Length - 1);
            VSync = true;
            FrameCapIndex = 1;
            DefaultMultiplayerPort = 7777;
            Save();
            Apply(true);
        }

        public static Resolution[] Resolutions()
        {
            Resolution[] all = Screen.resolutions;
            var list = new List<Resolution>();
            foreach (Resolution r in all)
            {
                bool dup = false;
                for (int i = 0; i < list.Count; i++)
                {
                    if (list[i].width == r.width && list[i].height == r.height)
                    {
                        dup = true;
                        break;
                    }
                }
                if (!dup) list.Add(r);
            }
            if (list.Count == 0) list.Add(new Resolution { width = Screen.width, height = Screen.height });
            return list.ToArray();
        }

        public static string ResolutionLabel()
        {
            Resolution[] res = Resolutions();
            if (ResolutionIndex < 0 || ResolutionIndex >= res.Length) return "DESKTOP";
            Resolution r = res[ResolutionIndex];
            return $"{r.width} x {r.height}  ({AspectName(r.width, r.height)})";
        }

        private static string AspectName(int w, int h)
        {
            float a = (float)w / Mathf.Max(1, h);
            if (Mathf.Abs(a - 16f / 9f) < 0.02f) return "16:9";
            if (Mathf.Abs(a - 16f / 10f) < 0.02f) return "16:10";
            if (Mathf.Abs(a - 21f / 9f) < 0.06f) return "21:9";
            if (Mathf.Abs(a - 32f / 9f) < 0.06f) return "32:9";
            if (Mathf.Abs(a - 4f / 3f) < 0.02f) return "4:3";
            return a.ToString("0.00") + ":1";
        }

        public static string QualityLabel()
        {
            string[] names = QualitySettings.names;
            int q = Quality < 0 ? QualitySettings.GetQualityLevel() : Mathf.Clamp(Quality, 0, names.Length - 1);
            return names.Length > 0 ? names[q].ToUpperInvariant() : "DEFAULT";
        }

        public static string FrameCapLabel() => FrameCaps[FrameCapIndex] == 0 ? "UNLIMITED" : FrameCaps[FrameCapIndex] + " FPS";

        public static void Apply(bool display = true)
        {
            if (!_loaded) Load();
            AudioListener.volume = Mathf.Clamp01(MasterVolume);
            if (Quality >= 0 && Quality < QualitySettings.names.Length && Quality != QualitySettings.GetQualityLevel())
                QualitySettings.SetQualityLevel(Quality, true);

            QualitySettings.vSyncCount = VSync ? 1 : 0;
            Application.targetFrameRate = VSync ? -1 : (FrameCaps[FrameCapIndex] == 0 ? -1 : FrameCaps[FrameCapIndex]);

#if !UNITY_EDITOR
            if (display)
            {
                FullScreenMode mode = DisplayModes[Mathf.Clamp(DisplayMode, 0, DisplayModes.Length - 1)];
                Resolution[] res = Resolutions();
                if (ResolutionIndex >= 0 && ResolutionIndex < res.Length)
                {
                    Screen.SetResolution(res[ResolutionIndex].width, res[ResolutionIndex].height, mode);
                }
                else if (mode == FullScreenMode.Windowed)
                {
                    int w = Mathf.Min(1600, Mathf.Max(1280, Display.main.systemWidth - 140));
                    int h = Mathf.Min(900, Mathf.Max(720, Display.main.systemHeight - 140));
                    Screen.SetResolution(w, h, FullScreenMode.Windowed);
                }
                else
                {
                    Screen.SetResolution(Display.main.systemWidth, Display.main.systemHeight, mode);
                }
            }
#endif
            OnSettingsChanged?.Invoke();
        }
    }
}
