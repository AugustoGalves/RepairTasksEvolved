#if CLIENT
using System;
using System.Globalization;
using Barotrauma;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Input;
using RepairTasksEvolved.Client.UI;
using RepairTasksEvolved.Config;
using RepairTasksEvolved.Core;

namespace RepairTasksEvolved.Client.Minigames.Implementations.TurretLoader
{
    /// <summary>
    /// Minigame de Carregador de Armamento (2/2): Calibragem de Disparo e Sincronismo de Culatra.
    /// - Esquerda superior: mostrador semicircular vanilla do Reator (Impulso) + barra vertical vanilla (Sincronismo).
    /// - Esquerda inferior: 2 dials rotativos acoplados (TENSÃO e CADÊNCIA; arraste/scroll, SHIFT = passo fino).
    /// - Direita: PowerButton vanilla (CALIBRAR) no topo superior direito + telemetria de status.
    /// </summary>
    public sealed class LoaderCalibrateTimingMinigame : RepairMinigameBase
    {
        // Sprites nativos do Reator vanilla (UIAtlasDevices.png + Content/Items/Reactor/reactor.png).
        private static readonly Rectangle VanillaTempFrameTopSrc = new Rectangle(92, 517, 59, 16);
        private static readonly Rectangle VanillaTempFrameMidSrc = new Rectangle(92, 533, 59, 233);
        private static readonly Rectangle VanillaTempFrameBotSrc = new Rectangle(92, 766, 59, 16);
        private static readonly Rectangle VanillaTempBarSrc = new Rectangle(290, 414, 66, 47);
        private static readonly Rectangle VanillaRangeTriLeftSrc = new Rectangle(31, 614, 21, 25);
        private static readonly Rectangle VanillaRangeTriRightSrc = new Rectangle(62, 614, 21, 25);
        private static readonly Rectangle VanillaReactorDialSrc = new Rectangle(544, 770, 441, 240);
        private static readonly Rectangle VanillaMeterPointerSrc = new Rectangle(938, 846, 31, 167);
        private static readonly Vector2 VanillaMeterPointerOrigin = new Vector2(15.5f, 150.3f);

        private static readonly Color BarSlateColor = new Color(92, 118, 130, 255);
        private static readonly Color BarMossGreenColor = new Color(82, 126, 94, 255);
        private static readonly Color BarMutedAmberColor = new Color(174, 132, 62, 255);

        private const int ArcTexW = 256;
        private const int ArcTexH = 140;
        private static GraphicsDevice? _arcDevice;
        private static Texture2D? _arcBackdropTex;
        private static Color[]? _arcBuf;
        private static float _cachedArcMin = -1f;
        private static float _cachedArcMax = -1f;
        private static bool _cachedArcOk;

        private readonly Vector2[] _dialCenters = new Vector2[2];
        private float _dialRadius;

        // Controles do jogador (0..100) e alvos secretos.
        private float _voltageDial;
        private float _cadenceDial;
        private float _targetVoltage;
        private float _targetCadence;

        // Leituras físicas acopladas (0..1).
        private float _impulseReadout;
        private float _timingReadout;
        private float _impulseTargetMin;
        private float _impulseTargetMax;
        private float _timingTargetMin;
        private float _timingTargetMax;
        private float _animTime;

        private Rectangle _leftBayRect;
        private Rectangle _rightBayRect;
        private Rectangle _impulseDialRect;
        private Rectangle _timingBarRect;
        private Rectangle _confirmModuleRect;
        private Rectangle _confirmHitRect;
        private int _vDividerX;
        private int _hLeftDivY;
        private int _hRightDivY;

        private string _txtCalibrateBtn = string.Empty;

        protected override void OnInitialize()
        {
            float skill = Context.EffectiveSkillFactor;
            float diff = Context.FinalDifficulty;

            _targetVoltage = 32f + (float)Rng.NextDouble() * 38f;
            _targetCadence = 30f + (float)Rng.NextDouble() * 40f;

            // Posição inicial garantidamente fora da zona alvo.
            _voltageDial = Math.Clamp(_targetVoltage + (Rng.Next(2) == 0 ? 28f : -28f), 8f, 92f);
            _cadenceDial = Math.Clamp(_targetCadence + (Rng.Next(2) == 0 ? -28f : 28f), 8f, 92f);

            float halfTol = Math.Clamp(
                ModBalanceConfig.Minigames.TurretLoader.BaseCalibTolerance * MathHelper.Lerp(0.84f, 1.22f, skill) / Math.Clamp(0.88f + diff * 0.28f, 0.85f, 1.30f),
                0.06f,
                0.115f);

            // Centro nominal nos mostradores (62% no mostrador de impulso, 60% na barra de sincronismo).
            _impulseTargetMin = 0.62f - halfTol;
            _impulseTargetMax = 0.62f + halfTol;
            _timingTargetMin = 0.60f - halfTol;
            _timingTargetMax = 0.60f + halfTol;

            _animTime = 0f;
            _txtCalibrateBtn = T("rte.ui.ldr_cal.confirm", "CALIBRATE");
            RecomputePhysicalOutputs();
            UpdateStatusReadout();
        }

        private void RecomputePhysicalOutputs()
        {
            float dv = (_voltageDial - _targetVoltage) / 100f;
            float dc = (_cadenceDial - _targetCadence) / 100f;

            // Acoplamento cruzado realista: tensão afeta principalmente impulso e um pouco sincronismo; cadência vice-versa.
            _impulseReadout = Math.Clamp(0.62f + dv * 1.15f + dc * 0.34f, 0.02f, 0.98f);
            _timingReadout = Math.Clamp(0.60f + dc * 1.12f - dv * 0.36f, 0.02f, 0.98f);
        }

        private bool IsImpulseOk() => _impulseReadout >= _impulseTargetMin && _impulseReadout <= _impulseTargetMax;
        private bool IsTimingOk() => _timingReadout >= _timingTargetMin && _timingReadout <= _timingTargetMax;
        private bool IsCalibrated() => IsImpulseOk() && IsTimingOk();

        public override void OnMouseDown(MinigameMouseButton button, Vector2 mousePos, Rectangle canvasRect)
        {
            base.OnMouseDown(button, mousePos, canvasRect);
            if (IsEndingTransition || button != MinigameMouseButton.Left) return;

            ComputeLayout(canvasRect);
            if (_confirmHitRect.Contains((int)mousePos.X, (int)mousePos.Y))
            {
                TryValidateCalibration();
                return;
            }

            TryBeginDialDrag(mousePos, _dialCenters, _dialRadius);
        }

        public override void OnMouseScroll(int scrollDelta, Vector2 mousePos, Rectangle canvasRect)
        {
            if (IsEndingTransition || scrollDelta == 0) return;
            ComputeLayout(canvasRect);
            HandleDialScroll(scrollDelta, mousePos, _dialCenters, _dialRadius, StepDial);
        }

        public override void OnKeyDown(Keys key)
        {
            if (IsEndingTransition) return;
            if (key == Keys.Enter)
            {
                TryValidateCalibration();
                return;
            }
            base.OnKeyDown(key);
        }

        private void StepDial(int index, int steps)
        {
            float stepSize = IsFineMode() ? 1.0f : 3.0f;
            if (index == 0) _voltageDial = Math.Clamp(_voltageDial + steps * stepSize, 0f, 100f);
            else _cadenceDial = Math.Clamp(_cadenceDial + steps * stepSize, 0f, 100f);

            RecomputePhysicalOutputs();
            Context.Audio.PlayDialTick();
        }

        private void TryValidateCalibration()
        {
            if (IsCalibrated())
            {
                Context.Audio.PlayDoorLatch();
                string okMsg = T("rte.ui.ldr_cal.outcome_ok", "LOADER CALIBRATED");
                OutcomeBannerText = okMsg;
                StatusReadout = okMsg;
                TriggerSuccessTransition(duration: 1.15f);
            }
            else
            {
                string failMsg = T("rte.ui.ldr_cal.outcome_fail", "MISFIRE CALIBRATION");
                OutcomeBannerText = failMsg;
                StatusReadout = failMsg;
                TriggerFailureTransition(duration: 1.25f);
            }
        }

        public override void Update(float deltaTime, Rectangle canvasRect, Vector2 mousePos)
        {
            ComputeLayout(canvasRect);
            _animTime += deltaTime;
            if (IsEndingTransition) return;

            UpdateDialDrag(mousePos, StepDial);
            RecomputePhysicalOutputs();
            UpdateStatusReadout();
        }

        public override void Draw(SpriteBatch sb, Rectangle canvasRect, Vector2 mousePos)
        {
            ComputeLayout(canvasRect);

            MinigameRenderHelpers.DrawVanillaDivider(
                sb,
                new Rectangle(_vDividerX, canvasRect.Y + Si(4f), 2, Math.Max(20, canvasRect.Height - Si(8f))),
                vertical: true);

            DrawInstrumentsAndDialsBay(sb, mousePos);
            DrawRightControlBay(sb, mousePos);
        }

        private void DrawInstrumentsAndDialsBay(SpriteBatch sb, Vector2 mousePos)
        {
            bool impOk = IsImpulseOk();
            bool timOk = IsTimingOk();

            // 1. Mostrador semicircular do Reator vanilla (IMPULSO).
            DrawImpulseSemiDial(sb, impOk);

            // 2. Barra vertical do Reator vanilla (SINCRONISMO).
            DrawTimingVerticalMeter(sb, timOk);

            // 3. Divisor horizontal entre instrumentos (cima) e dials rotativos (baixo).
            MinigameRenderHelpers.DrawVanillaDivider(
                sb,
                new Rectangle(_leftBayRect.X + Si(4f), _hLeftDivY, Math.Max(40, _leftBayRect.Width - Si(8f)), 2),
                vertical: false);

            // 4. Dois dials rotativos industriais (TENSÃO e CADÊNCIA).
            string voltLbl = T("rte.ui.ldr_cal.dial_voltage", "PULSE");
            string cadLbl = T("rte.ui.ldr_cal.dial_cadence", "TIMING");
            DrawRotaryDial(sb, 0, _dialCenters[0], _dialRadius, _voltageDial / 100f, voltLbl, $"{(int)MathF.Round(_voltageDial)}%", mousePos);
            DrawRotaryDial(sb, 1, _dialCenters[1], _dialRadius, _cadenceDial / 100f, cadLbl, $"{(int)MathF.Round(_cadenceDial)}%", mousePos);

            // 5. Dica tática na base.
            string hint = IsCalibrated()
                ? T("rte.ui.ldr_cal.hint_ready", "CALIBRATED — PRESS BUTTON")
                : (IsFineMode()
                    ? T("rte.ui.ldr_cal.hint_fine", "FINE STEP (SHIFT)")
                    : T("rte.ui.ldr_cal.hint_tune", "DRAG / SCROLL DIALS (SHIFT: FINE)"));
            VanillaUiTheme.DrawCenteredText(
                sb,
                hint,
                new Vector2(_leftBayRect.Center.X, _leftBayRect.Bottom - Si(6f)),
                IsCalibrated() ? VanillaUiTheme.NominalGreen : VanillaUiTheme.TextDim,
                UiFontRole.Caption,
                Scale * 0.88f,
                _leftBayRect.Width);
        }

        internal static void DisposeStaticTextures()
        {
            if (_arcBackdropTex != null && !_arcBackdropTex.IsDisposed) _arcBackdropTex.Dispose();
            _arcBackdropTex = null;
            _arcDevice = null;
            _arcBuf = null;
            _cachedArcMin = -1f;
            _cachedArcMax = -1f;
        }

        private void EnsureArcBackdropTexture(GraphicsDevice gd, bool isOk)
        {
            if (gd == null || gd.IsDisposed) return;
            bool needRebuild = _arcDevice != gd || _arcBackdropTex == null || _arcBackdropTex.IsDisposed
                || MathF.Abs(_cachedArcMin - _impulseTargetMin) > 0.001f
                || MathF.Abs(_cachedArcMax - _impulseTargetMax) > 0.001f
                || _cachedArcOk != isOk;
            if (!needRebuild) return;

            if (_arcDevice != gd || _arcBackdropTex == null || _arcBackdropTex.IsDisposed)
            {
                if (_arcBackdropTex != null && !_arcBackdropTex.IsDisposed) _arcBackdropTex.Dispose();
                _arcDevice = gd;
                _arcBackdropTex = new Texture2D(gd, ArcTexW, ArcTexH, false, SurfaceFormat.Color);
            }

            _arcBuf ??= new Color[ArcTexW * ArcTexH];
            _cachedArcMin = _impulseTargetMin;
            _cachedArcMax = _impulseTargetMax;
            _cachedArcOk = isOk;

            // Proporções exatas do FissionRateMeter (441×240) mapeadas para 256×140 em uma única textura contínua (sem linhas/divisões).
            float sx = ArcTexW / (float)VanillaReactorDialSrc.Width;
            float sy = ArcTexH / (float)VanillaReactorDialSrc.Height;
            float cx = ArcTexW * 0.5f;
            float cy = ArcTexH * 0.933f;

            float outerMinR = 172f * sx;
            float outerMaxR = 208f * sx;
            float innerMinR = 74f * sx;
            float innerMaxR = 94f * sx;

            const float minAng = -1.32f;
            const float maxAng = 1.32f;
            float okMinAng = MathHelper.Lerp(minAng, maxAng, _impulseTargetMin);
            float okMaxAng = MathHelper.Lerp(minAng, maxAng, _impulseTargetMax);

            Color amberCol = new Color(142, 98, 40, 240);
            Color greenCol = new Color(60, 126, 78, 250);
            Color redCol = new Color(168, 50, 44, 245);
            Color innerCol = isOk ? new Color(62, 122, 78, 238) : new Color(102, 62, 46, 220);

            for (int y = 0; y < ArcTexH; y++)
            {
                int row = y * ArcTexW;
                float dy = cy - y;
                for (int x = 0; x < ArcTexW; x++)
                {
                    float dx = x - cx;
                    float r = MathF.Sqrt(dx * dx + dy * dy);
                    float ang = MathF.Atan2(dx, dy);

                    if (dy >= -4f && r >= outerMinR && r <= outerMaxR && ang >= -1.52f && ang <= 1.52f)
                    {
                        Color col = ang < okMinAng ? amberCol : (ang <= okMaxAng ? greenCol : redCol);
                        // Leve escurecimento nas extremidades radiais para profundidade realista atrás do vidro.
                        float radialT = (r - outerMinR) / Math.Max(1f, outerMaxR - outerMinR);
                        float shade = 0.86f + 0.14f * MathF.Sin(radialT * MathF.PI);
                        _arcBuf[row + x] = new Color(
                            (int)(col.R * shade),
                            (int)(col.G * shade),
                            (int)(col.B * shade),
                            (int)col.A);
                    }
                    else if (dy >= 0f && r >= innerMinR && r <= innerMaxR && ang >= -1.30f && ang <= 1.30f)
                    {
                        _arcBuf[row + x] = innerCol;
                    }
                    else
                    {
                        _arcBuf[row + x] = Color.Transparent;
                    }
                }
            }

            _arcBackdropTex.SetData(_arcBuf);
        }

        private void DrawImpulseSemiDial(SpriteBatch sb, bool isOk)
        {
            Texture2D? reactorTex = GetReactorAtlasTexture();
            Texture2D? devicesTex = GetDevicesAtlasTexture();
            EnsureArcBackdropTexture(sb.GraphicsDevice, isOk);

            string impLbl = T("rte.ui.ldr_cal.impulse_lbl", "IMPULSE");
            VanillaUiTheme.DrawCenteredText(
                sb,
                impLbl,
                new Vector2(_impulseDialRect.Center.X, _impulseDialRect.Y - Si(7f)),
                isOk ? VanillaUiTheme.NominalGreen : VanillaUiTheme.TextNormal,
                UiFontRole.Caption,
                Scale * 0.90f,
                _impulseDialRect.Width + Si(8f));

            float dialScale = _impulseDialRect.Width / (float)VanillaReactorDialSrc.Width;
            Vector2 pivot = new Vector2(_impulseDialRect.X + _impulseDialRect.Width * 0.5f, _impulseDialRect.Y + _impulseDialRect.Height * 0.892f);

            const float minAng = -1.32f;
            const float maxAng = 1.32f;

            // 1. Arco contínuo pré-renderizado em peça única (sem divisões ou riscos entre segmentos!).
            if (_arcBackdropTex != null && !_arcBackdropTex.IsDisposed)
            {
                sb.Draw(_arcBackdropTex, _impulseDialRect, Color.White);
            }

            // 2. Carcaça e vidro riscado originais do FissionRateMeter (reactor.png).
            if (reactorTex != null)
            {
                sb.Draw(reactorTex, _impulseDialRect, VanillaReactorDialSrc, Color.White);
            }
            else
            {
                GUI.DrawRectangle(sb, _impulseDialRect, VanillaUiTheme.RecessSurface, isFilled: true);
                GUI.DrawRectangle(sb, _impulseDialRect, VanillaUiTheme.BorderSteel, isFilled: false);
            }

            float jitterAng = GetJitter(0.25f).X * 0.004f;
            float pointerAng = MathHelper.Lerp(minAng, maxAng, _impulseReadout) + jitterAng;
            if (devicesTex != null)
            {
                sb.Draw(devicesTex, pivot, VanillaMeterPointerSrc, Color.White, pointerAng, VanillaMeterPointerOrigin, dialScale, SpriteEffects.None, 0f);
            }
            else
            {
                Vector2 tip = pivot + new Vector2(MathF.Sin(pointerAng), -MathF.Cos(pointerAng)) * (140f * dialScale);
                GUI.DrawLine(sb, pivot, tip, VanillaUiTheme.CriticalRed, width: 2f);
            }
        }

        private void DrawTimingVerticalMeter(SpriteBatch sb, bool isOk)
        {
            Texture2D? devicesTex = GetDevicesAtlasTexture();
            string timLbl = T("rte.ui.ldr_cal.timing_lbl", "SYNC");
            VanillaUiTheme.DrawCenteredText(
                sb,
                timLbl,
                new Vector2(_timingBarRect.Center.X, _timingBarRect.Y - Si(7f)),
                isOk ? VanillaUiTheme.NominalGreen : VanillaUiTheme.TextNormal,
                UiFontRole.Caption,
                Scale * 0.90f,
                _timingBarRect.Width + Si(26f));

            Rectangle inner = GetVerticalMeterInnerRect(_timingBarRect, out int capH);
            if (devicesTex != null)
            {
                int midH = Math.Max(0, _timingBarRect.Height - capH * 2);
                sb.Draw(devicesTex, new Rectangle(_timingBarRect.X, _timingBarRect.Y, _timingBarRect.Width, capH), VanillaTempFrameTopSrc, Color.White);
                if (midH > 0) sb.Draw(devicesTex, new Rectangle(_timingBarRect.X, _timingBarRect.Y + capH, _timingBarRect.Width, midH), VanillaTempFrameMidSrc, Color.White);
                sb.Draw(devicesTex, new Rectangle(_timingBarRect.X, _timingBarRect.Bottom - capH, _timingBarRect.Width, capH), VanillaTempFrameBotSrc, Color.White);
            }
            else
            {
                GUI.DrawRectangle(sb, _timingBarRect, VanillaUiTheme.RecessSurface, isFilled: true);
                GUI.DrawRectangle(sb, _timingBarRect, VanillaUiTheme.BorderSteel, isFilled: false);
            }

            int fillH = (int)MathF.Round(inner.Height * _timingReadout);
            if (fillH > 0)
            {
                Color col = isOk ? BarMossGreenColor : (_timingReadout > _timingTargetMax ? BarMutedAmberColor : BarSlateColor);
                var fillRect = new Rectangle(inner.X, inner.Bottom - fillH, inner.Width, fillH);
                if (devicesTex != null) sb.Draw(devicesTex, fillRect, VanillaTempBarSrc, col);
                else GUI.DrawRectangle(sb, fillRect, col, isFilled: true);
            }

            int yTop = inner.Bottom - (int)MathF.Round(inner.Height * _timingTargetMax);
            int yBot = inner.Bottom - (int)MathF.Round(inner.Height * _timingTargetMin);
            int bandH = Math.Max(6, yBot - yTop);
            int triW = Math.Clamp((int)MathF.Round(inner.Width * 0.41f), 5, Math.Max(5, inner.Width / 2 - 1));
            int triH = Math.Clamp((int)MathF.Round(triW * (25f / 21f)), 6, Math.Max(6, bandH - 1));
            triW = Math.Max(5, (int)MathF.Round(triH * (21f / 25f)));
            if (devicesTex != null)
            {
                sb.Draw(devicesTex, new Rectangle(inner.X - 1, yTop - triH / 2, triW, triH), VanillaRangeTriLeftSrc, Color.White);
                sb.Draw(devicesTex, new Rectangle(inner.Right + 1 - triW, yTop - triH / 2, triW, triH), VanillaRangeTriRightSrc, Color.White);
                sb.Draw(devicesTex, new Rectangle(inner.X - 1, yBot - triH / 2, triW, triH), VanillaRangeTriLeftSrc, Color.White);
                sb.Draw(devicesTex, new Rectangle(inner.Right + 1 - triW, yBot - triH / 2, triW, triH), VanillaRangeTriRightSrc, Color.White);
            }
        }

        private void DrawRotaryDial(SpriteBatch sb, int idx, Vector2 center, float radius, float norm, string label, string valueText, Vector2 mousePos)
        {
            bool hovered = Vector2.Distance(mousePos, center) <= radius + S(6f);
            bool dragging = ActiveDialIndex == idx;

            MinigameRenderHelpers.DrawRotaryDial(
                sb,
                center,
                radius,
                Math.Clamp(norm, 0f, 1f),
                label,
                valueText,
                dragging ? VanillaUiTheme.CyanTelemetry : (hovered ? VanillaUiTheme.AmberAlert : VanillaUiTheme.TextBright),
                hovered || dragging);
        }

        private void DrawRightControlBay(SpriteBatch sb, Vector2 mousePos)
        {
            bool impOk = IsImpulseOk();
            bool timOk = IsTimingOk();
            bool ready = impOk && timOk;

            MinigameRenderHelpers.DrawPowerButtonModule(
                sb,
                _confirmModuleRect,
                _txtCalibrateBtn,
                mousePos,
                Scale,
                indicatorLit: ready,
                out _confirmHitRect,
                indicatorStyleName: "IndicatorLightGreen",
                enabled: !IsEndingTransition,
                alignRight: false,
                autoFitWidth: true);

            MinigameRenderHelpers.DrawVanillaDivider(
                sb,
                new Rectangle(_rightBayRect.X + Si(4f), _hRightDivY, Math.Max(20, _rightBayRect.Width - Si(8f)), 2),
                vertical: false);

            int ledSz = Math.Max(9, Si(11f));
            int row1Y = _hRightDivY + Si(16f);
            int row2Y = _hRightDivY + Si(34f);

            DrawStatusLedRow(sb, _rightBayRect.X + Si(6f), row1Y, ledSz, impOk, T("rte.ui.ldr_cal.impulse_lbl", "IMPULSE"));
            DrawStatusLedRow(sb, _rightBayRect.X + Si(6f), row2Y, ledSz, timOk, T("rte.ui.ldr_cal.timing_lbl", "SYNC"));
        }

        private void DrawStatusLedRow(SpriteBatch sb, int x, int centerY, int ledSz, bool ok, string text)
        {
            var ledRect = new Rectangle(x, centerY - ledSz / 2, ledSz, ledSz);
            MinigameRenderHelpers.DrawStyleSpriteFit(
                sb,
                "IndicatorLightGreen",
                ledRect,
                ok ? GUIComponent.ComponentState.Selected : GUIComponent.ComponentState.None);

            Vector2 sz = VanillaUiTheme.MeasureText(text, UiFontRole.Caption, Scale * 0.86f, _rightBayRect.Width - ledSz - Si(12f));
            VanillaUiTheme.DrawLeftText(
                sb,
                text,
                new Vector2(ledRect.Right + S(5f), centerY - sz.Y * 0.5f),
                ok ? VanillaUiTheme.NominalGreen : VanillaUiTheme.TextDim,
                UiFontRole.Caption,
                Scale * 0.86f,
                _rightBayRect.Width - ledSz - Si(12f));
        }

        private static Texture2D? GetReactorAtlasTexture()
        {
            if (ItemPrefab.Prefabs.TryGet("reactor1".ToIdentifier(), out ItemPrefab? prefab) &&
                prefab?.Sprite?.Texture != null)
            {
                Texture2D tex = prefab.Sprite.Texture;
                if (!tex.IsDisposed && tex.Width >= 985 && tex.Height >= 1010) return tex;
            }
            return null;
        }

        private static Texture2D? GetDevicesAtlasTexture()
        {
            Sprite? s = MinigameRenderHelpers.GetStyleSprite("PowerButton")
                     ?? MinigameRenderHelpers.GetStyleSprite("IndicatorLightGreen");
            Texture2D? tex = s?.Texture;
            return (tex != null && !tex.IsDisposed && tex.Width >= 512 && tex.Height >= 800) ? tex : null;
        }

        private static Rectangle GetVerticalMeterInnerRect(Rectangle gaugeRect, out int capH)
        {
            capH = Math.Min(gaugeRect.Height / 3, Math.Max(4, (int)MathF.Round(gaugeRect.Width * (16f / 59f))));
            int padX = Math.Max(2, (int)MathF.Round(gaugeRect.Width * (5f / 59f)));
            int padY = Math.Max(2, (int)MathF.Round(capH * (6f / 16f)));
            return new Rectangle(gaugeRect.X + padX, gaugeRect.Y + padY, Math.Max(4, gaugeRect.Width - padX * 2), Math.Max(4, gaugeRect.Height - padY * 2));
        }

        private void ComputeLayout(Rectangle canvasRect)
        {
            int rightW = Math.Max(VanillaUiTheme.PowerModuleWidth(Scale) + Si(10f), (int)MathF.Round(canvasRect.Width * 0.29f));
            int divGap = Si(6f);
            int leftW = Math.Max(140, canvasRect.Width - rightW - divGap);

            _leftBayRect = new Rectangle(canvasRect.X, canvasRect.Y, leftW, canvasRect.Height);
            _vDividerX = _leftBayRect.Right + divGap / 2 - 1;
            _rightBayRect = new Rectangle(_leftBayRect.Right + divGap, canvasRect.Y, rightW, canvasRect.Height);

            int topAreaH = (int)MathF.Round(_leftBayRect.Height * 0.47f);
            _hLeftDivY = _leftBayRect.Y + topAreaH;

            // Topo esquerdo: mostrador semicircular (Impulso) + barra vertical (Sincronismo).
            int barColW = Math.Max(Si(36f), (int)MathF.Round(_leftBayRect.Width * 0.24f));
            int dialColW = Math.Max(Si(80f), _leftBayRect.Width - barColW - Si(8f));
            float dialAspect = (float)VanillaReactorDialSrc.Width / VanillaReactorDialSrc.Height;
            int dialMaxH = Math.Max(Si(36f), topAreaH - Si(22f));
            int dialW = Math.Min(dialColW - Si(6f), (int)MathF.Round(dialMaxH * dialAspect));
            int dialH = Math.Max(Si(32f), (int)MathF.Round(dialW / dialAspect));
            int dialX = _leftBayRect.X + (dialColW - dialW) / 2;
            int dialY = _leftBayRect.Y + Si(14f) + Math.Max(0, (dialMaxH - dialH) / 2);
            _impulseDialRect = new Rectangle(dialX, dialY, dialW, dialH);

            int barW = Math.Clamp(Si(22f), 16, Math.Max(16, barColW - Si(10f)));
            int barTop = _leftBayRect.Y + Si(14f);
            int barH = Math.Max(Si(44f), topAreaH - Si(20f));
            int barX = _leftBayRect.X + dialColW + (barColW - barW) / 2;
            _timingBarRect = new Rectangle(barX, barTop, barW, barH);

            // Base esquerda: 2 dials rotativos espaçados uniformemente.
            int dialRowTop = _hLeftDivY + Si(6f);
            int dialRowBot = _leftBayRect.Bottom - Si(14f);
            int dialRowH = Math.Max(Si(42f), dialRowBot - dialRowTop);
            _dialRadius = Math.Clamp(dialRowH * 0.31f, S(14f), S(24f));
            float dialCy = dialRowTop + dialRowH * 0.50f;
            _dialCenters[0] = new Vector2(_leftBayRect.X + _leftBayRect.Width * 0.28f, dialCy);
            _dialCenters[1] = new Vector2(_leftBayRect.X + _leftBayRect.Width * 0.72f, dialCy);

            // Topo superior direito: PowerButton padrão.
            int modH = VanillaUiTheme.PowerModuleHeight(Scale);
            int modW = Math.Min(_rightBayRect.Width - Si(4f), Math.Max(VanillaUiTheme.PowerModuleWidth(Scale), _rightBayRect.Width - Si(6f)));
            _confirmModuleRect = new Rectangle(_rightBayRect.Center.X - modW / 2, _rightBayRect.Y + Si(4f), modW, modH);
            _hRightDivY = _confirmModuleRect.Bottom + Si(8f);
        }

        private void UpdateStatusReadout()
        {
            if (IsEndingTransition) return;
            int impPct = (int)MathF.Round(_impulseReadout * 100f);
            int timPct = (int)MathF.Round(_timingReadout * 100f);
            StatusReadout = Tf("rte.ui.ldr_cal.status", "IMP: {0}% | SYNC: {1}%", impPct, timPct);
        }
    }
}
#endif
