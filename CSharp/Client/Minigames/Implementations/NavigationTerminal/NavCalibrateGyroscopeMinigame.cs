#if CLIENT
using System;
using System.Globalization;
using Barotrauma;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using RepairTasksEvolved.Client.UI;
using RepairTasksEvolved.Config;

namespace RepairTasksEvolved.Client.Minigames.Implementations.NavigationTerminal
{
    public sealed class NavCalibrateGyroscopeMinigame : RepairMinigameBase, IDisposable
    {
        private const int DialPitch = 0;
        private const int DialTorque = 1;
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
        private bool _isFailed;

        // Caches de texto e localização.
        private int _lastPitchDeci = int.MinValue;
        private int _lastRollDeci = int.MinValue;
        private int _lastTorqueDeci = int.MinValue;
        private string _pitchText = "P:0.0°";
        private string _rollText = "R:0.0°";
        private string _pitchDialText = "0.0°";
        private string _rollDialText = "0.0°";
        private string _torqueDialText = "0.0";

        private string _txtDialPitch = "PITCH";
        private string _txtDialTorque = "TORQUE";
        private string _txtDialRoll = "ROLL";
        private string _txtClamping = "CLAMPING...";
        private string _txtSlip = "GIMBAL SLIP";
        private string _txtLockOk = "LOCK GIMBAL";
        private string _txtLock = "LOCK GIMBAL";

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
            _txtLockOk = T("rte.ui.nav_gyro.lock_ok", "LOCK GIMBAL");
            _txtLock = T("rte.ui.nav_gyro.lock", "LOCK GIMBAL");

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
            if (TryBeginDialDrag(mousePos, _dialCenters, _layoutDialRadius))
            {
                return;
            }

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
                _clampTimer = _settleProgress >= 0.85f ? 0.14f : 0.34f;
                _adiDirty = true;
                Context.Audio.PlayDialTick();
            }
            else
            {
                RegisterFailure();
            }
        }

        private void RegisterFailure()
        {
            if (_isFailed) return;

            _isFailed = true;
            _settleProgress = 0f;
            _slipFlashTimer = 0.65f;
            _shakeTimer = 0.28f;
            _adiDirty = true;
            StatusReadout = _txtSlip;
            Context.Audio.PlayDialTick();
            CompleteFailure();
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
        }

        public override void Draw(SpriteBatch sb, Rectangle canvasRect, Vector2 mousePos)
        {
            EnsureLayout(canvasRect);

            bool pitchOk = IsPitchAligned();
            bool rollOk = IsRollAligned();
            bool driftOk = IsDriftAligned();
            bool aligned = pitchOk && rollOk && driftOk;
            bool slipActive = _slipFlashTimer > 0f || _isFailed;
            bool dampActive = _dampTimer > 0f;
            bool highAccel = _smoothedAccel.Length() > HighAccelThreshold;

            Color vanillaText = GetVanillaTextColor();

            Vector2 shake = Vector2.Zero;
            if (_shakeTimer > 0f)
            {
                float k = _shakeTimer / 0.28f;
                shake = new Vector2(
                    MathF.Sin(_elapsed * 78f) * S(3f) * k,
                    MathF.Cos(_elapsed * 64f) * S(1.5f) * k);
            }

            Rectangle drawHorizon = new Rectangle(
                _layoutHorizonRect.X + (int)MathF.Round(shake.X),
                _layoutHorizonRect.Y + (int)MathF.Round(shake.Y),
                _layoutHorizonRect.Width,
                _layoutHorizonRect.Height);

            Rectangle inner = GetInnerRect(drawHorizon);

            if (inner.Width >= MinTexSize && inner.Height >= MinTexSize)
            {
                DrawAdiTexture(
                    sb,
                    inner,
                    _smoothApparentPitch,
                    _smoothApparentRoll,
                    pitchOk,
                    rollOk,
                    driftOk,
                    aligned,
                    slipActive,
                    dampActive,
                    highAccel);
            }

            // Barras verticais: fundo SDF cacheado + linha fina contínua.
            DrawAxisBar(sb, _layoutPitchBarRect, _smoothApparentPitch, pitchOk, slipActive);
            DrawAxisBar(sb, _layoutRollBarRect, _smoothApparentRoll, rollOk, slipActive);

            // Pitch e Roll no canto superior esquerdo.
            float textScale = Math.Clamp(0.66f * Scale, 0.58f * Scale, 0.76f * Scale);
            int lineH = Math.Max(10, (int)MathF.Round(11f * Scale));

            int leftTextX = canvasRect.X + Si(6);
            int leftTextY = canvasRect.Y + Si(4);
            MinigameRenderHelpers.DrawLeftText(
                sb,
                _pitchText,
                new Vector2(leftTextX, leftTextY),
                pitchOk ? MinigameRenderHelpers.NominalGreen : vanillaText,
                textScale);
            MinigameRenderHelpers.DrawLeftText(
                sb,
                _rollText,
                new Vector2(leftTextX, leftTextY + lineH),
                rollOk ? MinigameRenderHelpers.NominalGreen : vanillaText,
                textScale);

            // Mostradores rotativos com TORQUE centralizado entre PITCH e ROLL.
            MinigameRenderHelpers.DrawRotaryDial(
                sb,
                _dialCenters[DialPitch],
                _layoutDialRadius,
                (_pitchOffsetDeg + MaxAngleDeg) / (MaxAngleDeg * 2f),
                _txtDialPitch,
                _pitchDialText,
                pitchOk ? MinigameRenderHelpers.NominalGreen : vanillaText,
                ActiveDialIndex == DialPitch);

            MinigameRenderHelpers.DrawRotaryDial(
                sb,
                _dialCenters[DialTorque],
                _layoutDialRadius,
                (_counterTorqueDegPerMin + MaxTorqueDegPerMin) / (MaxTorqueDegPerMin * 2f),
                _txtDialTorque,
                _torqueDialText,
                driftOk ? MinigameRenderHelpers.NominalGreen : vanillaText,
                ActiveDialIndex == DialTorque);

            MinigameRenderHelpers.DrawRotaryDial(
                sb,
                _dialCenters[DialRoll],
                _layoutDialRadius,
                (_rollOffsetDeg + MaxAngleDeg) / (MaxAngleDeg * 2f),
                _txtDialRoll,
                _rollDialText,
                rollOk ? MinigameRenderHelpers.NominalGreen : vanillaText,
                ActiveDialIndex == DialRoll);

            string btnText;
            Color btnColor;
            if (_isClamping)
            {
                btnText = _txtClamping;
                btnColor = MinigameRenderHelpers.NominalGreen;
            }
            else if (slipActive)
            {
                btnText = _txtSlip;
                btnColor = SlipRed;
            }
            else if (aligned)
            {
                btnText = _txtLockOk;
                btnColor = MinigameRenderHelpers.NominalGreen;
            }
            else
            {
                btnText = _txtLock;
                btnColor = vanillaText;
            }

            MinigameRenderHelpers.DrawActionButton(sb, _layoutLockBtn, btnText, mousePos, btnColor);
        }

        private void DrawAxisBar(
            SpriteBatch sb,
            Rectangle barRect,
            float angleDeg,
            bool isAligned,
            bool slipActive)
        {
            GraphicsDevice gd = sb.GraphicsDevice;
            if (gd == null || gd.IsDisposed || barRect.Width < 3 || barRect.Height < 20) return;

            int overhang = Math.Max(2, Si(2));
            int texW = Math.Clamp(barRect.Width + overhang * 2 + 2, 12, 48);
            int texH = Math.Clamp(barRect.Height + 4, 24, 480);

            EnsureBarBgTextures(gd, texW, texH);

            int tolCenti = (int)MathF.Round(AngleToleranceDeg * 100f);
            int baseHash = HashCode.Combine(barRect.Width, barRect.Height, tolCenti);
            if (baseHash != _barBgBaseHash)
            {
                _barBgBaseHash = baseHash;
                _barBgBuiltMask = 0;
            }

            int slot = isAligned ? 1 : 0;
            int slotBit = 1 << slot;
            if ((_barBgBuiltMask & slotBit) == 0 && _barBgPixels != null)
            {
                RasterizeBarBackgroundSdf(texW, texH, barRect.Width, barRect.Height, isAligned);
                _barBgTextures[slot]?.SetData(_barBgPixels);
                _barBgBuiltMask |= slotBit;
            }

            Texture2D? bgTex = _barBgTextures[slot];
            if (bgTex != null && !bgTex.IsDisposed)
            {
                Rectangle drawRect = new Rectangle(
                    barRect.Center.X - texW / 2,
                    barRect.Center.Y - texH / 2,
                    texW,
                    texH);
                sb.Draw(bgTex, drawRect, Color.White);
            }

            // Linha flutuante fina (0.75px–1.0px), sem jumps de SetData.
            float halfW = barRect.Width * 0.5f;
            float halfH = barRect.Height * 0.5f;
            float cornerR = Math.Min(halfW, halfH);
            float travelHalfH = Math.Max(1f, halfH - cornerR - 1f);

            float clampedAngle = Math.Clamp(angleDeg, -MaxAngleDeg, MaxAngleDeg);
            float norm = clampedAngle / MaxAngleDeg;
            float centerY = barRect.Center.Y - norm * travelHalfH;
            float centerX = barRect.Center.X;

            float thumbW = barRect.Width + 2f;
            float thumbH = Math.Clamp(S(0.85f), 0.75f, 1.0f);

            Color thumbCol = slipActive
                ? SlipRed
                : (isAligned ? new Color(115, 198, 132) : VanillaFallback);

            Texture2D? px = SharedTextureCache.GetPixelTexture();
            if (px != null)
            {
                sb.Draw(
                    px,
                    new Vector2(centerX, centerY),
                    null,
                    thumbCol,
                    0f,
                    new Vector2(0.5f, 0.5f),
                    new Vector2(thumbW, thumbH),
                    SpriteEffects.None,
                    0f);
            }
        }

        internal static void DisposeStaticTextures()
        {
            DisposeAdiTextures();
            for (int b = 0; b < 2; b++)
            {
                if (_barBgTextures[b] != null && !_barBgTextures[b]!.IsDisposed)
                {
                    _barBgTextures[b]!.Dispose();
                }
                _barBgTextures[b] = null;
            }
            _barBgDevice = null;
            _barBgPixels = null;
            _barBgTexW = 0;
            _barBgTexH = 0;
            _barBgBaseHash = 0;
            _barBgBuiltMask = 0;
        }

        private static void EnsureBarBgTextures(GraphicsDevice gd, int texW, int texH)
        {
            if (ReferenceEquals(_barBgDevice, gd)
                && _barBgTexW == texW
                && _barBgTexH == texH
                && _barBgTextures[0] != null && !_barBgTextures[0]!.IsDisposed
                && _barBgTextures[1] != null && !_barBgTextures[1]!.IsDisposed)
            {
                return;
            }

            for (int b = 0; b < 2; b++)
            {
                if (_barBgTextures[b] != null && !_barBgTextures[b]!.IsDisposed)
                {
                    _barBgTextures[b]!.Dispose();
                }
                _barBgTextures[b] = new Texture2D(gd, texW, texH, false, SurfaceFormat.Color);
            }

            _barBgDevice = gd;
            _barBgTexW = texW;
            _barBgTexH = texH;
            _barBgPixels = new Color[texW * texH];
            _barBgBaseHash = 0;
            _barBgBuiltMask = 0;
        }

        private void RasterizeBarBackgroundSdf(int texW, int texH, int trackW, int trackH, bool isAligned)
        {
            if (_barBgPixels == null) return;

            float cx = texW * 0.5f;
            float cy = texH * 0.5f;

            float halfW = trackW * 0.5f;
            float halfH = trackH * 0.5f;
            float cornerR = Math.Min(halfW, halfH);
            float travelHalfH = Math.Max(1f, halfH - cornerR - 1f);

            float tolRatio = Math.Clamp(AngleToleranceDeg / MaxAngleDeg, 0.08f, 0.35f);
            float safeHalfH = Math.Max(5.5f, travelHalfH * tolRatio);
            float safeHalfW = Math.Max(1.0f, halfW - 1.0f);

            for (int py = 0; py < texH; py++)
            {
                float y = py + 0.5f;
                float dyTrack = MathF.Abs(y - cy);
                int row = py * texW;

                for (int px = 0; px < texW; px++)
                {
                    float x = px + 0.5f;
                    float dxTrack = MathF.Abs(x - cx);

                    float qx = dxTrack - (halfW - cornerR);
                    float qy = dyTrack - (halfH - cornerR);
                    float sdfTrack = MathF.Sqrt(MathF.Max(qx, 0f) * MathF.Max(qx, 0f) + MathF.Max(qy, 0f) * MathF.Max(qy, 0f))
                        + MathF.Min(MathF.Max(qx, qy), 0f)
                        - cornerR;

                    float r = 0f, g = 0f, b = 0f, a = 0f;

                    float trackFill = Smooth(0.6f, -0.6f, sdfTrack);
                    if (trackFill > 0f)
                    {
                        float tr = 12f, tg = 15f, tb = 16f;

                        float sqx = dxTrack - safeHalfW;
                        float sqy = dyTrack - safeHalfH;
                        float sdfSafe = MathF.Max(sqx, sqy);
                        float safeFill = Smooth(0.55f, -0.45f, sdfSafe);
                        if (safeFill > 0f)
                        {
                            BlendPixel(ref tr, ref tg, ref tb, 28f, 74f, 44f, safeFill * 0.55f);
                            float safeBorder = Smooth(0.65f, 0.15f, MathF.Abs(sdfSafe));
                            BlendPixel(ref tr, ref tg, ref tb, ColNominal.X, ColNominal.Y, ColNominal.Z, safeBorder * 0.55f);
                        }

                        BlendOver(ref r, ref g, ref b, ref a, tr, tg, tb, trackFill * 0.90f);
                    }

                    float outlineCov = Smooth(0.95f, 0.3f, MathF.Abs(sdfTrack + 0.45f));
                    if (outlineCov > 0f)
                    {
                        Vector3 bCol = isAligned
                            ? Vector3.Lerp(ColGrid, ColNominal, 0.35f)
                            : new Vector3(76f, 80f, 74f);
                        BlendOver(ref r, ref g, ref b, ref a, bCol.X, bCol.Y, bCol.Z, outlineCov * 0.38f);
                    }

                    _barBgPixels[row + px] = new Color(
                        (byte)Math.Clamp(r, 0f, 255f),
                        (byte)Math.Clamp(g, 0f, 255f),
                        (byte)Math.Clamp(b, 0f, 255f),
                        (byte)Math.Clamp(a * 255f, 0f, 255f));
                }
            }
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

            bool animated = (!driftOk && !_isClamping) || dampActive || (highAccel && !dampActive);
            bool needsRedraw = recreated || _adiDirty || !ReferenceEquals(_adiLastOwner, this)
                || flags != _lastRenderFlags
                || MathF.Abs(apparentPitch - _lastRenderPitch) > 0.04f
                || MathF.Abs(apparentRoll - _lastRenderRoll) > 0.04f
                || MathF.Abs(ResidualDrift - _lastRenderDrift) > 0.02f
                || MathF.Abs(_settleProgress - _lastRenderSettle) > 0.008f
                || MathF.Abs(_dampTimer - _lastRenderDamp) > 0.03f
                || (animated && MathF.Abs(_elapsed - _lastRenderAnimTime) >= 0.033f);

            if (needsRedraw && _adiPixels != null)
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
                _adiTextures[_adiBufIndex]?.SetData(_adiPixels);

                _adiDirty = false;
                _adiLastOwner = this;
                _lastRenderFlags = flags;
                _lastRenderPitch = apparentPitch;
                _lastRenderRoll = apparentRoll;
                _lastRenderDrift = ResidualDrift;
                _lastRenderSettle = _settleProgress;
                _lastRenderAnimTime = _elapsed;
                _lastRenderDamp = _dampTimer;
            }

            Texture2D? adiTex = _adiTextures[_adiBufIndex];
            if (adiTex != null && !adiTex.IsDisposed)
            {
                sb.Draw(adiTex, inner, Color.White);
            }
        }

        private static bool EnsureAdiTextures(GraphicsDevice gd, int texW, int texH)
        {
            if (ReferenceEquals(_adiDevice, gd)
                && _adiTexW == texW
                && _adiTexH == texH
                && _adiTextures[0] != null && !_adiTextures[0]!.IsDisposed
                && _adiTextures[1] != null && !_adiTextures[1]!.IsDisposed)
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
            if (_adiTextures[0] != null && !_adiTextures[0]!.IsDisposed) _adiTextures[0]!.Dispose();
            if (_adiTextures[1] != null && !_adiTextures[1]!.IsDisposed) _adiTextures[1]!.Dispose();
            _adiTextures[0] = null;
            _adiTextures[1] = null;
            _adiPixels = null;
            _adiDevice = null;
            _adiLastOwner = null;
            _adiTexW = 0;
            _adiTexH = 0;
        }

        private static void ComputeAdiMetrics(
            int w,
            int h,
            out float cx,
            out float cy,
            out float radius,
            out float bezelW,
            out float rOut)
        {
            cx = w * 0.5f;
            cy = h * 0.5f;
            float maxOuterR = MathF.Min(w, h) * 0.5f - 2.0f;
            radius = Math.Max(12f, MathF.Max(maxOuterR / 1.13f, maxOuterR - 7.5f));
            bezelW = Math.Clamp(radius * 0.13f, 3.0f, 7.5f);
            radius = Math.Max(8f, MathF.Min(radius, maxOuterR - bezelW));
            rOut = radius + bezelW;
        }

        private static Rectangle GetInnerRect(Rectangle horizonRect)
            => new Rectangle(
                horizonRect.X + 1,
                horizonRect.Y + 1,
                Math.Max(0, horizonRect.Width - 2),
                Math.Max(0, horizonRect.Height - 2));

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
            if (_adiPixels == null) return;

            ComputeAdiMetrics(w, h, out float cx, out float cy, out float R, out float bezelW, out float rOut);
            float invR = 1f / MathF.Max(1f, R);

            float rollRad = MathHelper.ToRadians(apparentRoll);
            float cosR = MathF.Cos(rollRad);
            float sinR = MathF.Sin(rollRad);
            float ppd = (R * 0.78f) / MaxAngleDeg;
            float pitchShift = apparentPitch * ppd;

            float angleTolDeg = AngleToleranceDeg;
            float angleTolRad = MathHelper.ToRadians(angleTolDeg);
            float tolHalfH = Math.Max(2.5f, angleTolDeg * ppd);

            float arcR = R - 3.2f;
            float maxBankRad = MathHelper.ToRadians(30f);
            float ptrLen = Math.Clamp(R * 0.16f, 4.5f, 8.5f);
            float ptrHalfW = ptrLen * 0.62f;

            Vector3 horizonCol = slipActive ? ColSlipRed : (aligned ? ColNominal : ColVanilla);
            Vector3 reticleCol = aligned ? ColNominal : ColVanilla;
            Vector3 seaTint = aligned ? SeaColorAligned : (slipActive ? SeaColorSlip : SeaColorHor);

            bool drawDrift = !driftOk && !_isClamping;
            float absDrift = MathF.Abs(ResidualDrift);
            Vector2 driftStart = Vector2.Zero;
            Vector2 driftTip = Vector2.Zero;
            Vector2 driftWingL = Vector2.Zero;
            Vector2 driftWingR = Vector2.Zero;
            Vector3 driftCol = ColAmber;
            if (drawDrift)
            {
                float sign = ResidualDrift >= 0f ? 1f : -1f;
                Vector2 dir = new Vector2(sign * MathF.Cos(_driftAxisRad), -sign * MathF.Sin(_driftAxisRad));
                Vector2 perp = new Vector2(-dir.Y, dir.X);
                float norm = Math.Clamp(absDrift / 7.5f, 0f, 1f);
                float len = MathHelper.Lerp(R * 0.24f, R * 0.56f, norm);
                driftStart = new Vector2(cx, cy) + dir * Math.Max(5.5f, R * 0.16f);
                driftTip = driftStart + dir * len;
                float head = Math.Clamp(R * 0.14f, 4.0f, 6.5f);
                driftWingL = driftTip - dir * head + perp * (head * 0.62f);
                driftWingR = driftTip - dir * head - perp * (head * 0.62f);
            }

            float wingInner = Math.Max(4.5f, R * 0.15f);
            float wingOuter = Math.Max(12f, R * 0.42f);
            float gateX = wingOuter + Math.Max(3.5f, R * 0.12f);

            float ringRadSq = (rOut + 1.5f) * (rOut + 1.5f);
            float dampRingPulse = dampActive ? (0.5f + 0.5f * MathF.Sin(_elapsed * 9f)) : 0f;
            float accelPulse = (highAccel && !dampActive) ? (0.5f + 0.5f * MathF.Sin(_elapsed * 12f)) : 0f;
            float settleRingR = R + bezelW * 0.55f;
            float settleThreshold = _settleProgress >= 0.999f ? 1.02f : _settleProgress;

            for (int py = 0; py < h; py++)
            {
                float y = py + 0.5f;
                float dy = y - cy;
                float dy2 = dy * dy;
                int rowOffset = py * w;

                for (int px = 0; px < w; px++)
                {
                    float x = px + 0.5f;
                    float dx = x - cx;
                    float dist2 = dx * dx + dy2;

                    float r = 0f, g = 0f, b = 0f, a = 0f;

                    if (dist2 <= ringRadSq)
                    {
                        float dist = MathF.Sqrt(dist2);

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
                                float ringGlow = Smooth(1.6f, 0.2f, MathF.Abs(dist - (R + 1.1f))) * (0.35f + 0.25f * dampRingPulse);
                                BlendPixel(ref br, ref bg, ref bb, ColVanilla.X, ColVanilla.Y, ColVanilla.Z, ringGlow);
                            }
                            else if (highAccel)
                            {
                                float warnGlow = Smooth(1.8f, 0.3f, MathF.Abs(dist - (rOut - 1.1f))) * (0.28f + 0.22f * accelPulse);
                                BlendPixel(ref br, ref bg, ref bb, ColAmber.X, ColAmber.Y, ColAmber.Z, warnGlow);
                            }

                            if (_settleProgress > 0.005f)
                            {
                                float arcNorm = MathF.Abs(MathF.Atan2(dx, -dy)) / MathF.PI;
                                float ringMask = Smooth(1.35f, 0.35f, MathF.Abs(dist - settleRingR));
                                float arcMask = Smooth(settleThreshold + 0.012f, settleThreshold - 0.012f, arcNorm);
                                float settleCov = ringMask * arcMask;
                                if (settleCov > 0f)
                                {
                                    BlendPixel(ref br, ref bg, ref bb, ColNominal.X, ColNominal.Y, ColNominal.Z, settleCov * 0.88f);
                                }
                            }

                            BlendOver(ref r, ref g, ref b, ref a, br, bg, bb, outerCov);
                        }

                        float sphereCov = Smooth(R + 0.6f, R - 0.6f, dist);
                        if (sphereCov > 0f)
                        {
                            float dotRight = dx * cosR + dy * sinR;
                            float dotUp = dx * sinR - dy * cosR;
                            float horizonDist = dotUp - pitchShift;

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

                            if (horizonDist < 0f)
                            {
                                float merCov = Smooth(0.95f, 0.1f, MathF.Abs(dotRight));
                                BlendPixel(ref sr, ref sg, ref sbCol, ColGrid.X, ColGrid.Y, ColGrid.Z, merCov * 0.16f);
                            }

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
                                        BlendPixel(ref sr, ref sg, ref sbCol, ColGrid.X, ColGrid.Y, ColGrid.Z, rungCov * (isMajor ? 0.58f : 0.30f));
                                    }
                                    if (isMajor && MathF.Abs(absR - hw) < 1.1f && absH <= rungY + 0.6f && absH >= rungY - 3.6f)
                                    {
                                        float hookCov = Smooth(0.9f, 0.25f, MathF.Abs(absR - hw));
                                        BlendPixel(ref sr, ref sg, ref sbCol, ColGrid.X, ColGrid.Y, ColGrid.Z, hookCov * 0.50f);
                                    }
                                }
                            }

                            float horGlow = MathF.Exp(-absH * 0.26f) * 0.25f;
                            BlendPixel(ref sr, ref sg, ref sbCol, horizonCol.X, horizonCol.Y, horizonCol.Z, horGlow);
                            float horCore = Smooth(1.45f, 0.45f, absH);
                            BlendPixel(ref sr, ref sg, ref sbCol, horizonCol.X, horizonCol.Y, horizonCol.Z, horCore);

                            if (dy < -R * 0.50f && dist > arcR - ptrLen - 2.5f && dist < arcR + 4.5f)
                            {
                                float ang = MathF.Atan2(dx, -dy);
                                float absAng = MathF.Abs(ang);
                                if (absAng <= maxBankRad + 0.08f)
                                {
                                    if (absAng <= angleTolRad)
                                    {
                                        float tolArc = Smooth(1.6f, 0.4f, MathF.Abs(dist - arcR));
                                        BlendPixel(ref sr, ref sg, ref sbCol, ColNominal.X, ColNominal.Y, ColNominal.Z, tolArc * 0.80f);
                                    }
                                    else if (absAng <= maxBankRad)
                                    {
                                        float arcCov = Smooth(0.95f, 0.25f, MathF.Abs(dist - arcR));
                                        BlendPixel(ref sr, ref sg, ref sbCol, ColGrid.X, ColGrid.Y, ColGrid.Z, arcCov * 0.48f);
                                    }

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
                                            Vector3 tCol = nearTick == 0f ? ColVanilla : ColGrid;
                                            BlendPixel(ref sr, ref sg, ref sbCol, tCol.X, tCol.Y, tCol.Z, tc * (bigTick ? 0.80f : 0.40f));
                                        }
                                    }
                                }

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

                            if (drawDrift)
                            {
                                float dShaft = DistToSegment(x, y, driftStart.X, driftStart.Y, driftTip.X, driftTip.Y);
                                float dHeadL = DistToSegment(x, y, driftTip.X, driftTip.Y, driftWingL.X, driftWingL.Y);
                                float dHeadR = DistToSegment(x, y, driftTip.X, driftTip.Y, driftWingR.X, driftWingR.Y);
                                float dArrow = MathF.Min(dShaft, MathF.Min(dHeadL, dHeadR));
                                if (dArrow < 3.0f)
                                {
                                    BlendPixel(ref sr, ref sg, ref sbCol, driftCol.X, driftCol.Y, driftCol.Z, MathF.Exp(-dArrow * 0.9f) * 0.22f);
                                    BlendPixel(ref sr, ref sg, ref sbCol, driftCol.X, driftCol.Y, driftCol.Z, Smooth(1.35f, 0.35f, dArrow));
                                }
                            }

                            float absDx = MathF.Abs(dx);
                            float absDy = MathF.Abs(dy);

                            if (absDy <= tolHalfH + 1.0f && absDx >= gateX - 4.0f && absDx <= gateX + 1.2f)
                            {
                                float gVert = Smooth(0.85f, 0.2f, MathF.Abs(absDx - gateX));
                                float gCap = Smooth(0.85f, 0.2f, MathF.Abs(absDy - tolHalfH)) * Smooth(gateX + 0.6f, gateX - 3.2f, absDx);
                                float gCov = Math.Max(gVert * Smooth(tolHalfH + 0.5f, tolHalfH - 0.5f, absDy), gCap);
                                Vector3 gCol = (pitchOk && rollOk) ? ColNominal : ColGrid;
                                BlendPixel(ref sr, ref sg, ref sbCol, gCol.X, gCol.Y, gCol.Z, gCov * 0.80f);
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

                            float nr = Math.Clamp(dist * invR, 0f, 1f);
                            float nz = MathF.Sqrt(MathF.Max(0f, 1f - nr * nr));
                            float domeShade = 0.66f + 0.34f * nz;
                            sr *= domeShade;
                            sg *= domeShade;
                            sbCol *= domeShade;

                            float rimAO = Smooth(R - 4.2f, R, dist) * 0.40f;
                            sr *= 1f - rimAO;
                            sg *= 1f - rimAO;
                            sbCol *= 1f - rimAO;

                            BlendOver(ref r, ref g, ref b, ref a, sr, sg, sbCol, sphereCov);
                        }
                    }

                    _adiPixels[rowOffset + px] = new Color(
                        (byte)Math.Clamp(r, 0f, 255f),
                        (byte)Math.Clamp(g, 0f, 255f),
                        (byte)Math.Clamp(b, 0f, 255f),
                        (byte)Math.Clamp(a * 255f, 0f, 255f));
                }
            }
        }

        private static void BlendOver(
            ref float dstR, ref float dstG, ref float dstB, ref float dstA,
            float srcR, float srcG, float srcB, float srcA)
        {
            if (srcA <= 0f) return;
            if (srcA >= 1f && dstA <= 0f)
            {
                dstR = srcR;
                dstG = srcG;
                dstB = srcB;
                dstA = 1f;
                return;
            }

            float outA = srcA + dstA * (1f - srcA);
            if (outA <= 1e-6f) return;

            dstR = (srcR * srcA + dstR * dstA * (1f - srcA)) / outA;
            dstG = (srcG * srcA + dstG * dstA * (1f - srcA)) / outA;
            dstB = (srcB * srcA + dstB * dstA * (1f - srcA)) / outA;
            dstA = outA;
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

        private void EnsureLayout(Rectangle canvas)
        {
            float currentScale = Scale;
            if (canvas == _lastLayoutCanvas && MathF.Abs(currentScale - _lastLayoutScale) < 0.0001f)
            {
                return;
            }

            _lastLayoutCanvas = canvas;
            _lastLayoutScale = currentScale;

            int pad = Si(4);
            int btnH = Si(20);
            int btnY = canvas.Bottom - pad - btnH;

            float maxByWidth = (canvas.Width / 3f) * 0.36f;
            _layoutDialRadius = Math.Min(
                Math.Clamp(canvas.Height * 0.072f, S(12f), S(19f)),
                Math.Max(S(11f), maxByWidth));

            float dialBottomReserve = _layoutDialRadius + S(12f);
            float dialY = btnY - S(4f) - dialBottomReserve;
            float dialTop = dialY - _layoutDialRadius - S(7f);
            int horizonHeight = Math.Max(Si(100), (int)(dialTop - (canvas.Y + pad) - Si(2)));

            // Mantém o preview quadrado e centralizado; barras colam na borda real do círculo.
            int horizonSize = Math.Min(horizonHeight, Math.Max(0, canvas.Width - pad * 2));
            int horizonX = canvas.X + (canvas.Width - horizonSize) / 2;
            _layoutHorizonRect = new Rectangle(horizonX, canvas.Y + pad, horizonSize, horizonHeight);

            ComputeAdiMetrics(
                Math.Max(MinTexSize, horizonSize - 2),
                Math.Max(MinTexSize, horizonHeight - 2),
                out _,
                out float adiCy,
                out _,
                out _,
                out float rOut);

            int barW = Math.Clamp(Si(5f), 4, 7);
            int barGap = Math.Clamp(Si(6f), 4, 10);
            int barH = Math.Max(Si(48f), (int)(rOut * 1.65f));
            int barY = (int)MathF.Round((_layoutHorizonRect.Y + 1 + adiCy) - barH * 0.5f);

            float circleLeft = (_layoutHorizonRect.X + 1 + horizonSize * 0.5f) - rOut;
            float circleRight = (_layoutHorizonRect.X + 1 + horizonSize * 0.5f) + rOut;

            _layoutPitchBarRect = new Rectangle(
                Math.Max(canvas.X + pad, (int)MathF.Round(circleLeft - barGap - barW)),
                barY,
                barW,
                barH);

            _layoutRollBarRect = new Rectangle(
                Math.Min(canvas.Right - pad - barW, (int)MathF.Round(circleRight + barGap)),
                barY,
                barW,
                barH);

            float spacing = canvas.Width / 3f;
            _dialCenters[DialPitch] = new Vector2(canvas.X + spacing * 0.5f, dialY);
            _dialCenters[DialTorque] = new Vector2(canvas.X + spacing * 1.5f, dialY);
            _dialCenters[DialRoll] = new Vector2(canvas.X + spacing * 2.5f, dialY);

            _layoutLockBtn = new Rectangle(canvas.X + Si(24), btnY, Math.Max(0, canvas.Width - Si(48)), btnH);
        }
    }
}
#endif