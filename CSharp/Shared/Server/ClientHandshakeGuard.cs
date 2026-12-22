using System;
using System.Collections.Generic;
using Barotrauma;
using RepairTasksEvolved.Config;
using RepairTasksEvolved.Core;
using RepairTasksEvolved.Networking;
using NetClient = Barotrauma.Networking.Client;

namespace RepairTasksEvolved.Server
{
    /// <summary>
    /// Controla quais clientes conectados possuem o mod instalado e aplica a política configurada
    /// (AllowVanilla, BlockRepair ou KickClient).
    /// </summary>
    public sealed class ClientHandshakeGuard
    {
        private const double BlockedWarningCooldownSeconds = 4.0;
        private const double HelloProbeIntervalSeconds = 4.0;
        private const double ImmediateProbeCooldownSeconds = 2.0;
        private const float UpdateIntervalSeconds = 0.5f;

        private sealed class ClientModState
        {
            public bool HasMod;
            public uint ProtocolVersion;
            public long FirstSeenTimestamp;
            public long LastWarningTimestamp;
            public long LastHelloProbeTimestamp;
            public bool ProtocolMismatchLogged;
        }

        private readonly Dictionary<byte, ClientModState> _clientStates = new Dictionary<byte, ClientModState>();
        private readonly HashSet<byte> _activeIdsScratch = new HashSet<byte>();
        private readonly List<byte> _staleIdsScratch = new List<byte>();
        private float _updateTimer;

        public void Reset()
        {
            _clientStates.Clear();
            _activeIdsScratch.Clear();
            _staleIdsScratch.Clear();
            _updateTimer = 0f;
        }

        public void RegisterClientHello(NetClient client, uint protocolVersion)
        {
            if (client == null) return;

            long nowTs = MonotonicClock.GetTimestamp();
            bool compatible = protocolVersion == ModNetworkHandler.ProtocolVersion;

            if (!_clientStates.TryGetValue(client.SessionId, out ClientModState? state))
            {
                state = new ClientModState
                {
                    FirstSeenTimestamp = nowTs,
                    LastWarningTimestamp = 0
                };
                _clientStates[client.SessionId] = state;
            }

            // Preserva FirstSeenTimestamp para que pacotes repetidos inválidos não reiniciem o timeout.
            state.HasMod = compatible;
            state.ProtocolVersion = protocolVersion;

            if (!compatible && !state.ProtocolMismatchLogged)
            {
                state.ProtocolMismatchLogged = true;
                ModLog.Warn(
                    $"Client '{client.Name}' sent mismatched protocol {protocolVersion} (expected {ModNetworkHandler.ProtocolVersion}).");
            }
        }

        public bool IsClientModded(NetClient? client)
        {
            if (client == null) return true;

            return _clientStates.TryGetValue(client.SessionId, out ClientModState? state) && state.HasMod;
        }

        public bool CanSendBlockedWarning(NetClient client)
        {
            if (client == null) return false;

            long nowTs = MonotonicClock.GetTimestamp();
            if (!_clientStates.TryGetValue(client.SessionId, out ClientModState? state))
            {
                state = new ClientModState
                {
                    FirstSeenTimestamp = nowTs,
                    LastWarningTimestamp = nowTs
                };
                _clientStates[client.SessionId] = state;
                return true;
            }

            if (state.LastWarningTimestamp == 0 ||
                MonotonicClock.GetElapsedSeconds(state.LastWarningTimestamp, nowTs) >= BlockedWarningCooldownSeconds)
            {
                state.LastWarningTimestamp = nowTs;
                return true;
            }

            return false;
        }

        public void RequestImmediateProbe(NetClient? client)
        {
#if SERVER
            if (client?.Connection == null || GameMain.Server == null) return;

            long nowTs = MonotonicClock.GetTimestamp();
            if (!_clientStates.TryGetValue(client.SessionId, out ClientModState? state))
            {
                state = new ClientModState
                {
                    HasMod = false,
                    FirstSeenTimestamp = nowTs,
                    LastWarningTimestamp = 0,
                    LastHelloProbeTimestamp = 0
                };
                _clientStates[client.SessionId] = state;
            }

            if (state.HasMod) return;

            if (state.LastHelloProbeTimestamp == 0 ||
                MonotonicClock.GetElapsedSeconds(state.LastHelloProbeTimestamp, nowTs) >= ImmediateProbeCooldownSeconds)
            {
                state.LastHelloProbeTimestamp = nowTs;
                PluginEntry.Instance?.Network.SendRequestHello(client);
            }
#endif
        }

        public void Update(float deltaTime)
        {
#if SERVER
            if (GameMain.Server == null) return;

            _updateTimer += deltaTime;
            if (_updateTimer < UpdateIntervalSeconds) return;
            _updateTimer = 0f;

            var connectedClients = GameMain.Server.ConnectedClients;
            _activeIdsScratch.Clear();
            _staleIdsScratch.Clear();

            for (int i = 0; i < connectedClients.Count; i++)
            {
                _activeIdsScratch.Add(connectedClients[i].SessionId);
            }

            foreach (byte id in _clientStates.Keys)
            {
                if (!_activeIdsScratch.Contains(id))
                {
                    _staleIdsScratch.Add(id);
                }
            }

            for (int i = 0; i < _staleIdsScratch.Count; i++)
            {
                _clientStates.Remove(_staleIdsScratch[i]);
            }

            long nowTs = MonotonicClock.GetTimestamp();
            UnmoddedClientPolicy policy = ModSettings.Current.UnmoddedPolicy;
            float timeout = Math.Clamp(
                ModSettings.Current.HandshakeTimeoutSeconds,
                ModSettings.MinHandshakeTimeoutSeconds,
                ModSettings.MaxHandshakeTimeoutSeconds);

            for (int i = connectedClients.Count - 1; i >= 0; i--)
            {
                NetClient client = connectedClients[i];
                if (client == null) continue;

                if (!_clientStates.TryGetValue(client.SessionId, out ClientModState? state))
                {
                    state = new ClientModState
                    {
                        HasMod = false,
                        FirstSeenTimestamp = nowTs,
                        LastWarningTimestamp = 0
                    };
                    _clientStates[client.SessionId] = state;
                }

                if (!state.HasMod && client.Connection != null)
                {
                    if (state.LastHelloProbeTimestamp == 0 ||
                        MonotonicClock.GetElapsedSeconds(state.LastHelloProbeTimestamp, nowTs) >= HelloProbeIntervalSeconds)
                    {
                        state.LastHelloProbeTimestamp = nowTs;
                        PluginEntry.Instance?.Network.SendRequestHello(client);
                    }
                }

                if (!state.HasMod &&
                    policy == UnmoddedClientPolicy.KickClient &&
                    client.Connection != null &&
                    client.Connection != GameMain.Server.OwnerConnection &&
                    MonotonicClock.GetElapsedSeconds(state.FirstSeenTimestamp, nowTs) >= timeout)
                {
                    LocalizedString reasonLoc = TextManager.Get("rte.kick_reason").Fallback(
                        "Disconnected: Server requires the \"Repair Tasks Evolved\" mod.");
                    ModLog.Info($"Kicking unmodded client '{client.Name}' after {timeout:F0}s handshake timeout.");
                    GameMain.Server.KickClient(client, reasonLoc.Value);
                    _clientStates.Remove(client.SessionId);
                }
            }
#endif
        }
    }
}
