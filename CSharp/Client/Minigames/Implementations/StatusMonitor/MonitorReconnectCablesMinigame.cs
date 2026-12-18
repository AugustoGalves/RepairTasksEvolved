#if CLIENT
using System;
using System.IO;
using System.Reflection;
using Barotrauma;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using RepairTasksEvolved.Client.UI;
using RepairTasksEvolved.Core;

namespace RepairTasksEvolved.Client.Minigames.Implementations.StatusMonitor
{
    public sealed class MonitorReconnectCablesMinigame : RepairMinigameBase
    {
        private const int PinCount = 4;
        private const int MaxSparks = 28;

        private static readonly string[] PinLabels = { "D+", "D-", "GND", "SHLD" };
        private static readonly string[] PinSymbols = { "▲", "■", "●", "◆" };

        private static readonly Color[] PinColors =
        {
            new Color(170, 134, 58, 255),  // D+   - Tarnished Ochre
            new Color(64, 130, 150, 255),  // D-   - Weathered Slate Blue
            new Color(124, 132, 138, 255), // GND  - Oxidized Lead Grey
            new Color(70, 138, 90, 255)    // SHLD - Industrial Olive Green
        };

        private static GraphicsDevice? _cursorDevice;
        private static Texture2D? _screwdriverTex1;
        private static Texture2D? _screwdriverTex2;
        private static Vector2 _screwdriverOrigin1;
        private static Vector2 _screwdriverOrigin2;
        private static bool _cursorTexturesAttempted;

        private static bool _guiCursorReflectionInitialized;
        private static PropertyInfo? _guiMouseCursorProp;
        private static object? _emptyCursorEnumValue;
        private static object? _defaultCursorEnumValue;
        private static PropertyInfo? _guiHideCursorProp;
        private static FieldInfo? _guiHideCursorField;

        private readonly int[] _terminalOrder = new int[PinCount];
        private readonly int[] _connectedToTerminal = new int[PinCount];
        private readonly float[] _screwTightenProgress = new float[PinCount];
        private readonly float[] _swayPhases = new float[PinCount];
        private readonly Rectangle[] _wireOrigins = new Rectangle[PinCount];
        private readonly Rectangle[] _termRects = new Rectangle[PinCount];
        private readonly CableRenderHelpers.SparkParticle[] _sparks = new CableRenderHelpers.SparkParticle[MaxSparks];

        private bool _requiresTermination120Ohm;
        private bool _isTermination120OhmOn;
        private int _draggingWire = -1;
        private float _waveAnim;
        private float _animTime;
        private float _screwAnimTimer;
        private bool _cursorHiddenByMinigame;

        protected override void OnInitialize()
        {
            CableRenderHelpers.EnsureTextures();
            EnsureCursorTexturesLoaded();
            EnsureGuiCursorReflection();

            for (int i = 0; i < PinCount; i++)
            {
                _terminalOrder[i] = i;
                _connectedToTerminal[i] = -1;
                _screwTightenProgress[i] = 0f;
                _swayPhases[i] = (float)(Rng.NextDouble() * Math.PI * 2.0);
            }

            for (int i = PinCount - 1; i > 0; i--)
            {
                int j = Rng.Next(i + 1);
                (_terminalOrder[i], _terminalOrder[j]) = (_terminalOrder[j], _terminalOrder[i]);
            }

            for (int i = 0; i < MaxSparks; i++)
            {
                _sparks[i].Life = 0f;
            }

            _requiresTermination120Ohm = Rng.Next(0, 2) == 0;
            _isTermination120OhmOn = !_requiresTermination120Ohm;
            _draggingWire = -1;
            _waveAnim = 0f;
            _animTime = 0f;
            _screwAnimTimer = 0f;
            _cursorHiddenByMinigame = false;

            StatusReadout = string.Empty;
        }

        public override void Update(float deltaTime, Rectangle canvasRect, Vector2 mousePos)
        {
            _animTime += deltaTime;
            _waveAnim += deltaTime * 7.5f;

            if (_screwAnimTimer > 0f)
            {
                _screwAnimTimer = Math.Max(0f, _screwAnimTimer - deltaTime);
            }

            for (int slot = 0; slot < PinCount; slot++)
            {
                if (IsSlotOccupied(slot))
                {
                    if (_screwTightenProgress[slot] < 1f)
                    {
                        _screwTightenProgress[slot] = Math.Min(1f, _screwTightenProgress[slot] + deltaTime * 4.5f);
                    }
                }
                else
                {
                    _screwTightenProgress[slot] = 0f;
                }
            }

            CableRenderHelpers.UpdateSparks(_sparks, deltaTime);
            UpdateCursorVisibility(canvasRect, mousePos);

            if (_draggingWire >= 0 && !IsPrimaryMouseDown())
            {
                GetLayout(canvasRect, out _, out _, out _, out _);
                TrySnapWireToTerminal(_draggingWire, mousePos);
                _draggingWire = -1;
            }
        }

        public override void OnMouseDown(MinigameMouseButton button, Vector2 mousePos, Rectangle canvasRect)
        {
            if (button != MinigameMouseButton.Left)
            {
                return;
            }

            _screwAnimTimer = 0.42f;
            GetLayout(canvasRect, out _, out Rectangle busPanelRect, out Rectangle termSwitchRect, out Rectangle testBtn);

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

            for (int w = 0; w < PinCount; w++)
            {
                Vector2 start = GetWireOriginAnchor(w);
                bool hitOrigin = _wireOrigins[w].Contains(mousePos);
                bool hitLooseTip = _connectedToTerminal[w] < 0 &&
                                   Vector2.Distance(mousePos, GetDanglingTipPosition(w, start, busPanelRect)) <= S(14f);

                if (hitOrigin || hitLooseTip)
                {
                    int prevSlot = _connectedToTerminal[w];
                    if (prevSlot >= 0)
                    {
                        _screwTightenProgress[prevSlot] = 0f;
                    }

                    _connectedToTerminal[w] = -1;
                    _draggingWire = w;
                    Context.Audio.PlayWireSnap();
                    return;
                }
            }
        }

        public override void OnMouseUp(MinigameMouseButton button, Vector2 mousePos, Rectangle canvasRect)
        {
            if (button != MinigameMouseButton.Left || _draggingWire < 0)
            {
                return;
            }

            GetLayout(canvasRect, out _, out _, out _, out _);
            TrySnapWireToTerminal(_draggingWire, mousePos);
            _draggingWire = -1;
        }

        private void TrySnapWireToTerminal(int wireIndex, Vector2 dropPos)
        {
            float snapRadius = MathHelper.Lerp(S(14f), S(22f), Context.EffectiveSkillFactor);

            int bestSlot = -1;
            float bestDist = float.MaxValue;

            for (int slot = 0; slot < PinCount; slot++)
            {
                float dist = Vector2.Distance(dropPos, _termRects[slot].Center.ToVector2());
                if (_termRects[slot].Contains(dropPos) || dist <= snapRadius)
                {
                    if (dist < bestDist)
                    {
                        bestDist = dist;
                        bestSlot = slot;
                    }
                }
            }

            if (bestSlot >= 0)
            {
                for (int other = 0; other < PinCount; other++)
                {
                    if (_connectedToTerminal[other] == bestSlot)
                    {
                        _connectedToTerminal[other] = -1;
                    }
                }

                _connectedToTerminal[wireIndex] = bestSlot;
                _screwTightenProgress[bestSlot] = 0.05f;
                _screwAnimTimer = 0.56f;

                Vector2 contactPos = new Vector2(_termRects[bestSlot].Left + S(5), _termRects[bestSlot].Center.Y);
                CableRenderHelpers.SpawnSparks(_sparks, Rng, contactPos, PinColors[wireIndex], 9, Scale);
                Context.Audio.PlayWireSnap();
            }
        }

        protected override void OnConfirmShortcut()
        {
            _draggingWire = -1;

            for (int w = 0; w < PinCount; w++)
            {
                int slot = _connectedToTerminal[w];
                if (slot < 0 || _terminalOrder[slot] != w)
                {
                    RestoreGameCursor();
                    CompleteFailure();
                    return;
                }
            }

            if (_isTermination120OhmOn != _requiresTermination120Ohm)
            {
                RestoreGameCursor();
                CompleteFailure();
                return;
            }

            RestoreGameCursor();
            CompleteSuccess();
        }

        private bool AreDataLinesConnectedCorrectly()
        {
            int dPlusSlot = _connectedToTerminal[0];
            int dMinusSlot = _connectedToTerminal[1];
            return dPlusSlot >= 0 && _terminalOrder[dPlusSlot] == 0 &&
                   dMinusSlot >= 0 && _terminalOrder[dMinusSlot] == 1;
        }

        private bool IsSlotOccupied(int slot)
        {
            for (int w = 0; w < PinCount; w++)
            {
                if (_connectedToTerminal[w] == slot)
                {
                    return true;
                }
            }
            return false;
        }

        public override void Draw(SpriteBatch sb, Rectangle canvasRect, Vector2 mousePos)
        {
            CableRenderHelpers.EnsureTextures();
            UpdateCursorVisibility(canvasRect, mousePos);
            GetLayout(canvasRect, out Rectangle scopeRect, out Rectangle busPanelRect, out Rectangle termSwitchRect, out Rectangle testBtn);

            DrawOscilloscopeDisplay(sb, scopeRect);

            for (int slot = 0; slot < PinCount; slot++)
            {
                DrawDestinationHeader(sb, slot, mousePos);
            }

            for (int w = 0; w < PinCount; w++)
            {
                DrawSourceBoot(sb, w, mousePos);
            }

            float wireThickness = Math.Max(3.8f, S(4.6f));

            for (int w = 0; w < PinCount; w++)
            {
                int slot = _connectedToTerminal[w];
                if (slot < 0 || _draggingWire == w)
                {
                    continue;
                }

                Vector2 p0 = GetWireOriginAnchor(w);
                Vector2 p3 = new Vector2(_termRects[slot].Left + S(5), _termRects[slot].Center.Y);
                float sag = S(11f) + (w % 2) * S(5f);
                float span = Math.Max(S(30f), (p3.X - p0.X) * 0.42f);
                Vector2 p1 = p0 + new Vector2(span, sag);
                Vector2 p2 = p3 + new Vector2(-span, sag * 0.85f);

                CableRenderHelpers.DrawContinuousCable(
                    sb, p0, p1, p2, p3,
                    PinColors[w],
                    wireThickness,
                    Scale,
                    isSelected: false,
                    drawLooseFerrule: false,
                    wearSeed: w * 29 + 17);
            }

            for (int w = 0; w < PinCount; w++)
            {
                if (_connectedToTerminal[w] >= 0 || _draggingWire == w)
                {
                    continue;
                }

                Vector2 p0 = GetWireOriginAnchor(w);
                Vector2 p3 = GetDanglingTipPosition(w, p0, busPanelRect);
                Vector2 p1 = p0 + new Vector2(S(9f), S(2f));
                Vector2 p2 = p3 + new Vector2(-S(4f), -S(5f));

                bool hovered = _wireOrigins[w].Contains(mousePos) || Vector2.Distance(mousePos, p3) <= S(14f);
                CableRenderHelpers.DrawContinuousCable(
                    sb, p0, p1, p2, p3,
                    PinColors[w],
                    wireThickness,
                    Scale,
                    isSelected: hovered,
                    drawLooseFerrule: true,
                    wearSeed: w * 29 + 17);
            }

            if (_draggingWire >= 0 && _draggingWire < PinCount)
            {
                int w = _draggingWire;
                Vector2 p0 = GetWireOriginAnchor(w);
                Vector2 jitter = Context.MotionTracker.MechanicalJitterPixels * (1f - 0.5f * Context.EffectiveSkillFactor);
                Vector2 p3 = mousePos + jitter;
                float spanX = Math.Max(S(26f), MathF.Abs(p3.X - p0.X) * 0.45f);
                float sag = S(10f);
                Vector2 p1 = p0 + new Vector2(spanX, sag);
                Vector2 p2 = p3 + new Vector2(-spanX * 0.72f, sag * 0.45f);

                CableRenderHelpers.DrawContinuousCable(
                    sb, p0, p1, p2, p3,
                    PinColors[w],
                    wireThickness,
                    Scale,
                    isSelected: true,
                    drawLooseFerrule: true,
                    wearSeed: w * 29 + 17);
            }

            CableRenderHelpers.DrawSparks(sb, _sparks, Scale);

            // Alavanca vertical oficial ("SwitchVertical" do style.xml) + "120Ω"
            DrawTerminationSwitch(sb, termSwitchRect, mousePos);

            // Botão vermelho oficial ("PowerButton" do style.xml) + texto
            DrawTestBusButton(sb, testBtn, T("rte.ui.mon_cab.test", "TEST BUS"), mousePos);

            DrawScrewdriverCursor(sb, canvasRect, mousePos);
        }

        private void DrawTestBusButton(SpriteBatch sb, Rectangle rect, string label, Vector2 mousePos)
        {
            bool hovered = rect.Contains(mousePos);
            bool pressed = hovered && IsPrimaryMouseDown();
            int btnSize = Math.Max(Si(42), rect.Height);
            float textScale = 0.70f * Scale;
            Vector2 labelSize = MinigameRenderHelpers.MeasureSmallText(label, textScale);
            float labelW = labelSize.X > 1f ? labelSize.X : S(90f);
            float gap = S(4f);
            float availForLabel = rect.Width - btnSize - gap;
            if (availForLabel < labelW && labelW > 1f)
            {
                textScale *= Math.Clamp(availForLabel / labelW, 0.70f, 1f);
                labelSize = MinigameRenderHelpers.MeasureSmallText(label, textScale);
                labelW = labelSize.X > 1f ? labelSize.X : availForLabel;
            }

            float totalGroupW = btnSize + gap + labelW;
            int iconX = Math.Max(rect.X, (int)MathF.Round(rect.Right - totalGroupW));
            var iconRect = new Rectangle(iconX, rect.Center.Y - btnSize / 2, btnSize, btnSize);

            GUIComponent.ComponentState state = pressed
                ? GUIComponent.ComponentState.Pressed
                : (hovered ? GUIComponent.ComponentState.Hover : GUIComponent.ComponentState.None);

            if (!MinigameRenderHelpers.DrawStyleSpriteFit(sb, "PowerButton", iconRect, state))
            {
                CableRenderHelpers.DrawFilledCircle(sb, iconRect.Center.ToVector2(), btnSize * 0.46f, MinigameRenderHelpers.CriticalRed);
            }

            float textY = iconRect.Center.Y - (labelSize.Y > 1f ? labelSize.Y * 0.5f : S(4.5f));
            Color textCol = hovered ? MinigameRenderHelpers.TextPrimary : MinigameRenderHelpers.HeadingVanilla;
            MinigameRenderHelpers.DrawLeftText(sb, label, new Vector2(iconRect.Right + gap, textY), textCol, textScale);
        }

        private void DrawTerminationSwitch(SpriteBatch sb, Rectangle rect, Vector2 mousePos)
        {
            bool hovered = rect.Contains(mousePos);

            GUIComponent.ComponentState state = _isTermination120OhmOn
                ? (hovered ? GUIComponent.ComponentState.HoverSelected : GUIComponent.ComponentState.Selected)
                : (hovered ? GUIComponent.ComponentState.Hover : GUIComponent.ComponentState.None);

            int leverH = Math.Max(Si(32), rect.Height);
            int leverW = Math.Max(Si(14), (int)MathF.Round(leverH * (44f / 124f)));
            var leverRect = new Rectangle(rect.X + Si(2), rect.Center.Y - leverH / 2, leverW, leverH);

            MinigameRenderHelpers.DrawStyleSpriteFit(sb, "SwitchVertical", leverRect, state, Color.White);

            const string ohmText = "120Ω";
            float textScale = 0.70f * Scale;
            Vector2 textSize = MinigameRenderHelpers.MeasureSmallText(ohmText, textScale);
            float textY = rect.Center.Y - (textSize.Y > 1f ? textSize.Y * 0.5f : S(4.5f));
            float textX = leverRect.Right + S(6f);

            Color labelCol = hovered
                ? MinigameRenderHelpers.TextPrimary
                : (_isTermination120OhmOn ? MinigameRenderHelpers.NominalGreen : MinigameRenderHelpers.TextMuted);

            MinigameRenderHelpers.DrawLeftText(sb, ohmText, new Vector2(textX, textY), labelCol, textScale);
        }

        private void DrawSourceBoot(SpriteBatch sb, int wireIndex, Vector2 mousePos)
        {
            Rectangle wRect = _wireOrigins[wireIndex];
            Color col = PinColors[wireIndex];
            Color labelCol = Color.Lerp(col, MinigameRenderHelpers.TextPrimary, 0.26f);
            bool active = _draggingWire == wireIndex || (_connectedToTerminal[wireIndex] < 0 && wRect.Contains(mousePos));

            MinigameRenderHelpers.DrawPanelBox(
                sb,
                wRect,
                MinigameRenderHelpers.ChassisHeader,
                active ? MinigameRenderHelpers.CyanTelemetry : col,
                1);

            var collar = new Rectangle(wRect.Right - Si(4), wRect.Y + Si(2), Si(3), wRect.Height - Si(4));
            GUI.DrawRectangle(sb, collar, col, isFilled: true);

            MinigameRenderHelpers.DrawCenteredText(
                sb,
                $"{PinLabels[wireIndex]} {PinSymbols[wireIndex]}",
                new Vector2(wRect.Center.X - S(1), wRect.Center.Y),
                labelCol,
                0.66f * Scale);
        }

        private void DrawDestinationHeader(SpriteBatch sb, int slot, Vector2 mousePos)
        {
            int pinIdx = _terminalOrder[slot];
            Rectangle tRect = _termRects[slot];
            Color col = PinColors[pinIdx];
            Color labelCol = Color.Lerp(col, MinigameRenderHelpers.TextPrimary, 0.26f);
            bool occupied = IsSlotOccupied(slot);
            bool hovered = _draggingWire >= 0 && tRect.Contains(mousePos);

            Color border = hovered
                ? MinigameRenderHelpers.CyanTelemetry
                : (occupied ? MinigameRenderHelpers.BorderHighlight : col);

            MinigameRenderHelpers.DrawPanelBox(sb, tRect, MinigameRenderHelpers.ChassisHeader, border, 1);

            var jawRect = new Rectangle(tRect.X + Si(2), tRect.Y + Si(3), Si(6), tRect.Height - Si(6));
            GUI.DrawRectangle(sb, jawRect, occupied ? new Color(132, 152, 164, 255) : new Color(54, 64, 70, 255), isFilled: true);

            Vector2 screwCenter = new Vector2(tRect.X + Si(14), tRect.Center.Y);
            float screwRadius = S(4.4f);
            float tighten = _screwTightenProgress[slot];
            float slotAngle = MathHelper.Lerp(MathHelper.PiOver4, 0f, tighten);

            MinigameRenderHelpers.DrawBoltHead(
                sb,
                screwCenter,
                screwRadius,
                slotAngle,
                occupied ? new Color(165, 175, 182, 255) : new Color(115, 125, 132, 255),
                new Color(22, 26, 30, 255));

            var strip = new Rectangle(tRect.Right - Si(4), tRect.Y + Si(2), Si(3), tRect.Height - Si(4));
            GUI.DrawRectangle(sb, strip, col, isFilled: true);

            Vector2 ledPos = new Vector2(tRect.Right - S(9), tRect.Center.Y);
            MinigameRenderHelpers.DrawStatusLed(
                sb,
                ledPos,
                S(2.1f),
                occupied ? MinigameRenderHelpers.CyanTelemetry : new Color(52, 62, 70, 255),
                occupied);

            MinigameRenderHelpers.DrawLeftText(
                sb,
                $"{PinSymbols[pinIdx]} {PinLabels[pinIdx]}",
                new Vector2(tRect.X + S(21), tRect.Y + S(3)),
                labelCol,
                0.60f * Scale);
        }

        private void DrawOscilloscopeDisplay(SpriteBatch sb, Rectangle outerRect)
        {
            MinigameRenderHelpers.DrawPanelBox(sb, outerRect, new Color(18, 24, 28, 255), MinigameRenderHelpers.BorderSteel, 1);

            var screen = new Rectangle(outerRect.X + 2, outerRect.Y + 2, Math.Max(8, outerRect.Width - 4), Math.Max(8, outerRect.Height - 4));
            GUI.DrawRectangle(sb, screen, new Color(5, 13, 16, 255), isFilled: true);

            // Reaproveita ScanLines do style.xml se disponível, com fallback leve (alpha pré-multiplicado)
            if (!MinigameRenderHelpers.DrawComponentStyle(sb, "ScanLines", screen, GUIComponent.ComponentState.None, Color.White * (28f / 255f)))
            {
                Color scanlineCol = new Color(10, 24, 28) * (120f / 255f);
                for (int y = screen.Y + 2; y < screen.Bottom - 1; y += 3)
                {
                    GUI.DrawLine(sb, new Vector2(screen.X + 1, y), new Vector2(screen.Right - 1, y), scanlineCol, 1);
                }
            }

            Color gridCol = new Color(18, 46, 52) * (130f / 255f);
            Color axisCol = new Color(28, 68, 76) * (185f / 255f);
            const int hDivs = 8;
            const int vDivs = 4;

            for (int i = 1; i < hDivs; i++)
            {
                int gx = screen.X + (screen.Width * i) / hDivs;
                GUI.DrawLine(sb, new Vector2(gx, screen.Y + 1), new Vector2(gx, screen.Bottom - 1), i == hDivs / 2 ? axisCol : gridCol, 1);
            }

            for (int j = 1; j < vDivs; j++)
            {
                int gy = screen.Y + (screen.Height * j) / vDivs;
                GUI.DrawLine(sb, new Vector2(screen.X + 1, gy), new Vector2(screen.Right - 1, gy), j == vDivs / 2 ? axisCol : gridCol, 1);
            }

            int midX = screen.Center.X;
            int midY = screen.Center.Y;
            for (int t = 1; t < hDivs * 4; t++)
            {
                int tx = screen.X + (screen.Width * t) / (hDivs * 4);
                GUI.DrawLine(sb, new Vector2(tx, midY - 1), new Vector2(tx, midY + 2), axisCol, 1);
            }
            for (int t = 1; t < vDivs * 4; t++)
            {
                int ty = screen.Y + (screen.Height * t) / (vDivs * 4);
                GUI.DrawLine(sb, new Vector2(midX - 1, ty), new Vector2(midX + 2, ty), axisCol, 1);
            }

            bool dataOk = AreDataLinesConnectedCorrectly();
            bool impedanceOk = _isTermination120OhmOn == _requiresTermination120Ohm;

            Color traceCol = !dataOk
                ? MinigameRenderHelpers.CriticalRed
                : (impedanceOk ? MinigameRenderHelpers.NominalGreen : MinigameRenderHelpers.AmberAlert);
            Color outerGlow = traceCol * 0.22f;
            Color innerGlow = traceCol * 0.48f;
            Color hotCore = Color.Lerp(traceCol, Color.White, 0.55f);

            float hudScale = 0.46f * Scale;
            Color hudCol = new Color(75, 130, 140) * (210f / 255f);
            MinigameRenderHelpers.DrawLeftText(sb, "CH1: RS-485", new Vector2(screen.X + S(4), screen.Y + S(1)), hudCol, hudScale);

            string trigText = dataOk ? "TRIG: AUTO" : "NO SYNC";
            float trigW = MinigameRenderHelpers.MeasureSmallText(trigText, hudScale).X;
            float trigOffset = (trigW > 1f ? trigW : (dataOk ? S(42f) : S(34f))) + S(4f);
            MinigameRenderHelpers.DrawLeftText(
                sb,
                trigText,
                new Vector2(screen.Right - trigOffset, screen.Y + S(1)),
                dataOk ? hudCol : MinigameRenderHelpers.CriticalRed * 0.85f,
                hudScale);

            const int steps = 180;
            Span<Vector2> tracePoints = stackalloc Vector2[steps + 1];

            float leftPad = S(4f);
            float usableW = Math.Max(8f, screen.Width - leftPad * 2f);
            float amp = screen.Height * 0.30f;

            for (int i = 0; i <= steps; i++)
            {
                float u = i / (float)steps;
                float x = screen.X + leftPad + u * usableW;
                float yVal;

                if (!dataOk)
                {
                    float noise = MathF.Sin(u * 95f + _waveAnim * 5.3f) * 0.6f
                                + MathF.Cos(u * 173f - _waveAnim * 8.1f) * 0.4f;
                    yVal = noise * S(1.4f);
                }
                else
                {
                    float cycles = u * 3.0f + (_waveAnim / MathHelper.TwoPi);
                    float frac = cycles - MathF.Floor(cycles);

                    const float edgeWidth = 0.035f;
                    float baseLevel = frac < edgeWidth
                        ? MathHelper.Lerp(1f, -1f, frac / edgeWidth)
                        : (frac < 0.5f
                            ? -1f
                            : (frac < 0.5f + edgeWidth
                                ? MathHelper.Lerp(-1f, 1f, (frac - 0.5f) / edgeWidth)
                                : 1f));

                    yVal = baseLevel * amp;

                    if (!impedanceOk)
                    {
                        if (frac >= edgeWidth && frac < 0.5f)
                        {
                            float dt = frac - edgeWidth;
                            yVal -= MathF.Exp(-dt * 14f) * MathF.Sin(dt * 95f) * (amp * 0.52f);
                        }
                        else if (frac >= 0.5f + edgeWidth)
                        {
                            float dt = frac - (0.5f + edgeWidth);
                            yVal += MathF.Exp(-dt * 14f) * MathF.Sin(dt * 95f) * (amp * 0.52f);
                        }
                    }
                }

                tracePoints[i] = new Vector2(x, Math.Clamp(midY + yVal, screen.Y + 2f, screen.Bottom - 2f));
            }

            DrawOscilloscopeTracePass(sb, tracePoints, Math.Max(3.4f, S(3.8f)), outerGlow);
            DrawOscilloscopeTracePass(sb, tracePoints, Math.Max(1.9f, S(2.1f)), innerGlow);
            DrawOscilloscopeTracePass(sb, tracePoints, Math.Max(1.1f, S(1.15f)), hotCore);

            Vector2 lastPt = tracePoints[steps];
            CableRenderHelpers.DrawFilledCircle(sb, lastPt, S(2.6f), outerGlow);
            CableRenderHelpers.DrawFilledCircle(sb, lastPt, S(1.3f), Color.White);
        }

        private static void DrawOscilloscopeTracePass(SpriteBatch sb, ReadOnlySpan<Vector2> points, float thickness, Color color)
        {
            if (points.Length < 2) return;

            Texture2D? pixel = CableRenderHelpers.PixelTexture;
            if (pixel == null)
            {
                int intThick = Math.Max(1, (int)MathF.Round(thickness));
                for (int i = 1; i < points.Length; i++)
                {
                    GUI.DrawLine(sb, points[i - 1], points[i], color, intThick);
                }
                return;
            }

            Vector2 origin = new Vector2(0f, 0.5f);
            float radius = thickness * 0.5f;
            CableRenderHelpers.DrawFilledCircle(sb, points[0], radius, color);

            for (int i = 1; i < points.Length; i++)
            {
                Vector2 a = points[i - 1];
                Vector2 b = points[i];
                Vector2 delta = b - a;
                float len = delta.Length();

                if (len > 0.01f)
                {
                    float angle = MathF.Atan2(delta.Y, delta.X);
                    sb.Draw(pixel, a, null, color, angle, origin, new Vector2(len + 0.65f, thickness), SpriteEffects.None, 0f);
                }

                CableRenderHelpers.DrawFilledCircle(sb, b, radius, color);
            }
        }

        private void DrawScrewdriverCursor(SpriteBatch sb, Rectangle canvasRect, Vector2 mousePos)
        {
            if (!canvasRect.Contains(mousePos)) return;

            bool useSecondFrame = _screwAnimTimer > 0f && (((int)(_screwAnimTimer / 0.065f)) % 2 == 1);
            Texture2D? tex = useSecondFrame ? (_screwdriverTex2 ?? _screwdriverTex1) : (_screwdriverTex1 ?? _screwdriverTex2);
            if (tex == null) return;

            Vector2 origin = useSecondFrame && _screwdriverTex2 != null ? _screwdriverOrigin2 : _screwdriverOrigin1;
            Vector2 shaftDir = new Vector2(-0.82f, -0.57f);
            Vector2 animOffset = Vector2.Zero;
            float animRot = 0f;

            if (_screwAnimTimer > 0f)
            {
                float thrust = useSecondFrame ? S(2.2f) : -S(0.8f);
                animOffset = shaftDir * thrust;
                animRot = useSecondFrame ? -0.04f : 0.03f;
            }

            float spriteScale = S(54f) / Math.Max(1, tex.Width);
            sb.Draw(tex, mousePos + animOffset + new Vector2(S(2f), S(3.5f)), null, Color.Black * (115f / 255f), animRot, origin, spriteScale, SpriteEffects.None, 0f);
            sb.Draw(tex, mousePos + animOffset, null, Color.White, animRot, origin, spriteScale, SpriteEffects.None, 0f);
        }

        private void UpdateCursorVisibility(Rectangle canvasRect, Vector2 mousePos)
        {
            bool hasCustomCursor = _screwdriverTex1 != null || _screwdriverTex2 != null;
            bool shouldHide = hasCustomCursor && PendingOutcome == null && canvasRect.Contains(mousePos);

            if (shouldHide)
            {
                ApplyInGameCursorHidden(true);
                _cursorHiddenByMinigame = true;
            }
            else if (_cursorHiddenByMinigame)
            {
                RestoreGameCursor();
            }
        }

        private void RestoreGameCursor()
        {
            if (_cursorHiddenByMinigame)
            {
                ApplyInGameCursorHidden(false);
                _cursorHiddenByMinigame = false;
            }
        }

        private static void ApplyInGameCursorHidden(bool hidden)
        {
            try
            {
                if (GameMain.Instance != null)
                {
                    GameMain.Instance.IsMouseVisible = !hidden;
                }
            }
            catch { }

            try
            {
                if (_guiHideCursorProp != null && _guiHideCursorProp.CanWrite)
                {
                    _guiHideCursorProp.SetValue(null, hidden);
                }
                else if (_guiHideCursorField != null)
                {
                    _guiHideCursorField.SetValue(null, hidden);
                }

                if (_guiMouseCursorProp != null && _guiMouseCursorProp.CanWrite)
                {
                    if (hidden && _emptyCursorEnumValue != null)
                    {
                        _guiMouseCursorProp.SetValue(null, _emptyCursorEnumValue);
                    }
                    else if (!hidden && _defaultCursorEnumValue != null)
                    {
                        _guiMouseCursorProp.SetValue(null, _defaultCursorEnumValue);
                    }
                }
            }
            catch { }
        }

        private static void EnsureGuiCursorReflection()
        {
            if (_guiCursorReflectionInitialized) return;
            _guiCursorReflectionInitialized = true;

            try
            {
                Type guiType = typeof(GUI);
                const BindingFlags flags = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static;

                _guiHideCursorProp = guiType.GetProperty("HideCursor", flags);
                if (_guiHideCursorProp == null)
                {
                    _guiHideCursorField = guiType.GetField("HideCursor", flags) ?? guiType.GetField("hideCursor", flags);
                }

                _guiMouseCursorProp = guiType.GetProperty("MouseCursor", flags);
                if (_guiMouseCursorProp != null && _guiMouseCursorProp.PropertyType.IsEnum)
                {
                    Type enumType = _guiMouseCursorProp.PropertyType;
                    if (Enum.TryParse(enumType, "Empty", ignoreCase: true, out object? emptyVal) ||
                        Enum.TryParse(enumType, "None", ignoreCase: true, out emptyVal))
                    {
                        _emptyCursorEnumValue = emptyVal;
                    }

                    if (Enum.TryParse(enumType, "Default", ignoreCase: true, out object? defaultVal))
                    {
                        _defaultCursorEnumValue = defaultVal;
                    }
                }
            }
            catch { }
        }

        private static void EnsureCursorTexturesLoaded()
        {
            GraphicsDevice? gd = GameMain.Instance?.GraphicsDevice;
            if (gd == null || gd.IsDisposed) return;

            if (_cursorTexturesAttempted &&
                _cursorDevice == gd &&
                _screwdriverTex1 != null && !_screwdriverTex1.IsDisposed &&
                _screwdriverTex2 != null && !_screwdriverTex2.IsDisposed)
            {
                return;
            }

            _cursorDevice = gd;
            _cursorTexturesAttempted = true;

            string modRoot = PluginEntry.GetModRootDirectory();
            string? path1 = FindModFile(modRoot, "Screwdriver.png", "Screwdriver_2.png");
            string? path2 = FindModFile(modRoot, "Screwdriver2.png", "Screwdriver2_2.png");

            _screwdriverTex1 = LoadSpriteWithTopLeftTip(gd, path1, out _screwdriverOrigin1);
            _screwdriverTex2 = LoadSpriteWithTopLeftTip(gd, path2, out _screwdriverOrigin2);

            if (_screwdriverTex1 == null || _screwdriverTex2 == null)
            {
                _screwdriverTex1 ??= CreateProceduralScrewdriverTexture(gd, rotatedSlot: false);
                _screwdriverTex2 ??= CreateProceduralScrewdriverTexture(gd, rotatedSlot: true);
                _screwdriverOrigin1 = new Vector2(2f, 2f);
                _screwdriverOrigin2 = new Vector2(2f, 2f);
            }
        }

        private static string? FindModFile(string modRoot, params string[] fileNames)
        {
            if (string.IsNullOrEmpty(modRoot) || !Directory.Exists(modRoot)) return null;

            foreach (string fileName in fileNames)
            {
                string preferred = Path.Combine(modRoot, "Sprites", "PowerDistributor", fileName);
                if (File.Exists(preferred)) return preferred;

                string secondary = Path.Combine(modRoot, "Sprites", fileName);
                if (File.Exists(secondary)) return secondary;
            }

            foreach (string fileName in fileNames)
            {
                try
                {
                    foreach (string found in Directory.EnumerateFiles(modRoot, fileName, SearchOption.AllDirectories))
                    {
                        return found;
                    }
                }
                catch { }
            }

            return null;
        }

        private static Texture2D? LoadSpriteWithTopLeftTip(GraphicsDevice gd, string? path, out Vector2 topLeftTipOrigin)
        {
            topLeftTipOrigin = Vector2.Zero;
            if (string.IsNullOrEmpty(path) || !File.Exists(path)) return null;

            try
            {
                using FileStream fs = File.OpenRead(path);
                Texture2D tex = Texture2D.FromStream(gd, fs);

                int width = tex.Width;
                int height = tex.Height;
                int pixelCount = width * height;
                var pixels = new Color[pixelCount];
                tex.GetData(pixels);

                bool alreadyHasAlpha = false;
                for (int i = 0; i < pixelCount; i++)
                {
                    if (pixels[i].A < 250) { alreadyHasAlpha = true; break; }
                }

                if (!alreadyHasAlpha)
                {
                    for (int i = 0; i < pixelCount; i++)
                    {
                        Color c = pixels[i];
                        int minChannel = Math.Min(c.R, Math.Min(c.G, c.B));
                        if (minChannel >= 244) pixels[i] = Color.Transparent;
                        else if (minChannel >= 224)
                        {
                            float alpha = 1f - ((minChannel - 224f) / 20f);
                            pixels[i] = new Color((byte)(c.R * alpha), (byte)(c.G * alpha), (byte)(c.B * alpha), (byte)(alpha * 255f));
                        }
                    }
                    tex.SetData(pixels);
                }

                int minDiag = int.MaxValue;
                for (int y = 0; y < height; y++)
                {
                    int rowOffset = y * width;
                    for (int x = 0; x < width; x++)
                    {
                        if (pixels[rowOffset + x].A > 90 && (x + y) < minDiag) minDiag = x + y;
                    }
                }

                if (minDiag < int.MaxValue)
                {
                    double sumX = 0.0, sumY = 0.0;
                    int count = 0;
                    for (int y = 0; y < height; y++)
                    {
                        int rowOffset = y * width;
                        for (int x = 0; x < width; x++)
                        {
                            if (pixels[rowOffset + x].A > 90 && (x + y) <= minDiag + 3)
                            {
                                sumX += x; sumY += y; count++;
                            }
                        }
                    }
                    topLeftTipOrigin = count > 0 ? new Vector2((float)(sumX / count), (float)(sumY / count)) : new Vector2(width * 0.112f, height * 0.175f);
                }
                else
                {
                    topLeftTipOrigin = new Vector2(width * 0.112f, height * 0.175f);
                }

                return tex;
            }
            catch (Exception ex)
            {
                DebugConsole.ThrowError($"[RepairTasksEvolved] Failed to load cursor sprite '{path}': {ex.Message}");
                return null;
            }
        }

        private static Texture2D CreateProceduralScrewdriverTexture(GraphicsDevice gd, bool rotatedSlot)
        {
            const int size = 64;
            var tex = new Texture2D(gd, size, size);
            var pixels = new Color[size * size];

            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float t = ((x + y) / (float)(2 * (size - 1)));
                    float perp = MathF.Abs((x - y) * 0.5f);
                    Color col = Color.Transparent;

                    if (t >= 0.04f && t <= 0.48f)
                    {
                        float maxW = t < 0.14f ? t * 26f + 0.8f : 2.1f;
                        if (perp <= maxW) col = perp > maxW - 0.8f ? new Color(95, 106, 114, 255) : new Color(198, 210, 218, 255);
                    }
                    else if (t > 0.48f && t <= 0.56f && perp <= 6.2f)
                    {
                        col = rotatedSlot ? new Color(150, 162, 172, 255) : new Color(195, 206, 214, 255);
                    }
                    else if (t > 0.56f && t <= 0.92f && perp <= 5.2f)
                    {
                        col = perp > 3.8f ? new Color(110, 62, 18, 255) : new Color(224, 152, 42, 255);
                    }
                    pixels[y * size + x] = col;
                }
            }

            tex.SetData(pixels);
            return tex;
        }

        private Vector2 GetWireOriginAnchor(int wireIndex)
        {
            Rectangle wRect = _wireOrigins[wireIndex];
            return new Vector2(wRect.Right, wRect.Center.Y);
        }

        private Vector2 GetDanglingTipPosition(int wireIndex, Vector2 anchorPos, Rectangle boxRect)
        {
            float sway = MathF.Sin(_animTime * 1.2f + _swayPhases[wireIndex]) * S(0.85f);
            Vector2 jitter = Vector2.Zero;
            if (Context.SubmarineInstability > 0.35f)
            {
                Vector2 rawJitter = Context.MotionTracker.MechanicalJitterPixels * 0.15f;
                float maxJit = S(1.6f);
                jitter = new Vector2(Math.Clamp(rawJitter.X, -maxJit, maxJit), Math.Clamp(rawJitter.Y, -maxJit, maxJit));
            }

            float tipX = anchorPos.X + S(16f) + (wireIndex % 2) * S(4f) + sway + jitter.X;
            float tipY = Math.Min(boxRect.Bottom - S(6f), anchorPos.Y + S(7f) + jitter.Y);
            return new Vector2(tipX, tipY);
        }

        private void GetLayout(Rectangle canvas, out Rectangle scopeRect, out Rectangle busPanelRect, out Rectangle termSwitchRect, out Rectangle testBtn)
        {
            int padX = Si(6);
            int topPad = Si(5);
            scopeRect = new Rectangle(canvas.X + padX, canvas.Y + topPad, canvas.Width - padX * 2, Si(36));

            int btnH = Si(38);
            int bottomY = canvas.Bottom - btnH - Si(5);
            int panelTop = scopeRect.Bottom + Si(4);
            busPanelRect = new Rectangle(canvas.X + padX, panelTop, canvas.Width - padX * 2, Math.Max(Si(58), bottomY - panelTop - Si(6)));

            int innerTop = busPanelRect.Y + Si(5);
            int innerBottom = busPanelRect.Bottom - Si(5);
            int usableH = Math.Max(Si(54), innerBottom - innerTop);
            float rowSpan = usableH / (float)PinCount;

            int rowH = Math.Max(Si(15), Math.Min(Si(21), (int)(rowSpan - Si(3))));
            int leftW = Si(58);
            int rightW = Si(78);

            for (int i = 0; i < PinCount; i++)
            {
                int cy = (int)MathF.Round(innerTop + rowSpan * (i + 0.5f));
                _wireOrigins[i] = new Rectangle(busPanelRect.X + Si(5), cy - rowH / 2, leftW, rowH);
                _termRects[i] = new Rectangle(busPanelRect.Right - Si(5) - rightW, cy - rowH / 2, rightW, rowH);
            }

            int switchW = Si(68);
            termSwitchRect = new Rectangle(canvas.X + padX, bottomY, switchW, btnH);

            string testLabel = T("rte.ui.mon_cab.test", "TEST BUS");
            int testBtnSize = Math.Max(Si(42), btnH + Si(6));
            float textScale = 0.70f * Scale;
            float labelW = MinigameRenderHelpers.MeasureSmallText(testLabel, textScale).X;
            if (labelW <= 1f) labelW = S(90f);

            int testGroupW = testBtnSize + (int)MathF.Ceiling(S(4f) + labelW);
            int testX = Math.Max(termSwitchRect.Right + Si(8), canvas.Right - padX - testGroupW);
            int testCenterY = bottomY + btnH / 2;

            testBtn = new Rectangle(testX, testCenterY - testBtnSize / 2, Math.Max(Si(60), canvas.Right - padX - testX), testBtnSize);
        }
    }
}
#endif