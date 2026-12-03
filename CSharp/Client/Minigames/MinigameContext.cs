#if CLIENT
using System;
using Barotrauma;
using RepairTasksEvolved.Client.Audio;
using RepairTasksEvolved.Client.Physics;
using RepairTasksEvolved.Core;
using RepairTasksEvolved.Minigames;

namespace RepairTasksEvolved.Client.Minigames
{
    public sealed class MinigameContext
    {
        public const float DefaultDisplayBoost = 1.45f;

        public RepairSession Session { get; }
        public MinigameDescriptor Descriptor { get; }
        public Item? TargetItem => Session.Item;
        public Character? Repairer => Session.Character;
        public Random Rng { get; }
        public SubmarineMotionTracker MotionTracker { get; }
        public MinigameAudioController Audio { get; }
        public float DisplayBoost { get; }

        public float EffectiveSkillFactor => Session.EffectiveSkillFactor;
        public float SubmarineInstability => MotionTracker.SmoothedInstability;

        public float FinalDifficulty => DifficultyCalculator.ComputeFinalDifficulty(
            EffectiveSkillFactor,
            SubmarineInstability,
            Descriptor);

        public MinigameContext(
            RepairSession session,
            MinigameDescriptor descriptor,
            SubmarineMotionTracker motionTracker,
            MinigameAudioController audio,
            float displayBoost = DefaultDisplayBoost)
        {
            Session = session;
            Descriptor = descriptor;
            Rng = new Random(session.RandomSeed);
            MotionTracker = motionTracker;
            Audio = audio;
            DisplayBoost = displayBoost;
        }
    }
}
#endif