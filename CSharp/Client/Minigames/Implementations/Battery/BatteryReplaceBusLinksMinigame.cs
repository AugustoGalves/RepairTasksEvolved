#if CLIENT
using System;
using Barotrauma;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using RepairTasksEvolved.Client.UI;

namespace RepairTasksEvolved.Client.Minigames.Implementations.Battery
{
    public sealed class BatteryReplaceBusLinksMinigame : RepairMinigameBase
    {
        private const float BankVoltageV = 96.0f;

        private bool _isolatorClosed;
        private bool _preChargeClosed;
        private bool _mainContactorClosed;
        private float _busVoltageV;

        private readonly int[] _linkState = { 0, 0 };
        private readonly Rectangle[] _linkBtns = new Rectangle[2];

        protected override void OnInitialize()
        {
            _isolatorClosed = true;
            _preChargeClosed = false;
            _mainContactorClosed = false;
            _busVoltageV = 0f;
            _linkState[0] = 0;
            _linkState[1] = 0;

            UpdateStatusReadout();
        }

        public override void Update(float deltaTime, Rectangle canvasRect, Vector2 mousePos)
        {
            bool linksReady = _linkState[0] == 2 && _linkState[1] == 2;

            if (_isolatorClosed && linksReady && _preChargeClosed)
            {
                if (_busVoltageV < BankVoltageV)
                {
                    float chargeRate = MathHelper.Lerp(28f, 40f, Context.EffectiveSkillFactor);
                    _busVoltageV = Math.Min(BankVoltageV, _busVoltageV + chargeRate * deltaTime);
                    Context.Audio.PlayLiquidOrAir();
                    UpdateStatusReadout();
                }
            }
            else if (!_mainContactorClosed && _busVoltageV > 0f)
            {
                _busVoltageV = Math.Max(0f, _busVoltageV - 6.0f * deltaTime);
                UpdateStatusReadout();
            }
        }

        public override void OnMouseDown(MinigameMouseButton button, Vector2 mousePos, Rectangle canvasRect)
        {
            if (button != MinigameMouseButton.Left) return;

            UpdateLayout(canvasRect, out Rectangle isoBtn, out Rectangle preBtn, out Rectangle mainBtn);

            if (isoBtn.Contains(mousePos))
            {
                if (_mainContactorClosed)
                {
                    CompleteFailure();
                    return;
                }
                _isolatorClosed = !_isolatorClosed;
                if (!_isolatorClosed) _preChargeClosed = false;
                Context.Audio.PlaySwitchToggle();
                return;
            }

            for (int i = 0; i < 2; i++)
            {
                if (_linkBtns[i].Contains(mousePos))
                {
                    if (_isolatorClosed)
                    {
                        CompleteFailure();
                        return;
                    }

                    if (_linkState[i] == 0)
                    {
                        _linkState[i] = 1;
                        Context.Audio.PlayTorqueClick();
                    }
                    else if (_linkState[i] == 1)
                    {
                        _linkState[i] = 2;
                        Context.Audio.PlayWireSnap();
                    }
                    return;
                }
            }

            if (preBtn.Contains(mousePos))
            {
                if (!_isolatorClosed || _linkState[0] != 2 || _linkState[1] != 2)
                {
                    CompleteFailure();
                    return;
                }
                _preChargeClosed = !_preChargeClosed;
                Context.Audio.PlaySwitchToggle();
                return;
            }

            if (mainBtn.Contains(mousePos))
            {
                OnConfirmShortcut();
            }
        }

        protected override void OnConfirmShortcut()
        {
            if (!_isolatorClosed || _linkState[0] != 2 || _linkState[1] != 2 || _busVoltageV < BankVoltageV * 0.91f)
            {
                CompleteFailure();
                return;
            }

            _mainContactorClosed = true;
            _preChargeClosed = false;
            CompleteSuccess();
        }

        private void UpdateStatusReadout()
        {
            StatusReadout = Tf("rte.ui.bat_bus.status", "DC BUS: {0:0.0}V / {1:0}V", _busVoltageV, BankVoltageV);
        }

        public override void Draw(SpriteBatch sb, Rectangle canvasRect, Vector2 mousePos)
        {
            UpdateLayout(canvasRect, out Rectangle isoBtn, out Rectangle preBtn, out Rectangle mainBtn);

            MinigameRenderHelpers.DrawActionButton(
                sb, isoBtn,
                _isolatorClosed ? T("rte.ui.bat_bus.iso_closed", "1. ISOLATOR: CLOSED (LIVE)") : T("rte.ui.bat_bus.iso_open", "1. ISOLATOR: OPEN (SAFE)"),
                mousePos,
                _isolatorClosed ? MinigameRenderHelpers.CriticalRed : MinigameRenderHelpers.NominalGreen);

            string[] poles = { T("rte.ui.bat_bus.bus_pos", "BUS +"), T("rte.ui.bat_bus.bus_neg", "BUS -") };
            for (int i = 0; i < 2; i++)
            {
                string stateTxt = _linkState[i] switch
                {
                    0 => Tf("rte.ui.bat_bus.corroded", "{0}: CORRODED", poles[i]),
                    1 => Tf("rte.ui.bat_bus.install", "{0}: INSTALL NEW", poles[i]),
                    _ => Tf("rte.ui.bat_bus.clean", "{0}: CLEAN COPPER", poles[i])
                };
                Color col = _linkState[i] switch
                {
                    0 => MinigameRenderHelpers.CriticalRed,
                    1 => MinigameRenderHelpers.AmberAlert,
                    _ => MinigameRenderHelpers.NominalGreen
                };
                MinigameRenderHelpers.DrawActionButton(sb, _linkBtns[i], stateTxt, mousePos, col, enabled: _linkState[i] < 2);
            }

            var vGauge = new Rectangle(canvasRect.X + Si(10), canvasRect.Y + Si(68), canvasRect.Width - Si(20), Si(22));
            bool preChargedOk = _busVoltageV >= BankVoltageV * 0.91f;
            MinigameRenderHelpers.DrawLinearGauge(
                sb, vGauge,
                _busVoltageV / BankVoltageV,
                0.91f, 1.0f,
                preChargedOk ? MinigameRenderHelpers.NominalGreen : MinigameRenderHelpers.CyanTelemetry,
                vertical: false);

            MinigameRenderHelpers.DrawCenteredText(
                sb,
                Tf("rte.ui.bat_bus.voltage", "BUS VOLTAGE: {0:0.0}V (MIN 88V)", _busVoltageV),
                vGauge.Center.ToVector2(),
                MinigameRenderHelpers.TextPrimary,
                0.66f * Scale);

            MinigameRenderHelpers.DrawActionButton(
                sb, preBtn,
                _preChargeClosed ? T("rte.ui.bat_bus.pre_on", "3. PRE-CHARGE: ACTIVE") : T("rte.ui.bat_bus.pre_off", "3. CLOSE PRE-CHARGE"),
                mousePos,
                _preChargeClosed ? MinigameRenderHelpers.CyanTelemetry : MinigameRenderHelpers.AmberAlert);

            MinigameRenderHelpers.DrawActionButton(
                sb, mainBtn,
                preChargedOk ? T("rte.ui.bat_bus.main_ok", "4. MAIN CONTACTOR [OK]") : T("rte.ui.bat_bus.main", "4. MAIN CONTACTOR"),
                mousePos,
                preChargedOk ? MinigameRenderHelpers.NominalGreen : MinigameRenderHelpers.BorderHighlight);
        }

        private void UpdateLayout(Rectangle canvas, out Rectangle isoBtn, out Rectangle preBtn, out Rectangle mainBtn)
        {
            isoBtn = new Rectangle(canvas.X + Si(10), canvas.Y + Si(6), canvas.Width - Si(20), Si(21));

            int gap = Si(5);
            int halfW = (canvas.Width - Si(20) - gap) / 2;
            _linkBtns[0] = new Rectangle(canvas.X + Si(10), canvas.Y + Si(33), halfW, Si(26));
            _linkBtns[1] = new Rectangle(canvas.Right - Si(10) - halfW, canvas.Y + Si(33), halfW, Si(26));

            preBtn = new Rectangle(canvas.X + Si(10), canvas.Bottom - Si(50), canvas.Width - Si(20), Si(20));
            mainBtn = new Rectangle(canvas.X + Si(10), canvas.Bottom - Si(25), canvas.Width - Si(20), Si(20));
        }
    }
}
#endif
