#if CLIENT
using System;
using System.Globalization;
using Barotrauma;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using RepairTasksEvolved.Client.UI;

namespace RepairTasksEvolved.Client.Minigames.Implementations.PowerDistributor
{
    public sealed class DistReconnectWiresMinigame : RepairMinigameBase
    {
        private const int WireCount = 5;
        private const int MaxSparks = 48;
        private const float FailureAnimDuration = 0.46f;
        private const float SuccessAnimDuration = 0.32f;

        private struct WireChannel
        {
            public int PhaseIndex;
            public int TargetTerminalIndex;
            public bool IsConnected;
            public float ScrewTightenProgress;
            public float SwayPhase;
        }

        // Paleta dessaturada e terrosa alinhada aos fios industriais do Barotrauma
        private static readonly Color[] WireJacketColors =
        {
            new Color(156, 62, 58, 255),   // L1 - Phase 1 (Oxidized Brick Red)
            new Color(168, 132, 56, 255),  // L2 - Phase 2 (Tarnished Ochre)
            new Color(128, 78, 146, 255),  // L3 - Phase 3 (Faded Dusty Plum)
            new Color(62, 128, 148, 255),  // N  - Neutral (Weathered Slate Blue)
            new Color(68, 136, 88, 255)    // PE - Ground (Industrial Olive Green)
        };

        private static readonly string[] TerminalCodes = { "L1", "L2", "L3", "N", "PE" };

        private readonly WireChannel[] _wires = new WireChannel[WireCount];
        private readonly int[] _terminalPhase = new int[WireCount];
        private readonly int[] _terminalToWire = new int[WireCount];
        private readonly Vector2[] _leftGlands = new Vector2[WireCount];
        private readonly Rectangle[] _rightTerminals = new Rectangle[WireCount];
        private readonly CableRenderHelpers.SparkParticle[] _sparks = new CableRenderHelpers.SparkParticle[MaxSparks];

        private int _activeWireIndex = -1;
        private bool _isDraggingWire;
        private Vector2 _dragTipPosition;
        private float _animTime;
        private float _screwAnimTimer;

        private bool _isCompletingSuccess;
        private float _completionDelayTimer;
        private bool _allConnectedTriggered;

        private bool _isFailing;
        private float _failureTimer;
        private int _failedWireIndex = -1;
        private int _failedTerminalIndex = -1;
        private int _failureSparkBursts;
        private Vector2 _failureOrigin;

        public override bool ShouldHideDefaultCursor(Rectangle canvasRect, Vector2 mousePos)
        {
            return !PendingOutcome.HasValue &&
                   !_isFailing &&
                   !_isCompletingSuccess &&
                   CableRenderHelpers.HasScrewdriverCursorTextures() &&
                   canvasRect.Contains(mousePos);
        }

        protected override void OnInitialize()
        {
            CableRenderHelpers.EnsureTextures();
            CableRenderHelpers.EnsureScrewdriverCursorLoaded();

            _activeWireIndex = -1;
            _isDraggingWire = false;
            _animTime = 0f;
            _screwAnimTimer = 0f;

            _isCompletingSuccess = false;
            _completionDelayTimer = 0f;
            _allConnectedTriggered = false;

            _isFailing = false;
            _failureTimer = 0f;
            _failedWireIndex = -1;
            _failedTerminalIndex = -1;
            _failureSparkBursts = 0;
            _failureOrigin = Vector2.Zero;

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
            float dt = Math.Min(deltaTime, 0.1f);
            _animTime += dt;

            if (_screwAnimTimer > 0f)
            {
                _screwAnimTimer = Math.Max(0f, _screwAnimTimer - dt);
            }

            CableRenderHelpers.UpdateSparks(_sparks, dt);

            if (_isFailing)
            {
                _failureTimer += dt;

                if (_failureSparkBursts == 1 && _failureTimer >= 0.14f)
                {
                    _failureSparkBursts = 2;
                    CableRenderHelpers.SpawnSparks(_sparks, Rng, _failureOrigin, MinigameRenderHelpers.CriticalRed, 14, Scale);
                }
                else if (_failureSparkBursts == 2 && _failureTimer >= 0.28f)
                {
                    _failureSparkBursts = 3;
                    CableRenderHelpers.SpawnSparks(_sparks, Rng, _failureOrigin, MinigameRenderHelpers.AmberAlert, 10, Scale);
                }

                if (_failureTimer >= FailureAnimDuration)
                {
                    CompleteFailure();
                }
                return;
            }

            if (_isDraggingWire && _activeWireIndex >= 0)
            {
                _dragTipPosition = mousePos;
                if (!IsPrimaryMouseDown())
                {
                    UpdateLayout(canvasRect, out _, out float rowSpan);
                    int targetTerminal = FindTerminalAt(mousePos, rowSpan);
                    if (targetTerminal >= 0)
                    {
                        TryConnectWireToTerminal(_activeWireIndex, targetTerminal, _rightTerminals[targetTerminal].Center.ToVector2());
                    }

                    _isDraggingWire = false;
                    _activeWireIndex = -1;
                }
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
                        _wires[i].ScrewTightenProgress = Math.Min(1f, _wires[i].ScrewTightenProgress + dt * 3.8f);
                    }
                }
            }

            if (connectedCount == WireCount && !_allConnectedTriggered)
            {
                if (!_isCompletingSuccess)
                {
                    _isCompletingSuccess = true;
                    Context.Audio.PlayBeepSuccess();
                }

                _completionDelayTimer += dt;
                if (_completionDelayTimer >= SuccessAnimDuration)
                {
                    _allConnectedTriggered = true;
                    CompleteSuccess();
                }
            }
        }

        public override void OnMouseDown(MinigameMouseButton button, Vector2 mousePos, Rectangle canvasRect)
        {
            if (button != MinigameMouseButton.Left || _isFailing || _isCompletingSuccess || _allConnectedTriggered || PendingOutcome.HasValue)
            {
                return;
            }

            UpdateLayout(canvasRect, out Rectangle boxRect, out float rowSpan);

            // 1. Se já há um fio selecionado, verifica clique direto em um borne específico
            if (_activeWireIndex >= 0 && !_wires[_activeWireIndex].IsConnected)
            {
                int clickedTerminal = FindTerminalAt(mousePos, rowSpan);
                if (clickedTerminal >= 0)
                {
                    TryConnectWireToTerminal(_activeWireIndex, clickedTerminal, _rightTerminals[clickedTerminal].Center.ToVector2());
                    _isDraggingWire = false;
                    _activeWireIndex = -1;
                    return;
                }
            }

            // 2. Seleciona o fio solto mais próximo do clique (ponteira curta ou prensa-cabo esquerdo)
            int bestWire = -1;
            float bestDist = S(16f);

            for (int w = 0; w < WireCount; w++)
            {
                if (_wires[w].IsConnected)
                {
                    continue;
                }

                Vector2 looseTip = GetDanglingTipPosition(w, _leftGlands[w], boxRect);
                float distTip = Vector2.Distance(mousePos, looseTip);
                float distGland = Vector2.Distance(mousePos, _leftGlands[w]);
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
                _screwAnimTimer = 0.24f;
                Context.Audio.PlaySwitchToggle();
                return;
            }

            _activeWireIndex = -1;
            _isDraggingWire = false;
        }

        public override void OnMouseUp(MinigameMouseButton button, Vector2 mousePos, Rectangle canvasRect)
        {
            if (button != MinigameMouseButton.Left || _isFailing || _isCompletingSuccess || !_isDraggingWire || _activeWireIndex < 0)
            {
                return;
            }

            UpdateLayout(canvasRect, out _, out float rowSpan);

            int targetTerminal = FindTerminalAt(mousePos, rowSpan);
            if (targetTerminal >= 0)
            {
                TryConnectWireToTerminal(_activeWireIndex, targetTerminal, _rightTerminals[targetTerminal].Center.ToVector2());
            }

            _isDraggingWire = false;
            _activeWireIndex = -1;
        }

        private int FindTerminalAt(Vector2 mousePos, float rowSpan)
        {
            float maxVerticalOffset = Math.Max(S(5.5f), rowSpan * 0.44f);
            float leftPad = S(8f);
            float rightPad = S(6f);

            int bestIndex = -1;
            float bestVerticalDist = float.MaxValue;

            for (int t = 0; t < WireCount; t++)
            {
                Rectangle term = _rightTerminals[t];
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

            if (wirePhase == terminalPhase)
            {
                _wires[wireIndex].IsConnected = true;
                _wires[wireIndex].ScrewTightenProgress = 0.04f;
                _terminalToWire[terminalIndex] = wireIndex;
                _screwAnimTimer = 0.56f;

                CableRenderHelpers.SpawnSparks(_sparks, Rng, terminalCenter, WireJacketColors[wirePhase], 10, Scale);
                Context.Audio.PlayTorqueClick();
                UpdateStatusReadout();
            }
            else
            {
                TriggerFailureSequence(wireIndex, terminalIndex, terminalCenter);
            }
        }

        private void TriggerFailureSequence(int wireIndex, int terminalIndex, Vector2 terminalCenter)
        {
            _isFailing = true;
            _failureTimer = 0f;
            _failedWireIndex = wireIndex;
            _failedTerminalIndex = terminalIndex;
            _failureSparkBursts = 1;
            _failureOrigin = terminalCenter;
            _isDraggingWire = false;
            _activeWireIndex = -1;
            _screwAnimTimer = 0f;

            StatusReadout = T("rte.ui.dist_wire.short", "SHORT CIRCUIT!");

            CableRenderHelpers.SpawnSparks(_sparks, Rng, terminalCenter, MinigameRenderHelpers.CriticalRed, 20, Scale);
            CableRenderHelpers.SpawnSparks(_sparks, Rng, terminalCenter, MinigameRenderHelpers.AmberAlert, 12, Scale);
            Context.Audio.PlayBuzzError();
        }

        public override void Draw(SpriteBatch sb, Rectangle canvasRect, Vector2 mousePos)
        {
            CableRenderHelpers.EnsureTextures();
            UpdateLayout(canvasRect, out Rectangle boxRect, out float rowSpan);

            Vector2 shake = _isFailing
                ? CableRenderHelpers.ComputeFailureShake(_failureTimer, FailureAnimDuration, Scale, seed: 17)
                : Vector2.Zero;
            var shakePt = new Point((int)MathF.Round(shake.X), (int)MathF.Round(shake.Y));
            Rectangle shakenBox = OffsetRect(boxRect, shakePt);

            float failNorm = _isFailing ? Math.Clamp(_failureTimer / FailureAnimDuration, 0f, 1f) : 0f;
            bool failStrobe = _isFailing && MathF.Cos(failNorm * MathF.PI * 5f) >= 0f;

            // Chassi interno da caixa de junção
            Color chassisBorder = _isFailing && failStrobe
                ? MinigameRenderHelpers.CriticalRed
                : (_isCompletingSuccess ? MinigameRenderHelpers.NominalGreen : MinigameRenderHelpers.BorderSteel);
            MinigameRenderHelpers.DrawPanelBox(sb, shakenBox, MinigameRenderHelpers.RecessBg, chassisBorder, 1);

            // Trilhos DIN metálicos horizontais de fundo
            int railHeight = Math.Max(3, Si(4));
            Color railColor = new Color(24, 34, 40) * (220f / 255f);
            GUI.DrawRectangle(sb, new Rectangle(shakenBox.X + Si(14), shakenBox.Y + Si(24), shakenBox.Width - Si(28), railHeight), railColor, isFilled: true);
            GUI.DrawRectangle(sb, new Rectangle(shakenBox.X + Si(14), shakenBox.Bottom - Si(26), shakenBox.Width - Si(28), railHeight), railColor, isFilled: true);

            // Parafusos vanilla de fixação do chassi nos 4 cantos
            CableRenderHelpers.DrawChassisCornerBolts(sb, shakenBox, Scale);

            // Cabeçalhos das réguas
            MinigameRenderHelpers.DrawLeftText(
                sb,
                T("rte.ui.dist_wire.in_bus", "FEED"),
                new Vector2(shakenBox.X + S(12), shakenBox.Y + S(4)),
                MinigameRenderHelpers.TextMuted,
                0.56f * Scale);

            MinigameRenderHelpers.DrawCenteredText(
                sb,
                T("rte.ui.dist_wire.out_bus", "TERMINAL BLOCK"),
                new Vector2(_rightTerminals[0].Center.X + shake.X, shakenBox.Y + S(8.5f)),
                MinigameRenderHelpers.TextMuted,
                0.56f * Scale);

            int hoveredTerminal = _isFailing ? -1 : FindTerminalAt(mousePos, rowSpan);

            // 1. Desenha os bornes embaralhados à direita
            for (int t = 0; t < WireCount; t++)
            {
                Rectangle termShaken = OffsetRect(_rightTerminals[t], shakePt);
                DrawTerminalBlock(sb, termShaken, t, t == hoveredTerminal, failStrobe);
            }

            // 2. Desenha os prensa-cabos de entrada embaralhados à esquerda
            for (int w = 0; w < WireCount; w++)
            {
                DrawLeftGland(sb, _leftGlands[w] + shake, WireJacketColors[_wires[w].PhaseIndex], w == _activeWireIndex);
            }

            // 3. Desenha os cabos desgastados em arco contínuo
            float wireThickness = Math.Max(4.0f, S(4.8f));

            for (int w = 0; w < WireCount; w++)
            {
                if (!_wires[w].IsConnected)
                {
                    continue;
                }

                int tIdx = _wires[w].TargetTerminalIndex;
                int phaseIdx = _wires[w].PhaseIndex;
                Vector2 p0 = _leftGlands[w] + shake;
                Vector2 p3 = new Vector2(_rightTerminals[tIdx].Left + S(5) + shake.X, _rightTerminals[tIdx].Center.Y + shake.Y);
                float sag = S(12f) + (w % 2) * S(5f);
                float span = Math.Max(S(34f), (p3.X - p0.X) * 0.42f);
                Vector2 p1 = p0 + new Vector2(span, sag);
                Vector2 p2 = p3 + new Vector2(-span, sag * 0.85f);

                CableRenderHelpers.DrawContinuousCable(
                    sb, p0, p1, p2, p3,
                    WireJacketColors[phaseIdx],
                    wireThickness,
                    Scale,
                    isSelected: _isCompletingSuccess,
                    drawLooseFerrule: false,
                    wearSeed: phaseIdx * 31 + w * 7 + 11);
            }

            // Durante falha, mantém o cabo errado momentaneamente em arco até o borne incorreto
            if (_isFailing && _failedWireIndex >= 0 && _failedTerminalIndex >= 0)
            {
                int w = _failedWireIndex;
                int tIdx = _failedTerminalIndex;
                int phaseIdx = _wires[w].PhaseIndex;
                Vector2 p0 = _leftGlands[w] + shake;
                Vector2 p3 = new Vector2(_rightTerminals[tIdx].Left + S(5) + shake.X, _rightTerminals[tIdx].Center.Y + shake.Y);
                float sag = S(10f);
                float span = Math.Max(S(30f), (p3.X - p0.X) * 0.42f);
                Vector2 p1 = p0 + new Vector2(span, sag);
                Vector2 p2 = p3 + new Vector2(-span, sag * 0.8f);

                Color faultJacket = Color.Lerp(WireJacketColors[phaseIdx], MinigameRenderHelpers.CriticalRed, failStrobe ? 0.55f : 0.25f);
                CableRenderHelpers.DrawContinuousCable(
                    sb, p0, p1, p2, p3,
                    faultJacket,
                    wireThickness,
                    Scale,
                    isSelected: failStrobe,
                    drawLooseFerrule: false,
                    wearSeed: phaseIdx * 31 + w * 7 + 11);

                int arcSeed = (int)(_failureTimer * 38f) * 29 + 11;
                Vector2 arcEnd = new Vector2(_rightTerminals[tIdx].X + S(26) + shake.X, _rightTerminals[tIdx].Center.Y + shake.Y);
                CableRenderHelpers.DrawElectricArc(sb, p3, arcEnd, Math.Max(1.2f, S(1.4f)), MinigameRenderHelpers.AmberAlert, 6, arcSeed, S(6f));
                CableRenderHelpers.DrawElectricArc(
                    sb,
                    p0 + new Vector2(S(4f), 0f),
                    Vector2.Lerp(p0, p3, 0.35f),
                    Math.Max(1.0f, S(1.1f)),
                    MinigameRenderHelpers.CriticalRed,
                    5,
                    arcSeed + 7,
                    S(4.5f));
            }

            for (int w = 0; w < WireCount; w++)
            {
                if (_wires[w].IsConnected ||
                    (_isDraggingWire && w == _activeWireIndex) ||
                    (_isFailing && w == _failedWireIndex))
                {
                    continue;
                }

                int phaseIdx = _wires[w].PhaseIndex;
                Vector2 p0 = _leftGlands[w] + shake;
                Vector2 p3 = GetDanglingTipPosition(w, p0, shakenBox);
                Vector2 p1 = p0 + new Vector2(S(10f), S(2f));
                Vector2 p2 = p3 + new Vector2(-S(4f), -S(5f));

                bool hovered = !_isFailing && (Vector2.Distance(mousePos, p3) <= S(14f) || w == _activeWireIndex);
                CableRenderHelpers.DrawContinuousCable(
                    sb, p0, p1, p2, p3,
                    WireJacketColors[phaseIdx],
                    wireThickness,
                    Scale,
                    isSelected: hovered,
                    drawLooseFerrule: true,
                    wearSeed: phaseIdx * 31 + w * 7 + 11);
            }

            if (_isDraggingWire && _activeWireIndex >= 0 && !_wires[_activeWireIndex].IsConnected && !_isFailing)
            {
                int w = _activeWireIndex;
                int phaseIdx = _wires[w].PhaseIndex;
                Vector2 p0 = _leftGlands[w] + shake;
                Vector2 p3 = _dragTipPosition;
                float spanX = Math.Max(S(28f), MathF.Abs(p3.X - p0.X) * 0.45f);
                float sag = S(11f);
                Vector2 p1 = p0 + new Vector2(spanX, sag);
                Vector2 p2 = p3 + new Vector2(-spanX * 0.72f, sag * 0.45f);

                CableRenderHelpers.DrawContinuousCable(
                    sb, p0, p1, p2, p3,
                    WireJacketColors[phaseIdx],
                    wireThickness,
                    Scale,
                    isSelected: true,
                    drawLooseFerrule: true,
                    wearSeed: phaseIdx * 31 + w * 7 + 11);
            }

            // 4. Desenha partículas de faísca elétrica
            CableRenderHelpers.DrawSparks(sb, _sparks, Scale);

            // 5. Flash breve de curto-circuito durante animação de falha
            if (_isFailing)
            {
                CableRenderHelpers.DrawFailureFlashOverlay(sb, shakenBox, failNorm, Scale);
            }

            // 6. Desenha o cursor customizado da chave de fenda por cima de tudo
            if (!_isFailing && !_isCompletingSuccess)
            {
                CableRenderHelpers.DrawScrewdriverCursor(sb, canvasRect, mousePos, Scale, _screwAnimTimer);
            }
        }

        private void DrawLeftGland(SpriteBatch sb, Vector2 center, Color wireColor, bool isActive)
        {
            int w = Si(13);
            int h = Si(13);
            var glandRect = new Rectangle((int)(center.X - w * 0.65f), (int)(center.Y - h * 0.5f), w, h);

            MinigameRenderHelpers.DrawPanelBox(
                sb,
                glandRect,
                new Color(28, 34, 38, 255),
                isActive ? MinigameRenderHelpers.CyanTelemetry : MinigameRenderHelpers.BorderSteel,
                1);

            var bandRect = new Rectangle(glandRect.Right - Si(4), glandRect.Y + Si(2), Si(3), glandRect.Height - Si(4));
            GUI.DrawRectangle(sb, bandRect, wireColor, isFilled: true);
        }

        private void DrawTerminalBlock(SpriteBatch sb, Rectangle termRect, int terminalIndex, bool isHovered, bool failStrobe)
        {
            int connectedWire = _terminalToWire[terminalIndex];
            bool isOccupied = connectedWire >= 0;
            bool isFailedTerm = _isFailing && terminalIndex == _failedTerminalIndex;
            bool acceptingWire = !isOccupied && !_isFailing && (_isDraggingWire || _activeWireIndex >= 0);

            int phaseIdx = _terminalPhase[terminalIndex];
            Color phaseColor = WireJacketColors[phaseIdx];
            Color labelColor = isFailedTerm && failStrobe
                ? MinigameRenderHelpers.CriticalRed
                : Color.Lerp(phaseColor, new Color(212, 216, 218, 255), 0.28f);

            Color borderColor = isFailedTerm
                ? (failStrobe ? MinigameRenderHelpers.CriticalRed : MinigameRenderHelpers.AmberAlert)
                : (isOccupied
                    ? MinigameRenderHelpers.NominalGreen
                    : (acceptingWire && isHovered
                        ? MinigameRenderHelpers.CyanTelemetry
                        : (acceptingWire ? MinigameRenderHelpers.BorderHighlight : MinigameRenderHelpers.BorderSteel)));

            MinigameRenderHelpers.DrawPanelBox(sb, termRect, MinigameRenderHelpers.ChassisHeader, borderColor, 1);

            var colorStrip = new Rectangle(termRect.Right - Si(5), termRect.Y + Si(2), Si(3), termRect.Height - Si(4));
            GUI.DrawRectangle(sb, colorStrip, phaseColor, isFilled: true);

            var jawRect = new Rectangle(termRect.X + Si(2), termRect.Y + Si(3), Si(6), termRect.Height - Si(6));
            GUI.DrawRectangle(sb, jawRect, isOccupied ? new Color(132, 152, 164, 255) : new Color(54, 64, 70, 255), isFilled: true);

            // Parafuso vanilla ConnectionPanelScrew em tamanho ampliado com animação de aperto
            Vector2 screwCenter = new Vector2(termRect.X + Si(17), termRect.Center.Y);
            float baseScrewSize = Math.Clamp(termRect.Height - S(3f), S(13f), S(17.5f));
            float tighten = isOccupied ? _wires[connectedWire].ScrewTightenProgress : 0f;
            float easedTighten = EaseOutCubic(tighten);
            float screwSize = baseScrewSize * MathHelper.Lerp(1.06f, 0.94f, easedTighten);
            float screwAngle = MathHelper.Lerp(0.42f, 0.42f + MathHelper.TwoPi * 1.25f, easedTighten);
            float unseated = 1f - easedTighten;

            Color screwTint = isFailedTerm && failStrobe
                ? Color.Lerp(Color.White, MinigameRenderHelpers.CriticalRed, 0.45f)
                : (isOccupied
                    ? Color.Lerp(Color.White, MinigameRenderHelpers.NominalGreen, 0.16f)
                    : new Color(196, 204, 210, 255));

            CableRenderHelpers.DrawVanillaScrew(
                sb,
                screwCenter,
                screwSize,
                screwAngle,
                screwTint,
                shadowOffsetPx: S(1.4f) * unseated);

            // LED vanilla ampliado à direita do rótulo
            float ledSize = Math.Clamp(termRect.Height - S(5f), S(11.5f), S(15.5f));
            Vector2 ledPos = new Vector2(termRect.Right - S(13.5f), termRect.Center.Y);

            bool ledLit;
            Color ledColor;
            float ledGlow = 0f;
            if (_isFailing)
            {
                if (isFailedTerm)
                {
                    ledLit = true;
                    ledColor = MinigameRenderHelpers.CriticalRed;
                    ledGlow = failStrobe ? 0.42f : 0.20f;
                }
                else
                {
                    ledLit = failStrobe;
                    ledColor = MinigameRenderHelpers.CriticalRed;
                    ledGlow = failStrobe ? 0.18f : 0f;
                }
            }
            else
            {
                ledLit = isOccupied;
                ledColor = MinigameRenderHelpers.NominalGreen;
                ledGlow = isOccupied ? (_isCompletingSuccess ? 0.30f : 0.16f) : 0f;
            }

            CableRenderHelpers.DrawIndicatorLed(sb, ledPos, ledSize, ledColor, ledLit, ledGlow);

            // Rótulo de fase centralizado verticalmente e protegido contra sobreposição ao LED
            string code = TerminalCodes[phaseIdx];
            float textScale = 0.58f * Scale;
            float textStartX = termRect.X + S(28f);
            float maxLabelW = Math.Max(S(14f), (ledPos.X - ledSize * 0.5f - S(2.5f)) - textStartX);
            Vector2 textSize = MinigameRenderHelpers.MeasureSmallText(code, textScale);
            if (textSize.X > maxLabelW && textSize.X > 1f)
            {
                textScale *= Math.Clamp(maxLabelW / textSize.X, 0.70f, 1f);
                textSize = MinigameRenderHelpers.MeasureSmallText(code, textScale);
            }

            float textY = termRect.Center.Y - (textSize.Y > 1f ? textSize.Y * 0.5f : S(4.5f));
            MinigameRenderHelpers.DrawLeftText(sb, code, new Vector2(textStartX, textY), labelColor, textScale);
        }

        private Vector2 GetDanglingTipPosition(int wireIndex, Vector2 glandPos, Rectangle boxRect)
        {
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

            float tipX = glandPos.X + S(18f) + (wireIndex % 2) * S(4f) + sway + jitter.X;
            float tipY = Math.Min(boxRect.Bottom - S(8f), glandPos.Y + S(8f) + jitter.Y);
            return new Vector2(tipX, tipY);
        }

        private void UpdateStatusReadout()
        {
            int connected = 0;
            for (int i = 0; i < WireCount; i++)
            {
                if (_wires[i].IsConnected)
                {
                    connected++;
                }
            }

            // Corrige textos localizados antigos que ainda usavam "/3" em vez de "/{1}"
            string pattern = T("rte.ui.dist_wire.status", "WIRES: {0}/{1}");
            if (!pattern.Contains("{1}", StringComparison.Ordinal) && pattern.Contains("{0}/3", StringComparison.Ordinal))
            {
                pattern = pattern.Replace("{0}/3", "{0}/{1}", StringComparison.Ordinal);
            }

            try
            {
                StatusReadout = string.Format(CultureInfo.InvariantCulture, pattern, connected, WireCount);
            }
            catch (FormatException)
            {
                StatusReadout = Tf("rte.ui.dist_wire.status", "WIRES: {0}/{1}", connected, WireCount);
            }
        }

        private void UpdateLayout(Rectangle canvas, out Rectangle boxRect, out float rowSpan)
        {
            boxRect = new Rectangle(
                canvas.X + Si(8),
                canvas.Y + Si(6),
                canvas.Width - Si(16),
                canvas.Height - Si(12));

            int topArea = boxRect.Y + Si(20);
            int bottomArea = boxRect.Bottom - Si(8);
            int usableH = Math.Max(Si(75), bottomArea - topArea);
            rowSpan = usableH / (float)WireCount;

            int termW = Math.Min(Si(78), Math.Max(Si(64), boxRect.Width - Si(92)));
            int termH = Math.Max(Si(16), Math.Min(Si(25), (int)(rowSpan - Si(3))));
            int termX = boxRect.Right - termW - Si(10);
            int glandX = boxRect.X + Si(12);

            for (int i = 0; i < WireCount; i++)
            {
                int cy = (int)MathF.Round(topArea + rowSpan * (i + 0.5f));
                _leftGlands[i] = new Vector2(glandX, cy);
                _rightTerminals[i] = new Rectangle(termX, cy - termH / 2, termW, termH);
            }
        }

        private static Rectangle OffsetRect(Rectangle rect, Point offset) =>
            new Rectangle(rect.X + offset.X, rect.Y + offset.Y, rect.Width, rect.Height);

        private static float EaseOutCubic(float t)
        {
            float inv = 1f - Math.Clamp(t, 0f, 1f);
            return 1f - inv * inv * inv;
        }
    }
}
#endif