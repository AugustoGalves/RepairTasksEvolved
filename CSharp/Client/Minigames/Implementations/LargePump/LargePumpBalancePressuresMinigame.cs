#if CLIENT
using System;
using Barotrauma;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using RepairTasksEvolved.Client.UI;

namespace RepairTasksEvolved.Client.Minigames.Implementations.LargePump
{
    public sealed class LargePumpBalancePressuresMinigame : RepairMinigameBase
    {
        private const float MaxBar = 12.0f;
        private const float CavitationFloorBar = 1.80f;
        private const float OverpressureCeilingBar = 11.20f;

        private float _pressureABar;
        private float _pressureBBar;
        private float _intakeOpenPct;
        private float _bleedOpenPct;

        protected override void OnInitialize()
        {
            _pressureABar = Rng.Next(32, 46) * 0.1f;
            _pressureBBar = Rng.Next(78, 96) * 0.1f;
            _intakeOpenPct = 20f;
            _bleedOpenPct = 10f;

            UpdateStatusReadout();
        }

        private float DeltaP => MathF.Abs(_pressureABar - _pressureBBar);

        public override void Update(float deltaTime, Rectangle canvasRect, Vector2 mousePos)
        {
            float netInflowA = (_intakeOpenPct / 100f) * 1.15f - 0.22f;
            float netOutflowB = (_bleedOpenPct / 100f) * 1.25f - 0.18f;

            float slosh = (Context.MotionTracker.MechanicalJitterPixels.Y / S(7.5f)) *
                          Context.SubmarineInstability * 0.35f;

            _pressureABar = Math.Clamp(_pressureABar + (netInflowA + slosh) * deltaTime, 0.5f, MaxBar);
            _pressureBBar = Math.Clamp(_pressureBBar - (netOutflowB - slosh) * deltaTime, 0.5f, MaxBar);

            if (_pressureABar < CavitationFloorBar || _pressureBBar < CavitationFloorBar ||
                _pressureABar > OverpressureCeilingBar || _pressureBBar > OverpressureCeilingBar)
            {
                CompleteFailure();
                return;
            }

            UpdateStatusReadout();
        }

        public override void OnMouseDown(MinigameMouseButton button, Vector2 mousePos, Rectangle canvasRect)
        {
            if (button != MinigameMouseButton.Left) return;

            GetLayout(canvasRect, out Rectangle aMinus, out Rectangle aPlus, out Rectangle bMinus, out Rectangle bPlus, out Rectangle equalBtn);

            if (aMinus.Contains(mousePos)) { AdjustValve(ref _intakeOpenPct, -10f); return; }
            if (aPlus.Contains(mousePos)) { AdjustValve(ref _intakeOpenPct, 10f); return; }
            if (bMinus.Contains(mousePos)) { AdjustValve(ref _bleedOpenPct, -10f); return; }
            if (bPlus.Contains(mousePos)) { AdjustValve(ref _bleedOpenPct, 10f); return; }

            if (equalBtn.Contains(mousePos))
            {
                float maxDeltaP = MathHelper.Lerp(0.30f, 0.50f, Context.EffectiveSkillFactor);
                if (DeltaP <= maxDeltaP)
                    CompleteSuccess();
                else
                    CompleteFailure();
            }
        }

        public override void OnMouseScroll(int scrollDelta, Vector2 mousePos, Rectangle canvasRect)
        {
            int dir = scrollDelta > 0 ? 1 : -1;
            if (mousePos.X < canvasRect.Center.X)
                AdjustValve(ref _intakeOpenPct, dir * 10f);
            else
                AdjustValve(ref _bleedOpenPct, dir * 10f);
        }

        private void AdjustValve(ref float valvePct, float delta)
        {
            valvePct = Math.Clamp(valvePct + delta, 0f, 100f);
            Context.Audio.PlayLiquidOrAir();
        }

        private void UpdateStatusReadout()
        {
            StatusReadout = $"ΔP:{DeltaP:0.00}bar | NPSH>1.8b";
        }

        public override void Draw(SpriteBatch sb, Rectangle canvasRect, Vector2 mousePos)
        {
            GetLayout(canvasRect, out Rectangle aMinus, out Rectangle aPlus, out Rectangle bMinus, out Rectangle bPlus, out Rectangle equalBtn);

            float maxDeltaP = MathHelper.Lerp(0.30f, 0.50f, Context.EffectiveSkillFactor);
            bool equalized = DeltaP <= maxDeltaP;

            MinigameRenderHelpers.DrawCenteredText(
                sb,
                Tf("rte.ui.lpump_p.target", "ΔP: {0:0.00} bar (TARGET <= {1:0.2f} bar)", DeltaP, maxDeltaP),
                new Vector2(canvasRect.Center.X, canvasRect.Y + S(9)),
                equalized ? MinigameRenderHelpers.NominalGreen : MinigameRenderHelpers.AmberAlert,
                0.70f * Scale);

            var gaugeA = new Rectangle(canvasRect.X + Si(28), canvasRect.Y + Si(22), Si(34), Si(82));
            var gaugeB = new Rectangle(canvasRect.Right - Si(62), canvasRect.Y + Si(22), Si(34), Si(82));

            Color colA = _pressureABar < 2.3f ? MinigameRenderHelpers.CriticalRed : MinigameRenderHelpers.CyanTelemetry;
            Color colB = _pressureBBar < 2.3f ? MinigameRenderHelpers.CriticalRed : MinigameRenderHelpers.AmberAlert;

            float safeLowNorm = CavitationFloorBar / MaxBar;
            float safeHighNorm = OverpressureCeilingBar / MaxBar;

            MinigameRenderHelpers.DrawLinearGauge(sb, gaugeA, _pressureABar / MaxBar, safeLowNorm, safeHighNorm, colA, vertical: true);
            MinigameRenderHelpers.DrawLinearGauge(sb, gaugeB, _pressureBBar / MaxBar, safeLowNorm, safeHighNorm, colB, vertical: true);

            MinigameRenderHelpers.DrawCenteredText(sb, $"A:{_pressureABar:0.1f}b", new Vector2(gaugeA.Center.X, gaugeA.Bottom + S(9)), colA, 0.68f * Scale);
            MinigameRenderHelpers.DrawCenteredText(sb, $"B:{_pressureBBar:0.1f}b", new Vector2(gaugeB.Center.X, gaugeB.Bottom + S(9)), colB, 0.68f * Scale);

            MinigameRenderHelpers.DrawCenteredText(sb, "NPSH", new Vector2(canvasRect.Center.X, canvasRect.Y + S(52)), MinigameRenderHelpers.TextMuted, 0.64f * Scale);
            MinigameRenderHelpers.DrawCenteredText(sb, ">1.8b", new Vector2(canvasRect.Center.X, canvasRect.Y + S(64)), MinigameRenderHelpers.NominalGreen, 0.64f * Scale);

            MinigameRenderHelpers.DrawLeftText(sb, Tf("rte.ui.lpump_p.inlet", "IN:{0:0}%", _intakeOpenPct), new Vector2(canvasRect.X + S(8), aMinus.Y + S(2)), MinigameRenderHelpers.CyanTelemetry, 0.66f * Scale);
            MinigameRenderHelpers.DrawActionButton(sb, aMinus, "-", mousePos, MinigameRenderHelpers.CyanTelemetry);
            MinigameRenderHelpers.DrawActionButton(sb, aPlus, "+", mousePos, MinigameRenderHelpers.CyanTelemetry);

            MinigameRenderHelpers.DrawLeftText(sb, Tf("rte.ui.lpump_p.bleed", "BLD:{0:0}%", _bleedOpenPct), new Vector2(canvasRect.Center.X + S(4), bMinus.Y + S(2)), MinigameRenderHelpers.AmberAlert, 0.66f * Scale);
            MinigameRenderHelpers.DrawActionButton(sb, bMinus, "-", mousePos, MinigameRenderHelpers.AmberAlert);
            MinigameRenderHelpers.DrawActionButton(sb, bPlus, "+", mousePos, MinigameRenderHelpers.AmberAlert);

            MinigameRenderHelpers.DrawActionButton(
                sb, equalBtn,
                equalized ? T("rte.ui.lpump_p.open_ok", "OPEN CROSSOVER [OK]") : T("rte.ui.lpump_p.open", "OPEN CROSSOVER"),
                mousePos,
                equalized ? MinigameRenderHelpers.NominalGreen : MinigameRenderHelpers.AmberAlert);
        }

        private void GetLayout(
            Rectangle canvas,
            out Rectangle aMinus,
            out Rectangle aPlus,
            out Rectangle bMinus,
            out Rectangle bPlus,
            out Rectangle equalBtn)
        {
            int btnY = canvas.Bottom - Si(48);
            int btnW = Si(20);
            int btnH = Si(19);

            aMinus = new Rectangle(canvas.X + Si(64), btnY, btnW, btnH);
            aPlus = new Rectangle(canvas.X + Si(87), btnY, btnW, btnH);

            bMinus = new Rectangle(canvas.Right - Si(48), btnY, btnW, btnH);
            bPlus = new Rectangle(canvas.Right - Si(25), btnY, btnW, btnH);

            equalBtn = new Rectangle(canvas.X + Si(18), canvas.Bottom - Si(24), canvas.Width - Si(36), Si(19));
        }
    }
}
#endif