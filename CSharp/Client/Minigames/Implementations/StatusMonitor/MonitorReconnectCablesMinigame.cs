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

            StatusReadout = _requiresTermination120Ohm
                ? T("rte.ui.mon_cab.status_eol", "BUS: END OF LINE")
                : T("rte.ui.mon_cab.status_stub", "BUS: STUB DROP");
        }

        public override void Update(float deltaTime, Rectangle canvasRect, Vector2 mousePos)
        {
            _animTime += deltaTime;
            _waveAnim += deltaTime * 7.5f;

            if (_screwAnimTimer > 0f)
            {
                _screwAnimTimer = Math.Max(0f, _screwAnimTimer - deltaTime);
            }

            // Suaviza o deslize do atuador da chave 120Ω
            float targetSlide = _isTermination120OhmOn ? 1f : 0f;
            _switchSlideProgress = MathHelper.Lerp(_switchSlideProgress, targetSlide, Math.Clamp(deltaTime * 16f, 0f, 1f));

            // Atualiza o aperto dos parafusos Phillips nos bornes ocupados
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

            // Permite agarrar o conector de origem à esquerda ou a ponteira curta do fio solto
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
            UpdateCursorVisibility(canvasRect, mousePos);
            GetLayout(canvasRect, out Rectangle scopeRect, out Rectangle busPanelRect, out Rectangle termSwitchRect, out Rectangle testBtn);

            // Topologia exigida no topo esquerdo + chave seletora industrial 120Ω no topo direito
            string topoText = _requiresTermination120Ohm
                ? T("rte.ui.mon_cab.topo_eol", "END OF LINE (120Ω)")
                : T("rte.ui.mon_cab.topo_stub", "STUB DROP (NO 120Ω)");
            MinigameRenderHelpers.DrawLeftText(
                sb,
                topoText,
                new Vector2(canvasRect.X + S(6), canvasRect.Y + S(6)),
                MinigameRenderHelpers.AmberAlert,
                0.66f * Scale);

            DrawTerminationSwitch(sb, termSwitchRect, mousePos);

            // Osciloscópio de integridade do barramento RS-485
            DrawOscilloscopeDisplay(sb, scopeRect);

            // Chassi recuado da área de cabeamento
            MinigameRenderHelpers.DrawPanelBox(sb, busPanelRect, MinigameRenderHelpers.RecessBg, MinigameRenderHelpers.BorderSteel, 1);
            DrawChassisCornerBolts(sb, busPanelRect);

            // Trilha central sutil no fundo do chassi
            Color traceBg = new Color(22, 34, 42, 180);
            int midX = busPanelRect.Center.X;
            GUI.DrawRectangle(sb, new Rectangle(midX - 1, busPanelRect.Y + Si(8), 2, busPanelRect.Height - Si(16)), traceBg, isFilled: true);

            // 1. Conectores de destino à direita (com parafusos Phillips)
            for (int slot = 0; slot < PinCount; slot++)
            {
                DrawDestinationHeader(sb, slot, mousePos);
            }

            // 2. Conectores de origem à esquerda
            for (int w = 0; w < PinCount; w++)
            {
                DrawSourceBoot(sb, w, mousePos);
            }

            // 3. Cabos contínuos em arco Bézier (conectados -> rabichos soltos -> fio sendo arrastado)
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

            // 4. Partículas de faísca ao encaixar
            DrawSparks(sb);

            // 5. Botão de validação do barramento
            MinigameRenderHelpers.DrawActionButton(
                sb,
                testBtn,
                T("rte.ui.mon_cab.test", "TEST BUS"),
                mousePos,
                MinigameRenderHelpers.CyanTelemetry);

            // 6. Cursor customizado da chave de fenda por cima de todos os elementos
            DrawScrewdriverCursor(sb, canvasRect, mousePos);
        }

        private void DrawTerminationSwitch(SpriteBatch sb, Rectangle rect, Vector2 mousePos)
        {
            bool hovered = rect.Contains(mousePos);
            Color housingBorder = hovered
                ? MinigameRenderHelpers.BorderHighlight
                : (_isTermination120OhmOn ? MinigameRenderHelpers.CyanTelemetry : MinigameRenderHelpers.BorderSteel);

            // Carcaça metálica externa do módulo seletor
            MinigameRenderHelpers.DrawPanelBox(sb, rect, new Color(20, 27, 33, 255), housingBorder, 1);

            // Faixa superior de destaque sutil na carcaça
            GUI.DrawRectangle(
                sb,
                new Rectangle(rect.X + 1, rect.Y + 1, rect.Width - 2, Math.Max(1, Si(2))),
                new Color(46, 58, 68, 190),
                isFilled: true);

            // LED de estado + etiqueta serigrafada "120Ω" à esquerda
            Vector2 ledPos = new Vector2(rect.X + S(7), rect.Center.Y);
            MinigameRenderHelpers.DrawStatusLed(
                sb,
                ledPos,
                S(2.4f),
                _isTermination120OhmOn ? MinigameRenderHelpers.CyanTelemetry : new Color(48, 56, 64, 255),
                _isTermination120OhmOn);

            MinigameRenderHelpers.DrawLeftText(
                sb,
                "120Ω",
                new Vector2(rect.X + S(13), rect.Y + S(3.5f)),
                _isTermination120OhmOn ? MinigameRenderHelpers.TextPrimary : MinigameRenderHelpers.TextMuted,
                0.60f * Scale);

            // Trilho recuado da chave deslizante à direita
            int trackW = Si(40);
            int trackH = rect.Height - Si(6);
            var trackRect = new Rectangle(rect.Right - trackW - Si(3), rect.Y + Si(3), trackW, trackH);
            MinigameRenderHelpers.DrawPanelBox(sb, trackRect, new Color(10, 14, 18, 255), new Color(44, 54, 62, 255), 1);

            // Atuador metálico deslizante (esquerda = OFF, direita = ON)
            int thumbW = Math.Max(Si(18), trackW / 2);
            int maxTravel = Math.Max(0, trackW - thumbW - 2);
            int thumbX = trackRect.X + 1 + (int)MathF.Round(maxTravel * _switchSlideProgress);
            var thumbRect = new Rectangle(thumbX, trackRect.Y + 1, thumbW, trackRect.Height - 2);

            Color thumbFill = _isTermination120OhmOn
                ? new Color(34, 88, 108, 255)
                : new Color(48, 56, 64, 255);
            Color thumbBorder = _isTermination120OhmOn
                ? MinigameRenderHelpers.CyanTelemetry
                : new Color(96, 108, 118, 255);

            MinigameRenderHelpers.DrawPanelBox(sb, thumbRect, thumbFill, thumbBorder, 1);

            // Ranhuras táteis verticais no centro do atuador
            int gripX = thumbRect.Center.X;
            Color gripCol = new Color(190, 215, 230, 110);
            GUI.DrawLine(sb, new Vector2(gripX - 2, thumbRect.Y + 3), new Vector2(gripX - 2, thumbRect.Bottom - 3), gripCol, 1);
            GUI.DrawLine(sb, new Vector2(gripX + 2, thumbRect.Y + 3), new Vector2(gripX + 2, thumbRect.Bottom - 3), gripCol, 1);

            MinigameRenderHelpers.DrawCenteredText(
                sb,
                _isTermination120OhmOn ? "ON" : "OFF",
                thumbRect.Center.ToVector2(),
                _isTermination120OhmOn ? Color.White : new Color(185, 195, 204, 255),
                0.50f * Scale);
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

            // Mordente metálico esquerdo onde entra a ponteira do fio
            var jawRect = new Rectangle(tRect.X + Si(2), tRect.Y + Si(3), Si(6), tRect.Height - Si(6));
            GUI.DrawRectangle(sb, jawRect, occupied ? new Color(150, 178, 194, 255) : new Color(56, 68, 76, 255), isFilled: true);

            // Cabeça de parafuso Phillips giratória (similar ao painel de distribuição)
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

            // Faixa colorida da via à direita
            var strip = new Rectangle(tRect.Right - Si(4), tRect.Y + Si(2), Si(3), tRect.Height - Si(4));
            GUI.DrawRectangle(sb, strip, col, isFilled: true);

            // LED neutro de plugue encaixado (não entrega se a ordem está certa antes do TEST BUS)
            Vector2 ledPos = new Vector2(tRect.Right - S(9), tRect.Center.Y);
            MinigameRenderHelpers.DrawStatusLed(
                sb,
                ledPos,
                S(2.1f),
                occupied ? MinigameRenderHelpers.CyanTelemetry : new Color(52, 62, 70, 255),
                occupied);

            // Símbolo + etiqueta do pino ao lado do parafuso
            MinigameRenderHelpers.DrawLeftText(
                sb,
                $"{PinSymbols[pinIdx]} {PinLabels[pinIdx]}",
                new Vector2(tRect.X + S(21), tRect.Y + S(3)),
                col,
                0.60f * Scale);
        }

        private void DrawOscilloscopeDisplay(SpriteBatch sb, Rectangle outerRect)
        {
            // Moldura externa metálica do osciloscópio
            MinigameRenderHelpers.DrawPanelBox(sb, outerRect, new Color(18, 24, 28, 255), MinigameRenderHelpers.BorderSteel, 1);

            // Tela interna de fósforo CRT
            var screen = new Rectangle(outerRect.X + 2, outerRect.Y + 2, Math.Max(8, outerRect.Width - 4), Math.Max(8, outerRect.Height - 4));
            GUI.DrawRectangle(sb, screen, new Color(5, 13, 16, 255), isFilled: true);

            // Scanlines sutis horizontais de tubo CRT
            Color scanlineCol = new Color(10, 24, 28, 120);
            for (int y = screen.Y + 2; y < screen.Bottom - 1; y += 3)
            {
                GUI.DrawLine(sb, new Vector2(screen.X + 1, y), new Vector2(screen.Right - 1, y), scanlineCol, 1);
            }

            // Retículo calibrado (8 divisões horizontais x 4 divisões verticais)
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

            // Subdivisões (ticks) nos eixos centrais X e Y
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

            // Micro-telemetria de canal e trigger nos cantos superiores do visor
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

            // Amostragem de alta densidade para linha contínua sem frestas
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
                    // Linha base morta (0V) com ruído térmico de baixa amplitude
                    float noise = MathF.Sin(u * 95f + _waveAnim * 5.3f) * 0.6f
                                + MathF.Cos(u * 173f - _waveAnim * 8.1f) * 0.4f;
                    yVal = noise * S(1.4f);
                }
                else
                {
                    // Trem de pulsos digitais RS-485 (3 ciclos na tela)
                    float cycles = u * 3.0f + (_waveAnim / MathHelper.TwoPi);
                    float frac = cycles - MathF.Floor(cycles); // [0, 1) dentro de cada período

                    // Transições suaves nas bordas (0.0 e 0.5) para espessura uniforme do feixe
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

                    // Reflexão / ringing nas bordas quando a terminação de 120Ω está descasada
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

            // Renderiza os 3 passes de fósforo de forma contínua e suave
            DrawOscilloscopeTracePass(sb, tracePoints, Math.Max(3.4f, S(3.8f)), outerGlow);
            DrawOscilloscopeTracePass(sb, tracePoints, Math.Max(1.9f, S(2.1f)), innerGlow);
            DrawOscilloscopeTracePass(sb, tracePoints, Math.Max(1.1f, S(1.15f)), hotCore);

            // Ponto luminoso do feixe de varredura na ponta direita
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

        private void DrawChassisCornerBolts(SpriteBatch sb, Rectangle boxRect)
        {
            int inset = Si(6);
            float r = S(2.2f);
            Color boltCol = new Color(64, 78, 88, 255);

            DrawFilledCircle(sb, new Vector2(boxRect.Left + inset, boxRect.Top + inset), r, boltCol);
            DrawFilledCircle(sb, new Vector2(boxRect.Right - inset, boxRect.Top + inset), r, boltCol);
            DrawFilledCircle(sb, new Vector2(boxRect.Left + inset, boxRect.Bottom - inset), r, boltCol);
            DrawFilledCircle(sb, new Vector2(boxRect.Right - inset, boxRect.Bottom - inset), r, boltCol);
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
            termSwitchRect = new Rectangle(canvas.Right - Si(102), canvas.Y + Si(3), Si(96), Si(20));
            scopeRect = new Rectangle(canvas.X + Si(6), canvas.Y + Si(25), canvas.Width - Si(12), Si(34));

            int panelTop = scopeRect.Bottom + Si(4);
            int panelBottom = canvas.Bottom - Si(26);
            busPanelRect = new Rectangle(
                canvas.X + Si(6),
                panelTop,
                canvas.Width - Si(12),
                Math.Max(Si(68), panelBottom - panelTop));

            int innerTop = busPanelRect.Y + Si(5);
            int innerBottom = busPanelRect.Bottom - Si(5);
            int usableH = Math.Max(Si(58), innerBottom - innerTop);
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

            testBtn = new Rectangle(canvas.X + Si(24), canvas.Bottom - Si(22), canvas.Width - Si(48), Si(19));
        }
    }
}
#endif