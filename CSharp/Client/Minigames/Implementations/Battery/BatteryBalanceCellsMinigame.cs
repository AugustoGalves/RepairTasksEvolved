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

        // Paleta dessaturada oficial do Barotrauma (aço-ardósia e verde-musgo do HealthBarColorHigh em style.xml).
        private static readonly Color AnalogBarColor = new Color(92, 118, 130, 255);
        private static readonly Color BalancedBarColor = new Color(82, 126, 94, 255);
        // Sprites nativos do medidor vertical do Reator vanilla (Content/Items/Reactor/reactor.xml -> UIAtlasDevices.png).
        private static readonly Rectangle VanillaTempFrameTopSrc = new Rectangle(92, 517, 59, 16);
        private static readonly Rectangle VanillaTempFrameMidSrc = new Rectangle(92, 533, 59, 233);
        private static readonly Rectangle VanillaTempFrameBotSrc = new Rectangle(92, 766, 59, 16);
        // Núcleo 100% opaco do TempMeterBar (X=290..355), eliminando os 14px transparentes e cantos curvados das pontas.
        private static readonly Rectangle VanillaTempBarSrc = new Rectangle(290, 414, 66, 47);
        private static readonly Rectangle VanillaRangeTriLeftSrc = new Rectangle(31, 614, 21, 25);
        private static readonly Rectangle VanillaRangeTriRightSrc = new Rectangle(62, 614, 21, 25);
        private static readonly string[] CellLabels = { "C1", "C2", "C3", "C4" };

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

            float skill = Context.EffectiveSkillFactor;
            float diff = Context.FinalDifficulty;

            _toleranceVolts = MathHelper.Lerp(0.48f, 0.72f, skill);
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

            _txtConfirmLabel = T("rte.ui.bat_bal.confirm", "SEAL");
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
            if (IsEndingTransition || button != MinigameMouseButton.Left) return;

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
            if (IsEndingTransition) return;

            for (int i = 0; i < CellCount; i++) _cellActiveDir[i] = 0;

            if (AreAllCellsBalanced())
            {
                for (int i = 0; i < CellCount; i++)
                {
                    SpawnSparks(_gaugeRects[i].Center.ToVector2(), VanillaUiTheme.NominalGreen, 4);
                }
                TriggerSuccessTransition(0.54f, playAudio: true);
            }
            else
            {
                SpawnSparks(_cachedConfirmBtn.Center.ToVector2(), VanillaUiTheme.CriticalRed, 10);
                TriggerFailureTransition(0.46f, playAudio: true);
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

        private bool AreAllCellsBalanced() => CountBalancedCells() == CellCount;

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

            if (balanced == _lastStatusBalanced && deltaCenti == _lastStatusDeltaCenti) return;

            _lastStatusBalanced = balanced;
            _lastStatusDeltaCenti = deltaCenti;
            StatusReadout = Tf("rte.ui.bat_bal.status_cells", "CELLS: {0}/{1}", balanced, CellCount);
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

            // 5. Divisória vertical centralizada entre C4 e a coluna lateral direita (módulo SELAR no topo superior direito + telemetria BMS abaixo).
            int divX = (_cellColRects[CellCount - 1].Right + _cachedConfirmBtn.Left) / 2;
            DrawVanillaDividerLine(sb, new Vector2(divX, _cachedHousingRect.Y + Si(4)), Math.Max(24, _cachedHousingRect.Height - Si(8)), horizontal: false);

            string deltaStr = GetCachedDeltaText(deltaV);
            DrawRedAtlasConfirmButton(sb, _cachedConfirmBtn, _txtConfirmLabel, deltaStr, mousePos);

            int sideCenterX = _cachedConfirmBtn.Center.X;
            float sideMaxW = Math.Max(44f, _cachedConfirmBtn.Width);
            int hDivY = _cachedConfirmBtn.Bottom + Si(8);
            DrawVanillaDividerLine(sb, new Vector2(_cachedConfirmBtn.Left + Si(4), hDivY), Math.Max(16, _cachedConfirmBtn.Width - Si(8)), horizontal: true);
            VanillaUiTheme.DrawCenteredText(sb, "24.0V", new Vector2(sideCenterX, hDivY + Si(14)), VanillaUiTheme.TextDim, UiFontRole.Body, Scale, sideMaxW, shadow: false);
            VanillaUiTheme.DrawCenteredText(sb, deltaStr, new Vector2(sideCenterX, hDivY + Si(28)), allBalanced ? VanillaUiTheme.NominalGreen : VanillaUiTheme.AmberAlert, UiFontRole.Body, Scale, sideMaxW, shadow: true);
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
            if (length <= 0) return;
            var rect = horizontal
                ? new Rectangle((int)MathF.Round(start.X), (int)MathF.Round(start.Y), length, 2)
                : new Rectangle((int)MathF.Round(start.X), (int)MathF.Round(start.Y), 2, length);
            MinigameRenderHelpers.DrawVanillaDivider(sb, rect, vertical: !horizontal);
        }

        private void DrawRedAtlasConfirmButton(SpriteBatch sb, Rectangle rowRect, string label, string deltaText, Vector2 mousePos)
        {
            bool allBalanced = AreAllCellsBalanced();
            MinigameRenderHelpers.DrawPowerButtonModule(
                sb,
                rowRect,
                label,
                mousePos,
                Scale,
                indicatorLit: allBalanced,
                out _,
                indicatorStyleName: "IndicatorLightGreen",
                enabled: !IsEndingTransition,
                alignRight: false,
                autoFitWidth: true);
        }

        private static void DrawVanillaDeviceBulb(SpriteBatch sb, Rectangle destRect, bool isBalanced)
        {
            if (destRect.Width <= 0 || destRect.Height <= 0) return;

            GUIComponent.ComponentState state = isBalanced
                ? GUIComponent.ComponentState.Selected
                : GUIComponent.ComponentState.None;

            if (!MinigameRenderHelpers.DrawStyleSpriteFit(sb, "IndicatorLightGreen", destRect, state, Color.White))
            {
                float sizePx = Math.Min(destRect.Width, destRect.Height);
                Color fallbackCol = isBalanced ? VanillaUiTheme.NominalGreen : VanillaUiTheme.BorderSteel;
                MinigameRenderHelpers.DrawStatusLed(sb, destRect.Center.ToVector2(), sizePx * 0.28f, fallbackCol, lit: isBalanced);
            }
        }

        internal static void ResetStaticCaches() { }

        private static Texture2D? GetDevicesAtlasTexture()
        {
            Sprite? s = MinigameRenderHelpers.GetStyleSprite("PowerButton")
                     ?? MinigameRenderHelpers.GetStyleSprite("IndicatorLightGreen");
            Texture2D? tex = s?.Texture;
            return (tex != null && !tex.IsDisposed && tex.Width >= 512 && tex.Height >= 800) ? tex : null;
        }

        private static Rectangle GetGaugeInnerRect(Rectangle gaugeRect, out int capH)
        {
            capH = Math.Min(gaugeRect.Height / 3, Math.Max(4, (int)MathF.Round(gaugeRect.Width * (16f / 59f))));
            int padX = Math.Max(2, (int)MathF.Round(gaugeRect.Width * (5f / 59f)));
            int padY = Math.Max(2, (int)MathF.Round(capH * (6f / 16f)));
            return new Rectangle(
                gaugeRect.X + padX,
                gaugeRect.Y + padY,
                Math.Max(4, gaugeRect.Width - padX * 2),
                Math.Max(4, gaugeRect.Height - padY * 2));
        }

        private static void DrawVanillaVerticalMeterFrame(SpriteBatch sb, Texture2D? devicesTex, Rectangle gaugeRect, int capH, bool isActive)
        {
            if (devicesTex != null)
            {
                Color frameTint = isActive ? Color.Lerp(Color.White, VanillaUiTheme.BorderHighlight, 0.25f) : Color.White;
                int midH = Math.Max(0, gaugeRect.Height - capH * 2);
                sb.Draw(devicesTex, new Rectangle(gaugeRect.X, gaugeRect.Y, gaugeRect.Width, capH), VanillaTempFrameTopSrc, frameTint);
                if (midH > 0)
                {
                    sb.Draw(devicesTex, new Rectangle(gaugeRect.X, gaugeRect.Y + capH, gaugeRect.Width, midH), VanillaTempFrameMidSrc, frameTint);
                }
                sb.Draw(devicesTex, new Rectangle(gaugeRect.X, gaugeRect.Bottom - capH, gaugeRect.Width, capH), VanillaTempFrameBotSrc, frameTint);
                return;
            }

            Color border = isActive ? VanillaUiTheme.BorderHighlight : VanillaUiTheme.BorderSteel;
            GUI.DrawRectangle(sb, gaugeRect, VanillaUiTheme.RecessSurface, isFilled: true);
            GUI.DrawRectangle(sb, gaugeRect, border, isFilled: false);
        }

        private void DrawBatteryCellColumn(SpriteBatch sb, int index, Vector2 mousePos)
        {
            Rectangle bulbRect = _cellBulbRects[index];
            Rectangle chargeBtn = _chargeBtnRects[index];
            Rectangle bleedBtn = _bleedBtnRects[index];
            Rectangle gaugeRect = _gaugeRects[index];

            float voltage = _cellVoltages[index];
            bool balanced = IsCellBalanced(index);
            int activeDir = _cellActiveDir[index];

            DrawVanillaDeviceBulb(sb, bulbRect, balanced);

            string voltText = GetCachedVoltageText(index, voltage);
            float textX = bulbRect.Right + 4.5f * Scale;
            Vector2 lblSz = VanillaUiTheme.MeasureText(CellLabels[index], UiFontRole.Caption, Scale);
            Vector2 voltSz = VanillaUiTheme.MeasureText(voltText, UiFontRole.Caption, Scale);
            float lineGap = Math.Max(0f, 1f * Scale);
            float stackH = lblSz.Y + lineGap + voltSz.Y;
            float textTopY = bulbRect.Center.Y - stackH * 0.5f;

            VanillaUiTheme.DrawLeftText(sb, CellLabels[index], new Vector2(textX, textTopY), VanillaUiTheme.TextNormal, UiFontRole.Caption, Scale);
            VanillaUiTheme.DrawLeftText(sb, voltText, new Vector2(textX, textTopY + lblSz.Y + lineGap), VanillaUiTheme.TextBright, UiFontRole.Caption, Scale);

            DrawCellActionButton(sb, chargeBtn, "+", activeDir == 1, VanillaUiTheme.CyanTelemetry, mousePos);

            // Moldura vertical nativa do Reator vanilla (TempMeterFrame 3-slice) + barra interna (TempMeterBar).
            Texture2D? devicesTex = GetDevicesAtlasTexture();
            Rectangle inner = GetGaugeInnerRect(gaugeRect, out int capH);
            DrawVanillaVerticalMeterFrame(sb, devicesTex, gaugeRect, capH, activeDir != 0);

            float fillNorm = Math.Clamp((voltage - MinVoltage) / (MaxVoltage - MinVoltage), 0f, 1f);
            int fillH = (int)MathF.Round(inner.Height * fillNorm);

            if (fillH > 0)
            {
                int fillY = inner.Bottom - fillH;
                var fillRect = new Rectangle(inner.X, fillY, inner.Width, fillH);
                Color barColor = balanced ? BalancedBarColor : AnalogBarColor;
                if (devicesTex != null)
                {
                    sb.Draw(devicesTex, fillRect, VanillaTempBarSrc, barColor);
                }
                else
                {
                    GUI.DrawRectangle(sb, fillRect, barColor, isFilled: true);
                }
            }

            DrawCellActionButton(sb, bleedBtn, "-", activeDir == -1, VanillaUiTheme.AmberAlert, mousePos);
        }

        private void DrawTargetRangeOverlay(SpriteBatch sb, bool allBalanced)
        {
            float minTargetNorm = Math.Clamp((NominalVoltage - _toleranceVolts - MinVoltage) / (MaxVoltage - MinVoltage), 0f, 1f);
            float maxTargetNorm = Math.Clamp((NominalVoltage + _toleranceVolts - MinVoltage) / (MaxVoltage - MinVoltage), 0f, 1f);

            Texture2D? devicesTex = GetDevicesAtlasTexture();
            Color triTint = allBalanced ? Color.White : new Color(242, 242, 242, 245);

            for (int i = 0; i < CellCount; i++)
            {
                Rectangle inner = GetGaugeInnerRect(_gaugeRects[i], out _);

                int yTop = inner.Bottom - (int)MathF.Round(inner.Height * maxTargetNorm);
                int yBot = inner.Bottom - (int)MathF.Round(inner.Height * minTargetNorm);
                int bandH = Math.Max(6, yBot - yTop);
                if (yBot - yTop < 6)
                {
                    int mid = (yTop + yBot) / 2;
                    yTop = mid - 3;
                    yBot = mid + 3;
                }

                // Triângulos laterais nativos do Reator vanilla (TempRangeIndicator) proporcionais à largura do tubo e bem separados.
                int triW = Math.Clamp((int)MathF.Round(inner.Width * 0.41f), 6, Math.Max(6, inner.Width / 2 - 1));
                int triH = Math.Clamp((int)MathF.Round(triW * (25f / 21f)), 8, Math.Max(8, bandH - 2));
                triW = Math.Max(5, (int)MathF.Round(triH * (21f / 25f)));

                if (devicesTex != null)
                {
                    int leftEdge = inner.X - 1;
                    int rightEdge = inner.Right + 1;
                    var topLeftTri = new Rectangle(leftEdge, yTop - triH / 2, triW, triH);
                    var topRightTri = new Rectangle(rightEdge - triW, yTop - triH / 2, triW, triH);
                    var botLeftTri = new Rectangle(leftEdge, yBot - triH / 2, triW, triH);
                    var botRightTri = new Rectangle(rightEdge - triW, yBot - triH / 2, triW, triH);

                    sb.Draw(devicesTex, topLeftTri, VanillaRangeTriLeftSrc, triTint);
                    sb.Draw(devicesTex, topRightTri, VanillaRangeTriRightSrc, triTint);
                    sb.Draw(devicesTex, botLeftTri, VanillaRangeTriLeftSrc, triTint);
                    sb.Draw(devicesTex, botRightTri, VanillaRangeTriRightSrc, triTint);
                }
                else
                {
                    Color targetCol = MinigameRenderHelpers.CriticalRed;
                    GUI.DrawLine(sb, new Vector2(inner.X, yTop), new Vector2(inner.Right, yTop), targetCol, 1);
                    GUI.DrawLine(sb, new Vector2(inner.X, yBot), new Vector2(inner.Right, yBot), targetCol, 1);
                }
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
            string styleName = symbol == "+" ? "GUIPlusButton" : "GUIMinusButton";
            Color? activeTint = isToggledOn ? Color.Lerp(Color.White, accentColor, 0.58f) : (Color?)null;
            MinigameRenderHelpers.DrawIconButton(sb, rect, styleName, mousePos, enabled: true, fallbackSymbol: symbol, scale: Scale, tintOverride: activeTint);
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

            int padX = Si(6);
            int padY = Si(4);
            int confirmW = VanillaUiTheme.PowerModuleWidth(Scale);
            int confirmH = VanillaUiTheme.PowerModuleHeight(Scale);
            int sideGap = Si(12);

            // Layout paisagem estilo painel vanilla: 4 células à esquerda | VerticalLine | coluna de comando SELAR à direita.
            int housingW = Math.Max(Si(150), canvas.Width - padX * 2 - confirmW - sideGap);
            _cachedHousingRect = new Rectangle(
                canvas.X + padX,
                canvas.Y + padY,
                housingW,
                Math.Max(Si(84), canvas.Height - padY * 2));

            int innerPadX = Si(4);
            int colGap = Si(6);
            int usableW = Math.Max(Si(80), _cachedHousingRect.Width - innerPadX * 2 - colGap * (CellCount - 1));
            int colW = Math.Max(Si(24), usableW / CellCount);

            int colTop = _cachedHousingRect.Y + Si(4);
            int colBottom = _cachedHousingRect.Bottom - Si(4);
            int colH = Math.Max(Si(72), colBottom - colTop);

            int bulbSize = Math.Max(Si(15), Si(17));
            int iconBtnSize = VanillaUiTheme.IconButtonSize(Scale);
            // Tubo levemente mais estreito que os botões '+' e '-', na proporção esguia exata do Reator vanilla.
            int gaugeW = Math.Clamp((int)MathF.Round(iconBtnSize * 0.90f), Si(17), Math.Max(Si(17), colW - Si(10)));

            for (int i = 0; i < CellCount; i++)
            {
                int cx = _cachedHousingRect.X + innerPadX + i * (colW + colGap);
                int w = (i == CellCount - 1) ? Math.Max(colW, _cachedHousingRect.Right - innerPadX - cx) : colW;

                var colRect = new Rectangle(cx, colTop, w, colH);
                _cellColRects[i] = colRect;

                int gaugeX = colRect.Center.X - gaugeW / 2;
                int iconX = colRect.Center.X - iconBtnSize / 2;

                var bulbRect = new Rectangle(Math.Max(colRect.X + 1, colRect.Center.X - bulbSize - Si(5)), colRect.Y + Si(2), bulbSize, bulbSize);
                var chargeRect = new Rectangle(iconX, bulbRect.Bottom + Si(4), iconBtnSize, iconBtnSize);
                var bleedRect = new Rectangle(iconX, colRect.Bottom - iconBtnSize - Si(2), iconBtnSize, iconBtnSize);

                int gaugeTop = chargeRect.Bottom + Si(4);
                int gaugeBottom = bleedRect.Top - Si(4);
                int gaugeH = Math.Max(Si(24), gaugeBottom - gaugeTop);

                _cellBulbRects[i] = bulbRect;
                _chargeBtnRects[i] = chargeRect;
                _bleedBtnRects[i] = bleedRect;
                _gaugeRects[i] = new Rectangle(gaugeX, gaugeTop, gaugeW, gaugeH);
            }

            // Padrão paisagem: módulo PowerButton ancorado no topo superior direito (igual ao ENERGIA do Reator vanilla).
            _cachedConfirmBtn = new Rectangle(
                canvas.Right - padX - confirmW,
                canvas.Y + Si(6),
                confirmW,
                confirmH);
        }
    }
}
#endif
