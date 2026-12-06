#if CLIENT
using System;
using Barotrauma;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using RepairTasksEvolved.Client.UI;

namespace RepairTasksEvolved.Client.Minigames.Implementations.Reactor
{
    public sealed class ReactorBalanceOutputMinigame : RepairMinigameBase
    {
        private float _demandMw;
        private float _boronPpm;
        private float _powerFactorCos;
        private int _activeValve;

        protected override void OnInitialize()
        {
            _demandMw = Rng.Next(36, 56) * 0.1f;
            _boronPpm = Rng.Next(0, 2) == 0 ? 620f : 1380f;
            _powerFactorCos = 0.86f;
            _activeValve = 0;

            UpdateStatusReadout();
        }

        private float OutputMw => Math.Clamp(8.2f - (_boronPpm - 400f) * 0.0045f, 1.5f, 8.2f);

        public override void Update(float deltaTime, Rectangle canvasRect, Vector2 mousePos)
        {
            if (_activeValve != 0)
            {
                if (!IsPrimaryMouseDown())
                {
                    _activeValve = 0;
                }
                else
                {
                    float rate = MathHelper.Lerp(145f, 110f, Context.EffectiveSkillFactor);
                    _boronPpm = Math.Clamp(_boronPpm + _activeValve * rate * deltaTime, 400f, 1600f);
                    Context.Audio.PlayLiquidOrAir();
                }
            }

            UpdateStatusReadout();
        }

        public override void OnMouseDown(MinigameMouseButton button, Vector2 mousePos, Rectangle canvasRect)
        {
            if (button != MinigameMouseButton.Left) return;

            GetLayout(canvasRect, out Rectangle diluteBtn, out Rectangle boronBtn, out Rectangle pfMinus, out Rectangle pfPlus, out Rectangle commitBtn);

            if (diluteBtn.Contains(mousePos)) { _activeValve = -1; return; }
            if (boronBtn.Contains(mousePos)) { _activeValve = 1; return; }

            if (pfMinus.Contains(mousePos))
            {
                _powerFactorCos = Math.Clamp(_powerFactorCos - 0.02f, 0.80f, 1.00f);
                Context.Audio.PlayDialTick();
                return;
            }

            if (pfPlus.Contains(mousePos))
            {
                _powerFactorCos = Math.Clamp(_powerFactorCos + 0.02f, 0.80f, 1.00f);
                Context.Audio.PlayDialTick();
                return;
            }

            if (commitBtn.Contains(mousePos))
            {
                OnConfirmShortcut();
            }
        }

        public override void OnMouseUp(MinigameMouseButton button, Vector2 mousePos, Rectangle canvasRect)
        {
            if (button == MinigameMouseButton.Left) _activeValve = 0;
        }

        protected override void OnConfirmShortcut()
        {
            float mwTol = MathHelper.Lerp(0.18f, 0.30f, Context.EffectiveSkillFactor);
            bool mwOk = MathF.Abs(OutputMw - _demandMw) <= mwTol;
            bool pfOk = _powerFactorCos >= 0.96f;

            if (mwOk && pfOk)
                CompleteSuccess();
            else
                CompleteFailure();
        }

        private void UpdateStatusReadout()
        {
            StatusReadout = $"OUT:{OutputMw:0.0}/{_demandMw:0.0}MW | {_boronPpm:0}ppm";
        }

        public override void Draw(SpriteBatch sb, Rectangle canvasRect, Vector2 mousePos)
        {
            GetLayout(canvasRect, out Rectangle diluteBtn, out Rectangle boronBtn, out Rectangle pfMinus, out Rectangle pfPlus, out Rectangle commitBtn);

            float mwTol = MathHelper.Lerp(0.18f, 0.30f, Context.EffectiveSkillFactor);
            bool mwOk = MathF.Abs(OutputMw - _demandMw) <= mwTol;
            bool pfOk = _powerFactorCos >= 0.96f;

            var mwBar = new Rectangle(canvasRect.X + Si(10), canvasRect.Y + Si(6), canvasRect.Width - Si(20), Si(20));
            MinigameRenderHelpers.DrawLinearGauge(
                sb, mwBar,
                (OutputMw - 1.5f) / 6.7f,
                (_demandMw - mwTol - 1.5f) / 6.7f,
                (_demandMw + mwTol - 1.5f) / 6.7f,
                mwOk ? MinigameRenderHelpers.NominalGreen : MinigameRenderHelpers.AmberAlert,
                vertical: false);

            MinigameRenderHelpers.DrawCenteredText(
                sb,
                Tf("rte.ui.rx_out.power", "OUTPUT: {0:0.0} MW (LOAD: {1:0.0} MW)", OutputMw, _demandMw),
                mwBar.Center.ToVector2(),
                MinigameRenderHelpers.TextPrimary,
                0.64f * Scale);

            MinigameRenderHelpers.DrawCenteredText(
                sb,
                Tf("rte.ui.rx_out.boron", "BORON CONC.: {0:0} ppm", _boronPpm),
                new Vector2(canvasRect.Center.X, canvasRect.Y + S(35)),
                MinigameRenderHelpers.CyanTelemetry,
                0.68f * Scale);

            MinigameRenderHelpers.DrawActionButton(
                sb, diluteBtn,
                _activeValve == -1 ? T("rte.ui.rx_out.dilute_on", "DILUTING H2O (+MW)...") : T("rte.ui.rx_out.dilute", "HOLD H2O (+MW)"),
                mousePos,
                MinigameRenderHelpers.CyanTelemetry);

            MinigameRenderHelpers.DrawActionButton(
                sb, boronBtn,
                _activeValve == 1 ? T("rte.ui.rx_out.boron_on", "INJECTING BORON (-MW)...") : T("rte.ui.rx_out.boron_btn", "HOLD BORON (-MW)"),
                mousePos,
                MinigameRenderHelpers.AmberAlert);

            MinigameRenderHelpers.DrawLeftText(
                sb,
                Tf("rte.ui.rx_out.pf", "POWER FACTOR cos(φ): {0:0.00} (>=0.96)", _powerFactorCos),
                new Vector2(canvasRect.X + S(10), pfMinus.Y + S(2)),
                pfOk ? MinigameRenderHelpers.NominalGreen : MinigameRenderHelpers.AmberAlert,
                0.63f * Scale);

            MinigameRenderHelpers.DrawActionButton(sb, pfMinus, "-", mousePos, MinigameRenderHelpers.CyanTelemetry);
            MinigameRenderHelpers.DrawActionButton(sb, pfPlus, "+", mousePos, MinigameRenderHelpers.CyanTelemetry);

            bool ready = mwOk && pfOk;
            MinigameRenderHelpers.DrawActionButton(
                sb, commitBtn,
                ready ? T("rte.ui.rx_out.commit_ok", "COUPLE LOAD [OK]") : T("rte.ui.rx_out.commit", "COUPLE LOAD"),
                mousePos,
                ready ? MinigameRenderHelpers.NominalGreen : MinigameRenderHelpers.AmberAlert);
        }

        private void GetLayout(
            Rectangle canvas,
            out Rectangle diluteBtn,
            out Rectangle boronBtn,
            out Rectangle pfMinus,
            out Rectangle pfPlus,
            out Rectangle commitBtn)
        {
            int gap = Si(5);
            int halfW = (canvas.Width - Si(20) - gap) / 2;
            diluteBtn = new Rectangle(canvas.X + Si(10), canvas.Y + Si(46), halfW, Si(24));
            boronBtn = new Rectangle(canvas.Right - Si(10) - halfW, canvas.Y + Si(46), halfW, Si(24));

            int pfY = canvas.Bottom - Si(48);
            pfMinus = new Rectangle(canvas.Right - Si(56), pfY, Si(20), Si(19));
            pfPlus = new Rectangle(canvas.Right - Si(32), pfY, Si(20), Si(19));

            commitBtn = new Rectangle(canvas.X + Si(14), canvas.Bottom - Si(24), canvas.Width - Si(28), Si(19));
        }
    }
}
#endif