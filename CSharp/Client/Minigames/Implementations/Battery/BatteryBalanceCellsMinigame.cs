#if CLIENT
using System;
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

        private readonly float[] _cellVoltages = new float[CellCount];
        private readonly float[] _shuntThermal = new float[CellCount];
        private readonly float[] _chargePulse = new float[CellCount];
        private readonly Rectangle[] _cellColRects = new Rectangle[CellCount];
        private readonly Rectangle[] _chargeBtnRects = new Rectangle[CellCount];
        private readonly Rectangle[] _bleedBtnRects = new Rectangle[CellCount];
        private readonly Rectangle[] _gaugeRects = new Rectangle[CellCount];
        private readonly SparkParticle[] _sparks = new SparkParticle[MaxSparks];

        private float _toleranceVolts;
        private float _adjustRateVoltsPerSec;
        private int _heldCellIndex = -1;
        private int _heldDirection; // +1 = charge, -1 = bleed
        private float _holdAccumTime;
        private float _animTime;

        protected override void OnInitialize()
        {
            EnsureRenderTextures();

            float skill = Context.EffectiveSkillFactor;
            float diff = Context.FinalDifficulty;

            // Janela de tolerância em torno de 24.0V (±0.45V com perícia alta, ±0.24V com perícia baixa)
            _toleranceVolts = MathHelper.Lerp(0.24f, 0.45f, skill);
            _adjustRateVoltsPerSec = MathHelper.Lerp(1.65f, 2.35f, skill);

            for (int i = 0; i < MaxSparks; i++)
            {
                _sparks[i].Life = 0f;
            }

            // Inicializa as 4 células fora de equilíbrio (alternando sobretensão e subtensão)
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
                _cellVoltages[i] = Math.Clamp(NominalVoltage + offset, MinVoltage + 0.4f, MaxVoltage - 0.4f);
                _shuntThermal[i] = 0f;
                _chargePulse[i] = 0f;
            }

            // Garante que pelo menos 2 células comecem fora da faixa verde
            if (CountBalancedCells() >= CellCount - 1)
            {
                _cellVoltages[0] = Math.Clamp(NominalVoltage + spreadBase + 0.5f, MinVoltage + 0.5f, MaxVoltage - 0.5f);
                _cellVoltages[1] = Math.Clamp(NominalVoltage - spreadBase - 0.5f, MinVoltage + 0.5f, MaxVoltage - 0.5f);
            }

            _heldCellIndex = -1;
            _heldDirection = 0;
            _holdAccumTime = 0f;
            _animTime = 0f;

            UpdateStatusReadout();
        }

        public override void Update(float deltaTime, Rectangle canvasRect, Vector2 mousePos)
        {
            _animTime += deltaTime;

            // Decaimento térmico e visual dos shunts de cada célula
            for (int i = 0; i < CellCount; i++)
            {
                _shuntThermal[i] = Math.Max(0f, _shuntThermal[i] - deltaTime * 1.4f);
                _chargePulse[i] = Math.Max(0f, _chargePulse[i] - deltaTime * 2.2f);
            }

            // Aplica ajuste contínuo enquanto o jogador mantém [+] ou [-] pressionado
            if (_heldCellIndex >= 0 && _heldDirection != 0)
            {
                if (!IsPrimaryMouseDown())
                {
                    _heldCellIndex = -1;
                    _heldDirection = 0;
                    _holdAccumTime = 0f;
                }
                else
                {
                    GetLayout(canvasRect, out _, out _, out _);
                    Rectangle activeBtn = _heldDirection > 0
                        ? _chargeBtnRects[_heldCellIndex]
                        : _bleedBtnRects[_heldCellIndex];

                    if (activeBtn.Contains(mousePos))
                    {
                        _holdAccumTime += deltaTime;
                        // Pequeno atraso inicial para diferenciar clique único de segurar
                        if (_holdAccumTime > 0.14f)
                        {
                            ApplyCellAdjustment(_heldCellIndex, _heldDirection * _adjustRateVoltsPerSec * deltaTime, emitSparks: true);
                        }
                    }
                    else
                    {
                        _heldCellIndex = -1;
                        _heldDirection = 0;
                        _holdAccumTime = 0f;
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

            GetLayout(canvasRect, out _, out _, out Rectangle confirmBtn);

            if (confirmBtn.Contains(mousePos))
            {
                OnConfirmShortcut();
                return;
            }

            const float clickStepVolts = 0.22f;

            for (int i = 0; i < CellCount; i++)
            {
                if (_chargeBtnRects[i].Contains(mousePos))
                {
                    _heldCellIndex = i;
                    _heldDirection = 1;
                    _holdAccumTime = 0f;
                    ApplyCellAdjustment(i, clickStepVolts, emitSparks: false);
                    Context.Audio.PlaySwitchToggle();
                    return;
                }

                if (_bleedBtnRects[i].Contains(mousePos))
                {
                    _heldCellIndex = i;
                    _heldDirection = -1;
                    _holdAccumTime = 0f;
                    ApplyCellAdjustment(i, -clickStepVolts, emitSparks: true);
                    Context.Audio.PlaySwitchToggle();
                    return;
                }
            }
        }

        public override void OnMouseUp(MinigameMouseButton button, Vector2 mousePos, Rectangle canvasRect)
        {
            if (button == MinigameMouseButton.Left)
            {
                _heldCellIndex = -1;
                _heldDirection = 0;
                _holdAccumTime = 0f;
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

        private void ApplyCellAdjustment(int cellIndex, float deltaVolts, bool emitSparks)
        {
            float prev = _cellVoltages[cellIndex];
            float next = Math.Clamp(prev + deltaVolts, MinVoltage, MaxVoltage);
            _cellVoltages[cellIndex] = next;

            if (deltaVolts < 0f)
            {
                _shuntThermal[cellIndex] = Math.Min(1f, _shuntThermal[cellIndex] + MathF.Abs(deltaVolts) * 1.35f);
                if (emitSparks && Rng.NextDouble() < 0.35)
                {
                    Rectangle bleedRect = _bleedBtnRects[cellIndex];
                    Vector2 sparkPos = new Vector2(bleedRect.Center.X, bleedRect.Bottom + S(2f));
                    SpawnSparks(sparkPos, MinigameRenderHelpers.AmberAlert, 2);
                }
            }
            else if (deltaVolts > 0f)
            {
                _chargePulse[cellIndex] = Math.Min(1f, _chargePulse[cellIndex] + MathF.Abs(deltaVolts) * 1.5f);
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

        private float ComputePackBalanceRatio()
        {
            float maxPossibleError = (MaxVoltage - MinVoltage) * 0.5f;
            float totalScore = 0f;

            for (int i = 0; i < CellCount; i++)
            {
                float err = MathF.Abs(_cellVoltages[i] - NominalVoltage);
                if (err <= _toleranceVolts)
                {
                    totalScore += 1f;
                }
                else
                {
                    float normErr = Math.Clamp((err - _toleranceVolts) / Math.Max(0.5f, maxPossibleError - _toleranceVolts), 0f, 1f);
                    totalScore += 1f - normErr;
                }
            }

            return Math.Clamp(totalScore / CellCount, 0f, 1f);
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
            GetLayout(canvasRect, out Rectangle housingRect, out Rectangle balanceBar, out Rectangle confirmBtn);

            bool allBalanced = AreAllCellsBalanced();
            float deltaV = ComputeMaxCellDelta();

            // 1. Cabeçalho BMS com telemetria ΔV e LEDs individuais das 4 células
            var topStrip = new Rectangle(canvasRect.X + Si(8), canvasRect.Y + Si(5), canvasRect.Width - Si(16), Si(21));
            MinigameRenderHelpers.DrawPanelBox(sb, topStrip, MinigameRenderHelpers.ChassisHeader, MinigameRenderHelpers.BorderSteel, 1);

            MinigameRenderHelpers.DrawStatusLed(
                sb,
                new Vector2(topStrip.X + S(9), topStrip.Center.Y),
                S(2.5f),
                allBalanced ? MinigameRenderHelpers.NominalGreen : MinigameRenderHelpers.AmberAlert,
                true);

            MinigameRenderHelpers.DrawLeftText(
                sb,
                T("rte.ui.bat_bal.header", "CELL BANK BALANCER"),
                new Vector2(topStrip.X + S(16), topStrip.Y + S(4.5f)),
                MinigameRenderHelpers.TextPrimary,
                0.58f * Scale);

            // Indicadores LED das 4 células à direita do cabeçalho
            for (int i = 0; i < CellCount; i++)
            {
                bool cellOk = IsCellBalanced(i);
                Vector2 ledPos = new Vector2(topStrip.Right - S(8 + (CellCount - 1 - i) * 8), topStrip.Center.Y);
                MinigameRenderHelpers.DrawStatusLed(
                    sb,
                    ledPos,
                    S(2.1f),
                    cellOk ? MinigameRenderHelpers.NominalGreen : GetCellStateColor(i),
                    true);
            }

            // Leitura ΔV antes dos LEDs
            Color deltaCol = allBalanced
                ? MinigameRenderHelpers.NominalGreen
                : (deltaV <= _toleranceVolts * 2.5f ? MinigameRenderHelpers.AmberAlert : MinigameRenderHelpers.CriticalRed);
            MinigameRenderHelpers.DrawLeftText(
                sb,
                $"ΔV:{deltaV:0.0}V",
                new Vector2(topStrip.Right - S(78), topStrip.Y + S(5)),
                deltaCol,
                0.52f * Scale);

            // 2. Carcaça principal do banco de células (com micro-vibração do submarino)
            Vector2 jitter = Context.MotionTracker.MechanicalJitterPixels * (0.30f * (1f - 0.5f * Context.EffectiveSkillFactor));
            var jitteredHousing = new Rectangle(
                housingRect.X + (int)MathF.Round(jitter.X),
                housingRect.Y + (int)MathF.Round(jitter.Y),
                housingRect.Width,
                housingRect.Height);

            Color housingBorder = allBalanced ? MinigameRenderHelpers.NominalGreen : MinigameRenderHelpers.BorderSteel;
            MinigameRenderHelpers.DrawPanelBox(sb, jitteredHousing, MinigameRenderHelpers.RecessBg, housingBorder, 1);
            DrawChassisCornerBolts(sb, jitteredHousing);

            // Barramentos horizontais de cobre (+24V BUS no topo, SHUNT/GND na base)
            DrawBusbars(sb, jitteredHousing);

            // 3. Desenha cada uma das 4 células e seus controles
            for (int i = 0; i < CellCount; i++)
            {
                DrawBatteryCellColumn(sb, i, mousePos);
            }

            // 4. Faixa-alvo verde de equilíbrio cruzando as 4 células
            DrawNominalTargetBandOverlay(sb, allBalanced);

            // 5. Partículas de faísca dos resistores shunt
            DrawSparks(sb);

            // 6. Barra de equalização geral do banco
            float packBalance = ComputePackBalanceRatio();
            MinigameRenderHelpers.DrawLinearGauge(
                sb,
                balanceBar,
                packBalance,
                null,
                null,
                allBalanced ? MinigameRenderHelpers.NominalGreen : MinigameRenderHelpers.CyanTelemetry,
                vertical: false);

            // 7. Botão de confirmação
            string btnText = allBalanced
                ? T("rte.ui.bat_bal.confirm_ready", "LOCK CELL BANK [SPACE]")
                : T("rte.ui.bat_bal.confirm", "ENGAGE BATTERY BANK");

            MinigameRenderHelpers.DrawActionButton(
                sb,
                confirmBtn,
                btnText,
                mousePos,
                allBalanced ? MinigameRenderHelpers.NominalGreen : MinigameRenderHelpers.CyanTelemetry);
        }

        private void DrawBusbars(SpriteBatch sb, Rectangle housing)
        {
            int barX = housing.X + Si(12);
            int barW = Math.Max(20, housing.Width - Si(24));

            // Barramento positivo superior (cobre industrial)
            var posBus = new Rectangle(barX, housing.Y + Si(4), barW, Math.Max(2, Si(3)));
            GUI.DrawRectangle(sb, posBus, new Color(176, 108, 54, 235), isFilled: true);
            GUI.DrawLine(sb, new Vector2(posBus.X, posBus.Y), new Vector2(posBus.Right, posBus.Y), new Color(235, 168, 102, 180), 1);

            // Barramento negativo / shunt inferior (aço galvanizado)
            var negBus = new Rectangle(barX, housing.Bottom - Si(7), barW, Math.Max(2, Si(3)));
            GUI.DrawRectangle(sb, negBus, new Color(68, 84, 96, 235), isFilled: true);
            GUI.DrawLine(sb, new Vector2(negBus.X, negBus.Y), new Vector2(negBus.Right, negBus.Y), new Color(130, 152, 168, 150), 1);
        }

        private void DrawBatteryCellColumn(SpriteBatch sb, int index, Vector2 mousePos)
        {
            Rectangle colRect = _cellColRects[index];
            Rectangle chargeBtn = _chargeBtnRects[index];
            Rectangle bleedBtn = _bleedBtnRects[index];
            Rectangle gaugeRect = _gaugeRects[index];

            float voltage = _cellVoltages[index];
            bool balanced = IsCellBalanced(index);
            Color stateCol = GetCellStateColor(index);

            // Cartão sutil de fundo da coluna da célula
            MinigameRenderHelpers.DrawPanelBox(
                sb,
                colRect,
                new Color(14, 19, 24, 210),
                balanced ? MinigameRenderHelpers.NominalGreen * 0.55f : new Color(36, 46, 54, 220),
                1);

            // Identificador da célula e leitura digital de tensão no topo da coluna
            MinigameRenderHelpers.DrawCenteredText(
                sb,
                $"C{index + 1} {voltage:0.0}V",
                new Vector2(colRect.Center.X, colRect.Y + S(6.5f)),
                stateCol,
                0.50f * Scale);

            // Botão [+] de carga (top)
            bool charging = _heldCellIndex == index && _heldDirection > 0;
            DrawCellActionButton(
                sb,
                chargeBtn,
                "+",
                charging || _chargePulse[index] > 0.1f,
                MinigameRenderHelpers.CyanTelemetry,
                mousePos);

            // Pino terminal positivo metálico acima do invólucro da bateria
            int capW = Math.Max(8, gaugeRect.Width / 2);
            int capH = Math.Max(2, Si(3));
            var capRect = new Rectangle(gaugeRect.Center.X - capW / 2, gaugeRect.Y - capH, capW, capH);
            GUI.DrawRectangle(sb, capRect, new Color(156, 174, 188, 255), isFilled: true);

            // Invólucro da célula de bateria
            MinigameRenderHelpers.DrawPanelBox(
                sb,
                gaugeRect,
                new Color(8, 12, 16, 255),
                balanced ? MinigameRenderHelpers.NominalGreen : new Color(58, 72, 84, 255),
                1);

            // Preenchimento interno proporcional à tensão (20V .. 28V)
            float fillNorm = Math.Clamp((voltage - MinVoltage) / (MaxVoltage - MinVoltage), 0f, 1f);
            int innerPad = 2;
            int innerW = Math.Max(4, gaugeRect.Width - innerPad * 2);
            int innerH = Math.Max(4, gaugeRect.Height - innerPad * 2);
            int fillH = (int)MathF.Round(innerH * fillNorm);

            if (fillH > 0)
            {
                int fillY = gaugeRect.Bottom - innerPad - fillH;
                var fillRect = new Rectangle(gaugeRect.X + innerPad, fillY, innerW, fillH);

                // Corpo do eletrólito
                GUI.DrawRectangle(sb, fillRect, stateCol * 0.78f, isFilled: true);

                // Faixa especular vertical à esquerda
                int sheenW = Math.Max(1, innerW / 5);
                GUI.DrawRectangle(
                    sb,
                    new Rectangle(fillRect.X + 1, fillRect.Y, sheenW, fillRect.Height),
                    Color.White * 0.22f,
                    isFilled: true);

                // Linha luminosa de menisco no topo do nível
                GUI.DrawLine(
                    sb,
                    new Vector2(fillRect.X, fillRect.Y),
                    new Vector2(fillRect.Right, fillRect.Y),
                    Color.Lerp(stateCol, Color.White, 0.65f),
                    1);
            }

            // Divisões internas das placas da bateria
            const int plateDivs = 4;
            Color plateCol = new Color(10, 15, 20, 145);
            for (int p = 1; p < plateDivs; p++)
            {
                int py = gaugeRect.Y + innerPad + (innerH * p) / plateDivs;
                GUI.DrawLine(sb, new Vector2(gaugeRect.X + 2, py), new Vector2(gaugeRect.Right - 2, py), plateCol, 1);
            }

            // Botão [-] de descarga shunt (bottom)
            bool bleeding = _heldCellIndex == index && _heldDirection < 0;
            DrawCellActionButton(
                sb,
                bleedBtn,
                "-",
                bleeding,
                MinigameRenderHelpers.AmberAlert,
                mousePos);

            // Indicador térmico do resistor shunt abaixo do botão [-]
            if (_shuntThermal[index] > 0.02f)
            {
                float heat = _shuntThermal[index];
                Color heatCol = Color.Lerp(MinigameRenderHelpers.AmberAlert, MinigameRenderHelpers.CriticalRed, heat) * (0.45f + 0.55f * heat);
                var heatBar = new Rectangle(bleedBtn.X + 2, bleedBtn.Bottom + 1, Math.Max(4, bleedBtn.Width - 4), Math.Max(1, Si(2)));
                GUI.DrawRectangle(sb, heatBar, heatCol, isFilled: true);
            }
        }

        private void DrawNominalTargetBandOverlay(SpriteBatch sb, bool allBalanced)
        {
            float minTargetNorm = Math.Clamp((NominalVoltage - _toleranceVolts - MinVoltage) / (MaxVoltage - MinVoltage), 0f, 1f);
            float maxTargetNorm = Math.Clamp((NominalVoltage + _toleranceVolts - MinVoltage) / (MaxVoltage - MinVoltage), 0f, 1f);

            Color bandCol = MinigameRenderHelpers.NominalGreen;
            float pulse = allBalanced ? 0.30f : (0.14f + 0.05f * MathF.Sin(_animTime * 5f));

            for (int i = 0; i < CellCount; i++)
            {
                Rectangle g = _gaugeRects[i];
                int innerPad = 2;
                int innerH = Math.Max(4, g.Height - innerPad * 2);

                int yTop = g.Bottom - innerPad - (int)MathF.Round(innerH * maxTargetNorm);
                int yBot = g.Bottom - innerPad - (int)MathF.Round(innerH * minTargetNorm);
                int bandH = Math.Max(3, yBot - yTop);

                var bandRect = new Rectangle(g.X + 1, yTop, Math.Max(4, g.Width - 2), bandH);
                GUI.DrawRectangle(sb, bandRect, bandCol * pulse, isFilled: true);

                // Marcadores laterais externos da janela nominal
                GUI.DrawLine(sb, new Vector2(g.X - S(3f), yTop), new Vector2(g.Right + S(3f), yTop), bandCol * 0.85f, 1);
                GUI.DrawLine(sb, new Vector2(g.X - S(3f), yBot), new Vector2(g.Right + S(3f), yBot), bandCol * 0.85f, 1);
            }
        }

        private void DrawCellActionButton(
            SpriteBatch sb,
            Rectangle rect,
            string symbol,
            bool isActive,
            Color accentColor,
            Vector2 mousePos)
        {
            bool hovered = rect.Contains(mousePos);
            Color fill = isActive
                ? accentColor * 0.42f
                : (hovered ? new Color(32, 48, 58, 255) : MinigameRenderHelpers.ChassisHeader);
            Color border = isActive
                ? accentColor
                : (hovered ? MinigameRenderHelpers.BorderHighlight : MinigameRenderHelpers.BorderSteel);
            Color textCol = (isActive || hovered) ? Color.White : MinigameRenderHelpers.TextPrimary;

            MinigameRenderHelpers.DrawPanelBox(sb, rect, fill, border, 1);
            MinigameRenderHelpers.DrawCenteredText(sb, symbol, rect.Center.ToVector2(), textCol, 0.64f * Scale);
        }

        private Color GetCellStateColor(int cellIndex)
        {
            float v = _cellVoltages[cellIndex];
            float diff = v - NominalVoltage;

            if (MathF.Abs(diff) <= _toleranceVolts)
            {
                return MinigameRenderHelpers.NominalGreen;
            }

            if (diff > _toleranceVolts)
            {
                return diff > _toleranceVolts * 3.2f
                    ? MinigameRenderHelpers.CriticalRed
                    : MinigameRenderHelpers.AmberAlert;
            }

            return MinigameRenderHelpers.CyanTelemetry;
        }

        private void DrawChassisCornerBolts(SpriteBatch sb, Rectangle boxRect)
        {
            if (_circleTex == null)
            {
                return;
            }

            int inset = Si(5);
            float r = S(2.0f);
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
                DrawFilledCircle(sb, _circleTex, corners[i], r + 0.5f, boltOuter);
                DrawFilledCircle(sb, _circleTex, corners[i], r, boltInner);
            }
        }

        private void SpawnSparks(Vector2 origin, Color baseColor, int count)
        {
            int spawned = 0;
            for (int i = 0; i < MaxSparks && spawned < count; i++)
            {
                if (_sparks[i].Life <= 0f)
                {
                    double angle = Rng.NextDouble() * Math.PI; // para baixo a partir do shunt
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
                DrawFilledCircle(sb, _circleTex, _sparks[i].Position, S(1.7f) * alpha + 0.6f, _sparks[i].Color * alpha);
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
            out Rectangle balanceBar,
            out Rectangle confirmBtn)
        {
            int padX = Si(8);
            int topOffset = Si(30);
            int bottomReserve = Si(42);

            housingRect = new Rectangle(
                canvas.X + padX,
                canvas.Y + topOffset,
                canvas.Width - padX * 2,
                Math.Max(Si(64), canvas.Height - topOffset - bottomReserve));

            int innerPadX = Si(10);
            int colGap = Si(6);
            int usableW = Math.Max(Si(80), housingRect.Width - innerPadX * 2 - colGap * (CellCount - 1));
            int colW = Math.Max(Si(24), usableW / CellCount);

            int colTop = housingRect.Y + Si(10);
            int colBottom = housingRect.Bottom - Si(10);
            int colH = Math.Max(Si(48), colBottom - colTop);

            int labelH = Si(12);
            int btnH = Math.Max(Si(12), Si(14));
            int btnPadX = Si(4);
            int gaugeW = Math.Max(Si(16), Math.Min(Si(34), colW - Si(12)));

            for (int i = 0; i < CellCount; i++)
            {
                int cx = housingRect.X + innerPadX + i * (colW + colGap);
                int w = (i == CellCount - 1) ? Math.Max(colW, housingRect.Right - innerPadX - cx) : colW;

                var colRect = new Rectangle(cx, colTop, w, colH);
                _cellColRects[i] = colRect;

                var chargeRect = new Rectangle(colRect.X + btnPadX, colRect.Y + labelH, Math.Max(12, colRect.Width - btnPadX * 2), btnH);
                var bleedRect = new Rectangle(colRect.X + btnPadX, colRect.Bottom - btnH - Si(3), Math.Max(12, colRect.Width - btnPadX * 2), btnH);

                int gaugeTop = chargeRect.Bottom + Si(5);
                int gaugeBottom = bleedRect.Top - Si(3);
                int gaugeH = Math.Max(Si(18), gaugeBottom - gaugeTop);

                _chargeBtnRects[i] = chargeRect;
                _bleedBtnRects[i] = bleedRect;
                _gaugeRects[i] = new Rectangle(colRect.Center.X - gaugeW / 2, gaugeTop, gaugeW, gaugeH);
            }

            balanceBar = new Rectangle(canvas.X + padX, housingRect.Bottom + Si(4), canvas.Width - padX * 2, Si(11));
            confirmBtn = new Rectangle(canvas.X + padX, canvas.Bottom - Si(23), canvas.Width - padX * 2, Si(19));
        }
    }
}
#endif