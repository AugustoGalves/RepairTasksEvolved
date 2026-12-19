#if CLIENT
using System;
using Barotrauma;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using RepairTasksEvolved.Client.UI;

namespace RepairTasksEvolved.Client.Minigames.Implementations.StatusMonitor
{
    public sealed class MonitorReconnectCablesMinigame : RepairMinigameBase
    {
        private const int PinCount = 4;
        private const int MaxSparks = 36;
        private const float FailureAnimDuration = 0.46f;
        private const float SuccessAnimDuration = 0.28f;

        private static readonly string[] PinLabels = { "D+", "D-", "GND", "SHLD" };
        private static readonly string[] PinSymbols = { "▲", "■", "●", "◆" };

        private static readonly Color[] PinColors =
        {
            new Color(170, 134, 58, 255),  // D+   - Tarnished Ochre
            new Color(64, 130, 150, 255),  // D-   - Weathered Slate Blue
            new Color(124, 132, 138, 255), // GND  - Oxidized Lead Grey
            new Color(70, 138, 90, 255)    // SHLD - Industrial Olive Green
        };

        private readonly int[] _terminalOrder = new int[PinCount];
        private readonly int[] _connectedToTerminal = new int[PinCount];
        private readonly float[] _screwTightenProgress = new float[PinCount];
        private readonly float[] _swayPhases = new float[PinCount];
        private readonly bool[] _failedSlotFlags = new bool[PinCount];
        private readonly Rectangle[] _wireOrigins = new Rectangle[PinCount];
        private readonly Rectangle[] _termRects = new Rectangle[PinCount];
        private readonly Vector2[] _screwCenters = new Vector2[PinCount];
        private readonly float[] _screwBaseSizes = new float[PinCount];
        private readonly Vector2[] _ledCenters = new Vector2[PinCount];
        private readonly float[] _ledSizes = new float[PinCount];
        private readonly float[] _labelStartXs = new float[PinCount];
        private readonly float[] _labelMaxWidths = new float[PinCount];
        private readonly CableRenderHelpers.SparkParticle[] _sparks = new CableRenderHelpers.SparkParticle[MaxSparks];

        private Rectangle _lastCanvasRect = Rectangle.Empty;
        private Rectangle _scopeRect = Rectangle.Empty;
        private Rectangle _busPanelRect = Rectangle.Empty;
        private Rectangle _termSwitchRect = Rectangle.Empty;
        private Rectangle _testBtn = Rectangle.Empty;
        private int _testBtnSize;
        private float _testLabelScale = 0.70f;
        private Vector2 _testLabelSize = Vector2.Zero;

        private string _txtTestBus = string.Empty;
        private string _txtOk = string.Empty;
        private string _txtFaultBoth = string.Empty;
        private string _txtFaultWire = string.Empty;
        private string _txtFaultTerm = string.Empty;

        private bool _requiresTermination120Ohm;
        private bool _isTermination120OhmOn;
        private int _draggingWire = -1;
        private float _waveAnim;
        private float _animTime;
        private float _screwAnimTimer;

        private bool _isFailing;
        private float _failureTimer;
        private bool _failedDueToTermination;
        private int _failureSparkBursts;

        private bool _isCompletingSuccess;
        private float _successTimer;

        public override bool ShouldHideDefaultCursor(Rectangle canvasRect, Vector2 mousePos)
        {
            if (PendingOutcome.HasValue || _isFailing || _isCompletingSuccess)
            {
                return false;
            }

            if (!CableRenderHelpers.HasScrewdriverCursorTextures() || !canvasRect.Contains(mousePos))
            {
                return false;
            }

            UpdateLayout(canvasRect);
            return !_termSwitchRect.Contains(mousePos) && !_testBtn.Contains(mousePos);
        }

        protected override void OnInitialize()
        {
            CableRenderHelpers.EnsureTextures();
            CableRenderHelpers.EnsureScrewdriverCursorLoaded();

            _lastCanvasRect = Rectangle.Empty;

            _txtTestBus = T("rte.ui.mon_cab.test", "TEST BUS");
            _txtOk = T("rte.ui.mon_cab.ok", "BUS OK");
            _txtFaultBoth = T("rte.ui.mon_cab.fault_both", "BUS & 120Ω FAULT");
            _txtFaultWire = T("rte.ui.mon_cab.fault_wire", "PINOUT FAULT");
            _txtFaultTerm = T("rte.ui.mon_cab.fault_term", "120Ω MISMATCH");

            for (int i = 0; i < PinCount; i++)
            {
                _terminalOrder[i] = i;
                _connectedToTerminal[i] = -1;
                _screwTightenProgress[i] = 0f;
                _failedSlotFlags[i] = false;
                _swayPhases[i] = (float)(Rng.NextDouble() * Math.PI * 2.0);
            }

            for (int i = PinCount - 1; i > 0; i--)
            {
                int j = Rng.Next(i + 1);
                (_terminalOrder[i], _terminalOrder[j]) = (_terminalOrder[j], _terminalOrder[i]);
            }

            // Evita ordem trivial totalmente alinhada (0, 1, 2, 3).
            bool allAligned = true;
            for (int i = 0; i < PinCount; i++)
            {
                if (_terminalOrder[i] != i)
                {
                    allAligned = false;
                    break;
                }
            }
            if (allAligned)
            {
                int first = _terminalOrder[0];
                for (int i = 0; i < PinCount - 1; i++)
                {
                    _terminalOrder[i] = _terminalOrder[i + 1];
                }
                _terminalOrder[PinCount - 1] = first;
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

            _isFailing = false;
            _failureTimer = 0f;
            _failedDueToTermination = false;
            _failureSparkBursts = 0;
            _isCompletingSuccess = false;
            _successTimer = 0f;

            StatusReadout = string.Empty;
        }

        public override void Update(float deltaTime, Rectangle canvasRect, Vector2 mousePos)
        {
            float dt = float.IsFinite(deltaTime) ? Math.Clamp(deltaTime, 0f, 0.1f) : 0f;
            _animTime += dt;
            _waveAnim += dt * 7.5f;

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
                    SpawnFailureSparks(10, MinigameRenderHelpers.CriticalRed);
                }
                else if (_failureSparkBursts == 2 && _failureTimer >= 0.28f)
                {
                    _failureSparkBursts = 3;
                    SpawnFailureSparks(8, MinigameRenderHelpers.AmberAlert);
                }

                if (_failureTimer >= FailureAnimDuration)
                {
                    CompleteFailure();
                }
                return;
            }

            if (_isCompletingSuccess)
            {
                _successTimer += dt;
                if (_successTimer >= SuccessAnimDuration)
                {
                    CompleteSuccess();
                }
                return;
            }

            for (int slot = 0; slot < PinCount; slot++)
            {
                if (IsSlotOccupied(slot))
                {
                    if (_screwTightenProgress[slot] < 1f)
                    {
                        _screwTightenProgress[slot] = Math.Min(1f, _screwTightenProgress[slot] + dt * 3.8f);
                    }
                }
                else
                {
                    _screwTightenProgress[slot] = 0f;
                }
            }

            if (_draggingWire >= 0 && !IsPrimaryMouseDown())
            {
                UpdateLayout(canvasRect);
                TrySnapWireToTerminal(_draggingWire, mousePos);
                _draggingWire = -1;
            }
        }

        public override void OnMouseDown(MinigameMouseButton button, Vector2 mousePos, Rectangle canvasRect)
        {
            if (button != MinigameMouseButton.Left || _isFailing || _isCompletingSuccess || PendingOutcome.HasValue)
            {
                return;
            }

            UpdateLayout(canvasRect);

            if (_termSwitchRect.Contains(mousePos))
            {
                _isTermination120OhmOn = !_isTermination120OhmOn;
                Context.Audio.PlaySwitchToggle();
                return;
            }

            if (_testBtn.Contains(mousePos))
            {
                OnConfirmShortcut();
                return;
            }

            // Permite desconectar/rearranjar clicando diretamente no parafuso ocupado.
            for (int slot = 0; slot < PinCount; slot++)
            {
                int wired = GetWireInSlot(slot);
                if (wired >= 0 && Vector2.Distance(mousePos, _screwCenters[slot]) <= S(12f))
                {
                    _connectedToTerminal[wired] = -1;
                    _screwTightenProgress[slot] = 0f;
                    _draggingWire = wired;
                    _screwAnimTimer = 0.24f;
                    Context.Audio.PlayWireSnap();
                    return;
                }
            }

            // Permite pegar o cabo pela bota de origem, ponta solta ou meio do trecho solto.
            for (int w = 0; w < PinCount; w++)
            {
                bool hitOrigin = _wireOrigins[w].Contains(mousePos);
                bool hitLoose = false;

                if (_connectedToTerminal[w] < 0)
                {
                    ComputeDanglingCurve(w, GetWireOriginAnchor(w), _busPanelRect, out Vector2 p0, out Vector2 p1, out Vector2 p2, out Vector2 p3);
                    Vector2 mid = CableRenderHelpers.EvaluateCubicBezier(p0, p1, p2, p3, 0.5f);
                    hitLoose = Vector2.Distance(mousePos, p3) <= S(14f) || Vector2.Distance(mousePos, mid) <= S(14f);
                }

                if (hitOrigin || hitLoose)
                {
                    int prevSlot = _connectedToTerminal[w];
                    if (prevSlot >= 0)
                    {
                        _screwTightenProgress[prevSlot] = 0f;
                    }

                    _connectedToTerminal[w] = -1;
                    _draggingWire = w;
                    _screwAnimTimer = 0.24f;
                    Context.Audio.PlayWireSnap();
                    return;
                }
            }
        }

        public override void OnMouseUp(MinigameMouseButton button, Vector2 mousePos, Rectangle canvasRect)
        {
            if (button != MinigameMouseButton.Left || _isFailing || _isCompletingSuccess || _draggingWire < 0)
            {
                return;
            }

            UpdateLayout(canvasRect);
            TrySnapWireToTerminal(_draggingWire, mousePos);
            _draggingWire = -1;
        }

        private int FindSnapSlot(Vector2 dropPos)
        {
            float snapRadius = MathHelper.Lerp(S(16f), S(24f), Context.EffectiveSkillFactor);

            int bestSlot = -1;
            float bestDist = float.MaxValue;

            for (int slot = 0; slot < PinCount; slot++)
            {
                Rectangle tr = _termRects[slot];
                float distScrew = Vector2.Distance(dropPos, _screwCenters[slot]);
                float clampedX = Math.Clamp(dropPos.X, tr.Left, tr.Right);
                float clampedY = Math.Clamp(dropPos.Y, tr.Top, tr.Bottom);
                float distRect = Vector2.Distance(dropPos, new Vector2(clampedX, clampedY));
                float dist = Math.Min(distScrew, distRect);

                if (tr.Contains(dropPos) || dist <= snapRadius)
                {
                    if (dist < bestDist)
                    {
                        bestDist = dist;
                        bestSlot = slot;
                    }
                }
            }

            return bestSlot;
        }

        private void TrySnapWireToTerminal(int wireIndex, Vector2 dropPos)
        {
            int bestSlot = FindSnapSlot(dropPos);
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
                _screwTightenProgress[bestSlot] = 0.04f;
                _screwAnimTimer = 0.56f;

                CableRenderHelpers.SpawnSparks(_sparks, Rng, _screwCenters[bestSlot], PinColors[wireIndex], 9, Scale);
                Context.Audio.PlayWireSnap();
            }
        }

        protected override void OnConfirmShortcut()
        {
            if (_isFailing || _isCompletingSuccess || PendingOutcome.HasValue)
            {
                return;
            }

            _draggingWire = -1;

            bool anyWireWrong = false;
            for (int slot = 0; slot < PinCount; slot++)
            {
                int expectedWire = _terminalOrder[slot];
                bool slotCorrect = _connectedToTerminal[expectedWire] == slot;
                _failedSlotFlags[slot] = !slotCorrect;
                if (!slotCorrect)
                {
                    anyWireWrong = true;
                }
            }

            bool terminationWrong = _isTermination120OhmOn != _requiresTermination120Ohm;
            if (anyWireWrong || terminationWrong)
            {
                TriggerFailureSequence(anyWireWrong, terminationWrong);
                return;
            }

            _isCompletingSuccess = true;
            _successTimer = 0f;
            StatusReadout = _txtOk;
            Context.Audio.PlayBeepSuccess();

            for (int slot = 0; slot < PinCount; slot++)
            {
                CableRenderHelpers.SpawnSparks(_sparks, Rng, _screwCenters[slot], MinigameRenderHelpers.NominalGreen, 5, Scale);
            }
        }

        private void TriggerFailureSequence(bool anyWireWrong, bool terminationWrong)
        {
            _isFailing = true;
            _failureTimer = 0f;
            _failedDueToTermination = terminationWrong;
            _failureSparkBursts = 1;
            _screwAnimTimer = 0f;

            if (anyWireWrong && terminationWrong)
            {
                StatusReadout = _txtFaultBoth;
            }
            else if (anyWireWrong)
            {
                StatusReadout = _txtFaultWire;
            }
            else
            {
                StatusReadout = _txtFaultTerm;
            }

            SpawnFailureSparks(14, MinigameRenderHelpers.CriticalRed);
            SpawnFailureSparks(8, MinigameRenderHelpers.AmberAlert);
            Context.Audio.PlayBuzzError();
        }

        private void SpawnFailureSparks(int count, Color color)
        {
            bool spawnedAny = false;
            for (int slot = 0; slot < PinCount; slot++)
            {
                if (_failedSlotFlags[slot])
                {
                    CableRenderHelpers.SpawnSparks(_sparks, Rng, _screwCenters[slot], color, Math.Max(4, count / 2), Scale);
                    spawnedAny = true;
                }
            }

            if (_failedDueToTermination && _termSwitchRect.Width > 0)
            {
                CableRenderHelpers.SpawnSparks(_sparks, Rng, _termSwitchRect.Center.ToVector2(), color, Math.Max(6, count / 2), Scale);
                spawnedAny = true;
            }

            if (!spawnedAny)
            {
                CableRenderHelpers.SpawnSparks(_sparks, Rng, _screwCenters[0], color, count, Scale);
            }
        }

        private bool AreDataLinesConnectedCorrectly()
        {
            int dPlusSlot = _connectedToTerminal[0];
            int dMinusSlot = _connectedToTerminal[1];
            return dPlusSlot >= 0 && _terminalOrder[dPlusSlot] == 0 &&
                   dMinusSlot >= 0 && _terminalOrder[dMinusSlot] == 1;
        }

        private int GetWireInSlot(int slot)
        {
            for (int w = 0; w < PinCount; w++)
            {
                if (_connectedToTerminal[w] == slot)
                {
                    return w;
                }
            }
            return -1;
        }

        private bool IsSlotOccupied(int slot) => GetWireInSlot(slot) >= 0;

        public override void Draw(SpriteBatch sb, Rectangle canvasRect, Vector2 mousePos)
        {
            CableRenderHelpers.EnsureTextures();
            UpdateLayout(canvasRect);

            Vector2 shake = _isFailing
                ? CableRenderHelpers.ComputeFailureShake(_failureTimer, FailureAnimDuration, Scale, seed: 31)
                : Vector2.Zero;
            var shakePt = new Point((int)MathF.Round(shake.X), (int)MathF.Round(shake.Y));

            float failNorm = _isFailing ? Math.Clamp(_failureTimer / FailureAnimDuration, 0f, 1f) : 0f;
            bool failStrobe = _isFailing && MathF.Cos(failNorm * MathF.PI * 5f) >= 0f;

            Rectangle shakenScope = OffsetRect(_scopeRect, shakePt);
            Rectangle shakenBus = OffsetRect(_busPanelRect, shakePt);

            DrawOscilloscopeDisplay(sb, shakenScope, failStrobe);

            // Chassi interno do barramento com parafusos vanilla nos 4 cantos.
            Color busBorder = _isFailing && failStrobe
                ? MinigameRenderHelpers.CriticalRed
                : (_isCompletingSuccess ? MinigameRenderHelpers.NominalGreen : MinigameRenderHelpers.BorderSteel);
            MinigameRenderHelpers.DrawPanelBox(sb, shakenBus, MinigameRenderHelpers.RecessBg, busBorder, 1);
            CableRenderHelpers.DrawChassisCornerBolts(sb, shakenBus, Scale, S(10f), S(6.5f));

            int hoveredSnapSlot = (!_isFailing && _draggingWire >= 0) ? FindSnapSlot(mousePos) : -1;
            float wireThickness = Math.Max(3.8f, S(4.6f));
            int arcSeed = (int)(_failureTimer * 40f) * 31 + 19;

            // 1. Base dos bornes à direita (sem parafuso ainda, para que o cabo entre por baixo dele).
            for (int slot = 0; slot < PinCount; slot++)
            {
                DrawDestinationBase(sb, slot, shake, shakePt, slot == hoveredSnapSlot, failStrobe);
            }

            // 2. Botas de origem à esquerda.
            for (int w = 0; w < PinCount; w++)
            {
                DrawSourceBoot(sb, w, shakePt, mousePos);
            }

            // 3. Cabos conectados indo direto até o centro do parafuso, com bota nervurada estilo vanilla.
            for (int w = 0; w < PinCount; w++)
            {
                int slot = _connectedToTerminal[w];
                if (slot < 0 || _draggingWire == w)
                {
                    continue;
                }

                Vector2 p0 = GetWireOriginAnchor(w) + shake;
                Vector2 p3 = _screwCenters[slot] + shake;
                float sag = S(10f) + (w % 2) * S(4.5f);
                float span = Math.Max(S(30f), (p3.X - p0.X) * 0.44f);
                Vector2 p1 = p0 + new Vector2(span, sag);
                Vector2 p2 = p3 + new Vector2(-span, sag * 0.65f);

                bool faultWire = _isFailing && _failedSlotFlags[slot];
                Color cableColor = faultWire
                    ? Color.Lerp(PinColors[w], MinigameRenderHelpers.CriticalRed, failStrobe ? 0.55f : 0.25f)
                    : PinColors[w];

                CableRenderHelpers.DrawContinuousCable(
                    sb, p0, p1, p2, p3,
                    cableColor,
                    wireThickness,
                    Scale,
                    isSelected: _isCompletingSuccess || (faultWire && failStrobe),
                    drawLooseFerrule: false,
                    wearSeed: w * 29 + 17);

                Vector2 endDir = CableRenderHelpers.ComputeEndTangent(p0, p1, p2, p3);
                CableRenderHelpers.DrawTerminalBoot(
                    sb,
                    p3,
                    endDir,
                    _screwBaseSizes[slot],
                    wireThickness,
                    Scale,
                    faultWire ? (failStrobe ? MinigameRenderHelpers.CriticalRed : MinigameRenderHelpers.AmberAlert) : null);

                Vector2 startDir = CableRenderHelpers.ComputeStartTangent(p0, p1, p2, p3);
                CableRenderHelpers.DrawWireEntryCollar(sb, p0, startDir, wireThickness, Scale);
            }

            // 4. Parafusos desenhados POR CIMA dos cabos conectados e das botas nervuradas.
            for (int slot = 0; slot < PinCount; slot++)
            {
                DrawDestinationScrew(sb, slot, shake, slot == hoveredSnapSlot, failStrobe);
            }

            // 5. Cabos soltos pendurados (desenhados à frente dos parafusos).
            for (int w = 0; w < PinCount; w++)
            {
                if (_connectedToTerminal[w] >= 0 || _draggingWire == w)
                {
                    continue;
                }

                ComputeDanglingCurve(w, GetWireOriginAnchor(w) + shake, shakenBus, out Vector2 p0, out Vector2 p1, out Vector2 p2, out Vector2 p3);
                Vector2 mid = CableRenderHelpers.EvaluateCubicBezier(p0, p1, p2, p3, 0.5f);

                bool hovered = !_isFailing && (OffsetRect(_wireOrigins[w], shakePt).Contains(mousePos) || Vector2.Distance(mousePos, p3) <= S(14f) || Vector2.Distance(mousePos, mid) <= S(14f));
                CableRenderHelpers.DrawContinuousCable(
                    sb, p0, p1, p2, p3,
                    PinColors[w],
                    wireThickness,
                    Scale,
                    isSelected: hovered,
                    drawLooseFerrule: true,
                    wearSeed: w * 29 + 17);

                Vector2 startDir = CableRenderHelpers.ComputeStartTangent(p0, p1, p2, p3);
                CableRenderHelpers.DrawWireEntryCollar(sb, p0, startDir, wireThickness, Scale);
            }

            // 6. Cabo sendo arrastado pelo jogador.
            if (!_isFailing && _draggingWire >= 0 && _draggingWire < PinCount)
            {
                int w = _draggingWire;
                Vector2 p0 = GetWireOriginAnchor(w) + shake;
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

                Vector2 startDir = CableRenderHelpers.ComputeStartTangent(p0, p1, p2, p3);
                CableRenderHelpers.DrawWireEntryCollar(sb, p0, startDir, wireThickness, Scale);
            }

            // 7. Arcos elétricos saindo diretamente dos parafusos em falha.
            if (_isFailing)
            {
                for (int slot = 0; slot < PinCount; slot++)
                {
                    if (!_failedSlotFlags[slot])
                    {
                        continue;
                    }

                    Vector2 arcStart = _screwCenters[slot] + shake;
                    Vector2 arcEnd = _ledCenters[slot] + shake;
                    CableRenderHelpers.DrawElectricArc(sb, arcStart, arcEnd, Math.Max(1.1f, S(1.3f)), MinigameRenderHelpers.AmberAlert, 5, arcSeed + slot * 13, S(4.5f));
                }
            }

            CableRenderHelpers.DrawSparks(sb, _sparks, Scale);

            if (_isFailing)
            {
                CableRenderHelpers.DrawFailureFlashOverlay(sb, shakenBus, failNorm, Scale);
            }

            // Alavanca vertical oficial ("SwitchVertical" do style.xml) + "120Ω".
            Rectangle switchRectDraw = (_isFailing && _failedDueToTermination) ? OffsetRect(_termSwitchRect, shakePt) : _termSwitchRect;
            DrawTerminationSwitch(sb, switchRectDraw, mousePos, failStrobe);
            if (_isFailing && _failedDueToTermination)
            {
                GUI.DrawRectangle(sb, switchRectDraw, (failStrobe ? MinigameRenderHelpers.CriticalRed : MinigameRenderHelpers.AmberAlert) * 0.9f, isFilled: false);
                CableRenderHelpers.DrawElectricArc(
                    sb,
                    new Vector2(switchRectDraw.Left + S(4f), switchRectDraw.Top + S(6f)),
                    new Vector2(switchRectDraw.Left + S(18f), switchRectDraw.Bottom - S(6f)),
                    Math.Max(1.1f, S(1.25f)),
                    MinigameRenderHelpers.CriticalRed,
                    5,
                    arcSeed + 71,
                    S(4.5f));
            }

            // Botão vermelho oficial ("PowerButton" do style.xml) + texto.
            DrawTestBusButton(sb, _testBtn, mousePos);

            if (!_isFailing && !_isCompletingSuccess && !_termSwitchRect.Contains(mousePos) && !_testBtn.Contains(mousePos))
            {
                CableRenderHelpers.DrawScrewdriverCursor(sb, canvasRect, mousePos, Scale, _screwAnimTimer);
            }
        }

        private void ComputeDanglingCurve(int wireIndex, Vector2 anchorPos, Rectangle boxRect, out Vector2 p0, out Vector2 p1, out Vector2 p2, out Vector2 p3)
        {
            p0 = anchorPos;
            p3 = GetDanglingTipPosition(wireIndex, anchorPos, boxRect);
            p1 = p0 + new Vector2(S(9f), S(2f));
            p2 = p3 + new Vector2(-S(4f), -S(5f));
        }

        private void DrawTestBusButton(SpriteBatch sb, Rectangle rect, Vector2 mousePos)
        {
            bool hovered = !_isFailing && !_isCompletingSuccess && rect.Contains(mousePos);
            bool pressed = hovered && IsPrimaryMouseDown();
            float gap = S(4f);
            float labelW = _testLabelSize.X > 1f ? _testLabelSize.X : S(90f);
            float totalGroupW = _testBtnSize + gap + labelW;
            int iconX = Math.Max(rect.X, (int)MathF.Round(rect.Right - totalGroupW));
            var iconRect = new Rectangle(iconX, rect.Center.Y - _testBtnSize / 2, _testBtnSize, _testBtnSize);

            GUIComponent.ComponentState state = pressed
                ? GUIComponent.ComponentState.Pressed
                : (hovered ? GUIComponent.ComponentState.Hover : GUIComponent.ComponentState.None);

            if (!MinigameRenderHelpers.DrawStyleSpriteFit(sb, "PowerButton", iconRect, state))
            {
                CableRenderHelpers.DrawFilledCircle(sb, iconRect.Center.ToVector2(), _testBtnSize * 0.46f, MinigameRenderHelpers.CriticalRed);
            }

            float textY = iconRect.Center.Y - (_testLabelSize.Y > 1f ? _testLabelSize.Y * 0.5f : S(4.5f));
            Color textCol = hovered ? MinigameRenderHelpers.TextPrimary : MinigameRenderHelpers.HeadingVanilla;
            MinigameRenderHelpers.DrawLeftText(sb, _txtTestBus, new Vector2(iconRect.Right + gap, textY), textCol, _testLabelScale);
        }

        private void DrawTerminationSwitch(SpriteBatch sb, Rectangle rect, Vector2 mousePos, bool failStrobe)
        {
            bool hovered = !_isFailing && !_isCompletingSuccess && rect.Contains(mousePos);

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

            Color labelCol = _isFailing && _failedDueToTermination
                ? (failStrobe ? MinigameRenderHelpers.CriticalRed : MinigameRenderHelpers.AmberAlert)
                : (hovered
                    ? MinigameRenderHelpers.TextPrimary
                    : (_isTermination120OhmOn ? MinigameRenderHelpers.NominalGreen : MinigameRenderHelpers.TextMuted));

            MinigameRenderHelpers.DrawLeftText(sb, ohmText, new Vector2(textX, textY), labelCol, textScale);
        }

        private void DrawSourceBoot(SpriteBatch sb, int wireIndex, Point shakePt, Vector2 mousePos)
        {
            Rectangle wRect = OffsetRect(_wireOrigins[wireIndex], shakePt);
            Color col = PinColors[wireIndex];
            Color labelCol = Color.Lerp(col, MinigameRenderHelpers.TextPrimary, 0.26f);
            bool active = !_isFailing && (_draggingWire == wireIndex || (_connectedToTerminal[wireIndex] < 0 && wRect.Contains(mousePos)));

            MinigameRenderHelpers.DrawPanelBox(
                sb,
                wRect,
                MinigameRenderHelpers.ChassisHeader,
                active ? MinigameRenderHelpers.CyanTelemetry : col,
                1);

            var collar = new Rectangle(wRect.Right - Si(4), wRect.Y + Si(2), Si(3), wRect.Height - Si(4));
            GUI.DrawRectangle(sb, collar, col, isFilled: true);

            string text = $"{PinLabels[wireIndex]} {PinSymbols[wireIndex]}";
            float textScale = 0.64f * Scale;
            float maxW = Math.Max(S(20f), wRect.Width - S(8f));
            Vector2 textSize = MinigameRenderHelpers.MeasureSmallText(text, textScale);
            if (textSize.X > maxW && textSize.X > 1f)
            {
                textScale *= Math.Clamp(maxW / textSize.X, 0.68f, 1f);
            }

            MinigameRenderHelpers.DrawCenteredText(
                sb,
                text,
                new Vector2(wRect.Center.X - S(1), wRect.Center.Y),
                labelCol,
                textScale);
        }

        private void DrawDestinationBase(SpriteBatch sb, int slot, Vector2 shake, Point shakePt, bool isSnapHovered, bool failStrobe)
        {
            int pinIdx = _terminalOrder[slot];
            Rectangle tRect = OffsetRect(_termRects[slot], shakePt);
            Color col = PinColors[pinIdx];
            bool isFailedSlot = _isFailing && _failedSlotFlags[slot];
            Color labelCol = isFailedSlot && failStrobe
                ? MinigameRenderHelpers.CriticalRed
                : Color.Lerp(col, MinigameRenderHelpers.TextPrimary, 0.26f);
            bool occupied = IsSlotOccupied(slot);

            Color border = isFailedSlot
                ? (failStrobe ? MinigameRenderHelpers.CriticalRed : MinigameRenderHelpers.AmberAlert)
                : (isSnapHovered
                    ? MinigameRenderHelpers.CyanTelemetry
                    : (_isCompletingSuccess
                        ? MinigameRenderHelpers.NominalGreen
                        : (occupied ? MinigameRenderHelpers.BorderHighlight : col)));

            MinigameRenderHelpers.DrawPanelBox(sb, tRect, MinigameRenderHelpers.ChassisHeader, border, 1);

            var strip = new Rectangle(tRect.Right - Si(5), tRect.Y + Si(2), Si(3), tRect.Height - Si(4));
            GUI.DrawRectangle(sb, strip, col, isFilled: true);

            // Soquete metálico circular sob o parafuso (atrás do cabo e da cabeça do parafuso).
            CableRenderHelpers.DrawTerminalSocketRing(sb, _screwCenters[slot] + shake, _screwBaseSizes[slot], Scale);

            // LED vanilla posicionado logo ao lado do parafuso (bem mais à esquerda).
            Vector2 ledPos = _ledCenters[slot] + shake;
            float ledSize = _ledSizes[slot];

            bool ledLit;
            Color ledColor;
            float ledGlow = 0f;
            if (_isFailing)
            {
                ledLit = isFailedSlot && failStrobe;
                ledColor = isFailedSlot ? MinigameRenderHelpers.CriticalRed : MinigameRenderHelpers.NominalGreen;
                ledGlow = ledLit ? 0.38f : 0f;
            }
            else if (_isCompletingSuccess)
            {
                ledLit = true;
                ledColor = MinigameRenderHelpers.NominalGreen;
                ledGlow = 0.28f;
            }
            else
            {
                ledLit = occupied;
                ledColor = MinigameRenderHelpers.CyanTelemetry;
                ledGlow = occupied ? 0.16f : 0f;
            }

            CableRenderHelpers.DrawIndicatorLed(sb, ledPos, ledSize, ledColor, ledLit, ledGlow);

            // Símbolo + rótulo alinhados à esquerda logo após o LED, sem tocar a faixa lateral.
            string text = $"{PinSymbols[pinIdx]} {PinLabels[pinIdx]}";
            float textScale = 0.58f * Scale;
            float maxLabelW = _labelMaxWidths[slot];
            Vector2 textSize = MinigameRenderHelpers.MeasureSmallText(text, textScale);
            if (textSize.X > maxLabelW && textSize.X > 1f)
            {
                textScale *= Math.Clamp(maxLabelW / textSize.X, 0.64f, 1f);
                textSize = MinigameRenderHelpers.MeasureSmallText(text, textScale);
            }

            float textY = tRect.Center.Y - (textSize.Y > 1f ? textSize.Y * 0.5f : S(4.5f));
            MinigameRenderHelpers.DrawLeftText(sb, text, new Vector2(_labelStartXs[slot] + shake.X, textY), labelCol, textScale);
        }

        private void DrawDestinationScrew(SpriteBatch sb, int slot, Vector2 shake, bool isSnapHovered, bool failStrobe)
        {
            bool isFailedSlot = _isFailing && _failedSlotFlags[slot];
            bool occupied = IsSlotOccupied(slot);

            Vector2 screwCenter = _screwCenters[slot] + shake;
            float baseScrewSize = _screwBaseSizes[slot];
            float tighten = _screwTightenProgress[slot];
            float easedTighten = EaseOutCubic(tighten);
            float screwSize = baseScrewSize * MathHelper.Lerp(1.06f, 0.94f, easedTighten);
            float screwAngle = MathHelper.Lerp(0.45f, 0.45f + MathHelper.TwoPi * 1.25f, easedTighten);
            float unseated = 1f - easedTighten;

            Color screwTint = isFailedSlot && failStrobe
                ? Color.Lerp(Color.White, MinigameRenderHelpers.CriticalRed, 0.45f)
                : (occupied
                    ? Color.Lerp(Color.White, MinigameRenderHelpers.CyanTelemetry, 0.14f)
                    : new Color(196, 204, 210, 255));

            if (!_isFailing && _draggingWire >= 0 && isSnapHovered)
            {
                CableRenderHelpers.DrawRingOutline(sb, screwCenter, screwSize * 0.62f, MinigameRenderHelpers.CyanTelemetry * 0.85f, segments: 24, width: Math.Max(1.4f, S(1.6f)));
            }

            CableRenderHelpers.DrawVanillaScrew(
                sb,
                screwCenter,
                screwSize,
                screwAngle,
                screwTint,
                shadowOffsetPx: S(1.3f) * unseated);
        }

        private void DrawOscilloscopeDisplay(SpriteBatch sb, Rectangle outerRect, bool failStrobe)
        {
            Color frameBorder = _isFailing && failStrobe
                ? MinigameRenderHelpers.CriticalRed
                : (_isCompletingSuccess ? MinigameRenderHelpers.NominalGreen : MinigameRenderHelpers.BorderSteel);
            MinigameRenderHelpers.DrawPanelBox(sb, outerRect, new Color(18, 24, 28, 255), frameBorder, 1);

            var screen = new Rectangle(outerRect.X + 2, outerRect.Y + 2, Math.Max(8, outerRect.Width - 4), Math.Max(8, outerRect.Height - 4));
            GUI.DrawRectangle(sb, screen, new Color(5, 13, 16, 255), isFilled: true);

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

            Color traceCol;
            if (_isFailing)
            {
                traceCol = failStrobe ? MinigameRenderHelpers.CriticalRed : MinigameRenderHelpers.AmberAlert;
            }
            else if (_isCompletingSuccess)
            {
                traceCol = MinigameRenderHelpers.NominalGreen;
            }
            else
            {
                traceCol = !dataOk
                    ? MinigameRenderHelpers.CriticalRed
                    : (impedanceOk ? MinigameRenderHelpers.NominalGreen : MinigameRenderHelpers.AmberAlert);
            }

            Color outerGlow = traceCol * 0.22f;
            Color innerGlow = traceCol * 0.48f;
            Color hotCore = Color.Lerp(traceCol, Color.White, 0.55f);

            float hudScale = 0.46f * Scale;
            Color hudCol = new Color(75, 130, 140) * (210f / 255f);
            MinigameRenderHelpers.DrawLeftText(sb, "CH1: RS-485", new Vector2(screen.X + S(4), screen.Y + S(1)), hudCol, hudScale);

            string trigText = _isFailing
                ? "FAULT"
                : (_isCompletingSuccess ? "LOCKED" : (dataOk ? "TRIG: AUTO" : "NO SYNC"));
            float trigW = MinigameRenderHelpers.MeasureSmallText(trigText, hudScale).X;
            float trigOffset = (trigW > 1f ? trigW : (dataOk ? S(42f) : S(34f))) + S(4f);
            Color trigCol = _isFailing
                ? MinigameRenderHelpers.CriticalRed
                : (_isCompletingSuccess ? MinigameRenderHelpers.NominalGreen : (dataOk ? hudCol : MinigameRenderHelpers.CriticalRed * 0.85f));
            MinigameRenderHelpers.DrawLeftText(sb, trigText, new Vector2(screen.Right - trigOffset, screen.Y + S(1)), trigCol, hudScale);

            int steps = Math.Clamp(screen.Width / 2, 64, 160);
            Span<Vector2> tracePoints = stackalloc Vector2[steps + 1];

            float leftPad = S(4f);
            float usableW = Math.Max(8f, screen.Width - leftPad * 2f);
            float amp = screen.Height * 0.30f;

            for (int i = 0; i <= steps; i++)
            {
                float u = i / (float)steps;
                float x = screen.X + leftPad + u * usableW;
                float yVal;

                if (_isFailing && (!dataOk || !_failedDueToTermination))
                {
                    float noise = MathF.Sin(u * 120f + _waveAnim * 12f) * 0.55f
                                + MathF.Cos(u * 215f - _waveAnim * 17f) * 0.45f;
                    yVal = noise * amp * 1.15f;
                }
                else if (!dataOk)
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
                        float ringGain = _isFailing && _failedDueToTermination ? 0.85f : 0.52f;
                        if (frac >= edgeWidth && frac < 0.5f)
                        {
                            float dt = frac - edgeWidth;
                            yVal -= MathF.Exp(-dt * 14f) * MathF.Sin(dt * 95f) * (amp * ringGain);
                        }
                        else if (frac >= 0.5f + edgeWidth)
                        {
                            float dt = frac - (0.5f + edgeWidth);
                            yVal += MathF.Exp(-dt * 14f) * MathF.Sin(dt * 95f) * (amp * ringGain);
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

            if (_isFailing)
            {
                GUI.DrawRectangle(sb, screen, MinigameRenderHelpers.CriticalRed * (failStrobe ? 0.16f : 0.06f), isFilled: true);
            }
        }

        private static void DrawOscilloscopeTracePass(SpriteBatch sb, ReadOnlySpan<Vector2> points, float thickness, Color color)
        {
            if (points.Length < 2)
            {
                return;
            }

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

        private Vector2 GetWireOriginAnchor(int wireIndex)
        {
            Rectangle wRect = _wireOrigins[wireIndex];
            return new Vector2(wRect.Right - S(1.5f), wRect.Center.Y);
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

        private void UpdateLayout(Rectangle canvas)
        {
            if (canvas == Rectangle.Empty || canvas == _lastCanvasRect)
            {
                return;
            }
            _lastCanvasRect = canvas;

            int padX = Si(6);
            int topPad = Si(5);
            _scopeRect = new Rectangle(canvas.X + padX, canvas.Y + topPad, canvas.Width - padX * 2, Si(36));

            int btnH = Si(38);
            int bottomY = canvas.Bottom - btnH - Si(5);
            int panelTop = _scopeRect.Bottom + Si(4);
            _busPanelRect = new Rectangle(canvas.X + padX, panelTop, canvas.Width - padX * 2, Math.Max(Si(58), bottomY - panelTop - Si(6)));

            int innerTop = _busPanelRect.Y + Si(5);
            int innerBottom = _busPanelRect.Bottom - Si(5);
            int usableH = Math.Max(Si(54), innerBottom - innerTop);
            float rowSpan = usableH / (float)PinCount;

            int rowH = Math.Max(Si(16), Math.Min(Si(24), (int)(rowSpan - Si(2))));
            int maxBoxesW = Math.Max(Si(114), _busPanelRect.Width - Si(64));
            int leftW = Math.Min(Si(56), (int)(maxBoxesW * 0.36f));
            int rightW = Math.Min(Si(96), maxBoxesW - leftW);
            int sideInset = Si(14);

            for (int i = 0; i < PinCount; i++)
            {
                int cy = (int)MathF.Round(innerTop + rowSpan * (i + 0.5f));
                _wireOrigins[i] = new Rectangle(_busPanelRect.X + sideInset, cy - rowH / 2, leftW, rowH);

                var termRect = new Rectangle(_busPanelRect.Right - sideInset - rightW, cy - rowH / 2, rightW, rowH);
                _termRects[i] = termRect;

                // Parafuso ancorado na borda esquerda do borne (avançando levemente, como no vanilla).
                float baseScrewSize = Math.Clamp(rowH - S(3f), S(13f), S(17f));
                float screwX = termRect.X + S(4.5f);
                _screwBaseSizes[i] = baseScrewSize;
                _screwCenters[i] = new Vector2(screwX, cy);

                // LED deslocado para a esquerda, logo ao lado do parafuso.
                float ledSize = Math.Clamp(rowH - S(6f), S(10.5f), S(14f));
                float ledX = screwX + baseScrewSize * 0.5f + S(3.2f) + ledSize * 0.5f;
                _ledSizes[i] = ledSize;
                _ledCenters[i] = new Vector2(ledX, cy);

                // Rótulo alinhado à esquerda logo após o LED.
                float labelStartX = ledX + ledSize * 0.5f + S(3.5f);
                _labelStartXs[i] = labelStartX;
                _labelMaxWidths[i] = Math.Max(S(18f), (termRect.Right - S(7f)) - labelStartX);
            }

            int switchW = Si(70);
            _termSwitchRect = new Rectangle(canvas.X + padX, bottomY, switchW, btnH);

            _testBtnSize = Math.Max(Si(42), btnH + Si(6));
            float baseTextScale = 0.70f * Scale;
            Vector2 rawSize = MinigameRenderHelpers.MeasureSmallText(_txtTestBus, baseTextScale);
            float rawW = rawSize.X > 1f ? rawSize.X : S(90f);
            float gap = S(4f);

            int testGroupW = _testBtnSize + (int)MathF.Ceiling(gap + rawW);
            int testX = Math.Max(_termSwitchRect.Right + Si(8), canvas.Right - padX - testGroupW);
            int testCenterY = bottomY + btnH / 2;

            _testBtn = new Rectangle(testX, testCenterY - _testBtnSize / 2, Math.Max(Si(60), canvas.Right - padX - testX), _testBtnSize);

            float availForLabel = _testBtn.Width - _testBtnSize - gap;
            if (availForLabel < rawW && rawW > 1f)
            {
                _testLabelScale = baseTextScale * Math.Clamp(availForLabel / rawW, 0.70f, 1f);
                _testLabelSize = MinigameRenderHelpers.MeasureSmallText(_txtTestBus, _testLabelScale);
            }
            else
            {
                _testLabelScale = baseTextScale;
                _testLabelSize = rawSize;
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