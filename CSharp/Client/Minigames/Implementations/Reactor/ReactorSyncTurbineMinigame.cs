#if CLIENT
using System;
using Barotrauma;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Input;
using RepairTasksEvolved.Client.UI;

namespace RepairTasksEvolved.Client.Minigames.Implementations.Reactor
{
    public sealed class ReactorSyncTurbineMinigame : RepairMinigameBase
    {
        private const float GridFreqHz = 50.0f;
        private const float GridVolts = 400.0f;

        private float _turbineFreqHz;
        private float _turbineVolts;
        private float _phaseAngleDeg;

        protected override void OnInitialize()
        {
            _turbineFreqHz = GridFreqHz + (Rng.Next(0, 2) == 0 ? -1.4f : 1.6f);
            _turbineVolts = GridVolts + (Rng.Next(0, 2) == 0 ? -25f : 25f);
            _phaseAngleDeg = Rng.Next(90, 270);

            UpdateStatusReadout();
        }

        public override void Update(float deltaTime, Rectangle canvasRect, Vector2 mousePos)
        {
            float slipHz = _turbineFreqHz - GridFreqHz;
            _phaseAngleDeg = WrapAngleDegrees(_phaseAngleDeg + slipHz * 145f * deltaTime);

            UpdateStatusReadout();
        }

        public override void OnMouseDown(MinigameMouseButton button, Vector2 mousePos, Rectangle canvasRect)
        {
            if (button != MinigameMouseButton.Left) return;

            GetLayout(canvasRect, out Rectangle fMinus, out Rectangle fPlus, out Rectangle vMinus, out Rectangle vPlus, out Rectangle breakerBtn);

            if (fMinus.Contains(mousePos)) { AdjustFreq(-0.2f); return; }
            if (fPlus.Contains(mousePos)) { AdjustFreq(0.2f); return; }
            if (vMinus.Contains(mousePos)) { AdjustVolts(-5f); return; }
            if (vPlus.Contains(mousePos)) { AdjustVolts(5f); return; }

            if (breakerBtn.Contains(mousePos))
            {
                AttemptBreakerClosure();
            }
        }

        public override void OnKeyDown(Keys key)
        {
            if (key == Keys.Space) AttemptBreakerClosure();
        }

        private void AdjustFreq(float delta)
        {
            _turbineFreqHz = Math.Clamp(_turbineFreqHz + delta, 46.0f, 54.0f);
            Context.Audio.PlayDialTick();
        }

        private void AdjustVolts(float delta)
        {
            _turbineVolts = Math.Clamp(_turbineVolts + delta, 350f, 450f);
            Context.Audio.PlayDialTick();
        }

        private void AttemptBreakerClosure()
        {
            float phaseTol = MathHelper.Lerp(14f, 24f, Context.EffectiveSkillFactor);
            float phaseErr = MathF.Abs(ShortestAngleDiffDegrees(_phaseAngleDeg, 0f));
            bool slipOk = MathF.Abs(_turbineFreqHz - GridFreqHz) <= 0.45f;
            bool voltOk = MathF.Abs(_turbineVolts - GridVolts) <= 10f;

            if (phaseErr <= phaseTol && slipOk && voltOk)
                CompleteSuccess();
            else
                CompleteFailure();
        }

        private void UpdateStatusReadout()
        {
            StatusReadout = $"{_turbineFreqHz:0.0}Hz | {_turbineVolts:0}V | Δφ:{ShortestAngleDiffDegrees(_phaseAngleDeg, 0f):+0;-0;0}°";
        }

        public override void Draw(SpriteBatch sb, Rectangle canvasRect, Vector2 mousePos)
        {
            GetLayout(canvasRect, out Rectangle fMinus, out Rectangle fPlus, out Rectangle vMinus, out Rectangle vPlus, out Rectangle breakerBtn);

            Vector2 scopeCenter = new Vector2(canvasRect.Center.X, canvasRect.Y + S(44f));
            float radius = S(34f);

            MinigameRenderHelpers.DrawCircleOutline(sb, scopeCenter, radius, MinigameRenderHelpers.BorderHighlight, 36, 2);

            Vector2 topMark = scopeCenter + new Vector2(0f, -radius);
            MinigameRenderHelpers.DrawStatusLed(sb, topMark, S(3.5f), MinigameRenderHelpers.NominalGreen, true);
            MinigameRenderHelpers.DrawCenteredText(sb, "0°", new Vector2(scopeCenter.X, scopeCenter.Y - radius - S(8)), MinigameRenderHelpers.NominalGreen, 0.62f * Scale);

            float rad = MathHelper.ToRadians(_phaseAngleDeg) - MathHelper.PiOver2;
            Vector2 tip = scopeCenter + new Vector2(MathF.Cos(rad), MathF.Sin(rad)) * (radius - S(4f));
            float phaseErr = MathF.Abs(ShortestAngleDiffDegrees(_phaseAngleDeg, 0f));
            float phaseTol = MathHelper.Lerp(14f, 24f, Context.EffectiveSkillFactor);

            Color needleCol = phaseErr <= phaseTol ? MinigameRenderHelpers.NominalGreen : MinigameRenderHelpers.AmberAlert;
            GUI.DrawLine(sb, scopeCenter, tip, needleCol, 2);

            bool fOk = MathF.Abs(_turbineFreqHz - GridFreqHz) <= 0.45f;
            bool vOk = MathF.Abs(_turbineVolts - GridVolts) <= 10f;

            MinigameRenderHelpers.DrawLeftText(sb, $"GOV:{_turbineFreqHz:0.0}Hz",
                new Vector2(canvasRect.X + S(6), fMinus.Y + S(2)),
                fOk ? MinigameRenderHelpers.NominalGreen : MinigameRenderHelpers.CyanTelemetry, 0.65f * Scale);
            MinigameRenderHelpers.DrawActionButton(sb, fMinus, "-", mousePos, MinigameRenderHelpers.CyanTelemetry);
            MinigameRenderHelpers.DrawActionButton(sb, fPlus, "+", mousePos, MinigameRenderHelpers.CyanTelemetry);

            MinigameRenderHelpers.DrawLeftText(sb, $"EXC:{_turbineVolts:0}V",
                new Vector2(canvasRect.Center.X + S(4), vMinus.Y + S(2)),
                vOk ? MinigameRenderHelpers.NominalGreen : MinigameRenderHelpers.AmberAlert, 0.65f * Scale);
            MinigameRenderHelpers.DrawActionButton(sb, vMinus, "-", mousePos, MinigameRenderHelpers.AmberAlert);
            MinigameRenderHelpers.DrawActionButton(sb, vPlus, "+", mousePos, MinigameRenderHelpers.AmberAlert);

            MinigameRenderHelpers.DrawActionButton(
                sb, breakerBtn,
                T("rte.ui.rx_turb.close", "CLOSE BREAKER [SPACE]"),
                mousePos,
                (phaseErr <= phaseTol && fOk && vOk) ? MinigameRenderHelpers.NominalGreen : MinigameRenderHelpers.AmberAlert);
        }

        private void GetLayout(
            Rectangle canvas,
            out Rectangle fMinus,
            out Rectangle fPlus,
            out Rectangle vMinus,
            out Rectangle vPlus,
            out Rectangle breakerBtn)
        {
            int btnY = canvas.Bottom - Si(48);
            int btnW = Si(20);
            int btnH = Si(19);

            fMinus = new Rectangle(canvas.X + Si(64), btnY, btnW, btnH);
            fPlus = new Rectangle(canvas.X + Si(87), btnY, btnW, btnH);

            vMinus = new Rectangle(canvas.Right - Si(48), btnY, btnW, btnH);
            vPlus = new Rectangle(canvas.Right - Si(25), btnY, btnW, btnH);

            breakerBtn = new Rectangle(canvas.X + Si(14), canvas.Bottom - Si(24), canvas.Width - Si(28), Si(19));
        }
    }
}
#endif