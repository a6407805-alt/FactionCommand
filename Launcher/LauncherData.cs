using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace FactionCommandLauncher
{
    /// <summary>release-info.json on the "latest" release, written by Unity's FactionCommand > Publish Update.</summary>
    public sealed class ReleaseInfo
    {
        [JsonPropertyName("version")] public string Version { get; set; } = "";
        [JsonPropertyName("zip")] public string Zip { get; set; } = "FactionCommand-Windows.zip";
        [JsonPropertyName("zipSize")] public long ZipSize { get; set; }
        [JsonPropertyName("exe")] public string Exe { get; set; } = "FactionCommand.exe";
        [JsonPropertyName("published")] public string Published { get; set; } = "";
        [JsonPropertyName("title")] public string Title { get; set; } = "";
        [JsonPropertyName("notes")] public string Notes { get; set; } = "";
        [JsonPropertyName("art")] public string Art { get; set; } = "";
    }

    /// <summary>launcher-info.json on the "latest" release, written by the GitHub workflow that builds this exe.</summary>
    public sealed class LauncherInfo
    {
        [JsonPropertyName("size")] public long Size { get; set; }
        [JsonPropertyName("commit")] public string Commit { get; set; } = "";
    }

    /// <summary>One entry of patch-notes.json (newest first).</summary>
    public sealed class PatchNote
    {
        [JsonPropertyName("version")] public string Version { get; set; } = "";
        [JsonPropertyName("date")] public string Date { get; set; } = "";
        [JsonPropertyName("title")] public string Title { get; set; } = "";
        [JsonPropertyName("notes")] public string Notes { get; set; } = "";

        [JsonIgnore]
        public string DateText => DateTime.TryParse(Date, CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal, out DateTime d)
            ? d.ToLocalTime().ToString("MMMM d, yyyy", CultureInfo.CurrentCulture).ToUpperInvariant()
            : Date;
    }

    /// <summary>One discovered custom faction pack in the local Factions folder.</summary>
    public sealed class FactionPackInfo
    {
        public string Id { get; set; } = "";
        public string Name { get; set; } = "";
        public string Version { get; set; } = "1.0.0";
        public string Author { get; set; } = "Local";
        public string Description { get; set; } = "";
        public int UnitCount { get; set; }
        public string FolderPath { get; set; } = "";

        public string SummaryLine => $"{Version}  ·  {UnitCount} unit(s)  ·  {Author}";
    }

    /// <summary>Detected Hamachi / Radmin VPN / LAN adapter address for direct IP hosting.</summary>
    public sealed class VpnEndpointInfo
    {
        public string Label { get; set; } = "";
        public string Address { get; set; } = "";
        public string AdapterName { get; set; } = "";
        public int Priority { get; set; }

        public string Display => $"{Label}: {Address}";
    }

    /// <summary>The launcher's own settings: %LOCALAPPDATA%\FactionCommand\launcher.json.</summary>
    public sealed class LauncherSettings
    {
        public static readonly string DataDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "FactionCommand");
        private static readonly string FilePath = Path.Combine(DataDir, "launcher.json");

        [JsonPropertyName("installDir")] public string InstallDir { get; set; } = Path.Combine(DataDir, "Game");
        [JsonPropertyName("closeOnPlay")] public bool CloseOnPlay { get; set; } = true;
        [JsonPropertyName("autoUpdate")] public bool AutoUpdate { get; set; } = true;
        [JsonPropertyName("artVersion")] public string ArtVersion { get; set; } = "";

        public static string ArtCachePath => Path.Combine(DataDir, "launcher-art.png");
        public static string UserFactionsDir => Path.Combine(DataDir, "Factions");

        public static LauncherSettings Load()
        {
            try
            {
                if (File.Exists(FilePath))
                {
                    var s = JsonSerializer.Deserialize<LauncherSettings>(File.ReadAllText(FilePath));
                    if (s != null && !string.IsNullOrWhiteSpace(s.InstallDir)) return s;
                }
            }
            catch (Exception ex) when (ex is IOException || ex is JsonException || ex is UnauthorizedAccessException) { }
            return new LauncherSettings();
        }

        public void Save()
        {
            try
            {
                Directory.CreateDirectory(DataDir);
                File.WriteAllText(FilePath, JsonSerializer.Serialize(this, new JsonSerializerOptions { WriteIndented = true }));
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException) { }
        }
    }

    public static class VpnDetector
    {
        public static List<VpnEndpointInfo> DetectAdapters()
        {
            var results = new List<VpnEndpointInfo>();
            try
            {
                foreach (NetworkInterface ni in NetworkInterface.GetAllNetworkInterfaces())
                {
                    if (ni.OperationalStatus != OperationalStatus.Up) continue;
                    if (ni.NetworkInterfaceType == NetworkInterfaceType.Loopback) continue;
                    string desc = (ni.Name + " " + ni.Description).ToLowerInvariant();
                    foreach (UnicastIPAddressInformation ua in ni.GetIPProperties().UnicastAddresses)
                    {
                        if (ua.Address.AddressFamily != AddressFamily.InterNetwork) continue;
                        if (IPAddress.IsLoopback(ua.Address)) continue;
                        string ip = ua.Address.ToString();
                        if (ip.StartsWith("169.254.", StringComparison.Ordinal)) continue;

                        if (desc.Contains("radmin") || ip.StartsWith("26.", StringComparison.Ordinal))
                        {
                            results.Add(new VpnEndpointInfo { Label = "RADMIN VPN", Address = ip, AdapterName = ni.Name, Priority = 0 });
                        }
                        else if (desc.Contains("hamachi") || ip.StartsWith("25.", StringComparison.Ordinal))
                        {
                            results.Add(new VpnEndpointInfo { Label = "HAMACHI", Address = ip, AdapterName = ni.Name, Priority = 1 });
                        }
                        else
                        {
                            results.Add(new VpnEndpointInfo { Label = "LAN", Address = ip, AdapterName = ni.Name, Priority = 2 });
                        }
                    }
                }
            }
            catch (NetworkInformationException) { }
            results.Sort((a, b) => a.Priority.CompareTo(b.Priority));
            return results;
        }
    }

    public static class Json
    {
        public static T? Parse<T>(string text) where T : class => JsonSerializer.Deserialize<T>(text);
        public static List<PatchNote> ParseNotes(string text) => JsonSerializer.Deserialize<List<PatchNote>>(text) ?? new List<PatchNote>();
    }
}
