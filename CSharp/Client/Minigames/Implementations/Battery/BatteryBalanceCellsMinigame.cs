#if CLIENT
using System;
using System.Linq;
using Barotrauma;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using RepairTasksEvolved.Client.UI;

namespace RepairTasksEvolved.Client.Minigames.Implementations.Battery
{
    public sealed class BatteryBalanceCellsMinigame : RepairMinigameBase
    {
        private const float NominalVolts = 24.00f;
        private const float MinSafeVolts = 22.80f;
        private const float MaxSafeVolts = 25.20f;
        private const float ThermalTripC = 55.0f;

        private readonly float[] _cellVolts = new float[4];
        private readonly int[] _cellMode = new int[4];
        private readonly Rectangle[] _bleedBtns = new Rectangle[4];
        private readonly Rectangle[] _chgBtns = new Rectangle[4];
        private float _packTempC;

        protected override void OnInitialize()
        {
            float[] offsets = { -0.65f, +0.72f, -0.48f, +0.58f };
            var shuffled = offsets.OrderBy(_ => Rng.Next()).ToArray();

            for (int i = 0; i < 4; i++)
            {
                _cellVolts[i] = NominalVolts + shuffled[i];
                _cellMode[i] = 0;
            }

            _packTempC = 32.0f;
            UpdateStatusReadout();
        }

        private float MaxSpreadVolts => _cellVolts.Max() - _cellVolts.Min();

        private bool AreAllCellsBalanced()
        {
            float tol = MathHelper.Lerp(0.05f, 0.08f, Context.EffectiveSkillFactor);
            return _cellVolts.All(v => MathF.Abs(v - NominalVolts) <= tol);
        }

        public override void Update(float deltaTime, Rectangle canvasRect, Vector2 mousePos)
        {
            int activeChannels = 0;
            float rate = MathHelper.Lerp(0.22f, 0.30f, Context.EffectiveSkillFactor);

            for (int i = 0; i < 4; i++)
            {
                if (_cellMode[i] != 0)
                {
                    activeChannels++;
                    _cellVolts[i] += _cellMode[i] * rate * deltaTime;

                    if (_cellVolts[i] < MinSafeVolts || _cellVolts[i] > MaxSafeVolts)
                    {
                        CompleteFailure();
                        return;
                    }
                }
            }

            if (activeChannels > 0)
            {
                float heatGain = (1.6f + activeChannels * 1.15f) * (1f - 0.30f * Context.EffectiveSkillFactor);
                _packTempC += heatGain * deltaTime;
                UpdateStatusReadout();
            }
            else if (_packTempC > 28.0f)
            {
                _packTempC = Math.Max(28.0f, _packTempC - 3.5f * deltaTime);
                UpdateStatusReadout();
            }

            if (_packTempC >= ThermalTripC)
            {
                CompleteFailure();
            }
        }

        public override void OnMouseDown(MinigameMouseButton button, Vector2 mousePos, Rectangle canvasRect)
        {
            if (button != MinigameMouseButton.Left) return;

            UpdateLayout(canvasRect, out Rectangle lockBtn);

            for (int i = 0; i < 4; i++)
            {
                if (_bleedBtns[i].Contains(mousePos))
                {
                    _cellMode[i] = (_cellMode[i] == -1) ? 0 : -1;
                    Context.Audio.PlaySwitchToggle();
                    return;
                }

                if (_chgBtns[i].Contains(mousePos))
                {
                    _cellMode[i] = (_cellMode[i] == 1) ? 0 : 1;
                    Context.Audio.PlaySwitchToggle();
                    return;
                }
            }

            if (lockBtn.Contains(mousePos))
            {
                OnConfirmShortcut();
            }
        }

        protected override void OnConfirmShortcut()
        {
            if (AreAllCellsBalanced())
                CompleteSuccess();
            else
                CompleteFailure();
        }

        private void UpdateStatusReadout()
        {
            StatusReadout = Tf("rte.ui.bat_cells.status", "ΔV:{0:0.00}V | TEMP:{1:0.0}°C", MaxSpreadVolts, _packTempC);
        }

        public override void Draw(SpriteBatch sb, Rectangle canvasRect, Vector2 mousePos)
        {
            UpdateLayout(canvasRect, out Rectangle lockBtn);

            float tol = MathHelper.Lerp(0.05f, 0.08f, Context.EffectiveSkillFactor);

            Color tempCol = _packTempC > 48f ? MinigameRenderHelpers.CriticalRed : MinigameRenderHelpers.CyanTelemetry;
            MinigameRenderHelpers.DrawLeftText(sb, Tf("rte.ui.bat_cells.target", "TARGET: 24.00V (±{0:0.00}V)", tol),
                new Vector2(canvasRect.X + S(6), canvasRect.Y + S(4)), MinigameRenderHelpers.TextPrimary, 0.66f * Scale);
            MinigameRenderHelpers.DrawLeftText(sb, $"T:{_packTempC:0.0}/55°C",
                new Vector2(canvasRect.Right - S(72), canvasRect.Y + S(4)), tempCol, 0.66f * Scale);

            int colW = _bleedBtns[0].Width;
            for (int i = 0; i < 4; i++)
            {
                int x = _bleedBtns[i].X;
                float v = _cellVolts[i];
                bool balanced = MathF.Abs(v - NominalVolts) <= tol;
                Color vCol = balanced
                    ? MinigameRenderHelpers.NominalGreen
                    : (v > NominalVolts ? MinigameRenderHelpers.AmberAlert : MinigameRenderHelpers.CyanTelemetry);

                var gaugeRect = new Rectangle(x, canvasRect.Y + Si(19), colW, Si(54));
                float normV = Math.Clamp((v - 23.0f) / 2.0f, 0f, 1f);
                float minTargetNorm = (NominalVolts - tol - 23.0f) / 2.0f;
                float maxTargetNorm = (NominalVolts + tol - 23.0f) / 2.0f;

                MinigameRenderHelpers.DrawLinearGauge(sb, gaugeRect, normV, minTargetNorm, maxTargetNorm, vCol, vertical: true);
                MinigameRenderHelpers.DrawCenteredText(sb, $"{v:0.00}V", new Vector2(gaugeRect.Center.X, gaugeRect.Bottom + S(8)), vCol, 0.62f * Scale);

                MinigameRenderHelpers.DrawActionButton(
                    sb, _bleedBtns[i], "BLEED", mousePos,
                    _cellMode[i] == -1 ? MinigameRenderHelpers.AmberAlert : MinigameRenderHelpers.BorderHighlight);

                MinigameRenderHelpers.DrawActionButton(
                    sb, _chgBtns[i], "CHG", mousePos,
                    _cellMode[i] == 1 ? MinigameRenderHelpers.CyanTelemetry : MinigameRenderHelpers.BorderHighlight);
            }

            bool ready = AreAllCellsBalanced();
            MinigameRenderHelpers.DrawActionButton(
                sb, lockBtn,
                ready ? T("rte.ui.bat_cells.seal_ok", "SEAL BMS [OK]") : T("rte.ui.bat_cells.seal", "SEAL BMS"),
                mousePos,
                ready ? MinigameRenderHelpers.NominalGreen : MinigameRenderHelpers.AmberAlert);
        }

        private void UpdateLayout(Rectangle canvas, out Rectangle lockBtn)
        {
            int gap = Si(5);
            int colW = (canvas.Width - gap * 5) / 4;

            for (int i = 0; i < 4; i++)
            {
                int x = canvas.X + gap + i * (colW + gap);
                _bleedBtns[i] = new Rectangle(x, canvas.Y + Si(90), colW, Si(18));
                _chgBtns[i] = new Rectangle(x, canvas.Y + Si(111), colW, Si(18));
            }

            lockBtn = new Rectangle(canvas.X + Si(20), canvas.Bottom - Si(24), canvas.Width - Si(40), Si(19));
        }
    }
}
#endif
