#if CLIENT
using System;
using Barotrauma;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Input;
using RepairTasksEvolved.Client.UI;
using RepairTasksEvolved.Config;
using RepairTasksEvolved.Core;

namespace RepairTasksEvolved.Client.Minigames.Implementations.Cabinet
{
    /// <summary>
    /// Minigame de Armários Seguros / Toxinas: Lockpicking Realista de Cilindro Industrial.
    /// - Esquerda: corte transversal metálico (aço fundido + latão escovado + pinos cilíndricos 3D + molas),
    ///   com física realista de binding pin: pinos presos sobem bem mais devagar com atrito e encaixe tátil na
    ///   linha de cisalhamento, enquanto pinos soltos sobem rápidos e elásticos.
    /// - Direita: sem botão vermelho — miolo frontal detalhado com chave tensionadora (tension wrench) interativa
    ///   que gira com "false set" a cada pino travado e abre a fechadura ao clicar para girar o cilindro.
    /// </summary>
    public sealed class CabinetLockpickMinigame : RepairMinigameBase
    {
        private struct PinChamber
        {
            public float TargetLift;     // 0.24..0.74 altura para alinhar a fenda na linha de cisalhamento
            public float CurrentLift;    // 0..1 deslocamento atual
            public float KeyPinDrop;     // 0..1 queda do pino inferior após travar o driver pin
            public bool IsSet;           // true quando o driver pin travou na linha de cisalhamento
            public float OversetFlash;   // 0..1 flash vermelho de excesso
            public float SetFlash;       // 0..1 flash verde ao clicar
            public float FrictionPhase;  // micro-vibração tátil do atrito metálico
        }

        private const int MaxPinsCap = ModBalanceConfig.Minigames.CabinetLockpick.MaxPins;
        private const int BodyTexW = 256;
        private const int BodyTexH = 160;
        private const int PlugTexSz = 128;

        private static GraphicsDevice? _texDevice;
        private static Texture2D? _lockBodyTex;
        private static Texture2D? _plugFaceTex;

        private readonly PinChamber[] _pins = new PinChamber[MaxPinsCap];
        private readonly int[] _bindingOrder = new int[MaxPinsCap];
        private readonly Rectangle[] _chamberRects = new Rectangle[MaxPinsCap];

        private int _pinCount;
        private int _bindingStep;
        private int _selectedPin;
        private int _strikesRemaining;
        private float _shearTolerance;
        private float _plugAngle;        // rotação real do miolo (false set progressivo -> 90° ao abrir!)
        private float _wrenchKick;       // tranco visual ao tentar girar bloqueado
        private float _pickVisualX;
        private float _pickVisualLift;
        private float _animTime;
        private float _hintTimer;
        private byte _transientHint;     // 0 = nenhum, 1 = pino solto, 2 = excesso/overset, 3 = pino travado!
        private bool _isLifting;
        private bool _wasLifting;
        private bool _oversetTriggeredOnHold;

        private Rectangle _leftBayRect;
        private Rectangle _rightBayRect;
        private Rectangle _housingRect;
        private Rectangle _plugHitRect;
        private int _shearLineY;
        private int _vDividerX;

        protected override void OnInitialize()
        {
            float skill = Context.EffectiveSkillFactor;
            float diff = Context.FinalDifficulty;

            _pinCount = diff >= 0.48f
                ? ModBalanceConfig.Minigames.CabinetLockpick.MaxPins
                : ModBalanceConfig.Minigames.CabinetLockpick.MinPins;

            _shearTolerance = Math.Clamp(
                ModBalanceConfig.Minigames.CabinetLockpick.BaseShearTolerance * MathHelper.Lerp(0.84f, 1.24f, skill) / Math.Clamp(0.88f + diff * 0.28f, 0.85f, 1.30f),
                0.055f,
                0.115f);

            for (int i = 0; i < _pinCount; i++)
            {
                _pins[i] = new PinChamber
                {
                    TargetLift = 0.24f + (float)Rng.NextDouble() * 0.50f,
                    CurrentLift = 0f,
                    KeyPinDrop = 0f,
                    IsSet = false
                };
                _bindingOrder[i] = i;
            }

            // Embaralha a ordem de travamento (binding order real).
            for (int i = _pinCount - 1; i > 0; i--)
            {
                int j = Rng.Next(i + 1);
                (_bindingOrder[i], _bindingOrder[j]) = (_bindingOrder[j], _bindingOrder[i]);
            }

            _bindingStep = 0;
            _selectedPin = 0;
            _strikesRemaining = ModBalanceConfig.Minigames.CabinetLockpick.MaxPickStrikes;
            _plugAngle = 0f;
            _wrenchKick = 0f;
            _pickVisualX = 0f;
            _pickVisualLift = 0f;
            _animTime = 0f;
            _hintTimer = 0f;
            _transientHint = 0;
            _isLifting = false;
            _wasLifting = false;
            _oversetTriggeredOnHold = false;

            UpdateStatusReadout();
        }

        internal static void DisposeStaticTextures()
        {
            if (_lockBodyTex != null && !_lockBodyTex.IsDisposed) _lockBodyTex.Dispose();
            if (_plugFaceTex != null && !_plugFaceTex.IsDisposed) _plugFaceTex.Dispose();
            _lockBodyTex = null;
            _plugFaceTex = null;
            _texDevice = null;
        }

        private bool AreAllPinsSet() => _bindingStep >= _pinCount;
        private int ActiveBindingPinIndex => _bindingStep < _pinCount ? _bindingOrder[_bindingStep] : -1;

        public override void OnMouseDown(MinigameMouseButton button, Vector2 mousePos, Rectangle canvasRect)
        {
            base.OnMouseDown(button, mousePos, canvasRect);
            if (IsEndingTransition || button != MinigameMouseButton.Left) return;

            ComputeLayout(canvasRect);
            // Clicar no miolo/chave tensionadora à direita tenta girar o cilindro para abrir a fechadura!
            if (_plugHitRect.Contains((int)mousePos.X, (int)mousePos.Y))
            {
                TryTurnCylinder();
                return;
            }

            int hovered = FindChamberAtX(mousePos.X);
            if (hovered >= 0 && _leftBayRect.Contains((int)mousePos.X, (int)mousePos.Y))
            {
                _selectedPin = hovered;
                _oversetTriggeredOnHold = false;
            }
        }

        public override void OnKeyDown(Keys key)
        {
            if (IsEndingTransition) return;

            if (key == Keys.A || key == Keys.Left)
            {
                _selectedPin = Math.Max(0, _selectedPin - 1);
                Context.Audio.PlayDialTick();
                return;
            }
            if (key == Keys.D || key == Keys.Right)
            {
                _selectedPin = Math.Min(_pinCount - 1, _selectedPin + 1);
                Context.Audio.PlayDialTick();
                return;
            }
            if (key == Keys.Enter || key == Keys.E)
            {
                TryTurnCylinder();
                return;
            }

            base.OnKeyDown(key);
        }

        private void TryTurnCylinder()
        {
            if (AreAllPinsSet())
            {
                Context.Audio.PlayDoorLatch();
                string okMsg = T("rte.ui.cab_lock.outcome_ok", "LOCK REPAIRED");
                OutcomeBannerText = okMsg;
                StatusReadout = okMsg;
                TriggerSuccessTransition(duration: 1.20f);
            }
            else
            {
                _wrenchKick = 1f;
                string failMsg = T("rte.ui.cab_lock.outcome_jammed", "CYLINDER JAMMED");
                OutcomeBannerText = failMsg;
                StatusReadout = failMsg;
                TriggerFailureTransition(duration: 1.25f);
            }
        }

        public override void Update(float deltaTime, Rectangle canvasRect, Vector2 mousePos)
        {
            ComputeLayout(canvasRect);
            _animTime += deltaTime;

            if (_hintTimer > 0f)
            {
                _hintTimer = Math.Max(0f, _hintTimer - deltaTime);
                if (_hintTimer <= 0f) _transientHint = 0;
            }
            if (_wrenchKick > 0f)
            {
                _wrenchKick = Math.Max(0f, _wrenchKick - deltaTime * 4.5f);
            }

            // Rotação realista do cilindro: "false set" visível a cada pino travado -> giro completo de 90° ao abrir!
            float targetPlugAng = AreAllPinsSet()
                ? (IsEndingTransition && ActiveTransitionOutcome == RepairSessionOutcome.Success ? MathHelper.PiOver2 : 0.34f)
                : (_bindingStep / (float)Math.Max(1, _pinCount)) * 0.24f;
            float plugRate = (IsEndingTransition && ActiveTransitionOutcome == RepairSessionOutcome.Success) ? 6.5f : 10f;
            _plugAngle = MathHelper.Lerp(_plugAngle, targetPlugAng, 1f - MathF.Exp(-plugRate * deltaTime));

            for (int i = 0; i < _pinCount; i++)
            {
                if (_pins[i].OversetFlash > 0f) _pins[i].OversetFlash = Math.Max(0f, _pins[i].OversetFlash - deltaTime * 2.5f);
                if (_pins[i].SetFlash > 0f) _pins[i].SetFlash = Math.Max(0f, _pins[i].SetFlash - deltaTime * 2.2f);
                if (_pins[i].IsSet)
                {
                    _pins[i].KeyPinDrop = MathHelper.Lerp(_pins[i].KeyPinDrop, 1f, 1f - MathF.Exp(-10f * deltaTime));
                }
            }

            if (IsEndingTransition)
            {
                _isLifting = false;
                return;
            }

            if (_leftBayRect.Contains((int)mousePos.X, (int)mousePos.Y) && !_isLifting)
            {
                int hovered = FindChamberAtX(mousePos.X);
                if (hovered >= 0) _selectedPin = hovered;
            }

            bool keyLift = (GameMain.Instance == null || GameMain.Instance.IsActive)
                && GUI.KeyboardDispatcher?.Subscriber == null
                && (Keyboard.GetState().IsKeyDown(Keys.W) || Keyboard.GetState().IsKeyDown(Keys.Up) || Keyboard.GetState().IsKeyDown(Keys.Space));
            bool mouseLift = IsMouseHeldInCanvas(canvasRect, mousePos, allowOutsideWhileDragging: false)
                && _leftBayRect.Contains((int)mousePos.X, (int)mousePos.Y)
                && !_plugHitRect.Contains((int)mousePos.X, (int)mousePos.Y);

            _isLifting = (mouseLift || keyLift) && !AreAllPinsSet();

            float targetPickX = _chamberRects[_selectedPin].Center.X;
            _pickVisualX = _pickVisualX <= 1f
                ? targetPickX
                : MathHelper.Lerp(_pickVisualX, targetPickX, 1f - MathF.Exp(-18f * deltaTime));

            int bindPin = ActiveBindingPinIndex;

            if (_isLifting && _selectedPin >= 0 && _selectedPin < _pinCount && !_pins[_selectedPin].IsSet && !_oversetTriggeredOnHold)
            {
                ref PinChamber pin = ref _pins[_selectedPin];
                bool isBinding = _selectedPin == bindPin;

                // Física autêntica de lockpicking:
                // - Pino PRESO (binding): sobe BEM MAIS DEVAGAR (~0.46x) com resistência e micro-detent na linha de cisalhamento!
                // - Pino SOLTO (loose): sobe RÁPIDO e macio (~1.65x) pela mola livre, sem travar!
                float baseSpeed = ModBalanceConfig.Minigames.CabinetLockpick.LiftSpeedPerSec
                    * (IsFineMode() ? ModBalanceConfig.Minigames.CabinetLockpick.FineLiftScale : 1.0f);

                float speedMul;
                if (isBinding)
                {
                    bool inShearDetent = MathF.Abs(pin.CurrentLift - pin.TargetLift) <= _shearTolerance;
                    speedMul = inShearDetent ? 0.28f : 0.48f;
                    pin.FrictionPhase += deltaTime * 48f;
                }
                else
                {
                    speedMul = 1.65f;
                    pin.FrictionPhase += deltaTime * 22f;
                }

                float motionNudge = GetJitter(0.24f).Y * 0.0018f;
                pin.CurrentLift = Math.Clamp(pin.CurrentLift + baseSpeed * speedMul * deltaTime + motionNudge, 0f, 1.0f);

                if (!isBinding)
                {
                    if (pin.CurrentLift > 0.30f)
                    {
                        _transientHint = 1;
                        _hintTimer = 0.65f;
                    }
                }
                else
                {
                    float oversetLimit = pin.TargetLift + _shearTolerance * 1.45f;
                    if (pin.CurrentLift > oversetLimit)
                    {
                        _oversetTriggeredOnHold = true;
                        pin.OversetFlash = 1f;
                        pin.CurrentLift = 0f;
                        _strikesRemaining--;
                        _transientHint = 2;
                        _hintTimer = 1.1f;
                        Context.Audio.PlayScrapeTick();

                        if (_strikesRemaining <= 0)
                        {
                            string snapMsg = T("rte.ui.cab_lock.outcome_snap", "PICK SNAPPED");
                            OutcomeBannerText = snapMsg;
                            StatusReadout = snapMsg;
                            TriggerFailureTransition(duration: 1.25f);
                            return;
                        }
                    }
                }
            }
            else if (_wasLifting && !_isLifting && _selectedPin >= 0 && _selectedPin < _pinCount && !_pins[_selectedPin].IsSet && !_oversetTriggeredOnHold)
            {
                ref PinChamber pin = ref _pins[_selectedPin];
                if (_selectedPin == bindPin)
                {
                    float err = MathF.Abs(pin.CurrentLift - pin.TargetLift);
                    if (err <= _shearTolerance)
                    {
                        pin.IsSet = true;
                        pin.CurrentLift = pin.TargetLift;
                        pin.KeyPinDrop = 0f;
                        pin.SetFlash = 1f;
                        _bindingStep++;
                        _transientHint = 3;
                        _hintTimer = 0.85f;
                        Context.Audio.PlayTorqueClick();
                    }
                }
            }

            if (!_isLifting)
            {
                _oversetTriggeredOnHold = false;
            }

            for (int i = 0; i < _pinCount; i++)
            {
                if (_pins[i].IsSet) continue;
                if (!_isLifting || i != _selectedPin || _oversetTriggeredOnHold)
                {
                    // Pinos soltos caem mais rápido sob ação da mola livre; pino preso desliza com leve atrito.
                    float dropSpeed = i == bindPin ? 1.95f : 3.40f;
                    _pins[i].CurrentLift = Math.Max(0f, _pins[i].CurrentLift - deltaTime * dropSpeed);
                }
            }

            float desiredPickLift = (_isLifting && _selectedPin >= 0 && _selectedPin < _pinCount && !_pins[_selectedPin].IsSet && !_oversetTriggeredOnHold)
                ? _pins[_selectedPin].CurrentLift
                : 0f;
            _pickVisualLift = MathHelper.Lerp(_pickVisualLift, desiredPickLift, 1f - MathF.Exp(-20f * deltaTime));

            _wasLifting = _isLifting;
            UpdateStatusReadout();
        }

        public override void Draw(SpriteBatch sb, Rectangle canvasRect, Vector2 mousePos)
        {
            EnsureTextures(sb.GraphicsDevice);
            ComputeLayout(canvasRect);

            MinigameRenderHelpers.DrawVanillaDivider(
                sb,
                new Rectangle(_vDividerX, canvasRect.Y + Si(4f), 2, Math.Max(20, canvasRect.Height - Si(8f))),
                vertical: true);

            DrawLockCutaway(sb);
            DrawInteractiveTensionBay(sb, mousePos);
        }

        private void DrawLockCutaway(SpriteBatch sb)
        {
            // 1. Carcaça de aço fundido + plug de latão escovado assados em textura metálica procedural.
            if (_lockBodyTex != null && !_lockBodyTex.IsDisposed)
            {
                sb.Draw(_lockBodyTex, _housingRect, Color.White);
            }
            else
            {
                GUI.DrawRectangle(sb, _housingRect, new Color(34, 40, 38, 250), isFilled: true);
            }

            int keywayH = Math.Max(Si(18f), (int)MathF.Round((_housingRect.Bottom - _shearLineY) * 0.34f));
            var keywayRect = new Rectangle(_housingRect.X + Si(4f), _housingRect.Bottom - keywayH - Si(5f), Math.Max(10, _housingRect.Width - Si(8f)), keywayH);

            // Sulco metálico escuro do canal da chave (keyway).
            GUI.DrawRectangle(sb, keywayRect, new Color(11, 14, 14, 255), isFilled: true);
            GUI.DrawRectangle(sb, new Rectangle(keywayRect.X, keywayRect.Y, keywayRect.Width, 2), new Color(6, 8, 8, 255), isFilled: true);
            GUI.DrawRectangle(sb, new Rectangle(keywayRect.X, keywayRect.Bottom - 1, keywayRect.Width, 1), new Color(86, 94, 88, 175), isFilled: true);

            // Linha de cisalhamento gravada com chanfro lateral.
            bool allSet = AreAllPinsSet();
            Color shearCol = allSet ? VanillaUiTheme.NominalGreen : new Color(176, 152, 92, 220);
            GUI.DrawRectangle(sb, new Rectangle(_housingRect.X + 2, _shearLineY, _housingRect.Width - 4, 2), shearCol * 0.72f, isFilled: true);

            int notchW = Math.Max(4, Si(6f));
            GUI.DrawRectangle(sb, new Rectangle(_housingRect.X - notchW / 2, _shearLineY - 1, notchW, 4), shearCol, isFilled: true);
            GUI.DrawRectangle(sb, new Rectangle(_housingRect.Right - notchW / 2, _shearLineY - 1, notchW, 4), shearCol, isFilled: true);

            // 2. Câmaras cilíndricas + molas + pinos 3D (driver de aço + key pin de latão chanfrado).
            int bindPin = ActiveBindingPinIndex;
            int totalTravel = Math.Max(Si(24f), (int)MathF.Round((keywayRect.Y - _shearLineY) * 0.92f));
            int driverH = Math.Max(Si(18f), (int)MathF.Round((_shearLineY - _housingRect.Y) * 0.42f));

            for (int i = 0; i < _pinCount; i++)
            {
                ref PinChamber pin = ref _pins[i];
                Rectangle ch = _chamberRects[i];
                bool isSelected = i == _selectedPin && !allSet;
                bool isBinding = i == bindPin;

                // Poço cilíndrico sombreado (mais escuro nas laterais internas).
                GUI.DrawRectangle(sb, ch, new Color(10, 13, 13, 250), isFilled: true);
                GUI.DrawRectangle(sb, new Rectangle(ch.X + 2, ch.Y + 1, Math.Max(2, ch.Width - 4), Math.Max(4, ch.Height - 2)), new Color(18, 22, 21, 250), isFilled: true);
                if (isSelected)
                {
                    GUI.DrawRectangle(sb, ch, VanillaUiTheme.CyanTelemetry * 0.42f, isFilled: false);
                }

                // LED vanilla discreto acima de cada pino.
                int ledSz = Math.Max(8, Si(10f));
                var ledRect = new Rectangle(ch.Center.X - ledSz / 2, _housingRect.Y - ledSz - Si(3f), ledSz, ledSz);
                MinigameRenderHelpers.DrawStyleSpriteFit(
                    sb,
                    "IndicatorLightGreen",
                    ledRect,
                    pin.IsSet ? GUIComponent.ComponentState.Selected : GUIComponent.ComponentState.None);

                int keyPinH = Math.Max(Si(14f), (int)MathF.Round(totalTravel * (1.0f - pin.TargetLift) + Si(10f)));
                int splitAtRestY = _shearLineY + (int)MathF.Round(pin.TargetLift * totalTravel);
                int liftPx = (int)MathF.Round(pin.CurrentLift * totalTravel);

                // Micro-vibração sutil: pino preso treme firme de atrito; pino solto oscila leve.
                int tremorX = (_isLifting && isSelected && !pin.IsSet)
                    ? (int)MathF.Round(MathF.Sin(pin.FrictionPhase) * S(isBinding ? 0.65f : 1.35f))
                    : 0;

                int pinW = Math.Max(7, ch.Width - Si(4f));
                int pinX = ch.Center.X - pinW / 2 + tremorX;

                int driverBotY = pin.IsSet ? _shearLineY : (splitAtRestY - liftPx);
                int driverTopY = Math.Max(ch.Y + Si(4f), driverBotY - driverH);
                int keyTopY = pin.IsSet
                    ? (int)MathF.Round(MathHelper.Lerp(_shearLineY + 1, splitAtRestY, pin.KeyPinDrop))
                    : (driverBotY + 1);
                int keyBotY = Math.Min(keywayRect.Y + Si(3f), keyTopY + keyPinH);

                // Mola espiral metálica sombreada.
                DrawCoiledSpring(sb, ch.Center.X, ch.Y + 2, driverTopY, pinW * 0.40f);

                bool nearShear = isBinding && !pin.IsSet && _isLifting && isSelected && MathF.Abs(pin.CurrentLift - pin.TargetLift) <= _shearTolerance;

                // Driver pin cilíndrico 3D (aço usinado).
                Color driverBase = pin.OversetFlash > 0.05f
                    ? Color.Lerp(new Color(128, 138, 136, 255), VanillaUiTheme.CriticalRed, pin.OversetFlash)
                    : (pin.IsSet
                        ? Color.Lerp(new Color(118, 148, 128, 255), VanillaUiTheme.NominalGreen, pin.SetFlash * 0.7f)
                        : (nearShear ? new Color(172, 206, 178, 255) : new Color(122, 132, 130, 255)));
                DrawCylindricalPin(sb, pinX, driverTopY, pinW, Math.Max(4, driverBotY - driverTopY), driverBase, taperedTip: false);

                // Key pin cilíndrico 3D (latão polido com ponta chanfrada em cone na base!).
                Color brassBase = pin.OversetFlash > 0.05f
                    ? Color.Lerp(new Color(168, 134, 62, 255), VanillaUiTheme.CriticalRed, pin.OversetFlash)
                    : (nearShear ? new Color(214, 186, 98, 255) : new Color(166, 132, 62, 255));
                DrawCylindricalPin(sb, pinX, keyTopY, pinW, Math.Max(5, keyBotY - keyTopY), brassBase, taperedTip: true);

                if (nearShear)
                {
                    GUI.DrawRectangle(sb, new Rectangle(ch.X, _shearLineY - 1, ch.Width, 3), VanillaUiTheme.NominalGreen * 0.92f, isFilled: true);
                }
            }

            // 3. Gazua de aço com cabo escuro recartilhado entrando pelo canal da chave.
            if (!allSet)
            {
                DrawSteelLockpick(sb, keywayRect, totalTravel);
            }

            GUI.DrawRectangle(sb, _housingRect, VanillaUiTheme.BorderSteel, isFilled: false);

            // 4. Instrução tática única abaixo da fechadura.
            string hint = GetTacticalHint(out Color hintCol);
            VanillaUiTheme.DrawCenteredText(
                sb,
                hint,
                new Vector2(_leftBayRect.Center.X, _leftBayRect.Bottom - Si(7f)),
                hintCol,
                UiFontRole.Caption,
                Scale * 0.88f,
                _leftBayRect.Width);
        }

        private void DrawCylindricalPin(SpriteBatch sb, int x, int y, int w, int h, Color baseCol, bool taperedTip)
        {
            if (w <= 2 || h <= 2) return;
            int bodyH = taperedTip ? Math.Max(2, h - Math.Max(2, Si(3f))) : h;

            // 5 faixas verticais simulando reflexo especular de cilindro torneado em metal/latão.
            Color dark = new Color((int)(baseCol.R * 0.56f), (int)(baseCol.G * 0.56f), (int)(baseCol.B * 0.56f), (int)baseCol.A);
            Color mid = baseCol;
            Color bright = new Color(Math.Min(255, (int)(baseCol.R * 1.28f)), Math.Min(255, (int)(baseCol.G * 1.28f)), Math.Min(255, (int)(baseCol.B * 1.28f)), (int)baseCol.A);

            int strip1 = Math.Max(1, w / 5);
            int strip2 = Math.Max(1, w / 4);
            GUI.DrawRectangle(sb, new Rectangle(x, y, w, bodyH), dark, isFilled: true);
            GUI.DrawRectangle(sb, new Rectangle(x + strip1, y, Math.Max(1, w - strip1 * 2), bodyH), mid, isFilled: true);
            GUI.DrawRectangle(sb, new Rectangle(x + strip1, y, strip2, bodyH), bright, isFilled: true);

            // Chanfro escuro nas extremidades horizontais do pino.
            GUI.DrawRectangle(sb, new Rectangle(x, y, w, 1), Color.Black * 0.45f, isFilled: true);
            GUI.DrawRectangle(sb, new Rectangle(x, y + bodyH - 1, w, 1), Color.Black * 0.50f, isFilled: true);

            if (taperedTip && h > bodyH)
            {
                int tipH = h - bodyH;
                for (int r = 0; r < tipH; r++)
                {
                    int inset = Math.Max(1, (r + 1) * (w / 3) / Math.Max(1, tipH));
                    int tw = Math.Max(2, w - inset * 2);
                    GUI.DrawRectangle(sb, new Rectangle(x + inset, y + bodyH + r, tw, 1), r == 0 ? mid : dark, isFilled: true);
                }
            }
        }

        private void DrawCoiledSpring(SpriteBatch sb, int centerX, int topY, int botY, float halfW)
        {
            int span = botY - topY;
            if (span <= 3) return;
            const int coils = 6;
            Vector2 prev = new Vector2(centerX, topY);
            for (int i = 1; i <= coils; i++)
            {
                float t = i / (float)coils;
                float y = MathHelper.Lerp(topY, botY, t);
                float x = i == coils ? centerX : centerX + ((i & 1) == 0 ? -halfW : halfW);
                Vector2 cur = new Vector2(x, y);
                GUI.DrawLine(sb, prev + new Vector2(0f, 1f), cur + new Vector2(0f, 1f), Color.Black * 0.45f, width: Math.Max(1.2f, S(1.4f)));
                GUI.DrawLine(sb, prev, cur, new Color(138, 148, 146, 225), width: Math.Max(1.0f, S(1.2f)));
                prev = cur;
            }
        }

        private void DrawSteelLockpick(SpriteBatch sb, Rectangle keywayRect, int totalTravel)
        {
            float baseTipY = keywayRect.Y + S(6f);
            float tipY = baseTipY - _pickVisualLift * totalTravel * 0.88f;
            float tipX = _pickVisualX;

            Vector2 handleStart = new Vector2(keywayRect.X - S(4f), keywayRect.Center.Y + S(2f));
            Vector2 handleEnd = new Vector2(Math.Min(tipX - S(16f), keywayRect.X + S(28f)), keywayRect.Center.Y + S(2f));
            Vector2 elbow = new Vector2(tipX - S(6f), MathHelper.Lerp(handleEnd.Y, tipY + S(5f), 0.72f));
            Vector2 tip = new Vector2(tipX, tipY);

            // Haste e ponta de aço temperado.
            float shaftW = Math.Max(2f, S(2.3f));
            GUI.DrawLine(sb, handleStart + new Vector2(0f, S(1.6f)), elbow + new Vector2(0f, S(1.6f)), Color.Black * 0.50f, width: shaftW);
            GUI.DrawLine(sb, handleStart, elbow, new Color(172, 184, 182, 245), width: shaftW);
            GUI.DrawLine(sb, elbow, tip, new Color(218, 228, 224, 255), width: Math.Max(1.6f, S(2.0f)));

            // Cabo metálico escuro recartilhado na entrada do canal.
            if (handleEnd.X > handleStart.X + S(4f))
            {
                GUI.DrawLine(sb, handleStart, handleEnd, new Color(46, 54, 52, 255), width: Math.Max(4.5f, S(5.5f)));
                GUI.DrawLine(sb, handleStart + new Vector2(0f, -S(1.0f)), handleEnd + new Vector2(0f, -S(1.0f)), new Color(102, 114, 110, 180), width: Math.Max(1f, S(1.2f)));
            }
        }

        private void DrawInteractiveTensionBay(SpriteBatch sb, Vector2 mousePos)
        {
            bool allSet = AreAllPinsSet();
            bool hovered = _plugHitRect.Contains((int)mousePos.X, (int)mousePos.Y) && !IsEndingTransition;

            // Título da coluna direita.
            string cylTitle = T("rte.ui.cab_lock.cylinder_lbl", "CYLINDER");
            VanillaUiTheme.DrawCenteredText(
                sb,
                cylTitle,
                new Vector2(_rightBayRect.Center.X, _rightBayRect.Y + Si(10f)),
                allSet ? VanillaUiTheme.NominalGreen : VanillaUiTheme.TextNormal,
                UiFontRole.Caption,
                Scale * 0.92f,
                _rightBayRect.Width);

            // Miolo frontal metálico 3D + chave tensionadora interativa (clicar aqui gira o cilindro e abre!).
            Vector2 center = _plugHitRect.Center.ToVector2();
            float kickAng = _wrenchKick > 0f ? MathF.Sin(_wrenchKick * MathF.PI * 3f) * 0.14f : 0f;
            float drawAng = _plugAngle + kickAng;

            if (_plugFaceTex != null && !_plugFaceTex.IsDisposed)
            {
                float plugScale = _plugHitRect.Width / (float)PlugTexSz;
                // Aro externo fixo com halo sutil verde quando pronto para girar.
                if (allSet)
                {
                    float pulse = 0.65f + 0.35f * MathF.Sin(_animTime * 6f);
                    GUI.DrawRectangle(sb, _plugHitRect, VanillaUiTheme.NominalGreen * ((hovered ? 0.85f : 0.45f) * pulse), isFilled: false);
                }
                else if (hovered)
                {
                    GUI.DrawRectangle(sb, _plugHitRect, VanillaUiTheme.AmberAlert * 0.45f, isFilled: false);
                }

                sb.Draw(
                    _plugFaceTex,
                    center,
                    null,
                    Color.White,
                    drawAng,
                    new Vector2(PlugTexSz * 0.5f, PlugTexSz * 0.5f),
                    plugScale,
                    SpriteEffects.None,
                    0f);
            }

            // Chave tensionadora em L acoplada na base do rasgo da chave, girando junto com o cilindro!
            float wrenchLen = _plugHitRect.Width * 0.46f;
            Vector2 slotDir = new Vector2(MathF.Sin(drawAng), -MathF.Cos(drawAng));
            Vector2 wrenchBase = center - slotDir * (_plugHitRect.Width * 0.24f);
            Vector2 wrenchArmDir = new Vector2(MathF.Cos(drawAng), MathF.Sin(drawAng));
            Vector2 wrenchEnd = wrenchBase + wrenchArmDir * wrenchLen;

            Color wrenchCol = allSet
                ? (hovered ? new Color(188, 224, 194, 255) : new Color(152, 186, 162, 255))
                : (hovered ? new Color(204, 184, 138, 255) : new Color(142, 152, 148, 255));
            GUI.DrawLine(sb, wrenchBase + new Vector2(0f, S(2f)), wrenchEnd + new Vector2(0f, S(2f)), Color.Black * 0.55f, width: Math.Max(3.5f, S(4.2f)));
            GUI.DrawLine(sb, wrenchBase, wrenchEnd, wrenchCol, width: Math.Max(3.2f, S(3.8f)));
            GUI.DrawLine(sb, wrenchBase - new Vector2(0f, S(0.8f)), wrenchEnd - new Vector2(0f, S(0.8f)), Color.White * 0.25f, width: Math.Max(1f, S(1.2f)));

            // Indicação clicável logo abaixo do miolo.
            string turnHint = allSet
                ? T("rte.ui.cab_lock.click_turn", "CLICK TO TURN")
                : T("rte.ui.cab_lock.tension_lbl", "TENSION");
            VanillaUiTheme.DrawCenteredText(
                sb,
                turnHint,
                new Vector2(_rightBayRect.Center.X, _plugHitRect.Bottom + Si(10f)),
                allSet ? VanillaUiTheme.NominalGreen : VanillaUiTheme.TextDim,
                UiFontRole.Caption,
                Scale * 0.84f,
                _rightBayRect.Width);

            // Divisor + integridade da gazua (3 segmentos metálicos) na parte inferior direita.
            int divY = _rightBayRect.Bottom - Si(30f);
            MinigameRenderHelpers.DrawVanillaDivider(
                sb,
                new Rectangle(_rightBayRect.X + Si(4f), divY, Math.Max(20, _rightBayRect.Width - Si(8f)), 2),
                vertical: false);

            int maxStrikes = ModBalanceConfig.Minigames.CabinetLockpick.MaxPickStrikes;
            string pickLbl = Tf("rte.ui.cab_lock.pick_hp", "PICK: {0}/{1}", _strikesRemaining, maxStrikes);
            int segY = _rightBayRect.Bottom - Si(10f);
            VanillaUiTheme.DrawCenteredText(
                sb,
                pickLbl,
                new Vector2(_rightBayRect.Center.X, segY - Si(9f)),
                _strikesRemaining <= 1 ? VanillaUiTheme.CriticalRed : VanillaUiTheme.TextDim,
                UiFontRole.Caption,
                Scale * 0.86f,
                _rightBayRect.Width);

            int segGap = Si(3f);
            int totalSegW = Math.Max(36, _rightBayRect.Width - Si(14f));
            int segW = Math.Max(8, (totalSegW - segGap * (maxStrikes - 1)) / maxStrikes);
            int segH = Math.Max(5, Si(6f));
            int startX = _rightBayRect.Center.X - (segW * maxStrikes + segGap * (maxStrikes - 1)) / 2;

            for (int i = 0; i < maxStrikes; i++)
            {
                bool intact = i < _strikesRemaining;
                Color col = intact
                    ? (_strikesRemaining == 1 ? VanillaUiTheme.CriticalRed : VanillaUiTheme.NominalGreen)
                    : new Color(34, 38, 38, 200);
                var segRect = new Rectangle(startX + i * (segW + segGap), segY, segW, segH);
                GUI.DrawRectangle(sb, segRect, col, isFilled: true);
                GUI.DrawRectangle(sb, segRect, VanillaUiTheme.BorderSteel, isFilled: false);
            }
        }

        private string GetTacticalHint(out Color color)
        {
            if (AreAllPinsSet())
            {
                color = VanillaUiTheme.NominalGreen;
                return T("rte.ui.cab_lock.hint_ready", "ALL PINS SET — CLICK CYLINDER TO TURN");
            }
            if (_transientHint == 2)
            {
                color = VanillaUiTheme.CriticalRed;
                return T("rte.ui.cab_lock.hint_overset", "OVERSET! PUSHED TOO HIGH!");
            }
            if (_transientHint == 3)
            {
                color = VanillaUiTheme.NominalGreen;
                return T("rte.ui.cab_lock.hint_set", "PIN CLICKED — NEXT PIN");
            }
            if (_transientHint == 1)
            {
                color = VanillaUiTheme.AmberAlert;
                return T("rte.ui.cab_lock.hint_loose", "LOOSE PIN — TRY ANOTHER");
            }
            if (_isLifting && _selectedPin == ActiveBindingPinIndex)
            {
                float err = MathF.Abs(_pins[_selectedPin].CurrentLift - _pins[_selectedPin].TargetLift);
                if (err <= _shearTolerance)
                {
                    color = VanillaUiTheme.NominalGreen;
                    return T("rte.ui.cab_lock.hint_release", "SHEAR LINE — RELEASE!");
                }
                color = VanillaUiTheme.CyanTelemetry;
                return T("rte.ui.cab_lock.hint_binding", "BINDING PIN (SLOW) — LIFT TO LINE");
            }

            color = VanillaUiTheme.TextDim;
            return T("rte.ui.cab_lock.hint_idle", "HOLD LMB/W ON BINDING PIN (SHIFT: FINE)");
        }

        private int FindChamberAtX(float x)
        {
            for (int i = 0; i < _pinCount; i++)
            {
                Rectangle r = _chamberRects[i];
                int pad = Si(4f);
                if (x >= r.X - pad && x <= r.Right + pad) return i;
            }
            return -1;
        }

        private static void EnsureTextures(GraphicsDevice gd)
        {
            if (gd == null || gd.IsDisposed) return;
            if (_texDevice == gd && _lockBodyTex != null && !_lockBodyTex.IsDisposed && _plugFaceTex != null && !_plugFaceTex.IsDisposed) return;

            DisposeStaticTextures();
            _texDevice = gd;

            // 1. Textura da carcaça metálica do cilindro (aço fundido em cima + latão escovado no plug inferior).
            var body = new Texture2D(gd, BodyTexW, BodyTexH, false, SurfaceFormat.Color);
            var bData = new Color[BodyTexW * BodyTexH];
            int shearPx = (int)(BodyTexH * 0.43f);

            for (int y = 0; y < BodyTexH; y++)
            {
                int row = y * BodyTexW;
                bool isUpper = y < shearPx;
                for (int x = 0; x < BodyTexW; x++)
                {
                    float hGrain = (Hash2D(x / 3, y, 7103) - 0.5f) * 14f;
                    float speck = (Hash2D(x, y, 7309) - 0.5f) * 8f;
                    float vGrad = isUpper
                        ? (1f - (y / (float)Math.Max(1, shearPx)) * 0.22f)
                        : (0.86f + ((y - shearPx) / (float)Math.Max(1, BodyTexH - shearPx)) * 0.14f);

                    float r, g, b;
                    if (isUpper)
                    {
                        r = (48f + hGrain + speck) * vGrad;
                        g = (55f + hGrain + speck) * vGrad;
                        b = (53f + hGrain + speck) * vGrad;
                    }
                    else
                    {
                        // Plug inferior em latão/bronze industrial desgastado.
                        r = (56f + hGrain + speck) * vGrad;
                        g = (52f + hGrain + speck) * vGrad;
                        b = (42f + hGrain + speck) * vGrad;
                    }

                    // Parafusos sextavados nos 4 cantos da carcaça.
                    int bx = x < BodyTexW / 2 ? 9 : BodyTexW - 10;
                    int by = y < BodyTexH / 2 ? 9 : BodyTexH - 10;
                    float bd = MathF.Sqrt((x - bx) * (x - bx) + (y - by) * (y - by));
                    if (bd < 4.5f)
                    {
                        float dome = MathF.Sqrt(Math.Max(0f, 1f - (bd / 4.5f) * (bd / 4.5f)));
                        r = 38f + dome * 32f;
                        g = 43f + dome * 34f;
                        b = 41f + dome * 32f;
                    }

                    int border = Math.Min(Math.Min(x, BodyTexW - 1 - x), Math.Min(y, BodyTexH - 1 - y));
                    if (border <= 1) { r *= 0.45f; g *= 0.45f; b *= 0.45f; }
                    else if (border == 2) { r += 12f; g += 14f; b += 13f; }

                    bData[row + x] = new Color(
                        (int)Math.Clamp(r, 0f, 255f),
                        (int)Math.Clamp(g, 0f, 255f),
                        (int)Math.Clamp(b, 0f, 255f),
                        255);
                }
            }
            body.SetData(bData);
            _lockBodyTex = body;

            // 2. Textura circular 3D da face frontal do miolo de fechadura (aço + núcleo de latão + rasgo de chave).
            var plug = new Texture2D(gd, PlugTexSz, PlugTexSz, false, SurfaceFormat.Color);
            var pData = new Color[PlugTexSz * PlugTexSz];
            float c = (PlugTexSz - 1) * 0.5f;
            float outerR = PlugTexSz * 0.47f;
            float coreR = PlugTexSz * 0.34f;

            for (int y = 0; y < PlugTexSz; y++)
            {
                int row = y * PlugTexSz;
                float dy = y - c;
                for (int x = 0; x < PlugTexSz; x++)
                {
                    float dx = x - c;
                    float dist = MathF.Sqrt(dx * dx + dy * dy);
                    if (dist > outerR + 1.2f)
                    {
                        pData[row + x] = Color.Transparent;
                        continue;
                    }

                    float alpha = Math.Clamp((outerR - dist) * 1.4f + 0.5f, 0f, 1f);
                    float light = (-dx * 0.65f - dy * 0.75f) / outerR;
                    float grain = (Hash2D(x, y, 8117) - 0.5f) * 12f;

                    float r, g, b;
                    if (dist > coreR)
                    {
                        // Aro externo de aço fundido.
                        float ringLum = 64f + light * 26f + grain;
                        if (MathF.Abs(dist - coreR) < 2.2f || outerR - dist < 2.2f) ringLum *= 0.48f;
                        r = ringLum * 0.96f;
                        g = ringLum * 1.02f;
                        b = ringLum * 1.00f;
                    }
                    else
                    {
                        // Núcleo giratório em latão escovado.
                        float coreLum = 104f + light * 28f + grain;
                        r = coreLum * 1.08f;
                        g = coreLum * 0.94f;
                        b = coreLum * 0.58f;

                        // Rasgo zigue-zague realista da chave no centro do miolo.
                        bool inKeySlot = MathF.Abs(dx) < 4.5f && dy > -coreR * 0.72f && dy < coreR * 0.74f;
                        bool inWard = dy > -6f && dy < 8f && dx > 0f && dx < 8.5f;
                        if (inKeySlot || inWard)
                        {
                            r = 12f; g = 14f; b = 14f;
                        }
                    }

                    pData[row + x] = new Color(
                        (int)Math.Clamp(r, 0f, 255f),
                        (int)Math.Clamp(g, 0f, 255f),
                        (int)Math.Clamp(b, 0f, 255f),
                        (int)Math.Clamp(alpha * 255f, 0f, 255f));
                }
            }
            plug.SetData(pData);
            _plugFaceTex = plug;
        }

        private static float Hash2D(int x, int y, int seed)
        {
            unchecked
            {
                int h = x * 374761393 + y * 668265263 + seed * 1442695041;
                h = (h ^ (h >> 13)) * 1274126177;
                h ^= h >> 16;
                return (h & 0x00FFFFFF) / 16777215f;
            }
        }

        private void ComputeLayout(Rectangle canvasRect)
        {
            int rightW = Math.Max(Si(82f), (int)MathF.Round(canvasRect.Width * 0.29f));
            int divGap = Si(6f);
            int leftW = Math.Max(140, canvasRect.Width - rightW - divGap);

            _leftBayRect = new Rectangle(canvasRect.X, canvasRect.Y, leftW, canvasRect.Height);
            _vDividerX = _leftBayRect.Right + divGap / 2 - 1;
            _rightBayRect = new Rectangle(_leftBayRect.Right + divGap, canvasRect.Y, rightW, canvasRect.Height);

            int topLedMargin = Si(18f);
            int bottomHintMargin = Si(18f);
            _housingRect = new Rectangle(
                _leftBayRect.X + Si(6f),
                _leftBayRect.Y + topLedMargin,
                Math.Max(100, _leftBayRect.Width - Si(12f)),
                Math.Max(80, _leftBayRect.Height - topLedMargin - bottomHintMargin));

            _shearLineY = _housingRect.Y + (int)MathF.Round(_housingRect.Height * 0.43f);

            int innerPadX = Si(16f);
            int availW = Math.Max(60, _housingRect.Width - innerPadX * 2);
            int chW = Math.Clamp(Si(18f), 12, Math.Max(12, availW / (_pinCount * 2 - 1) + Si(4f)));
            int chH = Math.Max(48, (int)MathF.Round(_housingRect.Height * 0.72f));
            float stepX = _pinCount > 1 ? (availW - chW) / (float)(_pinCount - 1) : 0f;

            for (int i = 0; i < _pinCount; i++)
            {
                int cx = _housingRect.X + innerPadX + (int)MathF.Round(i * stepX);
                _chamberRects[i] = new Rectangle(cx, _housingRect.Y + Si(4f), chW, chH);
            }

            // Miolo frontal grande e centralizado na parte superior-central da baia direita (substituindo o botão vermelho).
            int plugAreaTop = _rightBayRect.Y + Si(20f);
            int plugAreaBot = _rightBayRect.Bottom - Si(46f);
            int plugSz = Math.Clamp(Math.Min(_rightBayRect.Width - Si(14f), plugAreaBot - plugAreaTop), Si(44f), Si(72f));
            _plugHitRect = new Rectangle(
                _rightBayRect.Center.X - plugSz / 2,
                plugAreaTop + Math.Max(0, (plugAreaBot - plugAreaTop - plugSz) / 2),
                plugSz,
                plugSz);
        }

        private void UpdateStatusReadout()
        {
            if (IsEndingTransition) return;
            StatusReadout = Tf("rte.ui.cab_lock.status", "PINS: {0}/{1} | PICK: {2}", _bindingStep, _pinCount, _strikesRemaining);
        }
    }
}
#endif
