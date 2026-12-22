#if CLIENT
using System;
using System.Globalization;
using Barotrauma;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using RepairTasksEvolved.Client.UI;
using RepairTasksEvolved.Config;
using RepairTasksEvolved.Core;

namespace RepairTasksEvolved.Client.Minigames.Implementations.PowerDistributor
{
    public sealed class DistReconnectWiresMinigame : RepairMinigameBase
    {
        private const int WireCount = ModBalanceConfig.Minigames.DistWires.WireCount;
        private const int MaxSparks = 48;
        private const float FailureAnimDuration = 0.46f;
        private const float SuccessAnimDuration = 0.50f;

        private struct WireChannel
        {
            public int PhaseIndex;
            public int TargetTerminalIndex;
            public bool IsConnected;
            public float ScrewTightenProgress;
            public float SwayPhase;
        }

        // Paleta dessaturada e terrosa alinhada aos fios industriais do Barotrauma.
        private static readonly Color[] WireJacketColors =
        {
            new Color(158, 66, 60, 255),   // L1 - Phase 1 (Oxidized Brick Red)
            new Color(174, 138, 60, 255),  // L2 - Phase 2 (Tarnished Ochre)
            new Color(134, 84, 154, 255),  // L3 - Phase 3 (Faded Dusty Plum)
            new Color(66, 134, 156, 255),  // N  - Neutral (Weathered Slate Blue)
            new Color(74, 144, 92, 255)    // PE - Ground (Industrial Olive Green)
        };

        private static readonly string[] TerminalCodes = { "L1", "L2", "L3", "N", "PE" };

        private readonly WireChannel[] _wires = new WireChannel[WireCount];
        private readonly int[] _terminalPhase = new int[WireCount];
        private readonly int[] _terminalToWire = new int[WireCount];
        private readonly Rectangle[] _leftGlandRects = new Rectangle[WireCount];
        private readonly Vector2[] _leftGlandAnchors = new Vector2[WireCount];
        private readonly Rectangle[] _rightTerminals = new Rectangle[WireCount];
        private readonly Vector2[] _screwCenters = new Vector2[WireCount];
        private readonly float[] _screwBaseSizes = new float[WireCount];
        private readonly Vector2[] _ledCenters = new Vector2[WireCount];
        private readonly float[] _ledSizes = new float[WireCount];
        private readonly Vector2[] _labelCenters = new Vector2[WireCount];
        private readonly float[] _labelTextScales = new float[WireCount];
        private readonly CableRenderHelpers.SparkParticle[] _sparks = new CableRenderHelpers.SparkParticle[MaxSparks];

        private Rectangle _lastCanvasRect = Rectangle.Empty;
        private float _lastLayoutScale = -1f;
        private GUIFont? _lastLayoutFont;
        private Rectangle _boxRect = Rectangle.Empty;
        private float _rowSpan;
        private int _topRailY;
        private int _bottomRailY;

        private string _txtFeed = string.Empty;
        private string _txtTerminalBlock = string.Empty;
        private string _txtShortCircuit = string.Empty;
        private string _txtStatusPattern = string.Empty;
        private bool _statusFormatInvalid;

        private int _activeWireIndex = -1;
        private bool _isDraggingWire;
        private Vector2 _dragTipPosition;
        private float _animTime;
        private float _screwAnimTimer;

        private bool _isCompletingSuccess;
        private float _completionDelayTimer;

        public override RepairSessionOutcome? OverlayFeedbackOutcome => _isCompletingSuccess
            ? RepairSessionOutcome.Success
            : (_isFailing ? RepairSessionOutcome.Failed : base.OverlayFeedbackOutcome);

        public override float OverlayFeedbackProgress => _isCompletingSuccess
            ? Math.Clamp(_completionDelayTimer / SuccessAnimDuration, 0f, 1f)
            : (_isFailing ? Math.Clamp(_failureTimer / FailureAnimDuration, 0f, 1f) : base.OverlayFeedbackProgress);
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
                   UiGeometry.ContainsPoint(canvasRect, mousePos);
        }

        protected override void OnInitialize()
        {
            CableRenderHelpers.EnsureTextures();
            CableRenderHelpers.EnsureScrewdriverCursorLoaded();

            _lastCanvasRect = Rectangle.Empty;
            _lastLayoutScale = -1f;
            _lastLayoutFont = null;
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
            _statusFormatInvalid = false;

            for (int i = 0; i < MaxSparks; i++)
            {
                _sparks[i].Life = 0f;
            }

            _txtFeed = T("rte.ui.dist_wire.in_bus", "FEED");
            _txtTerminalBlock = T("rte.ui.dist_wire.out_bus", "TERMINAL BLOCK");
            _txtShortCircuit = T("rte.ui.dist_wire.short", "SHORT CIRCUIT!");

            _txtStatusPattern = T("rte.ui.dist_wire.status", "WIRES: {0}/{1}");

            Span<int> leftPhases = stackalloc int[WireCount];
            Span<int> rightPhases = stackalloc int[WireCount];
            FillShuffledIndices(leftPhases);
            FillShuffledIndices(rightPhases);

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
                _labelTextScales[t] = 0.58f * Scale;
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

        private void FillShuffledIndices(Span<int> indices)
        {
            for (int i = 0; i < indices.Length; i++)
            {
                indices[i] = i;
            }

            for (int i = indices.Length - 1; i > 0; i--)
            {
                int j = Rng.Next(i + 1);
                (indices[i], indices[j]) = (indices[j], indices[i]);
            }
        }

        public override void Update(float deltaTime, Rectangle canvasRect, Vector2 mousePos)
        {
            float dt = float.IsFinite(deltaTime) ? Math.Clamp(deltaTime, 0f, 0.1f) : 0f;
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
                    EnsureLayout(canvasRect);
                    int targetTerminal = FindTerminalAt(mousePos);
                    if (targetTerminal >= 0)
                    {
                        TryConnectWireToTerminal(_activeWireIndex, targetTerminal);
                    }

                    _isDraggingWire = false;
                    _activeWireIndex = -1;
                }
            }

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
            if (button != MinigameMouseButton.Left ||
                canvasRect == Rectangle.Empty ||
                _isFailing ||
                _isCompletingSuccess ||
                _allConnectedTriggered ||
                PendingOutcome.HasValue)
            {
                return;
            }

            EnsureLayout(canvasRect);

            if (_activeWireIndex >= 0 && !_wires[_activeWireIndex].IsConnected)
            {
                int clickedTerminal = FindTerminalAt(mousePos);
                if (clickedTerminal >= 0)
                {
                    TryConnectWireToTerminal(_activeWireIndex, clickedTerminal);
                    _isDraggingWire = false;
                    _activeWireIndex = -1;
                    return;
                }
            }

            int bestWire = -1;
            float bestDist = S(16f);

            for (int w = 0; w < WireCount; w++)
            {
                if (_wires[w].IsConnected) continue;

                if (UiGeometry.ContainsPoint(_leftGlandRects[w], mousePos))
                {
                    bestWire = w;
                    break;
                }

                ComputeDanglingCurve(w, _leftGlandAnchors[w], _boxRect, out Vector2 p0, out Vector2 p1, out Vector2 p2, out Vector2 p3);
                float dist = MinDistanceToLooseCurve(mousePos, p0, p1, p2, p3);
                float distGland = Vector2.Distance(mousePos, _leftGlandRects[w].Center.ToVector2());
                dist = Math.Min(dist, distGland);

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
            if (button != MinigameMouseButton.Left ||
                canvasRect == Rectangle.Empty ||
                _isFailing ||
                _isCompletingSuccess ||
                !_isDraggingWire ||
                _activeWireIndex < 0)
            {
                return;
            }

            EnsureLayout(canvasRect);

            int targetTerminal = FindTerminalAt(mousePos);
            if (targetTerminal >= 0)
            {
                TryConnectWireToTerminal(_activeWireIndex, targetTerminal);
            }

            _isDraggingWire = false;
            _activeWireIndex = -1;
        }

        private int FindTerminalAt(Vector2 mousePos)
        {
            float maxVerticalOffset = Math.Max(S(6f), _rowSpan * 0.45f);
            float leftPad = S(16f);
            float rightPad = S(6f);

            int bestIndex = -1;
            float bestVerticalDist = float.MaxValue;

            for (int t = 0; t < WireCount; t++)
            {
                Rectangle term = _rightTerminals[t];
                if (mousePos.X < term.Left - leftPad || mousePos.X > term.Right + rightPad) continue;

                float vDist = MathF.Abs(mousePos.Y - term.Center.Y);
                if (vDist <= maxVerticalOffset && vDist < bestVerticalDist)
                {
                    bestVerticalDist = vDist;
                    bestIndex = t;
                }
            }

            return bestIndex;
        }

        private void TryConnectWireToTerminal(int wireIndex, int terminalIndex)
        {
            if (_terminalToWire[terminalIndex] != -1)
            {
                Context.Audio.PlaySwitchToggle();
                return;
            }

            int wirePhase = _wires[wireIndex].PhaseIndex;
            int terminalPhase = _terminalPhase[terminalIndex];
            Vector2 screwPos = _screwCenters[terminalIndex];

            if (wirePhase == terminalPhase)
            {
                _wires[wireIndex].IsConnected = true;
                _wires[wireIndex].ScrewTightenProgress = 0.04f;
                _terminalToWire[terminalIndex] = wireIndex;
                _screwAnimTimer = 0.56f;

                CableRenderHelpers.SpawnSparks(_sparks, Rng, screwPos, WireJacketColors[wirePhase], 10, Scale);
                Context.Audio.PlayTorqueClick();
                UpdateStatusReadout();
            }
            else
            {
                TriggerFailureSequence(wireIndex, terminalIndex, screwPos);
            }
        }

        private void TriggerFailureSequence(int wireIndex, int terminalIndex, Vector2 screwPos)
        {
            _isFailing = true;
            _failureTimer = 0f;
            _failedWireIndex = wireIndex;
            _failedTerminalIndex = terminalIndex;
            _failureSparkBursts = 1;
            _failureOrigin = screwPos;
            _isDraggingWire = false;
            _activeWireIndex = -1;
            _screwAnimTimer = 0f;

            StatusReadout = _txtShortCircuit;

            CableRenderHelpers.SpawnSparks(_sparks, Rng, screwPos, MinigameRenderHelpers.CriticalRed, 20, Scale);
            CableRenderHelpers.SpawnSparks(_sparks, Rng, screwPos, MinigameRenderHelpers.AmberAlert, 12, Scale);
            Context.Audio.PlayBuzzError();
        }

        public override void Draw(SpriteBatch sb, Rectangle canvasRect, Vector2 mousePos)
        {
            if (canvasRect == Rectangle.Empty) return;

            CableRenderHelpers.EnsureTextures();
            EnsureLayout(canvasRect);

            Vector2 shake = _isFailing
                ? CableRenderHelpers.ComputeFailureShake(_failureTimer, FailureAnimDuration, Scale, seed: 17)
                : Vector2.Zero;
            var shakePt = new Point((int)MathF.Round(shake.X), (int)MathF.Round(shake.Y));
            Rectangle shakenBox = UiGeometry.OffsetRect(_boxRect, shakePt);

            float failNorm = _isFailing ? Math.Clamp(_failureTimer / FailureAnimDuration, 0f, 1f) : 0f;
            bool failStrobe = _isFailing && MathF.Cos(failNorm * MathF.PI * 5f) >= 0f;

            Color chassisBorder = _isFailing && failStrobe
                ? MinigameRenderHelpers.CriticalRed
                : (_isCompletingSuccess ? MinigameRenderHelpers.NominalGreen : CableRenderHelpers.TerminalBevelBorder);
            CableRenderHelpers.DrawBulkheadChassis(sb, shakenBox, chassisBorder, Scale);

            // Trilhos DIN metálicos embutidos atrás das réguas superior e inferior.
            DrawDinRail(sb, shakenBox.X + Si(14), _topRailY + shakePt.Y, shakenBox.Width - Si(28), Math.Max(3, Si(4)));
            DrawDinRail(sb, shakenBox.X + Si(14), _bottomRailY + shakePt.Y, shakenBox.Width - Si(28), Math.Max(3, Si(4)));

            CableRenderHelpers.DrawChassisCornerBolts(sb, shakenBox, Scale);

            float headerLeftX = shakenBox.X + Math.Max(S(18f), 15.5f * Scale);
            float headerScale = 0.56f * Scale;
            MinigameRenderHelpers.DrawLeftText(
                sb,
                _txtFeed,
                new Vector2(headerLeftX, shakenBox.Y + S(4.5f)),
                CableRenderHelpers.HeaderCreamMuted,
                headerScale);

            float rightHeaderMaxCenter = shakenBox.Right - Math.Max(S(26f), 24f * Scale);
            float outHeaderX = MathF.Min(_rightTerminals[0].Center.X + shake.X, rightHeaderMaxCenter);
            MinigameRenderHelpers.DrawCenteredText(
                sb,
                _txtTerminalBlock,
                new Vector2(outHeaderX, shakenBox.Y + S(8.5f)),
                CableRenderHelpers.HeaderCreamMuted,
                headerScale);

            int hoveredTerminal = _isFailing ? -1 : FindTerminalAt(mousePos);
            float wireThickness = Math.Max(4.0f, S(4.8f));

            // 1. Base dos bornes à direita.
            for (int t = 0; t < WireCount; t++)
            {
                DrawTerminalBase(sb, t, shake, shakePt, t == hoveredTerminal, failStrobe);
            }

            // 2. Caixas dos prensa-cabos à esquerda.
            for (int w = 0; w < WireCount; w++)
            {
                DrawLeftGlandBox(sb, w, shakePt, w == _activeWireIndex);
            }

            // 3. Cabos conectados saindo reto do prensa-cabo horizontal até o centro do parafuso.
            for (int w = 0; w < WireCount; w++)
            {
                if (!_wires[w].IsConnected) continue;

                int tIdx = _wires[w].TargetTerminalIndex;
                int phaseIdx = _wires[w].PhaseIndex;
                Vector2 p0 = _leftGlandAnchors[w] + shake;
                Vector2 p3 = _screwCenters[tIdx] + shake;
                ComputeConnectedCurve(w, p0, p3, out Vector2 p1, out Vector2 p2);

                CableRenderHelpers.DrawContinuousCable(
                    sb, p0, p1, p2, p3,
                    WireJacketColors[phaseIdx],
                    wireThickness,
                    Scale,
                    isSelected: _isCompletingSuccess,
                    drawLooseFerrule: false,
                    wearSeed: phaseIdx * 31 + w * 7 + 11);

                Vector2 endDir = CableRenderHelpers.ComputeEndTangent(p0, p1, p2, p3);
                CableRenderHelpers.DrawTerminalBoot(sb, p3, endDir, _screwBaseSizes[tIdx], wireThickness, Scale);

                CableRenderHelpers.DrawWireEntryGland(
                    sb,
                    _leftGlandRects[w].Right + shake.X,
                    _leftGlandAnchors[w].Y + shake.Y,
                    wireThickness,
                    Scale,
                    isActive: false);
            }

            if (_isFailing && _failedWireIndex >= 0 && _failedTerminalIndex >= 0)
            {
                int w = _failedWireIndex;
                int tIdx = _failedTerminalIndex;
                int phaseIdx = _wires[w].PhaseIndex;
                Vector2 p0 = _leftGlandAnchors[w] + shake;
                Vector2 p3 = _screwCenters[tIdx] + shake;
                ComputeConnectedCurve(w, p0, p3, out Vector2 p1, out Vector2 p2);

                Color faultJacket = Color.Lerp(WireJacketColors[phaseIdx], MinigameRenderHelpers.CriticalRed, failStrobe ? 0.55f : 0.25f);
                CableRenderHelpers.DrawContinuousCable(
                    sb, p0, p1, p2, p3,
                    faultJacket,
                    wireThickness,
                    Scale,
                    isSelected: failStrobe,
                    drawLooseFerrule: false,
                    wearSeed: phaseIdx * 31 + w * 7 + 11);

                Vector2 endDir = CableRenderHelpers.ComputeEndTangent(p0, p1, p2, p3);
                CableRenderHelpers.DrawTerminalBoot(
                    sb,
                    p3,
                    endDir,
                    _screwBaseSizes[tIdx],
                    wireThickness,
                    Scale,
                    failStrobe ? MinigameRenderHelpers.CriticalRed : MinigameRenderHelpers.AmberAlert);

                CableRenderHelpers.DrawWireEntryGland(
                    sb,
                    _leftGlandRects[w].Right + shake.X,
                    _leftGlandAnchors[w].Y + shake.Y,
                    wireThickness,
                    Scale,
                    isActive: failStrobe);
            }

            // 4. Cabeça dos parafusos desenhada por cima dos cabos conectados.
            for (int t = 0; t < WireCount; t++)
            {
                DrawTerminalScrew(sb, t, shake, t == hoveredTerminal, failStrobe);
            }

            // 5. Cabos soltos pendurados com saída horizontal natural e caimento flexível.
            for (int w = 0; w < WireCount; w++)
            {
                if (_wires[w].IsConnected ||
                    (_isDraggingWire && w == _activeWireIndex) ||
                    (_isFailing && w == _failedWireIndex))
                {
                    continue;
                }

                int phaseIdx = _wires[w].PhaseIndex;
                ComputeDanglingCurve(w, _leftGlandAnchors[w] + shake, shakenBox, out Vector2 p0, out Vector2 p1, out Vector2 p2, out Vector2 p3);

                bool hovered = !_isFailing &&
                               (UiGeometry.ContainsPoint(UiGeometry.OffsetRect(_leftGlandRects[w], shakePt), mousePos) ||
                                MinDistanceToLooseCurve(mousePos, p0, p1, p2, p3) <= S(14f) ||
                                w == _activeWireIndex);

                CableRenderHelpers.DrawContinuousCable(
                    sb, p0, p1, p2, p3,
                    WireJacketColors[phaseIdx],
                    wireThickness,
                    Scale,
                    isSelected: hovered,
                    drawLooseFerrule: true,
                    wearSeed: phaseIdx * 31 + w * 7 + 11);

                CableRenderHelpers.DrawWireEntryGland(
                    sb,
                    _leftGlandRects[w].Right + shake.X,
                    _leftGlandAnchors[w].Y + shake.Y,
                    wireThickness,
                    Scale,
                    isActive: hovered);
            }

            // 6. Cabo sendo arrastado pelo jogador.
            if (_isDraggingWire && _activeWireIndex >= 0 && !_wires[_activeWireIndex].IsConnected && !_isFailing)
            {
                int w = _activeWireIndex;
                int phaseIdx = _wires[w].PhaseIndex;
                Vector2 p0 = _leftGlandAnchors[w] + shake;
                Vector2 p3 = _dragTipPosition;
                float dx = p3.X - p0.X;
                float spanX = Math.Max(S(24f), MathF.Abs(dx) * 0.44f);
                float sag = S(8f);
                Vector2 p1 = p0 + new Vector2(dx >= 0f ? spanX : S(24f), 0f);
                Vector2 p2 = p3 + new Vector2(-spanX * 0.56f, sag * 0.35f);

                CableRenderHelpers.DrawContinuousCable(
                    sb, p0, p1, p2, p3,
                    WireJacketColors[phaseIdx],
                    wireThickness,
                    Scale,
                    isSelected: true,
                    drawLooseFerrule: true,
                    wearSeed: phaseIdx * 31 + w * 7 + 11);

                CableRenderHelpers.DrawWireEntryGland(
                    sb,
                    _leftGlandRects[w].Right + shake.X,
                    _leftGlandAnchors[w].Y + shake.Y,
                    wireThickness,
                    Scale,
                    isActive: true);
            }

            // 7. Arcos elétricos saindo do parafuso em curto.
            if (_isFailing && _failedWireIndex >= 0 && _failedTerminalIndex >= 0)
            {
                int w = _failedWireIndex;
                int tIdx = _failedTerminalIndex;
                int arcSeed = (int)(_failureTimer * 38f) * 29 + 11;
                Vector2 p0 = _leftGlandAnchors[w] + shake;
                Vector2 p3 = _screwCenters[tIdx] + shake;
                Vector2 ledPos = _ledCenters[tIdx] + shake;

                CableRenderHelpers.DrawElectricArc(sb, p3, ledPos, Math.Max(1.2f, S(1.4f)), MinigameRenderHelpers.AmberAlert, 6, arcSeed, S(5f));
                CableRenderHelpers.DrawElectricArc(
                    sb,
                    Vector2.Lerp(p0, p3, 0.72f),
                    p3,
                    Math.Max(1.0f, S(1.1f)),
                    MinigameRenderHelpers.CriticalRed,
                    5,
                    arcSeed + 7,
                    S(4.5f));
            }

            CableRenderHelpers.DrawSparks(sb, _sparks, Scale);

            if (_isFailing)
            {
                CableRenderHelpers.DrawFailureFlashOverlay(sb, shakenBox, failNorm, Scale);
            }

            if (!_isFailing && !_isCompletingSuccess)
            {
                CableRenderHelpers.DrawScrewdriverCursor(sb, canvasRect, mousePos, Scale, _screwAnimTimer);
            }
        }

        private static void DrawDinRail(SpriteBatch sb, int x, int y, int width, int height)
        {
            if (width <= 4 || height <= 2) return;
            GUI.DrawRectangle(sb, new Rectangle(x, y, width, height), new Color(11, 16, 15, 225), isFilled: true);
            GUI.DrawRectangle(sb, new Rectangle(x, y, width, 1), new Color(46, 62, 58, 125), isFilled: true);
            GUI.DrawRectangle(sb, new Rectangle(x, y + height - 1, width, 1), new Color(6, 9, 9, 210), isFilled: true);
        }

        private static float MinDistanceToLooseCurve(Vector2 pt, Vector2 p0, Vector2 p1, Vector2 p2, Vector2 p3)
        {
            float d = Vector2.Distance(pt, p3);
            d = Math.Min(d, Vector2.Distance(pt, CableRenderHelpers.EvaluateCubicBezier(p0, p1, p2, p3, 0.75f)));
            d = Math.Min(d, Vector2.Distance(pt, CableRenderHelpers.EvaluateCubicBezier(p0, p1, p2, p3, 0.50f)));
            d = Math.Min(d, Vector2.Distance(pt, CableRenderHelpers.EvaluateCubicBezier(p0, p1, p2, p3, 0.25f)));
            return d;
        }

        private void ComputeConnectedCurve(int wireIndex, Vector2 p0, Vector2 p3, out Vector2 p1, out Vector2 p2)
        {
            float span = Math.Max(S(28f), (p3.X - p0.X) * 0.44f);
            float sag = S(6.5f) + (wireIndex % 2) * S(3.5f);
            // Saída estritamente horizontal pela bucha do prensa-cabo antes de iniciar a curva.
            p1 = p0 + new Vector2(span, 0f);
            p2 = p3 + new Vector2(-span, sag * 0.45f);
        }

        private void ComputeDanglingCurve(int wireIndex, Vector2 p0, Rectangle boxRect, out Vector2 p0Out, out Vector2 p1, out Vector2 p2, out Vector2 p3)
        {
            p0Out = p0;
            p3 = GetDanglingTipPosition(wireIndex, p0, boxRect);
            // Trecho inicial reto saindo do prensa-cabo seguido de queda suave por gravidade.
            p1 = p0 + new Vector2(S(15f), 0f);
            p2 = p3 + new Vector2(-S(8f), -S(6f));
        }

        private void DrawLeftGlandBox(SpriteBatch sb, int wireIndex, Point shakePt, bool isActive)
        {
            Rectangle glandRect = UiGeometry.OffsetRect(_leftGlandRects[wireIndex], shakePt);
            Color wireColor = CableRenderHelpers.GetPhaseStripColor(WireJacketColors[_wires[wireIndex].PhaseIndex]);

            CableRenderHelpers.DrawTerminalPlate(
                sb,
                glandRect,
                isActive ? MinigameRenderHelpers.CyanTelemetry : Color.Lerp(CableRenderHelpers.TerminalBevelBorder, wireColor, 0.30f),
                Scale);

            int stripW = Math.Max(3, Si(3.5f));
            var bandRect = new Rectangle(glandRect.X + Si(2), glandRect.Y + Si(2), stripW, glandRect.Height - Si(4));
            GUI.DrawRectangle(sb, bandRect, wireColor, isFilled: true);
        }

        private void DrawTerminalBase(SpriteBatch sb, int terminalIndex, Vector2 shake, Point shakePt, bool isHovered, bool failStrobe)
        {
            Rectangle termRect = UiGeometry.OffsetRect(_rightTerminals[terminalIndex], shakePt);
            int connectedWire = _terminalToWire[terminalIndex];
            bool isOccupied = connectedWire >= 0;
            bool isFailedTerm = _isFailing && terminalIndex == _failedTerminalIndex;
            bool acceptingWire = !isOccupied && !_isFailing && (_isDraggingWire || _activeWireIndex >= 0);

            int phaseIdx = _terminalPhase[terminalIndex];
            Color rawPhaseColor = WireJacketColors[phaseIdx];
            Color stripColor = CableRenderHelpers.GetPhaseStripColor(rawPhaseColor);
            Color labelColor = isFailedTerm && failStrobe
                ? MinigameRenderHelpers.CriticalRed
                : CableRenderHelpers.GetPhaseLabelColor(rawPhaseColor);

            Color borderColor = isFailedTerm
                ? (failStrobe ? MinigameRenderHelpers.CriticalRed : MinigameRenderHelpers.AmberAlert)
                : (isOccupied
                    ? MinigameRenderHelpers.NominalGreen
                    : (acceptingWire && isHovered
                        ? MinigameRenderHelpers.CyanTelemetry
                        : (acceptingWire ? MinigameRenderHelpers.BorderHighlight : Color.Lerp(CableRenderHelpers.TerminalBevelBorder, rawPhaseColor, 0.30f))));

            CableRenderHelpers.DrawTerminalPlate(sb, termRect, borderColor, Scale);

            int stripW = Math.Max(3, Si(3.5f));
            var colorStrip = new Rectangle(termRect.Right - stripW - Si(2), termRect.Y + Si(2), stripW, termRect.Height - Si(4));
            GUI.DrawRectangle(sb, colorStrip, stripColor, isFilled: true);

            CableRenderHelpers.DrawTerminalSocketRing(sb, _screwCenters[terminalIndex] + shake, _screwBaseSizes[terminalIndex], Scale);

            Vector2 ledPos = _ledCenters[terminalIndex] + shake;
            float ledSize = _ledSizes[terminalIndex];

            bool ledLit;
            Color ledColor;
            float ledGlow = 0f;
            if (_isFailing)
            {
                if (isFailedTerm)
                {
                    ledLit = true;
                    ledColor = MinigameRenderHelpers.CriticalRed;
                    ledGlow = failStrobe ? 0.44f : 0.22f;
                }
                else
                {
                    ledLit = failStrobe;
                    ledColor = MinigameRenderHelpers.CriticalRed;
                    ledGlow = failStrobe ? 0.20f : 0f;
                }
            }
            else
            {
                ledLit = isOccupied;
                ledColor = MinigameRenderHelpers.NominalGreen;
                ledGlow = isOccupied ? (_isCompletingSuccess ? 0.34f : 0.20f) : 0f;
            }

            CableRenderHelpers.DrawIndicatorLed(sb, ledPos, ledSize, ledColor, ledLit, ledGlow);

            MinigameRenderHelpers.DrawCenteredText(
                sb,
                TerminalCodes[phaseIdx],
                _labelCenters[terminalIndex] + shake,
                labelColor,
                _labelTextScales[terminalIndex]);
        }

        private void DrawTerminalScrew(SpriteBatch sb, int terminalIndex, Vector2 shake, bool isHovered, bool failStrobe)
        {
            int connectedWire = _terminalToWire[terminalIndex];
            bool isOccupied = connectedWire >= 0;
            bool isFailedTerm = _isFailing && terminalIndex == _failedTerminalIndex;
            bool acceptingWire = !isOccupied && !_isFailing && (_isDraggingWire || _activeWireIndex >= 0);

            Vector2 screwCenter = _screwCenters[terminalIndex] + shake;
            float baseScrewSize = _screwBaseSizes[terminalIndex];
            float tighten = isOccupied ? _wires[connectedWire].ScrewTightenProgress : 0f;
            float easedTighten = UiGeometry.EaseOutCubic(tighten);
            float screwSize = baseScrewSize * MathHelper.Lerp(1.06f, 0.94f, easedTighten);
            float screwAngle = MathHelper.Lerp(0.42f, 0.42f + MathHelper.TwoPi * 1.25f, easedTighten);
            float unseated = 1f - easedTighten;

            Color screwTint = isFailedTerm && failStrobe
                ? Color.Lerp(Color.White, MinigameRenderHelpers.CriticalRed, 0.45f)
                : (isOccupied
                    ? Color.Lerp(Color.White, MinigameRenderHelpers.NominalGreen, 0.16f)
                    : new Color(202, 208, 206, 255));

            if (acceptingWire && isHovered)
            {
                CableRenderHelpers.DrawRingOutline(sb, screwCenter, screwSize * 0.62f, MinigameRenderHelpers.CyanTelemetry * 0.85f, segments: 24, width: Math.Max(1.4f, S(1.6f)));
            }

            CableRenderHelpers.DrawVanillaScrew(
                sb,
                screwCenter,
                screwSize,
                screwAngle,
                screwTint,
                shadowOffsetPx: S(1.4f) * unseated);
        }

        private Vector2 GetDanglingTipPosition(int wireIndex, Vector2 anchorPos, Rectangle boxRect)
        {
            float sway = MathF.Sin(_animTime * 1.2f + _wires[wireIndex].SwayPhase) * S(0.95f);
            Vector2 jitter = Vector2.Zero;
            if (Context.SubmarineInstability > 0.35f)
            {
                Vector2 rawJitter = Context.MotionTracker.MechanicalJitterPixels * 0.15f;
                float maxJit = S(1.8f);
                jitter = new Vector2(
                    Math.Clamp(rawJitter.X, -maxJit, maxJit),
                    Math.Clamp(rawJitter.Y, -maxJit, maxJit));
            }

            float tipX = anchorPos.X + S(28f) + (wireIndex % 2) * S(5f) + sway + jitter.X;
            float tipY = Math.Min(boxRect.Bottom - S(9f), anchorPos.Y + S(11f) + jitter.Y);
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

            if (_statusFormatInvalid)
            {
                StatusReadout = Tf("rte.ui.dist_wire.status", "WIRES: {0}/{1}", connected, WireCount);
                return;
            }

            try
            {
                StatusReadout = string.Format(CultureInfo.InvariantCulture, _txtStatusPattern, connected, WireCount);
            }
            catch (FormatException ex)
            {
                _statusFormatInvalid = true;
                ModLog.Warn($"Invalid format string for 'rte.ui.dist_wire.status' ('{_txtStatusPattern}'): {ex.Message}");
                StatusReadout = Tf("rte.ui.dist_wire.status", "WIRES: {0}/{1}", connected, WireCount);
            }
        }

        private void EnsureLayout(Rectangle canvas)
        {
            float scale = Scale;
            GUIFont? currentFont = GUIStyle.SmallFont ?? GUIStyle.Font;
            if (canvas == Rectangle.Empty ||
                (canvas == _lastCanvasRect &&
                 MathF.Abs(_lastLayoutScale - scale) < 0.0001f &&
                 ReferenceEquals(_lastLayoutFont, currentFont)))
            {
                return;
            }

            _lastCanvasRect = canvas;
            _lastLayoutScale = scale;
            _lastLayoutFont = currentFont;

            _boxRect = new Rectangle(
                canvas.X + Si(8),
                canvas.Y + Si(6),
                canvas.Width - Si(16),
                canvas.Height - Si(12));

            int topArea = _boxRect.Y + Si(20);
            int bottomArea = _boxRect.Bottom - Si(8);
            int usableH = Math.Max(Si(75), bottomArea - topArea);
            _rowSpan = usableH / (float)WireCount;

            _topRailY = topArea + Si(2);
            _bottomRailY = bottomArea - Si(6);

            int termW = Math.Clamp(_boxRect.Width - Si(98), Si(60), Si(76));
            int termH = Math.Max(Si(17), Math.Min(Si(25), (int)(_rowSpan - Si(3))));
            int termX = _boxRect.Right - termW - Si(10);

            int glandW = Si(14);
            int glandH = Math.Clamp(termH - Si(4), Si(15), Si(20));
            int glandX = _boxRect.X + Si(10);

            float baseLabelScale = 0.58f * scale;

            for (int i = 0; i < WireCount; i++)
            {
                int cy = (int)MathF.Round(topArea + _rowSpan * (i + 0.5f));

                var glandRect = new Rectangle(glandX, cy - glandH / 2, glandW, glandH);
                _leftGlandRects[i] = glandRect;
                // O início do cabo fica oculto dentro da porca sextavada do prensa-cabo.
                _leftGlandAnchors[i] = new Vector2(glandRect.Right + S(1.0f), cy);

                var termRect = new Rectangle(termX, cy - termH / 2, termW, termH);
                _rightTerminals[i] = termRect;

                float baseScrewSize = Math.Clamp(termH - S(3f), S(13.5f), S(18f));
                float screwX = termRect.X + S(4.5f);
                _screwBaseSizes[i] = baseScrewSize;
                _screwCenters[i] = new Vector2(screwX, cy);

                // LED e texto levemente mais à direita com margem dinâmica segura antes da faixa lateral.
                float ledSize = Math.Clamp(termH - S(6f), S(11f), S(14.5f));
                float screwRight = screwX + baseScrewSize * 0.5f;
                float stripInset = S(7.5f);
                float minLabelRoom = S(24f);
                float minLedX = screwRight + S(3.5f) + ledSize * 0.5f;
                float maxLedX = termRect.Right - stripInset - minLabelRoom - ledSize * 0.5f;
                float idealLedX = screwRight + S(7.5f) + ledSize * 0.5f;
                float ledX = Math.Clamp(idealLedX, minLedX, Math.Max(minLedX, maxLedX));
                _ledSizes[i] = ledSize;
                _ledCenters[i] = new Vector2(ledX, cy);

                float labelLeft = ledX + ledSize * 0.5f + S(4.5f);
                float labelRight = termRect.Right - stripInset;
                float maxLabelW = Math.Max(S(14f), labelRight - labelLeft);
                _labelCenters[i] = new Vector2((labelLeft + labelRight) * 0.5f, cy);

                string code = TerminalCodes[_terminalPhase[i]];
                Vector2 textSize = MinigameRenderHelpers.MeasureSmallText(code, baseLabelScale);
                _labelTextScales[i] = (textSize.X > maxLabelW && textSize.X > 1f)
                    ? baseLabelScale * Math.Clamp(maxLabelW / textSize.X, 0.70f, 1f)
                    : baseLabelScale;
            }
        }
    }
}
#endif
