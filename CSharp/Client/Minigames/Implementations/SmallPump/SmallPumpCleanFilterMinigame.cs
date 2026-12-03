#if CLIENT
using System;
using Barotrauma;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using RepairTasksEvolved.Client.UI;

namespace RepairTasksEvolved.Client.Minigames.Implementations.SmallPump
{
    public sealed class SmallPumpCleanFilterMinigame : RepairMinigameBase
    {
        private bool _bypassOpen;
        private bool _inletOpen;
        private bool _drainOpen;
        private bool _backwashing;
        private float _deltaPBar;

        protected override void OnInitialize()
        {
            _bypassOpen = false;
            _inletOpen = true;
            _drainOpen = false;
            _backwashing = false;
            _deltaPBar = 1.85f;

            UpdateStatusReadout();
        }

        public override void Update(float deltaTime, Rectangle canvasRect, Vector2 mousePos)
        {
            if (_backwashing)
            {
                if (!PlayerInput.PrimaryMouseButtonDown())
                {
                    _backwashing = false;
                }
                else
                {
                    float cleanRate = MathHelper.Lerp(0.45f, 0.70f, Context.EffectiveSkillFactor);
                    _deltaPBar = Math.Max(0.15f, _deltaPBar - cleanRate * deltaTime);
                    Context.Audio.PlayLiquidOrAir();
                }
            }

            UpdateStatusReadout();
        }

        public override void OnMouseDown(MinigameMouseButton button, Vector2 mousePos, Rectangle canvasRect)
        {
            if (button != MinigameMouseButton.Left) return;

            GetLayout(canvasRect, out Rectangle bypassBtn, out Rectangle inletBtn, out Rectangle drainBtn, out Rectangle washBtn, out Rectangle finishBtn);

            if (bypassBtn.Contains(mousePos))
            {
                if (_bypassOpen && !_inletOpen)
                {
                    CompleteFailure();
                    return;
                }
                _bypassOpen = !_bypassOpen;
                Context.Audio.PlaySwitchToggle();
                return;
            }

            if (inletBtn.Contains(mousePos))
            {
                if (_inletOpen && !_bypassOpen)
                {
                    CompleteFailure();
                    return;
                }
                if (!_inletOpen && _drainOpen)
                {
                    CompleteFailure();
                    return;
                }
                _inletOpen = !_inletOpen;
                Context.Audio.PlaySwitchToggle();
                return;
            }

            if (drainBtn.Contains(mousePos))
            {
                if (!_drainOpen && _inletOpen)
                {
                    CompleteFailure();
                    return;
                }
                _drainOpen = !_drainOpen;
                Context.Audio.PlaySwitchToggle();
                return;
            }

            if (washBtn.Contains(mousePos))
            {
                if (!_inletOpen && _drainOpen)
                {
                    _backwashing = true;
                }
                else
                {
                    CompleteFailure();
                }
                return;
            }

            if (finishBtn.Contains(mousePos))
            {
                if (_deltaPBar <= 0.30f && _inletOpen && !_drainOpen && !_bypassOpen)
                {
                    CompleteSuccess();
                }
                else
                {
                    CompleteFailure();
                }
            }
        }

        public override void OnMouseUp(MinigameMouseButton button, Vector2 mousePos, Rectangle canvasRect)
        {
            if (button == MinigameMouseButton.Left)
            {
                _backwashing = false;
            }
        }

        private void UpdateStatusReadout()
        {
            StatusReadout = Tf("rte.ui.spump_flt.status", "FILTER ΔP: {0:0.00} bar", _deltaPBar);
        }

        public override void Draw(SpriteBatch sb, Rectangle canvasRect, Vector2 mousePos)
        {
            GetLayout(canvasRect, out Rectangle bypassBtn, out Rectangle inletBtn, out Rectangle drainBtn, out Rectangle washBtn, out Rectangle finishBtn);

            var dpRect = new Rectangle(canvasRect.X + Si(10), canvasRect.Y + Si(8), canvasRect.Width - Si(20), Si(22));
            bool clean = _deltaPBar <= 0.30f;
            Color dpCol = clean ? MinigameRenderHelpers.NominalGreen : MinigameRenderHelpers.AmberAlert;

            MinigameRenderHelpers.DrawLinearGauge(sb, dpRect, _deltaPBar / 2.0f, 0f, 0.15f, dpCol, vertical: false);
            MinigameRenderHelpers.DrawCenteredText(sb, Tf("rte.ui.spump_flt.dp", "ΔP: {0:0.00} bar (CLEAN <= 0.30 bar)", _deltaPBar), dpRect.Center.ToVector2(), MinigameRenderHelpers.TextPrimary, 0.66f * Scale);

            MinigameRenderHelpers.DrawActionButton(sb, bypassBtn,
                _bypassOpen ? T("rte.ui.spump_flt.bypass_open", "1. BYPASS VALVE: OPEN") : T("rte.ui.spump_flt.bypass_closed", "1. BYPASS VALVE: CLOSED"),
                mousePos, _bypassOpen ? MinigameRenderHelpers.NominalGreen : MinigameRenderHelpers.AmberAlert);

            MinigameRenderHelpers.DrawActionButton(sb, inletBtn,
                _inletOpen ? T("rte.ui.spump_flt.inlet_open", "2. FILTER ISOLATION: OPEN") : T("rte.ui.spump_flt.inlet_iso", "2. FILTER ISOLATION: ISOLATED"),
                mousePos, !_inletOpen ? MinigameRenderHelpers.NominalGreen : MinigameRenderHelpers.CyanTelemetry);

            MinigameRenderHelpers.DrawActionButton(sb, drainBtn,
                _drainOpen ? T("rte.ui.spump_flt.drain_open", "3. SLUDGE DRAIN: OPEN") : T("rte.ui.spump_flt.drain_closed", "3. SLUDGE DRAIN: CLOSED"),
                mousePos, _drainOpen ? MinigameRenderHelpers.NominalGreen : MinigameRenderHelpers.BorderHighlight);

            MinigameRenderHelpers.DrawActionButton(sb, washBtn,
                _backwashing ? T("rte.ui.spump_flt.washing", "BACKWASHING...") : T("rte.ui.spump_flt.wash_btn", "4. HOLD BACKWASH"),
                mousePos, MinigameRenderHelpers.CyanTelemetry);

            bool readyToFinish = clean && _inletOpen && !_drainOpen && !_bypassOpen;
            MinigameRenderHelpers.DrawActionButton(sb, finishBtn,
                readyToFinish ? T("rte.ui.spump_flt.finish_ok", "NORMALIZE VALVES [OK]") : T("rte.ui.spump_flt.finish", "NORMALIZE VALVES"),
                mousePos, readyToFinish ? MinigameRenderHelpers.NominalGreen : MinigameRenderHelpers.AmberAlert);
        }

        private void GetLayout(
            Rectangle canvas,
            out Rectangle bypassBtn,
            out Rectangle inletBtn,
            out Rectangle drainBtn,
            out Rectangle washBtn,
            out Rectangle finishBtn)
        {
            int x = canvas.X + Si(10);
            int w = canvas.Width - Si(20);
            int h = Si(20);
            int startY = canvas.Y + Si(36);
            int step = Si(24);

            bypassBtn = new Rectangle(x, startY, w, h);
            inletBtn = new Rectangle(x, startY + step, w, h);
            drainBtn = new Rectangle(x, startY + step * 2, w, h);
            washBtn = new Rectangle(x, startY + step * 3, w, h);
            finishBtn = new Rectangle(x, canvas.Bottom - Si(24), w, Si(19));
        }
    }
}
#endif