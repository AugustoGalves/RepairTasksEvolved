#if CLIENT
using System;
using Barotrauma;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using RepairTasksEvolved.Client.UI;
using RepairTasksEvolved.Config;
using RepairTasksEvolved.Core;

namespace RepairTasksEvolved.Client.Minigames.Implementations.StatusMonitor
{
    public sealed class MonitorReconnectCablesMinigame : RepairMinigameBase
    {
        private const int PinCount = ModBalanceConfig.Minigames.MonitorCables.PinCount;
        private const int MaxSparks = 36;
        private const float FailureAnimDuration = 0.46f;
        private const float SuccessAnimDuration = 0.50f;

        private const string OhmText = "120Ω";

        private static readonly string[] PinLabels = { "D+", "D-", "GND", "SHLD" };

        private static readonly Color[] PinColors =
        {
            new Color(176, 140, 62, 255),  // D+   - Tarnished Ochre
            new Color(68, 136, 158, 255),  // D-   - Weathered Slate Blue
            new Color(132, 140, 144, 255), // GND  - Oxidized Lead Grey
            new Color(74, 146, 94, 255)    // SHLD - Industrial Olive Green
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
        private readonly float[] _markerXs = new float[PinCount];
        private readonly float[] _labelStartXs = new float[PinCount];
        private readonly float[] _sourceLabelScales = new float[PinCount];
        private readonly float[] _destLabelScales = new float[PinCount];
        private readonly float[] _destLabelHalfHeights = new float[PinCount];
        private readonly CableRenderHelpers.SparkParticle[] _sparks = new CableRenderHelpers.SparkParticle[MaxSparks];

        private Rectangle _lastCanvasRect = Rectangle.Empty;
        private float _lastLayoutScale = -1f;
        private Rectangle _scopeRect = Rectangle.Empty;
        private Rectangle _busPanelRect = Rectangle.Empty;
        private Rectangle _termSwitchRect = Rectangle.Empty;
        private Rectangle _testBtn = Rectangle.Empty;
        private int _testBtnSize;
        private float _testLabelScale = 0.70f;
        private Vector2 _testLabelSize = Vector2.Zero;
        private float _ohmTextScale = 0.70f;
        private float _ohmTextHalfH = 4.5f;
        private float _hudScale = 0.46f;
        private float _trigWFault;
        private float _trigWLocked;
        private float _trigWAuto;
        private float _trigWNoSync;

        private string _txtTestBus = string.Empty;
        private string _txtOk = string.Empty;
        private string _txtFaultBoth = string.Empty;
        private string _txtFaultWire = string.Empty;
        private string _txtFaultTerm = string.Empty;
        private string _txtTrigFault = "FAULT";
        private string _txtTrigLocked = "LOCKED";
        private string _txtTrigAuto = "TRIG: AUTO";
        private string _txtTrigNoSync = "NO SYNC";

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

        public override RepairSessionOutcome? OverlayFeedbackOutcome => _isCompletingSuccess
            ? RepairSessionOutcome.Success
            : (_isFailing ? RepairSessionOutcome.Failed : base.OverlayFeedbackOutcome);

        public override float OverlayFeedbackProgress => _isCompletingSuccess
            ? Math.Clamp(_successTimer / SuccessAnimDuration, 0f, 1f)
            : (_isFailing ? Math.Clamp(_failureTimer / FailureAnimDuration, 0f, 1f) : base.OverlayFeedbackProgress);

        public override bool ShouldHideDefaultCursor(Rectangle canvasRect, Vector2 mousePos)
        {
            if (PendingOutcome.HasValue || _isFailing || _isCompletingSuccess) return false;

            if (!CableRenderHelpers.HasScrewdriverCursorTextures() || !canvasRect.Contains(mousePos)) return false;

            UpdateLayout(canvasRect);
            return !_termSwitchRect.Contains(mousePos) && !_testBtn.Contains(mousePos);
        }

        protected override void OnInitialize()
        {
            CableRenderHelpers.EnsureTextures();
            CableRenderHelpers.EnsureScrewdriverCursorLoaded();

            _lastCanvasRect = Rectangle.Empty;
            _lastLayoutScale = -1f;

            _txtTestBus = T("rte.ui.mon_cab.test", "TEST");
            _txtOk = T("rte.ui.mon_cab.ok", "BUS OK");
            _txtFaultBoth = T("rte.ui.mon_cab.fault_both", "BUS & 120Ω FAULT");
            _txtFaultWire = T("rte.ui.mon_cab.fault_wire", "PINOUT FAULT");
            _txtFaultTerm = T("rte.ui.mon_cab.fault_term", "120Ω MISMATCH");
            _txtTrigFault = T("rte.ui.mon_cab.trig_fault", "FAULT");
            _txtTrigLocked = T("rte.ui.mon_cab.trig_locked", "LOCKED");
            _txtTrigAuto = T("rte.ui.mon_cab.trig_auto", "TRIG: AUTO");
            _txtTrigNoSync = T("rte.ui.mon_cab.trig_nosync", "NO SYNC");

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

            float screwHitRadius = S(12f);
            for (int slot = 0; slot < PinCount; slot++)
            {
                int wired = GetWireInSlot(slot);
                if (wired >= 0 && UiGeometry.IsPointInCircle(mousePos, _screwCenters[slot], screwHitRadius))
                {
                    _connectedToTerminal[wired] = -1;
                    _screwTightenProgress[slot] = 0f;
                    _draggingWire = wired;
                    _screwAnimTimer = 0.24f;
                    Context.Audio.PlayWireSnap();
                    return;
                }
            }

            float looseHitRadius = S(14f);
            for (int w = 0; w < PinCount; w++)
            {
                bool hitOrigin = _wireOrigins[w].Contains(mousePos);
                bool hitLoose = false;

                if (_connectedToTerminal[w] < 0)
                {
                    ComputeDanglingCurve(w, GetWireOriginAnchor(w), _busPanelRect, out Vector2 p0, out Vector2 p1, out Vector2 p2, out Vector2 p3);
                    hitLoose = IsNearLooseCurve(mousePos, p0, p1, p2, p3, looseHitRadius);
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
            float snapRadius = MathHelper.Lerp(
                S(ModBalanceConfig.Minigames.MonitorCables.SnapRadiusMinPx),
                S(ModBalanceConfig.Minigames.MonitorCables.SnapRadiusMaxPx),
                Context.EffectiveSkillFactor);
            float snapRadiusSq = snapRadius * snapRadius;

            int bestSlot = -1;
            float bestDistSq = float.MaxValue;

            for (int slot = 0; slot < PinCount; slot++)
            {
                Rectangle tr = _termRects[slot];
                float distScrewSq = Vector2.DistanceSquared(dropPos, _screwCenters[slot]);
                float clampedX = Math.Clamp(dropPos.X, tr.Left, tr.Right);
                float clampedY = Math.Clamp(dropPos.Y, tr.Top, tr.Bottom);
                float distRectSq = Vector2.DistanceSquared(dropPos, new Vector2(clampedX, clampedY));
                float distSq = Math.Min(distScrewSq, distRectSq);

                if (tr.Contains(dropPos) || distSq <= snapRadiusSq)
                {
                    if (distSq < bestDistSq)
                    {
                        bestDistSq = distSq;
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
            if (_isFailing || _isCompletingSuccess || PendingOutcome.HasValue) return;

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
                if (_connectedToTerminal[w] == slot) return w;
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

            Rectangle shakenScope = UiGeometry.OffsetRect(_scopeRect, shakePt);
            Rectangle shakenBus = UiGeometry.OffsetRect(_busPanelRect, shakePt);

            DrawOscilloscopeDisplay(sb, shakenScope, failStrobe);

            Color busBorder = _isFailing && failStrobe
                ? MinigameRenderHelpers.CriticalRed
                : (_isCompletingSuccess ? MinigameRenderHelpers.NominalGreen : CableRenderHelpers.TerminalBevelBorder);
            CableRenderHelpers.DrawBulkheadChassis(sb, shakenBus, busBorder, Scale);
            CableRenderHelpers.DrawChassisCornerBolts(sb, shakenBus, Scale, S(10f), S(6.5f));

            int hoveredSnapSlot = (!_isFailing && _draggingWire >= 0) ? FindSnapSlot(mousePos) : -1;
            float wireThickness = Math.Max(3.8f, S(4.6f));
            int arcSeed = (int)(_failureTimer * 40f) * 31 + 19;

            // 1. Base dos bornes à direita.
            for (int slot = 0; slot < PinCount; slot++)
            {
                DrawDestinationBase(sb, slot, shake, shakePt, slot == hoveredSnapSlot, failStrobe);
            }

            // 2. Caixas de origem à esquerda.
            for (int w = 0; w < PinCount; w++)
            {
                DrawSourceBoot(sb, w, shakePt, mousePos);
            }

            // 3. Cabos conectados saindo reto do prensa-cabo horizontal até o centro do parafuso.
            for (int w = 0; w < PinCount; w++)
            {
                int slot = _connectedToTerminal[w];
                if (slot < 0 || _draggingWire == w) continue;

                Vector2 p0 = GetWireOriginAnchor(w) + shake;
                Vector2 p3 = _screwCenters[slot] + shake;
                float span = Math.Max(S(26f), (p3.X - p0.X) * 0.44f);
                float sag = S(6.5f) + (w % 2) * S(3.5f);
                Vector2 p1 = p0 + new Vector2(span, 0f);
                Vector2 p2 = p3 + new Vector2(-span, sag * 0.45f);

                bool faultWire = _isFailing && _failedSlotFlags[slot];
                Color cableColor = faultWire
                    ? Color.Lerp(PinColors[w], MinigameRenderHelpers.CriticalRed, failStrobe ? 0.55f : 0.25f)
                    : PinColors[w];

                Vector2 endDir = CableRenderHelpers.ComputeEndTangent(p0, p1, p2, p3);
                DrawWireWithGland(
                    sb, w, p0, p1, p2, p3, cableColor, wireThickness,
                    isSelected: _isCompletingSuccess || (faultWire && failStrobe),
                    drawLooseFerrule: false,
                    glandActive: faultWire && failStrobe,
                    shake,
                    terminalBootCenter: p3,
                    terminalBootDir: endDir,
                    terminalBootScrewSize: _screwBaseSizes[slot],
                    terminalBootTint: faultWire ? (failStrobe ? MinigameRenderHelpers.CriticalRed : MinigameRenderHelpers.AmberAlert) : null);
            }

            // 4. Parafusos desenhados por cima dos cabos conectados.
            for (int slot = 0; slot < PinCount; slot++)
            {
                DrawDestinationScrew(sb, slot, shake, mousePos, slot == hoveredSnapSlot, failStrobe);
            }

            // 5. Cabos soltos pendurados com saída horizontal natural e caimento flexível.
            float looseHitRadius = S(14f);
            for (int w = 0; w < PinCount; w++)
            {
                if (_connectedToTerminal[w] >= 0 || _draggingWire == w) continue;

                ComputeDanglingCurve(w, GetWireOriginAnchor(w) + shake, shakenBus, out Vector2 p0, out Vector2 p1, out Vector2 p2, out Vector2 p3);
                bool hovered = !_isFailing &&
                               (UiGeometry.OffsetRect(_wireOrigins[w], shakePt).Contains(mousePos) ||
                                IsNearLooseCurve(mousePos, p0, p1, p2, p3, looseHitRadius));

                DrawWireWithGland(
                    sb, w, p0, p1, p2, p3, PinColors[w], wireThickness,
                    isSelected: hovered,
                    drawLooseFerrule: true,
                    glandActive: hovered,
                    shake);
            }

            // 6. Cabo sendo arrastado pelo jogador.
            if (!_isFailing && _draggingWire >= 0 && _draggingWire < PinCount)
            {
                int w = _draggingWire;
                Vector2 p0 = GetWireOriginAnchor(w) + shake;
                Vector2 jitter = Context.MotionTracker.MechanicalJitterPixels * (1f - 0.5f * Context.EffectiveSkillFactor);
                Vector2 p3 = mousePos + jitter;
                float dx = p3.X - p0.X;
                float spanX = Math.Max(S(24f), MathF.Abs(dx) * 0.44f);
                float sag = S(8f);
                Vector2 p1 = p0 + new Vector2(dx >= 0f ? spanX : S(24f), 0f);
                Vector2 p2 = p3 + new Vector2(-spanX * 0.56f, sag * 0.35f);

                DrawWireWithGland(
                    sb, w, p0, p1, p2, p3, PinColors[w], wireThickness,
                    isSelected: true,
                    drawLooseFerrule: true,
                    glandActive: true,
                    shake);
            }

            // 7. Arcos elétricos nos bornes em curto.
            if (_isFailing)
            {
                for (int slot = 0; slot < PinCount; slot++)
                {
                    if (!_failedSlotFlags[slot]) continue;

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

            Rectangle switchRectDraw = (_isFailing && _failedDueToTermination) ? UiGeometry.OffsetRect(_termSwitchRect, shakePt) : _termSwitchRect;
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

            DrawTestBusButton(sb, _testBtn, mousePos);

            if (!_isFailing && !_isCompletingSuccess && !_termSwitchRect.Contains(mousePos) && !_testBtn.Contains(mousePos))
            {
                CableRenderHelpers.DrawScrewdriverCursor(sb, canvasRect, mousePos, Scale, _screwAnimTimer);
            }
        }

        private void DrawWireWithGland(
            SpriteBatch sb,
            int wireIndex,
            Vector2 p0,
            Vector2 p1,
            Vector2 p2,
            Vector2 p3,
            Color cableColor,
            float wireThickness,
            bool isSelected,
            bool drawLooseFerrule,
            bool glandActive,
            Vector2 shake,
            Vector2? terminalBootCenter = null,
            Vector2 terminalBootDir = default,
            float terminalBootScrewSize = 0f,
            Color? terminalBootTint = null)
        {
            CableRenderHelpers.DrawContinuousCable(
                sb, p0, p1, p2, p3,
                cableColor,
                wireThickness,
                Scale,
                isSelected,
                drawLooseFerrule,
                wearSeed: wireIndex * 29 + 17);

            if (terminalBootCenter.HasValue)
            {
                CableRenderHelpers.DrawTerminalBoot(
                    sb,
                    terminalBootCenter.Value,
                    terminalBootDir,
                    terminalBootScrewSize,
                    wireThickness,
                    Scale,
                    terminalBootTint);
            }

            CableRenderHelpers.DrawWireEntryGland(
                sb,
                _wireOrigins[wireIndex].Right + shake.X,
                _wireOrigins[wireIndex].Center.Y + shake.Y,
                wireThickness,
                Scale,
                isActive: glandActive);
        }

        private static bool IsNearLooseCurve(Vector2 pt, Vector2 p0, Vector2 p1, Vector2 p2, Vector2 p3, float maxDist)
        {
            float maxDistSq = maxDist * maxDist;
            if (Vector2.DistanceSquared(pt, p3) <= maxDistSq) return true;
            if (Vector2.DistanceSquared(pt, CableRenderHelpers.EvaluateCubicBezier(p0, p1, p2, p3, 0.75f)) <= maxDistSq) return true;
            if (Vector2.DistanceSquared(pt, CableRenderHelpers.EvaluateCubicBezier(p0, p1, p2, p3, 0.50f)) <= maxDistSq) return true;
            return Vector2.DistanceSquared(pt, CableRenderHelpers.EvaluateCubicBezier(p0, p1, p2, p3, 0.25f)) <= maxDistSq;
        }

        private void ComputeDanglingCurve(int wireIndex, Vector2 anchorPos, Rectangle boxRect, out Vector2 p0, out Vector2 p1, out Vector2 p2, out Vector2 p3)
        {
            p0 = anchorPos;
            p3 = GetDanglingTipPosition(wireIndex, anchorPos, boxRect);
            // Saída inicial estritamente horizontal + queda flexível sem cotovelo rígido.
            p1 = p0 + new Vector2(S(15f), 0f);
            p2 = p3 + new Vector2(-S(8f), -S(6f));
        }

        private bool IsBusReadyForTest()
        {
            if (_isTermination120OhmOn != _requiresTermination120Ohm) return false;
            for (int slot = 0; slot < PinCount; slot++)
            {
                if (_connectedToTerminal[_terminalOrder[slot]] != slot) return false;
            }
            return true;
        }

        private void DrawTestBusButton(SpriteBatch sb, Rectangle rect, Vector2 mousePos)
        {
            int divX = (_termSwitchRect.Right + rect.Left) / 2;
            int frameTop = VanillaUiTheme.PowerModuleFrameTopY(rect, Scale);
            int frameH = VanillaUiTheme.PowerModuleFrameSize(Scale);
            if (divX > _termSwitchRect.Right - 4)
            {
                MinigameRenderHelpers.DrawVanillaDivider(sb, new Rectangle(divX, frameTop, 2, frameH), vertical: true);
            }

            MinigameRenderHelpers.DrawPowerButtonModule(
                sb,
                rect,
                _txtTestBus,
                mousePos,
                Scale,
                indicatorLit: IsBusReadyForTest(),
                out _,
                indicatorStyleName: "IndicatorLightGreen",
                enabled: !_isFailing && !_isCompletingSuccess,
                alignRight: true,
                autoFitWidth: true);
        }

        private void DrawTerminationSwitch(SpriteBatch sb, Rectangle rect, Vector2 mousePos, bool failStrobe)
        {
            bool hovered = !_isFailing && !_isCompletingSuccess && rect.Contains(mousePos);

            GUIComponent.ComponentState state = _isTermination120OhmOn
                ? (hovered ? GUIComponent.ComponentState.HoverSelected : GUIComponent.ComponentState.Selected)
                : (hovered ? GUIComponent.ComponentState.Hover : GUIComponent.ComponentState.None);

            // Alavanca vertical vanilla + texto creme fixo sem LED e sem troca de cor, alinhados ao centro do PowerButton.
            int visualCenterY = VanillaUiTheme.PowerModuleButtonCenterY(_testBtn, Scale);
            int leverH = Math.Clamp(VanillaUiTheme.PowerModuleFrameSize(Scale) - Si(14), Si(34), Si(48));
            int leverW = Math.Max(Si(15), (int)MathF.Round(leverH * (44f / 124f)));
            int gapLeverText = Si(10);

            string topLine = "TERM.";
            string botLine = OhmText;
            float maxTextW = Math.Max(40f, rect.Width - leverW - gapLeverText - Si(10));
            Vector2 szTop = VanillaUiTheme.MeasureText(topLine, UiFontRole.Section, Scale, maxTextW);
            Vector2 szBot = VanillaUiTheme.MeasureText(botLine, UiFontRole.Section, Scale, maxTextW);
            float textBlockW = Math.Max(szTop.X, szBot.X);
            int totalClusterW = leverW + gapLeverText + (int)MathF.Ceiling(textBlockW);
            int startX = rect.X + Math.Max(Si(4), (rect.Width - totalClusterW) / 2);

            var leverRect = new Rectangle(startX, visualCenterY - leverH / 2, leverW, leverH);
            MinigameRenderHelpers.DrawStyleSpriteFit(sb, "SwitchVertical", leverRect, state, Color.White);

            float textX = leverRect.Right + gapLeverText;
            float gapY = Math.Max(1f, 2f * Scale);
            float stackH = szTop.Y + gapY + szBot.Y;
            float topY = visualCenterY - stackH * 0.5f;

            VanillaUiTheme.DrawLeftText(sb, topLine, new Vector2(textX, topY), VanillaUiTheme.TextNormal, UiFontRole.Section, Scale, maxTextW, shadow: true);
            VanillaUiTheme.DrawLeftText(sb, botLine, new Vector2(textX, topY + szTop.Y + gapY), VanillaUiTheme.TextNormal, UiFontRole.Section, Scale, maxTextW, shadow: true);
        }

        private void DrawSourceBoot(SpriteBatch sb, int wireIndex, Point shakePt, Vector2 mousePos)
        {
            Rectangle wRect = UiGeometry.OffsetRect(_wireOrigins[wireIndex], shakePt);
            Color rawCol = PinColors[wireIndex];
            Color stripCol = CableRenderHelpers.GetPhaseStripColor(rawCol);
            Color labelCol = CableRenderHelpers.GetPhaseLabelColor(rawCol);
            bool active = !_isFailing && (_draggingWire == wireIndex || (_connectedToTerminal[wireIndex] < 0 && wRect.Contains(mousePos)));

            CableRenderHelpers.DrawTerminalPlate(
                sb,
                wRect,
                active ? MinigameRenderHelpers.CyanTelemetry : Color.Lerp(CableRenderHelpers.TerminalBevelBorder, rawCol, 0.35f),
                Scale);

            int stripW = Math.Max(3, Si(3.5f));
            var band = new Rectangle(wRect.X + Si(2), wRect.Y + Si(2), stripW, wRect.Height - Si(4));
            GUI.DrawRectangle(sb, band, stripCol, isFilled: true);

            float markerX = band.Right + S(6.5f);
            CableRenderHelpers.DrawPinMarker(sb, new Vector2(markerX, wRect.Center.Y), wireIndex, S(5.0f), stripCol);

            float textLeft = markerX + S(4.8f);
            float textRight = wRect.Right - S(4.5f);
            MinigameRenderHelpers.DrawCenteredText(
                sb,
                PinLabels[wireIndex],
                new Vector2((textLeft + textRight) * 0.5f, wRect.Center.Y),
                labelCol,
                _sourceLabelScales[wireIndex]);
        }

        private void DrawDestinationBase(SpriteBatch sb, int slot, Vector2 shake, Point shakePt, bool isSnapHovered, bool failStrobe)
        {
            int pinIdx = _terminalOrder[slot];
            Rectangle tRect = UiGeometry.OffsetRect(_termRects[slot], shakePt);
            Color rawCol = PinColors[pinIdx];
            Color stripCol = CableRenderHelpers.GetPhaseStripColor(rawCol);
            bool isFailedSlot = _isFailing && _failedSlotFlags[slot];
            Color labelCol = isFailedSlot && failStrobe
                ? MinigameRenderHelpers.CriticalRed
                : CableRenderHelpers.GetPhaseLabelColor(rawCol);
            bool occupied = IsSlotOccupied(slot);

            Color border = isFailedSlot
                ? (failStrobe ? MinigameRenderHelpers.CriticalRed : MinigameRenderHelpers.AmberAlert)
                : (isSnapHovered
                    ? MinigameRenderHelpers.CyanTelemetry
                    : (_isCompletingSuccess
                        ? MinigameRenderHelpers.NominalGreen
                        : (occupied ? MinigameRenderHelpers.BorderHighlight : Color.Lerp(CableRenderHelpers.TerminalBevelBorder, rawCol, 0.35f))));

            CableRenderHelpers.DrawTerminalPlate(sb, tRect, border, Scale);

            int stripW = Math.Max(3, Si(3.5f));
            var strip = new Rectangle(tRect.Right - stripW - Si(2), tRect.Y + Si(2), stripW, tRect.Height - Si(4));
            GUI.DrawRectangle(sb, strip, stripCol, isFilled: true);

            CableRenderHelpers.DrawTerminalSocketRing(sb, _screwCenters[slot] + shake, _screwBaseSizes[slot], Scale);

            Vector2 ledPos = _ledCenters[slot] + shake;
            float ledSize = _ledSizes[slot];

            bool ledLit;
            Color ledColor;
            float ledGlow = 0f;
            if (_isFailing)
            {
                ledLit = isFailedSlot && failStrobe;
                ledColor = isFailedSlot ? MinigameRenderHelpers.CriticalRed : MinigameRenderHelpers.NominalGreen;
                ledGlow = ledLit ? 0.40f : 0f;
            }
            else if (_isCompletingSuccess)
            {
                ledLit = true;
                ledColor = MinigameRenderHelpers.NominalGreen;
                ledGlow = 0.32f;
            }
            else
            {
                ledLit = occupied;
                ledColor = MinigameRenderHelpers.CyanTelemetry;
                ledGlow = occupied ? 0.22f : 0f;
            }

            CableRenderHelpers.DrawIndicatorLed(sb, ledPos, ledSize, ledColor, ledLit, ledGlow);
            CableRenderHelpers.DrawPinMarker(sb, new Vector2(_markerXs[slot] + shake.X, tRect.Center.Y), pinIdx, S(5.0f), stripCol);

            float textY = tRect.Center.Y - _destLabelHalfHeights[slot];
            MinigameRenderHelpers.DrawLeftText(sb, PinLabels[pinIdx], new Vector2(_labelStartXs[slot] + shake.X, textY), labelCol, _destLabelScales[slot]);
        }

        private void DrawDestinationScrew(SpriteBatch sb, int slot, Vector2 shake, Vector2 mousePos, bool isSnapHovered, bool failStrobe)
        {
            bool isFailedSlot = _isFailing && _failedSlotFlags[slot];
            bool occupied = IsSlotOccupied(slot);

            Vector2 screwCenter = _screwCenters[slot] + shake;
            float baseScrewSize = _screwBaseSizes[slot];
            float tighten = _screwTightenProgress[slot];
            float easedTighten = UiGeometry.EaseOutCubic(tighten);
            float screwSize = baseScrewSize * MathHelper.Lerp(1.06f, 0.94f, easedTighten);
            float screwAngle = MathHelper.Lerp(0.45f, 0.45f + MathHelper.TwoPi * 1.25f, easedTighten);
            float unseated = 1f - easedTighten;

            Color screwTint = isFailedSlot && failStrobe
                ? Color.Lerp(Color.White, MinigameRenderHelpers.CriticalRed, 0.45f)
                : (occupied
                    ? Color.Lerp(Color.White, MinigameRenderHelpers.CyanTelemetry, 0.14f)
                    : new Color(202, 208, 206, 255));

            bool hoveredToDisconnect = !_isFailing && !_isCompletingSuccess && _draggingWire < 0 && occupied &&
                                       UiGeometry.IsPointInCircle(mousePos, screwCenter, S(12f));

            if (!_isFailing && _draggingWire >= 0 && isSnapHovered)
            {
                CableRenderHelpers.DrawRingOutline(sb, screwCenter, screwSize * 0.62f, MinigameRenderHelpers.CyanTelemetry * 0.85f, segments: 24, width: Math.Max(1.4f, S(1.6f)));
            }
            else if (hoveredToDisconnect)
            {
                CableRenderHelpers.DrawRingOutline(sb, screwCenter, screwSize * 0.60f, MinigameRenderHelpers.AmberAlert * 0.72f, segments: 20, width: Math.Max(1.2f, S(1.4f)));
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
            Texture2D? pixel = CableRenderHelpers.PixelTexture;

            Color frameBorder = _isFailing && failStrobe
                ? MinigameRenderHelpers.CriticalRed
                : (_isCompletingSuccess ? MinigameRenderHelpers.NominalGreen : CableRenderHelpers.TerminalBevelBorder);
            MinigameRenderHelpers.DrawPanelBox(sb, outerRect, new Color(18, 26, 25, 255), frameBorder, 1);

            var screen = new Rectangle(outerRect.X + 2, outerRect.Y + 2, Math.Max(8, outerRect.Width - 4), Math.Max(8, outerRect.Height - 4));
            DrawSolidRect(sb, pixel, screen, new Color(5, 13, 14, 255));

            if (!MinigameRenderHelpers.DrawComponentStyle(sb, "ScanLines", screen, GUIComponent.ComponentState.None, Color.White * (28f / 255f)))
            {
                Color scanlineCol = new Color(10, 24, 26) * (120f / 255f);
                int scanW = Math.Max(1, screen.Width - 2);
                for (int y = screen.Y + 2; y < screen.Bottom - 1; y += 3)
                {
                    DrawSolidRect(sb, pixel, new Rectangle(screen.X + 1, y, scanW, 1), scanlineCol);
                }
            }

            Color gridCol = new Color(18, 46, 48) * (130f / 255f);
            Color axisCol = new Color(28, 68, 70) * (185f / 255f);
            const int hDivs = 8;
            const int vDivs = 4;

            int gridH = Math.Max(1, screen.Height - 2);
            int gridW = Math.Max(1, screen.Width - 2);
            for (int i = 1; i < hDivs; i++)
            {
                int gx = screen.X + (screen.Width * i) / hDivs;
                DrawSolidRect(sb, pixel, new Rectangle(gx, screen.Y + 1, 1, gridH), i == hDivs / 2 ? axisCol : gridCol);
            }

            for (int j = 1; j < vDivs; j++)
            {
                int gy = screen.Y + (screen.Height * j) / vDivs;
                DrawSolidRect(sb, pixel, new Rectangle(screen.X + 1, gy, gridW, 1), j == vDivs / 2 ? axisCol : gridCol);
            }

            int midX = screen.Center.X;
            int midY = screen.Center.Y;
            for (int t = 1; t < hDivs * 4; t++)
            {
                int tx = screen.X + (screen.Width * t) / (hDivs * 4);
                DrawSolidRect(sb, pixel, new Rectangle(tx, midY - 1, 1, 3), axisCol);
            }
            for (int t = 1; t < vDivs * 4; t++)
            {
                int ty = screen.Y + (screen.Height * t) / (vDivs * 4);
                DrawSolidRect(sb, pixel, new Rectangle(midX - 1, ty, 3, 1), axisCol);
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

            Color hudCol = new Color(92, 146, 146) * (215f / 255f);
            MinigameRenderHelpers.DrawLeftText(sb, "CH1: RS-485", new Vector2(screen.X + S(4), screen.Y + S(1)), hudCol, _hudScale);

            string trigText;
            float trigW;
            Color trigCol;
            if (_isFailing)
            {
                trigText = _txtTrigFault;
                trigW = _trigWFault;
                trigCol = MinigameRenderHelpers.CriticalRed;
            }
            else if (_isCompletingSuccess)
            {
                trigText = _txtTrigLocked;
                trigW = _trigWLocked;
                trigCol = MinigameRenderHelpers.NominalGreen;
            }
            else if (dataOk)
            {
                trigText = _txtTrigAuto;
                trigW = _trigWAuto;
                trigCol = hudCol;
            }
            else
            {
                trigText = _txtTrigNoSync;
                trigW = _trigWNoSync;
                trigCol = MinigameRenderHelpers.CriticalRed * 0.85f;
            }

            float trigOffset = (trigW > 1f ? trigW : (dataOk ? S(42f) : S(34f))) + S(4f);
            MinigameRenderHelpers.DrawLeftText(sb, trigText, new Vector2(screen.Right - trigOffset, screen.Y + S(1)), trigCol, _hudScale);

            int steps = Math.Clamp(screen.Width / 3, 48, 96);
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

            CableRenderHelpers.DrawOscilloscopeTracePass(sb, tracePoints, Math.Max(3.4f, S(3.8f)), outerGlow, drawEndCaps: true, segmentOverlap: 0.12f);
            CableRenderHelpers.DrawOscilloscopeTracePass(sb, tracePoints, Math.Max(1.9f, S(2.1f)), innerGlow, drawEndCaps: true, segmentOverlap: 0.12f);
            CableRenderHelpers.DrawOscilloscopeTracePass(sb, tracePoints, Math.Max(1.1f, S(1.15f)), hotCore, drawEndCaps: true, segmentOverlap: 0.12f);

            Vector2 lastPt = tracePoints[steps];
            CableRenderHelpers.DrawSoftGlow(sb, lastPt, S(4.2f), outerGlow);
            CableRenderHelpers.DrawFilledCircle(sb, lastPt, S(1.3f), Color.White);

            if (_isFailing)
            {
                DrawSolidRect(sb, pixel, screen, MinigameRenderHelpers.CriticalRed * (failStrobe ? 0.16f : 0.06f));
            }
        }

        private static void DrawSolidRect(SpriteBatch sb, Texture2D? pixel, Rectangle rect, Color color)
        {
            if (rect.Width <= 0 || rect.Height <= 0) return;

            if (pixel != null && !pixel.IsDisposed)
            {
                sb.Draw(pixel, rect, color);
            }
            else
            {
                GUI.DrawRectangle(sb, rect, color, isFilled: true);
            }
        }

        private static float FitTextScale(string text, float maxWidth, float baseScale, float minFactor, out Vector2 measured)
        {
            measured = MinigameRenderHelpers.MeasureSmallText(text, baseScale);
            if (measured.X > maxWidth && measured.X > 1f)
            {
                float fitted = baseScale * Math.Clamp(maxWidth / measured.X, minFactor, 1f);
                measured = MinigameRenderHelpers.MeasureSmallText(text, fitted);
                return fitted;
            }

            return baseScale;
        }

        private Vector2 GetWireOriginAnchor(int wireIndex)
        {
            Rectangle wRect = _wireOrigins[wireIndex];
            // A ponta inicial fica oculta dentro da porca sextavada do prensa-cabo horizontal.
            return new Vector2(wRect.Right + S(1.0f), wRect.Center.Y);
        }

        private Vector2 GetDanglingTipPosition(int wireIndex, Vector2 anchorPos, Rectangle boxRect)
        {
            float sway = MathF.Sin(_animTime * 1.2f + _swayPhases[wireIndex]) * S(0.95f);
            Vector2 jitter = Vector2.Zero;
            if (Context.SubmarineInstability > 0.35f)
            {
                Vector2 rawJitter = Context.MotionTracker.MechanicalJitterPixels * 0.15f;
                float maxJit = S(1.6f);
                jitter = new Vector2(Math.Clamp(rawJitter.X, -maxJit, maxJit), Math.Clamp(rawJitter.Y, -maxJit, maxJit));
            }

            float tipX = anchorPos.X + S(27f) + (wireIndex % 2) * S(5f) + sway + jitter.X;
            float tipY = Math.Min(boxRect.Bottom - S(8f), anchorPos.Y + S(10f) + jitter.Y);
            return new Vector2(tipX, tipY);
        }

        private void UpdateLayout(Rectangle canvas)
        {
            if (canvas == Rectangle.Empty ||
                (canvas == _lastCanvasRect && MathF.Abs(Scale - _lastLayoutScale) < 0.001f))
            {
                return;
            }
            _lastCanvasRect = canvas;
            _lastLayoutScale = Scale;

            int padX = Si(6);
            int topPad = Si(5);
            _scopeRect = new Rectangle(canvas.X + padX, canvas.Y + topPad, canvas.Width - padX * 2, Si(36));

            int btnH = VanillaUiTheme.PowerModuleHeight(Scale);
            int bottomY = canvas.Bottom - btnH - Si(4);
            int panelTop = _scopeRect.Bottom + Si(4);
            _busPanelRect = new Rectangle(canvas.X + padX, panelTop, canvas.Width - padX * 2, Math.Max(Si(58), bottomY - panelTop - Si(6)));

            int innerTop = _busPanelRect.Y + Si(5);
            int innerBottom = _busPanelRect.Bottom - Si(5);
            int usableH = Math.Max(Si(54), innerBottom - innerTop);
            float rowSpan = usableH / (float)PinCount;

            int rowH = Math.Max(Si(16), Math.Min(Si(24), (int)(rowSpan - Si(2))));
            int maxBoxesW = Math.Max(Si(118), _busPanelRect.Width - Si(68));
            int leftW = Math.Min(Si(60), (int)(maxBoxesW * 0.37f));
            int rightW = Math.Min(Si(102), maxBoxesW - leftW);
            int sideInset = Si(14);
            int stripW = Math.Max(3, Si(3.5f));
            float srcBaseScale = 0.62f * Scale;
            float destBaseScale = 0.58f * Scale;

            for (int i = 0; i < PinCount; i++)
            {
                int cy = (int)MathF.Round(innerTop + rowSpan * (i + 0.5f));
                var originRect = new Rectangle(_busPanelRect.X + sideInset, cy - rowH / 2, leftW, rowH);
                _wireOrigins[i] = originRect;

                float srcMarkerX = originRect.X + Si(2) + stripW + S(6.5f);
                float srcMaxW = Math.Max(S(16f), (originRect.Right - S(4.5f)) - (srcMarkerX + S(4.8f)));
                _sourceLabelScales[i] = FitTextScale(PinLabels[i], srcMaxW, srcBaseScale, 0.66f, out _);

                var termRect = new Rectangle(_busPanelRect.Right - sideInset - rightW, cy - rowH / 2, rightW, rowH);
                _termRects[i] = termRect;

                float baseScrewSize = Math.Clamp(rowH - S(3f), S(13f), S(17f));
                float screwX = termRect.X + S(4.5f);
                _screwBaseSizes[i] = baseScrewSize;
                _screwCenters[i] = new Vector2(screwX, cy);

                float ledSize = Math.Clamp(rowH - S(6f), S(10.5f), S(14f));
                float screwRight = screwX + baseScrewSize * 0.5f;
                float stripInset = S(7.5f);
                float minContentAfterLed = S(38f);
                float minLedX = screwRight + S(3.5f) + ledSize * 0.5f;
                float maxLedX = termRect.Right - stripInset - minContentAfterLed - ledSize * 0.5f;
                float idealLedX = screwRight + S(8.5f) + ledSize * 0.5f;
                float ledX = Math.Clamp(idealLedX, minLedX, Math.Max(minLedX, maxLedX));
                _ledSizes[i] = ledSize;
                _ledCenters[i] = new Vector2(ledX, cy);

                float markerX = ledX + ledSize * 0.5f + S(7.5f);
                _markerXs[i] = markerX;

                float labelStartX = markerX + S(5.5f);
                float labelMaxW = Math.Max(S(18f), (termRect.Right - stripInset) - labelStartX);
                _labelStartXs[i] = labelStartX;

                _destLabelScales[i] = FitTextScale(PinLabels[_terminalOrder[i]], labelMaxW, destBaseScale, 0.64f, out Vector2 destSize);
                _destLabelHalfHeights[i] = destSize.Y > 1f ? destSize.Y * 0.5f : S(4.5f);
            }

            _testBtnSize = VanillaUiTheme.PowerButtonDiameter(Scale);
            int testW = VanillaUiTheme.PowerModuleWidth(Scale);
            _testBtn = new Rectangle(canvas.Right - padX - testW, bottomY, testW, btnH);

            int switchW = Math.Max(Si(100), _testBtn.Left - Si(14) - (canvas.X + padX));
            _termSwitchRect = new Rectangle(canvas.X + padX, bottomY, switchW, btnH);

            _ohmTextScale = 0.70f * Scale;
            Vector2 ohmSize = MinigameRenderHelpers.MeasureSmallText(OhmText, _ohmTextScale);
            _ohmTextHalfH = ohmSize.Y > 1f ? ohmSize.Y * 0.5f : S(4.5f);

            _hudScale = 0.56f * Scale;
            _trigWFault = MinigameRenderHelpers.MeasureSmallText(_txtTrigFault, _hudScale).X;
            _trigWLocked = MinigameRenderHelpers.MeasureSmallText(_txtTrigLocked, _hudScale).X;
            _trigWAuto = MinigameRenderHelpers.MeasureSmallText(_txtTrigAuto, _hudScale).X;
            _trigWNoSync = MinigameRenderHelpers.MeasureSmallText(_txtTrigNoSync, _hudScale).X;

            _testLabelScale = 0.70f * Scale;
            _testLabelSize = MinigameRenderHelpers.MeasureSmallText(_txtTestBus, _testLabelScale);
        }
    }
}
#endif
