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

        private const int MaxTexWidth = 640;
        private const int MaxTexHeight = 360;
        private const int MinTexSize = 24;

        // Cache estático double-buffered: nunca chama SetData() na textura enfileirada no SpriteBatch.
        private static GraphicsDevice _consoleDevice;
        private static readonly Texture2D[] _consoleTextures = new Texture2D[2];
        private static Color[] _consolePixels;
        private static int _consoleTexW;
        private static int _consoleTexH;
        private static int _consoleBufIndex;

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
        private Vector2 _chamberCenter;
        private float _dialRadius;
        private float _chamberRadius;

        private Rectangle _consoleRect = Rectangle.Empty;
        private Rectangle _consoleInner = Rectangle.Empty;
        private Rectangle _o2BarRect = Rectangle.Empty;
        private Rectangle _h2BarRect = Rectangle.Empty;
        private Rectangle _recombBtn = Rectangle.Empty;
        private Rectangle _recombTextRect = Rectangle.Empty;
        private Rectangle _recombPillRect = Rectangle.Empty;
        private Rectangle _lockBtn = Rectangle.Empty;
        private Rectangle _lastCanvasRect = Rectangle.Empty;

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
        private string _o2Text = "";
        private string _h2Text = "";
        private string _currentValText = "";
        private string _diluentValText = "";
        private string _transientMsg = "";
        private float _transientTimer;

        // Cache de invalidação da textura SDF.
        private bool _consoleDirty = true;
        private int _lastRenderFlags = -1;
        private float _lastRenderAnimTime;
        private float _lastRenderO2;
        private float _lastRenderH2;
        private float _lastRenderCellA;
        private float _lastRenderDil;
        private float _lastRenderRecomb;

        // Paleta limpa de painel de controle submarino (alto contraste, sem ruído).
        private static readonly Vector3 PanelCenter = new(13f, 28f, 36f);
        private static readonly Vector3 PanelEdge = new(8f, 17f, 23f);
        private static readonly Vector3 RecessBg = new(7f, 13f, 18f);
        private static readonly Vector3 PipeIdle = new(24f, 44f, 54f);
        private static readonly Vector3 SteelEdge = new(62f, 82f, 94f);
        private static readonly Vector3 KnobTop = new(44f, 56f, 66f);
        private static readonly Vector3 KnobBot = new(20f, 26f, 33f);
        private static readonly Vector3 DiluentStream = new(118f, 176f, 204f);

        private static readonly Vector3 ColNominal = new(78f, 224f, 142f);
        private static readonly Vector3 ColCyan = new(78f, 204f, 230f);
        private static readonly Vector3 ColAmber = new(244f, 182f, 68f);
        private static readonly Vector3 ColRed = new(236f, 84f, 76f);

        private static readonly Color PipEmptyCol = new(40, 54, 64, 210);
        private static readonly Color ShadowTextCol = new(4, 8, 12, 230);
        private static readonly Color FaultRed = new(236, 84, 76);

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
            _transientMsg = "";
            _transientTimer = 0f;

            _maxAttempts = Context.EffectiveSkillFactor >= 0.50f ? 3 : 2;
            _attemptsLeft = _maxAttempts;

            _lastO2Tenths = int.MinValue;
            _lastH2Tenths = int.MinValue;
            _lastCellInt = int.MinValue;
            _lastDilInt = int.MinValue;
            _lastTextFlags = -1;
            _consoleDirty = true;

            UpdateTextCaches();
        }

        public override void Update(float deltaTime, Rectangle canvasRect, Vector2 mousePos)
        {
            float dt = Math.Clamp(deltaTime, 0f, 0.1f);
            _elapsed += dt;

            _lastCanvasRect = canvasRect;
            UpdateLayout(canvasRect);

            if (_faultFlashTimer > 0f) _faultFlashTimer = MathF.Max(0f, _faultFlashTimer - dt);
            if (_shakeTimer > 0f) _shakeTimer = MathF.Max(0f, _shakeTimer - dt);
            if (_lockPressTimer > 0f) _lockPressTimer = MathF.Max(0f, _lockPressTimer - dt);
            if (_transientTimer > 0f)
            {
                _transientTimer = MathF.Max(0f, _transientTimer - dt);
                if (_transientTimer <= 0f) _transientMsg = "";
            }

            if (!_isEnding)
            {
                UpdateDialDrag(mousePos, StepDial);
                UpdateHoverState(mousePos);
            }
            else
            {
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
            float normA = (_displayCellA - CellMinA) / (CellMaxA - CellMinA);
            float normD = (_displayDiluent - DiluentMinLpm) / (DiluentMaxLpm - DiluentMinLpm);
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
            float hitR = _dialRadius + S(6f);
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
            _lastCanvasRect = canvasRect;
            if (_isEnding || button != MinigameMouseButton.Left) return;
            UpdateLayout(canvasRect);

            if (TryBeginDialDrag(mousePos, _dialCenters, _dialRadius + S(6f)))
            {
                _consoleDirty = true;
                return;
            }

            if (_recombBtn.Contains(mousePos))
            {
                _recombinerOn = !_recombinerOn;
                Context.Audio.PlaySwitchToggle();
                CheckLockAudioCue();
                _consoleDirty = true;
                return;
            }

            if (_lockBtn.Contains(mousePos))
            {
                OnConfirmShortcut();
            }
        }

        public override void OnMouseScroll(int scrollDelta, Vector2 mousePos, Rectangle canvasRect)
        {
            _lastCanvasRect = canvasRect;
            if (_isEnding || scrollDelta == 0) return;
            UpdateLayout(canvasRect);
            HandleDialScroll(scrollDelta, mousePos, _dialCenters, _dialRadius + S(6f), StepDial);
        }

        protected override void OnConfirmShortcut()
        {
            if (_isEnding) return;

            _lockPressTimer = 0.22f;
            _consoleDirty = true;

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
            _consoleDirty = true;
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
                ? Tf("rte.ui.o2_mix.o2_ok", "O2: {0:0.0}%  [OK]", o2Val)
                : Tf("rte.ui.o2_mix.o2_short", "O2: {0:0.0}%  (21.0%)", o2Val);

            _h2Text = IsH2Safe
                ? Tf("rte.ui.o2_mix.h2_short", "H2: {0:0.0}%  (< 4.0%)", h2Val)
                : Tf("rte.ui.o2_mix.h2_hazard", "H2: {0:0.0}%  [HAZARD]", h2Val);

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
            _lastCanvasRect = canvasRect;
            UpdateLayout(canvasRect);

            Vector2 shake = Vector2.Zero;
            if (_shakeTimer > 0f)
            {
                float k = _shakeTimer / 0.28f;
                shake = new Vector2(
                    MathF.Sin(_elapsed * 82f) * S(2.8f) * k,
                    MathF.Cos(_elapsed * 68f) * S(1.4f) * k);
            }
            int sxOff = (int)MathF.Round(shake.X);
            int syOff = (int)MathF.Round(shake.Y);

            bool fineMode = IsFineMode();
            bool ready = IsMixReady;

            // Cabeçalho enxuto + pips de tentativa.
            float headerScale = Math.Clamp(0.65f * Scale, 0.56f * Scale, 0.74f * Scale);
            string hint;
            Color hintCol;
            if (_transientTimer > 0f)
            {
                hint = _transientMsg;
                hintCol = FaultRed;
            }
            else if (_isEnding)
            {
                hint = _endIsSuccess
                    ? T("rte.ui.o2_mix.status_done", "MIX LOCKED [OK]")
                    : T("rte.ui.o2_mix.status_fail", "VENT FAILURE");
                hintCol = _endIsSuccess ? MinigameRenderHelpers.NominalGreen : FaultRed;
            }
            else if (ready)
            {
                hint = T("rte.ui.o2_mix.hint_ready", "MIX BALANCED  •  RELEASE READY");
                hintCol = MinigameRenderHelpers.NominalGreen;
            }
            else if (fineMode)
            {
                hint = T("rte.ui.o2_mix.hint_fine", "FINE STEP (SHIFT)  •  1 UNIT");
                hintCol = MinigameRenderHelpers.CyanTelemetry;
            }
            else
            {
                hint = T("rte.ui.o2_mix.hint", "DRAG/SCROLL DIALS  •  SHIFT: FINE");
                hintCol = MinigameRenderHelpers.TextMuted;
            }

            MinigameRenderHelpers.DrawLeftText(
                sb,
                hint,
                new Vector2(canvasRect.X + Si(6), canvasRect.Y + Si(3)),
                hintCol,
                headerScale * 0.92f);

            int pipW = Math.Max(5, Si(7));
            int pipH = Math.Max(4, Si(4));
            int pipGap = Math.Max(2, Si(3));
            for (int i = 0; i < _maxAttempts; i++)
            {
                int px = canvasRect.Right - Si(6) - (i + 1) * pipW - i * pipGap;
                int py = canvasRect.Y + Si(6);
                Color pipCol = i < _attemptsLeft
                    ? (_faultFlashTimer > 0f ? FaultRed : MinigameRenderHelpers.NominalGreen)
                    : PipEmptyCol;
                GUI.DrawRectangle(sb, new Rectangle(px, py, pipW, pipH), pipCol, true);
            }

            // Moldura do console SDF.
            Rectangle drawConsole = new Rectangle(_consoleRect.X + sxOff, _consoleRect.Y + syOff, _consoleRect.Width, _consoleRect.Height);
            Rectangle drawInner = new Rectangle(_consoleInner.X + sxOff, _consoleInner.Y + syOff, _consoleInner.Width, _consoleInner.Height);

            Color borderCol = _faultFlashTimer > 0f || (_isEnding && !_endIsSuccess)
                ? FaultRed
                : (ready || (_isEnding && _endIsSuccess)
                    ? MinigameRenderHelpers.NominalGreen
                    : MinigameRenderHelpers.BorderSteel);

            MinigameRenderHelpers.DrawPanelBox(sb, drawConsole, new Color(8, 17, 23, 255), borderCol, 1);

            if (drawInner.Width >= MinTexSize && drawInner.Height >= MinTexSize)
            {
                DrawConsoleTexture(sb, drawInner);
            }

            // Textos nítidos das barras de O2 e H2.
            float barScale = Math.Clamp(0.65f * Scale, 0.56f * Scale, 0.74f * Scale);
            DrawShadowedCenteredText(
                sb, _o2Text,
                new Vector2(_o2BarRect.Center.X + sxOff, _o2BarRect.Center.Y + syOff),
                MinigameRenderHelpers.TextPrimary, barScale);

            DrawShadowedCenteredText(
                sb, _h2Text,
                new Vector2(_h2BarRect.Center.X + sxOff, _h2BarRect.Center.Y + syOff),
                IsH2Safe ? MinigameRenderHelpers.TextPrimary : new Color(255, 224, 220),
                barScale);

            // Rótulos sob os dois dials (duas linhas se houver folga vertical; uma linha se compacto).
            float valScale = Math.Clamp(_dialRadius / 28f, 0.56f, 0.76f);
            float labelY = _dialCenters[0].Y + _dialRadius + Math.Max(10, Si(11));
            float workBottom = _recombBtn.Y - Si(4);
            bool twoLine = (workBottom - labelY) >= Si(11);

            if (twoLine)
            {
                float titleY = labelY - Si(1);
                float numY = labelY + Math.Max(9, Si(10));
                DrawShadowedCenteredText(sb, T("rte.ui.o2_mix.current", "CURRENT"), new Vector2(_dialCenters[0].X + sxOff, titleY + syOff), MinigameRenderHelpers.TextMuted, valScale * 0.85f);
                DrawShadowedCenteredText(sb, _currentValText, new Vector2(_dialCenters[0].X + sxOff, numY + syOff), MinigameRenderHelpers.CyanTelemetry, valScale);

                DrawShadowedCenteredText(sb, T("rte.ui.o2_mix.diluent", "DILUENT"), new Vector2(_dialCenters[1].X + sxOff, titleY + syOff), MinigameRenderHelpers.TextMuted, valScale * 0.85f);
                DrawShadowedCenteredText(sb, _diluentValText, new Vector2(_dialCenters[1].X + sxOff, numY + syOff), MinigameRenderHelpers.AmberAlert, valScale);
            }
            else
            {
                DrawShadowedCenteredText(sb, $"O2 {_currentValText}", new Vector2(_dialCenters[0].X + sxOff, labelY + syOff), MinigameRenderHelpers.CyanTelemetry, valScale * 0.94f);
                DrawShadowedCenteredText(sb, $"DIL {_diluentValText}", new Vector2(_dialCenters[1].X + sxOff, labelY + syOff), MinigameRenderHelpers.AmberAlert, valScale * 0.94f);
            }

            // Textos dos botões inferiores (recombinador e liberação).
            float btnScale = Math.Clamp(_recombBtn.Height / 34f, 0.56f, 0.72f);
            string recombLabel = _recombTextRect.Width >= Si(76)
                ? T("rte.ui.o2_mix.recomb_short", "H2 RECOMB")
                : T("rte.ui.o2_mix.recomb_tiny", "RECOMB");
            Color recombCol = _recombinerOn
                ? MinigameRenderHelpers.NominalGreen
                : (!IsH2Safe ? new Color(255, 212, 200) : MinigameRenderHelpers.TextPrimary);

            DrawShadowedCenteredText(
                sb, recombLabel,
                new Vector2(_recombTextRect.Center.X + sxOff, _recombTextRect.Center.Y + syOff),
                recombCol, btnScale);

            string lockLabel = ready
                ? T("rte.ui.o2_mix.release_ok", "RELEASE [OK]")
                : T("rte.ui.o2_mix.release", "RELEASE MIX");
            Color lockCol = ready
                ? MinigameRenderHelpers.NominalGreen
                : MinigameRenderHelpers.TextMuted;

            DrawShadowedCenteredText(
                sb, lockLabel,
                new Vector2(_lockBtn.Center.X + sxOff, _lockBtn.Center.Y + syOff),
                lockCol, btnScale);
        }

        private static void DrawShadowedCenteredText(SpriteBatch sb, string text, Vector2 center, Color color, float scale)
        {
            Vector2 snapped = new Vector2((int)MathF.Round(center.X), (int)MathF.Round(center.Y));
            DrawCrispCenteredText(sb, text, snapped + new Vector2(1f, 1f), ShadowTextCol, scale);
            DrawCrispCenteredText(sb, text, snapped, color, scale);
        }

        private void DrawConsoleTexture(SpriteBatch sb, Rectangle destRect)
        {
            GraphicsDevice gd = sb.GraphicsDevice;
            if (gd == null || gd.IsDisposed) return;

            int texW = Math.Clamp(_consoleInner.Width, MinTexSize, MaxTexWidth);
            int texH = Math.Clamp(_consoleInner.Height, MinTexSize, MaxTexHeight);

            bool recreated = EnsureConsoleTextures(gd, texW, texH);

            int flags = (IsO2Ok ? 1 : 0)
                | (IsH2Safe ? 2 : 0)
                | (_recombinerOn ? 4 : 0)
                | (ActiveDialIndex + 2) << 3
                | (_hoveredDial + 2) << 6
                | (_hoverRecomb ? 512 : 0)
                | (_hoverLock ? 1024 : 0)
                | (_faultFlashTimer > 0f ? 2048 : 0)
                | (_lockPressTimer > 0f ? 4096 : 0)
                | (_isEnding ? 8192 : 0);

            bool needsRedraw = recreated
                || _consoleDirty
                || flags != _lastRenderFlags
                || MathF.Abs(_displayO2 - _lastRenderO2) > 0.03f
                || MathF.Abs(_displayH2 - _lastRenderH2) > 0.02f
                || MathF.Abs(_displayCellA - _lastRenderCellA) > 0.05f
                || MathF.Abs(_displayDiluent - _lastRenderDil) > 0.05f
                || MathF.Abs(_recombVisual - _lastRenderRecomb) > 0.005f
                || MathF.Abs(_elapsed - _lastRenderAnimTime) >= 0.016f;

            if (needsRedraw)
            {
                _consoleBufIndex ^= 1;
                RasterizeConsoleFrame(texW, texH);
                _consoleTextures[_consoleBufIndex].SetData(_consolePixels);

                _consoleDirty = false;
                _lastRenderFlags = flags;
                _lastRenderO2 = _displayO2;
                _lastRenderH2 = _displayH2;
                _lastRenderCellA = _displayCellA;
                _lastRenderDil = _displayDiluent;
                _lastRenderRecomb = _recombVisual;
                _lastRenderAnimTime = _elapsed;
            }

            sb.Draw(_consoleTextures[_consoleBufIndex], destRect, Color.White);
        }

        private static bool EnsureConsoleTextures(GraphicsDevice gd, int texW, int texH)
        {
            if (_consoleDevice == gd
                && _consoleTexW == texW
                && _consoleTexH == texH
                && _consoleTextures[0] != null && !_consoleTextures[0].IsDisposed
                && _consoleTextures[1] != null && !_consoleTextures[1].IsDisposed)
            {
                return false;
            }

            if (_consoleTextures[0] != null && !_consoleTextures[0].IsDisposed) _consoleTextures[0].Dispose();
            if (_consoleTextures[1] != null && !_consoleTextures[1].IsDisposed) _consoleTextures[1].Dispose();

            _consoleDevice = gd;
            _consoleTexW = texW;
            _consoleTexH = texH;
            _consoleTextures[0] = new Texture2D(gd, texW, texH, false, SurfaceFormat.Color);
            _consoleTextures[1] = new Texture2D(gd, texW, texH, false, SurfaceFormat.Color);
            _consolePixels = new Color[texW * texH];
            _consoleBufIndex = 0;
            return true;
        }

        private void RasterizeConsoleFrame(int w, int h)
        {
            float sx = w / MathF.Max(1f, _consoleInner.Width);
            float sy = h / MathF.Max(1f, _consoleInner.Height);
            float sAvg = 0.5f * (sx + sy);

            float cx = w * 0.5f;
            float cy = h * 0.48f;
            float maxCorner = MathF.Sqrt(cx * cx + cy * cy);

            // Barras de gás em espaço de textura.
            float o2L = (_o2BarRect.Left - _consoleInner.Left) * sx;
            float o2R = (_o2BarRect.Right - _consoleInner.Left) * sx;
            float o2T = (_o2BarRect.Top - _consoleInner.Top) * sy;
            float o2B = (_o2BarRect.Bottom - _consoleInner.Top) * sy;
            float o2W = MathF.Max(1f, o2R - o2L);
            float o2MidY = 0.5f * (o2T + o2B);
            float o2HH = 0.5f * (o2B - o2T);

            float h2L = (_h2BarRect.Left - _consoleInner.Left) * sx;
            float h2R = (_h2BarRect.Right - _consoleInner.Left) * sx;
            float h2T = (_h2BarRect.Top - _consoleInner.Top) * sy;
            float h2B = (_h2BarRect.Bottom - _consoleInner.Top) * sy;
            float h2W = MathF.Max(1f, h2R - h2L);
            float h2MidY = 0.5f * (h2T + h2B);
            float h2HH = 0.5f * (h2B - h2T);

            float o2Tol = O2Tolerance;
            float o2Span = O2GaugeMax - O2GaugeMin;
            float o2ValNorm = Math.Clamp((_displayO2 - O2GaugeMin) / o2Span, 0f, 1f);
            float o2TargetNorm = (TargetO2Pct - O2GaugeMin) / o2Span;
            float o2WinMin = (TargetO2Pct - o2Tol - O2GaugeMin) / o2Span;
            float o2WinMax = (TargetO2Pct + o2Tol - O2GaugeMin) / o2Span;
            float h2ValNorm = Math.Clamp(_displayH2 / H2GaugeMax, 0f, 1f);
            float h2LimNorm = H2LimitPct / H2GaugeMax;

            bool o2Ok = IsO2Ok;
            bool h2Safe = IsH2Safe;
            bool ready = o2Ok && h2Safe;

            Vector3 o2Col = o2Ok ? ColNominal : (_displayO2 < TargetO2Pct - o2Tol ? ColCyan : ColAmber);
            Vector3 h2Col = h2Safe ? (ready ? ColNominal : ColCyan) : ColRed;

            // Diais, câmara e dutos.
            Vector2 d0C = ToTex(_dialCenters[0], sx, sy);
            Vector2 d1C = ToTex(_dialCenters[1], sx, sy);
            Vector2 chC = ToTex(_chamberCenter, sx, sy);
            float dialR = _dialRadius * sAvg;
            float sweepR = dialR + 3.2f * sAvg;
            float chR = _chamberRadius * sAvg;

            float normA = Math.Clamp((_displayCellA - CellMinA) / (CellMaxA - CellMinA), 0f, 1f);
            float normD = Math.Clamp((_displayDiluent - DiluentMinLpm) / (DiluentMaxLpm - DiluentMinLpm), 0f, 1f);
            float cwA = MathHelper.PiOver4 + normA * (1.5f * MathF.PI);
            float cwD = MathHelper.PiOver4 + normD * (1.5f * MathF.PI);
            Vector2 needleA = new Vector2(-MathF.Sin(cwA), MathF.Cos(cwA));
            Vector2 needleD = new Vector2(-MathF.Sin(cwD), MathF.Cos(cwD));

            float pipeHalfH = Math.Clamp(2.8f * sAvg, 2.2f, 4.4f);
            float pipeLStart = d0C.X + sweepR + 1.5f * sAvg;
            float pipeLEnd = chC.X - chR + 1.5f * sAvg;
            float pipeRStart = chC.X + chR - 1.5f * sAvg;
            float pipeREnd = d1C.X - sweepR - 1.5f * sAvg;
            float pipeLSpan = MathF.Max(1f, pipeLEnd - pipeLStart);
            float pipeRSpan = MathF.Max(1f, pipeREnd - pipeRStart);

            // Botões inferiores em espaço de textura.
            float rbL = (_recombBtn.Left - _consoleInner.Left) * sx;
            float rbR = (_recombBtn.Right - _consoleInner.Left) * sx;
            float rbT = (_recombBtn.Top - _consoleInner.Top) * sy;
            float rbB = (_recombBtn.Bottom - _consoleInner.Top) * sy;
            float rbW = MathF.Max(1f, rbR - rbL);
            float rbH = MathF.Max(1f, rbB - rbT);
            float rbMidX = 0.5f * (rbL + rbR);
            float rbMidY = 0.5f * (rbT + rbB);

            float pillL = (_recombPillRect.Left - _consoleInner.Left) * sx;
            float pillR = (_recombPillRect.Right - _consoleInner.Left) * sx;
            float pillT = (_recombPillRect.Top - _consoleInner.Top) * sy;
            float pillB = (_recombPillRect.Bottom - _consoleInner.Top) * sy;
            float pillW = MathF.Max(1f, pillR - pillL);
            float pillHH = 0.5f * (pillB - pillT);
            float pillMidY = 0.5f * (pillT + pillB);
            float knobTravel = MathF.Max(0f, pillW - pillHH * 2f);
            float knobX = pillL + pillHH + knobTravel * _recombVisual;

            float lbL = (_lockBtn.Left - _consoleInner.Left) * sx;
            float lbR = (_lockBtn.Right - _consoleInner.Left) * sx;
            float lbT = (_lockBtn.Top - _consoleInner.Top) * sy;
            float lbB = (_lockBtn.Bottom - _consoleInner.Top) * sy;
            float lbW = MathF.Max(1f, lbR - lbL);
            float lbH = MathF.Max(1f, lbB - lbT);
            float lbMidX = 0.5f * (lbL + lbR);
            float lbMidY = 0.5f * (lbT + lbB);

            // Duto do recombinador: desce da base da câmara até o topo do botão esquerdo.
            float scTopY = chC.Y + chR - 1.5f * sAvg;
            float scBotY = rbT + 1.0f * sAvg;
            float scXEnd = MathF.Min(chC.X, rbMidX + rbW * 0.14f);
            float scMidY = scTopY + (scBotY - scTopY) * 0.52f;
            float scLen1 = MathF.Max(0f, scMidY - scTopY);
            float scLen2 = MathF.Max(0f, chC.X - scXEnd);
            float scLen3 = MathF.Max(0f, scBotY - scMidY);
            float scTotalLen = MathF.Max(1f, scLen1 + scLen2 + scLen3);
            float scHalfW = Math.Clamp(2.2f * sAvg, 1.8f, 3.6f);

            float pulseSlow = 0.55f + 0.45f * MathF.Sin(_elapsed * 6.0f);
            float pulseFast = 0.50f + 0.50f * MathF.Sin(_elapsed * 10.0f);
            float hazardTint = !h2Safe ? (0.45f + 0.55f * pulseFast) : 0f;

            for (int py = 0; py < h; py++)
            {
                float y = py + 0.5f;
                int rowOffset = py * w;

                for (int px = 0; px < w; px++)
                {
                    float x = px + 0.5f;
                    float dxC = x - cx;
                    float dyC = y - cy;
                    float vig = Math.Clamp(MathF.Sqrt(dxC * dxC + dyC * dyC) / maxCorner, 0f, 1f);

                    // 1. Fundo limpo com vinheta radial suave (zero scanlines / zero textura ruidosa).
                    float r = MathHelper.Lerp(PanelCenter.X, PanelEdge.X, vig);
                    float g = MathHelper.Lerp(PanelCenter.Y, PanelEdge.Y, vig);
                    float b = MathHelper.Lerp(PanelCenter.Z, PanelEdge.Z, vig);

                    // 2. Barra de O2 (alvo 21.0% ± tol).
                    if (y >= o2T - 3.5f * sAvg && y <= o2B + 2.0f && x >= o2L - 2.0f && x <= o2R + 2.0f)
                    {
                        DrawO2BarPixel(ref r, ref g, ref b, x, y, o2L, o2W, o2T, o2MidY, o2HH, o2ValNorm, o2TargetNorm, o2WinMin, o2WinMax, o2Col, o2Ok, sAvg);
                    }

                    // 3. Barra de H2 (limite seguro < 4.0%).
                    if (y >= h2T - 2.0f && y <= h2B + 2.0f && x >= h2L - 2.0f && x <= h2R + 2.0f)
                    {
                        DrawH2BarPixel(ref r, ref g, ref b, x, y, h2L, h2W, h2MidY, h2HH, h2ValNorm, h2LimNorm, h2Col, h2Safe, pulseFast, sAvg);
                    }

                    // 4. Dutos horizontais (O2 à esquerda -> câmara <- diluente à direita).
                    if (MathF.Abs(y - chC.Y) <= pipeHalfH + 1.6f)
                    {
                        if (x >= pipeLStart - 1f && x <= pipeLEnd + 1f)
                        {
                            float dyP = MathF.Abs(y - chC.Y);
                            DrawPipePixel(ref r, ref g, ref b, dyP, pipeHalfH, (x - pipeLStart) / pipeLSpan, _o2FlowPhase, ColCyan, 0.25f + 0.70f * normA, sAvg);
                        }
                        else if (x >= pipeRStart - 1f && x <= pipeREnd + 1f)
                        {
                            float dyP = MathF.Abs(y - chC.Y);
                            DrawPipePixel(ref r, ref g, ref b, dyP, pipeHalfH, (pipeREnd - x) / pipeRSpan, _dilFlowPhase, DiluentStream, 0.25f + 0.65f * normD, sAvg);
                        }
                    }

                    // 5. Duto vertical do recombinador catalítico (câmara -> botão esquerdo).
                    if (y >= scTopY - 2f && y <= scBotY + 2f && x >= scXEnd - scHalfW - 2f && x <= chC.X + scHalfW + 2f)
                    {
                        float d1 = DistToSegment(x, y, chC.X, scTopY, chC.X, scMidY);
                        float d2 = DistToSegment(x, y, chC.X, scMidY, scXEnd, scMidY);
                        float d3 = DistToSegment(x, y, scXEnd, scMidY, scXEnd, scBotY);
                        float dSc = MathF.Min(d1, MathF.Min(d2, d3));
                        if (dSc <= scHalfW + 1.4f)
                        {
                            float sParam;
                            if (d1 <= d2 && d1 <= d3) sParam = MathF.Max(0f, y - scTopY);
                            else if (d2 <= d3) sParam = scLen1 + Math.Clamp(chC.X - x, 0f, scLen2);
                            else sParam = scLen1 + scLen2 + MathF.Max(0f, y - scMidY);

                            DrawPipePixel(
                                ref r, ref g, ref b, dSc, scHalfW,
                                sParam / scTotalLen, _scrubPhase,
                                Vector3.Lerp(PipeIdle, ColNominal, _recombVisual),
                                _recombVisual * 0.92f, sAvg);
                        }
                    }

                    // 6. Câmara central de mistura + ícone SDF de status.
                    float chdx = x - chC.X;
                    float chdy = y - chC.Y;
                    if (MathF.Abs(chdx) <= chR + 5f * sAvg && MathF.Abs(chdy) <= chR + 5f * sAvg)
                    {
                        DrawChamberPixel(ref r, ref g, ref b, chdx, chdy, chR, o2Ok, h2Safe, ready, pulseSlow, pulseFast, sAvg);
                    }

                    // 7. Diais rotativos esculpidos.
                    float d0dx = x - d0C.X;
                    float d0dy = y - d0C.Y;
                    if (MathF.Abs(d0dx) <= sweepR + 5f * sAvg && MathF.Abs(d0dy) <= sweepR + 5f * sAvg)
                    {
                        DrawDialPixel(ref r, ref g, ref b, d0dx, d0dy, dialR, sweepR, normA, needleA, ColCyan, ActiveDialIndex == 0, _hoveredDial == 0, sAvg);
                    }

                    float d1dx = x - d1C.X;
                    float d1dy = y - d1C.Y;
                    if (MathF.Abs(d1dx) <= sweepR + 5f * sAvg && MathF.Abs(d1dy) <= sweepR + 5f * sAvg)
                    {
                        DrawDialPixel(ref r, ref g, ref b, d1dx, d1dy, dialR, sweepR, normD, needleD, ColAmber, ActiveDialIndex == 1, _hoveredDial == 1, sAvg);
                    }

                    // 8. Botão toggle do H2 Recombiner (com chave pill deslizante em SDF).
                    if (y >= rbT - 2f && y <= rbB + 2f && x >= rbL - 2f && x <= rbR + 2f)
                    {
                        float bd = BoxSdf(x - rbMidX, y - rbMidY, rbW * 0.5f, rbH * 0.5f, 3.5f * sAvg);
                        float inCov = Smooth(0.6f, -0.6f, bd);
                        if (inCov > 0f)
                        {
                            Vector3 fillBase = _recombinerOn
                                ? new Vector3(16f, 44f, 34f)
                                : (!h2Safe ? Vector3.Lerp(new Vector3(38f, 18f, 20f), new Vector3(62f, 22f, 22f), hazardTint * 0.6f) : new Vector3(18f, 26f, 34f));
                            if (_hoverRecomb) fillBase += new Vector3(8f, 10f, 12f);
                            BlendPixel(ref r, ref g, ref b, fillBase.X, fillBase.Y, fillBase.Z, inCov);

                            // Trilho e pino da chave pill deslizante.
                            float pillD = BoxSdf(x - 0.5f * (pillL + pillR), y - pillMidY, pillW * 0.5f, pillHH, pillHH);
                            float pIn = Smooth(0.55f, -0.55f, pillD);
                            if (pIn > 0f)
                            {
                                Vector3 trCol = Vector3.Lerp(new Vector3(42f, 22f, 24f), new Vector3(26f, 92f, 58f), _recombVisual);
                                BlendPixel(ref r, ref g, ref b, trCol.X, trCol.Y, trCol.Z, pIn);
                            }
                            float pBorder = Smooth(0.85f, 0.2f, MathF.Abs(pillD));
                            Vector3 pBCol = Vector3.Lerp(ColRed * 0.8f, ColNominal, _recombVisual);
                            BlendPixel(ref r, ref g, ref b, pBCol.X, pBCol.Y, pBCol.Z, pBorder * 0.85f);

                            float knobR = MathF.Max(2f, pillHH - 1.8f * sAvg);
                            float kd = MathF.Sqrt((x - knobX) * (x - knobX) + (y - pillMidY) * (y - pillMidY));
                            if (kd <= knobR + 1.0f)
                            {
                                Vector3 kCol = Vector3.Lerp(ColRed, ColNominal, _recombVisual);
                                BlendPixel(ref r, ref g, ref b, MathF.Min(255f, kCol.X + 26f), MathF.Min(255f, kCol.Y + 26f), MathF.Min(255f, kCol.Z + 22f), Smooth(knobR + 0.5f, knobR - 0.5f, kd));
                            }
                        }
                        Vector3 bCol = _recombinerOn
                            ? ColNominal
                            : (!h2Safe ? ColRed : (_hoverRecomb ? ColCyan : SteelEdge));
                        float bAlpha = !_recombinerOn && !h2Safe ? (0.55f + 0.45f * pulseFast) : 0.90f;
                        BlendPixel(ref r, ref g, ref b, bCol.X, bCol.Y, bCol.Z, Smooth(1.05f, 0.25f, MathF.Abs(bd)) * bAlpha);
                    }

                    // 9. Botão industrial RELEASE MIX.
                    if (y >= lbT - 2f && y <= lbB + 2f && x >= lbL - 2f && x <= lbR + 2f)
                    {
                        float bd = BoxSdf(x - lbMidX, y - lbMidY, lbW * 0.5f, lbH * 0.5f, 3.5f * sAvg);
                        float inCov = Smooth(0.6f, -0.6f, bd);
                        if (inCov > 0f)
                        {
                            Vector3 fill = ready
                                ? Vector3.Lerp(new Vector3(16f, 48f, 35f), new Vector3(24f, 68f, 48f), pulseSlow * 0.65f)
                                : new Vector3(16f, 24f, 30f);
                            if (_hoverLock) fill += new Vector3(9f, 11f, 13f);
                            if (_lockPressTimer > 0f) fill += ready ? new Vector3(18f, 30f, 20f) : new Vector3(28f, 8f, 8f);
                            BlendPixel(ref r, ref g, ref b, fill.X, fill.Y, fill.Z, inCov);
                        }
                        Vector3 bCol = ready ? ColNominal : (_hoverLock ? ColAmber : SteelEdge);
                        float bAlpha = ready ? (0.65f + 0.35f * pulseSlow) : 0.85f;
                        BlendPixel(ref r, ref g, ref b, bCol.X, bCol.Y, bCol.Z, Smooth(1.15f, 0.25f, MathF.Abs(bd)) * bAlpha);
                    }

                    // Flash global sutil em falha.
                    if (_faultFlashTimer > 0f)
                    {
                        BlendPixel(ref r, ref g, ref b, ColRed.X, ColRed.Y, ColRed.Z, (_faultFlashTimer / 0.60f) * 0.14f);
                    }

                    _consolePixels[rowOffset + px] = new Color(
                        (byte)Math.Clamp(r, 0f, 255f),
                        (byte)Math.Clamp(g, 0f, 255f),
                        (byte)Math.Clamp(b, 0f, 255f),
                        (byte)255);
                }
            }
        }

        private static void DrawO2BarPixel(
            ref float r, ref float g, ref float b,
            float x, float y,
            float barL, float barW, float barTop, float barMidY, float barHH,
            float valNorm, float targetNorm, float winMin, float winMax,
            Vector3 fillCol, bool isOk, float sAvg)
        {
            float bd = BoxSdf(x - (barL + barW * 0.5f), y - barMidY, barW * 0.5f, barHH, barHH * 0.35f);
            float inCov = Smooth(0.6f, -0.6f, bd);
            if (inCov > 0f)
            {
                float tn = (x - barL) / barW;
                bool inZone = tn >= winMin && tn <= winMax;
                Vector3 bg = inZone ? new Vector3(18f, 54f, 38f) : RecessBg;
                BlendPixel(ref r, ref g, ref b, bg.X, bg.Y, bg.Z, inCov * 0.96f);

                if (tn <= valNorm && valNorm > 0.004f)
                {
                    float sheen = Smooth(0.05f, 0f, valNorm - tn) * 0.25f;
                    BlendPixel(
                        ref r, ref g, ref b,
                        MathF.Min(255f, fillCol.X + sheen * 85f),
                        MathF.Min(255f, fillCol.Y + sheen * 85f),
                        MathF.Min(255f, fillCol.Z + sheen * 85f),
                        inCov * 0.80f);
                }

                // Bordas da janela alvo e agulha atual.
                float dWin = MathF.Min(MathF.Abs(x - (barL + barW * winMin)), MathF.Abs(x - (barL + barW * winMax)));
                if (dWin < 1.15f * sAvg)
                {
                    BlendPixel(ref r, ref g, ref b, ColNominal.X, ColNominal.Y, ColNominal.Z, Smooth(1.05f * sAvg, 0.2f, dWin) * inCov);
                }

                float dNeedle = MathF.Abs(x - (barL + barW * valNorm));
                if (dNeedle < 1.6f * sAvg)
                {
                    BlendPixel(ref r, ref g, ref b, 240f, 250f, 255f, Smooth(1.25f * sAvg, 0.35f * sAvg, dNeedle) * inCov);
                }
            }

            Vector3 bCol = isOk ? ColNominal : SteelEdge;
            BlendPixel(ref r, ref g, ref b, bCol.X, bCol.Y, bCol.Z, Smooth(1.0f, 0.25f, MathF.Abs(bd)) * 0.90f);

            // Triângulo marcador no topo apontando exatamente para 21.0%.
            float tx = x - (barL + barW * targetNorm);
            float ty = (barTop - y) / (3.1f * sAvg); // 0 na base da borda, 1 no topo do marcador
            if (ty >= -0.15f && ty <= 1.1f && MathF.Abs(tx) <= 3.6f * sAvg)
            {
                float maxHW = MathF.Max(0f, ty) * (2.8f * sAvg);
                float cov = Smooth(maxHW + 0.5f, maxHW - 0.5f, MathF.Abs(tx))
                          * Smooth(-0.08f, 0.1f, ty)
                          * Smooth(1.06f, 0.88f, ty);
                BlendPixel(ref r, ref g, ref b, ColNominal.X, ColNominal.Y, ColNominal.Z, cov);
            }
        }

        private static void DrawH2BarPixel(
            ref float r, ref float g, ref float b,
            float x, float y,
            float barL, float barW, float barMidY, float barHH,
            float valNorm, float limNorm,
            Vector3 fillCol, bool isSafe, float pulseFast, float sAvg)
        {
            float bd = BoxSdf(x - (barL + barW * 0.5f), y - barMidY, barW * 0.5f, barHH, barHH * 0.35f);
            float inCov = Smooth(0.6f, -0.6f, bd);
            if (inCov > 0f)
            {
                float tn = (x - barL) / barW;
                Vector3 bg = tn >= limNorm ? new Vector3(44f, 17f, 20f) : RecessBg;
                BlendPixel(ref r, ref g, ref b, bg.X, bg.Y, bg.Z, inCov * 0.96f);

                if (tn <= valNorm && valNorm > 0.004f)
                {
                    float alpha = isSafe ? 0.78f : (0.68f + 0.28f * pulseFast);
                    BlendPixel(ref r, ref g, ref b, fillCol.X, fillCol.Y, fillCol.Z, inCov * alpha);
                }

                float dLim = MathF.Abs(x - (barL + barW * limNorm));
                if (dLim < 1.25f * sAvg)
                {
                    BlendPixel(ref r, ref g, ref b, ColRed.X, ColRed.Y, ColRed.Z, Smooth(1.1f * sAvg, 0.25f, dLim) * inCov);
                }

                float dNeedle = MathF.Abs(x - (barL + barW * valNorm));
                if (dNeedle < 1.5f * sAvg)
                {
                    BlendPixel(ref r, ref g, ref b, 240f, 250f, 255f, Smooth(1.2f * sAvg, 0.3f * sAvg, dNeedle) * inCov);
                }
            }

            Vector3 bCol = isSafe ? SteelEdge : ColRed;
            float bAlpha = isSafe ? 0.90f : (0.58f + 0.42f * pulseFast);
            BlendPixel(ref r, ref g, ref b, bCol.X, bCol.Y, bCol.Z, Smooth(1.0f, 0.25f, MathF.Abs(bd)) * bAlpha);
        }

        private static void DrawPipePixel(
            ref float r, ref float g, ref float b,
            float distCenter, float halfWidth, float normPos, float phase,
            Vector3 flowCol, float flowIntensity, float sAvg)
        {
            // Parede externa metálica escura.
            float outerCov = Smooth(halfWidth + 0.65f, halfWidth - 0.35f, distCenter);
            BlendPixel(ref r, ref g, ref b, PipeIdle.X, PipeIdle.Y, PipeIdle.Z, outerCov * 0.92f);

            // Canal interno.
            float innerW = MathF.Max(0.8f, halfWidth - 1.0f * sAvg);
            float innerCov = Smooth(innerW + 0.45f, innerW - 0.35f, distCenter);
            if (innerCov > 0f)
            {
                BlendPixel(ref r, ref g, ref b, RecessBg.X, RecessBg.Y, RecessBg.Z, innerCov * 0.90f);
                if (flowIntensity > 0.02f)
                {
                    const float spacing = 0.50f;
                    float u = ((normPos - phase) % spacing + spacing) % spacing;
                    float d = MathF.Min(u, spacing - u);
                    float pulse = MathF.Exp(-d * d * 120f);
                    float strength = innerCov * flowIntensity * (0.28f + 0.72f * pulse);
                    BlendPixel(ref r, ref g, ref b, flowCol.X, flowCol.Y, flowCol.Z, strength);
                }
            }
        }

        private void DrawChamberPixel(
            ref float r, ref float g, ref float b,
            float dx, float dy, float chR,
            bool o2Ok, bool h2Safe, bool ready,
            float pulseSlow, float pulseFast, float sAvg)
        {
            float dist = MathF.Sqrt(dx * dx + dy * dy);
            Vector3 accent = ready ? ColNominal : (!h2Safe ? ColRed : (_displayO2 < TargetO2Pct ? ColCyan : ColAmber));

            // Halo externo discreto.
            if (dist > chR - 1f && dist < chR + 4.8f * sAvg)
            {
                float haloA = ready ? (0.18f + 0.14f * pulseSlow) : (!h2Safe ? 0.24f * pulseFast : 0.10f);
                BlendPixel(ref r, ref g, ref b, accent.X, accent.Y, accent.Z, MathF.Exp(-(dist - chR) * (0.7f / sAvg)) * haloA);
            }

            // Vidro escuro interno com tintura sutil do estado da mistura.
            float inCov = Smooth(chR + 0.55f, chR - 0.55f, dist);
            if (inCov > 0f)
            {
                float sheen = Math.Clamp((-dx - dy) / (chR * 2.4f) + 0.5f, 0f, 1f);
                Vector3 glass = Vector3.Lerp(RecessBg, accent * 0.28f, ready ? 0.55f : (!h2Safe ? 0.50f : 0.28f));
                glass += new Vector3(12f, 16f, 20f) * (sheen * 0.45f);
                BlendPixel(ref r, ref g, ref b, glass.X, glass.Y, glass.Z, inCov * 0.96f);

                // Ícone SDF central minimalista e imediato.
                float ir = chR * 0.56f;
                if (ready)
                {
                    // Checkmark verde.
                    float d1 = DistToSegment(dx, dy, -0.68f * ir, 0.06f * ir, -0.14f * ir, 0.62f * ir);
                    float d2 = DistToSegment(dx, dy, -0.14f * ir, 0.62f * ir, 0.72f * ir, -0.52f * ir);
                    BlendPixel(ref r, ref g, ref b, ColNominal.X, ColNominal.Y, ColNominal.Z, Smooth(1.85f * sAvg, 0.45f * sAvg, MathF.Min(d1, d2)));
                }
                else if (!h2Safe)
                {
                    // Exclamação vermelha de perigo H2.
                    float dStem = DistToSegment(dx, dy, 0f, -0.62f * ir, 0f, 0.16f * ir);
                    float dDot = MathF.Sqrt(dx * dx + (dy - 0.56f * ir) * (dy - 0.56f * ir));
                    float dIcon = MathF.Min(dStem, dDot - 0.2f * sAvg);
                    BlendPixel(ref r, ref g, ref b, ColRed.X, ColRed.Y, ColRed.Z, Smooth(1.75f * sAvg, 0.45f * sAvg, dIcon) * (0.65f + 0.35f * pulseFast));
                }
                else if (_displayO2 < TargetO2Pct - O2Tolerance)
                {
                    // Seta para cima em ciano (aumentar O2).
                    float d1 = DistToSegment(dx, dy, -0.55f * ir, 0.22f * ir, 0f, -0.42f * ir);
                    float d2 = DistToSegment(dx, dy, 0f, -0.42f * ir, 0.55f * ir, 0.22f * ir);
                    BlendPixel(ref r, ref g, ref b, ColCyan.X, ColCyan.Y, ColCyan.Z, Smooth(1.65f * sAvg, 0.40f * sAvg, MathF.Min(d1, d2)));
                }
                else
                {
                    // Seta para baixo em âmbar (reduzir O2 / diluir mais).
                    float d1 = DistToSegment(dx, dy, -0.55f * ir, -0.22f * ir, 0f, 0.42f * ir);
                    float d2 = DistToSegment(dx, dy, 0f, 0.42f * ir, 0.55f * ir, -0.22f * ir);
                    BlendPixel(ref r, ref g, ref b, ColAmber.X, ColAmber.Y, ColAmber.Z, Smooth(1.65f * sAvg, 0.40f * sAvg, MathF.Min(d1, d2)));
                }
            }

            // Borda circular metálica.
            float rimCov = Smooth(1.25f * sAvg, 0.25f, MathF.Abs(dist - chR));
            float rimAlpha = !h2Safe ? (0.62f + 0.38f * pulseFast) : 0.92f;
            BlendPixel(ref r, ref g, ref b, accent.X, accent.Y, accent.Z, rimCov * rimAlpha);
        }

        private static void DrawDialPixel(
            ref float r, ref float g, ref float b,
            float dx, float dy,
            float dialR, float sweepR,
            float norm, Vector2 needleDir,
            Vector3 accent, bool isActive, bool isHovered, float sAvg)
        {
            float dist = MathF.Sqrt(dx * dx + dy * dy);

            // Arco externo de varredura de 270° (de 7h30 horário até 4h30).
            float arcD = MathF.Abs(dist - sweepR);
            if (arcD <= 2.2f * sAvg)
            {
                float cw = MathF.Atan2(-dx, dy);
                if (cw < 0f) cw += MathHelper.TwoPi;
                if (cw >= MathHelper.PiOver4 && cw <= 7f * MathHelper.PiOver4)
                {
                    float tSweep = (cw - MathHelper.PiOver4) / (1.5f * MathF.PI);
                    float arcCov = Smooth(1.55f * sAvg, 0.40f * sAvg, arcD);
                    if (tSweep <= norm)
                    {
                        BlendPixel(ref r, ref g, ref b, accent.X, accent.Y, accent.Z, arcCov * (isActive ? 1f : 0.88f));
                    }
                    else
                    {
                        BlendPixel(ref r, ref g, ref b, 34f, 48f, 58f, arcCov * 0.72f);
                    }
                }
            }

            // Sombra sutil sob o knob.
            float shD = MathF.Sqrt((dx - 1.2f * sAvg) * (dx - 1.2f * sAvg) + (dy - 1.8f * sAvg) * (dy - 1.8f * sAvg));
            if (shD < dialR + 2.8f * sAvg)
            {
                float sh = Smooth(dialR + 2.6f * sAvg, dialR - 1.0f * sAvg, shD) * 0.42f;
                r *= 1f - sh;
                g *= 1f - sh;
                b *= 1f - sh;
            }

            // Corpo do knob rotativo com gradiente suave.
            float knobCov = Smooth(dialR + 0.55f, dialR - 0.55f, dist);
            if (knobCov > 0f)
            {
                float grad = Math.Clamp((dx + dy) / (dialR * 2.3f) + 0.5f, 0f, 1f);
                float kr = MathHelper.Lerp(KnobTop.X, KnobBot.X, grad);
                float kg = MathHelper.Lerp(KnobTop.Y, KnobBot.Y, grad);
                float kb = MathHelper.Lerp(KnobTop.Z, KnobBot.Z, grad);
                if (isHovered || isActive)
                {
                    kr += 7f; kg += 9f; kb += 11f;
                }

                // Tampa interna levemente rebaixada.
                float capR = dialR * 0.74f;
                if (dist < capR + 0.8f)
                {
                    float rimC = Smooth(0.8f, 0.2f, MathF.Abs(dist - capR));
                    BlendPixel(ref kr, ref kg, ref kb, 12f, 17f, 22f, rimC * 0.6f);
                }

                // Ponteiro luminoso limpo do centro até a borda.
                float nEndX = needleDir.X * (dialR * 0.84f);
                float nEndY = needleDir.Y * (dialR * 0.84f);
                float nStartX = needleDir.X * (dialR * 0.22f);
                float nStartY = needleDir.Y * (dialR * 0.22f);
                float nd = DistToSegment(dx, dy, nStartX, nStartY, nEndX, nEndY);
                if (nd < 2.2f * sAvg)
                {
                    BlendPixel(ref kr, ref kg, ref kb, accent.X, accent.Y, accent.Z, Smooth(1.55f * sAvg, 0.40f * sAvg, nd));
                }

                // Parafuso central minimalista.
                float hubR = MathF.Max(1.6f, dialR * 0.14f);
                if (dist < hubR + 0.8f)
                {
                    BlendPixel(ref kr, ref kg, ref kb, 18f, 24f, 30f, Smooth(hubR + 0.5f, hubR - 0.5f, dist));
                }

                BlendPixel(ref r, ref g, ref b, kr, kg, kb, knobCov);
            }

            // Borda externa do knob (destaca ao passar o mouse ou arrastar).
            float rimCov = Smooth(1.05f * sAvg, 0.22f, MathF.Abs(dist - dialR));
            Vector3 rimCol = isActive ? accent : (isHovered ? Vector3.Lerp(SteelEdge, accent, 0.55f) : SteelEdge);
            BlendPixel(ref r, ref g, ref b, rimCol.X, rimCol.Y, rimCol.Z, rimCov * (isActive ? 1f : 0.85f));
        }

        private Vector2 ToTex(Vector2 screenPt, float sx, float sy)
            => new Vector2((screenPt.X - _consoleInner.X) * sx, (screenPt.Y - _consoleInner.Y) * sy);

        private static float BoxSdf(float px, float py, float hx, float hy, float r)
        {
            float qx = MathF.Abs(px) - hx + r;
            float qy = MathF.Abs(py) - hy + r;
            return MathF.Sqrt(MathF.Max(qx, 0f) * MathF.Max(qx, 0f) + MathF.Max(qy, 0f) * MathF.Max(qy, 0f))
                 + MathF.Min(MathF.Max(qx, qy), 0f) - r;
        }

        private static void BlendPixel(ref float r, ref float g, ref float b, float tr, float tg, float tb, float alpha)
        {
            if (alpha <= 0f) return;
            if (alpha >= 1f)
            {
                r = tr; g = tg; b = tb;
                return;
            }
            float inv = 1f - alpha;
            r = r * inv + tr * alpha;
            g = g * inv + tg * alpha;
            b = b * inv + tb * alpha;
        }

        private static float Smooth(float edge0, float edge1, float x)
        {
            float denom = edge1 - edge0;
            if (MathF.Abs(denom) < 1e-6f) return x >= edge1 ? 1f : 0f;
            float t = Math.Clamp((x - edge0) / denom, 0f, 1f);
            return t * t * (3f - 2f * t);
        }

        private static float DistToSegment(float px, float py, float ax, float ay, float bx, float by)
        {
            float vx = bx - ax, vy = by - ay;
            float wx = px - ax, wy = py - ay;
            float lenSq = vx * vx + vy * vy;
            if (lenSq < 1e-6f) return MathF.Sqrt(wx * wx + wy * wy);
            float t = Math.Clamp((wx * vx + wy * vy) / lenSq, 0f, 1f);
            float dx = px - (ax + t * vx);
            float dy = py - (ay + t * vy);
            return MathF.Sqrt(dx * dx + dy * dy);
        }

        private void UpdateLayout(Rectangle canvas)
        {
            if (canvas == Rectangle.Empty) return;

            int pad = Si(5);
            int headerH = Math.Max(15, Si(17));

            _consoleRect = new Rectangle(
                canvas.X + pad,
                canvas.Y + headerH,
                Math.Max(MinTexSize + 2, canvas.Width - pad * 2),
                Math.Max(MinTexSize + 2, canvas.Height - headerH - pad));

            _consoleInner = new Rectangle(
                _consoleRect.X + 1,
                _consoleRect.Y + 1,
                Math.Max(MinTexSize, _consoleRect.Width - 2),
                Math.Max(MinTexSize, _consoleRect.Height - 2));

            int innerPadX = Si(9);
            int innerPadTop = Si(7);
            int innerPadBot = Si(7);
            int barH = Math.Clamp((int)(_consoleInner.Height * 0.125f), Si(16), Si(26));
            int barGap = Math.Max(4, Si(5));
            int barW = Math.Max(Si(40), _consoleInner.Width - innerPadX * 2);

            _o2BarRect = new Rectangle(_consoleInner.X + innerPadX, _consoleInner.Y + innerPadTop, barW, barH);
            _h2BarRect = new Rectangle(_consoleInner.X + innerPadX, _o2BarRect.Bottom + barGap, barW, barH);

            int btnH = Math.Clamp((int)(_consoleInner.Height * 0.155f), Si(20), Si(31));
            int btnGap = Math.Max(6, Si(8));
            int btnY = _consoleInner.Bottom - innerPadBot - btnH;
            int recombW = Math.Max(Si(40), (int)((barW - btnGap) * 0.53f));
            int lockW = Math.Max(Si(40), barW - btnGap - recombW);

            _recombBtn = new Rectangle(_consoleInner.X + innerPadX, btnY, recombW, btnH);
            _lockBtn = new Rectangle(_recombBtn.Right + btnGap, btnY, lockW, btnH);

            // Pill toggle alinhado na direita do botão do recombinador.
            int pillPad = Math.Max(4, Si(6));
            int pillH = Math.Clamp((int)(btnH * 0.56f), Si(10), Si(17));
            int pillW = Math.Clamp((int)(pillH * 1.95f), Si(20), Si(34));
            _recombPillRect = new Rectangle(
                _recombBtn.Right - pillPad - pillW,
                _recombBtn.Center.Y - pillH / 2,
                pillW,
                pillH);

            _recombTextRect = new Rectangle(
                _recombBtn.X + pillPad / 2,
                _recombBtn.Y,
                Math.Max(10, _recombPillRect.Left - _recombBtn.X - pillPad),
                _recombBtn.Height);

            // Área central para dials + dutos + câmara de mistura.
            int workTop = _h2BarRect.Bottom + Si(4);
            int workBot = btnY - Si(4);
            int workH = Math.Max(Si(48), workBot - workTop);

            float maxRByH = (workH - Si(18)) * 0.45f;
            float maxRByW = _consoleInner.Width * 0.095f;
            _dialRadius = Math.Clamp(Math.Min(maxRByH, maxRByW), S(14f), S(30f));
            _chamberRadius = Math.Clamp(_dialRadius * 0.80f, S(12f), S(24f));

            float dialY = workTop + Math.Max(_dialRadius + S(5f), (workH - S(12f)) * 0.46f);
            float leftX = _consoleInner.X + _consoleInner.Width * 0.22f;
            float rightX = _consoleInner.X + _consoleInner.Width * 0.78f;

            _dialCenters[0] = new Vector2(leftX, dialY);
            _dialCenters[1] = new Vector2(rightX, dialY);
            _chamberCenter = new Vector2(_consoleInner.Center.X, dialY);
        }
    }
}
#endif