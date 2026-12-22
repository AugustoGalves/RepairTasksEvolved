using System;
using System.Collections.Generic;
using Barotrauma;
using Barotrauma.Networking;
using RepairTasksEvolved.Config;
using RepairTasksEvolved.Core;
using RepairTasksEvolved.Minigames;
using NetClient = Barotrauma.Networking.Client;

namespace RepairTasksEvolved.Networking
{
    public enum NetPacketType : byte
    {
        ClientHello = 1,
        SyncSettings = 2,
        StartMinigame = 3,
        SubmitResult = 4,
        EndMinigame = 5,
        NotifyMessage = 6,
        UpdateSettings = 7,
        RequestHello = 8
    }

    /// <summary>
    /// Gerencia a comunicação entre cliente e servidor através do canal de rede do LuaCs.
    /// </summary>
    public sealed class ModNetworkHandler
    {
        public const string ChannelName = "RepairTasksEvolved.Net";
        public const uint ProtocolVersion = 103;

        public static event Action<RepairSession>? OnClientStartMinigame;
        public static event Action<Guid, RepairSessionOutcome>? OnClientEndMinigame;
        public static event Action? OnClientSettingsSynced;

        private const double AdminPacketMinIntervalSeconds = 0.5;

        private static int _receiverGeneration;
        private bool _receiversRegistered;
        private int _registeredGeneration;
        private object? _registeredNetworkingInstance;
#if SERVER
        private readonly Dictionary<byte, long> _lastHelloTimestamps = new Dictionary<byte, long>();
        private readonly Dictionary<byte, long> _lastSettingsTimestamps = new Dictionary<byte, long>();
#endif

        private static bool IsValidPacketType(byte value)
            => value >= (byte)NetPacketType.ClientHello && value <= (byte)NetPacketType.RequestHello;

        private static bool IsValidPolicy(byte value)
            => value <= (byte)UnmoddedClientPolicy.KickClient;

        private static bool IsValidOutcome(byte value)
            => value <= (byte)RepairSessionOutcome.Failed;

        private static bool IsValidCategory(byte value)
            => value <= (byte)EquipmentCategory.NuclearReactor;

        private static bool IsValidMinigameId(ushort value) => value switch
        {
            (ushort)MinigameId.Monitor_CalibrateSensors or
            (ushort)MinigameId.Monitor_ReconnectCables or
            (ushort)MinigameId.Nav_CalibrateGyroscope or
            (ushort)MinigameId.Nav_AlignCoordinates or
            (ushort)MinigameId.Nav_ReconnectComponents or
            (ushort)MinigameId.Dist_ReconnectWires or
            (ushort)MinigameId.Dist_TightenTerminals or
            (ushort)MinigameId.Engine_ShaftSkillCheck or
            (ushort)MinigameId.SmallPump_PipeGrid5x5 or
            (ushort)MinigameId.LargePump_PipeGrid5x5 or
            (ushort)MinigameId.LargePump_CleanFilter or
            (ushort)MinigameId.Battery_BalanceCells or
            (ushort)MinigameId.O2_CalibrateMix or
            (ushort)MinigameId.O2_SealLeaks or
            (ushort)MinigameId.Reactor_Minesweeper or
            (ushort)MinigameId.Reactor_PipeGrid7x7 => true,
            _ => false
        };

        private static void WriteGuid(IWriteMessage msg, Guid id)
        {
            Span<byte> buf = stackalloc byte[16];
            id.TryWriteBytes(buf);
            for (int i = 0; i < 16; i += 4)
            {
                uint part = (uint)(buf[i] | (buf[i + 1] << 8) | (buf[i + 2] << 16) | (buf[i + 3] << 24));
                msg.WriteUInt32(part);
            }
        }

        private static Guid ReadGuid(IReadMessage msg)
        {
            Span<byte> buf = stackalloc byte[16];
            for (int i = 0; i < 16; i += 4)
            {
                uint part = msg.ReadUInt32();
                buf[i] = (byte)part;
                buf[i + 1] = (byte)(part >> 8);
                buf[i + 2] = (byte)(part >> 16);
                buf[i + 3] = (byte)(part >> 24);
            }
            return new Guid(buf);
        }

        public bool IsClientHandshakeAcknowledged { get; private set; }

        public void ResetHandshakeState()
        {
            IsClientHandshakeAcknowledged = false;
        }

        public void EnsureReceiversRegistered() => RegisterReceivers();

        public void RegisterReceivers()
        {
            var networking = LuaCsSetup.Instance?.Networking;
            if (networking == null)
            {
                if (!_receiversRegistered)
                {
                    ModLog.Warn("LuaCs networking service is unavailable; receivers will retry automatically.");
                }
                return;
            }

            if (_receiversRegistered && ReferenceEquals(_registeredNetworkingInstance, networking)) return;

            int gen = ++_receiverGeneration;
            _registeredGeneration = gen;
            _registeredNetworkingInstance = networking;

#if SERVER
            networking.Receive(ChannelName, (object[] args) =>
            {
                if (gen != _receiverGeneration) return;
                if (args.Length >= 2 && args[0] is IReadMessage msg && args[1] is NetClient sender)
                {
                    PluginEntry.Instance?.Network.HandleServerReceive(msg, sender);
                }
            });
#endif
#if CLIENT
            networking.Receive(ChannelName, (object[] args) =>
            {
                if (gen != _receiverGeneration) return;
                if (args.Length >= 1 && args[0] is IReadMessage msg)
                {
                    PluginEntry.Instance?.Network.HandleClientReceive(msg);
                }
            });
#endif
            _receiversRegistered = true;
        }

        public void ResetServerRateLimits()
        {
#if SERVER
            _lastHelloTimestamps.Clear();
            _lastSettingsTimestamps.Clear();
#endif
        }

        public void UnregisterReceivers()
        {
            if (_receiversRegistered && _registeredGeneration == _receiverGeneration)
            {
                _receiverGeneration++;
            }

            IsClientHandshakeAcknowledged = false;
            OnClientStartMinigame = null;
            OnClientEndMinigame = null;
            OnClientSettingsSynced = null;
            _receiversRegistered = false;
            _registeredNetworkingInstance = null;
            ResetServerRateLimits();
        }

#if CLIENT
        public void SendClientHello()
        {
            if (GameMain.IsSingleplayer || GameMain.Client == null) return;

            EnsureReceiversRegistered();
            var networking = LuaCsSetup.Instance?.Networking;
            if (networking == null) return;

            try
            {
                IWriteMessage msg = networking.Start(ChannelName);
                msg.WriteByte((byte)NetPacketType.ClientHello);
                msg.WriteUInt32(ProtocolVersion);
                networking.Send(msg);
            }
            catch (Exception ex)
            {
                ModLog.Warn($"Deferred ClientHello send until connection is ready: {ex.Message}");
            }
        }

        public void SendUpdateSettings(UnmoddedClientPolicy policy, bool enableHighSkillBypass)
        {
            var draft = new ModSettings();
            draft.CopyFrom(ModSettings.Current);
            if (IsValidPolicy((byte)policy))
            {
                draft.UnmoddedPolicy = policy;
            }

            draft.EnableHighSkillBypass = enableHighSkillBypass;
            SendUpdateSettings(draft);
        }

        /// <summary>
        /// Envia todas as configurações de gameplay autoritativas do servidor (pronto para uso em menu in-game).
        /// Preserva preferências puramente locais do cliente (ex.: OverlayScaleMultiplier).
        /// </summary>
        public void SendUpdateSettings(ModSettings updated)
        {
            if (updated == null) return;

            updated.ClampAll();

            if (GameMain.IsSingleplayer || GameMain.Client == null)
            {
                ModSettings.Current.CopyFrom(updated);
                ModSettings.Save();
                return;
            }

            var networking = LuaCsSetup.Instance?.Networking;
            if (networking == null) return;

            IWriteMessage msg = networking.Start(ChannelName);
            msg.WriteByte((byte)NetPacketType.UpdateSettings);
            WriteGameplaySettingsFields(msg, updated);
            networking.Send(msg);
        }

        public void SendSubmitResult(Guid sessionId, RepairSessionOutcome outcome)
        {
            if (GameMain.IsSingleplayer)
            {
                PluginEntry.Instance?.ServerController.HandleSubmitResult(null, sessionId, outcome);
                return;
            }

            if (GameMain.Client == null) return;

            var networking = LuaCsSetup.Instance?.Networking;
            if (networking == null) return;

            IWriteMessage msg = networking.Start(ChannelName);
            msg.WriteByte((byte)NetPacketType.SubmitResult);
            WriteGuid(msg, sessionId);
            msg.WriteByte((byte)outcome);
            networking.Send(msg);
        }

        private void HandleClientReceive(IReadMessage msg)
        {
            try
            {
                byte rawPacketType = msg.ReadByte();
                if (!IsValidPacketType(rawPacketType)) return;

                NetPacketType packetType = (NetPacketType)rawPacketType;
                switch (packetType)
                {
                    case NetPacketType.SyncSettings:
                        ApplySyncSettingsPacket(msg);
                        break;

                    case NetPacketType.StartMinigame:
                        HandleStartMinigamePacket(msg);
                        break;

                    case NetPacketType.EndMinigame:
                        HandleEndMinigamePacket(msg);
                        break;

                    case NetPacketType.NotifyMessage:
                    {
                        string localizationKey = msg.ReadString();
                        if (!string.IsNullOrWhiteSpace(localizationKey))
                        {
                            LocalizedString text = TextManager.Get(localizationKey);
                            if (text.Loaded)
                            {
                                GUI.AddMessage(text.Value, Microsoft.Xna.Framework.Color.Orange);
                            }
                        }
                        break;
                    }

                    case NetPacketType.RequestHello:
                        SendClientHello();
                        break;
                }
            }
            catch (Exception ex)
            {
                ModLog.Warn($"Ignored malformed client packet: {ex.Message}");
            }
        }

        private void ApplySyncSettingsPacket(IReadMessage msg)
        {
            IsClientHandshakeAcknowledged = true;
            ReadAndApplyGameplaySettingsFields(msg, ModSettings.Current);
            OnClientSettingsSynced?.Invoke();
        }

        private static void HandleStartMinigamePacket(IReadMessage msg)
        {
            Guid sessionId = ReadGuid(msg);
            if (sessionId == Guid.Empty) return;

            ushort itemEntityId = msg.ReadUInt16();
            ushort charEntityId = msg.ReadUInt16();
            byte rawCategory = msg.ReadByte();
            ushort rawMinigameId = msg.ReadUInt16();
            int seed = msg.ReadInt32();
            float effectiveSkill = msg.ReadSingle();
            float initialCondition = msg.ReadSingle();

            if (!IsValidCategory(rawCategory) ||
                !IsValidMinigameId(rawMinigameId) ||
                !float.IsFinite(effectiveSkill) ||
                !float.IsFinite(initialCondition))
            {
                return;
            }

            SessionManager? sessions = PluginEntry.Instance?.Sessions;
            if (sessions != null)
            {
                if (sessions.TryGetById(sessionId, out _)) return;

                // O servidor é autoritativo: descarta sessões locais obsoletas do mesmo item/personagem.
                if (sessions.TryGetByItem(itemEntityId, out RepairSession staleItemSession))
                {
                    sessions.Remove(staleItemSession.SessionId, out _);
                }

                if (sessions.TryGetByCharacter(charEntityId, out RepairSession staleCharSession))
                {
                    sessions.Remove(staleCharSession.SessionId, out _);
                }
            }

            var session = new RepairSession(
                sessionId,
                itemEntityId,
                charEntityId,
                (EquipmentCategory)rawCategory,
                (MinigameId)rawMinigameId,
                seed,
                effectiveSkill,
                initialCondition,
                DateTime.UtcNow);

            sessions?.TryRegister(session);
            OnClientStartMinigame?.Invoke(session);
        }

        private static void HandleEndMinigamePacket(IReadMessage msg)
        {
            Guid sessionId = ReadGuid(msg);
            if (sessionId == Guid.Empty) return;

            byte rawOutcome = msg.ReadByte();
            if (!IsValidOutcome(rawOutcome)) return;

            RepairSessionOutcome outcome = (RepairSessionOutcome)rawOutcome;
            PluginEntry.Instance?.Sessions.Remove(sessionId, out _);
            OnClientEndMinigame?.Invoke(sessionId, outcome);
        }
#endif

#if SERVER
        private static bool CanManageSettings(NetClient sender)
        {
            if (GameMain.Server == null || sender == null) return false;

            return sender.Connection == GameMain.Server.OwnerConnection ||
                   sender.HasPermission(ClientPermissions.ManageSettings);
        }

        private static bool IsRateLimited(Dictionary<byte, long> table, byte senderId, double minIntervalSeconds)
        {
            long now = MonotonicClock.GetTimestamp();
            if (table.TryGetValue(senderId, out long lastTs) &&
                MonotonicClock.GetElapsedSeconds(lastTs, now) < minIntervalSeconds)
            {
                return true;
            }

            if (table.Count > 64)
            {
                table.Clear();
            }

            table[senderId] = now;
            return false;
        }

        private void HandleServerReceive(IReadMessage msg, NetClient sender)
        {
            if (sender == null) return;

            try
            {
                byte rawPacketType = msg.ReadByte();
                if (!IsValidPacketType(rawPacketType)) return;

                NetPacketType packetType = (NetPacketType)rawPacketType;
                switch (packetType)
                {
                    case NetPacketType.ClientHello:
                    {
                        uint clientProtocol = msg.ReadUInt32();
                        if (IsRateLimited(_lastHelloTimestamps, sender.SessionId, AdminPacketMinIntervalSeconds)) return;
                        var guard = PluginEntry.Instance?.HandshakeGuard;
                        guard?.RegisterClientHello(sender, clientProtocol);
                        if (guard == null || guard.IsClientModded(sender))
                        {
                            SendSyncSettings(sender);
                        }
                        break;
                    }

                    case NetPacketType.SubmitResult:
                    {
                        Guid sessionId = ReadGuid(msg);
                        if (sessionId == Guid.Empty) return;

                        byte rawOutcome = msg.ReadByte();
                        if (!IsValidOutcome(rawOutcome)) return;

                        RepairSessionOutcome outcome = (RepairSessionOutcome)rawOutcome;
                        PluginEntry.Instance?.ServerController.HandleSubmitResult(sender, sessionId, outcome);
                        break;
                    }

                    case NetPacketType.UpdateSettings:
                    {
                        var incoming = new ModSettings();
                        incoming.CopyFrom(ModSettings.Current);
                        ReadAndApplyGameplaySettingsFields(msg, incoming);

                        if (IsRateLimited(_lastSettingsTimestamps, sender.SessionId, AdminPacketMinIntervalSeconds))
                        {
                            return;
                        }

                        if (!CanManageSettings(sender))
                        {
                            SendSyncSettings(sender);
                            return;
                        }

                        ModSettings.Current.CopyFrom(incoming);
                        ModSettings.Save();
                        SendSyncSettings();
                        break;
                    }
                }
            }
            catch (Exception ex)
            {
                ModLog.Warn($"Ignored malformed packet from '{sender.Name}': {ex.Message}");
            }
        }

        private static void WriteSyncSettingsPayload(IWriteMessage msg)
        {
            msg.WriteByte((byte)NetPacketType.SyncSettings);
            WriteGameplaySettingsFields(msg, ModSettings.Current);
        }

        public void SendSyncSettings(NetClient? targetClient = null)
        {
            if (GameMain.Server == null) return;

            var networking = LuaCsSetup.Instance?.Networking;
            if (networking == null) return;

            if (targetClient != null)
            {
                if (targetClient.Connection == null) return;

                IWriteMessage singleMsg = networking.Start(ChannelName);
                WriteSyncSettingsPayload(singleMsg);
                networking.Send(singleMsg, targetClient.Connection);
                return;
            }

            var clients = GameMain.Server.ConnectedClients;
            for (int i = 0; i < clients.Count; i++)
            {
                NetClient client = clients[i];
                if (client?.Connection == null) continue;

                IWriteMessage msg = networking.Start(ChannelName);
                WriteSyncSettingsPayload(msg);
                networking.Send(msg, client.Connection);
            }
        }

        public void SendStartMinigame(NetClient targetClient, RepairSession session)
        {
            if (targetClient?.Connection == null || session == null || GameMain.Server == null) return;

            var networking = LuaCsSetup.Instance?.Networking;
            if (networking == null) return;

            IWriteMessage msg = networking.Start(ChannelName);
            msg.WriteByte((byte)NetPacketType.StartMinigame);
            WriteGuid(msg, session.SessionId);
            msg.WriteUInt16(session.ItemEntityId);
            msg.WriteUInt16(session.CharacterEntityId);
            msg.WriteByte((byte)session.Category);
            msg.WriteUInt16((ushort)session.MinigameId);
            msg.WriteInt32(session.RandomSeed);
            msg.WriteSingle(session.EffectiveSkillFactor);
            msg.WriteSingle(session.InitialCondition);
            networking.Send(msg, targetClient.Connection);
        }

        public void SendEndMinigame(NetClient? targetClient, Guid sessionId, RepairSessionOutcome outcome)
        {
            if (targetClient?.Connection == null || GameMain.Server == null) return;

            var networking = LuaCsSetup.Instance?.Networking;
            if (networking == null) return;

            IWriteMessage msg = networking.Start(ChannelName);
            msg.WriteByte((byte)NetPacketType.EndMinigame);
            WriteGuid(msg, sessionId);
            msg.WriteByte((byte)outcome);
            networking.Send(msg, targetClient.Connection);
        }

        public void SendNotifyMessage(NetClient? targetClient, string localizationKey)
        {
            if (targetClient?.Connection == null || GameMain.Server == null || string.IsNullOrWhiteSpace(localizationKey))
            {
                return;
            }

            EnsureReceiversRegistered();
            var networking = LuaCsSetup.Instance?.Networking;
            if (networking == null) return;

            IWriteMessage msg = networking.Start(ChannelName);
            msg.WriteByte((byte)NetPacketType.NotifyMessage);
            msg.WriteString(localizationKey);
            networking.Send(msg, targetClient.Connection);
        }

        public void SendRequestHello(NetClient? targetClient)
        {
            if (targetClient?.Connection == null || GameMain.Server == null) return;

            EnsureReceiversRegistered();
            var networking = LuaCsSetup.Instance?.Networking;
            if (networking == null) return;

            try
            {
                IWriteMessage msg = networking.Start(ChannelName);
                msg.WriteByte((byte)NetPacketType.RequestHello);
                networking.Send(msg, targetClient.Connection);
            }
            catch (Exception ex)
            {
                ModLog.Warn($"Failed to send RequestHello to '{targetClient.Name}': {ex.Message}");
            }
        }
#endif

        private static void WriteGameplaySettingsFields(IWriteMessage msg, ModSettings settings)
        {
            msg.WriteByte((byte)settings.UnmoddedPolicy);
            msg.WriteBoolean(settings.EnableHighSkillBypass);
            msg.WriteSingle(settings.BypassMinConditionFraction);
            msg.WriteSingle(settings.BypassMinSkillSurplus);
            msg.WriteSingle(settings.SubmarineMotionMultiplier);
            msg.WriteBoolean(settings.EnableElectricalShockOnFailure);
            msg.WriteSingle(settings.GlobalDifficultyMultiplier);
            msg.WriteSingle(settings.SkillReliefMultiplier);
            msg.WriteByte((byte)Math.Clamp(settings.FailurePenaltyMultiplier, ModSettings.MinFailurePenaltyMultiplier, ModSettings.MaxFailurePenaltyMultiplier));
            msg.WriteSingle(settings.SessionTimeoutSeconds);
            msg.WriteSingle(settings.MinCompletionTimeMultiplier);
            msg.WriteSingle(settings.RepairSkillGainMultiplier);
            msg.WriteUInt64(settings.DisabledMinigamesMask);
            msg.WriteSingle(settings.HandshakeTimeoutSeconds);
        }

        private static void ReadAndApplyGameplaySettingsFields(IReadMessage msg, ModSettings target)
        {
            byte rawPolicy = msg.ReadByte();
            bool enableBypass = msg.ReadBoolean();
            float minCond = msg.ReadSingle();
            float skillSurplus = msg.ReadSingle();
            float motionMult = msg.ReadSingle();
            bool shock = msg.ReadBoolean();
            float globalDiff = msg.ReadSingle();
            float skillRelief = msg.ReadSingle();
            byte failPenalty = msg.ReadByte();
            float sessionTimeout = msg.ReadSingle();
            float minCompMult = msg.ReadSingle();
            float skillGainMult = msg.ReadSingle();

            ulong disabledMask = msg.BitPosition + 64 <= msg.LengthBits ? msg.ReadUInt64() : target.DisabledMinigamesMask;
            float handshakeTimeout = msg.BitPosition + 32 <= msg.LengthBits ? msg.ReadSingle() : target.HandshakeTimeoutSeconds;

            if (IsValidPolicy(rawPolicy))
            {
                target.UnmoddedPolicy = (UnmoddedClientPolicy)rawPolicy;
            }

            target.EnableHighSkillBypass = enableBypass;
            if (float.IsFinite(minCond)) target.BypassMinConditionFraction = minCond;
            if (float.IsFinite(skillSurplus)) target.BypassMinSkillSurplus = skillSurplus;
            if (float.IsFinite(motionMult)) target.SubmarineMotionMultiplier = motionMult;
            target.EnableElectricalShockOnFailure = shock;
            if (float.IsFinite(globalDiff)) target.GlobalDifficultyMultiplier = globalDiff;
            if (float.IsFinite(skillRelief)) target.SkillReliefMultiplier = skillRelief;
            target.FailurePenaltyMultiplier = failPenalty;
            if (float.IsFinite(sessionTimeout)) target.SessionTimeoutSeconds = sessionTimeout;
            if (float.IsFinite(minCompMult)) target.MinCompletionTimeMultiplier = minCompMult;
            if (float.IsFinite(skillGainMult)) target.RepairSkillGainMultiplier = skillGainMult;
            target.DisabledMinigamesMask = disabledMask;
            if (float.IsFinite(handshakeTimeout)) target.HandshakeTimeoutSeconds = handshakeTimeout;
            target.ClampAll();
        }

        public void DispatchStartMinigame(NetClient? targetClient, RepairSession session)
        {
#if CLIENT
            if (GameMain.IsSingleplayer)
            {
                OnClientStartMinigame?.Invoke(session);
                return;
            }
#endif
#if SERVER
            if (targetClient != null)
            {
                SendStartMinigame(targetClient, session);
            }
#endif
        }

        public void DispatchEndMinigame(NetClient? targetClient, Guid sessionId, RepairSessionOutcome outcome)
        {
#if CLIENT
            if (GameMain.IsSingleplayer)
            {
                OnClientEndMinigame?.Invoke(sessionId, outcome);
                return;
            }
#endif
#if SERVER
            SendEndMinigame(targetClient, sessionId, outcome);
#endif
        }
    }
}
