using System;
using System.Linq;
using Barotrauma;
using Barotrauma.Items.Components;
using Microsoft.Xna.Framework;
using RepairTasksEvolved.Compatibility;
using RepairTasksEvolved.Config;
using RepairTasksEvolved.Minigames;

namespace RepairTasksEvolved.Core
{
    public static class DifficultyCalculator
    {
        public static bool ShouldBypassMinigame(Character? character, Item? item, Repairable? repairable, Random rng)
        {
            if (!ModSettings.Current.EnableHighSkillBypass || character == null || item == null || repairable == null)
            {
                return false;
            }

            if (character.IsBot || item.MaxCondition <= 0f)
            {
                return false;
            }

            float conditionFraction = item.Condition / item.MaxCondition;
            if (conditionFraction < ModSettings.Current.BypassMinConditionFraction)
            {
                return false;
            }

            (float charSkill, float reqSkill) = GetSkillComparison(character, repairable, null);
            return charSkill >= (reqSkill + ModSettings.Current.BypassMinSkillSurplus);
        }

        public static (float CharacterSkill, float RequiredSkill) GetSkillComparison(
            Character character,
            Repairable repairable,
            string? fallbackSkillIdentifier)
        {
            Skill? primaryReq = repairable.RequiredSkills.FirstOrDefault();
            Identifier skillId = primaryReq != null
                ? primaryReq.Identifier
                : (!string.IsNullOrEmpty(fallbackSkillIdentifier)
                    ? fallbackSkillIdentifier.ToIdentifier()
                    : "mechanical".ToIdentifier());

            float requiredLevel = primaryReq?.Level ?? 30f;
            float charLevel = character.GetSkillLevel(skillId);

            return (charLevel, requiredLevel);
        }

        public static float ComputeEffectiveSkillFactor(
            float characterSkill,
            float requiredSkill,
            float neurotraumaDexterityPenalty = 0f)
        {
            float surplus = characterSkill - requiredSkill;
            float rawFactor = 0.50f + (surplus / 60f);
            float adjusted = rawFactor - neurotraumaDexterityPenalty;
            return Math.Clamp(adjusted, 0.15f, 1.00f);
        }

        public static float ComputeEffectiveSkillFactor(
            Character character,
            Repairable repairable,
            string? fallbackSkillIdentifier)
        {
            (float charSkill, float reqSkill) = GetSkillComparison(character, repairable, fallbackSkillIdentifier);
            float penalty = NeurotraumaBridge.GetManualDexterityPenalty(character);
            return ComputeEffectiveSkillFactor(charSkill, reqSkill, penalty);
        }

        // D-009 & D-010: Constant linear velocity does not penalize difficulty;
        // only linear acceleration and sudden impact spikes contribute to instability.
        public static float ComputeRawSubmarineInstability(
            Vector2 linearVelocity,
            Vector2 linearAcceleration,
            float impactIntensity = 0f)
        {
            float accelNorm = Math.Clamp(linearAcceleration.Length() / 10.0f, 0f, 1f);
            float impactNorm = Math.Clamp(impactIntensity, 0f, 1f);
            float raw = Math.Max(accelNorm, impactNorm);
            return Math.Clamp(raw * ModSettings.Current.SubmarineMotionMultiplier, 0f, 1f);
        }

        public static float ComputeFinalDifficulty(
            float effectiveSkillFactor,
            float smoothedMotionInstability,
            MinigameDescriptor descriptor)
        {
            float baseDifficulty = 0.45f;
            float skillRelief = 0.35f * effectiveSkillFactor;
            float motionStress = 0.30f * smoothedMotionInstability * descriptor.MotionSensitivity;
            return Math.Clamp(baseDifficulty - skillRelief + motionStress, 0.12f, 0.95f);
        }
    }
}
