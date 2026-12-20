#if CLIENT
using System;
using System.Collections.Generic;
using System.IO;
using Barotrauma;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using RepairTasksEvolved.Client.UI;
using RepairTasksEvolved.Core;

namespace RepairTasksEvolved.Client.Minigames.Implementations.LargePump
{
    public sealed class LargePumpCleanFilterMinigame : RepairMinigameBase, IDisposable
    {
        private const float TargetCleanRatio = 0.95f;
        private const int WorkingTextureSize = 512;

        // Âncora normalizada da ponta do bico pulverizador em Sprayer.png (superior esquerdo)
        private static readonly Vector2 SprayerNozzleNormalized = new Vector2(0.11f, 0.17f);
        private static readonly Color VanillaButtonTextDark = new Color(16, 34, 33, 255);

        private static bool _templateCached;
        private static Color[]? _cachedCleanPixels;
        private static Color[]? _cachedDirtyTemplatePixels;
        private static float _cachedAspect = 1f;
        private static int _cachedTotalDirtyPixels = 1;

        private static Texture2D? _cachedSprayerTexture;
        private static bool _sprayerLoadAttempted;

        private Texture2D? _cleanTexture;
        private Texture2D? _dirtyWorkingTexture;
        private Color[] _dirtyPixels = Array.Empty<Color>();
        private Color[] _scratchSubBuffer = Array.Empty<Color>();

        private float _textureAspect = 1f;
        private int _totalDirtyPixels;
        private int _cleanedDirtyPixels;
        private float _currentProgress;

        private float _brushRadiusTex;
        private bool _hasLastBrushPos;
        private Vector2 _lastBrushTexPos;
        private bool _isReadyToFinish;
        private bool _completedTriggered;
        private float _elapsed;
        private float _audioCooldown;
        private float _sprayAnimPhase;
        private float _finishPressTimer;
        private float _endTimer;

        private Rectangle _bottomBarRect = Rectangle.Empty;
        private Rectangle _progressBarRect = Rectangle.Empty;
        private Rectangle _finishBtnRect = Rectangle.Empty;
        private bool _hoverFinishBtn;

        private readonly List<DebrisParticle> _debrisParticles = new List<DebrisParticle>(56);
        private readonly List<WaterParticle> _waterParticles = new List<WaterParticle>(96);

        private struct DebrisParticle
        {
            public Vector2 Position;
            public Vector2 Velocity;
            public Color Color;
            public float Life;
            public float MaxLife;
            public float Size;
        }

        private struct WaterParticle
        {
            public Vector2 Position;
            public Vector2 Velocity;
            public Color Color;
            public float Life;
            public float MaxLife;
            public float Size;
            public bool IsStreak;
        }

        public override bool ShouldHideDefaultCursor(Rectangle canvasRect, Vector2 mousePos)
        {
            UpdateBottomLayout(canvasRect);
            if (_finishBtnRect.Contains(mousePos))
            {
                return false;
            }

            return _cachedSprayerTexture != null &&
                   !_cachedSprayerTexture.IsDisposed &&
                   canvasRect.Contains(mousePos);
        }

        protected override void OnInitialize()
        {
            _isReadyToFinish = false;
            _completedTriggered = false;
            _hasLastBrushPos = false;
            _hoverFinishBtn = false;
            _elapsed = 0f;
            _audioCooldown = 0f;
            _sprayAnimPhase = 0f;
            _finishPressTimer = 0f;
            _endTimer = 0f;
            _currentProgress = 0f;
            _debrisParticles.Clear();
            _waterParticles.Clear();

            float difficulty = MathHelper.Clamp(Context.FinalDifficulty, 0f, 1f);
            _brushRadiusTex = MathHelper.Lerp(27f, 18f, difficulty);

            EnsureSprayerTextureLoaded();
            LoadAndPrepareTextures();
            UpdateStatusReadout();
        }

        private static void EnsureSprayerTextureLoaded()
        {
            if (_cachedSprayerTexture != null && !_cachedSprayerTexture.IsDisposed)
            {
                return;
            }

            if (_sprayerLoadAttempted && _cachedSprayerTexture == null)
            {
                return;
            }

            _sprayerLoadAttempted = true;
            string modRoot = PluginEntry.GetModRootDirectory();
            string sprayerPath = Path.Combine(modRoot, "Sprites", "LargePump", "Sprayer.png");

            if (File.Exists(sprayerPath))
            {
                _cachedSprayerTexture = TextureLoader.FromFile(sprayerPath, compress: false);
            }
        }

        private void EnsureTemplatePixelsLoaded()
        {
            if (_templateCached && _cachedCleanPixels != null && _cachedDirtyTemplatePixels != null)
            {
                return;
            }

            string modRoot = PluginEntry.GetModRootDirectory();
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
            float outerR = half - 6f;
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

                    bool meshLine = ((x + y) % 12 == 0) || ((x - y + 1024) % 12 == 0);
                    clean[idx] = meshLine ? new Color(150, 168, 176, 255) : new Color(54, 68, 76, 255);

                    float noise = MathF.Sin(x * 0.085f) * MathF.Cos(y * 0.11f) + MathF.Sin((x + y) * 0.045f);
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

        public override void Update(float deltaTime, Rectangle canvasRect, Vector2 mousePos)
        {
            float dt = Math.Clamp(deltaTime, 0f, 0.1f);
            _elapsed += dt;

            UpdateBottomLayout(canvasRect);

            if (_finishPressTimer > 0f)
            {
                _finishPressTimer = MathF.Max(0f, _finishPressTimer - dt);
            }

            if (_audioCooldown > 0f)
            {
                _audioCooldown -= dt;
            }

            UpdateDebrisParticles(dt);
            UpdateWaterParticles(dt);

            if (_completedTriggered)
            {
                _hoverFinishBtn = false;
                _endTimer -= dt;
                if (_endTimer <= 0f)
                {
                    CompleteSuccess();
                }
                return;
            }

            if (_dirtyWorkingTexture == null)
            {
                return;
            }

            _hoverFinishBtn = _finishBtnRect.Contains(mousePos);

            Rectangle filterRect = GetFilterScreenRect(canvasRect);
            bool isDown = IsPrimaryMouseDown() && !_hoverFinishBtn;
            bool insideCanvas = canvasRect.Contains(mousePos) && !_hoverFinishBtn;

            if (!_isReadyToFinish && isDown && insideCanvas)
            {
                _sprayAnimPhase += dt * 28f;
                Vector2 nozzlePos = GetSprayerNozzleScreenPos(mousePos, isSpraying: true);
                bool hittingFilter = filterRect.Contains(mousePos);
                SpawnWaterSprayParticles(nozzlePos, mousePos, hittingFilter);
            }
            else
            {
                _sprayAnimPhase = 0f;
            }

            if (!_isReadyToFinish && isDown && filterRect.Contains(mousePos))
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

            if (!_isReadyToFinish)
            {
                _currentProgress = MathHelper.Clamp((float)_cleanedDirtyPixels / _totalDirtyPixels, 0f, 1f);
                if (_currentProgress >= TargetCleanRatio)
                {
                    _isReadyToFinish = true;
                    Array.Fill(_dirtyPixels, Color.Transparent);
                    _dirtyWorkingTexture.SetData(_dirtyPixels);
                    _currentProgress = 1f;
                    Context.Audio.PlayWireSnap();
                }
                UpdateStatusReadout();
            }
        }

        public override void OnMouseDown(MinigameMouseButton button, Vector2 mousePos, Rectangle canvasRect)
        {
            if (_completedTriggered || button != MinigameMouseButton.Left)
            {
                return;
            }

            UpdateBottomLayout(canvasRect);
            if (_finishBtnRect.Contains(mousePos))
            {
                OnConfirmShortcut();
            }
        }

        protected override void OnConfirmShortcut()
        {
            if (_completedTriggered)
            {
                return;
            }

            _finishPressTimer = 0.20f;

            if (_isReadyToFinish)
            {
                _completedTriggered = true;
                _endTimer = 0.35f;
                Context.Audio.PlayBeepSuccess();
                UpdateStatusReadout();
            }
            else
            {
                Context.Audio.PlayDialTick();
            }
        }

        private void ApplyBrushStroke(Vector2 fromTex, Vector2 toTex, Rectangle filterRect)
        {
            if (_dirtyWorkingTexture == null) return;

            float distance = Vector2.Distance(fromTex, toTex);
            float stepSize = Math.Max(1.8f, _brushRadiusTex * 0.35f);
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
                SpawnDebrisParticles(toTex, filterRect, sampleDebrisColor, Math.Min(4, 1 + newlyCleanedThisFrame / 22));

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

            UpdateBottomLayout(canvasRect);
            Rectangle filterRect = GetFilterScreenRect(canvasRect);

            // Sprites do filtro BallardTankFilterClean.png + BallardTankFilterDirty.png como prioridade
            sb.Draw(_cleanTexture, filterRect, Color.White);
            sb.Draw(_dirtyWorkingTexture, filterRect, Color.White);

            DrawDebrisParticles(sb);
            DrawWaterParticles(sb);

            bool overFinish = _finishBtnRect.Contains(mousePos);
            bool active = !_isReadyToFinish && IsPrimaryMouseDown() && !overFinish;
            bool insideCanvas = canvasRect.Contains(mousePos) && !overFinish;

            if (!_isReadyToFinish && filterRect.Contains(mousePos) && !overFinish)
            {
                float screenRadius = _brushRadiusTex * ((float)filterRect.Width / WorkingTextureSize);
                Color ringColor = active
                    ? MinigameRenderHelpers.CyanTelemetry * 0.72f
                    : MinigameRenderHelpers.CyanTelemetry * 0.45f;
                MinigameRenderHelpers.DrawCircleOutline(sb, mousePos, screenRadius, ringColor, segments: 32, width: 2);
            }

            DrawCleanProgressBarAndButton(sb);

            if (insideCanvas)
            {
                if (active)
                {
                    DrawWaterJetCone(sb, GetSprayerNozzleScreenPos(mousePos, isSpraying: true), mousePos);
                }

                // Sprayer.png mantido como prioridade absoluta para o cursor personalizado
                if (_cachedSprayerTexture != null && !_cachedSprayerTexture.IsDisposed)
                {
                    DrawSprayerCursor(sb, mousePos, active);
                }
            }
        }

        private Vector2 GetSprayerNozzleScreenPos(Vector2 mousePos, bool isSpraying)
        {
            Vector2 baseOffset = new Vector2(S(13f), S(5f));
            if (isSpraying)
            {
                float pulse = MathF.Sin(_sprayAnimPhase) * S(0.6f);
                return mousePos + baseOffset + new Vector2(S(1.1f) + pulse, S(1.1f));
            }
            return mousePos + baseOffset;
        }

        private void DrawSprayerCursor(SpriteBatch sb, Vector2 mousePos, bool isSpraying)
        {
            Texture2D tex = _cachedSprayerTexture!;
            Vector2 nozzleScreenPos = GetSprayerNozzleScreenPos(mousePos, isSpraying);

            float targetHeight = S(54f);
            float spriteScale = targetHeight / Math.Max(1, tex.Height);
            Vector2 origin = new Vector2(
                tex.Width * SprayerNozzleNormalized.X,
                tex.Height * SprayerNozzleNormalized.Y);

            float rotation = isSpraying ? -0.085f : 0f;

            sb.Draw(
                tex,
                nozzleScreenPos + new Vector2(S(2.5f), S(3f)),
                null,
                Color.Black * 0.35f,
                rotation,
                origin,
                spriteScale,
                SpriteEffects.None,
                0f);

            sb.Draw(
                tex,
                nozzleScreenPos,
                null,
                Color.White,
                rotation,
                origin,
                spriteScale,
                SpriteEffects.None,
                0f);
        }

        private void DrawWaterJetCone(SpriteBatch sb, Vector2 nozzlePos, Vector2 impactPos)
        {
            Vector2 dir = impactPos - nozzlePos;
            float dist = dir.Length();
            if (dist < 2f) return;

            dir /= dist;
            Vector2 perp = new Vector2(-dir.Y, dir.X);

            float spreadHalf = S(7.5f) + MathF.Sin(_sprayAnimPhase * 1.4f) * S(1.2f);
            Color coreColor = new Color(220, 246, 255, 165);
            Color mistColor = new Color(155, 225, 252, 95);

            GUI.DrawLine(sb, nozzlePos, impactPos, coreColor, Math.Max(2, Si(2.4f)));
            GUI.DrawLine(sb, nozzlePos + perp * S(1.2f), impactPos + perp * spreadHalf, mistColor, Math.Max(1, Si(1.6f)));
            GUI.DrawLine(sb, nozzlePos - perp * S(1.2f), impactPos - perp * spreadHalf, mistColor, Math.Max(1, Si(1.6f)));
        }

        private void DrawCleanProgressBarAndButton(SpriteBatch sb)
        {
            float normalizedFill = _isReadyToFinish
                ? 1f
                : MathHelper.Clamp(_currentProgress / TargetCleanRatio, 0f, 1f);

            Color fillColor = _isReadyToFinish
                ? GUIStyle.Green
                : Color.Lerp(GUIStyle.Orange, GUIStyle.Green, normalizedFill);

            if (!DrawDeviceProgressBar(sb, _progressBarRect, normalizedFill, fillColor))
            {
                DrawFallbackGuiProgressBar(sb, _progressBarRect, normalizedFill, fillColor);
            }

            int pctDisplay = _isReadyToFinish ? 100 : (int)MathF.Floor(_currentProgress * 100f);
            int targetPct = (int)MathF.Round(TargetCleanRatio * 100f);
            string progressLabel = _isReadyToFinish
                ? T("rte.ui.lpump_flt.ready", "CLEAN: 100% [OK]")
                : Tf("rte.ui.lpump_flt.progress", "CLEAN: {0}% / {1}%", pctDisplay, targetPct);

            float lblScale = ComputeFittedScale(progressLabel, Math.Max(20f, _progressBarRect.Width - Si(18)), 0.62f * Scale, 0.42f * Scale);
            DrawCrispCenteredText(sb, progressLabel, _progressBarRect.Center.ToVector2(), GUIStyle.TextColorBright, lblScale, shadow: true);

            // Botão vanilla DeviceButton ao lado da barra para confirmar a conclusão
            GUIComponent.ComponentState btnState = _finishPressTimer > 0f
                ? GUIComponent.ComponentState.Pressed
                : (_isReadyToFinish && _hoverFinishBtn ? GUIComponent.ComponentState.Hover : GUIComponent.ComponentState.None);

            string btnStyleName = MinigameRenderHelpers.GetStyle("DeviceButton") != null ? "DeviceButton" : "GUIButton";
            GUIComponentStyle? btnStyle = MinigameRenderHelpers.GetStyle(btnStyleName);
            Color baseBtnCol = btnStyle != null ? MinigameRenderHelpers.GetStateColor(btnStyle, btnState) : Color.White;

            if (_isReadyToFinish)
            {
                float pulseSlow = 0.55f + 0.45f * MathF.Sin(_elapsed * 5.8f);
                baseBtnCol = Color.Lerp(baseBtnCol, GUIStyle.Green, 0.24f + 0.14f * pulseSlow);
            }
            else
            {
                baseBtnCol *= 0.55f;
            }

            if (!MinigameRenderHelpers.DrawComponentStyle(sb, btnStyleName, _finishBtnRect, btnState, baseBtnCol))
            {
                GUI.DrawRectangle(sb, _finishBtnRect, baseBtnCol, isFilled: true);
                GUI.DrawRectangle(sb, _finishBtnRect, MinigameRenderHelpers.BorderSteel, isFilled: false);
            }

            string finishLabel = _isReadyToFinish
                ? T("rte.ui.lpump_flt.finish_ok", "FINISH [OK]")
                : T("rte.ui.lpump_flt.finish", "FINISH");

            Color textCol = _isReadyToFinish ? VanillaButtonTextDark : VanillaButtonTextDark * 0.60f;
            float btnScale = ComputeFittedScale(finishLabel, Math.Max(20f, _finishBtnRect.Width - Si(10)), Math.Clamp(_finishBtnRect.Height / 40f, 0.56f, 0.74f), 0.42f * Scale);
            DrawCrispCenteredText(sb, finishLabel, _finishBtnRect.Center.ToVector2(), textCol, btnScale, shadow: false);
        }

        private static bool DrawDeviceProgressBar(
            SpriteBatch sb,
            Rectangle barRect,
            float valueNorm,
            Color fillColor)
        {
            if (barRect.Width <= 4 || barRect.Height <= 4) return true;

            GUIComponentStyle? frameStyle = MinigameRenderHelpers.GetChildStyle("DeviceProgressBar", "GUIFrame");
            GUIComponentStyle? sliderStyle = MinigameRenderHelpers.GetChildStyle("DeviceProgressBar", "Slider");

            UISprite? frameUi = GetFirstSprite(frameStyle, GUIComponent.ComponentState.None);
            UISprite? sliderUi = GetFirstSprite(sliderStyle, GUIComponent.ComponentState.None);

            if (frameUi?.Sprite?.Texture == null || sliderUi?.Sprite?.Texture == null)
            {
                return false;
            }

            DrawHorizontalClippedBarSprite(sb, frameUi, barRect, barRect.X, barRect.Right, Color.White);

            Rectangle fSrc = frameUi.Sprite.SourceRect;
            int sliceL = fSrc.Width == 134 ? 30 : Math.Max(4, fSrc.Width / 5);
            int sliceR = fSrc.Width == 134 ? 30 : Math.Max(4, fSrc.Width / 5);
            float capScale = Math.Min(1f, Math.Min(barRect.Height / (float)Math.Max(1, fSrc.Height), barRect.Width / (float)Math.Max(1, sliceL + sliceR)));
            int leftCapW = (int)MathF.Round(sliceL * capScale);
            int rightCapW = (int)MathF.Round(sliceR * capScale);

            int trackInsetL = Math.Max(4, (int)MathF.Round(leftCapW * 0.42f));
            int trackInsetR = Math.Max(4, (int)MathF.Round(rightCapW * 0.42f));
            Rectangle trackRect = new Rectangle(
                barRect.X + trackInsetL,
                barRect.Y,
                Math.Max(4, barRect.Width - trackInsetL - trackInsetR),
                barRect.Height);

            float clampedVal = Math.Clamp(valueNorm, 0f, 1f);
            if (clampedVal > 0.001f)
            {
                int needleX = Math.Clamp(trackRect.X + (int)MathF.Round(trackRect.Width * clampedVal), trackRect.X, trackRect.Right);
                int clipFillEnd = clampedVal >= 0.999f ? barRect.Right : needleX;
                DrawHorizontalClippedBarSprite(sb, sliderUi, barRect, barRect.X, clipFillEnd, fillColor);
            }

            return true;
        }

        private static void DrawHorizontalClippedBarSprite(
            SpriteBatch sb,
            UISprite uiSprite,
            Rectangle destRect,
            int clipX0,
            int clipX1,
            Color color)
        {
            Sprite? sprite = uiSprite.Sprite;
            Texture2D? tex = sprite?.Texture;
            if (sprite == null || tex == null || destRect.Width <= 0 || destRect.Height <= 0)
            {
                return;
            }

            int cx0 = Math.Clamp(clipX0, destRect.X, destRect.Right);
            int cx1 = Math.Clamp(clipX1, destRect.X, destRect.Right);
            if (cx1 <= cx0)
            {
                return;
            }

            Rectangle src = sprite.SourceRect;
            if (src.Width <= 0 || src.Height <= 0)
            {
                return;
            }

            if (src.Width != 134 || src.Height != 67)
            {
                if (cx0 == destRect.X && cx1 == destRect.Right)
                {
                    uiSprite.Draw(sb, destRect, color);
                }
                else
                {
                    float u0 = (cx0 - destRect.X) / (float)destRect.Width;
                    float u1 = (cx1 - destRect.X) / (float)destRect.Width;
                    int sx0 = src.X + (int)MathF.Round(src.Width * u0);
                    int sx1 = src.X + (int)MathF.Round(src.Width * u1);
                    int sw = Math.Max(1, sx1 - sx0);
                    if (sx0 + sw > src.Right) sw = Math.Max(1, src.Right - sx0);
                    sb.Draw(tex, new Rectangle(cx0, destRect.Y, cx1 - cx0, destRect.Height), new Rectangle(sx0, src.Y, sw, src.Height), color);
                }
                return;
            }

            const int sL = 30;
            const int sM = 74;
            const int sR = 30;
            const int sT = 32;
            const int sMH = 3;
            const int sB = 32;

            float capScale = Math.Min(1f, Math.Min(destRect.Height / (float)src.Height, destRect.Width / (float)(sL + sR)));
            int dL = Math.Max(1, (int)MathF.Round(sL * capScale));
            int dR = Math.Max(1, (int)MathF.Round(sR * capScale));
            if (dL + dR > destRect.Width)
            {
                dL = destRect.Width / 2;
                dR = destRect.Width - dL;
            }
            int dM = destRect.Width - dL - dR;

            float vScale = destRect.Height / (float)src.Height;
            int dT = Math.Clamp((int)MathF.Round(sT * vScale), 1, Math.Max(1, destRect.Height / 2));
            int dB = Math.Clamp((int)MathF.Round(sB * vScale), 1, Math.Max(1, destRect.Height - dT));
            int dMH = Math.Max(0, destRect.Height - dT - dB);

            int dx0 = destRect.X;
            int dx1 = dx0 + dL;
            int dx2 = dx1 + dM;

            DrawClippedRowBand(sb, tex, dx0, dL, src.X, sL, destRect.Y, dT, dMH, dB, src.Y, sT, sMH, sB, cx0, cx1, color);
            if (dM > 0)
            {
                DrawClippedRowBand(sb, tex, dx1, dM, src.X + sL, sM, destRect.Y, dT, dMH, dB, src.Y, sT, sMH, sB, cx0, cx1, color);
            }
            DrawClippedRowBand(sb, tex, dx2, dR, src.X + sL + sM, sR, destRect.Y, dT, dMH, dB, src.Y, sT, sMH, sB, cx0, cx1, color);
        }

        private static void DrawClippedRowBand(
            SpriteBatch sb,
            Texture2D tex,
            int bandDestX,
            int bandDestW,
            int bandSrcX,
            int bandSrcW,
            int destY,
            int dT,
            int dMH,
            int dB,
            int srcY,
            int sT,
            int sMH,
            int sB,
            int clipX0,
            int clipX1,
            Color color)
        {
            if (bandDestW <= 0) return;

            int ov0 = Math.Max(bandDestX, clipX0);
            int ov1 = Math.Min(bandDestX + bandDestW, clipX1);
            if (ov1 <= ov0) return;

            float u0 = (ov0 - bandDestX) / (float)bandDestW;
            float u1 = (ov1 - bandDestX) / (float)bandDestW;
            int maxSx = bandSrcX + bandSrcW;
            int sx0 = Math.Clamp(bandSrcX + (int)MathF.Round(bandSrcW * u0), bandSrcX, maxSx - 1);
            int sx1 = Math.Clamp(bandSrcX + (int)MathF.Round(bandSrcW * u1), sx0 + 1, maxSx);
            int sw = sx1 - sx0;
            int dw = ov1 - ov0;

            if (dT > 0)
            {
                sb.Draw(tex, new Rectangle(ov0, destY, dw, dT), new Rectangle(sx0, srcY, sw, sT), color);
            }
            if (dMH > 0)
            {
                sb.Draw(tex, new Rectangle(ov0, destY + dT, dw, dMH), new Rectangle(sx0, srcY + sT, sw, sMH), color);
            }
            if (dB > 0)
            {
                sb.Draw(tex, new Rectangle(ov0, destY + dT + dMH, dw, dB), new Rectangle(sx0, srcY + sT + sMH, sw, sB), color);
            }
        }

        private static void DrawFallbackGuiProgressBar(
            SpriteBatch sb,
            Rectangle barRect,
            float valueNorm,
            Color fillColor)
        {
            if (barRect.Width <= 4 || barRect.Height <= 4) return;

            GUIComponentStyle? barStyle = MinigameRenderHelpers.GetStyle("GUIProgressBar");
            GUIComponentStyle? frameStyle = MinigameRenderHelpers.GetChildStyle("GUIProgressBar", "GUIFrame");
            GUIComponentStyle? sliderStyle = MinigameRenderHelpers.GetChildStyle("GUIProgressBar", "Slider");

            if (!DrawStyleNode(sb, frameStyle, barRect, GUIComponent.ComponentState.None, Color.White))
            {
                MinigameRenderHelpers.DrawPanelBox(sb, barRect, new Color(14, 18, 20, 250), MinigameRenderHelpers.BorderSteel, 1);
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

            int fillW = (int)MathF.Round(innerRect.Width * Math.Clamp(valueNorm, 0f, 1f));
            if (fillW > 0)
            {
                Rectangle fillRect = new Rectangle(innerRect.X, innerRect.Y, fillW, innerRect.Height);
                if (!DrawStyleNode(sb, sliderStyle, fillRect, GUIComponent.ComponentState.None, fillColor))
                {
                    GUI.DrawRectangle(sb, fillRect, fillColor, isFilled: true);
                }
            }
        }

        private static UISprite? GetFirstSprite(GUIComponentStyle? style, GUIComponent.ComponentState state)
        {
            if (style?.Sprites == null) return null;

            if (!style.Sprites.TryGetValue(state, out var spriteList) || spriteList == null || spriteList.Count == 0)
            {
                if (!style.Sprites.TryGetValue(GUIComponent.ComponentState.None, out spriteList) || spriteList == null || spriteList.Count == 0)
                {
                    return null;
                }
            }

            return spriteList[0];
        }

        private static bool DrawStyleNode(
            SpriteBatch sb,
            GUIComponentStyle? style,
            Rectangle rect,
            GUIComponent.ComponentState state,
            Color color)
        {
            if (style?.Sprites == null || rect.Width <= 0 || rect.Height <= 0)
            {
                return false;
            }

            if (!style.Sprites.TryGetValue(state, out var spriteList) || spriteList == null || spriteList.Count == 0)
            {
                if (!style.Sprites.TryGetValue(GUIComponent.ComponentState.None, out spriteList) || spriteList == null || spriteList.Count == 0)
                {
                    return false;
                }
            }

            bool drew = false;
            for (int i = 0; i < spriteList.Count; i++)
            {
                UISprite uiSprite = spriteList[i];
                if (uiSprite?.Sprite != null)
                {
                    uiSprite.Draw(sb, rect, color);
                    drew = true;
                }
            }
            return drew;
        }

        private static float ComputeFittedScale(string text, float maxWidth, float desiredScale, float minScale)
        {
            if (string.IsNullOrEmpty(text) || maxWidth <= 8f) return desiredScale;
            GUIFont? refFont = GUIStyle.SmallFont ?? GUIStyle.Font;
            if (refFont == null) return desiredScale;

            float widthAtDesired = refFont.MeasureString(text).X * desiredScale;
            if (widthAtDesired <= maxWidth || widthAtDesired <= 1f) return desiredScale;

            return Math.Clamp(desiredScale * (maxWidth / widthAtDesired), minScale, desiredScale);
        }

        private void SpawnWaterSprayParticles(Vector2 nozzlePos, Vector2 targetPos, bool hittingFilter)
        {
            Vector2 axis = targetPos - nozzlePos;
            float baseAngle = axis.LengthSquared() > 0.01f
                ? MathF.Atan2(axis.Y, axis.X)
                : MathHelper.Pi + 0.35f;

            for (int i = 0; i < 5; i++)
            {
                if (_waterParticles.Count >= 96) _waterParticles.RemoveAt(0);

                float angleOffset = (float)(Rng.NextDouble() * 0.44 - 0.22);
                float angle = baseAngle + angleOffset;
                float speed = S(210f + (float)Rng.NextDouble() * 140f);
                Vector2 vel = new Vector2(MathF.Cos(angle), MathF.Sin(angle)) * speed;

                Color dropletColor = Rng.NextDouble() > 0.35
                    ? new Color(195, 240, 255, 200)
                    : new Color(240, 250, 255, 215);

                _waterParticles.Add(new WaterParticle
                {
                    Position = nozzlePos + new Vector2((float)(Rng.NextDouble() * 3.0 - 1.5), (float)(Rng.NextDouble() * 3.0 - 1.5)),
                    Velocity = vel,
                    Color = dropletColor,
                    Life = 0f,
                    MaxLife = 0.09f + (float)Rng.NextDouble() * 0.07f,
                    Size = S(1.8f + (float)Rng.NextDouble() * 1.4f),
                    IsStreak = true
                });
            }

            if (hittingFilter)
            {
                for (int i = 0; i < 3; i++)
                {
                    if (_waterParticles.Count >= 96) _waterParticles.RemoveAt(0);

                    float splashAngle = (float)(Rng.NextDouble() * MathHelper.TwoPi);
                    float splashSpeed = S(35f + (float)Rng.NextDouble() * 65f);

                    _waterParticles.Add(new WaterParticle
                    {
                        Position = targetPos + new Vector2((float)(Rng.NextDouble() * 12.0 - 6.0), (float)(Rng.NextDouble() * 12.0 - 6.0)),
                        Velocity = new Vector2(MathF.Cos(splashAngle) * splashSpeed, MathF.Sin(splashAngle) * splashSpeed - S(15f)),
                        Color = new Color(175, 232, 255, 175),
                        Life = 0f,
                        MaxLife = 0.16f + (float)Rng.NextDouble() * 0.14f,
                        Size = S(2.0f + (float)Rng.NextDouble() * 1.5f),
                        IsStreak = false
                    });
                }
            }
        }

        private void UpdateWaterParticles(float deltaTime)
        {
            for (int i = _waterParticles.Count - 1; i >= 0; i--)
            {
                var p = _waterParticles[i];
                p.Life += deltaTime;
                if (p.Life >= p.MaxLife)
                {
                    _waterParticles.RemoveAt(i);
                    continue;
                }

                if (!p.IsStreak)
                {
                    p.Velocity.Y += S(140f) * deltaTime;
                }

                p.Position += p.Velocity * deltaTime;
                _waterParticles[i] = p;
            }
        }

        private void DrawWaterParticles(SpriteBatch sb)
        {
            for (int i = 0; i < _waterParticles.Count; i++)
            {
                var p = _waterParticles[i];
                float alpha = 1f - (p.Life / p.MaxLife);
                Color c = new Color(p.Color.R, p.Color.G, p.Color.B, (byte)(p.Color.A * alpha));

                if (p.IsStreak)
                {
                    Vector2 tail = p.Position - p.Velocity * 0.022f;
                    GUI.DrawLine(sb, tail, p.Position, c, Math.Max(1, (int)MathF.Round(p.Size)));
                }
                else
                {
                    int sz = Math.Max(2, (int)MathF.Round(p.Size));
                    GUI.DrawRectangle(sb, new Rectangle((int)p.Position.X, (int)p.Position.Y, sz, sz), c, isFilled: true);
                }
            }
        }

        private void SpawnDebrisParticles(Vector2 texPos, Rectangle filterRect, Color baseColor, int count)
        {
            Vector2 screenPos = new Vector2(
                filterRect.X + (texPos.X / WorkingTextureSize) * filterRect.Width,
                filterRect.Y + (texPos.Y / WorkingTextureSize) * filterRect.Height);

            for (int i = 0; i < count; i++)
            {
                if (_debrisParticles.Count >= 56) _debrisParticles.RemoveAt(0);

                _debrisParticles.Add(new DebrisParticle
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

        private void UpdateDebrisParticles(float deltaTime)
        {
            for (int i = _debrisParticles.Count - 1; i >= 0; i--)
            {
                var p = _debrisParticles[i];
                p.Life += deltaTime;
                if (p.Life >= p.MaxLife)
                {
                    _debrisParticles.RemoveAt(i);
                    continue;
                }

                p.Velocity.Y += 240f * deltaTime;
                p.Position += p.Velocity * deltaTime;
                _debrisParticles[i] = p;
            }
        }

        private void DrawDebrisParticles(SpriteBatch sb)
        {
            for (int i = 0; i < _debrisParticles.Count; i++)
            {
                var p = _debrisParticles[i];
                float alpha = 1f - (p.Life / p.MaxLife);
                Color c = new Color(p.Color.R, p.Color.G, p.Color.B, (byte)(255 * alpha));
                int sz = Math.Max(2, (int)p.Size);
                GUI.DrawRectangle(sb, new Rectangle((int)p.Position.X, (int)p.Position.Y, sz, sz), c, isFilled: true);
            }
        }

        private void UpdateBottomLayout(Rectangle canvasRect)
        {
            if (canvasRect == Rectangle.Empty) return;

            int padX = Math.Max(4, Si(6));
            int padBot = Math.Max(4, Si(5));
            int barH = Math.Clamp((int)(canvasRect.Height * 0.11f), Si(22), Si(32));
            int gap = Math.Max(6, Si(8));

            _bottomBarRect = new Rectangle(
                canvasRect.X + padX,
                canvasRect.Bottom - padBot - barH,
                Math.Max(80, canvasRect.Width - padX * 2),
                barH);

            int btnW = Math.Clamp((int)(_bottomBarRect.Width * 0.30f), Si(82), Si(155));
            int progW = Math.Max(Si(60), _bottomBarRect.Width - btnW - gap);

            _progressBarRect = new Rectangle(_bottomBarRect.X, _bottomBarRect.Y, progW, barH);
            _finishBtnRect = new Rectangle(_progressBarRect.Right + gap, _bottomBarRect.Y, btnW, barH);
        }

        private Rectangle GetFilterScreenRect(Rectangle canvasRect)
        {
            int maxW = Math.Max(Si(100), canvasRect.Width - Si(6));
            int bottomReserve = Math.Max(Si(30), _bottomBarRect.Height + Si(10));
            int maxH = Math.Max(Si(100), canvasRect.Height - bottomReserve);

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

            Vector2 jitter = GetJitter(0.45f);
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
            if (_completedTriggered)
            {
                StatusReadout = T("rte.ui.lpump_flt.status_done", "FILTER CLEAN [OK]");
            }
            else if (_isReadyToFinish)
            {
                StatusReadout = T("rte.ui.lpump_flt.status_ready", "READY | CLICK FINISH");
            }
            else
            {
                int pct = (int)MathF.Floor(_currentProgress * 100f);
                int targetPct = (int)MathF.Round(TargetCleanRatio * 100f);
                StatusReadout = Tf("rte.ui.lpump_flt.status", "FILTER: {0}% / {1}%", pct, targetPct);
            }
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