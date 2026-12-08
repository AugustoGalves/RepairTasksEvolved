#if CLIENT
using System;
using System.IO;
using System.Reflection;
using Barotrauma;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using RepairTasksEvolved.Client.UI;

namespace RepairTasksEvolved.Client.Minigames.Implementations.PowerDistributor
{
    public sealed class DistReconnectWiresMinigame : RepairMinigameBase
    {
        private const int WireCount = 5;
        private const int CurveSegments = 40;
        private const int MaxSparks = 40;

        private struct WireChannel
        {
            public int PhaseIndex;
            public int TargetTerminalIndex;
            public bool IsConnected;
            public float ScrewTightenProgress;
            public float SwayPhase;
        }

        private struct SparkParticle
        {
            public Vector2 Position;
            public Vector2 Velocity;
            public float Life;
            public float MaxLife;
            public Color Color;
        }

        private static readonly Color[] WireJacketColors =
        {
            new Color(228, 66, 62, 255),   // L1 - Phase 1 (Crimson Red)
            new Color(240, 184, 44, 255),  // L2 - Phase 2 (Amber Yellow)
            new Color(194, 92, 236, 255),  // L3 - Phase 3 (Violet Purple)
            new Color(52, 196, 232, 255),  // N  - Neutral (Cyan Blue)
            new Color(64, 206, 114, 255)   // PE - Ground (Emerald Green)
        };

        private static readonly string[] TerminalCodes = { "L1", "L2", "L3", "N", "PE" };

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

        private readonly WireChannel[] _wires = new WireChannel[WireCount];
        private readonly int[] _terminalPhase = new int[WireCount];
        private readonly int[] _terminalToWire = new int[WireCount];
        private readonly SparkParticle[] _sparks = new SparkParticle[MaxSparks];

        private int _activeWireIndex = -1;
        private bool _isDraggingWire;
        private Vector2 _dragTipPosition;
        private float _animTime;
        private float _screwAnimTimer;
        private float _completionDelayTimer;
        private bool _allConnectedTriggered;
        private bool _cursorHiddenByMinigame;

        protected override void OnInitialize()
        {
            EnsureRenderTextures();
            EnsureCursorTexturesLoaded();
            EnsureGuiCursorReflection();

            _activeWireIndex = -1;
            _isDraggingWire = false;
            _animTime = 0f;
            _screwAnimTimer = 0f;
            _completionDelayTimer = 0f;
            _allConnectedTriggered = false;

            for (int i = 0; i < MaxSparks; i++)
            {
                _sparks[i].Life = 0f;
            }

            // Embaralha a ordem das fases na entrada esquerda e nos bornes da direita
            int[] leftPhases = CreateShuffledIndices(WireCount);
            int[] rightPhases = CreateShuffledIndices(WireCount);

            // Garante que pelo menos 3 cabos precisem cruzar (evita configuração trivial reta)
            int alignedCount = 0;
            for (int i = 0; i < WireCount; i++)
            {
                if (leftPhases[i] == rightPhases[i])
                {
                    alignedCount++;
                }
            }

            if (alignedCount > 2)
            {
                int first = rightPhases[0];
                for (int i = 0; i < WireCount - 1; i++)
                {
                    rightPhases[i] = rightPhases[i + 1];
                }
                rightPhases[WireCount - 1] = first;
            }

            for (int t = 0; t < WireCount; t++)
            {
                _terminalPhase[t] = rightPhases[t];
                _terminalToWire[t] = -1;
            }

            for (int w = 0; w < WireCount; w++)
            {
                int phase = leftPhases[w];
                int matchingTerminal = 0;
                for (int t = 0; t < WireCount; t++)
                {
                    if (_terminalPhase[t] == phase)
                    {
                        matchingTerminal = t;
                        break;
                    }
                }

                _wires[w] = new WireChannel
                {
                    PhaseIndex = phase,
                    TargetTerminalIndex = matchingTerminal,
                    IsConnected = false,
                    ScrewTightenProgress = 0f,
                    SwayPhase = (float)(Rng.NextDouble() * Math.PI * 2.0)
                };
            }

            // Em perícia alta, 1 fio já vem pré-conectado no borne correspondente
            if (Context.EffectiveSkillFactor >= 0.75f)
            {
                int preWire = Rng.Next(WireCount);
                int termIdx = _wires[preWire].TargetTerminalIndex;
                _wires[preWire].IsConnected = true;
                _wires[preWire].ScrewTightenProgress = 1f;
                _terminalToWire[termIdx] = preWire;
            }

            UpdateStatusReadout();
        }

        private int[] CreateShuffledIndices(int count)
        {
            int[] indices = new int[count];
            for (int i = 0; i < count; i++)
            {
                indices[i] = i;
            }

            for (int i = count - 1; i > 0; i--)
            {
                int j = Rng.Next(i + 1);
                (indices[i], indices[j]) = (indices[j], indices[i]);
            }

            return indices;
        }

        public override void Update(float deltaTime, Rectangle canvasRect, Vector2 mousePos)
        {
            _animTime += deltaTime;

            if (_screwAnimTimer > 0f)
            {
                _screwAnimTimer = Math.Max(0f, _screwAnimTimer - deltaTime);
            }

            if (_isDraggingWire && _activeWireIndex >= 0)
            {
                _dragTipPosition = mousePos;
            }

            // Anima o aperto dos parafusos nos bornes conectados
            int connectedCount = 0;
            for (int i = 0; i < WireCount; i++)
            {
                if (_wires[i].IsConnected)
                {
                    connectedCount++;
                    if (_wires[i].ScrewTightenProgress < 1f)
                    {
                        _wires[i].ScrewTightenProgress = Math.Min(1f, _wires[i].ScrewTightenProgress + deltaTime * 4.5f);
                    }
                }
            }

            // Atualiza partículas de faísca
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

            UpdateCursorVisibility(canvasRect, mousePos);

            if (connectedCount == WireCount && !_allConnectedTriggered)
            {
                _completionDelayTimer += deltaTime;
                if (_completionDelayTimer >= 0.35f)
                {
                    _allConnectedTriggered = true;
                    RestoreGameCursor();
                    CompleteSuccess();
                }
            }
        }

        public override void OnMouseDown(MinigameMouseButton button, Vector2 mousePos, Rectangle canvasRect)
        {
            if (button != MinigameMouseButton.Left || _allConnectedTriggered)
            {
                return;
            }

            // Dispara a animação alternada das duas imagens da chave de fenda ao clicar
            _screwAnimTimer = 0.42f;

            GetLayout(canvasRect, out Rectangle boxRect, out Vector2[] leftGlands, out Rectangle[] rightTerminals, out float rowSpan);

            // 1. Se já há um fio selecionado, verifica clique direto em um borne específico
            if (_activeWireIndex >= 0 && !_wires[_activeWireIndex].IsConnected)
            {
                int clickedTerminal = FindTerminalAt(mousePos, rightTerminals, rowSpan);
                if (clickedTerminal >= 0)
                {
                    TryConnectWireToTerminal(_activeWireIndex, clickedTerminal, rightTerminals[clickedTerminal].Center.ToVector2());
                    _isDraggingWire = false;
                    _activeWireIndex = -1;
                    return;
                }
            }

            // 2. Seleciona o fio solto mais próximo do clique (ponteira curta ou prensa-cabo esquerdo)
            int bestWire = -1;
            float bestDist = S(15f);

            for (int w = 0; w < WireCount; w++)
            {
                if (_wires[w].IsConnected)
                {
                    continue;
                }

                Vector2 looseTip = GetDanglingTipPosition(w, leftGlands[w], boxRect);
                float distTip = Vector2.Distance(mousePos, looseTip);
                float distGland = Vector2.Distance(mousePos, leftGlands[w]);
                float dist = Math.Min(distTip, distGland);

                if (dist <= bestDist)
                {
                    bestDist = dist;
                    bestWire = w;
                }
            }

            if (bestWire >= 0)
            {
                _activeWireIndex = bestWire;
                _isDraggingWire = true;
                _dragTipPosition = mousePos;
                Context.Audio.PlaySwitchToggle();
                return;
            }

            // Clique vazio apenas desmarca seleção ativa sem penalizar
            _activeWireIndex = -1;
            _isDraggingWire = false;
        }

        public override void OnMouseUp(MinigameMouseButton button, Vector2 mousePos, Rectangle canvasRect)
        {
            if (button != MinigameMouseButton.Left || !_isDraggingWire || _activeWireIndex < 0)
            {
                return;
            }

            GetLayout(canvasRect, out _, out _, out Rectangle[] rightTerminals, out float rowSpan);

            int targetTerminal = FindTerminalAt(mousePos, rightTerminals, rowSpan);
            if (targetTerminal >= 0)
            {
                TryConnectWireToTerminal(_activeWireIndex, targetTerminal, rightTerminals[targetTerminal].Center.ToVector2());
            }

            _isDraggingWire = false;
            _activeWireIndex = -1;
        }

        private int FindTerminalAt(Vector2 mousePos, Rectangle[] rightTerminals, float rowSpan)
        {
            // Margem vertical estritamente menor que metade da distância entre linhas para evitar sobreposição
            float maxVerticalOffset = Math.Max(S(5.5f), rowSpan * 0.44f);
            float leftPad = S(8f);
            float rightPad = S(6f);

            int bestIndex = -1;
            float bestVerticalDist = float.MaxValue;

            for (int t = 0; t < WireCount; t++)
            {
                Rectangle term = rightTerminals[t];
                if (mousePos.X < term.Left - leftPad || mousePos.X > term.Right + rightPad)
                {
                    continue;
                }

                float vDist = MathF.Abs(mousePos.Y - term.Center.Y);
                if (vDist <= maxVerticalOffset && vDist < bestVerticalDist)
                {
                    bestVerticalDist = vDist;
                    bestIndex = t;
                }
            }

            return bestIndex;
        }

        private void TryConnectWireToTerminal(int wireIndex, int terminalIndex, Vector2 terminalCenter)
        {
            if (_terminalToWire[terminalIndex] != -1)
            {
                Context.Audio.PlaySwitchToggle();
                return;
            }

            int wirePhase = _wires[wireIndex].PhaseIndex;
            int terminalPhase = _terminalPhase[terminalIndex];

            // Verifica correspondência entre a fase/cor do cabo e o borne de destino
            if (wirePhase == terminalPhase)
            {
                _wires[wireIndex].IsConnected = true;
                _wires[wireIndex].ScrewTightenProgress = 0.05f;
                _terminalToWire[terminalIndex] = wireIndex;
                _screwAnimTimer = 0.56f;

                SpawnSparks(terminalCenter, WireJacketColors[wirePhase], 10);
                Context.Audio.PlayTorqueClick();
                UpdateStatusReadout();
            }
            else
            {
                // Curto-circuito por ligação em borne de fase incorreta
                SpawnSparks(terminalCenter, MinigameRenderHelpers.AmberAlert, 24);
                Context.Audio.PlayTorqueClick();
                RestoreGameCursor();
                CompleteFailure();
            }
        }

        public override void Draw(SpriteBatch sb, Rectangle canvasRect, Vector2 mousePos)
        {
            EnsureRenderTextures();
            UpdateCursorVisibility(canvasRect, mousePos);
            GetLayout(canvasRect, out Rectangle boxRect, out Vector2[] leftGlands, out Rectangle[] rightTerminals, out float rowSpan);

            // Chassi interno da caixa de junção
            MinigameRenderHelpers.DrawPanelBox(sb, boxRect, MinigameRenderHelpers.RecessBg, MinigameRenderHelpers.BorderSteel, 1);

            // Trilhos DIN metálicos horizontais de fundo
            int railHeight = Math.Max(3, Si(4));
            Color railColor = new Color(24, 34, 40, 220);
            GUI.DrawRectangle(sb, new Rectangle(boxRect.X + Si(14), boxRect.Y + Si(24), boxRect.Width - Si(28), railHeight), railColor, isFilled: true);
            GUI.DrawRectangle(sb, new Rectangle(boxRect.X + Si(14), boxRect.Bottom - Si(26), boxRect.Width - Si(28), railHeight), railColor, isFilled: true);

            // Parafusos de fixação do chassi nos 4 cantos
            DrawChassisCornerBolts(sb, boxRect);

            // Cabeçalhos das réguas
            MinigameRenderHelpers.DrawLeftText(
                sb,
                T("rte.ui.dist_wire.in_bus", "FEED"),
                new Vector2(boxRect.X + S(8), boxRect.Y + S(4)),
                MinigameRenderHelpers.TextMuted,
                0.56f * Scale);

            MinigameRenderHelpers.DrawCenteredText(
                sb,
                T("rte.ui.dist_wire.out_bus", "TERMINAL BLOCK"),
                new Vector2(rightTerminals[0].Center.X - S(6), boxRect.Y + S(4)),
                MinigameRenderHelpers.TextMuted,
                0.56f * Scale);

            int hoveredTerminal = FindTerminalAt(mousePos, rightTerminals, rowSpan);

            // 1. Desenha os bornes embaralhados à direita
            for (int t = 0; t < WireCount; t++)
            {
                DrawTerminalBlock(sb, rightTerminals[t], t, t == hoveredTerminal);
            }

            // 2. Desenha os prensa-cabos de entrada embaralhados à esquerda
            for (int w = 0; w < WireCount; w++)
            {
                DrawLeftGland(sb, leftGlands[w], WireJacketColors[_wires[w].PhaseIndex], w == _activeWireIndex);
            }

            // 3. Desenha os cabos em arco contínuo
            float wireThickness = Math.Max(4.0f, S(4.8f));

            for (int w = 0; w < WireCount; w++)
            {
                if (!_wires[w].IsConnected) continue;

                int tIdx = _wires[w].TargetTerminalIndex;
                int phaseIdx = _wires[w].PhaseIndex;
                Vector2 p0 = leftGlands[w];
                Vector2 p3 = new Vector2(rightTerminals[tIdx].Left + S(5), rightTerminals[tIdx].Center.Y);
                float sag = S(12f) + (w % 2) * S(5f);
                float span = Math.Max(S(34f), (p3.X - p0.X) * 0.42f);
                Vector2 p1 = p0 + new Vector2(span, sag);
                Vector2 p2 = p3 + new Vector2(-span, sag * 0.85f);

                DrawContinuousCable(sb, p0, p1, p2, p3, WireJacketColors[phaseIdx], wireThickness, isSelected: false, drawLooseFerrule: false);
            }

            for (int w = 0; w < WireCount; w++)
            {
                if (_wires[w].IsConnected || (_isDraggingWire && w == _activeWireIndex))
                {
                    continue;
                }

                int phaseIdx = _wires[w].PhaseIndex;
                Vector2 p0 = leftGlands[w];
                Vector2 p3 = GetDanglingTipPosition(w, p0, boxRect);
                Vector2 p1 = p0 + new Vector2(S(10f), S(2f));
                Vector2 p2 = p3 + new Vector2(-S(4f), -S(5f));

                bool hovered = Vector2.Distance(mousePos, p3) <= S(14f) || w == _activeWireIndex;
                DrawContinuousCable(sb, p0, p1, p2, p3, WireJacketColors[phaseIdx], wireThickness, hovered, drawLooseFerrule: true);
            }

            if (_isDraggingWire && _activeWireIndex >= 0 && !_wires[_activeWireIndex].IsConnected)
            {
                int w = _activeWireIndex;
                int phaseIdx = _wires[w].PhaseIndex;
                Vector2 p0 = leftGlands[w];
                Vector2 p3 = _dragTipPosition;
                float spanX = Math.Max(S(28f), MathF.Abs(p3.X - p0.X) * 0.45f);
                float sag = S(11f);
                Vector2 p1 = p0 + new Vector2(spanX, sag);
                Vector2 p2 = p3 + new Vector2(-spanX * 0.72f, sag * 0.45f);

                DrawContinuousCable(sb, p0, p1, p2, p3, WireJacketColors[phaseIdx], wireThickness, isSelected: true, drawLooseFerrule: true);
            }

            // 4. Desenha partículas de faísca elétrica
            DrawSparks(sb);

            // 5. Desenha o cursor customizado da chave de fenda por cima de tudo
            DrawScrewdriverCursor(sb, canvasRect, mousePos);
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
            if (_pixelTex == null || _circleTex == null)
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

            // Passo 1: Sombra contínua
            DrawBezierPass(sb, p0 + shadowOffset, p1 + shadowOffset, p2 + shadowOffset, p3 + shadowOffset, shadowThickness, shadowColor);

            // Passo 2: Contorno / capa isolante externa
            DrawBezierPass(sb, p0, p1, p2, p3, outerThickness, casingColor);

            // Passo 3: Corpo principal do cabo
            DrawBezierPass(sb, p0, p1, p2, p3, thickness, jacketColor);

            // Passo 4: Brilho especular cilíndrico
            DrawBezierPass(sb, p0 + highlightOffset, p1 + highlightOffset, p2 + highlightOffset, p3 + highlightOffset, highlightThickness, highlightColor);

            // Ponteira metálica estanhada + núcleo de cobre quando o fio está solto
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

                // Filamento de cobre exposto na ponta
                Vector2 copperStart = p3 + tangent * (ferruleLen * 0.75f);
                sb.Draw(
                    _pixelTex,
                    copperStart,
                    null,
                    new Color(228, 146, 74, 255),
                    angle,
                    new Vector2(0f, 0.5f),
                    new Vector2(copperLen, thickness * 0.54f),
                    SpriteEffects.None,
                    0f);

                // Luva metálica (ferrule)
                sb.Draw(
                    _pixelTex,
                    p3,
                    null,
                    new Color(188, 202, 212, 255),
                    angle,
                    new Vector2(0f, 0.5f),
                    new Vector2(ferruleLen, thickness * 0.86f),
                    SpriteEffects.None,
                    0f);

                if (isSelected)
                {
                    DrawFilledCircle(sb, p3, thickness * 1.25f, new Color(110, 235, 255, 85));
                }
            }
        }

        private void DrawBezierPass(
            SpriteBatch sb,
            Vector2 p0,
            Vector2 p1,
            Vector2 p2,
            Vector2 p3,
            float thickness,
            Color color)
        {
            Vector2 prev = p0;
            DrawFilledCircle(sb, prev, thickness * 0.5f, color);

            for (int step = 1; step <= CurveSegments; step++)
            {
                float t = step / (float)CurveSegments;
                Vector2 curr = EvaluateCubicBezier(p0, p1, p2, p3, t);
                Vector2 delta = curr - prev;
                float len = delta.Length();

                if (len > 0.05f)
                {
                    float angle = MathF.Atan2(delta.Y, delta.X);
                    sb.Draw(
                        _pixelTex!,
                        prev,
                        null,
                        color,
                        angle,
                        new Vector2(0f, 0.5f),
                        new Vector2(len + 0.35f, thickness),
                        SpriteEffects.None,
                        0f);

                    DrawFilledCircle(sb, curr, thickness * 0.5f, color);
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

        private void DrawLeftGland(SpriteBatch sb, Vector2 center, Color wireColor, bool isActive)
        {
            int w = Si(13);
            int h = Si(13);
            var glandRect = new Rectangle((int)(center.X - w * 0.65f), (int)(center.Y - h * 0.5f), w, h);

            MinigameRenderHelpers.DrawPanelBox(
                sb,
                glandRect,
                new Color(28, 36, 42, 255),
                isActive ? MinigameRenderHelpers.CyanTelemetry : MinigameRenderHelpers.BorderSteel,
                1);

            // Anel identificador colorido no prensa-cabo
            var bandRect = new Rectangle(glandRect.Right - Si(4), glandRect.Y + Si(2), Si(3), glandRect.Height - Si(4));
            GUI.DrawRectangle(sb, bandRect, wireColor, isFilled: true);
        }

        private void DrawTerminalBlock(SpriteBatch sb, Rectangle termRect, int terminalIndex, bool isHovered)
        {
            int connectedWire = _terminalToWire[terminalIndex];
            bool isOccupied = connectedWire >= 0;
            bool acceptingWire = !isOccupied && (_isDraggingWire || _activeWireIndex >= 0);

            int phaseIdx = _terminalPhase[terminalIndex];
            Color phaseColor = WireJacketColors[phaseIdx];
            Color borderColor = isOccupied
                ? MinigameRenderHelpers.NominalGreen
                : (acceptingWire && isHovered
                    ? MinigameRenderHelpers.CyanTelemetry
                    : (acceptingWire ? MinigameRenderHelpers.BorderHighlight : MinigameRenderHelpers.BorderSteel));

            MinigameRenderHelpers.DrawPanelBox(sb, termRect, MinigameRenderHelpers.ChassisHeader, borderColor, 1);

            // Faixa colorida da fase à direita do borne
            var colorStrip = new Rectangle(termRect.Right - Si(5), termRect.Y + Si(2), Si(3), termRect.Height - Si(4));
            GUI.DrawRectangle(sb, colorStrip, phaseColor, isFilled: true);

            // Mordente metálico esquerdo onde entra a ponteira do fio
            var jawRect = new Rectangle(termRect.X + Si(2), termRect.Y + Si(3), Si(7), termRect.Height - Si(6));
            GUI.DrawRectangle(sb, jawRect, isOccupied ? new Color(150, 175, 190, 255) : new Color(56, 68, 76, 255), isFilled: true);

            // Cabeça de parafuso Phillips giratória
            Vector2 screwCenter = new Vector2(termRect.X + Si(15), termRect.Center.Y);
            float screwRadius = S(4.8f);
            float tighten = isOccupied ? _wires[connectedWire].ScrewTightenProgress : 0f;
            float slotAngle = MathHelper.Lerp(MathHelper.PiOver4, 0f, tighten);

            DrawFilledCircle(sb, screwCenter, screwRadius + S(0.9f), new Color(12, 16, 20, 255));
            DrawFilledCircle(sb, screwCenter, screwRadius, isOccupied ? new Color(175, 192, 204, 255) : new Color(116, 130, 140, 255));

            if (_pixelTex != null)
            {
                Color slotColor = new Color(24, 30, 36, 255);
                float slotLen = screwRadius * 1.45f;
                float slotThick = Math.Max(1.1f, S(1.3f));

                sb.Draw(_pixelTex, screwCenter, null, slotColor, slotAngle, new Vector2(0.5f, 0.5f), new Vector2(slotLen, slotThick), SpriteEffects.None, 0f);
                sb.Draw(_pixelTex, screwCenter, null, slotColor, slotAngle + MathHelper.PiOver2, new Vector2(0.5f, 0.5f), new Vector2(slotLen, slotThick), SpriteEffects.None, 0f);
            }

            // Código do borne (L1, L2, L3, N, PE)
            MinigameRenderHelpers.DrawLeftText(
                sb,
                TerminalCodes[phaseIdx],
                new Vector2(termRect.X + S(23), termRect.Y + S(2)),
                phaseColor,
                0.58f * Scale);

            // LED de continuidade elétrica
            Vector2 ledPos = new Vector2(termRect.Right - S(10), termRect.Center.Y);
            MinigameRenderHelpers.DrawStatusLed(
                sb,
                ledPos,
                S(2.5f),
                isOccupied ? MinigameRenderHelpers.NominalGreen : new Color(55, 65, 72, 255),
                isOccupied);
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

            // Micro-animação mecânica de impulso axial em direção à ponta superior esquerda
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

            // Sombra suave da ferramenta sobre o painel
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

            // Sprite principal da chave de fenda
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

        private void DrawSparks(SpriteBatch sb)
        {
            if (_circleTex == null) return;

            for (int i = 0; i < MaxSparks; i++)
            {
                if (_sparks[i].Life <= 0f) continue;

                float alpha = Math.Clamp(_sparks[i].Life / Math.Max(0.01f, _sparks[i].MaxLife), 0f, 1f);
                DrawFilledCircle(sb, _sparks[i].Position, S(2.0f) * alpha + 0.8f, _sparks[i].Color * alpha);
            }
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

        private Vector2 GetDanglingTipPosition(int wireIndex, Vector2 glandPos, Rectangle boxRect)
        {
            // Balanço sutil e contido para não agitar os rabichos soltos
            float sway = MathF.Sin(_animTime * 1.2f + _wires[wireIndex].SwayPhase) * S(0.85f);
            Vector2 jitter = Vector2.Zero;
            if (Context.SubmarineInstability > 0.35f)
            {
                Vector2 rawJitter = Context.MotionTracker.MechanicalJitterPixels * 0.15f;
                float maxJit = S(1.8f);
                jitter = new Vector2(
                    Math.Clamp(rawJitter.X, -maxJit, maxJit),
                    Math.Clamp(rawJitter.Y, -maxJit, maxJit));
            }

            // Rabicho curto saindo logo após o prensa-cabo esquerdo
            float tipX = glandPos.X + S(18f) + (wireIndex % 2) * S(4f) + sway + jitter.X;
            float tipY = Math.Min(boxRect.Bottom - S(8f), glandPos.Y + S(8f) + jitter.Y);
            return new Vector2(tipX, tipY);
        }

        private void UpdateStatusReadout()
        {
            int connected = 0;
            for (int i = 0; i < WireCount; i++)
            {
                if (_wires[i].IsConnected) connected++;
            }

            StatusReadout = Tf("rte.ui.dist_wire.status", "WIRES: {0}/{1}", connected, WireCount);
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

        private static void DrawFilledCircle(SpriteBatch sb, Vector2 center, float radius, Color color)
        {
            if (_circleTex == null || radius <= 0.1f) return;

            float diameter = radius * 2f;
            float scale = diameter / _circleTex.Width;
            sb.Draw(
                _circleTex,
                center,
                null,
                color,
                0f,
                new Vector2(_circleTex.Width * 0.5f, _circleTex.Height * 0.5f),
                scale,
                SpriteEffects.None,
                0f);
        }

        private static void EnsureRenderTextures()
        {
            GraphicsDevice? gd = GameMain.Instance?.GraphicsDevice;
            if (gd == null) return;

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
            if (gd == null) return;

            string modRoot = ResolveModRootDirectory();
            string? path1 = FindModFile(modRoot, "Screwdriver.png", "Screwdriver_2.png");
            string? path2 = FindModFile(modRoot, "Screwdriver2.png", "Screwdriver2_2.png");

            _screwdriverTex1 = LoadSpriteWithTopLeftTip(gd, path1, out _screwdriverOrigin1);
            _screwdriverTex2 = LoadSpriteWithTopLeftTip(gd, path2, out _screwdriverOrigin2);

            // Fallback procedural caso os PNGs ainda não tenham sido copiados para Sprites/PowerDistributor/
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
                        File.Exists(Path.Combine(dir, "CSharp", "Client", "Minigames", "Implementations", "PowerDistributor", "DistReconnectWiresMinigame.cs")))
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

                // Se a imagem foi salva sem canal alfa (fundo branco), converte o fundo branco para transparente com suavização de borda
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

                // Detecta automaticamente a ponta superior esquerda (menor soma x + y entre pixels visíveis)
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
                    // Coordenada ao longo da diagonal (canto superior esquerdo = ponta -> inferior direito = cabo)
                    float t = ((x + y) / (float)(2 * (size - 1)));
                    float perp = MathF.Abs((x - y) * 0.5f);

                    Color col = Color.Transparent;
                    if (t >= 0.04f && t <= 0.48f)
                    {
                        // Haste metálica e ponta Phillips no canto superior esquerdo
                        float maxW = t < 0.14f ? t * 26f + 0.8f : 2.1f;
                        if (perp <= maxW)
                        {
                            col = perp > maxW - 0.8f ? new Color(95, 106, 114, 255) : new Color(198, 210, 218, 255);
                        }
                    }
                    else if (t > 0.48f && t <= 0.56f && perp <= 6.2f)
                    {
                        // Colar sextavado metálico
                        col = rotatedSlot ? new Color(150, 162, 172, 255) : new Color(195, 206, 214, 255);
                    }
                    else if (t > 0.56f && t <= 0.92f && perp <= 5.2f)
                    {
                        // Cabo âmbar isolado no canto inferior direito
                        col = perp > 3.8f ? new Color(110, 62, 18, 255) : new Color(224, 152, 42, 255);
                    }

                    pixels[y * size + x] = col;
                }
            }

            tex.SetData(pixels);
            return tex;
        }

        private void GetLayout(
            Rectangle canvas,
            out Rectangle boxRect,
            out Vector2[] leftGlands,
            out Rectangle[] rightTerminals,
            out float rowSpan)
        {
            boxRect = new Rectangle(
                canvas.X + Si(8),
                canvas.Y + Si(6),
                canvas.Width - Si(16),
                canvas.Height - Si(12));

            leftGlands = new Vector2[WireCount];
            rightTerminals = new Rectangle[WireCount];

            int topArea = boxRect.Y + Si(20);
            int bottomArea = boxRect.Bottom - Si(8);
            int usableH = Math.Max(Si(75), bottomArea - topArea);
            rowSpan = usableH / (float)WireCount;

            int termW = Si(64);
            int termH = Math.Max(Si(14), Math.Min(Si(21), (int)(rowSpan - Si(4))));
            int termX = boxRect.Right - termW - Si(10);
            int glandX = boxRect.X + Si(12);

            for (int i = 0; i < WireCount; i++)
            {
                int cy = (int)MathF.Round(topArea + rowSpan * (i + 0.5f));
                leftGlands[i] = new Vector2(glandX, cy);
                rightTerminals[i] = new Rectangle(termX, cy - termH / 2, termW, termH);
            }
        }
    }
}
#endif