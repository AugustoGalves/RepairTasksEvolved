#if CLIENT
using System;
using Barotrauma;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using RepairTasksEvolved.Client.UI;

namespace RepairTasksEvolved.Client.Minigames.Implementations.LargePump
{
    public sealed class LargePumpRebuildActuatorMinigame : RepairMinigameBase
    {
        private int _bleedPulsesDone;
        private const int BleedPulsesRequired = 4;

        private float _zeroOffsetPct;
        private float _spanScalePct;
        private int _activeDial = -1;
        private float _lastDragY;

        protected override void OnInitialize()
        {
            _bleedPulsesDone = 0;
            _zeroOffsetPct = (Rng.Next(0, 2) == 0 ? -1f : 1f) * Rng.Next(6, 15);
            _spanScalePct = 100f + (Rng.Next(0, 2) == 0 ? -1f : 1f) * Rng.Next(8, 22);
            _activeDial = -1;

            UpdateStatusReadout();
        }

        private bool IsCylinderBled => _bleedPulsesDone >= BleedPulsesRequired;

        private bool IsLvdtCalibrated()
        {
            float tol = MathHelper.Lerp(1.5f, 3.0f, Context.EffectiveSkillFactor);
            return MathF.Abs(_zeroOffsetPct) <= tol && MathF.Abs(_spanScalePct - 100f) <= tol;
        }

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

            GetLayout(canvasRect, out Rectangle bleedBtn, out Vector2[] dialCenters, out float dialRadius, out Rectangle strokeBtn);

            if (bleedBtn.Contains(mousePos) && !IsCylinderBled)
            {
                _bleedPulsesDone++;
                Context.Audio.PlayLiquidOrAir();
                return;
            }

            for (int i = 0; i < 2; i++)
            {
                if (Vector2.Distance(mousePos, dialCenters[i]) <= dialRadius + S(6f))
                {
                    _activeDial = i;
                    _lastDragY = mousePos.Y;
                    return;
                }
            }

            if (strokeBtn.Contains(mousePos))
            {
                if (IsCylinderBled && IsLvdtCalibrated())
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
            for (int i = 0; i < 2; i++)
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
            if (dial == 0)
                _zeroOffsetPct = Math.Clamp(_zeroOffsetPct + steps * 1.0f, -20f, 20f);
            else
                _spanScalePct = Math.Clamp(_spanScalePct + steps * 1.0f, 70f, 130f);

            Context.Audio.PlayDialTick();
        }

        private void UpdateStatusReadout()
        {
            StatusReadout = Tf("rte.ui.lpump_a.status", "BLEED:{0}/{1} | SPAN:{2:0}%", _bleedPulsesDone, BleedPulsesRequired, _spanScalePct);
        }

        public override void Draw(SpriteBatch sb, Rectangle canvasRect, Vector2 mousePos)
        {
            GetLayout(canvasRect, out Rectangle bleedBtn, out Vector2[] dialCenters, out float dialRadius, out Rectangle strokeBtn);

            MinigameRenderHelpers.DrawActionButton(
                sb, bleedBtn,
                IsCylinderBled ? T("rte.ui.lpump_a.bled_ok", "CYLINDER BLED [OK]") : Tf("rte.ui.lpump_a.bleed_btn", "BLEED CYLINDER ({0}/{1})", _bleedPulsesDone, BleedPulsesRequired),
                mousePos,
                IsCylinderBled ? MinigameRenderHelpers.NominalGreen : MinigameRenderHelpers.AmberAlert,
                enabled: !IsCylinderBled);

            var strokeBar = new Rectangle(canvasRect.X + Si(12), canvasRect.Y + Si(34), canvasRect.Width - Si(24), Si(22));
            MinigameRenderHelpers.DrawPanelBox(sb, strokeBar, MinigameRenderHelpers.RecessBg, MinigameRenderHelpers.BorderSteel, 1);

            float mapStart = Math.Clamp((_zeroOffsetPct + 20f) / 140f, 0f, 0.95f);
            float mapEnd = Math.Clamp((_zeroOffsetPct + _spanScalePct + 20f) / 140f, mapStart + 0.03f, 1f);
            float targetStart = 20f / 140f;
            float targetEnd = 120f / 140f;

            var targetZone = new Rectangle(
                strokeBar.X + (int)(strokeBar.Width * targetStart),
                strokeBar.Y + 2,
                (int)(strokeBar.Width * (targetEnd - targetStart)),
                strokeBar.Height - 4);
            GUI.DrawRectangle(sb, targetZone, new Color(64, 214, 118, 55), isFilled: true);
            GUI.DrawRectangle(sb, targetZone, MinigameRenderHelpers.NominalGreen, isFilled: false);

            bool lvdtOk = IsLvdtCalibrated();
            var actualSpan = new Rectangle(
                strokeBar.X + (int)(strokeBar.Width * mapStart),
                strokeBar.Y + 5,
                Math.Max(4, (int)(strokeBar.Width * (mapEnd - mapStart))),
                strokeBar.Height - 10);
            GUI.DrawRectangle(sb, actualSpan, lvdtOk ? MinigameRenderHelpers.NominalGreen : MinigameRenderHelpers.CyanTelemetry, isFilled: true);

            MinigameRenderHelpers.DrawCenteredText(sb, Tf("rte.ui.lpump_a.stroke", "LVDT STROKE: {0:+0;-0;0}% -> {1:0}%", _zeroOffsetPct, _zeroOffsetPct + _spanScalePct),
                strokeBar.Center.ToVector2(), MinigameRenderHelpers.TextPrimary, 0.64f * Scale);

            float tol = MathHelper.Lerp(1.5f, 3.0f, Context.EffectiveSkillFactor);
            MinigameRenderHelpers.DrawRotaryDial(
                sb, dialCenters[0], dialRadius, (_zeroOffsetPct + 20f) / 40f,
                "ZERO (0%)", $"{_zeroOffsetPct:+0;-0;0}%",
                MathF.Abs(_zeroOffsetPct) <= tol ? MinigameRenderHelpers.NominalGreen : MinigameRenderHelpers.CyanTelemetry,
                _activeDial == 0);

            MinigameRenderHelpers.DrawRotaryDial(
                sb, dialCenters[1], dialRadius, (_spanScalePct - 70f) / 60f,
                "SPAN (100%)", $"{_spanScalePct:0}%",
                MathF.Abs(_spanScalePct - 100f) <= tol ? MinigameRenderHelpers.NominalGreen : MinigameRenderHelpers.CyanTelemetry,
                _activeDial == 1);

            bool ready = IsCylinderBled && lvdtOk;
            MinigameRenderHelpers.DrawActionButton(
                sb, strokeBtn,
                ready ? T("rte.ui.lpump_a.cycle_ok", "CYCLE ACTUATOR [OK]") : T("rte.ui.lpump_a.cycle", "CYCLE ACTUATOR"),
                mousePos,
                ready ? MinigameRenderHelpers.NominalGreen : MinigameRenderHelpers.AmberAlert);
        }

        private void GetLayout(
            Rectangle canvas,
            out Rectangle bleedBtn,
            out Vector2[] dialCenters,
            out float dialRadius,
            out Rectangle strokeBtn)
        {
            bleedBtn = new Rectangle(canvas.X + Si(12), canvas.Y + Si(6), canvas.Width - Si(24), Si(21));

            dialRadius = S(20f);
            float dialY = canvas.Y + S(96f);
            dialCenters = new[]
            {
                new Vector2(canvas.X + canvas.Width * 0.28f, dialY),
                new Vector2(canvas.X + canvas.Width * 0.72f, dialY)
            };

            strokeBtn = new Rectangle(canvas.X + Si(18), canvas.Bottom - Si(25), canvas.Width - Si(36), Si(20));
        }
    }
}
#endif