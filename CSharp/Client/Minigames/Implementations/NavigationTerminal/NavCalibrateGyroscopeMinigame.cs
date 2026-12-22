#if CLIENT
using System;
using System.Globalization;
using Barotrauma;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using RepairTasksEvolved.Client.UI;
using RepairTasksEvolved.Config;
using RepairTasksEvolved.Core;

namespace RepairTasksEvolved.Client.Minigames.Implementations.NavigationTerminal
{
    public sealed partial class NavCalibrateGyroscopeMinigame : RepairMinigameBase, IDisposable
    {
        private const int DialTorque = 0;
        private const int DialPitch = 1;
        private const int DialRoll = 2;

        private const float MaxAngleDeg = 25f;
        private const float MaxTorqueDegPerMin = 10f;
        private const float DriftVisualTimeScale = 0.28f;
        private const float HighAccelThreshold = 5.5f;

        private const float DampDurationSec = 1.8f;
        private const float DampCooldownSec = 3.0f;

        private const int MaxTexWidth = 640;
        private const int MaxTexHeight = 400;
        private const int MinTexSize = 16;

        // Cache estático double-buffered para o ADI.
        private static GraphicsDevice? _adiDevice;
        private static readonly Texture2D?[] _adiTextures = new Texture2D?[2];
        private static Color[]? _adiPixels;
        private static int _adiTexW;
        private static int _adiTexH;
        private static int _adiBufIndex;
        private static NavCalibrateGyroscopeMinigame? _adiLastOwner;

        // Cache estático apenas para o fundo (cápsula + safezone verde) das barras verticais.
        // Slot 0 = não alinhado, Slot 1 = alinhado (evita thrashing entre Pitch e Roll).
        private static GraphicsDevice? _barBgDevice;
        private static readonly Texture2D?[] _barBgTextures = new Texture2D?[2];
        private static Color[]? _barBgPixels;
        private static int _barBgTexW;
        private static int _barBgTexH;
        private static int _barBgBaseHash;
        private static int _barBgBuiltMask;

        private float _pitchOffsetDeg;
        private float _rollOffsetDeg;
        private float _driftRateDegPerMin;
        private float _counterTorqueDegPerMin;
        private float _driftAxisRad;

        private float _displayPitchDeg;
        private float _displayRollDeg;
        private float _smoothApparentPitch;
        private float _smoothApparentRoll;
        private Vector2 _smoothedAccel;

        private float _elapsed;
        private float _settleProgress;
        private float _clampTimer;
        private float _slipFlashTimer;
        private float _shakeTimer;
        private float _dampTimer;
        private float _dampCooldown;
        private bool _isClamping;
        private float _clampTotalDuration = 0.45f;

        public override RepairSessionOutcome? OverlayFeedbackOutcome => _isClamping
            ? RepairSessionOutcome.Success
            : base.OverlayFeedbackOutcome;

        public override float OverlayFeedbackProgress => _isClamping
            ? Math.Clamp(1f - _clampTimer / Math.Max(0.15f, _clampTotalDuration), 0f, 1f)
            : base.OverlayFeedbackProgress;
        private bool _isFailed;

        // Caches de texto e localização.
        private int _lastPitchDeci = int.MinValue;
        private int _lastRollDeci = int.MinValue;
        private int _lastTorqueDeci = int.MinValue;
        private int _lastDriftDeci = int.MinValue;
        private string _pitchText = "P:0.0°";
        private string _rollText = "R:0.0°";
        private string _driftText = "D:0.0°/M";
        private string _pitchDialText = "0.0°";
        private string _rollDialText = "0.0°";
        private string _torqueDialText = "0.0";

        private string _txtDialPitch = "PITCH";
        private string _txtDialTorque = "TORQUE";
        private string _txtDialRoll = "ROLL";
        private string _txtClamping = "CLAMPING...";
        private string _txtSlip = "GIMBAL SLIP";
        private string _txtLockOk = "LOCK";
        private string _txtLock = "LOCK";

        // Caches para invalidar a rasterização SDF do ADI.
        private bool _adiDirty = true;
        private float _lastRenderPitch;
        private float _lastRenderRoll;
        private float _lastRenderDrift;
        private float _lastRenderSettle;
        private float _lastRenderAnimTime;
        private float _lastRenderDamp;
        private int _lastRenderFlags = -1;

        // Cache de layout.
        private Rectangle _lastLayoutCanvas = Rectangle.Empty;
        private float _lastLayoutScale = -1f;
        private Rectangle _layoutHorizonRect = Rectangle.Empty;
        private Rectangle _layoutPitchBarRect = Rectangle.Empty;
        private Rectangle _layoutRollBarRect = Rectangle.Empty;
        private float _layoutDialRadius;
        private Rectangle _layoutLockBtn = Rectangle.Empty;
        private readonly Vector2[] _dialCenters = new Vector2[3];
        private Action<int, int>? _stepDialAction;

        // Paleta neutra/quente alinhada ao estilo vanilla do Barotrauma.
        private static readonly Vector3 BezelOuter = new(32f, 36f, 36f);
        private static readonly Vector3 BezelInner = new(68f, 70f, 64f);
        private static readonly Vector3 SkyColorTop = new(12f, 20f, 26f);
        private static readonly Vector3 SkyColorHor = new(20f, 32f, 38f);
        private static readonly Vector3 SeaColorHor = new(24f, 34f, 36f);
        private static readonly Vector3 SeaColorBot = new(10f, 16f, 18f);
        private static readonly Vector3 SeaColorAligned = new(22f, 46f, 34f);
        private static readonly Vector3 SeaColorSlip = new(56f, 22f, 20f);

        private static readonly Vector3 ColNominal = new(115f, 198f, 132f);
        private static readonly Vector3 ColVanilla = new(228f, 217f, 167f);
        private static readonly Vector3 ColAmber = new(218f, 174f, 92f);
        private static readonly Vector3 ColSlipRed = new(212f, 86f, 76f);
        private static readonly Vector3 ColGrid = new(146f, 152f, 138f);

        private static readonly Color VanillaFallback = new(228, 217, 167, 255);
        private static readonly Color SlipRed = new(212, 86, 76);

        private float ResidualDrift => _driftRateDegPerMin + _counterTorqueDegPerMin;
        private float AngleToleranceDeg => MathHelper.Lerp(
            ModBalanceConfig.Minigames.NavGyroscope.AngleToleranceLowSkillDeg,
            ModBalanceConfig.Minigames.NavGyroscope.AngleToleranceHighSkillDeg,
            Context.EffectiveSkillFactor);
        private float DriftToleranceDegPerMin => MathHelper.Lerp(
            ModBalanceConfig.Minigames.NavGyroscope.DriftToleranceLowSkillDegPerMin,
            ModBalanceConfig.Minigames.NavGyroscope.DriftToleranceHighSkillDegPerMin,
            Context.EffectiveSkillFactor);

        protected override void OnInitialize()
        {
            _txtDialPitch = T("rte.ui.nav_gyro.dial_pitch", "PITCH");
            _txtDialTorque = T("rte.ui.nav_gyro.dial_torque", "TORQUE");
            _txtDialRoll = T("rte.ui.nav_gyro.dial_roll", "ROLL");
            _txtClamping = T("rte.ui.nav_gyro.clamping", "CLAMPING...");
            _txtSlip = T("rte.ui.nav_gyro.slip", "GIMBAL SLIP");
            _txtLockOk = T("rte.ui.nav_gyro.lock_ok", "LOCK");
            _txtLock = T("rte.ui.nav_gyro.lock", "LOCK");

            _pitchOffsetDeg = (Rng.Next(0, 2) == 0 ? -1f : 1f) * Rng.Next(7, 16);
            _rollOffsetDeg = (Rng.Next(0, 2) == 0 ? -1f : 1f) * Rng.Next(7, 16);
            _driftRateDegPerMin = (Rng.Next(0, 2) == 0 ? -1f : 1f) * (Rng.Next(5, 16) * 0.5f);
            _counterTorqueDegPerMin = 0f;

            int quadrant = Rng.Next(0, 4);
            float localDeg = 20f + (float)(Rng.NextDouble() * 50.0);
            _driftAxisRad = MathHelper.ToRadians(quadrant * 90f + localDeg);

            _displayPitchDeg = _pitchOffsetDeg;
            _displayRollDeg = _rollOffsetDeg;
            _smoothApparentPitch = _pitchOffsetDeg;
            _smoothApparentRoll = _rollOffsetDeg;
            _smoothedAccel = Vector2.Zero;

            _elapsed = 0f;
            _settleProgress = 0f;
            _clampTimer = 0f;
            _slipFlashTimer = 0f;
            _shakeTimer = 0f;
            _dampTimer = 0f;
            _dampCooldown = 0f;
            _isClamping = false;
            _isFailed = false;

            _lastPitchDeci = int.MinValue;
            _lastRollDeci = int.MinValue;
            _lastTorqueDeci = int.MinValue;
            _lastLayoutCanvas = Rectangle.Empty;
            _lastLayoutScale = -1f;
            _adiDirty = true;
            _stepDialAction ??= StepDial;
            StatusReadout = string.Empty;

            UpdateReadoutCaches();
        }

        public void Dispose()
        {
            if (ReferenceEquals(_adiLastOwner, this))
            {
                _adiLastOwner = null;
            }
        }

        public override void Update(float deltaTime, Rectangle canvasRect, Vector2 mousePos)
        {
            if (_isFailed || PendingOutcome.HasValue) return;

            float dt = Math.Clamp(deltaTime, 0f, 0.1f);
            _elapsed += dt;

            if (_slipFlashTimer > 0f) _slipFlashTimer = MathF.Max(0f, _slipFlashTimer - dt);
            if (_shakeTimer > 0f) _shakeTimer = MathF.Max(0f, _shakeTimer - dt);
            if (_dampTimer > 0f) _dampTimer = MathF.Max(0f, _dampTimer - dt);
            if (_dampCooldown > 0f) _dampCooldown = MathF.Max(0f, _dampCooldown - dt);

            if (!_isClamping && _stepDialAction != null)
            {
                UpdateDialDrag(mousePos, _stepDialAction);
            }

            Vector2 rawAccel = Context?.MotionTracker?.LinearAcceleration ?? Vector2.Zero;
            float accelAlpha = 1f - MathF.Exp(-6.5f * dt);
            _smoothedAccel = Vector2.Lerp(_smoothedAccel, rawAccel, accelAlpha);
            float accelMag = _smoothedAccel.Length();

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

            bool driftOk = IsDriftAligned();
            bool dampActive = _dampTimer > 0f;
            float dampScale = dampActive ? 0.25f : 1.0f;
            float driftNutation = (driftOk || _isClamping)
                ? 0f
                : MathF.Sin(_elapsed * 7.5f) * Math.Clamp((MathF.Abs(ResidualDrift) - DriftToleranceDegPerMin) * 0.20f, 0f, 1.2f) * dampScale;

            float targetApparentPitch = _displayPitchDeg + Math.Clamp(_smoothedAccel.Y * 0.35f * dampScale, -5f, 5f) + driftNutation;
            float targetApparentRoll = _displayRollDeg + Math.Clamp(_smoothedAccel.X * 0.35f * dampScale, -5f, 5f) + driftNutation * 0.65f;

            // Suavização no passo de simulação (evita degraus e oscilações de Draw).
            float smoothAlpha = 1f - MathF.Exp(-36f * dt);
            _smoothApparentPitch = MathHelper.Lerp(_smoothApparentPitch, targetApparentPitch, smoothAlpha);
            _smoothApparentRoll = MathHelper.Lerp(_smoothApparentRoll, targetApparentRoll, smoothAlpha);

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
            if (button != MinigameMouseButton.Left || _isClamping || _isFailed || PendingOutcome.HasValue) return;

            EnsureLayout(canvasRect);
            if (TryBeginDialDrag(mousePos, _dialCenters, _layoutDialRadius)) return;

            if (UiGeometry.ContainsPoint(_layoutLockBtn, mousePos))
            {
                OnConfirmShortcut();
                return;
            }

            if (_dampCooldown <= 0f)
            {
                Rectangle inner = GetInnerRect(_layoutHorizonRect);
                if (inner.Width >= MinTexSize && inner.Height >= MinTexSize)
                {
                    ComputeAdiMetrics(inner.Width, inner.Height, out float cx, out float cy, out _, out _, out float rOut);
                    if (UiGeometry.IsPointInCircle(mousePos, new Vector2(inner.X + cx, inner.Y + cy), rOut))
                    {
                        _dampTimer = DampDurationSec;
                        _dampCooldown = DampCooldownSec;
                        _adiDirty = true;
                        Context.Audio.PlayDialTick();
                    }
                }
            }
        }

        public override void OnMouseScroll(int scrollDelta, Vector2 mousePos, Rectangle canvasRect)
        {
            if (_isClamping || _isFailed || PendingOutcome.HasValue) return;

            EnsureLayout(canvasRect);
            HandleDialScroll(scrollDelta, mousePos, _dialCenters, _layoutDialRadius, StepDial);
        }

        protected override void OnConfirmShortcut()
        {
            if (_isClamping || _isFailed || PendingOutcome.HasValue) return;

            if (IsGyroAligned())
            {
                _isClamping = true;
                _clampTotalDuration = _settleProgress >= 0.85f ? 0.44f : 0.52f;
                _clampTimer = _clampTotalDuration;
                _adiDirty = true;
                Context.Audio.PlayBeepSuccess();
            }
            else
            {
                RegisterFailure();
            }
        }

        private void RegisterFailure()
        {
            if (_isFailed || IsEndingTransition) return;

            _isFailed = true;
            _settleProgress = 0f;
            _slipFlashTimer = 0.65f;
            _shakeTimer = 0.28f;
            _adiDirty = true;
            StatusReadout = _txtSlip;
            TriggerFailureTransition(0.48f, playAudio: true);
        }

        private void StepDial(int dial, int steps)
        {
            if (_isClamping || _isFailed || steps == 0) return;

            bool fine = IsFineMode();
            switch (dial)
            {
                case DialTorque:
                    _counterTorqueDegPerMin = Math.Clamp(_counterTorqueDegPerMin + steps * (fine ? 0.25f : 0.5f), -MaxTorqueDegPerMin, MaxTorqueDegPerMin);
                    break;
                case DialPitch:
                    _pitchOffsetDeg = Math.Clamp(_pitchOffsetDeg + steps * (fine ? 0.25f : 1.0f), -MaxAngleDeg, MaxAngleDeg);
                    break;
                case DialRoll:
                    _rollOffsetDeg = Math.Clamp(_rollOffsetDeg + steps * (fine ? 0.25f : 1.0f), -MaxAngleDeg, MaxAngleDeg);
                    break;
            }

            Context.Audio.PlayDialTick();
        }

        private bool IsPitchAligned() => MathF.Abs(_pitchOffsetDeg) <= AngleToleranceDeg;
        private bool IsRollAligned() => MathF.Abs(_rollOffsetDeg) <= AngleToleranceDeg;
        private bool IsDriftAligned() => MathF.Abs(ResidualDrift) <= DriftToleranceDegPerMin;
        private bool IsGyroAligned() => IsPitchAligned() && IsRollAligned() && IsDriftAligned();

        private static Color GetVanillaTextColor()
        {
            Color c = GUIStyle.TextColorNormal;
            return c != default ? c : VanillaFallback;
        }

        private void UpdateReadoutCaches()
        {
            float displayPitch = SnapZero(_pitchOffsetDeg);
            int pitchDeci = (int)MathF.Round(displayPitch * 10f);
            if (pitchDeci != _lastPitchDeci)
            {
                _lastPitchDeci = pitchDeci;
                string formatted = displayPitch.ToString("+0.0;-0.0;0.0", CultureInfo.InvariantCulture) + "°";
                _pitchText = "P:" + formatted;
                _pitchDialText = formatted;
            }

            float displayRoll = SnapZero(_rollOffsetDeg);
            int rollDeci = (int)MathF.Round(displayRoll * 10f);
            if (rollDeci != _lastRollDeci)
            {
                _lastRollDeci = rollDeci;
                string formatted = displayRoll.ToString("+0.0;-0.0;0.0", CultureInfo.InvariantCulture) + "°";
                _rollText = "R:" + formatted;
                _rollDialText = formatted;
            }

            float displayTorque = SnapZero(_counterTorqueDegPerMin);
            int torqueDeci = (int)MathF.Round(displayTorque * 10f);
            if (torqueDeci != _lastTorqueDeci)
            {
                _lastTorqueDeci = torqueDeci;
                _torqueDialText = displayTorque.ToString("+0.0;-0.0;0.0", CultureInfo.InvariantCulture);
            }

            float displayDrift = SnapZero(ResidualDrift);
            int driftDeci = (int)MathF.Round(displayDrift * 10f);
            if (driftDeci != _lastDriftDeci)
            {
                _lastDriftDeci = driftDeci;
                _driftText = "D:" + displayDrift.ToString("+0.0;-0.0;0.0", CultureInfo.InvariantCulture) + "°/M";
            }
        }
    }
}
#endif
