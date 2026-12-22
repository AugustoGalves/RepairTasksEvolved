#if CLIENT
using System;
using Barotrauma;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using RepairTasksEvolved.Client.UI;

namespace RepairTasksEvolved.Client.Minigames.Implementations.OxygenGenerator
{
    public sealed partial class O2CalibrateMixMinigame
    {
        public override void Draw(SpriteBatch sb, Rectangle canvasRect, Vector2 mousePos)
        {
            if (canvasRect == Rectangle.Empty) return;
            EnsureLayout(canvasRect);

            GUIFont? refFont = GUIStyle.SmallFont ?? GUIStyle.Font;
            if (!ReferenceEquals(_lastDynamicScaleFont, refFont) || MathF.Abs(_lastDynamicScaleBase - Scale) >= 0.0001f)
            {
                RefreshDynamicTextScales();
            }

            int sxOff = 0;
            int syOff = 0;
            if (_shakeTimer > 0f)
            {
                float k = _shakeTimer / ShakeDuration;
                float intensity = k * k;
                sxOff = (int)MathF.Round(MathF.Sin(_elapsed * 88f) * S(3.2f) * intensity);
                syOff = (int)MathF.Round(MathF.Cos(_elapsed * 72f) * S(1.6f) * intensity);
            }
            Vector2 shakeVec = new Vector2(sxOff, syOff);

            EvaluateMix(out bool o2Ok, out bool h2Safe);
            bool ready = o2Ok && h2Safe;
            bool failing = _isEnding && !_endIsSuccess;
            float pulseSlow = 0.55f + 0.45f * MathF.Sin(_elapsed * 5.8f);
            float pulseFast = 0.50f + 0.50f * MathF.Sin(_elapsed * 10.5f);

            // 1. Telemetria O2 e H2 lado a lado no topo da coluna esquerda.
            DrawGasTelemetry(sb, sxOff, syOff, o2Ok, h2Safe, ready, failing, pulseFast);
            DrawHorizontalDivider(sb, UiGeometry.OffsetRect(_topDividerRect, sxOff, syOff));

            // 2. Seção principal ampliada (diais grandes + dutos em T + visores LCD escuros).
            DrawManifoldSection(sb, refFont, shakeVec, failing);

            // 3. Coluna direita paisagem padronizada: divisória vertical inteira + PowerButton no topo + SwitchVertical RECOMB. H2 abaixo.
            DrawBottomControls(sb, refFont, sxOff, syOff, mousePos, h2Safe, ready, pulseSlow, pulseFast);

            // 5. Efeitos curtos de conclusão (onda de choque + marcador X na falha).
            if (_isEnding)
            {
                if (_endIsSuccess)
                {
                    DrawSuccessOverlay(sb, canvasRect);
                }
                else
                {
                    DrawFailureOverlay(sb, canvasRect, sxOff, syOff);
                }
            }
        }

        private void DrawGasTelemetry(
            SpriteBatch sb,
            int sxOff,
            int syOff,
            bool o2Ok,
            bool h2Safe,
            bool ready,
            bool failing,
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

            float failFlash = failing && _faultFlashTimer > 0f
                ? Math.Clamp(_faultFlashTimer / FailAnimDuration, 0f, 1f) * (0.55f + 0.45f * MathF.Sin(_elapsed * 38f))
                : 0f;

            Color o2FillCol = o2Ok
                ? GUIStyle.Green
                : (_displayO2 < TargetO2Pct - o2Tol ? GUIStyle.Blue : GUIStyle.Orange);
            if (!o2Ok && failFlash > 0f)
            {
                o2FillCol = Color.Lerp(o2FillCol, MutedFailRed, 0.72f * failFlash);
            }

            Color h2FillCol = h2Safe
                ? (ready ? GUIStyle.Green : GUIStyle.Blue)
                : Color.Lerp(GUIStyle.Red, HazardPeakTint, 0.25f * pulseFast);
            if (!h2Safe && failFlash > 0f)
            {
                h2FillCol = Color.Lerp(h2FillCol, MutedFailRed, 0.75f * failFlash);
            }

            MinigameRenderHelpers.TryGetDeviceProgressBarSprites(out UISprite? frameUi, out UISprite? sliderUi);

            DrawTelemetryBar(
                sb, frameUi, sliderUi,
                UiGeometry.OffsetRect(_o2BarRect, sxOff, syOff),
                UiGeometry.OffsetRect(_o2LabelRect, sxOff, syOff),
                _o2Text, _o2PillSize, _o2Scale,
                o2ValNorm, o2FillCol, o2WinMin, o2WinMax, GUIStyle.Green,
                o2TargetNorm, drawTopTriangle: true, hazardPulse: failing && !o2Ok, pulseFast);

            DrawTelemetryBar(
                sb, frameUi, sliderUi,
                UiGeometry.OffsetRect(_h2BarRect, sxOff, syOff),
                UiGeometry.OffsetRect(_h2LabelRect, sxOff, syOff),
                _h2Text, _h2PillSize, _h2Scale,
                h2ValNorm, h2FillCol, h2LimNorm, 1.0f, GUIStyle.Red,
                h2LimNorm, drawTopTriangle: false, hazardPulse: !h2Safe, pulseFast);
        }

        private void DrawTelemetryBar(
            SpriteBatch sb,
            UISprite? frameUi,
            UISprite? sliderUi,
            Rectangle barRect,
            Rectangle labelRect,
            string text,
            Vector2 pillSize,
            float textScale,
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
            if (!DrawDeviceProgressBar(sb, frameUi, sliderUi, barRect, valueNorm, fillColor, zoneStartNorm, zoneEndNorm, zoneColor, markerNorm, drawTopTriangle, hazardPulse, pulseFast, Scale))
            {
                DrawFallbackGuiProgressBar(sb, barRect, valueNorm, fillColor, zoneStartNorm, zoneEndNorm, zoneColor, markerNorm, drawTopTriangle);
            }

            // Textos nítidos em estilo vanilla acima das duas barras lado a lado.
            if (_inlineBarLabels)
            {
                DrawTextWithDarkPill(sb, text, barRect.Center.ToVector2(), GUIStyle.TextColorBright, pillSize, textScale);
            }
            else
            {
                VanillaUiTheme.DrawLeftText(sb, text, new Vector2(labelRect.X + Si(2), labelRect.Y), VanillaUiTheme.TextNormal, UiFontRole.Caption, Scale, Math.Max(40f, labelRect.Width - Si(4)), shadow: true);
            }
        }

        private void DrawManifoldSection(SpriteBatch sb, GUIFont? refFont, Vector2 shakeVec, bool failing)
        {
            Vector2 d0 = _dialCenters[0] + shakeVec;
            Vector2 d1 = _dialCenters[1] + shakeVec;
            Vector2 jx = _junctionCenter + shakeVec;
            int sxOff = (int)MathF.Round(shakeVec.X);
            int syOff = (int)MathF.Round(shakeVec.Y);

            float normA = Math.Clamp((_displayCellA - CellMinA) / (CellMaxA - CellMinA), 0f, 1f);
            float normD = Math.Clamp((_displayDiluent - DiluentMinLpm) / (DiluentMaxLpm - DiluentMinLpm), 0f, 1f);
            float failK = failing && _faultFlashTimer > 0f ? Math.Clamp(_faultFlashTimer / FailAnimDuration, 0f, 1f) : 0f;

            // 1. Dutos metálicos horizontais se unindo em T e descendo limpos no corredor central até o dreno do recombinador.
            float pipeThick = Math.Clamp(S(6.5f), 4.5f, 8.5f);
            Vector2 leftPipeStart = new Vector2(d0.X + _dialOuterRadius - 2f, jx.Y);
            Vector2 rightPipeStart = new Vector2(d1.X - _dialOuterRadius + 2f, jx.Y);

            float scBotY = _manifoldRect.Bottom + syOff - Math.Max(4f, S(5f));
            float scThick = Math.Clamp(S(5.2f), 3.8f, 6.8f);

            Color o2PulseCol = failK > 0f ? Color.Lerp(GUIStyle.Blue, MutedFailRed, 0.85f * failK) : GUIStyle.Blue;
            Color dilPulseCol = failK > 0f ? Color.Lerp(DiluentPulseCol, MutedFailRed, 0.85f * failK) : DiluentPulseCol;
            Color scrubPulseCol = failK > 0f ? Color.Lerp(GUIStyle.Green, MutedFailRed, 0.75f * failK) : GUIStyle.Green;

            if (scBotY > jx.Y + 6f)
            {
                Vector2 p0 = new Vector2(jx.X, jx.Y);
                Vector2 p1 = new Vector2(jx.X, scBotY);
                float scrubStrength = failing ? MathF.Max(_recombVisual * 0.95f, 0.65f * failK) : _recombVisual * 0.95f;
                DrawGasPipe(sb, p0, p1, scThick, _scrubPhase, scrubPulseCol, scrubStrength, drawStartFlange: false, drawEndFlange: true);
            }

            if (jx.X > leftPipeStart.X + 4f)
            {
                DrawGasPipe(sb, leftPipeStart, jx, pipeThick, _o2FlowPhase, o2PulseCol, failing ? 0.95f : (0.30f + 0.70f * normA), drawStartFlange: true, drawEndFlange: false);
            }
            if (rightPipeStart.X > jx.X + 4f)
            {
                DrawGasPipe(sb, rightPipeStart, jx, pipeThick, _dilFlowPhase, dilPulseCol, failing ? 0.95f : (0.30f + 0.70f * normD), drawStartFlange: true, drawEndFlange: false);
            }

            // Conexão em T minimalista no encontro dos três ramais.
            if (jx.X > leftPipeStart.X + 4f || rightPipeStart.X > jx.X + 4f)
            {
                DrawPipeElbow(sb, jx, pipeThick * 0.78f);
                if (failK > 0f)
                {
                    MinigameRenderHelpers.DrawFilledCircle(sb, jx, pipeThick * 0.45f, MutedFailRed * (0.85f * failK));
                }
            }

            // 2. Diais analógicos nativos do mod.
            Vector2 dialJitter = GetJitter(0.30f);
            DrawDialAssembly(sb, 0, d0, normA, GUIStyle.Blue, dialJitter);
            DrawDialAssembly(sb, 1, d1, normD, GUIStyle.Orange, dialJitter);

            // Rótulos superiores sempre visíveis e nítidos (CORRENTE / DILUENTE) + visores LCD escuros.
            float maxDialLabelW = Math.Max(Si(64), _manifoldRect.Width * 0.44f);
            float topLabelY = Math.Max(_manifoldRect.Top + Si(4), d0.Y - _dialOuterRadius - Math.Max(9f, S(10f)));
            VanillaUiTheme.DrawCenteredText(sb, _txtCurrentLabel, new Vector2(d0.X, topLabelY), VanillaUiTheme.TextNormal, UiFontRole.Body, Scale, maxDialLabelW, shadow: true);
            VanillaUiTheme.DrawCenteredText(sb, _txtDiluentLabel, new Vector2(d1.X, topLabelY), VanillaUiTheme.TextNormal, UiFontRole.Body, Scale, maxDialLabelW, shadow: true);

            DrawDigitalReadout(sb, UiGeometry.OffsetRect(_dialReadoutRects[0], sxOff, syOff), _currentValText, VanillaUiTheme.TextBright, Scale);
            DrawDigitalReadout(sb, UiGeometry.OffsetRect(_dialReadoutRects[1], sxOff, syOff), _diluentValText, VanillaUiTheme.TextBright, Scale);
        }

        private void DrawDialAssembly(SpriteBatch sb, int index, Vector2 center, float normalizedValue, Color accentColor, Vector2 jitter)
        {
            bool isActive = ActiveDialIndex == index;
            bool isHighlighted = isActive || _hoveredDial == index;

            MinigameRenderHelpers.DrawRotaryDial(
                sb,
                center,
                _dialRadius,
                normalizedValue,
                string.Empty,
                string.Empty,
                accentColor,
                isHighlighted,
                DialStyle,
                jitter);

            if (isHighlighted)
            {
                Color ringCol = isActive ? accentColor : GUIStyle.TextColorNormal * 0.85f;
                MinigameRenderHelpers.DrawCircleOutline(sb, center + jitter, _dialOuterRadius + 2f, ringCol, segments: 32, width: isActive ? 2 : 1);
            }
        }

        private void DrawBottomControls(
            SpriteBatch sb,
            GUIFont? refFont,
            int sxOff,
            int syOff,
            Vector2 mousePos,
            bool h2Safe,
            bool ready,
            float pulseSlow,
            float pulseFast)
        {
            Rectangle drawRecomb = UiGeometry.OffsetRect(_recombBtn, sxOff, syOff);
            Rectangle drawLock = UiGeometry.OffsetRect(_lockBtn, sxOff, syOff);

            // 1. Divisória vertical inteira separando a área de controle direita (padrão paisagem).
            int divX = drawLock.Left - Si(7);
            MinigameRenderHelpers.DrawVanillaDivider(sb, new Rectangle(divX, _consoleRect.Y + syOff + Si(2), 2, Math.Max(24, _consoleRect.Height - Si(4))), vertical: true);

            // 2. Módulo 1:1 PowerButton (LIBERAR) ancorado no topo superior direito.
            DrawStandardConfirmButton(sb, refFont, drawLock, mousePos, ready, 0.65f, pulseSlow);

            // 3. Divisória horizontal vanilla abaixo do PowerButton.
            DrawHorizontalDivider(sb, UiGeometry.OffsetRect(_bottomDividerRect, sxOff, syOff));

            // 4. Chave vertical vanilla nativa (SwitchVertical + texto creme em 2 linhas sem caixa artificial, igual ao RS-485/Reator).
            GUIComponent.ComponentState switchState = _recombinerOn
                ? (_hoverRecomb ? GUIComponent.ComponentState.HoverSelected : GUIComponent.ComponentState.Selected)
                : (_hoverRecomb ? GUIComponent.ComponentState.Hover : GUIComponent.ComponentState.None);

            int leverH = Math.Clamp(drawRecomb.Height - Si(8), Si(28), Si(40));
            int leverW = Math.Max(Si(13), (int)MathF.Round(leverH * (44f / 124f)));
            int gapLeverText = Si(6);

            string topLine = _txtRecombTiny.ToUpperInvariant();
            string botLine = "H2";
            float maxTextW = Math.Max(28f, drawRecomb.Width - leverW - gapLeverText - Si(4));
            Vector2 szTop = VanillaUiTheme.MeasureText(topLine, UiFontRole.Body, Scale, maxTextW);
            Vector2 szBot = VanillaUiTheme.MeasureText(botLine, UiFontRole.Body, Scale, maxTextW);
            float textBlockW = Math.Max(szTop.X, szBot.X);
            int totalClusterW = leverW + gapLeverText + (int)MathF.Ceiling(textBlockW);
            int startX = drawRecomb.X + Math.Max(Si(2), (drawRecomb.Width - totalClusterW) / 2);

            var leverRect = new Rectangle(startX, drawRecomb.Center.Y - leverH / 2, leverW, leverH);
            if (!MinigameRenderHelpers.DrawStyleSpriteFit(sb, "SwitchVertical", leverRect, switchState, Color.White))
            {
                MinigameRenderHelpers.DrawToggleSwitch(sb, leverRect, _recombinerOn, GUIStyle.Green, GUIStyle.Red);
            }

            float textX = leverRect.Right + gapLeverText;
            float gapY = Math.Max(1f, 2f * Scale);
            float stackH = szTop.Y + gapY + szBot.Y;
            float topY = drawRecomb.Center.Y - stackH * 0.5f;

            VanillaUiTheme.DrawLeftText(sb, topLine, new Vector2(textX, topY), VanillaUiTheme.TextNormal, UiFontRole.Body, Scale, maxTextW, shadow: true);
            VanillaUiTheme.DrawLeftText(sb, botLine, new Vector2(textX, topY + szTop.Y + gapY), VanillaUiTheme.TextNormal, UiFontRole.Body, Scale, maxTextW, shadow: true);
        }

        private void DrawStandardConfirmButton(
            SpriteBatch sb,
            GUIFont? refFont,
            Rectangle drawLock,
            Vector2 mousePos,
            bool ready,
            float btnScale,
            float pulseSlow)
        {
            MinigameRenderHelpers.DrawPowerButtonModule(
                sb,
                drawLock,
                _txtRelease,
                mousePos,
                Scale,
                indicatorLit: ready,
                out _,
                indicatorStyleName: "IndicatorLightGreen",
                enabled: !_isEnding,
                isPressed: _lockPressTimer > 0f,
                alignRight: true,
                autoFitWidth: true);
        }

        private void DrawSuccessOverlay(SpriteBatch sb, Rectangle canvasRect)
        {
            float t = Math.Clamp(1f - _endTimer / SuccessAnimDuration, 0f, 1f);
            float easeOut = 1f - MathF.Pow(1f - t, 3f);
            float maxR = MathF.Min(canvasRect.Width, canvasRect.Height) * 0.38f;
            float r = MathHelper.Lerp(_dialRadius * 0.40f, MathF.Max(_dialRadius * 1.15f, maxR), easeOut);
            MinigameRenderHelpers.DrawCircleOutline(sb, _junctionCenter, r, MutedReadySage * ((1f - t) * 0.75f), segments: 32, width: 2);
        }

        private void DrawFailureOverlay(SpriteBatch sb, Rectangle canvasRect, int sxOff, int syOff)
        {
            float t = Math.Clamp(1f - _endTimer / FailAnimDuration, 0f, 1f);
            float easeOut = 1f - MathF.Pow(1f - t, 3f);
            Vector2 center = _junctionCenter + new Vector2(sxOff, syOff);

            // 1. Vinheta vermelha discreta + borda dupla pulsante no perímetro do console.
            Rectangle fxRect = UiGeometry.OffsetRect(_consoleRect, sxOff, syOff);
            if (fxRect.Width > 4 && fxRect.Height > 4)
            {
                float vigAlpha = MathF.Pow(1f - t, 1.8f) * 0.18f;
                GUI.DrawRectangle(sb, fxRect, MutedFailRed * vigAlpha, isFilled: true);

                float borderPulse = 0.5f + 0.5f * MathF.Sin(t * MathF.PI * 4f);
                Color borderCol = MutedFailRed * ((1f - t * 0.35f) * (0.45f + 0.45f * borderPulse));
                GUI.DrawRectangle(sb, fxRect, borderCol, isFilled: false);
                GUI.DrawRectangle(sb, new Rectangle(fxRect.X + 1, fxRect.Y + 1, fxRect.Width - 2, fxRect.Height - 2), borderCol * 0.65f, isFilled: false);
            }

            // 2. Ondas de choque concêntricas centradas na junção em T.
            float maxShockR = MathF.Min(canvasRect.Width, canvasRect.Height) * 0.46f;
            float r1 = MathHelper.Lerp(_dialRadius * 0.45f, MathF.Max(_dialRadius * 1.40f, maxShockR), easeOut);
            MinigameRenderHelpers.DrawCircleOutline(sb, center, r1, MutedFailRed * ((1f - t) * 0.85f), segments: 36, width: 2);

            if (t > 0.14f)
            {
                float t2 = Math.Clamp((t - 0.14f) / 0.86f, 0f, 1f);
                float easeOut2 = 1f - MathF.Pow(1f - t2, 3f);
                float r2 = MathHelper.Lerp(_dialRadius * 0.35f, MathF.Max(_dialRadius * 1.20f, maxShockR * 0.82f), easeOut2);
                MinigameRenderHelpers.DrawCircleOutline(sb, center, r2, MutedFailRed * ((1f - t2) * 0.55f), segments: 32, width: 2);
            }

            // 3. Marcador X circular com leve overshoot inicial.
            float popT = Math.Clamp(t / 0.24f, 0f, 1f);
            float popScale = popT < 0.7f
                ? MathHelper.Lerp(0.35f, 1.14f, popT / 0.7f)
                : MathHelper.Lerp(1.14f, 1.0f, (popT - 0.7f) / 0.3f);
            float badgeAlpha = Math.Clamp(t / 0.08f, 0.35f, 1f);
            float badgeR = Math.Clamp(_dialRadius * 0.56f, S(12f), S(20f)) * popScale;

            MinigameRenderHelpers.DrawFilledCircle(sb, center, badgeR + 1.5f, PipeOuterDark * (0.92f * badgeAlpha));
            MinigameRenderHelpers.DrawCircleOutline(sb, center, badgeR, MutedFailRed * badgeAlpha, segments: 24, width: 2);

            float xOff = badgeR * 0.46f;
            int xWidth = Math.Max(2, (int)MathF.Round(S(2.5f)));
            Color xCol = MutedFailRed * badgeAlpha;
            GUI.DrawLine(sb, new Vector2(center.X - xOff, center.Y - xOff), new Vector2(center.X + xOff, center.Y + xOff), xCol, width: xWidth);
            GUI.DrawLine(sb, new Vector2(center.X + xOff, center.Y - xOff), new Vector2(center.X - xOff, center.Y + xOff), xCol, width: xWidth);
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
            if (len < 4f) return;

            Vector2 dir = delta / len;
            Vector2 perp = new Vector2(-dir.Y, dir.X);

            if (intensity > 0.04f && len >= 6f)
            {
                float dashLen = Math.Clamp(thickness * 1.10f, 4f, 10f);
                float spacing = Math.Max(12f, thickness * 3.0f);
                float offset = Wrap01(phase) * spacing;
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

            // Chanfro metálico 2.5D consistente (luz sempre vindo do topo-esquerda).
            Vector2 edgeOffset = perp * (thickness * 0.5f + 0.5f);
            bool horiz = MathF.Abs(dir.X) >= MathF.Abs(dir.Y);
            Vector2 hiOff = horiz
                ? (edgeOffset.Y < 0f ? edgeOffset : -edgeOffset)
                : (edgeOffset.X < 0f ? edgeOffset : -edgeOffset);
            GUI.DrawLine(sb, start + hiOff, end + hiOff, PipeBevelHighlight, width: 1);
            GUI.DrawLine(sb, start - hiOff, end - hiOff, PipeBevelShadow, width: 1);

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

        private static void DrawDigitalReadout(SpriteBatch sb, Rectangle rect, string text, Color textColor, float scale)
        {
            if (rect.Width <= 0 || rect.Height <= 0) return;

            if (!MinigameRenderHelpers.DrawComponentStyle(sb, DigitalFrameDarkStyleName, rect, GUIComponent.ComponentState.None, new Color(56, 68, 66, 255)))
            {
                MinigameRenderHelpers.DrawPanelBox(sb, rect, DigitalPanelFallbackBg, MinigameRenderHelpers.BorderSteel, 1);
            }

            VanillaUiTheme.DrawCenteredText(sb, text, rect.Center.ToVector2(), textColor, UiFontRole.Digital, scale * 0.86f, Math.Max(20f, rect.Width - 6f), shadow: false);
        }

        private static void DrawHorizontalDivider(SpriteBatch sb, Rectangle rect)
        {
            if (rect.Width <= 0 || rect.Height <= 0) return;
            if (!MinigameRenderHelpers.DrawComponentStyle(sb, HorizontalLineStyleName, rect, GUIComponent.ComponentState.None, Color.White * 0.65f))
            {
                GUI.DrawRectangle(sb, rect, PipeBevelShadow, isFilled: true);
            }
        }

        private static void DrawStyledPanel(SpriteBatch sb, Rectangle rect, string styleName, Color tint)
        {
            if (rect.Width <= 0 || rect.Height <= 0) return;
            if (!MinigameRenderHelpers.DrawComponentStyle(sb, styleName, rect, GUIComponent.ComponentState.None, tint))
            {
                MinigameRenderHelpers.DrawPanelBox(sb, rect, PanelFallbackBg, MinigameRenderHelpers.BorderSteel, 1);
            }
        }

        private static bool DrawDeviceProgressBar(
            SpriteBatch sb,
            UISprite? frameUi,
            UISprite? sliderUi,
            Rectangle barRect,
            float valueNorm,
            Color fillColor,
            float zoneStartNorm,
            float zoneEndNorm,
            Color zoneColor,
            float markerNorm,
            bool drawTopTriangle,
            bool hazardPulse,
            float pulseFast,
            float scale)
        {
            if (barRect.Width <= 4 || barRect.Height <= 4) return true;
            if (frameUi?.Sprite?.Texture == null || sliderUi?.Sprite?.Texture == null) return false;

            MinigameRenderHelpers.DrawHorizontalClippedDeviceBarSprite(sb, frameUi, barRect, barRect.X, barRect.Right, Color.White);

            Rectangle trackRect = MinigameRenderHelpers.GetDeviceProgressBarTrackRect(frameUi, barRect);

            float z0 = Math.Clamp(zoneStartNorm, 0f, 1f);
            float z1 = Math.Clamp(zoneEndNorm, 0f, 1f);
            int zx0 = trackRect.X + (int)MathF.Round(trackRect.Width * z0);
            int zx1 = trackRect.X + (int)MathF.Round(trackRect.Width * z1);
            if (zx1 > zx0)
            {
                int clipZ0 = z0 <= 0.001f ? barRect.X : zx0;
                int clipZ1 = z1 >= 0.999f ? barRect.Right : zx1;
                float zAlpha = hazardPulse ? (0.20f + 0.16f * pulseFast) : 0.28f;
                MinigameRenderHelpers.DrawHorizontalClippedDeviceBarSprite(sb, sliderUi, barRect, clipZ0, clipZ1, zoneColor * zAlpha);
            }

            float clampedVal = Math.Clamp(valueNorm, 0f, 1f);
            int needleX = Math.Clamp(trackRect.X + (int)MathF.Round(trackRect.Width * clampedVal), trackRect.X, trackRect.Right);
            if (clampedVal > 0.001f)
            {
                int clipFillEnd = clampedVal >= 0.999f ? barRect.Right : needleX;
                MinigameRenderHelpers.DrawHorizontalClippedDeviceBarSprite(sb, sliderUi, barRect, barRect.X, clipFillEnd, fillColor);
            }

            if (z0 > 0.001f && z0 < 0.999f)
            {
                GUI.DrawRectangle(sb, new Rectangle(zx0, trackRect.Y, 1, trackRect.Height), zoneColor * 0.92f, isFilled: true);
            }
            if (z1 > 0.001f && z1 < 0.999f)
            {
                GUI.DrawRectangle(sb, new Rectangle(zx1, trackRect.Y, 1, trackRect.Height), zoneColor * 0.92f, isFilled: true);
            }

            MinigameRenderHelpers.DrawDeviceProgressBarCursor(sb, barRect, trackRect, clampedVal, scale);

            if (drawTopTriangle)
            {
                int mx = trackRect.X + (int)MathF.Round(trackRect.Width * Math.Clamp(markerNorm, 0f, 1f));
                DrawTopTargetTriangle(sb, mx, trackRect.Y + 1, GUIStyle.Green);
            }

            return true;
        }

        private static void DrawTopTargetTriangle(SpriteBatch sb, int centerX, int topY, Color color)
        {
            const int triH = 4;
            for (int row = 0; row < triH; row++)
            {
                int halfW = (triH - 1) - row;
                GUI.DrawRectangle(sb, new Rectangle(centerX - halfW, topY + row, halfW * 2 + 1, 1), color, isFilled: true);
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

            GUIComponentStyle? barStyle = MinigameRenderHelpers.GetStyle(GuiProgressBarStyleName);
            GUIComponentStyle? frameStyle = MinigameRenderHelpers.GetChildStyle(GuiProgressBarStyleName, GuiFrameChildStyleName);
            GUIComponentStyle? sliderStyle = MinigameRenderHelpers.GetChildStyle(GuiProgressBarStyleName, SliderChildStyleName);

            if (!MinigameRenderHelpers.DrawStyleNode(sb, frameStyle, barRect, GUIComponent.ComponentState.None, Color.White))
            {
                MinigameRenderHelpers.DrawPanelBox(sb, barRect, BarFallbackBg, MinigameRenderHelpers.BorderSteel, 1);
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
                if (!MinigameRenderHelpers.DrawStyleNode(sb, sliderStyle, fillRect, GUIComponent.ComponentState.None, fillColor))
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

            int needleX = Math.Clamp(innerRect.X + fillW - 1, innerRect.X, Math.Max(innerRect.X, innerRect.Right - 2));
            GUI.DrawRectangle(sb, new Rectangle(needleX, innerRect.Y, 2, innerRect.Height), GUIStyle.TextColorBright * 0.92f, isFilled: true);

            if (drawTopTriangle)
            {
                int mx = innerRect.X + (int)MathF.Round(innerRect.Width * Math.Clamp(markerNorm, 0f, 1f));
                DrawTopTargetTriangle(sb, mx, barRect.Y - 3, GUIStyle.Green);
            }
        }

        private static void DrawTextWithDarkPill(
            SpriteBatch sb,
            string text,
            Vector2 center,
            Color color,
            Vector2 cachedSize,
            float scale)
        {
            Vector2 sz = cachedSize;
            if (sz == Vector2.Zero && !string.IsNullOrEmpty(text))
            {
                sz = MeasureText(GUIStyle.SmallFont ?? GUIStyle.Font, text, scale);
            }

            if (sz != Vector2.Zero)
            {
                Rectangle pill = new Rectangle(
                    (int)MathF.Round(center.X - sz.X * 0.5f - 4f),
                    (int)MathF.Round(center.Y - sz.Y * 0.5f - 1f),
                    (int)MathF.Round(sz.X + 8f),
                    (int)MathF.Round(sz.Y + 2f));
                GUI.DrawRectangle(sb, pill, InlinePillBg, isFilled: true);
            }
            DrawCrispCenteredText(sb, text, center, color, scale, shadow: true);
        }

        private static Vector2 MeasureText(GUIFont? refFont, string text, float scale)
        {
            if (string.IsNullOrEmpty(text) || refFont == null) return Vector2.Zero;
            return refFont.MeasureString(text) * scale;
        }

        private static float ComputeFittedScale(GUIFont? refFont, string text, float maxWidth, float desiredScale, float minScale)
        {
            if (string.IsNullOrEmpty(text) || maxWidth <= 8f || refFont == null) return desiredScale;

            float widthAtDesired = refFont.MeasureString(text).X * desiredScale;
            if (widthAtDesired <= maxWidth || widthAtDesired <= 1f) return desiredScale;

            float safeMin = MathF.Min(minScale, desiredScale);
            return Math.Clamp(desiredScale * (maxWidth / widthAtDesired), safeMin, desiredScale);
        }

        private static float ComputeFittedScaleBox(GUIFont? refFont, string text, float maxWidth, float maxHeight, float desiredScale, float minScale)
        {
            if (string.IsNullOrEmpty(text) || maxWidth <= 8f || maxHeight <= 8f || refFont == null) return desiredScale;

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

            float safeMin = MathF.Min(minScale, desiredScale);
            return Math.Clamp(scale, safeMin, desiredScale);
        }

        private void EnsureLayout(Rectangle canvas)
        {
            float scale = Scale;
            if (canvas == Rectangle.Empty ||
                (canvas == _lastCanvasRect && MathF.Abs(_lastLayoutScale - scale) < 0.0001f))
            {
                return;
            }

            _lastCanvasRect = canvas;
            _lastLayoutScale = scale;

            int padX = Si(6);
            int padY = Si(4);
            _consoleRect = new Rectangle(
                canvas.X + padX,
                canvas.Y + padY,
                Math.Max(120, canvas.Width - padX * 2),
                Math.Max(100, canvas.Height - padY * 2));

            int divH = 2;
            int sideGap = Si(14);

            // 1. Coluna direita paisagem padronizada: PowerButton no topo superior direito + SwitchVertical RECOMB. H2 abaixo.
            int lockW = VanillaUiTheme.PowerModuleWidth(Scale);
            int lockH = VanillaUiTheme.PowerModuleHeight(Scale);
            _lockBtn = new Rectangle(canvas.Right - padX - lockW, canvas.Y + Si(6), lockW, lockH);

            int rightDivY = _lockBtn.Bottom + Si(6);
            _bottomDividerRect = new Rectangle(_lockBtn.Left + Si(2), rightDivY, Math.Max(16, _lockBtn.Width - Si(4)), divH);

            int recombTop = _bottomDividerRect.Bottom + Si(4);
            int recombH = Math.Max(Si(34), (canvas.Bottom - Si(4)) - recombTop);
            _recombBtn = new Rectangle(_lockBtn.Left, recombTop, _lockBtn.Width, recombH);
            _recombSwitchRect = _recombBtn;
            _recombTextRect = _recombBtn;

            // 2. Área principal esquerda (largura útil ao lado da divisória vertical).
            int leftX = canvas.X + padX;
            int leftW = Math.Max(Si(130), _lockBtn.Left - sideGap - leftX);

            // 2a. Faixa de telemetria no topo da coluna esquerda: O2 e H2 LADO A LADO.
            _inlineBarLabels = canvas.Height < Si(115);
            int barH = VanillaUiTheme.DeviceProgressBarHeight(Scale);
            int cursorOverhang = VanillaUiTheme.DeviceProgressBarCursorOverhang(barH);
            int lblH = _inlineBarLabels ? 0 : Math.Max(11, Si(12));
            int lblBarGap = cursorOverhang + Math.Max(2, Si(2));
            int telTop = canvas.Y + Si(3);
            int telH = barH + (_inlineBarLabels ? 0 : (lblH + lblBarGap)) + cursorOverhang + Si(2);

            int colGap = Math.Max(6, Si(8));
            int colW = Math.Max(Si(54), (leftW - colGap) / 2);
            int col1X = leftX;
            int col2X = leftX + leftW - colW;

            if (_inlineBarLabels)
            {
                _o2LabelRect = Rectangle.Empty;
                _h2LabelRect = Rectangle.Empty;
                _o2BarRect = new Rectangle(col1X, telTop, colW, barH);
                _h2BarRect = new Rectangle(col2X, telTop, colW, barH);
            }
            else
            {
                _o2LabelRect = new Rectangle(col1X, telTop, colW, lblH);
                _o2BarRect = new Rectangle(col1X, _o2LabelRect.Bottom + lblBarGap, colW, barH);
                _h2LabelRect = new Rectangle(col2X, telTop, colW, lblH);
                _h2BarRect = new Rectangle(col2X, _h2LabelRect.Bottom + lblBarGap, colW, barH);
            }

            _topDividerRect = new Rectangle(leftX + 2, telTop + telH + Si(2), Math.Max(20, leftW - 4), divH);

            // 2b. Seção inferior ampliada na coluna esquerda: dials grandes, rótulos sempre visíveis, dutos em T limpos e LCDs escuros.
            int manTop = _topDividerRect.Bottom + Si(4);
            int manBottom = Math.Max(manTop + Si(64), canvas.Bottom - Si(4));
            int manH = Math.Max(Si(64), manBottom - manTop);
            _manifoldRect = new Rectangle(leftX, manTop, leftW, manH);

            float topLabelReserve = Math.Max(13f, S(15f));
            float readoutH = Math.Clamp(S(19f), 16f, Math.Min(24f, manH * 0.24f));
            float readoutGap = Math.Max(4f, S(5f));
            float botReserve = readoutH + readoutGap + Math.Max(2f, S(3f));

            float maxRByH = Math.Max(S(15f), (manH - topLabelReserve - botReserve - S(3f)) / (DialBezelFactor * 2f));
            float maxRByW = _manifoldRect.Width * 0.165f;
            _dialRadius = Math.Clamp(Math.Min(maxRByH, maxRByW), S(15f), S(36f));
            _dialOuterRadius = _dialRadius * DialBezelFactor;

            float usableTop = _manifoldRect.Y + topLabelReserve;
            float usableBot = _manifoldRect.Bottom - botReserve;
            float dialY = (usableTop + usableBot) * 0.5f;

            float leftDialX = _manifoldRect.X + _manifoldRect.Width * 0.23f;
            float rightDialX = _manifoldRect.X + _manifoldRect.Width * 0.77f;
            _dialCenters[0] = new Vector2(leftDialX, dialY);
            _dialCenters[1] = new Vector2(rightDialX, dialY);
            _junctionCenter = new Vector2(_manifoldRect.Center.X, dialY);

            float maxReadoutW = MathF.Max(S(44f), _manifoldRect.Width * 0.36f);
            int readoutW = (int)MathF.Round(Math.Clamp(_dialOuterRadius * 2.10f, MathF.Min(S(52f), maxReadoutW), maxReadoutW));
            int readoutHi = (int)MathF.Round(readoutH);
            int maxReadoutY = _manifoldRect.Bottom - readoutHi - Math.Max(2, Si(2));
            int readoutY = Math.Min(maxReadoutY, (int)MathF.Round(dialY + _dialOuterRadius + readoutGap));
            _dialReadoutRects[0] = new Rectangle((int)MathF.Round(leftDialX - readoutW * 0.5f), readoutY, readoutW, readoutHi);
            _dialReadoutRects[1] = new Rectangle((int)MathF.Round(rightDialX - readoutW * 0.5f), readoutY, readoutW, readoutHi);

            InvalidateTextScaleCaches();
            RefreshDynamicTextScales();
        }
    }
}
#endif
