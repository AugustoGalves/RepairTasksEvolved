using System;
using Barotrauma;

namespace RepairTasksEvolved.Compatibility
{
    public static class NeurotraumaBridge
    {
        private const float StunDisableThreshold = 0.15f;
        private const float MinAfflictionStrength = 0.01f;
        private const float SeverePenaltyWeight = 0.25f;
        private const float ModeratePenaltyWeight = 0.15f;
        private const float MaxManualDexterityPenalty = 0.35f;

        private static readonly string[] SevereAfflictionTokens = new[]
        {
            "tremor", "seizure", "psychosis", "concussion", "drunk", "opiatewithdrawal"
        };

        private static readonly string[] ModerateAfflictionTokens = new[]
        {
            "fracture", "dislocation", "burn", "laceration"
        };

        public static bool IsCharacterUnableToRepair(Character? character)
        {
            if (character == null || character.Removed || character.IsDead || character.IsUnconscious)
            {
                return true;
            }

            if (character.IsIncapacitated || character.Stun > StunDisableThreshold)
            {
                return true;
            }

            return false;
        }

        public static float GetManualDexterityPenalty(Character? character)
        {
            if (character?.CharacterHealth == null)
            {
                return 0f;
            }

            float penalty = 0f;

            foreach (Affliction affliction in character.CharacterHealth.GetAllAfflictions())
            {
                if (affliction == null ||
                    affliction.Prefab == null ||
                    !float.IsFinite(affliction.Strength) ||
                    affliction.Strength <= MinAfflictionStrength)
                {
                    continue;
                }

                string id = affliction.Identifier.Value;
                if (string.IsNullOrEmpty(id))
                {
                    continue;
                }

                float maxStrength = Math.Max(1f, affliction.Prefab.MaxStrength);
                float normStrength = Math.Clamp(affliction.Strength / maxStrength, 0f, 1f);

                if (ContainsAny(id, SevereAfflictionTokens))
                {
                    penalty += SeverePenaltyWeight * normStrength;
                }
                else if (ContainsAny(id, ModerateAfflictionTokens))
                {
                    penalty += ModeratePenaltyWeight * normStrength;
                }
            }

            return Math.Clamp(penalty, 0f, MaxManualDexterityPenalty);
        }

        private static bool ContainsAny(string source, string[] tokens)
        {
            for (int i = 0; i < tokens.Length; i++)
            {
                if (source.IndexOf(tokens[i], StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    return true;
                }
            }
            return false;
        }
    }
}