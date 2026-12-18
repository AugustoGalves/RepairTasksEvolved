using System.Linq;
using Barotrauma;
using Barotrauma.Items.Components;
using RepairTasksEvolved.Config;

namespace RepairTasksEvolved.Server
{
    public static class FailurePenaltyService
    {
        private const int VanillaFailureMultiplier = 2;

        private static readonly Identifier ElectricShockId = "electricshock".ToIdentifier();
        private static readonly Identifier BurnId = "burn".ToIdentifier();
        private static readonly Identifier StunId = "stun".ToIdentifier();

        public static void ApplyFailurePenalty(Item item, Repairable repairable, Character? character)
        {
            if (item == null || item.Removed || character == null || character.Removed || character.IsDead)
            {
                return;
            }

            Item? bestRepairItem = GetBestRepairItem(character, repairable);
            if (bestRepairItem != null && bestRepairItem.Prefab.CannotRepairFail)
            {
                return;
            }

            // Assim como no vanilla (Repairable.CheckCharacterSuccess), apenas itens elétricos
            // deixam de aplicar OnFailure quando desenergizados ou com o choque desativado.
            bool isElectrical = repairable.RequiredSkills.Any(s => s != null && s.Identifier == "electrical");
            if (isElectrical)
            {
                if (!ModSettings.Current.EnableElectricalShockOnFailure || !ElectricalStateInspector.IsEnergized(item))
                {
                    return;
                }
            }

            bool hasNativeFailureEffect = repairable.statusEffectLists != null &&
                                          repairable.statusEffectLists.TryGetValue(ActionType.OnFailure, out var effects) &&
                                          effects.Count > 0;

            if (hasNativeFailureEffect)
            {
                for (int i = 0; i < VanillaFailureMultiplier; i++)
                {
                    ApplyStatusEffectsAndSync(repairable, ActionType.OnFailure, character);
                    if (bestRepairItem != null && bestRepairItem.GetComponent<Holdable>() is Holdable holdable)
                    {
                        ApplyStatusEffectsAndSync(holdable, ActionType.OnFailure, character);
                    }
                }
                return;
            }

            if (!ModSettings.Current.EnableElectricalShockOnFailure || !ElectricalStateInspector.IsEnergized(item))
            {
                return;
            }

            ApplyNativeFallbackShock(character);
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
            ic.ApplyStatusEffects(actionType, 1.0f, character);
#if SERVER
            if (GameMain.NetworkMember is { IsServer: true } && ic.HasStatusEffectsOfType(actionType))
            {
                GameMain.NetworkMember.CreateEntityEvent(
                    ic.Item,
                    new Item.ApplyStatusEffectEventData(actionType, ic, character));
            }
#endif
        }

        private static void ApplyNativeFallbackShock(Character character)
        {
            if (character.CharacterHealth == null || character.AnimController?.MainLimb == null)
            {
                return;
            }

            Limb targetLimb = character.AnimController.MainLimb;
            float repairFailMultiplier = GameMain.GameSession?.Campaign is CampaignMode campaign
                ? campaign.Settings.RepairFailMultiplier
                : 1.0f;

            if (AfflictionPrefab.Prefabs.TryGet(ElectricShockId, out AfflictionPrefab? shockPrefab) ||
                AfflictionPrefab.Prefabs.TryGet(BurnId, out shockPrefab))
            {
                if (shockPrefab != null)
                {
                    Affliction shock = shockPrefab.Instantiate(18f * repairFailMultiplier * VanillaFailureMultiplier);
                    character.CharacterHealth.ApplyAffliction(targetLimb, shock, allowStacking: true);
                }
            }

            if (AfflictionPrefab.Prefabs.TryGet(StunId, out AfflictionPrefab? stunPrefab) && stunPrefab != null)
            {
                Affliction stun = stunPrefab.Instantiate(2.5f * VanillaFailureMultiplier);
                character.CharacterHealth.ApplyAffliction(targetLimb, stun, allowStacking: true);
            }
        }
    }
}