#if CLIENT
using System;
using System.Collections.Generic;
using System.IO;
using Barotrauma;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using RepairTasksEvolved.Core;

namespace RepairTasksEvolved.Client.UI
{
    /// <summary>
    /// Cache compartilhado de texturas Texture2D (e pivôs associados) para os minigames.
    /// Deve ser acessado e descartado exclusivamente na thread principal de renderização.
    /// </summary>
    public static class SharedTextureCache
    {
        private static readonly Dictionary<string, Texture2D> Cache =
            new Dictionary<string, Texture2D>(StringComparer.OrdinalIgnoreCase);

        private static readonly Dictionary<string, Vector2> Pivots =
            new Dictionary<string, Vector2>(StringComparer.OrdinalIgnoreCase);

        private static readonly HashSet<string> FailedPaths =
            new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        private static GraphicsDevice? _cachedDevice;

        private const string ProceduralPixelKey = "Procedural/pixel_1x1";
        private const string ProceduralCircleStraightKey = "Procedural/circle_64_straight";
        private const string ProceduralCirclePremulKey = "Procedural/circle_64_premul";
        private const string ProceduralGlowPremulKey = "Procedural/glow_64_premul";

        public static bool IsUsable(Texture2D? texture)
            => texture != null && !texture.IsDisposed;

        public static Texture2D? GetPixelTexture()
        {
            return GetOrCreate(ProceduralPixelKey, static gd =>
            {
                var tex = new Texture2D(gd, 1, 1, false, SurfaceFormat.Color);
                tex.SetData(new[] { Color.White });
                return tex;
            });
        }

        public static Texture2D? GetCircleTexture(bool premultiplied = false)
        {
            return GetOrCreate(premultiplied ? ProceduralCirclePremulKey : ProceduralCircleStraightKey, gd =>
            {
                const int size = 64;
                var tex = new Texture2D(gd, size, size, false, SurfaceFormat.Color);
                var data = new Color[size * size];
                float center = (size - 1) * 0.5f;
                float maxR = size * 0.5f - 1.25f;

                for (int y = 0; y < size; y++)
                {
                    float dy = y - center;
                    for (int x = 0; x < size; x++)
                    {
                        float dx = x - center;
                        float dist = MathF.Sqrt(dx * dx + dy * dy);
                        float alpha = Math.Clamp(maxR - dist + 0.5f, 0f, 1f);
                        byte a = (byte)MathF.Round(alpha * 255f);
                        data[y * size + x] = premultiplied
                            ? new Color(a, a, a, a)
                            : new Color((byte)255, (byte)255, (byte)255, a);
                    }
                }

                tex.SetData(data);
                return tex;
            });
        }

        public static Texture2D? GetGlowTexture()
        {
            return GetOrCreate(ProceduralGlowPremulKey, static gd =>
            {
                const int size = 64;
                var tex = new Texture2D(gd, size, size, false, SurfaceFormat.Color);
                var data = new Color[size * size];
                float center = (size - 1) * 0.5f;
                float maxR = size * 0.5f;

                for (int y = 0; y < size; y++)
                {
                    float dy = y - center;
                    for (int x = 0; x < size; x++)
                    {
                        float dx = x - center;
                        float norm = MathF.Sqrt(dx * dx + dy * dy) / maxR;
                        float falloff = Math.Clamp(1f - norm, 0f, 1f);
                        float alpha = falloff * falloff * (3f - 2f * falloff) * falloff;
                        byte a = (byte)MathF.Round(alpha * 255f);
                        data[y * size + x] = new Color(a, a, a, a);
                    }
                }

                tex.SetData(data);
                return tex;
            });
        }

        public static Texture2D? GetOrLoad(string relativePath, bool premultiplyAlpha = true)
        {
            string key = AssetManifest.NormalizeRelativePath(relativePath);
            if (string.IsNullOrEmpty(key))
            {
                return null;
            }

            GraphicsDevice? graphicsDevice = EnsureDeviceCurrent();
            if (graphicsDevice == null)
            {
                return null;
            }

            if (Cache.TryGetValue(key, out Texture2D? cached))
            {
                if (IsUsable(cached))
                {
                    return cached;
                }

                Cache.Remove(key);
                Pivots.Remove(key);
            }

            if (FailedPaths.Contains(key))
            {
                return null;
            }

            string fullPath = AssetManifest.ResolveFullPath(key);
            if (string.IsNullOrEmpty(fullPath) || !File.Exists(fullPath))
            {
                FailedPaths.Add(key);
                ModLog.Warn($"Texture asset not found: {key} (resolved: {fullPath})");
                return null;
            }

            Texture2D? loaded = null;
            try
            {
                using (var stream = new FileStream(fullPath, FileMode.Open, FileAccess.Read, FileShare.Read))
                {
                    loaded = Texture2D.FromStream(graphicsDevice, stream);
                }

                if (premultiplyAlpha && loaded.Format == SurfaceFormat.Color)
                {
                    PremultiplyAlpha(loaded);
                }

                Cache[key] = loaded;
                return loaded;
            }
            catch (Exception ex)
            {
                loaded?.Dispose();
                FailedPaths.Add(key);
                ModLog.Error($"Failed to load texture '{key}'", ex);
                return null;
            }
        }

        /// <summary>
        /// Obtém ou cria uma textura processada associada a uma chave lógica (ex.: sprites limpos ou cursores com pivô).
        /// A textura retornada passa a pertencer ao cache e será liberada por DisposeAll().
        /// </summary>
        public static Texture2D? GetOrCreate(string cacheKey, Func<GraphicsDevice, Texture2D?> factory)
        {
            if (factory == null)
            {
                return null;
            }

            string key = AssetManifest.NormalizeRelativePath(cacheKey);
            if (string.IsNullOrEmpty(key))
            {
                return null;
            }

            GraphicsDevice? graphicsDevice = EnsureDeviceCurrent();
            if (graphicsDevice == null)
            {
                return null;
            }

            if (Cache.TryGetValue(key, out Texture2D? cached))
            {
                if (IsUsable(cached))
                {
                    return cached;
                }

                Cache.Remove(key);
                Pivots.Remove(key);
            }

            if (FailedPaths.Contains(key))
            {
                return null;
            }

            Texture2D? created = null;
            try
            {
                created = factory(graphicsDevice);
                if (!IsUsable(created))
                {
                    created?.Dispose();
                    FailedPaths.Add(key);
                    return null;
                }

                Cache[key] = created!;
                return created;
            }
            catch (Exception ex)
            {
                created?.Dispose();
                FailedPaths.Add(key);
                ModLog.Error($"Failed to create cached texture '{key}'", ex);
                return null;
            }
        }

        public static bool TryGetPivot(string cacheKey, out Vector2 pivot)
        {
            string key = AssetManifest.NormalizeRelativePath(cacheKey);
            if (string.IsNullOrEmpty(key))
            {
                pivot = Vector2.Zero;
                return false;
            }

            EnsureDeviceCurrent();
            return Pivots.TryGetValue(key, out pivot);
        }

        public static void SetPivot(string cacheKey, Vector2 pivot)
        {
            string key = AssetManifest.NormalizeRelativePath(cacheKey);
            if (string.IsNullOrEmpty(key))
            {
                return;
            }

            Pivots[key] = pivot;
        }

        public static void DisposeAll()
        {
            foreach (Texture2D tex in Cache.Values)
            {
                if (IsUsable(tex))
                {
                    tex.Dispose();
                }
            }

            Cache.Clear();
            Pivots.Clear();
            FailedPaths.Clear();
            _cachedDevice = null;
        }

        /// <summary>
        /// Pré-multiplica RGB por alpha apenas se detectar pixels em straight alpha (R, G ou B &gt; A),
        /// evitando dupla pré-multiplicação e escurecimento de bordas.
        /// </summary>
        public static bool PremultiplyAlphaIfStraight(Color[] pixels)
        {
            if (pixels == null || pixels.Length == 0)
            {
                return false;
            }

            bool hasStraightAlpha = false;
            for (int i = 0; i < pixels.Length; i++)
            {
                Color c = pixels[i];
                if (c.R > c.A || c.G > c.A || c.B > c.A)
                {
                    hasStraightAlpha = true;
                    break;
                }
            }

            if (!hasStraightAlpha)
            {
                return false;
            }

            for (int i = 0; i < pixels.Length; i++)
            {
                Color c = pixels[i];
                byte a = c.A;
                if (a == 255)
                {
                    continue;
                }

                if (a == 0)
                {
                    pixels[i] = Color.Transparent;
                    continue;
                }

                pixels[i] = new Color(
                    (byte)((c.R * a + 127) / 255),
                    (byte)((c.G * a + 127) / 255),
                    (byte)((c.B * a + 127) / 255),
                    a);
            }

            return true;
        }

        private static GraphicsDevice? EnsureDeviceCurrent()
        {
            GraphicsDevice? graphicsDevice = GameMain.Instance?.GraphicsDevice;
            if (graphicsDevice == null || graphicsDevice.IsDisposed)
            {
                return null;
            }

            if (!ReferenceEquals(_cachedDevice, graphicsDevice))
            {
                if (_cachedDevice != null)
                {
                    foreach (Texture2D tex in Cache.Values)
                    {
                        if (IsUsable(tex))
                        {
                            tex.Dispose();
                        }
                    }

                    Cache.Clear();
                    Pivots.Clear();
                    FailedPaths.Clear();
                }

                _cachedDevice = graphicsDevice;
            }

            return graphicsDevice;
        }

        private static void PremultiplyAlpha(Texture2D texture)
        {
            int pixelCount = texture.Width * texture.Height;
            if (pixelCount <= 0)
            {
                return;
            }

            Color[] pixels = new Color[pixelCount];
            texture.GetData(pixels);

            if (PremultiplyAlphaIfStraight(pixels))
            {
                texture.SetData(pixels);
            }
        }
    }
}
#endif