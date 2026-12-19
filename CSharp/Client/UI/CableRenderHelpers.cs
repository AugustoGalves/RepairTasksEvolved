#if CLIENT
using System;
using System.IO;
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

        private const int DefaultCurveSegments = 48;
        private const int MaxCurveSegments = 64;

        private static readonly float[] CornerBoltAngles = { 0.18f, -0.78f, 1.12f, -0.34f };

        private static GraphicsDevice? _cachedDevice;
        private static Texture2D? _pixelTex;
        private static Texture2D? _circleTex;

        private static GraphicsDevice? _cursorDevice;
        private static Texture2D? _screwdriverTex1;
        private static Texture2D? _screwdriverTex2;
        private static Vector2 _screwdriverOrigin1;
        private static Vector2 _screwdriverOrigin2;
        private static bool _cursorTexturesAttempted;

        public static Texture2D? PixelTexture
        {
            get
            {
                EnsureTextures();
                return _pixelTex;
            }
        }

        public static bool HasScrewdriverCursorTextures()
        {
            EnsureScrewdriverCursorLoaded();
            return (_screwdriverTex1 != null && !_screwdriverTex1.IsDisposed) ||
                   (_screwdriverTex2 != null && !_screwdriverTex2.IsDisposed);
        }

        public static void EnsureTextures()
        {
            GraphicsDevice? gd = GameMain.Instance?.GraphicsDevice;
            if (gd == null || gd.IsDisposed)
            {
                return;
            }

            bool deviceChanged = _cachedDevice != gd;
            _cachedDevice = gd;

            if (deviceChanged || _pixelTex == null || _pixelTex.IsDisposed)
            {
                SafeDispose(_pixelTex);
                _pixelTex = new Texture2D(gd, 1, 1);
                _pixelTex.SetData(new[] { Color.White });
            }

            if (deviceChanged || _circleTex == null || _circleTex.IsDisposed)
            {
                SafeDispose(_circleTex);
                const int size = 32;
                _circleTex = new Texture2D(gd, size, size);
                var data = new Color[size * size];
                float center = (size - 1) * 0.5f;
                float maxR = size * 0.5f - 1f;

                for (int y = 0; y < size; y++)
                {
                    for (int x = 0; x < size; x++)
                    {
                        float dist = Vector2.Distance(new Vector2(x, y), new Vector2(center, center));
                        float alpha = Math.Clamp(maxR - dist + 0.5f, 0f, 1f);
                        byte a = (byte)MathF.Round(alpha * 255f);
                        data[y * size + x] = new Color(a, a, a, a);
                    }
                }

                _circleTex.SetData(data);
            }
        }

        private static void SafeDispose(Texture2D? tex)
        {
            if (tex == null || tex.IsDisposed) return;
            try
            {
                tex.Dispose();
            }
            catch
            {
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

        /// <summary>
        /// Vetor unitário apontando da ponta final do cabo em direção ao ponto de chegada (p3).
        /// </summary>
        public static Vector2 ComputeEndTangent(Vector2 p0, Vector2 p1, Vector2 p2, Vector2 p3)
        {
            Vector2 tangent = p3 - EvaluateCubicBezier(p0, p1, p2, p3, 0.90f);
            if (tangent.LengthSquared() < 0.0001f) tangent = p3 - p2;
            if (tangent.LengthSquared() < 0.0001f) tangent = p3 - p0;
            if (tangent.LengthSquared() < 0.0001f) return Vector2.UnitX;
            tangent.Normalize();
            return tangent;
        }

        /// <summary>
        /// Vetor unitário apontando para fora da saída inicial (p0) ao longo da curva.
        /// </summary>
        public static Vector2 ComputeStartTangent(Vector2 p0, Vector2 p1, Vector2 p2, Vector2 p3)
        {
            Vector2 tangent = EvaluateCubicBezier(p0, p1, p2, p3, 0.10f) - p0;
            if (tangent.LengthSquared() < 0.0001f) tangent = p1 - p0;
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
            if (_pixelTex == null || _circleTex == null)
            {
                return;
            }

            float safeScale = Math.Max(0.25f, scale);
            float approxLengthUnscaled = (
                Vector2.Distance(p0, p1) +
                Vector2.Distance(p1, p2) +
                Vector2.Distance(p2, p3)) / safeScale;

            int maxSegs = Math.Clamp(segments, 14, MaxCurveSegments);
            int adaptiveSegments = Math.Clamp((int)MathF.Ceiling(approxLengthUnscaled / 3.2f), 10, maxSegs);

            // Amostra a curva Bézier uma única vez para reutilizar em todas as passadas.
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
                segLengths[i - 1] = segLen;
                segAngles[i - 1] = segLen > 0.05f ? MathF.Atan2(delta.Y, delta.X) : 0f;
                cumDistUnscaled[i] = cumDistUnscaled[i - 1] + segLen / safeScale;
            }

            // Envelhece levemente a cor base da borracha para integrar à iluminação do submarino.
            Color agedJacket = Color.Lerp(jacketColor, new Color(46, 44, 40, 255), 0.14f);

            float outerThickness = thickness + Math.Max(1.8f, 2.0f * scale);
            float shadowThickness = outerThickness + Math.Max(1.4f, 1.5f * scale);

            Color shadowColor = new Color(4, 6, 9) * (155f / 255f);
            Color casingColor = isSelected ? new Color(186, 212, 222, 255) : new Color(12, 14, 16, 255);
            Vector2 shadowOffset = new Vector2(0f, 2.1f * scale);

            // Passo 1: Sombra projetada no chassi.
            DrawSampledPass(sb, points, segLengths, segAngles, shadowOffset, shadowThickness, shadowColor);

            // Passo 2: Borda escura / contorno de seleção.
            DrawSampledPass(sb, points, segLengths, segAngles, Vector2.Zero, outerThickness, casingColor);

            // Passo 3: Corpo principal da capa isolante dessaturada.
            DrawSampledPass(sb, points, segLengths, segAngles, Vector2.Zero, thickness, agedJacket);

            // Passo 4: Brilho fosco, desgaste de atrito e manchas orgânicas de graxa.
            DrawCableWeatheringPass(sb, points, segLengths, segAngles, cumDistUnscaled, agedJacket, thickness, wearSeed);

            // Ponteira metálica oxidada + núcleo de cobre envelhecido quando o fio está solto.
            if (drawLooseFerrule)
            {
                Vector2 tangent = points[adaptiveSegments] - points[Math.Max(0, adaptiveSegments - 2)];
                if (tangent.LengthSquared() < 0.0001f)
                {
                    tangent = p3 - p2;
                }
                if (tangent.LengthSquared() < 0.0001f)
                {
                    tangent = Vector2.UnitX;
                }
                else
                {
                    tangent.Normalize();
                }

                float angle = MathF.Atan2(tangent.Y, tangent.X);
                float ferruleLen = 5.8f * scale;
                float copperLen = 3.5f * scale;

                // Filamento de cobre levemente oxidado na ponta.
                Vector2 copperStart = p3 + tangent * (ferruleLen * 0.75f);
                sb.Draw(
                    _pixelTex,
                    copperStart,
                    null,
                    new Color(168, 102, 54, 255),
                    angle,
                    new Vector2(0f, 0.5f),
                    new Vector2(copperLen, thickness * 0.54f),
                    SpriteEffects.None,
                    0f);

                // Luva metálica estanhada fosca (ferrule).
                sb.Draw(
                    _pixelTex,
                    p3,
                    null,
                    new Color(134, 142, 146, 255),
                    angle,
                    new Vector2(0f, 0.5f),
                    new Vector2(ferruleLen, thickness * 0.86f),
                    SpriteEffects.None,
                    0f);

                // Marca escura de crimpagem no meio da luva.
                Vector2 crimpPos = p3 + tangent * (ferruleLen * 0.44f);
                sb.Draw(
                    _pixelTex,
                    crimpPos,
                    null,
                    new Color(34, 38, 42) * (210f / 255f),
                    angle,
                    new Vector2(0f, 0.5f),
                    new Vector2(Math.Max(1.1f, 1.3f * scale), thickness * 0.88f),
                    SpriteEffects.None,
                    0f);

                if (isSelected)
                {
                    DrawFilledCircle(sb, p3, thickness * 1.25f, new Color(88, 185, 205) * (65f / 255f));
                }
            }
        }

        /// <summary>
        /// Soquete metálico circular embutido sob o parafuso (lembra os bornes vazios do painel vanilla).
        /// </summary>
        public static void DrawTerminalSocketRing(SpriteBatch sb, Vector2 center, float screwDiameter, float scale)
        {
            EnsureTextures();
            float outerR = screwDiameter * 0.56f;
            float bezelR = screwDiameter * 0.48f;
            float holeR = screwDiameter * 0.34f;

            DrawFilledCircle(sb, center + new Vector2(0f, 0.8f * scale), outerR, Color.Black * 0.52f);
            DrawFilledCircle(sb, center, outerR, new Color(18, 22, 24, 255));
            DrawFilledCircle(sb, center, bezelR, new Color(92, 98, 100, 255));
            DrawFilledCircle(sb, center, holeR, new Color(10, 12, 14, 255));
        }

        /// <summary>
        /// Bota/luva nervurada de alívio de tensão e anel olhal sob a cabeça do parafuso, no estilo do painel vanilla.
        /// Desenhe logo após o cabo conectado e antes de DrawVanillaScrew.
        /// </summary>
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
            if (_pixelTex == null)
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

            Color bodyOutline = new Color(14, 17, 19, 255);
            Color bodyCore = new Color(40, 44, 48, 255);
            Color ribBase = new Color(108, 114, 118, 255);
            Color ribHighlight = new Color(152, 160, 166, 200);
            Color ribGroove = new Color(16, 19, 22, 240);

            if (tintOverride.HasValue)
            {
                ribBase = Color.Lerp(ribBase, tintOverride.Value, 0.38f);
                bodyCore = Color.Lerp(bodyCore, tintOverride.Value, 0.22f);
            }

            // 1. Olhal / arruela escura assentada diretamente abaixo do parafuso.
            DrawFilledCircle(sb, screwCenter + new Vector2(0f, 0.7f * scale), screwRadius * 0.98f, new Color(12, 15, 18, 245));
            DrawFilledCircle(sb, screwCenter, screwRadius * 0.88f, ribBase);

            // 2. Corpo da luva alinhado exatamente à tangente de chegada do cabo.
            Vector2 bootMid = screwCenter - dir * (startBack + bootLen * 0.5f);
            float baseW = wireThickness * 1.24f;
            sb.Draw(_pixelTex, bootMid + new Vector2(0f, 1.2f * scale), null, Color.Black * 0.48f, angle, centerOrigin, new Vector2(bootLen + 1.5f * scale, baseW + 1.4f * scale), SpriteEffects.None, 0f);
            sb.Draw(_pixelTex, bootMid, null, bodyOutline, angle, centerOrigin, new Vector2(bootLen + 1.2f * scale, baseW + 1.2f * scale), SpriteEffects.None, 0f);
            sb.Draw(_pixelTex, bootMid, null, bodyCore, angle, centerOrigin, new Vector2(bootLen, wireThickness * 1.00f), SpriteEffects.None, 0f);

            // 3. Três nervuras metálicas/borracha em relevo decrescendo na direção do cabo.
            float[] fracPositions = { 0.22f, 0.52f, 0.80f };
            float[] widthFactors = { 1.52f, 1.38f, 1.24f };
            for (int i = 0; i < fracPositions.Length; i++)
            {
                float d = startBack + bootLen * fracPositions[i];
                Vector2 ribPos = screwCenter - dir * d;
                float ribW = wireThickness * widthFactors[i];

                // Ranhura escura atrás da nervura.
                Vector2 groovePos = ribPos - dir * (ribThick * 0.75f);
                sb.Draw(_pixelTex, groovePos, null, ribGroove, angle, centerOrigin, new Vector2(Math.Max(0.9f, ribThick * 0.6f), ribW * 0.90f), SpriteEffects.None, 0f);

                // Nervura principal.
                sb.Draw(_pixelTex, ribPos, null, bodyOutline, angle, centerOrigin, new Vector2(ribThick + 1.0f * scale, ribW + 0.9f * scale), SpriteEffects.None, 0f);
                sb.Draw(_pixelTex, ribPos, null, ribBase, angle, centerOrigin, new Vector2(ribThick, ribW), SpriteEffects.None, 0f);

                // Filete de luz na borda voltada ao parafuso.
                Vector2 hiPos = ribPos + dir * (ribThick * 0.24f);
                sb.Draw(_pixelTex, hiPos, null, ribHighlight, angle, centerOrigin, new Vector2(Math.Max(0.8f, ribThick * 0.30f), ribW * 0.88f), SpriteEffects.None, 0f);
            }

            // 4. Colar final abraçando a capa do fio.
            Vector2 collarPos = screwCenter - dir * (startBack + bootLen);
            sb.Draw(_pixelTex, collarPos, null, bodyOutline, angle, centerOrigin, new Vector2(Math.Max(1.6f, 2.0f * scale), wireThickness * 1.22f), SpriteEffects.None, 0f);
            sb.Draw(_pixelTex, collarPos, null, new Color(76, 82, 86, 255), angle, centerOrigin, new Vector2(Math.Max(1.0f, 1.2f * scale), wireThickness * 1.08f), SpriteEffects.None, 0f);
        }

        /// <summary>
        /// Pequeno prensa-cabo / colar escuro no ponto de saída do fio à esquerda.
        /// </summary>
        public static void DrawWireEntryCollar(
            SpriteBatch sb,
            Vector2 exitPos,
            Vector2 exitDir,
            float wireThickness,
            float scale)
        {
            EnsureTextures();
            if (_pixelTex == null) return;

            Vector2 dir = exitDir;
            if (dir.LengthSquared() < 0.0001f) dir = Vector2.UnitX;
            else dir.Normalize();

            float angle = MathF.Atan2(dir.Y, dir.X);
            Vector2 centerOrigin = new Vector2(0.5f, 0.5f);
            float collarLen = Math.Max(2.8f, 3.6f * scale);
            Vector2 pos = exitPos + dir * (collarLen * 0.35f);

            sb.Draw(_pixelTex, pos, null, new Color(12, 15, 18, 255), angle, centerOrigin, new Vector2(collarLen + 1.2f * scale, wireThickness * 1.48f), SpriteEffects.None, 0f);
            sb.Draw(_pixelTex, pos, null, new Color(78, 86, 92, 255), angle, centerOrigin, new Vector2(collarLen, wireThickness * 1.24f), SpriteEffects.None, 0f);
            sb.Draw(_pixelTex, pos + dir * (collarLen * 0.25f), null, new Color(128, 138, 144, 190), angle, centerOrigin, new Vector2(Math.Max(0.8f, 1.0f * scale), wireThickness * 1.12f), SpriteEffects.None, 0f);
        }

        /// <summary>
        /// Contorno circular leve (útil para anel de alvo ao arrastar cabo sobre um parafuso livre).
        /// </summary>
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
            if (_pixelTex == null) return;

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
                    sb.Draw(_pixelTex, prev, null, color, MathF.Atan2(delta.Y, delta.X), origin, new Vector2(len + 0.5f, width), SpriteEffects.None, 0f);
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
            Color color)
        {
            if (_pixelTex == null || _circleTex == null || points.Length < 2)
            {
                return;
            }

            float capRadius = thickness * 0.5f;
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
                    new Vector2(len + 0.35f, thickness),
                    SpriteEffects.None,
                    0f);

                DrawFilledCircle(sb, points[i + 1] + offset, capRadius, color);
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
            if (_pixelTex == null || segLengths.Length == 0)
            {
                return;
            }

            float totalLengthUnscaled = cumDistUnscaled[segLengths.Length];
            if (totalLengthUnscaled <= 0.5f)
            {
                return;
            }

            float shortWireFactor = Math.Clamp((totalLengthUnscaled - 14f) / 48f, 0.35f, 1f);

            Color baseSheenColor = Color.Lerp(agedJacket, new Color(204, 198, 188, 255), 0.22f);
            Color baseScuffColor = Color.Lerp(agedJacket, new Color(164, 158, 148, 255), 0.25f);
            Color baseGreaseRgb = new Color(20, 17, 14);
            float sheenThickness = Math.Max(1.0f, thickness * 0.20f);
            Vector2 sheenOffset = new Vector2(0f, -thickness * 0.20f);
            Vector2 origin = new Vector2(0f, 0.5f);

            for (int i = 0; i < segLengths.Length; i++)
            {
                float segLenPx = segLengths[i];
                if (segLenPx <= 0.05f)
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
                float endGrease = Math.Max(nearStart * nearStart, nearEnd * nearEnd) * 0.30f * shortWireFactor;

                float greaseIntensity = Math.Clamp(bodyGrease + endGrease, 0f, 1f);

                // 1. Brilho fosco contínuo da borracha.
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
                        new Vector2(segLenPx + 0.35f, sheenThickness),
                        SpriteEffects.None,
                        0f);
                }

                // 2. Desgaste leve de atrito em trechos secos.
                float scuffSignal = SampleSmoothNoise1D(distFromStart * 0.045f, wearSeed + 193);
                float scuffIntensity = SmoothStep(0.58f, 0.84f, scuffSignal) * (1f - greaseIntensity * 0.85f);
                if (scuffIntensity > 0.05f)
                {
                    sb.Draw(
                        _pixelTex,
                        a,
                        null,
                        baseScuffColor * (0.30f * scuffIntensity),
                        angle,
                        origin,
                        new Vector2(segLenPx + 0.35f, thickness * 0.42f),
                        SpriteEffects.None,
                        0f);
                }

                // 3. Filme orgânico de graxa/óleo (alpha pré-multiplicado).
                if (greaseIntensity > 0.03f)
                {
                    float lateralDrift = (SampleSmoothNoise1D(distFromStart * 0.052f, wearSeed + 311) - 0.5f) * thickness * 0.34f * (1f - endGrease);
                    float greaseThickness = thickness * MathHelper.Lerp(0.46f, 0.86f, greaseIntensity);
                    float greaseAlpha = greaseIntensity * (72f / 255f);

                    sb.Draw(
                        _pixelTex,
                        a + normal * lateralDrift,
                        null,
                        baseGreaseRgb * greaseAlpha,
                        angle,
                        origin,
                        new Vector2(segLenPx + 0.35f, greaseThickness),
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

        public static void DrawBezierPass(
            SpriteBatch sb,
            Vector2 p0,
            Vector2 p1,
            Vector2 p2,
            Vector2 p3,
            float thickness,
            Color color,
            int segments = DefaultCurveSegments)
        {
            if (_pixelTex == null || _circleTex == null)
            {
                return;
            }

            Vector2 prev = p0;
            DrawFilledCircle(sb, prev, thickness * 0.5f, color);

            for (int step = 1; step <= segments; step++)
            {
                float t = step / (float)segments;
                Vector2 curr = EvaluateCubicBezier(p0, p1, p2, p3, t);
                Vector2 delta = curr - prev;
                float len = delta.Length();

                if (len > 0.05f)
                {
                    float angle = MathF.Atan2(delta.Y, delta.X);
                    sb.Draw(
                        _pixelTex,
                        prev,
                        null,
                        color,
                        angle,
                        new Vector2(0f, 0.5f),
                        new Vector2(len + 0.35f, thickness),
                        SpriteEffects.None,
                        0f);

                    DrawFilledCircle(sb, curr, thickness * 0.5f, color);
                }

                prev = curr;
            }
        }

        public static void DrawFilledCircle(SpriteBatch sb, Vector2 center, float radius, Color color)
        {
            if (_circleTex == null || radius <= 0.1f)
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
        /// Desenha o parafuso vanilla ConnectionPanelScrew (45x45) do style.xml com escala, rotação e sombra opcional.
        /// </summary>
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

            // Fallback discreto caso o estilo vanilla não esteja carregado.
            EnsureTextures();
            float r = diameter * 0.5f;
            DrawFilledCircle(sb, center, r + 0.6f, new Color(12, 15, 18, 255));
            DrawFilledCircle(sb, center, r, tint);
            if (_pixelTex != null)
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
            Color tint = new Color(205, 212, 216, 255);
            float shadow = Math.Max(0.8f, 1.0f * scale);

            DrawVanillaScrew(sb, new Vector2(boxRect.Left + clampedInset, boxRect.Top + clampedInset), diameterPx, CornerBoltAngles[0], tint, shadow);
            DrawVanillaScrew(sb, new Vector2(boxRect.Right - clampedInset, boxRect.Top + clampedInset), diameterPx, CornerBoltAngles[1], tint, shadow);
            DrawVanillaScrew(sb, new Vector2(boxRect.Left + clampedInset, boxRect.Bottom - clampedInset), diameterPx, CornerBoltAngles[2], tint, shadow);
            DrawVanillaScrew(sb, new Vector2(boxRect.Right - clampedInset, boxRect.Bottom - clampedInset), diameterPx, CornerBoltAngles[3], tint, shadow);
        }

        /// <summary>
        /// Desenha os LEDs vanilla IndicatorLight* do style.xml em tamanho exato e com brilho suave opcional.
        /// </summary>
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

            // Base embutida discreta para assentar melhor o bezel do LED no chassi escuro.
            DrawFilledCircle(sb, center, d * 0.52f, Color.Black * 0.40f);

            if (lit && glowAlpha > 0.02f)
            {
                DrawFilledCircle(sb, center, d * 0.72f, color * glowAlpha);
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
            if (_pixelTex == null)
            {
                return;
            }

            Vector2 dir = end - start;
            float dist = dir.Length();
            if (dist < 1f)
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
                    sb.Draw(_pixelTex, prev, null, glowColor, angle, origin, new Vector2(len + 0.8f, thickness * 2.6f), SpriteEffects.None, 0f);
                    sb.Draw(_pixelTex, prev, null, coreColor, angle, origin, new Vector2(len + 0.5f, thickness), SpriteEffects.None, 0f);
                }

                prev = curr;
            }
        }

        public static void EnsureScrewdriverCursorLoaded()
        {
            GraphicsDevice? gd = GameMain.Instance?.GraphicsDevice;
            if (gd == null || gd.IsDisposed)
            {
                return;
            }

            if (_cursorTexturesAttempted &&
                _cursorDevice == gd &&
                _screwdriverTex1 != null && !_screwdriverTex1.IsDisposed &&
                _screwdriverTex2 != null && !_screwdriverTex2.IsDisposed)
            {
                return;
            }

            if (_cursorDevice != gd)
            {
                SafeDispose(_screwdriverTex1);
                SafeDispose(_screwdriverTex2);
                _screwdriverTex1 = null;
                _screwdriverTex2 = null;
            }

            _cursorDevice = gd;
            _cursorTexturesAttempted = true;

            string modRoot = PluginEntry.GetModRootDirectory();
            string? path1 = FindModFile(modRoot, "Screwdriver.png", "Screwdriver_2.png");
            string? path2 = FindModFile(modRoot, "Screwdriver2.png", "Screwdriver2_2.png");

            _screwdriverTex1 = LoadSpriteWithTopLeftTip(gd, path1, out _screwdriverOrigin1);
            _screwdriverTex2 = LoadSpriteWithTopLeftTip(gd, path2, out _screwdriverOrigin2);

            if (_screwdriverTex1 == null || _screwdriverTex2 == null)
            {
                _screwdriverTex1 ??= CreateProceduralScrewdriverTexture(gd, rotatedSlot: false);
                _screwdriverTex2 ??= CreateProceduralScrewdriverTexture(gd, rotatedSlot: true);
                _screwdriverOrigin1 = new Vector2(2f, 2f);
                _screwdriverOrigin2 = new Vector2(2f, 2f);
            }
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

            EnsureScrewdriverCursorLoaded();

            bool useSecondFrame = screwAnimTimer > 0f && (((int)(screwAnimTimer / 0.065f)) % 2 == 1);
            Texture2D? tex = useSecondFrame
                ? (_screwdriverTex2 ?? _screwdriverTex1)
                : (_screwdriverTex1 ?? _screwdriverTex2);

            if (tex == null || tex.IsDisposed)
            {
                return;
            }

            Vector2 origin = useSecondFrame && _screwdriverTex2 != null
                ? _screwdriverOrigin2
                : _screwdriverOrigin1;

            Vector2 shaftDir = new Vector2(-0.82f, -0.57f);
            Vector2 animOffset = Vector2.Zero;
            float animRot = 0f;

            if (screwAnimTimer > 0f)
            {
                float thrust = useSecondFrame ? 2.2f * scale : -0.8f * scale;
                animOffset = shaftDir * thrust;
                animRot = useSecondFrame ? -0.04f : 0.03f;
            }

            float spriteScale = (54f * scale) / Math.Max(1, tex.Width);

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

        private static string? FindModFile(string modRoot, params string[] fileNames)
        {
            if (string.IsNullOrEmpty(modRoot) || !Directory.Exists(modRoot))
            {
                return null;
            }

            foreach (string fileName in fileNames)
            {
                string preferred = Path.Combine(modRoot, "Sprites", "PowerDistributor", fileName);
                if (File.Exists(preferred)) return preferred;

                string secondary = Path.Combine(modRoot, "Sprites", fileName);
                if (File.Exists(secondary)) return secondary;
            }

            foreach (string fileName in fileNames)
            {
                try
                {
                    foreach (string found in Directory.EnumerateFiles(modRoot, fileName, SearchOption.AllDirectories))
                    {
                        return found;
                    }
                }
                catch
                {
                }
            }

            return null;
        }

        private static Texture2D? LoadSpriteWithTopLeftTip(GraphicsDevice gd, string? path, out Vector2 topLeftTipOrigin)
        {
            topLeftTipOrigin = Vector2.Zero;
            if (string.IsNullOrEmpty(path) || !File.Exists(path))
            {
                return null;
            }

            try
            {
                using FileStream fs = File.OpenRead(path);
                Texture2D tex = Texture2D.FromStream(gd, fs);

                int width = tex.Width;
                int height = tex.Height;
                int pixelCount = width * height;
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
                                (byte)(c.R * alpha),
                                (byte)(c.G * alpha),
                                (byte)(c.B * alpha),
                                (byte)(alpha * 255f));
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
                        if (pixels[rowOffset + x].A > 90 && (x + y) < minDiag)
                        {
                            minDiag = x + y;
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

                    topLeftTipOrigin = count > 0
                        ? new Vector2((float)(sumX / count), (float)(sumY / count))
                        : new Vector2(width * 0.112f, height * 0.175f);
                }
                else
                {
                    topLeftTipOrigin = new Vector2(width * 0.112f, height * 0.175f);
                }

                return tex;
            }
            catch (Exception ex)
            {
                DebugConsole.ThrowError($"[RepairTasksEvolved] Failed to load cursor sprite '{path}': {ex.Message}");
                return null;
            }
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

        public static void DrawSparks(SpriteBatch sb, SparkParticle[] sparks, float scale)
        {
            EnsureTextures();
            for (int i = 0; i < sparks.Length; i++)
            {
                if (sparks[i].Life <= 0f)
                {
                    continue;
                }

                float alpha = Math.Clamp(sparks[i].Life / Math.Max(0.01f, sparks[i].MaxLife), 0f, 1f);
                float radius = 2.0f * scale * alpha + 0.8f;
                DrawFilledCircle(sb, sparks[i].Position, radius, sparks[i].Color * alpha);

                if (alpha > 0.4f)
                {
                    DrawFilledCircle(sb, sparks[i].Position, radius * 0.48f, Color.White * (alpha * 0.72f));
                }
            }
        }
    }
}
#endif