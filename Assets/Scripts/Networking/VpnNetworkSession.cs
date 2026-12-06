using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using UnityEngine;

namespace FactionCommand.Networking
{
    public enum NetworkRole
    {
        Offline,
        Host,
        Client
    }

    [Serializable]
    public class VpnAdapterInfo
    {
        public string label;
        public string ipAddress;
        public string adapterName;
        public int priority; // 0 = Radmin VPN, 1 = Hamachi, 2 = LAN

        public string Display => $"{label}: {ipAddress}";
    }

    [Serializable]
    public class LobbyPlayerState
    {
        public int playerId;
        public string commanderName;
        public string factionId;
        public string factionName;
        public bool isHost;
        public bool isReady;
    }

    [Serializable]
    public class LobbySnapshotMessage
    {
        public string type = "lobby";
        public int pointsLimit = 1000;
        public string mapName = "Shattered Bastion";
        public string worldSeed = "REACH-2552";
        public int biomePreset = 0;
        public bool matchStarted;
        public List<LobbyPlayerState> players = new List<LobbyPlayerState>();
    }

    [Serializable]
    public class NetMessageTypeProbe
    {
        public string type;
    }

    [Serializable]
    public class WelcomeMessage
    {
        public string type = "welcome";
        public int playerId;
    }

    [Serializable]
    public class ClientHelloMessage
    {
        public string type = "hello";
        public string commanderName;
        public string factionId;
        public string factionName;
        public bool isReady;
    }

    /// <summary>
    /// Direct-IP TCP lobby and session manager built for Hamachi (25.x.x.x), Radmin VPN (26.x.x.x), and LAN play.
    /// Zero cloud dependencies: hosts bind directly on TCP port (default 7777) and friends connect with the host's VPN IP.
    /// </summary>
    public class VpnNetworkSession : MonoBehaviour
    {
        public static VpnNetworkSession Instance { get; private set; }

        public NetworkRole Role { get; private set; } = NetworkRole.Offline;
        public string StatusText { get; private set; } = "OFFLINE";
        public int ActivePort { get; private set; } = 7777;
        public string ConnectedHostIp { get; private set; } = "";
        public int PointsLimit { get; set; } = 1000;
        public string MapName { get; set; } = "Shattered Bastion";
        public string WorldSeed { get; set; } = "REACH-2552";
        public int BiomePreset { get; set; } = 0;
        public int MaxPlayers { get; set; } = 2;

        public readonly List<LobbyPlayerState> Players = new List<LobbyPlayerState>();
        public readonly List<VpnAdapterInfo> DetectedAdapters = new List<VpnAdapterInfo>();

        public event Action OnLobbyUpdated;
        public event Action OnMatchLaunched;
        /// <summary>In-match messages (turn plans, results, redos): (fromPlayerId, type, rawJson). Raised on the main thread.</summary>
        public event Action<int, string, string> OnGameMessage;

        /// <summary>This machine's player id: 1 for the host; assigned by the host's welcome message on clients.</summary>
        public int LocalPlayerId { get; private set; } = 1;

        private TcpListener _listener;
        private readonly List<ClientConnection> _clients = new List<ClientConnection>();
        private readonly object _clientsLock = new object();
        private TcpClient _clientSocket;
        private StreamWriter _clientWriter;
        private CancellationTokenSource _cts;
        private int _nextPlayerId = 2;
        private readonly ConcurrentQueue<Action> _mainThreadQueue = new ConcurrentQueue<Action>();

        private sealed class ClientConnection
        {
            public int PlayerId;
            public TcpClient Socket;
            public StreamWriter Writer;
        }

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(gameObject);
                return;
            }
            Instance = this;
            DontDestroyOnLoad(gameObject);
            RefreshAdapters();
        }

        private void Update()
        {
            while (_mainThreadQueue.TryDequeue(out Action act))
            {
                try { act?.Invoke(); }
                catch (Exception ex) { Debug.LogError("[VpnNetworkSession] Main-thread callback error: " + ex); }
            }
        }

        private void OnDestroy()
        {
            Shutdown();
        }

        private void OnApplicationQuit()
        {
            Shutdown();
        }

        public void RefreshAdapters()
        {
            DetectedAdapters.Clear();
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
                            DetectedAdapters.Add(new VpnAdapterInfo { label = "RADMIN VPN", ipAddress = ip, adapterName = ni.Name, priority = 0 });
                        }
                        else if (desc.Contains("hamachi") || ip.StartsWith("25.", StringComparison.Ordinal))
                        {
                            DetectedAdapters.Add(new VpnAdapterInfo { label = "HAMACHI", ipAddress = ip, adapterName = ni.Name, priority = 1 });
                        }
                        else
                        {
                            DetectedAdapters.Add(new VpnAdapterInfo { label = "LAN", ipAddress = ip, adapterName = ni.Name, priority = 2 });
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                Debug.LogWarning("[VpnNetworkSession] Adapter scan warning: " + ex.Message);
            }
            DetectedAdapters.Sort((a, b) => a.priority.CompareTo(b.priority));
        }

        public string PrimaryHostAddress()
        {
            if (DetectedAdapters.Count == 0) RefreshAdapters();
            return DetectedAdapters.Count > 0 ? DetectedAdapters[0].ipAddress : "127.0.0.1";
        }

        public bool StartHost(int port, string commanderName, string factionId, string factionName)
        {
            Shutdown();
            ActivePort = Mathf.Clamp(port, 1024, 65535);
            try
            {
                _cts = new CancellationTokenSource();
                _listener = new TcpListener(IPAddress.Any, ActivePort);
                _listener.Start();
                Role = NetworkRole.Host;
                _nextPlayerId = 2;
                LocalPlayerId = 1;

                Players.Clear();
                Players.Add(new LobbyPlayerState
                {
                    playerId = 1,
                    commanderName = string.IsNullOrWhiteSpace(commanderName) ? "Host" : commanderName.Trim(),
                    factionId = factionId,
                    factionName = factionName,
                    isHost = true,
                    isReady = true
                });

                StatusText = $"HOSTING ON {PrimaryHostAddress()}:{ActivePort} (WAITING FOR PLAYERS)";
                OnLobbyUpdated?.Invoke();
                _ = AcceptLoopAsync(_cts.Token);
                return true;
            }
            catch (Exception ex)
            {
                StatusText = "HOST FAILED: " + ex.Message;
                ShutdownInternal(keepStatus: true);
                OnLobbyUpdated?.Invoke();
                return false;
            }
        }

        public async void JoinHost(string ip, int port, string commanderName, string factionId, string factionName)
        {
            Shutdown();
            string cleanIp = (ip ?? "").Trim();
            ActivePort = Mathf.Clamp(port, 1024, 65535);
            if (!IPAddress.TryParse(cleanIp, out _))
            {
                StatusText = "INVALID IP ADDRESS (ENTER HAMACHI 25.x.x.x, RADMIN 26.x.x.x, OR LAN IP)";
                OnLobbyUpdated?.Invoke();
                return;
            }

            ConnectedHostIp = cleanIp;
            Role = NetworkRole.Client;
            LocalPlayerId = 0; // until the host's welcome arrives
            StatusText = $"CONNECTING TO {cleanIp}:{ActivePort}...";
            OnLobbyUpdated?.Invoke();

            _cts = new CancellationTokenSource();
            CancellationToken ct = _cts.Token;

            try
            {
                _clientSocket = new TcpClient();
                Task connectTask = _clientSocket.ConnectAsync(cleanIp, ActivePort);
                Task timeoutTask = Task.Delay(6000, ct);
                Task finished = await Task.WhenAny(connectTask, timeoutTask);
                if (finished != connectTask || !_clientSocket.Connected)
                    throw new TimeoutException("Timed out. Verify both players are in the same Hamachi/Radmin VPN network and port " + ActivePort + " is open.");

                NetworkStream stream = _clientSocket.GetStream();
                _clientWriter = new StreamWriter(stream, Encoding.UTF8) { AutoFlush = true };

                var hello = new ClientHelloMessage
                {
                    commanderName = string.IsNullOrWhiteSpace(commanderName) ? "Commander" : commanderName.Trim(),
                    factionId = factionId,
                    factionName = factionName,
                    isReady = false
                };
                await _clientWriter.WriteLineAsync(JsonUtility.ToJson(hello));
                StatusText = $"CONNECTED TO {cleanIp}:{ActivePort}";
                OnLobbyUpdated?.Invoke();
                _ = ClientReadLoopAsync(stream, ct);
            }
            catch (Exception ex)
            {
                StatusText = "CONNECTION FAILED: " + ex.Message;
                ShutdownInternal(keepStatus: true);
                OnLobbyUpdated?.Invoke();
            }
        }

        public void UpdateLocalSelection(string commanderName, string factionId, string factionName, bool isReady)
        {
            if (Role == NetworkRole.Host && Players.Count > 0)
            {
                Players[0].commanderName = commanderName;
                Players[0].factionId = factionId;
                Players[0].factionName = factionName;
                Players[0].isReady = isReady;
                BroadcastLobbySnapshot(matchStarted: false);
                OnLobbyUpdated?.Invoke();
            }
            else if (Role == NetworkRole.Client && _clientWriter != null)
            {
                var hello = new ClientHelloMessage
                {
                    commanderName = commanderName,
                    factionId = factionId,
                    factionName = factionName,
                    isReady = isReady
                };
                try { _clientWriter.WriteLine(JsonUtility.ToJson(hello)); }
                catch (Exception) { }
            }
        }

        public void HostLaunchMatch()
        {
            if (Role != NetworkRole.Host) return;
            BroadcastLobbySnapshot(matchStarted: true);
            OnMatchLaunched?.Invoke();
        }

        public void Shutdown()
        {
            ShutdownInternal(keepStatus: false);
            OnLobbyUpdated?.Invoke();
        }

        private void ShutdownInternal(bool keepStatus)
        {
            try { _cts?.Cancel(); } catch (Exception) { }
            _cts = null;

            try { _listener?.Stop(); } catch (Exception) { }
            _listener = null;

            lock (_clientsLock)
            {
                foreach (ClientConnection c in _clients)
                {
                    try { c.Socket?.Close(); } catch (Exception) { }
                }
                _clients.Clear();
            }

            try { _clientSocket?.Close(); } catch (Exception) { }
            _clientSocket = null;
            _clientWriter = null;

            Role = NetworkRole.Offline;
            Players.Clear();
            if (!keepStatus) StatusText = "OFFLINE";
        }

        private async Task AcceptLoopAsync(CancellationToken ct)
        {
            while (!ct.IsCancellationRequested && _listener != null)
            {
                try
                {
                    TcpClient tcp = await _listener.AcceptTcpClientAsync();
                    int pid = _nextPlayerId++;
                    NetworkStream stream = tcp.GetStream();
                    var conn = new ClientConnection
                    {
                        PlayerId = pid,
                        Socket = tcp,
                        Writer = new StreamWriter(stream, Encoding.UTF8) { AutoFlush = true }
                    };

                    lock (_clientsLock)
                    {
                        if (_clients.Count + 1 >= MaxPlayers)
                        {
                            tcp.Close();
                            continue;
                        }
                        _clients.Add(conn);
                    }

                    try { conn.Writer.WriteLine(JsonUtility.ToJson(new WelcomeMessage { playerId = pid })); }
                    catch (Exception) { }

                    _ = HandleClientAsync(conn, stream, ct);
                }
                catch (Exception)
                {
                    break;
                }
            }
        }

        private async Task HandleClientAsync(ClientConnection conn, NetworkStream stream, CancellationToken ct)
        {
            using var reader = new StreamReader(stream, Encoding.UTF8);
            try
            {
                while (!ct.IsCancellationRequested)
                {
                    string line = await reader.ReadLineAsync();
                    if (line == null) break;
                    string msgType = ProbeType(line);
                    if (msgType != "hello")
                    {
                        if (!string.IsNullOrEmpty(msgType))
                        {
                            int from = conn.PlayerId;
                            _mainThreadQueue.Enqueue(() => OnGameMessage?.Invoke(from, msgType, line));
                        }
                        continue;
                    }
                    ClientHelloMessage msg = JsonUtility.FromJson<ClientHelloMessage>(line);
                    if (msg == null || msg.type != "hello") continue;

                    _mainThreadQueue.Enqueue(() =>
                    {
                        LobbyPlayerState existing = Players.Find(p => p.playerId == conn.PlayerId);
                        if (existing == null)
                        {
                            existing = new LobbyPlayerState { playerId = conn.PlayerId, isHost = false };
                            Players.Add(existing);
                        }
                        existing.commanderName = string.IsNullOrWhiteSpace(msg.commanderName) ? $"Commander {conn.PlayerId}" : msg.commanderName;
                        existing.factionId = msg.factionId;
                        existing.factionName = msg.factionName;
                        existing.isReady = msg.isReady;
                        StatusText = $"HOSTING ON {PrimaryHostAddress()}:{ActivePort} ({Players.Count}/{MaxPlayers} PLAYERS)";
                        BroadcastLobbySnapshot(matchStarted: false);
                        OnLobbyUpdated?.Invoke();
                    });
                }
            }
            catch (Exception) { }
            finally
            {
                lock (_clientsLock) _clients.Remove(conn);
                try { conn.Socket?.Close(); } catch (Exception) { }
                _mainThreadQueue.Enqueue(() =>
                {
                    Players.RemoveAll(p => p.playerId == conn.PlayerId);
                    if (Role == NetworkRole.Host)
                    {
                        StatusText = $"HOSTING ON {PrimaryHostAddress()}:{ActivePort} ({Players.Count}/{MaxPlayers} PLAYERS)";
                        BroadcastLobbySnapshot(matchStarted: false);
                        OnLobbyUpdated?.Invoke();
                    }
                });
            }
        }

        // ------------------------------------------------------------------ In-match game messages
        private static string ProbeType(string line)
        {
            try { return JsonUtility.FromJson<NetMessageTypeProbe>(line)?.type; }
            catch (Exception) { return null; }
        }

        /// <summary>Client: send one JSON message to the host. Host: delivered to itself as if from player 1.</summary>
        public void SendGameMessageToHost(string json)
        {
            if (Role == NetworkRole.Host)
            {
                string t = ProbeType(json);
                _mainThreadQueue.Enqueue(() => OnGameMessage?.Invoke(1, t, json));
                return;
            }
            if (Role != NetworkRole.Client || _clientWriter == null) return;
            try { _clientWriter.WriteLine(json); }
            catch (Exception ex) { Debug.LogWarning("[VpnNetworkSession] Send to host failed: " + ex.Message); }
        }

        /// <summary>Host: send one JSON message to every connected client (not to itself).</summary>
        public void BroadcastGameMessage(string json)
        {
            if (Role != NetworkRole.Host) return;
            lock (_clientsLock)
            {
                foreach (ClientConnection c in _clients)
                {
                    try { c.Writer.WriteLine(json); }
                    catch (Exception) { }
                }
            }
        }

        /// <summary>Host: send one JSON message to a single client.</summary>
        public void SendGameMessageToPlayer(int playerId, string json)
        {
            if (Role != NetworkRole.Host) return;
            lock (_clientsLock)
            {
                foreach (ClientConnection c in _clients)
                {
                    if (c.PlayerId != playerId) continue;
                    try { c.Writer.WriteLine(json); }
                    catch (Exception) { }
                }
            }
        }

        private void BroadcastLobbySnapshot(bool matchStarted)
        {
            var snap = new LobbySnapshotMessage
            {
                pointsLimit = PointsLimit,
                mapName = MapName,
                worldSeed = WorldSeed,
                biomePreset = BiomePreset,
                matchStarted = matchStarted,
                players = new List<LobbyPlayerState>(Players)
            };
            string json = JsonUtility.ToJson(snap);
            lock (_clientsLock)
            {
                foreach (ClientConnection c in _clients)
                {
                    try { c.Writer.WriteLine(json); }
                    catch (Exception) { }
                }
            }
        }

        private async Task ClientReadLoopAsync(NetworkStream stream, CancellationToken ct)
        {
            using var reader = new StreamReader(stream, Encoding.UTF8);
            try
            {
                while (!ct.IsCancellationRequested)
                {
                    string line = await reader.ReadLineAsync();
                    if (line == null) break;
                    string msgType = ProbeType(line);
                    if (msgType == "welcome")
                    {
                        WelcomeMessage welcome = JsonUtility.FromJson<WelcomeMessage>(line);
                        if (welcome != null) _mainThreadQueue.Enqueue(() => LocalPlayerId = welcome.playerId);
                        continue;
                    }
                    if (msgType != "lobby")
                    {
                        if (!string.IsNullOrEmpty(msgType))
                            _mainThreadQueue.Enqueue(() => OnGameMessage?.Invoke(1, msgType, line));
                        continue;
                    }
                    LobbySnapshotMessage snap = JsonUtility.FromJson<LobbySnapshotMessage>(line);
                    if (snap == null || snap.type != "lobby") continue;

                    _mainThreadQueue.Enqueue(() =>
                    {
                        PointsLimit = snap.pointsLimit;
                        MapName = snap.mapName;
                        if (!string.IsNullOrWhiteSpace(snap.worldSeed)) WorldSeed = snap.worldSeed;
                        BiomePreset = snap.biomePreset;
                        Players.Clear();
                        if (snap.players != null) Players.AddRange(snap.players);
                        StatusText = $"CONNECTED TO {ConnectedHostIp}:{ActivePort} ({Players.Count} IN LOBBY)";
                        OnLobbyUpdated?.Invoke();
                        if (snap.matchStarted) OnMatchLaunched?.Invoke();
                    });
                }
            }
            catch (Exception) { }
            finally
            {
                _mainThreadQueue.Enqueue(() =>
                {
                    if (Role == NetworkRole.Client)
                    {
                        StatusText = "DISCONNECTED FROM HOST";
                        ShutdownInternal(keepStatus: true);
                        OnLobbyUpdated?.Invoke();
                    }
                });
            }
        }
    }
}
