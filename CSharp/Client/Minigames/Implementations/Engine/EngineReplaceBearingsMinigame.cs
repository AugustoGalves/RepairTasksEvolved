#if CLIENT
using System;
using Barotrauma;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using RepairTasksEvolved.Client.UI;

namespace RepairTasksEvolved.Client.Minigames.Implementations.Engine
{
    public sealed class EngineReplaceBearingsMinigame : RepairMinigameBase
    {
        private const float ShaftDiameterMm = 50.00f;
        private const float ColdBoreDiameterMm = 49.94f;
        private const float AmbientTempC = 25f;
        private const float TemperingLimitC = 140f;
        private const float ExpansionPerDegreeMm = 0.0010f;

        private int _pullerClicksDone;
        private int _pullerClicksRequired;
        private bool _oldBearingRemoved;
        private bool _heaterActive;
        private float _bearingTempC;

        protected override void OnInitialize()
        {
            _pullerClicksRequired = Rng.Next(3, 5);
            _pullerClicksDone = 0;
            _oldBearingRemoved = false;
            _heaterActive = false;
            _bearingTempC = AmbientTempC;

            UpdateStatusReadout();
        }

        private float CurrentBoreMm => ColdBoreDiameterMm + (_bearingTempC - AmbientTempC) * ExpansionPerDegreeMm;

        public override void Update(float deltaTime, Rectangle canvasRect, Vector2 mousePos)
        {
            if (_oldBearingRemoved)
            {
                if (_heaterActive)
                {
                    float heatRate = MathHelper.Lerp(26f, 19f, Context.EffectiveSkillFactor);
                    _bearingTempC += heatRate * deltaTime;
                    Context.Audio.PlayWeldPulse();

                    if (_bearingTempC > TemperingLimitC)
                    {
                        CompleteFailure();
                        return;
                    }
                }
                else if (_bearingTempC > AmbientTempC)
                {
                    float coolRate = MathHelper.Lerp(10f, 6f, Context.EffectiveSkillFactor);
                    _bearingTempC = Math.Max(AmbientTempC, _bearingTempC - coolRate * deltaTime);
                }
            }

            UpdateStatusReadout();
        }

        public override void OnMouseDown(MinigameMouseButton button, Vector2 mousePos, Rectangle canvasRect)
        {
            if (button != MinigameMouseButton.Left) return;

            GetLayout(canvasRect, out Rectangle actionBtn1, out Rectangle actionBtn2);

            if (!_oldBearingRemoved)
            {
                if (actionBtn1.Contains(mousePos))
                {
                    _pullerClicksDone++;
                    Context.Audio.PlayTorqueClick();
                    if (_pullerClicksDone >= _pullerClicksRequired)
                    {
                        _oldBearingRemoved = true;
                        Context.Audio.PlayBeepSuccess();
                    }
                }
                return;
            }

            if (actionBtn1.Contains(mousePos))
            {
                _heaterActive = !_heaterActive;
                Context.Audio.PlaySwitchToggle();
                return;
            }

            if (actionBtn2.Contains(mousePos))
            {
                if (CurrentBoreMm >= ShaftDiameterMm + 0.005f && _bearingTempC <= TemperingLimitC)
                    CompleteSuccess();
                else
                    CompleteFailure();
            }
        }

        private void UpdateStatusReadout()
        {
            StatusReadout = !_oldBearingRemoved
                ? Tf("rte.ui.eng_brg.status_pull", "PULLER: {0}/{1}", _pullerClicksDone, _pullerClicksRequired)
                : Tf("rte.ui.eng_brg.status_bore", "BORE:{0:0.00}mm | {1:0}°C", CurrentBoreMm, _bearingTempC);
        }

        public override void Draw(SpriteBatch sb, Rectangle canvasRect, Vector2 mousePos)
        {
            GetLayout(canvasRect, out Rectangle actionBtn1, out Rectangle actionBtn2);

            var specRect = new Rectangle(canvasRect.X + Si(8), canvasRect.Y + Si(6), canvasRect.Width - Si(16), Si(54));
            MinigameRenderHelpers.DrawPanelBox(sb, specRect, MinigameRenderHelpers.ChassisHeader, MinigameRenderHelpers.BorderSteel, 1);

            MinigameRenderHelpers.DrawLeftText(sb, Tf("rte.ui.eng_brg.shaft", "STEEL SHAFT: Ø {0:0.00} mm", ShaftDiameterMm),
                new Vector2(specRect.X + S(8), specRect.Y + S(6)), MinigameRenderHelpers.CyanTelemetry, 0.72f * Scale);

            bool hasClearance = CurrentBoreMm >= ShaftDiameterMm + 0.005f;
            Color boreCol = !_oldBearingRemoved
                ? MinigameRenderHelpers.AmberAlert
                : (hasClearance ? MinigameRenderHelpers.NominalGreen : MinigameRenderHelpers.CriticalRed);

            string boreText = !_oldBearingRemoved
                ? T("rte.ui.eng_brg.seized", "OLD BEARING SEIZED")
                : Tf("rte.ui.eng_brg.new_bore", "NEW BORE:   Ø {0:0.00} mm", CurrentBoreMm);

            MinigameRenderHelpers.DrawLeftText(sb, boreText,
                new Vector2(specRect.X + S(8), specRect.Y + S(23)), boreCol, 0.72f * Scale);

            MinigameRenderHelpers.DrawLeftText(sb, Tf("rte.ui.eng_brg.limit", "STEEL LIMIT: MAX {0:0}°C", TemperingLimitC),
                new Vector2(specRect.X + S(8), specRect.Y + S(39)), MinigameRenderHelpers.TextMuted, 0.65f * Scale);

            var tempGauge = new Rectangle(canvasRect.X + Si(8), canvasRect.Y + Si(68), canvasRect.Width - Si(16), Si(20));
            float normTemp = Math.Clamp((_bearingTempC - AmbientTempC) / (150f - AmbientTempC), 0f, 1f);
            float safeMinNorm = (90f - AmbientTempC) / (150f - AmbientTempC);
            float safeMaxNorm = (140f - AmbientTempC) / (150f - AmbientTempC);

            Color gaugeCol = _bearingTempC > 130f
                ? MinigameRenderHelpers.CriticalRed
                : (hasClearance ? MinigameRenderHelpers.NominalGreen : MinigameRenderHelpers.AmberAlert);

            MinigameRenderHelpers.DrawLinearGauge(sb, tempGauge, normTemp, safeMinNorm, safeMaxNorm, gaugeCol, vertical: false);
            MinigameRenderHelpers.DrawCenteredText(sb, Tf("rte.ui.eng_brg.temp", "INDUCTOR TEMP: {0:0}°C", _bearingTempC), tempGauge.Center.ToVector2(), MinigameRenderHelpers.TextPrimary, 0.68f * Scale);

            if (!_oldBearingRemoved)
            {
                MinigameRenderHelpers.DrawActionButton(
                    sb, actionBtn1,
                    Tf("rte.ui.eng_brg.puller_btn", "TURN PULLER ({0}/{1})", _pullerClicksDone, _pullerClicksRequired),
                    mousePos, MinigameRenderHelpers.AmberAlert);

                MinigameRenderHelpers.DrawActionButton(
                    sb, actionBtn2, T("rte.ui.eng_brg.mount_locked", "MOUNT ON SHAFT (LOCKED)"), mousePos, MinigameRenderHelpers.BorderSteel, enabled: false);
            }
            else
            {
                MinigameRenderHelpers.DrawActionButton(
                    sb, actionBtn1,
                    _heaterActive ? T("rte.ui.eng_brg.heater_on", "HEATER: ON [TURN OFF]") : T("rte.ui.eng_brg.heater_off", "HEATER: OFF [HEAT]"),
                    mousePos,
                    _heaterActive ? MinigameRenderHelpers.CriticalRed : MinigameRenderHelpers.CyanTelemetry);

                MinigameRenderHelpers.DrawActionButton(
                    sb, actionBtn2,
                    hasClearance ? T("rte.ui.eng_brg.slide_ok", "SLIDE ON SHAFT [FIT OK]") : T("rte.ui.eng_brg.slide_tight", "SLIDE ON SHAFT [TIGHT]"),
                    mousePos,
                    hasClearance ? MinigameRenderHelpers.NominalGreen : MinigameRenderHelpers.AmberAlert);
            }
        }

        private void GetLayout(Rectangle canvas, out Rectangle actionBtn1, out Rectangle actionBtn2)
        {
            actionBtn1 = new Rectangle(canvas.X + Si(12), canvas.Bottom - Si(52), canvas.Width - Si(24), Si(21));
            actionBtn2 = new Rectangle(canvas.X + Si(12), canvas.Bottom - Si(26), canvas.Width - Si(24), Si(21));
        }
    }
}
#endif