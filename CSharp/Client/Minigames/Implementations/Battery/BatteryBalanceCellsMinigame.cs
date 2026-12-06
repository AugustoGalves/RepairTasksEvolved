#if CLIENT
using System;
using System.Linq;
using Barotrauma;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using RepairTasksEvolved.Client.UI;

namespace RepairTasksEvolved.Client.Minigames.Implementations.Battery
{
    public sealed class BatteryBalanceCellsMinigame : RepairMinigameBase
    {
        private const int CellCount = 4;
        private const float TargetChargePct = 50f;
        private const float ChargeRatePerSecond = 30f;
        private const float ScrollStepPct = 3.5f;

        private readonly float[] _cellChargePct = new float[CellCount];
        private readonly Rectangle[] _incBtnRects = new Rectangle[CellCount];
        private readonly Rectangle[] _barRects = new Rectangle[CellCount];
        private readonly Rectangle[] _decBtnRects = new Rectangle[CellCount];

        private int _activeCellIndex = -1;
        private int _activeDirection; // +1 = enchendo (+), -1 = esvaziando (-), 0 = parado

        protected override void OnInitialize()
        {
            _activeCellIndex = -1;
            _activeDirection = 0;

            float[] presets = { 16f, 84f, 24f, 78f };
            int[] order = Enumerable.Range(0, CellCount).OrderBy(_ => Rng.Next()).ToArray();

            for (int i = 0; i < CellCount; i++)
            {
                float jitter = Rng.Next(-5, 6);
                _cellChargePct[i] = Math.Clamp(presets[order[i]] + jitter, 8f, 92f);
            }

            UpdateStatusReadout();
        }

        private float TolerancePct => MathHelper.Lerp(3.5f, 6.0f, Context.EffectiveSkillFactor);

        private bool IsCellBalanced(int index)
        {
            return MathF.Abs(_cellChargePct[index] - TargetChargePct) <= TolerancePct;
        }

        private bool AreAllCellsBalanced()
        {
            for (int i = 0; i < CellCount; i++)
            {
                if (!IsCellBalanced(i)) return false;
            }
            return true;
        }

        public override void Update(float deltaTime, Rectangle canvasRect, Vector2 mousePos)
        {
            if (_activeCellIndex >= 0 && _activeDirection != 0)
            {
                float next = _cellChargePct[_activeCellIndex] + _activeDirection * ChargeRatePerSecond * deltaTime;
                if (next >= 100f)
                {
                    _cellChargePct[_activeCellIndex] = 100f;
                    _activeCellIndex = -1;
                    _activeDirection = 0;
                }
                else if (next <= 0f)
                {
                    _cellChargePct[_activeCellIndex] = 0f;
                    _activeCellIndex = -1;
                    _activeDirection = 0;
                }
                else
                {
                    _cellChargePct[_activeCellIndex] = next;
                }
            }

            UpdateStatusReadout();
        }

        public override void OnMouseDown(MinigameMouseButton button, Vector2 mousePos, Rectangle canvasRect)
        {
            if (button != MinigameMouseButton.Left) return;

            UpdateLayout(canvasRect, out Rectangle confirmBtn);

            for (int i = 0; i < CellCount; i++)
            {
                if (_incBtnRects[i].Contains(mousePos))
                {
                    if (_activeCellIndex == i && _activeDirection == 1)
                    {
                        _activeCellIndex = -1;
                        _activeDirection = 0;
                    }
                    else if (_cellChargePct[i] < 100f)
                    {
                        _activeCellIndex = i;
                        _activeDirection = 1;
                    }
                    else
                    {
                        _activeCellIndex = -1;
                        _activeDirection = 0;
                    }

                    Context.Audio.PlayDialTick();
                    return;
                }

                if (_decBtnRects[i].Contains(mousePos))
                {
                    if (_activeCellIndex == i && _activeDirection == -1)
                    {
                        _activeCellIndex = -1;
                        _activeDirection = 0;
                    }
                    else if (_cellChargePct[i] > 0f)
                    {
                        _activeCellIndex = i;
                        _activeDirection = -1;
                    }
                    else
                    {
                        _activeCellIndex = -1;
                        _activeDirection = 0;
                    }

                    Context.Audio.PlayDialTick();
                    return;
                }
            }

            if (confirmBtn.Contains(mousePos))
            {
                _activeCellIndex = -1;
                _activeDirection = 0;
                OnConfirmShortcut();
            }
        }

        public override void OnMouseScroll(int scrollDelta, Vector2 mousePos, Rectangle canvasRect)
        {
            UpdateLayout(canvasRect, out _);
            int dir = scrollDelta > 0 ? 1 : -1;

            for (int i = 0; i < CellCount; i++)
            {
                Rectangle columnHit = Rectangle.Union(_incBtnRects[i], _decBtnRects[i]);
                columnHit.Inflate(Si(6), 0);

                if (columnHit.Contains(mousePos))
                {
                    if (_activeCellIndex == i)
                    {
                        _activeCellIndex = -1;
                        _activeDirection = 0;
                    }

                    _cellChargePct[i] = Math.Clamp(_cellChargePct[i] + dir * ScrollStepPct, 0f, 100f);
                    Context.Audio.PlayDialTick();
                    return;
                }
            }
        }

        protected override void OnConfirmShortcut()
        {
            if (AreAllCellsBalanced())
                CompleteSuccess();
            else
                CompleteFailure();
        }

        private void UpdateStatusReadout()
        {
            int balanced = 0;
            for (int i = 0; i < CellCount; i++)
            {
                if (IsCellBalanced(i)) balanced++;
            }
            StatusReadout = Tf("rte.ui.bat_bal.status", "CELLS BALANCED: {0}/{1}", balanced, CellCount);
        }

        public override void Draw(SpriteBatch sb, Rectangle canvasRect, Vector2 mousePos)
        {
            UpdateLayout(canvasRect, out Rectangle confirmBtn);

            float tol = TolerancePct;
            float minTarget = (TargetChargePct - tol) / 100f;
            float maxTarget = (TargetChargePct + tol) / 100f;

            for (int i = 0; i < CellCount; i++)
            {
                bool ok = IsCellBalanced(i);
                Color barCol = ok ? MinigameRenderHelpers.NominalGreen : MinigameRenderHelpers.CyanTelemetry;

                // Botão "+" no topo da barra (clique para iniciar/parar enchimento)
                bool incActive = _activeCellIndex == i && _activeDirection > 0;
                MinigameRenderHelpers.DrawActionButton(sb, _incBtnRects[i], "+", mousePos, MinigameRenderHelpers.NominalGreen);
                if (incActive)
                {
                    MinigameRenderHelpers.DrawPanelBox(
                        sb,
                        _incBtnRects[i],
                        MinigameRenderHelpers.NominalGreen * 0.28f,
                        MinigameRenderHelpers.NominalGreen,
                        2);
                }

                // Barra vertical da célula
                MinigameRenderHelpers.DrawLinearGauge(
                    sb,
                    _barRects[i],
                    _cellChargePct[i] / 100f,
                    minTarget,
                    maxTarget,
                    barCol,
                    vertical: true);

                // Marcador azul da faixa-alvo por cima da barra (visível mesmo quando a barra fica verde)
                Rectangle barRect = _barRects[i];
                int bandTop = barRect.Bottom - (int)(barRect.Height * maxTarget);
                int bandHeight = Math.Max(2, (int)(barRect.Height * (maxTarget - minTarget)));
                var targetBandRect = new Rectangle(barRect.X + 1, bandTop, Math.Max(2, barRect.Width - 2), bandHeight);
                GUI.DrawRectangle(sb, targetBandRect, MinigameRenderHelpers.CyanTelemetry, isFilled: false);

                int targetCenterY = barRect.Bottom - (int)MathF.Round(barRect.Height * (TargetChargePct / 100f));
                GUI.DrawLine(
                    sb,
                    new Vector2(barRect.X + 1, targetCenterY),
                    new Vector2(barRect.Right - 1, targetCenterY),
                    MinigameRenderHelpers.CyanTelemetry,
                    1);

                // Leitura percentual centralizada na barra
                MinigameRenderHelpers.DrawCenteredText(
                    sb,
                    $"{_cellChargePct[i]:0}%",
                    barRect.Center.ToVector2(),
                    MinigameRenderHelpers.TextPrimary,
                    0.56f * Scale);

                // Botão "-" na parte de baixo da barra (clique para iniciar/parar esvaziamento)
                bool decActive = _activeCellIndex == i && _activeDirection < 0;
                MinigameRenderHelpers.DrawActionButton(sb, _decBtnRects[i], "-", mousePos, MinigameRenderHelpers.AmberAlert);
                if (decActive)
                {
                    MinigameRenderHelpers.DrawPanelBox(
                        sb,
                        _decBtnRects[i],
                        MinigameRenderHelpers.AmberAlert * 0.28f,
                        MinigameRenderHelpers.AmberAlert,
                        2);
                }
            }

            // Meta central com porcentagem em azul no topo, por cima das barras verdes
            MinigameRenderHelpers.DrawCenteredText(
                sb,
                Tf("rte.ui.bat_bal.target", "TARGET BAND: {0:0}% (±{1:0}%)", TargetChargePct, tol),
                new Vector2(canvasRect.Center.X, canvasRect.Y + S(10)),
                MinigameRenderHelpers.CyanTelemetry,
                0.64f * Scale);

            bool allReady = AreAllCellsBalanced();
            MinigameRenderHelpers.DrawActionButton(
                sb,
                confirmBtn,
                allReady ? T("rte.ui.bat_bal.ok", "EQUALIZE CELLS [OK]") : T("rte.ui.bat_bal.wait", "EQUALIZE CELLS"),
                mousePos,
                allReady ? MinigameRenderHelpers.NominalGreen : MinigameRenderHelpers.AmberAlert);
        }

        private void UpdateLayout(Rectangle canvas, out Rectangle confirmBtn)
        {
            int btnW = Si(26);
            int btnH = Si(17);
            int barW = Si(18);
            int gap = Si(2);

            int colTop = canvas.Y + Si(21);
            int colBottom = canvas.Bottom - Si(25);
            int barTop = colTop + btnH + gap;
            int barBottom = colBottom - btnH - gap;
            int barH = Math.Max(Si(36), barBottom - barTop);

            float colSpan = canvas.Width / (float)CellCount;
            for (int i = 0; i < CellCount; i++)
            {
                int cx = (int)MathF.Round(canvas.X + colSpan * (i + 0.5f));
                _incBtnRects[i] = new Rectangle(cx - btnW / 2, colTop, btnW, btnH);
                _barRects[i] = new Rectangle(cx - barW / 2, barTop, barW, barH);
                _decBtnRects[i] = new Rectangle(cx - btnW / 2, barTop + barH + gap, btnW, btnH);
            }

            confirmBtn = new Rectangle(canvas.X + Si(12), canvas.Bottom - Si(22), canvas.Width - Si(24), Si(19));
        }
    }
}
#endif