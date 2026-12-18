using System;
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
using RepairTasksEvolved.Networking;
using NetClient = Barotrauma.Networking.Client;

namespace RepairTasksEvolved.Server
{
    public sealed class ServerSessionController
    {
        private const float MaxSessionDurationSeconds = 180f;

        private static readonly PropertyInfo? FixDurationLowSkillProp =
            typeof(Repairable).GetProperty("FixDurationLowSkill", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
        private static readonly PropertyInfo? FixDurationHighSkillProp =
            typeof(Repairable).GetProperty("FixDurationHighSkill", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);

        private readonly Random _rng = new Random();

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

            if (!IsAuthoritative || character == null || item == null || repairable == null)
            {
                return false;
            }

            SessionManager? sessions = PluginEntry.Instance?.Sessions;
            if (sessions == null)
            {
                return false;
            }

            // Allow bots/AI to use vanilla repair untouched unless a player currently
            // holds a minigame session lock on this exact item.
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
            if (category == EquipmentCategory.Unsupported)
            {
                return false;
            }

            if (NeurotraumaBridge.IsCharacterUnableToRepair(character) || item.Condition >= item.MaxCondition)
            {
                return false;
            }

            if (!repairable.HasRequiredItems(character, addMessage: false))
            {
                return false;
            }

            NetClient? owningClient = FindControllingClient(character);

            if (!GameMain.IsSingleplayer && owningClient != null)
            {
                ClientHandshakeGuard? guard = PluginEntry.Instance?.HandshakeGuard;
                if (guard != null && !guard.IsClientModded(owningClient))
                {
                    switch (ModSettings.Current.UnmoddedPolicy)
                    {
                        case UnmoddedClientPolicy.AllowVanilla:
                            return false;

                        case UnmoddedClientPolicy.BlockRepair:
                        case UnmoddedClientPolicy.KickClient:
                            blockVanillaCompletely = true;
                            if (guard.CanSendBlockedWarning(owningClient))
                            {
                                SendBlockedNotification(owningClient, "rte.unmodded_blocked");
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

            if (DifficultyCalculator.ShouldBypassMinigame(character, item, repairable))
            {
                return false;
            }

            MinigameDescriptor descriptor;
            if (sessions.TryGetPersistedSelection(character.ID, item.ID, out MinigameId persistedId) &&
                MinigameCatalog.TryGet(persistedId, out MinigameDescriptor persistedDesc) &&
                persistedDesc.Category == category)
            {
                descriptor = persistedDesc;
            }
            else
            {
                descriptor = MinigameCatalog.SelectWeightedMinigame(item, category, _rng);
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

            // Cleanly disengage any bot (or residual fixer) via StopRepairing so
            // currentFixerAction, currentRepairItem, animation state, and clients stay synced.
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
            if (!IsAuthoritative)
            {
                return;
            }

            SessionManager? sessions = PluginEntry.Instance?.Sessions;
            if (sessions == null || !sessions.TryGetById(sessionId, out RepairSession session))
            {
                return;
            }

            Character? character = session.Character;
            if (!GameMain.IsSingleplayer)
            {
                if (sender == null || sender.Character == null || sender.Character != character)
                {
                    return;
                }
            }

            sessions.Remove(sessionId, out _);

            Item? item = session.Item;
            Repairable? repairable = session.Repairable;

            if (outcome == RepairSessionOutcome.Cancelled)
            {
                // D-012: Preserve persisted minigame selection on cancellation.
                PluginEntry.Instance?.Network.DispatchEndMinigame(sender, sessionId, RepairSessionOutcome.Cancelled);
                return;
            }

            if (item == null || item.Removed || repairable == null)
            {
                sessions.ClearPersistedForItem(session.ItemEntityId);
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
                    double elapsedSeconds = (DateTime.UtcNow - session.CreatedAtUtc).TotalSeconds;
                    if (elapsedSeconds < descriptor.MinCompletionSeconds * 0.75)
                    {
                        sessions.ClearPersistedForItem(session.ItemEntityId);
                        FailurePenaltyService.ApplyFailurePenalty(item, repairable, character);
                        PluginEntry.Instance?.Network.DispatchEndMinigame(sender, sessionId, RepairSessionOutcome.Failed);
                        return;
                    }
                }

                sessions.ClearPersistedForItem(session.ItemEntityId);
                ApplySuccessOutcome(item, repairable, character);
                PluginEntry.Instance?.Network.DispatchEndMinigame(sender, sessionId, RepairSessionOutcome.Success);
            }
            else if (outcome == RepairSessionOutcome.Failed)
            {
                sessions.ClearPersistedForItem(session.ItemEntityId);
                FailurePenaltyService.ApplyFailurePenalty(item, repairable, character);
                PluginEntry.Instance?.Network.DispatchEndMinigame(sender, sessionId, RepairSessionOutcome.Failed);
            }
        }

        public void Update(float deltaTime)
        {
            if (!IsAuthoritative)
            {
                return;
            }

            SessionManager? sessions = PluginEntry.Instance?.Sessions;
            if (sessions == null)
            {
                return;
            }

            DateTime now = DateTime.UtcNow;
            foreach (RepairSession session in sessions.GetSnapshot())
            {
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
                bool timedOut = (now - session.CreatedAtUtc).TotalSeconds > MaxSessionDurationSeconds;

                if (clientDisconnected || itemGoneOrFull || invalidChar || outOfReach || missingTool || timedOut)
                {
                    if (itemGoneOrFull)
                    {
                        sessions.ClearPersistedForItem(session.ItemEntityId);
                    }
                    sessions.Remove(session.SessionId, out _);
                    PluginEntry.Instance?.Network.DispatchEndMinigame(client, session.SessionId, RepairSessionOutcome.Cancelled);
                }
            }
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

            try
            {
                // Bind CurrentFixer during status effect evaluation so XML conditionals
                // and ActionType.OnUse effects execute identically to vanilla.
                repairable.CurrentFixer = character;

                float remaining = simulatedDuration;
                const float stepDelta = 0.25f;
                while (remaining > 0.0001f)
                {
                    float dt = Math.Min(stepDelta, remaining);
                    repairable.ApplyStatusEffects(ActionType.OnUse, dt, character);
                    remaining -= dt;
                }

                item.Condition = item.MaxCondition;
                repairable.ApplyStatusEffects(ActionType.OnSuccess, 1.0f, character);
            }
            finally
            {
                if (repairable.CurrentFixer == character)
                {
                    repairable.StopRepairing(character);
                }
            }

            // D-018: Reset deterioration after StopRepairing so the synced server event
            // sends CurrentFixer = null and currentFixerAction = FixActions.None to clients.
            repairable.ResetDeterioration();

            if (character.Info != null && repairedAmount > 0f)
            {
                Skill? primaryReq = repairable.RequiredSkills.FirstOrDefault();
                Identifier skillId = primaryReq != null
                    ? primaryReq.Identifier
                    : "mechanical".ToIdentifier();

                character.Info.IncreaseSkillLevel(skillId, repairedAmount * 0.04f);
            }

            // D-016: Trigger native repair achievement hook if available in this build.
            TryNotifyRepairAchievement(item, character);
        }

        private static float EstimateVanillaRepairDuration(Repairable repairable, Character character, float repairedFraction)
        {
            float lowSkillDuration = 20f;
            float highSkillDuration = 5f;

            try
            {
                if (FixDurationLowSkillProp?.GetValue(repairable) is float low && low > 0.1f)
                {
                    lowSkillDuration = low;
                }
                if (FixDurationHighSkillProp?.GetValue(repairable) is float high && high > 0.1f)
                {
                    highSkillDuration = high;
                }
            }
            catch
            {
            }

            Skill? primaryReq = repairable.RequiredSkills.FirstOrDefault();
            float skillRatio = 0.5f;
            if (primaryReq != null && primaryReq.Level > 0f)
            {
                float charSkill = character.GetSkillLevel(primaryReq.Identifier);
                skillRatio = Math.Clamp(charSkill / primaryReq.Level, 0f, 1f);
            }

            float fullBarDuration = MathHelper.Lerp(lowSkillDuration, highSkillDuration, skillRatio);
            return Math.Clamp(fullBarDuration * repairedFraction, 1.0f, 25.0f);
        }

        private static void TryNotifyRepairAchievement(Item item, Character character)
        {
            try
            {
                Type? achType = typeof(Item).Assembly.GetType("Barotrauma.SteamAchievementManager");
                MethodInfo? onRepaired = achType?.GetMethod("OnItemRepaired", BindingFlags.Public | BindingFlags.Static);
                if (onRepaired != null)
                {
                    var parms = onRepaired.GetParameters();
                    if (parms.Length == 2)
                    {
                        onRepaired.Invoke(null, new object[] { item, character });
                    }
                    else if (parms.Length == 1)
                    {
                        onRepaired.Invoke(null, new object[] { item });
                    }
                }
            }
            catch
            {
            }
        }

        // D-021: Use original interaction distance of the item without inflated multiplier.
        private static bool IsWithinReach(Character character, Item item)
        {
            float maxDist = item.InteractDistance > 0f ? item.InteractDistance : 120f;
            return Vector2.DistanceSquared(character.WorldPosition, item.WorldPosition) <= maxDist * maxDist;
        }

        private static NetClient? FindControllingClient(Character character)
        {
#if SERVER
            if (GameMain.Server != null)
            {
                return GameMain.Server.ConnectedClients.FirstOrDefault(c => c.Character == character);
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
    }
}