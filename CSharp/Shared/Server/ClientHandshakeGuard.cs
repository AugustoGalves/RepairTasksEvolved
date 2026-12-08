using System;
using System.Collections.Generic;
using Barotrauma;
using RepairTasksEvolved.Config;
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
        private sealed class ClientModState
        {
            public bool HasMod;
            public uint ProtocolVersion;
            public DateTime FirstSeenUtc;
            public DateTime LastWarningUtc;
        }

        private readonly Dictionary<byte, ClientModState> _clientStates = new Dictionary<byte, ClientModState>();
        private readonly HashSet<byte> _activeIdsScratch = new HashSet<byte>();
        private readonly List<byte> _staleIdsScratch = new List<byte>();

        public void Reset()
        {
            _clientStates.Clear();
            _activeIdsScratch.Clear();
            _staleIdsScratch.Clear();
        }

        public void RegisterClientHello(NetClient client, uint protocolVersion)
        {
            if (client == null)
            {
                return;
            }

            _clientStates[client.SessionId] = new ClientModState
            {
                HasMod = protocolVersion == ModNetworkHandler.ProtocolVersion,
                ProtocolVersion = protocolVersion,
                FirstSeenUtc = DateTime.UtcNow,
                LastWarningUtc = DateTime.MinValue
            };
        }

        public bool IsClientModded(NetClient? client)
        {
            if (client == null)
            {
                return true;
            }

            return _clientStates.TryGetValue(client.SessionId, out ClientModState? state) && state.HasMod;
        }

        public bool CanSendBlockedWarning(NetClient client)
        {
            if (!_clientStates.TryGetValue(client.SessionId, out ClientModState? state))
            {
                state = new ClientModState { FirstSeenUtc = DateTime.UtcNow };
                _clientStates[client.SessionId] = state;
            }

            DateTime now = DateTime.UtcNow;
            if ((now - state.LastWarningUtc).TotalSeconds >= 4.0)
            {
                state.LastWarningUtc = now;
                return true;
            }

            return false;
        }

        public void Update(float deltaTime)
        {
#if SERVER
            if (GameMain.Server == null)
            {
                return;
            }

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

            DateTime now = DateTime.UtcNow;
            UnmoddedClientPolicy policy = ModSettings.Current.UnmoddedPolicy;
            float timeout = ModSettings.Current.HandshakeTimeoutSeconds;

            for (int i = connectedClients.Count - 1; i >= 0; i--)
            {
                NetClient client = connectedClients[i];
                if (!_clientStates.TryGetValue(client.SessionId, out ClientModState? state))
                {
                    state = new ClientModState
                    {
                        HasMod = false,
                        FirstSeenUtc = now,
                        LastWarningUtc = DateTime.MinValue
                    };
                    _clientStates[client.SessionId] = state;
                }

                if (!state.HasMod &&
                    policy == UnmoddedClientPolicy.KickClient &&
                    client.Connection != GameMain.Server.OwnerConnection &&
                    (now - state.FirstSeenUtc).TotalSeconds >= timeout)
                {
                    LocalizedString reasonLoc = TextManager.Get("rte.kick_reason").Fallback(
                        "This server requires the 'Repair Tasks Evolved' client mod.");
                    GameMain.Server.KickClient(client, reasonLoc.Value);
                    _clientStates.Remove(client.SessionId);
                }
            }
#endif
        }
    }
}