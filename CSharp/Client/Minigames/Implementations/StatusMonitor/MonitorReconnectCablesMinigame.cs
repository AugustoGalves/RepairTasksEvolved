#if CLIENT
using System;
using System.IO;
using System.Reflection;
using Barotrauma;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using RepairTasksEvolved.Client.UI;

namespace RepairTasksEvolved.Client.Minigames.Implementations.StatusMonitor
{
    public sealed class MonitorReconnectCablesMinigame : RepairMinigameBase
    {
        private const int PinCount = 4;
        private const int CurveSegments = 40;
        private const int MaxSparks = 28;

        private struct SparkParticle
        {
            public Vector2 Position;
            public Vector2 Velocity;
            public float Life;
            public float MaxLife;
            public Color Color;
        }

        private static readonly string[] PinLabels = { "D+", "D-", "GND", "SHLD" };
        private static readonly string[] PinSymbols = { "▲", "■", "●", "◆" };
        private static readonly Color[] PinColors =
        {
            new Color(242, 184, 56, 255),  // D+   - Amber Gold
            new Color(72, 198, 235, 255),  // D-   - Cyan Blue
            new Color(165, 175, 185, 255), // GND  - Cool Silver
            new Color(88, 206, 132, 255)   // SHLD - Emerald Green
        };

        private static Texture2D? _pixelTex;
        private static Texture2D? _circleTex;
        private static Texture2D? _screwdriverTex1;
        private static Texture2D? _screwdriverTex2;
        private static Vector2 _screwdriverOrigin1;
        private static Vector2 _screwdriverOrigin2;
        private static bool _cursorTexturesAttempted;

        private static bool _atlasAssetsResolved;
        private static Texture2D? _uiAtlasDevicesTex;
        private static Rectangle _atlasSwitchOffRect;
        private static Rectangle _atlasSwitchOnRect;
        private static Rectangle _atlasRedButtonRect;

        // Reflexão em cache para ocultar o cursor de software do Barotrauma (GUI.MouseCursor / GUI.HideCursor)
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
        private readonly SparkParticle[] _sparks = new SparkParticle[MaxSparks];

        private bool _requiresTermination120Ohm;
        private bool _isTermination120OhmOn;
        private float _switchSlideProgress;
        private int _draggingWire = -1;
        private float _waveAnim;
        private float _animTime;
        private float _screwAnimTimer;
        private bool _cursorHiddenByMinigame;

        protected override void OnInitialize()
        {
            EnsureRenderTextures();
            EnsureCursorTexturesLoaded();
            EnsureGuiCursorReflection();
            EnsureAtlasAssetsResolved();

            for (int i = 0; i < PinCount; i++)
            {
                _terminalOrder[i] = i;
                _connectedToTerminal[i] = -1;
                _screwTightenProgress[i] = 0f;
                _swayPhases[i] = (float)(Rng.NextDouble() * Math.PI * 2.0);
            }

            // Embaralha a ordem dos pinos no conector de destino à direita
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
            _switchSlideProgress = _isTermination120OhmOn ? 1f : 0f;
            _draggingWire = -1;
            _waveAnim = 0f;
            _animTime = 0f;
            _screwAnimTimer = 0f;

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

            float targetSlide = _isTermination120OhmOn ? 1f : 0f;
            _switchSlideProgress = MathHelper.Lerp(_switchSlideProgress, targetSlide, Math.Clamp(deltaTime * 16f, 0f, 1f));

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

            UpdateSparks(deltaTime);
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
                SpawnSparks(contactPos, PinColors[wireIndex], 9);
                Context.Audio.PlayWireSnap();
            }
        }

        protected override void OnConfirmShortcut()
        {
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
            EnsureRenderTextures();
            EnsureAtlasAssetsResolved();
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

                DrawContinuousCable(sb, p0, p1, p2, p3, PinColors[w], wireThickness, isSelected: false, drawLooseFerrule: false);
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
                DrawContinuousCable(sb, p0, p1, p2, p3, PinColors[w], wireThickness, isSelected: hovered, drawLooseFerrule: true);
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

                DrawContinuousCable(sb, p0, p1, p2, p3, PinColors[w], wireThickness, isSelected: true, drawLooseFerrule: true);
            }

            DrawSparks(sb);

            // Alavanca vertical oficial do reator nuclear (UIAtlasDevices.png) + "120Ω"
            DrawTerminationSwitch(sb, termSwitchRect, mousePos);

            // Botão vermelho + texto alinhados na extrema direita
            DrawTestBusButton(
                sb,
                testBtn,
                T("rte.ui.mon_cab.test", "TESTAR BARRAMENTO"),
                mousePos);

            DrawScrewdriverCursor(sb, canvasRect, mousePos);
        }

        private float MeasureLabelWidth(string text, float scale)
        {
            GUIFont? font = GUIStyle.SmallFont ?? GUIStyle.Font;
            if (font == null || string.IsNullOrEmpty(text))
            {
                return S(115f);
            }

            return font.MeasureString(text).X * scale;
        }

        private float GetCenteredTextTopY(string text, float centerY, float scale)
        {
            GUIFont? font = GUIStyle.SmallFont ?? GUIStyle.Font;
            if (font == null || string.IsNullOrEmpty(text))
            {
                return centerY - S(4.5f);
            }

            Vector2 size = font.MeasureString(text) * scale;
            return centerY - size.Y * 0.5f;
        }

        private void DrawTestBusButton(SpriteBatch sb, Rectangle rect, string label, Vector2 mousePos)
        {
            bool hovered = rect.Contains(mousePos);
            int btnSize = Math.Max(Si(42), rect.Height);
            float textScale = 0.70f * Scale;
            float labelW = MeasureLabelWidth(label, textScale);
            float totalGroupW = btnSize + S(4f) + labelW;

            int iconX = Math.Max(rect.X, (int)MathF.Round(rect.Right - totalGroupW));
            var iconRect = new Rectangle(
                iconX,
                rect.Center.Y - btnSize / 2,
                btnSize,
                btnSize);

            Color tint = hovered ? new Color(255, 225, 225, 255) : Color.White;

            if (_uiAtlasDevicesTex != null && !_uiAtlasDevicesTex.IsDisposed &&
                _atlasRedButtonRect.Width > 0 && _atlasRedButtonRect.Height > 0)
            {
                sb.Draw(_uiAtlasDevicesTex, iconRect, _atlasRedButtonRect, tint);
            }
            else
            {
                DrawFilledCircle(sb, iconRect.Center.ToVector2(), btnSize * 0.46f, MinigameRenderHelpers.CriticalRed);
            }

            float textY = GetCenteredTextTopY(label, iconRect.Center.Y, textScale);
            Color textCol = hovered ? Color.White : new Color(255, 208, 208, 255);
            MinigameRenderHelpers.DrawLeftText(
                sb,
                label,
                new Vector2(iconRect.Right + S(4f), textY),
                textCol,
                textScale);
        }

        private void DrawTerminationSwitch(SpriteBatch sb, Rectangle rect, Vector2 mousePos)
        {
            bool hovered = rect.Contains(mousePos);
            Rectangle srcRect = _isTermination120OhmOn ? _atlasSwitchOnRect : _atlasSwitchOffRect;

            // Alinha os dois sprites pela cápsula estacionária no atlas para que o trilho nunca se mova
            int trackAtlasTop = (_atlasSwitchOnRect.Width > 0 && _atlasSwitchOffRect.Width > 0)
                ? Math.Max(_atlasSwitchOnRect.Y, _atlasSwitchOffRect.Y)
                : srcRect.Y;
            int trackAtlasBottom = (_atlasSwitchOnRect.Width > 0 && _atlasSwitchOffRect.Width > 0)
                ? Math.Max(trackAtlasTop + 10, Math.Min(_atlasSwitchOnRect.Bottom, _atlasSwitchOffRect.Bottom))
                : srcRect.Bottom;
            int trackAtlasH = Math.Max(1, trackAtlasBottom - trackAtlasTop);

            float trackRenderH = Math.Max(Si(28), rect.Height * 0.80f);
            float pixelScale = trackRenderH / trackAtlasH;

            int maxSpriteW = Math.Max(_atlasSwitchOnRect.Width, _atlasSwitchOffRect.Width);
            if (maxSpriteW <= 0)
            {
                maxSpriteW = 40;
            }

            float trackSlotW = maxSpriteW * pixelScale;
            float trackCenterX = rect.X + S(2f) + trackSlotW * 0.5f;
            float trackRenderTop = rect.Center.Y - trackRenderH * 0.5f;

            int drawW = Math.Max(Si(11), (int)MathF.Round(srcRect.Width * pixelScale));
            int drawH = Math.Max(Si(32), (int)MathF.Round(srcRect.Height * pixelScale));
            int topOverhangAtlas = Math.Max(0, trackAtlasTop - srcRect.Y);
            int drawX = (int)MathF.Round(trackCenterX - drawW * 0.5f);
            int drawY = (int)MathF.Round(trackRenderTop - topOverhangAtlas * pixelScale);

            var leverRect = new Rectangle(drawX, drawY, drawW, drawH);
            Color tint = hovered ? new Color(255, 252, 244, 255) : Color.White;

            if (_uiAtlasDevicesTex != null && !_uiAtlasDevicesTex.IsDisposed &&
                srcRect.Width > 0 && srcRect.Height > 0)
            {
                sb.Draw(_uiAtlasDevicesTex, leverRect, srcRect, tint);
            }

            const string ohmText = "120Ω";
            float textScale = 0.70f * Scale;
            float textY = GetCenteredTextTopY(ohmText, rect.Center.Y, textScale);
            float textX = trackCenterX + trackSlotW * 0.5f + S(6f);

            Color labelCol = hovered
                ? Color.White
                : (_isTermination120OhmOn ? MinigameRenderHelpers.TextPrimary : MinigameRenderHelpers.TextMuted);

            MinigameRenderHelpers.DrawLeftText(
                sb,
                ohmText,
                new Vector2(textX, textY),
                labelCol,
                textScale);
        }

        private static void EnsureAtlasAssetsResolved()
        {
            if (_atlasAssetsResolved)
            {
                return;
            }
            _atlasAssetsResolved = true;

            GraphicsDevice? gd = GameMain.Instance?.GraphicsDevice;
            if (gd == null)
            {
                return;
            }

            string[] candidatePaths =
            {
                Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Content", "UI", "UIAtlasDevices.png"),
                Path.Combine("Content", "UI", "UIAtlasDevices.png")
            };

            foreach (string path in candidatePaths)
            {
                if (!File.Exists(path))
                {
                    continue;
                }

                try
                {
                    using FileStream fs = File.OpenRead(path);
                    Texture2D tex = Texture2D.FromStream(gd, fs);
                    ComputeAtlasLeverRects(tex, out Rectangle offRect, out Rectangle onRect);
                    Rectangle redBtnRect = ComputeAtlasRedButtonRect(tex);

                    _uiAtlasDevicesTex = tex;
                    _atlasSwitchOffRect = offRect;
                    _atlasSwitchOnRect = onRect;
                    _atlasRedButtonRect = redBtnRect;
                    break;
                }
                catch
                {
                }
            }
        }

        private static void ComputeAtlasLeverRects(
            Texture2D atlas,
            out Rectangle offRect,
            out Rectangle onRect)
        {
            int w = atlas.Width;
            int h = atlas.Height;

            // Alavanca vertical oficial do reator nuclear (SwitchVertical no UIAtlasDevices.png):
            // Esquerda (x: 0.593..0.639, y: 0.280..0.402) = alavanca para CIMA (ON / 120Ω ativo)
            // Direita  (x: 0.641..0.690, y: 0.286..0.409) = alavanca para BAIXO (OFF / 120Ω inativo)
            int onLeft = (int)MathF.Floor(w * 0.593f);
            int onRight = (int)MathF.Floor(w * 0.639f);
            Rectangle onSearchWindow = ClampToTexture(
                new Rectangle(
                    onLeft,
                    (int)MathF.Floor(h * 0.280f),
                    Math.Max(16, onRight - onLeft),
                    Math.Max(32, (int)MathF.Ceiling(h * 0.122f))),
                w, h);

            int offLeft = (int)MathF.Floor(w * 0.641f);
            int offRight = (int)MathF.Floor(w * 0.690f);
            Rectangle offSearchWindow = ClampToTexture(
                new Rectangle(
                    offLeft,
                    (int)MathF.Floor(h * 0.286f),
                    Math.Max(16, offRight - offLeft),
                    Math.Max(32, (int)MathF.Ceiling(h * 0.123f))),
                w, h);

            onRect = FindTightAlphaBounds(atlas, onSearchWindow, onSearchWindow);
            offRect = FindTightAlphaBounds(atlas, offSearchWindow, offSearchWindow);
        }

        private static Rectangle ComputeAtlasRedButtonRect(Texture2D atlas)
        {
            int w = atlas.Width;
            int h = atlas.Height;

            // Botão circular vermelho com aro metálico no canto superior direito do UIAtlasDevices.png
            Rectangle searchWindow = ClampToTexture(
                new Rectangle(
                    (int)MathF.Floor(w * 0.830f),
                    (int)MathF.Floor(h * 0.155f),
                    Math.Max(28, (int)MathF.Ceiling(w * 0.150f)),
                    Math.Max(28, (int)MathF.Ceiling(h * 0.155f))),
                w, h);

            return FindTightAlphaBounds(atlas, searchWindow, searchWindow);
        }

        private static Rectangle FindTightAlphaBounds(Texture2D tex, Rectangle searchWindow, Rectangle fallback)
        {
            try
            {
                int texW = tex.Width;
                int texH = tex.Height;
                Rectangle win = ClampToTexture(searchWindow, texW, texH);
                var data = new Color[win.Width * win.Height];
                tex.GetData(0, win, data, 0, data.Length);

                int minX = win.Width;
                int minY = win.Height;
                int maxX = -1;
                int maxY = -1;

                for (int y = 0; y < win.Height; y++)
                {
                    int rowOffset = y * win.Width;
                    for (int x = 0; x < win.Width; x++)
                    {
                        if (data[rowOffset + x].A > 15)
                        {
                            if (x < minX) minX = x;
                            if (x > maxX) maxX = x;
                            if (y < minY) minY = y;
                            if (y > maxY) maxY = y;
                        }
                    }
                }

                if (maxX >= minX && maxY >= minY)
                {
                    return new Rectangle(
                        win.X + minX,
                        win.Y + minY,
                        (maxX - minX) + 1,
                        (maxY - minY) + 1);
                }
            }
            catch
            {
            }

            return fallback;
        }

        private static Rectangle ClampToTexture(Rectangle rect, int texW, int texH)
        {
            int x = Math.Clamp(rect.X, 0, Math.Max(0, texW - 1));
            int y = Math.Clamp(rect.Y, 0, Math.Max(0, texH - 1));
            int width = Math.Clamp(rect.Width, 1, Math.Max(1, texW - x));
            int height = Math.Clamp(rect.Height, 1, Math.Max(1, texH - y));
            return new Rectangle(x, y, width, height);
        }

        private void DrawSourceBoot(SpriteBatch sb, int wireIndex, Vector2 mousePos)
        {
            Rectangle wRect = _wireOrigins[wireIndex];
            Color col = PinColors[wireIndex];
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
                col,
                0.66f * Scale);
        }

        private void DrawDestinationHeader(SpriteBatch sb, int slot, Vector2 mousePos)
        {
            int pinIdx = _terminalOrder[slot];
            Rectangle tRect = _termRects[slot];
            Color col = PinColors[pinIdx];
            bool occupied = IsSlotOccupied(slot);
            bool hovered = _draggingWire >= 0 && tRect.Contains(mousePos);

            Color border = hovered
                ? MinigameRenderHelpers.CyanTelemetry
                : (occupied ? MinigameRenderHelpers.BorderHighlight : col);

            MinigameRenderHelpers.DrawPanelBox(sb, tRect, MinigameRenderHelpers.ChassisHeader, border, 1);

            var jawRect = new Rectangle(tRect.X + Si(2), tRect.Y + Si(3), Si(6), tRect.Height - Si(6));
            GUI.DrawRectangle(sb, jawRect, occupied ? new Color(150, 178, 194, 255) : new Color(56, 68, 76, 255), isFilled: true);

            Vector2 screwCenter = new Vector2(tRect.X + Si(14), tRect.Center.Y);
            float screwRadius = S(4.4f);
            float tighten = _screwTightenProgress[slot];
            float slotAngle = MathHelper.Lerp(MathHelper.PiOver4, 0f, tighten);

            DrawFilledCircle(sb, screwCenter, screwRadius + S(0.8f), new Color(12, 16, 20, 255));
            DrawFilledCircle(sb, screwCenter, screwRadius, occupied ? new Color(175, 192, 204, 255) : new Color(116, 130, 140, 255));

            if (_pixelTex != null)
            {
                Color slotColor = new Color(24, 30, 36, 255);
                float slotLen = screwRadius * 1.45f;
                float slotThick = Math.Max(1.1f, S(1.25f));
                Vector2 slotOrigin = new Vector2(0.5f, 0.5f);

                sb.Draw(_pixelTex, screwCenter, null, slotColor, slotAngle, slotOrigin, new Vector2(slotLen, slotThick), SpriteEffects.None, 0f);
                sb.Draw(_pixelTex, screwCenter, null, slotColor, slotAngle + MathHelper.PiOver2, slotOrigin, new Vector2(slotLen, slotThick), SpriteEffects.None, 0f);
            }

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
                col,
                0.60f * Scale);
        }

        private void DrawOscilloscopeDisplay(SpriteBatch sb, Rectangle outerRect)
        {
            MinigameRenderHelpers.DrawPanelBox(sb, outerRect, new Color(18, 24, 28, 255), MinigameRenderHelpers.BorderSteel, 1);

            var screen = new Rectangle(outerRect.X + 2, outerRect.Y + 2, Math.Max(8, outerRect.Width - 4), Math.Max(8, outerRect.Height - 4));
            GUI.DrawRectangle(sb, screen, new Color(5, 13, 16, 255), isFilled: true);

            Color scanlineCol = new Color(10, 24, 28, 120);
            for (int y = screen.Y + 2; y < screen.Bottom - 1; y += 3)
            {
                GUI.DrawLine(sb, new Vector2(screen.X + 1, y), new Vector2(screen.Right - 1, y), scanlineCol, 1);
            }

            Color gridCol = new Color(18, 46, 52, 130);
            Color axisCol = new Color(28, 68, 76, 185);
            const int hDivs = 8;
            const int vDivs = 4;

            for (int i = 1; i < hDivs; i++)
            {
                int gx = screen.X + (screen.Width * i) / hDivs;
                bool isCenter = i == hDivs / 2;
                GUI.DrawLine(sb, new Vector2(gx, screen.Y + 1), new Vector2(gx, screen.Bottom - 1), isCenter ? axisCol : gridCol, 1);
            }

            for (int j = 1; j < vDivs; j++)
            {
                int gy = screen.Y + (screen.Height * j) / vDivs;
                bool isCenter = j == vDivs / 2;
                GUI.DrawLine(sb, new Vector2(screen.X + 1, gy), new Vector2(screen.Right - 1, gy), isCenter ? axisCol : gridCol, 1);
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

            Color hudCol = new Color(75, 130, 140, 210);
            MinigameRenderHelpers.DrawLeftText(sb, "CH1: RS-485", new Vector2(screen.X + S(4), screen.Y + S(1)), hudCol, 0.46f * Scale);

            string trigText = dataOk ? "TRIG: AUTO" : "NO SYNC";
            float trigOffset = dataOk ? S(46f) : S(38f);
            MinigameRenderHelpers.DrawLeftText(
                sb,
                trigText,
                new Vector2(screen.Right - trigOffset, screen.Y + S(1)),
                dataOk ? hudCol : MinigameRenderHelpers.CriticalRed * 0.85f,
                0.46f * Scale);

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
                    float baseLevel;
                    if (frac < edgeWidth)
                    {
                        baseLevel = MathHelper.Lerp(1f, -1f, frac / edgeWidth);
                    }
                    else if (frac < 0.5f)
                    {
                        baseLevel = -1f;
                    }
                    else if (frac < 0.5f + edgeWidth)
                    {
                        baseLevel = MathHelper.Lerp(-1f, 1f, (frac - 0.5f) / edgeWidth);
                    }
                    else
                    {
                        baseLevel = 1f;
                    }

                    yVal = baseLevel * amp;

                    if (!impedanceOk)
                    {
                        if (frac >= edgeWidth && frac < 0.5f)
                        {
                            float dt = frac - edgeWidth;
                            float ring = MathF.Exp(-dt * 14f) * MathF.Sin(dt * 95f);
                            yVal -= ring * (amp * 0.52f);
                        }
                        else if (frac >= 0.5f + edgeWidth)
                        {
                            float dt = frac - (0.5f + edgeWidth);
                            float ring = MathF.Exp(-dt * 14f) * MathF.Sin(dt * 95f);
                            yVal += ring * (amp * 0.52f);
                        }
                    }
                }

                float clampedY = Math.Clamp(midY + yVal, screen.Y + 2f, screen.Bottom - 2f);
                tracePoints[i] = new Vector2(x, clampedY);
            }

            DrawOscilloscopeTracePass(sb, tracePoints, Math.Max(3.4f, S(3.8f)), outerGlow);
            DrawOscilloscopeTracePass(sb, tracePoints, Math.Max(1.9f, S(2.1f)), innerGlow);
            DrawOscilloscopeTracePass(sb, tracePoints, Math.Max(1.1f, S(1.15f)), hotCore);

            Vector2 lastPt = tracePoints[steps];
            DrawFilledCircle(sb, lastPt, S(2.6f), outerGlow);
            DrawFilledCircle(sb, lastPt, S(1.3f), Color.White);
        }

        private static void DrawOscilloscopeTracePass(
            SpriteBatch sb,
            ReadOnlySpan<Vector2> points,
            float thickness,
            Color color)
        {
            if (points.Length < 2)
            {
                return;
            }

            Texture2D? pixel = _pixelTex;
            Texture2D? circle = _circleTex;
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

            if (circle != null)
            {
                DrawFilledCircle(sb, circle, points[0], radius, color);
            }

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

                if (circle != null)
                {
                    DrawFilledCircle(sb, circle, b, radius, color);
                }
            }
        }

        private void DrawContinuousCable(
            SpriteBatch sb,
            Vector2 p0,
            Vector2 p1,
            Vector2 p2,
            Vector2 p3,
            Color jacketColor,
            float thickness,
            bool isSelected,
            bool drawLooseFerrule)
        {
            Texture2D? pixel = _pixelTex;
            Texture2D? circle = _circleTex;
            if (pixel == null || circle == null)
            {
                return;
            }

            float outerThickness = thickness + Math.Max(1.8f, S(2.0f));
            float shadowThickness = outerThickness + Math.Max(1.4f, S(1.5f));
            float highlightThickness = Math.Max(1.3f, thickness * 0.28f);

            Color shadowColor = new Color(5, 8, 12, 140);
            Color casingColor = isSelected ? new Color(220, 245, 255, 255) : new Color(11, 15, 20, 255);
            Color highlightColor = Color.Lerp(jacketColor, Color.White, 0.52f) * 0.75f;

            Vector2 shadowOffset = new Vector2(0f, S(2.0f));
            Vector2 highlightOffset = new Vector2(0f, -thickness * 0.22f);

            DrawBezierPass(sb, pixel, circle, p0 + shadowOffset, p1 + shadowOffset, p2 + shadowOffset, p3 + shadowOffset, shadowThickness, shadowColor);
            DrawBezierPass(sb, pixel, circle, p0, p1, p2, p3, outerThickness, casingColor);
            DrawBezierPass(sb, pixel, circle, p0, p1, p2, p3, thickness, jacketColor);
            DrawBezierPass(sb, pixel, circle, p0 + highlightOffset, p1 + highlightOffset, p2 + highlightOffset, p3 + highlightOffset, highlightThickness, highlightColor);

            if (drawLooseFerrule)
            {
                Vector2 tangent = p3 - EvaluateCubicBezier(p0, p1, p2, p3, 0.90f);
                if (tangent.LengthSquared() < 0.0001f)
                {
                    tangent = Vector2.UnitX;
                }
                else
                {
                    tangent.Normalize();
                }

                float angle = MathF.Atan2(tangent.Y, tangent.X);
                float ferruleLen = S(5.8f);
                float copperLen = S(3.5f);
                Vector2 copperStart = p3 + tangent * (ferruleLen * 0.75f);
                Vector2 origin = new Vector2(0f, 0.5f);

                sb.Draw(pixel, copperStart, null, new Color(228, 146, 74, 255), angle, origin, new Vector2(copperLen, thickness * 0.54f), SpriteEffects.None, 0f);
                sb.Draw(pixel, p3, null, new Color(188, 202, 212, 255), angle, origin, new Vector2(ferruleLen, thickness * 0.86f), SpriteEffects.None, 0f);

                if (isSelected)
                {
                    DrawFilledCircle(sb, circle, p3, thickness * 1.25f, new Color(110, 235, 255, 85));
                }
            }
        }

        private static void DrawBezierPass(
            SpriteBatch sb,
            Texture2D pixel,
            Texture2D circle,
            Vector2 p0,
            Vector2 p1,
            Vector2 p2,
            Vector2 p3,
            float thickness,
            Color color)
        {
            Vector2 prev = p0;
            Vector2 origin = new Vector2(0f, 0.5f);
            DrawFilledCircle(sb, circle, prev, thickness * 0.5f, color);

            for (int step = 1; step <= CurveSegments; step++)
            {
                float t = step / (float)CurveSegments;
                Vector2 curr = EvaluateCubicBezier(p0, p1, p2, p3, t);
                Vector2 delta = curr - prev;
                float len = delta.Length();

                if (len > 0.05f)
                {
                    float angle = MathF.Atan2(delta.Y, delta.X);
                    sb.Draw(pixel, prev, null, color, angle, origin, new Vector2(len + 0.35f, thickness), SpriteEffects.None, 0f);
                    DrawFilledCircle(sb, circle, curr, thickness * 0.5f, color);
                }

                prev = curr;
            }
        }

        private static Vector2 EvaluateCubicBezier(Vector2 p0, Vector2 p1, Vector2 p2, Vector2 p3, float t)
        {
            float u = 1f - t;
            float tt = t * t;
            float uu = u * u;
            float uuu = uu * u;
            float ttt = tt * t;

            return (uuu * p0)
                 + (3f * uu * t * p1)
                 + (3f * u * tt * p2)
                 + (ttt * p3);
        }

        private void DrawScrewdriverCursor(SpriteBatch sb, Rectangle canvasRect, Vector2 mousePos)
        {
            if (!canvasRect.Contains(mousePos))
            {
                return;
            }

            bool useSecondFrame = _screwAnimTimer > 0f && (((int)(_screwAnimTimer / 0.065f)) % 2 == 1);
            Texture2D? tex = useSecondFrame
                ? (_screwdriverTex2 ?? _screwdriverTex1)
                : (_screwdriverTex1 ?? _screwdriverTex2);

            if (tex == null)
            {
                return;
            }

            Vector2 origin = useSecondFrame && _screwdriverTex2 != null
                ? _screwdriverOrigin2
                : _screwdriverOrigin1;

            Vector2 shaftDir = new Vector2(-0.82f, -0.57f);
            Vector2 animOffset = Vector2.Zero;
            float animRot = 0f;

            if (_screwAnimTimer > 0f)
            {
                float thrust = useSecondFrame ? S(2.2f) : -S(0.8f);
                animOffset = shaftDir * thrust;
                animRot = useSecondFrame ? -0.04f : 0.03f;
            }

            float targetWidthPx = S(54f);
            float spriteScale = targetWidthPx / Math.Max(1, tex.Width);

            sb.Draw(
                tex,
                mousePos + animOffset + new Vector2(S(2f), S(3.5f)),
                null,
                new Color(0, 0, 0, 115),
                animRot,
                origin,
                spriteScale,
                SpriteEffects.None,
                0f);

            sb.Draw(
                tex,
                mousePos + animOffset,
                null,
                Color.White,
                animRot,
                origin,
                spriteScale,
                SpriteEffects.None,
                0f);
        }

        private void SpawnSparks(Vector2 origin, Color baseColor, int count)
        {
            int spawned = 0;
            for (int i = 0; i < MaxSparks && spawned < count; i++)
            {
                if (_sparks[i].Life <= 0f)
                {
                    double angle = Rng.NextDouble() * Math.PI * 2.0;
                    float speed = (float)(35.0 + Rng.NextDouble() * 115.0) * Scale;
                    float life = (float)(0.18 + Rng.NextDouble() * 0.24);

                    _sparks[i] = new SparkParticle
                    {
                        Position = origin,
                        Velocity = new Vector2((float)Math.Cos(angle) * speed, (float)Math.Sin(angle) * speed - S(25f)),
                        Life = life,
                        MaxLife = life,
                        Color = Color.Lerp(baseColor, Color.White, 0.45f)
                    };
                    spawned++;
                }
            }
        }

        private void UpdateSparks(float deltaTime)
        {
            for (int i = 0; i < MaxSparks; i++)
            {
                if (_sparks[i].Life > 0f)
                {
                    _sparks[i].Life -= deltaTime;
                    _sparks[i].Position += _sparks[i].Velocity * deltaTime;
                    _sparks[i].Velocity.Y += 210f * deltaTime;
                    _sparks[i].Velocity *= 0.96f;
                }
            }
        }

        private void DrawSparks(SpriteBatch sb)
        {
            if (_circleTex == null)
            {
                return;
            }

            for (int i = 0; i < MaxSparks; i++)
            {
                if (_sparks[i].Life <= 0f)
                {
                    continue;
                }

                float alpha = Math.Clamp(_sparks[i].Life / Math.Max(0.01f, _sparks[i].MaxLife), 0f, 1f);
                DrawFilledCircle(sb, _sparks[i].Position, S(2.0f) * alpha + 0.8f, _sparks[i].Color * alpha);
            }
        }

        private static void DrawFilledCircle(SpriteBatch sb, Vector2 center, float radius, Color color)
        {
            if (_circleTex == null || radius <= 0.1f)
            {
                return;
            }

            DrawFilledCircle(sb, _circleTex, center, radius, color);
        }

        private static void DrawFilledCircle(SpriteBatch sb, Texture2D circle, Vector2 center, float radius, Color color)
        {
            if (radius <= 0.1f)
            {
                return;
            }

            float diameter = radius * 2f;
            float scale = diameter / circle.Width;
            sb.Draw(
                circle,
                center,
                null,
                color,
                0f,
                new Vector2(circle.Width * 0.5f, circle.Height * 0.5f),
                scale,
                SpriteEffects.None,
                0f);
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
            catch
            {
            }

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
            catch
            {
            }
        }

        private static void EnsureGuiCursorReflection()
        {
            if (_guiCursorReflectionInitialized)
            {
                return;
            }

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
            catch
            {
            }
        }

        private static void EnsureRenderTextures()
        {
            GraphicsDevice? gd = GameMain.Instance?.GraphicsDevice;
            if (gd == null)
            {
                return;
            }

            if (_pixelTex == null || _pixelTex.IsDisposed)
            {
                _pixelTex = new Texture2D(gd, 1, 1);
                _pixelTex.SetData(new[] { Color.White });
            }

            if (_circleTex == null || _circleTex.IsDisposed)
            {
                const int size = 32;
                _circleTex = new Texture2D(gd, size, size);
                var data = new Color[size * size];
                float center = (size - 1) * 0.5f;
                float maxR = size * 0.5f - 1f;

                for (int y = 0; y < size; y++)
                {
                    for (int x = 0; x < size; x++)
                    {
                        float dist = Vector2.Distance(new Vector2(x, y), new Vector2(center, center));
                        float alpha = Math.Clamp(maxR - dist + 0.5f, 0f, 1f);
                        data[y * size + x] = new Color((byte)255, (byte)255, (byte)255, (byte)(alpha * 255f));
                    }
                }

                _circleTex.SetData(data);
            }
        }

        private static void EnsureCursorTexturesLoaded()
        {
            if (_cursorTexturesAttempted &&
                _screwdriverTex1 != null && !_screwdriverTex1.IsDisposed &&
                _screwdriverTex2 != null && !_screwdriverTex2.IsDisposed)
            {
                return;
            }

            _cursorTexturesAttempted = true;
            GraphicsDevice? gd = GameMain.Instance?.GraphicsDevice;
            if (gd == null)
            {
                return;
            }

            string modRoot = ResolveModRootDirectory();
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

        private static string ResolveModRootDirectory()
        {
            try
            {
                string? fallbackByName = null;
                foreach (ContentPackage pkg in ContentPackageManager.EnabledPackages.All)
                {
                    if (pkg == null || string.IsNullOrEmpty(pkg.Path)) continue;
                    string? dir = Path.GetDirectoryName(Path.GetFullPath(pkg.Path));
                    if (string.IsNullOrEmpty(dir) || !Directory.Exists(dir)) continue;

                    if (File.Exists(Path.Combine(dir, "Sprites", "PowerDistributor", "Screwdriver.png")) ||
                        File.Exists(Path.Combine(dir, "Sprites", "PowerDistributor", "Screwdriver_2.png")) ||
                        File.Exists(Path.Combine(dir, "CSharp", "Client", "Minigames", "Implementations", "StatusMonitor", "MonitorReconnectCablesMinigame.cs")))
                    {
                        return dir;
                    }

                    if (fallbackByName == null &&
                        (pkg.Name.IndexOf("Repair Tasks Evolved", StringComparison.OrdinalIgnoreCase) >= 0 ||
                         pkg.Path.IndexOf("RTE", StringComparison.OrdinalIgnoreCase) >= 0))
                    {
                        fallbackByName = dir;
                    }
                }

                if (fallbackByName != null)
                {
                    return fallbackByName;
                }
            }
            catch
            {
            }

            return Directory.GetCurrentDirectory();
        }

        private static string? FindModFile(string modRoot, params string[] fileNames)
        {
            if (string.IsNullOrEmpty(modRoot) || !Directory.Exists(modRoot))
            {
                return null;
            }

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
                catch
                {
                }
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
                    if (pixels[i].A < 250)
                    {
                        alreadyHasAlpha = true;
                        break;
                    }
                }

                if (!alreadyHasAlpha)
                {
                    for (int i = 0; i < pixelCount; i++)
                    {
                        Color c = pixels[i];
                        int minChannel = Math.Min(c.R, Math.Min(c.G, c.B));
                        if (minChannel >= 244)
                        {
                            pixels[i] = Color.Transparent;
                        }
                        else if (minChannel >= 224)
                        {
                            float alpha = 1f - ((minChannel - 224f) / 20f);
                            pixels[i] = new Color(
                                (byte)(c.R * alpha),
                                (byte)(c.G * alpha),
                                (byte)(c.B * alpha),
                                (byte)(alpha * 255f));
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
                        if (pixels[rowOffset + x].A > 90)
                        {
                            int diag = x + y;
                            if (diag < minDiag)
                            {
                                minDiag = diag;
                            }
                        }
                    }
                }

                if (minDiag < int.MaxValue)
                {
                    double sumX = 0.0;
                    double sumY = 0.0;
                    int count = 0;

                    for (int y = 0; y < height; y++)
                    {
                        int rowOffset = y * width;
                        for (int x = 0; x < width; x++)
                        {
                            if (pixels[rowOffset + x].A > 90 && (x + y) <= minDiag + 3)
                            {
                                sumX += x;
                                sumY += y;
                                count++;
                            }
                        }
                    }

                    topLeftTipOrigin = count > 0
                        ? new Vector2((float)(sumX / count), (float)(sumY / count))
                        : new Vector2(width * 0.112f, height * 0.175f);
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
                        if (perp <= maxW)
                        {
                            col = perp > maxW - 0.8f ? new Color(95, 106, 114, 255) : new Color(198, 210, 218, 255);
                        }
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
                jitter = new Vector2(
                    Math.Clamp(rawJitter.X, -maxJit, maxJit),
                    Math.Clamp(rawJitter.Y, -maxJit, maxJit));
            }

            float tipX = anchorPos.X + S(16f) + (wireIndex % 2) * S(4f) + sway + jitter.X;
            float tipY = Math.Min(boxRect.Bottom - S(6f), anchorPos.Y + S(7f) + jitter.Y);
            return new Vector2(tipX, tipY);
        }

        private void GetLayout(
            Rectangle canvas,
            out Rectangle scopeRect,
            out Rectangle busPanelRect,
            out Rectangle termSwitchRect,
            out Rectangle testBtn)
        {
            int padX = Si(6);
            int topPad = Si(5);
            scopeRect = new Rectangle(canvas.X + padX, canvas.Y + topPad, canvas.Width - padX * 2, Si(36));

            int btnH = Si(38);
            int bottomY = canvas.Bottom - btnH - Si(5);
            int panelTop = scopeRect.Bottom + Si(4);
            busPanelRect = new Rectangle(
                canvas.X + padX,
                panelTop,
                canvas.Width - padX * 2,
                Math.Max(Si(58), bottomY - panelTop - Si(6)));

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

            string testLabel = T("rte.ui.mon_cab.test", "TESTAR BARRAMENTO");
            int testBtnSize = Math.Max(Si(42), btnH + Si(6));
            float textScale = 0.70f * Scale;
            float labelW = MeasureLabelWidth(testLabel, textScale);
            int testGroupW = testBtnSize + (int)MathF.Ceiling(S(4f) + labelW);
            int testX = Math.Max(termSwitchRect.Right + Si(8), canvas.Right - padX - testGroupW);
            int testCenterY = bottomY + btnH / 2;

            testBtn = new Rectangle(
                testX,
                testCenterY - testBtnSize / 2,
                Math.Max(Si(60), canvas.Right - padX - testX),
                testBtnSize);
        }
    }
}
#endif