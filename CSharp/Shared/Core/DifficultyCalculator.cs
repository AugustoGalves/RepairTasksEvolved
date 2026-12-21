using System;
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
        public const float DefaultRequiredSkillLevel = ModBalanceConfig.Difficulty.DefaultRequiredSkillLevel;
        public const float BaseSkillFactor = ModBalanceConfig.Difficulty.BaseSkillFactor;
        public const float SkillSurplusScale = ModBalanceConfig.Difficulty.SkillSurplusScale;
        public const float MinEffectiveSkillFactor = ModBalanceConfig.Difficulty.MinEffectiveSkillFactor;
        public const float MaxEffectiveSkillFactor = ModBalanceConfig.Difficulty.MaxEffectiveSkillFactor;

        private const float MaxAccelerationReference = ModBalanceConfig.Difficulty.MaxAccelerationReference;
        private const float BaseDifficulty = ModBalanceConfig.Difficulty.BaseDifficulty;
        private const float SkillReliefWeight = ModBalanceConfig.Difficulty.SkillReliefWeight;
        private const float MotionStressWeight = ModBalanceConfig.Difficulty.MotionStressWeight;
        private const float MinFinalDifficulty = ModBalanceConfig.Difficulty.MinFinalDifficulty;
        private const float MaxFinalDifficulty = ModBalanceConfig.Difficulty.MaxFinalDifficulty;

        private static readonly Identifier DefaultFallbackSkillId = "mechanical".ToIdentifier();

        public static bool ShouldBypassMinigame(Character? character, Item? item, Repairable? repairable)
        {
            if (!ModSettings.Current.EnableHighSkillBypass || character == null || item == null || repairable == null)
            {
                return false;
            }

            if (character.IsBot || !float.IsFinite(item.MaxCondition) || item.MaxCondition <= 0f || !float.IsFinite(item.Condition))
            {
                return false;
            }

            float conditionFraction = Math.Clamp(item.Condition / item.MaxCondition, 0f, 1f);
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
            Skill? primaryReq = GetPrimaryRequiredSkill(repairable);
            Identifier skillId = primaryReq != null
                ? primaryReq.Identifier
                : (!string.IsNullOrEmpty(fallbackSkillIdentifier)
                    ? fallbackSkillIdentifier.ToIdentifier()
                    : DefaultFallbackSkillId);

            float requiredLevel = (primaryReq != null && float.IsFinite(primaryReq.Level) && primaryReq.Level >= 0f)
                ? primaryReq.Level
                : DefaultRequiredSkillLevel;

            float charLevel = character.GetSkillLevel(skillId);
            if (!float.IsFinite(charLevel) || charLevel < 0f)
            {
                charLevel = 0f;
            }

            return (charLevel, requiredLevel);
        }

        public static float ComputeEffectiveSkillFactor(
            float characterSkill,
            float requiredSkill,
            float neurotraumaDexterityPenalty = 0f)
        {
            float safeChar = float.IsFinite(characterSkill) ? characterSkill : 0f;
            float safeReq = float.IsFinite(requiredSkill) ? requiredSkill : DefaultRequiredSkillLevel;
            float safePenalty = float.IsFinite(neurotraumaDexterityPenalty) ? Math.Max(0f, neurotraumaDexterityPenalty) : 0f;

            float surplus = safeChar - safeReq;
            float rawFactor = BaseSkillFactor + (surplus / SkillSurplusScale);
            float adjusted = rawFactor - safePenalty;
            return Math.Clamp(adjusted, MinEffectiveSkillFactor, MaxEffectiveSkillFactor);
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

        // Velocidade linear constante não penaliza a dificuldade;
        // apenas aceleração linear e picos de impacto contribuem para instabilidade.
        public static float ComputeRawSubmarineInstability(
            Vector2 linearAcceleration,
            float impactIntensity = 0f)
        {
            float accelLength = linearAcceleration.Length();
            float accelNorm = float.IsFinite(accelLength)
                ? Math.Clamp(accelLength / MaxAccelerationReference, 0f, 1f)
                : 0f;
            float impactNorm = float.IsFinite(impactIntensity)
                ? Math.Clamp(impactIntensity, 0f, 1f)
                : 0f;

            float raw = Math.Max(accelNorm, impactNorm);
            float mult = float.IsFinite(ModSettings.Current.SubmarineMotionMultiplier)
                ? Math.Clamp(
                    ModSettings.Current.SubmarineMotionMultiplier,
                    ModSettings.MinSubmarineMotionMultiplier,
                    ModSettings.MaxSubmarineMotionMultiplier)
                : ModSettings.DefaultSubmarineMotionMultiplier;

            return Math.Clamp(raw * mult, 0f, 1f);
        }

        public static float ComputeFinalDifficulty(
            float effectiveSkillFactor,
            float smoothedMotionInstability,
            MinigameDescriptor descriptor)
        {
            float safeSkill = float.IsFinite(effectiveSkillFactor)
                ? Math.Clamp(effectiveSkillFactor, MinEffectiveSkillFactor, MaxEffectiveSkillFactor)
                : BaseSkillFactor;
            float safeMotion = float.IsFinite(smoothedMotionInstability)
                ? Math.Clamp(smoothedMotionInstability, 0f, 1f)
                : 0f;
            float sensitivity = (descriptor != null && float.IsFinite(descriptor.MotionSensitivity))
                ? Math.Max(0f, descriptor.MotionSensitivity)
                : ModBalanceConfig.Difficulty.DefaultMotionSensitivity;

            float skillReliefMult = float.IsFinite(ModSettings.Current.SkillReliefMultiplier)
                ? Math.Clamp(ModSettings.Current.SkillReliefMultiplier, ModSettings.MinSkillReliefMultiplier, ModSettings.MaxSkillReliefMultiplier)
                : ModSettings.DefaultSkillReliefMultiplier;
            float globalDiffMult = float.IsFinite(ModSettings.Current.GlobalDifficultyMultiplier)
                ? Math.Clamp(ModSettings.Current.GlobalDifficultyMultiplier, ModSettings.MinGlobalDifficultyMultiplier, ModSettings.MaxGlobalDifficultyMultiplier)
                : ModSettings.DefaultGlobalDifficultyMultiplier;

            float skillRelief = SkillReliefWeight * safeSkill * skillReliefMult;
            float motionStress = MotionStressWeight * safeMotion * sensitivity;
            float rawDifficulty = (BaseDifficulty - skillRelief + motionStress) * globalDiffMult;
            return Math.Clamp(rawDifficulty, MinFinalDifficulty, MaxFinalDifficulty);
        }

        private static Skill? GetPrimaryRequiredSkill(Repairable repairable)
        {
            if (repairable.RequiredSkills == null)
            {
                return null;
            }

            foreach (Skill? skill in repairable.RequiredSkills)
            {
                if (skill != null)
                {
                    return skill;
                }
            }

            return null;
        }
    }
}