#if CLIENT
using System;
using Barotrauma;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using RepairTasksEvolved.Core;

namespace RepairTasksEvolved.Client.UI
{
    /// <summary>
    /// Parte de CableRenderHelpers dedicada a faíscas, rebites simples, traço de osciloscópio e cursor da chave de fenda.
    /// </summary>
    public static partial class CableRenderHelpers
    {
        public struct SparkParticle
        {
            public Vector2 Position;
            public Vector2 Velocity;
            public float Life;
            public float MaxLife;
            public Color Color;
        }

        private static GraphicsDevice? _cursorDevice;
        private static Texture2D? _procScrewdriver1;
        private static Texture2D? _procScrewdriver2;
        private static readonly Vector2 ProceduralScrewdriverOrigin = new Vector2(2f, 2f);

        private static void DisposeCursorTextures()
        {
            SafeDispose(_procScrewdriver1);
            SafeDispose(_procScrewdriver2);
            _procScrewdriver1 = null;
            _procScrewdriver2 = null;
            _cursorDevice = null;
        }

        public static bool HasScrewdriverCursorTextures()
        {
            Texture2D? tex1 = GetOrLoadScrewdriverFrame(AssetManifest.Screwdriver, out _);
            Texture2D? tex2 = GetOrLoadScrewdriverFrame(AssetManifest.Screwdriver2, out _);
            return SharedTextureCache.IsUsable(tex1) || SharedTextureCache.IsUsable(tex2);
        }

        /// <summary>
        /// Obtém a textura compartilhada da chave de fenda via SharedTextureCache,
        /// removendo fundo branco (se opaco) e calculando a ponta superior esquerda uma única vez.
        /// </summary>
        public static Texture2D? GetOrLoadScrewdriverFrame(string assetPath, out Vector2 tipOrigin)
        {
            tipOrigin = Vector2.Zero;
            Texture2D? tex = SharedTextureCache.GetOrLoad(assetPath, premultiplyAlpha: true);
            if (!SharedTextureCache.IsUsable(tex)) return null;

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
            if (!canvasRect.Contains(mousePos)) return;

            Texture2D? tex1 = GetOrLoadScrewdriverFrame(AssetManifest.Screwdriver, out Vector2 origin1);
            Texture2D? tex2 = GetOrLoadScrewdriverFrame(AssetManifest.Screwdriver2, out Vector2 origin2);

            if (tex1 == null && tex2 == null)
            {
                GraphicsDevice? gd = GameMain.Instance?.GraphicsDevice;
                if (gd == null || gd.IsDisposed) return;

                if (_cursorDevice != gd)
                {
                    DisposeCursorTextures();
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
            if (!SharedTextureCache.IsUsable(tex)) return;

            Vector2 origin = (useSecondFrame && tex2 != null) ? origin2 : origin1;
            var shaftDir = new Vector2(-0.82f, -0.57f);
            Vector2 animOffset = Vector2.Zero;
            float animRot = 0f;

            if (screwAnimTimer > 0f)
            {
                animOffset = shaftDir * (useSecondFrame ? 2.2f * scale : -0.8f * scale);
                animRot = useSecondFrame ? -0.04f : 0.03f;
            }

            float spriteScale = (54f * scale) / Math.Max(1, tex!.Width);
            sb.Draw(tex, mousePos + animOffset + new Vector2(2f * scale, 3.5f * scale), null, Color.Black * (115f / 255f), animRot, origin, spriteScale, SpriteEffects.None, 0f);
            sb.Draw(tex, mousePos + animOffset, null, Color.White, animRot, origin, spriteScale, SpriteEffects.None, 0f);
        }

        private static Vector2 ProcessCursorSpriteAndTipOrigin(Texture2D tex, string assetPath)
        {
            var topLeftTipOrigin = new Vector2(tex.Width * 0.112f, tex.Height * 0.175f);
            if (tex.Format != SurfaceFormat.Color) return topLeftTipOrigin;

            try
            {
                int width = tex.Width;
                int height = tex.Height;
                int pixelCount = width * height;
                if (pixelCount <= 0) return topLeftTipOrigin;

                var pixels = new Color[pixelCount];
                tex.GetData(pixels);

                bool alreadyHasAlpha = false;
                for (int i = 0; i < pixelCount; i++)
                {
                    if (pixels[i].A < 250) { alreadyHasAlpha = true; break; }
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
                    double sumX = 0.0, sumY = 0.0;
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

                    if (count > 0) topLeftTipOrigin = new Vector2((float)(sumX / count), (float)(sumY / count));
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
                            col = perp > maxW - 0.8f ? new Color(95, 106, 114, 255) : new Color(198, 210, 218, 255);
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
            if (sparks == null || rng == null || count <= 0) return;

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
            if (sparks == null) return;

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

            var tl = new Vector2(boxRect.Left + inset, boxRect.Top + inset);
            var tr = new Vector2(boxRect.Right - inset, boxRect.Top + inset);
            var bl = new Vector2(boxRect.Left + inset, boxRect.Bottom - inset);
            var br = new Vector2(boxRect.Right - inset, boxRect.Bottom - inset);

            DrawFilledCircle(sb, tl, outerR, boltOuter); DrawFilledCircle(sb, tl, radius, boltInner);
            DrawFilledCircle(sb, tr, outerR, boltOuter); DrawFilledCircle(sb, tr, radius, boltInner);
            DrawFilledCircle(sb, bl, outerR, boltOuter); DrawFilledCircle(sb, bl, radius, boltInner);
            DrawFilledCircle(sb, br, outerR, boltOuter); DrawFilledCircle(sb, br, radius, boltInner);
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
            if (points.Length < 2) return;

            Texture2D? pixel = PixelTexture;
            if (pixel == null || pixel.IsDisposed)
            {
                int intThick = Math.Max(1, (int)MathF.Round(thickness));
                for (int i = 1; i < points.Length; i++) GUI.DrawLine(sb, points[i - 1], points[i], color, intThick);
                return;
            }

            var origin = new Vector2(0f, 0.5f);
            float radius = thickness * 0.5f;
            if (drawEndCaps) DrawFilledCircle(sb, points[0], radius, color);

            for (int i = 1; i < points.Length; i++)
            {
                Vector2 a = points[i - 1];
                Vector2 delta = points[i] - a;
                float len = delta.Length();
                if (len > 0.01f)
                {
                    sb.Draw(pixel, a, null, color, MathF.Atan2(delta.Y, delta.X), origin, new Vector2(len + segmentOverlap, thickness), SpriteEffects.None, 0f);
                }
            }

            if (drawEndCaps) DrawFilledCircle(sb, points[points.Length - 1], radius, color);
        }

        public static void DrawSparks(SpriteBatch sb, SparkParticle[] sparks, float scale)
        {
            if (sparks == null) return;

            EnsureTextures();
            for (int i = 0; i < sparks.Length; i++)
            {
                if (sparks[i].Life <= 0f) continue;

                float alpha = Math.Clamp(sparks[i].Life / Math.Max(0.01f, sparks[i].MaxLife), 0f, 1f);
                float radius = 2.0f * scale * alpha + 0.8f;
                DrawSoftGlow(sb, sparks[i].Position, radius * 2.1f, sparks[i].Color * (alpha * 0.52f));
                DrawFilledCircle(sb, sparks[i].Position, radius, sparks[i].Color * alpha);

                if (alpha > 0.4f) DrawFilledCircle(sb, sparks[i].Position, radius * 0.48f, Color.White * (alpha * 0.78f));
            }
        }
    }
}
#endif
