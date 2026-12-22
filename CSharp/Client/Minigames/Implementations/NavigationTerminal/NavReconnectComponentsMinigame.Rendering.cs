#if CLIENT
using System;
using Barotrauma;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using RepairTasksEvolved.Client.UI;

namespace RepairTasksEvolved.Client.Minigames.Implementations.NavigationTerminal
{
    public sealed partial class NavReconnectComponentsMinigame
    {
        public override void Draw(SpriteBatch sb, Rectangle canvasRect, Vector2 mousePos)
        {
            _lastCanvasRect = canvasRect;
            UpdateLayout(canvasRect);

            Vector2 shake = Vector2.Zero;
            if (_shakeTimer > 0f)
            {
                float k = _shakeTimer / 0.28f;
                shake = new Vector2(
                    MathF.Sin(_elapsed * 80f) * S(2.8f) * k,
                    MathF.Cos(_elapsed * 66f) * S(1.4f) * k);
            }

            int sxOff = (int)MathF.Round(shake.X);
            int syOff = (int)MathF.Round(shake.Y);

            // Flash sutil de erro sobre o fundo preto do próprio painel vanilla.
            if (_faultFlashTimer > 0f)
            {
                float fk = (_faultFlashTimer / 0.65f) * 0.14f;
                GUI.DrawRectangle(sb, canvasRect, VanBrick * fk, true);
            }

            // 1. Área principal transparente (bandejas finas, barramentos, soquetes, chips, partículas e ferro).
            Rectangle drawInner = UiGeometry.OffsetRect(_boardInner, sxOff, syOff);
            if (drawInner.Width >= MinTexSize && drawInner.Height >= MinTexSize)
            {
                DrawBoardTexture(sb, drawInner);
            }

            // 3. Rótulo único e plano abaixo de cada soquete.
            DrawSocketLabels(sb, sxOff, syOff);

            // 4. Rótulos centralizados dentro dos chips (U1 / U2) sempre sincronizados com a janela atual.
            float chipLabelScale = Math.Clamp(_slotSize / 72f, 0.52f, Math.Min(1.30f * Scale, _slotSize / 60f));
            for (int pass = 0; pass < 2; pass++)
            {
                for (int i = 0; i < 2; i++)
                {
                    bool isDragged = _draggingChip == i;
                    if ((pass == 0) == isDragged) continue;

                    ChipUnit chip = _chips[i];
                    Color cText = chip.Soldered
                        ? VanSage
                        : (chip.TemperatureC > EutecticMaxC ? VanBrick : VanTextCream);

                    Vector2 chipScreen = GetChipScreenPos(i);
                    DrawFlatCenteredText(
                        sb,
                        chip.ShortLabel,
                        new Vector2(chipScreen.X + sxOff, chipScreen.Y + syOff),
                        cText,
                        chipLabelScale);
                }
            }

            // 5. Medidor térmico usando a DeviceProgressBar vanilla (sem texto sobreposto).
            DrawThermalGauge(sb, sxOff, syOff);
        }

        private void DrawSocketLabels(SpriteBatch sb, int sxOff, int syOff)
        {
            float statusScale = Math.Clamp(0.64f * Scale, 0.52f * Scale, 0.76f * Scale);

            for (int i = 0; i < 2; i++)
            {
                ChipUnit chip = _chips[i];
                Rectangle lblRect = UiGeometry.OffsetRect(_socketLabelRects[i], sxOff, syOff);

                string sText;
                Color sCol;

                if (chip.Soldered)
                {
                    sText = _txtLblOk;
                    sCol = VanSage;
                }
                else if ((_wrongSocketIdx == i && _wrongSocketFlashTimer > 0f) || _wrongHoverIdx == i)
                {
                    sText = _notChipLabels[i];
                    sCol = VanBrick;
                }
                else if (chip.Seated)
                {
                    if (chip.CurrentOrientation == chip.TargetOrientation)
                    {
                        if (_solderingChip == i)
                        {
                            int tInt = (int)MathF.Round(chip.TemperatureC);
                            if (tInt != _socketTempInts[i])
                            {
                                _socketTempInts[i] = tInt;
                                _socketTempTexts[i] = $"{tInt}°C";
                            }
                            sText = _socketTempTexts[i];
                        }
                        else
                        {
                            sText = _txtLblReady;
                        }
                        sCol = chip.TemperatureC > EutecticMaxC ? VanBrick : VanSage;
                    }
                    else
                    {
                        sText = _txtLblRotate;
                        sCol = VanAmber;
                    }
                }
                else
                {
                    sText = chip.ShortLabel;
                    sCol = VanTextDim;
                }

                DrawFlatCenteredText(sb, sText, new Vector2(lblRect.Center.X, lblRect.Center.Y), sCol, statusScale);
            }
        }

        private void DrawThermalGauge(SpriteBatch sb, int sxOff, int syOff)
        {
            Rectangle lblRect = UiGeometry.OffsetRect(_gaugeLabelRect, sxOff, syOff);
            Rectangle trkRect = UiGeometry.OffsetRect(_gaugeTrackRect, sxOff, syOff);
            Rectangle sclRect = UiGeometry.OffsetRect(_gaugeScaleRect, sxOff, syOff);
            if (trkRect.Width <= 4 || trkRect.Height <= 4) return;

            float activeTemp = GetActiveTemperature();
            float activeNorm = Math.Clamp((activeTemp - AmbientTempC) / (GaugeMaxC - AmbientTempC), 0f, 1f);
            float minWinNorm = (EutecticMinC - AmbientTempC) / (GaugeMaxC - AmbientTempC);
            float maxWinNorm = (EutecticMaxC - AmbientTempC) / (GaugeMaxC - AmbientTempC);
            bool inEutectic = activeTemp >= EutecticMinC && activeTemp <= EutecticMaxC;
            bool overheated = activeTemp > EutecticMaxC;

            // Linha superior: temperatura atual à esquerda e alertas à direita (sem texto sobre a barra).
            float labelScale = Math.Clamp(0.70f * Scale, 0.58f * Scale, 0.80f * Scale);
            Color tempCol = overheated ? VanBrick : (inEutectic ? VanSage : VanTextCream);
            MinigameRenderHelpers.DrawLeftText(
                sb,
                _tempLeftText,
                new Vector2(lblRect.X, lblRect.Y + Math.Max(0, (lblRect.Height - Si(14)) / 2)),
                tempCol,
                labelScale);

            if (!string.IsNullOrEmpty(_gaugeAlertText))
            {
                Color alertCol = overheated || (_isEnding && !_endIsSuccess)
                    ? VanBrick
                    : (inEutectic || (_isEnding && _endIsSuccess) ? VanSage : VanAmber);

                VanillaUiTheme.DrawRightText(
                    sb,
                    _gaugeAlertText,
                    new Vector2(lblRect.Right, lblRect.Y + Math.Max(0, (lblRect.Height - Si(14)) / 2)),
                    alertCol,
                    UiFontRole.Caption,
                    Scale,
                    lblRect.Width * 0.58f,
                    shadow: true);
            }
            else
            {
                VanillaUiTheme.DrawRightText(
                    sb,
                    "183–228°C",
                    new Vector2(lblRect.Right, lblRect.Y + Math.Max(0, (lblRect.Height - Si(14)) / 2)),
                    VanTextDim,
                    UiFontRole.Caption,
                    Scale,
                    lblRect.Width * 0.45f,
                    shadow: false);
            }

            // Medidor térmico usando o estilo vanilla DeviceProgressBar.
            Color activeCol = overheated
                ? VanBrick
                : (inEutectic ? VanSage : VanSteelBlue);
            Color frameTint = overheated
                ? new Color(235, 185, 182, 255)
                : (inEutectic ? new Color(205, 228, 208, 255) : Color.White);

            DrawDeviceProgressBar(sb, trkRect, activeNorm, activeCol, frameTint, minWinNorm, maxWinNorm, overheated);

            // Escala limpa abaixo da barra, alinhada às zonas eutética e de risco.
            float scaleFont = Math.Clamp(0.60f * Scale, 0.50f * Scale, 0.70f * Scale);
            MinigameRenderHelpers.DrawLeftText(
                sb,
                "25°C",
                new Vector2(sclRect.X + Si(4), sclRect.Y + 1),
                VanTextDim,
                scaleFont);

            int winX0 = trkRect.X + (int)MathF.Round(trkRect.Width * minWinNorm);
            int winX1 = trkRect.X + (int)MathF.Round(trkRect.Width * maxWinNorm);
            DrawFlatCenteredText(
                sb,
                "183–228°C",
                new Vector2((winX0 + winX1) * 0.5f, sclRect.Center.Y),
                VanSage * 0.88f,
                scaleFont);

            DrawFlatCenteredText(
                sb,
                "290°C",
                new Vector2(sclRect.Right - Si(20), sclRect.Center.Y),
                VanBrick * 0.78f,
                scaleFont);
        }

        private void DrawDeviceProgressBar(
            SpriteBatch sb,
            Rectangle dest,
            float fillNorm,
            Color fillColor,
            Color frameTint,
            float minWinNorm,
            float maxWinNorm,
            bool overheated)
        {
            if (dest.Width <= 0 || dest.Height <= 0) return;

            if (MinigameRenderHelpers.TryGetDeviceProgressBarSprites(out UISprite? frameUi, out UISprite? sliderUi))
            {
                // Moldura nativa DeviceProgressBar (GUIFrame) e janela útil interna (X=28..105 no atlas 134x67).
                MinigameRenderHelpers.DrawHorizontalClippedDeviceBarSprite(sb, frameUi!, dest, dest.X, dest.Right, frameTint);
                Rectangle trackRect = MinigameRenderHelpers.GetDeviceProgressBarTrackRect(frameUi!, dest);

                // Zonas de referência sutis usando o próprio Slider vanilla alinhado à janela interna.
                int winX0 = trackRect.X + (int)MathF.Floor(trackRect.Width * Math.Clamp(minWinNorm, 0f, 1f));
                int winX1 = trackRect.X + (int)MathF.Ceiling(trackRect.Width * Math.Clamp(maxWinNorm, 0f, 1f));
                MinigameRenderHelpers.DrawHorizontalClippedDeviceBarSprite(sb, sliderUi!, dest, winX0, winX1, VanSage * 0.30f);
                MinigameRenderHelpers.DrawHorizontalClippedDeviceBarSprite(sb, sliderUi!, dest, winX1, trackRect.Right, VanBrick * 0.24f);

                // Preenchimento ativo recortado horizontalmente até fillNorm.
                float clamped = Math.Clamp(fillNorm, 0f, 1f);
                if (clamped > 0.004f)
                {
                    int fillX1 = clamped >= 0.999f ? dest.Right : trackRect.X + (int)MathF.Ceiling(trackRect.Width * clamped);
                    MinigameRenderHelpers.DrawHorizontalClippedDeviceBarSprite(sb, sliderUi!, dest, dest.X, fillX1, fillColor);
                }

                // Marcadores finos nas fronteiras eutéticas (183°C / 228°C).
                int markW = Math.Max(2, Si(1.8f));
                int xMin = trackRect.X + (int)MathF.Round(trackRect.Width * minWinNorm);
                int xMax = trackRect.X + (int)MathF.Round(trackRect.Width * maxWinNorm);
                GUI.DrawRectangle(sb, new Rectangle(xMin - markW / 2, trackRect.Y + 1, markW, Math.Max(2, trackRect.Height - 2)), VanSage * 0.90f, true);
                GUI.DrawRectangle(sb, new Rectangle(xMax - markW / 2, trackRect.Y + 1, markW, Math.Max(2, trackRect.Height - 2)), VanSage * 0.90f, true);

                // Indicador vertical branco fiel ao DeviceProgressBar vanilla (linha fina 2px branca pura).
                MinigameRenderHelpers.DrawDeviceProgressBarCursor(sb, dest, trackRect, clamped, Scale);
                return;
            }

            // Fallback simples caso o estilo vanilla não esteja carregado.
            GUI.DrawRectangle(sb, dest, GaugeGrooveBg, true);
            GUI.DrawRectangle(sb, new Rectangle(dest.X, dest.Y, dest.Width, 1), GaugeBevelHi, true);
            GUI.DrawRectangle(sb, new Rectangle(dest.X, dest.Bottom - 1, dest.Width, 1), GaugeBevelLo, true);
            int innerW = (int)MathF.Round((dest.Width - 4) * Math.Clamp(fillNorm, 0f, 1f));
            if (innerW > 0 && dest.Height > 4)
            {
                GUI.DrawRectangle(sb, new Rectangle(dest.X + 2, dest.Y + 2, innerW, dest.Height - 4), fillColor, true);
            }
        }

        private static void DrawFlatCenteredText(SpriteBatch sb, string text, Vector2 center, Color color, float scale)
        {
            Vector2 snapped = new Vector2((int)MathF.Round(center.X), (int)MathF.Round(center.Y));
            DrawCrispCenteredText(sb, text, snapped, color, scale);
        }

        private void DrawBoardTexture(SpriteBatch sb, Rectangle destRect)
        {
            GraphicsDevice gd = sb.GraphicsDevice;
            if (gd == null || gd.IsDisposed) return;

            int texW = Math.Clamp(_boardInner.Width, MinTexSize, MaxTexWidth);
            int texH = Math.Clamp(_boardInner.Height, MinTexSize, MaxTexHeight);

            bool recreated = EnsureBoardTextures(gd, texW, texH);

            int flags = (_chips[0].Seated ? 1 : 0)
                | (_chips[1].Seated ? 2 : 0)
                | (_chips[0].Soldered ? 4 : 0)
                | (_chips[1].Soldered ? 8 : 0)
                | (_draggingChip >= 0 ? 16 : 0)
                | (_solderingChip >= 0 ? 32 : 0)
                | (_wrongSocketFlashTimer > 0f ? 64 : 0)
                | (_tipOnSocket ? 128 : 0)
                | (_rotateHintTimer > 0f ? 256 : 0)
                | (_isEnding ? 512 : 0);

            int hoverHash = (_hoveredChip + 2) * 100 + (_wrongHoverIdx + 2) * 10 + (_draggingChip + 2);
            bool animated = _activeParticleCount > 0
                || _draggingChip >= 0
                || _solderingChip >= 0
                || _wrongSocketFlashTimer > 0f
                || _rotateHintTimer > 0f
                || _chips[0].FlashTimer > 0f
                || _chips[1].FlashTimer > 0f
                || _isEnding
                || (_chips[0].Seated && !_chips[0].Soldered && _chips[0].CurrentOrientation != _chips[0].TargetOrientation)
                || (_chips[1].Seated && !_chips[1].Soldered && _chips[1].CurrentOrientation != _chips[1].TargetOrientation);

            bool needsRedraw = recreated
                || _boardDirty
                || _boardInner.Width != _lastRenderBoardW
                || _boardInner.Height != _lastRenderBoardH
                || _slotSize != _lastRenderSlotSize
                || flags != _lastRenderFlags
                || hoverHash != _lastRenderHoverHash
                || _chips[0].TargetOrientation != _lastRenderTargetRot0
                || _chips[1].TargetOrientation != _lastRenderTargetRot1
                || MathF.Abs(_chips[0].TemperatureC - _lastRenderTemp0) > 0.25f
                || MathF.Abs(_chips[1].TemperatureC - _lastRenderTemp1) > 0.25f
                || MathF.Abs(_chips[0].WetProgress - _lastRenderWet0) > 0.005f
                || MathF.Abs(_chips[1].WetProgress - _lastRenderWet1) > 0.005f
                || MathF.Abs(_chips[0].VisualAngleRad - _lastRenderAngle0) > 0.004f
                || MathF.Abs(_chips[1].VisualAngleRad - _lastRenderAngle1) > 0.004f
                || Vector2.DistanceSquared(_chips[0].LocalOffset, _lastRenderOffset0) > 0.08f
                || Vector2.DistanceSquared(_chips[1].LocalOffset, _lastRenderOffset1) > 0.08f
                || (_solderingChip >= 0 && Vector2.DistanceSquared(_currentTipOffset, _lastRenderTipOffset) > 0.08f)
                || (animated && MathF.Abs(_elapsed - _lastRenderAnimTime) >= 0.033f);

            if (needsRedraw)
            {
                _boardBufIndex ^= 1;
                RasterizeBoardFrame(texW, texH);
                _boardTextures[_boardBufIndex].SetData(_boardPixels);

                _boardDirty = false;
                _lastRenderBoardW = _boardInner.Width;
                _lastRenderBoardH = _boardInner.Height;
                _lastRenderSlotSize = _slotSize;
                _lastRenderFlags = flags;
                _lastRenderHoverHash = hoverHash;
                _lastRenderTargetRot0 = _chips[0].TargetOrientation;
                _lastRenderTargetRot1 = _chips[1].TargetOrientation;
                _lastRenderTemp0 = _chips[0].TemperatureC;
                _lastRenderTemp1 = _chips[1].TemperatureC;
                _lastRenderWet0 = _chips[0].WetProgress;
                _lastRenderWet1 = _chips[1].WetProgress;
                _lastRenderAngle0 = _chips[0].VisualAngleRad;
                _lastRenderAngle1 = _chips[1].VisualAngleRad;
                _lastRenderOffset0 = _chips[0].LocalOffset;
                _lastRenderOffset1 = _chips[1].LocalOffset;
                _lastRenderTipOffset = _currentTipOffset;
                _lastRenderAnimTime = _elapsed;
            }

            sb.Draw(_boardTextures[_boardBufIndex], destRect, Color.White);
        }

        internal static void DisposeStaticTextures()
        {
            if (_boardTextures[0] != null && !_boardTextures[0].IsDisposed) _boardTextures[0].Dispose();
            if (_boardTextures[1] != null && !_boardTextures[1].IsDisposed) _boardTextures[1].Dispose();
            _boardTextures[0] = null!;
            _boardTextures[1] = null!;
            _boardDevice = null!;
            _boardPixels = null!;
            _boardTexW = 0;
            _boardTexH = 0;
        }

        private static bool EnsureBoardTextures(GraphicsDevice gd, int texW, int texH)
        {
            if (_boardDevice == gd
                && _boardTexW == texW
                && _boardTexH == texH
                && _boardTextures[0] != null && !_boardTextures[0].IsDisposed
                && _boardTextures[1] != null && !_boardTextures[1].IsDisposed)
            {
                return false;
            }

            if (_boardTextures[0] != null && !_boardTextures[0].IsDisposed) _boardTextures[0].Dispose();
            if (_boardTextures[1] != null && !_boardTextures[1].IsDisposed) _boardTextures[1].Dispose();

            _boardDevice = gd;
            _boardTexW = texW;
            _boardTexH = texH;
            _boardTextures[0] = new Texture2D(gd, texW, texH, false, SurfaceFormat.Color);
            _boardTextures[1] = new Texture2D(gd, texW, texH, false, SurfaceFormat.Color);
            _boardPixels = new Color[texW * texH];
            _boardBufIndex = 0;
            return true;
        }

        private void RasterizeBoardFrame(int w, int h)
        {
            float sx = w / MathF.Max(1f, _boardInner.Width);
            float sy = h / MathF.Max(1f, _boardInner.Height);
            float sAvg = 0.5f * (sx + sy);

            Vector2[] trayC = _sdfTrayC;
            Vector2[] sockC = _sdfSockC;
            Vector2[] chipC = _sdfChipC;
            float[] chipCos = _sdfChipCos;
            float[] chipSin = _sdfChipSin;
            float[] chipLift = _sdfChipLift;
            float[] busStartX = _sdfBusStartX;
            float[] busEndX = _sdfBusEndX;
            Vector2[] badgeC = _sdfBadgeC;
            int[] turnDir = _sdfTurnDir;

            float halfSlot = _slotSize * 0.5f * sAvg;
            float sockHalf = halfSlot + 2.5f * sAvg;
            float bodyHalf = halfSlot * 0.65f;
            float pinOuter = halfSlot * 0.92f;
            float pinPitch = (bodyHalf * 1.52f) / 3f; // 4 terminais largos por lado
            float pinHalfW = Math.Clamp(pinPitch * 0.24f, 1.1f, 6.0f * sAvg);
            float padInner = bodyHalf * 0.94f;
            float padOuter = halfSlot * 0.97f;
            float keyHalfW = halfSlot * 0.64f;
            float badgeR = Math.Clamp(halfSlot * 0.36f, 9.5f * sAvg, 16.5f * sAvg);

            // Geometria do ícone de rotação (arco 259° com ponta triangular sólida).
            float rotArcR = badgeR * 0.48f;
            float rotStrokeHW = MathF.Max(0.85f * sAvg, badgeR * 0.085f);
            const float rotHalfGap = 0.88f;
            float rotSinGap = MathF.Sin(rotHalfGap);
            float rotCosGap = MathF.Cos(rotHalfGap);
            Vector2 rotArcEnd = new Vector2(rotArcR * rotCosGap, -rotArcR * rotSinGap);
            Vector2 rotTan = new Vector2(rotSinGap, rotCosGap);
            Vector2 rotNrm = new Vector2(rotCosGap, -rotSinGap);
            Vector2 rotBaseC = rotArcEnd - rotTan * (badgeR * 0.06f);
            Vector2 rotTriTip = rotBaseC + rotTan * (badgeR * 0.36f) - rotNrm * (badgeR * 0.05f);
            Vector2 rotTriA = rotBaseC + rotNrm * (badgeR * 0.24f);
            Vector2 rotTriB = rotBaseC - rotNrm * (badgeR * 0.24f);

            bool[] showGhost = _sdfShowGhost;
            showGhost[0] = false;
            showGhost[1] = false;
            float previewDist = GetSnapDistance() * 1.45f;

            for (int i = 0; i < 2; i++)
            {
                Vector2 trayLocal = GetTrayBoardLocalCenter(i);
                Vector2 sockLocal = GetSocketBoardLocalCenter(i);
                Vector2 chipLocal = GetChipBoardLocalPos(i);

                trayC[i] = LocalToTex(trayLocal, sx, sy);
                sockC[i] = LocalToTex(sockLocal, sx, sy);
                chipC[i] = LocalToTex(chipLocal, sx, sy);
                chipCos[i] = MathF.Cos(_chips[i].VisualAngleRad);
                chipSin[i] = MathF.Sin(_chips[i].VisualAngleRad);
                float tAng = _chips[i].TargetOrientation * MathHelper.PiOver2;
                _sdfTargetCos[i] = MathF.Cos(tAng);
                _sdfTargetSin[i] = MathF.Sin(tAng);
                chipLift[i] = _draggingChip == i ? 1f : 0f;

                busStartX[i] = trayC[i].X + sockHalf + 7f * sAvg;
                busEndX[i] = sockC[i].X - sockHalf - 7f * sAvg;
                badgeC[i] = new Vector2(0.5f * (busStartX[i] + busEndX[i]), trayC[i].Y);

                int diff = (_chips[i].TargetOrientation - _chips[i].CurrentOrientation + 4) % 4;
                turnDir[i] = diff == 3 ? -1 : 1;

                showGhost[i] = _draggingChip == i && Vector2.Distance(chipLocal, sockLocal) <= previewDist;
            }

            Vector2 tipTex = _solderingChip >= 0
                ? LocalToTex(GetSocketBoardLocalCenter(_solderingChip) + _currentTipOffset, sx, sy)
                : Vector2.Zero;
            float pulse = 0.58f + 0.42f * MathF.Sin(_elapsed * 6.5f);
            float chevronFlow = (_elapsed * 1.4f) % 1f;

            int chipBack = _draggingChip == 0 ? 1 : 0;
            int chipFront = 1 - chipBack;
            float chipBoxLimit = halfSlot + 16f * sAvg;
            float sockBoxLimit = sockHalf + 11f * sAvg;
            float trayBoxLimit = sockHalf + 2.5f;
            float busBoxLimit = badgeR + 2.5f;
            bool hasParticles = _activeParticleCount > 0;
            bool hasIron = _solderingChip >= 0;

            for (int py = 0; py < h; py++)
            {
                float y = py + 0.5f;
                int rowOffset = py * w;

                bool rowRow0 = MathF.Abs(y - trayC[0].Y) <= sockBoxLimit || MathF.Abs(y - sockC[0].Y) <= sockBoxLimit || MathF.Abs(y - trayC[0].Y) <= busBoxLimit;
                bool rowRow1 = MathF.Abs(y - trayC[1].Y) <= sockBoxLimit || MathF.Abs(y - sockC[1].Y) <= sockBoxLimit || MathF.Abs(y - trayC[1].Y) <= busBoxLimit;
                bool rowChip0 = MathF.Abs(y - chipC[0].Y) <= chipBoxLimit;
                bool rowChip1 = MathF.Abs(y - chipC[1].Y) <= chipBoxLimit;
                bool rowIron = hasIron && (y - tipTex.Y) > -40f * sAvg && (y - tipTex.Y) < 12f * sAvg;

                if (!rowRow0 && !rowRow1 && !rowChip0 && !rowChip1 && !rowIron && !hasParticles)
                {
                    Array.Clear(_boardPixels, rowOffset, w);
                    continue;
                }

                for (int px = 0; px < w; px++)
                {
                    float x = px + 0.5f;

                    // Base 100% transparente para fundir com o fundo preto vanilla da janela hospedeira.
                    float pr = 0f;
                    float pg = 0f;
                    float pb = 0f;
                    float pa = 0f;

                    // 1. Trilha fina entre bandeja e soquete + badge circular discreto.
                    for (int i = 0; i < 2; i++)
                    {
                        if ((i == 0 && !rowRow0) || (i == 1 && !rowRow1)) continue;
                        float by = trayC[i].Y;
                        if (MathF.Abs(y - by) <= busBoxLimit && x >= busStartX[i] - 2f && x <= busEndX[i] + 2f)
                        {
                            ChipUnit chip = _chips[i];
                            bool draggingThis = _draggingChip == i;
                            bool busActive = chip.Soldered || draggingThis;

                            if (MathF.Abs(y - by) <= 2.8f * sAvg && x >= busStartX[i] && x <= busEndX[i])
                            {
                                float lineCov = Smooth(1.8f * sAvg, 0.55f * sAvg, MathF.Abs(y - by));
                                Vector3 bCol = chip.Soldered ? SdfSage : (draggingThis ? SdfSteelBlue : SdfBusIdle);
                                BlendOver(ref pr, ref pg, ref pb, ref pa, bCol.X, bCol.Y, bCol.Z, lineCov * (busActive ? 0.72f : 0.65f));

                                if (draggingThis)
                                {
                                    float span = MathF.Max(1f, busEndX[i] - busStartX[i]);
                                    float tPos = (x - busStartX[i]) / span;
                                    float u = (tPos - chevronFlow + 2f) % 0.5f;
                                    float dCh = MathF.Abs(u * span * 0.5f - MathF.Abs(y - by) * 0.75f);
                                    if (dCh < 2.2f * sAvg)
                                    {
                                        BlendOver(ref pr, ref pg, ref pb, ref pa, 200f, 214f, 216f, Smooth(1.6f * sAvg, 0.35f, dCh) * 0.78f);
                                    }
                                }
                            }

                            float bdx = x - badgeC[i].X;
                            float bdy = y - badgeC[i].Y;
                            float bd = MathF.Sqrt(bdx * bdx + bdy * bdy);
                            if (bd <= badgeR + 1.5f)
                            {
                                DrawBusBadgePixel(
                                    ref pr, ref pg, ref pb, ref pa,
                                    chip, bdx, bdy, bd, badgeR,
                                    rotArcR, rotStrokeHW, rotSinGap, rotCosGap,
                                    rotTriTip, rotTriA, rotTriB,
                                    draggingThis, turnDir[i], pulse, sAvg);
                            }
                        }
                    }

                    // 2. Bandeja minimalista: contorno fino de 1px no padrão vanilla.
                    for (int i = 0; i < 2; i++)
                    {
                        if ((i == 0 && !rowRow0) || (i == 1 && !rowRow1)) continue;
                        float ldx = x - trayC[i].X;
                        float ldy = y - trayC[i].Y;
                        if (MathF.Abs(ldx) <= trayBoxLimit && MathF.Abs(ldy) <= trayBoxLimit)
                        {
                            bool hov = _hoveredChip == i && !_chips[i].Seated;
                            float bd = BoxSdf(ldx, ldy, sockHalf, sockHalf, 1.5f * sAvg);
                            float borderCov = Smooth(1.1f * sAvg, 0.22f * sAvg, MathF.Abs(bd));
                            Vector3 edgeCol = hov ? SdfSteelBlue : SdfTrayEdge;
                            BlendOver(ref pr, ref pg, ref pb, ref pa, edgeCol.X, edgeCol.Y, edgeCol.Z, borderCov * (hov ? 0.90f : 0.72f));
                        }
                    }

                    // 3. Soquetes dessaturados com 16 pads + barra-chave do Pino 1 + prévia fantasma.
                    for (int i = 0; i < 2; i++)
                    {
                        if ((i == 0 && !rowRow0) || (i == 1 && !rowRow1)) continue;
                        float ldx = x - sockC[i].X;
                        float ldy = y - sockC[i].Y;
                        if (MathF.Abs(ldx) <= sockBoxLimit && MathF.Abs(ldy) <= sockBoxLimit)
                        {
                            DrawSocketPixel(
                                ref pr, ref pg, ref pb, ref pa,
                                i, ldx, ldy, sockHalf, bodyHalf,
                                padInner, padOuter, pinPitch, pinHalfW, keyHalfW,
                                chipCos[i], chipSin[i], _sdfTargetCos[i], _sdfTargetSin[i],
                                showGhost[i], pulse, sAvg);
                        }
                    }

                    // 4. Chips esculpidos (geometria original preservada e escalada).
                    for (int pass = 0; pass < 2; pass++)
                    {
                        int ci = pass == 0 ? chipBack : chipFront;
                        if ((ci == 0 && !rowChip0) || (ci == 1 && !rowChip1)) continue;
                        float cdx = x - chipC[ci].X;
                        float cdy = y - chipC[ci].Y;
                        if (MathF.Abs(cdx) <= chipBoxLimit && MathF.Abs(cdy) <= chipBoxLimit)
                        {
                            DrawChipPixel(
                                ref pr, ref pg, ref pb, ref pa,
                                ci, cdx, cdy, chipCos[ci], chipSin[ci], chipLift[ci],
                                bodyHalf, pinOuter, pinPitch, pinHalfW, sAvg);
                        }
                    }

                    // 5. Partículas discretas (pouca fumaça translúcida + faíscas limpas).
                    if (hasParticles)
                    {
                        for (int pi = 0; pi < MaxParticles; pi++)
                        {
                            ref Particle p = ref _particles[pi];
                            if (!p.Active) continue;
                            float prRad = p.Size * sAvg * (p.Kind == 0 ? (1f + p.Age * 1.8f) : 1f);
                            float pdx = x - p.Pos.X * sx;
                            float pdy = y - p.Pos.Y * sy;
                            if (MathF.Abs(pdx) > prRad * 1.4f || MathF.Abs(pdy) > prRad * 1.4f) continue;

                            float dist = MathF.Sqrt(pdx * pdx + pdy * pdy);
                            float fade = 1f - p.Age / p.Life;
                            if (p.Kind == 0)
                            {
                                float cov = MathF.Exp(-(dist * dist) / MathF.Max(0.8f, prRad * prRad * 0.42f)) * fade * 0.20f;
                                BlendOver(ref pr, ref pg, ref pb, ref pa, 180f, 186f, 182f, cov);
                            }
                            else
                            {
                                float cov = Smooth(prRad, 0.1f, dist) * fade;
                                Vector3 sCol = p.Kind == 2 ? SdfSage : SdfBrick;
                                BlendOver(
                                    ref pr, ref pg, ref pb, ref pa,
                                    MathF.Min(255f, sCol.X + 24f),
                                    MathF.Min(255f, sCol.Y + 24f),
                                    MathF.Min(255f, sCol.Z + 18f),
                                    cov * 0.90f);
                            }
                        }
                    }

                    // 6. Ferro de solda proporcional aos chips maiores.
                    if (rowIron)
                    {
                        float tdx = x - tipTex.X;
                        float tdy = y - tipTex.Y;
                        if (tdx > -12f * sAvg && tdx < 34f * sAvg)
                        {
                            float dTip = MathF.Sqrt(tdx * tdx + tdy * tdy);
                            float activeT = _chips[_solderingChip].TemperatureC;
                            Vector3 glowCol = activeT > EutecticMaxC
                                ? SdfBrick
                                : (activeT >= EutecticMinC ? SdfSage : SdfAmber);

                            if (_tipOnSocket && dTip < 11f * sAvg)
                            {
                                BlendOver(ref pr, ref pg, ref pb, ref pa, glowCol.X, glowCol.Y, glowCol.Z, MathF.Exp(-dTip * (0.26f / sAvg)) * 0.24f);
                            }

                            Vector2 handleEnd = new Vector2(24f * sAvg, -28f * sAvg);
                            float shaftD = DistToSegment(tdx, tdy, 0f, 0f, handleEnd.X, handleEnd.Y);
                            float tProj = Math.Clamp((tdx * handleEnd.X + tdy * handleEnd.Y) / handleEnd.LengthSquared(), 0f, 1f);
                            float width = MathHelper.Lerp(1.2f, 3.8f, tProj) * sAvg;
                            if (shaftD < width + 0.8f)
                            {
                                float cov = Smooth(width + 0.6f, width - 0.45f, shaftD);
                                Vector3 ironCol = tProj > 0.55f
                                    ? new Vector3(48f, 52f, 50f)
                                    : Vector3.Lerp(glowCol, LeadIdle, MathF.Min(1f, tProj * 1.9f));
                                BlendOver(ref pr, ref pg, ref pb, ref pa, ironCol.X, ironCol.Y, ironCol.Z, cov * 0.94f);
                            }

                            if (dTip < 2.5f * sAvg)
                            {
                                BlendOver(ref pr, ref pg, ref pb, ref pa, 232f, 236f, 230f, Smooth(1.9f * sAvg, 0.5f * sAvg, dTip) * 0.90f);
                            }
                        }
                    }

                    _boardPixels[rowOffset + px] = new Color(
                        (byte)Math.Clamp(pr, 0f, 255f),
                        (byte)Math.Clamp(pg, 0f, 255f),
                        (byte)Math.Clamp(pb, 0f, 255f),
                        (byte)Math.Clamp(pa * 255f, 0f, 255f));
                }
            }
        }

        private void DrawBusBadgePixel(
            ref float pr,
            ref float pg,
            ref float pb,
            ref float pa,
            ChipUnit chip,
            float bdx,
            float bdy,
            float bd,
            float badgeR,
            float rotArcR,
            float rotStrokeHW,
            float rotSinGap,
            float rotCosGap,
            Vector2 rotTriTip,
            Vector2 rotTriA,
            Vector2 rotTriB,
            bool draggingThis,
            int turnDir,
            float pulse,
            float sAvg)
        {
            bool aligned = chip.CurrentOrientation == chip.TargetOrientation;
            bool needRotate = chip.Seated && !chip.Soldered && !aligned;

            Vector3 rimCol;
            if (chip.Soldered || (chip.Seated && aligned)) rimCol = SdfSage;
            else if (needRotate) rimCol = SdfAmber;
            else if (draggingThis) rimCol = SdfSteelBlue;
            else rimCol = SdfSteelEdge * 0.72f;

            float bgCov = Smooth(badgeR + 0.55f, badgeR - 0.55f, bd);
            if (bgCov > 0f)
            {
                BlendOver(ref pr, ref pg, ref pb, ref pa, SdfRecess.X, SdfRecess.Y, SdfRecess.Z, bgCov * 0.96f);
            }

            float rimAlpha = needRotate && _rotateHintTimer > 0f ? 0.95f : (needRotate ? 0.60f + 0.32f * pulse : 0.78f);
            float rimCov = Smooth(1.15f * sAvg, 0.25f * sAvg, MathF.Abs(bd - badgeR));
            BlendOver(ref pr, ref pg, ref pb, ref pa, rimCol.X, rimCol.Y, rimCol.Z, rimCov * rimAlpha);

            if (chip.Soldered)
            {
                float cr = badgeR * 0.80f;
                float d1 = DistToSegment(bdx, bdy, -0.42f * cr, 0.04f * cr, -0.10f * cr, 0.38f * cr);
                float d2 = DistToSegment(bdx, bdy, -0.10f * cr, 0.38f * cr, 0.44f * cr, -0.32f * cr);
                float dc = MathF.Min(d1, d2);
                BlendOver(ref pr, ref pg, ref pb, ref pa, SdfSage.X, SdfSage.Y, SdfSage.Z, Smooth(1.55f * sAvg, 0.45f * sAvg, dc) * 0.95f);
            }
            else if (needRotate)
            {
                // Espelha verticalmente para obter ↻ (CW) ou ↺ (CCW) a partir do mesmo SDF simétrico.
                float u = bdx;
                float v = turnDir > 0 ? bdy : -bdy;

                // Arco exato com extremidade traseira arredondada (sdArc).
                float qx = MathF.Abs(v);
                float qy = -u;
                float dArc;
                if (qy * rotSinGap > qx * (-rotCosGap))
                {
                    dArc = MathF.Abs(bd - rotArcR) - rotStrokeHW;
                }
                else
                {
                    float ex = qx - rotArcR * rotSinGap;
                    float ey = qy + rotArcR * rotCosGap;
                    dArc = MathF.Sqrt(ex * ex + ey * ey) - rotStrokeHW;
                }

                // Ponta de seta triangular sólida perfeitamente alinhada à tangente do arco.
                float dHead = TriangleSdf(u, v, rotTriTip, rotTriA, rotTriB);
                float dIcon = MathF.Min(dArc, dHead);

                BlendOver(ref pr, ref pg, ref pb, ref pa, SdfAmber.X, SdfAmber.Y, SdfAmber.Z, Smooth(0.65f, -0.45f, dIcon) * 0.95f);
            }
            else if (chip.Seated && aligned)
            {
                float dotR = badgeR * 0.28f;
                BlendOver(ref pr, ref pg, ref pb, ref pa, SdfSage.X, SdfSage.Y, SdfSage.Z, Smooth(dotR + 0.55f, dotR - 0.55f, bd) * 0.92f);
            }
            else
            {
                float cw = badgeR * 0.22f;
                float ch = badgeR * 0.36f;
                float d1 = DistToSegment(bdx, bdy, -cw * 0.6f, -ch, cw, 0f);
                float d2 = DistToSegment(bdx, bdy, cw, 0f, -cw * 0.6f, ch);
                Vector3 chCol = draggingThis ? SdfSteelBlue : SdfSteelEdge;
                BlendOver(ref pr, ref pg, ref pb, ref pa, chCol.X, chCol.Y, chCol.Z, Smooth(1.35f * sAvg, 0.38f * sAvg, MathF.Min(d1, d2)) * 0.78f);
            }
        }

        private void DrawSocketPixel(
            ref float pr,
            ref float pg,
            ref float pb,
            ref float pa,
            int idx,
            float dx,
            float dy,
            float sockHalf,
            float bodyHalf,
            float padInner,
            float padOuter,
            float pinPitch,
            float pinHalfW,
            float keyHalfW,
            float chipCos,
            float chipSin,
            float targetCos,
            float targetSin,
            bool showGhost,
            float pulse,
            float sAvg)
        {
            ChipUnit chip = _chips[idx];
            bool aligned = chip.CurrentOrientation == chip.TargetOrientation;
            bool wrongState = _wrongHoverIdx == idx || (_wrongSocketIdx == idx && _wrongSocketFlashTimer > 0f);
            bool draggingThis = _draggingChip == idx;

            float bd = BoxSdf(dx, dy, sockHalf, sockHalf, 2.4f * sAvg);
            float inCov = Smooth(0.6f, -0.6f, bd);
            if (inCov > 0f)
            {
                BlendOver(ref pr, ref pg, ref pb, ref pa, SdfRecess.X, SdfRecess.Y, SdfRecess.Z, inCov * 0.85f);
            }

            // 16 pads em latão envelhecido (4 por lado) que derretem para estanho conforme aquece.
            float absX = MathF.Abs(dx);
            float absY = MathF.Abs(dy);
            float wet = chip.Soldered ? 1f : chip.WetProgress;
            Vector3 padCol = Vector3.Lerp(PadBrass, LeadMolten, wet);
            float padHW = pinHalfW * 1.16f;

            float padCov = 0f;
            if (absX >= padInner - 0.5f && absX <= padOuter + 0.5f && absY <= bodyHalf * 0.92f)
            {
                float k = Math.Clamp(MathF.Floor(dy / pinPitch) + 0.5f, -1.5f, 1.5f);
                padCov = Smooth(padHW + 0.5f, padHW - 0.3f, MathF.Abs(dy - k * pinPitch))
                    * Smooth(padOuter + 0.4f, padOuter - 0.4f, absX)
                    * Smooth(padInner - 0.4f, padInner + 0.4f, absX);
            }
            if (absY >= padInner - 0.5f && absY <= padOuter + 0.5f && absX <= bodyHalf * 0.92f)
            {
                float k = Math.Clamp(MathF.Floor(dx / pinPitch) + 0.5f, -1.5f, 1.5f);
                float c2 = Smooth(padHW + 0.5f, padHW - 0.3f, MathF.Abs(dx - k * pinPitch))
                    * Smooth(padOuter + 0.4f, padOuter - 0.4f, absY)
                    * Smooth(padInner - 0.4f, padInner + 0.4f, absY);
                padCov = MathF.Max(padCov, c2);
            }
            if (padCov > 0f)
            {
                BlendOver(ref pr, ref pg, ref pb, ref pa, padCol.X, padCol.Y, padCol.Z, padCov * (chip.Soldered ? 0.90f : 0.72f));
            }

            // Prévia fantasma da orientação do chip quando arrastando perto do soquete.
            if (showGhost && !wrongState)
            {
                float glx = dx * chipCos + dy * chipSin;
                float gly = -dx * chipSin + dy * chipCos;
                float gd = MathF.Abs(BoxSdf(glx, gly, bodyHalf, bodyHalf, 2.8f * sAvg));
                Vector3 gCol = aligned ? SdfSage : SdfAmber;
                BlendOver(ref pr, ref pg, ref pb, ref pa, gCol.X, gCol.Y, gCol.Z, Smooth(1.2f * sAvg, 0.25f, gd) * 0.48f);

                float barHalfH = Math.Clamp(bodyHalf * 0.09f, 1.75f * sAvg, 3.2f * sAvg);
                float gBar = BoxSdf(glx, gly + bodyHalf - 3.0f * sAvg, bodyHalf * 0.66f, barHalfH, 0.9f * sAvg);
                BlendOver(ref pr, ref pg, ref pb, ref pa, gCol.X, gCol.Y, gCol.Z, Smooth(0.6f, -0.5f, gBar) * 0.50f);
            }

            // Borda fina e discreta do soquete.
            Vector3 borderCol = wrongState
                ? SdfBrick
                : (chip.Soldered || (chip.Seated && aligned)
                    ? SdfSage
                    : (draggingThis
                        ? SdfSteelBlue
                        : (chip.Seated ? SdfAmber : SdfTrayEdge * 1.25f)));

            float borderAlpha = (draggingThis || (chip.Seated && !aligned)) ? (0.55f + 0.35f * pulse) : 0.78f;
            float borderThickness = chip.Soldered || (chip.Seated && aligned) ? 1.45f * sAvg : 1.15f * sAvg;
            BlendOver(ref pr, ref pg, ref pb, ref pa, borderCol.X, borderCol.Y, borderCol.Z, Smooth(borderThickness, 0.22f, MathF.Abs(bd)) * borderAlpha);

            // Barra-chave externa larga do soquete (sempre visível mesmo com o chip encaixado).
            float lx = dx * targetCos + dy * targetSin;
            float ly = -dx * targetSin + dy * targetCos;

            float keyBarY = -(sockHalf + 2.6f * sAvg);
            float keyBarD = BoxSdf(lx, ly - keyBarY, keyHalfW, 2.0f * sAvg, 1.0f * sAvg);
            if (keyBarD < 1.2f)
            {
                Vector3 kCol = wrongState ? SdfBrick : SdfSage;
                float kAlpha = (chip.Seated && !aligned) ? (0.60f + 0.32f * pulse) : 0.85f;
                BlendOver(ref pr, ref pg, ref pb, ref pa, kCol.X, kCol.Y, kCol.Z, Smooth(0.65f, -0.55f, keyBarD) * kAlpha);
            }

            // Triângulo apontando para dentro, destacando a face de encaixe do Pino 1.
            float triTipY = -(sockHalf - 1.5f * sAvg);
            float triH = 4.5f * sAvg;
            float ty = (triTipY - ly) / triH;
            if (ty >= -0.1f && ty <= 1.1f)
            {
                float maxHW = MathF.Max(0f, ty) * (3.8f * sAvg);
                float triCov = Smooth(maxHW + 0.5f, maxHW - 0.5f, MathF.Abs(lx))
                    * Smooth(-0.08f, 0.08f, ty)
                    * Smooth(1.06f, 0.90f, ty);
                Vector3 tCol = wrongState ? SdfBrick : SdfSage;
                BlendOver(ref pr, ref pg, ref pb, ref pa, tCol.X, tCol.Y, tCol.Z, triCov * 0.86f);
            }

            // X vermelho sobre o soquete errado.
            if (wrongState)
            {
                float xr = bodyHalf * 0.72f;
                float dX = MathF.Min(
                    DistToSegment(dx, dy, -xr, -xr, xr, xr),
                    DistToSegment(dx, dy, -xr, xr, xr, -xr));
                BlendOver(ref pr, ref pg, ref pb, ref pa, SdfBrick.X, SdfBrick.Y, SdfBrick.Z, Smooth(2.4f * sAvg, 0.7f * sAvg, dX) * 0.90f);
            }

            // Flash curto de feedback ao soldar ou errar.
            if (chip.FlashTimer > 0f)
            {
                float fk = (chip.FlashTimer / 0.50f) * 0.24f;
                Vector3 fc = chip.Soldered ? SdfSage : SdfBrick;
                BlendOver(ref pr, ref pg, ref pb, ref pa, fc.X, fc.Y, fc.Z, inCov * fk);
            }
        }

        private void DrawChipPixel(
            ref float pr,
            ref float pg,
            ref float pb,
            ref float pa,
            int idx,
            float dx,
            float dy,
            float cosA,
            float sinA,
            float lift,
            float bodyHalf,
            float pinOuter,
            float pinPitch,
            float pinHalfW,
            float sAvg)
        {
            ChipUnit chip = _chips[idx];
            bool aligned = chip.CurrentOrientation == chip.TargetOrientation;

            // Sombra suave (cresce ao levantar/arrastar o chip).
            float shOff = MathHelper.Lerp(2.0f, 6.8f, lift) * sAvg;
            float shBlur = MathHelper.Lerp(3.0f, 6.8f, lift) * sAvg;
            float slx = (dx - shOff) * cosA + (dy - shOff * 1.15f) * sinA;
            float sly = -(dx - shOff) * sinA + (dy - shOff * 1.15f) * cosA;
            float sd = BoxSdf(slx, sly, bodyHalf + 0.8f * sAvg, bodyHalf + 0.8f * sAvg, 3.2f * sAvg);
            if (sd < shBlur)
            {
                float sh = Smooth(shBlur, -1.0f, sd) * MathHelper.Lerp(0.36f, 0.48f, lift);
                BlendOver(ref pr, ref pg, ref pb, ref pa, 0f, 0f, 0f, sh);
            }

            // Halo térmico discreto ao redor do chip quando está aquecido.
            if (chip.TemperatureC > 85f)
            {
                float heatNorm = Math.Clamp((chip.TemperatureC - 85f) / 180f, 0f, 1f);
                float distBody = MathF.Sqrt(dx * dx + dy * dy);
                float glow = MathF.Exp(-MathF.Max(0f, distBody - bodyHalf * 0.72f) * (0.18f / sAvg)) * heatNorm * 0.26f;
                Vector3 gc = chip.TemperatureC > EutecticMaxC
                    ? SdfBrick
                    : (chip.TemperatureC >= EutecticMinC ? SdfSage : SdfAmber);
                BlendOver(ref pr, ref pg, ref pb, ref pa, gc.X, gc.Y, gc.Z, glow);
            }

            float lx = dx * cosA + dy * sinA;
            float ly = -dx * sinA + dy * cosA;
            float absLx = MathF.Abs(lx);
            float absLy = MathF.Abs(ly);

            // 16 terminais metálicos largos (4 por lado) em tom estanho/aço fosco.
            float wet = chip.Soldered ? 1f : chip.WetProgress;
            Vector3 pinCol = chip.TemperatureC > EutecticMaxC
                ? Vector3.Lerp(SdfAmber, SdfBrick, Math.Clamp((chip.TemperatureC - EutecticMaxC) / 38f, 0f, 1f))
                : Vector3.Lerp(LeadIdle, LeadMolten, wet);

            float pinCov = 0f;
            if (absLx >= bodyHalf - 0.8f && absLx <= pinOuter + 0.5f && absLy <= bodyHalf * 0.90f)
            {
                float k = Math.Clamp(MathF.Floor(ly / pinPitch) + 0.5f, -1.5f, 1.5f);
                pinCov = Smooth(pinHalfW + 0.45f, pinHalfW - 0.30f, MathF.Abs(ly - k * pinPitch))
                    * Smooth(pinOuter + 0.45f, pinOuter - 0.45f, absLx);
            }
            if (absLy >= bodyHalf - 0.8f && absLy <= pinOuter + 0.5f && absLx <= bodyHalf * 0.90f)
            {
                float k = Math.Clamp(MathF.Floor(lx / pinPitch) + 0.5f, -1.5f, 1.5f);
                float c2 = Smooth(pinHalfW + 0.45f, pinHalfW - 0.30f, MathF.Abs(lx - k * pinPitch))
                    * Smooth(pinOuter + 0.45f, pinOuter - 0.45f, absLy);
                pinCov = MathF.Max(pinCov, c2);
            }
            if (pinCov > 0f)
            {
                BlendOver(ref pr, ref pg, ref pb, ref pa, pinCol.X, pinCol.Y, pinCol.Z, pinCov * 0.92f);
            }

            // Corpo epóxi esculpido.
            float bodyD = BoxSdf(lx, ly, bodyHalf, bodyHalf, 3.2f * sAvg);
            float bodyCov = Smooth(0.6f, -0.6f, bodyD);
            if (bodyCov > 0f)
            {
                float grad = Math.Clamp((lx + ly) / (bodyHalf * 2.8f) + 0.5f, 0f, 1f);
                float er = MathHelper.Lerp(EpoxyTop.X, EpoxyBot.X, grad);
                float eg = MathHelper.Lerp(EpoxyTop.Y, EpoxyBot.Y, grad);
                float eb = MathHelper.Lerp(EpoxyTop.Z, EpoxyBot.Z, grad);

                Vector3 keyCol = chip.Soldered
                    ? SdfSage
                    : (chip.TemperatureC > EutecticMaxC
                        ? SdfBrick
                        : (aligned ? SdfSage : SdfAmber));

                // Barra-chave larga ao longo da face do Pino 1 (ly = -bodyHalf).
                float barHalfH = Math.Clamp(bodyHalf * 0.09f, 1.75f * sAvg, 3.2f * sAvg);
                float barY = -bodyHalf + barHalfH + 1.1f * sAvg;
                float barD = BoxSdf(lx, ly - barY, bodyHalf * 0.72f, barHalfH, 0.9f * sAvg);
                if (barD < 1.0f)
                {
                    BlendPixel(ref er, ref eg, ref eb, keyCol.X, keyCol.Y, keyCol.Z, Smooth(0.6f, -0.5f, barD) * 0.92f);
                }

                // Ponto sutil central do Pino 1.
                float pipR = Math.Clamp(bodyHalf * 0.095f, 2.0f * sAvg, 3.4f * sAvg);
                float pipD = MathF.Sqrt(lx * lx + (ly - barY) * (ly - barY));
                if (pipD < pipR)
                {
                    BlendPixel(ref er, ref eg, ref eb, 218f, 224f, 216f, Smooth(pipR * 0.72f, pipR * 0.25f, pipD) * 0.72f);
                }

                // Contorno fino de status na face superior do chip.
                float edgeCov = Smooth(Math.Clamp(1.3f * sAvg, 1.0f, 1.8f * sAvg), 0.28f, MathF.Abs(bodyD + 0.45f));
                BlendPixel(ref er, ref eg, ref eb, keyCol.X, keyCol.Y, keyCol.Z, edgeCov * 0.78f);

                BlendOver(ref pr, ref pg, ref pb, ref pa, er, eg, eb, bodyCov);
            }
        }

        private static Vector2 LocalToTex(Vector2 boardLocalPt, float sx, float sy)
            => new Vector2(boardLocalPt.X * sx, boardLocalPt.Y * sy);

        private static float BoxSdf(float px, float py, float hx, float hy, float r)
        {
            float qx = MathF.Abs(px) - hx + r;
            float qy = MathF.Abs(py) - hy + r;
            return MathF.Sqrt(MathF.Max(qx, 0f) * MathF.Max(qx, 0f) + MathF.Max(qy, 0f) * MathF.Max(qy, 0f))
                 + MathF.Min(MathF.Max(qx, qy), 0f) - r;
        }

        // SDF exato de triângulo (negativo dentro, positivo fora) independente do sentido dos vértices.
        private static float TriangleSdf(float px, float py, Vector2 a, Vector2 b, Vector2 c)
        {
            Vector2 e0 = b - a;
            Vector2 e1 = c - b;
            Vector2 e2 = a - c;

            Vector2 v0 = new Vector2(px - a.X, py - a.Y);
            Vector2 v1 = new Vector2(px - b.X, py - b.Y);
            Vector2 v2 = new Vector2(px - c.X, py - c.Y);

            float t0 = Math.Clamp((v0.X * e0.X + v0.Y * e0.Y) / MathF.Max(1e-6f, e0.LengthSquared()), 0f, 1f);
            Vector2 pq0 = v0 - e0 * t0;

            float t1 = Math.Clamp((v1.X * e1.X + v1.Y * e1.Y) / MathF.Max(1e-6f, e1.LengthSquared()), 0f, 1f);
            Vector2 pq1 = v1 - e1 * t1;

            float t2 = Math.Clamp((v2.X * e2.X + v2.Y * e2.Y) / MathF.Max(1e-6f, e2.LengthSquared()), 0f, 1f);
            Vector2 pq2 = v2 - e2 * t2;

            float s = (e0.X * e2.Y - e0.Y * e2.X) >= 0f ? 1f : -1f;
            float d2 = MathF.Min(pq0.LengthSquared(), MathF.Min(pq1.LengthSquared(), pq2.LengthSquared()));
            float sMin = MathF.Min(
                s * (v0.X * e0.Y - v0.Y * e0.X),
                MathF.Min(
                    s * (v1.X * e1.Y - v1.Y * e1.X),
                    s * (v2.X * e2.Y - v2.Y * e2.X)));
            return -MathF.Sqrt(d2) * (sMin >= 0f ? 1f : -1f);
        }

        // Composição Porter-Duff source-over para textura RGBA premultiplicada.
        private static void BlendOver(
            ref float pr,
            ref float pg,
            ref float pb,
            ref float pa,
            float tr,
            float tg,
            float tb,
            float ta)
        {
            if (ta <= 0f) return;
            if (ta >= 1f)
            {
                pr = tr;
                pg = tg;
                pb = tb;
                pa = 1f;
                return;
            }
            float inv = 1f - ta;
            pr = tr * ta + pr * inv;
            pg = tg * ta + pg * inv;
            pb = tb * ta + pb * inv;
            pa = ta + pa * inv;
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

        private void UpdateLayout(Rectangle canvas)
        {
            if (canvas == Rectangle.Empty ||
                (canvas == _lastLayoutCanvas && MathF.Abs(Scale - _lastLayoutScale) < 0.001f))
            {
                return;
            }

            _lastLayoutCanvas = canvas;
            _lastLayoutScale = Scale;

            int padX = Math.Clamp(Si(12), 8, 20);
            int padTop = Math.Clamp(Si(4), 3, 8);
            int padBot = Math.Clamp(Si(4), 3, 8);

            _contentX = canvas.X + padX;
            _contentW = Math.Max(MinTexSize + 16, canvas.Width - padX * 2);

            // Bloco inferior da DeviceProgressBar padronizado com altura vanilla e folga para o cursor saliente.
            int gaugeScaleH = Math.Clamp(Si(13), 12, 18);
            int gaugeTrackH = VanillaUiTheme.DeviceProgressBarHeight(Scale);
            int gaugeLabelH = Math.Clamp(Si(15), 14, 20);
            int gaugeGap = VanillaUiTheme.DeviceProgressBarCursorOverhang(gaugeTrackH) + Math.Max(2, Si(2));

            _gaugeScaleRect = new Rectangle(
                _contentX,
                canvas.Bottom - padBot - gaugeScaleH,
                _contentW,
                gaugeScaleH);

            _gaugeTrackRect = new Rectangle(
                _contentX,
                _gaugeScaleRect.Y - gaugeGap - gaugeTrackH,
                _contentW,
                gaugeTrackH);

            _gaugeLabelRect = new Rectangle(
                _contentX,
                _gaugeTrackRect.Y - gaugeGap - gaugeLabelH,
                _contentW,
                gaugeLabelH);

            // Área útil central expandida entre o topo do canvas e o medidor térmico (sem cabeçalho redundante).
            int boardTop = canvas.Y + padTop;
            int boardBottom = _gaugeLabelRect.Y - Math.Clamp(Si(4), 3, 8);
            _boardInner = new Rectangle(
                _contentX,
                boardTop,
                _contentW,
                Math.Max(MinTexSize, boardBottom - boardTop));

            // Margem exata para a barra-chave externa do Pino 1 (sockHalf + 4.6f ≈ slot/2 + 7.1px).
            int keyPad = Math.Clamp((int)MathF.Ceiling(Math.Clamp(Scale, 0.85f, 1.25f) * 7.5f), 7, 10);
            int labelOffset = Math.Clamp(Si(3), 2, 4);
            int labelH = Math.Clamp(Si(15), 14, 19);
            int betweenRowPad = Math.Clamp(Si(11), 8, 16);

            int slotFootprint = keyPad + labelOffset + labelH;
            int interRowSpace = slotFootprint + betweenRowPad + keyPad;

            int availForSlots = _boardInner.Height - keyPad - interRowSpace - slotFootprint;
            int maxByHeight = Math.Max(16, availForSlots / 2);
            int maxByWidth = Math.Max(16, (int)(_boardInner.Width * 0.25f));

            // Nunca permite que um limite mínimo empurre o chip inferior para fora da área visível.
            _slotSize = Math.Max(16, Math.Min(Math.Min(maxByHeight, maxByWidth), Math.Max(24, Si(106))));

            int totalRowsH = keyPad + _slotSize + interRowSpace + _slotSize + slotFootprint;
            int row0Y = _boardInner.Y + Math.Max(0, (_boardInner.Height - totalRowsH) / 2) + keyPad;
            int row1Y = row0Y + _slotSize + interRowSpace;

            int sideMargin = Math.Clamp((int)(_boardInner.Width * 0.08f), Si(18), Si(52));
            int trayX = _boardInner.X + sideMargin;
            int sockX = _boardInner.Right - sideMargin - _slotSize;

            _trayRects[0] = new Rectangle(trayX, row0Y, _slotSize, _slotSize);
            _trayRects[1] = new Rectangle(trayX, row1Y, _slotSize, _slotSize);

            _socketRects[0] = new Rectangle(sockX, row0Y, _slotSize, _slotSize);
            _socketRects[1] = new Rectangle(sockX, row1Y, _slotSize, _slotSize);

            int labelW = Math.Max(_slotSize + Si(24), Si(82));
            for (int i = 0; i < 2; i++)
            {
                int lx = _socketRects[i].Center.X - labelW / 2;
                int ly = _socketRects[i].Bottom + keyPad + labelOffset;
                _socketLabelRects[i] = new Rectangle(lx, ly, labelW, labelH);
            }
        }
    }
}
#endif
