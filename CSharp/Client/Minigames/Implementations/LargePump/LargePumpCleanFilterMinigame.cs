#if CLIENT
using System;
using System.Collections.Generic;
using System.IO;
using Barotrauma;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using RepairTasksEvolved.Client.UI;
using RepairTasksEvolved.Config;
using RepairTasksEvolved.Core;

namespace RepairTasksEvolved.Client.Minigames.Implementations.LargePump
{
    public sealed partial class LargePumpCleanFilterMinigame : RepairMinigameBase, IDisposable
    {
        private const float TargetCleanRatio = ModBalanceConfig.Minigames.LargePumpFilter.TargetCleanRatio;
        private const int WorkingTextureSize = 512;
        private const int MaxDebrisParticles = 56;
        private const int MaxWaterParticles = 96;

        // Âncora normalizada da ponta do bico pulverizador em Sprayer.png (superior esquerdo)
        private static readonly Vector2 SprayerNozzleNormalized = new Vector2(0.11f, 0.17f);

        private static bool _templateCached;
        private static Color[]? _cachedCleanPixels;
        private static Color[]? _cachedDirtyTemplatePixels;
        private static float _cachedAspect = 1f;
        private static int _cachedTotalDirtyPixels = 1;
        private static GraphicsDevice? _sharedCleanDevice;
        private static Texture2D? _sharedCleanTexture;

        private Texture2D? _cleanTexture;
        private Texture2D? _dirtyWorkingTexture;
        private Texture2D? _cachedSprayerTexture;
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

        private Rectangle _lastLayoutCanvas = Rectangle.Empty;
        private float _lastLayoutScale = -1f;
        private float _lastLayoutAspect = -1f;
        private Rectangle _bottomBarRect = Rectangle.Empty;
        private Rectangle _progressBarRect = Rectangle.Empty;
        private Rectangle _finishBtnRect = Rectangle.Empty;
        private Rectangle _baseFilterRect = Rectangle.Empty;
        private bool _hoverFinishBtn;

        private string _txtReady = "CLEAN: 100% [OK]";
        private string _txtProgressPattern = "CLEAN: {0}% / {1}%";
        private string _txtFinish = "FINISH";
        private string _txtFinishOk = "FINISH [OK]";
        private string _txtStatusDone = "FILTER CLEAN [OK]";
        private string _txtStatusReady = "READY | CLICK FINISH";
        private string _txtStatusPattern = "FILTER: {0}% / {1}%";
        private bool _progressFormatInvalid;
        private bool _statusFormatInvalid;

        private int _cachedStatusKey = int.MinValue;
        private int _cachedProgressLabelKey = int.MinValue;
        private string _cachedProgressLabel = string.Empty;
        private int _cachedProgressBarW = -1;
        private float _cachedProgressLabelScale = 0.62f;
        private float _lastProgressLabelScaleBase = -1f;
        private GUIFont? _lastProgressLabelFont;

        private readonly DebrisParticle[] _debrisParticles = new DebrisParticle[MaxDebrisParticles];
        private readonly WaterParticle[] _waterParticles = new WaterParticle[MaxWaterParticles];
        private int _debrisWriteIdx;
        private int _waterWriteIdx;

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
            if (canvasRect == Rectangle.Empty || _completedTriggered || IsEndingTransition) return false;

            EnsureLayout(canvasRect);
            if (UiGeometry.ContainsPoint(_finishBtnRect, mousePos)) return false;

            Texture2D? sprayerTex = GetSprayerTexture();
            return sprayerTex != null &&
                   !sprayerTex.IsDisposed &&
                   UiGeometry.ContainsPoint(canvasRect, mousePos);
        }

        private Texture2D? GetSprayerTexture()
        {
            if (_cachedSprayerTexture == null || _cachedSprayerTexture.IsDisposed)
            {
                _cachedSprayerTexture = SharedTextureCache.GetOrLoad(AssetManifest.Sprayer, premultiplyAlpha: true);
            }
            return _cachedSprayerTexture;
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

            Array.Clear(_debrisParticles, 0, _debrisParticles.Length);
            Array.Clear(_waterParticles, 0, _waterParticles.Length);
            _debrisWriteIdx = 0;
            _waterWriteIdx = 0;

            _lastLayoutCanvas = Rectangle.Empty;
            _lastLayoutScale = -1f;
            _lastLayoutAspect = -1f;

            _txtReady = T("rte.ui.lpump_flt.ready", "CLEAN: 100% [OK]");
            _txtProgressPattern = T("rte.ui.lpump_flt.progress", "CLEAN: {0}% / {1}%");
            _txtFinish = T("rte.ui.lpump_flt.finish", "FINISH");
            _txtFinishOk = T("rte.ui.lpump_flt.finish_ok", "FINISH [OK]");
            _txtStatusDone = T("rte.ui.lpump_flt.status_done", "FILTER CLEAN [OK]");
            _txtStatusReady = T("rte.ui.lpump_flt.status_ready", "READY | CLICK FINISH");
            _txtStatusPattern = T("rte.ui.lpump_flt.status", "FILTER: {0}% / {1}%");
            _progressFormatInvalid = false;
            _statusFormatInvalid = false;

            _cachedStatusKey = int.MinValue;
            _cachedProgressLabelKey = int.MinValue;
            _cachedProgressBarW = -1;
            _lastProgressLabelFont = null;

            float difficulty = MathHelper.Clamp(Context.FinalDifficulty, 0f, 1f);
            _brushRadiusTex = MathHelper.Lerp(
                ModBalanceConfig.Minigames.LargePumpFilter.BrushRadiusEasyTex,
                ModBalanceConfig.Minigames.LargePumpFilter.BrushRadiusHardTex,
                difficulty);

            _cachedSprayerTexture = SharedTextureCache.GetOrLoad(AssetManifest.Sprayer, premultiplyAlpha: true);
            LoadAndPrepareTextures();
            UpdateStatusReadout();
        }

        private void EnsureTemplatePixelsLoaded()
        {
            if (_templateCached && _cachedCleanPixels != null && _cachedDirtyTemplatePixels != null) return;

            string cleanPath = AssetManifest.ResolveFullPath(AssetManifest.BallastTankFilterClean);
            string dirtyPath = AssetManifest.ResolveFullPath(AssetManifest.BallastTankFilterDirty);

            Color[]? cleanPixels = null;
            Color[]? dirtyPixels = null;
            float aspect = 1f;

            bool cleanExists = !string.IsNullOrEmpty(cleanPath) && File.Exists(cleanPath);
            bool dirtyExists = !string.IsNullOrEmpty(dirtyPath) && File.Exists(dirtyPath);

            if (cleanExists && dirtyExists)
            {
                try
                {
                    using Texture2D? rawClean = TextureLoader.FromFile(cleanPath, compress: false);
                    using Texture2D? rawDirty = TextureLoader.FromFile(dirtyPath, compress: false);

                    if (rawClean != null && !rawClean.IsDisposed && rawClean.Format == SurfaceFormat.Color &&
                        rawDirty != null && !rawDirty.IsDisposed && rawDirty.Format == SurfaceFormat.Color)
                    {
                        int srcW = rawClean.Width;
                        int srcH = rawClean.Height;

                        Color[] fullClean = new Color[srcW * srcH];
                        rawClean.GetData(fullClean);
                        SharedTextureCache.PremultiplyAlphaIfStraight(fullClean);
                        ApplyExteriorTransparencyMask(fullClean, srcW, srcH);

                        Color[] fullDirty;
                        if (rawDirty.Width == srcW && rawDirty.Height == srcH)
                        {
                            fullDirty = new Color[srcW * srcH];
                            rawDirty.GetData(fullDirty);
                            SharedTextureCache.PremultiplyAlphaIfStraight(fullDirty);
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
                        ModLog.Warn("Ballast filter textures returned null, disposed, or non-Color format. Using procedural fallback.");
                    }
                }
                catch (Exception ex)
                {
                    ModLog.Error("Failed to load ballast filter textures from AssetManifest", ex);
                }
            }
            else
            {
                ModLog.Warn($"Ballast filter asset missing (cleanExists={cleanExists}, dirtyExists={dirtyExists}). Using procedural fallback.");
            }

            if (cleanPixels == null || dirtyPixels == null)
            {
                GenerateProceduralFallback(out cleanPixels, out dirtyPixels);
                aspect = 1f;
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

            GraphicsDevice? gd = GameMain.Instance?.GraphicsDevice;
            if (gd == null || gd.IsDisposed)
            {
                ModLog.Warn("GraphicsDevice unavailable while initializing LargePumpCleanFilterMinigame textures.");
                return;
            }

            if (!ReferenceEquals(_sharedCleanDevice, gd) || _sharedCleanTexture == null || _sharedCleanTexture.IsDisposed)
            {
                if (_sharedCleanTexture != null && !_sharedCleanTexture.IsDisposed)
                {
                    _sharedCleanTexture.Dispose();
                }
                _sharedCleanDevice = gd;
                _sharedCleanTexture = new Texture2D(gd, WorkingTextureSize, WorkingTextureSize);
                _sharedCleanTexture.SetData(_cachedCleanPixels);
            }
            _cleanTexture = _sharedCleanTexture;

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

            if (maxX < minX || maxY < minY) return new Rectangle(0, 0, width, height);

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
            SharedTextureCache.PremultiplyAlphaIfStraight(src);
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

            if (transparentBorderPixels > totalBorderPixels * 0.2f) return;

            int rSum = 0, gSum = 0, bSum = 0, count = 0;
            const int sampleSpan = 3;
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

            EnsureLayout(canvasRect);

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

            if (_completedTriggered || IsEndingTransition)
            {
                _hoverFinishBtn = false;
                if (_completedTriggered)
                {
                    _endTimer -= dt;
                    if (_endTimer <= 0f)
                    {
                        CompleteSuccess();
                    }
                }
                return;
            }

            if (_dirtyWorkingTexture == null || canvasRect == Rectangle.Empty) return;

            _hoverFinishBtn = UiGeometry.ContainsPoint(_finishBtnRect, mousePos);

            Rectangle filterRect = GetFilterScreenRect();
            bool isDown = IsPrimaryMouseDown() && !_hoverFinishBtn;
            bool insideCanvas = UiGeometry.ContainsPoint(canvasRect, mousePos) && !_hoverFinishBtn;

            if (!_isReadyToFinish && isDown && insideCanvas)
            {
                _sprayAnimPhase += dt * 28f;
                Vector2 nozzlePos = GetSprayerNozzleScreenPos(mousePos, isSpraying: true);
                bool hittingFilter = UiGeometry.ContainsPoint(filterRect, mousePos);
                SpawnWaterSprayParticles(nozzlePos, mousePos, hittingFilter);
            }
            else
            {
                _sprayAnimPhase = 0f;
            }

            if (!_isReadyToFinish && isDown && UiGeometry.ContainsPoint(filterRect, mousePos))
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
            if (_completedTriggered || IsEndingTransition || button != MinigameMouseButton.Left || canvasRect == Rectangle.Empty) return;

            EnsureLayout(canvasRect);
            if (UiGeometry.ContainsPoint(_finishBtnRect, mousePos))
            {
                OnConfirmShortcut();
            }
        }

        protected override void OnConfirmShortcut()
        {
            if (_completedTriggered || IsEndingTransition) return;

            _finishPressTimer = 0.20f;

            if (_isReadyToFinish)
            {
                TriggerSuccessTransition(0.54f, playAudio: true);
                UpdateStatusReadout();
            }
            else
            {
                // Pressionar o botão antes de concluir a limpeza gera falha após curta animação.
                TriggerFailureTransition(0.46f, playAudio: true);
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
                        if (distSq > rSq) continue;

                        int idx = rowOffset + x;
                        Color current = _dirtyPixels[idx];
                        if (current.A == 0) continue;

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
    }
}
#endif
