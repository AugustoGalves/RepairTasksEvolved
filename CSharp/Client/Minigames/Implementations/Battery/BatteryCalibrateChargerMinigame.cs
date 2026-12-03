#if CLIENT
using System;
using Barotrauma;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using RepairTasksEvolved.Client.UI;

namespace RepairTasksEvolved.Client.Minigames.Implementations.Battery
{
    public sealed class BatteryCalibrateChargerMinigame : RepairMinigameBase
    {
        private int _packCapacityAh;
        private float _targetCurrentA;
        private float _targetVoltageV;

        private float _setCurrentA;
        private float _setVoltageV;
        private float _filterCapacitanceMf;
        private float _rippleAnim;

        private readonly Vector2[] _dialCenters = new Vector2[3];

        protected override void OnInitialize()
        {
            int[] capacities = { 160, 200, 240 };
            _packCapacityAh = capacities[Rng.Next(capacities.Length)];
            _targetCurrentA = _packCapacityAh * 0.5f;
            _targetVoltageV = Rng.Next(0, 2) == 0 ? 106f : 110f;

            _setCurrentA = _targetCurrentA + (Rng.Next(0, 2) == 0 ? -30f : 35f);
            _setVoltageV = _targetVoltageV + (Rng.Next(0, 2) == 0 ? -8f : 8f);
            _filterCapacitanceMf = 6f;

            UpdateStatusReadout();
        }

        private float RipplePercent => Math.Clamp(27f / _filterCapacitanceMf, 0.8f, 5.0f);

        public override void Update(float deltaTime, Rectangle canvasRect, Vector2 mousePos)
        {
            _rippleAnim += deltaTime * 16f;
            UpdateDialDrag(mousePos, StepDial);
        }

        public override void OnMouseDown(MinigameMouseButton button, Vector2 mousePos, Rectangle canvasRect)
        {
            if (button != MinigameMouseButton.Left) return;

            UpdateLayout(canvasRect, out _, out float dialRadius, out Rectangle enableBtn);

            if (TryBeginDialDrag(mousePos, _dialCenters, dialRadius))
            {
                return;
            }

            if (enableBtn.Contains(mousePos))
            {
                OnConfirmShortcut();
            }
        }

        public override void OnMouseScroll(int scrollDelta, Vector2 mousePos, Rectangle canvasRect)
        {
            UpdateLayout(canvasRect, out _, out float dialRadius, out _);
            HandleDialScroll(scrollDelta, mousePos, _dialCenters, dialRadius, StepDial);
        }

        protected override void OnConfirmShortcut()
        {
            if (IsChargerCalibrated())
                CompleteSuccess();
            else
                CompleteFailure();
        }

        private void StepDial(int dial, int steps)
        {
            if (steps == 0) return;
            switch (dial)
            {
                case 0: _setCurrentA = Math.Clamp(_setCurrentA + steps * 5f, 40f, 160f); break;
                case 1: _setVoltageV = Math.Clamp(_setVoltageV + steps * 1f, 94f, 122f); break;
                case 2: _filterCapacitanceMf = Math.Clamp(_filterCapacitanceMf + steps * 2f, 6f, 26f); break;
            }
            Context.Audio.PlayDialTick();
            UpdateStatusReadout();
        }

        private bool IsChargerCalibrated()
        {
            float curTol = MathHelper.Lerp(5f, 10f, Context.EffectiveSkillFactor);
            float voltTol = MathHelper.Lerp(1.0f, 2.0f, Context.EffectiveSkillFactor);

            return MathF.Abs(_setCurrentA - _targetCurrentA) <= curTol &&
                   MathF.Abs(_setVoltageV - _targetVoltageV) <= voltTol &&
                   RipplePercent <= 1.50f;
        }

        private void UpdateStatusReadout()
        {
            StatusReadout = Tf("rte.ui.bat_chg.status", "BANK:{0}Ah (0.5C={1:0}A)", _packCapacityAh, _targetCurrentA);
        }

        public override void Draw(SpriteBatch sb, Rectangle canvasRect, Vector2 mousePos)
        {
            UpdateLayout(canvasRect, out Rectangle scopeRect, out float dialRadius, out Rectangle enableBtn);

            MinigameRenderHelpers.DrawPanelBox(sb, scopeRect, new Color(8, 18, 22, 250), MinigameRenderHelpers.BorderSteel, 1);

            MinigameRenderHelpers.DrawLeftText(sb,
                Tf("rte.ui.bat_chg.header", "BANK:{0}Ah | 0.5C={1:0}A | CV={2:0}V", _packCapacityAh, _targetCurrentA, _targetVoltageV),
                new Vector2(scopeRect.X + S(5), scopeRect.Y + S(3)),
                MinigameRenderHelpers.AmberAlert, 0.63f * Scale);

            bool rippleOk = RipplePercent <= 1.50f;
            Color traceCol = rippleOk ? MinigameRenderHelpers.NominalGreen : MinigameRenderHelpers.CriticalRed;

            float baseY = scopeRect.Center.Y + S(5);
            float ripplePx = (RipplePercent / 5.0f) * S(12f);
            Vector2? prev = null;
            for (int x = scopeRect.X + 4; x <= scopeRect.Right - 4; x += Si(3))
            {
                float wave = MathF.Abs(MathF.Sin((x - scopeRect.X) * 0.14f + _rippleAnim)) * ripplePx;
                var pt = new Vector2(x, baseY - wave);
                if (prev.HasValue)
                {
                    GUI.DrawLine(sb, prev.Value, pt, traceCol, 2);
                }
                prev = pt;
            }

            MinigameRenderHelpers.DrawLeftText(sb,
                Tf("rte.ui.bat_chg.ripple", "AC RIPPLE: {0:0.0}% (MAX 1.5%)", RipplePercent),
                new Vector2(scopeRect.X + S(5), scopeRect.Bottom - S(13)),
                traceCol, 0.62f * Scale);

            float curTol = MathHelper.Lerp(5f, 10f, Context.EffectiveSkillFactor);
            float voltTol = MathHelper.Lerp(1.0f, 2.0f, Context.EffectiveSkillFactor);

            MinigameRenderHelpers.DrawRotaryDial(sb, _dialCenters[0], dialRadius, (_setCurrentA - 40f) / 120f,
                "I_CC (0.5C)", $"{_setCurrentA:0}A",
                MathF.Abs(_setCurrentA - _targetCurrentA) <= curTol ? MinigameRenderHelpers.NominalGreen : MinigameRenderHelpers.CyanTelemetry,
                ActiveDialIndex == 0);

            MinigameRenderHelpers.DrawRotaryDial(sb, _dialCenters[1], dialRadius, (_setVoltageV - 94f) / 28f,
                "V_CV", $"{_setVoltageV:0}V",
                MathF.Abs(_setVoltageV - _targetVoltageV) <= voltTol ? MinigameRenderHelpers.NominalGreen : MinigameRenderHelpers.CyanTelemetry,
                ActiveDialIndex == 1);

            MinigameRenderHelpers.DrawRotaryDial(sb, _dialCenters[2], dialRadius, (_filterCapacitanceMf - 6f) / 20f,
                T("rte.ui.bat_chg.filter", "FILTER"), $"{_filterCapacitanceMf:0}mF",
                rippleOk ? MinigameRenderHelpers.NominalGreen : MinigameRenderHelpers.AmberAlert,
                ActiveDialIndex == 2);

            bool ready = IsChargerCalibrated();
            MinigameRenderHelpers.DrawActionButton(
                sb, enableBtn,
                ready ? T("rte.ui.bat_chg.enable_ok", "ENABLE CHARGE [OK]") : T("rte.ui.bat_chg.enable", "ENABLE CHARGE"),
                mousePos,
                ready ? MinigameRenderHelpers.NominalGreen : MinigameRenderHelpers.AmberAlert);
        }

        private void UpdateLayout(
            Rectangle canvas,
            out Rectangle scopeRect,
            out float dialRadius,
            out Rectangle enableBtn)
        {
            scopeRect = new Rectangle(canvas.X + Si(6), canvas.Y + Si(5), canvas.Width - Si(12), Si(56));

            dialRadius = S(18f);
            float dialY = scopeRect.Bottom + S(36f);
            float spacing = canvas.Width / 3f;
            _dialCenters[0] = new Vector2(canvas.X + spacing * 0.5f, dialY);
            _dialCenters[1] = new Vector2(canvas.X + spacing * 1.5f, dialY);
            _dialCenters[2] = new Vector2(canvas.X + spacing * 2.5f, dialY);

            enableBtn = new Rectangle(canvas.X + Si(20), canvas.Bottom - Si(25), canvas.Width - Si(40), Si(20));
        }
    }
}
#endif
