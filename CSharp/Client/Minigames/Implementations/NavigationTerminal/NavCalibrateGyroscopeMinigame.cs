#if CLIENT
using System;
using Barotrauma;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using RepairTasksEvolved.Client.UI;

namespace RepairTasksEvolved.Client.Minigames.Implementations.NavigationTerminal
{
    public sealed class NavCalibrateGyroscopeMinigame : RepairMinigameBase
    {
        private float _pitchOffsetDeg;
        private float _rollOffsetDeg;
        private float _driftRateDegPerMin;
        private float _counterTorqueDegPerMin;

        private int _activeDial = -1;
        private float _lastDragY;

        protected override void OnInitialize()
        {
            _pitchOffsetDeg = (Rng.Next(0, 2) == 0 ? -1f : 1f) * Rng.Next(6, 17);
            _rollOffsetDeg = (Rng.Next(0, 2) == 0 ? -1f : 1f) * Rng.Next(6, 17);
            _driftRateDegPerMin = (Rng.Next(0, 2) == 0 ? -1f : 1f) * (Rng.Next(4, 17) * 0.5f);
            _counterTorqueDegPerMin = 0f;

            UpdateStatusReadout();
        }

        private float ResidualDrift => _driftRateDegPerMin + _counterTorqueDegPerMin;

        public override void Update(float deltaTime, Rectangle canvasRect, Vector2 mousePos)
        {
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
                if (IsGyroAligned())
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

        private void StepDial(int dial, int steps)
        {
            if (steps == 0) return;
            switch (dial)
            {
                case 0: _pitchOffsetDeg = Math.Clamp(_pitchOffsetDeg + steps * 1.0f, -25f, 25f); break;
                case 1: _rollOffsetDeg = Math.Clamp(_rollOffsetDeg + steps * 1.0f, -25f, 25f); break;
                case 2: _counterTorqueDegPerMin = Math.Clamp(_counterTorqueDegPerMin + steps * 0.5f, -10f, 10f); break;
            }
            Context.Audio.PlayDialTick();
        }

        private bool IsGyroAligned()
        {
            float angleTol = MathHelper.Lerp(1.2f, 2.5f, Context.EffectiveSkillFactor);
            return MathF.Abs(_pitchOffsetDeg) <= angleTol &&
                   MathF.Abs(_rollOffsetDeg) <= angleTol &&
                   MathF.Abs(ResidualDrift) <= 0.30f;
        }

        private void UpdateStatusReadout()
        {
            StatusReadout = Tf("rte.ui.nav_gyro.status", "DRIFT Δψ/Δt: {0:+0.0;-0.0;0.0}°/m", ResidualDrift);
        }

        public override void Draw(SpriteBatch sb, Rectangle canvasRect, Vector2 mousePos)
        {
            GetLayout(canvasRect, out Rectangle horizonRect, out Vector2[] dialCenters, out float dialRadius, out Rectangle lockBtn);
            bool aligned = IsGyroAligned();

            MinigameRenderHelpers.DrawPanelBox(sb, horizonRect, new Color(10, 20, 28, 250), MinigameRenderHelpers.BorderSteel, 1);

            Vector2 accel = Context.MotionTracker.LinearAcceleration;
            float apparentPitch = _pitchOffsetDeg + Math.Clamp(accel.Y * 0.45f, -6f, 6f);
            float apparentRoll = _rollOffsetDeg + Math.Clamp(accel.X * 0.45f, -6f, 6f);

            Vector2 center = horizonRect.Center.ToVector2();
            float rollRad = MathHelper.ToRadians(apparentRoll);
            float pitchShift = (apparentPitch / 25f) * (horizonRect.Height * 0.4f);
            Vector2 rightVec = new Vector2(MathF.Cos(rollRad), MathF.Sin(rollRad));
            Vector2 upVec = new Vector2(MathF.Sin(rollRad), -MathF.Cos(rollRad));

            Vector2 horizonCenter = center + upVec * pitchShift;
            float halfLen = horizonRect.Width * 0.36f;
            Color horizonCol = aligned ? MinigameRenderHelpers.NominalGreen : MinigameRenderHelpers.AmberAlert;

            GUI.DrawLine(sb, horizonCenter - rightVec * halfLen, horizonCenter + rightVec * halfLen, horizonCol, 2);
            GUI.DrawLine(sb, center - new Vector2(S(18), 0), center - new Vector2(S(5), 0), MinigameRenderHelpers.CyanTelemetry, 2);
            GUI.DrawLine(sb, center + new Vector2(S(5), 0), center + new Vector2(S(18), 0), MinigameRenderHelpers.CyanTelemetry, 2);

            MinigameRenderHelpers.DrawLeftText(
                sb,
                $"P:{_pitchOffsetDeg:+0.0;-0.0;0.0}°  R:{_rollOffsetDeg:+0.0;-0.0;0.0}°",
                new Vector2(horizonRect.X + S(5), horizonRect.Y + S(3)),
                MinigameRenderHelpers.TextPrimary,
                0.68f * Scale);

            MinigameRenderHelpers.DrawLeftText(
                sb,
                $"Δψ/Δt: {ResidualDrift:+0.0;-0.0;0.0}°/min",
                new Vector2(horizonRect.X + S(5), horizonRect.Bottom - S(14)),
                MathF.Abs(ResidualDrift) <= 0.30f ? MinigameRenderHelpers.NominalGreen : MinigameRenderHelpers.AmberAlert,
                0.68f * Scale);

            float angleTol = MathHelper.Lerp(1.2f, 2.5f, Context.EffectiveSkillFactor);
            MinigameRenderHelpers.DrawRotaryDial(sb, dialCenters[0], dialRadius, (_pitchOffsetDeg + 25f) / 50f,
                "PITCH", $"{_pitchOffsetDeg:+0;-0;0}°",
                MathF.Abs(_pitchOffsetDeg) <= angleTol ? MinigameRenderHelpers.NominalGreen : MinigameRenderHelpers.CyanTelemetry,
                _activeDial == 0);

            MinigameRenderHelpers.DrawRotaryDial(sb, dialCenters[1], dialRadius, (_rollOffsetDeg + 25f) / 50f,
                "ROLL", $"{_rollOffsetDeg:+0;-0;0}°",
                MathF.Abs(_rollOffsetDeg) <= angleTol ? MinigameRenderHelpers.NominalGreen : MinigameRenderHelpers.CyanTelemetry,
                _activeDial == 1);

            MinigameRenderHelpers.DrawRotaryDial(sb, dialCenters[2], dialRadius, (_counterTorqueDegPerMin + 10f) / 20f,
                "TORQUE", $"{_counterTorqueDegPerMin:+0.0;-0.0;0.0}",
                MathF.Abs(ResidualDrift) <= 0.30f ? MinigameRenderHelpers.NominalGreen : MinigameRenderHelpers.AmberAlert,
                _activeDial == 2);

            MinigameRenderHelpers.DrawActionButton(
                sb,
                lockBtn,
                aligned ? T("rte.ui.nav_gyro.lock_ok", "LOCK GIMBAL [OK]") : T("rte.ui.nav_gyro.lock", "LOCK GIMBAL"),
                mousePos,
                aligned ? MinigameRenderHelpers.NominalGreen : MinigameRenderHelpers.AmberAlert);
        }

        private void GetLayout(
            Rectangle canvas,
            out Rectangle horizonRect,
            out Vector2[] dialCenters,
            out float dialRadius,
            out Rectangle lockBtn)
        {
            int pad = Si(6);
            horizonRect = new Rectangle(canvas.X + pad, canvas.Y + pad, canvas.Width - pad * 2, Si(68));

            dialRadius = S(18f);
            float dialY = horizonRect.Bottom + S(34f);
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