#if CLIENT
using System;
using Barotrauma;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using RepairTasksEvolved.Client.UI;

namespace RepairTasksEvolved.Client.Minigames.Implementations.Engine
{
    public sealed class EngineAlignShaftAndRotorMinigame : RepairMinigameBase
    {
        private static readonly int[] ShimStepUnits = { 1, 2, 5 };

        private int _reqFrontUnits;
        private int _reqRearUnits;
        private int _curFrontUnits;
        private int _curRearUnits;
        private int _selectedShimIndex = 1;

        protected override void OnInitialize()
        {
            _reqFrontUnits = Rng.Next(3, 13);
            _reqRearUnits = Rng.Next(3, 13);

            _curFrontUnits = Rng.Next(0, 4);
            _curRearUnits = Rng.Next(0, 4);

            if (_curFrontUnits == _reqFrontUnits && _curRearUnits == _reqRearUnits)
            {
                _reqFrontUnits += 4;
            }

            _selectedShimIndex = 1;
            UpdateStatusReadout();
        }

        private float OffsetErrorMm => (_reqFrontUnits - _curFrontUnits) * 0.05f;
        private float AngularErrorMm => ((_reqRearUnits - _curRearUnits) - (_reqFrontUnits - _curFrontUnits)) * 0.05f;

        public override void Update(float deltaTime, Rectangle canvasRect, Vector2 mousePos)
        {
            UpdateStatusReadout();
        }

        public override void OnMouseDown(MinigameMouseButton button, Vector2 mousePos, Rectangle canvasRect)
        {
            if (button != MinigameMouseButton.Left) return;

            GetLayout(canvasRect, out Rectangle[] shimBtns, out Rectangle fMinus, out Rectangle fPlus,
                out Rectangle rMinus, out Rectangle rPlus, out Rectangle coupleBtn);

            for (int i = 0; i < ShimStepUnits.Length; i++)
            {
                if (shimBtns[i].Contains(mousePos))
                {
                    _selectedShimIndex = i;
                    Context.Audio.PlayDialTick();
                    return;
                }
            }

            int step = ShimStepUnits[_selectedShimIndex];
            if (fMinus.Contains(mousePos)) { AdjustShims(ref _curFrontUnits, -step); return; }
            if (fPlus.Contains(mousePos)) { AdjustShims(ref _curFrontUnits, step); return; }
            if (rMinus.Contains(mousePos)) { AdjustShims(ref _curRearUnits, -step); return; }
            if (rPlus.Contains(mousePos)) { AdjustShims(ref _curRearUnits, step); return; }

            if (coupleBtn.Contains(mousePos))
            {
                float tol = MathHelper.Lerp(0.05f, 0.08f, Context.EffectiveSkillFactor);
                if (MathF.Abs(OffsetErrorMm) <= tol && MathF.Abs(AngularErrorMm) <= tol)
                    CompleteSuccess();
                else
                    CompleteFailure();
            }
        }

        private void AdjustShims(ref int currentUnits, int deltaUnits)
        {
            int next = Math.Clamp(currentUnits + deltaUnits, 0, 20);
            if (next != currentUnits)
            {
                currentUnits = next;
                Context.Audio.PlayWireSnap();
            }
        }

        private void UpdateStatusReadout()
        {
            StatusReadout = $"OFF:{OffsetErrorMm:+0.00;-0.00;0.00} ANG:{AngularErrorMm:+0.00;-0.00;0.00}";
        }

        public override void Draw(SpriteBatch sb, Rectangle canvasRect, Vector2 mousePos)
        {
            GetLayout(canvasRect, out Rectangle[] shimBtns, out Rectangle fMinus, out Rectangle fPlus,
                out Rectangle rMinus, out Rectangle rPlus, out Rectangle coupleBtn);

            float tol = MathHelper.Lerp(0.05f, 0.08f, Context.EffectiveSkillFactor);
            float vib = Context.SubmarineInstability * (1f - 0.5f * Context.EffectiveSkillFactor) * 0.03f;
            float jitterPhase = (Context.MotionTracker.MechanicalJitterPixels.X / S(7.5f));

            float dispOffset = OffsetErrorMm + jitterPhase * vib;
            float dispAngular = AngularErrorMm - jitterPhase * vib;

            float dialR = S(23f);
            var offCenter = new Vector2(canvasRect.X + canvasRect.Width * 0.28f, canvasRect.Y + S(33f));
            var angCenter = new Vector2(canvasRect.X + canvasRect.Width * 0.72f, canvasRect.Y + S(33f));

            bool offOk = MathF.Abs(OffsetErrorMm) <= tol;
            bool angOk = MathF.Abs(AngularErrorMm) <= tol;

            MinigameRenderHelpers.DrawRotaryDial(
                sb, offCenter, dialR,
                Math.Clamp((dispOffset + 0.60f) / 1.20f, 0f, 1f),
                "OFFSET (RIM)", $"{dispOffset:+0.00;-0.00;0.00}mm",
                offOk ? MinigameRenderHelpers.NominalGreen : MinigameRenderHelpers.AmberAlert,
                isFocused: false);

            MinigameRenderHelpers.DrawRotaryDial(
                sb, angCenter, dialR,
                Math.Clamp((dispAngular + 0.60f) / 1.20f, 0f, 1f),
                "ANGULAR (FACE)", $"{dispAngular:+0.00;-0.00;0.00}mm",
                angOk ? MinigameRenderHelpers.NominalGreen : MinigameRenderHelpers.AmberAlert,
                isFocused: false);

            for (int i = 0; i < ShimStepUnits.Length; i++)
            {
                bool sel = i == _selectedShimIndex;
                string label = $"{ShimStepUnits[i] * 0.05f:0.00}mm";
                MinigameRenderHelpers.DrawActionButton(
                    sb, shimBtns[i], label, mousePos,
                    sel ? MinigameRenderHelpers.NominalGreen : MinigameRenderHelpers.CyanTelemetry);
            }

            MinigameRenderHelpers.DrawLeftText(sb, Tf("rte.ui.eng_shaft.shim_f", "SHIM F: {0:0.00}mm", _curFrontUnits * 0.05f),
                new Vector2(canvasRect.X + S(8), fMinus.Y + S(2)), MinigameRenderHelpers.TextPrimary, 0.68f * Scale);
            MinigameRenderHelpers.DrawActionButton(sb, fMinus, "-", mousePos, MinigameRenderHelpers.CyanTelemetry);
            MinigameRenderHelpers.DrawActionButton(sb, fPlus, "+", mousePos, MinigameRenderHelpers.CyanTelemetry);

            MinigameRenderHelpers.DrawLeftText(sb, Tf("rte.ui.eng_shaft.shim_r", "SHIM R: {0:0.00}mm", _curRearUnits * 0.05f),
                new Vector2(canvasRect.X + S(8), rMinus.Y + S(2)), MinigameRenderHelpers.TextPrimary, 0.68f * Scale);
            MinigameRenderHelpers.DrawActionButton(sb, rMinus, "-", mousePos, MinigameRenderHelpers.CyanTelemetry);
            MinigameRenderHelpers.DrawActionButton(sb, rPlus, "+", mousePos, MinigameRenderHelpers.CyanTelemetry);

            bool ready = offOk && angOk;
            MinigameRenderHelpers.DrawActionButton(
                sb, coupleBtn,
                ready ? T("rte.ui.eng_shaft.couple_ok", "COUPLE SHAFT [OK]") : T("rte.ui.eng_shaft.couple", "COUPLE SHAFT"),
                mousePos,
                ready ? MinigameRenderHelpers.NominalGreen : MinigameRenderHelpers.AmberAlert);
        }

        private void GetLayout(
            Rectangle canvas,
            out Rectangle[] shimBtns,
            out Rectangle fMinus,
            out Rectangle fPlus,
            out Rectangle rMinus,
            out Rectangle rPlus,
            out Rectangle coupleBtn)
        {
            shimBtns = new Rectangle[3];
            int gap = Si(6);
            int btnW = (canvas.Width - gap * 4) / 3;
            int shimY = canvas.Y + Si(72);
            for (int i = 0; i < 3; i++)
            {
                shimBtns[i] = new Rectangle(canvas.X + gap + i * (btnW + gap), shimY, btnW, Si(18));
            }

            int row1Y = canvas.Y + Si(96);
            int row2Y = canvas.Y + Si(118);
            int stepW = Si(24);
            int stepH = Si(18);

            fMinus = new Rectangle(canvas.Right - Si(60), row1Y, stepW, stepH);
            fPlus = new Rectangle(canvas.Right - Si(32), row1Y, stepW, stepH);

            rMinus = new Rectangle(canvas.Right - Si(60), row2Y, stepW, stepH);
            rPlus = new Rectangle(canvas.Right - Si(32), row2Y, stepW, stepH);

            coupleBtn = new Rectangle(canvas.X + Si(20), canvas.Bottom - Si(24), canvas.Width - Si(40), Si(19));
        }
    }
}
#endif