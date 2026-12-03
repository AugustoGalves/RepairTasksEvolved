#if CLIENT
using System;
using Barotrauma;
using Microsoft.Xna.Framework;
using RepairTasksEvolved.Core;

namespace RepairTasksEvolved.Client.Physics
{
    public sealed class SubmarineMotionTracker
    {
        private const float ImpactDeltaSpeedThreshold = 2.2f;
        private const float ImpactDeltaSpeedMax = 8.5f;
        private const float ImpactDecayPerSecond = 0.65f;

        private Vector2 _previousVelocity;
        private bool _hasSample;
        private float _phaseAccumulator;
        private float _impactIntensity;

        public float SmoothedInstability { get; private set; }
        public Vector2 LinearVelocity { get; private set; }
        public Vector2 LinearAcceleration { get; private set; }
        public float ImpactIntensity => _impactIntensity;
        public Vector2 MechanicalJitterPixels { get; private set; }

        public void Reset()
        {
            _previousVelocity = Vector2.Zero;
            _hasSample = false;
            _phaseAccumulator = 0f;
            _impactIntensity = 0f;
            SmoothedInstability = 0f;
            LinearVelocity = Vector2.Zero;
            LinearAcceleration = Vector2.Zero;
            MechanicalJitterPixels = Vector2.Zero;
        }

        public void Update(float deltaTime, Item? targetItem, Character? character)
        {
            if (deltaTime <= 0.0001f)
            {
                return;
            }

            Submarine? sub = targetItem?.Submarine ?? character?.Submarine;
            if (sub == null || sub.Removed)
            {
                DecayToZero(deltaTime);
                return;
            }

            Vector2 currentVel = sub.Velocity;
            Vector2 deltaVel = _hasSample ? (currentVel - _previousVelocity) : Vector2.Zero;
            Vector2 accel = _hasSample ? (deltaVel / deltaTime) : Vector2.Zero;

            if (_hasSample)
            {
                float impulseSpeed = deltaVel.Length();
                if (impulseSpeed >= ImpactDeltaSpeedThreshold)
                {
                    float spike = Math.Clamp(
                        (impulseSpeed - ImpactDeltaSpeedThreshold) / (ImpactDeltaSpeedMax - ImpactDeltaSpeedThreshold),
                        0.25f,
                        1.0f);
                    _impactIntensity = Math.Max(_impactIntensity, spike);
                }
            }

            if (_impactIntensity > 0f)
            {
                _impactIntensity = Math.Max(0f, _impactIntensity - ImpactDecayPerSecond * deltaTime);
            }

            _previousVelocity = currentVel;
            _hasSample = true;
            LinearVelocity = currentVel;
            LinearAcceleration = accel;

            float rawInstability = DifficultyCalculator.ComputeRawSubmarineInstability(currentVel, accel, _impactIntensity);
            float alpha = 1f - MathF.Exp(-9.5f * deltaTime);
            SmoothedInstability = MathHelper.Clamp(
                SmoothedInstability + alpha * (rawInstability - SmoothedInstability),
                0f,
                1f);

            UpdateMechanicalJitter(deltaTime);
        }

        private void DecayToZero(float deltaTime)
        {
            float alpha = 1f - MathF.Exp(-6.0f * deltaTime);
            _impactIntensity = Math.Max(0f, _impactIntensity - ImpactDecayPerSecond * deltaTime);
            SmoothedInstability = MathHelper.Lerp(SmoothedInstability, 0f, alpha);
            LinearVelocity = Vector2.Zero;
            LinearAcceleration = Vector2.Zero;
            UpdateMechanicalJitter(deltaTime);
        }

        private void UpdateMechanicalJitter(float deltaTime)
        {
            if (SmoothedInstability < 0.02f)
            {
                MechanicalJitterPixels = Vector2.Zero;
                return;
            }

            _phaseAccumulator += deltaTime * (14f + 22f * SmoothedInstability);

            float jx = MathF.Sin(_phaseAccumulator * 1.13f) * 0.65f + MathF.Cos(_phaseAccumulator * 2.41f) * 0.35f;
            float jy = MathF.Cos(_phaseAccumulator * 1.37f) * 0.65f + MathF.Sin(_phaseAccumulator * 2.79f) * 0.35f;

            float amplitude = 7.5f * SmoothedInstability * SmoothedInstability;
            MechanicalJitterPixels = new Vector2(jx * amplitude, jy * amplitude);
        }
    }
}
#endif
