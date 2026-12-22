#if CLIENT
using System;
using Barotrauma;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using RepairTasksEvolved.Client.UI;

namespace RepairTasksEvolved.Client.Minigames.Implementations.PowerDistributor
{
    public sealed partial class DistTightenTerminalsMinigame
    {
        public override void Draw(SpriteBatch sb, Rectangle canvasRect, Vector2 mousePos)
        {
            if (canvasRect == Rectangle.Empty) return;

            EnsureAssetsLoaded(out Texture2D? panelTex, out Texture2D? heatsinkTex, out Texture2D? screwTex1, out Texture2D? screwTex2);
            EnsureLayout(canvasRect);

            Rectangle enclosureRect = _cachedEnclosureRect;
            float boltRadius = _cachedBoltRadius;

            // 1. Painel elétrico aberto
            if (panelTex != null)
            {
                sb.Draw(panelTex, enclosureRect, Color.White);
            }
            else
            {
                MinigameRenderHelpers.DrawPanelBox(sb, enclosureRect, VanillaUiTheme.ChassisSurface, VanillaUiTheme.BorderSteel, 2);
            }

            // Pulso sutil de erro ou confirmação nas bordas internas do painel
            if (_visualState == PendingVisualState.FailureFlash)
            {
                float u = Math.Clamp(_visualStateTimer / FailureFlashDuration, 0f, 1f);
                float pulse = u * (0.55f + 0.45f * MathF.Sin(_animTime * 36f));
                GUI.DrawRectangle(sb, enclosureRect, MinigameRenderHelpers.CriticalRed * (0.14f * pulse), isFilled: true);
                GUI.DrawRectangle(sb, enclosureRect, MinigameRenderHelpers.CriticalRed * (0.55f * pulse), isFilled: false, thickness: 2);
            }
            else if (_visualState == PendingVisualState.SuccessFlash)
            {
                float u = Math.Clamp(_visualStateTimer / SuccessFlashDuration, 0f, 1f);
                GUI.DrawRectangle(sb, enclosureRect, MinigameRenderHelpers.NominalGreen * (0.09f * u), isFilled: true);
                GUI.DrawRectangle(sb, enclosureRect, MinigameRenderHelpers.NominalGreen * (0.45f * u), isFilled: false, thickness: 1);
            }

            // 2. Conjunto SSR + dissipador com perspectiva, cinch suave e sombra de silhueta
            Rectangle animatedAssemblyRect = ComputeAnimatedAssemblyRect(_cachedBaseAssemblyRect);
            Rectangle fullTextureRect = ComputeFullTextureRect(animatedAssemblyRect);
            float unseatedAmount = Math.Clamp(1f - _seatingVisualProgress, 0f, 1f);

            if (heatsinkTex != null)
            {
                if (unseatedAmount > 0.03f)
                {
                    int shadowDx = (int)MathF.Round(S(2.2f) * unseatedAmount);
                    int shadowDy = (int)MathF.Round(S(3.2f) * unseatedAmount);
                    var shadowRect = new Rectangle(
                        fullTextureRect.X + shadowDx,
                        fullTextureRect.Y + shadowDy,
                        fullTextureRect.Width,
                        fullTextureRect.Height);
                    sb.Draw(heatsinkTex, shadowRect, Color.Black * (0.48f * unseatedAmount));
                }

                Color assemblyTint = Color.White;
                if (_visualState == PendingVisualState.FailureFlash)
                {
                    float u = Math.Clamp(_visualStateTimer / FailureFlashDuration, 0f, 1f);
                    assemblyTint = Color.Lerp(Color.White, MinigameRenderHelpers.CriticalRed, 0.14f * u);
                }

                sb.Draw(heatsinkTex, fullTextureRect, assemblyTint);
            }
            else
            {
                MinigameRenderHelpers.DrawPanelBox(sb, animatedAssemblyRect, VanillaUiTheme.RecessSurface, VanillaUiTheme.BorderHighlight, 2);
            }

            UpdateBoltCentersForRect(animatedAssemblyRect);

            // Guia cruzada sutil (após concluir um parafuso ou na confirmação final)
            int expectedBolt = ExpectedBoltIndex;
            DrawCrossSequenceGuides(sb, expectedBolt);

            // Cabeçalho com estado da ordem cruzada 1 > 3 > 2 > 4
            DrawHeader(sb, canvasRect, expectedBolt);

            // 3. Furos das orelhas, parafusos visíveis e animações de lock/falha
            float hoverRadius = boltRadius + S(6.5f);
            for (int i = 0; i < 4; i++)
            {
                Vector2 c = _boltCenters[i];
                bool done = _boltCompleted[i];
                bool visibleScrew = IsBoltScrewVisible(i);
                bool active = (_activeBolt == i || (_spaceHoldingBolt && i == expectedBolt)) && _visualState == PendingVisualState.None;
                bool nextInSeq = !done && i == expectedBolt;
                bool isFailedHole = _visualState == PendingVisualState.FailureFlash && i == _failedBoltIndex;
                bool hovered = _visualState == PendingVisualState.None && UiGeometry.IsPointInCircle(mousePos, c, hoverRadius);

                if (!visibleScrew)
                {
                    DrawPendingHoleHint(sb, c, boltRadius, isFailedHole, hovered);
                    continue;
                }

                float appearT = _boltAppearTimer[i] > 0f
                    ? 1f - (_boltAppearTimer[i] / BoltAppearAnimDuration)
                    : 1f;
                float appearEase = UiGeometry.EaseOutCubic(Math.Clamp(appearT, 0f, 1f));

                float finishT = _boltFinishTimer[i] > 0f
                    ? 1f - (_boltFinishTimer[i] / BoltFinishAnimDuration)
                    : -1f;

                DrawBoltProgressArc(sb, c, boltRadius, _boltProgress[i], done, active, nextInSeq, appearEase);
                DrawStyleXmlScrew(sb, c, boltRadius, _boltProgress[i], _boltSeatAnim[i], done, active, nextInSeq, appearEase, finishT, hovered);
                DrawBoltLockFeedback(sb, c, boltRadius, finishT);

                if (_visualState == PendingVisualState.FailureFlash && nextInSeq)
                {
                    float pulse = 0.5f + 0.5f * MathF.Sin(_animTime * 28f);
                    MinigameRenderHelpers.DrawCircleOutline(sb, c, boltRadius * (1.35f + 0.25f * pulse), MinigameRenderHelpers.AmberAlert * (0.80f * pulse), 20, 2);
                }

                Color accentCol = done
                    ? MinigameRenderHelpers.NominalGreen
                    : (active
                        ? MinigameRenderHelpers.CyanTelemetry
                        : (nextInSeq
                            ? MinigameRenderHelpers.AmberAlert
                            : (hovered ? MinigameRenderHelpers.CyanTelemetry : MinigameRenderHelpers.TextPrimary)));

                float decorativeTorque = done
                    ? _decorativeMaxTorqueNm[i]
                    : MathHelper.Lerp(0f, _decorativeMaxTorqueNm[i], _boltProgress[i]);

                string topLabel = GetCachedBoltLabel(i, decorativeTorque, done);
                bool isTopRow = (i == 0 || i == 1);
                float labelY = isTopRow
                    ? (c.Y - boltRadius - S(8.5f))
                    : (c.Y + boltRadius + S(8.5f));

                DrawCrispCenteredText(sb, topLabel, new Vector2(c.X, labelY), accentCol * appearEase, 0.52f);
            }

            // Marca X vermelha no furo clicado fora de ordem
            if (_visualState == PendingVisualState.FailureFlash && _failedBoltIndex >= 0 && _failedBoltIndex < 4)
            {
                DrawFailureX(sb, _boltCenters[_failedBoltIndex], boltRadius);
            }

            // 4. Faíscas metálicas / elétricas
            CableRenderHelpers.DrawSparks(sb, _sparks, Scale);

            // 5. Chave Phillips animada (2 frames) por cima de tudo
            DrawScrewdriverCursor(sb, canvasRect, mousePos, expectedBolt, screwTex1, screwTex2);
        }

        private void DrawHeader(SpriteBatch sb, Rectangle canvasRect, int expectedBolt)
        {
            int key;
            Color color;

            if (_visualState == PendingVisualState.FailureFlash)
            {
                key = -200 - Math.Max(0, expectedBolt);
                if (_cachedHeaderKey != key)
                {
                    _cachedHeaderKey = key;
                    _cachedHeaderText = Tf(
                        "rte.ui.dist_term.cross_fail",
                        "WRONG ORDER · NEXT: #{0}",
                        expectedBolt >= 0 ? expectedBolt + 1 : 0);
                }
                float blink = 0.65f + 0.35f * MathF.Sin(_animTime * 30f);
                color = MinigameRenderHelpers.CriticalRed * blink;
            }
            else if (expectedBolt < 0)
            {
                key = -1;
                if (_cachedHeaderKey != key)
                {
                    _cachedHeaderKey = key;
                    _cachedHeaderText = T("rte.ui.dist_term.complete", "CROSS ORDER: 1 > 3 > 2 > 4 (COMPLETE)");
                }
                color = MinigameRenderHelpers.NominalGreen;
            }
            else
            {
                key = expectedBolt;
                if (_cachedHeaderKey != key)
                {
                    _cachedHeaderKey = key;
                    _cachedHeaderText = Tf(
                        "rte.ui.dist_term.cross_header",
                        "CROSS ORDER: 1 > 3 > 2 > 4  (NEXT: #{0})",
                        expectedBolt + 1);
                }
                color = MinigameRenderHelpers.AmberAlert;
            }

            VanillaUiTheme.DrawCenteredText(
                sb,
                _cachedHeaderText,
                new Vector2(canvasRect.Center.X, canvasRect.Y + S(8f)),
                color,
                UiFontRole.Caption,
                Scale,
                canvasRect.Width - Si(12));
        }

        private void DrawCrossSequenceGuides(SpriteBatch sb, int expectedBolt)
        {
            if (_visualState == PendingVisualState.SuccessFlash)
            {
                float u = Math.Clamp(_visualStateTimer / SuccessFlashDuration, 0f, 1f);
                Color lineCol = MinigameRenderHelpers.NominalGreen * (0.48f * u);
                for (int s = 0; s < 3; s++)
                {
                    MinigameRenderHelpers.DrawDashedLine(sb, _boltCenters[CrossOrder[s]], _boltCenters[CrossOrder[s + 1]], lineCol, S(4f), S(3f), 1);
                }
                return;
            }

            if (_crossTraceTimer > 0f && _lastCompletedBolt >= 0 && expectedBolt >= 0)
            {
                float u = Math.Clamp(_crossTraceTimer / CrossTraceDuration, 0f, 1f);
                Color traceCol = MinigameRenderHelpers.AmberAlert * (0.42f * UiGeometry.EaseOutCubic(u));
                MinigameRenderHelpers.DrawDashedLine(sb, _boltCenters[_lastCompletedBolt], _boltCenters[expectedBolt], traceCol, S(4f), S(3.5f), 1);
            }
        }

        private void DrawPendingHoleHint(SpriteBatch sb, Vector2 center, float radius, bool isFailedHole, bool hovered)
        {
            if (isFailedHole)
            {
                float u = Math.Clamp(_visualStateTimer / FailureFlashDuration, 0f, 1f);
                float expand = MathHelper.Lerp(1.0f, 2.25f, 1f - u);
                MinigameRenderHelpers.DrawCircleOutline(sb, center, radius * expand, MinigameRenderHelpers.CriticalRed * (0.85f * u), 24, 2);
                MinigameRenderHelpers.DrawCircleOutline(sb, center, radius * 0.88f, MinigameRenderHelpers.CriticalRed * 0.65f, 18, 1);
                return;
            }

            float ringAlpha = hovered ? 0.42f : 0.20f;
            Color ringColor = (hovered ? MinigameRenderHelpers.TextPrimary : MinigameRenderHelpers.TextMuted) * ringAlpha;
            MinigameRenderHelpers.DrawCircleOutline(sb, center, radius * 0.82f, ringColor, 18, 1);
        }

        private void DrawFailureX(SpriteBatch sb, Vector2 center, float radius)
        {
            float u = Math.Clamp(_visualStateTimer / FailureFlashDuration, 0f, 1f);
            float pop = 1f + 0.22f * MathF.Sin(Math.Clamp((1f - u) * 3.5f, 0f, MathF.PI));
            float half = radius * 1.12f * pop;
            Color xCol = MinigameRenderHelpers.CriticalRed * Math.Clamp(u * 1.6f, 0f, 1f);

            GUI.DrawLine(sb, center + new Vector2(-half, -half), center + new Vector2(half, half), xCol, width: 2);
            GUI.DrawLine(sb, center + new Vector2(half, -half), center + new Vector2(-half, half), xCol, width: 2);
        }

        private void DrawBoltProgressArc(
            SpriteBatch sb,
            Vector2 center,
            float radius,
            float progress,
            bool isCompleted,
            bool isActive,
            bool isNextInSeq,
            float appearEase)
        {
            if (isCompleted || (!isNextInSeq && !isActive)) return;

            float arcRadius = radius * 1.38f;
            const int totalSegments = 22;

            // Trilha de fundo discreta
            if (appearEase > 0.2f)
            {
                MinigameRenderHelpers.DrawCircleOutline(sb, center, arcRadius, MinigameRenderHelpers.TextMuted * (0.28f * appearEase), totalSegments, 1);
            }

            if (progress <= 0.01f) return;

            Color arcColor = isActive
                ? Color.Lerp(MinigameRenderHelpers.AmberAlert, MinigameRenderHelpers.CyanTelemetry, Math.Clamp(progress * 1.2f, 0f, 1f))
                : MinigameRenderHelpers.AmberAlert * 0.72f;

            float sweep = Math.Clamp(progress, 0f, 1f) * MathHelper.TwoPi;
            int drawSegments = Math.Max(1, (int)MathF.Ceiling(totalSegments * progress));

            float startAngle = -MathHelper.PiOver2;
            Vector2 prev = center + new Vector2(MathF.Cos(startAngle), MathF.Sin(startAngle)) * arcRadius;

            for (int i = 1; i <= drawSegments; i++)
            {
                float frac = i / (float)drawSegments;
                float angle = startAngle + sweep * frac;
                Vector2 next = center + new Vector2(MathF.Cos(angle), MathF.Sin(angle)) * arcRadius;
                GUI.DrawLine(sb, prev, next, arcColor, width: 2);
                prev = next;
            }
        }

        private void DrawStyleXmlScrew(
            SpriteBatch sb,
            Vector2 center,
            float radius,
            float progress,
            float seatProgress,
            bool isCompleted,
            bool isActive,
            bool isNextInSeq,
            float appearEase,
            float finishT,
            bool hovered)
        {
            if (_cachedStyleScrewSprite == null) return;

            // Rotação com leve pulso de catraca ao girar
            float ratchetMicro = isActive
                ? MathF.Sin(_toolAnimPhase) * 0.06f * (progress > 0.70f ? 0.6f : 1.0f)
                : 0f;
            float rotation = progress * MathHelper.TwoPi * 2.75f + ratchetMicro;

            // Escala de profundidade: entra de cima e comprime contra a orelha ao travar
            float depthScaleFactor = MathHelper.Lerp(1.18f, 0.90f, seatProgress);
            if (appearEase < 1f)
            {
                depthScaleFactor *= MathHelper.Lerp(1.22f, 1.0f, appearEase);
                center += new Vector2(0f, -S(5.5f) * (1f - appearEase));
            }

            // Efeito elástico sutil de lock-in ao terminar de parafusar
            if (finishT >= 0f && finishT <= 1f)
            {
                float bounce = MathF.Sin(finishT * MathF.PI) * (1f - finishT * 0.55f);
                depthScaleFactor *= (1f - 0.09f * bounce);
            }

            float maxDim = Math.Max(1f, Math.Max(_cachedStyleScrewSprite.size.X, _cachedStyleScrewSprite.size.Y));
            float spriteScale = ((radius * 2.22f) / maxDim) * depthScaleFactor;
            Vector2 origin = _cachedStyleScrewSprite.size * 0.5f;

            // Sombra de altura que fecha em direção ao furo conforme aperta
            float unseated = Math.Clamp(1f - seatProgress, 0f, 1f);
            if (unseated > 0.04f)
            {
                Vector2 shadowOffset = new Vector2(S(2.0f), S(2.8f)) * unseated;
                _cachedStyleScrewSprite.Draw(
                    sb,
                    center + shadowOffset,
                    Color.Black * (0.58f * unseated * appearEase),
                    origin,
                    rotation,
                    spriteScale);
            }

            // Glow premultiplicado suave apenas para o parafuso da vez ou ativo
            if ((isNextInSeq || isActive) && _visualState == PendingVisualState.None)
            {
                float pulse = isActive
                    ? 1.14f
                    : (1.10f + 0.05f * MathF.Sin(_animTime * 6f));
                Color glowColor = isActive
                    ? MinigameRenderHelpers.CyanTelemetry * 0.34f
                    : MinigameRenderHelpers.AmberAlert * ((hovered ? 0.42f : 0.30f) * appearEase);

                _cachedStyleScrewSprite.Draw(sb, center, glowColor, origin, rotation, spriteScale * pulse);
            }

            // Flash suave no lock-in do parafuso recém-concluído
            Color tint = isCompleted
                ? Color.Lerp(Color.White, MinigameRenderHelpers.NominalGreen, 0.24f)
                : (isActive ? Color.Lerp(Color.White, MinigameRenderHelpers.CyanTelemetry, 0.16f) : Color.White);

            if (finishT >= 0f && finishT < 0.45f)
            {
                float flash = 1f - (finishT / 0.45f);
                tint = Color.Lerp(tint, MinigameRenderHelpers.NominalGreen, flash * 0.42f);
            }

            _cachedStyleScrewSprite.Draw(sb, center, tint * appearEase, origin, rotation, spriteScale);
        }

        private void DrawBoltLockFeedback(SpriteBatch sb, Vector2 center, float radius, float finishT)
        {
            if (finishT < 0f || finishT > 1f) return;

            float eased = UiGeometry.EaseOutCubic(finishT);
            float inv = 1f - finishT;

            // Anel verde dessaturado expandindo como confirmação tátil do torque
            float ringR = radius * MathHelper.Lerp(1.02f, 2.20f, eased);
            MinigameRenderHelpers.DrawCircleOutline(sb, center, ringR, MinigameRenderHelpers.NominalGreen * (0.85f * inv), 24, 2);

            // Texto curto "CLICK!" / "ESTALO!" subindo e esmaecendo
            Vector2 badgePos = center + new Vector2(0f, -radius * 1.45f - S(8f) * eased);
            DrawCrispCenteredText(sb, _txtClick, badgePos, MinigameRenderHelpers.NominalGreen * Math.Clamp(inv * 1.4f, 0f, 1f), 0.46f);
        }

        private void DrawScrewdriverCursor(
            SpriteBatch sb,
            Rectangle canvasRect,
            Vector2 mousePos,
            int expectedBolt,
            Texture2D? screwTex1,
            Texture2D? screwTex2)
        {
            if (screwTex1 == null && screwTex2 == null) return;

            bool isHolding = (_activeBolt >= 0 || (_spaceHoldingBolt && expectedBolt >= 0)) && _visualState == PendingVisualState.None;
            bool insideCanvas = UiGeometry.ContainsPoint(canvasRect, mousePos);

            if (!insideCanvas && !isHolding && _visualState == PendingVisualState.None)
            {
                _toolPosInitialized = false;
                return;
            }

            Vector2 targetPos;
            if (_visualState == PendingVisualState.FailureFlash && _failedBoltIndex >= 0 && _failedBoltIndex < 4)
            {
                targetPos = _boltCenters[_failedBoltIndex];
            }
            else if (isHolding)
            {
                int targetIdx = _activeBolt >= 0 ? _activeBolt : expectedBolt;
                targetPos = (targetIdx >= 0 && targetIdx < 4) ? _boltCenters[targetIdx] : mousePos;
            }
            else
            {
                targetPos = mousePos;
            }

            if (!_toolPosInitialized)
            {
                _smoothedToolPos = targetPos;
                _toolPosInitialized = true;
            }
            else
            {
                float followRate = isHolding ? 0.42f : 0.65f;
                _smoothedToolPos = Vector2.Lerp(_smoothedToolPos, targetPos, followRate);
            }

            // Alterna entre Screwdriver.png e Screwdriver2.png sincronizado com o giro
            bool useSecondFrame = isHolding && (((int)(_screwdriverTwistTime / 0.068f)) % 2 == 1);
            Texture2D? tex = useSecondFrame
                ? (screwTex2 ?? screwTex1)
                : (screwTex1 ?? screwTex2);

            if (tex == null) return;

            Vector2 origin = (useSecondFrame && screwTex2 != null)
                ? _screwdriverOrigin2
                : _screwdriverOrigin1;

            // Eixo aproximado do cabo da chave diagonal (ponta top-left -> cabo bottom-right)
            Vector2 shaftBackDir = new Vector2(0.76f, 0.65f);
            Vector2 animOffset = Vector2.Zero;
            float animRot = 0f;
            float shadowLift = S(3.2f);
            Color tint = Color.White;

            if (_visualState == PendingVisualState.FailureFlash)
            {
                // Escapada/cam-out da ponta no parafuso errado
                float u = Math.Clamp(_visualStateTimer / FailureFlashDuration, 0f, 1f);
                float slip = UiGeometry.EaseOutCubic(1f - u);
                animOffset = shaftBackDir * (S(11f) * slip) + new Vector2(MathF.Sin(_animTime * 55f) * S(2.0f) * u, 0f);
                animRot = -0.22f * slip + MathF.Sin(_animTime * 48f) * 0.09f * u;
                shadowLift = S(5.2f);
                tint = Color.Lerp(Color.White, MinigameRenderHelpers.CriticalRed, 0.25f * u);
            }
            else if (_toolRecoilTimer > 0f)
            {
                float u = _toolRecoilTimer / ToolRecoilDuration;
                float kick = MathF.Sin(u * MathF.PI);
                animOffset = shaftBackDir * (S(5.2f) * kick);
                animRot = -0.07f * kick;
                shadowLift = S(4.2f);
            }
            else if (isHolding)
            {
                // Pressão firme dentro da fenda Phillips com leve oscilação de torque
                float push = useSecondFrame ? -S(1.1f) : S(0.9f);
                animOffset = shaftBackDir * push;
                animRot = MathF.Sin(_screwdriverTwistTime * 24f) * 0.14f;
                shadowLift = S(1.6f);
            }

            float targetWidthPx = S(50f);
            float scale = targetWidthPx / Math.Max(1f, Math.Max(tex.Width, tex.Height));

            sb.Draw(
                tex,
                _smoothedToolPos + animOffset + new Vector2(shadowLift * 0.65f, shadowLift),
                null,
                Color.Black * 0.44f,
                animRot,
                origin,
                scale,
                SpriteEffects.None,
                0f);

            sb.Draw(
                tex,
                _smoothedToolPos + animOffset,
                null,
                tint,
                animRot,
                origin,
                scale,
                SpriteEffects.None,
                0f);
        }

        private string GetCachedBoltLabel(int boltIndex, float torqueNm, bool isDone)
        {
            int tenths = (int)MathF.Round(torqueNm * 10f);
            int key = (isDone ? 1 : 0) | (tenths << 1);
            if (_cachedBoltLabelKeys[boltIndex] != key)
            {
                _cachedBoltLabelKeys[boltIndex] = key;
                _cachedBoltLabels[boltIndex] = $"#{boltIndex + 1} · {torqueNm:0.0} N·m";
            }
            return _cachedBoltLabels[boltIndex];
        }

        private Rectangle ComputeAnimatedAssemblyRect(Rectangle baseAssemblyRect)
        {
            float unseatedAmount = Math.Clamp(1f - _seatingVisualProgress, 0f, 1f);

            // Perspectiva física: quanto mais assentado na placa traseira, levemente menor
            float scaleFactor = 1f + unseatedAmount * 0.024f;
            int w = (int)MathF.Round(baseAssemblyRect.Width * scaleFactor);
            int h = (int)MathF.Round(baseAssemblyRect.Height * scaleFactor);

            // Pulso amortecido para baixo (aperto/cinch suave, sem degrau seco)
            float cinchOffsetY = 0f;
            if (_seatingPulseTimer > 0f)
            {
                float t = 1f - Math.Clamp(_seatingPulseTimer / SeatingPulseDuration, 0f, 1f);
                cinchOffsetY = S(2.0f) * MathF.Sin(t * MathF.PI) * (1f - t * 0.45f);
            }

            // Vibração amortecida durante a animação de falha
            float shakeX = 0f;
            float shakeY = 0f;
            if (_visualState == PendingVisualState.FailureFlash)
            {
                float u = Math.Clamp(_visualStateTimer / FailureFlashDuration, 0f, 1f);
                float amp = S(4.2f) * u * u;
                shakeX = MathF.Sin(_animTime * 74f) * amp;
                shakeY = MathF.Cos(_animTime * 61f) * amp * 0.55f;
            }

            int liftOffsetY = (int)MathF.Round(-unseatedAmount * S(4.2f) + cinchOffsetY + shakeY);
            int x = baseAssemblyRect.Center.X - w / 2 + (int)MathF.Round(shakeX);
            int y = baseAssemblyRect.Center.Y - h / 2 + liftOffsetY;

            return new Rectangle(x, y, w, h);
        }

        private static Rectangle ComputeFullTextureRect(Rectangle animatedAssemblyRect)
        {
            float fullW = animatedAssemblyRect.Width / BodyNormW;
            float fullH = animatedAssemblyRect.Height / BodyNormH;
            float fullX = animatedAssemblyRect.X - BodyNormX0 * fullW;
            float fullY = animatedAssemblyRect.Y - BodyNormY0 * fullH;

            return new Rectangle(
                (int)MathF.Round(fullX),
                (int)MathF.Round(fullY),
                (int)MathF.Round(fullW),
                (int)MathF.Round(fullH));
        }

        private void UpdateBoltCentersForRect(Rectangle rect)
        {
            for (int i = 0; i < 4; i++)
            {
                Vector2 norm = NormalizedBoltOffsets[i];
                _boltCenters[i] = new Vector2(rect.X + rect.Width * norm.X, rect.Y + rect.Height * norm.Y);
            }
        }

        private void EnsureLayout(Rectangle canvas)
        {
            float scale = Scale;
            if (canvas == Rectangle.Empty ||
                (canvas == _lastLayoutCanvas && MathF.Abs(_lastLayoutScale - scale) < 0.0001f))
            {
                return;
            }

            _lastLayoutCanvas = canvas;
            _lastLayoutScale = scale;

            int enclosureX = canvas.X + Si(4);
            int enclosureY = canvas.Y + Si(15);
            int enclosureW = canvas.Width - Si(8);
            int enclosureH = canvas.Height - Si(19);
            _cachedEnclosureRect = new Rectangle(enclosureX, enclosureY, enclosureW, enclosureH);

            int cavityX = enclosureX + (int)MathF.Round(enclosureW * 0.0332f);
            int cavityY = enclosureY + (int)MathF.Round(enclosureH * 0.0410f);
            int cavityW = (int)MathF.Round(enclosureW * 0.8097f);
            int cavityH = (int)MathF.Round(enclosureH * 0.7768f);

            int cavityCenterX = cavityX + cavityW / 2;
            int cavityCenterY = cavityY + cavityH / 2;

            int asmW = Math.Min((int)MathF.Round(cavityW * 0.54f), Si(126));
            int asmH = (int)MathF.Round(asmW / BodyAspect);

            int maxAsmH = (int)MathF.Round(cavityH * 0.68f);
            if (asmH > maxAsmH)
            {
                asmH = maxAsmH;
                asmW = (int)MathF.Round(asmH * BodyAspect);
            }

            int asmX = cavityCenterX - asmW / 2;
            int asmY = cavityCenterY - asmH / 2;

            _cachedBaseAssemblyRect = new Rectangle(asmX, asmY, asmW, asmH);
            _cachedBoltRadius = S(5.6f);
        }

        public void Dispose()
        {
            _cachedPanelTex = null;
            _cachedHeatsinkTex = null;
            _cachedScrewTex1 = null;
            _cachedScrewTex2 = null;
        }

        internal static void ResetStaticCaches()
        {
            _cleanedHeatsinkRef = null;
            _cachedStyleScrewSprite = null;
        }
    }
}
#endif
