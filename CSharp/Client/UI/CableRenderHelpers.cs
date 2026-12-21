#if CLIENT
using System;
using Barotrauma;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using RepairTasksEvolved.Core;

namespace RepairTasksEvolved.Client.UI
{
    public static class CableRenderHelpers
    {
        public struct SparkParticle
        {
            public Vector2 Position;
            public Vector2 Velocity;
            public float Life;
            public float MaxLife;
            public Color Color;
        }

        // Paleta industrial inspirada na UI metálica vanilla do Barotrauma.
        public static readonly Color PlateBaseColor = new Color(25, 36, 34, 255);
        public static readonly Color PlateInnerRecessColor = new Color(18, 27, 25, 255);
        public static readonly Color PlateTopHighlight = new Color(58, 78, 73, 255);
        public static readonly Color PlateBottomShadow = new Color(9, 14, 13, 255);
        public static readonly Color PlateSeamDark = new Color(15, 22, 21, 170);
        public static readonly Color PlateSeamLight = new Color(39, 55, 51, 115);
        public static readonly Color TerminalWellBg = new Color(9, 14, 14, 255);
        public static readonly Color TerminalBevelBorder = new Color(54, 72, 68, 255);
        public static readonly Color TerminalInnerHighlight = new Color(46, 62, 58, 110);
        public static readonly Color LabelCream = new Color(224, 218, 182, 255);
        public static readonly Color HeaderCreamMuted = new Color(188, 188, 166, 255);

        private const int DefaultCurveSegments = 32;
        private const int MaxCurveSegments = 44;

        private static readonly float[] TerminalBootFracPositions = { 0.22f, 0.52f, 0.80f };
        private static readonly float[] TerminalBootWidthFactors = { 1.52f, 1.38f, 1.24f };
        private static readonly float[] WireGlandRibFracs = { 0.28f, 0.62f, 0.90f };
        private static readonly float[] WireGlandRibHeights = { 1.56f, 1.38f, 1.24f };

        private static readonly float[] CornerBoltAngles = { 0.18f, -0.78f, 1.12f, -0.34f };

        private static Texture2D? _pixelTex;
        private static Texture2D? _circleTex;
        private static Texture2D? _glowTex;

        private static GraphicsDevice? _cursorDevice;
        private static Texture2D? _procScrewdriver1;
        private static Texture2D? _procScrewdriver2;
        private static readonly Vector2 ProceduralScrewdriverOrigin = new Vector2(2f, 2f);

        public static Texture2D? PixelTexture
        {
            get
            {
                EnsureTextures();
                return _pixelTex;
            }
        }

        public static void DisposeCachedTextures()
        {
            SafeDispose(_procScrewdriver1);
            SafeDispose(_procScrewdriver2);

            _pixelTex = null;
            _circleTex = null;
            _glowTex = null;

            _procScrewdriver1 = null;
            _procScrewdriver2 = null;
            _cursorDevice = null;
        }

        public static Color GetPhaseLabelColor(Color phaseColor)
        {
            Color lifted = Color.Lerp(phaseColor, Color.White, 0.22f);
            return Color.Lerp(LabelCream, lifted, 0.36f);
        }

        public static Color GetPhaseStripColor(Color phaseColor) =>
            Color.Lerp(phaseColor, Color.White, 0.08f);

        public static bool HasScrewdriverCursorTextures()
        {
            Texture2D? tex1 = GetOrLoadScrewdriverFrame(AssetManifest.Screwdriver, out _);
            Texture2D? tex2 = GetOrLoadScrewdriverFrame(AssetManifest.Screwdriver2, out _);
            return SharedTextureCache.IsUsable(tex1) || SharedTextureCache.IsUsable(tex2);
        }

        public static void EnsureTextures()
        {
            _pixelTex = SharedTextureCache.GetPixelTexture();
            _circleTex = SharedTextureCache.GetCircleTexture(premultiplied: true);
            _glowTex = SharedTextureCache.GetGlowTexture();
        }

        private static void SafeDispose(Texture2D? tex)
        {
            if (tex == null || tex.IsDisposed) return;
            try
            {
                tex.Dispose();
            }
            catch (Exception ex)
            {
                ModLog.Warn($"Failed to dispose cached texture in CableRenderHelpers: {ex.Message}");
            }
        }

        /// <summary>
        /// Chassi metálico verde-ardósia no estilo vanilla do Barotrauma, com chanfro e frisos sutis.
        /// </summary>
        public static void DrawBulkheadChassis(SpriteBatch sb, Rectangle rect, Color borderColor, float scale)
        {
            EnsureTextures();
            if (rect.Width <= 4 || rect.Height <= 4)
            {
                return;
            }

            GUI.DrawRectangle(sb, rect, PlateBaseColor, isFilled: true);

            int inset = Math.Max(2, (int)MathF.Round(3f * scale));
            if (rect.Width > inset * 4 && rect.Height > inset * 4)
            {
                GUI.DrawRectangle(sb, new Rectangle(rect.X, rect.Y, rect.Width, inset), PlateInnerRecessColor * 0.72f, isFilled: true);
                GUI.DrawRectangle(sb, new Rectangle(rect.X, rect.Bottom - inset, rect.Width, inset), PlateInnerRecessColor * 0.85f, isFilled: true);
                GUI.DrawRectangle(sb, new Rectangle(rect.X, rect.Y, inset, rect.Height), PlateInnerRecessColor * 0.65f, isFilled: true);
                GUI.DrawRectangle(sb, new Rectangle(rect.Right - inset, rect.Y, inset, rect.Height), PlateInnerRecessColor * 0.78f, isFilled: true);
            }

            if (_pixelTex != null && !_pixelTex.IsDisposed)
            {
                int seamStep = Math.Max(14, (int)MathF.Round(22f * scale));
                for (int y = rect.Y + seamStep; y < rect.Bottom - 6; y += seamStep)
                {
                    sb.Draw(_pixelTex, new Rectangle(rect.X + 4, y, rect.Width - 8, 1), PlateSeamDark);
                    sb.Draw(_pixelTex, new Rectangle(rect.X + 4, y + 1, rect.Width - 8, 1), PlateSeamLight);
                }

                sb.Draw(_pixelTex, new Rectangle(rect.X + 1, rect.Y + 1, Math.Max(1, rect.Width - 2), 1), PlateTopHighlight);
                sb.Draw(_pixelTex, new Rectangle(rect.X + 1, rect.Y + 1, 1, Math.Max(1, rect.Height - 2)), PlateTopHighlight * 0.65f);
                sb.Draw(_pixelTex, new Rectangle(rect.X + 1, rect.Bottom - 2, Math.Max(1, rect.Width - 2), 1), PlateBottomShadow);
                sb.Draw(_pixelTex, new Rectangle(rect.Right - 2, rect.Y + 1, 1, Math.Max(1, rect.Height - 2)), PlateBottomShadow * 0.85f);
            }

            GUI.DrawRectangle(sb, rect, borderColor, isFilled: false);
        }

        /// <summary>
        /// Cavidade escura chanfrada para caixas de origem e bornes de destino (alto contraste com os rótulos).
        /// </summary>
        public static void DrawTerminalPlate(SpriteBatch sb, Rectangle rect, Color borderColor, float scale)
        {
            EnsureTextures();
            if (rect.Width <= 4 || rect.Height <= 4)
            {
                return;
            }

            int shadowOff = Math.Max(1, (int)MathF.Round(1.2f * scale));
            GUI.DrawRectangle(sb, new Rectangle(rect.X, rect.Bottom, rect.Width, shadowOff), Color.Black * 0.42f, isFilled: true);

            GUI.DrawRectangle(sb, rect, TerminalWellBg, isFilled: true);

            if (_pixelTex != null && !_pixelTex.IsDisposed)
            {
                sb.Draw(_pixelTex, new Rectangle(rect.X + 1, rect.Y + 1, Math.Max(1, rect.Width - 2), 1), Color.Black * 0.65f);
                sb.Draw(_pixelTex, new Rectangle(rect.X + 1, rect.Bottom - 2, Math.Max(1, rect.Width - 2), 1), TerminalInnerHighlight);
            }

            GUI.DrawRectangle(sb, rect, borderColor, isFilled: false);
        }

        /// <summary>
        /// Marcadores geométricos procedurais (substituem glifos Unicode ausentes na fonte do jogo).
        /// </summary>
        public static void DrawPinMarker(SpriteBatch sb, Vector2 center, int markerIndex, float size, Color color)
        {
            EnsureTextures();
            if (_pixelTex == null || _pixelTex.IsDisposed || size < 2f)
            {
                return;
            }

            switch (markerIndex & 3)
            {
                case 0: // Triângulo para cima (D+)
                {
                    int rows = Math.Clamp((int)MathF.Round(size), 4, 9);
                    float topY = center.Y - rows * 0.5f;
                    for (int r = 0; r < rows; r++)
                    {
                        float frac = (r + 1f) / rows;
                        float rowW = Math.Max(1f, size * frac);
                        sb.Draw(
                            _pixelTex,
                            new Vector2(center.X - rowW * 0.5f, topY + r),
                            null,
                            color,
                            0f,
                            Vector2.Zero,
                            new Vector2(rowW, 1.05f),
                            SpriteEffects.None,
                            0f);
                    }
                    break;
                }
                case 1: // Quadrado (D-)
                {
                    float side = size * 0.86f;
                    sb.Draw(
                        _pixelTex,
                        center,
                        null,
                        color,
                        0f,
                        new Vector2(0.5f, 0.5f),
                        new Vector2(side, side),
                        SpriteEffects.None,
                        0f);
                    break;
                }
                case 2: // Círculo (GND)
                    DrawFilledCircle(sb, center, size * 0.45f, color);
                    break;
                default: // Losango (SHLD)
                {
                    float side = size * 0.72f;
                    sb.Draw(
                        _pixelTex,
                        center,
                        null,
                        color,
                        MathHelper.PiOver4,
                        new Vector2(0.5f, 0.5f),
                        new Vector2(side, side),
                        SpriteEffects.None,
                        0f);
                    break;
                }
            }
        }

        public static Vector2 EvaluateCubicBezier(Vector2 p0, Vector2 p1, Vector2 p2, Vector2 p3, float t)
        {
            float u = 1f - t;
            float tt = t * t;
            float uu = u * u;
            float uuu = uu * u;
            float ttt = tt * t;

            return (uuu * p0)
                 + (3f * uu * t * p1)
                 + (3f * u * tt * p2)
                 + (ttt * p3);
        }

        public static Vector2 ComputeEndTangent(Vector2 p0, Vector2 p1, Vector2 p2, Vector2 p3)
        {
            Vector2 tangent = p3 - EvaluateCubicBezier(p0, p1, p2, p3, 0.90f);
            if (tangent.LengthSquared() < 0.0001f) tangent = p3 - p2;
            if (tangent.LengthSquared() < 0.0001f) tangent = p3 - p0;
            if (tangent.LengthSquared() < 0.0001f) return Vector2.UnitX;
            tangent.Normalize();
            return tangent;
        }

        public static void DrawContinuousCable(
            SpriteBatch sb,
            Vector2 p0,
            Vector2 p1,
            Vector2 p2,
            Vector2 p3,
            Color jacketColor,
            float thickness,
            float scale,
            bool isSelected,
            bool drawLooseFerrule,
            int segments = DefaultCurveSegments,
            int wearSeed = 0)
        {
            EnsureTextures();
            if (_pixelTex == null || _pixelTex.IsDisposed || _circleTex == null || _circleTex.IsDisposed)
            {
                return;
            }

            float safeScale = float.IsFinite(scale) ? Math.Max(0.25f, scale) : 1f;
            float approxLengthUnscaled = (
                Vector2.Distance(p0, p1) +
                Vector2.Distance(p1, p2) +
                Vector2.Distance(p2, p3)) / safeScale;

            if (!float.IsFinite(approxLengthUnscaled))
            {
                return;
            }

            int maxSegs = Math.Clamp(segments, 12, MaxCurveSegments);
            int adaptiveSegments = Math.Clamp((int)MathF.Ceiling(approxLengthUnscaled / 5.2f), 12, maxSegs);

            Span<Vector2> points = stackalloc Vector2[adaptiveSegments + 1];
            Span<float> segLengths = stackalloc float[adaptiveSegments];
            Span<float> segAngles = stackalloc float[adaptiveSegments];
            Span<float> cumDistUnscaled = stackalloc float[adaptiveSegments + 1];

            points[0] = p0;
            cumDistUnscaled[0] = 0f;

            for (int i = 1; i <= adaptiveSegments; i++)
            {
                float t = i / (float)adaptiveSegments;
                Vector2 pt = EvaluateCubicBezier(p0, p1, p2, p3, t);
                Vector2 delta = pt - points[i - 1];
                float segLen = delta.Length();

                points[i] = pt;
                segLengths[i - 1] = float.IsFinite(segLen) ? segLen : 0f;
                segAngles[i - 1] = segLengths[i - 1] > 0.05f ? MathF.Atan2(delta.Y, delta.X) : 0f;
                cumDistUnscaled[i] = cumDistUnscaled[i - 1] + segLengths[i - 1] / safeScale;
            }

            Color agedJacket = Color.Lerp(jacketColor, new Color(46, 44, 40, 255), 0.12f);

            float outerThickness = thickness + Math.Max(1.8f, 2.0f * safeScale);
            float shadowThickness = outerThickness + Math.Max(1.3f, 1.4f * safeScale);

            Color shadowColor = new Color(3, 5, 6) * (135f / 255f);
            Color casingColor = isSelected ? new Color(196, 218, 224, 255) : new Color(11, 14, 15, 255);
            Vector2 shadowOffset = new Vector2(0f, 2.2f * safeScale);

            DrawSampledPass(sb, points, segLengths, segAngles, shadowOffset, shadowThickness, shadowColor, isOpaquePass: false);
            DrawSampledPass(sb, points, segLengths, segAngles, Vector2.Zero, outerThickness, casingColor, isOpaquePass: true);
            DrawSampledPass(sb, points, segLengths, segAngles, Vector2.Zero, thickness, agedJacket, isOpaquePass: true);
            DrawCableWeatheringPass(sb, points, segLengths, segAngles, cumDistUnscaled, agedJacket, thickness, wearSeed);

            if (drawLooseFerrule)
            {
                Vector2 tangent = points[adaptiveSegments] - points[Math.Max(0, adaptiveSegments - 2)];
                if (tangent.LengthSquared() < 0.0001f) tangent = p3 - p2;
                if (tangent.LengthSquared() < 0.0001f) tangent = Vector2.UnitX;
                else tangent.Normalize();

                float angle = MathF.Atan2(tangent.Y, tangent.X);
                float ferruleLen = 5.8f * safeScale;
                float copperLen = 3.6f * safeScale;

                Vector2 copperStart = p3 + tangent * (ferruleLen * 0.75f);
                sb.Draw(
                    _pixelTex,
                    copperStart,
                    null,
                    new Color(176, 108, 56, 255),
                    angle,
                    new Vector2(0f, 0.5f),
                    new Vector2(copperLen, thickness * 0.52f),
                    SpriteEffects.None,
                    0f);

                sb.Draw(
                    _pixelTex,
                    p3,
                    null,
                    new Color(142, 148, 150, 255),
                    angle,
                    new Vector2(0f, 0.5f),
                    new Vector2(ferruleLen, thickness * 0.86f),
                    SpriteEffects.None,
                    0f);

                Vector2 crimpPos = p3 + tangent * (ferruleLen * 0.44f);
                sb.Draw(
                    _pixelTex,
                    crimpPos,
                    null,
                    new Color(30, 35, 38) * (215f / 255f),
                    angle,
                    new Vector2(0f, 0.5f),
                    new Vector2(Math.Max(1.1f, 1.3f * safeScale), thickness * 0.88f),
                    SpriteEffects.None,
                    0f);

                if (isSelected)
                {
                    DrawSoftGlow(sb, p3, thickness * 2.1f, new Color(96, 198, 212) * 0.45f);
                }
            }
        }

        public static void DrawTerminalSocketRing(SpriteBatch sb, Vector2 center, float screwDiameter, float scale)
        {
            EnsureTextures();
            float outerR = screwDiameter * 0.56f;
            float bezelR = screwDiameter * 0.48f;
            float holeR = screwDiameter * 0.34f;

            DrawFilledCircle(sb, center + new Vector2(0f, 0.8f * scale), outerR, Color.Black * 0.52f);
            DrawFilledCircle(sb, center, outerR, new Color(18, 22, 24, 255));
            DrawFilledCircle(sb, center, bezelR, new Color(96, 102, 100, 255));
            DrawFilledCircle(sb, center, holeR, new Color(9, 12, 13, 255));
        }

        public static void DrawTerminalBoot(
            SpriteBatch sb,
            Vector2 screwCenter,
            Vector2 approachDir,
            float screwDiameter,
            float wireThickness,
            float scale,
            Color? tintOverride = null)
        {
            EnsureTextures();
            if (_pixelTex == null || _pixelTex.IsDisposed)
            {
                return;
            }

            Vector2 dir = approachDir;
            if (dir.LengthSquared() < 0.0001f) dir = Vector2.UnitX;
            else dir.Normalize();

            float angle = MathF.Atan2(dir.Y, dir.X);
            float screwRadius = screwDiameter * 0.5f;
            float startBack = screwRadius * 0.32f;
            float bootLen = Math.Max(wireThickness * 1.95f, 9.0f * scale);
            float ribThick = Math.Max(1.4f, 1.75f * scale);
            Vector2 centerOrigin = new Vector2(0.5f, 0.5f);

            Color bodyOutline = new Color(12, 16, 18, 255);
            Color bodyCore = new Color(38, 43, 45, 255);
            Color ribBase = new Color(108, 114, 114, 255);
            Color ribHighlight = new Color(156, 162, 162, 205);
            Color ribGroove = new Color(14, 18, 20, 240);

            if (tintOverride.HasValue)
            {
                ribBase = Color.Lerp(ribBase, tintOverride.Value, 0.38f);
                bodyCore = Color.Lerp(bodyCore, tintOverride.Value, 0.22f);
            }

            DrawFilledCircle(sb, screwCenter + new Vector2(0f, 0.7f * scale), screwRadius * 0.98f, new Color(12, 15, 18, 245));
            DrawFilledCircle(sb, screwCenter, screwRadius * 0.88f, ribBase);

            Vector2 bootMid = screwCenter - dir * (startBack + bootLen * 0.5f);
            float baseW = wireThickness * 1.24f;
            sb.Draw(_pixelTex, bootMid + new Vector2(0f, 1.2f * scale), null, Color.Black * 0.48f, angle, centerOrigin, new Vector2(bootLen + 1.5f * scale, baseW + 1.4f * scale), SpriteEffects.None, 0f);
            sb.Draw(_pixelTex, bootMid, null, bodyOutline, angle, centerOrigin, new Vector2(bootLen + 1.2f * scale, baseW + 1.2f * scale), SpriteEffects.None, 0f);
            sb.Draw(_pixelTex, bootMid, null, bodyCore, angle, centerOrigin, new Vector2(bootLen, wireThickness * 1.00f), SpriteEffects.None, 0f);

            for (int i = 0; i < TerminalBootFracPositions.Length; i++)
            {
                float d = startBack + bootLen * TerminalBootFracPositions[i];
                Vector2 ribPos = screwCenter - dir * d;
                float ribW = wireThickness * TerminalBootWidthFactors[i];

                Vector2 groovePos = ribPos - dir * (ribThick * 0.75f);
                sb.Draw(_pixelTex, groovePos, null, ribGroove, angle, centerOrigin, new Vector2(Math.Max(0.9f, ribThick * 0.6f), ribW * 0.90f), SpriteEffects.None, 0f);

                sb.Draw(_pixelTex, ribPos, null, bodyOutline, angle, centerOrigin, new Vector2(ribThick + 1.0f * scale, ribW + 0.9f * scale), SpriteEffects.None, 0f);
                sb.Draw(_pixelTex, ribPos, null, ribBase, angle, centerOrigin, new Vector2(ribThick, ribW), SpriteEffects.None, 0f);

                Vector2 hiPos = ribPos + dir * (ribThick * 0.24f);
                sb.Draw(_pixelTex, hiPos, null, ribHighlight, angle, centerOrigin, new Vector2(Math.Max(0.8f, ribThick * 0.30f), ribW * 0.88f), SpriteEffects.None, 0f);
            }

            Vector2 collarPos = screwCenter - dir * (startBack + bootLen);
            sb.Draw(_pixelTex, collarPos, null, bodyOutline, angle, centerOrigin, new Vector2(Math.Max(1.6f, 2.0f * scale), wireThickness * 1.22f), SpriteEffects.None, 0f);
            sb.Draw(_pixelTex, collarPos, null, new Color(76, 84, 84, 255), angle, centerOrigin, new Vector2(Math.Max(1.0f, 1.2f * scale), wireThickness * 1.08f), SpriteEffects.None, 0f);
        }

        /// <summary>
        /// Prensa-cabo horizontal fixo montado face à parede direita da caixa de origem:
        /// porca sextavada de aço + bucha de borracha nervurada abraçando o fio saindo reto (+X).
        /// </summary>
        public static void DrawWireEntryGland(
            SpriteBatch sb,
            float wallX,
            float centerY,
            float wireThickness,
            float scale,
            bool isActive = false)
        {
            EnsureTextures();
            if (_pixelTex == null || _pixelTex.IsDisposed)
            {
                return;
            }

            Color outline = new Color(9, 13, 14, 255);
            Color nutBase = isActive ? new Color(96, 114, 114, 255) : new Color(78, 88, 86, 255);
            Color nutTop = new Color(134, 146, 142, 225);
            Color nutBottom = new Color(40, 46, 46, 255);
            Color rubberCore = new Color(36, 41, 43, 255);
            Color rubberRib = isActive ? new Color(110, 130, 132, 255) : new Color(92, 99, 98, 255);
            Color rubberHighlight = new Color(142, 152, 150, 185);
            Vector2 midOrigin = new Vector2(0.5f, 0.5f);

            float nutLeft = wallX - 2.6f * scale;
            float nutW = 4.4f * scale;
            float nutH = Math.Max(wireThickness * 2.15f, 9.6f * scale);
            float nutCenterX = nutLeft + nutW * 0.5f;

            sb.Draw(_pixelTex, new Vector2(nutCenterX + 0.5f * scale, centerY + 1.4f * scale), null, Color.Black * 0.48f, 0f, midOrigin, new Vector2(nutW + 5.8f * scale, nutH * 0.78f), SpriteEffects.None, 0f);
            sb.Draw(_pixelTex, new Vector2(nutCenterX, centerY), null, outline, 0f, midOrigin, new Vector2(nutW + 1.2f * scale, nutH + 1.2f * scale), SpriteEffects.None, 0f);
            sb.Draw(_pixelTex, new Vector2(nutCenterX, centerY), null, nutBase, 0f, midOrigin, new Vector2(nutW, nutH), SpriteEffects.None, 0f);

            float facetH = nutH * 0.27f;
            sb.Draw(_pixelTex, new Vector2(nutCenterX, centerY - nutH * 0.36f), null, nutTop, 0f, midOrigin, new Vector2(nutW - 0.8f * scale, facetH), SpriteEffects.None, 0f);
            sb.Draw(_pixelTex, new Vector2(nutCenterX, centerY + nutH * 0.36f), null, nutBottom, 0f, midOrigin, new Vector2(nutW - 0.8f * scale, facetH), SpriteEffects.None, 0f);
            sb.Draw(_pixelTex, new Vector2(nutCenterX, centerY - nutH * 0.19f), null, outline * 0.85f, 0f, midOrigin, new Vector2(nutW, Math.Max(0.8f, 0.9f * scale)), SpriteEffects.None, 0f);
            sb.Draw(_pixelTex, new Vector2(nutCenterX, centerY + nutH * 0.19f), null, outline * 0.85f, 0f, midOrigin, new Vector2(nutW, Math.Max(0.8f, 0.9f * scale)), SpriteEffects.None, 0f);

            float bootStart = wallX + 1.6f * scale;
            float bootLen = Math.Max(6.4f * scale, wireThickness * 1.45f);
            float bootMidX = bootStart + bootLen * 0.5f;
            float coreH = wireThickness * 1.18f;

            sb.Draw(_pixelTex, new Vector2(bootMidX, centerY), null, outline, 0f, midOrigin, new Vector2(bootLen + 1.0f * scale, coreH + 1.2f * scale), SpriteEffects.None, 0f);
            sb.Draw(_pixelTex, new Vector2(bootMidX, centerY), null, rubberCore, 0f, midOrigin, new Vector2(bootLen, coreH), SpriteEffects.None, 0f);
            sb.Draw(_pixelTex, new Vector2(bootStart + 0.5f * scale, centerY), null, outline, 0f, midOrigin, new Vector2(Math.Max(1.0f, 1.1f * scale), wireThickness * 1.56f), SpriteEffects.None, 0f);

            float ribW = Math.Max(1.3f, 1.55f * scale);

            for (int i = 0; i < WireGlandRibFracs.Length; i++)
            {
                float rx = bootStart + bootLen * WireGlandRibFracs[i];
                float rh = wireThickness * WireGlandRibHeights[i];

                sb.Draw(_pixelTex, new Vector2(rx, centerY), null, outline, 0f, midOrigin, new Vector2(ribW + 0.8f * scale, rh + 0.8f * scale), SpriteEffects.None, 0f);
                sb.Draw(_pixelTex, new Vector2(rx, centerY), null, rubberRib, 0f, midOrigin, new Vector2(ribW, rh), SpriteEffects.None, 0f);
                sb.Draw(_pixelTex, new Vector2(rx, centerY - rh * 0.28f), null, rubberHighlight, 0f, midOrigin, new Vector2(Math.Max(0.8f, ribW * 0.78f), Math.Max(0.8f, 1.0f * scale)), SpriteEffects.None, 0f);
            }
        }

        public static void DrawRingOutline(
            SpriteBatch sb,
            Vector2 center,
            float radius,
            Color color,
            int segments = 24,
            float width = 1.5f)
        {
            if (radius <= 0.5f || segments < 6) return;
            EnsureTextures();
            if (_pixelTex == null || _pixelTex.IsDisposed) return;

            Vector2 origin = new Vector2(0f, 0.5f);
            float step = MathHelper.TwoPi / segments;
            Vector2 prev = center + new Vector2(radius, 0f);

            for (int i = 1; i <= segments; i++)
            {
                float a = i * step;
                Vector2 curr = center + new Vector2(MathF.Cos(a) * radius, MathF.Sin(a) * radius);
                Vector2 delta = curr - prev;
                float len = delta.Length();
                if (len > 0.05f)
                {
                    sb.Draw(_pixelTex, prev, null, color, MathF.Atan2(delta.Y, delta.X), origin, new Vector2(len + 0.35f, width), SpriteEffects.None, 0f);
                }
                prev = curr;
            }
        }

        private static void DrawSampledPass(
            SpriteBatch sb,
            ReadOnlySpan<Vector2> points,
            ReadOnlySpan<float> segLengths,
            ReadOnlySpan<float> segAngles,
            Vector2 offset,
            float thickness,
            Color color,
            bool isOpaquePass)
        {
            if (_pixelTex == null || _pixelTex.IsDisposed || _circleTex == null || _circleTex.IsDisposed || points.Length < 2)
            {
                return;
            }

            float capRadius = thickness * 0.5f;
            float overlap = isOpaquePass ? 0.14f : 0.06f;
            Vector2 origin = new Vector2(0f, 0.5f);

            DrawFilledCircle(sb, points[0] + offset, capRadius, color);

            for (int i = 0; i < segLengths.Length; i++)
            {
                float len = segLengths[i];
                if (len <= 0.05f)
                {
                    continue;
                }

                sb.Draw(
                    _pixelTex,
                    points[i] + offset,
                    null,
                    color,
                    segAngles[i],
                    origin,
                    new Vector2(len + overlap, thickness),
                    SpriteEffects.None,
                    0f);

                if (isOpaquePass)
                {
                    DrawFilledCircle(sb, points[i + 1] + offset, capRadius, color);
                }
            }

            if (!isOpaquePass)
            {
                DrawFilledCircle(sb, points[points.Length - 1] + offset, capRadius, color);
            }
        }

        private static void DrawCableWeatheringPass(
            SpriteBatch sb,
            ReadOnlySpan<Vector2> points,
            ReadOnlySpan<float> segLengths,
            ReadOnlySpan<float> segAngles,
            ReadOnlySpan<float> cumDistUnscaled,
            Color agedJacket,
            float thickness,
            int wearSeed)
        {
            if (_pixelTex == null || _pixelTex.IsDisposed || segLengths.Length == 0)
            {
                return;
            }

            float totalLengthUnscaled = cumDistUnscaled[segLengths.Length];
            if (!float.IsFinite(totalLengthUnscaled) || totalLengthUnscaled <= 0.5f)
            {
                return;
            }

            float shortWireFactor = Math.Clamp((totalLengthUnscaled - 14f) / 48f, 0.35f, 1f);

            Color baseSheenColor = Color.Lerp(agedJacket, new Color(210, 206, 194, 255), 0.24f);
            Color baseScuffColor = Color.Lerp(agedJacket, new Color(172, 166, 154, 255), 0.24f);
            Color baseGreaseRgb = new Color(18, 16, 14);
            float sheenThickness = Math.Max(1.0f, thickness * 0.20f);
            Vector2 sheenOffset = new Vector2(0f, -thickness * 0.20f);
            Vector2 origin = new Vector2(0f, 0.5f);

            const float smoothOverlap = 0.02f;

            for (int i = 0; i < segLengths.Length; i++)
            {
                float segLenPx = segLengths[i];
                if (!float.IsFinite(segLenPx) || segLenPx <= 0.05f)
                {
                    continue;
                }

                Vector2 a = points[i];
                Vector2 delta = points[i + 1] - a;
                float angle = segAngles[i];
                Vector2 normal = new Vector2(-delta.Y, delta.X) / segLenPx;

                float distFromStart = (cumDistUnscaled[i] + cumDistUnscaled[i + 1]) * 0.5f;
                float distFromEnd = Math.Max(0f, totalLengthUnscaled - distFromStart);

                float nLong = SampleSmoothNoise1D(distFromStart * 0.021f, wearSeed);
                float nMed = SampleSmoothNoise1D(distFromStart * 0.066f, wearSeed + 71);
                float nFine = SampleSmoothNoise1D(distFromStart * 0.160f, wearSeed + 149);
                float smearSignal = nLong * 0.56f + nMed * 0.30f + nFine * 0.14f;

                float zoneMask = SmoothStep(0.30f, 0.64f, SampleSmoothNoise1D(distFromStart * 0.011f, wearSeed + 503));
                float bodyGrease = SmoothStep(0.51f, 0.78f, smearSignal) * zoneMask * MathHelper.Lerp(0.55f, 1.0f, shortWireFactor);

                float nearStart = 1f - Math.Clamp(distFromStart / 9.0f, 0f, 1f);
                float nearEnd = 1f - Math.Clamp(distFromEnd / 9.0f, 0f, 1f);
                float endGrease = Math.Max(nearStart * nearStart, nearEnd * nearEnd) * 0.28f * shortWireFactor;

                float greaseIntensity = Math.Clamp(bodyGrease + endGrease, 0f, 1f);

                float sheenFade = 1f - greaseIntensity * 0.75f;
                if (sheenFade > 0.08f)
                {
                    sb.Draw(
                        _pixelTex,
                        a + sheenOffset,
                        null,
                        baseSheenColor * (0.34f * sheenFade),
                        angle,
                        origin,
                        new Vector2(segLenPx + smoothOverlap, sheenThickness),
                        SpriteEffects.None,
                        0f);
                }

                float scuffSignal = SampleSmoothNoise1D(distFromStart * 0.045f, wearSeed + 193);
                float scuffIntensity = SmoothStep(0.58f, 0.84f, scuffSignal) * (1f - greaseIntensity * 0.85f);
                if (scuffIntensity > 0.05f)
                {
                    sb.Draw(
                        _pixelTex,
                        a,
                        null,
                        baseScuffColor * (0.28f * scuffIntensity),
                        angle,
                        origin,
                        new Vector2(segLenPx + smoothOverlap, thickness * 0.42f),
                        SpriteEffects.None,
                        0f);
                }

                if (greaseIntensity > 0.03f)
                {
                    float lateralDrift = (SampleSmoothNoise1D(distFromStart * 0.052f, wearSeed + 311) - 0.5f) * thickness * 0.34f * (1f - endGrease);
                    float greaseThickness = thickness * MathHelper.Lerp(0.46f, 0.84f, greaseIntensity);
                    float greaseAlpha = greaseIntensity * (66f / 255f);

                    sb.Draw(
                        _pixelTex,
                        a + normal * lateralDrift,
                        null,
                        baseGreaseRgb * greaseAlpha,
                        angle,
                        origin,
                        new Vector2(segLenPx + smoothOverlap, greaseThickness),
                        SpriteEffects.None,
                        0f);
                }
            }
        }

        private static float SampleSmoothNoise1D(float x, int seed)
        {
            int x0 = (int)MathF.Floor(x);
            float frac = x - x0;
            float u = frac * frac * (3f - 2f * frac);

            float v0 = Hash01(seed, x0);
            float v1 = Hash01(seed, x0 + 1);
            return MathHelper.Lerp(v0, v1, u);
        }

        private static float SmoothStep(float edge0, float edge1, float x)
        {
            float t = Math.Clamp((x - edge0) / Math.Max(0.0001f, edge1 - edge0), 0f, 1f);
            return t * t * (3f - 2f * t);
        }

        private static float Hash01(int seed, int step)
        {
            uint n = (uint)seed * 747796405U + (uint)step * 2891336453U + 1013904223U;
            n ^= n >> 16;
            n *= 2246822519U;
            n ^= n >> 13;
            n *= 3266489917U;
            n ^= n >> 16;
            return (n & 0x00FFFFFFU) / 16777215f;
        }

        public static void DrawFilledCircle(SpriteBatch sb, Vector2 center, float radius, Color color)
        {
            EnsureTextures();
            if (_circleTex == null || _circleTex.IsDisposed || radius <= 0.1f)
            {
                return;
            }

            float diameter = radius * 2f;
            float scale = diameter / _circleTex.Width;
            sb.Draw(
                _circleTex,
                center,
                null,
                color,
                0f,
                new Vector2(_circleTex.Width * 0.5f, _circleTex.Height * 0.5f),
                scale,
                SpriteEffects.None,
                0f);
        }

        /// <summary>
        /// Halo radial suave sem borda dura (ideal para LEDs e brilho de ponteira selecionada).
        /// </summary>
        public static void DrawSoftGlow(SpriteBatch sb, Vector2 center, float radius, Color color)
        {
            EnsureTextures();
            if (_glowTex == null || _glowTex.IsDisposed || radius <= 0.5f)
            {
                return;
            }

            float scale = (radius * 2f) / _glowTex.Width;
            sb.Draw(
                _glowTex,
                center,
                null,
                color,
                0f,
                new Vector2(_glowTex.Width * 0.5f, _glowTex.Height * 0.5f),
                scale,
                SpriteEffects.None,
                0f);
        }

        public static void DrawVanillaScrew(
            SpriteBatch sb,
            Vector2 center,
            float diameter,
            float rotation,
            Color tint,
            float shadowOffsetPx = 0f)
        {
            if (diameter <= 1f)
            {
                return;
            }

            Sprite? screwSprite = MinigameRenderHelpers.GetStyleSprite("ConnectionPanelScrew");
            if (screwSprite != null)
            {
                float maxDim = Math.Max(1f, Math.Max(screwSprite.size.X, screwSprite.size.Y));
                float spriteScale = diameter / maxDim;
                Vector2 origin = screwSprite.Origin;

                if (shadowOffsetPx > 0.05f)
                {
                    screwSprite.Draw(
                        sb,
                        center + new Vector2(shadowOffsetPx * 0.72f, shadowOffsetPx),
                        Color.Black * 0.55f,
                        origin,
                        rotate: rotation,
                        scale: spriteScale);
                }

                screwSprite.Draw(
                    sb,
                    center,
                    tint,
                    origin,
                    rotate: rotation,
                    scale: spriteScale);
                return;
            }

            EnsureTextures();
            float r = diameter * 0.5f;
            DrawFilledCircle(sb, center, r + 0.6f, new Color(12, 15, 18, 255));
            DrawFilledCircle(sb, center, r, tint);
            if (_pixelTex != null && !_pixelTex.IsDisposed)
            {
                Color slotCol = new Color(22, 26, 30, 255);
                float slotLen = r * 1.4f;
                float slotThick = Math.Max(1.1f, r * 0.25f);
                sb.Draw(_pixelTex, center, null, slotCol, rotation, new Vector2(0.5f, 0.5f), new Vector2(slotLen, slotThick), SpriteEffects.None, 0f);
                sb.Draw(_pixelTex, center, null, slotCol, rotation + MathHelper.PiOver2, new Vector2(0.5f, 0.5f), new Vector2(slotLen, slotThick), SpriteEffects.None, 0f);
            }
        }

        public static void DrawChassisCornerBolts(SpriteBatch sb, Rectangle boxRect, float scale)
        {
            DrawChassisCornerBolts(sb, boxRect, scale, Math.Max(9.5f, 11.2f * scale), Math.Max(6f, 7.5f * scale));
        }

        public static void DrawChassisCornerBolts(
            SpriteBatch sb,
            Rectangle boxRect,
            float scale,
            float diameterPx,
            float insetPx)
        {
            float clampedInset = Math.Min(insetPx, Math.Min(boxRect.Width, boxRect.Height) * 0.25f);
            Color tint = new Color(205, 212, 210, 255);
            float shadow = Math.Max(0.8f, 1.0f * scale);

            DrawVanillaScrew(sb, new Vector2(boxRect.Left + clampedInset, boxRect.Top + clampedInset), diameterPx, CornerBoltAngles[0], tint, shadow);
            DrawVanillaScrew(sb, new Vector2(boxRect.Right - clampedInset, boxRect.Top + clampedInset), diameterPx, CornerBoltAngles[1], tint, shadow);
            DrawVanillaScrew(sb, new Vector2(boxRect.Left + clampedInset, boxRect.Bottom - clampedInset), diameterPx, CornerBoltAngles[2], tint, shadow);
            DrawVanillaScrew(sb, new Vector2(boxRect.Right - clampedInset, boxRect.Bottom - clampedInset), diameterPx, CornerBoltAngles[3], tint, shadow);
        }

        public static void DrawIndicatorLed(
            SpriteBatch sb,
            Vector2 center,
            float diameter,
            Color color,
            bool lit,
            float glowAlpha = 0f)
        {
            EnsureTextures();
            int d = Math.Max(10, (int)MathF.Round(diameter));
            var box = new Rectangle(
                (int)MathF.Round(center.X - d * 0.5f),
                (int)MathF.Round(center.Y - d * 0.5f),
                d,
                d);

            DrawFilledCircle(sb, center, d * 0.49f, Color.Black * 0.45f);

            if (lit && glowAlpha > 0.02f)
            {
                DrawSoftGlow(sb, center, d * 1.15f, color * Math.Clamp(glowAlpha * 1.55f, 0f, 0.72f));
            }

            string styleName;
            Color litTint = Color.White;
            if (color == MinigameRenderHelpers.CriticalRed)
            {
                styleName = "IndicatorLightRed";
            }
            else if (color == MinigameRenderHelpers.AmberAlert)
            {
                styleName = "IndicatorLightYellow";
            }
            else if (color == MinigameRenderHelpers.NominalGreen)
            {
                styleName = "IndicatorLightGreen";
            }
            else
            {
                styleName = "IndicatorLightGreen";
                litTint = Color.Lerp(Color.White, color, 0.55f);
            }

            GUIComponent.ComponentState state = lit
                ? GUIComponent.ComponentState.Selected
                : GUIComponent.ComponentState.None;

            if (!MinigameRenderHelpers.DrawStyleSpriteFit(sb, styleName, box, state, lit ? litTint : Color.White))
            {
                MinigameRenderHelpers.DrawStatusLed(sb, center, d * 0.38f, color, lit);
            }
        }

        public static Vector2 ComputeFailureShake(float elapsed, float duration, float scale, int seed = 0)
        {
            if (duration <= 0.001f || elapsed <= 0f || elapsed >= duration)
            {
                return Vector2.Zero;
            }

            float p = elapsed / duration;
            float env = MathF.Exp(-p * 5.6f) * (1f - p * 0.35f);
            float amp = 4.6f * scale * env;

            float x = MathF.Sin(elapsed * 98f + seed * 1.7f) + 0.45f * MathF.Cos(elapsed * 163f + seed * 3.1f);
            float y = MathF.Cos(elapsed * 87f + seed * 2.3f) + 0.35f * MathF.Sin(elapsed * 149f + seed * 0.9f);
            return new Vector2(x * amp * 0.7f, y * amp * 0.55f);
        }

        public static void DrawFailureFlashOverlay(SpriteBatch sb, Rectangle rect, float normalizedProgress, float scale)
        {
            float p = Math.Clamp(normalizedProgress, 0f, 1f);
            float strobe = 0.52f + 0.48f * MathF.Cos(p * MathF.PI * 5f);
            float decay = 1f - p * 0.78f;

            float fillAlpha = 0.24f * decay * strobe;
            GUI.DrawRectangle(sb, rect, MinigameRenderHelpers.CriticalRed * fillAlpha, isFilled: true);

            float borderAlpha = Math.Clamp(0.92f * decay * (0.45f + 0.55f * strobe), 0f, 1f);
            Color borderCol = Color.Lerp(MinigameRenderHelpers.CriticalRed, MinigameRenderHelpers.AmberAlert, strobe * 0.35f) * borderAlpha;

            int thickness = Math.Max(2, (int)MathF.Round(2f * scale));
            for (int i = 0; i < thickness; i++)
            {
                var r = new Rectangle(rect.X + i, rect.Y + i, Math.Max(1, rect.Width - i * 2), Math.Max(1, rect.Height - i * 2));
                GUI.DrawRectangle(sb, r, borderCol, isFilled: false);
            }
        }

        public static void DrawElectricArc(
            SpriteBatch sb,
            Vector2 start,
            Vector2 end,
            float thickness,
            Color color,
            int segments,
            int seed,
            float jitterAmount)
        {
            EnsureTextures();
            if (_pixelTex == null || _pixelTex.IsDisposed)
            {
                return;
            }

            Vector2 dir = end - start;
            float dist = dir.Length();
            if (!float.IsFinite(dist) || dist < 1f)
            {
                return;
            }

            int clampedSegs = Math.Clamp(segments, 3, 16);
            Vector2 normal = new Vector2(-dir.Y, dir.X) / dist;
            Color glowColor = color * 0.38f;
            Color coreColor = Color.Lerp(color, Color.White, 0.72f);
            Vector2 origin = new Vector2(0f, 0.5f);

            Vector2 prev = start;
            for (int i = 1; i <= clampedSegs; i++)
            {
                float t = i / (float)clampedSegs;
                Vector2 curr = Vector2.Lerp(start, end, t);

                if (i < clampedSegs)
                {
                    float envelope = MathF.Sin(t * MathF.PI);
                    float offset = (Hash01(seed, i * 17 + 3) - 0.5f) * 2f * jitterAmount * envelope;
                    curr += normal * offset;
                }

                Vector2 seg = curr - prev;
                float len = seg.Length();
                if (len > 0.1f)
                {
                    float angle = MathF.Atan2(seg.Y, seg.X);
                    sb.Draw(_pixelTex, prev, null, glowColor, angle, origin, new Vector2(len + 0.6f, thickness * 2.5f), SpriteEffects.None, 0f);
                    sb.Draw(_pixelTex, prev, null, coreColor, angle, origin, new Vector2(len + 0.35f, thickness), SpriteEffects.None, 0f);
                }

                prev = curr;
            }

            DrawSoftGlow(sb, start, thickness * 4.5f, color * 0.45f);
        }

        /// <summary>
        /// Obtém a textura compartilhada da chave de fenda via SharedTextureCache,
        /// removendo fundo branco (se opaco) e calculando a ponta superior esquerda uma única vez.
        /// </summary>
        public static Texture2D? GetOrLoadScrewdriverFrame(string assetPath, out Vector2 tipOrigin)
        {
            tipOrigin = Vector2.Zero;
            Texture2D? tex = SharedTextureCache.GetOrLoad(assetPath, premultiplyAlpha: true);
            if (!SharedTextureCache.IsUsable(tex))
            {
                return null;
            }

            if (SharedTextureCache.TryGetPivot(assetPath, out Vector2 cachedOrigin))
            {
                tipOrigin = cachedOrigin;
                return tex;
            }

            tipOrigin = ProcessCursorSpriteAndTipOrigin(tex!, assetPath);
            SharedTextureCache.SetPivot(assetPath, tipOrigin);
            return tex;
        }

        public static void EnsureScrewdriverCursorLoaded()
        {
            GetOrLoadScrewdriverFrame(AssetManifest.Screwdriver, out _);
            GetOrLoadScrewdriverFrame(AssetManifest.Screwdriver2, out _);
        }

        public static void DrawScrewdriverCursor(
            SpriteBatch sb,
            Rectangle canvasRect,
            Vector2 mousePos,
            float scale,
            float screwAnimTimer)
        {
            if (!canvasRect.Contains(mousePos))
            {
                return;
            }

            Texture2D? tex1 = GetOrLoadScrewdriverFrame(AssetManifest.Screwdriver, out Vector2 origin1);
            Texture2D? tex2 = GetOrLoadScrewdriverFrame(AssetManifest.Screwdriver2, out Vector2 origin2);

            if (tex1 == null && tex2 == null)
            {
                GraphicsDevice? gd = GameMain.Instance?.GraphicsDevice;
                if (gd == null || gd.IsDisposed)
                {
                    return;
                }

                if (_cursorDevice != gd)
                {
                    SafeDispose(_procScrewdriver1);
                    SafeDispose(_procScrewdriver2);
                    _procScrewdriver1 = null;
                    _procScrewdriver2 = null;
                    _cursorDevice = gd;
                }

                _procScrewdriver1 ??= CreateProceduralScrewdriverTexture(gd, rotatedSlot: false);
                _procScrewdriver2 ??= CreateProceduralScrewdriverTexture(gd, rotatedSlot: true);
                tex1 = _procScrewdriver1;
                tex2 = _procScrewdriver2;
                origin1 = ProceduralScrewdriverOrigin;
                origin2 = ProceduralScrewdriverOrigin;
            }

            bool useSecondFrame = screwAnimTimer > 0f && (((int)(screwAnimTimer / 0.065f)) % 2 == 1);
            Texture2D? tex = useSecondFrame ? (tex2 ?? tex1) : (tex1 ?? tex2);

            if (!SharedTextureCache.IsUsable(tex))
            {
                return;
            }

            Vector2 origin = (useSecondFrame && tex2 != null) ? origin2 : origin1;

            Vector2 shaftDir = new Vector2(-0.82f, -0.57f);
            Vector2 animOffset = Vector2.Zero;
            float animRot = 0f;

            if (screwAnimTimer > 0f)
            {
                float thrust = useSecondFrame ? 2.2f * scale : -0.8f * scale;
                animOffset = shaftDir * thrust;
                animRot = useSecondFrame ? -0.04f : 0.03f;
            }

            float spriteScale = (54f * scale) / Math.Max(1, tex!.Width);

            sb.Draw(
                tex,
                mousePos + animOffset + new Vector2(2f * scale, 3.5f * scale),
                null,
                Color.Black * (115f / 255f),
                animRot,
                origin,
                spriteScale,
                SpriteEffects.None,
                0f);

            sb.Draw(
                tex,
                mousePos + animOffset,
                null,
                Color.White,
                animRot,
                origin,
                spriteScale,
                SpriteEffects.None,
                0f);
        }

        private static Vector2 ProcessCursorSpriteAndTipOrigin(Texture2D tex, string assetPath)
        {
            var topLeftTipOrigin = new Vector2(tex.Width * 0.112f, tex.Height * 0.175f);
            if (tex.Format != SurfaceFormat.Color)
            {
                return topLeftTipOrigin;
            }

            try
            {
                int width = tex.Width;
                int height = tex.Height;
                int pixelCount = width * height;
                if (pixelCount <= 0)
                {
                    return topLeftTipOrigin;
                }

                var pixels = new Color[pixelCount];
                tex.GetData(pixels);

                bool alreadyHasAlpha = false;
                for (int i = 0; i < pixelCount; i++)
                {
                    if (pixels[i].A < 250)
                    {
                        alreadyHasAlpha = true;
                        break;
                    }
                }

                if (!alreadyHasAlpha)
                {
                    for (int i = 0; i < pixelCount; i++)
                    {
                        Color c = pixels[i];
                        int minChannel = Math.Min(c.R, Math.Min(c.G, c.B));
                        if (minChannel >= 244)
                        {
                            pixels[i] = Color.Transparent;
                        }
                        else if (minChannel >= 224)
                        {
                            float alpha = 1f - ((minChannel - 224f) / 20f);
                            pixels[i] = new Color(
                                (byte)MathF.Round(c.R * alpha),
                                (byte)MathF.Round(c.G * alpha),
                                (byte)MathF.Round(c.B * alpha),
                                (byte)MathF.Round(alpha * 255f));
                        }
                    }
                    tex.SetData(pixels);
                }

                int minDiag = int.MaxValue;
                for (int y = 0; y < height; y++)
                {
                    int rowOffset = y * width;
                    for (int x = 0; x < width; x++)
                    {
                        if (pixels[rowOffset + x].A > 90)
                        {
                            int diag = x + y;
                            if (diag < minDiag) minDiag = diag;
                        }
                    }
                }

                if (minDiag < int.MaxValue)
                {
                    double sumX = 0.0;
                    double sumY = 0.0;
                    int count = 0;

                    for (int y = 0; y < height; y++)
                    {
                        int rowOffset = y * width;
                        for (int x = 0; x < width; x++)
                        {
                            if (pixels[rowOffset + x].A > 90 && (x + y) <= minDiag + 3)
                            {
                                sumX += x;
                                sumY += y;
                                count++;
                            }
                        }
                    }

                    if (count > 0)
                    {
                        topLeftTipOrigin = new Vector2((float)(sumX / count), (float)(sumY / count));
                    }
                }
            }
            catch (Exception ex)
            {
                ModLog.Error($"Failed to process cursor sprite '{assetPath}'", ex);
            }

            return topLeftTipOrigin;
        }

        private static Texture2D CreateProceduralScrewdriverTexture(GraphicsDevice gd, bool rotatedSlot)
        {
            const int size = 64;
            var tex = new Texture2D(gd, size, size);
            var pixels = new Color[size * size];

            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float t = (x + y) / (float)(2 * (size - 1));
                    float perp = MathF.Abs((x - y) * 0.5f);

                    Color col = Color.Transparent;
                    if (t >= 0.04f && t <= 0.48f)
                    {
                        float maxW = t < 0.14f ? t * 26f + 0.8f : 2.1f;
                        if (perp <= maxW)
                        {
                            col = perp > maxW - 0.8f ? new Color(95, 106, 114, 255) : new Color(198, 210, 218, 255);
                        }
                    }
                    else if (t > 0.48f && t <= 0.56f && perp <= 6.2f)
                    {
                        col = rotatedSlot ? new Color(150, 162, 172, 255) : new Color(195, 206, 214, 255);
                    }
                    else if (t > 0.56f && t <= 0.92f && perp <= 5.2f)
                    {
                        col = perp > 3.8f ? new Color(110, 62, 18, 255) : new Color(224, 152, 42, 255);
                    }

                    pixels[y * size + x] = col;
                }
            }

            tex.SetData(pixels);
            return tex;
        }

        public static void SpawnSparks(SparkParticle[] sparks, Random rng, Vector2 origin, Color baseColor, int count, float scale)
        {
            if (sparks == null || rng == null || count <= 0)
            {
                return;
            }

            int spawned = 0;
            for (int i = 0; i < sparks.Length && spawned < count; i++)
            {
                if (sparks[i].Life <= 0f)
                {
                    double angle = rng.NextDouble() * Math.PI * 2.0;
                    float speed = (float)(35.0 + rng.NextDouble() * 115.0) * scale;
                    float life = (float)(0.18 + rng.NextDouble() * 0.24);

                    sparks[i] = new SparkParticle
                    {
                        Position = origin,
                        Velocity = new Vector2((float)Math.Cos(angle) * speed, (float)Math.Sin(angle) * speed - 25f * scale),
                        Life = life,
                        MaxLife = life,
                        Color = Color.Lerp(baseColor, new Color(240, 215, 175, 255), 0.45f)
                    };
                    spawned++;
                }
            }
        }

        public static void UpdateSparks(SparkParticle[] sparks, float deltaTime)
        {
            if (sparks == null)
            {
                return;
            }

            float dt = float.IsFinite(deltaTime) ? Math.Clamp(deltaTime, 0f, 0.05f) : 0f;
            float drag = MathF.Pow(0.96f, dt * 60f);

            for (int i = 0; i < sparks.Length; i++)
            {
                if (sparks[i].Life > 0f)
                {
                    sparks[i].Life -= dt;
                    sparks[i].Position += sparks[i].Velocity * dt;
                    sparks[i].Velocity.Y += 210f * dt;
                    sparks[i].Velocity *= drag;
                }
            }
        }

        /// <summary>
        /// Desenha 4 rebites circulares simples nos cantos de um painel metálico compacto.
        /// </summary>
        public static void DrawSimpleCornerBolts(SpriteBatch sb, Rectangle boxRect, int inset, float radius)
        {
            float outerR = radius + 0.55f;
            var boltOuter = new Color(24, 30, 36, 255);
            var boltInner = new Color(72, 86, 98, 255);

            var topLeft = new Vector2(boxRect.Left + inset, boxRect.Top + inset);
            var topRight = new Vector2(boxRect.Right - inset, boxRect.Top + inset);
            var botLeft = new Vector2(boxRect.Left + inset, boxRect.Bottom - inset);
            var botRight = new Vector2(boxRect.Right - inset, boxRect.Bottom - inset);

            DrawFilledCircle(sb, topLeft, outerR, boltOuter);
            DrawFilledCircle(sb, topLeft, radius, boltInner);
            DrawFilledCircle(sb, topRight, outerR, boltOuter);
            DrawFilledCircle(sb, topRight, radius, boltInner);
            DrawFilledCircle(sb, botLeft, outerR, boltOuter);
            DrawFilledCircle(sb, botLeft, radius, boltInner);
            DrawFilledCircle(sb, botRight, outerR, boltOuter);
            DrawFilledCircle(sb, botRight, radius, boltInner);
        }

        /// <summary>
        /// Renderiza um passo de traço de osciloscópio a partir de uma polilinha de pontos.
        /// </summary>
        public static void DrawOscilloscopeTracePass(
            SpriteBatch sb,
            ReadOnlySpan<Vector2> points,
            float thickness,
            Color color,
            bool drawEndCaps = false,
            float segmentOverlap = 0.75f)
        {
            if (points.Length < 2)
            {
                return;
            }

            Texture2D? pixel = PixelTexture;
            if (pixel == null || pixel.IsDisposed)
            {
                int intThick = Math.Max(1, (int)MathF.Round(thickness));
                for (int i = 1; i < points.Length; i++)
                {
                    GUI.DrawLine(sb, points[i - 1], points[i], color, intThick);
                }
                return;
            }

            var origin = new Vector2(0f, 0.5f);
            float radius = thickness * 0.5f;
            if (drawEndCaps)
            {
                DrawFilledCircle(sb, points[0], radius, color);
            }

            for (int i = 1; i < points.Length; i++)
            {
                Vector2 a = points[i - 1];
                Vector2 b = points[i];
                Vector2 delta = b - a;
                float len = delta.Length();
                if (len > 0.01f)
                {
                    float angle = MathF.Atan2(delta.Y, delta.X);
                    sb.Draw(pixel, a, null, color, angle, origin, new Vector2(len + segmentOverlap, thickness), SpriteEffects.None, 0f);
                }
            }

            if (drawEndCaps)
            {
                DrawFilledCircle(sb, points[points.Length - 1], radius, color);
            }
        }

        public static void DrawSparks(SpriteBatch sb, SparkParticle[] sparks, float scale)
        {
            if (sparks == null)
            {
                return;
            }

            EnsureTextures();
            for (int i = 0; i < sparks.Length; i++)
            {
                if (sparks[i].Life <= 0f)
                {
                    continue;
                }

                float alpha = Math.Clamp(sparks[i].Life / Math.Max(0.01f, sparks[i].MaxLife), 0f, 1f);
                float radius = 2.0f * scale * alpha + 0.8f;
                DrawSoftGlow(sb, sparks[i].Position, radius * 2.1f, sparks[i].Color * (alpha * 0.52f));
                DrawFilledCircle(sb, sparks[i].Position, radius, sparks[i].Color * alpha);

                if (alpha > 0.4f)
                {
                    DrawFilledCircle(sb, sparks[i].Position, radius * 0.48f, Color.White * (alpha * 0.78f));
                }
            }
        }
    }
}
#endif