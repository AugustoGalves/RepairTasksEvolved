#if CLIENT
using System;
using System.Linq;
using Barotrauma;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using RepairTasksEvolved.Client.UI;

namespace RepairTasksEvolved.Client.Minigames.Implementations.StatusMonitor
{
    public sealed class MonitorReconnectCablesMinigame : RepairMinigameBase
    {
        private static readonly string[] PinLabels = { "D+", "D-", "GND", "SHLD" };
        private static readonly string[] PinSymbols = { "▲", "■", "●", "◆" };
        private static readonly Color[] PinColors =
        {
            new Color(242, 184, 56, 255),
            new Color(72, 198, 235, 255),
            new Color(165, 175, 185, 255),
            new Color(88, 206, 132, 255)
        };

        private int[] _terminalOrder = new int[4];
        private int[] _connectedToTerminal = { -1, -1, -1, -1 };
        private readonly Rectangle[] _wireOrigins = new Rectangle[4];
        private readonly Rectangle[] _termRects = new Rectangle[4];

        private bool _requiresTermination120Ohm;
        private bool _isTermination120OhmOn;
        private int _draggingWire = -1;
        private float _waveAnim;

        protected override void OnInitialize()
        {
            _terminalOrder = Enumerable.Range(0, 4).OrderBy(_ => Rng.Next()).ToArray();
            _connectedToTerminal = new[] { -1, -1, -1, -1 };
            _requiresTermination120Ohm = Rng.Next(0, 2) == 0;
            _isTermination120OhmOn = !_requiresTermination120Ohm;
            _draggingWire = -1;

            StatusReadout = _requiresTermination120Ohm ? T("rte.ui.mon_cab.status_eol", "BUS: END OF LINE") : T("rte.ui.mon_cab.status_stub", "BUS: STUB DROP");
        }

        public override void Update(float deltaTime, Rectangle canvasRect, Vector2 mousePos)
        {
            _waveAnim += deltaTime * 8f;
            if (_draggingWire >= 0 && !IsPrimaryMouseDown())
            {
                GetLayout(canvasRect, out _, out _);
                TrySnapWireToTerminal(_draggingWire, mousePos);
                _draggingWire = -1;
            }
        }

        public override void OnMouseDown(MinigameMouseButton button, Vector2 mousePos, Rectangle canvasRect)
        {
            if (button != MinigameMouseButton.Left) return;

            GetLayout(canvasRect, out Rectangle termSwitchRect, out Rectangle testBtn);

            if (termSwitchRect.Contains(mousePos))
            {
                _isTermination120OhmOn = !_isTermination120OhmOn;
                Context.Audio.PlaySwitchToggle();
                return;
            }

            if (testBtn.Contains(mousePos))
            {
                OnConfirmShortcut();
                return;
            }

            for (int w = 0; w < 4; w++)
            {
                if (_wireOrigins[w].Contains(mousePos))
                {
                    _connectedToTerminal[w] = -1;
                    _draggingWire = w;
                    Context.Audio.PlayWireSnap();
                    return;
                }
            }
        }

        public override void OnMouseUp(MinigameMouseButton button, Vector2 mousePos, Rectangle canvasRect)
        {
            if (button != MinigameMouseButton.Left || _draggingWire < 0) return;

            GetLayout(canvasRect, out _, out _);
            TrySnapWireToTerminal(_draggingWire, mousePos);
            _draggingWire = -1;
        }

        private void TrySnapWireToTerminal(int wireIndex, Vector2 dropPos)
        {
            float snapRadius = MathHelper.Lerp(S(14f), S(22f), Context.EffectiveSkillFactor);

            for (int slot = 0; slot < 4; slot++)
            {
                if (_termRects[slot].Contains(dropPos) ||
                    Vector2.Distance(dropPos, _termRects[slot].Center.ToVector2()) <= snapRadius)
                {
                    for (int other = 0; other < 4; other++)
                    {
                        if (_connectedToTerminal[other] == slot)
                            _connectedToTerminal[other] = -1;
                    }

                    _connectedToTerminal[wireIndex] = slot;
                    Context.Audio.PlayWireSnap();
                    return;
                }
            }
        }

        protected override void OnConfirmShortcut()
        {
            for (int w = 0; w < 4; w++)
            {
                int slot = _connectedToTerminal[w];
                if (slot < 0 || _terminalOrder[slot] != w)
                {
                    CompleteFailure();
                    return;
                }
            }

            if (_isTermination120OhmOn != _requiresTermination120Ohm)
            {
                CompleteFailure();
                return;
            }

            CompleteSuccess();
        }

        private bool AreDataLinesConnectedCorrectly()
        {
            int dPlusSlot = _connectedToTerminal[0];
            int dMinusSlot = _connectedToTerminal[1];
            return dPlusSlot >= 0 && _terminalOrder[dPlusSlot] == 0 &&
                   dMinusSlot >= 0 && _terminalOrder[dMinusSlot] == 1;
        }

        public override void Draw(SpriteBatch sb, Rectangle canvasRect, Vector2 mousePos)
        {
            GetLayout(canvasRect, out Rectangle termSwitchRect, out Rectangle testBtn);

            string topoText = _requiresTermination120Ohm ? T("rte.ui.mon_cab.topo_eol", "END OF LINE (120Ω)") : T("rte.ui.mon_cab.topo_stub", "STUB DROP (NO 120Ω)");
            MinigameRenderHelpers.DrawLeftText(sb, topoText, new Vector2(canvasRect.X + S(6), canvasRect.Y + S(5)), MinigameRenderHelpers.AmberAlert, 0.72f * Scale);

            bool termMatched = _isTermination120OhmOn == _requiresTermination120Ohm;
            MinigameRenderHelpers.DrawActionButton(
                sb,
                termSwitchRect,
                _isTermination120OhmOn ? "120Ω: ON" : "120Ω: OFF",
                mousePos,
                termMatched ? MinigameRenderHelpers.NominalGreen : MinigameRenderHelpers.AmberAlert);

            var scopeRect = new Rectangle(canvasRect.X + Si(6), canvasRect.Y + Si(26), canvasRect.Width - Si(12), Si(30));
            DrawSignalIntegrityPreview(sb, scopeRect);

            for (int slot = 0; slot < 4; slot++)
            {
                int pinIdx = _terminalOrder[slot];
                Rectangle tRect = _termRects[slot];
                MinigameRenderHelpers.DrawPanelBox(sb, tRect, MinigameRenderHelpers.ChassisHeader, PinColors[pinIdx], 1);
                MinigameRenderHelpers.DrawCenteredText(
                    sb,
                    $"{PinSymbols[pinIdx]} {PinLabels[pinIdx]}",
                    tRect.Center.ToVector2(),
                    PinColors[pinIdx],
                    0.72f * Scale);
            }

            for (int w = 0; w < 4; w++)
            {
                Rectangle wRect = _wireOrigins[w];
                MinigameRenderHelpers.DrawPanelBox(sb, wRect, MinigameRenderHelpers.ChassisHeader, PinColors[w], 1);
                MinigameRenderHelpers.DrawCenteredText(
                    sb,
                    $"{PinLabels[w]} {PinSymbols[w]}",
                    wRect.Center.ToVector2(),
                    PinColors[w],
                    0.72f * Scale);

                Vector2 start = new Vector2(wRect.Right, wRect.Center.Y);
                if (_draggingWire == w)
                {
                    Vector2 jitter = Context.MotionTracker.MechanicalJitterPixels * (1f - 0.5f * Context.EffectiveSkillFactor);
                    MinigameRenderHelpers.DrawSegmentedWire(sb, start, mousePos + jitter, PinColors[w], 3);
                }
                else if (_connectedToTerminal[w] >= 0)
                {
                    int slot = _connectedToTerminal[w];
                    Vector2 end = new Vector2(_termRects[slot].Left, _termRects[slot].Center.Y);
                    MinigameRenderHelpers.DrawSegmentedWire(sb, start, end, PinColors[w], 3);
                }
            }

            MinigameRenderHelpers.DrawActionButton(sb, testBtn, T("rte.ui.mon_cab.test", "TEST BUS"), mousePos, MinigameRenderHelpers.CyanTelemetry);
        }

        private void DrawSignalIntegrityPreview(SpriteBatch sb, Rectangle rect)
        {
            MinigameRenderHelpers.DrawPanelBox(sb, rect, new Color(8, 16, 20, 250), MinigameRenderHelpers.BorderSteel, 1);

            bool dataOk = AreDataLinesConnectedCorrectly();
            bool impedanceOk = _isTermination120OhmOn == _requiresTermination120Ohm;
            Color traceCol = !dataOk
                ? MinigameRenderHelpers.CriticalRed
                : (impedanceOk ? MinigameRenderHelpers.NominalGreen : MinigameRenderHelpers.AmberAlert);

            int steps = 36;
            Vector2? prev = null;
            for (int i = 0; i <= steps; i++)
            {
                float t = i / (float)steps;
                float x = rect.X + 4 + t * (rect.Width - 8);
                float square = MathF.Sin(t * MathHelper.TwoPi * 3f + _waveAnim) >= 0f ? -1f : 1f;
                float yVal = !dataOk ? 0f : square * (rect.Height * 0.30f);

                if (dataOk && !impedanceOk)
                {
                    yVal += MathF.Sin(t * 48f + _waveAnim * 2f) * (rect.Height * 0.16f);
                }

                var pt = new Vector2(x, rect.Center.Y + yVal);
                if (prev.HasValue)
                {
                    GUI.DrawLine(sb, prev.Value, pt, traceCol, 1);
                }
                prev = pt;
            }
        }

        private void GetLayout(
            Rectangle canvas,
            out Rectangle termSwitchRect,
            out Rectangle testBtn)
        {
            termSwitchRect = new Rectangle(canvas.Right - Si(84), canvas.Y + Si(3), Si(78), Si(19));

            int startY = canvas.Y + Si(62);
            int rowH = Si(22);
            int gap = Si(4);
            int boxW = Si(58);

            for (int i = 0; i < 4; i++)
            {
                int y = startY + i * (rowH + gap);
                _wireOrigins[i] = new Rectangle(canvas.X + Si(6), y, boxW, rowH);
                _termRects[i] = new Rectangle(canvas.Right - Si(6) - boxW, y, boxW, rowH);
            }

            testBtn = new Rectangle(canvas.X + Si(24), canvas.Bottom - Si(25), canvas.Width - Si(48), Si(20));
        }
    }
}
#endif