#if CLIENT
using System;
using System.Globalization;
using Barotrauma;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using RepairTasksEvolved.Client.UI;
using RepairTasksEvolved.Config;
using RepairTasksEvolved.Core;

namespace RepairTasksEvolved.Client.Minigames.Implementations.OxygenGenerator
{
    public sealed partial class O2CalibrateMixMinigame : RepairMinigameBase
    {
        private const float CellMinA = 20f;
        private const float CellMaxA = 120f;
        private const float DiluentMinLpm = 40f;
        private const float DiluentMaxLpm = 200f;

        private const float TargetO2Pct = 21.0f;
        private const float O2GaugeMin = 5f;
        private const float O2GaugeMax = 45f;
        private const float H2LimitPct = 4.0f;
        private const float H2GaugeMax = 8.0f;

        private const float DialBezelFactor = 1.18f;
        private const float SuccessAnimDuration = 0.52f;
        private const float FailAnimDuration = 0.52f;
        private const float ShakeDuration = 0.38f;
        private const float SwitchNativeAspect = 81f / 45f;

        // Nomes de estilos vanilla do style.xml.
        private const string InnerFrameDarkStyleName = "InnerFrameDark";
        private const string SwitchHorizontalStyleName = "SwitchHorizontal";
        private const string DigitalFrameDarkStyleName = "DigitalFrameDark";
        private const string ScanLinesSeamlessStyleName = "ScanLinesSeamless";
        private const string HorizontalLineStyleName = "HorizontalLine";
        private const string GuiProgressBarStyleName = "GUIProgressBar";
        private const string GuiFrameChildStyleName = "GUIFrame";
        private const string SliderChildStyleName = "Slider";

        // Chaves de localização para formatação segura com fallback.
        private const string KeyO2Ok = "rte.ui.o2_mix.o2_ok";
        private const string KeyO2Short = "rte.ui.o2_mix.o2_short";
        private const string KeyH2Short = "rte.ui.o2_mix.h2_short";
        private const string KeyH2Hazard = "rte.ui.o2_mix.h2_hazard";
        private const string FallbackO2Ok = "O2: {0:0.0}% [OK]";
        private const string FallbackO2Short = "O2: {0:0.0}% (21.0%)";
        private const string FallbackH2Short = "H2: {0:0.0}% (< 4.0%)";
        private const string FallbackH2Hazard = "H2: {0:0.0}% [HAZARD]";

        // Cores neutras fiéis ao style.xml e ao acabamento vanilla do botão REPARAR.
        private static readonly Color VanillaFrameColor = new Color(255, 255, 255, 242);
        private static readonly Color ButtonTextDark = new Color(18, 26, 26, 255);
        private static readonly Color BtnNormalSurface = new Color(172, 184, 178, 248);
        private static readonly Color BtnHoverSurface = new Color(200, 212, 206, 255);
        private static readonly Color BtnPressedSurface = new Color(132, 144, 138, 255);
        private static readonly Color BtnRimGreen = new Color(115, 165, 130, 125);
        private static readonly Color BtnRimRose = new Color(165, 118, 122, 115);

        private static readonly Color MutedReadySage = new Color(132, 172, 142, 255);
        private static readonly Color MutedFailRed = new Color(200, 74, 68, 255);
        private static readonly Color ControlActiveTint = Color.Lerp(VanillaFrameColor, GUIStyle.Green, 0.16f);
        private static readonly Color ControlHazardTint = Color.Lerp(VanillaFrameColor, GUIStyle.Red, 0.24f);

        private static readonly Color PipeOuterDark = new Color(14, 18, 18, 245);
        private static readonly Color PipeBevelHighlight = new Color(102, 112, 108, 165);
        private static readonly Color PipeBevelShadow = new Color(12, 16, 16, 230);
        private static readonly Color PipeInnerIdle = new Color(20, 25, 25, 255);
        private static readonly Color PipeFlangeCol = new Color(92, 102, 100, 255);
        private static readonly Color DiluentPulseCol = new Color(216, 168, 92, 255);
        private static readonly Color DigitalPanelFallbackBg = new Color(16, 20, 20, 250);
        private static readonly Color PanelFallbackBg = new Color(22, 28, 30, 245);
        private static readonly Color BarFallbackBg = new Color(14, 18, 20, 250);
        private static readonly Color InlinePillBg = new Color(12, 16, 16, 185);
        private static readonly Color HazardPeakTint = new Color(230, 152, 138, 255);

        private static readonly MinigameRenderHelpers.AnalogDialStyle DialStyle = CreateDialStyle();

        private float _cellCurrentA;
        private float _diluentFlowLpm;
        private bool _recombinerOn;

        // Valores suavizados apenas para apresentação visual (a validação usa sempre o valor real).
        private float _displayCellA;
        private float _displayDiluent;
        private float _displayO2;
        private float _displayH2;
        private float _recombVisual;

        // Fases contínuas de fluxo nos dutos (evita saltos ao girar os dials ou no contrafluxo).
        private float _o2FlowPhase;
        private float _dilFlowPhase;
        private float _scrubPhase;

        private readonly Vector2[] _dialCenters = new Vector2[2];
        private readonly Rectangle[] _dialReadoutRects = new Rectangle[2];
        private Vector2 _junctionCenter;
        private float _dialRadius;
        private float _dialOuterRadius;

        private Rectangle _lastCanvasRect = Rectangle.Empty;
        private float _lastLayoutScale = -1f;
        private Rectangle _consoleRect = Rectangle.Empty;
        private Rectangle _topDividerRect = Rectangle.Empty;
        private Rectangle _manifoldRect = Rectangle.Empty;
        private Rectangle _bottomDividerRect = Rectangle.Empty;

        private Rectangle _o2LabelRect = Rectangle.Empty;
        private Rectangle _o2BarRect = Rectangle.Empty;
        private Rectangle _h2LabelRect = Rectangle.Empty;
        private Rectangle _h2BarRect = Rectangle.Empty;
        private bool _inlineBarLabels;

        private Rectangle _recombBtn = Rectangle.Empty;
        private Rectangle _recombSwitchRect = Rectangle.Empty;
        private Rectangle _recombTextRect = Rectangle.Empty;
        private Rectangle _lockBtn = Rectangle.Empty;

        private int _hoveredDial = -1;
        private bool _hoverRecomb;
        private bool _hoverLock;
        private bool _wasReady;
        private bool _fineMode;

        private float _elapsed;
        private float _faultFlashTimer;
        private float _shakeTimer;
        private float _lockPressTimer;
        private float _endTimer;
        private bool _isEnding;
        private bool _endIsSuccess;

        public override RepairSessionOutcome? OverlayFeedbackOutcome => _isEnding
            ? (_endIsSuccess ? RepairSessionOutcome.Success : RepairSessionOutcome.Failed)
            : base.OverlayFeedbackOutcome;

        public override float OverlayFeedbackProgress => _isEnding
            ? Math.Clamp(1f - _endTimer / (_endIsSuccess ? SuccessAnimDuration : FailAnimDuration), 0f, 1f)
            : base.OverlayFeedbackProgress;

        // Strings e padrões localizados fixos em cache (evita lookup T() a cada frame).
        private string _txtStatusDone = string.Empty;
        private string _txtStatusFail = string.Empty;
        private string _txtFaultBoth = string.Empty;
        private string _txtFaultH2 = string.Empty;
        private string _txtFaultLow = string.Empty;
        private string _txtFaultHigh = string.Empty;
        private string _txtCurrentLabel = string.Empty;
        private string _txtDiluentLabel = string.Empty;
        private string _txtRecombOn = string.Empty;
        private string _txtRecombOff = string.Empty;
        private string _txtRecombShort = string.Empty;
        private string _txtRecombTiny = string.Empty;
        private string _txtRelease = string.Empty;
        private string _txtReleaseOk = string.Empty;
        private string _txtO2OkPattern = FallbackO2Ok;
        private string _txtO2ShortPattern = FallbackO2Short;
        private string _txtH2ShortPattern = FallbackH2Short;
        private string _txtH2HazardPattern = FallbackH2Hazard;
        private bool _o2OkFmtInvalid;
        private bool _o2ShortFmtInvalid;
        private bool _h2ShortFmtInvalid;
        private bool _h2HazardFmtInvalid;

        // Caches de texto dinâmico e escalas (evita alocação e MeasureString por frame).
        private int _lastO2Tenths = int.MinValue;
        private int _lastH2Tenths = int.MinValue;
        private int _lastCellInt = int.MinValue;
        private int _lastDilInt = int.MinValue;
        private int _lastTextFlags = -1;

        private string _o2Text = string.Empty;
        private string _h2Text = string.Empty;
        private string _currentValText = string.Empty;
        private string _diluentValText = string.Empty;
        private string _transientMsg = string.Empty;
        private float _transientTimer;

        private float _o2Scale = 0.6f;
        private float _h2Scale = 0.6f;
        private Vector2 _o2PillSize = Vector2.Zero;
        private Vector2 _h2PillSize = Vector2.Zero;
        private float _currentValScale = 0.9f;
        private float _diluentValScale = 0.9f;
        private GUIFont? _lastDynamicScaleFont;
        private float _lastDynamicScaleBase = -1f;

        private int _lastRecombW = -1;
        private bool _lastRecombOn;
        private string _cachedRecombLabel = string.Empty;
        private float _cachedRecombScale = 0.6f;
        private GUIFont? _lastRecombFont;
        private float _lastRecombScaleBase = -1f;

        private int _lastLockW = -1;
        private bool _lastLockReady;
        private string _cachedLockLabel = string.Empty;
        private float _cachedLockScale = 0.6f;
        private GUIFont? _lastLockFont;
        private float _lastLockScaleBase = -1f;

        private float _cachedCurrentTitleScale = 0.62f;
        private float _cachedDiluentTitleScale = 0.62f;
        private float _lastDialTitleMaxW = -1f;
        private float _lastDialTitleBase = -1f;
        private GUIFont? _lastDialTitleFont;
        private Action<int, int>? _stepDialAction;

        private float O2Tolerance => MathHelper.Lerp(
            ModBalanceConfig.Minigames.O2Mix.O2ToleranceLowSkill,
            ModBalanceConfig.Minigames.O2Mix.O2ToleranceHighSkill,
            Context.EffectiveSkillFactor);

        private float O2Percent
        {
            get
            {
                float o2Flow = _cellCurrentA * 0.35f;
                return Math.Clamp((o2Flow / (o2Flow + _diluentFlowLpm)) * 100f, O2GaugeMin, O2GaugeMax);
            }
        }

        private float H2Percent
        {
            get
            {
                float rawH2 = (_cellCurrentA * 0.70f) / (_diluentFlowLpm + 40f) * 10f;
                return _recombinerOn ? rawH2 * 0.15f : rawH2;
            }
        }

        private bool IsMixReady
        {
            get
            {
                EvaluateMix(out bool o2Ok, out bool h2Safe);
                return o2Ok && h2Safe;
            }
        }

        private static MinigameRenderHelpers.AnalogDialStyle CreateDialStyle()
        {
            var style = MinigameRenderHelpers.AnalogDialStyle.Default;
            style.MajorTicks = 6;
            style.MinorTicksPerMajor = 2;
            style.SafeZoneStart = -1f;
            style.SafeZoneEnd = -1f;
            style.DangerZoneStart = 1.1f;
            style.ShowKnurl = true;
            style.ShowGlassHighlight = true;
            style.ShowScrewCap = true;
            style.ShowRustWeathering = true;
            style.UseReferenceRedNeedle = true;
            return style;
        }

        private void EvaluateMix(out bool o2Ok, out bool h2Safe)
        {
            o2Ok = MathF.Abs(O2Percent - TargetO2Pct) <= O2Tolerance;
            h2Safe = H2Percent < H2LimitPct;
        }

        protected override void OnInitialize()
        {
            _cellCurrentA = Rng.Next(0, 2) == 0 ? 40f : 105f;
            _diluentFlowLpm = Rng.Next(0, 2) == 0 ? 70f : 165f;
            _recombinerOn = false;

            _displayCellA = _cellCurrentA;
            _displayDiluent = _diluentFlowLpm;
            _displayO2 = O2Percent;
            _displayH2 = H2Percent;
            _recombVisual = 0f;

            _o2FlowPhase = 0f;
            _dilFlowPhase = 0f;
            _scrubPhase = 0f;

            _lastCanvasRect = Rectangle.Empty;
            _lastLayoutScale = -1f;
            _lastDialTitleMaxW = -1f;
            _lastDialTitleBase = -1f;
            _lastDialTitleFont = null;
            _stepDialAction ??= StepDial;
            _hoveredDial = -1;
            _hoverRecomb = false;
            _hoverLock = false;
            _wasReady = IsMixReady;
            _fineMode = false;

            _elapsed = 0f;
            _faultFlashTimer = 0f;
            _shakeTimer = 0f;
            _lockPressTimer = 0f;
            _endTimer = 0f;
            _isEnding = false;
            _endIsSuccess = false;
            _transientMsg = string.Empty;
            _transientTimer = 0f;

            _lastO2Tenths = int.MinValue;
            _lastH2Tenths = int.MinValue;
            _lastCellInt = int.MinValue;
            _lastDilInt = int.MinValue;
            _lastTextFlags = -1;
            InvalidateTextScaleCaches();

            CacheLocalizedStrings();
            UpdateTextCaches();
        }

        private void CacheLocalizedStrings()
        {
            _txtStatusDone = T("rte.ui.o2_mix.status_done", "MIX LOCKED [OK]");
            _txtStatusFail = T("rte.ui.o2_mix.status_fail", "VENT FAILURE");
            _txtFaultBoth = T("rte.ui.o2_mix.fault_both", "O2 & H2 OUT OF RANGE");
            _txtFaultH2 = T("rte.ui.o2_mix.fault_h2", "H2 HAZARD! (>= 4.0%)");
            _txtFaultLow = T("rte.ui.o2_mix.fault_low", "O2 TOO LOW");
            _txtFaultHigh = T("rte.ui.o2_mix.fault_high", "O2 TOO HIGH");
            _txtCurrentLabel = T("rte.ui.o2_mix.current", "CURRENT");
            _txtDiluentLabel = T("rte.ui.o2_mix.diluent", "DILUENT");
            _txtRecombOn = T("rte.ui.o2_mix.recomb_on", "H2 RECOMBINER: ON");
            _txtRecombOff = T("rte.ui.o2_mix.recomb_off", "H2 RECOMBINER: OFF");
            _txtRecombShort = T("rte.ui.o2_mix.recomb_short", "H2 RECOMB");
            _txtRecombTiny = T("rte.ui.o2_mix.recomb_tiny", "RECOMB");
            _txtRelease = T("rte.ui.o2_mix.release", "RELEASE");
            _txtReleaseOk = T("rte.ui.o2_mix.release_ok", "RELEASE");

            _txtO2OkPattern = T(KeyO2Ok, FallbackO2Ok);
            _txtO2ShortPattern = T(KeyO2Short, FallbackO2Short);
            _txtH2ShortPattern = T(KeyH2Short, FallbackH2Short);
            _txtH2HazardPattern = T(KeyH2Hazard, FallbackH2Hazard);
            _o2OkFmtInvalid = false;
            _o2ShortFmtInvalid = false;
            _h2ShortFmtInvalid = false;
            _h2HazardFmtInvalid = false;
        }

        private void InvalidateTextScaleCaches()
        {
            _lastRecombW = -1;
            _lastRecombFont = null;
            _lastLockW = -1;
            _lastLockFont = null;
            _lastDynamicScaleFont = null;
        }

        public override void Update(float deltaTime, Rectangle canvasRect, Vector2 mousePos)
        {
            float dt = float.IsFinite(deltaTime) ? Math.Clamp(deltaTime, 0f, 0.1f) : 0f;
            _elapsed += dt;

            EnsureLayout(canvasRect);

            if (_faultFlashTimer > 0f) _faultFlashTimer = MathF.Max(0f, _faultFlashTimer - dt);
            if (_shakeTimer > 0f) _shakeTimer = MathF.Max(0f, _shakeTimer - dt);
            if (_lockPressTimer > 0f) _lockPressTimer = MathF.Max(0f, _lockPressTimer - dt);
            if (_transientTimer > 0f)
            {
                _transientTimer = MathF.Max(0f, _transientTimer - dt);
                if (_transientTimer <= 0f) _transientMsg = string.Empty;
            }

            if (!_isEnding)
            {
                _fineMode = IsFineMode();
                if (_stepDialAction != null)
                {
                    UpdateDialDrag(mousePos, _stepDialAction);
                }
                UpdateHoverState(mousePos);
            }
            else
            {
                _fineMode = false;
                _hoveredDial = -1;
                _hoverRecomb = false;
                _hoverLock = false;
                _endTimer = MathF.Max(0f, _endTimer - dt);
                if (_endTimer <= 0f)
                {
                    if (_endIsSuccess) CompleteSuccess();
                    else CompleteFailure();
                    return;
                }
            }

            // Interpolação exponencial suave dos indicadores visuais.
            float fastAlpha = 1f - MathF.Exp(-14f * dt);
            float h2Alpha = 1f - MathF.Exp(-9f * dt);
            _displayCellA = SmoothTo(_displayCellA, _cellCurrentA, fastAlpha, 0.05f);
            _displayDiluent = SmoothTo(_displayDiluent, _diluentFlowLpm, fastAlpha, 0.05f);
            _displayO2 = SmoothTo(_displayO2, O2Percent, fastAlpha, 0.01f);
            _displayH2 = SmoothTo(_displayH2, H2Percent, h2Alpha, 0.01f);
            _recombVisual = SmoothTo(_recombVisual, _recombinerOn ? 1f : 0f, 1f - MathF.Exp(-18f * dt), 0.004f);

            // Fases contínuas para os pulsos de gás (contrafluxo rápido durante a animação de falha).
            if (_isEnding && !_endIsSuccess)
            {
                float failSurge = 1.6f + 1.4f * (_faultFlashTimer / FailAnimDuration);
                _o2FlowPhase = Wrap01(_o2FlowPhase - dt * failSurge);
                _dilFlowPhase = Wrap01(_dilFlowPhase - dt * failSurge);
                if (_recombinerOn || _recombVisual > 0.05f)
                {
                    _scrubPhase = Wrap01(_scrubPhase - dt * failSurge);
                }
            }
            else
            {
                float normA = Math.Clamp((_displayCellA - CellMinA) / (CellMaxA - CellMinA), 0f, 1f);
                float normD = Math.Clamp((_displayDiluent - DiluentMinLpm) / (DiluentMaxLpm - DiluentMinLpm), 0f, 1f);
                _o2FlowPhase = Wrap01(_o2FlowPhase + dt * (0.35f + 1.15f * normA));
                _dilFlowPhase = Wrap01(_dilFlowPhase + dt * (0.35f + 1.15f * normD));
                if (_recombinerOn || _recombVisual > 0.05f)
                {
                    _scrubPhase = Wrap01(_scrubPhase + dt * 1.15f);
                }
            }

            UpdateTextCaches();
        }

        private static float SmoothTo(float current, float target, float alpha, float epsilon)
            => MathF.Abs(target - current) <= epsilon ? target : current + (target - current) * alpha;

        private static float Wrap01(float value) => value - MathF.Floor(value);

        private void UpdateHoverState(Vector2 mousePos)
        {
            _hoveredDial = -1;
            float hitR = _dialOuterRadius + S(6f);
            float hitRSq = hitR * hitR;
            for (int i = 0; i < 2; i++)
            {
                if (Vector2.DistanceSquared(mousePos, _dialCenters[i]) <= hitRSq)
                {
                    _hoveredDial = i;
                    break;
                }
            }
            _hoverRecomb = UiGeometry.ContainsPoint(_recombBtn, mousePos);
            _hoverLock = UiGeometry.ContainsPoint(_lockBtn, mousePos);
        }

        public override void OnMouseDown(MinigameMouseButton button, Vector2 mousePos, Rectangle canvasRect)
        {
            if (_isEnding || button != MinigameMouseButton.Left || canvasRect == Rectangle.Empty) return;
            EnsureLayout(canvasRect);

            if (TryBeginDialDrag(mousePos, _dialCenters, _dialOuterRadius)) return;

            if (UiGeometry.ContainsPoint(_recombBtn, mousePos))
            {
                _recombinerOn = !_recombinerOn;
                Context.Audio.PlaySwitchToggle();
                CheckLockAudioCue();
                return;
            }

            if (UiGeometry.ContainsPoint(_lockBtn, mousePos))
            {
                OnConfirmShortcut();
            }
        }

        public override void OnMouseScroll(int scrollDelta, Vector2 mousePos, Rectangle canvasRect)
        {
            if (_isEnding || scrollDelta == 0 || canvasRect == Rectangle.Empty) return;
            EnsureLayout(canvasRect);
            HandleDialScroll(scrollDelta, mousePos, _dialCenters, _dialOuterRadius, StepDial);
        }

        protected override void OnConfirmShortcut()
        {
            if (_isEnding) return;

            _lockPressTimer = 0.22f;
            _hoveredDial = -1;
            _hoverRecomb = false;
            _hoverLock = false;

            EvaluateMix(out bool o2Ok, out bool h2Safe);
            if (o2Ok && h2Safe)
            {
                _isEnding = true;
                _endIsSuccess = true;
                _endTimer = SuccessAnimDuration;
                _lastTextFlags = -1;
                Context.Audio.PlayBeepSuccess();
                UpdateTextCaches();
                return;
            }

            // Sem vidas extras: qualquer liberação fora da faixa falha após a animação curta.
            string reason;
            if (!o2Ok && !h2Safe) reason = _txtFaultBoth;
            else if (!h2Safe) reason = _txtFaultH2;
            else if (O2Percent < TargetO2Pct) reason = _txtFaultLow;
            else reason = _txtFaultHigh;

            _isEnding = true;
            _endIsSuccess = false;
            _endTimer = FailAnimDuration;
            _faultFlashTimer = FailAnimDuration;
            _shakeTimer = ShakeDuration;
            _transientMsg = reason;
            _transientTimer = FailAnimDuration + 0.15f;
            _lastTextFlags = -1;

            Context.Audio.PlayBuzzError();
            UpdateTextCaches();
        }

        private void StepDial(int dial, int steps)
        {
            if (_isEnding || steps == 0) return;
            float stepSize = IsFineMode() ? 1f : 5f;
            if (dial == 0)
                _cellCurrentA = Math.Clamp(_cellCurrentA + steps * stepSize, CellMinA, CellMaxA);
            else
                _diluentFlowLpm = Math.Clamp(_diluentFlowLpm + steps * stepSize, DiluentMinLpm, DiluentMaxLpm);

            Context.Audio.PlayDialTick();
            CheckLockAudioCue();
        }

        private void CheckLockAudioCue()
        {
            bool ready = IsMixReady;
            if (ready && !_wasReady)
            {
                Context.Audio.PlayWireSnap();
            }
            _wasReady = ready;
        }

        private string FormatFloatSafe(string key, string pattern, string fallback, float value, ref bool invalidFlag)
        {
            if (invalidFlag) return Tf(key, fallback, value);

            try
            {
                return string.Format(CultureInfo.InvariantCulture, pattern, value);
            }
            catch (FormatException ex)
            {
                invalidFlag = true;
                ModLog.Warn($"Invalid format string for '{key}' ('{pattern}'): {ex.Message}");
                return Tf(key, fallback, value);
            }
        }

        private void UpdateTextCaches()
        {
            float o2Now = O2Percent;
            float h2Now = H2Percent;
            bool o2Ok = MathF.Abs(o2Now - TargetO2Pct) <= O2Tolerance;
            bool h2Safe = h2Now < H2LimitPct;

            int o2Tenths = (int)MathF.Round(o2Now * 10f);
            int h2Tenths = (int)MathF.Round(h2Now * 10f);
            int cellInt = (int)MathF.Round(_cellCurrentA);
            int dilInt = (int)MathF.Round(_diluentFlowLpm);

            int flags = (o2Ok ? 1 : 0)
                | (h2Safe ? 2 : 0)
                | (_recombinerOn ? 4 : 0)
                | (_transientTimer > 0f ? 8 : 0)
                | (_isEnding ? 16 : 0)
                | (_endIsSuccess ? 32 : 0);

            if (o2Tenths == _lastO2Tenths
                && h2Tenths == _lastH2Tenths
                && cellInt == _lastCellInt
                && dilInt == _lastDilInt
                && flags == _lastTextFlags)
            {
                return;
            }

            _lastO2Tenths = o2Tenths;
            _lastH2Tenths = h2Tenths;
            _lastCellInt = cellInt;
            _lastDilInt = dilInt;
            _lastTextFlags = flags;

            float o2Val = o2Tenths * 0.1f;
            float h2Val = h2Tenths * 0.1f;

            _o2Text = o2Ok
                ? FormatFloatSafe(KeyO2Ok, _txtO2OkPattern, FallbackO2Ok, o2Val, ref _o2OkFmtInvalid)
                : FormatFloatSafe(KeyO2Short, _txtO2ShortPattern, FallbackO2Short, o2Val, ref _o2ShortFmtInvalid);

            _h2Text = h2Safe
                ? FormatFloatSafe(KeyH2Short, _txtH2ShortPattern, FallbackH2Short, h2Val, ref _h2ShortFmtInvalid)
                : FormatFloatSafe(KeyH2Hazard, _txtH2HazardPattern, FallbackH2Hazard, h2Val, ref _h2HazardFmtInvalid);

            _currentValText = $"{cellInt}A";
            _diluentValText = $"{dilInt} L/m";

            if (_isEnding)
            {
                StatusReadout = _endIsSuccess ? _txtStatusDone : _txtStatusFail;
            }
            else if (_transientTimer > 0f)
            {
                StatusReadout = _transientMsg;
            }
            else
            {
                StatusReadout = $"O2:{o2Val:0.0}% | H2:{h2Val:0.0}%";
            }

            if (_lastCanvasRect != Rectangle.Empty)
            {
                RefreshDynamicTextScales();
            }
        }

        private void RefreshDynamicTextScales()
        {
            GUIFont? refFont = GUIStyle.SmallFont ?? GUIStyle.Font;
            float scale = Scale;
            _lastDynamicScaleFont = refFont;
            _lastDynamicScaleBase = scale;

            float labelBaseScale = Math.Clamp(0.64f * scale, 0.52f * scale, 0.74f * scale);
            float minLabelScale = 0.44f * scale;

            if (_inlineBarLabels)
            {
                float inlineDesired = labelBaseScale * 0.90f;
                float inlineMin = MathF.Min(0.42f * scale, inlineDesired);
                _o2Scale = ComputeFittedScale(refFont, _o2Text, Math.Max(20f, _o2BarRect.Width - Si(18)), inlineDesired, inlineMin);
                _h2Scale = ComputeFittedScale(refFont, _h2Text, Math.Max(20f, _h2BarRect.Width - Si(18)), inlineDesired, inlineMin);
                _o2PillSize = MeasureText(refFont, _o2Text, _o2Scale);
                _h2PillSize = MeasureText(refFont, _h2Text, _h2Scale);
            }
            else
            {
                _o2Scale = ComputeFittedScale(refFont, _o2Text, Math.Max(20f, _o2LabelRect.Width - Si(4)), labelBaseScale, minLabelScale);
                _h2Scale = ComputeFittedScale(refFont, _h2Text, Math.Max(20f, _h2LabelRect.Width - Si(4)), labelBaseScale, minLabelScale);
                _o2PillSize = Vector2.Zero;
                _h2PillSize = Vector2.Zero;
            }

            float valBaseScale = Math.Clamp(0.98f * scale, 0.80f * scale, 1.20f * scale);
            float minValScale = MathF.Min(0.42f * scale, valBaseScale);

            _currentValScale = ComputeFittedScaleBox(
                refFont,
                _currentValText,
                Math.Max(10f, _dialReadoutRects[0].Width - Si(10)),
                Math.Max(10f, _dialReadoutRects[0].Height - 2f),
                valBaseScale,
                minValScale);

            _diluentValScale = ComputeFittedScaleBox(
                refFont,
                _diluentValText,
                Math.Max(10f, _dialReadoutRects[1].Width - Si(10)),
                Math.Max(10f, _dialReadoutRects[1].Height - 2f),
                valBaseScale,
                minValScale);
        }
    }
}
#endif
