#if CLIENT
using System;
using Barotrauma;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using RepairTasksEvolved.Client.UI;

namespace RepairTasksEvolved.Client.Minigames.Implementations.OxygenGenerator
{
    public sealed class O2CleanFiltersMinigame : RepairMinigameBase
    {
        private bool _isolated;
        private bool _vacuumPumpOn;
        private bool _heaterOn;

        private float _bedPressureBar;
        private float _bedTempC;
        private float _co2SaturationPct;

        protected override void OnInitialize()
        {
            _isolated = false;
            _vacuumPumpOn = false;
            _heaterOn = false;

            _bedPressureBar = 1.00f;
            _bedTempC = 35.0f;
            _co2SaturationPct = 100.0f;

            UpdateStatusReadout();
        }

        public override void Update(float deltaTime, Rectangle canvasRect, Vector2 mousePos)
        {
            if (_vacuumPumpOn)
            {
                if (!_isolated)
                {
                    CompleteFailure();
                    return;
                }
                if (_bedPressureBar > 0.055f)
                {
                    Context.Audio.PlayLiquidOrAir();
                }
                _bedPressureBar = Math.Max(0.05f, _bedPressureBar - 0.35f * deltaTime);
            }
            else if (!_isolated)
            {
                _bedPressureBar = Math.Min(1.00f, _bedPressureBar + 0.50f * deltaTime);
            }

            if (_heaterOn)
            {
                float heatRate = MathHelper.Lerp(42f, 32f, Context.EffectiveSkillFactor);
                _bedTempC += heatRate * deltaTime;
                Context.Audio.PlayWeldPulse();

                if (_bedTempC > 255f)
                {
                    CompleteFailure();
                    return;
                }
            }
            else if (_bedTempC > 35f)
            {
                float coolRate = MathHelper.Lerp(26f, 36f, Context.EffectiveSkillFactor);
                _bedTempC = Math.Max(35f, _bedTempC - coolRate * deltaTime);
            }

            if (_isolated && _bedPressureBar <= 0.20f && _bedTempC >= 175f && _bedTempC <= 235f && _co2SaturationPct > 0f)
            {
                float regenRate = MathHelper.Lerp(28f, 42f, Context.EffectiveSkillFactor);
                _co2SaturationPct = Math.Max(0f, _co2SaturationPct - regenRate * deltaTime);
            }

            UpdateStatusReadout();
        }

        public override void OnMouseDown(MinigameMouseButton button, Vector2 mousePos, Rectangle canvasRect)
        {
            if (button != MinigameMouseButton.Left) return;

            GetLayout(canvasRect, out Rectangle isoBtn, out Rectangle vacBtn, out Rectangle heatBtn, out Rectangle finishBtn);

            if (isoBtn.Contains(mousePos))
            {
                if (_isolated && _bedTempC > 75f)
                {
                    CompleteFailure();
                    return;
                }
                _isolated = !_isolated;
                if (!_isolated)
                {
                    _vacuumPumpOn = false;
                    _heaterOn = false;
                }
                Context.Audio.PlaySwitchToggle();
                return;
            }

            if (vacBtn.Contains(mousePos))
            {
                if (!_isolated)
                {
                    CompleteFailure();
                    return;
                }
                _vacuumPumpOn = !_vacuumPumpOn;
                Context.Audio.PlaySwitchToggle();
                return;
            }

            if (heatBtn.Contains(mousePos))
            {
                if (!_isolated)
                {
                    CompleteFailure();
                    return;
                }
                _heaterOn = !_heaterOn;
                Context.Audio.PlaySwitchToggle();
                return;
            }

            if (finishBtn.Contains(mousePos))
            {
                OnConfirmShortcut();
            }
        }

        protected override void OnConfirmShortcut()
        {
            if (_co2SaturationPct <= 5f && !_isolated && _bedTempC <= 65f)
                CompleteSuccess();
            else
                CompleteFailure();
        }

        private void UpdateStatusReadout()
        {
            StatusReadout = $"CO2:{_co2SaturationPct:0}% | {_bedTempC:0}°C | {_bedPressureBar:0.00}b";
        }

        public override void Draw(SpriteBatch sb, Rectangle canvasRect, Vector2 mousePos)
        {
            GetLayout(canvasRect, out Rectangle isoBtn, out Rectangle vacBtn, out Rectangle heatBtn, out Rectangle finishBtn);

            var co2Bar = new Rectangle(canvasRect.X + Si(10), canvasRect.Y + Si(6), canvasRect.Width - Si(20), Si(18));
            bool clean = _co2SaturationPct <= 5f;
            MinigameRenderHelpers.DrawLinearGauge(sb, co2Bar, _co2SaturationPct / 100f, 0f, 0.05f,
                clean ? MinigameRenderHelpers.NominalGreen : MinigameRenderHelpers.AmberAlert, vertical: false);
            MinigameRenderHelpers.DrawCenteredText(sb, Tf("rte.ui.o2_flt.co2", "CO2 ZEOLITE SATURATION: {0:0}%", _co2SaturationPct), co2Bar.Center.ToVector2(), MinigameRenderHelpers.TextPrimary, 0.64f * Scale);

            var tempBar = new Rectangle(canvasRect.X + Si(10), canvasRect.Y + Si(29), canvasRect.Width - Si(20), Si(18));
            Color tCol = _bedTempC > 235f ? MinigameRenderHelpers.CriticalRed
                : (_bedTempC >= 175f ? MinigameRenderHelpers.NominalGreen : MinigameRenderHelpers.CyanTelemetry);
            MinigameRenderHelpers.DrawLinearGauge(sb, tempBar, (_bedTempC - 35f) / 225f, (175f - 35f) / 225f, (235f - 35f) / 225f, tCol, vertical: false);
            MinigameRenderHelpers.DrawCenteredText(sb, Tf("rte.ui.o2_flt.temp", "BED TEMP: {0:0}°C (180-230°C)", _bedTempC), tempBar.Center.ToVector2(), MinigameRenderHelpers.TextPrimary, 0.64f * Scale);

            MinigameRenderHelpers.DrawLeftText(sb,
                Tf("rte.ui.o2_flt.press", "CHAMBER PRESS: {0:0.00} bar (VAC < 0.20 bar)", _bedPressureBar),
                new Vector2(canvasRect.X + S(10), canvasRect.Y + S(52)),
                _bedPressureBar <= 0.20f ? MinigameRenderHelpers.NominalGreen : MinigameRenderHelpers.TextMuted,
                0.62f * Scale);

            MinigameRenderHelpers.DrawActionButton(sb, isoBtn,
                _isolated ? T("rte.ui.o2_flt.iso_on", "1. BED VALVE: ISOLATED") : T("rte.ui.o2_flt.iso_off", "1. BED VALVE: OPEN"),
                mousePos,
                _isolated ? MinigameRenderHelpers.NominalGreen : MinigameRenderHelpers.AmberAlert);

            MinigameRenderHelpers.DrawActionButton(sb, vacBtn,
                _vacuumPumpOn ? T("rte.ui.o2_flt.vac_on", "VACUUM: ON") : T("rte.ui.o2_flt.vac_off", "VACUUM: OFF"),
                mousePos,
                _vacuumPumpOn ? MinigameRenderHelpers.CyanTelemetry : MinigameRenderHelpers.BorderHighlight);

            MinigameRenderHelpers.DrawActionButton(sb, heatBtn,
                _heaterOn ? T("rte.ui.o2_flt.heat_on", "HEATER: ON") : T("rte.ui.o2_flt.heat_off", "HEATER: OFF"),
                mousePos,
                _heaterOn ? MinigameRenderHelpers.CriticalRed : MinigameRenderHelpers.BorderHighlight);

            bool ready = clean && !_isolated && _bedTempC <= 65f;
            MinigameRenderHelpers.DrawActionButton(sb, finishBtn,
                ready ? T("rte.ui.o2_flt.done_ok", "RESTORE O2 FLOW [OK]") : T("rte.ui.o2_flt.done_wait", "COOL (<65°C) & OPEN"),
                mousePos,
                ready ? MinigameRenderHelpers.NominalGreen : MinigameRenderHelpers.AmberAlert);
        }

        private void GetLayout(Rectangle canvas, out Rectangle isoBtn, out Rectangle vacBtn, out Rectangle heatBtn, out Rectangle finishBtn)
        {
            isoBtn = new Rectangle(canvas.X + Si(10), canvas.Y + Si(68), canvas.Width - Si(20), Si(21));

            int gap = Si(5);
            int halfW = (canvas.Width - Si(20) - gap) / 2;
            vacBtn = new Rectangle(canvas.X + Si(10), canvas.Y + Si(94), halfW, Si(22));
            heatBtn = new Rectangle(canvas.Right - Si(10) - halfW, canvas.Y + Si(94), halfW, Si(22));

            finishBtn = new Rectangle(canvas.X + Si(10), canvas.Bottom - Si(25), canvas.Width - Si(20), Si(20));
        }
    }
}
#endif