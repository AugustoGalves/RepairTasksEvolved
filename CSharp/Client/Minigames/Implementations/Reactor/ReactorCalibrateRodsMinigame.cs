#if CLIENT
using System;
using Barotrauma;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using RepairTasksEvolved.Client.UI;

namespace RepairTasksEvolved.Client.Minigames.Implementations.Reactor
{
    public sealed class ReactorCalibrateRodsMinigame : RepairMinigameBase
    {
        private float _fuelEnrichmentBias;
        private float _bankAInsertionPct;
        private float _bankBInsertionPct;

        protected override void OnInitialize()
        {
            _fuelEnrichmentBias = Rng.Next(42, 68) * 0.0025f;
            _bankAInsertionPct = Rng.Next(20, 36);
            _bankBInsertionPct = Rng.Next(70, 86);

            while (ComputeKeff() > 1.030f && (_bankAInsertionPct < 90f || _bankBInsertionPct < 95f))
            {
                if (_bankAInsertionPct < 90f)
                {
                    _bankAInsertionPct = Math.Min(90f, _bankAInsertionPct + 4f);
                }
                else
                {
                    _bankBInsertionPct = Math.Min(95f, _bankBInsertionPct + 4f);
                }
            }

            UpdateStatusReadout();
        }

        private float ComputeKeff()
        {
            float absorption = (_bankAInsertionPct * 0.0016f) + (_bankBInsertionPct * 0.0010f);
            return 1.000f + _fuelEnrichmentBias - absorption;
        }

        private float RadialTiltPct => MathF.Abs(_bankAInsertionPct - _bankBInsertionPct);

        public override void Update(float deltaTime, Rectangle canvasRect, Vector2 mousePos)
        {
            if (ComputeKeff() >= 1.045f)
            {
                CompleteFailure();
                return;
            }

            UpdateStatusReadout();
        }

        public override void OnMouseDown(MinigameMouseButton button, Vector2 mousePos, Rectangle canvasRect)
        {
            if (button != MinigameMouseButton.Left) return;

            GetLayout(canvasRect, out _, out Rectangle aUp, out Rectangle aDown, out Rectangle bUp, out Rectangle bDown, out Rectangle scramLockBtn);

            if (aUp.Contains(mousePos)) { AdjustBank(ref _bankAInsertionPct, -2f); return; }
            if (aDown.Contains(mousePos)) { AdjustBank(ref _bankAInsertionPct, 2f); return; }
            if (bUp.Contains(mousePos)) { AdjustBank(ref _bankBInsertionPct, -1f); return; }
            if (bDown.Contains(mousePos)) { AdjustBank(ref _bankBInsertionPct, 1f); return; }

            if (scramLockBtn.Contains(mousePos))
            {
                OnConfirmShortcut();
            }
        }

        protected override void OnConfirmShortcut()
        {
            float keffTol = MathHelper.Lerp(0.004f, 0.007f, Context.EffectiveSkillFactor);
            bool criticalOk = MathF.Abs(ComputeKeff() - 1.000f) <= keffTol;
            bool symmetryOk = RadialTiltPct <= 22f;

            if (criticalOk && symmetryOk)
                CompleteSuccess();
            else
                CompleteFailure();
        }

        public override void OnMouseScroll(int scrollDelta, Vector2 mousePos, Rectangle canvasRect)
        {
            int dir = scrollDelta > 0 ? -1 : 1;
            if (mousePos.X < canvasRect.Center.X)
                AdjustBank(ref _bankAInsertionPct, dir * 2f);
            else
                AdjustBank(ref _bankBInsertionPct, dir * 1f);
        }

        private void AdjustBank(ref float bankPct, float delta)
        {
            bankPct = Math.Clamp(bankPct + delta, 0f, 100f);
            Context.Audio.PlayDialTick();
        }

        private void UpdateStatusReadout()
        {
            StatusReadout = Tf("rte.ui.rx_rods.status", "k_eff:{0:0.000} | ΔBANK:{1:0}%", ComputeKeff(), RadialTiltPct);
        }

        public override void Draw(SpriteBatch sb, Rectangle canvasRect, Vector2 mousePos)
        {
            GetLayout(canvasRect, out int coreH, out Rectangle aUp, out Rectangle aDown, out Rectangle bUp, out Rectangle bDown, out Rectangle scramLockBtn);

            float keff = ComputeKeff();
            float keffTol = MathHelper.Lerp(0.004f, 0.007f, Context.EffectiveSkillFactor);
            bool criticalOk = MathF.Abs(keff - 1.000f) <= keffTol;
            bool symmetryOk = RadialTiltPct <= 22f;

            var kBar = new Rectangle(canvasRect.X + Si(10), canvasRect.Y + Si(6), canvasRect.Width - Si(20), Si(20));
            float normK = Math.Clamp((keff - 0.94f) / 0.11f, 0f, 1f);
            float minK = (1.000f - keffTol - 0.94f) / 0.11f;
            float maxK = (1.000f + keffTol - 0.94f) / 0.11f;

            MinigameRenderHelpers.DrawLinearGauge(sb, kBar, normK, minK, maxK,
                criticalOk ? MinigameRenderHelpers.NominalGreen : MinigameRenderHelpers.AmberAlert, vertical: false);
            MinigameRenderHelpers.DrawCenteredText(sb, Tf("rte.ui.rx_rods.keff", "REACTIVITY k_eff: {0:0.000} (TARGET 1.000)", keff), kBar.Center.ToVector2(), MinigameRenderHelpers.TextPrimary, 0.64f * Scale);

            var coreA = new Rectangle(canvasRect.X + Si(34), canvasRect.Y + Si(32), Si(28), coreH);
            var coreB = new Rectangle(canvasRect.Right - Si(62), canvasRect.Y + Si(32), Si(28), coreH);

            DrawControlRodColumn(sb, coreA, _bankAInsertionPct, T("rte.ui.rx_rods.bank_a", "BANK A"), MinigameRenderHelpers.CyanTelemetry);
            DrawControlRodColumn(sb, coreB, _bankBInsertionPct, T("rte.ui.rx_rods.bank_b", "BANK B"), MinigameRenderHelpers.AmberAlert);

            int midCoreY = coreA.Center.Y;
            MinigameRenderHelpers.DrawCenteredText(sb, T("rte.ui.rx_rods.tilt", "RADIAL TILT"), new Vector2(canvasRect.Center.X, midCoreY - S(7)), MinigameRenderHelpers.TextMuted, 0.58f * Scale);
            MinigameRenderHelpers.DrawCenteredText(sb, $"{RadialTiltPct:0}% / 22%", new Vector2(canvasRect.Center.X, midCoreY + S(6)),
                symmetryOk ? MinigameRenderHelpers.NominalGreen : MinigameRenderHelpers.CriticalRed, 0.66f * Scale);

            MinigameRenderHelpers.DrawActionButton(sb, aUp, "▲", mousePos, MinigameRenderHelpers.CyanTelemetry);
            MinigameRenderHelpers.DrawActionButton(sb, aDown, "▼", mousePos, MinigameRenderHelpers.CyanTelemetry);
            MinigameRenderHelpers.DrawActionButton(sb, bUp, "▲", mousePos, MinigameRenderHelpers.AmberAlert);
            MinigameRenderHelpers.DrawActionButton(sb, bDown, "▼", mousePos, MinigameRenderHelpers.AmberAlert);

            bool ready = criticalOk && symmetryOk;
            MinigameRenderHelpers.DrawActionButton(
                sb, scramLockBtn,
                ready ? T("rte.ui.rx_rods.lock_ok", "LOCK CRITICALITY [OK]") : T("rte.ui.rx_rods.lock", "LOCK CRITICALITY"),
                mousePos,
                ready ? MinigameRenderHelpers.NominalGreen : MinigameRenderHelpers.AmberAlert);
        }

        private void DrawControlRodColumn(SpriteBatch sb, Rectangle rect, float insertionPct, string label, Color rodCol)
        {
            MinigameRenderHelpers.DrawPanelBox(sb, rect, MinigameRenderHelpers.RecessBg, MinigameRenderHelpers.BorderSteel, 1);
            int rodH = (int)((rect.Height - 4) * (insertionPct / 100f));
            if (rodH > 0)
            {
                var rodRect = new Rectangle(rect.X + 4, rect.Y + 2, rect.Width - 8, rodH);
                GUI.DrawRectangle(sb, rodRect, rodCol, isFilled: true);
            }
            MinigameRenderHelpers.DrawCenteredText(sb, $"{label}:{insertionPct:0}%", new Vector2(rect.Center.X, rect.Bottom + S(7)), rodCol, 0.58f * Scale);
        }

        private void GetLayout(
            Rectangle canvas,
            out int coreH,
            out Rectangle aUp,
            out Rectangle aDown,
            out Rectangle bUp,
            out Rectangle bDown,
            out Rectangle scramLockBtn)
        {
            int btnW = Si(22);
            int btnH = Si(20);
            int y = canvas.Bottom - Si(48);

            int coreTop = canvas.Y + Si(32);
            coreH = Math.Max(Si(34), y - coreTop - Si(15));

            aUp = new Rectangle(canvas.X + Si(24), y, btnW, btnH);
            aDown = new Rectangle(canvas.X + Si(50), y, btnW, btnH);

            bUp = new Rectangle(canvas.Right - Si(72), y, btnW, btnH);
            bDown = new Rectangle(canvas.Right - Si(46), y, btnW, btnH);

            scramLockBtn = new Rectangle(canvas.X + Si(16), canvas.Bottom - Si(24), canvas.Width - Si(32), Si(19));
        }
    }
}
#endif