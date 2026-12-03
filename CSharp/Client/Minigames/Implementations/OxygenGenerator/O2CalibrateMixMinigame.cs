#if CLIENT
using System;
using Barotrauma;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using RepairTasksEvolved.Client.UI;

namespace RepairTasksEvolved.Client.Minigames.Implementations.OxygenGenerator
{
    public sealed class O2CalibrateMixMinigame : RepairMinigameBase
    {
        private float _cellCurrentA;
        private float _diluentFlowLpm;
        private bool _recombinerOn;
        private int _activeDial = -1;
        private float _lastDragY;

        protected override void OnInitialize()
        {
            _cellCurrentA = Rng.Next(0, 2) == 0 ? 40f : 105f;
            _diluentFlowLpm = Rng.Next(0, 2) == 0 ? 70f : 165f;
            _recombinerOn = false;
            _activeDial = -1;

            UpdateStatusReadout();
        }

        private float O2Percent
        {
            get
            {
                float o2Flow = _cellCurrentA * 0.35f;
                return Math.Clamp((o2Flow / (o2Flow + _diluentFlowLpm)) * 100f, 5f, 45f);
            }
        }

        private float H2Percent
        {
            get
            {
                float rawH2 = (_cellCurrentA * 0.70f) / (_diluentFlowLpm + 40f) * 10f;
                return _recombinerOn ? rawH2 * 0.15f : rawH2;
            }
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

            GetLayout(canvasRect, out Vector2[] dialCenters, out float dialRadius, out Rectangle recombBtn, out Rectangle lockBtn);

            for (int i = 0; i < 2; i++)
            {
                if (Vector2.Distance(mousePos, dialCenters[i]) <= dialRadius + S(6f))
                {
                    _activeDial = i;
                    _lastDragY = mousePos.Y;
                    return;
                }
            }

            if (recombBtn.Contains(mousePos))
            {
                _recombinerOn = !_recombinerOn;
                Context.Audio.PlaySwitchToggle();
                return;
            }

            if (lockBtn.Contains(mousePos))
            {
                float o2Tol = MathHelper.Lerp(0.8f, 1.4f, Context.EffectiveSkillFactor);
                bool o2Ok = MathF.Abs(O2Percent - 21.0f) <= o2Tol;
                bool h2Safe = H2Percent < 4.0f;

                if (o2Ok && h2Safe)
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
            GetLayout(canvasRect, out Vector2[] dialCenters, out float dialRadius, out _, out _);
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
                _cellCurrentA = Math.Clamp(_cellCurrentA + steps * 5f, 20f, 120f);
            else
                _diluentFlowLpm = Math.Clamp(_diluentFlowLpm + steps * 5f, 40f, 200f);

            Context.Audio.PlayDialTick();
        }

        private void UpdateStatusReadout()
        {
            StatusReadout = $"O2:{O2Percent:0.0}% | H2:{H2Percent:0.0}%";
        }

        public override void Draw(SpriteBatch sb, Rectangle canvasRect, Vector2 mousePos)
        {
            GetLayout(canvasRect, out Vector2[] dialCenters, out float dialRadius, out Rectangle recombBtn, out Rectangle lockBtn);

            float o2Tol = MathHelper.Lerp(0.8f, 1.4f, Context.EffectiveSkillFactor);
            bool o2Ok = MathF.Abs(O2Percent - 21.0f) <= o2Tol;
            bool h2Safe = H2Percent < 4.0f;

            var o2Bar = new Rectangle(canvasRect.X + Si(10), canvasRect.Y + Si(8), canvasRect.Width - Si(20), Si(18));
            MinigameRenderHelpers.DrawLinearGauge(
                sb, o2Bar,
                (O2Percent - 5f) / 40f,
                (21.0f - o2Tol - 5f) / 40f,
                (21.0f + o2Tol - 5f) / 40f,
                o2Ok ? MinigameRenderHelpers.NominalGreen : MinigameRenderHelpers.AmberAlert,
                vertical: false);
            MinigameRenderHelpers.DrawCenteredText(sb, Tf("rte.ui.o2_mix.o2", "CABIN O2: {0:0.0}% (TARGET 21.0%)", O2Percent), o2Bar.Center.ToVector2(), MinigameRenderHelpers.TextPrimary, 0.65f * Scale);

            var h2Bar = new Rectangle(canvasRect.X + Si(10), canvasRect.Y + Si(31), canvasRect.Width - Si(20), Si(18));
            MinigameRenderHelpers.DrawLinearGauge(
                sb, h2Bar,
                Math.Clamp(H2Percent / 8.0f, 0f, 1f),
                0f, 4.0f / 8.0f,
                h2Safe ? MinigameRenderHelpers.CyanTelemetry : MinigameRenderHelpers.CriticalRed,
                vertical: false);
            MinigameRenderHelpers.DrawCenteredText(sb, Tf("rte.ui.o2_mix.h2", "HYDROGEN H2: {0:0.1}% (LIMIT <4.0%)", H2Percent), h2Bar.Center.ToVector2(), MinigameRenderHelpers.TextPrimary, 0.65f * Scale);

            MinigameRenderHelpers.DrawRotaryDial(sb, dialCenters[0], dialRadius, (_cellCurrentA - 20f) / 100f,
                T("rte.ui.o2_mix.current", "CURRENT"), $"{_cellCurrentA:0}A", MinigameRenderHelpers.CyanTelemetry, _activeDial == 0);

            MinigameRenderHelpers.DrawRotaryDial(sb, dialCenters[1], dialRadius, (_diluentFlowLpm - 40f) / 160f,
                T("rte.ui.o2_mix.diluent", "DILUENT"), $"{_diluentFlowLpm:0}L/m", MinigameRenderHelpers.AmberAlert, _activeDial == 1);

            MinigameRenderHelpers.DrawActionButton(
                sb, recombBtn,
                _recombinerOn ? T("rte.ui.o2_mix.recomb_on", "H2 RECOMBINER: ON") : T("rte.ui.o2_mix.recomb_off", "H2 RECOMBINER: OFF"),
                mousePos,
                _recombinerOn ? MinigameRenderHelpers.NominalGreen : MinigameRenderHelpers.CriticalRed);

            bool ready = o2Ok && h2Safe;
            MinigameRenderHelpers.DrawActionButton(
                sb, lockBtn,
                ready ? T("rte.ui.o2_mix.release_ok", "RELEASE MIX [OK]") : T("rte.ui.o2_mix.release", "RELEASE MIX"),
                mousePos,
                ready ? MinigameRenderHelpers.NominalGreen : MinigameRenderHelpers.AmberAlert);
        }

        private void GetLayout(
            Rectangle canvas,
            out Vector2[] dialCenters,
            out float dialRadius,
            out Rectangle recombBtn,
            out Rectangle lockBtn)
        {
            dialRadius = S(18f);
            float dialY = canvas.Y + S(82f);
            dialCenters = new[]
            {
                new Vector2(canvas.X + canvas.Width * 0.28f, dialY),
                new Vector2(canvas.X + canvas.Width * 0.72f, dialY)
            };

            recombBtn = new Rectangle(canvas.X + Si(14), canvas.Bottom - Si(48), canvas.Width - Si(28), Si(19));
            lockBtn = new Rectangle(canvas.X + Si(14), canvas.Bottom - Si(25), canvas.Width - Si(28), Si(19));
        }
    }
}
#endif