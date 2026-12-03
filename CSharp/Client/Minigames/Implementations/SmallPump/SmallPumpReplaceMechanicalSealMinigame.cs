#if CLIENT
using System;
using Barotrauma;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using RepairTasksEvolved.Client.UI;

namespace RepairTasksEvolved.Client.Minigames.Implementations.SmallPump
{
    public sealed class SmallPumpReplaceMechanicalSealMinigame : RepairMinigameBase
    {
        private bool _sleevePolished;
        private int _polishSwipes;
        private float _lastMouseX;

        private float _springCompressionMm;
        private readonly bool[] _nutTightened = new bool[4];
        private readonly Vector2[] _nutCenters = new Vector2[4];
        private int _nutsDoneCount;
        private int _lastNutIndex = -1;

        protected override void OnInitialize()
        {
            _sleevePolished = false;
            _polishSwipes = 0;
            _springCompressionMm = 0f;
            Array.Clear(_nutTightened, 0, 4);
            _nutsDoneCount = 0;
            _lastNutIndex = -1;

            StatusReadout = T("rte.ui.spump_seal.status_1", "STEP 1: POLISH SLEEVE");
        }

        public override void Update(float deltaTime, Rectangle canvasRect, Vector2 mousePos)
        {
            if (!_sleevePolished && PlayerInput.PrimaryMouseButtonDown())
            {
                UpdateLayout(canvasRect, out Rectangle shaftZone, out _, out _, out _);
                if (shaftZone.Contains(mousePos))
                {
                    if (_lastMouseX > 0f && MathF.Abs(mousePos.X - _lastMouseX) >= S(10f))
                    {
                        _polishSwipes++;
                        _lastMouseX = mousePos.X;
                        Context.Audio.PlayWireSnap();

                        int reqSwipes = Context.EffectiveSkillFactor >= 0.65f ? 4 : 6;
                        if (_polishSwipes >= reqSwipes)
                        {
                            _sleevePolished = true;
                            StatusReadout = T("rte.ui.spump_seal.status_2", "STEP 2: COMPRESS SPRING");
                            Context.Audio.PlayBeepSuccess();
                        }
                    }
                    else if (_lastMouseX <= 0f)
                    {
                        _lastMouseX = mousePos.X;
                    }
                }
            }
            else if (!PlayerInput.PrimaryMouseButtonDown())
            {
                _lastMouseX = -1f;
            }
        }

        public override void OnMouseDown(MinigameMouseButton button, Vector2 mousePos, Rectangle canvasRect)
        {
            if (button != MinigameMouseButton.Left) return;

            UpdateLayout(canvasRect, out _, out Rectangle compMinus, out Rectangle compPlus, out float nutRadius);

            if (compMinus.Contains(mousePos))
            {
                AdjustCompression(-0.5f);
                return;
            }

            if (compPlus.Contains(mousePos))
            {
                AdjustCompression(0.5f);
                return;
            }

            for (int i = 0; i < 4; i++)
            {
                if (!_nutTightened[i] && Vector2.Distance(mousePos, _nutCenters[i]) <= nutRadius + S(4f))
                {
                    OnNutClicked(i);
                    return;
                }
            }
        }

        public override void OnMouseScroll(int scrollDelta, Vector2 mousePos, Rectangle canvasRect)
        {
            if (!_sleevePolished) return;
            AdjustCompression(scrollDelta > 0 ? 0.5f : -0.5f);
        }

        private void AdjustCompression(float delta)
        {
            if (!_sleevePolished)
            {
                CompleteFailure();
                return;
            }

            _springCompressionMm = Math.Clamp(_springCompressionMm + delta, 0f, 6.0f);
            Context.Audio.PlayDialTick();
            StatusReadout = Tf("rte.ui.spump_seal.status_pre", "PRELOAD: {0:0.0} mm", _springCompressionMm);
        }

        private void OnNutClicked(int nutIndex)
        {
            float tol = MathHelper.Lerp(0.4f, 0.7f, Context.EffectiveSkillFactor);
            if (!_sleevePolished || MathF.Abs(_springCompressionMm - 3.5f) > tol)
            {
                CompleteFailure();
                return;
            }

            if ((_nutsDoneCount % 2 == 1) && nutIndex != ((_lastNutIndex + 2) % 4))
            {
                CompleteFailure();
                return;
            }

            _nutTightened[nutIndex] = true;
            _lastNutIndex = nutIndex;
            _nutsDoneCount++;
            Context.Audio.PlayTorqueClick();

            if (_nutsDoneCount >= 4)
            {
                CompleteSuccess();
            }
        }

        public override void Draw(SpriteBatch sb, Rectangle canvasRect, Vector2 mousePos)
        {
            UpdateLayout(canvasRect, out Rectangle shaftZone, out Rectangle compMinus, out Rectangle compPlus, out float nutRadius);

            MinigameRenderHelpers.DrawPanelBox(sb, shaftZone, MinigameRenderHelpers.ChassisHeader,
                _sleevePolished ? MinigameRenderHelpers.NominalGreen : MinigameRenderHelpers.AmberAlert, 1);

            string sleeveTxt = _sleevePolished
                ? T("rte.ui.spump_seal.polished", "1. SLEEVE POLISHED (SiC CLEAN) [OK]")
                : Tf("rte.ui.spump_seal.polish_btn", "1. SCRUB SHAFT SLEEVE ({0})", _polishSwipes);
            MinigameRenderHelpers.DrawCenteredText(sb, sleeveTxt, shaftZone.Center.ToVector2(),
                _sleevePolished ? MinigameRenderHelpers.NominalGreen : MinigameRenderHelpers.AmberAlert, 0.66f * Scale);

            float tol = MathHelper.Lerp(0.4f, 0.7f, Context.EffectiveSkillFactor);
            bool compOk = MathF.Abs(_springCompressionMm - 3.5f) <= tol;
            MinigameRenderHelpers.DrawLeftText(sb, Tf("rte.ui.spump_seal.spring", "2. SPRING: {0:0.0} / 3.5mm", _springCompressionMm),
                new Vector2(canvasRect.X + S(8), compMinus.Y + S(2)),
                compOk ? MinigameRenderHelpers.NominalGreen : MinigameRenderHelpers.CyanTelemetry, 0.66f * Scale);

            MinigameRenderHelpers.DrawActionButton(sb, compMinus, "-", mousePos, MinigameRenderHelpers.CyanTelemetry);
            MinigameRenderHelpers.DrawActionButton(sb, compPlus, "+", mousePos, MinigameRenderHelpers.CyanTelemetry);

            Vector2 glandCenter = new Vector2(canvasRect.Center.X, canvasRect.Y + S(114f));
            MinigameRenderHelpers.DrawCircleOutline(sb, glandCenter, S(34f), MinigameRenderHelpers.BorderHighlight, 32, 2);
            MinigameRenderHelpers.DrawCircleOutline(sb, glandCenter, S(16f), MinigameRenderHelpers.BorderSteel, 24, 2);
            MinigameRenderHelpers.DrawCenteredText(sb, T("rte.ui.spump_seal.cross", "3. CROSS"), glandCenter, MinigameRenderHelpers.TextMuted, 0.58f * Scale);

            int expectedOpposite = (_sleevePolished && compOk && (_nutsDoneCount % 2 == 1) && _lastNutIndex >= 0)
                ? (_lastNutIndex + 2) % 4
                : -1;

            string[] labels = { "N1", "N2", "N3", "N4" };
            for (int i = 0; i < 4; i++)
            {
                Vector2 c = _nutCenters[i];
                bool done = _nutTightened[i];
                bool isNextCross = i == expectedOpposite;
                Color col = done
                    ? MinigameRenderHelpers.NominalGreen
                    : (isNextCross ? MinigameRenderHelpers.AmberAlert : MinigameRenderHelpers.CyanTelemetry);
                int dia = (int)(nutRadius * 2f);
                var r = new Rectangle((int)(c.X - nutRadius), (int)(c.Y - nutRadius), dia, dia);

                MinigameRenderHelpers.DrawPanelBox(sb, r, MinigameRenderHelpers.ChassisHeader, col, isNextCross ? 3 : 2);
                MinigameRenderHelpers.DrawCenteredText(sb, done ? "OK" : labels[i], c, col, 0.64f * Scale);
            }
        }

        private void UpdateLayout(
            Rectangle canvas,
            out Rectangle shaftZone,
            out Rectangle compMinus,
            out Rectangle compPlus,
            out float nutRadius)
        {
            shaftZone = new Rectangle(canvas.X + Si(10), canvas.Y + Si(6), canvas.Width - Si(20), Si(26));

            int compY = canvas.Y + Si(38);
            compMinus = new Rectangle(canvas.Right - Si(56), compY, Si(20), Si(19));
            compPlus = new Rectangle(canvas.Right - Si(32), compY, Si(20), Si(19));

            nutRadius = S(11f);
            Vector2 gc = new Vector2(canvas.Center.X, canvas.Y + S(114f));
            float off = S(26f);
            _nutCenters[0] = new Vector2(gc.X - off, gc.Y - off);
            _nutCenters[1] = new Vector2(gc.X + off, gc.Y - off);
            _nutCenters[2] = new Vector2(gc.X + off, gc.Y + off);
            _nutCenters[3] = new Vector2(gc.X - off, gc.Y + off);
        }
    }
}
#endif
