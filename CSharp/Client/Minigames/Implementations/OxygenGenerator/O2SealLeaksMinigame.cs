#if CLIENT
using System;
using Barotrauma;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using RepairTasksEvolved.Client.UI;

namespace RepairTasksEvolved.Client.Minigames.Implementations.OxygenGenerator
{
    public sealed class O2SealLeaksMinigame : RepairMinigameBase
    {
        private int _prepStage;
        private readonly bool[] _boltTorqued = new bool[4];
        private readonly Vector2[] _boltCenters = new Vector2[4];
        private int _torquedCount;
        private int _lastBolt = -1;

        private bool _pressurizingTest;
        private float _testPressureBar;
        private float _holdTimer;

        protected override void OnInitialize()
        {
            _prepStage = 0;
            Array.Clear(_boltTorqued, 0, 4);
            _torquedCount = 0;
            _lastBolt = -1;
            _pressurizingTest = false;
            _testPressureBar = 0f;
            _holdTimer = 0f;

            StatusReadout = T("rte.ui.o2_seal.status_init", "STEP 1: PREP GASKET");
        }

        public override void Update(float deltaTime, Rectangle canvasRect, Vector2 mousePos)
        {
            if (_pressurizingTest)
            {
                if (_testPressureBar < 20.0f)
                {
                    _testPressureBar = Math.Min(20.0f, _testPressureBar + 16.0f * deltaTime);
                    Context.Audio.PlayLiquidOrAir();
                }
                else
                {
                    _holdTimer += deltaTime;
                    if (_holdTimer >= 1.5f)
                    {
                        CompleteSuccess();
                        return;
                    }
                }
                UpdateStatusReadout();
            }
        }

        public override void OnMouseDown(MinigameMouseButton button, Vector2 mousePos, Rectangle canvasRect)
        {
            if (button != MinigameMouseButton.Left) return;

            UpdateLayout(canvasRect, out Rectangle prepBtn, out float boltRadius, out Rectangle testBtn);

            if (prepBtn.Contains(mousePos) && _prepStage < 3)
            {
                _prepStage++;
                Context.Audio.PlayWireSnap();
                UpdateStatusReadout();
                return;
            }

            for (int i = 0; i < 4; i++)
            {
                if (!_boltTorqued[i] && Vector2.Distance(mousePos, _boltCenters[i]) <= boltRadius + S(4f))
                {
                    if (_prepStage < 3)
                    {
                        CompleteFailure();
                        return;
                    }

                    if ((_torquedCount % 2 == 1) && i != ((_lastBolt + 2) % 4))
                    {
                        CompleteFailure();
                        return;
                    }

                    _boltTorqued[i] = true;
                    _lastBolt = i;
                    _torquedCount++;
                    Context.Audio.PlayTorqueClick();
                    UpdateStatusReadout();
                    return;
                }
            }

            if (testBtn.Contains(mousePos) && !_pressurizingTest)
            {
                if (_prepStage == 3 && _torquedCount == 4)
                {
                    _pressurizingTest = true;
                    UpdateStatusReadout();
                }
                else
                {
                    CompleteFailure();
                }
            }
        }

        private void UpdateStatusReadout()
        {
            if (_pressurizingTest)
                StatusReadout = Tf("rte.ui.o2_seal.status_test", "LEAK TEST: {0:0.0}/20b", _testPressureBar);
            else
                StatusReadout = Tf("rte.ui.o2_seal.status_prog", "GASKET:{0}/3 | BOLTS:{1}/4", _prepStage, _torquedCount);
        }

        public override void Draw(SpriteBatch sb, Rectangle canvasRect, Vector2 mousePos)
        {
            UpdateLayout(canvasRect, out Rectangle prepBtn, out float boltRadius, out Rectangle testBtn);

            string prepLabel = _prepStage switch
            {
                0 => T("rte.ui.o2_seal.prep_0", "1. SCRAPE OLD GASKET"),
                1 => T("rte.ui.o2_seal.prep_1", "2. DEGREASE FLANGE (O2)"),
                2 => T("rte.ui.o2_seal.prep_2", "3. SEAT PTFE RING"),
                _ => T("rte.ui.o2_seal.prep_done", "PTFE GASKET SEATED [OK]")
            };
            MinigameRenderHelpers.DrawActionButton(
                sb, prepBtn, prepLabel, mousePos,
                _prepStage == 3 ? MinigameRenderHelpers.NominalGreen : MinigameRenderHelpers.AmberAlert,
                enabled: _prepStage < 3);

            Vector2 center = new Vector2(canvasRect.Center.X, canvasRect.Y + S(82f));
            MinigameRenderHelpers.DrawCircleOutline(sb, center, S(34f), MinigameRenderHelpers.BorderHighlight, 32, 2);
            MinigameRenderHelpers.DrawCircleOutline(sb, center, S(18f),
                _prepStage == 3 ? MinigameRenderHelpers.NominalGreen : MinigameRenderHelpers.CyanTelemetry, 24, 2);

            if (_pressurizingTest)
                MinigameRenderHelpers.DrawCenteredText(sb, $"{_testPressureBar:0.0}b", center, MinigameRenderHelpers.NominalGreen, 0.72f * Scale);
            else
                MinigameRenderHelpers.DrawCenteredText(sb, T("rte.ui.o2_seal.cross", "CROSS"), center, MinigameRenderHelpers.TextMuted, 0.58f * Scale);

            int expectedOpposite = (_prepStage == 3 && (_torquedCount % 2 == 1) && _lastBolt >= 0)
                ? (_lastBolt + 2) % 4
                : -1;

            for (int i = 0; i < 4; i++)
            {
                Vector2 c = _boltCenters[i];
                bool done = _boltTorqued[i];
                bool isNextCross = i == expectedOpposite;
                Color col = done
                    ? MinigameRenderHelpers.NominalGreen
                    : (isNextCross ? MinigameRenderHelpers.AmberAlert : MinigameRenderHelpers.CyanTelemetry);
                int dia = (int)(boltRadius * 2f);
                var r = new Rectangle((int)(c.X - boltRadius), (int)(c.Y - boltRadius), dia, dia);
                MinigameRenderHelpers.DrawPanelBox(sb, r, MinigameRenderHelpers.ChassisHeader, col, isNextCross ? 3 : 2);
                MinigameRenderHelpers.DrawCenteredText(sb, done ? "OK" : $"{i + 1}", c, col, 0.64f * Scale);
            }

            bool readyTest = _prepStage == 3 && _torquedCount == 4;
            MinigameRenderHelpers.DrawActionButton(
                sb, testBtn,
                _pressurizingTest ? Tf("rte.ui.o2_seal.testing", "TESTING 20 BAR ({0:0.0}/1.5s)...", _holdTimer) : T("rte.ui.o2_seal.test_btn", "LEAK TEST (20 BAR)"),
                mousePos,
                readyTest ? MinigameRenderHelpers.NominalGreen : MinigameRenderHelpers.BorderHighlight,
                enabled: !_pressurizingTest);
        }

        private void UpdateLayout(Rectangle canvas, out Rectangle prepBtn, out float boltRadius, out Rectangle testBtn)
        {
            prepBtn = new Rectangle(canvas.X + Si(12), canvas.Y + Si(6), canvas.Width - Si(24), Si(21));

            boltRadius = S(11f);
            Vector2 fc = new Vector2(canvas.Center.X, canvas.Y + S(82f));
            float off = S(26f);
            _boltCenters[0] = new Vector2(fc.X - off, fc.Y - off);
            _boltCenters[1] = new Vector2(fc.X + off, fc.Y - off);
            _boltCenters[2] = new Vector2(fc.X + off, fc.Y + off);
            _boltCenters[3] = new Vector2(fc.X - off, fc.Y + off);

            testBtn = new Rectangle(canvas.X + Si(12), canvas.Bottom - Si(25), canvas.Width - Si(24), Si(20));
        }
    }
}
#endif
