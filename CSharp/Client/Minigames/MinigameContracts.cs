#if CLIENT
using System;
using Barotrauma;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Input;
using RepairTasksEvolved.Client.Audio;
using RepairTasksEvolved.Client.Physics;
using RepairTasksEvolved.Core;
using RepairTasksEvolved.Minigames;

namespace RepairTasksEvolved.Client.Minigames
{
    public enum MinigameMouseButton : byte
    {
        Left = 0,
        Middle = 1,
        Right = 2
    }

    public interface IRepairMinigame
    {
        RepairSessionOutcome? PendingOutcome { get; }
        string StatusReadout { get; }

        void Initialize(MinigameContext context);
        void Update(float deltaTime, Rectangle canvasRect, Vector2 mousePos);
        void Draw(SpriteBatch spriteBatch, Rectangle canvasRect, Vector2 mousePos);

        void OnMouseDown(MinigameMouseButton button, Vector2 mousePos, Rectangle canvasRect);
        void OnMouseUp(MinigameMouseButton button, Vector2 mousePos, Rectangle canvasRect);
        void OnMouseScroll(int scrollDelta, Vector2 mousePos, Rectangle canvasRect);
        void OnKeyDown(Keys key);

        bool ShouldCloseOnRightClick(Rectangle windowRect, Rectangle canvasRect, Vector2 mousePos) => true;
    }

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
