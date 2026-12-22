#if CLIENT
using System;
using Barotrauma;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using RepairTasksEvolved.Client.UI;

namespace RepairTasksEvolved.Client.Minigames.Implementations.NavigationTerminal
{
    public sealed partial class NavAlignCoordinatesMinigame
    {
        public override void Draw(SpriteBatch sb, Rectangle canvasRect, Vector2 mousePos)
        {
            EnsureRenderTextures();
            Layout layout = ComputeLayout(canvasRect);
            _lastChartInner = layout.ChartInner;
            Color vanillaText = GetVanillaTextColor();

            Vector2 jitter = GetJitter(_visualState == PendingVisualState.FailureFlash ? 1.2f : 0.35f);
            if (_visualState == PendingVisualState.FailureFlash)
            {
                jitter += new Vector2(MathF.Sin(_animTime * 90f) * S(2.0f), MathF.Cos(_animTime * 78f) * S(1.6f));
            }

            DrawSonarViewport(sb, layout, mousePos, jitter, vanillaText);

            DrawBeaconCard(
                sb,
                cardRect: layout.B1Card,
                scopeRect: layout.B1Scope,
                minusBtn: layout.B1Minus,
                plusBtn: layout.B1Plus,
                beaconIndex: 1,
                label: "B1",
                echoTimeMs: _echoTime1Ms,
                selectedMeters: _selectedR1Meters,
                displayMeters: _displayR1Meters,
                accentColor: Beacon1Color,
                aligned: IsR1Aligned,
                pingNorm: _pingPhase1 / PingCycleSeconds,
                pingFlash: _ringFlash1,
                mousePos: mousePos,
                vanillaText: vanillaText);

            DrawBeaconCard(
                sb,
                cardRect: layout.B2Card,
                scopeRect: layout.B2Scope,
                minusBtn: layout.B2Minus,
                plusBtn: layout.B2Plus,
                beaconIndex: 2,
                label: "B2",
                echoTimeMs: _echoTime2Ms,
                selectedMeters: _selectedR2Meters,
                displayMeters: _displayR2Meters,
                accentColor: Beacon2Color,
                aligned: IsR2Aligned,
                pingNorm: _pingPhase2 / PingCycleSeconds,
                pingFlash: _ringFlash2,
                mousePos: mousePos,
                vanillaText: vanillaText);

            DrawConfirmButton(sb, layout, mousePos, vanillaText);

            CableRenderHelpers.DrawSparks(sb, _sparks, Scale);
        }

        private void DrawSonarViewport(SpriteBatch sb, Layout layout, Vector2 mousePos, Vector2 jitter, Color vanillaText)
        {
            Rectangle outer = layout.GridRect;
            Rectangle inner = layout.ChartInner;

            bool isFailure = _visualState == PendingVisualState.FailureFlash;
            Color bezelBorder = isFailure ? CriticalRed : BorderNeutral;
            DrawPanelFrame(sb, outer, AbyssBg, bezelBorder, drawAccentBorder: isFailure);

            if (inner.Width <= 4 || inner.Height <= 4) return;

            GraphicsDevice gd = sb.GraphicsDevice;
            Rectangle prevScissor = gd.ScissorRectangle;
            RasterizerState prevRasterizer = gd.RasterizerState;
            BlendState prevBlend = gd.BlendState;
            DepthStencilState prevDepth = gd.DepthStencilState;
            SamplerState? prevSampler = gd.SamplerStates[0];
            Rectangle viewportBounds = gd.Viewport.Bounds;

            Rectangle clipped = Rectangle.Intersect(inner, viewportBounds);
            if (prevScissor.Width > 0 && prevScissor.Height > 0)
            {
                Rectangle withPrev = Rectangle.Intersect(prevScissor, clipped);
                if (withPrev.Width > 0 && withPrev.Height > 0)
                {
                    clipped = withPrev;
                }
            }

            bool useScissor = clipped.Width > 0 && clipped.Height > 0;
            if (useScissor)
            {
                sb.End();
                gd.ScissorRectangle = clipped;
                sb.Begin(
                    SpriteSortMode.Deferred,
                    blendState: prevBlend,
                    samplerState: GUI.SamplerState,
                    depthStencilState: prevDepth,
                    rasterizerState: GameMain.ScissorTestEnable);
            }

            try
            {
                DrawSonarInterior(sb, inner, mousePos, jitter, vanillaText);

                // Coordenadas táticas discretas integradas no canto inferior esquerdo do próprio visor sonar.
                string hudCoord = _hasFixCache
                    ? $"X:{(int)MathF.Round(_currentFixCacheMeters.X):000}M  Y:{(int)MathF.Round(_currentFixCacheMeters.Y):000}M"
                    : "NO FIX";
                Color hudCol = _hasFixCache
                    ? (AreBothAligned ? VanillaUiTheme.NominalGreen : VanillaUiTheme.TextNormal * 0.85f)
                    : VanillaUiTheme.AmberAlert * 0.85f;
                Vector2 coordSz = VanillaUiTheme.MeasureText(hudCoord, UiFontRole.Caption, Scale, inner.Width * 0.7f);
                VanillaUiTheme.DrawLeftText(sb, hudCoord, new Vector2(inner.X + Si(5), inner.Bottom - coordSz.Y - Si(4)), hudCol, UiFontRole.Caption, Scale, inner.Width * 0.7f, shadow: true);
            }
            finally
            {
                if (useScissor)
                {
                    sb.End();
                    gd.ScissorRectangle = prevScissor;
                    sb.Begin(
                        SpriteSortMode.Deferred,
                        blendState: prevBlend,
                        samplerState: prevSampler ?? GUI.SamplerState,
                        depthStencilState: prevDepth,
                        rasterizerState: prevRasterizer);
                }
            }
        }

        private void DrawSonarInterior(SpriteBatch sb, Rectangle inner, Vector2 mousePos, Vector2 jitter, Color vanillaText)
        {
            Vector2 center = inner.Center.ToVector2() + jitter * 0.2f;
            float side = MathF.Min(inner.Width, inner.Height);
            float pxPerMeter = side / GridMaxMeters;

            if (_sonarBgTex != null)
            {
                sb.Draw(_sonarBgTex, inner, Color.White);
            }
            else
            {
                DrawSolidRect(sb, inner, AbyssBg);
            }

            DrawCircleArc(sb, center, 150f * pxPerMeter, 0f, MathHelper.TwoPi, Premul(GridMinorColor, 0.55f), 1f, 56);
            DrawCircleArc(sb, center, 300f * pxPerMeter, 0f, MathHelper.TwoPi, Premul(GridMinorColor, 0.40f), 1f, 64);

            // Grade quadrada isotrópica preenchendo toda a área retangular do visor sonar.
            float stepPx = 150f * pxPerMeter;
            for (int k = -3; k <= 3; k++)
            {
                float gx = inner.Center.X + k * stepPx;
                if (gx > inner.X + 2f && gx < inner.Right - 2f)
                {
                    DrawLineAA(sb, new Vector2(gx, inner.Y), new Vector2(gx, inner.Bottom), Premul(GridLineColor, k == 0 ? 0.45f : 0.28f), 1f);
                }

                float gy = inner.Center.Y + k * stepPx;
                if (gy > inner.Y + 2f && gy < inner.Bottom - 2f)
                {
                    DrawLineAA(sb, new Vector2(inner.X, gy), new Vector2(inner.Right, gy), Premul(GridLineColor, k == 0 ? 0.45f : 0.28f), 1f);
                }
            }

            if (_sweepFanTex != null)
            {
                float sweepSpan = MathF.Max(inner.Width, inner.Height) * 1.48f;
                float sweepScale = sweepSpan / _sweepFanTex.Width;
                sb.Draw(
                    _sweepFanTex,
                    center,
                    null,
                    Premul(new Color(110, 145, 148, 255), 0.20f),
                    _sweepAngle,
                    new Vector2(_sweepFanTex.Width * 0.5f, _sweepFanTex.Height * 0.5f),
                    sweepScale,
                    SpriteEffects.None,
                    0f);
            }

            Vector2 b1Screen = MetersToGridScreen(_beacon1Meters, inner) + jitter;
            Vector2 b2Screen = MetersToGridScreen(_beacon2Meters, inner) + jitter;

            DrawPingWave(sb, b1Screen, (_pingPhase1 / PingCycleSeconds) * 660f * pxPerMeter, _pingPhase1 / PingCycleSeconds, Beacon1Color);
            DrawPingWave(sb, b2Screen, (_pingPhase2 / PingCycleSeconds) * 660f * pxPerMeter, _pingPhase2 / PingCycleSeconds, Beacon2Color);

            if (_clickRipple.Active)
            {
                float t = _clickRipple.Timer / 0.75f;
                Vector2 cp = MetersToGridScreen(_clickRipple.Meters, inner) + jitter;
                float cr = S(4f) + t * S(24f);
                DrawCircleArc(sb, cp, cr, 0f, MathHelper.TwoPi, Premul(vanillaText, (1f - t) * 0.35f), Math.Max(1f, S(1.0f)), 32);
            }

            float r1Px = _displayR1Meters * pxPerMeter;
            float r2Px = _displayR2Meters * pxPerMeter;

            if (_hasFixCache)
            {
                Vector2 fixScreen = MetersToGridScreen(_currentFixCacheMeters, inner) + jitter;
                DrawDashedLineAA(sb, b1Screen, fixScreen, Premul(Beacon1Color, 0.35f), S(4f), S(3f), 1f);
                DrawDashedLineAA(sb, b2Screen, fixScreen, Premul(Beacon2Color, 0.35f), S(4f), S(3f), 1f);

                if (_hasSecondaryCache)
                {
                    Vector2 ghostScreen = MetersToGridScreen(_secondaryFixCacheMeters, inner) + jitter;
                    if (inner.Contains(ghostScreen))
                    {
                        float g = S(3.5f);
                        Color gc = Premul(vanillaText, 0.28f);
                        DrawLineAA(sb, ghostScreen + new Vector2(-g, -g), ghostScreen + new Vector2(g, g), gc, 1f);
                        DrawLineAA(sb, ghostScreen + new Vector2(-g, g), ghostScreen + new Vector2(g, -g), gc, 1f);
                    }
                }
            }
            else
            {
                DrawNoIntersectionIndicator(sb, b1Screen, r1Px, b2Screen, r2Px);
            }

            DrawTunedRangeRing(
                sb, b1Screen, r1Px, _displayR1Meters,
                Beacon1Color,
                aligned: IsR1Aligned,
                focused: _hoveredBeacon == 1 || _draggingBeacon == 1 || _draggingScope == 1,
                pingFlash: _ringFlash1,
                mousePos: mousePos,
                chartInner: inner,
                vanillaText: vanillaText);

            DrawTunedRangeRing(
                sb, b2Screen, r2Px, _displayR2Meters,
                Beacon2Color,
                aligned: IsR2Aligned,
                focused: _hoveredBeacon == 2 || _draggingBeacon == 2 || _draggingScope == 2,
                pingFlash: _ringFlash2,
                mousePos: mousePos,
                chartInner: inner,
                vanillaText: vanillaText);

            if (_hasFixCache)
            {
                Vector2 fixScreen = MetersToGridScreen(_currentFixCacheMeters, inner) + jitter;
                DrawFixReticle(sb, fixScreen, AreBothAligned, mousePos);
            }

            DrawBeaconGlyph(sb, b1Screen, "B1", Beacon1Color, inner, IsR1Aligned, _activeBeacon == 1);
            DrawBeaconGlyph(sb, b2Screen, "B2", Beacon2Color, inner, IsR2Aligned, _activeBeacon == 2);

            if (_visualState != PendingVisualState.None)
            {
                DrawOutcomeShockwave(sb, inner, jitter);
            }

            // Ícone oficial de beacon (GUIStyle.BeaconIcon -> UIPositionIndicators.png) exibido após a triangulação.
            if (_hasFixCache && AreBothAligned)
            {
                Vector2 fixScreen = MetersToGridScreen(_currentFixCacheMeters, inner) + jitter;
                DrawTriangulationMarker(sb, fixScreen, S(26f), Color.White);
            }
        }

        private void DrawTunedRangeRing(
            SpriteBatch sb,
            Vector2 beaconPos,
            float radiusPx,
            float meters,
            Color baseColor,
            bool aligned,
            bool focused,
            float pingFlash,
            Vector2 mousePos,
            Rectangle chartInner,
            Color vanillaText)
        {
            Color drawCol = aligned ? Color.Lerp(baseColor, NominalGreen, 0.40f) : baseColor;
            int segments = Math.Clamp((int)(radiusPx * 1.1f), 32, 64);

            float glowAlpha = (focused ? 0.16f : 0.07f) + pingFlash * 0.15f + (aligned ? 0.05f : 0f);
            DrawCircleArc(sb, beaconPos, radiusPx, 0f, MathHelper.TwoPi, Premul(drawCol, glowAlpha), S(focused ? 4.0f : 2.6f), segments);

            float strokeW = Math.Max(1.0f, S(focused ? 1.9f : (aligned ? 1.6f : 1.3f)));
            float coreAlpha = (focused ? 0.94f : 0.76f) + pingFlash * 0.18f;
            DrawCircleArc(sb, beaconPos, radiusPx, 0f, MathHelper.TwoPi, Premul(drawCol, Math.Min(1f, coreAlpha)), strokeW, segments);

            if (focused)
            {
                Vector2 delta = (chartInner.Contains(mousePos) && _draggingScope == 0)
                    ? (mousePos - beaconPos)
                    : (chartInner.Center.ToVector2() - beaconPos);
                Vector2 dir = delta.LengthSquared() > 1f
                    ? delta / delta.Length()
                    : new Vector2(0.7071f, -0.7071f);

                Vector2 rimPt = beaconPos + dir * radiusPx;
                DrawDashedLineAA(sb, beaconPos, rimPt, Premul(drawCol, 0.40f), S(3.5f), S(3f), Math.Max(0.9f, S(1f)));
                DrawDiamond(sb, rimPt, S(3.8f), Premul(drawCol, 0.92f), Premul(AbyssBg, 0.95f), Math.Max(1f, S(1.1f)));

                Vector2 tagPos = Vector2.Lerp(beaconPos, rimPt, 0.58f) + new Vector2(-S(14), -S(10));
                tagPos.X = Math.Clamp(tagPos.X, chartInner.X + S(4), chartInner.Right - S(34));
                tagPos.Y = Math.Clamp(tagPos.Y, chartInner.Y + S(12), chartInner.Bottom - S(16));
                DrawSolidRect(sb, new Rectangle((int)MathF.Round(tagPos.X) - 2, (int)MathF.Round(tagPos.Y) - 1, Si(30), Si(11)), Premul(AbyssBg, 0.85f));
                DrawMicroLabel(sb, GetCachedMetersLabel(meters == _selectedR1Meters ? 1 : 2, meters), tagPos, vanillaText);
            }
        }

        private void DrawNoIntersectionIndicator(SpriteBatch sb, Vector2 b1, float r1, Vector2 b2, float r2)
        {
            Vector2 delta = b2 - b1;
            float d = delta.Length();
            if (d < 1f) return;

            Vector2 dir = delta / d;
            Vector2 edge1 = b1 + dir * r1;
            Vector2 edge2 = b2 - dir * r2;
            if (!_tooFarCache)
            {
                edge1 = b1 + dir * (r1 > r2 ? r1 : -r1);
                edge2 = b2 + dir * (r1 > r2 ? r2 : -r2);
            }

            float pulse = 0.45f + 0.45f * MathF.Sin(_animTime * 6f);
            Color warnCol = Premul(CriticalRed, pulse * (_noFixFlashTimer > 0f ? 1f : 0.65f));
            DrawDashedLineAA(sb, edge1, edge2, warnCol, S(3f), S(3f), Math.Max(1f, S(1.2f)));
        }

        private void DrawFixReticle(SpriteBatch sb, Vector2 fixPos, bool locked, Vector2 mousePos)
        {
            float pulse = 0.5f + 0.5f * MathF.Sin(_animTime * (locked ? 6.5f : 3.5f));
            Color col = locked ? Color.White : Beacon2Color;

            bool hovered = Vector2.Distance(mousePos, fixPos) <= MathHelper.Lerp(S(14f), S(22f), Context.EffectiveSkillFactor);

            DrawGlow(sb, fixPos, locked ? S(25f + pulse * 3f) : S(11f), col, locked ? 0.17f : 0.12f);

            float bracketR = MathHelper.Lerp(S(12f), S(18.5f), _lockAnim) + (hovered && locked ? S(1.5f) : 0f);
            float spin = locked ? _animTime * 0.5f : _animTime * 1.2f;

            for (int i = 0; i < 4; i++)
            {
                float start = spin + i * MathHelper.PiOver2 + 0.22f;
                DrawCircleArc(sb, fixPos, bracketR, start, 0.72f, Premul(col, locked ? 0.92f : 0.70f), Math.Max(1.1f, S(1.6f)), 10);
            }

            if (!locked)
            {
                DrawDiamond(sb, fixPos, S(3.2f), Premul(col, 0.88f), Premul(AbyssBg, 0.95f), 1f);
            }
        }

        private void DrawTriangulationMarker(SpriteBatch sb, Vector2 center, float targetSize, Color color)
        {
            EnsureVanillaBeaconSprite();
            if (IsSpriteValid(_vanillaBeaconSprite) && _vanillaBeaconSprite != null)
            {
                Rectangle src = (_vanillaBeaconTrimRect.Width > 0 && _vanillaBeaconTrimRect.Height > 0)
                    ? _vanillaBeaconTrimRect
                    : _vanillaBeaconSprite.SourceRect;
                float maxDim = MathF.Max(1f, MathF.Max(src.Width, src.Height));
                float drawScale = targetSize / maxDim;
                Vector2 origin = new Vector2(src.Width * 0.5f, src.Height * 0.5f);
                Vector2 snapped = new Vector2(MathF.Round(center.X), MathF.Round(center.Y));

                sb.Draw(
                    _vanillaBeaconSprite.Texture,
                    snapped + new Vector2(0f, Math.Max(1f, S(1f))),
                    src,
                    Premul(Color.Black, 0.72f),
                    0f,
                    origin,
                    drawScale,
                    SpriteEffects.None,
                    0f);

                sb.Draw(
                    _vanillaBeaconSprite.Texture,
                    snapped,
                    src,
                    color,
                    0f,
                    origin,
                    drawScale,
                    SpriteEffects.None,
                    0f);
                return;
            }

            // Fallback caso GUIStyle.BeaconIcon não esteja disponível.
            DrawAntennaGlyph(sb, center, targetSize * 0.46f, color);
        }

        private void DrawAntennaGlyph(SpriteBatch sb, Vector2 center, float size, Color color)
        {
            float stroke = Math.Max(1.4f, S(1.8f));

            Vector2 baseLeft = center + new Vector2(-size * 0.55f, size * 0.85f);
            Vector2 baseRight = center + new Vector2(size * 0.35f, size * 0.85f);
            Vector2 mountTop = center + new Vector2(-size * 0.12f, size * 0.42f);
            DrawLineAA(sb, baseLeft, baseRight, color, stroke);
            DrawLineAA(sb, baseLeft + new Vector2(size * 0.16f, 0f), mountTop, color, stroke);
            DrawLineAA(sb, baseRight - new Vector2(size * 0.12f, 0f), mountTop, color, stroke);

            Vector2 dishCenter = center + new Vector2(size * 0.25f, -size * 0.25f);
            DrawCircleArc(sb, dishCenter, size * 0.72f, MathF.PI * 0.58f, MathF.PI * 0.84f, color, stroke * 1.25f, 18);

            Vector2 feedRoot = dishCenter + new Vector2(-size * 0.24f, size * 0.24f);
            Vector2 feedTip = dishCenter + new Vector2(size * 0.16f, -size * 0.16f);
            DrawLineAA(sb, feedRoot, feedTip, color, stroke);
            DrawFilledCircleAA(sb, feedTip, Math.Max(1.8f, S(2.1f)), color);

            Vector2 waveOrigin = center + new Vector2(size * 0.05f, -size * 0.05f);
            DrawCircleArc(sb, waveOrigin, size * 0.52f, -1.15f, 0.95f, color, stroke * 0.9f, 12);
            DrawCircleArc(sb, waveOrigin, size * 0.82f, -1.15f, 0.95f, Premul(color, 0.85f), stroke * 0.85f, 14);
            DrawCircleArc(sb, waveOrigin, size * 1.10f, -1.15f, 0.95f, Premul(color, 0.70f), stroke * 0.8f, 16);
        }

        private void DrawBeaconGlyph(SpriteBatch sb, Vector2 pos, string name, Color accent, Rectangle inner, bool aligned, bool isActive)
        {
            float pulse = 0.5f + 0.5f * MathF.Sin(_animTime * 5f + (name == "B2" ? 1.5f : 0f));
            Color glyphColor = aligned ? Color.Lerp(accent, NominalGreen, 0.45f) : accent;

            DrawGlow(sb, pos, S(isActive ? 11f : 8f), glyphColor, isActive ? 0.22f : 0.12f);
            DrawCircleArc(sb, pos, S(6.0f + pulse * 1.0f), 0f, MathHelper.TwoPi, Premul(glyphColor, aligned ? 0.55f : 0.42f), 1f, 20);
            DrawDiamond(sb, pos, S(4.0f), Premul(glyphColor, 0.96f), new Color(12, 16, 18, 255), Math.Max(1f, S(1.1f)));

            Vector2 labelOffset = new Vector2(S(6f), -S(7f));
            if (pos.X + S(22f) > inner.Right) labelOffset.X = -S(18f);
            if (pos.Y - S(12f) < inner.Y) labelOffset.Y = S(4f);
            if (pos.Y + S(12f) > inner.Bottom) labelOffset.Y = -S(12f);

            DrawMicroLabel(sb, name, pos + labelOffset, glyphColor);
        }

        private void DrawPingWave(SpriteBatch sb, Vector2 origin, float radiusPx, float normalizedLife, Color color)
        {
            if (radiusPx < 2f) return;
            float fade = MathF.Pow(1f - normalizedLife, 1.85f);
            if (fade <= 0.02f) return;

            int segs = Math.Clamp((int)(radiusPx * 1.2f), 28, 76);
            DrawCircleArc(sb, origin, radiusPx, 0f, MathHelper.TwoPi, Premul(color, fade * 0.24f), Math.Max(0.9f, S(1.1f)), segs);
        }

        private void DrawOutcomeShockwave(SpriteBatch sb, Rectangle inner, Vector2 jitter)
        {
            bool ok = _visualState == PendingVisualState.SuccessFlash;
            float total = ok ? 0.50f : 0.42f;
            float p = 1f - Math.Clamp(_visualStateTimer / total, 0f, 1f);
            Color col = ok ? Color.White : CriticalRed;

            Vector2 origin = MetersToGridScreen(_outcomeCenterMeters, inner) + jitter;
            float waveR = S(6f) + p * inner.Width * 0.80f;
            DrawCircleArc(sb, origin, waveR, 0f, MathHelper.TwoPi, Premul(col, (1f - p) * 0.75f), Math.Max(1.5f, S(2.6f * (1f - p * 0.5f))), 64);
            DrawSolidRect(sb, inner, Premul(col, (1f - p) * (ok ? 0.08f : 0.16f)));
        }

        private void DrawBeaconCard(
            SpriteBatch sb,
            Rectangle cardRect,
            Rectangle scopeRect,
            Rectangle minusBtn,
            Rectangle plusBtn,
            int beaconIndex,
            string label,
            int echoTimeMs,
            float selectedMeters,
            float displayMeters,
            Color accentColor,
            bool aligned,
            float pingNorm,
            float pingFlash,
            Vector2 mousePos,
            Color vanillaText)
        {
            bool active = _activeBeacon == beaconIndex || _hoveredBeacon == beaconIndex || _draggingBeacon == beaconIndex || _draggingScope == beaconIndex;
            Color border = active ? Premul(accentColor, 0.78f) : BorderNeutral;
            DrawPanelFrame(sb, cardRect, CardBg, border, drawAccentBorder: active);

            float headerCenterY = cardRect.Y + S(9.5f);

            // LED maior e aceso exclusivamente quando o beacon está calibrado corretamente.
            // Usa o sprite nativo IndicatorLightGreen em Color.White para não escurecer o brilho original do atlas.
            Vector2 ledPos = new Vector2(cardRect.X + S(11f), headerCenterY);
            float ledRadius = S(4.6f);
            int ledSize = Math.Max(10, (int)MathF.Round(ledRadius * 2.6f));
            var ledBox = new Rectangle(
                (int)MathF.Round(ledPos.X - ledSize * 0.5f),
                (int)MathF.Round(ledPos.Y - ledSize * 0.5f),
                ledSize,
                ledSize);
            GUIComponent.ComponentState ledState = aligned
                ? GUIComponent.ComponentState.Selected
                : GUIComponent.ComponentState.None;
            if (!MinigameRenderHelpers.DrawStyleSpriteFit(sb, "IndicatorLightGreen", ledBox, ledState, Color.White))
            {
                MinigameRenderHelpers.DrawStatusLed(sb, ledPos, ledRadius, aligned ? NominalGreen : accentColor, lit: aligned);
            }

            DrawCrispLeftCenteredY(sb, label, cardRect.X + S(20f), headerCenterY, accentColor, 0.62f * Scale);
            DrawCrispRightCenteredY(sb, GetCachedEchoLabel(beaconIndex, echoTimeMs), cardRect.Right - S(4.5f), headerCenterY, vanillaText, 0.54f * Scale);

            DrawEchoOscilloscope(sb, scopeRect, echoTimeMs, displayMeters, accentColor, aligned, pingNorm, pingFlash, mousePos);

            MinigameRenderHelpers.DrawIconButton(sb, minusBtn, "GUIMinusButton", mousePos, enabled: selectedMeters > MinRadiusMeters, fallbackSymbol: "-", scale: Scale);
            MinigameRenderHelpers.DrawIconButton(sb, plusBtn, "GUIPlusButton", mousePos, enabled: selectedMeters < MaxRadiusMeters, fallbackSymbol: "+", scale: Scale);

            Vector2 valCenter = new Vector2((minusBtn.Right + plusBtn.Left) * 0.5f, minusBtn.Center.Y);
            DrawCrispCenteredText(sb, GetCachedMetersLabel(beaconIndex, selectedMeters), valCenter, vanillaText, 0.64f * Scale);
        }

        private string GetCachedEchoLabel(int beaconIndex, int echoTimeMs)
        {
            if (beaconIndex == 1)
            {
                if (_cachedEchoMs1 != echoTimeMs)
                {
                    _cachedEchoMs1 = echoTimeMs;
                    _cachedEchoLabel1 = $"Δt:{echoTimeMs}ms";
                }
                return _cachedEchoLabel1;
            }

            if (_cachedEchoMs2 != echoTimeMs)
            {
                _cachedEchoMs2 = echoTimeMs;
                _cachedEchoLabel2 = $"Δt:{echoTimeMs}ms";
            }
            return _cachedEchoLabel2;
        }

        private string GetCachedMetersLabel(int beaconIndex, float meters)
        {
            int rounded = (int)MathF.Round(meters);
            if (beaconIndex == 1)
            {
                if (_cachedMetersInt1 != rounded)
                {
                    _cachedMetersInt1 = rounded;
                    _cachedMetersLabel1 = $"{rounded}m";
                }
                return _cachedMetersLabel1;
            }

            if (_cachedMetersInt2 != rounded)
            {
                _cachedMetersInt2 = rounded;
                _cachedMetersLabel2 = $"{rounded}m";
            }
            return _cachedMetersLabel2;
        }

        private void DrawEchoOscilloscope(
            SpriteBatch sb,
            Rectangle scopeRect,
            int echoTimeMs,
            float displayMeters,
            Color baseColor,
            bool aligned,
            float pingNorm,
            float pingFlash,
            Vector2 mousePos)
        {
            bool scopeHover = scopeRect.Contains(mousePos);
            float gateMs = (2f * displayMeters / SoundSpeedMs) * 1000f;
            float gateErrNorm = Math.Clamp(MathF.Abs(gateMs - echoTimeMs) / 140f, 0f, 1f);
            Color activeCol = aligned
                ? Color.Lerp(baseColor, NominalGreen, 0.52f)
                : Color.Lerp(baseColor, NominalGreen, (1f - gateErrNorm) * 0.14f);

            MinigameRenderHelpers.DrawPanelBox(sb, scopeRect, ScopeBg, BorderNeutral, 1);

            if (scopeRect.Width <= 8 || scopeRect.Height <= 8) return;

            Rectangle innerScope = new Rectangle(
                scopeRect.X + 1,
                scopeRect.Y + 1,
                scopeRect.Width - 2,
                scopeRect.Height - 2);

            float padX = S(5f);
            float usableW = Math.Max(4f, scopeRect.Width - padX * 2f);
            float glowWidth = Math.Max(2.2f, S(2.9f));
            float baseLineY = scopeRect.Bottom - S(5.0f);
            float topClampY = scopeRect.Y + S(2.2f) + glowWidth * 0.5f;
            float botClampY = scopeRect.Bottom - S(2.0f);
            float maxAmp = Math.Max(S(6f), baseLineY - topClampY - S(1.2f));

            // 1. Scanlines CRT sutis e vinheta interna nas bordas superior/inferior.
            int scanStep = Math.Max(2, Si(2));
            for (int sy = innerScope.Y + 1; sy < innerScope.Bottom; sy += scanStep)
            {
                DrawSolidRect(sb, new Rectangle(innerScope.X, sy, innerScope.Width, 1), Premul(Color.Black, 0.12f));
            }
            int vigH = Math.Max(2, Math.Min(Si(4), innerScope.Height / 4));
            DrawSolidRect(sb, new Rectangle(innerScope.X, innerScope.Y, innerScope.Width, vigH), Premul(Color.Black, 0.18f));
            DrawSolidRect(sb, new Rectangle(innerScope.X, innerScope.Bottom - vigH, innerScope.Width, vigH), Premul(Color.Black, 0.18f));

            // 2. Grade horizontal (33% / 66%) e vertical (200/400/600ms + ticks em 100ms).
            float hGrid1 = baseLineY - maxAmp * 0.33f;
            float hGrid2 = baseLineY - maxAmp * 0.66f;
            DrawLineAA(sb, new Vector2(innerScope.X, hGrid1), new Vector2(innerScope.Right, hGrid1), Premul(GridLineColor, 0.08f), 1f);
            DrawLineAA(sb, new Vector2(innerScope.X, hGrid2), new Vector2(innerScope.Right, hGrid2), Premul(GridLineColor, 0.08f), 1f);

            for (int ms = 100; ms < 800; ms += 100)
            {
                float gx = scopeRect.X + padX + (ms / MaxEchoTimeMs) * usableW;
                if (ms % 200 == 0)
                {
                    DrawLineAA(sb, new Vector2(gx, innerScope.Y + 1), new Vector2(gx, innerScope.Bottom - 1), Premul(GridLineColor, 0.14f), 1f);
                }
                else
                {
                    DrawLineAA(sb, new Vector2(gx, baseLineY - S(2.2f)), new Vector2(gx, baseLineY + S(1.4f)), Premul(GridLineColor, 0.18f), 1f);
                }
            }

            // Linha de base discreta (sem camada colorida extra).
            DrawLineAA(sb, new Vector2(innerScope.X, baseLineY), new Vector2(innerScope.Right, baseLineY), Premul(GridLineColor, 0.28f), 1f);

            // 3. Feixe de varredura sincronizado com o ciclo de ping do beacon.
            float clampedPing = Math.Clamp(pingNorm, 0f, 1f);
            float sweepX = scopeRect.X + padX + clampedPing * usableW;
            const float trailFrac = 0.25f;
            const int trailSlices = 12;
            float trailPx = usableW * trailFrac;
            float sliceW = trailPx / trailSlices;

            for (int s = 0; s < trailSlices; s++)
            {
                float xRight = sweepX - s * sliceW;
                float xLeft = xRight - sliceW;
                int rx0 = Math.Max(innerScope.X, (int)MathF.Round(xLeft));
                int rx1 = Math.Min(innerScope.Right, (int)MathF.Round(xRight));
                if (rx1 <= rx0) continue;

                float tFade = 1f - (s + 0.5f) / trailSlices;
                float alpha = tFade * tFade * (0.14f + pingFlash * 0.06f);
                DrawSolidRect(sb, new Rectangle(rx0, innerScope.Y, rx1 - rx0, innerScope.Height), Premul(activeCol, alpha));
            }

            // Excitação quando a varredura cruza o eco real.
            float echoNorm = Math.Clamp(echoTimeMs / MaxEchoTimeMs, 0f, 1f);
            float sinceSweep = clampedPing - echoNorm;
            if (sinceSweep < 0f) sinceSweep += 1f;
            float echoExcite = MathF.Exp(-sinceSweep * 6.5f);

            float instability = Context.SubmarineInstability;
            float transientSpike = _visualState == PendingVisualState.FailureFlash
                ? 0.22f
                : (_noFixFlashTimer > 0f ? 0.12f * (_noFixFlashTimer / 0.55f) : 0f);
            float echoX = scopeRect.X + padX + echoNorm * usableW;
            float gateX = scopeRect.X + padX + Math.Clamp(gateMs / MaxEchoTimeMs, 0f, 1f) * usableW;

            // 4. Forma de onda independente da resolução amostral (baseada em tMs), com pulso TX, eco e reverberação.
            float echoBoost = 1f + echoExcite * 0.22f + (aligned ? 0.10f : 0f) + pingFlash * 0.08f;
            for (int i = 0; i < ScopeSampleCount; i++)
            {
                float u = i / (float)(ScopeSampleCount - 1);
                float tMs = u * MaxEchoTimeMs;
                float x = scopeRect.X + padX + u * usableW;

                float txEnv = MathF.Exp(-(tMs * tMs) / 560f) * (0.86f + 0.14f * MathF.Cos(tMs * 0.26f));
                float dtEcho = tMs - echoTimeMs;
                float echoEnv = MathF.Exp(-(dtEcho * dtEcho) / 860f);
                float echoCarrier = 0.64f + 0.36f * MathF.Cos(dtEcho * 0.22f - _animTime * 9.5f);
                float reverbTail = dtEcho > 0f
                    ? MathF.Exp(-dtEcho / 60f) * 0.16f * (0.55f + 0.45f * MathF.Cos(dtEcho * 0.17f - _animTime * 5f))
                    : 0f;
                float noise = (MathF.Sin(tMs * 0.29f + _animTime * 21f) * 0.55f + MathF.Cos(tMs * 0.57f - _animTime * 16f) * 0.45f)
                    * (0.022f + instability * 0.080f + transientSpike);

                float echoComponent = echoEnv * echoCarrier * 0.78f * echoBoost;
                float amp = Math.Clamp(txEnv * 0.78f + echoComponent + reverbTail + noise, -0.06f, 1.0f);
                float y = Math.Clamp(baseLineY - amp * maxAmp, topClampY, botClampY);

                float behind = clampedPing - u;
                if (behind < 0f) behind += 1f;
                float sweepHere = behind <= trailFrac ? MathF.Pow(1f - behind / trailFrac, 1.8f) : 0f;

                _scopePoints[i] = new Vector2(x, y);
                _scopeEnergy[i] = Math.Clamp(amp * 0.68f + sweepHere * 0.48f + echoEnv * echoExcite * 0.38f, 0f, 1f);
            }

            // Camada A: preenchimento fosforescente translúcido sob a curva.
            int fillX0 = (int)MathF.Round(scopeRect.X + padX);
            int baseLineInt = (int)MathF.Round(baseLineY);
            for (int i = 0; i < ScopeSampleCount; i++)
            {
                int nextX = i == ScopeSampleCount - 1
                    ? (int)MathF.Round(scopeRect.Right - padX)
                    : (int)MathF.Round((_scopePoints[i].X + _scopePoints[i + 1].X) * 0.5f);
                int colW = nextX - fillX0;
                int topY = (int)MathF.Round(_scopePoints[i].Y);
                int colH = baseLineInt - topY;
                if (colW > 0 && colH > 0)
                {
                    float e = _scopeEnergy[i];
                    float fillAlpha = 0.04f + e * 0.16f + (aligned ? 0.04f : 0f);
                    DrawSolidRect(sb, new Rectangle(fillX0, topY, colW, colH), Premul(activeCol, fillAlpha));
                }
                fillX0 = nextX;
            }

            // Linha principal do feixe de varredura.
            if (sweepX >= innerScope.X && sweepX <= innerScope.Right)
            {
                DrawLineAA(
                    sb,
                    new Vector2(sweepX, innerScope.Y),
                    new Vector2(sweepX, innerScope.Bottom),
                    Premul(Color.Lerp(activeCol, Color.White, 0.35f), 0.34f + pingFlash * 0.16f),
                    1f);
            }

            // Camada B: halo difuso de fósforo atrás do traço.
            for (int i = 1; i < ScopeSampleCount; i++)
            {
                float e = 0.5f * (_scopeEnergy[i - 1] + _scopeEnergy[i]);
                float glowAlpha = 0.14f + e * 0.20f + (aligned ? 0.05f : 0f);
                DrawLineAA(sb, _scopePoints[i - 1], _scopePoints[i], Premul(activeCol, glowAlpha), glowWidth);
            }

            // Camada C: núcleo nítido do traço (clareia nos picos e sob a varredura).
            float coreWidth = Math.Max(1.0f, S(1.30f));
            for (int i = 1; i < ScopeSampleCount; i++)
            {
                float e = 0.5f * (_scopeEnergy[i - 1] + _scopeEnergy[i]);
                Color segCol = Color.Lerp(activeCol, Color.White, e * (aligned ? 0.40f : 0.36f));
                DrawLineAA(sb, _scopePoints[i - 1], _scopePoints[i], Premul(segCol, 0.88f + e * 0.12f), coreWidth);
            }

            // Bloom ressonante no pico de eco quando excitado pela varredura.
            if (echoExcite > 0.08f)
            {
                int echoIdx = Math.Clamp((int)MathF.Round(echoNorm * (ScopeSampleCount - 1)), 0, ScopeSampleCount - 1);
                DrawGlow(sb, _scopePoints[echoIdx], S(8.5f), activeCol, echoExcite * 0.26f);
            }

            // Ponto luminoso CRT seguindo o traço exatamente em sweepX.
            float fIdx = clampedPing * (ScopeSampleCount - 1);
            int idx0 = Math.Clamp((int)MathF.Floor(fIdx), 0, ScopeSampleCount - 2);
            Vector2 beamSpot = Vector2.Lerp(_scopePoints[idx0], _scopePoints[idx0 + 1], fIdx - idx0);
            DrawGlow(sb, beamSpot, S(7.0f + pingFlash * 2.0f), Color.Lerp(activeCol, Color.White, 0.45f), 0.28f + pingFlash * 0.14f);
            DrawFilledCircleAA(sb, beamSpot, Math.Max(1.1f, S(1.6f)), Premul(Color.Lerp(activeCol, Color.White, 0.72f), 0.92f));

            // 5. Faixa sutil de travamento quando alinhado (sem excesso de verde).
            float toleranceMs = (2f * RangeMatchToleranceMeters / SoundSpeedMs) * 1000f;
            float halfW = Math.Clamp((toleranceMs / MaxEchoTimeMs) * usableW, S(3.8f), S(6.5f));
            if (aligned)
            {
                float lockPulse = 0.10f + 0.05f * MathF.Sin(_animTime * 6.0f);
                int lx0 = Math.Max(innerScope.X, (int)MathF.Round(echoX - halfW));
                int lx1 = Math.Min(innerScope.Right, (int)MathF.Round(echoX + halfW));
                if (lx1 > lx0)
                {
                    DrawSolidRect(sb, new Rectangle(lx0, innerScope.Y, lx1 - lx0, innerScope.Height), Premul(NominalGreen, lockPulse));
                }
            }

            // 6. Colchetes da janela de eco (gate) proporcionais à tolerância física.
            Color gateCol = aligned ? Color.Lerp(baseColor, NominalGreen, 0.72f) : (scopeHover ? Color.White : baseColor);
            float gTop = scopeRect.Y + S(2);
            float gBot = scopeRect.Bottom - S(2);
            float cap = S(2.2f);
            float gw = Math.Max(1f, S(1.2f));

            DrawLineAA(sb, new Vector2(gateX, gTop), new Vector2(gateX, gBot), Premul(gateCol, aligned ? 0.85f : 0.72f), 1f);
            DrawLineAA(sb, new Vector2(gateX - halfW, gTop), new Vector2(gateX - halfW + cap, gTop), gateCol, gw);
            DrawLineAA(sb, new Vector2(gateX - halfW, gTop), new Vector2(gateX - halfW, gBot), gateCol, gw);
            DrawLineAA(sb, new Vector2(gateX - halfW, gBot), new Vector2(gateX - halfW + cap, gBot), gateCol, gw);

            DrawLineAA(sb, new Vector2(gateX + halfW, gTop), new Vector2(gateX + halfW - cap, gTop), gateCol, gw);
            DrawLineAA(sb, new Vector2(gateX + halfW, gTop), new Vector2(gateX + halfW, gBot), gateCol, gw);
            DrawLineAA(sb, new Vector2(gateX + halfW, gBot), new Vector2(gateX + halfW - cap, gBot), gateCol, gw);
        }

        private void DrawConfirmButton(SpriteBatch sb, Layout layout, Vector2 mousePos, Color vanillaText)
        {
            bool ready = AreBothAligned && _hasFixCache;
            MinigameRenderHelpers.DrawPowerButtonModule(
                sb,
                layout.ConfirmBtn,
                _txtLockFix,
                mousePos,
                Scale,
                indicatorLit: ready,
                out _,
                indicatorStyleName: "IndicatorLightGreen",
                enabled: _visualState == PendingVisualState.None,
                alignRight: false,
                autoFitWidth: true);
        }

        private void DrawMicroLabel(SpriteBatch sb, string text, Vector2 topLeft, Color color)
        {
            if (string.IsNullOrEmpty(text)) return;

            GUIFont? refFont = GUIStyle.SmallFont ?? GUIStyle.Font;
            if (refFont == null) return;

            float desiredH = CompactOverlayFrame.GetCachedFontLineHeight(refFont) * (0.50f * Scale);
            GUIFont? font = MinigameRenderHelpers.SelectCrispFont(desiredH, out float drawScale);
            if (font == null) return;

            Vector2 pos = new Vector2(MathF.Round(topLeft.X), MathF.Round(topLeft.Y));
            font.DrawString(sb, text, pos + new Vector2(1f, 1f), Premul(Color.Black, 0.72f), 0f, Vector2.Zero, drawScale, SpriteEffects.None, 0f);
            font.DrawString(sb, text, pos, color, 0f, Vector2.Zero, drawScale, SpriteEffects.None, 0f);
        }

        private void DrawCrispLeftCenteredY(SpriteBatch sb, string text, float leftX, float centerY, Color color, float smallFontEquivalentScale)
        {
            if (string.IsNullOrEmpty(text)) return;

            GUIFont? refFont = GUIStyle.SmallFont ?? GUIStyle.Font;
            if (refFont == null) return;

            float desiredH = CompactOverlayFrame.GetCachedFontLineHeight(refFont) * smallFontEquivalentScale;
            GUIFont? font = MinigameRenderHelpers.SelectCrispFont(desiredH, out float drawScale);
            if (font == null) return;

            Vector2 size = font.MeasureString(text) * drawScale;
            Vector2 pos = new Vector2(MathF.Round(leftX), MathF.Round(centerY - size.Y * 0.5f));
            font.DrawString(sb, text, pos + new Vector2(1f, 1f), Premul(Color.Black, 0.78f), 0f, Vector2.Zero, drawScale, SpriteEffects.None, 0f);
            font.DrawString(sb, text, pos, color, 0f, Vector2.Zero, drawScale, SpriteEffects.None, 0f);
        }

        private void DrawCrispRightCenteredY(SpriteBatch sb, string text, float rightX, float centerY, Color color, float smallFontEquivalentScale)
        {
            if (string.IsNullOrEmpty(text)) return;

            GUIFont? refFont = GUIStyle.SmallFont ?? GUIStyle.Font;
            if (refFont == null) return;

            float desiredH = CompactOverlayFrame.GetCachedFontLineHeight(refFont) * smallFontEquivalentScale;
            GUIFont? font = MinigameRenderHelpers.SelectCrispFont(desiredH, out float drawScale);
            if (font == null) return;

            Vector2 size = font.MeasureString(text) * drawScale;
            Vector2 pos = new Vector2(MathF.Round(rightX - size.X), MathF.Round(centerY - size.Y * 0.5f));
            font.DrawString(sb, text, pos + new Vector2(1f, 1f), Premul(Color.Black, 0.78f), 0f, Vector2.Zero, drawScale, SpriteEffects.None, 0f);
            font.DrawString(sb, text, pos, color, 0f, Vector2.Zero, drawScale, SpriteEffects.None, 0f);
        }

        private static Color Premul(Color color, float alpha)
        {
            float a = Math.Clamp(alpha, 0f, 1f);
            return new Color(color.R, color.G, color.B) * a;
        }

        private static float Frac(float v) => v - MathF.Floor(v);

        private static void DrawPanelFrame(SpriteBatch sb, Rectangle rect, Color fill, Color border, bool drawAccentBorder)
        {
            MinigameRenderHelpers.DrawPanelBox(sb, rect, fill, border, 1);
            if (drawAccentBorder && rect.Width >= 2 && rect.Height >= 2)
            {
                DrawOutlineRect(sb, rect, border, 1);
            }
        }

        private static void DrawOutlineRect(SpriteBatch sb, Rectangle rect, Color color, int thickness)
        {
            if (_pixelTex == null || rect.Width <= 0 || rect.Height <= 0 || thickness <= 0) return;

            int t = Math.Min(thickness, Math.Min(rect.Width, rect.Height));
            sb.Draw(_pixelTex, new Rectangle(rect.X, rect.Y, rect.Width, t), color);
            sb.Draw(_pixelTex, new Rectangle(rect.X, rect.Bottom - t, rect.Width, t), color);
            sb.Draw(_pixelTex, new Rectangle(rect.X, rect.Y + t, t, Math.Max(0, rect.Height - t * 2)), color);
            sb.Draw(_pixelTex, new Rectangle(rect.Right - t, rect.Y + t, t, Math.Max(0, rect.Height - t * 2)), color);
        }

        private static void DrawSolidRect(SpriteBatch sb, Rectangle rect, Color color)
        {
            if (_pixelTex != null)
            {
                sb.Draw(_pixelTex, rect, color);
            }
        }

        private static void DrawLineAA(SpriteBatch sb, Vector2 start, Vector2 end, Color color, float thickness)
        {
            if (_pixelTex == null) return;
            Vector2 delta = end - start;
            float len = delta.Length();
            if (len < 0.05f) return;

            float angle = MathF.Atan2(delta.Y, delta.X);
            sb.Draw(_pixelTex, start, null, color, angle, new Vector2(0f, 0.5f), new Vector2(len + 0.5f, Math.Max(0.75f, thickness)), SpriteEffects.None, 0f);
        }

        private static void DrawDashedLineAA(SpriteBatch sb, Vector2 start, Vector2 end, Color color, float dashLen, float gapLen, float thickness)
        {
            Vector2 delta = end - start;
            float total = delta.Length();
            if (total < 0.5f) return;

            Vector2 dir = delta / total;
            float step = Math.Max(2f, dashLen + gapLen);
            for (float d = 0f; d < total; d += step)
            {
                float endD = Math.Min(total, d + dashLen);
                DrawLineAA(sb, start + dir * d, start + dir * endD, color, thickness);
            }
        }

        private static void DrawCircleArc(SpriteBatch sb, Vector2 center, float radius, float startAngle, float sweepAngle, Color color, float thickness, int segments)
        {
            if (_pixelTex == null || radius <= 0.5f || segments < 2) return;

            float step = sweepAngle / segments;
            Vector2 prev = center + new Vector2(MathF.Cos(startAngle) * radius, MathF.Sin(startAngle) * radius);
            for (int i = 1; i <= segments; i++)
            {
                float ang = startAngle + step * i;
                Vector2 next = center + new Vector2(MathF.Cos(ang) * radius, MathF.Sin(ang) * radius);
                DrawLineAA(sb, prev, next, color, thickness);
                prev = next;
            }
        }

        private static void DrawFilledCircleAA(SpriteBatch sb, Vector2 center, float radius, Color color)
        {
            if (_circleTex == null || radius <= 0.1f) return;
            float scale = (radius * 2f) / _circleTex.Width;
            sb.Draw(_circleTex, center, null, color, 0f, new Vector2(_circleTex.Width * 0.5f, _circleTex.Height * 0.5f), scale, SpriteEffects.None, 0f);
        }

        private static void DrawGlow(SpriteBatch sb, Vector2 center, float radius, Color color, float alpha)
        {
            if (_glowTex == null || radius <= 0.5f) return;
            float scale = (radius * 2f) / _glowTex.Width;
            sb.Draw(_glowTex, center, null, Premul(color, alpha), 0f, new Vector2(_glowTex.Width * 0.5f, _glowTex.Height * 0.5f), scale, SpriteEffects.None, 0f);
        }

        private static void DrawDiamond(SpriteBatch sb, Vector2 center, float radius, Color strokeColor, Color fillColor, float thickness)
        {
            if (_pixelTex != null)
            {
                float side = radius * MathF.Sqrt(2f);
                sb.Draw(_pixelTex, center, null, fillColor, MathHelper.PiOver4, new Vector2(0.5f, 0.5f), new Vector2(side, side), SpriteEffects.None, 0f);
            }

            Vector2 top = center + new Vector2(0f, -radius);
            Vector2 right = center + new Vector2(radius, 0f);
            Vector2 bottom = center + new Vector2(0f, radius);
            Vector2 left = center + new Vector2(-radius, 0f);

            DrawLineAA(sb, top, right, strokeColor, thickness);
            DrawLineAA(sb, right, bottom, strokeColor, thickness);
            DrawLineAA(sb, bottom, left, strokeColor, thickness);
            DrawLineAA(sb, left, top, strokeColor, thickness);
        }

        internal static void DisposeStaticTextures()
        {
            _sonarBgTex?.Dispose();
            _sweepFanTex?.Dispose();
            _pixelTex = null;
            _circleTex = null;
            _glowTex = null;
            _sonarBgTex = null;
            _sweepFanTex = null;
            _renderDevice = null;
            _vanillaBeaconSprite = null;
            _vanillaBeaconTrimRect = Rectangle.Empty;
            _vanillaBeaconLookupDone = false;
        }

        private static void EnsureRenderTextures()
        {
            GraphicsDevice? gd = GameMain.Instance?.GraphicsDevice;
            if (gd == null || gd.IsDisposed) return;

            if (_renderDevice != gd)
            {
                _sonarBgTex?.Dispose();
                _sweepFanTex?.Dispose();
                _sonarBgTex = null;
                _sweepFanTex = null;
                _renderDevice = gd;
            }

            _pixelTex = SharedTextureCache.GetPixelTexture();
            _circleTex = SharedTextureCache.GetCircleTexture(premultiplied: true);
            _glowTex = SharedTextureCache.GetGlowTexture();

            if (_sonarBgTex == null || _sonarBgTex.IsDisposed)
            {
                const int size = 256;
                _sonarBgTex = new Texture2D(gd, size, size);
                var data = new Color[size * size];
                float c = (size - 1) * 0.5f;

                for (int y = 0; y < size; y++)
                {
                    float scanline = (y % 3 == 0) ? 0.90f : 1.0f;
                    for (int x = 0; x < size; x++)
                    {
                        float nx = (x - c) / c;
                        float ny = (y - c) / c;
                        float radial = Math.Clamp(MathF.Sqrt(nx * nx + ny * ny), 0f, 1.414f);
                        float glow = MathF.Max(0f, 1f - radial * 0.85f);

                        float ridge = MathF.Sin(nx * 5.2f + MathF.Cos(ny * 3.8f) * 1.1f)
                                    + MathF.Cos(ny * 4.7f - nx * 2.1f) * 0.6f;
                        float contour = MathF.Abs(Frac(ridge * 0.85f) - 0.5f) < 0.032f ? 0.05f : 0f;
                        float vig = Math.Clamp(1.04f - radial * radial * 0.24f, 0.65f, 1f);

                        float r = (9f + glow * 7f + contour * 24f) * scanline * vig;
                        float g = (13f + glow * 11f + contour * 34f) * scanline * vig;
                        float b = (15f + glow * 12f + contour * 36f) * scanline * vig;

                        data[y * size + x] = new Color(
                            (byte)Math.Clamp((int)r, 0, 255),
                            (byte)Math.Clamp((int)g, 0, 255),
                            (byte)Math.Clamp((int)b, 0, 255),
                            (byte)255);
                    }
                }
                _sonarBgTex.SetData(data);
            }

            if (_sweepFanTex == null || _sweepFanTex.IsDisposed)
            {
                const int size = 192;
                const float sweepArc = 1.18f;
                _sweepFanTex = new Texture2D(gd, size, size);
                var data = new Color[size * size];
                float c = (size - 1) * 0.5f;
                float maxR = size * 0.5f - 2f;

                for (int y = 0; y < size; y++)
                {
                    for (int x = 0; x < size; x++)
                    {
                        float dx = x - c;
                        float dy = y - c;
                        float r = MathF.Sqrt(dx * dx + dy * dy);
                        if (r > maxR || r < 2f)
                        {
                            data[y * size + x] = Color.Transparent;
                            continue;
                        }

                        float theta = MathF.Atan2(dy, dx);
                        if (theta < 0f) theta += MathHelper.TwoPi;
                        float deltaBehind = theta == 0f ? 0f : (MathHelper.TwoPi - theta);
                        if (deltaBehind > sweepArc)
                        {
                            data[y * size + x] = Color.Transparent;
                            continue;
                        }

                        float trail = MathF.Pow(1f - deltaBehind / sweepArc, 2.3f);
                        float edgeLine = deltaBehind < 0.042f ? 0.70f : 0f;
                        float radialFade = Math.Clamp((r / maxR) * 1.15f, 0.15f, 1f) * Math.Clamp((maxR - r) / 8f, 0f, 1f);
                        float a = Math.Clamp(MathF.Max(trail * 0.55f, edgeLine) * radialFade, 0f, 1f);
                        byte b = (byte)MathF.Round(a * 255f);
                        data[y * size + x] = new Color(b, b, b, b);
                    }
                }
                _sweepFanTex.SetData(data);
            }
        }

        private static Vector2 MetersToGridScreen(Vector2 meters, Rectangle inner)
        {
            float side = MathF.Min(inner.Width, inner.Height);
            float ox = inner.X + (inner.Width - side) * 0.5f;
            float oy = inner.Y + (inner.Height - side) * 0.5f;
            return new Vector2(
                ox + (meters.X / GridMaxMeters) * side,
                oy + (meters.Y / GridMaxMeters) * side);
        }

        private static Vector2 ScreenToMeters(Vector2 screenPos, Rectangle inner)
        {
            float side = MathF.Max(1f, MathF.Min(inner.Width, inner.Height));
            float ox = inner.X + (inner.Width - side) * 0.5f;
            float oy = inner.Y + (inner.Height - side) * 0.5f;
            float nx = Math.Clamp((screenPos.X - ox) / side, 0f, 1f);
            float ny = Math.Clamp((screenPos.Y - oy) / side, 0f, 1f);
            return new Vector2(nx * GridMaxMeters, ny * GridMaxMeters);
        }

        private struct Layout
        {
            public Rectangle GridRect;
            public Rectangle ChartInner;
            public Rectangle B1Card;
            public Rectangle B1Scope;
            public Rectangle B1Minus;
            public Rectangle B1Plus;
            public Rectangle B2Card;
            public Rectangle B2Scope;
            public Rectangle B2Minus;
            public Rectangle B2Plus;
            public Rectangle ConfirmBtn;
        }

        private Layout ComputeLayout(Rectangle canvas)
        {
            if (canvas == _lastLayoutCanvas && MathF.Abs(Scale - _lastLayoutScale) < 0.001f) return _cachedLayout;

            int margin = Si(4);
            int gap = Si(6);
            int panelTop = canvas.Y + margin;
            int panelBottom = canvas.Bottom - margin;
            int panelTotalH = Math.Max(Si(130), panelBottom - panelTop);
            int cardGap = Si(4);
            int btnH = VanillaUiTheme.PowerModuleHeight(Scale);
            int upperH = Math.Max(Si(92), panelTotalH - btnH - cardGap);

            // Visor sonar retangular ocupando 100% da altura útil à esquerda (janela compacta padrão, círculos 100% isotrópicos).
            int sidePanelW = Math.Clamp((int)(canvas.Width * 0.44f), Si(112), Si(144));
            int gridW = Math.Max(Si(104), canvas.Width - sidePanelW - gap - margin * 2);
            var gridRect = new Rectangle(canvas.X + margin, panelTop, gridW, panelTotalH);
            int inset = Math.Max(2, Si(2));
            var chartInner = new Rectangle(
                gridRect.X + inset,
                gridRect.Y + inset,
                Math.Max(16, gridRect.Width - inset * 2),
                Math.Max(16, gridRect.Height - inset * 2));

            int panelX = gridRect.Right + gap;
            int panelW = Math.Max(Si(92), canvas.Right - panelX - margin);
            int cardH = Math.Max(Si(42), (upperH - cardGap) / 2);

            var b1Card = new Rectangle(panelX, panelTop, panelW, cardH);
            var b2Card = new Rectangle(panelX, b1Card.Bottom + cardGap, panelW, cardH);
            var confirmBtn = new Rectangle(panelX, panelBottom - btnH, panelW, btnH);

            PopulateCardChildren(b1Card, out Rectangle b1Scope, out Rectangle b1Minus, out Rectangle b1Plus);
            PopulateCardChildren(b2Card, out Rectangle b2Scope, out Rectangle b2Minus, out Rectangle b2Plus);

            _cachedLayout = new Layout
            {
                GridRect = gridRect,
                ChartInner = chartInner,
                B1Card = b1Card,
                B1Scope = b1Scope,
                B1Minus = b1Minus,
                B1Plus = b1Plus,
                B2Card = b2Card,
                B2Scope = b2Scope,
                B2Minus = b2Minus,
                B2Plus = b2Plus,
                ConfirmBtn = confirmBtn
            };
            _lastLayoutCanvas = canvas;
            _lastLayoutScale = Scale;
            return _cachedLayout;
        }

        private void PopulateCardChildren(Rectangle card, out Rectangle scope, out Rectangle minusBtn, out Rectangle plusBtn)
        {
            int padX = Si(4);
            int btnSize = Math.Clamp(Si(16), 14, Si(19));
            int btnY = card.Bottom - btnSize - Si(2);

            minusBtn = new Rectangle(card.X + padX, btnY, btnSize, btnSize);
            plusBtn = new Rectangle(card.Right - padX - btnSize, btnY, btnSize, btnSize);

            int scopeTop = card.Y + Si(16);
            int scopeBottom = btnY - Si(2);
            scope = new Rectangle(
                card.X + padX,
                scopeTop,
                Math.Max(Si(40), card.Width - padX * 2),
                Math.Max(Si(24), scopeBottom - scopeTop));
        }
    }
}
#endif
