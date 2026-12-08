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
            int segments = DefaultCurveSegments)
        {
            EnsureTextures();
            if (_pixelTex == null || _circleTex == null)
            {
                return;
            }

            float outerThickness = thickness + Math.Max(1.8f, 2.0f * scale);
            float shadowThickness = outerThickness + Math.Max(1.4f, 1.5f * scale);
            float highlightThickness = Math.Max(1.3f, thickness * 0.28f);

            Color shadowColor = new Color(5, 8, 12, 140);
            Color casingColor = isSelected ? new Color(220, 245, 255, 255) : new Color(11, 15, 20, 255);
            Color highlightColor = Color.Lerp(jacketColor, Color.White, 0.52f) * 0.75f;

            Vector2 shadowOffset = new Vector2(0f, 2.0f * scale);
            Vector2 highlightOffset = new Vector2(0f, -thickness * 0.22f);

            // Passo 1: Sombra contínua
            DrawBezierPass(sb, p0 + shadowOffset, p1 + shadowOffset, p2 + shadowOffset, p3 + shadowOffset, shadowThickness, shadowColor, segments);

            // Passo 2: Contorno / capa isolante externa
            DrawBezierPass(sb, p0, p1, p2, p3, outerThickness, casingColor, segments);

            // Passo 3: Corpo principal do cabo
            DrawBezierPass(sb, p0, p1, p2, p3, thickness, jacketColor, segments);

            // Passo 4: Brilho especular cilíndrico
            DrawBezierPass(sb, p0 + highlightOffset, p1 + highlightOffset, p2 + highlightOffset, p3 + highlightOffset, highlightThickness, highlightColor, segments);

            // Ponteira metálica estanhada + núcleo de cobre quando o fio está solto
            if (drawLooseFerrule)
            {
                Vector2 tangent = p3 - EvaluateCubicBezier(p0, p1, p2, p3, 0.90f);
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

                // Filamento de cobre exposto na ponta
                Vector2 copperStart = p3 + tangent * (ferruleLen * 0.75f);
                sb.Draw(
                    _pixelTex,
                    copperStart,
                    null,
                    new Color(228, 146, 74, 255),
                    angle,
                    new Vector2(0f, 0.5f),
                    new Vector2(copperLen, thickness * 0.54f),
                    SpriteEffects.None,
                    0f);

                // Luva metálica (ferrule)
                sb.Draw(
                    _pixelTex,
                    p3,
                    null,
                    new Color(188, 202, 212, 255),
                    angle,
                    new Vector2(0f, 0.5f),
                    new Vector2(ferruleLen, thickness * 0.86f),
                    SpriteEffects.None,
                    0f);

                if (isSelected)
                {
                    DrawFilledCircle(sb, p3, thickness * 1.25f, new Color(110, 235, 255, 85));
                }
            }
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
                        Color = Color.Lerp(baseColor, Color.White, 0.45f)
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