#if CLIENT
using System;
using Barotrauma;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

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

        private const int DefaultCurveSegments = 40;

        private static Texture2D? _pixelTex;
        private static Texture2D? _circleTex;

        public static Texture2D? PixelTexture
        {
            get
            {
                EnsureTextures();
                return _pixelTex;
            }
        }

        public static void EnsureTextures()
        {
            GraphicsDevice? gd = GameMain.Instance?.GraphicsDevice;
            if (gd == null)
            {
                return;
            }

            if (_pixelTex == null || _pixelTex.IsDisposed)
            {
                _pixelTex = new Texture2D(gd, 1, 1);
                _pixelTex.SetData(new[] { Color.White });
            }

            if (_circleTex == null || _circleTex.IsDisposed)
            {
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
                        data[y * size + x] = new Color((byte)255, (byte)255, (byte)255, (byte)(alpha * 255f));
                    }
                }

                _circleTex.SetData(data);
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

            int adaptiveSegments = Math.Clamp((int)MathF.Ceiling(approxLengthUnscaled / 3.4f), 10, Math.Max(14, segments));

            // Envelhece levemente a cor base da borracha para integrar à iluminação do submarino
            Color agedJacket = Color.Lerp(jacketColor, new Color(46, 44, 40, 255), 0.14f);

            float outerThickness = thickness + Math.Max(1.8f, 2.0f * scale);
            float shadowThickness = outerThickness + Math.Max(1.4f, 1.5f * scale);

            Color shadowColor = new Color(4, 6, 9, 155);
            Color casingColor = isSelected ? new Color(186, 212, 222, 255) : new Color(12, 14, 16, 255);
            Vector2 shadowOffset = new Vector2(0f, 2.1f * scale);

            // Passo 1: Sombra projetada no chassi
            DrawBezierPass(sb, p0 + shadowOffset, p1 + shadowOffset, p2 + shadowOffset, p3 + shadowOffset, shadowThickness, shadowColor, adaptiveSegments);

            // Passo 2: Borda escura / contorno de seleção
            DrawBezierPass(sb, p0, p1, p2, p3, outerThickness, casingColor, adaptiveSegments);

            // Passo 3: Corpo principal da capa isolante dessaturada
            DrawBezierPass(sb, p0, p1, p2, p3, thickness, agedJacket, adaptiveSegments);

            // Passo 4: Brilho fosco, desgaste de atrito e manchas orgânicas de graxa
            DrawCableWeatheringPass(sb, p0, p1, p2, p3, agedJacket, thickness, safeScale, adaptiveSegments, wearSeed);

            // Ponteira metálica oxidada + núcleo de cobre envelhecido quando o fio está solto
            if (drawLooseFerrule)
            {
                Vector2 tangent = p3 - EvaluateCubicBezier(p0, p1, p2, p3, 0.88f);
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

                // Filamento de cobre levemente oxidado na ponta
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

                // Luva metálica estanhada fosca (ferrule)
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

                // Marca escura de crimpagem no meio da luva
                Vector2 crimpPos = p3 + tangent * (ferruleLen * 0.44f);
                sb.Draw(
                    _pixelTex,
                    crimpPos,
                    null,
                    new Color(34, 38, 42, 210),
                    angle,
                    new Vector2(0f, 0.5f),
                    new Vector2(Math.Max(1.1f, 1.3f * scale), thickness * 0.88f),
                    SpriteEffects.None,
                    0f);

                if (isSelected)
                {
                    DrawFilledCircle(sb, p3, thickness * 1.25f, new Color(88, 185, 205, 65));
                }
            }
        }

        private static void DrawCableWeatheringPass(
            SpriteBatch sb,
            Vector2 p0,
            Vector2 p1,
            Vector2 p2,
            Vector2 p3,
            Color agedJacket,
            float thickness,
            float safeScale,
            int segments,
            int wearSeed)
        {
            if (_pixelTex == null)
            {
                return;
            }

            int clampedSegments = Math.Clamp(segments, 4, 48);
            Span<Vector2> points = stackalloc Vector2[clampedSegments + 1];
            Span<float> cumDistUnscaled = stackalloc float[clampedSegments + 1];

            points[0] = p0;
            cumDistUnscaled[0] = 0f;

            for (int i = 1; i <= clampedSegments; i++)
            {
                float t = i / (float)clampedSegments;
                Vector2 pt = EvaluateCubicBezier(p0, p1, p2, p3, t);
                points[i] = pt;
                cumDistUnscaled[i] = cumDistUnscaled[i - 1] + Vector2.Distance(points[i - 1], pt) / safeScale;
            }

            float totalLengthUnscaled = cumDistUnscaled[clampedSegments];
            if (totalLengthUnscaled <= 0.5f)
            {
                return;
            }

            float shortWireFactor = Math.Clamp((totalLengthUnscaled - 14f) / 48f, 0.35f, 1f);

            Color baseSheenColor = Color.Lerp(agedJacket, new Color(204, 198, 188, 255), 0.22f);
            Color baseScuffColor = Color.Lerp(agedJacket, new Color(164, 158, 148, 255), 0.25f);
            float sheenThickness = Math.Max(1.0f, thickness * 0.20f);
            Vector2 sheenOffset = new Vector2(0f, -thickness * 0.20f);

            for (int i = 0; i < clampedSegments; i++)
            {
                Vector2 a = points[i];
                Vector2 b = points[i + 1];
                Vector2 delta = b - a;
                float segLenPx = delta.Length();
                if (segLenPx <= 0.05f)
                {
                    continue;
                }

                float angle = MathF.Atan2(delta.Y, delta.X);
                Vector2 normal = new Vector2(-delta.Y, delta.X) / segLenPx;

                float distFromStart = (cumDistUnscaled[i] + cumDistUnscaled[i + 1]) * 0.5f;
                float distFromEnd = Math.Max(0f, totalLengthUnscaled - distFromStart);

                // Ruído de 3 oitavas + envelope para alternar trechos limpos e manchas de manuseio
                float nLong = SampleSmoothNoise1D(distFromStart * 0.021f, wearSeed);
                float nMed = SampleSmoothNoise1D(distFromStart * 0.066f, wearSeed + 71);
                float nFine = SampleSmoothNoise1D(distFromStart * 0.160f, wearSeed + 149);
                float smearSignal = nLong * 0.56f + nMed * 0.30f + nFine * 0.14f;

                float zoneMask = SmoothStep(0.30f, 0.64f, SampleSmoothNoise1D(distFromStart * 0.011f, wearSeed + 503));
                float bodyGrease = SmoothStep(0.51f, 0.78f, smearSignal) * zoneMask * MathHelper.Lerp(0.55f, 1.0f, shortWireFactor);

                // Acúmulo discreto próximo aos prensa-cabos e bornes
                float nearStart = 1f - Math.Clamp(distFromStart / 9.0f, 0f, 1f);
                float nearEnd = 1f - Math.Clamp(distFromEnd / 9.0f, 0f, 1f);
                float endGrease = Math.Max(nearStart * nearStart, nearEnd * nearEnd) * 0.30f * shortWireFactor;

                float greaseIntensity = Math.Clamp(bodyGrease + endGrease, 0f, 1f);

                // 1. Brilho fosco contínuo da borracha (atenuado onde há graxa)
                float sheenFade = 1f - greaseIntensity * 0.75f;
                if (sheenFade > 0.08f)
                {
                    sb.Draw(
                        _pixelTex,
                        a + sheenOffset,
                        null,
                        baseSheenColor * (0.34f * sheenFade),
                        angle,
                        new Vector2(0f, 0.5f),
                        new Vector2(segLenPx + 0.12f, sheenThickness),
                        SpriteEffects.None,
                        0f);
                }

                // 2. Desgaste leve de atrito na borracha em trechos secos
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
                        new Vector2(0f, 0.5f),
                        new Vector2(segLenPx + 0.12f, thickness * 0.42f),
                        SpriteEffects.None,
                        0f);
                }

                // 3. Filme orgânico de graxa/óleo (assimétrico e sem escurecer o fio em excesso)
                if (greaseIntensity > 0.03f)
                {
                    float lateralDrift = (SampleSmoothNoise1D(distFromStart * 0.052f, wearSeed + 311) - 0.5f) * thickness * 0.34f * (1f - endGrease);
                    float greaseThickness = thickness * MathHelper.Lerp(0.46f, 0.86f, greaseIntensity);
                    byte greaseAlpha = (byte)MathF.Round(greaseIntensity * 72f);
                    Color greaseColor = new Color((byte)20, (byte)17, (byte)14, greaseAlpha);

                    sb.Draw(
                        _pixelTex,
                        a + normal * lateralDrift,
                        null,
                        greaseColor,
                        angle,
                        new Vector2(0f, 0.5f),
                        new Vector2(segLenPx + 0.12f, greaseThickness),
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

        public static void DrawChassisCornerBolts(SpriteBatch sb, Rectangle boxRect, float scale)
        {
            EnsureTextures();
            int inset = Math.Max(4, (int)MathF.Round(6f * scale));
            float r = 2.2f * scale;
            Color boltCol = new Color(64, 78, 88, 255);

            DrawFilledCircle(sb, new Vector2(boxRect.Left + inset, boxRect.Top + inset), r, boltCol);
            DrawFilledCircle(sb, new Vector2(boxRect.Right - inset, boxRect.Top + inset), r, boltCol);
            DrawFilledCircle(sb, new Vector2(boxRect.Left + inset, boxRect.Bottom - inset), r, boltCol);
            DrawFilledCircle(sb, new Vector2(boxRect.Right - inset, boxRect.Bottom - inset), r, boltCol);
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
            for (int i = 0; i < sparks.Length; i++)
            {
                if (sparks[i].Life > 0f)
                {
                    sparks[i].Life -= deltaTime;
                    sparks[i].Position += sparks[i].Velocity * deltaTime;
                    sparks[i].Velocity.Y += 210f * deltaTime;
                    sparks[i].Velocity *= 0.96f;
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
                DrawFilledCircle(sb, sparks[i].Position, 2.0f * scale * alpha + 0.8f, sparks[i].Color * alpha);
            }
        }
    }
}
#endif