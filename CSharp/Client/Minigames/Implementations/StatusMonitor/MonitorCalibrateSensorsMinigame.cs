#if CLIENT
using System;
using Barotrauma;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using RepairTasksEvolved.Client.UI;

namespace RepairTasksEvolved.Client.Minigames.Implementations.StatusMonitor
{
    public sealed class MonitorCalibrateSensorsMinigame : RepairMinigameBase
    {
        private const int TotalStages = 3;
        private const int ParamCount = 3;
        private const int AmpSteps = 5;
        private const int FreqSteps = 5;
        private const int PhaseSteps = 6;

        private static readonly float[] AmpValues = { 0.28f, 0.44f, 0.60f, 0.76f, 0.90f };
        private static readonly string[] AmpLabels = { "30%", "45%", "60%", "75%", "90%" };

        private static readonly float[] FreqValues = { 1.0f, 1.5f, 2.0f, 2.5f, 3.0f };
        private static readonly string[] FreqLabels = { "1.0Hz", "1.5Hz", "2.0Hz", "2.5Hz", "3.0Hz" };

        private static readonly string[] PhaseLabels = { "0°", "60°", "120°", "180°", "240°", "300°" };

        private static Texture2D? _pixelTex;
        private static Texture2D? _circleTex;

        private readonly Rectangle[] _minusBtnRects = new Rectangle[ParamCount];
        private readonly Rectangle[] _plusBtnRects = new Rectangle[ParamCount];
        private readonly Rectangle[] _sliderTrackRects = new Rectangle[ParamCount];

        private int _completedStages;
        private int _targetAmpIdx;
        private int _targetFreqIdx;
        private int _targetPhaseIdx;

        private int _playerAmpIdx;
        private int _playerFreqIdx;
        private int _playerPhaseIdx;

        private int _draggingSlider = -1;
        private float _waveTime;
        private float _animTime;
        private float _stageFlashTimer;

        protected override void OnInitialize()
        {
            EnsureRenderTextures();

            _completedStages = 0;
            _waveTime = 0f;
            _animTime = 0f;
            _stageFlashTimer = 0f;

            GenerateStageWaveform(avoidPreviousTarget: false);
            UpdateStatusReadout();
        }

        private void GenerateStageWaveform(bool avoidPreviousTarget)
        {
            int prevAmp = _targetAmpIdx;
            int prevFreq = _targetFreqIdx;
            int prevPhase = _targetPhaseIdx;

            for (int attempt = 0; attempt < 12; attempt++)
            {
                _targetAmpIdx = Rng.Next(0, AmpSteps);
                _targetFreqIdx = Rng.Next(0, FreqSteps);
                _targetPhaseIdx = Rng.Next(0, PhaseSteps);

                if (!avoidPreviousTarget ||
                    _targetAmpIdx != prevAmp ||
                    _targetFreqIdx != prevFreq ||
                    _targetPhaseIdx != prevPhase)
                {
                    break;
                }
            }

            _playerAmpIdx = Rng.Next(0, AmpSteps);
            _playerFreqIdx = Rng.Next(0, FreqSteps);
            _playerPhaseIdx = Rng.Next(0, PhaseSteps);

            // Garante que o estágio nunca comece já alinhado
            if (_playerAmpIdx == _targetAmpIdx)
            {
                _playerAmpIdx = (_targetAmpIdx + 1 + Rng.Next(0, AmpSteps - 1)) % AmpSteps;
            }
            if (_playerFreqIdx == _targetFreqIdx)
            {
                _playerFreqIdx = (_targetFreqIdx + 1 + Rng.Next(0, FreqSteps - 1)) % FreqSteps;
            }
            if (_playerPhaseIdx == _targetPhaseIdx)
            {
                _playerPhaseIdx = (_targetPhaseIdx + 1 + Rng.Next(0, PhaseSteps - 1)) % PhaseSteps;
            }

            _draggingSlider = -1;
        }

        private void UpdateStatusReadout()
        {
            int currentChannel = Math.Min(TotalStages, _completedStages + 1);
            bool synced = IsWaveAligned();

            StatusReadout = synced
                ? $"{T("rte.ui.mon_cal.status_sync", "SENSOR: PHASE LOCKED")} ({currentChannel}/{TotalStages})"
                : $"{T("rte.ui.mon_cal.status_desync", "SENSOR: OUT OF PHASE")} ({currentChannel}/{TotalStages})";
        }

        public override void Update(float deltaTime, Rectangle canvasRect, Vector2 mousePos)
        {
            _animTime += deltaTime;
            _waveTime += deltaTime * 2.6f;

            if (_stageFlashTimer > 0f)
            {
                _stageFlashTimer = Math.Max(0f, _stageFlashTimer - deltaTime);
            }

            if (_draggingSlider >= 0)
            {
                if (!IsPrimaryMouseDown())
                {
                    _draggingSlider = -1;
                }
                else
                {
                    GetLayout(canvasRect, out _, out _, out _);
                    ApplySliderDrag(_draggingSlider, mousePos);
                }
            }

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

            for (int i = 0; i < ParamCount; i++)
            {
                if (_minusBtnRects[i].Contains(mousePos))
                {
                    StepParameter(i, -1);
                    return;
                }

                if (_plusBtnRects[i].Contains(mousePos))
                {
                    StepParameter(i, 1);
                    return;
                }

                if (_sliderTrackRects[i].Contains(mousePos))
                {
                    _draggingSlider = i;
                    ApplySliderDrag(i, mousePos);
                    return;
                }
            }
        }

        public override void OnMouseUp(MinigameMouseButton button, Vector2 mousePos, Rectangle canvasRect)
        {
            if (button == MinigameMouseButton.Left)
            {
                _draggingSlider = -1;
            }
        }

        protected override void OnConfirmShortcut()
        {
            if (!IsWaveAligned())
            {
                CompleteFailure();
                return;
            }

            _completedStages++;
            if (_completedStages >= TotalStages)
            {
                CompleteSuccess();
                return;
            }

            // Avança para o próximo sinal de calibração (3 etapas no total)
            _stageFlashTimer = 0.35f;
            Context.Audio.PlayWireSnap();
            GenerateStageWaveform(avoidPreviousTarget: true);
            UpdateStatusReadout();
        }

        private void StepParameter(int paramIndex, int delta)
        {
            int maxSteps = GetStepCount(paramIndex);
            int current = GetPlayerIndex(paramIndex);
            int next = Math.Clamp(current + delta, 0, maxSteps - 1);

            if (next != current)
            {
                SetPlayerIndex(paramIndex, next);
                Context.Audio.PlaySwitchToggle();
            }
        }

        private void ApplySliderDrag(int paramIndex, Vector2 mousePos)
        {
            Rectangle track = _sliderTrackRects[paramIndex];
            if (track.Width <= 4)
            {
                return;
            }

            int maxSteps = GetStepCount(paramIndex);
            float usableW = Math.Max(1f, track.Width - S(8f));
            float norm = Math.Clamp((mousePos.X - (track.X + S(4f))) / usableW, 0f, 1f);
            int snapped = (int)MathF.Round(norm * (maxSteps - 1));
            snapped = Math.Clamp(snapped, 0, maxSteps - 1);

            if (snapped != GetPlayerIndex(paramIndex))
            {
                SetPlayerIndex(paramIndex, snapped);
                Context.Audio.PlaySwitchToggle();
            }
        }

        private int GetStepCount(int paramIndex)
        {
            return paramIndex switch
            {
                0 => AmpSteps,
                1 => FreqSteps,
                _ => PhaseSteps
            };
        }

        private int GetPlayerIndex(int paramIndex)
        {
            return paramIndex switch
            {
                0 => _playerAmpIdx,
                1 => _playerFreqIdx,
                _ => _playerPhaseIdx
            };
        }

        private void SetPlayerIndex(int paramIndex, int value)
        {
            switch (paramIndex)
            {
                case 0:
                    _playerAmpIdx = value;
                    break;
                case 1:
                    _playerFreqIdx = value;
                    break;
                default:
                    _playerPhaseIdx = value;
                    break;
            }
        }

        private bool IsWaveAligned()
        {
            return _playerAmpIdx == _targetAmpIdx &&
                   _playerFreqIdx == _targetFreqIdx &&
                   _playerPhaseIdx == _targetPhaseIdx;
        }

        private float ComputeSyncRatio()
        {
            float ampDiff = MathF.Abs(_playerAmpIdx - _targetAmpIdx) / (float)(AmpSteps - 1);
            float freqDiff = MathF.Abs(_playerFreqIdx - _targetFreqIdx) / (float)(FreqSteps - 1);

            int rawPhaseDiff = Math.Abs(_playerPhaseIdx - _targetPhaseIdx);
            int wrappedPhaseDiff = Math.Min(rawPhaseDiff, PhaseSteps - rawPhaseDiff);
            float phaseDiff = wrappedPhaseDiff / (float)(PhaseSteps / 2);

            float avgError = (ampDiff + freqDiff + phaseDiff) / 3f;
            return Math.Clamp(1f - avgError, 0f, 1f);
        }

        public override void Draw(SpriteBatch sb, Rectangle canvasRect, Vector2 mousePos)
        {
            EnsureRenderTextures();
            GetLayout(canvasRect, out Rectangle scopeRect, out Rectangle controlsRect, out Rectangle confirmBtn);

            bool isLocked = IsWaveAligned();

            // Cabeçalho com instrução objetiva
            MinigameRenderHelpers.DrawLeftText(
                sb,
                T("rte.ui.mon_cal.header", "MATCH SENSOR WAVEFORM"),
                new Vector2(canvasRect.X + S(6), canvasRect.Y + S(5)),
                MinigameRenderHelpers.TextPrimary,
                0.65f * Scale);

            // 3 LEDs indicadores de progresso das 3 sínteses de sinal
            for (int stage = 0; stage < TotalStages; stage++)
            {
                Vector2 stageLedPos = new Vector2(canvasRect.Right - S(86 - stage * 8), canvasRect.Y + S(11));
                bool done = stage < _completedStages;
                bool current = stage == _completedStages;

                Color pipCol = done
                    ? MinigameRenderHelpers.NominalGreen
                    : (current
                        ? (isLocked ? MinigameRenderHelpers.NominalGreen : MinigameRenderHelpers.CyanTelemetry)
                        : new Color(46, 56, 64, 255));

                MinigameRenderHelpers.DrawStatusLed(sb, stageLedPos, S(2.2f), pipCol, done || current);
            }

            // LED e rótulo de sincronismo do canal atual
            Vector2 ledPos = new Vector2(canvasRect.Right - S(58), canvasRect.Y + S(11));
            MinigameRenderHelpers.DrawStatusLed(
                sb,
                ledPos,
                S(2.6f),
                isLocked ? MinigameRenderHelpers.NominalGreen : MinigameRenderHelpers.AmberAlert,
                true);

            MinigameRenderHelpers.DrawLeftText(
                sb,
                isLocked ? T("rte.ui.mon_cal.locked", "LOCKED") : T("rte.ui.mon_cal.tuning", "TUNING"),
                new Vector2(canvasRect.Right - S(51), canvasRect.Y + S(5)),
                isLocked ? MinigameRenderHelpers.NominalGreen : MinigameRenderHelpers.AmberAlert,
                0.62f * Scale);

            // Display osciloscópio mostrando a onda alvo e a onda montada pelo jogador em movimento
            DrawDualWaveOscilloscope(sb, scopeRect, isLocked);

            // Painel de ajuste de Amplitude, Frequência e Fase
            MinigameRenderHelpers.DrawPanelBox(sb, controlsRect, MinigameRenderHelpers.RecessBg, MinigameRenderHelpers.BorderSteel, 1);

            string[] paramNames =
            {
                T("rte.ui.mon_cal.amp", "AMP"),
                T("rte.ui.mon_cal.freq", "FREQ"),
                T("rte.ui.mon_cal.phase", "PHASE")
            };

            string[] paramReadouts =
            {
                AmpLabels[_playerAmpIdx],
                FreqLabels[_playerFreqIdx],
                PhaseLabels[_playerPhaseIdx]
            };

            for (int i = 0; i < ParamCount; i++)
            {
                DrawParameterRow(sb, i, paramNames[i], paramReadouts[i], mousePos);
            }

            // Botão de confirmação
            MinigameRenderHelpers.DrawActionButton(
                sb,
                confirmBtn,
                T("rte.ui.mon_cal.confirm", "CONFIRM"),
                mousePos,
                isLocked ? MinigameRenderHelpers.NominalGreen : MinigameRenderHelpers.CyanTelemetry);
        }

        private void DrawDualWaveOscilloscope(SpriteBatch sb, Rectangle outerRect, bool isLocked)
        {
            // Moldura externa metálica com destaque breve ao travar um estágio
            Color outerBorder = _stageFlashTimer > 0f
                ? MinigameRenderHelpers.NominalGreen
                : MinigameRenderHelpers.BorderSteel;
            MinigameRenderHelpers.DrawPanelBox(sb, outerRect, new Color(18, 24, 28, 255), outerBorder, 1);

            // Tela interna de fósforo CRT
            var screen = new Rectangle(
                outerRect.X + 2,
                outerRect.Y + 2,
                Math.Max(8, outerRect.Width - 4),
                Math.Max(8, outerRect.Height - 4));
            GUI.DrawRectangle(sb, screen, new Color(5, 13, 16, 255), isFilled: true);

            if (_stageFlashTimer > 0f)
            {
                float flashAlpha = Math.Clamp(_stageFlashTimer / 0.35f, 0f, 1f) * 0.16f;
                GUI.DrawRectangle(sb, screen, MinigameRenderHelpers.NominalGreen * flashAlpha, isFilled: true);
            }

            // Scanlines horizontais sutis
            Color scanlineCol = new Color(10, 24, 28, 115);
            for (int y = screen.Y + 2; y < screen.Bottom - 1; y += 3)
            {
                GUI.DrawLine(sb, new Vector2(screen.X + 1, y), new Vector2(screen.Right - 1, y), scanlineCol, 1);
            }

            // Retículo calibrado (8 divisões horizontais x 4 divisões verticais)
            Color gridCol = new Color(18, 46, 52, 130);
            Color axisCol = new Color(28, 68, 76, 185);
            const int hDivs = 8;
            const int vDivs = 4;

            for (int i = 1; i < hDivs; i++)
            {
                int gx = screen.X + (screen.Width * i) / hDivs;
                bool isCenter = i == hDivs / 2;
                GUI.DrawLine(sb, new Vector2(gx, screen.Y + 1), new Vector2(gx, screen.Bottom - 1), isCenter ? axisCol : gridCol, 1);
            }

            for (int j = 1; j < vDivs; j++)
            {
                int gy = screen.Y + (screen.Height * j) / vDivs;
                bool isCenter = j == vDivs / 2;
                GUI.DrawLine(sb, new Vector2(screen.X + 1, gy), new Vector2(screen.Right - 1, gy), isCenter ? axisCol : gridCol, 1);
            }

            int midX = screen.Center.X;
            int midY = screen.Center.Y;

            // Subdivisões nos eixos centrais
            for (int t = 1; t < hDivs * 4; t++)
            {
                int tx = screen.X + (screen.Width * t) / (hDivs * 4);
                GUI.DrawLine(sb, new Vector2(tx, midY - 1), new Vector2(tx, midY + 2), axisCol, 1);
            }
            for (int t = 1; t < vDivs * 4; t++)
            {
                int ty = screen.Y + (screen.Height * t) / (vDivs * 4);
                GUI.DrawLine(sb, new Vector2(midX - 1, ty), new Vector2(midX + 2, ty), axisCol, 1);
            }

            // Legenda no topo do visor: Canal (1/3..3/3), TGT (onda alvo) e CAL (onda montada)
            int currentChannel = Math.Min(TotalStages, _completedStages + 1);
            MinigameRenderHelpers.DrawLeftText(
                sb,
                $"CH {currentChannel}/{TotalStages}",
                new Vector2(screen.X + S(4), screen.Y + S(1)),
                new Color(120, 175, 185, 225),
                0.48f * Scale);

            MinigameRenderHelpers.DrawLeftText(
                sb,
                "TGT",
                new Vector2(screen.X + S(36), screen.Y + S(1)),
                MinigameRenderHelpers.AmberAlert * 0.90f,
                0.48f * Scale);

            MinigameRenderHelpers.DrawLeftText(
                sb,
                "CAL",
                new Vector2(screen.X + S(56), screen.Y + S(1)),
                isLocked ? MinigameRenderHelpers.NominalGreen : MinigameRenderHelpers.CyanTelemetry,
                0.48f * Scale);

            int syncPct = (int)MathF.Round(ComputeSyncRatio() * 100f);
            string syncLabel = isLocked ? "SYNC: LOCK" : $"SYNC: {syncPct}%";
            MinigameRenderHelpers.DrawLeftText(
                sb,
                syncLabel,
                new Vector2(screen.Right - S(46), screen.Y + S(1)),
                isLocked ? MinigameRenderHelpers.NominalGreen : new Color(90, 145, 155, 220),
                0.48f * Scale);

            // Parâmetros das duas ondas em movimento
            float targetAmp = AmpValues[_targetAmpIdx];
            float targetFreq = FreqValues[_targetFreqIdx];
            float targetPhase = _targetPhaseIdx * (MathHelper.TwoPi / PhaseSteps);

            float playerAmp = AmpValues[_playerAmpIdx];
            float playerFreq = FreqValues[_playerFreqIdx];
            float playerPhase = _playerPhaseIdx * (MathHelper.TwoPi / PhaseSteps);

            // Ruído sutil na leitura ao vivo se o submarino estiver sob forte instabilidade
            float jitterAmp = 0f;
            if (Context.SubmarineInstability > 0.35f)
            {
                jitterAmp = (Context.SubmarineInstability - 0.35f) * (1f - 0.65f * Context.EffectiveSkillFactor) * S(1.6f);
            }

            const int steps = 180;
            Span<Vector2> targetPoints = stackalloc Vector2[steps + 1];
            Span<Vector2> playerPoints = stackalloc Vector2[steps + 1];

            float leftPad = S(4f);
            float usableW = Math.Max(8f, screen.Width - leftPad * 2f);
            float maxHalfH = (screen.Height * 0.5f) - S(5f);

            for (int i = 0; i <= steps; i++)
            {
                float u = i / (float)steps;
                float x = screen.X + leftPad + u * usableW;

                // Ambas as ondas se deslocam continuamente da esquerda para a direita
                float tSample = -MathF.Sin((u * targetFreq * MathHelper.TwoPi) - _waveTime + targetPhase);
                float targetY = Math.Clamp(midY + tSample * targetAmp * maxHalfH, screen.Y + 2f, screen.Bottom - 2f);
                targetPoints[i] = new Vector2(x, targetY);

                float pSample = -MathF.Sin((u * playerFreq * MathHelper.TwoPi) - _waveTime + playerPhase);
                float noise = jitterAmp > 0f
                    ? MathF.Sin(u * 85f + _animTime * 28f) * jitterAmp
                    : 0f;
                float playerY = Math.Clamp(midY + pSample * playerAmp * maxHalfH + noise, screen.Y + 2f, screen.Bottom - 2f);
                playerPoints[i] = new Vector2(x, playerY);
            }

            // 1. Renderiza a Onda Alvo (Âmbar contínuo com halo suave)
            Color targetColor = MinigameRenderHelpers.AmberAlert;
            DrawOscilloscopeTracePass(sb, targetPoints, Math.Max(3.2f, S(3.5f)), targetColor * 0.22f);
            DrawOscilloscopeTracePass(sb, targetPoints, Math.Max(1.4f, S(1.5f)), targetColor * 0.90f);

            // Pontos de referência periódicos ao longo da onda alvo
            if (_circleTex != null)
            {
                for (int idx = 12; idx < steps; idx += 24)
                {
                    DrawFilledCircle(sb, _circleTex, targetPoints[idx], S(1.7f), targetColor);
                }
            }

            // 2. Renderiza a Onda Montada pelo Jogador por cima (Ciano -> Verde Nominal ao coincidir)
            Color playerColor = isLocked ? MinigameRenderHelpers.NominalGreen : MinigameRenderHelpers.CyanTelemetry;
            Color playerOuterGlow = playerColor * 0.24f;
            Color playerInnerGlow = playerColor * 0.52f;
            Color playerHotCore = Color.Lerp(playerColor, Color.White, 0.55f);

            DrawOscilloscopeTracePass(sb, playerPoints, Math.Max(3.6f, S(4.0f)), playerOuterGlow);
            DrawOscilloscopeTracePass(sb, playerPoints, Math.Max(2.0f, S(2.2f)), playerInnerGlow);
            DrawOscilloscopeTracePass(sb, playerPoints, Math.Max(1.15f, S(1.25f)), playerHotCore);

            // Feixes luminosos nas pontas direitas das duas ondas
            if (_circleTex != null)
            {
                DrawFilledCircle(sb, _circleTex, targetPoints[steps], S(2.0f), targetColor * 0.45f);
                DrawFilledCircle(sb, _circleTex, targetPoints[steps], S(1.1f), targetColor);

                DrawFilledCircle(sb, _circleTex, playerPoints[steps], S(2.6f), playerOuterGlow);
                DrawFilledCircle(sb, _circleTex, playerPoints[steps], S(1.3f), Color.White);
            }
        }

        private void DrawParameterRow(SpriteBatch sb, int paramIndex, string label, string valueText, Vector2 mousePos)
        {
            Rectangle minusBtn = _minusBtnRects[paramIndex];
            Rectangle track = _sliderTrackRects[paramIndex];
            Rectangle plusBtn = _plusBtnRects[paramIndex];

            int maxSteps = GetStepCount(paramIndex);
            int currentIdx = GetPlayerIndex(paramIndex);
            float ratio = maxSteps > 1 ? currentIdx / (float)(maxSteps - 1) : 0f;

            // Etiqueta do parâmetro à esquerda
            MinigameRenderHelpers.DrawLeftText(
                sb,
                label,
                new Vector2(minusBtn.X - S(38), minusBtn.Y + S(2)),
                MinigameRenderHelpers.TextPrimary,
                0.60f * Scale);

            // Botão [-]
            DrawStepperButton(sb, minusBtn, "-", currentIdx > 0, mousePos);

            // Trilho recuado do slider
            bool trackActive = _draggingSlider == paramIndex || track.Contains(mousePos);
            Color trackBorder = trackActive ? MinigameRenderHelpers.BorderHighlight : MinigameRenderHelpers.BorderSteel;
            MinigameRenderHelpers.DrawPanelBox(sb, track, new Color(10, 15, 20, 255), trackBorder, 1);

            // Preenchimento ativo até a posição atual
            int innerPad = 2;
            int innerW = Math.Max(2, track.Width - innerPad * 2);
            int innerH = Math.Max(2, track.Height - innerPad * 2);
            int fillW = (int)MathF.Round(innerW * ratio);
            if (fillW > 0)
            {
                GUI.DrawRectangle(
                    sb,
                    new Rectangle(track.X + innerPad, track.Y + innerPad, fillW, innerH),
                    MinigameRenderHelpers.CyanTelemetry * 0.35f,
                    isFilled: true);
            }

            // Marcações verticais dos degraus discretos
            for (int step = 0; step < maxSteps; step++)
            {
                float stepNorm = maxSteps > 1 ? step / (float)(maxSteps - 1) : 0f;
                int notchX = track.X + innerPad + (int)MathF.Round(innerW * stepNorm);
                Color notchCol = step == currentIdx
                    ? MinigameRenderHelpers.CyanTelemetry
                    : new Color(56, 70, 80, 190);
                GUI.DrawLine(sb, new Vector2(notchX, track.Y + 2), new Vector2(notchX, track.Bottom - 2), notchCol, 1);
            }

            // Cursor metálico deslizante na posição atual
            int thumbW = Math.Max(Si(6), Si(7));
            int thumbCenterX = track.X + innerPad + (int)MathF.Round(innerW * ratio);
            var thumbRect = new Rectangle(
                Math.Clamp(thumbCenterX - thumbW / 2, track.X + 1, track.Right - thumbW - 1),
                track.Y + 1,
                thumbW,
                Math.Max(4, track.Height - 2));

            MinigameRenderHelpers.DrawPanelBox(
                sb,
                thumbRect,
                trackActive ? new Color(44, 112, 136, 255) : new Color(32, 76, 94, 255),
                MinigameRenderHelpers.CyanTelemetry,
                1);

            // Botão [+]
            DrawStepperButton(sb, plusBtn, "+", currentIdx < maxSteps - 1, mousePos);

            // Leitura numérica à direita
            MinigameRenderHelpers.DrawLeftText(
                sb,
                valueText,
                new Vector2(plusBtn.Right + S(5), plusBtn.Y + S(2)),
                MinigameRenderHelpers.CyanTelemetry,
                0.58f * Scale);
        }

        private void DrawStepperButton(SpriteBatch sb, Rectangle rect, string symbol, bool enabled, Vector2 mousePos)
        {
            bool hovered = enabled && rect.Contains(mousePos);
            Color fill = !enabled
                ? new Color(16, 20, 24, 220)
                : (hovered ? new Color(34, 66, 80, 255) : MinigameRenderHelpers.ChassisHeader);
            Color border = !enabled
                ? new Color(40, 48, 56, 200)
                : (hovered ? MinigameRenderHelpers.CyanTelemetry : MinigameRenderHelpers.BorderSteel);
            Color textCol = !enabled
                ? MinigameRenderHelpers.TextMuted * 0.6f
                : (hovered ? Color.White : MinigameRenderHelpers.TextPrimary);

            MinigameRenderHelpers.DrawPanelBox(sb, rect, fill, border, 1);
            MinigameRenderHelpers.DrawCenteredText(sb, symbol, rect.Center.ToVector2(), textCol, 0.66f * Scale);
        }

        private static void DrawOscilloscopeTracePass(
            SpriteBatch sb,
            ReadOnlySpan<Vector2> points,
            float thickness,
            Color color)
        {
            if (points.Length < 2)
            {
                return;
            }

            Texture2D? pixel = _pixelTex;
            Texture2D? circle = _circleTex;
            if (pixel == null)
            {
                int intThick = Math.Max(1, (int)MathF.Round(thickness));
                for (int i = 1; i < points.Length; i++)
                {
                    GUI.DrawLine(sb, points[i - 1], points[i], color, intThick);
                }
                return;
            }

            Vector2 origin = new Vector2(0f, 0.5f);
            float radius = thickness * 0.5f;

            if (circle != null)
            {
                DrawFilledCircle(sb, circle, points[0], radius, color);
            }

            for (int i = 1; i < points.Length; i++)
            {
                Vector2 a = points[i - 1];
                Vector2 b = points[i];
                Vector2 delta = b - a;
                float len = delta.Length();

                if (len > 0.01f)
                {
                    float angle = MathF.Atan2(delta.Y, delta.X);
                    sb.Draw(pixel, a, null, color, angle, origin, new Vector2(len + 0.65f, thickness), SpriteEffects.None, 0f);
                }

                if (circle != null)
                {
                    DrawFilledCircle(sb, circle, b, radius, color);
                }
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
            out Rectangle scopeRect,
            out Rectangle controlsRect,
            out Rectangle confirmBtn)
        {
            int scopeH = Math.Max(Si(52), (int)(canvas.Height * 0.31f));
            scopeRect = new Rectangle(canvas.X + Si(6), canvas.Y + Si(21), canvas.Width - Si(12), scopeH);

            int controlsTop = scopeRect.Bottom + Si(5);
            int controlsBottom = canvas.Bottom - Si(26);
            controlsRect = new Rectangle(
                canvas.X + Si(6),
                controlsTop,
                canvas.Width - Si(12),
                Math.Max(Si(56), controlsBottom - controlsTop));

            int innerTop = controlsRect.Y + Si(4);
            int innerBottom = controlsRect.Bottom - Si(4);
            int usableH = Math.Max(Si(48), innerBottom - innerTop);
            float rowSpan = usableH / (float)ParamCount;
            int rowH = Math.Max(Si(13), Math.Min(Si(18), (int)(rowSpan - Si(3))));

            int labelColW = Si(42);
            int valueColW = Si(38);
            int btnSize = rowH;
            int trackLeft = controlsRect.X + labelColW + btnSize + Si(4);
            int trackRight = controlsRect.Right - valueColW - btnSize - Si(4);
            int trackW = Math.Max(Si(36), trackRight - trackLeft);

            for (int i = 0; i < ParamCount; i++)
            {
                int cy = (int)MathF.Round(innerTop + rowSpan * (i + 0.5f));
                int topY = cy - rowH / 2;

                _minusBtnRects[i] = new Rectangle(controlsRect.X + labelColW, topY, btnSize, rowH);
                _sliderTrackRects[i] = new Rectangle(trackLeft, topY + Si(1), trackW, Math.Max(Si(10), rowH - Si(2)));
                _plusBtnRects[i] = new Rectangle(trackRight + Si(4), topY, btnSize, rowH);
            }

            confirmBtn = new Rectangle(canvas.X + Si(24), canvas.Bottom - Si(22), canvas.Width - Si(48), Si(19));
        }
    }
}
#endif