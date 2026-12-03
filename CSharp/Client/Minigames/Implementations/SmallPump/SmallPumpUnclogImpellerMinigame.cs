#if CLIENT
using System;
using Barotrauma;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using RepairTasksEvolved.Client.UI;

namespace RepairTasksEvolved.Client.Minigames.Implementations.SmallPump
{
    public sealed class SmallPumpUnclogImpellerMinigame : RepairMinigameBase
    {
        private bool _debrisRemoved;
        private bool _draggingDebris;
        private Vector2 _debrisOffset;

        private bool _bladesCurveClockwise;
        private bool _motorSpinsClockwise;
        private bool _primingValveOpen;
        private float _primeWaterPercent;

        protected override void OnInitialize()
        {
            _debrisRemoved = false;
            _draggingDebris = false;
            _debrisOffset = Vector2.Zero;

            _bladesCurveClockwise = Rng.Next(0, 2) == 0;
            _motorSpinsClockwise = Rng.NextDouble() < 0.70 ? !_bladesCurveClockwise : _bladesCurveClockwise;
            _primingValveOpen = false;
            _primeWaterPercent = Rng.Next(10, 35);

            UpdateStatusReadout();
        }

        public override void Update(float deltaTime, Rectangle canvasRect, Vector2 mousePos)
        {
            if (_draggingDebris)
            {
                if (!PlayerInput.PrimaryMouseButtonDown())
                {
                    _draggingDebris = false;
                    _debrisOffset = Vector2.Zero;
                }
                else
                {
                    GetLayout(canvasRect, out Rectangle voluteRect, out _, out _, out _);
                    Vector2 jitter = Context.MotionTracker.MechanicalJitterPixels * (1f - 0.5f * Context.EffectiveSkillFactor);
                    _debrisOffset = (mousePos + jitter) - voluteRect.Center.ToVector2();

                    float extractDist = MathHelper.Lerp(S(46f), S(36f), Context.EffectiveSkillFactor);
                    if (_debrisOffset.Length() >= extractDist)
                    {
                        _debrisRemoved = true;
                        _draggingDebris = false;
                        Context.Audio.PlayBeepSuccess();
                    }
                }
            }

            if (_primingValveOpen && _primeWaterPercent < 100f)
            {
                float fillRate = MathHelper.Lerp(26f, 42f, Context.EffectiveSkillFactor);
                _primeWaterPercent = Math.Min(100f, _primeWaterPercent + fillRate * deltaTime);
                Context.Audio.PlayLiquidOrAir();
                if (_primeWaterPercent >= 100f)
                {
                    _primingValveOpen = false;
                }
            }

            UpdateStatusReadout();
        }

        public override void OnMouseDown(MinigameMouseButton button, Vector2 mousePos, Rectangle canvasRect)
        {
            if (button != MinigameMouseButton.Left) return;

            GetLayout(canvasRect, out Rectangle voluteRect, out Rectangle swapPhaseBtn, out Rectangle primeBtn, out Rectangle runBtn);

            if (!_debrisRemoved && Vector2.Distance(mousePos, voluteRect.Center.ToVector2() + _debrisOffset) <= S(20f))
            {
                _draggingDebris = true;
                Context.Audio.PlayWireSnap();
                return;
            }

            if (swapPhaseBtn.Contains(mousePos))
            {
                _motorSpinsClockwise = !_motorSpinsClockwise;
                Context.Audio.PlaySwitchToggle();
                return;
            }

            if (primeBtn.Contains(mousePos))
            {
                _primingValveOpen = !_primingValveOpen;
                Context.Audio.PlaySwitchToggle();
                return;
            }

            if (runBtn.Contains(mousePos))
            {
                bool rotationCorrect = _motorSpinsClockwise == _bladesCurveClockwise;
                if (_debrisRemoved && rotationCorrect && _primeWaterPercent >= 95f)
                    CompleteSuccess();
                else
                    CompleteFailure();
            }
        }

        private void UpdateStatusReadout()
        {
            StatusReadout = Tf("rte.ui.spump_imp.status", "PRIME:{0:0}% | ROT:{1}", _primeWaterPercent, _motorSpinsClockwise ? T("rte.ui.spump_imp.cw", "CW") : T("rte.ui.spump_imp.ccw", "CCW"));
        }

        public override void Draw(SpriteBatch sb, Rectangle canvasRect, Vector2 mousePos)
        {
            GetLayout(canvasRect, out Rectangle voluteRect, out Rectangle swapPhaseBtn, out Rectangle primeBtn, out Rectangle runBtn);

            MinigameRenderHelpers.DrawPanelBox(sb, voluteRect, MinigameRenderHelpers.RecessBg, MinigameRenderHelpers.BorderSteel, 1);

            int waterH = (int)((voluteRect.Height - 4) * (_primeWaterPercent / 100f));
            if (waterH > 0)
            {
                var waterRect = new Rectangle(voluteRect.X + 2, voluteRect.Bottom - 2 - waterH, voluteRect.Width - 4, waterH);
                GUI.DrawRectangle(sb, waterRect, new Color(36, 128, 178, 110), isFilled: true);
            }

            Vector2 center = voluteRect.Center.ToVector2();
            float rOuter = S(34f);
            MinigameRenderHelpers.DrawCircleOutline(sb, center, rOuter, MinigameRenderHelpers.BorderHighlight, 32, 1);

            float curveSign = _bladesCurveClockwise ? 1f : -1f;
            for (int b = 0; b < 6; b++)
            {
                float baseAng = (b / 6f) * MathHelper.TwoPi;
                Vector2 p0 = center + new Vector2(MathF.Cos(baseAng), MathF.Sin(baseAng)) * S(8f);
                float tipAng = baseAng - curveSign * 0.55f;
                Vector2 p1 = center + new Vector2(MathF.Cos(tipAng), MathF.Sin(tipAng)) * (rOuter - S(3f));
                GUI.DrawLine(sb, p0, p1, MinigameRenderHelpers.TextPrimary, 2);
            }

            string rotLabel = _motorSpinsClockwise ? T("rte.ui.spump_imp.rot_cw", "MOTOR SPIN: CW ↻") : T("rte.ui.spump_imp.rot_ccw", "MOTOR SPIN: CCW ↺");
            MinigameRenderHelpers.DrawLeftText(sb, rotLabel, new Vector2(voluteRect.X + S(5), voluteRect.Y + S(4)), MinigameRenderHelpers.CyanTelemetry, 0.65f * Scale);
            MinigameRenderHelpers.DrawLeftText(sb, T("rte.ui.spump_imp.blades", "BACKWARD-CURVED VANES"), new Vector2(voluteRect.X + S(5), voluteRect.Bottom - S(14)), MinigameRenderHelpers.TextMuted, 0.60f * Scale);

            if (!_debrisRemoved)
            {
                Vector2 dPos = center + _debrisOffset;
                var dRect = new Rectangle((int)(dPos.X - S(9)), (int)(dPos.Y - S(9)), Si(18), Si(18));
                MinigameRenderHelpers.DrawPanelBox(sb, dRect, new Color(135, 62, 42, 255), MinigameRenderHelpers.CriticalRed, 2);
                MinigameRenderHelpers.DrawCenteredText(sb, T("rte.ui.spump_imp.pull", "PULL"), new Vector2(dPos.X, dPos.Y - S(15)), MinigameRenderHelpers.CriticalRed, 0.62f * Scale);
            }

            MinigameRenderHelpers.DrawActionButton(sb, swapPhaseBtn, T("rte.ui.spump_imp.swap", "SWAP U/V PHASE"), mousePos, MinigameRenderHelpers.CyanTelemetry);
            MinigameRenderHelpers.DrawActionButton(
                sb, primeBtn,
                _primingValveOpen ? Tf("rte.ui.spump_imp.priming", "PRIMING ({0:0}%)", _primeWaterPercent) : Tf("rte.ui.spump_imp.prime", "PRIME ({0:0}%)", _primeWaterPercent),
                mousePos,
                _primeWaterPercent >= 95f ? MinigameRenderHelpers.NominalGreen : MinigameRenderHelpers.AmberAlert);

            MinigameRenderHelpers.DrawActionButton(sb, runBtn, T("rte.ui.spump_imp.run", "START PUMP [RUN]"), mousePos, MinigameRenderHelpers.NominalGreen);
        }

        private void GetLayout(Rectangle canvas, out Rectangle voluteRect, out Rectangle swapPhaseBtn, out Rectangle primeBtn, out Rectangle runBtn)
        {
            voluteRect = new Rectangle(canvas.X + Si(10), canvas.Y + Si(6), canvas.Width - Si(20), Si(102));
            int row1Y = canvas.Bottom - Si(50);
            int halfW = (canvas.Width - Si(26)) / 2;
            swapPhaseBtn = new Rectangle(canvas.X + Si(10), row1Y, halfW, Si(20));
            primeBtn = new Rectangle(canvas.Right - Si(10) - halfW, row1Y, halfW, Si(20));
            runBtn = new Rectangle(canvas.X + Si(20), canvas.Bottom - Si(25), canvas.Width - Si(40), Si(20));
        }
    }
}
#endif