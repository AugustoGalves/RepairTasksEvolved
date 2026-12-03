using System;
using Barotrauma;
using Barotrauma.Networking;
using RepairTasksEvolved.Config;
using RepairTasksEvolved.Core;
using RepairTasksEvolved.Minigames;
using NetClient = Barotrauma.Networking.Client;

namespace RepairTasksEvolved.Networking
{
    public sealed class ModNetworkHandler
    {
        public const string ChannelName = "RepairTasksEvolved.Net";
        public const uint ProtocolVersion = 101;

        public static event Action<RepairSession>? OnClientStartMinigame;
        public static event Action<Guid, RepairSessionOutcome>? OnClientEndMinigame;

        public void RegisterReceivers()
        {
#if SERVER
            LuaCsSetup.Instance.Networking.Receive(ChannelName, (object[] args) =>
            {
                if (args.Length >= 2 && args[0] is IReadMessage msg && args[1] is NetClient sender)
                {
                    PluginEntry.Instance?.Network.HandleServerReceive(msg, sender);
                }
            });
#endif
#if CLIENT
            LuaCsSetup.Instance.Networking.Receive(ChannelName, (object[] args) =>
            {
                if (args.Length >= 1 && args[0] is IReadMessage msg)
                {
                    PluginEntry.Instance?.Network.HandleClientReceive(msg);
                }
            });
#endif
        }

        public void UnregisterReceivers()
        {
        }

#if CLIENT
        public void SendClientHello()
        {
            if (GameMain.IsSingleplayer || GameMain.Client == null)
            {
                return;
            }

            IWriteMessage msg = LuaCsSetup.Instance.Networking.Start(ChannelName);
            msg.WriteByte((byte)NetPacketType.ClientHello);
            msg.WriteUInt32(ProtocolVersion);
            LuaCsSetup.Instance.Networking.Send(msg);
        }

        public void SendUpdateSettings(UnmoddedClientPolicy policy, bool enableHighSkillBypass)
        {
            if (GameMain.IsSingleplayer || GameMain.Client == null)
            {
                ModSettings.Current.UnmoddedPolicy = policy;
                ModSettings.Current.EnableHighSkillBypass = enableHighSkillBypass;
                ModSettings.Save();
                return;
            }

            IWriteMessage msg = LuaCsSetup.Instance.Networking.Start(ChannelName);
            msg.WriteByte((byte)NetPacketType.UpdateSettings);
            msg.WriteByte((byte)policy);
            msg.WriteBoolean(enableHighSkillBypass);
            LuaCsSetup.Instance.Networking.Send(msg);
        }

        public void SendSubmitResult(Guid sessionId, RepairSessionOutcome outcome)
        {
            if (GameMain.IsSingleplayer)
            {
                PluginEntry.Instance?.ServerController.HandleSubmitResult(null, sessionId, outcome);
                return;
            }

            if (GameMain.Client == null)
            {
                return;
            }

            IWriteMessage msg = LuaCsSetup.Instance.Networking.Start(ChannelName);
            msg.WriteByte((byte)NetPacketType.SubmitResult);
            msg.WriteString(sessionId.ToString("N"));
            msg.WriteByte((byte)outcome);
            LuaCsSetup.Instance.Networking.Send(msg);
        }

        private void HandleClientReceive(IReadMessage msg)
        {
            NetPacketType packetType = (NetPacketType)msg.ReadByte();
            switch (packetType)
            {
                case NetPacketType.SyncSettings:
                    ModSettings.Current.UnmoddedPolicy = (UnmoddedClientPolicy)msg.ReadByte();
                    ModSettings.Current.EnableHighSkillBypass = msg.ReadBoolean();
                    ModSettings.Current.BypassMinConditionFraction = msg.ReadSingle();
                    ModSettings.Current.BypassMinSkillSurplus = msg.ReadSingle();
                    ModSettings.Current.SubmarineMotionMultiplier = msg.ReadSingle();
                    ModSettings.Current.EnableElectricalShockOnFailure = msg.ReadBoolean();
                    break;

                case NetPacketType.StartMinigame:
                {
                    if (!Guid.TryParse(msg.ReadString(), out Guid sessionId))
                    {
                        return;
                    }

                    ushort itemEntityId = msg.ReadUInt16();
                    ushort charEntityId = msg.ReadUInt16();
                    EquipmentCategory category = (EquipmentCategory)msg.ReadByte();
                    MinigameId minigameId = (MinigameId)msg.ReadUInt16();
                    int seed = msg.ReadInt32();
                    float effectiveSkill = msg.ReadSingle();
                    float initialCondition = msg.ReadSingle();

                    var session = new RepairSession(
                        sessionId,
                        itemEntityId,
                        charEntityId,
                        category,
                        minigameId,
                        seed,
                        effectiveSkill,
                        initialCondition,
                        DateTime.UtcNow);

                    PluginEntry.Instance?.Sessions.TryRegister(session);
                    OnClientStartMinigame?.Invoke(session);
                    break;
                }

                case NetPacketType.EndMinigame:
                {
                    if (!Guid.TryParse(msg.ReadString(), out Guid sessionId))
                    {
                        return;
                    }

                    RepairSessionOutcome outcome = (RepairSessionOutcome)msg.ReadByte();
                    PluginEntry.Instance?.Sessions.Remove(sessionId, out _);
                    OnClientEndMinigame?.Invoke(sessionId, outcome);
                    break;
                }

                case NetPacketType.NotifyMessage:
                {
                    string localizationKey = msg.ReadString();
                    LocalizedString text = TextManager.Get(localizationKey);
                    if (text.Loaded)
                    {
                        GUI.AddMessage(text.Value, Microsoft.Xna.Framework.Color.Orange);
                    }
                    break;
                }
            }
        }
#endif

#if SERVER
        private static bool CanManageSettings(NetClient sender)
        {
            if (GameMain.Server == null || sender == null)
            {
                return false;
            }

            return sender.Connection == GameMain.Server.OwnerConnection ||
                   sender.HasPermission(ClientPermissions.ManageSettings);
        }

        private void HandleServerReceive(IReadMessage msg, NetClient sender)
        {
            NetPacketType packetType = (NetPacketType)msg.ReadByte();
            switch (packetType)
            {
                case NetPacketType.ClientHello:
                {
                    uint clientProtocol = msg.ReadUInt32();
                    PluginEntry.Instance?.HandshakeGuard.RegisterClientHello(sender, clientProtocol);
                    SendSyncSettings(sender);
                    break;
                }

                case NetPacketType.SubmitResult:
                {
                    if (!Guid.TryParse(msg.ReadString(), out Guid sessionId))
                    {
                        return;
                    }

                    byte rawOutcome = msg.ReadByte();
                    if (!Enum.IsDefined(typeof(RepairSessionOutcome), rawOutcome))
                    {
                        return;
                    }

                    RepairSessionOutcome outcome = (RepairSessionOutcome)rawOutcome;
                    var sessions = PluginEntry.Instance?.Sessions;
                    if (sessions != null && sessions.TryGetById(sessionId, out RepairSession session))
                    {
                        // Verify sender owns the character in this repair session
                        if (sender.Character == null || sender.Character.ID != session.CharacterEntityId)
                        {
                            return;
                        }

                        // Enforce minimum plausible completion duration against packet spoofing
                        if (outcome == RepairSessionOutcome.Success &&
                            MinigameCatalog.TryGet(session.MinigameId, out MinigameDescriptor desc))
                        {
                            double elapsed = (DateTime.UtcNow - session.CreatedAtUtc).TotalSeconds;
                            if (elapsed < desc.MinCompletionSeconds * 0.75)
                            {
                                outcome = RepairSessionOutcome.Failed;
                            }
                        }
                    }

                    PluginEntry.Instance?.ServerController.HandleSubmitResult(sender, sessionId, outcome);
                    break;
                }

                case NetPacketType.UpdateSettings:
                {
                    byte rawPolicy = msg.ReadByte();
                    bool enableBypass = msg.ReadBoolean();

                    if (!CanManageSettings(sender))
                    {
                        SendSyncSettings(sender);
                        return;
                    }

                    if (Enum.IsDefined(typeof(UnmoddedClientPolicy), rawPolicy))
                    {
                        ModSettings.Current.UnmoddedPolicy = (UnmoddedClientPolicy)rawPolicy;
                    }
                    ModSettings.Current.EnableHighSkillBypass = enableBypass;
                    ModSettings.Save();
                    SendSyncSettings();
                    break;
                }
            }
        }

        public void SendSyncSettings(NetClient? targetClient = null)
        {
            if (GameMain.Server == null)
            {
                return;
            }

            IWriteMessage msg = LuaCsSetup.Instance.Networking.Start(ChannelName);
            msg.WriteByte((byte)NetPacketType.SyncSettings);
            msg.WriteByte((byte)ModSettings.Current.UnmoddedPolicy);
            msg.WriteBoolean(ModSettings.Current.EnableHighSkillBypass);
            msg.WriteSingle(ModSettings.Current.BypassMinConditionFraction);
            msg.WriteSingle(ModSettings.Current.BypassMinSkillSurplus);
            msg.WriteSingle(ModSettings.Current.SubmarineMotionMultiplier);
            msg.WriteBoolean(ModSettings.Current.EnableElectricalShockOnFailure);

            if (targetClient != null)
            {
                LuaCsSetup.Instance.Networking.Send(msg, targetClient.Connection);
            }
            else
            {
                foreach (NetClient client in GameMain.Server.ConnectedClients)
                {
                    LuaCsSetup.Instance.Networking.Send(msg, client.Connection);
                }
            }
        }

        public void SendStartMinigame(NetClient targetClient, RepairSession session)
        {
            IWriteMessage msg = LuaCsSetup.Instance.Networking.Start(ChannelName);
            msg.WriteByte((byte)NetPacketType.StartMinigame);
            msg.WriteString(session.SessionId.ToString("N"));
            msg.WriteUInt16(session.ItemEntityId);
            msg.WriteUInt16(session.CharacterEntityId);
            msg.WriteByte((byte)session.Category);
            msg.WriteUInt16((ushort)session.MinigameId);
            msg.WriteInt32(session.RandomSeed);
            msg.WriteSingle(session.EffectiveSkillFactor);
            msg.WriteSingle(session.InitialCondition);
            LuaCsSetup.Instance.Networking.Send(msg, targetClient.Connection);
        }

        public void SendEndMinigame(NetClient? targetClient, Guid sessionId, RepairSessionOutcome outcome)
        {
            if (targetClient == null || GameMain.Server == null)
            {
                return;
            }

            IWriteMessage msg = LuaCsSetup.Instance.Networking.Start(ChannelName);
            msg.WriteByte((byte)NetPacketType.EndMinigame);
            msg.WriteString(sessionId.ToString("N"));
            msg.WriteByte((byte)outcome);
            LuaCsSetup.Instance.Networking.Send(msg, targetClient.Connection);
        }

        public void SendNotifyMessage(NetClient? targetClient, string localizationKey)
        {
            if (targetClient == null || GameMain.Server == null)
            {
                return;
            }

            IWriteMessage msg = LuaCsSetup.Instance.Networking.Start(ChannelName);
            msg.WriteByte((byte)NetPacketType.NotifyMessage);
            msg.WriteString(localizationKey);
            LuaCsSetup.Instance.Networking.Send(msg, targetClient.Connection);
        }
#endif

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
