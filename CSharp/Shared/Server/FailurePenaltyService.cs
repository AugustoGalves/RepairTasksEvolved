using System.Linq;
using Barotrauma;
using Barotrauma.Items.Components;
using RepairTasksEvolved.Config;

namespace RepairTasksEvolved.Server
{
    public static class FailurePenaltyService
    {
        private const int VanillaFailureMultiplier = 2;

        public static void ApplyFailurePenalty(Item item, Repairable repairable, Character? character)
        {
            if (item == null || item.Removed || character == null || character.Removed || character.IsDead)
            {
                return;
            }

            // Espelha Repairable.CheckCharacterSuccess (vanilla).
            if (!repairable.HasAnyStatusEffects)
            {
                return;
            }

            Item? bestRepairItem = GetBestRepairItem(character, repairable);
            if (bestRepairItem != null && bestRepairItem.Prefab.CannotRepairFail)
            {
                return;
            }

            bool isElectrical = repairable.RequiredSkills.Any(s => s != null && s.Identifier == "electrical");
            if (isElectrical)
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
            if (!hasNativeFailure)
            {
                return;
            }

            for (int i = 0; i < VanillaFailureMultiplier; i++)
            {
                ApplyStatusEffectsAndSync(repairable, ActionType.OnFailure, character);
                if (holdable != null)
                {
                    ApplyStatusEffectsAndSync(holdable, ActionType.OnFailure, character);
                }
            }

            ApplyStatusEffectsAndSync(repairable, ActionType.OnUse, character);
            if (holdable != null)
            {
                ApplyStatusEffectsAndSync(holdable, ActionType.OnUse, character);
            }
        }

        private static Item? GetBestRepairItem(Character character, Repairable repairable)
        {
            return character.HeldItems
                .OrderByDescending(it => repairable.RequiredItems.Values.Any(list => list.Any(r => r.MatchesItem(it))))
                .ThenByDescending(it => it.Prefab.AddedRepairSpeedMultiplier)
                .FirstOrDefault();
        }

        private static void ApplyStatusEffectsAndSync(ItemComponent ic, ActionType actionType, Character character)
        {
            if (!ic.HasStatusEffectsOfType(actionType))
            {
                return;
            }

            ic.ApplyStatusEffects(actionType, 1.0f, character);
#if SERVER
            if (GameMain.NetworkMember is { IsServer: true })
            {
                GameMain.NetworkMember.CreateEntityEvent(
                    ic.Item,
                    new Item.ApplyStatusEffectEventData(actionType, ic, character));
            }
#endif
        }
    }
}