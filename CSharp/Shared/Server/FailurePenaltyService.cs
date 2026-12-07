using Barotrauma;
using Barotrauma.Items.Components;
using RepairTasksEvolved.Config;

namespace RepairTasksEvolved.Server
{
    public static class FailurePenaltyService
    {
        private static readonly Identifier ElectricShockId = "electricshock".ToIdentifier();
        private static readonly Identifier BurnId = "burn".ToIdentifier();
        private static readonly Identifier StunId = "stun".ToIdentifier();

        public static void ApplyFailurePenalty(Item item, Repairable repairable, Character? character)
        {
            if (item == null || item.Removed)
            {
                return;
            }

            item.Condition = 0f;

            if (character == null || character.Removed || character.IsDead)
            {
                return;
            }

            if (!ModSettings.Current.EnableElectricalShockOnFailure)
            {
                return;
            }

            if (!ElectricalStateInspector.IsEnergized(item))
            {
                return;
            }

            bool hasNativeFailureEffect = repairable.statusEffectLists != null &&
                                          repairable.statusEffectLists.TryGetValue(ActionType.OnFailure, out var effects) &&
                                          effects.Count > 0;

            if (hasNativeFailureEffect)
            {
                repairable.ApplyStatusEffects(ActionType.OnFailure, 1.0f, character);
                return;
            }

            ApplyNativeFallbackShock(character);
        }

        private static void ApplyNativeFallbackShock(Character character)
        {
            if (character.CharacterHealth == null || character.AnimController?.MainLimb == null)
            {
                return;
            }

            Limb targetLimb = character.AnimController.MainLimb;

            if (AfflictionPrefab.Prefabs.TryGet(ElectricShockId, out AfflictionPrefab? shockPrefab) ||
                AfflictionPrefab.Prefabs.TryGet(BurnId, out shockPrefab))
            {
                if (shockPrefab != null)
                {
                    Affliction shock = shockPrefab.Instantiate(18f);
                    character.CharacterHealth.ApplyAffliction(targetLimb, shock, allowStacking: true);
                }
            }

            if (AfflictionPrefab.Prefabs.TryGet(StunId, out AfflictionPrefab? stunPrefab) && stunPrefab != null)
            {
                Affliction stun = stunPrefab.Instantiate(2.5f);
                character.CharacterHealth.ApplyAffliction(targetLimb, stun, allowStacking: true);
            }
        }
    }
}