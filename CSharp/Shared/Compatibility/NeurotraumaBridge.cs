using System;
using System.Linq;
using Barotrauma;

namespace RepairTasksEvolved.Compatibility
{
    public static class NeurotraumaBridge
    {
        public static bool IsNeurotraumaLoaded { get; private set; }

        public static void DetectLoadedPackages()
        {
            IsNeurotraumaLoaded = ContentPackageManager.EnabledPackages.All
                .Any(p => p.Name.IndexOf("Neurotrauma", StringComparison.OrdinalIgnoreCase) >= 0);
        }

        public static bool IsCharacterUnableToRepair(Character? character)
        {
            if (character == null || character.Removed || character.IsDead || character.IsUnconscious)
            {
                return true;
            }

            if (character.IsIncapacitated || character.Stun > 0.15f)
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
                if (affliction == null || affliction.Strength <= 0.01f)
                {
                    continue;
                }

                string id = affliction.Identifier.Value;
                float normStrength = affliction.Strength / Math.Max(1f, affliction.Prefab.MaxStrength);

                if (id.IndexOf("tremor", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    id.IndexOf("seizure", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    id.IndexOf("psychosis", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    id.IndexOf("concussion", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    id.IndexOf("drunk", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    id.IndexOf("opiatewithdrawal", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    penalty += 0.25f * normStrength;
                }
                else if (id.IndexOf("fracture", StringComparison.OrdinalIgnoreCase) >= 0 ||
                         id.IndexOf("dislocation", StringComparison.OrdinalIgnoreCase) >= 0 ||
                         id.IndexOf("burn", StringComparison.OrdinalIgnoreCase) >= 0 ||
                         id.IndexOf("laceration", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    penalty += 0.15f * normStrength;
                }
            }

            return Math.Clamp(penalty, 0f, 0.35f);
        }
    }
}