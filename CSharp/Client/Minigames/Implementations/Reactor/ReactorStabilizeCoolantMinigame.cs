#if CLIENT
using System;
using System.Linq;
using Barotrauma;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using RepairTasksEvolved.Client.UI;

namespace RepairTasksEvolved.Client.Minigames.Implementations.Reactor
{
    public sealed class ReactorStabilizeCoolantMinigame : RepairMinigameBase
    {
        private int _leakingLoop;
        private readonly bool[] _loopIsolated = new bool[3];
        private bool _makeupPumpOn;
        private float _primaryPressureMpa;
        private float _coreTempC;

        protected override void OnInitialize()
        {
            _leakingLoop = Rng.Next(0, 3);
            Array.Clear(_loopIsolated, 0, 3);
            _makeupPumpOn = false;
            _primaryPressureMpa = 12.2f;
            _coreTempC = 435f;

            UpdateStatusReadout();
        }

        private bool IsOnlyLeakIsolated =>
            _loopIsolated[_leakingLoop] &&
            Enumerable.Range(0, 3).All(idx => idx == _leakingLoop || !_loopIsolated[idx]);

        private bool IsPressureNominal =>
            _primaryPressureMpa >= 15.0f && _primaryPressureMpa <= 16.2f;

        public override void Update(float deltaTime, Rectangle canvasRect, Vector2 mousePos)
        {
            bool leakIsolated = _loopIsolated[_leakingLoop];
            int openLoops = _loopIsolated.Count(iso => !iso);

            float leakLoss = leakIsolated ? 0f : 0.75f;
            float makeupGain = _makeupPumpOn ? MathHelper.Lerp(0.85f, 1.15f, Context.EffectiveSkillFactor) : 0f;
            _primaryPressureMpa = Math.Clamp(_primaryPressureMpa + (makeupGain - leakLoss) * deltaTime, 6.0f, 18.5f);

            float coolingCapacity = openLoops >= 2 ? 12.0f : 3.5f;
            float decayHeat = 9.5f;
            _coreTempC = Math.Clamp(_coreTempC + (decayHeat - coolingCapacity) * deltaTime, 310f, 600f);

            if (_primaryPressureMpa < 9.0f || _primaryPressureMpa > 17.5f || _coreTempC > 540f)
            {
                CompleteFailure();
                return;
            }

            UpdateStatusReadout();
        }

        public override void OnMouseDown(MinigameMouseButton button, Vector2 mousePos, Rectangle canvasRect)
        {
            if (button != MinigameMouseButton.Left) return;

            GetLayout(canvasRect, out Rectangle[] loopBtns, out Rectangle makeupBtn, out Rectangle verifyBtn);

            for (int i = 0; i < 3; i++)
            {
                if (loopBtns[i].Contains(mousePos))
                {
                    _loopIsolated[i] = !_loopIsolated[i];
                    Context.Audio.PlaySwitchToggle();
                    return;
                }
            }

            if (makeupBtn.Contains(mousePos))
            {
                _makeupPumpOn = !_makeupPumpOn;
                Context.Audio.PlayLiquidOrAir();
                return;
            }

            if (verifyBtn.Contains(mousePos))
            {
                OnConfirmShortcut();
            }
        }

        protected override void OnConfirmShortcut()
        {
            if (IsOnlyLeakIsolated && IsPressureNominal && _coreTempC < 500f)
                CompleteSuccess();
            else
                CompleteFailure();
        }

        private void UpdateStatusReadout()
        {
            StatusReadout = $"P:{_primaryPressureMpa:0.0}MPa | T:{_coreTempC:0}°C";
        }

        public override void Draw(SpriteBatch sb, Rectangle canvasRect, Vector2 mousePos)
        {
            GetLayout(canvasRect, out Rectangle[] loopBtns, out Rectangle makeupBtn, out Rectangle verifyBtn);

            var pBar = new Rectangle(canvasRect.X + Si(10), canvasRect.Y + Si(6), canvasRect.Width - Si(20), Si(18));
            bool pOk = IsPressureNominal;
            MinigameRenderHelpers.DrawLinearGauge(sb, pBar, (_primaryPressureMpa - 8f) / 10f,
                (15.0f - 8f) / 10f, (16.2f - 8f) / 10f,
                pOk ? MinigameRenderHelpers.NominalGreen : MinigameRenderHelpers.AmberAlert, vertical: false);
            MinigameRenderHelpers.DrawCenteredText(sb, Tf("rte.ui.rx_cool.press", "PRIMARY PRESS: {0:0.0} MPa (15.0-16.2)", _primaryPressureMpa), pBar.Center.ToVector2(), MinigameRenderHelpers.TextPrimary, 0.63f * Scale);

            var tBar = new Rectangle(canvasRect.X + Si(10), canvasRect.Y + Si(28), canvasRect.Width - Si(20), Si(16));
            MinigameRenderHelpers.DrawLinearGauge(sb, tBar, (_coreTempC - 300f) / 250f, 0f, (500f - 300f) / 250f,
                _coreTempC > 490f ? MinigameRenderHelpers.CriticalRed : MinigameRenderHelpers.CyanTelemetry, vertical: false);
            MinigameRenderHelpers.DrawCenteredText(sb, Tf("rte.ui.rx_cool.temp", "CORE TEMP: {0:0}°C (LIMIT <540°C)", _coreTempC), tBar.Center.ToVector2(), MinigameRenderHelpers.TextPrimary, 0.62f * Scale);

            string[] names = { "LOOP A", "LOOP B", "LOOP C" };
            for (int i = 0; i < 3; i++)
            {
                bool isLeaking = i == _leakingLoop;
                bool iso = _loopIsolated[i];
                string flowTxt = iso ? T("rte.ui.rx_cool.iso", "ISOLATED") : (isLeaking ? T("rte.ui.rx_cool.leak", "LEAKING!") : T("rte.ui.rx_cool.nom", "NOMINAL"));
                Color col = iso ? MinigameRenderHelpers.AmberAlert
                    : (isLeaking ? MinigameRenderHelpers.CriticalRed : MinigameRenderHelpers.NominalGreen);

                MinigameRenderHelpers.DrawActionButton(sb, loopBtns[i], $"{names[i]}\n{flowTxt}", mousePos, col);
            }

            MinigameRenderHelpers.DrawActionButton(
                sb, makeupBtn,
                _makeupPumpOn ? T("rte.ui.rx_cool.makeup_on", "MAKEUP PUMP: ON") : T("rte.ui.rx_cool.makeup_off", "MAKEUP PUMP: OFF"),
                mousePos,
                _makeupPumpOn ? MinigameRenderHelpers.CyanTelemetry : MinigameRenderHelpers.BorderHighlight);

            bool ready = IsOnlyLeakIsolated && pOk && _coreTempC < 500f;
            MinigameRenderHelpers.DrawActionButton(
                sb, verifyBtn,
                ready ? T("rte.ui.rx_cool.verify_ok", "STABILIZE LOOP [OK]") : T("rte.ui.rx_cool.verify", "STABILIZE LOOP"),
                mousePos,
                ready ? MinigameRenderHelpers.NominalGreen : MinigameRenderHelpers.AmberAlert);
        }

        private void GetLayout(Rectangle canvas, out Rectangle[] loopBtns, out Rectangle makeupBtn, out Rectangle verifyBtn)
        {
            loopBtns = new Rectangle[3];
            int gap = Si(5);
            int w = (canvas.Width - gap * 4) / 3;
            for (int i = 0; i < 3; i++)
            {
                loopBtns[i] = new Rectangle(canvas.X + gap + i * (w + gap), canvas.Y + Si(52), w, Si(36));
            }

            makeupBtn = new Rectangle(canvas.X + Si(12), canvas.Bottom - Si(48), canvas.Width - Si(24), Si(20));
            verifyBtn = new Rectangle(canvas.X + Si(12), canvas.Bottom - Si(24), canvas.Width - Si(24), Si(20));
        }
    }
}
#endif