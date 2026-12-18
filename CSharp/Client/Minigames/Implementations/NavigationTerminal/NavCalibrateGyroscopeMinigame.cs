#if CLIENT
using System;
using Barotrauma;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Input;
using RepairTasksEvolved.Client.UI;

namespace RepairTasksEvolved.Client.Minigames.Implementations.NavigationTerminal
{
    public sealed class NavCalibrateGyroscopeMinigame : RepairMinigameBase
    {
        private const float MaxAngleDeg = 25f;
        private const float MaxTorqueDegPerMin = 10f;
        private const float DriftVisualTimeScale = 0.28f;
        private const float HighAccelThreshold = 5.5f;

        private const float DampDurationSec = 1.8f;
        private const float DampCooldownSec = 3.0f;

        private const int MaxTexWidth = 640;
        private const int MaxTexHeight = 320;
        private const int MinTexSize = 16;

        // Cache estático double-buffered: evita leak de VRAM sem exigir Dispose() na classe base
        // e nunca chama SetData() na textura que já está enfileirada no mesmo frame do SpriteBatch.
        private static GraphicsDevice _adiDevice;
        private static readonly Texture2D[] _adiTextures = new Texture2D[2];
        private static Color[] _adiPixels;
        private static int _adiTexW;
        private static int _adiTexH;
        private static int _adiBufIndex;

        private float _pitchOffsetDeg;
        private float _rollOffsetDeg;
        private float _driftRateDegPerMin;
        private float _counterTorqueDegPerMin;
        private float _driftAxisRad;

        private float _displayPitchDeg;
        private float _displayRollDeg;
        private Vector2 _smoothedAccel;

        private float _elapsed;
        private float _settleProgress;
        private float _clampTimer;
        private float _slipFlashTimer;
        private float _shakeTimer;
        private float _dampTimer;
        private float _dampCooldown;
        private bool _isClamping;

        private int _maxAttempts;
        private int _attemptsLeft;

        // Caches de texto (zero alocação de string por frame em repouso).
        private int _lastDriftDeci = int.MinValue;
        private int _lastPitchDeci = int.MinValue;
        private int _lastRollDeci = int.MinValue;
        private int _lastStateCode = -1;
        private string _pitchText = "P:0.0°";
        private string _rollText = "R:0.0°";
        private string _driftText = "0.0°/m";

        // Caches para invalidar a rasterização SDF somente quando algo muda visualmente.
        private bool _adiDirty = true;
        private float _lastRenderPitch;
        private float _lastRenderRoll;
        private float _lastRenderDisplayPitch;
        private float _lastRenderDrift;
        private float _lastRenderAccelX;
        private float _lastRenderSettle;
        private float _lastRenderAnimTime;
        private float _lastRenderDamp;
        private int _lastRenderFlags = -1;

        private readonly Vector2[] _dialCenters = new Vector2[3];

        // Paleta em RGB float (pré-normalizada 0..255) para rasterização SDF rápida.
        private static readonly Vector3 CavityBase = new(8f, 16f, 23f);
        private static readonly Vector3 CavityEdge = new(4f, 9f, 14f);
        private static readonly Vector3 BezelOuter = new(34f, 44f, 52f);
        private static readonly Vector3 BezelInner = new(62f, 78f, 90f);
        private static readonly Vector3 SkyColorTop = new(11f, 26f, 39f);
        private static readonly Vector3 SkyColorHor = new(18f, 42f, 59f);
        private static readonly Vector3 SeaColorHor = new(24f, 52f, 68f);
        private static readonly Vector3 SeaColorBot = new(12f, 28f, 40f);
        private static readonly Vector3 SeaColorAligned = new(18f, 56f, 46f);
        private static readonly Vector3 SeaColorSlip = new(68f, 22f, 26f);

        private static readonly Vector3 ColNominal = new(88f, 220f, 142f);
        private static readonly Vector3 ColCyan = new(84f, 204f, 224f);
        private static readonly Vector3 ColAmber = new(238f, 178f, 72f);
        private static readonly Vector3 ColDriftHigh = new(245f, 122f, 62f);
        private static readonly Vector3 ColSlipRed = new(235f, 82f, 74f);
        private static readonly Vector3 ColGrid = new(135f, 185f, 204f);
        private static readonly Vector3 ColTrackBg = new(10f, 18f, 25f);

        private static readonly Color SlipRed = new(235, 82, 74);
        private static readonly Color DriftHighCol = new(245, 122, 62);
        private static readonly Color PipEmptyCol = new(38, 52, 62, 210);
        private static readonly Color MutedLabelCol = new(142, 172, 186, 215);

        private float ResidualDrift => _driftRateDegPerMin + _counterTorqueDegPerMin;
        private float AngleToleranceDeg => MathHelper.Lerp(1.2f, 2.4f, Context.EffectiveSkillFactor);
        private float DriftToleranceDegPerMin => MathHelper.Lerp(0.32f, 0.60f, Context.EffectiveSkillFactor);

        protected override void OnInitialize()
        {
            _pitchOffsetDeg = (Rng.Next(0, 2) == 0 ? -1f : 1f) * Rng.Next(7, 16);
            _rollOffsetDeg = (Rng.Next(0, 2) == 0 ? -1f : 1f) * Rng.Next(7, 16);
            _driftRateDegPerMin = (Rng.Next(0, 2) == 0 ? -1f : 1f) * (Rng.Next(5, 16) * 0.5f);
            _counterTorqueDegPerMin = 0f;

            // Escolhe um quadrante diagonal (20° a 70°) para que a deriva sempre afete pitch e roll.
            int quadrant = Rng.Next(0, 4);
            float localDeg = 20f + (float)(Rng.NextDouble() * 50.0);
            _driftAxisRad = MathHelper.ToRadians(quadrant * 90f + localDeg);

            _displayPitchDeg = _pitchOffsetDeg;
            _displayRollDeg = _rollOffsetDeg;
            _smoothedAccel = Vector2.Zero;

            _elapsed = 0f;
            _settleProgress = 0f;
            _clampTimer = 0f;
            _slipFlashTimer = 0f;
            _shakeTimer = 0f;
            _dampTimer = 0f;
            _dampCooldown = 0f;
            _isClamping = false;

            _maxAttempts = Context.EffectiveSkillFactor >= 0.65f ? 3 : 2;
            _attemptsLeft = _maxAttempts;

            _lastDriftDeci = int.MinValue;
            _lastPitchDeci = int.MinValue;
            _lastRollDeci = int.MinValue;
            _lastStateCode = -1;
            _adiDirty = true;

            UpdateReadoutCaches();
        }

        public override void Update(float deltaTime, Rectangle canvasRect, Vector2 mousePos)
        {
            float dt = Math.Clamp(deltaTime, 0f, 0.1f);
            _elapsed += dt;

            if (_slipFlashTimer > 0f) _slipFlashTimer = MathF.Max(0f, _slipFlashTimer - dt);
            if (_shakeTimer > 0f) _shakeTimer = MathF.Max(0f, _shakeTimer - dt);
            if (_dampTimer > 0f) _dampTimer = MathF.Max(0f, _dampTimer - dt);
            if (_dampCooldown > 0f) _dampCooldown = MathF.Max(0f, _dampCooldown - dt);

            if (!_isClamping)
            {
                UpdateDialDrag(mousePos, StepDial);
            }

            Vector2 rawAccel = Context.MotionTracker.LinearAcceleration;
            float accelAlpha = 1f - MathF.Exp(-6.5f * dt);
            _smoothedAccel = Vector2.Lerp(_smoothedAccel, rawAccel, accelAlpha);
            float accelMag = _smoothedAccel.Length();

            // Deriva giroscópica real: dentro da tolerância, trava para permitir alinhamento limpo.
            if (!_isClamping)
            {
                float driftTol = DriftToleranceDegPerMin;
                float residual = ResidualDrift;
                float effectiveDrift = MathF.Abs(residual) <= driftTol ? 0f : residual;
                if (effectiveDrift != 0f)
                {
                    float rateDegPerSec = effectiveDrift * DriftVisualTimeScale;
                    _pitchOffsetDeg = Math.Clamp(
                        _pitchOffsetDeg + rateDegPerSec * MathF.Sin(_driftAxisRad) * dt,
                        -MaxAngleDeg,
                        MaxAngleDeg);
                    _rollOffsetDeg = Math.Clamp(
                        _rollOffsetDeg + rateDegPerSec * MathF.Cos(_driftAxisRad) * dt,
                        -MaxAngleDeg,
                        MaxAngleDeg);
                }
            }

            float targetPitch = _isClamping ? 0f : _pitchOffsetDeg;
            float targetRoll = _isClamping ? 0f : _rollOffsetDeg;
            float dialAlpha = 1f - MathF.Exp(-15f * dt);
            _displayPitchDeg = MathHelper.Lerp(_displayPitchDeg, targetPitch, dialAlpha);
            _displayRollDeg = MathHelper.Lerp(_displayRollDeg, targetRoll, dialAlpha);

            bool aligned = IsGyroAligned();
            if (_isClamping)
            {
                _settleProgress = MathF.Min(1f, _settleProgress + dt * 3.8f);
                _clampTimer -= dt;
                if (_clampTimer <= 0f)
                {
                    _isClamping = false;
                    CompleteSuccess();
                }
            }
            else if (aligned)
            {
                float chargeRate = MathHelper.Lerp(1.6f, 2.9f, Context.EffectiveSkillFactor);
                if (accelMag > HighAccelThreshold && _dampTimer <= 0f) chargeRate *= 0.55f;
                _settleProgress = MathF.Min(1f, _settleProgress + chargeRate * dt);
            }
            else
            {
                _settleProgress = MathF.Max(0f, _settleProgress - 2.6f * dt);
            }

            UpdateReadoutCaches();
        }

        public override void OnMouseDown(MinigameMouseButton button, Vector2 mousePos, Rectangle canvasRect)
        {
            if (button != MinigameMouseButton.Left || _isClamping) return;

            GetLayout(canvasRect, out Rectangle horizonRect, out float dialRadius, out Rectangle lockBtn);
            if (TryBeginDialDrag(mousePos, _dialCenters, dialRadius))
            {
                return;
            }

            if (lockBtn.Contains(mousePos))
            {
                OnConfirmShortcut();
                return;
            }

            if (horizonRect.Contains(mousePos) && _dampCooldown <= 0f)
            {
                _dampTimer = DampDurationSec;
                _dampCooldown = DampCooldownSec;
                _adiDirty = true;
                Context.Audio.PlayDialTick();
            }
        }

        public override void OnMouseScroll(int scrollDelta, Vector2 mousePos, Rectangle canvasRect)
        {
            if (_isClamping) return;

            GetLayout(canvasRect, out _, out float dialRadius, out _);
            HandleDialScroll(scrollDelta, mousePos, _dialCenters, dialRadius, StepDial);
        }

        protected override void OnConfirmShortcut()
        {
            if (_isClamping) return;

            if (IsGyroAligned())
            {
                _isClamping = true;
                _clampTimer = _settleProgress >= 0.85f ? 0.14f : 0.34f;
                _adiDirty = true;
                Context.Audio.PlayDialTick();
            }
            else
            {
                RegisterSlip();
            }
        }

        private void RegisterSlip()
        {
            _attemptsLeft--;
            _settleProgress = 0f;
            _slipFlashTimer = 0.65f;
            _shakeTimer = 0.28f;
            _adiDirty = true;
            Context.Audio.PlayDialTick();

            if (_attemptsLeft <= 0)
            {
                CompleteFailure();
            }
        }

        private void StepDial(int dial, int steps)
        {
            if (_isClamping || steps == 0) return;

            bool fine = IsFineMode();
            switch (dial)
            {
                case 0:
                    _pitchOffsetDeg = Math.Clamp(_pitchOffsetDeg + steps * (fine ? 0.25f : 1.0f), -MaxAngleDeg, MaxAngleDeg);
                    break;
                case 1:
                    _rollOffsetDeg = Math.Clamp(_rollOffsetDeg + steps * (fine ? 0.25f : 1.0f), -MaxAngleDeg, MaxAngleDeg);
                    break;
                case 2:
                    _counterTorqueDegPerMin = Math.Clamp(_counterTorqueDegPerMin + steps * (fine ? 0.25f : 0.5f), -MaxTorqueDegPerMin, MaxTorqueDegPerMin);
                    break;
            }

            Context.Audio.PlayDialTick();
        }

        private static bool IsFineMode()
        {
            KeyboardState ks = Keyboard.GetState();
            return ks.IsKeyDown(Keys.LeftShift) || ks.IsKeyDown(Keys.RightShift);
        }

        private bool IsPitchAligned() => MathF.Abs(_pitchOffsetDeg) <= AngleToleranceDeg;
        private bool IsRollAligned() => MathF.Abs(_rollOffsetDeg) <= AngleToleranceDeg;
        private bool IsDriftAligned() => MathF.Abs(ResidualDrift) <= DriftToleranceDegPerMin;
        private bool IsGyroAligned() => IsPitchAligned() && IsRollAligned() && IsDriftAligned();

        private void UpdateReadoutCaches()
        {
            float displayPitch = SnapZero(_pitchOffsetDeg);
            int pitchDeci = (int)MathF.Round(displayPitch * 10f);
            if (pitchDeci != _lastPitchDeci)
            {
                _lastPitchDeci = pitchDeci;
                _pitchText = $"P:{displayPitch:+0.0;-0.0;0.0}°";
            }

            float displayRoll = SnapZero(_rollOffsetDeg);
            int rollDeci = (int)MathF.Round(displayRoll * 10f);
            if (rollDeci != _lastRollDeci)
            {
                _lastRollDeci = rollDeci;
                _rollText = $"R:{displayRoll:+0.0;-0.0;0.0}°";
            }

            float displayDrift = SnapZero(ResidualDrift);
            int driftDeci = (int)MathF.Round(displayDrift * 10f);
            int stateCode = _isClamping ? 4 : (_slipFlashTimer > 0f ? 3 : (_dampTimer > 0f ? 2 : (IsGyroAligned() ? 1 : 0)));

            if (driftDeci == _lastDriftDeci && stateCode == _lastStateCode) return;

            _lastDriftDeci = driftDeci;
            _lastStateCode = stateCode;
            _driftText = $"{displayDrift:+0.0;-0.0;0.0}°/m";

            StatusReadout = stateCode switch
            {
                4 => T("rte.ui.nav_gyro.status_clamping", "GIMBAL: LOCKING..."),
                3 => T("rte.ui.nav_gyro.status_slip", "GIMBAL SLIP! RE-ALIGN"),
                2 => Tf("rte.ui.nav_gyro.status_damp", "DAMP ACTIVE  Δψ/Δt: {0:+0.0;-0.0;0.0}°/m", displayDrift),
                _ => Tf("rte.ui.nav_gyro.status", "DRIFT Δψ/Δt: {0:+0.0;-0.0;0.0}°/m", displayDrift)
            };
        }

        public override void Draw(SpriteBatch sb, Rectangle canvasRect, Vector2 mousePos)
        {
            GetLayout(canvasRect, out Rectangle horizonRect, out float dialRadius, out Rectangle lockBtn);

            bool pitchOk = IsPitchAligned();
            bool rollOk = IsRollAligned();
            bool driftOk = IsDriftAligned();
            bool aligned = pitchOk && rollOk && driftOk;
            bool slipActive = _slipFlashTimer > 0f;
            bool dampActive = _dampTimer > 0f;
            bool fineMode = IsFineMode();
            bool highAccel = _smoothedAccel.Length() > HighAccelThreshold;

            Vector2 shake = Vector2.Zero;
            if (_shakeTimer > 0f)
            {
                float k = _shakeTimer / 0.28f;
                shake = new Vector2(
                    MathF.Sin(_elapsed * 78f) * S(3f) * k,
                    MathF.Cos(_elapsed * 64f) * S(1.5f) * k);
            }

            Rectangle drawHorizon = new Rectangle(
                horizonRect.X + (int)MathF.Round(shake.X),
                horizonRect.Y + (int)MathF.Round(shake.Y),
                horizonRect.Width,
                horizonRect.Height);

            Color borderColor = slipActive
                ? SlipRed
                : (aligned ? MinigameRenderHelpers.NominalGreen : (dampActive ? MinigameRenderHelpers.CyanTelemetry : MinigameRenderHelpers.BorderSteel));

            MinigameRenderHelpers.DrawPanelBox(sb, drawHorizon, new Color(8, 16, 23, 255), borderColor, 1);

            Rectangle inner = new Rectangle(
                drawHorizon.X + 1,
                drawHorizon.Y + 1,
                Math.Max(0, drawHorizon.Width - 2),
                Math.Max(0, drawHorizon.Height - 2));

            if (inner.Width >= MinTexSize && inner.Height >= MinTexSize)
            {
                float dampScale = dampActive ? 0.25f : 1.0f;
                float driftNutation = (driftOk || _isClamping)
                    ? 0f
                    : MathF.Sin(_elapsed * 7.5f) * Math.Clamp((MathF.Abs(ResidualDrift) - DriftToleranceDegPerMin) * 0.20f, 0f, 1.2f) * dampScale;

                float apparentPitch = _displayPitchDeg + Math.Clamp(_smoothedAccel.Y * 0.35f * dampScale, -5f, 5f) + driftNutation;
                float apparentRoll = _displayRollDeg + Math.Clamp(_smoothedAccel.X * 0.35f * dampScale, -5f, 5f) + driftNutation * 0.65f;

                DrawAdiTexture(
                    sb,
                    inner,
                    apparentPitch,
                    apparentRoll,
                    pitchOk,
                    rollOk,
                    driftOk,
                    aligned,
                    slipActive,
                    dampActive,
                    highAccel);
            }

            // Telemetria textual em coordenadas inteiras para evitar borramento de subpixel.
            float textScale = Math.Clamp(0.72f * Scale, 0.62f * Scale, 0.84f * Scale);
            int lineH = Math.Max(10, (int)MathF.Round(12f * Scale));

            Color pitchCol = pitchOk ? MinigameRenderHelpers.NominalGreen : MinigameRenderHelpers.TextPrimary;
            Color rollCol = rollOk ? MinigameRenderHelpers.NominalGreen : MinigameRenderHelpers.TextPrimary;
            Color driftCol = driftOk
                ? MinigameRenderHelpers.NominalGreen
                : (MathF.Abs(ResidualDrift) >= 4.0f ? DriftHighCol : MinigameRenderHelpers.AmberAlert);

            int leftTextX = inner.X + Si(5);
            int leftTextY = inner.Y + Si(5);
            MinigameRenderHelpers.DrawLeftText(sb, _pitchText, new Vector2(leftTextX, leftTextY), pitchCol, textScale);
            MinigameRenderHelpers.DrawLeftText(sb, _rollText, new Vector2(leftTextX, leftTextY + lineH), rollCol, textScale);

            if (inner.Height >= Si(72))
            {
                string hintTag = dampActive ? "DAMP" : (_dampCooldown > 0f ? "WAIT" : "PING");
                Color hintCol = dampActive ? MinigameRenderHelpers.CyanTelemetry : MutedLabelCol;
                MinigameRenderHelpers.DrawLeftText(sb, hintTag, new Vector2(leftTextX, inner.Bottom - lineH - Si(6)), hintCol, textScale * 0.90f);
            }

            // Pips de tentativas no canto superior direito.
            int pipW = Math.Max(5, Si(7));
            int pipH = Math.Max(4, Si(4));
            int pipGap = Math.Max(2, Si(3));
            for (int i = 0; i < _maxAttempts; i++)
            {
                int px = inner.Right - Si(5) - (i + 1) * pipW - i * pipGap;
                int py = inner.Y + Si(5);
                bool lit = i < _attemptsLeft;
                Color pipCol = lit
                    ? (slipActive ? SlipRed : MinigameRenderHelpers.NominalGreen)
                    : PipEmptyCol;
                GUI.DrawRectangle(sb, new Rectangle(px, py, pipW, pipH), pipCol, true);
            }

            // Deriva e tag de estado na baía direita.
            int rightReserve = Math.Max(Si(48), (int)MathF.Round(inner.Width * 0.21f));
            int rightTextX = inner.Right - rightReserve;
            int rightBaseY = inner.Y + Si(14);
            MinigameRenderHelpers.DrawLeftText(
                sb,
                T("rte.ui.nav_gyro.drift_lbl", "DRIFT"),
                new Vector2(rightTextX, rightBaseY),
                MutedLabelCol,
                textScale * 0.88f);
            MinigameRenderHelpers.DrawLeftText(
                sb,
                _driftText,
                new Vector2(rightTextX, rightBaseY + lineH - Si(1)),
                driftCol,
                textScale);

            string stateTag = slipActive
                ? "ERR"
                : (_isClamping ? "LCK" : (fineMode ? "FINE" : (dampActive ? "DMP" : (aligned ? "RDY" : (highAccel ? "G!" : "")))));
            if (!string.IsNullOrEmpty(stateTag))
            {
                Color tagCol = slipActive
                    ? SlipRed
                    : (_isClamping || aligned
                        ? MinigameRenderHelpers.NominalGreen
                        : (fineMode || dampActive ? MinigameRenderHelpers.CyanTelemetry : MinigameRenderHelpers.AmberAlert));
                MinigameRenderHelpers.DrawLeftText(
                    sb,
                    stateTag,
                    new Vector2(rightTextX, inner.Bottom - lineH - Si(6)),
                    tagCol,
                    textScale);
            }

            // Linhas discretas ligando cada mostrador ao seu indicador correspondente.
            DrawConnectorTrace(sb, _dialCenters[0], dialRadius, horizonRect.Bottom, pitchOk);
            DrawConnectorTrace(sb, _dialCenters[1], dialRadius, horizonRect.Bottom, rollOk);
            DrawConnectorTrace(sb, _dialCenters[2], dialRadius, horizonRect.Bottom, driftOk);

            // Mostradores rotativos.
            MinigameRenderHelpers.DrawRotaryDial(
                sb,
                _dialCenters[0],
                dialRadius,
                (_pitchOffsetDeg + MaxAngleDeg) / (MaxAngleDeg * 2f),
                T("rte.ui.nav_gyro.dial_pitch", "PITCH"),
                $"{SnapZero(_pitchOffsetDeg):+0.0;-0.0;0.0}°",
                pitchOk ? MinigameRenderHelpers.NominalGreen : MinigameRenderHelpers.CyanTelemetry,
                ActiveDialIndex == 0);

            MinigameRenderHelpers.DrawRotaryDial(
                sb,
                _dialCenters[1],
                dialRadius,
                (_rollOffsetDeg + MaxAngleDeg) / (MaxAngleDeg * 2f),
                T("rte.ui.nav_gyro.dial_roll", "ROLL"),
                $"{SnapZero(_rollOffsetDeg):+0.0;-0.0;0.0}°",
                rollOk ? MinigameRenderHelpers.NominalGreen : MinigameRenderHelpers.CyanTelemetry,
                ActiveDialIndex == 1);

            MinigameRenderHelpers.DrawRotaryDial(
                sb,
                _dialCenters[2],
                dialRadius,
                (_counterTorqueDegPerMin + MaxTorqueDegPerMin) / (MaxTorqueDegPerMin * 2f),
                T("rte.ui.nav_gyro.dial_torque", "TORQUE"),
                $"{SnapZero(_counterTorqueDegPerMin):+0.0;-0.0;0.0}",
                driftCol,
                ActiveDialIndex == 2);

            string btnText;
            Color btnColor;
            if (_isClamping)
            {
                btnText = T("rte.ui.nav_gyro.clamping", "CLAMPING...");
                btnColor = MinigameRenderHelpers.NominalGreen;
            }
            else if (slipActive)
            {
                btnText = T("rte.ui.nav_gyro.slip", "GIMBAL SLIP");
                btnColor = SlipRed;
            }
            else if (aligned)
            {
                btnText = T("rte.ui.nav_gyro.lock_ok", "LOCK GIMBAL [OK]");
                btnColor = MinigameRenderHelpers.NominalGreen;
            }
            else
            {
                btnText = T("rte.ui.nav_gyro.lock", "LOCK GIMBAL");
                btnColor = MinigameRenderHelpers.AmberAlert;
            }

            MinigameRenderHelpers.DrawActionButton(sb, lockBtn, btnText, mousePos, btnColor);
        }

        private void DrawConnectorTrace(SpriteBatch sb, Vector2 dialCenter, float dialRadius, int horizonBottom, bool ok)
        {
            float topY = dialCenter.Y - dialRadius - S(10f);
            if (topY <= horizonBottom + 2f) return;
            Color c = ok ? new Color(88, 220, 142, 120) : new Color(90, 140, 165, 80);
            float x = MathF.Round(dialCenter.X);
            GUI.DrawLine(sb, new Vector2(x, horizonBottom + 1), new Vector2(x, topY), c, 1);
        }

        private void DrawAdiTexture(
            SpriteBatch sb,
            Rectangle inner,
            float apparentPitch,
            float apparentRoll,
            bool pitchOk,
            bool rollOk,
            bool driftOk,
            bool aligned,
            bool slipActive,
            bool dampActive,
            bool highAccel)
        {
            GraphicsDevice gd = sb.GraphicsDevice;
            if (gd == null || gd.IsDisposed) return;

            int texW = Math.Clamp(inner.Width, MinTexSize, MaxTexWidth);
            int texH = Math.Clamp(inner.Height, MinTexSize, MaxTexHeight);

            bool recreated = EnsureAdiTextures(gd, texW, texH);

            int flags = (pitchOk ? 1 : 0)
                | (rollOk ? 2 : 0)
                | (driftOk ? 4 : 0)
                | (aligned ? 8 : 0)
                | (slipActive ? 16 : 0)
                | (dampActive ? 32 : 0)
                | (highAccel ? 64 : 0)
                | (_isClamping ? 128 : 0);

            bool animated = (!driftOk && !_isClamping) || slipActive || dampActive;
            bool needsRedraw = recreated || _adiDirty
                || flags != _lastRenderFlags
                || MathF.Abs(apparentPitch - _lastRenderPitch) > 0.01f
                || MathF.Abs(apparentRoll - _lastRenderRoll) > 0.01f
                || MathF.Abs(_displayPitchDeg - _lastRenderDisplayPitch) > 0.01f
                || MathF.Abs(ResidualDrift - _lastRenderDrift) > 0.01f
                || MathF.Abs(_smoothedAccel.X - _lastRenderAccelX) > 0.03f
                || MathF.Abs(_settleProgress - _lastRenderSettle) > 0.004f
                || MathF.Abs(_dampTimer - _lastRenderDamp) > 0.02f
                || (animated && MathF.Abs(_elapsed - _lastRenderAnimTime) >= 0.016f);

            if (needsRedraw)
            {
                _adiBufIndex ^= 1;
                RasterizeAdiFrame(
                    texW,
                    texH,
                    apparentPitch,
                    apparentRoll,
                    pitchOk,
                    rollOk,
                    driftOk,
                    aligned,
                    slipActive,
                    dampActive,
                    highAccel);
                _adiTextures[_adiBufIndex].SetData(_adiPixels);

                _adiDirty = false;
                _lastRenderFlags = flags;
                _lastRenderPitch = apparentPitch;
                _lastRenderRoll = apparentRoll;
                _lastRenderDisplayPitch = _displayPitchDeg;
                _lastRenderDrift = ResidualDrift;
                _lastRenderAccelX = _smoothedAccel.X;
                _lastRenderSettle = _settleProgress;
                _lastRenderAnimTime = _elapsed;
                _lastRenderDamp = _dampTimer;
            }

            sb.Draw(_adiTextures[_adiBufIndex], inner, Color.White);
        }

        private static bool EnsureAdiTextures(GraphicsDevice gd, int texW, int texH)
        {
            if (_adiDevice == gd
                && _adiTexW == texW
                && _adiTexH == texH
                && _adiTextures[0] != null && !_adiTextures[0].IsDisposed
                && _adiTextures[1] != null && !_adiTextures[1].IsDisposed)
            {
                return false;
            }

            DisposeAdiTextures();

            _adiDevice = gd;
            _adiTexW = texW;
            _adiTexH = texH;
            _adiTextures[0] = new Texture2D(gd, texW, texH, false, SurfaceFormat.Color);
            _adiTextures[1] = new Texture2D(gd, texW, texH, false, SurfaceFormat.Color);
            _adiPixels = new Color[texW * texH];
            _adiBufIndex = 0;
            return true;
        }

        private static void DisposeAdiTextures()
        {
            if (_adiTextures[0] != null && !_adiTextures[0].IsDisposed) _adiTextures[0].Dispose();
            if (_adiTextures[1] != null && !_adiTextures[1].IsDisposed) _adiTextures[1].Dispose();
            _adiTextures[0] = null;
            _adiTextures[1] = null;
            _adiDevice = null;
            _adiTexW = 0;
            _adiTexH = 0;
        }

        private void RasterizeAdiFrame(
            int w,
            int h,
            float apparentPitch,
            float apparentRoll,
            bool pitchOk,
            bool rollOk,
            bool driftOk,
            bool aligned,
            bool slipActive,
            bool dampActive,
            bool highAccel)
        {
            float cx = w * 0.5f;
            float cy = h * 0.44f;
            float R = MathF.Min(h * 0.37f, w * 0.25f);
            float bezelW = Math.Clamp(R * 0.14f, 3.0f, 7.5f);
            float rOut = R + bezelW;
            float invR = 1f / MathF.Max(1f, R);

            float rollRad = MathHelper.ToRadians(apparentRoll);
            float cosR = MathF.Cos(rollRad);
            float sinR = MathF.Sin(rollRad);
            float ppd = (R * 0.78f) / MaxAngleDeg;
            float pitchShift = apparentPitch * ppd;

            float angleTolDeg = AngleToleranceDeg;
            float driftTol = DriftToleranceDegPerMin;
            float angleTolRad = MathHelper.ToRadians(angleTolDeg);
            float tolHalfH = MathF.Max(2.5f, angleTolDeg * ppd);

            float arcR = R - 3.2f;
            float maxBankRad = MathHelper.ToRadians(30f);
            float ptrLen = Math.Clamp(R * 0.16f, 4.5f, 8.5f);
            float ptrHalfW = ptrLen * 0.62f;

            Vector3 horizonCol = slipActive
                ? ColSlipRed
                : (aligned ? ColNominal : ColAmber);
            Vector3 reticleCol = aligned ? ColNominal : (dampActive ? ColCyan : ColCyan);
            Vector3 seaTint = aligned ? SeaColorAligned : (slipActive ? SeaColorSlip : SeaColorHor);

            // Posição e geometria do vetor de deriva (calculadas fora do loop).
            bool drawDrift = !driftOk && !_isClamping;
            float absDrift = MathF.Abs(ResidualDrift);
            Vector2 driftStart = Vector2.Zero;
            Vector2 driftTip = Vector2.Zero;
            Vector2 driftWingL = Vector2.Zero;
            Vector2 driftWingR = Vector2.Zero;
            Vector3 driftCol = absDrift >= 4.0f ? ColDriftHigh : ColAmber;
            if (drawDrift)
            {
                float sign = ResidualDrift >= 0f ? 1f : -1f;
                Vector2 dir = new Vector2(sign * MathF.Cos(_driftAxisRad), -sign * MathF.Sin(_driftAxisRad));
                Vector2 perp = new Vector2(-dir.Y, dir.X);
                float norm = Math.Clamp(absDrift / 7.5f, 0f, 1f);
                float pulse = 0.88f + 0.12f * MathF.Sin(_elapsed * 7.0f);
                float len = MathHelper.Lerp(R * 0.24f, R * 0.56f, norm) * pulse;
                driftStart = new Vector2(cx, cy) + dir * MathF.Max(5.5f, R * 0.16f);
                driftTip = driftStart + dir * len;
                float head = Math.Clamp(R * 0.14f, 4.0f, 6.5f);
                driftWingL = driftTip - dir * head + perp * (head * 0.62f);
                driftWingR = driftTip - dir * head - perp * (head * 0.62f);
            }

            // Geometria das barras laterais verticais (PITCH à esquerda, TORQUE/DRIFT à direita).
            float sideSpace = cx - rOut;
            bool showSideBars = sideSpace >= 16f;
            float barHalfW = Math.Clamp(w * 0.011f, 2.2f, 3.8f);
            float barHalfH = R * 0.78f;
            float leftBarX = cx - rOut - Math.Clamp(sideSpace * 0.14f, 7f, 14f);
            float rightBarX = cx + rOut + Math.Clamp(sideSpace * 0.14f, 7f, 14f);
            float pitchNorm = Math.Clamp(-_displayPitchDeg / MaxAngleDeg, -1f, 1f);
            float pitchMarkerY = cy + pitchNorm * barHalfH;
            float pitchTolPx = MathF.Max(2.2f, (angleTolDeg / MaxAngleDeg) * barHalfH);
            float driftNorm = Math.Clamp(-ResidualDrift / 7.5f, -1f, 1f);
            float driftMarkerY = cy + driftNorm * barHalfH;
            float driftTolPx = MathF.Max(2.2f, (driftTol / 7.5f) * barHalfH);

            // Tubo de escorregamento (slip-skid) e barra de estabilização no rodapé.
            float barH = Math.Clamp(h * 0.042f, 3.0f, 5.0f);
            float settleTop = h - barH;
            float tubeCy = MathF.Min(settleTop - 4.2f, cy + rOut + MathF.Max(4.2f, (settleTop - (cy + rOut)) * 0.50f));
            float tubeRad = Math.Clamp(h * 0.032f, 2.2f, 3.8f);
            float tubeHalfLen = MathF.Max(14f, R * 0.76f);
            float slipBallX = cx + Math.Clamp(_smoothedAccel.X / 8f, -1f, 1f) * (tubeHalfLen - tubeRad * 0.6f);

            // Retículo central fixo (asas do submarino + colchetes de tolerância).
            float wingInner = MathF.Max(4.5f, R * 0.15f);
            float wingOuter = MathF.Max(12f, R * 0.42f);
            float gateX = wingOuter + MathF.Max(3.5f, R * 0.12f);

            float maxCornerDist = MathF.Sqrt(cx * cx + cy * cy);
            float invW = 1f / MathF.Max(1f, w);
            float settleFillW = w * Math.Clamp(_settleProgress, 0f, 1f);
            float ringRadSq = (rOut + 1.5f) * (rOut + 1.5f);
            float dampRingPulse = dampActive ? (0.5f + 0.5f * MathF.Sin(_elapsed * 9f)) : 0f;

            // Pré-cálculo das 4 posições de parafusos do anel chanfrado.
            float boltR = R + bezelW * 0.52f;
            float boltOffset = boltR * 0.70710678f;

            for (int py = 0; py < h; py++)
            {
                float y = py + 0.5f;
                float dy = y - cy;
                float dy2 = dy * dy;
                bool scanlineDark = (py & 1) == 0;
                int rowOffset = py * w;

                for (int px = 0; px < w; px++)
                {
                    float x = px + 0.5f;
                    float dx = x - cx;
                    float dist2 = dx * dx + dy2;

                    // 1. Fundo da cavidade com vinheta radial suave e textura discreta de linhas.
                    float vig = Math.Clamp(MathF.Sqrt(dist2) / maxCornerDist, 0f, 1f);
                    float r = MathHelper.Lerp(CavityBase.X, CavityEdge.X, vig);
                    float g = MathHelper.Lerp(CavityBase.Y, CavityEdge.Y, vig);
                    float b = MathHelper.Lerp(CavityBase.Z, CavityEdge.Z, vig);

                    if (scanlineDark)
                    {
                        r *= 0.96f;
                        g *= 0.96f;
                        b *= 0.96f;
                    }

                    // Grade horizontal sutil nas baías laterais.
                    if (MathF.Abs((y % 12f) - 6f) < 0.5f)
                    {
                        BlendPixel(ref r, ref g, ref b, ColGrid.X, ColGrid.Y, ColGrid.Z, 0.045f);
                    }

                    // 2. Esfera ADI e anel chanfrado (somente dentro do raio máximo).
                    if (dist2 <= ringRadSq)
                    {
                        float dist = MathF.Sqrt(dist2);

                        // Anel chanfrado metálico externo.
                        float outerCov = Smooth(rOut + 0.65f, rOut - 0.65f, dist);
                        if (outerCov > 0f && dist >= R - 0.8f)
                        {
                            float bt = Math.Clamp((dist - R) / bezelW, 0f, 1f);
                            float shadeBezel = 1.0f - MathF.Abs(bt - 0.35f) * 1.15f;
                            float br = MathHelper.Lerp(BezelOuter.X, BezelInner.X, Math.Clamp(shadeBezel, 0f, 1f));
                            float bg = MathHelper.Lerp(BezelOuter.Y, BezelInner.Y, Math.Clamp(shadeBezel, 0f, 1f));
                            float bb = MathHelper.Lerp(BezelOuter.Z, BezelInner.Z, Math.Clamp(shadeBezel, 0f, 1f));

                            if (dampActive)
                            {
                                float ringGlow = Smooth(1.6f, 0.2f, MathF.Abs(dist - (R + 1.1f))) * (0.45f + 0.35f * dampRingPulse);
                                BlendPixel(ref br, ref bg, ref bb, ColCyan.X, ColCyan.Y, ColCyan.Z, ringGlow);
                            }

                            // 4 parafusos usinados a 45°, 135°, 225°, 315°.
                            float bx = MathF.Abs(dx) - boltOffset;
                            float by = MathF.Abs(dy) - boltOffset;
                            float boltDist = MathF.Sqrt(bx * bx + by * by);
                            if (boltDist < 2.1f)
                            {
                                float boltCov = Smooth(1.8f, 1.0f, boltDist);
                                BlendPixel(ref br, ref bg, ref bb, 22f, 30f, 38f, boltCov * 0.85f);
                                float slotCov = Smooth(0.75f, 0.15f, MathF.Abs(bx - by));
                                BlendPixel(ref br, ref bg, ref bb, 82f, 102f, 114f, boltCov * (1f - slotCov) * 0.35f);
                            }

                            BlendPixel(ref r, ref g, ref b, br, bg, bb, outerCov);
                        }

                        // Interior da esfera ADI (anti-aliased em 1.2px).
                        float sphereCov = Smooth(R + 0.6f, R - 0.6f, dist);
                        if (sphereCov > 0f)
                        {
                            // Coordenadas rotacionadas em relação à linha do horizonte (zero trig no loop!).
                            float dotRight = dx * cosR + dy * sinR;
                            float dotUp = dx * sinR - dy * cosR;
                            float horizonDist = dotUp - pitchShift;

                            // Hemisfério superior (abismo) vs inferior (fundo) com transição suave.
                            float skyT = Smooth(-0.75f, 0.75f, horizonDist);
                            float vertGrad = Math.Clamp(MathF.Abs(horizonDist) / R, 0f, 1f);

                            float sr = MathHelper.Lerp(
                                MathHelper.Lerp(seaTint.X, SeaColorBot.X, vertGrad),
                                MathHelper.Lerp(SkyColorHor.X, SkyColorTop.X, vertGrad),
                                skyT);
                            float sg = MathHelper.Lerp(
                                MathHelper.Lerp(seaTint.Y, SeaColorBot.Y, vertGrad),
                                MathHelper.Lerp(SkyColorHor.Y, SkyColorTop.Y, vertGrad),
                                skyT);
                            float sbCol = MathHelper.Lerp(
                                MathHelper.Lerp(seaTint.Z, SeaColorBot.Z, vertGrad),
                                MathHelper.Lerp(SkyColorHor.Z, SkyColorTop.Z, vertGrad),
                                skyT);

                            // Meridiano central sutil no hemisfério inferior para noção de profundidade.
                            if (horizonDist < 0f)
                            {
                                float merCov = Smooth(0.95f, 0.1f, MathF.Abs(dotRight));
                                BlendPixel(ref sr, ref sg, ref sbCol, ColGrid.X, ColGrid.Y, ColGrid.Z, merCov * 0.18f);
                            }

                            // Escada de pitch (±5°, ±10°, ±15°, ±20°) com ganchos dobrados.
                            float absH = MathF.Abs(horizonDist);
                            float degApprox = absH / ppd;
                            if (degApprox >= 3.2f && degApprox <= 22.5f)
                            {
                                float nearestDeg = MathF.Round(degApprox / 5f) * 5f;
                                if (nearestDeg >= 5f && nearestDeg <= 20f)
                                {
                                    bool isMajor = ((int)nearestDeg % 10) == 0;
                                    float rungY = nearestDeg * ppd;
                                    float dPerp = MathF.Abs(absH - rungY);
                                    float hw = isMajor ? ((int)nearestDeg == 20 ? R * 0.27f : R * 0.39f) : R * 0.16f;
                                    float absR = MathF.Abs(dotRight);

                                    if (absR <= hw + 1.0f && dPerp < 1.2f)
                                    {
                                        float rungCov = Smooth(0.95f, 0.25f, dPerp) * Smooth(hw + 0.6f, hw - 0.6f, absR);
                                        BlendPixel(ref sr, ref sg, ref sbCol, ColGrid.X, ColGrid.Y, ColGrid.Z, rungCov * (isMajor ? 0.62f : 0.34f));
                                    }
                                    if (isMajor && MathF.Abs(absR - hw) < 1.1f && absH <= rungY + 0.6f && absH >= rungY - 3.6f)
                                    {
                                        float hookCov = Smooth(0.9f, 0.25f, MathF.Abs(absR - hw));
                                        BlendPixel(ref sr, ref sg, ref sbCol, ColGrid.X, ColGrid.Y, ColGrid.Z, hookCov * 0.56f);
                                    }
                                }
                            }

                            // Glow e barra principal do horizonte (anti-aliased).
                            float horGlow = MathF.Exp(-absH * 0.26f) * 0.30f;
                            BlendPixel(ref sr, ref sg, ref sbCol, horizonCol.X, horizonCol.Y, horizonCol.Z, horGlow);
                            float horCore = Smooth(1.45f, 0.45f, absH);
                            BlendPixel(ref sr, ref sg, ref sbCol, horizonCol.X, horizonCol.Y, horizonCol.Z, horCore);

                            // Arco superior de inclinação (bank/roll) com faixa de tolerância e ponteiro.
                            if (dy < -R * 0.50f && dist > arcR - ptrLen - 2.5f && dist < arcR + 4.5f)
                            {
                                float ang = MathF.Atan2(dx, -dy);
                                float absAng = MathF.Abs(ang);
                                if (absAng <= maxBankRad + 0.08f)
                                {
                                    // Faixa verde de tolerância do roll.
                                    if (absAng <= angleTolRad)
                                    {
                                        float tolArc = Smooth(1.6f, 0.4f, MathF.Abs(dist - arcR));
                                        BlendPixel(ref sr, ref sg, ref sbCol, ColNominal.X, ColNominal.Y, ColNominal.Z, tolArc * 0.85f);
                                    }
                                    else if (absAng <= maxBankRad)
                                    {
                                        float arcCov = Smooth(0.95f, 0.25f, MathF.Abs(dist - arcR));
                                        BlendPixel(ref sr, ref sg, ref sbCol, ColGrid.X, ColGrid.Y, ColGrid.Z, arcCov * 0.52f);
                                    }

                                    // Marcações radiais a cada 5°/10°.
                                    float angDeg = MathHelper.ToDegrees(ang);
                                    float nearTick = MathF.Round(angDeg / 5f) * 5f;
                                    if (MathF.Abs(nearTick) <= 30f)
                                    {
                                        bool bigTick = ((int)nearTick % 10) == 0;
                                        float tRad = MathHelper.ToRadians(nearTick);
                                        float arcDist = MathF.Abs(ang - tRad) * dist;
                                        float tLen = nearTick == 0f ? 3.8f : (bigTick ? 2.6f : 1.7f);
                                        if (arcDist < 1.1f && dist >= arcR - 0.5f && dist <= arcR + tLen)
                                        {
                                            float tc = Smooth(0.85f, 0.2f, arcDist);
                                            Vector3 tCol = nearTick == 0f ? ColCyan : ColGrid;
                                            BlendPixel(ref sr, ref sg, ref sbCol, tCol.X, tCol.Y, tCol.Z, tc * (bigTick ? 0.85f : 0.45f));
                                        }
                                    }
                                }

                                // Ponteiro triangular preso à inclinação aparente.
                                float ptrAng = Math.Clamp(rollRad, -maxBankRad, maxBankRad);
                                float tPtr = (arcR - 0.8f - dist) / ptrLen;
                                if (tPtr >= -0.05f && tPtr <= 1.05f)
                                {
                                    float sideDist = MathF.Abs(ang - ptrAng) * dist;
                                    float maxSide = MathF.Max(0f, tPtr) * ptrHalfW;
                                    float ptrCov = Smooth(maxSide + 0.65f, maxSide - 0.55f, sideDist)
                                                 * Smooth(-0.04f, 0.08f, tPtr)
                                                 * Smooth(1.04f, 0.90f, tPtr);
                                    Vector3 pCol = rollOk ? ColNominal : ColAmber;
                                    BlendPixel(ref sr, ref sg, ref sbCol, pCol.X, pCol.Y, pCol.Z, ptrCov);
                                }
                            }

                            // Vetor animado de deriva (shaft + seta preenchida).
                            if (drawDrift)
                            {
                                float dShaft = DistToSegment(x, y, driftStart.X, driftStart.Y, driftTip.X, driftTip.Y);
                                float dHeadL = DistToSegment(x, y, driftTip.X, driftTip.Y, driftWingL.X, driftWingL.Y);
                                float dHeadR = DistToSegment(x, y, driftTip.X, driftTip.Y, driftWingR.X, driftWingR.Y);
                                float dArrow = MathF.Min(dShaft, MathF.Min(dHeadL, dHeadR));
                                if (dArrow < 3.0f)
                                {
                                    BlendPixel(ref sr, ref sg, ref sbCol, driftCol.X, driftCol.Y, driftCol.Z, MathF.Exp(-dArrow * 0.9f) * 0.25f);
                                    BlendPixel(ref sr, ref sg, ref sbCol, driftCol.X, driftCol.Y, driftCol.Z, Smooth(1.35f, 0.35f, dArrow));
                                }
                            }

                            // Retículo fixo do submarino + colchetes de tolerância de pitch.
                            float absDx = MathF.Abs(dx);
                            float absDy = MathF.Abs(dy);

                            if (absDy <= tolHalfH + 1.0f && absDx >= gateX - 4.0f && absDx <= gateX + 1.2f)
                            {
                                float gVert = Smooth(0.85f, 0.2f, MathF.Abs(absDx - gateX));
                                float gCap = Smooth(0.85f, 0.2f, MathF.Abs(absDy - tolHalfH)) * Smooth(gateX + 0.6f, gateX - 3.2f, absDx);
                                float gCov = MathF.Max(gVert * Smooth(tolHalfH + 0.5f, tolHalfH - 0.5f, absDy), gCap);
                                Vector3 gCol = (pitchOk && rollOk) ? ColNominal : ColGrid;
                                BlendPixel(ref sr, ref sg, ref sbCol, gCol.X, gCol.Y, gCol.Z, gCov * 0.85f);
                            }

                            if (absDx >= wingInner - 0.6f && absDx <= wingOuter + 0.6f && absDy < 1.8f)
                            {
                                float wCov = Smooth(1.25f, 0.35f, absDy) * Smooth(wingOuter + 0.5f, wingOuter - 0.5f, absDx) * Smooth(wingInner - 0.5f, wingInner + 0.5f, absDx);
                                BlendPixel(ref sr, ref sg, ref sbCol, reticleCol.X, reticleCol.Y, reticleCol.Z, wCov);
                            }
                            if (MathF.Abs(absDx - wingInner) < 1.4f && dy >= -0.6f && dy <= 4.2f)
                            {
                                float tipCov = Smooth(1.1f, 0.3f, MathF.Abs(absDx - wingInner)) * Smooth(4.0f, 3.2f, dy);
                                BlendPixel(ref sr, ref sg, ref sbCol, reticleCol.X, reticleCol.Y, reticleCol.Z, tipCov);
                            }
                            if (dist < 2.6f)
                            {
                                float dotCov = Smooth(1.9f, 0.7f, dist);
                                BlendPixel(ref sr, ref sg, ref sbCol, reticleCol.X, reticleCol.Y, reticleCol.Z, dotCov);
                            }

                            // Sombreamento 3D da cúpula de vidro + brilho especular superior esquerdo.
                            float nr = Math.Clamp(dist * invR, 0f, 1f);
                            float nz = MathF.Sqrt(MathF.Max(0f, 1f - nr * nr));
                            float domeShade = 0.64f + 0.36f * nz;
                            sr *= domeShade;
                            sg *= domeShade;
                            sbCol *= domeShade;

                            float ndl = MathF.Max(0f, (dx * invR) * -0.42f + (dy * invR) * -0.48f + nz * 0.77f);
                            float spec = MathF.Pow(ndl, 16f) * 0.20f;
                            sr += spec * 200f;
                            sg += spec * 235f;
                            sbCol += spec * 255f;

                            // Sombra interna suave da borda do bisel (oclusão ambiente).
                            float rimAO = Smooth(R - 4.2f, R, dist) * 0.42f;
                            sr *= 1f - rimAO;
                            sg *= 1f - rimAO;
                            sbCol *= 1f - rimAO;

                            BlendPixel(ref r, ref g, ref b, sr, sg, sbCol, sphereCov);
                        }
                    }

                    // 3. Barras verticais de trim (PITCH à esquerda, TORQUE/DRIFT à direita).
                    if (showSideBars && MathF.Abs(dy) <= barHalfH + 3.0f)
                    {
                        if (MathF.Abs(x - leftBarX) <= barHalfW + 4.5f)
                        {
                            DrawVerticalGaugePixel(
                                ref r, ref g, ref b,
                                x, y, leftBarX, cy, barHalfW, barHalfH,
                                pitchTolPx, pitchMarkerY,
                                pitchOk ? ColNominal : ColCyan);
                        }

                        if (MathF.Abs(x - rightBarX) <= barHalfW + 4.5f)
                        {
                            Vector3 dCol = driftOk ? ColNominal : (absDrift >= 4.0f ? ColDriftHigh : ColAmber);
                            DrawVerticalGaugePixel(
                                ref r, ref g, ref b,
                                x, y, rightBarX, cy, barHalfW, barHalfH,
                                driftTolPx, driftMarkerY,
                                dCol);
                        }
                    }

                    // 4. Tubo de vidro de escorregamento (slip-skid) + bolha esférica.
                    if (MathF.Abs(y - tubeCy) <= tubeRad + 1.5f && MathF.Abs(dx) <= tubeHalfLen + tubeRad + 1.5f)
                    {
                        float cdx = MathF.Max(MathF.Abs(dx) - tubeHalfLen, 0f);
                        float cdy = y - tubeCy;
                        float capsuleDist = MathF.Sqrt(cdx * cdx + cdy * cdy) - tubeRad;
                        float tubeCov = Smooth(0.6f, -0.6f, capsuleDist);
                        if (tubeCov > 0f)
                        {
                            BlendPixel(ref r, ref g, ref b, ColTrackBg.X, ColTrackBg.Y, ColTrackBg.Z, tubeCov * 0.92f);
                            float borderCov = Smooth(1.0f, 0.2f, MathF.Abs(capsuleDist + 0.35f));
                            BlendPixel(ref r, ref g, ref b, BezelInner.X, BezelInner.Y, BezelInner.Z, borderCov * 0.65f);

                            // Marcas de centro.
                            float mCov = Smooth(0.75f, 0.15f, MathF.Abs(MathF.Abs(dx) - tubeRad * 1.15f));
                            BlendPixel(ref r, ref g, ref b, ColGrid.X, ColGrid.Y, ColGrid.Z, tubeCov * mCov * 0.72f);

                            // Bolha sombreada com brilho especular.
                            float bdx = x - slipBallX;
                            float bdy = y - tubeCy;
                            float bd = MathF.Sqrt(bdx * bdx + bdy * bdy);
                            float bRad = tubeRad * 0.76f;
                            if (bd < bRad + 0.8f)
                            {
                                Vector3 bCol = highAccel && !dampActive ? ColAmber : ColCyan;
                                float bCov = Smooth(bRad + 0.55f, bRad - 0.55f, bd);
                                float bShade = 0.72f + 0.28f * MathF.Sqrt(MathF.Max(0f, 1f - (bd * bd) / (bRad * bRad)));
                                float br = bCol.X * bShade;
                                float bg = bCol.Y * bShade;
                                float bb = bCol.Z * bShade;
                                if (bdx < 0f && bdy < 0f)
                                {
                                    float hl = Smooth(bRad * 0.55f, 0.1f, MathF.Sqrt((bdx + bRad * 0.3f) * (bdx + bRad * 0.3f) + (bdy + bRad * 0.3f) * (bdy + bRad * 0.3f)));
                                    br += hl * 85f;
                                    bg += hl * 85f;
                                    bb += hl * 85f;
                                }
                                BlendPixel(ref r, ref g, ref b, br, bg, bb, bCov * tubeCov);
                            }
                        }
                    }

                    // 5. Barra de estabilização / travamento no rodapé.
                    if (y >= settleTop)
                    {
                        r = ColTrackBg.X;
                        g = ColTrackBg.Y;
                        b = ColTrackBg.Z;
                        if (x <= settleFillW && settleFillW > 0.5f)
                        {
                            Vector3 fCol = (_isClamping || _settleProgress >= 0.85f) ? ColNominal : ColCyan;
                            float edgeGlow = Smooth(8f, 0f, settleFillW - x) * 0.35f;
                            r = fCol.X + edgeGlow * 90f;
                            g = fCol.Y + edgeGlow * 90f;
                            b = fCol.Z + edgeGlow * 90f;
                        }
                    }

                    _adiPixels[rowOffset + px] = new Color(
                        (byte)Math.Clamp(r, 0f, 255f),
                        (byte)Math.Clamp(g, 0f, 255f),
                        (byte)Math.Clamp(b, 0f, 255f),
                        (byte)255);
                }
            }
        }

        private static void DrawVerticalGaugePixel(
            ref float r,
            ref float g,
            ref float b,
            float x,
            float y,
            float barX,
            float cy,
            float barHalfW,
            float barHalfH,
            float tolHalfPx,
            float markerY,
            Vector3 markerCol)
        {
            float absX = MathF.Abs(x - barX);
            float absY = MathF.Abs(y - cy);

            if (absX <= barHalfW + 0.8f && absY <= barHalfH + 0.8f)
            {
                float boxCov = Smooth(barHalfW + 0.5f, barHalfW - 0.5f, absX)
                             * Smooth(barHalfH + 0.5f, barHalfH - 0.5f, absY);
                BlendPixel(ref r, ref g, ref b, ColTrackBg.X, ColTrackBg.Y, ColTrackBg.Z, boxCov * 0.90f);

                if (absY <= tolHalfPx)
                {
                    float zCov = Smooth(tolHalfPx + 0.5f, tolHalfPx - 0.5f, absY);
                    BlendPixel(ref r, ref g, ref b, ColNominal.X, ColNominal.Y, ColNominal.Z, boxCov * zCov * 0.42f);
                }

                // Linha central de zero.
                float zeroCov = Smooth(0.7f, 0.1f, absY);
                BlendPixel(ref r, ref g, ref b, ColNominal.X, ColNominal.Y, ColNominal.Z, boxCov * zeroCov * 0.72f);

                // Borda discreta.
                float edgeX = Smooth(0.75f, 0.15f, MathF.Abs(absX - barHalfW));
                float edgeY = Smooth(0.75f, 0.15f, MathF.Abs(absY - barHalfH));
                BlendPixel(ref r, ref g, ref b, BezelInner.X, BezelInner.Y, BezelInner.Z, boxCov * MathF.Max(edgeX, edgeY) * 0.6f);
            }

            // Agulha horizontal brilhante marcando a posição atual do eixo.
            float dyM = MathF.Abs(y - markerY);
            if (dyM < 2.2f && absX <= barHalfW + 2.8f)
            {
                float mCov = Smooth(1.55f, 0.45f, dyM) * Smooth(barHalfW + 2.6f, barHalfW + 1.4f, absX);
                BlendPixel(ref r, ref g, ref b, markerCol.X, markerCol.Y, markerCol.Z, mCov);
            }
        }

        private static void BlendPixel(ref float r, ref float g, ref float b, float tr, float tg, float tb, float alpha)
        {
            if (alpha <= 0f) return;
            if (alpha >= 1f)
            {
                r = tr;
                g = tg;
                b = tb;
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

        private static float SnapZero(float value, float epsilon = 0.05f)
            => MathF.Abs(value) < epsilon ? 0f : value;

        private void GetLayout(
            Rectangle canvas,
            out Rectangle horizonRect,
            out float dialRadius,
            out Rectangle lockBtn)
        {
            int pad = Si(6);
            int btnH = Si(22);
            int btnY = canvas.Bottom - pad - btnH;

            float maxByWidth = (canvas.Width / 3f) * 0.40f;
            dialRadius = Math.Min(
                Math.Clamp(canvas.Height * 0.095f, S(14.5f), S(24f)),
                Math.Max(S(13f), maxByWidth));

            float dialBottomReserve = dialRadius + S(15f);
            float dialY = btnY - S(7f) - dialBottomReserve;
            float dialTop = dialY - dialRadius - S(11f);
            int horizonHeight = Math.Max(Si(64), (int)(dialTop - (canvas.Y + pad) - Si(4)));

            horizonRect = new Rectangle(canvas.X + pad, canvas.Y + pad, canvas.Width - pad * 2, horizonHeight);

            float spacing = canvas.Width / 3f;
            _dialCenters[0] = new Vector2(canvas.X + spacing * 0.5f, dialY);
            _dialCenters[1] = new Vector2(canvas.X + spacing * 1.5f, dialY);
            _dialCenters[2] = new Vector2(canvas.X + spacing * 2.5f, dialY);

            lockBtn = new Rectangle(canvas.X + Si(24), btnY, canvas.Width - Si(48), btnH);
        }
    }
}
#endif