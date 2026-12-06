#if CLIENT
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Barotrauma;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Input;
using RepairTasksEvolved.Client.UI;

namespace RepairTasksEvolved.Client.Minigames.Implementations.LargePump
{
    public sealed class LargePumpCleanFilterMinigame : RepairMinigameBase, IDisposable
    {
        private const float TargetCleanRatio = 0.85f;
        private const int WorkingTextureSize = 320;

        // Cache estático para evitar recarregar PNGs e refazer flood-fill/reamostragem a cada reparo
        private static bool _templateCached;
        private static Color[]? _cachedCleanPixels;
        private static Color[]? _cachedDirtyTemplatePixels;
        private static float _cachedAspect = 1f;
        private static int _cachedTotalDirtyPixels = 1;

        private Texture2D? _cleanTexture;
        private Texture2D? _dirtyWorkingTexture;
        private Color[] _dirtyPixels = Array.Empty<Color>();
        private Color[] _scratchSubBuffer = Array.Empty<Color>();

        private float _textureAspect = 1f;
        private int _totalDirtyPixels;
        private int _cleanedDirtyPixels;
        private float _currentProgress;

        private float _brushRadiusTex;
        private bool _isMouseHeld;
        private bool _hasLastBrushPos;
        private Vector2 _lastBrushTexPos;
        private bool _completedTriggered;
        private float _audioCooldown;

        private readonly List<DebrisParticle> _particles = new List<DebrisParticle>(48);

        private struct DebrisParticle
        {
            public Vector2 Position;
            public Vector2 Velocity;
            public Color Color;
            public float Life;
            public float MaxLife;
            public float Size;
        }

        protected override void OnInitialize()
        {
            _completedTriggered = false;
            _isMouseHeld = false;
            _hasLastBrushPos = false;
            _audioCooldown = 0f;
            _particles.Clear();

            float difficulty = MathHelper.Clamp(Context.FinalDifficulty, 0f, 1f);
            _brushRadiusTex = MathHelper.Lerp(26f, 18f, difficulty);

            LoadAndPrepareTextures();
            UpdateStatusReadout();
        }

        private void EnsureTemplatePixelsLoaded()
        {
            if (_templateCached && _cachedCleanPixels != null && _cachedDirtyTemplatePixels != null)
            {
                return;
            }

            string modRoot = GetModRootDirectory();
            string cleanPath = Path.Combine(modRoot, "Sprites", "LargePump", "BallardTankFilterClean.png");
            string dirtyPath = Path.Combine(modRoot, "Sprites", "LargePump", "BallardTankFilterDirty.png");

            if (!File.Exists(dirtyPath))
            {
                dirtyPath = Path.Combine(modRoot, "Sprites", "LargePump", "Ballard Tank Filter DirtyRev.jpg");
            }

            Color[] cleanPixels;
            Color[] dirtyPixels;
            float aspect = 1f;

            if (File.Exists(cleanPath) && File.Exists(dirtyPath))
            {
                using Texture2D? rawClean = TextureLoader.FromFile(cleanPath, compress: false);
                using Texture2D? rawDirty = TextureLoader.FromFile(dirtyPath, compress: false);

                if (rawClean != null && rawDirty != null)
                {
                    int srcW = rawClean.Width;
                    int srcH = rawClean.Height;

                    Color[] fullClean = new Color[srcW * srcH];
                    rawClean.GetData(fullClean);
                    EnsurePremultiplied(fullClean);
                    ApplyExteriorTransparencyMask(fullClean, srcW, srcH);

                    Color[] fullDirty;
                    if (rawDirty.Width == srcW && rawDirty.Height == srcH)
                    {
                        fullDirty = new Color[srcW * srcH];
                        rawDirty.GetData(fullDirty);
                        EnsurePremultiplied(fullDirty);
                        ApplyExteriorTransparencyMask(fullDirty, srcW, srcH);
                    }
                    else
                    {
                        fullDirty = ResampleRegionData(rawDirty, new Rectangle(0, 0, rawDirty.Width, rawDirty.Height), srcW, srcH);
                        ApplyExteriorTransparencyMask(fullDirty, srcW, srcH);
                    }

                    Rectangle contentBounds = FindOpaqueBounds(fullClean, srcW, srcH);
                    aspect = contentBounds.Height > 0 ? (float)contentBounds.Width / contentBounds.Height : 1f;

                    cleanPixels = ResampleArrayRegion(fullClean, srcW, contentBounds, WorkingTextureSize, WorkingTextureSize);
                    dirtyPixels = ResampleArrayRegion(fullDirty, srcW, contentBounds, WorkingTextureSize, WorkingTextureSize);
                }
                else
                {
                    GenerateProceduralFallback(out cleanPixels, out dirtyPixels);
                }
            }
            else
            {
                GenerateProceduralFallback(out cleanPixels, out dirtyPixels);
            }

            int totalDirty = 0;
            for (int i = 0; i < dirtyPixels.Length; i++)
            {
                Color c = cleanPixels[i];
                Color d = dirtyPixels[i];

                if (c.A <= 12)
                {
                    cleanPixels[i] = Color.Transparent;
                    dirtyPixels[i] = Color.Transparent;
                    continue;
                }

                if (d.A <= 20)
                {
                    dirtyPixels[i] = Color.Transparent;
                }
                else
                {
                    totalDirty++;
                }
            }

            _cachedCleanPixels = cleanPixels;
            _cachedDirtyTemplatePixels = dirtyPixels;
            _cachedAspect = aspect;
            _cachedTotalDirtyPixels = Math.Max(1, totalDirty);
            _templateCached = true;
        }

        private void LoadAndPrepareTextures()
        {
            DisposeTextures();
            EnsureTemplatePixelsLoaded();

            _textureAspect = _cachedAspect;
            _totalDirtyPixels = _cachedTotalDirtyPixels;
            _cleanedDirtyPixels = 0;

            _dirtyPixels = new Color[_cachedDirtyTemplatePixels!.Length];
            Array.Copy(_cachedDirtyTemplatePixels, _dirtyPixels, _dirtyPixels.Length);

            var gd = GameMain.Instance.GraphicsDevice;
            _cleanTexture = new Texture2D(gd, WorkingTextureSize, WorkingTextureSize);
            _cleanTexture.SetData(_cachedCleanPixels);

            _dirtyWorkingTexture = new Texture2D(gd, WorkingTextureSize, WorkingTextureSize);
            _dirtyWorkingTexture.SetData(_dirtyPixels);

            int maxBrushDiameter = (int)MathF.Ceiling(_brushRadiusTex * 2f) + 32;
            _scratchSubBuffer = new Color[maxBrushDiameter * maxBrushDiameter];
        }

        private static Rectangle FindOpaqueBounds(Color[] pixels, int width, int height)
        {
            int minX = width;
            int minY = height;
            int maxX = -1;
            int maxY = -1;

            for (int y = 0; y < height; y++)
            {
                int row = y * width;
                for (int x = 0; x < width; x++)
                {
                    if (pixels[row + x].A > 16)
                    {
                        if (x < minX) minX = x;
                        if (x > maxX) maxX = x;
                        if (y < minY) minY = y;
                        if (y > maxY) maxY = y;
                    }
                }
            }

            if (maxX < minX || maxY < minY)
            {
                return new Rectangle(0, 0, width, height);
            }

            const int pad = 2;
            minX = Math.Max(0, minX - pad);
            minY = Math.Max(0, minY - pad);
            maxX = Math.Min(width - 1, maxX + pad);
            maxY = Math.Min(height - 1, maxY + pad);

            return new Rectangle(minX, minY, maxX - minX + 1, maxY - minY + 1);
        }

        private static Color[] ResampleRegionData(Texture2D source, Rectangle region, int targetW, int targetH)
        {
            int srcW = source.Width;
            int srcH = source.Height;
            Color[] src = new Color[srcW * srcH];
            source.GetData(src);
            EnsurePremultiplied(src);
            return ResampleArrayRegion(src, srcW, region, targetW, targetH);
        }

        private static Color[] ResampleArrayRegion(Color[] src, int srcStride, Rectangle region, int targetW, int targetH)
        {
            Color[] dst = new Color[targetW * targetH];
            int regW = Math.Max(1, region.Width);
            int regH = Math.Max(1, region.Height);

            float scaleX = (float)(regW - 1) / Math.Max(1, targetW - 1);
            float scaleY = (float)(regH - 1) / Math.Max(1, targetH - 1);
            int maxSrcX = region.X + regW - 1;
            int maxSrcY = region.Y + regH - 1;

            for (int y = 0; y < targetH; y++)
            {
                float sy = region.Y + y * scaleY;
                int y0 = (int)sy;
                int y1 = Math.Min(maxSrcY, y0 + 1);
                float fy = sy - y0;

                for (int x = 0; x < targetW; x++)
                {
                    float sx = region.X + x * scaleX;
                    int x0 = (int)sx;
                    int x1 = Math.Min(maxSrcX, x0 + 1);
                    float fx = sx - x0;

                    Color c00 = src[y0 * srcStride + x0];
                    Color c10 = src[y0 * srcStride + x1];
                    Color c01 = src[y1 * srcStride + x0];
                    Color c11 = src[y1 * srcStride + x1];

                    Color top = Color.Lerp(c00, c10, fx);
                    Color bot = Color.Lerp(c01, c11, fx);
                    dst[y * targetW + x] = Color.Lerp(top, bot, fy);
                }
            }

            return dst;
        }

        private static void EnsurePremultiplied(Color[] pixels)
        {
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

            if (!hasStraightAlpha) return;

            for (int i = 0; i < pixels.Length; i++)
            {
                Color c = pixels[i];
                if (c.A == 0)
                {
                    pixels[i] = Color.Transparent;
                }
                else if (c.A < 255)
                {
                    float a = c.A / 255f;
                    pixels[i] = new Color(
                        (byte)MathF.Round(c.R * a),
                        (byte)MathF.Round(c.G * a),
                        (byte)MathF.Round(c.B * a),
                        c.A);
                }
            }
        }

        private static void ApplyExteriorTransparencyMask(Color[] pixels, int width, int height)
        {
            int transparentBorderPixels = 0;
            int totalBorderPixels = (width * 2) + (height * 2);

            for (int x = 0; x < width; x++)
            {
                if (pixels[x].A < 128) transparentBorderPixels++;
                if (pixels[(height - 1) * width + x].A < 128) transparentBorderPixels++;
            }
            for (int y = 0; y < height; y++)
            {
                if (pixels[y * width].A < 128) transparentBorderPixels++;
                if (pixels[y * width + (width - 1)].A < 128) transparentBorderPixels++;
            }

            if (transparentBorderPixels > totalBorderPixels * 0.2f)
            {
                return;
            }

            int rSum = 0, gSum = 0, bSum = 0, count = 0;
            int sampleSpan = 3;
            for (int dy = 0; dy < sampleSpan; dy++)
            {
                for (int dx = 0; dx < sampleSpan; dx++)
                {
                    AccumulateSample(pixels[dy * width + dx], ref rSum, ref gSum, ref bSum, ref count);
                    AccumulateSample(pixels[dy * width + (width - 1 - dx)], ref rSum, ref gSum, ref bSum, ref count);
                    AccumulateSample(pixels[(height - 1 - dy) * width + dx], ref rSum, ref gSum, ref bSum, ref count);
                    AccumulateSample(pixels[(height - 1 - dy) * width + (width - 1 - dx)], ref rSum, ref gSum, ref bSum, ref count);
                }
            }

            if (count == 0) return;

            float bgR = (float)rSum / count;
            float bgG = (float)gSum / count;
            float bgB = (float)bSum / count;

            const float hardToleranceSq = 38f * 38f;
            const float softToleranceSq = 60f * 60f;

            bool[] visited = new bool[width * height];
            var queue = new Queue<int>(width * 4);

            void TryEnqueueBorder(int x, int y)
            {
                int idx = y * width + x;
                if (visited[idx]) return;
                visited[idx] = true;

                if (ColorDistanceSq(pixels[idx], bgR, bgG, bgB) <= softToleranceSq)
                {
                    queue.Enqueue(idx);
                }
            }

            for (int x = 0; x < width; x++)
            {
                TryEnqueueBorder(x, 0);
                TryEnqueueBorder(x, height - 1);
            }
            for (int y = 1; y < height - 1; y++)
            {
                TryEnqueueBorder(0, y);
                TryEnqueueBorder(width - 1, y);
            }

            while (queue.Count > 0)
            {
                int idx = queue.Dequeue();
                Color c = pixels[idx];
                float distSq = ColorDistanceSq(c, bgR, bgG, bgB);

                if (distSq <= hardToleranceSq)
                {
                    pixels[idx] = Color.Transparent;

                    int x = idx % width;
                    int y = idx / width;

                    if (x > 0) TryEnqueueNeighbor(x - 1, y);
                    if (x + 1 < width) TryEnqueueNeighbor(x + 1, y);
                    if (y > 0) TryEnqueueNeighbor(x, y - 1);
                    if (y + 1 < height) TryEnqueueNeighbor(x, y + 1);
                }
                else if (distSq <= softToleranceSq)
                {
                    float t = (MathF.Sqrt(distSq) - 38f) / (60f - 38f);
                    byte newA = (byte)Math.Clamp((int)MathF.Round(c.A * t), 0, c.A);
                    if (newA == 0)
                    {
                        pixels[idx] = Color.Transparent;
                    }
                    else
                    {
                        float ratio = (float)newA / Math.Max(1, (int)c.A);
                        pixels[idx] = new Color(
                            (byte)MathF.Round(c.R * ratio),
                            (byte)MathF.Round(c.G * ratio),
                            (byte)MathF.Round(c.B * ratio),
                            newA);
                    }
                }
            }

            void TryEnqueueNeighbor(int nx, int ny)
            {
                int nIdx = ny * width + nx;
                if (visited[nIdx]) return;
                visited[nIdx] = true;

                if (ColorDistanceSq(pixels[nIdx], bgR, bgG, bgB) <= softToleranceSq)
                {
                    queue.Enqueue(nIdx);
                }
            }
        }

        private static void AccumulateSample(Color c, ref int r, ref int g, ref int b, ref int count)
        {
            if (c.A < 200) return;
            r += c.R;
            g += c.G;
            b += c.B;
            count++;
        }

        private static float ColorDistanceSq(Color c, float bgR, float bgG, float bgB)
        {
            float dr = c.R - bgR;
            float dg = c.G - bgG;
            float db = c.B - bgB;
            return dr * dr + dg * dg + db * db;
        }

        private void GenerateProceduralFallback(out Color[] clean, out Color[] dirty)
        {
            int total = WorkingTextureSize * WorkingTextureSize;
            clean = new Color[total];
            dirty = new Color[total];
            float half = WorkingTextureSize * 0.5f;
            float outerR = half - 4f;
            float innerR = half * 0.22f;

            for (int y = 0; y < WorkingTextureSize; y++)
            {
                for (int x = 0; x < WorkingTextureSize; x++)
                {
                    int idx = y * WorkingTextureSize + x;
                    float dist = Vector2.Distance(new Vector2(x, y), new Vector2(half, half));
                    if (dist > outerR || dist < innerR)
                    {
                        clean[idx] = Color.Transparent;
                        dirty[idx] = Color.Transparent;
                        continue;
                    }

                    bool meshLine = ((x + y) % 8 == 0) || ((x - y + 512) % 8 == 0);
                    clean[idx] = meshLine ? new Color(150, 168, 176, 255) : new Color(54, 68, 76, 255);

                    float noise = MathF.Sin(x * 0.13f) * MathF.Cos(y * 0.17f) + MathF.Sin((x + y) * 0.07f);
                    if (noise > -0.35f)
                    {
                        byte shade = (byte)Math.Clamp(85 + Rng.Next(-15, 20), 40, 140);
                        const float alphaFactor = 235f / 255f;
                        dirty[idx] = new Color(
                            (byte)MathF.Round(shade * alphaFactor),
                            (byte)MathF.Round(shade * 0.62f * alphaFactor),
                            (byte)MathF.Round(shade * 0.38f * alphaFactor),
                            (byte)235);
                    }
                    else
                    {
                        dirty[idx] = Color.Transparent;
                    }
                }
            }
        }

        public override void OnMouseDown(MinigameMouseButton button, Vector2 mousePos, Rectangle canvasRect)
        {
            if (button == MinigameMouseButton.Left)
            {
                _isMouseHeld = true;
            }
        }

        private bool IsPrimaryButtonPressed()
        {
            if (GameMain.Instance != null && !GameMain.Instance.IsActive)
            {
                _isMouseHeld = false;
                return false;
            }

            bool rawLeftDown = Mouse.GetState().LeftButton == ButtonState.Pressed;
            bool barotraumaLeftDown = PlayerInput.PrimaryMouseButtonDown();

            if (!rawLeftDown && !barotraumaLeftDown)
            {
                _isMouseHeld = false;
                return false;
            }

            if (barotraumaLeftDown)
            {
                _isMouseHeld = true;
            }

            return _isMouseHeld || rawLeftDown;
        }

        private Vector2 GetSubmarineJitter()
        {
            return Context.MotionTracker.MechanicalJitterPixels * (0.45f * (1f - 0.5f * Context.EffectiveSkillFactor));
        }

        public override void Update(float deltaTime, Rectangle canvasRect, Vector2 mousePos)
        {
            if (_completedTriggered || _dirtyWorkingTexture == null)
            {
                return;
            }

            if (_audioCooldown > 0f)
            {
                _audioCooldown -= deltaTime;
            }

            UpdateParticles(deltaTime);

            Rectangle filterRect = GetFilterScreenRect(canvasRect);
            bool isDown = IsPrimaryButtonPressed();

            if (isDown)
            {
                if (filterRect.Contains(mousePos))
                {
                    Vector2 currentTexPos = ScreenToTexture(mousePos, filterRect);

                    if (!_hasLastBrushPos)
                    {
                        ApplyBrushStroke(currentTexPos, currentTexPos, filterRect);
                        _hasLastBrushPos = true;
                    }
                    else
                    {
                        ApplyBrushStroke(_lastBrushTexPos, currentTexPos, filterRect);
                    }

                    _lastBrushTexPos = currentTexPos;
                }
                else
                {
                    _hasLastBrushPos = false;
                }
            }
            else
            {
                _hasLastBrushPos = false;
            }

            _currentProgress = MathHelper.Clamp((float)_cleanedDirtyPixels / _totalDirtyPixels, 0f, 1f);
            UpdateStatusReadout();

            if (_currentProgress >= TargetCleanRatio && !_completedTriggered)
            {
                _completedTriggered = true;
                Array.Fill(_dirtyPixels, Color.Transparent);
                _dirtyWorkingTexture.SetData(_dirtyPixels);
                _currentProgress = 1f;
                UpdateStatusReadout();
                CompleteSuccess();
            }
        }

        private void ApplyBrushStroke(Vector2 fromTex, Vector2 toTex, Rectangle filterRect)
        {
            if (_dirtyWorkingTexture == null) return;

            float distance = Vector2.Distance(fromTex, toTex);
            float stepSize = Math.Max(1.25f, _brushRadiusTex * 0.35f);
            int steps = Math.Max(1, (int)MathF.Ceiling(distance / stepSize));

            int minX = WorkingTextureSize;
            int minY = WorkingTextureSize;
            int maxX = -1;
            int maxY = -1;
            int newlyCleanedThisFrame = 0;
            Color sampleDebrisColor = new Color(150, 75, 55);

            float rSq = _brushRadiusTex * _brushRadiusTex;
            float innerFeatherSq = (_brushRadiusTex * 0.72f) * (_brushRadiusTex * 0.72f);
            int rCeil = (int)MathF.Ceiling(_brushRadiusTex);

            for (int s = 0; s <= steps; s++)
            {
                float t = steps == 0 ? 1f : (float)s / steps;
                Vector2 center = Vector2.Lerp(fromTex, toTex, t);

                int cx = (int)center.X;
                int cy = (int)center.Y;

                int x0 = Math.Max(0, cx - rCeil);
                int x1 = Math.Min(WorkingTextureSize - 1, cx + rCeil);
                int y0 = Math.Max(0, cy - rCeil);
                int y1 = Math.Min(WorkingTextureSize - 1, cy + rCeil);

                for (int y = y0; y <= y1; y++)
                {
                    float dy = y - center.Y;
                    float dySq = dy * dy;
                    int rowOffset = y * WorkingTextureSize;

                    for (int x = x0; x <= x1; x++)
                    {
                        float dx = x - center.X;
                        float distSq = dx * dx + dySq;
                        if (distSq > rSq)
                        {
                            continue;
                        }

                        int idx = rowOffset + x;
                        Color current = _dirtyPixels[idx];
                        if (current.A == 0)
                        {
                            continue;
                        }

                        byte newAlpha;
                        if (distSq <= innerFeatherSq)
                        {
                            newAlpha = 0;
                        }
                        else
                        {
                            float edgeFactor = (distSq - innerFeatherSq) / (rSq - innerFeatherSq);
                            byte targetAlpha = (byte)(current.A * edgeFactor);
                            newAlpha = Math.Min(current.A, targetAlpha);
                        }

                        if (newAlpha != current.A)
                        {
                            if (current.A > 20 && newAlpha <= 20)
                            {
                                _cleanedDirtyPixels++;
                                newlyCleanedThisFrame++;
                                float invA = 255f / current.A;
                                sampleDebrisColor = new Color(
                                    (byte)Math.Min(255, (int)(current.R * invA)),
                                    (byte)Math.Min(255, (int)(current.G * invA)),
                                    (byte)Math.Min(255, (int)(current.B * invA)),
                                    (byte)255);
                                newAlpha = 0;
                            }

                            if (newAlpha == 0)
                            {
                                _dirtyPixels[idx] = Color.Transparent;
                            }
                            else
                            {
                                float ratio = (float)newAlpha / current.A;
                                _dirtyPixels[idx] = new Color(
                                    (byte)MathF.Round(current.R * ratio),
                                    (byte)MathF.Round(current.G * ratio),
                                    (byte)MathF.Round(current.B * ratio),
                                    newAlpha);
                            }

                            if (x < minX) minX = x;
                            if (x > maxX) maxX = x;
                            if (y < minY) minY = y;
                            if (y > maxY) maxY = y;
                        }
                    }
                }
            }

            if (maxX >= minX && maxY >= minY)
            {
                UploadDirtyRect(minX, minY, maxX - minX + 1, maxY - minY + 1);
            }

            if (newlyCleanedThisFrame > 0)
            {
                SpawnDebrisParticles(toTex, filterRect, sampleDebrisColor, Math.Min(4, 1 + newlyCleanedThisFrame / 10));

                if (_audioCooldown <= 0f)
                {
                    Context.Audio.PlayScrapeTick();
                    _audioCooldown = 0.08f;
                }
            }
        }

        private void UploadDirtyRect(int x, int y, int width, int height)
        {
            if (_dirtyWorkingTexture == null) return;

            int pixelCount = width * height;
            if (_scratchSubBuffer.Length < pixelCount)
            {
                _scratchSubBuffer = new Color[pixelCount];
            }

            for (int row = 0; row < height; row++)
            {
                Array.Copy(_dirtyPixels, (y + row) * WorkingTextureSize + x, _scratchSubBuffer, row * width, width);
            }

            _dirtyWorkingTexture.SetData(0, new Rectangle(x, y, width, height), _scratchSubBuffer, 0, pixelCount);
        }

        public override void Draw(SpriteBatch sb, Rectangle canvasRect, Vector2 mousePos)
        {
            if (_cleanTexture == null || _dirtyWorkingTexture == null)
            {
                return;
            }

            Rectangle filterRect = GetFilterScreenRect(canvasRect);

            sb.Draw(_cleanTexture, filterRect, Color.White);
            sb.Draw(_dirtyWorkingTexture, filterRect, Color.White);

            DrawParticles(sb);
            DrawCleanProgressBar(sb, canvasRect);

            if (filterRect.Contains(mousePos))
            {
                float screenRadius = _brushRadiusTex * ((float)filterRect.Width / WorkingTextureSize);
                bool active = IsPrimaryButtonPressed();
                Color ringColor = active ? MinigameRenderHelpers.NominalGreen : MinigameRenderHelpers.CyanTelemetry;
                MinigameRenderHelpers.DrawCircleOutline(sb, mousePos, screenRadius, ringColor, segments: 28, width: 2);
            }
        }

        private void DrawCleanProgressBar(SpriteBatch sb, Rectangle canvasRect)
        {
            int barWidth = canvasRect.Width - Si(12);
            int barHeight = Si(15);
            var barRect = new Rectangle(canvasRect.X + Si(6), canvasRect.Bottom - Si(18), barWidth, barHeight);

            float normalizedFill = MathHelper.Clamp(_currentProgress / TargetCleanRatio, 0f, 1f);
            Color fillColor = _currentProgress >= TargetCleanRatio
                ? MinigameRenderHelpers.NominalGreen
                : Color.Lerp(MinigameRenderHelpers.AmberAlert, MinigameRenderHelpers.NominalGreen, normalizedFill);

            MinigameRenderHelpers.DrawLinearGauge(sb, barRect, normalizedFill, null, null, fillColor, vertical: false);

            int pctDisplay = (int)MathF.Floor(_currentProgress * 100f);
            string label = Tf("rte.ui.lpump_flt.progress", "CLEAN: {0}% / 85%", pctDisplay);
            MinigameRenderHelpers.DrawCenteredText(sb, label, barRect.Center.ToVector2(), MinigameRenderHelpers.TextPrimary, 0.62f * Scale);
        }

        private void SpawnDebrisParticles(Vector2 texPos, Rectangle filterRect, Color baseColor, int count)
        {
            Vector2 screenPos = new Vector2(
                filterRect.X + (texPos.X / WorkingTextureSize) * filterRect.Width,
                filterRect.Y + (texPos.Y / WorkingTextureSize) * filterRect.Height);

            for (int i = 0; i < count; i++)
            {
                if (_particles.Count >= 48) _particles.RemoveAt(0);

                _particles.Add(new DebrisParticle
                {
                    Position = screenPos + new Vector2((float)(Rng.NextDouble() * 14.0 - 7.0), (float)(Rng.NextDouble() * 14.0 - 7.0)),
                    Velocity = new Vector2((float)(Rng.NextDouble() * 80.0 - 40.0), (float)(Rng.NextDouble() * 60.0 - 25.0)),
                    Color = baseColor,
                    Life = 0f,
                    MaxLife = 0.35f + (float)Rng.NextDouble() * 0.25f,
                    Size = S(3.0f + (float)Rng.NextDouble() * 2.0f)
                });
            }
        }

        private void UpdateParticles(float deltaTime)
        {
            for (int i = _particles.Count - 1; i >= 0; i--)
            {
                var p = _particles[i];
                p.Life += deltaTime;
                if (p.Life >= p.MaxLife)
                {
                    _particles.RemoveAt(i);
                    continue;
                }

                p.Velocity.Y += 240f * deltaTime;
                p.Position += p.Velocity * deltaTime;
                _particles[i] = p;
            }
        }

        private void DrawParticles(SpriteBatch sb)
        {
            for (int i = 0; i < _particles.Count; i++)
            {
                var p = _particles[i];
                float alpha = 1f - (p.Life / p.MaxLife);
                Color c = new Color(p.Color.R, p.Color.G, p.Color.B, (byte)(255 * alpha));
                int sz = Math.Max(2, (int)p.Size);
                GUI.DrawRectangle(sb, new Rectangle((int)p.Position.X, (int)p.Position.Y, sz, sz), c, isFilled: true);
            }
        }

        private Rectangle GetFilterScreenRect(Rectangle canvasRect)
        {
            int maxW = Math.Max(Si(100), canvasRect.Width - Si(6));
            int maxH = Math.Max(Si(100), canvasRect.Height - Si(22));

            int drawW, drawH;
            if (_textureAspect >= 1f)
            {
                drawW = Math.Min(maxW, (int)MathF.Round(maxH * _textureAspect));
                drawH = Math.Max(1, (int)MathF.Round(drawW / _textureAspect));
            }
            else
            {
                drawH = Math.Min(maxH, (int)MathF.Round(maxW / _textureAspect));
                drawW = Math.Max(1, (int)MathF.Round(drawH * _textureAspect));
            }

            Vector2 jitter = GetSubmarineJitter();
            return new Rectangle(
                canvasRect.Center.X - drawW / 2 + (int)MathF.Round(jitter.X),
                canvasRect.Y + Si(2) + (maxH - drawH) / 2 + (int)MathF.Round(jitter.Y),
                drawW,
                drawH);
        }

        private static Vector2 ScreenToTexture(Vector2 screenPos, Rectangle filterRect)
        {
            float u = (screenPos.X - filterRect.X) / Math.Max(1, filterRect.Width);
            float v = (screenPos.Y - filterRect.Y) / Math.Max(1, filterRect.Height);
            return new Vector2(
                MathHelper.Clamp(u * WorkingTextureSize, 0f, WorkingTextureSize - 1f),
                MathHelper.Clamp(v * WorkingTextureSize, 0f, WorkingTextureSize - 1f));
        }

        private void UpdateStatusReadout()
        {
            int pct = (int)MathF.Floor(_currentProgress * 100f);
            StatusReadout = Tf("rte.ui.lpump_flt.status", "FILTER: {0}% / 85%", pct);
        }

        private static string GetModRootDirectory()
        {
            ContentPackage? pkg = ContentPackageManager.EnabledPackages.All.FirstOrDefault(p =>
                p != null && (p.Name.Equals("Repair Tasks Evolved", StringComparison.OrdinalIgnoreCase) ||
                              p.Name.Contains("RepairTasksEvolved", StringComparison.OrdinalIgnoreCase)));

            if (pkg != null && !string.IsNullOrEmpty(pkg.Dir))
            {
                return pkg.Dir;
            }

            return Path.Combine("LocalMods", "RepairTasksEvolved");
        }

        private void DisposeTextures()
        {
            _cleanTexture?.Dispose();
            _cleanTexture = null;

            _dirtyWorkingTexture?.Dispose();
            _dirtyWorkingTexture = null;
        }

        public void Dispose()
        {
            DisposeTextures();
        }
    }
}
#endif