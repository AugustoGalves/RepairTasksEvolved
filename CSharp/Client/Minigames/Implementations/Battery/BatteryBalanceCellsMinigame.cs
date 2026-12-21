#if CLIENT
using System;
using Barotrauma;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Input;
using RepairTasksEvolved.Client.UI;
using RepairTasksEvolved.Config;

namespace RepairTasksEvolved.Client.Minigames.Implementations.Battery
{
    public sealed class BatteryBalanceCellsMinigame : RepairMinigameBase
    {
        private const int CellCount = ModBalanceConfig.Minigames.BatteryCells.CellCount;
        private const int MaxSparks = 28;
        private const float NominalVoltage = ModBalanceConfig.Minigames.BatteryCells.NominalVoltage;
        private const float MinVoltage = ModBalanceConfig.Minigames.BatteryCells.MinVoltage;
        private const float MaxVoltage = ModBalanceConfig.Minigames.BatteryCells.MaxVoltage;

        private static readonly Color AnalogBarColor = new Color(74, 108, 122, 255);
        private static readonly Color VanillaDarkText = new Color(18, 24, 28, 255);
        private static readonly string[] CellLabels = { "C1", "C2", "C3", "C4" };

        private static readonly string[] DividerStyleNames = { "HorizontalLine", "Divider", "Separator", "Line" };
        private static readonly string[] PlusStyleNames = { "PlusButton", "AddButton", "IncreaseButton", "UpButton" };
        private static readonly string[] MinusStyleNames = { "MinusButton", "SubButton", "SubtractButton", "DecreaseButton", "DownButton" };

        private static bool _vanillaAssetsResolved;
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
        private readonly CableRenderHelpers.SparkParticle[] _sparks = new CableRenderHelpers.SparkParticle[MaxSparks];

        private readonly int[] _cachedVoltageTenths = new int[CellCount];
        private readonly string[] _cachedVoltageTexts = new string[CellCount];

        private Rectangle _lastCanvasRect = Rectangle.Empty;
        private float _lastLayoutScale = -1f;
        private Rectangle _cachedHousingRect = Rectangle.Empty;
        private Rectangle _cachedConfirmBtn = Rectangle.Empty;

        private string _txtConfirmLabel = string.Empty;
        private string _cachedDeltaText = "ΔV: 0.00V";
        private int _cachedDeltaCenti = -1;
        private int _lastStatusBalanced = -1;
        private int _lastStatusDeltaCenti = -1;

        private float _toleranceVolts;
        private float _adjustRateVoltsPerSec;
        private float _animTime;

        protected override void OnInitialize()
        {
            CableRenderHelpers.EnsureTextures();
            EnsureVanillaAssetsResolved();

            float skill = Context.EffectiveSkillFactor;
            float diff = Context.FinalDifficulty;

            _toleranceVolts = MathHelper.Lerp(0.26f, 0.46f, skill);
            _adjustRateVoltsPerSec = MathHelper.Lerp(1.05f, 1.40f, diff);

            for (int i = 0; i < MaxSparks; i++)
            {
                _sparks[i].Life = 0f;
            }

            for (int i = 0; i < CellCount; i++)
            {
                _cachedVoltageTenths[i] = int.MinValue;
                _cachedVoltageTexts[i] = string.Empty;
            }

            _lastCanvasRect = Rectangle.Empty;
            _lastLayoutScale = -1f;
            _cachedHousingRect = Rectangle.Empty;
            _cachedConfirmBtn = Rectangle.Empty;

            _txtConfirmLabel = T("rte.ui.bat_bal.confirm", "SEAL BMS");
            _cachedDeltaCenti = -1;
            _lastStatusBalanced = -1;
            _lastStatusDeltaCenti = -1;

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

            CableRenderHelpers.UpdateSparks(_sparks, deltaTime);
            UpdateStatusReadout();
        }

        public override void OnMouseDown(MinigameMouseButton button, Vector2 mousePos, Rectangle canvasRect)
        {
            if (button != MinigameMouseButton.Left)
            {
                return;
            }

            UpdateLayout(canvasRect);

            if (_cachedConfirmBtn.Contains(mousePos))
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
            if (key == Keys.Space)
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
                float v = _cellVoltages[i];
                if (v < minV) minV = v;
                if (v > maxV) maxV = v;
            }
            return Math.Max(0f, maxV - minV);
        }

        private void UpdateStatusReadout()
        {
            int balanced = CountBalancedCells();
            float deltaV = ComputeMaxCellDelta();
            int deltaCenti = (int)MathF.Round(deltaV * 100f);

            if (balanced == _lastStatusBalanced && deltaCenti == _lastStatusDeltaCenti)
            {
                return;
            }

            _lastStatusBalanced = balanced;
            _lastStatusDeltaCenti = deltaCenti;
            StatusReadout = Tf("rte.ui.bat_bal.status", "CELLS: {0}/{1} | ΔV: {2:0.00}V", balanced, CellCount, deltaV);
        }

        private string GetCachedDeltaText(float deltaV)
        {
            int deltaCenti = (int)MathF.Round(deltaV * 100f);
            if (deltaCenti != _cachedDeltaCenti)
            {
                _cachedDeltaCenti = deltaCenti;
                _cachedDeltaText = $"ΔV: {deltaV:0.00}V";
            }
            return _cachedDeltaText;
        }

        private string GetCachedVoltageText(int index, float voltage)
        {
            int tenths = (int)MathF.Round(voltage * 10f);
            if (tenths != _cachedVoltageTenths[index])
            {
                _cachedVoltageTenths[index] = tenths;
                _cachedVoltageTexts[index] = $"{tenths * 0.1f:0.0}V";
            }
            return _cachedVoltageTexts[index];
        }

        public override void Draw(SpriteBatch sb, Rectangle canvasRect, Vector2 mousePos)
        {
            CableRenderHelpers.EnsureTextures();
            EnsureVanillaAssetsResolved();
            UpdateLayout(canvasRect);

            bool allBalanced = AreAllCellsBalanced();
            float deltaV = ComputeMaxCellDelta();

            // 1. Área sem fundo cinza, separada com traços no estilo vanilla
            Vector2 jitter = Context.MotionTracker.MechanicalJitterPixels * (0.30f * (1f - 0.5f * Context.EffectiveSkillFactor));
            var jitteredHousing = new Rectangle(
                _cachedHousingRect.X + (int)MathF.Round(jitter.X),
                _cachedHousingRect.Y + (int)MathF.Round(jitter.Y),
                _cachedHousingRect.Width,
                _cachedHousingRect.Height);

            DrawVanillaColumnSeparators(sb, jitteredHousing);

            // 2. Desenha cada uma das 4 células
            for (int i = 0; i < CellCount; i++)
            {
                DrawBatteryCellColumn(sb, i, mousePos);
            }

            // 3. Linhas de nível superior e inferior delimitando o range aceitável da meta
            DrawTargetRangeOverlay(sb, allBalanced);

            // 4. Partículas de faísca dos resistores shunt
            CableRenderHelpers.DrawSparks(sb, _sparks, Scale);

            // 5. Traço separador acima da área de confirmação inferior
            int sepY = _cachedConfirmBtn.Top - Si(5);
            if (sepY > jitteredHousing.Bottom)
            {
                DrawVanillaDividerLine(sb, new Vector2(jitteredHousing.X, sepY), jitteredHousing.Width, horizontal: true);
            }

            // 6. Botão vermelho alinhado à direita com textos centralizados verticalmente ao lado
            DrawRedAtlasConfirmButton(sb, _cachedConfirmBtn, _txtConfirmLabel, GetCachedDeltaText(deltaV), mousePos);
        }

        private void DrawVanillaColumnSeparators(SpriteBatch sb, Rectangle housing)
        {
            int topY = housing.Y + Si(4);
            int length = Math.Max(12, housing.Height - Si(8));

            for (int i = 0; i < CellCount - 1; i++)
            {
                int sepX = (_cellColRects[i].Right + _cellColRects[i + 1].Left) / 2;
                DrawVanillaDividerLine(sb, new Vector2(sepX, topY), length, horizontal: false);
            }
        }

        private static void DrawVanillaDividerLine(SpriteBatch sb, Vector2 start, int length, bool horizontal)
        {
            if (length <= 0)
            {
                return;
            }

            if (IsSpriteAlive(_vanillaDividerSprite))
            {
                Texture2D sprTex = _vanillaDividerSprite!.Texture!;
                Rectangle src = _vanillaDividerSprite.SourceRect;
                if (src.Width <= 0 || src.Height <= 0)
                {
                    src = new Rectangle(0, 0, sprTex.Width, sprTex.Height);
                }

                float srcLen = horizontal ? Math.Max(1f, src.Width) : Math.Max(1f, src.Height);
                float srcThick = horizontal ? Math.Max(1f, src.Height) : Math.Max(1f, src.Width);
                const float targetThick = 2f;

                if (horizontal)
                {
                    var dest = new Rectangle(
                        (int)MathF.Round(start.X),
                        (int)MathF.Round(start.Y),
                        length,
                        (int)MathF.Round(targetThick));
                    sb.Draw(sprTex, dest, src, new Color(210, 218, 224, 210));
                    return;
                }

                var origin = new Vector2(src.Width * 0.5f, src.Height * 0.5f);
                var center = new Vector2(start.X, start.Y + length * 0.5f);
                var scaleVec = new Vector2(length / srcLen, targetThick / srcThick);
                sb.Draw(sprTex, center, src, new Color(210, 218, 224, 210), MathHelper.PiOver2, origin, scaleVec, SpriteEffects.None, 0f);
                return;
            }

            Texture2D? pixelTex = CableRenderHelpers.PixelTexture;
            if (pixelTex == null || pixelTex.IsDisposed)
            {
                return;
            }

            const int segments = 12;
            float segLen = length / (float)segments;
            int baseX = (int)MathF.Round(start.X);
            int baseY = (int)MathF.Round(start.Y);

            for (int s = 0; s < segments; s++)
            {
                float t = (s + 0.5f) / segments;
                float edgeDist = MathF.Min(t, 1f - t) * 2f;
                float fade = Math.Clamp(edgeDist * 2.4f, 0.08f, 1f);
                Color segCol = new Color(158, 168, 176, 255) * (fade * 0.72f);

                int p0 = (int)MathF.Floor(s * segLen);
                int p1 = (int)MathF.Ceiling((s + 1) * segLen);
                int wSeg = Math.Max(1, p1 - p0);

                var r = horizontal
                    ? new Rectangle(baseX + p0, baseY, wSeg, 1)
                    : new Rectangle(baseX, baseY + p0, 1, wSeg);
                sb.Draw(pixelTex, r, segCol);
            }
        }

        private void DrawRedAtlasConfirmButton(SpriteBatch sb, Rectangle rowRect, string label, string deltaText, Vector2 mousePos)
        {
            int btnSize = Math.Max(Si(22), rowRect.Height);
            float labelScale = 0.62f * Scale;
            float deltaScale = 0.52f * Scale;
            float gapAfterBtn = Si(9);

            float labelWidth = Math.Max(46f * Scale, label.Length * 3.85f * Scale);
            float deltaWidth = deltaText.Length * 3.65f * Scale;
            float textBlockWidth = Math.Max(labelWidth, deltaWidth);

            int totalGroupWidth = btnSize + (int)MathF.Round(gapAfterBtn + textBlockWidth);
            int groupX = Math.Max(rowRect.X, rowRect.Right - totalGroupWidth);
            var groupRect = new Rectangle(groupX, rowRect.Y, Math.Min(rowRect.Width, totalGroupWidth), rowRect.Height);

            bool hovered = groupRect.Contains(mousePos);
            bool pressed = hovered && IsPrimaryMouseDown();

            var btnRect = new Rectangle(
                groupRect.X,
                rowRect.Y + (rowRect.Height - btnSize) / 2,
                btnSize,
                btnSize);

            GUIComponent.ComponentState btnState = pressed
                ? GUIComponent.ComponentState.Pressed
                : (hovered ? GUIComponent.ComponentState.Hover : GUIComponent.ComponentState.None);
            Color tint = hovered ? new Color(255, 225, 225, 255) : Color.White;

            if (!MinigameRenderHelpers.DrawStyleSpriteFit(sb, "PowerButton", btnRect, btnState, tint))
            {
                Vector2 center = btnRect.Center.ToVector2();
                float sizePx = Math.Min(btnRect.Width, btnRect.Height);
                CableRenderHelpers.DrawFilledCircle(sb, center, sizePx * 0.46f, new Color(48, 62, 72, 255));
                CableRenderHelpers.DrawFilledCircle(sb, center, sizePx * 0.36f, hovered ? new Color(235, 52, 62, 255) : MinigameRenderHelpers.CriticalRed);
            }

            float lineGap = 2.0f * Scale;
            float labelApproxH = 9.5f * Scale;
            float deltaApproxH = 8.0f * Scale;
            float textStackH = labelApproxH + lineGap + deltaApproxH;

            float textX = btnRect.Right + gapAfterBtn;
            float stackTopY = btnRect.Center.Y - textStackH * 0.5f;
            float deltaY = stackTopY + labelApproxH + lineGap;

            Color textCol = hovered ? Color.White : MinigameRenderHelpers.TextPrimary;

            MinigameRenderHelpers.DrawLeftText(sb, label, new Vector2(textX, stackTopY), textCol, labelScale);
            MinigameRenderHelpers.DrawLeftText(sb, deltaText, new Vector2(textX, deltaY), AnalogBarColor, deltaScale);
        }

        private static void DrawVanillaDeviceBulb(SpriteBatch sb, Rectangle destRect, bool isBalanced)
        {
            if (destRect.Width <= 0 || destRect.Height <= 0)
            {
                return;
            }

            GUIComponent.ComponentState state = isBalanced
                ? GUIComponent.ComponentState.Selected
                : GUIComponent.ComponentState.None;

            if (!MinigameRenderHelpers.DrawStyleSpriteFit(sb, "IndicatorLightGreen", destRect, state, Color.White))
            {
                float sizePx = Math.Min(destRect.Width, destRect.Height);
                Color fallbackCol = isBalanced ? MinigameRenderHelpers.NominalGreen : new Color(90, 98, 106, 255);
                MinigameRenderHelpers.DrawStatusLed(sb, destRect.Center.ToVector2(), sizePx * 0.28f, fallbackCol, lit: isBalanced);
            }
        }

        private static bool IsSpriteAlive(Sprite? sprite) =>
            sprite?.Texture != null && !sprite.Texture.IsDisposed;

        private static void EnsureVanillaAssetsResolved()
        {
            if (_vanillaAssetsResolved)
            {
                return;
            }

            _vanillaAssetsResolved = true;
            _vanillaDividerSprite = FindFirstStyleSprite(DividerStyleNames);
            _vanillaPlusButtonSprite = FindFirstStyleSprite(PlusStyleNames);
            _vanillaMinusButtonSprite = FindFirstStyleSprite(MinusStyleNames);
            _vanillaFallbackButtonSprite = ExtractFirstSprite(GUIStyle.GetComponentStyle("GUIButton"))
                                         ?? ExtractFirstSprite(GUIStyle.GetComponentStyle("Button"));
        }

        internal static void ResetStaticCaches()
        {
            _vanillaAssetsResolved = false;
            _vanillaDividerSprite = null;
            _vanillaPlusButtonSprite = null;
            _vanillaMinusButtonSprite = null;
            _vanillaFallbackButtonSprite = null;
        }

        private static Sprite? FindFirstStyleSprite(string[] candidateNames)
        {
            for (int i = 0; i < candidateNames.Length; i++)
            {
                Sprite? sp = ExtractFirstSprite(GUIStyle.GetComponentStyle(candidateNames[i]));
                if (IsSpriteAlive(sp))
                {
                    return sp;
                }
            }
            return null;
        }

        private static Sprite? ExtractFirstSprite(GUIComponentStyle? style)
        {
            if (style?.Sprites == null)
            {
                return null;
            }

            foreach (var list in style.Sprites.Values)
            {
                if (list == null) continue;
                foreach (UISprite? uiSprite in list)
                {
                    if (uiSprite?.Sprite != null)
                    {
                        return uiSprite.Sprite;
                    }
                }
            }

            return null;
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

            MinigameRenderHelpers.DrawLeftText(sb, CellLabels[index], new Vector2(textX, textCenterY - lineStep), labelCol, 0.48f * Scale);
            MinigameRenderHelpers.DrawLeftText(sb, GetCachedVoltageText(index, voltage), new Vector2(textX, textCenterY + 0.5f * Scale), labelCol, 0.48f * Scale);

            // Botão [+] da largura da bateria e mais alto
            DrawCellActionButton(sb, chargeBtn, "+", activeDir == 1, AnalogBarColor, mousePos);

            // Bateria em retângulo perfeito com interior limpo
            Color batteryBorder = activeDir != 0 ? MinigameRenderHelpers.BorderHighlight : new Color(64, 78, 90, 255);

            GUI.DrawRectangle(sb, gaugeRect, new Color(8, 12, 16, 255), isFilled: true);
            GUI.DrawRectangle(sb, gaugeRect, batteryBorder, isFilled: false);

            // Preenchimento interno analógico proporcional à tensão (20V .. 28V)
            float fillNorm = Math.Clamp((voltage - MinVoltage) / (MaxVoltage - MinVoltage), 0f, 1f);
            const int innerPad = 1;
            int innerW = Math.Max(4, gaugeRect.Width - innerPad * 2);
            int innerH = Math.Max(4, gaugeRect.Height - innerPad * 2);
            int fillH = (int)MathF.Round(innerH * fillNorm);

            if (fillH > 0)
            {
                int fillY = gaugeRect.Bottom - innerPad - fillH;
                var fillRect = new Rectangle(gaugeRect.X + innerPad, fillY, innerW, fillH);

                GUI.DrawRectangle(sb, fillRect, AnalogBarColor, isFilled: true);

                int sheenW = Math.Max(1, innerW / 6);
                GUI.DrawRectangle(sb, new Rectangle(fillRect.X + 1, fillRect.Y, sheenW, fillRect.Height), Color.White * 0.10f, isFilled: true);
            }

            // Botão [-] da largura da bateria e mais alto
            DrawCellActionButton(sb, bleedBtn, "-", activeDir == -1, MinigameRenderHelpers.AmberAlert, mousePos);
        }

        private void DrawTargetRangeOverlay(SpriteBatch sb, bool allBalanced)
        {
            float minTargetNorm = Math.Clamp((NominalVoltage - _toleranceVolts - MinVoltage) / (MaxVoltage - MinVoltage), 0f, 1f);
            float maxTargetNorm = Math.Clamp((NominalVoltage + _toleranceVolts - MinVoltage) / (MaxVoltage - MinVoltage), 0f, 1f);

            Color targetCol = MinigameRenderHelpers.NominalGreen;
            float bandAlpha = allBalanced ? 0.28f : (0.16f + 0.05f * MathF.Sin(_animTime * 5f));
            float overhang = 3.5f * Scale;

            for (int i = 0; i < CellCount; i++)
            {
                Rectangle g = _gaugeRects[i];
                const int innerPad = 1;
                int innerH = Math.Max(4, g.Height - innerPad * 2);

                int yTop = g.Bottom - innerPad - (int)MathF.Round(innerH * maxTargetNorm);
                int yBot = g.Bottom - innerPad - (int)MathF.Round(innerH * minTargetNorm);
                if (yBot - yTop < 3)
                {
                    int mid = (yTop + yBot) / 2;
                    yTop = mid - 2;
                    yBot = mid + 2;
                }

                GUI.DrawRectangle(sb, new Rectangle(g.X + 1, yTop, Math.Max(4, g.Width - 2), yBot - yTop), targetCol * bandAlpha, isFilled: true);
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

            if (IsSpriteAlive(vanillaBtnSprite))
            {
                Color tint = isToggledOn
                    ? Color.Lerp(new Color(175, 184, 178, 255), accentColor, 0.35f)
                    : (hovered ? new Color(205, 212, 207, 255) : new Color(164, 172, 167, 255));

                Texture2D sprTex = vanillaBtnSprite!.Texture!;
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

                    _sparks[i] = new CableRenderHelpers.SparkParticle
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

        private void UpdateLayout(Rectangle canvas)
        {
            if (canvas == Rectangle.Empty || (canvas == _lastCanvasRect && MathF.Abs(Scale - _lastLayoutScale) < 0.001f))
            {
                return;
            }

            _lastCanvasRect = canvas;
            _lastLayoutScale = Scale;

            int padX = Si(8);
            int topOffset = Si(6);
            int confirmH = Math.Max(Si(24), Si(28));
            int bottomReserve = confirmH + Si(12);

            _cachedHousingRect = new Rectangle(
                canvas.X + padX,
                canvas.Y + topOffset,
                canvas.Width - padX * 2,
                Math.Max(Si(76), canvas.Height - topOffset - bottomReserve));

            int innerPadX = Si(8);
            int colGap = Si(8);
            int usableW = Math.Max(Si(80), _cachedHousingRect.Width - innerPadX * 2 - colGap * (CellCount - 1));
            int colW = Math.Max(Si(24), usableW / CellCount);

            int colTop = _cachedHousingRect.Y + Si(5);
            int colBottom = _cachedHousingRect.Bottom - Si(5);
            int colH = Math.Max(Si(66), colBottom - colTop);

            int bulbSize = Math.Max(Si(15), Si(18));
            int btnH = Math.Max(Si(15), Si(17));
            int gaugeW = Math.Max(Si(20), Math.Min(Si(38), colW - Si(8)));

            for (int i = 0; i < CellCount; i++)
            {
                int cx = _cachedHousingRect.X + innerPadX + i * (colW + colGap);
                int w = (i == CellCount - 1) ? Math.Max(colW, _cachedHousingRect.Right - innerPadX - cx) : colW;

                var colRect = new Rectangle(cx, colTop, w, colH);
                _cellColRects[i] = colRect;

                int gaugeX = colRect.Center.X - gaugeW / 2;

                var bulbRect = new Rectangle(gaugeX, colRect.Y + Si(3), bulbSize, bulbSize);
                var chargeRect = new Rectangle(gaugeX, bulbRect.Bottom + Si(4), gaugeW, btnH);
                var bleedRect = new Rectangle(gaugeX, colRect.Bottom - btnH - Si(2), gaugeW, btnH);

                int gaugeTop = chargeRect.Bottom + Si(4);
                int gaugeBottom = bleedRect.Top - Si(4);
                int gaugeH = Math.Max(Si(22), gaugeBottom - gaugeTop);

                _cellBulbRects[i] = bulbRect;
                _chargeBtnRects[i] = chargeRect;
                _bleedBtnRects[i] = bleedRect;
                _gaugeRects[i] = new Rectangle(gaugeX, gaugeTop, gaugeW, gaugeH);
            }

            _cachedConfirmBtn = new Rectangle(
                canvas.X + padX,
                canvas.Bottom - confirmH - Si(5),
                canvas.Width - padX * 2,
                confirmH);
        }
    }
}
#endif