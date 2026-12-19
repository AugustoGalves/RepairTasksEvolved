#if CLIENT
using System;
using Barotrauma;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Input;
using RepairTasksEvolved.Client.UI;

namespace RepairTasksEvolved.Client.Minigames.Implementations.OxygenGenerator
{
    public sealed class O2CalibrateMixMinigame : RepairMinigameBase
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

        // Cores neutras fiéis ao style.xml (InnerFrameDark / DeviceButton).
        private static readonly Color VanillaFrameColor = new Color(255, 255, 255, 242);
        private static readonly Color VanillaButtonTextDark = new Color(16, 34, 33, 255);
        private static readonly Color ControlActiveTint = Color.Lerp(VanillaFrameColor, GUIStyle.Green, 0.16f);
        private static readonly Color ControlHazardTint = Color.Lerp(VanillaFrameColor, GUIStyle.Red, 0.24f);

        private static readonly Color PipeOuterDark = new Color(14, 18, 18, 245);
        private static readonly Color PipeBevelHighlight = new Color(102, 112, 108, 165);
        private static readonly Color PipeBevelShadow = new Color(12, 16, 16, 230);
        private static readonly Color PipeInnerIdle = new Color(20, 25, 25, 255);
        private static readonly Color PipeFlangeCol = new Color(92, 102, 100, 255);
        private static readonly Color DiluentPulseCol = new Color(216, 168, 92, 255);

        private float _cellCurrentA;
        private float _diluentFlowLpm;
        private bool _recombinerOn;

        // Valores suavizados apenas para apresentação visual (a validação usa sempre o valor real).
        private float _displayCellA;
        private float _displayDiluent;
        private float _displayO2;
        private float _displayH2;
        private float _recombVisual;

        // Fases contínuas de fluxo nos dutos (evita saltos ao girar os dials).
        private float _o2FlowPhase;
        private float _dilFlowPhase;
        private float _scrubPhase;

        private readonly Vector2[] _dialCenters = new Vector2[2];
        private readonly Rectangle[] _dialReadoutRects = new Rectangle[2];
        private Vector2 _junctionCenter;
        private float _dialRadius;
        private float _dialOuterRadius;

        private Rectangle _consoleRect = Rectangle.Empty;
        private Rectangle _telemetryRect = Rectangle.Empty;
        private Rectangle _topDividerRect = Rectangle.Empty;
        private Rectangle _manifoldRect = Rectangle.Empty;
        private Rectangle _bottomDividerRect = Rectangle.Empty;
        private Rectangle _controlsRect = Rectangle.Empty;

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

        private float _elapsed;
        private float _faultFlashTimer;
        private float _shakeTimer;
        private float _lockPressTimer;
        private float _endTimer;
        private bool _isEnding;
        private bool _endIsSuccess;

        private int _maxAttempts;
        private int _attemptsLeft;

        // Caches de texto (evita alocação de strings a cada frame).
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

        private float O2Tolerance => MathHelper.Lerp(0.8f, 1.4f, Context.EffectiveSkillFactor);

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

        private bool IsO2Ok => MathF.Abs(O2Percent - TargetO2Pct) <= O2Tolerance;
        private bool IsH2Safe => H2Percent < H2LimitPct;
        private bool IsMixReady => IsO2Ok && IsH2Safe;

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

            _hoveredDial = -1;
            _hoverRecomb = false;
            _hoverLock = false;
            _wasReady = IsMixReady;

            _elapsed = 0f;
            _faultFlashTimer = 0f;
            _shakeTimer = 0f;
            _lockPressTimer = 0f;
            _endTimer = 0f;
            _isEnding = false;
            _endIsSuccess = false;
            _transientMsg = string.Empty;
            _transientTimer = 0f;

            _maxAttempts = Context.EffectiveSkillFactor >= 0.50f ? 3 : 2;
            _attemptsLeft = _maxAttempts;

            _lastO2Tenths = int.MinValue;
            _lastH2Tenths = int.MinValue;
            _lastCellInt = int.MinValue;
            _lastDilInt = int.MinValue;
            _lastTextFlags = -1;

            UpdateTextCaches();
        }

        public override void Update(float deltaTime, Rectangle canvasRect, Vector2 mousePos)
        {
            float dt = Math.Clamp(deltaTime, 0f, 0.1f);
            _elapsed += dt;

            UpdateLayout(canvasRect);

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
                UpdateDialDrag(mousePos, StepDial);
                UpdateHoverState(mousePos);
            }
            else
            {
                _hoveredDial = -1;
                _hoverRecomb = false;
                _hoverLock = false;
                _endTimer -= dt;
                if (_endTimer <= 0f)
                {
                    if (_endIsSuccess) CompleteSuccess();
                    else CompleteFailure();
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

            // Fases contínuas para os pulsos de gás nos dutos.
            float normA = Math.Clamp((_displayCellA - CellMinA) / (CellMaxA - CellMinA), 0f, 1f);
            float normD = Math.Clamp((_displayDiluent - DiluentMinLpm) / (DiluentMaxLpm - DiluentMinLpm), 0f, 1f);
            _o2FlowPhase = (_o2FlowPhase + dt * (0.35f + 1.15f * normA)) % 1f;
            _dilFlowPhase = (_dilFlowPhase + dt * (0.35f + 1.15f * normD)) % 1f;
            if (_recombinerOn || _recombVisual > 0.05f)
            {
                _scrubPhase = (_scrubPhase + dt * 1.15f) % 1f;
            }

            UpdateTextCaches();
        }

        private static float SmoothTo(float current, float target, float alpha, float epsilon)
            => MathF.Abs(target - current) <= epsilon ? target : current + (target - current) * alpha;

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
            _hoverRecomb = _recombBtn.Contains(mousePos);
            _hoverLock = _lockBtn.Contains(mousePos);
        }

        public override void OnMouseDown(MinigameMouseButton button, Vector2 mousePos, Rectangle canvasRect)
        {
            if (_isEnding || button != MinigameMouseButton.Left) return;
            UpdateLayout(canvasRect);

            if (TryBeginDialDrag(mousePos, _dialCenters, _dialOuterRadius))
            {
                return;
            }

            if (_recombBtn.Contains(mousePos))
            {
                _recombinerOn = !_recombinerOn;
                Context.Audio.PlaySwitchToggle();
                CheckLockAudioCue();
                return;
            }

            if (_lockBtn.Contains(mousePos))
            {
                OnConfirmShortcut();
            }
        }

        public override void OnMouseScroll(int scrollDelta, Vector2 mousePos, Rectangle canvasRect)
        {
            if (_isEnding || scrollDelta == 0) return;
            UpdateLayout(canvasRect);
            HandleDialScroll(scrollDelta, mousePos, _dialCenters, _dialOuterRadius, StepDial);
        }

        protected override void OnConfirmShortcut()
        {
            if (_isEnding) return;

            _lockPressTimer = 0.22f;

            if (IsMixReady)
            {
                _isEnding = true;
                _endIsSuccess = true;
                _endTimer = 0.42f;
                Context.Audio.PlayBeepSuccess();
                return;
            }

            _attemptsLeft--;
            _faultFlashTimer = 0.60f;
            _shakeTimer = 0.28f;
            Context.Audio.PlayDialTick();

            bool o2Ok = IsO2Ok;
            bool h2Safe = IsH2Safe;
            string reason;
            if (!o2Ok && !h2Safe) reason = T("rte.ui.o2_mix.fault_both", "O2 & H2 OUT OF RANGE");
            else if (!h2Safe) reason = T("rte.ui.o2_mix.fault_h2", "H2 HAZARD! (>= 4.0%)");
            else if (O2Percent < TargetO2Pct) reason = T("rte.ui.o2_mix.fault_low", "O2 TOO LOW");
            else reason = T("rte.ui.o2_mix.fault_high", "O2 TOO HIGH");

            _transientMsg = reason;
            _transientTimer = 1.0f;
            _lastTextFlags = -1;

            if (_attemptsLeft <= 0)
            {
                _isEnding = true;
                _endIsSuccess = false;
                _endTimer = 0.38f;
            }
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

        private static bool IsFineMode()
        {
            KeyboardState ks = Keyboard.GetState();
            return ks.IsKeyDown(Keys.LeftShift) || ks.IsKeyDown(Keys.RightShift);
        }

        private void UpdateTextCaches()
        {
            int o2Tenths = (int)MathF.Round(O2Percent * 10f);
            int h2Tenths = (int)MathF.Round(H2Percent * 10f);
            int cellInt = (int)MathF.Round(_cellCurrentA);
            int dilInt = (int)MathF.Round(_diluentFlowLpm);

            int flags = (IsO2Ok ? 1 : 0)
                | (IsH2Safe ? 2 : 0)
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

            _o2Text = IsO2Ok
                ? Tf("rte.ui.o2_mix.o2_ok", "O2: {0:0.0}% [OK]", o2Val)
                : Tf("rte.ui.o2_mix.o2_short", "O2: {0:0.0}% (21.0%)", o2Val);

            _h2Text = IsH2Safe
                ? Tf("rte.ui.o2_mix.h2_short", "H2: {0:0.0}% (< 4.0%)", h2Val)
                : Tf("rte.ui.o2_mix.h2_hazard", "H2: {0:0.0}% [HAZARD]", h2Val);

            _currentValText = $"{cellInt}A";
            _diluentValText = $"{dilInt} L/m";

            if (_isEnding)
            {
                StatusReadout = _endIsSuccess
                    ? T("rte.ui.o2_mix.status_done", "MIX LOCKED [OK]")
                    : T("rte.ui.o2_mix.status_fail", "VENT FAILURE");
            }
            else if (_transientTimer > 0f)
            {
                StatusReadout = _transientMsg;
            }
            else
            {
                StatusReadout = $"O2:{o2Val:0.0}% | H2:{h2Val:0.0}%";
            }
        }

        public override void Draw(SpriteBatch sb, Rectangle canvasRect, Vector2 mousePos)
        {
            UpdateLayout(canvasRect);

            int sxOff = 0;
            int syOff = 0;
            if (_shakeTimer > 0f)
            {
                float k = _shakeTimer / 0.28f;
                sxOff = (int)MathF.Round(MathF.Sin(_elapsed * 82f) * S(2.8f) * k);
                syOff = (int)MathF.Round(MathF.Cos(_elapsed * 68f) * S(1.4f) * k);
            }
            Vector2 shakeVec = new Vector2(sxOff, syOff);

            bool o2Ok = IsO2Ok;
            bool h2Safe = IsH2Safe;
            bool ready = o2Ok && h2Safe;
            bool fineMode = IsFineMode();
            float pulseSlow = 0.55f + 0.45f * MathF.Sin(_elapsed * 5.8f);
            float pulseFast = 0.50f + 0.50f * MathF.Sin(_elapsed * 10.5f);

            // 1. Cabeçalho limpo sem LEDs de tentativas.
            DrawHeader(sb, canvasRect, ready, fineMode);

            // 2. Faixa superior: telemetria O2 e H2 direto sobre o fundo do modal.
            DrawGasTelemetry(sb, sxOff, syOff, o2Ok, h2Safe, ready, pulseFast);
            DrawHorizontalDivider(sb, OffsetRect(_topDividerRect, sxOff, syOff));

            // 3. Seção central minimalista: dutos com junção em T, dials e visores ampliados (sem background).
            DrawManifoldSection(sb, shakeVec);

            // 4. Divisória sutil + controles inferiores (SwitchHorizontal + DeviceButton).
            DrawHorizontalDivider(sb, OffsetRect(_bottomDividerRect, sxOff, syOff));
            DrawBottomControls(sb, sxOff, syOff, h2Safe, ready, pulseSlow, pulseFast);
        }

        private void DrawHeader(SpriteBatch sb, Rectangle canvasRect, bool ready, bool fineMode)
        {
            string hint;
            Color hintCol;
            if (_transientTimer > 0f)
            {
                hint = _transientMsg;
                hintCol = GUIStyle.Red;
            }
            else if (_isEnding)
            {
                hint = _endIsSuccess
                    ? T("rte.ui.o2_mix.status_done", "MIX LOCKED [OK]")
                    : T("rte.ui.o2_mix.status_fail", "VENT FAILURE");
                hintCol = _endIsSuccess ? GUIStyle.Green : GUIStyle.Red;
            }
            else if (ready)
            {
                hint = T("rte.ui.o2_mix.hint_ready", "MIX BALANCED | RELEASE READY");
                hintCol = GUIStyle.Green;
            }
            else if (fineMode)
            {
                hint = T("rte.ui.o2_mix.hint_fine", "FINE STEP (SHIFT) | 1 UNIT");
                hintCol = GUIStyle.Blue;
            }
            else
            {
                hint = T("rte.ui.o2_mix.hint", "DRAG/SCROLL DIALS | SHIFT: FINE");
                hintCol = GUIStyle.TextColorNormal;
            }

            float maxHintW = Math.Max(40f, canvasRect.Width - Si(14));
            float baseHeaderScale = Math.Clamp(0.65f * Scale, 0.54f * Scale, 0.74f * Scale);
            float headerScale = ComputeFittedScale(hint, maxHintW, baseHeaderScale, 0.44f * Scale);

            DrawCrispLeftText(
                sb,
                hint,
                new Vector2(canvasRect.X + Si(7), canvasRect.Y + Si(3)),
                hintCol,
                headerScale);
        }

        private void DrawGasTelemetry(
            SpriteBatch sb,
            int sxOff,
            int syOff,
            bool o2Ok,
            bool h2Safe,
            bool ready,
            float pulseFast)
        {
            float o2Tol = O2Tolerance;
            float o2Span = O2GaugeMax - O2GaugeMin;
            float o2ValNorm = Math.Clamp((_displayO2 - O2GaugeMin) / o2Span, 0f, 1f);
            float o2TargetNorm = (TargetO2Pct - O2GaugeMin) / o2Span;
            float o2WinMin = Math.Clamp((TargetO2Pct - o2Tol - O2GaugeMin) / o2Span, 0f, 1f);
            float o2WinMax = Math.Clamp((TargetO2Pct + o2Tol - O2GaugeMin) / o2Span, 0f, 1f);

            float h2ValNorm = Math.Clamp(_displayH2 / H2GaugeMax, 0f, 1f);
            float h2LimNorm = H2LimitPct / H2GaugeMax;

            Color o2FillCol = o2Ok
                ? GUIStyle.Green
                : (_displayO2 < TargetO2Pct - o2Tol ? GUIStyle.Blue : GUIStyle.Orange);

            Color h2FillCol = h2Safe
                ? (ready ? GUIStyle.Green : GUIStyle.Blue)
                : Color.Lerp(GUIStyle.Red, new Color(255, 165, 145, 255), 0.25f * pulseFast);

            Rectangle o2Bar = OffsetRect(_o2BarRect, sxOff, syOff);
            Rectangle h2Bar = OffsetRect(_h2BarRect, sxOff, syOff);

            if (!DrawDeviceProgressBar(
                sb,
                o2Bar,
                o2ValNorm,
                o2FillCol,
                o2WinMin,
                o2WinMax,
                GUIStyle.Green,
                markerNorm: o2TargetNorm,
                drawTopTriangle: true,
                hazardPulse: false,
                pulseFast: pulseFast))
            {
                DrawFallbackGuiProgressBar(sb, o2Bar, o2ValNorm, o2FillCol, o2WinMin, o2WinMax, GUIStyle.Green, o2TargetNorm, drawTopTriangle: true);
            }

            if (!DrawDeviceProgressBar(
                sb,
                h2Bar,
                h2ValNorm,
                h2FillCol,
                h2LimNorm,
                1.0f,
                GUIStyle.Red,
                markerNorm: h2LimNorm,
                drawTopTriangle: false,
                hazardPulse: !h2Safe,
                pulseFast: pulseFast))
            {
                DrawFallbackGuiProgressBar(sb, h2Bar, h2ValNorm, h2FillCol, h2LimNorm, 1.0f, GUIStyle.Red, h2LimNorm, drawTopTriangle: false);
            }

            float labelBaseScale = Math.Clamp(0.64f * Scale, 0.52f * Scale, 0.74f * Scale);
            Color o2TextCol = o2Ok ? GUIStyle.Green : GUIStyle.TextColorNormal;
            Color h2TextCol = h2Safe ? GUIStyle.TextColorNormal : GUIStyle.Red;

            if (_inlineBarLabels)
            {
                DrawTextWithDarkPill(sb, _o2Text, o2Bar.Center.ToVector2(), GUIStyle.TextColorBright, o2Bar.Width - Si(18), labelBaseScale * 0.90f);
                DrawTextWithDarkPill(sb, _h2Text, h2Bar.Center.ToVector2(), h2Safe ? GUIStyle.TextColorBright : new Color(255, 224, 218, 255), h2Bar.Width - Si(18), labelBaseScale * 0.90f);
            }
            else
            {
                Rectangle o2Lbl = OffsetRect(_o2LabelRect, sxOff, syOff);
                Rectangle h2Lbl = OffsetRect(_h2LabelRect, sxOff, syOff);

                float o2Scale = ComputeFittedScale(_o2Text, Math.Max(20f, o2Lbl.Width - Si(4)), labelBaseScale, 0.44f * Scale);
                float h2Scale = ComputeFittedScale(_h2Text, Math.Max(20f, h2Lbl.Width - Si(4)), labelBaseScale, 0.44f * Scale);

                DrawCrispLeftText(sb, _o2Text, new Vector2(o2Lbl.X + Si(2), o2Lbl.Y), o2TextCol, o2Scale);
                DrawCrispLeftText(sb, _h2Text, new Vector2(h2Lbl.X + Si(2), h2Lbl.Y), h2TextCol, h2Scale);
            }
        }

        private void DrawManifoldSection(SpriteBatch sb, Vector2 shakeVec)
        {
            Vector2 d0 = _dialCenters[0] + shakeVec;
            Vector2 d1 = _dialCenters[1] + shakeVec;
            Vector2 jx = _junctionCenter + shakeVec;
            int sxOff = (int)MathF.Round(shakeVec.X);
            int syOff = (int)MathF.Round(shakeVec.Y);

            float normA = Math.Clamp((_displayCellA - CellMinA) / (CellMaxA - CellMinA), 0f, 1f);
            float normD = Math.Clamp((_displayDiluent - DiluentMinLpm) / (DiluentMaxLpm - DiluentMinLpm), 0f, 1f);

            // 1. Dutos metálicos horizontais se unindo diretamente em T ao ramal do recombinador.
            float pipeThick = Math.Clamp(S(6.5f), 4.5f, 8.5f);
            Vector2 leftPipeStart = new Vector2(d0.X + _dialOuterRadius - 2f, jx.Y);
            Vector2 rightPipeStart = new Vector2(d1.X - _dialOuterRadius + 2f, jx.Y);

            float scBotY = _recombBtn.Top + syOff + 1f;
            float scTargetX = MathF.Min(jx.X, _recombBtn.Center.X + sxOff + _recombBtn.Width * 0.16f);
            float scMidY = Math.Clamp(
                _dialReadoutRects[0].Bottom + syOff + Math.Max(5f, S(6f)),
                jx.Y + S(12f),
                Math.Max(jx.Y + S(12f), scBotY - S(6f)));
            float scThick = Math.Clamp(S(4.8f), 3.6f, 6.4f);

            if (scBotY > jx.Y + 4f)
            {
                Vector2 p0 = new Vector2(jx.X, jx.Y);
                Vector2 p1 = new Vector2(jx.X, scMidY);
                Vector2 p2 = new Vector2(scTargetX, scMidY);
                Vector2 p3 = new Vector2(scTargetX, scBotY);

                float scrubStrength = _recombVisual * 0.95f;
                DrawGasPipe(sb, p0, p1, scThick, _scrubPhase, GUIStyle.Green, scrubStrength, drawStartFlange: false, drawEndFlange: false);
                DrawGasPipe(sb, p1, p2, scThick, _scrubPhase, GUIStyle.Green, scrubStrength, drawStartFlange: false, drawEndFlange: false);
                DrawGasPipe(sb, p2, p3, scThick, _scrubPhase, GUIStyle.Green, scrubStrength, drawStartFlange: false, drawEndFlange: false);
                DrawPipeElbow(sb, p1, scThick * 0.72f);
                DrawPipeElbow(sb, p2, scThick * 0.72f);
            }

            if (jx.X > leftPipeStart.X + 4f)
            {
                DrawGasPipe(sb, leftPipeStart, jx, pipeThick, _o2FlowPhase, GUIStyle.Blue, 0.30f + 0.70f * normA, drawStartFlange: true, drawEndFlange: false);
            }
            if (rightPipeStart.X > jx.X + 4f)
            {
                DrawGasPipe(sb, rightPipeStart, jx, pipeThick, _dilFlowPhase, DiluentPulseCol, 0.30f + 0.70f * normD, drawStartFlange: true, drawEndFlange: false);
            }

            // Conexão em T minimalista no ponto onde os três ramais se encontram.
            if (jx.X > leftPipeStart.X + 4f || rightPipeStart.X > jx.X + 4f)
            {
                DrawPipeElbow(sb, jx, pipeThick * 0.78f);
            }

            // 2. Os dois dials analógicos nativos do mod.
            var dialStyle = MinigameRenderHelpers.AnalogDialStyle.Default;
            dialStyle.MajorTicks = 6;
            dialStyle.MinorTicksPerMajor = 2;
            dialStyle.SafeZoneStart = -1f;
            dialStyle.SafeZoneEnd = -1f;
            dialStyle.DangerZoneStart = 1.1f;
            dialStyle.ShowKnurl = true;
            dialStyle.ShowGlassHighlight = true;
            dialStyle.ShowScrewCap = true;
            dialStyle.ShowRustWeathering = true;
            dialStyle.UseReferenceRedNeedle = true;

            Vector2 dialJitter = GetJitter(0.30f);

            MinigameRenderHelpers.DrawRotaryDial(
                sb,
                d0,
                _dialRadius,
                normA,
                string.Empty,
                string.Empty,
                GUIStyle.Blue,
                ActiveDialIndex == 0 || _hoveredDial == 0,
                dialStyle,
                dialJitter);

            MinigameRenderHelpers.DrawRotaryDial(
                sb,
                d1,
                _dialRadius,
                normD,
                string.Empty,
                string.Empty,
                GUIStyle.Orange,
                ActiveDialIndex == 1 || _hoveredDial == 1,
                dialStyle,
                dialJitter);

            // Anéis sutis de foco/hover apenas durante interação com os dials.
            if (ActiveDialIndex == 0 || _hoveredDial == 0)
            {
                Color ringCol = ActiveDialIndex == 0 ? GUIStyle.Blue : GUIStyle.TextColorNormal * 0.85f;
                MinigameRenderHelpers.DrawCircleOutline(sb, d0 + dialJitter, _dialOuterRadius + 2f, ringCol, segments: 32, width: ActiveDialIndex == 0 ? 2 : 1);
            }
            if (ActiveDialIndex == 1 || _hoveredDial == 1)
            {
                Color ringCol = ActiveDialIndex == 1 ? GUIStyle.Orange : GUIStyle.TextColorNormal * 0.85f;
                MinigameRenderHelpers.DrawCircleOutline(sb, d1 + dialJitter, _dialOuterRadius + 2f, ringCol, segments: 32, width: ActiveDialIndex == 1 ? 2 : 1);
            }

            // Rótulos superiores (TextColorNormal) e visores inferiores DigitalFrameDark ampliados.
            float maxDialLabelW = Math.Max(Si(58), _manifoldRect.Width * 0.28f);
            float titleBaseScale = Math.Clamp(0.62f * Scale, 0.50f * Scale, 0.74f * Scale);
            float topLabelY = d0.Y - _dialOuterRadius - Math.Max(9.5f, S(10.5f));

            if (topLabelY >= _manifoldRect.Top + 3f)
            {
                DrawCrispFittedCenteredText(sb, T("rte.ui.o2_mix.current", "CURRENT"), new Vector2(d0.X, topLabelY), GUIStyle.TextColorNormal, maxDialLabelW, titleBaseScale);
                DrawCrispFittedCenteredText(sb, T("rte.ui.o2_mix.diluent", "DILUENT"), new Vector2(d1.X, topLabelY), GUIStyle.TextColorNormal, maxDialLabelW, titleBaseScale);
            }

            Color currentReadoutCol = Color.Lerp(GUIStyle.Blue, GUIStyle.TextColorBright, 0.35f);
            Color diluentReadoutCol = Color.Lerp(GUIStyle.Orange, GUIStyle.TextColorBright, 0.30f);
            float valBaseScale = Math.Clamp(0.98f * Scale, 0.80f * Scale, 1.20f * Scale);

            DrawDigitalReadout(sb, OffsetRect(_dialReadoutRects[0], sxOff, syOff), _currentValText, currentReadoutCol, valBaseScale);
            DrawDigitalReadout(sb, OffsetRect(_dialReadoutRects[1], sxOff, syOff), _diluentValText, diluentReadoutCol, valBaseScale);
        }

        private void DrawBottomControls(
            SpriteBatch sb,
            int sxOff,
            int syOff,
            bool h2Safe,
            bool ready,
            float pulseSlow,
            float pulseFast)
        {
            // 1. Alojamento do H2 Recombiner (InnerFrameDark + texto centralizado + SwitchHorizontal, sem LED).
            Rectangle drawRecomb = OffsetRect(_recombBtn, sxOff, syOff);
            Rectangle drawSwitch = OffsetRect(_recombSwitchRect, sxOff, syOff);
            Rectangle drawRecombTxt = OffsetRect(_recombTextRect, sxOff, syOff);

            Color recombPanelTint = _recombinerOn
                ? ControlActiveTint
                : (!h2Safe ? Color.Lerp(VanillaFrameColor, ControlHazardTint, 0.45f + 0.45f * pulseFast) : VanillaFrameColor);
            if (_hoverRecomb)
            {
                recombPanelTint = Color.Lerp(recombPanelTint, Color.White, 0.14f);
            }
            DrawStyledPanel(sb, drawRecomb, "InnerFrameDark", recombPanelTint);

            GUIComponent.ComponentState switchState = _recombinerOn
                ? (_hoverRecomb ? GUIComponent.ComponentState.HoverSelected : GUIComponent.ComponentState.Selected)
                : (_hoverRecomb ? GUIComponent.ComponentState.Hover : GUIComponent.ComponentState.None);

            if (!MinigameRenderHelpers.DrawStyleSpriteFit(sb, "SwitchHorizontal", drawSwitch, switchState, Color.White))
            {
                MinigameRenderHelpers.DrawToggleSwitch(sb, drawSwitch, _recombinerOn, GUIStyle.Green, GUIStyle.Red);
            }

            string recombLabel = drawRecombTxt.Width >= Si(124)
                ? (_recombinerOn
                    ? T("rte.ui.o2_mix.recomb_on", "H2 RECOMBINER: ON")
                    : T("rte.ui.o2_mix.recomb_off", "H2 RECOMBINER: OFF"))
                : (drawRecombTxt.Width >= Si(66)
                    ? T("rte.ui.o2_mix.recomb_short", "H2 RECOMB")
                    : T("rte.ui.o2_mix.recomb_tiny", "RECOMB"));

            Color recombTextCol = _recombinerOn
                ? GUIStyle.Green
                : (!h2Safe ? Color.Lerp(GUIStyle.Red, GUIStyle.TextColorBright, 0.25f) : GUIStyle.TextColorNormal);

            float btnScale = Math.Clamp(drawRecomb.Height / 40f, 0.56f, 0.74f);
            DrawCrispFittedCenteredText(sb, recombLabel, drawRecombTxt.Center.ToVector2(), recombTextCol, drawRecombTxt.Width - 2f, btnScale);

            // 2. Botão vanilla DeviceButton fiel ao REPARAR.
            Rectangle drawLock = OffsetRect(_lockBtn, sxOff, syOff);

            GUIComponent.ComponentState btnState = _lockPressTimer > 0f
                ? GUIComponent.ComponentState.Pressed
                : (_hoverLock ? GUIComponent.ComponentState.Hover : GUIComponent.ComponentState.None);

            string btnStyleName = MinigameRenderHelpers.GetStyle("DeviceButton") != null ? "DeviceButton" : "GUIButton";
            GUIComponentStyle? btnStyle = MinigameRenderHelpers.GetStyle(btnStyleName);
            Color baseBtnCol = btnStyle != null ? MinigameRenderHelpers.GetStateColor(btnStyle, btnState) : Color.White;
            if (ready)
            {
                baseBtnCol = Color.Lerp(baseBtnCol, GUIStyle.Green, 0.22f + 0.14f * pulseSlow);
            }
            else if (_faultFlashTimer > 0f || _lockPressTimer > 0f)
            {
                float faultK = _faultFlashTimer > 0f ? Math.Clamp(_faultFlashTimer / 0.60f, 0f, 1f) : 0.65f;
                baseBtnCol = Color.Lerp(baseBtnCol, GUIStyle.Red, 0.32f * faultK);
            }

            if (!MinigameRenderHelpers.DrawComponentStyle(sb, btnStyleName, drawLock, btnState, baseBtnCol))
            {
                GUI.DrawRectangle(sb, drawLock, baseBtnCol, isFilled: true);
                GUI.DrawRectangle(sb, drawLock, MinigameRenderHelpers.BorderSteel, isFilled: false);
            }

            string lockLabel = ready
                ? T("rte.ui.o2_mix.release_ok", "RELEASE MIX [OK]")
                : T("rte.ui.o2_mix.release", "RELEASE MIX");

            DrawCrispFittedCenteredText(
                sb,
                lockLabel,
                drawLock.Center.ToVector2(),
                VanillaButtonTextDark,
                drawLock.Width - Si(10),
                btnScale * 1.02f,
                shadow: false);
        }

        private static void DrawPipeElbow(SpriteBatch sb, Vector2 center, float radius)
        {
            MinigameRenderHelpers.DrawFilledCircle(sb, center, radius + 1.2f, PipeOuterDark);
            MinigameRenderHelpers.DrawFilledCircle(sb, center, radius, PipeFlangeCol);
        }

        private static void DrawGasPipe(
            SpriteBatch sb,
            Vector2 start,
            Vector2 end,
            float thickness,
            float phase,
            Color pulseColor,
            float intensity,
            bool drawStartFlange,
            bool drawEndFlange)
        {
            MinigameRenderHelpers.DrawPipeSegment(sb, start, end, thickness, PipeInnerIdle, PipeOuterDark);

            Vector2 delta = end - start;
            float len = delta.Length();
            if (len < 6f) return;

            Vector2 dir = delta / len;
            Vector2 perp = new Vector2(-dir.Y, dir.X);

            if (intensity > 0.04f)
            {
                float dashLen = Math.Clamp(thickness * 1.10f, 4f, 10f);
                float spacing = Math.Max(12f, thickness * 3.0f);
                float wrapped = phase - MathF.Floor(phase);
                float offset = wrapped * spacing;
                int pulseW = Math.Max(2, (int)MathF.Round(thickness * 0.46f));
                Color coreCol = pulseColor * Math.Clamp(intensity * 0.85f, 0.15f, 0.90f);

                for (float d = offset - dashLen; d < len; d += spacing)
                {
                    float a = Math.Clamp(d, 1f, len - 1f);
                    float b = Math.Clamp(d + dashLen, 1f, len - 1f);
                    if (b - a >= 2f)
                    {
                        GUI.DrawLine(sb, start + dir * a, start + dir * b, coreCol, width: pulseW);
                    }
                }
            }

            // Chanfro metálico 2.5D: brilho em uma face, sombra na face oposta.
            Vector2 edgeOffset = perp * (thickness * 0.5f + 0.5f);
            bool horiz = MathF.Abs(dir.X) >= MathF.Abs(dir.Y);
            Vector2 hiOff = (horiz ? -edgeOffset : edgeOffset);
            Vector2 loOff = -hiOff;
            GUI.DrawLine(sb, start + hiOff, end + hiOff, PipeBevelHighlight, width: 1);
            GUI.DrawLine(sb, start + loOff, end + loOff, PipeBevelShadow, width: 1);

            float fw = thickness * 0.85f;
            if (drawStartFlange)
            {
                GUI.DrawLine(sb, start - perp * fw, start + perp * fw, PipeFlangeCol, width: 2);
                GUI.DrawLine(sb, (start + dir * 2f) - perp * fw, (start + dir * 2f) + perp * fw, PipeOuterDark, width: 1);
            }
            if (drawEndFlange)
            {
                GUI.DrawLine(sb, end - perp * fw, end + perp * fw, PipeFlangeCol, width: 2);
                GUI.DrawLine(sb, (end - dir * 2f) - perp * fw, (end - dir * 2f) + perp * fw, PipeOuterDark, width: 1);
            }
        }

        private void DrawDigitalReadout(SpriteBatch sb, Rectangle rect, string text, Color textColor, float desiredScale)
        {
            if (rect.Width <= 0 || rect.Height <= 0) return;

            if (!MinigameRenderHelpers.DrawComponentStyle(sb, "DigitalFrameDark", rect, GUIComponent.ComponentState.None, Color.White))
            {
                MinigameRenderHelpers.DrawPanelBox(sb, rect, new Color(16, 20, 20, 250), MinigameRenderHelpers.BorderSteel, 1);
            }

            Rectangle scanRect = new Rectangle(rect.X + 2, rect.Y + 2, Math.Max(1, rect.Width - 4), Math.Max(1, rect.Height - 4));
            MinigameRenderHelpers.DrawComponentStyle(sb, "ScanLinesSeamless", scanRect, GUIComponent.ComponentState.None, Color.White * 0.14f);

            float fittedScale = ComputeFittedScaleBox(
                text,
                Math.Max(10f, rect.Width - Si(10)),
                Math.Max(10f, rect.Height - 2f),
                desiredScale,
                Math.Min(0.42f * Scale, desiredScale));

            DrawCrispCenteredText(sb, text, rect.Center.ToVector2(), textColor, fittedScale, shadow: true);
        }

        private static void DrawHorizontalDivider(SpriteBatch sb, Rectangle rect)
        {
            if (rect.Width <= 0 || rect.Height <= 0) return;
            if (!MinigameRenderHelpers.DrawComponentStyle(sb, "HorizontalLine", rect, GUIComponent.ComponentState.None, Color.White * 0.65f))
            {
                GUI.DrawRectangle(sb, rect, PipeBevelShadow, isFilled: true);
            }
        }

        private static void DrawStyledPanel(SpriteBatch sb, Rectangle rect, string styleName, Color tint)
        {
            if (rect.Width <= 0 || rect.Height <= 0) return;
            if (!MinigameRenderHelpers.DrawComponentStyle(sb, styleName, rect, GUIComponent.ComponentState.None, tint))
            {
                MinigameRenderHelpers.DrawPanelBox(sb, rect, new Color(22, 28, 30, 245), MinigameRenderHelpers.BorderSteel, 1);
            }
        }

        /// <summary>
        /// Reproduz o DeviceProgressBar do style.xml (DeviceProgressBarFrame + DeviceProgressBarSlider, 134x67)
        /// com recorte horizontal preciso no 9-slice, sem alterar o ScissorRectangle ativo do SpriteBatch.
        /// </summary>
        private static bool DrawDeviceProgressBar(
            SpriteBatch sb,
            Rectangle barRect,
            float valueNorm,
            Color fillColor,
            float zoneStartNorm,
            float zoneEndNorm,
            Color zoneColor,
            float markerNorm,
            bool drawTopTriangle,
            bool hazardPulse,
            float pulseFast)
        {
            if (barRect.Width <= 4 || barRect.Height <= 4) return true;

            GUIComponentStyle? frameStyle = MinigameRenderHelpers.GetChildStyle("DeviceProgressBar", "GUIFrame");
            GUIComponentStyle? sliderStyle = MinigameRenderHelpers.GetChildStyle("DeviceProgressBar", "Slider");

            UISprite? frameUi = GetFirstSprite(frameStyle, GUIComponent.ComponentState.None);
            UISprite? sliderUi = GetFirstSprite(sliderStyle, GUIComponent.ComponentState.None);

            if (frameUi?.Sprite?.Texture == null || sliderUi?.Sprite?.Texture == null)
            {
                return false;
            }

            // 1. Moldura metálica nativa (DeviceProgressBarFrame).
            DrawHorizontalClippedBarSprite(sb, frameUi, barRect, barRect.X, barRect.Right, Color.White);

            // Calcula o canal útil interno para alinhar faixas semânticas, agulha e marcador de alvo.
            Rectangle fSrc = frameUi.Sprite.SourceRect;
            int sliceL = fSrc.Width == 134 ? 30 : Math.Max(4, fSrc.Width / 5);
            int sliceR = fSrc.Width == 134 ? 30 : Math.Max(4, fSrc.Width / 5);
            float capScale = Math.Min(1f, Math.Min(barRect.Height / (float)Math.Max(1, fSrc.Height), barRect.Width / (float)Math.Max(1, sliceL + sliceR)));
            int leftCapW = (int)MathF.Round(sliceL * capScale);
            int rightCapW = (int)MathF.Round(sliceR * capScale);

            int trackInsetL = Math.Max(4, (int)MathF.Round(leftCapW * 0.42f));
            int trackInsetR = Math.Max(4, (int)MathF.Round(rightCapW * 0.42f));
            int trackInsetY = Math.Max(3, (int)MathF.Round(barRect.Height * 0.21f));
            Rectangle trackRect = new Rectangle(
                barRect.X + trackInsetL,
                barRect.Y + trackInsetY,
                Math.Max(4, barRect.Width - trackInsetL - trackInsetR),
                Math.Max(4, barRect.Height - trackInsetY * 2));

            // 2. Faixa semântica recortada pela própria máscara do DeviceProgressBarSlider.
            float z0 = Math.Clamp(zoneStartNorm, 0f, 1f);
            float z1 = Math.Clamp(zoneEndNorm, 0f, 1f);
            int zx0 = trackRect.X + (int)MathF.Round(trackRect.Width * z0);
            int zx1 = trackRect.X + (int)MathF.Round(trackRect.Width * z1);
            if (zx1 > zx0)
            {
                int clipZ0 = z0 <= 0.001f ? barRect.X : zx0;
                int clipZ1 = z1 >= 0.999f ? barRect.Right : zx1;
                float zAlpha = hazardPulse ? (0.20f + 0.16f * pulseFast) : 0.28f;
                DrawHorizontalClippedBarSprite(sb, sliderUi, barRect, clipZ0, clipZ1, zoneColor * zAlpha);
            }

            // 3. Preenchimento principal usando DeviceProgressBarSlider recortado na agulha.
            float clampedVal = Math.Clamp(valueNorm, 0f, 1f);
            int needleX = Math.Clamp(trackRect.X + (int)MathF.Round(trackRect.Width * clampedVal), trackRect.X, trackRect.Right);
            if (clampedVal > 0.001f)
            {
                int clipFillEnd = clampedVal >= 0.999f ? barRect.Right : needleX;
                DrawHorizontalClippedBarSprite(sb, sliderUi, barRect, barRect.X, clipFillEnd, fillColor);
            }

            // 4. Linhas verticais de limite da zona segura/risco dentro do canal metálico.
            if (z0 > 0.001f && z0 < 0.999f)
            {
                GUI.DrawRectangle(sb, new Rectangle(zx0, trackRect.Y, 1, trackRect.Height), zoneColor * 0.92f, isFilled: true);
            }
            if (z1 > 0.001f && z1 < 0.999f)
            {
                GUI.DrawRectangle(sb, new Rectangle(zx1, trackRect.Y, 1, trackRect.Height), zoneColor * 0.92f, isFilled: true);
            }

            // 5. Agulha vertical clara na posição atual (padrão visual do reparo vanilla).
            int drawNeedleX = Math.Clamp(needleX - 1, trackRect.X, Math.Max(trackRect.X, trackRect.Right - 2));
            GUI.DrawRectangle(sb, new Rectangle(drawNeedleX, trackRect.Y, 2, trackRect.Height), GUIStyle.TextColorBright * 0.92f, isFilled: true);

            // 6. Entalhe triangular de calibração apoiado na borda superior da moldura (21.0% no O2).
            if (drawTopTriangle)
            {
                int mx = trackRect.X + (int)MathF.Round(trackRect.Width * Math.Clamp(markerNorm, 0f, 1f));
                int triH = 4;
                int triTopY = barRect.Y + Math.Max(0, trackInsetY - triH + 1);
                for (int row = 0; row < triH; row++)
                {
                    int halfW = (triH - 1) - row;
                    GUI.DrawRectangle(sb, new Rectangle(mx - halfW, triTopY + row, halfW * 2 + 1, 1), GUIStyle.Green, isFilled: true);
                }
            }

            return true;
        }

        private static void DrawHorizontalClippedBarSprite(
            SpriteBatch sb,
            UISprite uiSprite,
            Rectangle destRect,
            int clipX0,
            int clipX1,
            Color color)
        {
            Sprite? sprite = uiSprite.Sprite;
            Texture2D? tex = sprite?.Texture;
            if (sprite == null || tex == null || destRect.Width <= 0 || destRect.Height <= 0)
            {
                return;
            }

            int cx0 = Math.Clamp(clipX0, destRect.X, destRect.Right);
            int cx1 = Math.Clamp(clipX1, destRect.X, destRect.Right);
            if (cx1 <= cx0)
            {
                return;
            }

            Rectangle src = sprite.SourceRect;
            if (src.Width <= 0 || src.Height <= 0)
            {
                return;
            }

            // Se um texture pack alterar as dimensões do atlas, usa recorte linear simples.
            if (src.Width != 134 || src.Height != 67)
            {
                if (cx0 == destRect.X && cx1 == destRect.Right)
                {
                    uiSprite.Draw(sb, destRect, color);
                }
                else
                {
                    float u0 = (cx0 - destRect.X) / (float)destRect.Width;
                    float u1 = (cx1 - destRect.X) / (float)destRect.Width;
                    int sx0 = src.X + (int)MathF.Round(src.Width * u0);
                    int sx1 = src.X + (int)MathF.Round(src.Width * u1);
                    int sw = Math.Max(1, sx1 - sx0);
                    if (sx0 + sw > src.Right) sw = Math.Max(1, src.Right - sx0);
                    sb.Draw(tex, new Rectangle(cx0, destRect.Y, cx1 - cx0, destRect.Height), new Rectangle(sx0, src.Y, sw, src.Height), color);
                }
                return;
            }

            // Slice exato de DeviceProgressBarFrame/Slider no style.xml:
            // src = 134x67 | X: 30 / 74 / 30 | Y: 32 / 3 / 32.
            const int sL = 30;
            const int sM = 74;
            const int sR = 30;
            const int sT = 32;
            const int sMH = 3;
            const int sB = 32;

            float capScale = Math.Min(1f, Math.Min(destRect.Height / (float)src.Height, destRect.Width / (float)(sL + sR)));
            int dL = Math.Max(1, (int)MathF.Round(sL * capScale));
            int dR = Math.Max(1, (int)MathF.Round(sR * capScale));
            if (dL + dR > destRect.Width)
            {
                dL = destRect.Width / 2;
                dR = destRect.Width - dL;
            }
            int dM = destRect.Width - dL - dR;

            float vScale = destRect.Height / (float)src.Height;
            int dT = Math.Clamp((int)MathF.Round(sT * vScale), 1, Math.Max(1, destRect.Height / 2));
            int dB = Math.Clamp((int)MathF.Round(sB * vScale), 1, Math.Max(1, destRect.Height - dT));
            int dMH = Math.Max(0, destRect.Height - dT - dB);

            int dx0 = destRect.X;
            int dx1 = dx0 + dL;
            int dx2 = dx1 + dM;

            DrawClippedRowBand(sb, tex, dx0, dL, src.X, sL, destRect.Y, dT, dMH, dB, src.Y, sT, sMH, sB, cx0, cx1, color);
            if (dM > 0)
            {
                DrawClippedRowBand(sb, tex, dx1, dM, src.X + sL, sM, destRect.Y, dT, dMH, dB, src.Y, sT, sMH, sB, cx0, cx1, color);
            }
            DrawClippedRowBand(sb, tex, dx2, dR, src.X + sL + sM, sR, destRect.Y, dT, dMH, dB, src.Y, sT, sMH, sB, cx0, cx1, color);
        }

        private static void DrawClippedRowBand(
            SpriteBatch sb,
            Texture2D tex,
            int bandDestX,
            int bandDestW,
            int bandSrcX,
            int bandSrcW,
            int destY,
            int dT,
            int dMH,
            int dB,
            int srcY,
            int sT,
            int sMH,
            int sB,
            int clipX0,
            int clipX1,
            Color color)
        {
            if (bandDestW <= 0) return;

            int ov0 = Math.Max(bandDestX, clipX0);
            int ov1 = Math.Min(bandDestX + bandDestW, clipX1);
            if (ov1 <= ov0) return;

            float u0 = (ov0 - bandDestX) / (float)bandDestW;
            float u1 = (ov1 - bandDestX) / (float)bandDestW;
            int maxSx = bandSrcX + bandSrcW;
            int sx0 = Math.Clamp(bandSrcX + (int)MathF.Round(bandSrcW * u0), bandSrcX, maxSx - 1);
            int sx1 = Math.Clamp(bandSrcX + (int)MathF.Round(bandSrcW * u1), sx0 + 1, maxSx);
            int sw = sx1 - sx0;
            int dw = ov1 - ov0;

            if (dT > 0)
            {
                sb.Draw(tex, new Rectangle(ov0, destY, dw, dT), new Rectangle(sx0, srcY, sw, sT), color);
            }
            if (dMH > 0)
            {
                sb.Draw(tex, new Rectangle(ov0, destY + dT, dw, dMH), new Rectangle(sx0, srcY + sT, sw, sMH), color);
            }
            if (dB > 0)
            {
                sb.Draw(tex, new Rectangle(ov0, destY + dT + dMH, dw, dB), new Rectangle(sx0, srcY + sT + sMH, sw, sB), color);
            }
        }

        private static void DrawFallbackGuiProgressBar(
            SpriteBatch sb,
            Rectangle barRect,
            float valueNorm,
            Color fillColor,
            float zoneStartNorm,
            float zoneEndNorm,
            Color zoneColor,
            float markerNorm,
            bool drawTopTriangle)
        {
            if (barRect.Width <= 4 || barRect.Height <= 4) return;

            GUIComponentStyle? barStyle = MinigameRenderHelpers.GetStyle("GUIProgressBar");
            GUIComponentStyle? frameStyle = MinigameRenderHelpers.GetChildStyle("GUIProgressBar", "GUIFrame");
            GUIComponentStyle? sliderStyle = MinigameRenderHelpers.GetChildStyle("GUIProgressBar", "Slider");

            if (!DrawStyleNode(sb, frameStyle, barRect, GUIComponent.ComponentState.None, Color.White))
            {
                MinigameRenderHelpers.DrawPanelBox(sb, barRect, new Color(14, 18, 20, 250), MinigameRenderHelpers.BorderSteel, 1);
            }

            Vector4 pad = barStyle?.Padding ?? new Vector4(3f, 3f, 3f, 3f);
            int padL = Math.Clamp((int)MathF.Round(pad.X), 1, Math.Max(1, barRect.Width / 6));
            int padT = Math.Clamp((int)MathF.Round(pad.Y), 1, Math.Max(1, barRect.Height / 4));
            int padR = Math.Clamp((int)MathF.Round(pad.Z), 1, Math.Max(1, barRect.Width / 6));
            int padB = Math.Clamp((int)MathF.Round(pad.W), 1, Math.Max(1, barRect.Height / 4));

            Rectangle innerRect = new Rectangle(
                barRect.X + padL,
                barRect.Y + padT,
                Math.Max(2, barRect.Width - padL - padR),
                Math.Max(2, barRect.Height - padT - padB));

            int zx0 = innerRect.X + (int)MathF.Round(innerRect.Width * Math.Clamp(zoneStartNorm, 0f, 1f));
            int zx1 = innerRect.X + (int)MathF.Round(innerRect.Width * Math.Clamp(zoneEndNorm, 0f, 1f));
            if (zx1 > zx0)
            {
                GUI.DrawRectangle(sb, new Rectangle(zx0, innerRect.Y, zx1 - zx0, innerRect.Height), zoneColor * 0.24f, isFilled: true);
            }

            int fillW = (int)MathF.Round(innerRect.Width * Math.Clamp(valueNorm, 0f, 1f));
            if (fillW > 0)
            {
                Rectangle fillRect = new Rectangle(innerRect.X, innerRect.Y, fillW, innerRect.Height);
                if (!DrawStyleNode(sb, sliderStyle, fillRect, GUIComponent.ComponentState.None, fillColor))
                {
                    GUI.DrawRectangle(sb, fillRect, fillColor, isFilled: true);
                }
            }

            if (zoneStartNorm > 0f && zoneStartNorm < 1f)
            {
                GUI.DrawRectangle(sb, new Rectangle(zx0, innerRect.Y, 1, innerRect.Height), zoneColor * 0.92f, isFilled: true);
            }
            if (zoneEndNorm > 0f && zoneEndNorm < 1f)
            {
                GUI.DrawRectangle(sb, new Rectangle(zx1, innerRect.Y, 1, innerRect.Height), zoneColor * 0.92f, isFilled: true);
            }

            int needleX = Math.Clamp(innerRect.X + fillW - 1, innerRect.X, innerRect.Right - 2);
            GUI.DrawRectangle(sb, new Rectangle(needleX, innerRect.Y, 2, innerRect.Height), GUIStyle.TextColorBright * 0.92f, isFilled: true);

            if (drawTopTriangle)
            {
                int mx = innerRect.X + (int)MathF.Round(innerRect.Width * Math.Clamp(markerNorm, 0f, 1f));
                int triH = 4;
                for (int row = 0; row < triH; row++)
                {
                    int halfW = (triH - 1) - row;
                    GUI.DrawRectangle(sb, new Rectangle(mx - halfW, barRect.Y - triH + 1 + row, halfW * 2 + 1, 1), GUIStyle.Green, isFilled: true);
                }
            }
        }

        private static UISprite? GetFirstSprite(GUIComponentStyle? style, GUIComponent.ComponentState state)
        {
            if (style?.Sprites == null) return null;

            if (!style.Sprites.TryGetValue(state, out var spriteList) || spriteList == null || spriteList.Count == 0)
            {
                if (!style.Sprites.TryGetValue(GUIComponent.ComponentState.None, out spriteList) || spriteList == null || spriteList.Count == 0)
                {
                    return null;
                }
            }

            return spriteList[0];
        }

        private static bool DrawStyleNode(
            SpriteBatch sb,
            GUIComponentStyle? style,
            Rectangle rect,
            GUIComponent.ComponentState state,
            Color color)
        {
            if (style?.Sprites == null || rect.Width <= 0 || rect.Height <= 0)
            {
                return false;
            }

            if (!style.Sprites.TryGetValue(state, out var spriteList) || spriteList == null || spriteList.Count == 0)
            {
                if (!style.Sprites.TryGetValue(GUIComponent.ComponentState.None, out spriteList) || spriteList == null || spriteList.Count == 0)
                {
                    return false;
                }
            }

            bool drew = false;
            for (int i = 0; i < spriteList.Count; i++)
            {
                UISprite uiSprite = spriteList[i];
                if (uiSprite?.Sprite != null)
                {
                    uiSprite.Draw(sb, rect, color);
                    drew = true;
                }
            }
            return drew;
        }

        private static void DrawTextWithDarkPill(
            SpriteBatch sb,
            string text,
            Vector2 center,
            Color color,
            float maxWidth,
            float desiredScale)
        {
            float scale = ComputeFittedScale(text, maxWidth, desiredScale, Math.Min(0.42f, desiredScale));
            GUIFont? refFont = GUIStyle.SmallFont ?? GUIStyle.Font;
            if (refFont != null && !string.IsNullOrEmpty(text))
            {
                Vector2 sz = refFont.MeasureString(text) * scale;
                Rectangle pill = new Rectangle(
                    (int)MathF.Round(center.X - sz.X * 0.5f - 4f),
                    (int)MathF.Round(center.Y - sz.Y * 0.5f - 1f),
                    (int)MathF.Round(sz.X + 8f),
                    (int)MathF.Round(sz.Y + 2f));
                GUI.DrawRectangle(sb, pill, new Color(12, 16, 16, 185), isFilled: true);
            }
            DrawCrispCenteredText(sb, text, center, color, scale, shadow: true);
        }

        private static float ComputeFittedScale(string text, float maxWidth, float desiredScale, float minScale)
        {
            if (string.IsNullOrEmpty(text) || maxWidth <= 8f) return desiredScale;
            GUIFont? refFont = GUIStyle.SmallFont ?? GUIStyle.Font;
            if (refFont == null) return desiredScale;

            float widthAtDesired = refFont.MeasureString(text).X * desiredScale;
            if (widthAtDesired <= maxWidth || widthAtDesired <= 1f) return desiredScale;

            return Math.Clamp(desiredScale * (maxWidth / widthAtDesired), minScale, desiredScale);
        }

        private static float ComputeFittedScaleBox(string text, float maxWidth, float maxHeight, float desiredScale, float minScale)
        {
            if (string.IsNullOrEmpty(text) || maxWidth <= 8f || maxHeight <= 8f) return desiredScale;
            GUIFont? refFont = GUIStyle.SmallFont ?? GUIStyle.Font;
            if (refFont == null) return desiredScale;

            Vector2 size = refFont.MeasureString(text);
            float scale = desiredScale;
            if (size.X > 1f && size.X * scale > maxWidth)
            {
                scale = MathF.Min(scale, maxWidth / size.X);
            }
            if (size.Y > 1f && size.Y * scale > maxHeight)
            {
                scale = MathF.Min(scale, maxHeight / size.Y);
            }
            return Math.Clamp(scale, minScale, desiredScale);
        }

        private static void DrawCrispFittedCenteredText(
            SpriteBatch sb,
            string text,
            Vector2 center,
            Color color,
            float maxWidth,
            float desiredScale,
            bool shadow = true)
        {
            float scale = ComputeFittedScale(text, maxWidth, desiredScale, Math.Min(0.42f, desiredScale));
            DrawCrispCenteredText(sb, text, center, color, scale, shadow);
        }

        private static Rectangle OffsetRect(Rectangle rect, int dx, int dy)
            => new Rectangle(rect.X + dx, rect.Y + dy, rect.Width, rect.Height);

        private void UpdateLayout(Rectangle canvas)
        {
            if (canvas == Rectangle.Empty) return;

            int pad = Math.Max(4, Si(5));
            int headerH = Math.Max(16, Si(19));

            _consoleRect = new Rectangle(
                canvas.X + pad,
                canvas.Y + headerH,
                Math.Max(120, canvas.Width - pad * 2),
                Math.Max(120, canvas.Height - headerH - pad));

            int innerInset = Math.Max(4, Si(6));
            Rectangle inner = new Rectangle(
                _consoleRect.X + innerInset,
                _consoleRect.Y + innerInset,
                Math.Max(100, _consoleRect.Width - innerInset * 2),
                Math.Max(100, _consoleRect.Height - innerInset * 2));

            _inlineBarLabels = inner.Height < Si(160);
            bool compact = inner.Height < Si(250);
            int divH = 2;
            int divGap = compact ? 2 : Math.Max(4, Si(5));

            // 1. Faixa de telemetria (O2 e H2 com DeviceProgressBar).
            int telPadX = Math.Max(2, Si(3));
            int telPadY = _inlineBarLabels ? 2 : (compact ? 1 : Math.Max(3, Si(4)));
            int barH = _inlineBarLabels
                ? Math.Clamp((int)(inner.Height * 0.12f), Si(18), Si(24))
                : Math.Clamp((int)(inner.Height * 0.10f), Si(19), Si(30));
            int lblH = _inlineBarLabels ? 0 : (compact ? Math.Max(11, Si(11)) : Math.Max(12, Si(14)));
            int lblBarGap = compact ? 1 : 2;
            int rowGap = _inlineBarLabels ? 3 : (compact ? 3 : Math.Max(5, Si(6)));
            int telH = telPadY * 2 + barH * 2 + (lblH + (_inlineBarLabels ? 0 : lblBarGap)) * 2 + rowGap;

            _telemetryRect = new Rectangle(inner.X, inner.Y, inner.Width, telH);

            int barW = Math.Max(Si(60), _telemetryRect.Width - telPadX * 2);
            int barX = _telemetryRect.X + telPadX;
            if (_inlineBarLabels)
            {
                _o2LabelRect = Rectangle.Empty;
                _h2LabelRect = Rectangle.Empty;
                _o2BarRect = new Rectangle(barX, _telemetryRect.Y + telPadY, barW, barH);
                _h2BarRect = new Rectangle(barX, _o2BarRect.Bottom + rowGap, barW, barH);
            }
            else
            {
                _o2LabelRect = new Rectangle(barX, _telemetryRect.Y + telPadY, barW, lblH);
                _o2BarRect = new Rectangle(barX, _o2LabelRect.Bottom + lblBarGap, barW, barH);
                _h2LabelRect = new Rectangle(barX, _o2BarRect.Bottom + rowGap, barW, lblH);
                _h2BarRect = new Rectangle(barX, _h2LabelRect.Bottom + lblBarGap, barW, barH);
            }

            _topDividerRect = new Rectangle(inner.X + 2, _telemetryRect.Bottom + divGap / 2, Math.Max(20, inner.Width - 4), divH);

            // 2. Faixa inferior de comandos (SwitchHorizontal + DeviceButton).
            int ctrlPadX = Math.Max(2, Si(2));
            int ctrlPadY = compact ? 3 : Math.Max(4, Si(5));
            int btnH = Math.Clamp((int)(inner.Height * 0.13f), Si(24), Si(38));
            int ctrlH = btnH + ctrlPadY * 2;
            _controlsRect = new Rectangle(inner.X, inner.Bottom - ctrlH, inner.Width, ctrlH);
            _bottomDividerRect = new Rectangle(inner.X + 2, _controlsRect.Top - divGap / 2 - divH, Math.Max(20, inner.Width - 4), divH);

            int btnGap = Math.Max(6, Si(8));
            int availCtrlW = Math.Max(Si(100), _controlsRect.Width - ctrlPadX * 2 - btnGap);
            int recombW = (int)(availCtrlW * 0.54f);
            int lockW = availCtrlW - recombW;
            int btnY = _controlsRect.Y + ctrlPadY;

            _recombBtn = new Rectangle(_controlsRect.X + ctrlPadX, btnY, recombW, btnH);
            _lockBtn = new Rectangle(_recombBtn.Right + btnGap, btnY, lockW, btnH);

            // SwitchHorizontal tem proporção nativa 81x45 (~1.8:1) no style.xml.
            int swPad = Math.Max(5, Si(7));
            int swH = Math.Clamp((int)(btnH * 0.70f), Si(16), Si(26));
            int swW = Math.Clamp((int)MathF.Round(swH * (81f / 45f)), Si(28), Math.Max(Si(28), recombW / 3));
            _recombSwitchRect = new Rectangle(
                _recombBtn.Right - swPad - swW,
                _recombBtn.Center.Y - swH / 2,
                swW,
                swH);

            int rTxtLeft = _recombBtn.X + swPad;
            _recombTextRect = new Rectangle(
                rTxtLeft,
                _recombBtn.Y,
                Math.Max(20, _recombSwitchRect.Left - rTxtLeft - Math.Max(3, Si(4))),
                _recombBtn.Height);

            // 3. Seção central sem moldura: dials, dutos em T e visores digitais ampliados.
            int manTop = _topDividerRect.Bottom + divGap;
            int manBottom = _bottomDividerRect.Top - divGap;
            int manH = Math.Max(Si(64), manBottom - manTop);
            _manifoldRect = new Rectangle(inner.X, manTop, inner.Width, manH);

            float topLabelReserve = Math.Max(14f, S(15f));
            float readoutH = Math.Clamp(S(26f), 22f, 36f);
            float readoutGap = Math.Max(3f, S(4f));
            float botReserve = readoutH + readoutGap + Math.Max(8f, S(10f));

            float maxRByH = Math.Max(S(12f), (manH - topLabelReserve - botReserve - S(4f)) / (DialBezelFactor * 2f));
            float maxRByW = _manifoldRect.Width * 0.105f;
            _dialRadius = Math.Clamp(Math.Min(maxRByH, maxRByW), S(12f), S(38f));
            _dialOuterRadius = _dialRadius * DialBezelFactor;

            float usableTop = _manifoldRect.Y + topLabelReserve;
            float usableBot = _manifoldRect.Bottom - botReserve;
            float dialY = (usableTop + usableBot) * 0.5f;

            float leftX = _manifoldRect.X + _manifoldRect.Width * 0.19f;
            float rightX = _manifoldRect.X + _manifoldRect.Width * 0.81f;
            _dialCenters[0] = new Vector2(leftX, dialY);
            _dialCenters[1] = new Vector2(rightX, dialY);
            _junctionCenter = new Vector2(_manifoldRect.Center.X, dialY);

            int readoutW = (int)MathF.Round(Math.Clamp(_dialOuterRadius * 2.25f, S(64f), _manifoldRect.Width * 0.27f));
            int readoutY = (int)MathF.Round(Math.Min(dialY + _dialOuterRadius + readoutGap, _manifoldRect.Bottom - readoutH - 2f));
            int readoutHi = (int)MathF.Round(readoutH);
            _dialReadoutRects[0] = new Rectangle((int)MathF.Round(leftX - readoutW * 0.5f), readoutY, readoutW, readoutHi);
            _dialReadoutRects[1] = new Rectangle((int)MathF.Round(rightX - readoutW * 0.5f), readoutY, readoutW, readoutHi);
        }
    }
}
#endif