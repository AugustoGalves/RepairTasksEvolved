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

namespace RepairTasksEvolved.Client.Minigames.Implementations.Battery
{
    public sealed class BatteryBalanceCellsMinigame : RepairMinigameBase
    {
        private const int CellCount = 4;
        private const int MaxSparks = 28;
        private const float NominalVoltage = 24.0f;
        private const float MinVoltage = 20.0f;
        private const float MaxVoltage = 28.0f;

        private static readonly Color AnalogBarColor = new Color(74, 108, 122, 255);
        private static readonly Color VanillaDarkText = new Color(18, 24, 28, 255);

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
        private static Rectangle _vanillaRedButtonRect;
        private static Sprite? _vanillaDividerSprite;
        private static Sprite? _vanillaPlusButtonSprite;
        private static Sprite? _vanillaMinusButtonSprite;
        private static Sprite? _vanillaFallbackButtonSprite;

        private readonly float[] _cellVoltages = new float[CellCount];
        private readonly int[] _cellActiveDir = new int[CellCount]; // +1 = subindo, -1 = descendo, 0 = parado
        private readonly Rectangle[] _cellColRects = new Rectangle[CellCount];
        private readonly Rectangle[] _cellBulbRects = new Rectangle[CellCount];
        private readonly Rectangle[] _chargeBtnRects = new Rectangle[CellCount];
        private readonly Rectangle[] _bleedBtnRects = new Rectangle[CellCount];
        private readonly Rectangle[] _gaugeRects = new Rectangle[CellCount];
        private readonly SparkParticle[] _sparks = new SparkParticle[MaxSparks];

        private float _toleranceVolts;
        private float _adjustRateVoltsPerSec;
        private float _animTime;

        protected override void OnInitialize()
        {
            EnsureRenderTextures();
            EnsureVanillaDeviceBulbResolved();

            float skill = Context.EffectiveSkillFactor;
            float diff = Context.FinalDifficulty;

            _toleranceVolts = MathHelper.Lerp(0.26f, 0.46f, skill);
            _adjustRateVoltsPerSec = MathHelper.Lerp(1.05f, 1.40f, diff);

            for (int i = 0; i < MaxSparks; i++)
            {
                _sparks[i].Life = 0f;
            }

            float spreadBase = MathHelper.Lerp(1.6f, 2.9f, diff);
            for (int i = 0; i < CellCount; i++)
            {
                int sign = (i % 2 == 0) ? 1 : -1;
                if (Rng.Next(0, 4) == 0)
                {
                    sign = -sign;
                }

                float jitter = (float)(Rng.NextDouble() * 0.85);
                float offset = sign * (spreadBase * 0.65f + jitter);
                _cellVoltages[i] = Math.Clamp(NominalVoltage + offset, MinVoltage + 0.5f, MaxVoltage - 0.5f);
                _cellActiveDir[i] = 0;
            }

            if (CountBalancedCells() >= CellCount - 1)
            {
                _cellVoltages[0] = Math.Clamp(NominalVoltage + spreadBase + 0.5f, MinVoltage + 0.5f, MaxVoltage - 0.5f);
                _cellVoltages[1] = Math.Clamp(NominalVoltage - spreadBase - 0.5f, MinVoltage + 0.5f, MaxVoltage - 0.5f);
            }

            _animTime = 0f;
            UpdateStatusReadout();
        }

        public override void Update(float deltaTime, Rectangle canvasRect, Vector2 mousePos)
        {
            _animTime += deltaTime;

            for (int i = 0; i < CellCount; i++)
            {
                int dir = _cellActiveDir[i];
                if (dir != 0)
                {
                    float next = _cellVoltages[i] + dir * _adjustRateVoltsPerSec * deltaTime;
                    if (next >= MaxVoltage)
                    {
                        _cellVoltages[i] = MaxVoltage;
                        _cellActiveDir[i] = 0;
                    }
                    else if (next <= MinVoltage)
                    {
                        _cellVoltages[i] = MinVoltage;
                        _cellActiveDir[i] = 0;
                    }
                    else
                    {
                        _cellVoltages[i] = next;
                    }

                    if (dir < 0 && Rng.NextDouble() < 0.25)
                    {
                        Rectangle bleedRect = _bleedBtnRects[i];
                        if (bleedRect.Width > 0)
                        {
                            Vector2 sparkPos = new Vector2(bleedRect.Center.X, bleedRect.Bottom + 1.5f * Scale);
                            SpawnSparks(sparkPos, MinigameRenderHelpers.AmberAlert, 1);
                        }
                    }
                }
            }

            UpdateSparks(deltaTime);
            UpdateStatusReadout();
        }

        public override void OnMouseDown(MinigameMouseButton button, Vector2 mousePos, Rectangle canvasRect)
        {
            if (button != MinigameMouseButton.Left)
            {
                return;
            }

            GetLayout(canvasRect, out _, out Rectangle confirmBtn);

            if (confirmBtn.Contains(mousePos))
            {
                OnConfirmShortcut();
                return;
            }

            for (int i = 0; i < CellCount; i++)
            {
                if (_chargeBtnRects[i].Contains(mousePos))
                {
                    _cellActiveDir[i] = (_cellActiveDir[i] == 1) ? 0 : 1;
                    Context.Audio.PlaySwitchToggle();
                    return;
                }

                if (_bleedBtnRects[i].Contains(mousePos))
                {
                    _cellActiveDir[i] = (_cellActiveDir[i] == -1) ? 0 : -1;
                    Context.Audio.PlaySwitchToggle();
                    return;
                }

                if (_gaugeRects[i].Contains(mousePos) && _cellActiveDir[i] != 0)
                {
                    _cellActiveDir[i] = 0;
                    Context.Audio.PlaySwitchToggle();
                    return;
                }
            }
        }

        public override void OnKeyDown(Keys key)
        {
            if (key == Keys.Space || key == Keys.Enter)
            {
                OnConfirmShortcut();
            }
        }

        protected override void OnConfirmShortcut()
        {
            if (AreAllCellsBalanced())
            {
                CompleteSuccess();
            }
            else
            {
                Context.Audio.PlayBuzzError();
                CompleteFailure();
            }
        }

        private bool IsCellBalanced(int cellIndex)
        {
            return MathF.Abs(_cellVoltages[cellIndex] - NominalVoltage) <= _toleranceVolts;
        }

        private int CountBalancedCells()
        {
            int count = 0;
            for (int i = 0; i < CellCount; i++)
            {
                if (IsCellBalanced(i))
                {
                    count++;
                }
            }
            return count;
        }

        private bool AreAllCellsBalanced()
        {
            return CountBalancedCells() == CellCount;
        }

        private float ComputeMaxCellDelta()
        {
            float minV = float.MaxValue;
            float maxV = float.MinValue;
            for (int i = 0; i < CellCount; i++)
            {
                if (_cellVoltages[i] < minV) minV = _cellVoltages[i];
                if (_cellVoltages[i] > maxV) maxV = _cellVoltages[i];
            }
            return Math.Max(0f, maxV - minV);
        }

        private void UpdateStatusReadout()
        {
            int balanced = CountBalancedCells();
            float deltaV = ComputeMaxCellDelta();
            StatusReadout = Tf("rte.ui.bat_bal.status", "CELLS: {0}/{1} | ΔV: {2:0.00}V", balanced, CellCount, deltaV);
        }

        public override void Draw(SpriteBatch sb, Rectangle canvasRect, Vector2 mousePos)
        {
            EnsureRenderTextures();
            EnsureVanillaDeviceBulbResolved();
            GetLayout(canvasRect, out Rectangle housingRect, out Rectangle confirmBtn);

            bool allBalanced = AreAllCellsBalanced();
            float deltaV = ComputeMaxCellDelta();

            // 1. Área sem fundo cinza, separada com traços no estilo vanilla
            Vector2 jitter = Context.MotionTracker.MechanicalJitterPixels * (0.30f * (1f - 0.5f * Context.EffectiveSkillFactor));
            var jitteredHousing = new Rectangle(
                housingRect.X + (int)MathF.Round(jitter.X),
                housingRect.Y + (int)MathF.Round(jitter.Y),
                housingRect.Width,
                housingRect.Height);

            DrawVanillaColumnSeparators(sb, jitteredHousing);

            // 2. Desenha cada uma das 4 células
            for (int i = 0; i < CellCount; i++)
            {
                DrawBatteryCellColumn(sb, i, mousePos);
            }

            // 3. Linhas de nível superior e inferior delimitando o range aceitável da meta
            DrawTargetRangeOverlay(sb, allBalanced);

            // 4. Partículas de faísca dos resistores shunt
            DrawSparks(sb);

            // 5. Traço separador acima da área de confirmação inferior
            int sepY = confirmBtn.Top - Si(5);
            if (sepY > jitteredHousing.Bottom)
            {
                DrawVanillaDividerLine(sb, new Vector2(jitteredHousing.X, sepY), jitteredHousing.Width, horizontal: true);
            }

            // 6. Botão vermelho alinhado à direita com textos centralizados verticalmente ao lado
            string btnText = T("rte.ui.bat_bal.confirm", "RELIGAR BANCO DE BATERIAS");
            DrawRedAtlasConfirmButton(sb, confirmBtn, btnText, deltaV, mousePos);
        }

        private void DrawVanillaColumnSeparators(SpriteBatch sb, Rectangle housing)
        {
            for (int i = 0; i < CellCount - 1; i++)
            {
                int leftRight = _cellColRects[i].Right;
                int rightLeft = _cellColRects[i + 1].Left;
                int sepX = (leftRight + rightLeft) / 2;
                int topY = housing.Y + Si(4);
                int length = Math.Max(12, housing.Height - Si(8));

                DrawVanillaDividerLine(sb, new Vector2(sepX, topY), length, horizontal: false);
            }
        }

        private static void DrawVanillaDividerLine(SpriteBatch sb, Vector2 start, int length, bool horizontal)
        {
            if (length <= 0)
            {
                return;
            }

            if (_vanillaDividerSprite != null && _pixelTex != null && !_pixelTex.IsDisposed)
            {
                Texture2D? sprTex = _vanillaDividerSprite.Texture;
                if (sprTex != null && !sprTex.IsDisposed)
                {
                    Rectangle src = _vanillaDividerSprite.SourceRect;
                    if (src.Width <= 0 || src.Height <= 0)
                    {
                        src = new Rectangle(0, 0, sprTex.Width, sprTex.Height);
                    }

                    float srcLen = horizontal ? Math.Max(1f, src.Width) : Math.Max(1f, src.Height);
                    float srcThick = horizontal ? Math.Max(1f, src.Height) : Math.Max(1f, src.Width);
                    float targetThick = Math.Max(1f, 2f);

                    if (horizontal)
                    {
                        var dest = new Rectangle((int)MathF.Round(start.X), (int)MathF.Round(start.Y), length, Math.Max(1, (int)MathF.Round(targetThick)));
                        sb.Draw(sprTex, dest, src, new Color(210, 218, 224, 210));
                        return;
                    }
                    else
                    {
                        Vector2 origin = new Vector2(src.Width * 0.5f, src.Height * 0.5f);
                        Vector2 center = new Vector2(start.X, start.Y + length * 0.5f);
                        float scaleX = length / srcLen;
                        float scaleY = targetThick / srcThick;
                        sb.Draw(sprTex, center, src, new Color(210, 218, 224, 210), MathHelper.PiOver2, origin, new Vector2(scaleX, scaleY), SpriteEffects.None, 0f);
                        return;
                    }
                }
            }

            if (_pixelTex == null || _pixelTex.IsDisposed)
            {
                return;
            }

            const int segments = 24;
            float segLen = length / (float)segments;

            for (int s = 0; s < segments; s++)
            {
                float t = (s + 0.5f) / segments;
                float edgeDist = MathF.Min(t, 1f - t) * 2f;
                float fade = Math.Clamp(edgeDist * 2.4f, 0.08f, 1f);
                Color segCol = new Color(158, 168, 176, 255) * (fade * 0.72f);

                int p0 = (int)MathF.Floor(s * segLen);
                int p1 = (int)MathF.Ceiling((s + 1) * segLen);
                int wSeg = Math.Max(1, p1 - p0);

                if (horizontal)
                {
                    var r = new Rectangle((int)MathF.Round(start.X) + p0, (int)MathF.Round(start.Y), wSeg, 1);
                    sb.Draw(_pixelTex, r, segCol);
                }
                else
                {
                    var r = new Rectangle((int)MathF.Round(start.X), (int)MathF.Round(start.Y) + p0, 1, wSeg);
                    sb.Draw(_pixelTex, r, segCol);
                }
            }
        }

        private void DrawRedAtlasConfirmButton(SpriteBatch sb, Rectangle rowRect, string label, float deltaV, Vector2 mousePos)
        {
            int btnSize = Math.Max(Si(22), rowRect.Height);
            float labelScale = 0.62f * Scale;
            float deltaScale = 0.52f * Scale;
            float gapAfterBtn = Si(9);
            string deltaText = $"ΔV: {deltaV:0.00}V";

            float labelWidth = Math.Max(46f * Scale, label.Length * 3.85f * Scale);
            float deltaWidth = deltaText.Length * 3.65f * Scale;
            float textBlockWidth = Math.Max(labelWidth, deltaWidth);

            int totalGroupWidth = btnSize + (int)MathF.Round(gapAfterBtn + textBlockWidth);
            int groupX = Math.Max(rowRect.X, rowRect.Right - totalGroupWidth);
            var groupRect = new Rectangle(groupX, rowRect.Y, Math.Min(rowRect.Width, totalGroupWidth), rowRect.Height);

            bool hovered = groupRect.Contains(mousePos);

            var btnRect = new Rectangle(
                groupRect.X,
                rowRect.Y + (rowRect.Height - btnSize) / 2,
                btnSize,
                btnSize);

            Vector2 center = btnRect.Center.ToVector2();
            float sizePx = Math.Min(btnRect.Width, btnRect.Height);
            Color tint = hovered ? new Color(255, 225, 225, 255) : Color.White;

            if (_vanillaUiAtlasDevicesTex != null && !_vanillaUiAtlasDevicesTex.IsDisposed &&
                _vanillaRedButtonRect.Width > 0 && _vanillaRedButtonRect.Height > 0)
            {
                float maxDim = Math.Max(1f, Math.Max(_vanillaRedButtonRect.Width, _vanillaRedButtonRect.Height));
                float spriteScale = sizePx / maxDim;
                Vector2 origin = new Vector2(_vanillaRedButtonRect.Width * 0.5f, _vanillaRedButtonRect.Height * 0.5f);

                sb.Draw(
                    _vanillaUiAtlasDevicesTex,
                    center,
                    _vanillaRedButtonRect,
                    tint,
                    0f,
                    origin,
                    spriteScale,
                    SpriteEffects.None,
                    0f);
            }
            else if (_circleTex != null)
            {
                DrawFilledCircle(sb, _circleTex, center, sizePx * 0.46f, new Color(48, 62, 72, 255));
                DrawFilledCircle(sb, _circleTex, center, sizePx * 0.36f, hovered ? new Color(235, 52, 62, 255) : MinigameRenderHelpers.CriticalRed);
            }

            float lineGap = 2.0f * Scale;
            float labelApproxH = 9.5f * Scale;
            float deltaApproxH = 8.0f * Scale;
            float textStackH = labelApproxH + lineGap + deltaApproxH;

            float textX = btnRect.Right + gapAfterBtn;
            float stackTopY = btnRect.Center.Y - textStackH * 0.5f;
            float deltaY = stackTopY + labelApproxH + lineGap;

            Color textCol = hovered ? Color.White : MinigameRenderHelpers.TextPrimary;

            MinigameRenderHelpers.DrawLeftText(
                sb,
                label,
                new Vector2(textX, stackTopY),
                textCol,
                labelScale);

            MinigameRenderHelpers.DrawLeftText(
                sb,
                deltaText,
                new Vector2(textX, deltaY),
                AnalogBarColor,
                deltaScale);
        }

        private static void DrawVanillaDeviceBulb(SpriteBatch sb, Rectangle destRect, bool isBalanced)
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
                Sprite activeSprite = isBalanced ? _vanillaBulbGreenSprite : _vanillaBulbOffSprite;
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
                Rectangle srcRect = isBalanced ? _vanillaBulbGreenRect : _vanillaBulbOffRect;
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

            Sprite? singleSprite = isBalanced ? _vanillaBulbGreenSprite : _vanillaBulbOffSprite;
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

            Color fallbackCol = isBalanced ? MinigameRenderHelpers.NominalGreen : new Color(90, 98, 106, 255);
            MinigameRenderHelpers.DrawStatusLed(sb, center, sizePx * 0.28f, fallbackCol, lit: isBalanced);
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
            string[] dividerNames = { "HorizontalLine", "Divider", "Separator", "Line" };
            string[] plusNames = { "PlusButton", "AddButton", "IncreaseButton", "UpButton" };
            string[] minusNames = { "MinusButton", "SubButton", "SubtractButton", "DecreaseButton", "DownButton" };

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

            foreach (string name in dividerNames)
            {
                Sprite? sp = ExtractFirstSprite(GUIStyle.GetComponentStyle(name));
                if (sp != null)
                {
                    _vanillaDividerSprite = sp;
                    break;
                }
            }

            foreach (string name in plusNames)
            {
                Sprite? sp = ExtractFirstSprite(GUIStyle.GetComponentStyle(name));
                if (sp != null)
                {
                    _vanillaPlusButtonSprite = sp;
                    break;
                }
            }

            foreach (string name in minusNames)
            {
                Sprite? sp = ExtractFirstSprite(GUIStyle.GetComponentStyle(name));
                if (sp != null)
                {
                    _vanillaMinusButtonSprite = sp;
                    break;
                }
            }

            _vanillaFallbackButtonSprite ??= ExtractFirstSprite(GUIStyle.GetComponentStyle("GUIButton"))
                                           ?? ExtractFirstSprite(GUIStyle.GetComponentStyle("Button"));

            if (_vanillaBulbOffSprite == null || _vanillaBulbGreenSprite == null ||
                ReferenceEquals(_vanillaBulbOffSprite, _vanillaBulbGreenSprite) ||
                _vanillaDividerSprite == null ||
                _vanillaPlusButtonSprite == null || _vanillaMinusButtonSprite == null)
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
                    if (DetectAtlasElements(tex, out Rectangle offRect, out Rectangle greenRect, out Rectangle redBtnRect))
                    {
                        _vanillaUiAtlasDevicesTex = tex;
                        _vanillaBulbOffRect = offRect;
                        _vanillaBulbGreenRect = greenRect;
                        _vanillaRedButtonRect = redBtnRect;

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

        private static bool DetectAtlasElements(
            Texture2D atlas,
            out Rectangle offRect,
            out Rectangle greenRect,
            out Rectangle redButtonRect)
        {
            offRect = Rectangle.Empty;
            greenRect = Rectangle.Empty;
            redButtonRect = Rectangle.Empty;

            int width = atlas.Width;
            int height = atlas.Height;
            var pixels = new Color[width * height];
            atlas.GetData(pixels);

            var visited = new bool[width * height];
            var queue = new int[width * height];
            var bulbs = new List<(Rectangle Bounds, float GreenDominance)>();
            var redButtons = new List<(Rectangle Bounds, float RedScore)>();

            for (int y = 0; y < height; y++)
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
                    long redSum = 0;
                    long greenSum = 0;
                    long blueSum = 0;

                    while (head < tail)
                    {
                        int curr = queue[head++];
                        int cx = curr % width;
                        int cy = curr / width;
                        Color c = pixels[curr];

                        opaqueCount++;
                        redSum += c.R;
                        greenSum += c.G;
                        blueSum += c.B;

                        if (cx < minX) minX = cx;
                        if (cx > maxX) maxX = cx;
                        if (cy < minY) minY = cy;
                        if (cy > maxY) maxY = cy;

                        for (int dy = -1; dy <= 1; dy++)
                        {
                            int ny = cy + dy;
                            if (ny < 0 || ny >= height) continue;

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
                    float fillRatio = opaqueCount / (float)Math.Max(1, bw * bh);
                    float avgRed = redSum / (float)Math.Max(1, opaqueCount);
                    float avgGreen = greenSum / (float)Math.Max(1, opaqueCount);
                    float avgBlue = blueSum / (float)Math.Max(1, opaqueCount);

                    int minBulb = Math.Max(18, (int)MathF.Round(width * 0.04f));
                    int maxBulb = Math.Max(72, (int)MathF.Round(width * 0.14f));
                    if (minY < Math.Max(64, height / 2) &&
                        bw >= minBulb && bh >= minBulb && bw <= maxBulb && bh <= maxBulb &&
                        Math.Abs(bw - bh) <= 4 && fillRatio >= 0.65f && fillRatio <= 0.90f)
                    {
                        bulbs.Add((new Rectangle(minX, minY, bw, bh), avgGreen - avgRed));
                    }

                    int minBtn = Math.Max(24, (int)MathF.Round(width * 0.05f));
                    int maxBtn = Math.Max(160, (int)MathF.Round(width * 0.30f));
                    float redDominance = avgRed - Math.Max(avgGreen, avgBlue);
                    if (bw >= minBtn && bh >= minBtn && bw <= maxBtn && bh <= maxBtn &&
                        Math.Abs(bw - bh) <= 6 && fillRatio >= 0.60f && fillRatio <= 0.95f &&
                        avgRed >= 110f && redDominance >= 45f)
                    {
                        redButtons.Add((new Rectangle(minX, minY, bw, bh), redDominance * fillRatio));
                    }
                }
            }

            if (redButtons.Count > 0)
            {
                redButtonRect = redButtons
                    .OrderByDescending(b => b.RedScore)
                    .First()
                    .Bounds;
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

            return redButtonRect.Width > 0;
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

            if (_vanillaDividerSprite == null &&
                (styleKey.IndexOf("line", StringComparison.OrdinalIgnoreCase) >= 0 ||
                 styleKey.IndexOf("divider", StringComparison.OrdinalIgnoreCase) >= 0 ||
                 styleKey.IndexOf("separator", StringComparison.OrdinalIgnoreCase) >= 0))
            {
                Sprite? sp = ExtractFirstSprite(style);
                if (sp != null)
                {
                    _vanillaDividerSprite = sp;
                }
            }

            if (_vanillaPlusButtonSprite == null &&
                (styleKey.IndexOf("plus", StringComparison.OrdinalIgnoreCase) >= 0 ||
                 styleKey.IndexOf("increase", StringComparison.OrdinalIgnoreCase) >= 0 ||
                 styleKey.IndexOf("addbutton", StringComparison.OrdinalIgnoreCase) >= 0))
            {
                Sprite? sp = ExtractFirstSprite(style);
                if (sp != null)
                {
                    _vanillaPlusButtonSprite = sp;
                }
            }

            if (_vanillaMinusButtonSprite == null &&
                (styleKey.IndexOf("minus", StringComparison.OrdinalIgnoreCase) >= 0 ||
                 styleKey.IndexOf("decrease", StringComparison.OrdinalIgnoreCase) >= 0 ||
                 styleKey.IndexOf("subtract", StringComparison.OrdinalIgnoreCase) >= 0))
            {
                Sprite? sp = ExtractFirstSprite(style);
                if (sp != null)
                {
                    _vanillaMinusButtonSprite = sp;
                }
            }

            if (_vanillaFallbackButtonSprite == null &&
                styleKey.IndexOf("button", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                Sprite? sp = ExtractFirstSprite(style);
                if (sp != null)
                {
                    _vanillaFallbackButtonSprite = sp;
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

        private void DrawBatteryCellColumn(SpriteBatch sb, int index, Vector2 mousePos)
        {
            Rectangle bulbRect = _cellBulbRects[index];
            Rectangle chargeBtn = _chargeBtnRects[index];
            Rectangle bleedBtn = _bleedBtnRects[index];
            Rectangle gaugeRect = _gaugeRects[index];

            float voltage = _cellVoltages[index];
            bool balanced = IsCellBalanced(index);
            Color labelCol = MinigameRenderHelpers.TextPrimary;
            int activeDir = _cellActiveDir[index];

            // Lâmpada à esquerda com identificador e voltagem em branco à direita, alinhados à bateria
            DrawVanillaDeviceBulb(sb, bulbRect, balanced);

            float textX = bulbRect.Right + 4.5f * Scale;
            float lineStep = 6.5f * Scale;
            float textCenterY = bulbRect.Center.Y;

            MinigameRenderHelpers.DrawLeftText(
                sb,
                $"C{index + 1}",
                new Vector2(textX, textCenterY - lineStep),
                labelCol,
                0.48f * Scale);

            MinigameRenderHelpers.DrawLeftText(
                sb,
                $"{voltage:0.0}V",
                new Vector2(textX, textCenterY + 0.5f * Scale),
                labelCol,
                0.48f * Scale);

            // Botão [+] da largura da bateria e mais alto
            DrawCellActionButton(
                sb,
                chargeBtn,
                "+",
                activeDir == 1,
                AnalogBarColor,
                mousePos);

            // Bateria em retângulo perfeito com interior limpo
            Color batteryBorder = activeDir != 0 ? MinigameRenderHelpers.BorderHighlight : new Color(64, 78, 90, 255);

            GUI.DrawRectangle(sb, gaugeRect, new Color(8, 12, 16, 255), isFilled: true);
            GUI.DrawRectangle(sb, gaugeRect, batteryBorder, isFilled: false);

            // Preenchimento interno analógico proporcional à tensão (20V .. 28V)
            float fillNorm = Math.Clamp((voltage - MinVoltage) / (MaxVoltage - MinVoltage), 0f, 1f);
            int innerPad = 1;
            int innerW = Math.Max(4, gaugeRect.Width - innerPad * 2);
            int innerH = Math.Max(4, gaugeRect.Height - innerPad * 2);
            int fillH = (int)MathF.Round(innerH * fillNorm);

            if (fillH > 0)
            {
                int fillY = gaugeRect.Bottom - innerPad - fillH;
                var fillRect = new Rectangle(gaugeRect.X + innerPad, fillY, innerW, fillH);

                GUI.DrawRectangle(sb, fillRect, AnalogBarColor, isFilled: true);

                int sheenW = Math.Max(1, innerW / 6);
                GUI.DrawRectangle(
                    sb,
                    new Rectangle(fillRect.X + 1, fillRect.Y, sheenW, fillRect.Height),
                    Color.White * 0.10f,
                    isFilled: true);
            }

            // Botão [-] da largura da bateria e mais alto
            DrawCellActionButton(
                sb,
                bleedBtn,
                "-",
                activeDir == -1,
                MinigameRenderHelpers.AmberAlert,
                mousePos);
        }

        private void DrawTargetRangeOverlay(SpriteBatch sb, bool allBalanced)
        {
            float minTargetNorm = Math.Clamp((NominalVoltage - _toleranceVolts - MinVoltage) / (MaxVoltage - MinVoltage), 0f, 1f);
            float maxTargetNorm = Math.Clamp((NominalVoltage + _toleranceVolts - MinVoltage) / (MaxVoltage - MinVoltage), 0f, 1f);

            Color targetCol = MinigameRenderHelpers.NominalGreen;
            float bandAlpha = allBalanced ? 0.28f : (0.16f + 0.05f * MathF.Sin(_animTime * 5f));

            for (int i = 0; i < CellCount; i++)
            {
                Rectangle g = _gaugeRects[i];
                int innerPad = 1;
                int innerH = Math.Max(4, g.Height - innerPad * 2);

                int yTop = g.Bottom - innerPad - (int)MathF.Round(innerH * maxTargetNorm);
                int yBot = g.Bottom - innerPad - (int)MathF.Round(innerH * minTargetNorm);
                if (yBot - yTop < 3)
                {
                    int mid = (yTop + yBot) / 2;
                    yTop = mid - 2;
                    yBot = mid + 2;
                }

                int bandH = yBot - yTop;
                GUI.DrawRectangle(sb, new Rectangle(g.X + 1, yTop, Math.Max(4, g.Width - 2), bandH), targetCol * bandAlpha, isFilled: true);

                float overhang = 3.5f * Scale;
                GUI.DrawLine(sb, new Vector2(g.X - overhang, yTop), new Vector2(g.Right + overhang, yTop), targetCol, 1);
                GUI.DrawLine(sb, new Vector2(g.X - overhang, yBot), new Vector2(g.Right + overhang, yBot), targetCol, 1);
            }
        }

        private void DrawCellActionButton(
            SpriteBatch sb,
            Rectangle rect,
            string symbol,
            bool isToggledOn,
            Color accentColor,
            Vector2 mousePos)
        {
            bool hovered = rect.Contains(mousePos);
            Sprite? vanillaBtnSprite = symbol == "+"
                ? (_vanillaPlusButtonSprite ?? _vanillaFallbackButtonSprite)
                : (_vanillaMinusButtonSprite ?? _vanillaFallbackButtonSprite);

            if (vanillaBtnSprite != null && vanillaBtnSprite.Texture != null && !vanillaBtnSprite.Texture.IsDisposed)
            {
                Color tint = isToggledOn
                    ? Color.Lerp(new Color(175, 184, 178, 255), accentColor, 0.35f)
                    : (hovered ? new Color(205, 212, 207, 255) : new Color(164, 172, 167, 255));

                Texture2D sprTex = vanillaBtnSprite.Texture;
                Rectangle src = vanillaBtnSprite.SourceRect;
                if (src.Width <= 0 || src.Height <= 0)
                {
                    src = new Rectangle(0, 0, sprTex.Width, sprTex.Height);
                }

                sb.Draw(sprTex, rect, src, tint);
                MinigameRenderHelpers.DrawCenteredText(sb, symbol, rect.Center.ToVector2(), VanillaDarkText, 0.68f * Scale);
                return;
            }

            Color fallbackFill = isToggledOn
                ? Color.Lerp(new Color(170, 178, 173, 255), accentColor, 0.35f)
                : (hovered ? new Color(202, 210, 205, 255) : new Color(162, 170, 165, 255));
            Color fallbackBorder = isToggledOn
                ? accentColor
                : (hovered ? new Color(75, 92, 82, 255) : new Color(56, 66, 60, 255));

            MinigameRenderHelpers.DrawPanelBox(sb, rect, fallbackFill, fallbackBorder, 1);
            MinigameRenderHelpers.DrawCenteredText(sb, symbol, rect.Center.ToVector2(), VanillaDarkText, 0.68f * Scale);
        }

        private void SpawnSparks(Vector2 origin, Color baseColor, int count)
        {
            int spawned = 0;
            for (int i = 0; i < MaxSparks && spawned < count; i++)
            {
                if (_sparks[i].Life <= 0f)
                {
                    double angle = Rng.NextDouble() * Math.PI;
                    float speed = (float)(28.0 + Rng.NextDouble() * 85.0) * Scale;
                    float life = (float)(0.16 + Rng.NextDouble() * 0.22);

                    _sparks[i] = new SparkParticle
                    {
                        Position = origin,
                        Velocity = new Vector2((float)Math.Cos(angle) * speed, (float)Math.Sin(angle) * speed),
                        Life = life,
                        MaxLife = life,
                        Color = Color.Lerp(baseColor, Color.White, 0.45f)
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
                    _sparks[i].Life -= deltaTime;
                    _sparks[i].Position += _sparks[i].Velocity * deltaTime;
                    _sparks[i].Velocity.Y += 180f * deltaTime;
                    _sparks[i].Velocity *= 0.95f;
                }
            }
        }

        private void DrawSparks(SpriteBatch sb)
        {
            if (_circleTex == null)
            {
                return;
            }

            for (int i = 0; i < MaxSparks; i++)
            {
                if (_sparks[i].Life <= 0f)
                {
                    continue;
                }

                float alpha = Math.Clamp(_sparks[i].Life / Math.Max(0.01f, _sparks[i].MaxLife), 0f, 1f);
                DrawFilledCircle(sb, _circleTex, _sparks[i].Position, 1.7f * Scale * alpha + 0.6f, _sparks[i].Color * alpha);
            }
        }

        private static void DrawFilledCircle(SpriteBatch sb, Texture2D circle, Vector2 center, float radius, Color color)
        {
            if (radius <= 0.1f)
            {
                return;
            }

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

        private void GetLayout(
            Rectangle canvas,
            out Rectangle housingRect,
            out Rectangle confirmBtn)
        {
            int padX = Si(8);
            int topOffset = Si(6);
            int confirmH = Math.Max(Si(24), Si(28));
            int bottomReserve = confirmH + Si(12);

            housingRect = new Rectangle(
                canvas.X + padX,
                canvas.Y + topOffset,
                canvas.Width - padX * 2,
                Math.Max(Si(76), canvas.Height - topOffset - bottomReserve));

            int innerPadX = Si(8);
            int colGap = Si(8);
            int usableW = Math.Max(Si(80), housingRect.Width - innerPadX * 2 - colGap * (CellCount - 1));
            int colW = Math.Max(Si(24), usableW / CellCount);

            int colTop = housingRect.Y + Si(5);
            int colBottom = housingRect.Bottom - Si(5);
            int colH = Math.Max(Si(66), colBottom - colTop);

            int bulbSize = Math.Max(Si(15), Si(18));
            int btnH = Math.Max(Si(15), Si(17));
            int gaugeW = Math.Max(Si(20), Math.Min(Si(38), colW - Si(8)));

            for (int i = 0; i < CellCount; i++)
            {
                int cx = housingRect.X + innerPadX + i * (colW + colGap);
                int w = (i == CellCount - 1) ? Math.Max(colW, housingRect.Right - innerPadX - cx) : colW;

                var colRect = new Rectangle(cx, colTop, w, colH);
                _cellColRects[i] = colRect;

                int gaugeX = colRect.Center.X - gaugeW / 2;

                var bulbRect = new Rectangle(
                    gaugeX,
                    colRect.Y + Si(3),
                    bulbSize,
                    bulbSize);

                var chargeRect = new Rectangle(
                    gaugeX,
                    bulbRect.Bottom + Si(4),
                    gaugeW,
                    btnH);

                var bleedRect = new Rectangle(
                    gaugeX,
                    colRect.Bottom - btnH - Si(2),
                    gaugeW,
                    btnH);

                int gaugeTop = chargeRect.Bottom + Si(4);
                int gaugeBottom = bleedRect.Top - Si(4);
                int gaugeH = Math.Max(Si(22), gaugeBottom - gaugeTop);

                _cellBulbRects[i] = bulbRect;
                _chargeBtnRects[i] = chargeRect;
                _bleedBtnRects[i] = bleedRect;
                _gaugeRects[i] = new Rectangle(gaugeX, gaugeTop, gaugeW, gaugeH);
            }

            confirmBtn = new Rectangle(
                canvas.X + padX,
                canvas.Bottom - confirmH - Si(5),
                canvas.Width - padX * 2,
                confirmH);
        }
    }
}
#endif