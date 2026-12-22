using System;
using Barotrauma;
using Barotrauma.Items.Components;
using RepairTasksEvolved.Config;

namespace RepairTasksEvolved.Server
{
    public static class FailurePenaltyService
    {
        private static readonly Identifier ElectricalSkillId = "electrical".ToIdentifier();

        public static void ApplyFailurePenalty(Item item, Repairable repairable, Character? character)
        {
            if (item == null || item.Removed || repairable == null || character == null || character.Removed || character.IsDead)
            {
                return;
            }

            // Espelha Repairable.CheckCharacterSuccess (vanilla).
            if (!repairable.HasAnyStatusEffects) return;

            Item? bestRepairItem = GetBestRepairItem(character, repairable);
            if (bestRepairItem?.Prefab != null && bestRepairItem.Prefab.CannotRepairFail) return;

            if (RequiresElectricalSkill(repairable))
            {
                if (!ModSettings.Current.EnableElectricalShockOnFailure || !ElectricalStateInspector.IsEnergized(item))
                {
                    return;
                }
            }

            Holdable? holdable = bestRepairItem?.GetComponent<Holdable>();
            bool hasNativeFailure = repairable.HasStatusEffectsOfType(ActionType.OnFailure) ||
                                    (holdable != null && holdable.HasStatusEffectsOfType(ActionType.OnFailure));

            // Sem efeito OnFailure nativo no item/ferramenta, o vanilla não aplica choque.
            if (!hasNativeFailure) return;

            int failureMultiplier = Math.Clamp(
                ModSettings.Current.FailurePenaltyMultiplier,
                ModSettings.MinFailurePenaltyMultiplier,
                ModSettings.MaxFailurePenaltyMultiplier);

            for (int i = 0; i < failureMultiplier; i++)
            {
                if (item.Removed || character.Removed || character.IsDead) return;

                ApplyStatusEffectsAndSync(repairable, ActionType.OnFailure, character);

                if (holdable != null && holdable.Item != null && !holdable.Item.Removed && !character.Removed && !character.IsDead)
                {
                    ApplyStatusEffectsAndSync(holdable, ActionType.OnFailure, character);
                }
            }

            if (item.Removed || character.Removed || character.IsDead) return;

            ApplyStatusEffectsAndSync(repairable, ActionType.OnUse, character);
            if (holdable != null && holdable.Item != null && !holdable.Item.Removed && !character.Removed && !character.IsDead)
            {
                ApplyStatusEffectsAndSync(holdable, ActionType.OnUse, character);
            }
        }

        private static bool RequiresElectricalSkill(Repairable repairable)
        {
            if (repairable.RequiredSkills == null) return false;

            foreach (Skill? skill in repairable.RequiredSkills)
            {
                if (skill != null && skill.Identifier == ElectricalSkillId) return true;
            }

            return false;
        }

        internal static Item? GetBestRepairItem(Character character, Repairable repairable)
        {
            if (character.HeldItems == null) return null;

            Item? bestItem = null;
            bool bestMatches = false;
            float bestSpeedMult = float.NegativeInfinity;

            foreach (Item? candidate in character.HeldItems)
            {
                if (candidate == null || candidate.Removed || candidate.Prefab == null) continue;

                bool matches = MatchesRequiredItem(repairable, candidate);
                float speedMult = float.IsFinite(candidate.Prefab.AddedRepairSpeedMultiplier)
                    ? candidate.Prefab.AddedRepairSpeedMultiplier
                    : 0f;

                if (bestItem == null ||
                    (matches && !bestMatches) ||
                    (matches == bestMatches && speedMult > bestSpeedMult))
                {
                    bestItem = candidate;
                    bestMatches = matches;
                    bestSpeedMult = speedMult;
                }
            }

            return bestItem;
        }

        private static bool MatchesRequiredItem(Repairable repairable, Item candidate)
        {
            if (repairable.RequiredItems == null) return false;

            foreach (var list in repairable.RequiredItems.Values)
            {
                if (list == null) continue;

                foreach (var req in list)
                {
                    if (req != null && req.MatchesItem(candidate)) return true;
                }
            }

            return false;
        }

        private static void ApplyStatusEffectsAndSync(ItemComponent ic, ActionType actionType, Character character)
        {
            if (ic == null || ic.Item == null || ic.Item.Removed || !ic.HasStatusEffectsOfType(actionType)) return;

            ic.ApplyStatusEffects(actionType, 1.0f, character);
#if SERVER
            if (GameMain.NetworkMember is { IsServer: true } && ic.Item != null && !ic.Item.Removed)
            {
                GameMain.NetworkMember.CreateEntityEvent(
                    ic.Item,
                    new Item.ApplyStatusEffectEventData(actionType, ic, character));
            }
#endif
        }
    }

    public static class ElectricalStateInspector
    {
        private const float ReactorPowerTolerance = 0.10f;
        private const float LiveVoltageThreshold = 0.10f;

        public static bool IsEnergized(Item? item)
        {
            if (item == null || item.Removed) return false;

            if (item.GetComponent<Reactor>() is Reactor reactor)
            {
                return float.IsFinite(reactor.CurrPowerConsumption) &&
                       !MathUtils.NearlyEqual(reactor.CurrPowerConsumption, 0.0f, ReactorPowerTolerance);
            }

            if (item.GetComponent<Powered>() is Powered powered)
            {
                return float.IsFinite(powered.Voltage) && powered.Voltage >= LiveVoltageThreshold;
            }

            // Espelha Repairable.CheckCharacterSuccess: sem componente Powered, não há isenção de item desenergizado.
            return true;
        }
    }
}
