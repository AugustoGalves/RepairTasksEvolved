using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Barotrauma;
using Barotrauma.Items.Components;
using Barotrauma.Networking;
using Microsoft.Xna.Framework;
using RepairTasksEvolved.Compatibility;
using RepairTasksEvolved.Config;
using RepairTasksEvolved.Core;
using RepairTasksEvolved.Minigames;
using NetClient = Barotrauma.Networking.Client;

namespace RepairTasksEvolved.Server
{
    public sealed class ServerSessionController
    {
        private const float SessionValidationIntervalSeconds = ModBalanceConfig.Session.ValidationIntervalSeconds;
        private const double MinCompletionGraceMultiplier = ModBalanceConfig.Session.MinCompletionGraceMultiplier;
        private const float StatusEffectStepDelta = ModBalanceConfig.Session.StatusEffectStepDelta;
        private const float DefaultLowSkillDuration = ModBalanceConfig.Session.DefaultLowSkillDuration;
        private const float DefaultHighSkillDuration = ModBalanceConfig.Session.DefaultHighSkillDuration;
        private const float MinSimulatedRepairDuration = ModBalanceConfig.Session.MinSimulatedRepairDuration;
        private const float MaxSimulatedRepairDuration = ModBalanceConfig.Session.MaxSimulatedRepairDuration;
        private const float RepairSkillGainPerConditionPoint = ModBalanceConfig.Session.RepairSkillGainPerConditionPoint;
        private const float FallbackInteractDistance = ModBalanceConfig.Session.FallbackInteractDistance;

        private static readonly PropertyInfo? FixDurationLowSkillProp =
            typeof(Repairable).GetProperty("FixDurationLowSkill", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
        private static readonly PropertyInfo? FixDurationHighSkillProp =
            typeof(Repairable).GetProperty("FixDurationHighSkill", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);

        private static readonly object AchievementLookupLock = new object();
        private static bool _achievementLookupDone;
        private static MethodInfo? _onItemRepairedMethod;
        private static int _onItemRepairedParamCount;

        private readonly Random _rng = new Random();
        private readonly Dictionary<Guid, long> _sessionStartTimestamps = new Dictionary<Guid, long>();
        private readonly List<RepairSession> _sessionSnapshotScratch = new List<RepairSession>();
        private float _validationAccumulator;

        public static bool IsAuthoritative
        {
            get
            {
                if (GameMain.IsSingleplayer)
                {
                    return true;
                }
#if SERVER
                return GameMain.NetworkMember is GameServer;
#else
                return false;
#endif
            }
        }

        public bool TryInterceptRepairStart(Character? character, Item? item, Repairable? repairable, out bool blockVanillaCompletely)
        {
            blockVanillaCompletely = false;

            if (!IsAuthoritative || character == null || item == null || repairable == null) return false;

            SessionManager? sessions = PluginEntry.Instance?.Sessions;
            if (sessions == null) return false;

            // Permite que bots/IA usem o reparo vanilla, exceto se um jogador mantiver lock de minigame neste item.
            if (character.IsBot || !character.IsPlayer)
            {
                if (sessions.IsItemLocked(item.ID))
                {
                    blockVanillaCompletely = true;
                    return true;
                }
                return false;
            }

            EquipmentCategory category = EquipmentClassifier.Classify(item);
            if (category == EquipmentCategory.Unsupported) return false;

            if (NeurotraumaBridge.IsCharacterUnableToRepair(character) || item.Condition >= item.MaxCondition)
            {
                return false;
            }

            if (!repairable.HasRequiredItems(character, addMessage: false)) return false;

            NetClient? owningClient = FindControllingClient(character);

            if (!GameMain.IsSingleplayer && owningClient != null)
            {
                ClientHandshakeGuard? guard = PluginEntry.Instance?.HandshakeGuard;
                if (guard != null && !guard.IsClientModded(owningClient))
                {
                    guard.RequestImmediateProbe(owningClient);

                    switch (ModSettings.Current.UnmoddedPolicy)
                    {
                        case UnmoddedClientPolicy.AllowVanilla:
                            return false;

                        case UnmoddedClientPolicy.BlockRepair:
                        case UnmoddedClientPolicy.KickClient:
                            blockVanillaCompletely = true;
                            if (guard.CanSendBlockedWarning(owningClient))
                            {
                                SendUnmoddedBlockedWarning(owningClient);
                            }
                            return true;
                    }
                }
            }

            if (sessions.TryGetByItem(item.ID, out RepairSession existingItemSession))
            {
                if (existingItemSession.CharacterEntityId != character.ID && owningClient != null)
                {
                    SendBlockedNotification(owningClient, "rte.item_busy");
                }
                blockVanillaCompletely = true;
                return true;
            }

            if (sessions.IsCharacterRepairing(character.ID))
            {
                blockVanillaCompletely = true;
                return true;
            }

            if (DifficultyCalculator.ShouldBypassMinigame(character, item, repairable)) return false;

            MinigameDescriptor descriptor;
            if (sessions.TryGetPersistedSelection(character.ID, item.ID, out MinigameId persistedId) &&
                ModSettings.Current.IsMinigameEnabled(persistedId) &&
                MinigameCatalog.TryGet(persistedId, out MinigameDescriptor persistedDesc) &&
                persistedDesc.Category == category)
            {
                descriptor = persistedDesc;
            }
            else
            {
                sessions.TryGetLastFailedMinigame(character.ID, item.ID, out MinigameId lastFailedId);
                if (!MinigameCatalog.TrySelectWeightedMinigame(item, category, _rng, lastFailedId, out MinigameDescriptor? selected) || selected == null)
                {
                    // Todos os minigames desta categoria foram desativados: libera o reparo vanilla.
                    sessions.ClearPersistedForItem(item.ID);
                    return false;
                }
                descriptor = selected;
                sessions.PersistSelection(character.ID, item.ID, descriptor.Id);
            }

            float effectiveSkillFactor = DifficultyCalculator.ComputeEffectiveSkillFactor(
                character, repairable, descriptor.PrimarySkillIdentifier);

            var session = new RepairSession(
                sessionId: Guid.NewGuid(),
                itemEntityId: item.ID,
                characterEntityId: character.ID,
                category: category,
                minigameId: descriptor.Id,
                randomSeed: _rng.Next(),
                effectiveSkillFactor: effectiveSkillFactor,
                initialCondition: item.Condition,
                createdAtUtc: DateTime.UtcNow);

            if (!sessions.TryRegister(session))
            {
                blockVanillaCompletely = true;
                return true;
            }

            _sessionStartTimestamps[session.SessionId] = MonotonicClock.GetTimestamp();

            // Desengaja bots ou fixer residual via StopRepairing para manter estado e clientes sincronizados.
            if (repairable.CurrentFixer != null && repairable.CurrentFixer != character)
            {
                repairable.StopRepairing(repairable.CurrentFixer);
            }

            PluginEntry.Instance?.Network.DispatchStartMinigame(owningClient, session);
            blockVanillaCompletely = true;
            return true;
        }

        public void HandleSubmitResult(NetClient? sender, Guid sessionId, RepairSessionOutcome outcome)
        {
            if (!IsAuthoritative) return;

            SessionManager? sessions = PluginEntry.Instance?.Sessions;
            if (sessions == null || !sessions.TryGetById(sessionId, out RepairSession session)) return;

            Character? character = session.Character;
            if (!GameMain.IsSingleplayer)
            {
                if (sender == null || sender.Character == null || sender.Character != character) return;
            }

            double elapsedSeconds = GetElapsedSeconds(session);
            sessions.Remove(sessionId, out _);
            _sessionStartTimestamps.Remove(sessionId);

            Item? item = session.Item;
            Repairable? repairable = session.Repairable;

            if (outcome == RepairSessionOutcome.Cancelled)
            {
                // Preserva a seleção persistida de minigame em caso de cancelamento.
                PluginEntry.Instance?.Network.DispatchEndMinigame(sender, sessionId, RepairSessionOutcome.Cancelled);
                return;
            }

            if (item == null || item.Removed || repairable == null || item.Condition >= item.MaxCondition)
            {
                sessions.ClearPersistedForItem(session.ItemEntityId);
                sessions.ClearLastFailedForItem(session.ItemEntityId);
                PluginEntry.Instance?.Network.DispatchEndMinigame(sender, sessionId, RepairSessionOutcome.Cancelled);
                return;
            }

            if (character == null || character.IsBot || NeurotraumaBridge.IsCharacterUnableToRepair(character) || !IsWithinReach(character, item))
            {
                PluginEntry.Instance?.Network.DispatchEndMinigame(sender, sessionId, RepairSessionOutcome.Cancelled);
                return;
            }

            if (outcome == RepairSessionOutcome.Success)
            {
                if (!repairable.HasRequiredItems(character, addMessage: false))
                {
                    PluginEntry.Instance?.Network.DispatchEndMinigame(sender, sessionId, RepairSessionOutcome.Cancelled);
                    return;
                }

                if (MinigameCatalog.TryGet(session.MinigameId, out MinigameDescriptor descriptor))
                {
                    float minTimeMult = float.IsFinite(ModSettings.Current.MinCompletionTimeMultiplier)
                        ? Math.Clamp(ModSettings.Current.MinCompletionTimeMultiplier, ModSettings.MinCompletionTimeMultiplierFloor, ModSettings.MaxCompletionTimeMultiplierCeiling)
                        : ModSettings.DefaultMinCompletionTimeMultiplier;
                    double minRequired = descriptor.MinCompletionSeconds * MinCompletionGraceMultiplier * minTimeMult;
                    if (minRequired > 0.0 && elapsedSeconds < minRequired)
                    {
                        ModLog.Warn(
                            $"Rejected early completion for {session.MinigameId} ({elapsedSeconds:F2}s < {minRequired:F2}s); applying failure penalty.");
                        sessions.ClearPersistedForItem(session.ItemEntityId);
                        sessions.RecordFailedMinigame(session.CharacterEntityId, session.ItemEntityId, session.MinigameId);
                        FailurePenaltyService.ApplyFailurePenalty(item, repairable, character);
                        PluginEntry.Instance?.Network.DispatchEndMinigame(sender, sessionId, RepairSessionOutcome.Failed);
                        return;
                    }
                }

                sessions.ClearPersistedForItem(session.ItemEntityId);
                sessions.ClearLastFailedForItem(session.ItemEntityId);
                ApplySuccessOutcome(item, repairable, character);
                PluginEntry.Instance?.Network.DispatchEndMinigame(sender, sessionId, RepairSessionOutcome.Success);
            }
            else if (outcome == RepairSessionOutcome.Failed)
            {
                sessions.ClearPersistedForItem(session.ItemEntityId);
                sessions.RecordFailedMinigame(session.CharacterEntityId, session.ItemEntityId, session.MinigameId);
                FailurePenaltyService.ApplyFailurePenalty(item, repairable, character);
                PluginEntry.Instance?.Network.DispatchEndMinigame(sender, sessionId, RepairSessionOutcome.Failed);
            }
        }

        public void Update(float deltaTime)
        {
            if (!IsAuthoritative) return;

            SessionManager? sessions = PluginEntry.Instance?.Sessions;
            if (sessions == null || sessions.ActiveCount == 0)
            {
                _validationAccumulator = 0f;
                if (_sessionStartTimestamps.Count > 0)
                {
                    _sessionStartTimestamps.Clear();
                }
                return;
            }

            _validationAccumulator += Math.Max(0f, deltaTime);
            if (_validationAccumulator < SessionValidationIntervalSeconds) return;
            _validationAccumulator = 0f;

            sessions.CopyActiveSessionsTo(_sessionSnapshotScratch);
            long nowTs = MonotonicClock.GetTimestamp();

            for (int i = 0; i < _sessionSnapshotScratch.Count; i++)
            {
                RepairSession session = _sessionSnapshotScratch[i];
                Item? item = session.Item;
                Character? character = session.Character;
                Repairable? repairable = session.Repairable;
                NetClient? client = character != null ? FindControllingClient(character) : null;

                bool clientDisconnected = !GameMain.IsSingleplayer && client == null;
                bool itemGoneOrFull = item == null || item.Removed || repairable == null || item.Condition >= item.MaxCondition;
                bool becameBot = character != null && character.IsBot;
                bool invalidChar = becameBot || NeurotraumaBridge.IsCharacterUnableToRepair(character);
                bool outOfReach = !itemGoneOrFull && !invalidChar && !IsWithinReach(character!, item!);
                bool missingTool = !itemGoneOrFull && !invalidChar && !repairable!.HasRequiredItems(character!, addMessage: false);
                float maxSessionSeconds = float.IsFinite(ModSettings.Current.SessionTimeoutSeconds)
                    ? Math.Clamp(ModSettings.Current.SessionTimeoutSeconds, ModSettings.MinSessionTimeoutSeconds, ModSettings.MaxSessionTimeoutSeconds)
                    : ModSettings.DefaultSessionTimeoutSeconds;
                bool timedOut = GetElapsedSeconds(session, nowTs) > maxSessionSeconds;

                if (clientDisconnected || itemGoneOrFull || invalidChar || outOfReach || missingTool || timedOut)
                {
                    if (itemGoneOrFull)
                    {
                        sessions.ClearPersistedForItem(session.ItemEntityId);
                        sessions.ClearLastFailedForItem(session.ItemEntityId);
                    }

                    sessions.Remove(session.SessionId, out _);
                    _sessionStartTimestamps.Remove(session.SessionId);
                    PluginEntry.Instance?.Network.DispatchEndMinigame(client, session.SessionId, RepairSessionOutcome.Cancelled);
                }
            }
        }

        private double GetElapsedSeconds(RepairSession session)
            => GetElapsedSeconds(session, MonotonicClock.GetTimestamp());

        private double GetElapsedSeconds(RepairSession session, long nowTimestamp)
        {
            if (_sessionStartTimestamps.TryGetValue(session.SessionId, out long startTs))
            {
                return MonotonicClock.GetElapsedSeconds(startTs, nowTimestamp);
            }

            double fallback = (DateTime.UtcNow - session.CreatedAtUtc).TotalSeconds;
            return fallback > 0.0 ? fallback : 0.0;
        }

        private static void ApplySuccessOutcome(Item item, Repairable repairable, Character character)
        {
            float maxCond = Math.Max(1f, item.MaxCondition);
            float repairedAmount = Math.Max(0f, maxCond - item.Condition);
            float repairedFraction = Math.Clamp(repairedAmount / maxCond, 0.05f, 1.0f);

            float simulatedDuration = EstimateVanillaRepairDuration(repairable, character, repairedFraction);

            if (repairable.CurrentFixer != null && repairable.CurrentFixer != character)
            {
                repairable.StopRepairing(repairable.CurrentFixer);
            }

            Item? bestRepairItem = FailurePenaltyService.GetBestRepairItem(character, repairable);
            Holdable? holdable = bestRepairItem?.GetComponent<Holdable>();
            bool holdableHasOnUse = holdable != null && holdable.HasStatusEffectsOfType(ActionType.OnUse);
            bool holdableHasOnSuccess = holdable != null && holdable.HasStatusEffectsOfType(ActionType.OnSuccess);

            bool itemRemovedDuringEffects = false;
            try
            {
                // Associa CurrentFixer durante os StatusEffects para que condicionais XML e OnUse rodem como no vanilla
                // (incluindo desgaste/consumo de peças de mods como Immersive Repairs).
                repairable.CurrentFixer = character;

                float remaining = simulatedDuration;
                while (remaining > 0.0001f)
                {
                    if (item.Removed)
                    {
                        itemRemovedDuringEffects = true;
                        break;
                    }

                    float dt = Math.Min(StatusEffectStepDelta, remaining);
                    repairable.ApplyStatusEffects(ActionType.OnUse, dt, character);
                    if (holdableHasOnUse && holdable?.Item != null && !holdable.Item.Removed)
                    {
                        holdable.ApplyStatusEffects(ActionType.OnUse, dt, character);
                    }
                    remaining -= dt;
                }

                if (!itemRemovedDuringEffects && !item.Removed)
                {
                    item.Condition = item.MaxCondition;
                    repairable.ApplyStatusEffects(ActionType.OnSuccess, 1.0f, character);
                    if (holdableHasOnSuccess && holdable?.Item != null && !holdable.Item.Removed)
                    {
                        holdable.ApplyStatusEffects(ActionType.OnSuccess, 1.0f, character);
                    }
                }
            }
            finally
            {
                if (repairable.CurrentFixer == character)
                {
                    repairable.StopRepairing(character);
                }
            }

            if (itemRemovedDuringEffects || item.Removed) return;

            // ResetDeterioration após StopRepairing evita enviar CurrentFixer pendente aos clientes.
            repairable.ResetDeterioration();

            if (character.Info != null && repairedAmount > 0f)
            {
                Skill? primaryReq = repairable.RequiredSkills?.FirstOrDefault();
                Identifier skillId = primaryReq != null
                    ? primaryReq.Identifier
                    : "mechanical".ToIdentifier();

                float skillGainMult = float.IsFinite(ModSettings.Current.RepairSkillGainMultiplier)
                    ? Math.Clamp(ModSettings.Current.RepairSkillGainMultiplier, ModSettings.MinRepairSkillGainMultiplier, ModSettings.MaxRepairSkillGainMultiplier)
                    : ModSettings.DefaultRepairSkillGainMultiplier;
                if (skillGainMult > 0f)
                {
                    character.Info.IncreaseSkillLevel(skillId, repairedAmount * RepairSkillGainPerConditionPoint * skillGainMult);
                }
            }

            TryNotifyRepairAchievement(item, character);
        }

        private static float EstimateVanillaRepairDuration(Repairable repairable, Character character, float repairedFraction)
        {
            float lowSkillDuration = DefaultLowSkillDuration;
            float highSkillDuration = DefaultHighSkillDuration;

            try
            {
                if (FixDurationLowSkillProp?.GetValue(repairable) is float low && float.IsFinite(low) && low > 0.1f)
                {
                    lowSkillDuration = low;
                }
                if (FixDurationHighSkillProp?.GetValue(repairable) is float high && float.IsFinite(high) && high > 0.1f)
                {
                    highSkillDuration = high;
                }
            }
            catch (Exception ex)
            {
                ModLog.Warn($"Failed to read Repairable fix duration properties: {ex.Message}");
            }

            Skill? primaryReq = repairable.RequiredSkills?.FirstOrDefault();
            float skillRatio = 0.5f;
            if (primaryReq != null && primaryReq.Level > 0f)
            {
                float charSkill = character.GetSkillLevel(primaryReq.Identifier);
                skillRatio = Math.Clamp(charSkill / primaryReq.Level, 0f, 1f);
            }

            float fullBarDuration = MathHelper.Lerp(lowSkillDuration, highSkillDuration, skillRatio);
            return Math.Clamp(fullBarDuration * repairedFraction, MinSimulatedRepairDuration, MaxSimulatedRepairDuration);
        }

        private static void TryNotifyRepairAchievement(Item item, Character character)
        {
            try
            {
                if (!_achievementLookupDone)
                {
                    lock (AchievementLookupLock)
                    {
                        if (!_achievementLookupDone)
                        {
                            Type? achType = typeof(Item).Assembly.GetType("Barotrauma.SteamAchievementManager");
                            MethodInfo? method = achType?.GetMethod("OnItemRepaired", BindingFlags.Public | BindingFlags.Static);
                            if (method != null)
                            {
                                _onItemRepairedMethod = method;
                                _onItemRepairedParamCount = method.GetParameters().Length;
                            }
                            _achievementLookupDone = true;
                        }
                    }
                }

                if (_onItemRepairedMethod == null) return;

                if (_onItemRepairedParamCount == 2)
                {
                    _onItemRepairedMethod.Invoke(null, new object[] { item, character });
                }
                else if (_onItemRepairedParamCount == 1)
                {
                    _onItemRepairedMethod.Invoke(null, new object[] { item });
                }
            }
            catch (Exception ex)
            {
                ModLog.Warn($"Failed to notify SteamAchievementManager.OnItemRepaired: {ex.Message}");
            }
        }

        // Usa a distância de interação original do equipamento sem multiplicador artificial.
        private static bool IsWithinReach(Character character, Item item)
        {
            float maxDist = item.InteractDistance > 0f ? item.InteractDistance : FallbackInteractDistance;
            return Vector2.DistanceSquared(character.WorldPosition, item.WorldPosition) <= maxDist * maxDist;
        }

        private static NetClient? FindControllingClient(Character character)
        {
#if SERVER
            if (GameMain.Server != null)
            {
                var clients = GameMain.Server.ConnectedClients;
                for (int i = 0; i < clients.Count; i++)
                {
                    NetClient client = clients[i];
                    if (client != null && client.Character == character) return client;
                }
            }
#endif
            return null;
        }

        private static void SendBlockedNotification(NetClient client, string localizationKey)
        {
#if SERVER
            PluginEntry.Instance?.Network.SendNotifyMessage(client, localizationKey);
#endif
        }

        private static void SendUnmoddedBlockedWarning(NetClient client)
        {
#if SERVER
            if (client?.Connection == null || GameMain.Server == null) return;

            // Envia aviso pelo chat nativo do Barotrauma para funcionar mesmo em clientes sem o mod/C# ativo.
            LocalizedString loc = TextManager.Get("rte.unmodded_blocked");
            string text = loc.Loaded
                ? loc.Value
                : "This server requires the \"Repair Tasks Evolved\" mod (with LuaCs C# enabled) to repair equipment.";

            try
            {
                ChatMessage chatMsg = ChatMessage.Create(
                    string.Empty,
                    $"{ModConstants.LogPrefix} {text}",
                    ChatMessageType.Error,
                    sender: null);
                GameMain.Server.SendDirectChatMessage(chatMsg, client);
            }
            catch (Exception ex)
            {
                ModLog.Warn($"Failed to send native repair-block warning to '{client.Name}': {ex.Message}");
            }

            // Também envia pelo canal do mod caso o cliente tenha RTE ativo e esteja apenas sincronizando o handshake.
            PluginEntry.Instance?.Network.SendNotifyMessage(client, "rte.unmodded_blocked");
#endif
        }
    }
}
