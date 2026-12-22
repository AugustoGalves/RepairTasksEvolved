#if CLIENT
using System;
using Barotrauma;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using RepairTasksEvolved.Client.UI;

namespace RepairTasksEvolved.Client.Minigames.Implementations.NavigationTerminal
{
    public sealed partial class NavCalibrateGyroscopeMinigame
    {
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
                shake = new Vector2(MathF.Sin(_elapsed * 78f) * S(3f) * k, MathF.Cos(_elapsed * 64f) * S(1.5f) * k);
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

            // Telemetria bilateral no topo da área esquerda (Deriva/Torque à esquerda, Pitch/Roll à direita).
            int lineH = Math.Max(11, (int)MathF.Round(12f * Scale));
            int leftBayRight = _layoutLockBtn.Left - Si(14);
            int leftTextX = canvasRect.X + Si(6);
            int leftTextY = canvasRect.Y + Si(4);

            VanillaUiTheme.DrawLeftText(
                sb,
                _driftText,
                new Vector2(leftTextX, leftTextY),
                driftOk ? VanillaUiTheme.NominalGreen : vanillaText,
                UiFontRole.Caption,
                Scale,
                shadow: true);
            string syncStateText = aligned ? "SYNC: OK" : "DRIFT";
            VanillaUiTheme.DrawLeftText(
                sb,
                syncStateText,
                new Vector2(leftTextX, leftTextY + lineH),
                aligned ? VanillaUiTheme.NominalGreen : VanillaUiTheme.TextDim,
                UiFontRole.Caption,
                Scale,
                shadow: true);

            VanillaUiTheme.DrawRightText(
                sb,
                _pitchText,
                new Vector2(leftBayRight, leftTextY),
                pitchOk ? VanillaUiTheme.NominalGreen : vanillaText,
                UiFontRole.Caption,
                Scale,
                shadow: true);
            VanillaUiTheme.DrawRightText(
                sb,
                _rollText,
                new Vector2(leftBayRight, leftTextY + lineH),
                rollOk ? VanillaUiTheme.NominalGreen : vanillaText,
                UiFontRole.Caption,
                Scale,
                shadow: true);

            // Mostradores rotativos na ordem: 1º TORQUE, 2º ARFAGEM, 3º ROLAGEM.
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
                _dialCenters[DialPitch],
                _layoutDialRadius,
                (_pitchOffsetDeg + MaxAngleDeg) / (MaxAngleDeg * 2f),
                _txtDialPitch,
                _pitchDialText,
                pitchOk ? MinigameRenderHelpers.NominalGreen : vanillaText,
                ActiveDialIndex == DialPitch);

            MinigameRenderHelpers.DrawRotaryDial(
                sb,
                _dialCenters[DialRoll],
                _layoutDialRadius,
                (_rollOffsetDeg + MaxAngleDeg) / (MaxAngleDeg * 2f),
                _txtDialRoll,
                _rollDialText,
                rollOk ? MinigameRenderHelpers.NominalGreen : vanillaText,
                ActiveDialIndex == DialRoll);

            // Layout paisagem padronizado: divisória vertical inteira + módulo TRAVAR no topo direito + 3 LEDs empilhados abaixo (TORQUE primeiro).
            int divX = _layoutLockBtn.Left - Si(7);
            MinigameRenderHelpers.DrawVanillaDivider(sb, new Rectangle(divX, canvasRect.Y + Si(6), 2, Math.Max(24, canvasRect.Height - Si(12))), vertical: true);

            string btnText = _isClamping ? _txtClamping : (slipActive ? _txtSlip : _txtLock);
            MinigameRenderHelpers.DrawPowerButtonModule(
                sb,
                _layoutLockBtn,
                btnText,
                mousePos,
                Scale,
                indicatorLit: aligned,
                out _,
                indicatorStyleName: "IndicatorLightGreen",
                enabled: !_isFailed && !IsEndingTransition,
                isPressed: _isClamping,
                alignRight: false,
                autoFitWidth: true);

            int hDivY = _layoutLockBtn.Bottom + Si(7);
            MinigameRenderHelpers.DrawVanillaDivider(sb, new Rectangle(_layoutLockBtn.Left + Si(2), hDivY, Math.Max(16, _layoutLockBtn.Width - Si(4)), 2), vertical: false);

            int ledSize = Math.Max(13, Si(15));
            int availLedsH = Math.Max(ledSize * 3 + 4, (canvasRect.Bottom - Si(6)) - (hDivY + Si(6)));
            int rowStep = Math.Max(ledSize + 3, Math.Min(Si(24), availLedsH / 3));
            int stackH = ledSize + rowStep * 2;
            int firstRowY = hDivY + Si(6) + Math.Max(0, (availLedsH - stackH) / 2);
            int ledColX = _layoutLockBtn.Left + Si(2);
            float maxLblW = Math.Max(26f, _layoutLockBtn.Width - ledSize - Si(7));

            DrawGyroAlignmentRow(sb, ledColX, firstRowY, ledSize, _txtDialTorque, driftOk, maxLblW);
            DrawGyroAlignmentRow(sb, ledColX, firstRowY + rowStep, ledSize, _txtDialPitch, pitchOk, maxLblW);
            DrawGyroAlignmentRow(sb, ledColX, firstRowY + rowStep * 2, ledSize, _txtDialRoll, rollOk, maxLblW);
        }

        private void DrawGyroAlignmentRow(SpriteBatch sb, int x, int y, int ledSize, string label, bool ok, float maxW)
        {
            var ledRect = new Rectangle(x, y, ledSize, ledSize);
            GUIComponent.ComponentState st = ok ? GUIComponent.ComponentState.Selected : GUIComponent.ComponentState.None;
            if (!MinigameRenderHelpers.DrawStyleSpriteFit(sb, "IndicatorLightGreen", ledRect, st, Color.White))
            {
                MinigameRenderHelpers.DrawStatusLed(sb, ledRect.Center.ToVector2(), ledSize * 0.34f, ok ? VanillaUiTheme.NominalGreen : VanillaUiTheme.BorderSteel, ok);
            }
            Vector2 sz = VanillaUiTheme.MeasureText(label, UiFontRole.Caption, Scale, maxW);
            VanillaUiTheme.DrawLeftText(
                sb, label,
                new Vector2(ledRect.Right + Si(4), ledRect.Center.Y - sz.Y * 0.5f),
                ok ? VanillaUiTheme.NominalGreen : VanillaUiTheme.TextDim,
                UiFontRole.Caption, Scale, maxW, shadow: true);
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
            if (canvas == _lastLayoutCanvas && MathF.Abs(currentScale - _lastLayoutScale) < 0.0001f) return;

            _lastLayoutCanvas = canvas;
            _lastLayoutScale = currentScale;

            int padX = Si(6);
            int padY = Si(4);
            int btnW = VanillaUiTheme.PowerModuleWidth(Scale);
            int btnH = VanillaUiTheme.PowerModuleHeight(Scale);
            int sideGap = Si(14);

            // Padrão paisagem: módulo TRAVAR no topo superior direito (igual a Battery e PipeGrid 5x5).
            _layoutLockBtn = new Rectangle(canvas.Right - padX - btnW, canvas.Y + Si(6), btnW, btnH);

            int leftX = canvas.X + padX;
            int leftW = Math.Max(Si(130), _layoutLockBtn.Left - sideGap - leftX);

            // 3 mostradores rotativos na faixa inferior da área esquerda (TORQUE | ARFAGEM | ROLAGEM).
            float maxByWidth = (leftW / 3f) * 0.34f;
            _layoutDialRadius = Math.Min(
                Math.Clamp(canvas.Height * 0.088f, S(13f), S(18f)),
                Math.Max(S(11f), maxByWidth));

            float dialBottomReserve = _layoutDialRadius * 1.16f + S(12f);
            float dialTopReserve = _layoutDialRadius * 1.16f + S(14f);
            float dialY = canvas.Bottom - padY - dialBottomReserve;
            float dialBandTop = dialY - dialTopReserve;

            // Preview ADI ampliado na metade superior da área esquerda, sem tocar no rótulo do dial central.
            int horizonTop = canvas.Y + Si(2);
            int horizonHeight = Math.Max(Si(82), (int)(dialBandTop - horizonTop - Si(2)));
            int horizonSize = Math.Min(horizonHeight, Math.Max(Si(76), leftW - Si(36)));
            int horizonX = leftX + (leftW - horizonSize) / 2;
            _layoutHorizonRect = new Rectangle(horizonX, horizonTop + (horizonHeight - horizonSize) / 2, horizonSize, horizonSize);

            ComputeAdiMetrics(
                Math.Max(MinTexSize, horizonSize - 2),
                Math.Max(MinTexSize, horizonSize - 2),
                out _,
                out float adiCy,
                out _,
                out _,
                out float rOut);

            int barW = Math.Clamp(Si(5f), 4, 7);
            int barGap = Math.Clamp(Si(6f), 4, 10);
            int barH = Math.Max(Si(48f), (int)(rOut * 1.48f));
            int barY = (int)MathF.Round((_layoutHorizonRect.Y + 1 + adiCy) - barH * 0.5f);

            float circleLeft = (_layoutHorizonRect.X + 1 + horizonSize * 0.5f) - rOut;
            float circleRight = (_layoutHorizonRect.X + 1 + horizonSize * 0.5f) + rOut;

            _layoutPitchBarRect = new Rectangle(
                Math.Max(leftX, (int)MathF.Round(circleLeft - barGap - barW)),
                barY,
                barW,
                barH);

            _layoutRollBarRect = new Rectangle(
                Math.Min(leftX + leftW - barW, (int)MathF.Round(circleRight + barGap)),
                barY,
                barW,
                barH);

            float spacing = leftW / 3f;
            _dialCenters[DialTorque] = new Vector2(leftX + spacing * 0.5f, dialY);
            _dialCenters[DialPitch] = new Vector2(leftX + spacing * 1.5f, dialY);
            _dialCenters[DialRoll] = new Vector2(leftX + spacing * 2.5f, dialY);
        }
    }
}
#endif
