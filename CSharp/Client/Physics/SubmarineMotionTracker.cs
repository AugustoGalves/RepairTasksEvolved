#if CLIENT
using System;
using Barotrauma;
using Microsoft.Xna.Framework;
using RepairTasksEvolved.Config;
using RepairTasksEvolved.Core;

namespace RepairTasksEvolved.Client.Physics
{
    public sealed class SubmarineMotionTracker
    {
        private const float ImpactDeltaSpeedThreshold = ModBalanceConfig.Motion.ImpactDeltaSpeedThreshold;
        private const float ImpactDeltaSpeedMax = ModBalanceConfig.Motion.ImpactDeltaSpeedMax;
        private const float ImpactDecayPerSecond = ModBalanceConfig.Motion.ImpactDecayPerSecond;
        private const int VelocityHistoryCapacity = 6;
        private const float ImpulseWindowSeconds = 0.085f;

        private readonly Vector2[] _velHistory = new Vector2[VelocityHistoryCapacity];
        private readonly float[] _dtHistory = new float[VelocityHistoryCapacity];
        private int _historyCount;
        private int _historyHead;

        private Vector2 _previousVelocity;
        private Vector2 _smoothedAcceleration;
        private Vector2 _inertialOffset;
        private Vector2 _impactKickOffset;
        private Vector2 _impactKickVelocity;
        private float _lastCameraShake;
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
            Array.Clear(_velHistory, 0, _velHistory.Length);
            Array.Clear(_dtHistory, 0, _dtHistory.Length);
            _historyCount = 0;
            _historyHead = 0;

            _previousVelocity = Vector2.Zero;
            _smoothedAcceleration = Vector2.Zero;
            _inertialOffset = Vector2.Zero;
            _impactKickOffset = Vector2.Zero;
            _impactKickVelocity = Vector2.Zero;
            _lastCameraShake = 0f;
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
            float dt = Math.Clamp(deltaTime, 0f, 0.1f);
            if (dt <= 0.0001f) return;

            Submarine? sub = targetItem?.Submarine ?? character?.Submarine;
            if (sub == null || sub.Removed)
            {
                DecayToZero(dt);
                return;
            }

            Vector2 currentVel = sub.Velocity;
            if (!float.IsFinite(currentVel.X) || !float.IsFinite(currentVel.Y))
            {
                currentVel = Vector2.Zero;
            }

            Vector2 frameDeltaVel = _hasSample ? (currentVel - _previousVelocity) : Vector2.Zero;
            Vector2 instantAccel = _hasSample ? (frameDeltaVel / dt) : Vector2.Zero;

            // Suaviza a aceleração instantânea para filtrar quantização de 60Hz mantendo resposta imediata.
            float accelAlpha = 1f - MathF.Exp(-11f * dt);
            _smoothedAcceleration = _hasSample
                ? Vector2.Lerp(_smoothedAcceleration, instantAccel, accelAlpha)
                : Vector2.Zero;

            // Detecta impactos tanto em delta de 1 frame quanto numa janela curta (~85ms) para
            // capturar colisões suavizadas pela interpolação multiplayer (SubmarineBody.ClientUpdatePosition).
            if (_hasSample)
            {
                Vector2 windowDeltaVel = ComputeWindowVelocityDelta(currentVel);
                Vector2 impulseVec = windowDeltaVel.LengthSquared() >= frameDeltaVel.LengthSquared()
                    ? windowDeltaVel
                    : frameDeltaVel;
                float impulseSpeed = impulseVec.Length();

                if (impulseSpeed >= ImpactDeltaSpeedThreshold)
                {
                    float spike = Math.Clamp(
                        (impulseSpeed - ImpactDeltaSpeedThreshold) / Math.Max(0.1f, ImpactDeltaSpeedMax - ImpactDeltaSpeedThreshold),
                        0.28f,
                        1.0f);

                    if (spike > _impactIntensity)
                    {
                        _impactIntensity = spike;
                        // Empurrão direcional no espaço de tela (Y do mundo Barotrauma aponta para cima; tela para baixo).
                        Vector2 dir = impulseSpeed > 0.001f ? impulseVec / impulseSpeed : Vector2.UnitX;
                        Vector2 screenImpulseDir = new Vector2(-dir.X, dir.Y);
                        float kickStrength = ModBalanceConfig.Motion.MaxImpactKickPx * (0.45f + 0.55f * spike);
                        _impactKickVelocity += screenImpulseDir * (kickStrength * 9.5f);
                    }
                }
            }

            // Também absorve tremores de câmera causados por impactos no casco, monstros e explosões.
            Camera? cam = GameMain.GameScreen?.Cam;
            if (cam != null && !Camera.DisableCameraShake && float.IsFinite(cam.Shake) && cam.Shake > ModBalanceConfig.Motion.CameraShakeThreshold)
            {
                float shakeNorm = Math.Clamp(
                    (cam.Shake - ModBalanceConfig.Motion.CameraShakeThreshold) / ModBalanceConfig.Motion.CameraShakeMaxReference,
                    0f,
                    1f);

                if (cam.Shake > _lastCameraShake + 1.2f)
                {
                    float angle = (_phaseAccumulator * 3.7f) + cam.Shake * 1.9f;
                    Vector2 kickDir = new Vector2(MathF.Cos(angle), MathF.Sin(angle));
                    _impactKickVelocity += kickDir * (ModBalanceConfig.Motion.MaxImpactKickPx * shakeNorm * 7.5f);
                }

                _impactIntensity = Math.Max(_impactIntensity, shakeNorm);
                _lastCameraShake = cam.Shake;
            }
            else
            {
                _lastCameraShake = 0f;
            }

            if (_impactIntensity > 0f)
            {
                _impactIntensity = Math.Max(0f, _impactIntensity - ImpactDecayPerSecond * dt);
            }

            PushVelocityHistory(currentVel, dt);
            _previousVelocity = currentVel;
            _hasSample = true;
            LinearVelocity = currentVel;
            LinearAcceleration = _smoothedAcceleration;

            float rawInstability = DifficultyCalculator.ComputeRawSubmarineInstability(_smoothedAcceleration, _impactIntensity);
            float smoothRate = rawInstability > SmoothedInstability
                ? ModBalanceConfig.Motion.InstabilitySmoothRate
                : ModBalanceConfig.Motion.InstabilityDecayRate;
            float alpha = 1f - MathF.Exp(-smoothRate * dt);
            SmoothedInstability = MathHelper.Clamp(
                SmoothedInstability + alpha * (rawInstability - SmoothedInstability),
                0f,
                1f);

            UpdateMechanicalJitter(dt);
        }

        /// <summary>
        /// Calcula o deslocamento efetivo em pixels a aplicar sobre o cursor do jogador no canvas do minigame.
        /// Escala pela sensibilidade do minigame, pela perícia do personagem e pela escala da UI.
        /// </summary>
        public Vector2 GetCursorOffsetPixels(float motionSensitivity, float effectiveSkillFactor, float uiScale)
        {
            if (MechanicalJitterPixels.LengthSquared() < 0.0004f) return Vector2.Zero;

            float safeSens = float.IsFinite(motionSensitivity) ? Math.Clamp(motionSensitivity, 0f, 1.5f) : 0.7f;
            float safeSkill = float.IsFinite(effectiveSkillFactor) ? Math.Clamp(effectiveSkillFactor, 0f, 1f) : 0.5f;
            float skillScale = MathHelper.Lerp(1.15f, 0.55f, safeSkill);
            float scaleNorm = Math.Clamp(uiScale / 1.32f, 0.75f, 1.85f);

            Vector2 result = MechanicalJitterPixels * (safeSens * skillScale * scaleNorm);
            float maxPx = ModBalanceConfig.Motion.MaxTotalCursorOffsetPx * scaleNorm;
            float lenSq = result.LengthSquared();
            if (lenSq > maxPx * maxPx)
            {
                result *= maxPx / MathF.Sqrt(lenSq);
            }
            return result;
        }

        private void PushVelocityHistory(Vector2 velocity, float dt)
        {
            _velHistory[_historyHead] = velocity;
            _dtHistory[_historyHead] = dt;
            _historyHead = (_historyHead + 1) % VelocityHistoryCapacity;
            if (_historyCount < VelocityHistoryCapacity) _historyCount++;
        }

        private Vector2 ComputeWindowVelocityDelta(Vector2 currentVel)
        {
            if (_historyCount == 0) return Vector2.Zero;

            float accDt = 0f;
            Vector2 oldestInWindow = _previousVelocity;
            for (int step = 1; step <= _historyCount; step++)
            {
                int idx = (_historyHead - step + VelocityHistoryCapacity) % VelocityHistoryCapacity;
                oldestInWindow = _velHistory[idx];
                accDt += _dtHistory[idx];
                if (accDt >= ImpulseWindowSeconds) break;
            }

            return currentVel - oldestInWindow;
        }

        private void DecayToZero(float dt)
        {
            float alpha = 1f - MathF.Exp(-ModBalanceConfig.Motion.InstabilityDecayRate * dt);
            _impactIntensity = Math.Max(0f, _impactIntensity - ImpactDecayPerSecond * dt);
            SmoothedInstability = MathHelper.Lerp(SmoothedInstability, 0f, alpha);
            _smoothedAcceleration = Vector2.Lerp(_smoothedAcceleration, Vector2.Zero, alpha);
            LinearVelocity = Vector2.Zero;
            LinearAcceleration = Vector2.Zero;
            _lastCameraShake = 0f;
            UpdateMechanicalJitter(dt);
        }

        private void UpdateMechanicalJitter(float dt)
        {
            float motionMult = float.IsFinite(ModSettings.Current.SubmarineMotionMultiplier)
                ? Math.Clamp(
                    ModSettings.Current.SubmarineMotionMultiplier,
                    ModSettings.MinSubmarineMotionMultiplier,
                    ModSettings.MaxSubmarineMotionMultiplier)
                : ModSettings.DefaultSubmarineMotionMultiplier;

            if (motionMult <= 0.001f)
            {
                _inertialOffset = Vector2.Zero;
                _impactKickOffset = Vector2.Zero;
                _impactKickVelocity = Vector2.Zero;
                MechanicalJitterPixels = Vector2.Zero;
                return;
            }

            // 1. Mola amortecida para o tranco direcional de impacto.
            const float springK = 52f;
            const float damping = 11.5f;
            Vector2 springAccel = -_impactKickOffset * springK - _impactKickVelocity * damping;
            _impactKickVelocity += springAccel * dt;
            _impactKickOffset += _impactKickVelocity * dt;
            if (_impactKickOffset.LengthSquared() < 0.01f && _impactKickVelocity.LengthSquared() < 0.05f)
            {
                _impactKickOffset = Vector2.Zero;
                _impactKickVelocity = Vector2.Zero;
            }

            // 2. Desvio inercial proporcional à aceleração do submarino (força G puxando a mão).
            float accelRef = Math.Max(0.25f, ModBalanceConfig.Difficulty.MaxAccelerationReference);
            Vector2 targetInertial = new Vector2(
                Math.Clamp(-_smoothedAcceleration.X / accelRef, -1.25f, 1.25f),
                Math.Clamp(_smoothedAcceleration.Y / accelRef, -1.25f, 1.25f))
                * (ModBalanceConfig.Motion.MaxInertialSwayPx * motionMult);
            _inertialOffset = Vector2.Lerp(_inertialOffset, targetInertial, 1f - MathF.Exp(-8.5f * dt));

            // 3. Vibração estrutural contínua durante aceleração intensa ou turbulência pós-impacto.
            Vector2 vibration = Vector2.Zero;
            if (SmoothedInstability >= ModBalanceConfig.Motion.MinActiveInstability)
            {
                _phaseAccumulator += dt * (13f + 24f * SmoothedInstability);
                float jx = MathF.Sin(_phaseAccumulator * 1.13f) * 0.62f + MathF.Cos(_phaseAccumulator * 2.41f) * 0.38f;
                float jy = MathF.Cos(_phaseAccumulator * 1.37f) * 0.62f + MathF.Sin(_phaseAccumulator * 2.79f) * 0.38f;

                float curved = MathF.Pow(SmoothedInstability, 1.15f);
                float amp = ModBalanceConfig.Motion.MaxJitterAmplitudePx * curved;
                vibration = new Vector2(jx * amp, jy * amp);
            }

            Vector2 total = _inertialOffset + vibration + _impactKickOffset * motionMult;
            float maxTotal = ModBalanceConfig.Motion.MaxTotalCursorOffsetPx * Math.Max(1f, motionMult);
            float totalLenSq = total.LengthSquared();
            if (totalLenSq > maxTotal * maxTotal)
            {
                total *= maxTotal / MathF.Sqrt(totalLenSq);
            }

            MechanicalJitterPixels = totalLenSq < 0.0025f ? Vector2.Zero : total;
        }
    }
}
#endif
