#if CLIENT
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using Barotrauma;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Input;
using RepairTasksEvolved.Client.UI;

namespace RepairTasksEvolved.Client.Minigames.Implementations.Engine
{
    public sealed class EngineShaftSkillCheckMinigame : RepairMinigameBase
    {
        private const int RequiredLocks = 5;
        private const int MaxSparks = 32;

        private struct SparkParticle
        {
            public Vector2 Position;
            public Vector2 Velocity;
            public float Life;
            public float MaxLife;
            public Color Color;
        }

        private static Texture2D? _pixelTex;
        private static Texture2D? _circleTex;

        private static bool _vanillaBulbResolved;
        private static Sprite? _vanillaBulbOffSprite;
        private static Sprite? _vanillaBulbGreenSprite;
        private static Texture2D? _vanillaUiAtlasDevicesTex;
        private static Rectangle _vanillaBulbOffRect;
        private static Rectangle _vanillaBulbGreenRect;

        private readonly SparkParticle[] _sparks = new SparkParticle[MaxSparks];

        private int _locksCompleted;
        private float _cursorPos;
        private int _direction;
        private float _targetCenter;
        private float _targetHalfWidth;
        private float _sweepSpeed;
        private float _hitFlashTimer;
        private float _lastLockNormPos;
        private float _shaftScrollPhase;
        private float _animTime;

        protected override void OnInitialize()
        {
            EnsureRenderTextures();
            EnsureVanillaDeviceBulbResolved();

            _locksCompleted = 0;
            _cursorPos = 0.08f;
            _direction = 1;
            _hitFlashTimer = 0f;
            _lastLockNormPos = 0.5f;
            _shaftScrollPhase = 0f;
            _animTime = 0f;

            for (int i = 0; i < MaxSparks; i++)
            {
                _sparks[i].Life = 0f;
            }

            float skill = Context.EffectiveSkillFactor;
            _targetHalfWidth = MathHelper.Lerp(0.065f, 0.125f, skill);
            _sweepSpeed = MathHelper.Lerp(0.95f, 0.62f, skill) * MathHelper.Lerp(0.88f, 1.22f, Context.FinalDifficulty);

            PickNextTargetZone();
            UpdateStatusReadout();
        }

        private void PickNextTargetZone()
        {
            float margin = _targetHalfWidth + 0.10f;
            float min = margin;
            float max = 1f - margin;

            float candidate = min + (float)Rng.NextDouble() * Math.Max(0.05f, max - min);
            if (MathF.Abs(candidate - _cursorPos) < _targetHalfWidth + 0.18f)
            {
                candidate = _cursorPos < 0.5f
                    ? Math.Min(max, _cursorPos + 0.34f)
                    : Math.Max(min, _cursorPos - 0.34f);
            }

            _targetCenter = Math.Clamp(candidate, min, max);
        }

        private bool IsCursorInTargetZone()
        {
            return MathF.Abs(_cursorPos - _targetCenter) <= _targetHalfWidth;
        }

        public override void Update(float deltaTime, Rectangle canvasRect, Vector2 mousePos)
        {
            _animTime += deltaTime;

            if (_hitFlashTimer > 0f)
            {
                _hitFlashTimer = Math.Max(0f, _hitFlashTimer - deltaTime);
            }

            float rpmFactor = 1.0f + (_locksCompleted * 0.38f);
            _shaftScrollPhase = (_shaftScrollPhase + deltaTime * 1.45f * rpmFactor) % 1f;

            UpdateSparks(deltaTime);

            float stageMultiplier = 1f + (_locksCompleted * 0.12f);
            _cursorPos += _direction * _sweepSpeed * stageMultiplier * deltaTime;

            if (_cursorPos >= 1f)
            {
                _cursorPos = 1f;
                _direction = -1;
            }
            else if (_cursorPos <= 0f)
            {
                _cursorPos = 0f;
                _direction = 1;
            }

            UpdateStatusReadout();
        }

        public override void OnMouseDown(MinigameMouseButton button, Vector2 mousePos, Rectangle canvasRect)
        {
            if (button != MinigameMouseButton.Left) return;

            GetLayout(canvasRect, out Rectangle housingRect, out Rectangle engageBtn);
            if (engageBtn.Contains(mousePos) || housingRect.Contains(mousePos))
            {
                AttemptCouplingLock();
            }
        }

        public override void OnKeyDown(Keys key)
        {
            if (key == Keys.Space || key == Keys.Enter)
            {
                AttemptCouplingLock();
            }
        }

        protected override void OnConfirmShortcut()
        {
            AttemptCouplingLock();
        }

        private void AttemptCouplingLock()
        {
            if (IsCursorInTargetZone())
            {
                _lastLockNormPos = _cursorPos;
                _locksCompleted++;
                _hitFlashTimer = 0.34f;
                Context.Audio.PlayTorqueClick();

                SpawnLockSparks(_lastLockNormPos, 14);

                if (_locksCompleted >= RequiredLocks)
                {
                    UpdateStatusReadout();
                    CompleteSuccess();
                    return;
                }

                _direction = -_direction;
                PickNextTargetZone();
                UpdateStatusReadout();
            }
            else
            {
                Context.Audio.PlayBuzzError();
                CompleteFailure();
            }
        }

        private void UpdateStatusReadout()
        {
            int rpm = 420 + _locksCompleted * 150 + (int)(_cursorPos * 95);
            StatusReadout = Tf("rte.ui.eng_shaft.status", "SYNC: {0}/{1} | {2} RPM", _locksCompleted, RequiredLocks, rpm);
        }

        public override void Draw(SpriteBatch sb, Rectangle canvasRect, Vector2 mousePos)
        {
            EnsureRenderTextures();
            EnsureVanillaDeviceBulbResolved();
            GetLayout(canvasRect, out Rectangle housingRect, out Rectangle engageBtn);

            bool inZone = IsCursorInTargetZone();

            // 1. Lâmpadas no topo
            int headerY = canvasRect.Y + Si(5);
            int headerH = Si(18);

            int bulbSize = Math.Max(Si(14), Si(16));
            int bulbGap = Si(3);
            int totalBulbsW = RequiredLocks * bulbSize + (RequiredLocks - 1) * bulbGap;
            int bulbStartX = canvasRect.Right - Si(8) - totalBulbsW;
            int bulbY = headerY + (headerH - bulbSize) / 2;

            for (int i = 0; i < RequiredLocks; i++)
            {
                bool locked = i < _locksCompleted;
                var bulbRect = new Rectangle(bulbStartX + i * (bulbSize + bulbGap), bulbY, bulbSize, bulbSize);
                DrawVanillaDeviceBulb(sb, bulbRect, locked);
            }

            // 2. Carcaça mecânica principal
            Vector2 jitter = Context.MotionTracker.MechanicalJitterPixels * (0.35f * (1f - 0.5f * Context.EffectiveSkillFactor));
            float recoilY = _hitFlashTimer > 0f
                ? MathF.Sin((_hitFlashTimer / 0.34f) * MathHelper.Pi) * S(1.6f)
                : 0f;

            var jitteredHousing = new Rectangle(
                housingRect.X + (int)MathF.Round(jitter.X),
                housingRect.Y + (int)MathF.Round(jitter.Y + recoilY),
                housingRect.Width,
                housingRect.Height);

            Color housingBorder = _hitFlashTimer > 0f
                ? MinigameRenderHelpers.NominalGreen
                : (inZone ? MinigameRenderHelpers.CyanTelemetry : MinigameRenderHelpers.BorderSteel);

            MinigameRenderHelpers.DrawPanelBox(sb, jitteredHousing, new Color(13, 18, 22, 255), housingBorder, 2);
            DrawChassisCornerBolts(sb, jitteredHousing);

            // Eixo giratório de fundo
            DrawRotatingShaftBackdrop(sb, jitteredHousing);

            // Trilho óptico central
            int trackPadX = Si(14);
            int trackPadY = Math.Max(Si(13), (int)(jitteredHousing.Height * 0.25f));
            var trackRect = new Rectangle(
                jitteredHousing.X + trackPadX,
                jitteredHousing.Y + trackPadY,
                Math.Max(24, jitteredHousing.Width - trackPadX * 2),
                Math.Max(18, jitteredHousing.Height - trackPadY * 2));

            MinigameRenderHelpers.DrawPanelBox(
                sb,
                new Rectangle(trackRect.X - 2, trackRect.Y - 2, trackRect.Width + 4, trackRect.Height + 4),
                new Color(8, 12, 15, 255),
                new Color(48, 62, 72, 255),
                1);

            // Fundo escuro limpo do trilho
            GUI.DrawRectangle(sb, trackRect, new Color(6, 10, 13, 255), isFilled: true);

            // Escala Vernier externa (acima e abaixo do trilho)
            DrawVernierScale(sb, jitteredHousing, trackRect);

            // Janela alvo verde simplificada
            DrawTargetSplineWindow(sb, trackRect, inZone);

            // Cursor da chaveta
            DrawCouplingKeyCursor(sb, trackRect, inZone);

            // Efeitos de impacto ao travar
            DrawLockEffects(sb, trackRect);

            // 3. Botão industrial de engate
            string btnLabel = inZone
                ? T("rte.ui.eng_shaft.engage_ready", "LOCK COUPLING NOW [SPACE]")
                : T("rte.ui.eng_shaft.engage", "ENGAGE COUPLING [SPACE]");

            MinigameRenderHelpers.DrawActionButton(
                sb,
                engageBtn,
                btnLabel,
                mousePos,
                inZone ? MinigameRenderHelpers.NominalGreen : MinigameRenderHelpers.CyanTelemetry);
        }

        private static void DrawVanillaDeviceBulb(SpriteBatch sb, Rectangle destRect, bool isLit)
        {
            if (destRect.Width <= 0 || destRect.Height <= 0)
            {
                return;
            }

            Vector2 center = destRect.Center.ToVector2();
            float sizePx = Math.Min(destRect.Width, destRect.Height);

            if (_vanillaBulbOffSprite != null && _vanillaBulbGreenSprite != null &&
                !ReferenceEquals(_vanillaBulbOffSprite, _vanillaBulbGreenSprite))
            {
                Sprite activeSprite = isLit ? _vanillaBulbGreenSprite : _vanillaBulbOffSprite;
                float maxDim = Math.Max(1f, Math.Max(activeSprite.size.X, activeSprite.size.Y));
                float spriteScale = sizePx / maxDim;
                activeSprite.Draw(
                    sb,
                    center,
                    Color.White,
                    activeSprite.Origin,
                    rotate: 0f,
                    scale: spriteScale);
                return;
            }

            if (_vanillaUiAtlasDevicesTex != null && !_vanillaUiAtlasDevicesTex.IsDisposed)
            {
                Rectangle srcRect = isLit ? _vanillaBulbGreenRect : _vanillaBulbOffRect;
                if (srcRect.Width > 0 && srcRect.Height > 0)
                {
                    float maxDim = Math.Max(1f, Math.Max(srcRect.Width, srcRect.Height));
                    float spriteScale = sizePx / maxDim;
                    Vector2 origin = new Vector2(srcRect.Width * 0.5f, srcRect.Height * 0.5f);

                    sb.Draw(
                        _vanillaUiAtlasDevicesTex,
                        center,
                        srcRect,
                        Color.White,
                        0f,
                        origin,
                        spriteScale,
                        SpriteEffects.None,
                        0f);
                    return;
                }
            }

            Sprite? singleSprite = isLit ? _vanillaBulbGreenSprite : _vanillaBulbOffSprite;
            if (singleSprite != null)
            {
                float maxDim = Math.Max(1f, Math.Max(singleSprite.size.X, singleSprite.size.Y));
                float spriteScale = sizePx / maxDim;
                singleSprite.Draw(
                    sb,
                    center,
                    Color.White,
                    singleSprite.Origin,
                    rotate: 0f,
                    scale: spriteScale);
                return;
            }

            Color fallbackCol = isLit ? MinigameRenderHelpers.NominalGreen : new Color(90, 98, 106, 255);
            MinigameRenderHelpers.DrawStatusLed(sb, center, sizePx * 0.28f, fallbackCol, lit: isLit);
        }

        private static void EnsureVanillaDeviceBulbResolved()
        {
            if (_vanillaBulbResolved)
            {
                return;
            }
            _vanillaBulbResolved = true;

            string[] offNames = { "IndicatorLight", "IndicatorLamp", "StatusLight", "DeviceIndicatorLight", "PowerIndicator" };
            string[] greenNames = { "IndicatorLightGreen" };

            foreach (string name in offNames)
            {
                Sprite? sp = ExtractFirstSprite(GUIStyle.GetComponentStyle(name));
                if (sp != null && IsValidBulbSprite(sp))
                {
                    _vanillaBulbOffSprite = sp;
                    break;
                }
            }

            foreach (string name in greenNames)
            {
                Sprite? sp = ExtractFirstSprite(GUIStyle.GetComponentStyle(name));
                if (sp != null && IsValidBulbSprite(sp))
                {
                    _vanillaBulbGreenSprite = sp;
                    break;
                }
            }

            if (_vanillaBulbOffSprite == null || _vanillaBulbGreenSprite == null ||
                ReferenceEquals(_vanillaBulbOffSprite, _vanillaBulbGreenSprite))
            {
                const BindingFlags flags = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static;
                foreach (FieldInfo field in typeof(GUIStyle).GetFields(flags))
                {
                    if (field.GetValue(null) is not IDictionary dict)
                    {
                        continue;
                    }

                    foreach (DictionaryEntry entry in dict)
                    {
                        if (entry.Value is not GUIComponentStyle rootStyle)
                        {
                            continue;
                        }

                        string rootKey = entry.Key?.ToString() ?? rootStyle.Name ?? string.Empty;
                        ScanStyleForBulbSprites(rootStyle, rootKey);
                    }
                }
            }

            GraphicsDevice? gd = GameMain.Instance?.GraphicsDevice;
            if (gd == null)
            {
                return;
            }

            string[] candidatePaths =
            {
                Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Content", "UI", "UIAtlasDevices.png"),
                Path.Combine("Content", "UI", "UIAtlasDevices.png")
            };

            foreach (string path in candidatePaths)
            {
                if (!File.Exists(path))
                {
                    continue;
                }

                try
                {
                    using FileStream fs = File.OpenRead(path);
                    Texture2D tex = Texture2D.FromStream(gd, fs);
                    if (DetectTopBulbRowBounds(tex, out Rectangle offRect, out Rectangle greenRect))
                    {
                        _vanillaUiAtlasDevicesTex = tex;
                        _vanillaBulbOffRect = offRect;
                        _vanillaBulbGreenRect = greenRect;

                        if (ReferenceEquals(_vanillaBulbOffSprite, _vanillaBulbGreenSprite))
                        {
                            _vanillaBulbOffSprite = null;
                            _vanillaBulbGreenSprite = null;
                        }
                    }
                    else
                    {
                        tex.Dispose();
                    }
                    break;
                }
                catch
                {
                }
            }
        }

        private static bool DetectTopBulbRowBounds(Texture2D atlas, out Rectangle offRect, out Rectangle greenRect)
        {
            offRect = Rectangle.Empty;
            greenRect = Rectangle.Empty;

            int width = atlas.Width;
            int height = atlas.Height;
            var pixels = new Color[width * height];
            atlas.GetData(pixels);

            int maxScanY = Math.Max(64, height / 2);
            var visited = new bool[width * maxScanY];
            var queue = new int[width * maxScanY];
            var bulbs = new List<(Rectangle Bounds, float GreenDominance)>();

            for (int y = 0; y < maxScanY; y++)
            {
                for (int x = 0; x < width; x++)
                {
                    int startIdx = y * width + x;
                    if (visited[startIdx] || pixels[startIdx].A < 32)
                    {
                        continue;
                    }

                    int head = 0;
                    int tail = 0;
                    visited[startIdx] = true;
                    queue[tail++] = startIdx;

                    int minX = x, maxX = x;
                    int minY = y, maxY = y;
                    int opaqueCount = 0;
                    long greenSum = 0;
                    long redSum = 0;

                    while (head < tail)
                    {
                        int curr = queue[head++];
                        int cx = curr % width;
                        int cy = curr / width;
                        Color c = pixels[curr];

                        opaqueCount++;
                        greenSum += c.G;
                        redSum += c.R;

                        if (cx < minX) minX = cx;
                        if (cx > maxX) maxX = cx;
                        if (cy < minY) minY = cy;
                        if (cy > maxY) maxY = cy;

                        for (int dy = -1; dy <= 1; dy++)
                        {
                            int ny = cy + dy;
                            if (ny < 0 || ny >= maxScanY) continue;

                            for (int dx = -1; dx <= 1; dx++)
                            {
                                if (dx == 0 && dy == 0) continue;
                                int nx = cx + dx;
                                if (nx < 0 || nx >= width) continue;

                                int nIdx = ny * width + nx;
                                if (!visited[nIdx] && pixels[nIdx].A >= 32)
                                {
                                    visited[nIdx] = true;
                                    queue[tail++] = nIdx;
                                }
                            }
                        }
                    }

                    int bw = maxX - minX + 1;
                    int bh = maxY - minY + 1;
                    int minSize = Math.Max(18, (int)MathF.Round(width * 0.04f));
                    int maxSize = Math.Max(72, (int)MathF.Round(width * 0.14f));

                    if (bw >= minSize && bh >= minSize && bw <= maxSize && bh <= maxSize && Math.Abs(bw - bh) <= 4)
                    {
                        float fillRatio = opaqueCount / (float)(bw * bh);
                        if (fillRatio >= 0.65f && fillRatio <= 0.90f)
                        {
                            float greenDom = (greenSum - redSum) / (float)Math.Max(1, opaqueCount);
                            bulbs.Add((new Rectangle(minX, minY, bw, bh), greenDom));
                        }
                    }
                }
            }

            var bestRow = bulbs
                .GroupBy(b => b.Bounds.Center.Y / 10)
                .Select(g => g.OrderBy(b => b.Bounds.X).ToList())
                .Where(row => row.Count >= 3)
                .OrderByDescending(row => row.Count)
                .ThenBy(row => row[0].Bounds.Top)
                .FirstOrDefault();

            if (bestRow != null && bestRow.Count >= 2)
            {
                Rectangle firstBulbBounds = bestRow[0].Bounds;
                offRect = firstBulbBounds;

                var greenCandidate = bestRow
                    .Where(b => b.Bounds != firstBulbBounds)
                    .OrderByDescending(b => b.GreenDominance)
                    .FirstOrDefault();

                greenRect = greenCandidate.Bounds.Width > 0 ? greenCandidate.Bounds : bestRow[bestRow.Count - 1].Bounds;
                return true;
            }

            return false;
        }

        private static bool IsValidBulbSprite(Sprite sp)
        {
            string filePath = sp.FilePath?.Value ?? string.Empty;
            if (filePath.IndexOf("UIAtlasDevices", StringComparison.OrdinalIgnoreCase) < 0)
            {
                return false;
            }

            int w = (int)MathF.Round(sp.size.X);
            int h = (int)MathF.Round(sp.size.Y);
            return w >= 18 && h >= 18 && w <= 128 && h <= 128 && Math.Abs(w - h) <= 4;
        }

        private static Sprite? ExtractFirstSprite(GUIComponentStyle? style)
        {
            if (style?.Sprites == null) return null;
            foreach (var list in style.Sprites.Values)
            {
                UISprite? uiSprite = list?.FirstOrDefault(s => s?.Sprite != null);
                if (uiSprite?.Sprite != null)
                {
                    return uiSprite.Sprite;
                }
            }
            return null;
        }

        private static void ScanStyleForBulbSprites(GUIComponentStyle style, string styleKey)
        {
            bool keyMatchesIndicator =
                styleKey.IndexOf("indicator", StringComparison.OrdinalIgnoreCase) >= 0 ||
                styleKey.IndexOf("lamp", StringComparison.OrdinalIgnoreCase) >= 0 ||
                styleKey.IndexOf("statuslight", StringComparison.OrdinalIgnoreCase) >= 0 ||
                styleKey.IndexOf("powerlight", StringComparison.OrdinalIgnoreCase) >= 0;

            if (keyMatchesIndicator && style.Sprites != null)
            {
                foreach (var list in style.Sprites.Values)
                {
                    if (list == null) continue;
                    foreach (UISprite? uiSprite in list)
                    {
                        Sprite? sp = uiSprite?.Sprite;
                        if (sp == null || !IsValidBulbSprite(sp)) continue;

                        if (styleKey.IndexOf("green", StringComparison.OrdinalIgnoreCase) >= 0)
                        {
                            _vanillaBulbGreenSprite ??= sp;
                        }
                        else if (styleKey.IndexOf("red", StringComparison.OrdinalIgnoreCase) < 0 &&
                                 styleKey.IndexOf("yellow", StringComparison.OrdinalIgnoreCase) < 0)
                        {
                            _vanillaBulbOffSprite ??= sp;
                        }
                    }
                }
            }

            if (style.ChildStyles != null)
            {
                foreach (var child in style.ChildStyles)
                {
                    if (child.Value != null)
                    {
                        ScanStyleForBulbSprites(child.Value, child.Key.Value);
                    }
                }
            }
        }

        private void DrawRotatingShaftBackdrop(SpriteBatch sb, Rectangle housing)
        {
            var inner = new Rectangle(housing.X + 3, housing.Y + 3, Math.Max(10, housing.Width - 6), Math.Max(10, housing.Height - 6));

            int collarW = Si(10);
            var leftCollar = new Rectangle(inner.X, inner.Y + 2, collarW, inner.Height - 4);
            var rightCollar = new Rectangle(inner.Right - collarW, inner.Y + 2, collarW, inner.Height - 4);

            GUI.DrawRectangle(sb, leftCollar, new Color(24, 32, 38, 255), isFilled: true);
            GUI.DrawRectangle(sb, rightCollar, new Color(24, 32, 38, 255), isFilled: true);
            GUI.DrawLine(sb, new Vector2(leftCollar.Right, leftCollar.Y), new Vector2(leftCollar.Right, leftCollar.Bottom), new Color(56, 70, 80, 220), 1);
            GUI.DrawLine(sb, new Vector2(rightCollar.Left, rightCollar.Y), new Vector2(rightCollar.Left, rightCollar.Bottom), new Color(56, 70, 80, 220), 1);

            int shaftMarginY = Si(6);
            var shaftRect = new Rectangle(
                leftCollar.Right,
                inner.Y + shaftMarginY,
                Math.Max(10, rightCollar.Left - leftCollar.Right),
                Math.Max(12, inner.Height - shaftMarginY * 2));

            GUI.DrawRectangle(sb, shaftRect, new Color(19, 26, 31, 255), isFilled: true);

            int sheenH = Math.Max(2, shaftRect.Height / 5);
            GUI.DrawRectangle(
                sb,
                new Rectangle(shaftRect.X, shaftRect.Y + Si(2), shaftRect.Width, sheenH),
                new Color(34, 45, 54, 150),
                isFilled: true);

            const int grooveCount = 6;
            Color grooveDark = new Color(10, 14, 18, 190);
            Color grooveLight = new Color(46, 58, 68, 110);

            for (int g = 0; g <= grooveCount; g++)
            {
                float normY = ((g + _shaftScrollPhase) % grooveCount) / grooveCount;
                int gy = shaftRect.Y + (int)MathF.Round(normY * shaftRect.Height);
                if (gy > shaftRect.Y + 1 && gy < shaftRect.Bottom - 2)
                {
                    GUI.DrawLine(sb, new Vector2(shaftRect.X + 1, gy), new Vector2(shaftRect.Right - 1, gy), grooveDark, 1);
                    GUI.DrawLine(sb, new Vector2(shaftRect.X + 1, gy + 1), new Vector2(shaftRect.Right - 1, gy + 1), grooveLight, 1);
                }
            }
        }

        private void DrawVernierScale(SpriteBatch sb, Rectangle housing, Rectangle trackRect)
        {
            const int totalTicks = 24;
            for (int tick = 0; tick <= totalTicks; tick++)
            {
                float t = tick / (float)totalTicks;
                int tx = (int)MathF.Round(trackRect.X + t * trackRect.Width);
                bool major = tick % 6 == 0;
                bool medium = tick % 3 == 0;

                int tickLen = major ? Si(6) : (medium ? Si(4) : Si(2));
                Color tickCol = major
                    ? new Color(125, 148, 162, 220)
                    : (medium ? new Color(75, 92, 104, 190) : new Color(46, 58, 66, 160));

                int topStart = trackRect.Y - Si(3);
                GUI.DrawLine(sb, new Vector2(tx, Math.Max(housing.Y + 3, topStart - tickLen)), new Vector2(tx, topStart), tickCol, 1);

                int botStart = trackRect.Bottom + Si(3);
                GUI.DrawLine(sb, new Vector2(tx, botStart), new Vector2(tx, Math.Min(housing.Bottom - 3, botStart + tickLen)), tickCol, 1);
            }
        }

        private void DrawTargetSplineWindow(SpriteBatch sb, Rectangle trackRect, bool inZone)
        {
            float zoneMin = Math.Clamp(_targetCenter - _targetHalfWidth, 0f, 1f);
            float zoneMax = Math.Clamp(_targetCenter + _targetHalfWidth, 0f, 1f);
            int zoneX = (int)MathF.Round(trackRect.X + zoneMin * trackRect.Width);
            int zoneW = Math.Max(8, (int)MathF.Round((zoneMax - zoneMin) * trackRect.Width));
            var zoneRect = new Rectangle(zoneX, trackRect.Y + 1, zoneW, Math.Max(4, trackRect.Height - 2));

            Color greenMain = MinigameRenderHelpers.NominalGreen;

            // Preenchimento verde limpo e uniforme
            GUI.DrawRectangle(sb, zoneRect, greenMain * (inZone ? 0.34f : 0.22f), isFilled: true);

            // Barras superior e inferior de delimitação
            int capH = Math.Max(2, Si(3));
            GUI.DrawRectangle(sb, new Rectangle(zoneRect.X, zoneRect.Y, zoneRect.Width, capH), greenMain, isFilled: true);
            GUI.DrawRectangle(sb, new Rectangle(zoneRect.X, zoneRect.Bottom - capH, zoneRect.Width, capH), greenMain, isFilled: true);

            // Contorno fino nas laterais
            GUI.DrawLine(sb, new Vector2(zoneRect.X, zoneRect.Y), new Vector2(zoneRect.X, zoneRect.Bottom), greenMain * 0.75f, 1);
            GUI.DrawLine(sb, new Vector2(zoneRect.Right, zoneRect.Y), new Vector2(zoneRect.Right, zoneRect.Bottom), greenMain * 0.75f, 1);
        }

        private void DrawCouplingKeyCursor(SpriteBatch sb, Rectangle trackRect, bool inZone)
        {
            int cursorCenterX = (int)MathF.Round(trackRect.X + _cursorPos * trackRect.Width);
            Color keyColor = inZone ? MinigameRenderHelpers.NominalGreen : MinigameRenderHelpers.AmberAlert;

            // Rastro discreto de movimento
            int trailW = Math.Max(4, Si(6));
            int trailX = (int)MathF.Round(cursorCenterX - S(4f) * _direction);
            if (trailX >= trackRect.X + 3 && trailX <= trackRect.Right - 3)
            {
                var trailRect = new Rectangle(trailX - trailW / 2, trackRect.Y + 2, trailW, Math.Max(4, trackRect.Height - 4));
                GUI.DrawRectangle(sb, trailRect, keyColor * 0.18f, isFilled: true);
            }

            // Corpo principal da chaveta
            int keyW = Math.Max(6, Si(8));
            int extendY = Si(3);
            var keyRect = new Rectangle(
                cursorCenterX - keyW / 2,
                trackRect.Y - extendY,
                keyW,
                trackRect.Height + extendY * 2);

            GUI.DrawRectangle(sb, keyRect, keyColor, isFilled: true);
            GUI.DrawRectangle(sb, keyRect, new Color(12, 16, 20, 230), isFilled: false);

            // Linha central branca de precisão
            GUI.DrawLine(
                sb,
                new Vector2(cursorCenterX, keyRect.Y + 1),
                new Vector2(cursorCenterX, keyRect.Bottom - 1),
                Color.White,
                1);
        }

        private void DrawLockEffects(SpriteBatch sb, Rectangle trackRect)
        {
            if (_hitFlashTimer > 0f && _circleTex != null)
            {
                float progress = 1f - Math.Clamp(_hitFlashTimer / 0.34f, 0f, 1f);
                float alpha = (1f - progress) * 0.55f;
                int lockX = (int)MathF.Round(trackRect.X + _lastLockNormPos * trackRect.Width);
                Vector2 center = new Vector2(lockX, trackRect.Center.Y);

                float radius = S(5f) + progress * S(24f);
                DrawFilledCircle(sb, _circleTex, center, radius, MinigameRenderHelpers.NominalGreen * (alpha * 0.35f));
                DrawFilledCircle(sb, _circleTex, center, radius * 0.45f, Color.White * (alpha * 0.55f));
            }

            if (_circleTex != null)
            {
                for (int i = 0; i < MaxSparks; i++)
                {
                    if (_sparks[i].Life <= 0f) continue;

                    float alpha = Math.Clamp(_sparks[i].Life / Math.Max(0.01f, _sparks[i].MaxLife), 0f, 1f);
                    float radius = S(1.8f) * alpha + 0.7f;
                    DrawFilledCircle(sb, _circleTex, _sparks[i].Position, radius, _sparks[i].Color * alpha);
                }
            }
        }

        private void DrawChassisCornerBolts(SpriteBatch sb, Rectangle boxRect)
        {
            if (_circleTex == null) return;

            int inset = Si(6);
            float r = S(2.1f);
            Color boltOuter = new Color(24, 30, 36, 255);
            Color boltInner = new Color(72, 86, 98, 255);

            Vector2[] corners =
            {
                new Vector2(boxRect.Left + inset, boxRect.Top + inset),
                new Vector2(boxRect.Right - inset, boxRect.Top + inset),
                new Vector2(boxRect.Left + inset, boxRect.Bottom - inset),
                new Vector2(boxRect.Right - inset, boxRect.Bottom - inset)
            };

            for (int i = 0; i < corners.Length; i++)
            {
                DrawFilledCircle(sb, _circleTex, corners[i], r + 0.6f, boltOuter);
                DrawFilledCircle(sb, _circleTex, corners[i], r, boltInner);
            }
        }

        private void SpawnLockSparks(float normPos, int count)
        {
            int spawned = 0;
            for (int i = 0; i < MaxSparks && spawned < count; i++)
            {
                if (_sparks[i].Life <= 0f)
                {
                    double angle = -Math.PI * 0.15 - Rng.NextDouble() * Math.PI * 0.70;
                    if (Rng.Next(0, 2) == 0)
                    {
                        angle = -angle;
                    }

                    float speed = (float)(40.0 + Rng.NextDouble() * 125.0) * Scale;
                    float life = (float)(0.20 + Rng.NextDouble() * 0.25);

                    _sparks[i] = new SparkParticle
                    {
                        Position = new Vector2(-10000f - normPos, 0f),
                        Velocity = new Vector2((float)Math.Cos(angle) * speed, (float)Math.Sin(angle) * speed),
                        Life = life,
                        MaxLife = life,
                        Color = Color.Lerp(MinigameRenderHelpers.NominalGreen, Color.White, 0.45f)
                    };
                    spawned++;
                }
            }
        }

        private void UpdateSparks(float deltaTime)
        {
            for (int i = 0; i < MaxSparks; i++)
            {
                if (_sparks[i].Life > 0f)
                {
                    if (_sparks[i].Position.X <= -9000f)
                    {
                        continue;
                    }

                    _sparks[i].Life -= deltaTime;
                    _sparks[i].Position += _sparks[i].Velocity * deltaTime;
                    _sparks[i].Velocity.Y += 220f * deltaTime;
                    _sparks[i].Velocity *= 0.95f;
                }
            }
        }

        private static void DrawFilledCircle(SpriteBatch sb, Texture2D circle, Vector2 center, float radius, Color color)
        {
            if (radius <= 0.1f) return;

            float diameter = radius * 2f;
            float scale = diameter / circle.Width;
            sb.Draw(
                circle,
                center,
                null,
                color,
                0f,
                new Vector2(circle.Width * 0.5f, circle.Height * 0.5f),
                scale,
                SpriteEffects.None,
                0f);
        }

        private static void EnsureRenderTextures()
        {
            GraphicsDevice? gd = GameMain.Instance?.GraphicsDevice;
            if (gd == null) return;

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

        private void GetLayout(Rectangle canvas, out Rectangle housingRect, out Rectangle engageBtn)
        {
            int padX = Si(8);
            int topOffset = Si(26);
            int bottomReserve = Si(36);

            housingRect = new Rectangle(
                canvas.X + padX,
                canvas.Y + topOffset,
                canvas.Width - padX * 2,
                Math.Max(Si(46), canvas.Height - topOffset - bottomReserve));

            engageBtn = new Rectangle(
                canvas.X + padX,
                canvas.Bottom - Si(24),
                canvas.Width - padX * 2,
                Si(20));

            int trackPadX = Si(14);
            int trackWidth = Math.Max(24, housingRect.Width - trackPadX * 2);
            int trackCenterY = housingRect.Center.Y;

            for (int i = 0; i < MaxSparks; i++)
            {
                if (_sparks[i].Life > 0f && _sparks[i].Position.X <= -9000f)
                {
                    float norm = Math.Clamp(-_sparks[i].Position.X - 10000f, 0f, 1f);
                    float sx = housingRect.X + trackPadX + norm * trackWidth;
                    _sparks[i].Position = new Vector2(sx, trackCenterY);
                }
            }
        }
    }
}
#endif