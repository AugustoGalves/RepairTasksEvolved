#if CLIENT
using System;
using Barotrauma;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using RepairTasksEvolved.Client.UI;

namespace RepairTasksEvolved.Client.Minigames.Implementations.StatusMonitor
{
    public sealed class MonitorCalibrateSensorsMinigame : RepairMinigameBase
    {
        private const float AmpMin = 10f, AmpMax = 50f;
        private const float LambdaMin = 20f, LambdaMax = 80f;

        private float _targetAmp;
        private float _targetLambda;
        private float _targetPhaseDeg;

        private float _currentAmp;
        private float _currentLambda;
        private float _currentPhaseDeg;

        private int _activeDial = -1;
        private float _lastDragY;
        private float _noisePhase;

        protected override void OnInitialize()
        {
            _targetAmp = AmpMin + Rng.Next(3, 18) * 2f;
            _targetLambda = LambdaMin + Rng.Next(3, 27) * 2f;
            _targetPhaseDeg = Rng.Next(0, 24) * 15f;

            _currentAmp = Math.Clamp(_targetAmp + (Rng.Next(0, 2) == 0 ? -10f : 10f), AmpMin, AmpMax);
            _currentLambda = Math.Clamp(_targetLambda + (Rng.Next(0, 2) == 0 ? -14f : 14f), LambdaMin, LambdaMax);
            _currentPhaseDeg = WrapAngleDegrees(_targetPhaseDeg + (Rng.Next(0, 2) == 0 ? -75f : 75f));

            UpdateStatusReadout();
        }

        public override void Update(float deltaTime, Rectangle canvasRect, Vector2 mousePos)
        {
            _noisePhase += deltaTime * 28f;

            if (Context.FinalDifficulty > 0.65f && Context.EffectiveSkillFactor < 0.45f && _activeDial != 2)
            {
                _currentPhaseDeg = WrapAngleDegrees(_currentPhaseDeg + deltaTime * 3.5f);
            }

            if (_activeDial >= 0 && PlayerInput.PrimaryMouseButtonDown())
            {
                float dy = _lastDragY - mousePos.Y;
                if (MathF.Abs(dy) >= S(3f))
                {
                    int steps = (int)(dy / S(3f));
                    _lastDragY -= steps * S(3f);
                    StepDial(_activeDial, steps);
                }
            }
            else if (!PlayerInput.PrimaryMouseButtonDown())
            {
                _activeDial = -1;
            }

            UpdateStatusReadout();
        }

        public override void OnMouseDown(MinigameMouseButton button, Vector2 mousePos, Rectangle canvasRect)
        {
            if (button != MinigameMouseButton.Left) return;

            GetLayout(canvasRect, out _, out Vector2[] dialCenters, out float dialRadius, out Rectangle lockBtn);

            for (int i = 0; i < 3; i++)
            {
                if (Vector2.Distance(mousePos, dialCenters[i]) <= dialRadius + S(6f))
                {
                    _activeDial = i;
                    _lastDragY = mousePos.Y;
                    return;
                }
            }

            if (lockBtn.Contains(mousePos))
            {
                if (IsSignalAligned())
                    CompleteSuccess();
                else
                    CompleteFailure();
            }
        }

        public override void OnMouseUp(MinigameMouseButton button, Vector2 mousePos, Rectangle canvasRect)
        {
            if (button == MinigameMouseButton.Left) _activeDial = -1;
        }

        public override void OnMouseScroll(int scrollDelta, Vector2 mousePos, Rectangle canvasRect)
        {
            GetLayout(canvasRect, out _, out Vector2[] dialCenters, out float dialRadius, out _);
            int dir = scrollDelta > 0 ? 1 : -1;
            for (int i = 0; i < 3; i++)
            {
                if (Vector2.Distance(mousePos, dialCenters[i]) <= dialRadius + S(8f))
                {
                    StepDial(i, dir);
                    return;
                }
            }
        }

        private void StepDial(int dialIndex, int steps)
        {
            if (steps == 0) return;
            switch (dialIndex)
            {
                case 0: _currentAmp = Math.Clamp(_currentAmp + steps * 2f, AmpMin, AmpMax); break;
                case 1: _currentLambda = Math.Clamp(_currentLambda + steps * 2f, LambdaMin, LambdaMax); break;
                case 2: _currentPhaseDeg = WrapAngleDegrees(_currentPhaseDeg + steps * 15f); break;
            }
            Context.Audio.PlayDialTick();
        }

        private bool IsSignalAligned()
        {
            float ampTol = MathHelper.Lerp(2.0f, 4.0f, Context.EffectiveSkillFactor);
            float lambdaTol = MathHelper.Lerp(2.0f, 4.0f, Context.EffectiveSkillFactor);
            float phaseTol = MathHelper.Lerp(7.5f, 15.0f, Context.EffectiveSkillFactor);

            return MathF.Abs(_currentAmp - _targetAmp) <= ampTol &&
                   MathF.Abs(_currentLambda - _targetLambda) <= lambdaTol &&
                   MathF.Abs(ShortestAngleDiffDegrees(_currentPhaseDeg, _targetPhaseDeg)) <= phaseTol;
        }

        private void UpdateStatusReadout()
        {
            StatusReadout = $"REF A:{_targetAmp:0}mV λ:{_targetLambda:0}mm φ:{_targetPhaseDeg:0}°";
        }

        public override void Draw(SpriteBatch sb, Rectangle canvasRect, Vector2 mousePos)
        {
            GetLayout(canvasRect, out Rectangle scopeRect, out Vector2[] dialCenters, out float dialRadius, out Rectangle lockBtn);
            bool aligned = IsSignalAligned();

            MinigameRenderHelpers.DrawPanelBox(sb, scopeRect, new Color(8, 18, 16, 250), MinigameRenderHelpers.BorderSteel, 1);

            int midY = scopeRect.Center.Y;
            GUI.DrawLine(sb, new Vector2(scopeRect.X + 2, midY), new Vector2(scopeRect.Right - 2, midY), new Color(34, 62, 56, 180), 1);
            for (int gx = scopeRect.X + Si(24); gx < scopeRect.Right; gx += Si(24))
            {
                GUI.DrawLine(sb, new Vector2(gx, scopeRect.Y + 2), new Vector2(gx, scopeRect.Bottom - 2), new Color(26, 48, 44, 140), 1);
            }

            DrawWaveform(sb, scopeRect, _targetAmp, _targetLambda, _targetPhaseDeg, new Color(64, 214, 118, 140), isDashed: true, noiseAmp: 0f);

            float motionNoise = Context.SubmarineInstability * (1.0f - 0.5f * Context.EffectiveSkillFactor) * S(5.5f);
            Color sensorColor = aligned ? MinigameRenderHelpers.NominalGreen : MinigameRenderHelpers.AmberAlert;
            DrawWaveform(sb, scopeRect, _currentAmp, _currentLambda, _currentPhaseDeg, sensorColor, isDashed: false, noiseAmp: motionNoise);

            MinigameRenderHelpers.DrawLeftText(
                sb,
                Tf("rte.ui.mon_cal.target", "TARGET: A={0:0}mV  λ={1:0}mm  φ={2:0}°", _targetAmp, _targetLambda, _targetPhaseDeg),
                new Vector2(scopeRect.X + S(5), scopeRect.Y + S(3)),
                MinigameRenderHelpers.TextMuted,
                0.66f * Scale);

            float normA = (_currentAmp - AmpMin) / (AmpMax - AmpMin);
            float normL = (_currentLambda - LambdaMin) / (LambdaMax - LambdaMin);
            float normP = _currentPhaseDeg / 360f;

            bool ampMatch = MathF.Abs(_currentAmp - _targetAmp) <= MathHelper.Lerp(2.0f, 4.0f, Context.EffectiveSkillFactor);
            bool lamMatch = MathF.Abs(_currentLambda - _targetLambda) <= MathHelper.Lerp(2.0f, 4.0f, Context.EffectiveSkillFactor);
            bool phaMatch = MathF.Abs(ShortestAngleDiffDegrees(_currentPhaseDeg, _targetPhaseDeg)) <= MathHelper.Lerp(7.5f, 15.0f, Context.EffectiveSkillFactor);

            MinigameRenderHelpers.DrawRotaryDial(sb, dialCenters[0], dialRadius, normA, T("rte.ui.mon_cal.amp", "AMP [A]"), $"{_currentAmp:0}mV",
                ampMatch ? MinigameRenderHelpers.NominalGreen : MinigameRenderHelpers.CyanTelemetry, _activeDial == 0);

            MinigameRenderHelpers.DrawRotaryDial(sb, dialCenters[1], dialRadius, normL, T("rte.ui.mon_cal.wave", "WAVE [λ]"), $"{_currentLambda:0}mm",
                lamMatch ? MinigameRenderHelpers.NominalGreen : MinigameRenderHelpers.CyanTelemetry, _activeDial == 1);

            MinigameRenderHelpers.DrawRotaryDial(sb, dialCenters[2], dialRadius, normP, T("rte.ui.mon_cal.phase", "PHASE [φ]"), $"{_currentPhaseDeg:0}°",
                phaMatch ? MinigameRenderHelpers.NominalGreen : MinigameRenderHelpers.CyanTelemetry, _activeDial == 2);

            MinigameRenderHelpers.DrawActionButton(
                sb,
                lockBtn,
                aligned ? T("rte.ui.mon_cal.lock_ok", "LOCK SIGNAL [OK]") : T("rte.ui.mon_cal.lock", "LOCK SIGNAL"),
                mousePos,
                aligned ? MinigameRenderHelpers.NominalGreen : MinigameRenderHelpers.AmberAlert);
        }

        private void DrawWaveform(
            SpriteBatch sb,
            Rectangle rect,
            float ampMv,
            float lambdaMm,
            float phaseDeg,
            Color color,
            bool isDashed,
            float noiseAmp)
        {
            float maxPixelAmp = (rect.Height * 0.40f);
            float pixelAmp = (ampMv / AmpMax) * maxPixelAmp;
            float wavelengthPx = Math.Max(S(14f), (lambdaMm / 45f) * S(48f));
            float phaseRad = MathHelper.ToRadians(phaseDeg);
            float midY = rect.Center.Y;

            int step = Si(3);
            Vector2? prev = null;
            int segIndex = 0;

            for (int x = rect.X + 3; x <= rect.Right - 3; x += step)
            {
                float relX = x - rect.X;
                float yOffset = MathF.Sin((MathHelper.TwoPi / wavelengthPx) * relX + phaseRad) * pixelAmp;
                if (noiseAmp > 0.01f)
                {
                    yOffset += MathF.Sin(_noisePhase + relX * 0.45f) * noiseAmp;
                }

                float y = Math.Clamp(midY - yOffset, rect.Y + 3, rect.Bottom - 3);
                var pt = new Vector2(x, y);

                if (prev.HasValue && (!isDashed || (segIndex % 2 == 0)))
                {
                    GUI.DrawLine(sb, prev.Value, pt, color, isDashed ? 1 : 2);
                }

                prev = pt;
                segIndex++;
            }
        }

        private void GetLayout(
            Rectangle canvas,
            out Rectangle scopeRect,
            out Vector2[] dialCenters,
            out float dialRadius,
            out Rectangle lockBtn)
        {
            int pad = Si(6);
            scopeRect = new Rectangle(canvas.X + pad, canvas.Y + pad, canvas.Width - pad * 2, Si(68));

            dialRadius = S(18f);
            float dialY = scopeRect.Bottom + S(34f);
            float spacing = canvas.Width / 3f;
            dialCenters = new[]
            {
                new Vector2(canvas.X + spacing * 0.5f, dialY),
                new Vector2(canvas.X + spacing * 1.5f, dialY),
                new Vector2(canvas.X + spacing * 2.5f, dialY)
            };

            lockBtn = new Rectangle(canvas.X + Si(24), canvas.Bottom - Si(27), canvas.Width - Si(48), Si(21));
        }
    }
}
#endif