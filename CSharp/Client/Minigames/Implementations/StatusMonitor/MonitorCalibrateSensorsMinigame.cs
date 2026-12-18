#if CLIENT
using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using Barotrauma;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using RepairTasksEvolved.Client.UI;

namespace RepairTasksEvolved.Client.Minigames.Implementations.StatusMonitor
{
    public sealed class MonitorCalibrateSensorsMinigame : RepairMinigameBase
    {
        private const int TotalStages = 2;
        private const int ParamCount = 3;
        private const int AmpSteps = 5;
        private const int FreqSteps = 5;
        private const int PhaseSteps = 6;

        // Sliders metálicos vanilla do UIAtlasDevices.png (style.xml)
        private const string PrimarySliderStyleName = "DeviceSlider";
        private const string FallbackSliderStyleName = "DeviceSliderSeeThrough";
        private const string ScanlineStyleName = "ScanLinesSeamless";

        // Ajuste fino da espessura vertical do interior sombreado do trilho (menor = rasgo mais fino)
        private const float SlotTargetHeightFrac = 0.18f;
        private const float FallbackSlotSrcTopFrac = 0.30f;
        private const float FallbackSlotSrcBotFrac = 0.70f;
        private const float FallbackSlotDstMidFrac = 0.22f;

        private static readonly float[] AmpValues = { 0.28f, 0.44f, 0.60f, 0.76f, 0.90f };
        private static readonly string[] AmpLabels = { "30%", "45%", "60%", "75%", "90%" };

        private static readonly float[] FreqValues = { 1.0f, 1.5f, 2.0f, 2.5f, 3.0f };
        private static readonly string[] FreqLabels = { "1.0Hz", "1.5Hz", "2.0Hz", "2.5Hz", "3.0Hz" };

        private static readonly string[] PhaseLabels = { "0°", "60°", "120°", "180°", "240°", "300°" };

        private static readonly string[] FrameChildCandidates =
        {
            "GUIFrameHorizontal",
            "GUIFrame",
            "HorizontalFrame",
            "Frame",
            "Bar",
            "Track"
        };

        private static readonly string[] KnobChildCandidates =
        {
            "GUIButtonHorizontal",
            "GUIButton",
            "HorizontalButton",
            "Button",
            "Slider",
            "Handle",
            "Knob"
        };

        private readonly struct StyleSpriteInfo
        {
            public readonly Sprite? Sprite;
            public readonly Rectangle Slice;
            public readonly bool Tile;

            public bool IsValid => Sprite?.Texture != null && !Sprite.Texture.IsDisposed;

            public StyleSpriteInfo(Sprite? sprite, Rectangle slice, bool tile)
            {
                Sprite = sprite;
                Slice = slice;
                Tile = tile;
            }
        }

        private static Texture2D? _pixelTex;
        private static Texture2D? _circleTex;

        // Referências e sprites pré-resolvidos do style.xml
        private static bool _stylesResolved;
        private static bool _sliderFrameIsSeeThrough;
        private static GUIComponentStyle? _sliderFrameStyle;
        private static GUIComponentStyle? _sliderThumbStyle;

        private static StyleSpriteInfo _sliderFrameSprite;
        private static StyleSpriteInfo _sliderThumbNone;
        private static StyleSpriteInfo _sliderThumbHover;
        private static StyleSpriteInfo _scanlineSprite;

        private static float _slotSrcTopFrac = FallbackSlotSrcTopFrac;
        private static float _slotSrcBotFrac = FallbackSlotSrcBotFrac;
        private static float _slotDstMidFrac = FallbackSlotDstMidFrac;

        private readonly Rectangle[] _sliderTrackRects = new Rectangle[ParamCount];
        private readonly Rectangle[] _sliderHitRects = new Rectangle[ParamCount];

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

        private int _lastStatusChannel = -1;
        private bool _lastStatusSynced;

        protected override void OnInitialize()
        {
            EnsureRenderTextures();
            ResolveVanillaStyles();

            _completedStages = 0;
            _waveTime = 0f;
            _animTime = 0f;
            _stageFlashTimer = 0f;
            _lastStatusChannel = -1;
            _lastStatusSynced = false;

            GenerateStageWaveform(avoidPreviousTarget: false);
            UpdateStatusReadout(force: true);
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

        private void UpdateStatusReadout(bool force = false)
        {
            int currentChannel = Math.Min(TotalStages, _completedStages + 1);
            bool synced = IsWaveAligned();

            if (!force && currentChannel == _lastStatusChannel && synced == _lastStatusSynced)
            {
                return;
            }

            _lastStatusChannel = currentChannel;
            _lastStatusSynced = synced;

            StatusReadout = string.Empty;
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
                if (_sliderHitRects[i].Contains(mousePos))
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

            _stageFlashTimer = 0.35f;
            Context.Audio.PlayWireSnap();
            GenerateStageWaveform(avoidPreviousTarget: true);
            UpdateStatusReadout(force: true);
        }

        private void ApplySliderDrag(int paramIndex, Vector2 mousePos)
        {
            Rectangle track = _sliderTrackRects[paramIndex];
            if (track.Width <= 4)
            {
                return;
            }

            int maxSteps = GetStepCount(paramIndex);
            GetSliderGeometry(track, out float innerPad, out float usableW, out _, out _);
            float norm = Math.Clamp((mousePos.X - (track.X + innerPad)) / usableW, 0f, 1f);
            int snapped = (int)MathF.Round(norm * (maxSteps - 1));
            snapped = Math.Clamp(snapped, 0, maxSteps - 1);

            if (snapped != GetPlayerIndex(paramIndex))
            {
                SetPlayerIndex(paramIndex, snapped);
                Context.Audio.PlaySwitchToggle();
                UpdateStatusReadout();
            }
        }

        private void GetSliderGeometry(
            Rectangle track,
            out float innerPad,
            out float usableW,
            out int thumbW,
            out int thumbH)
        {
            // 0.88f deixa os filetes metálicos superior e inferior respirarem como na bomba vanilla
            thumbH = Math.Max(Si(11), (int)MathF.Round(track.Height * 0.88f));
            float thumbAspect = _sliderThumbNone.IsValid && _sliderThumbNone.Sprite!.SourceRect.Height > 0
                ? _sliderThumbNone.Sprite.SourceRect.Width / (float)_sliderThumbNone.Sprite.SourceRect.Height
                : (44f / 41f);
            thumbW = Math.Clamp(
                (int)MathF.Round(thumbH * thumbAspect),
                Si(10),
                Math.Max(Si(12), track.Width / 4));

            float edgePad = Math.Max(S(1.5f), track.Height * 0.10f);
            innerPad = Math.Min(track.Width * 0.45f, edgePad + thumbW * 0.5f);
            usableW = Math.Max(1f, track.Width - innerPad * 2f);
        }

        private int GetStepCount(int paramIndex) => paramIndex switch
        {
            0 => AmpSteps,
            1 => FreqSteps,
            _ => PhaseSteps
        };

        private int GetPlayerIndex(int paramIndex) => paramIndex switch
        {
            0 => _playerAmpIdx,
            1 => _playerFreqIdx,
            _ => _playerPhaseIdx
        };

        private void SetPlayerIndex(int paramIndex, int value)
        {
            switch (paramIndex)
            {
                case 0: _playerAmpIdx = value; break;
                case 1: _playerFreqIdx = value; break;
                default: _playerPhaseIdx = value; break;
            }
        }

        private string GetParamLabel(int paramIndex) => paramIndex switch
        {
            0 => T("rte.ui.mon_cal.amp", "AMP"),
            1 => T("rte.ui.mon_cal.freq", "FREQ"),
            _ => T("rte.ui.mon_cal.phase", "FASE")
        };

        private string GetParamReadout(int paramIndex) => paramIndex switch
        {
            0 => AmpLabels[_playerAmpIdx],
            1 => FreqLabels[_playerFreqIdx],
            _ => PhaseLabels[_playerPhaseIdx]
        };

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
            float phaseDiff = wrappedPhaseDiff / (PhaseSteps * 0.5f);

            float avgError = (ampDiff + freqDiff + phaseDiff) / 3f;
            return Math.Clamp(1f - avgError, 0f, 1f);
        }

        private static Color GetVanillaTextColor()
        {
            Color fallback = new Color(228, 217, 167, 255);
            object? raw = GUIStyle.TextColorNormal;
            if (raw is Color c)
            {
                return c == default ? fallback : c;
            }

            if (raw != null)
            {
                var prop = raw.GetType().GetProperty("Color") ?? raw.GetType().GetProperty("Value");
                if (prop?.GetValue(raw) is Color extracted)
                {
                    return extracted == default ? fallback : extracted;
                }
            }

            return fallback;
        }

        public override void Draw(SpriteBatch sb, Rectangle canvasRect, Vector2 mousePos)
        {
            EnsureRenderTextures();
            if (!_stylesResolved)
            {
                ResolveVanillaStyles();
            }

            GetLayout(canvasRect, out Rectangle scopeRect, out Rectangle controlsRect, out Rectangle confirmBtn);

            bool isLocked = IsWaveAligned();
            Color vanillaText = GetVanillaTextColor();

            MinigameRenderHelpers.DrawLeftText(
                sb,
                T("rte.ui.mon_cal.header", "MATCH SENSOR WAVEFORM"),
                new Vector2(canvasRect.X + S(6), canvasRect.Y + S(5)),
                vanillaText,
                0.65f * Scale);

            string statusText = isLocked
                ? T("rte.ui.mon_cal.locked", "LOCKED")
                : T("rte.ui.mon_cal.tuning", "TUNING");
            float statusScale = 0.62f * Scale;
            float statusW = MeasureTextWidth(statusText, statusScale, fallbackWidth: S(44));
            float statusTextX = canvasRect.Right - S(6) - statusW;

            MinigameRenderHelpers.DrawLeftText(
                sb,
                statusText,
                new Vector2(statusTextX, canvasRect.Y + S(5)),
                isLocked ? MinigameRenderHelpers.NominalGreen : MinigameRenderHelpers.AmberAlert,
                statusScale);

            Vector2 ledPos = new Vector2(statusTextX - S(7), canvasRect.Y + S(11));
            MinigameRenderHelpers.DrawStatusLed(
                sb,
                ledPos,
                S(2.6f),
                isLocked ? MinigameRenderHelpers.NominalGreen : MinigameRenderHelpers.AmberAlert,
                true);

            for (int stage = 0; stage < TotalStages; stage++)
            {
                int reverseIdx = TotalStages - stage;
                Vector2 stageLedPos = new Vector2(ledPos.X - S(8) - S(reverseIdx * 8), canvasRect.Y + S(11));
                bool done = stage < _completedStages;
                bool current = stage == _completedStages;

                Color pipCol = done
                    ? MinigameRenderHelpers.NominalGreen
                    : (current
                        ? (isLocked ? MinigameRenderHelpers.NominalGreen : MinigameRenderHelpers.CyanTelemetry)
                        : new Color(46, 56, 64, 255));

                MinigameRenderHelpers.DrawStatusLed(sb, stageLedPos, S(2.2f), pipCol, done || current);
            }

            DrawDualWaveOscilloscope(sb, scopeRect, isLocked);

            // Fundo preto puro dentro da moldura metálica externa, igual à bomba vanilla
            GUI.DrawRectangle(sb, controlsRect, Color.Black, isFilled: true);

            for (int i = 0; i < ParamCount; i++)
            {
                DrawParameterRow(sb, i, controlsRect, GetParamLabel(i), GetParamReadout(i), isLocked, mousePos);
            }

            MinigameRenderHelpers.DrawActionButton(
                sb,
                confirmBtn,
                T("rte.ui.mon_cal.confirm", "CONFIRM"),
                mousePos,
                isLocked ? MinigameRenderHelpers.NominalGreen : MinigameRenderHelpers.CyanTelemetry);
        }

        private void DrawDualWaveOscilloscope(SpriteBatch sb, Rectangle outerRect, bool isLocked)
        {
            Color outerBorder = _stageFlashTimer > 0f
                ? MinigameRenderHelpers.NominalGreen
                : MinigameRenderHelpers.BorderSteel;
            MinigameRenderHelpers.DrawPanelBox(sb, outerRect, new Color(18, 24, 28, 255), outerBorder, 1);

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

            if (_scanlineSprite.IsValid)
            {
                DrawTiledSprite(sb, _scanlineSprite.Sprite!, screen, Color.White * 0.22f);
            }
            else
            {
                Color scanlineCol = new Color(10, 24, 28, 115);
                for (int y = screen.Y + 2; y < screen.Bottom - 1; y += 3)
                {
                    GUI.DrawLine(sb, new Vector2(screen.X + 1, y), new Vector2(screen.Right - 1, y), scanlineCol, 1);
                }
            }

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

            float hudScale = 0.48f * Scale;
            int currentChannel = Math.Min(TotalStages, _completedStages + 1);
            MinigameRenderHelpers.DrawLeftText(
                sb,
                $"CH {currentChannel}/{TotalStages}",
                new Vector2(screen.X + S(4), screen.Y + S(1)),
                new Color(120, 175, 185, 225),
                hudScale);

            MinigameRenderHelpers.DrawLeftText(
                sb,
                "TGT",
                new Vector2(screen.X + S(38), screen.Y + S(1)),
                MinigameRenderHelpers.AmberAlert * 0.90f,
                hudScale);

            MinigameRenderHelpers.DrawLeftText(
                sb,
                "CAL",
                new Vector2(screen.X + S(59), screen.Y + S(1)),
                isLocked ? MinigameRenderHelpers.NominalGreen : MinigameRenderHelpers.CyanTelemetry,
                hudScale);

            int syncPct = (int)MathF.Round(ComputeSyncRatio() * 100f);
            if (!isLocked)
            {
                syncPct = Math.Min(99, syncPct);
            }
            string syncLabel = isLocked ? "SYNC: LOCK" : $"SYNC: {syncPct}%";
            float syncW = MeasureTextWidth(syncLabel, hudScale, fallbackWidth: S(46));
            MinigameRenderHelpers.DrawLeftText(
                sb,
                syncLabel,
                new Vector2(screen.Right - S(4) - syncW, screen.Y + S(1)),
                isLocked ? MinigameRenderHelpers.NominalGreen : new Color(90, 145, 155, 220),
                hudScale);

            float targetAmp = AmpValues[_targetAmpIdx];
            float targetFreq = FreqValues[_targetFreqIdx];
            float targetPhase = _targetPhaseIdx * (MathHelper.TwoPi / PhaseSteps);

            float playerAmp = AmpValues[_playerAmpIdx];
            float playerFreq = FreqValues[_playerFreqIdx];
            float playerPhase = _playerPhaseIdx * (MathHelper.TwoPi / PhaseSteps);

            float jitterAmp = 0f;
            if (Context.SubmarineInstability > 0.35f)
            {
                jitterAmp = (Context.SubmarineInstability - 0.35f) * (1f - 0.65f * Context.EffectiveSkillFactor) * S(1.6f);
            }

            const int steps = 96;
            Span<Vector2> targetPoints = stackalloc Vector2[steps + 1];
            Span<Vector2> playerPoints = stackalloc Vector2[steps + 1];

            float leftPad = S(4f);
            float usableW = Math.Max(8f, screen.Width - leftPad * 2f);
            float maxHalfH = (screen.Height * 0.5f) - S(5f);

            for (int i = 0; i <= steps; i++)
            {
                float u = i / (float)steps;
                float x = screen.X + leftPad + u * usableW;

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

            Color targetColor = MinigameRenderHelpers.AmberAlert;
            DrawOscilloscopeTracePass(sb, targetPoints, Math.Max(3.2f, S(3.5f)), targetColor * 0.22f);
            DrawOscilloscopeTracePass(sb, targetPoints, Math.Max(1.4f, S(1.5f)), targetColor * 0.90f);

            if (_circleTex != null && !_circleTex.IsDisposed)
            {
                for (int idx = 8; idx < steps; idx += 16)
                {
                    DrawFilledCircle(sb, _circleTex, targetPoints[idx], S(1.7f), targetColor);
                }
            }

            Color playerColor = isLocked ? MinigameRenderHelpers.NominalGreen : MinigameRenderHelpers.CyanTelemetry;
            Color playerOuterGlow = playerColor * 0.24f;
            Color playerInnerGlow = playerColor * 0.52f;
            Color playerHotCore = Color.Lerp(playerColor, Color.White, 0.55f);

            DrawOscilloscopeTracePass(sb, playerPoints, Math.Max(3.6f, S(4.0f)), playerOuterGlow);
            DrawOscilloscopeTracePass(sb, playerPoints, Math.Max(2.0f, S(2.2f)), playerInnerGlow);
            DrawOscilloscopeTracePass(sb, playerPoints, Math.Max(1.15f, S(1.25f)), playerHotCore);

            if (_circleTex != null && !_circleTex.IsDisposed)
            {
                DrawFilledCircle(sb, _circleTex, targetPoints[steps], S(2.0f), targetColor * 0.45f);
                DrawFilledCircle(sb, _circleTex, targetPoints[steps], S(1.1f), targetColor);

                DrawFilledCircle(sb, _circleTex, playerPoints[steps], S(2.6f), playerOuterGlow);
                DrawFilledCircle(sb, _circleTex, playerPoints[steps], S(1.3f), Color.White);
            }
        }

        private void DrawParameterRow(
            SpriteBatch sb,
            int paramIndex,
            Rectangle controlsRect,
            string label,
            string valueText,
            bool isLocked,
            Vector2 mousePos)
        {
            Rectangle track = _sliderTrackRects[paramIndex];
            Rectangle hitTrack = _sliderHitRects[paramIndex];

            int maxSteps = GetStepCount(paramIndex);
            int currentIdx = GetPlayerIndex(paramIndex);
            float ratio = maxSteps > 1 ? currentIdx / (float)(maxSteps - 1) : 0f;

            float textY = track.Center.Y - S(5.5f);
            string combinedText = $"{label}: {valueText}";
            Color textColor = isLocked ? MinigameRenderHelpers.NominalGreen : GetVanillaTextColor();

            // Ambos (rótulo e valor) agrupados à esquerda do slider, no formato "NOME: VALOR"
            MinigameRenderHelpers.DrawLeftText(
                sb,
                combinedText,
                new Vector2(controlsRect.X + S(6), textY),
                textColor,
                0.60f * Scale);

            DrawVanillaSlider(
                sb,
                track,
                hitTrack,
                ratio,
                isDragging: _draggingSlider == paramIndex,
                mousePos);
        }

        private void DrawVanillaSlider(
            SpriteBatch sb,
            Rectangle track,
            Rectangle hitTrack,
            float ratio,
            bool isDragging,
            Vector2 mousePos)
        {
            bool hovered = hitTrack.Contains(mousePos);

            GetSliderGeometry(track, out float innerPad, out float usableW, out int thumbW, out int thumbH);
            float thumbCenterX = track.X + innerPad + usableW * ratio;

            // Fundo escuro restrito à fenda caso o fallback vazado (DeviceSliderSeeThrough) seja usado
            if (_sliderFrameIsSeeThrough && _sliderFrameSprite.IsValid)
            {
                int slotPadX = Math.Max(Si(2), (int)MathF.Round(track.Height * 0.16f));
                int slotPadY = Math.Max(Si(2), (int)MathF.Round(track.Height * 0.36f));
                var slotRect = new Rectangle(
                    track.X + slotPadX,
                    track.Y + slotPadY,
                    Math.Max(4, track.Width - slotPadX * 2),
                    Math.Max(2, track.Height - slotPadY * 2));
                GUI.DrawRectangle(sb, slotRect, new Color(8, 10, 11, 255), isFilled: true);
            }

            if (!DrawSliderFrameVanilla(sb, _sliderFrameSprite, track, Color.White))
            {
                MinigameRenderHelpers.DrawPanelBox(sb, track, new Color(18, 22, 24, 255), MinigameRenderHelpers.BorderSteel, 1);
            }

            var thumbRect = new Rectangle(
                (int)MathF.Round(thumbCenterX - thumbW * 0.5f),
                track.Center.Y - thumbH / 2,
                thumbW,
                thumbH);

            // Hover mantido; drag usa exatamente o mesmo sprite e multiplicador do knob padrão
            bool useHoverVisual = hovered && !isDragging;
            StyleSpriteInfo thumbInfo = useHoverVisual ? _sliderThumbHover : _sliderThumbNone;
            Color thumbTint = useHoverVisual ? Color.White : new Color(235, 235, 235, 255);

            if (!DrawStyleRect(sb, thumbInfo, thumbRect, thumbTint, horizontal3Slice: false, keepAspectCentered: true))
            {
                MinigameRenderHelpers.DrawPanelBox(sb, thumbRect, new Color(165, 165, 160, 255), new Color(18, 18, 18, 255), 1);
            }
        }

        private static bool DrawSliderFrameVanilla(SpriteBatch sb, StyleSpriteInfo info, Rectangle dest, Color tint)
        {
            if (!info.IsValid || info.Sprite?.Texture == null || dest.Width <= 0 || dest.Height <= 0)
            {
                return false;
            }

            Texture2D tex = info.Sprite.Texture;
            Rectangle src = info.Sprite.SourceRect;
            if (src.Width <= 0 || src.Height <= 0)
            {
                return false;
            }

            if (src.Width < 6 || src.Height < 6)
            {
                sb.Draw(tex, dest, src, tint);
                return true;
            }

            // 3 colunas horizontais (pontas arredondadas) x 3 linhas verticais (comprime só a fenda escura central)
            int capSrcW = Math.Clamp((int)MathF.Round(src.Height * 0.34f), 2, Math.Max(2, src.Width / 3));
            int midSrcW = src.Width - capSrcW * 2;
            float capScale = dest.Height / (float)Math.Max(1, src.Height);
            int capDstW = Math.Clamp((int)MathF.Round(capSrcW * capScale), 1, dest.Width / 2);
            int midDstW = dest.Width - capDstW * 2;

            int topSrcH = Math.Clamp((int)MathF.Round(src.Height * _slotSrcTopFrac), 1, src.Height - 3);
            int botSrcY = Math.Clamp((int)MathF.Round(src.Height * _slotSrcBotFrac), topSrcH + 2, src.Height - 1);
            int midSrcH = botSrcY - topSrcH;
            int botSrcH = src.Height - botSrcY;

            // Arredonda o centro primeiro para manter o rasgo interno estreito e simétrico
            int midDstH = Math.Clamp((int)MathF.Round(dest.Height * _slotDstMidFrac), 2, Math.Max(2, dest.Height - 4));
            int topDstH = (dest.Height - midDstH) / 2;
            int botDstH = dest.Height - midDstH - topDstH;

            int[] sx = { src.X, src.X + capSrcW, src.Right - capSrcW };
            int[] sw = { capSrcW, midSrcW, capSrcW };
            int[] dx = { dest.X, dest.X + capDstW, dest.X + capDstW + midDstW };
            int[] dw = { capDstW, midDstW, capDstW };

            int[] sy = { src.Y, src.Y + topSrcH, src.Y + botSrcY };
            int[] sh = { topSrcH, midSrcH, botSrcH };
            int[] dy = { dest.Y, dest.Y + topDstH, dest.Y + topDstH + midDstH };
            int[] dh = { topDstH, midDstH, botDstH };

            for (int row = 0; row < 3; row++)
            {
                if (sh[row] <= 0 || dh[row] <= 0)
                {
                    continue;
                }

                for (int col = 0; col < 3; col++)
                {
                    if (sw[col] <= 0 || dw[col] <= 0)
                    {
                        continue;
                    }

                    sb.Draw(
                        tex,
                        new Rectangle(dx[col], dy[row], dw[col], dh[row]),
                        new Rectangle(sx[col], sy[row], sw[col], sh[row]),
                        tint);
                }
            }

            return true;
        }

        private static bool DrawStyleRect(
            SpriteBatch sb,
            StyleSpriteInfo info,
            Rectangle destRect,
            Color tint,
            bool horizontal3Slice,
            bool keepAspectCentered)
        {
            if (!info.IsValid || info.Sprite?.Texture == null || destRect.Width <= 0 || destRect.Height <= 0)
            {
                return false;
            }

            Texture2D tex = info.Sprite.Texture;
            Rectangle src = info.Sprite.SourceRect;
            if (src.Width <= 0 || src.Height <= 0)
            {
                return false;
            }

            if (keepAspectCentered)
            {
                float scaleX = destRect.Width / (float)src.Width;
                float scaleY = destRect.Height / (float)src.Height;
                float uniformScale = MathF.Min(scaleX, scaleY);
                var origin = new Vector2(src.Width * 0.5f, src.Height * 0.5f);
                var center = new Vector2(destRect.Center.X, destRect.Center.Y);
                sb.Draw(tex, center, src, tint, 0f, origin, uniformScale, SpriteEffects.None, 0f);
                return true;
            }

            if (info.Slice != Rectangle.Empty)
            {
                DrawNineSlice(sb, tex, src, info.Slice, destRect, tint);
                return true;
            }

            if (horizontal3Slice)
            {
                DrawHorizontalThreeSlice(sb, tex, src, destRect, tint);
                return true;
            }

            sb.Draw(tex, destRect, src, tint);
            return true;
        }

        private static void DrawNineSlice(SpriteBatch sb, Texture2D tex, Rectangle src, Rectangle slice, Rectangle dest, Color tint)
        {
            int lSrc = slice.X - src.X;
            int cSrcW = slice.Width;
            int rSrc = src.Right - slice.Right;

            int tSrc = slice.Y - src.Y;
            int cSrcH = slice.Height;
            int bSrc = src.Bottom - slice.Bottom;

            float borderScale = MathF.Min(
                1f,
                MathF.Min(dest.Width / Math.Max(1f, src.Width), dest.Height / Math.Max(1f, src.Height)));

            int lDst = lSrc > 0 ? Math.Clamp((int)MathF.Round(lSrc * borderScale), 1, dest.Width / 2) : 0;
            int rDst = rSrc > 0 ? Math.Clamp((int)MathF.Round(rSrc * borderScale), 1, dest.Width - lDst) : 0;
            int cDstW = dest.Width - lDst - rDst;

            int tDst = tSrc > 0 ? Math.Clamp((int)MathF.Round(tSrc * borderScale), 1, dest.Height / 2) : 0;
            int bDst = bSrc > 0 ? Math.Clamp((int)MathF.Round(bSrc * borderScale), 1, dest.Height - tDst) : 0;
            int cDstH = dest.Height - tDst - bDst;

            int[] sx = { src.X, slice.X, slice.Right };
            int[] sw = { lSrc, cSrcW, rSrc };
            int[] dx = { dest.X, dest.X + lDst, dest.X + lDst + cDstW };
            int[] dw = { lDst, cDstW, rDst };

            int[] sy = { src.Y, slice.Y, slice.Bottom };
            int[] sh = { tSrc, cSrcH, bSrc };
            int[] dy = { dest.Y, dest.Y + tDst, dest.Y + tDst + cDstH };
            int[] dh = { tDst, cDstH, bDst };

            for (int row = 0; row < 3; row++)
            {
                if (sh[row] <= 0 || dh[row] <= 0)
                {
                    continue;
                }

                for (int col = 0; col < 3; col++)
                {
                    if (sw[col] <= 0 || dw[col] <= 0)
                    {
                        continue;
                    }

                    sb.Draw(
                        tex,
                        new Rectangle(dx[col], dy[row], dw[col], dh[row]),
                        new Rectangle(sx[col], sy[row], sw[col], sh[row]),
                        tint);
                }
            }
        }

        private static void DrawHorizontalThreeSlice(SpriteBatch sb, Texture2D tex, Rectangle src, Rectangle dest, Color tint)
        {
            if (src.Width < 6)
            {
                sb.Draw(tex, dest, src, tint);
                return;
            }

            int capSrcW = Math.Clamp((int)MathF.Round(src.Height * 0.34f), 2, Math.Max(2, src.Width / 3));
            int cSrcW = src.Width - capSrcW * 2;
            float capScale = dest.Height / (float)Math.Max(1, src.Height);
            int capDstW = Math.Clamp((int)MathF.Round(capSrcW * capScale), 1, dest.Width / 2);
            int cDstW = dest.Width - capDstW * 2;

            sb.Draw(tex, new Rectangle(dest.X, dest.Y, capDstW, dest.Height), new Rectangle(src.X, src.Y, capSrcW, src.Height), tint);

            if (cDstW > 0 && cSrcW > 0)
            {
                sb.Draw(tex, new Rectangle(dest.X + capDstW, dest.Y, cDstW, dest.Height), new Rectangle(src.X + capSrcW, src.Y, cSrcW, src.Height), tint);
            }

            sb.Draw(tex, new Rectangle(dest.X + capDstW + cDstW, dest.Y, capDstW, dest.Height), new Rectangle(src.Right - capSrcW, src.Y, capSrcW, src.Height), tint);
        }

        private static void DrawTiledSprite(SpriteBatch sb, Sprite sprite, Rectangle dest, Color tint)
        {
            Texture2D? tex = sprite.Texture;
            Rectangle src = sprite.SourceRect;
            if (tex == null || tex.IsDisposed || src.Width <= 0 || src.Height <= 0 || dest.Width <= 0 || dest.Height <= 0)
            {
                return;
            }

            for (int y = dest.Y; y < dest.Bottom; y += src.Height)
            {
                int h = Math.Min(src.Height, dest.Bottom - y);
                for (int x = dest.X; x < dest.Right; x += src.Width)
                {
                    int w = Math.Min(src.Width, dest.Right - x);
                    sb.Draw(tex, new Rectangle(x, y, w, h), new Rectangle(src.X, src.Y, w, h), tint);
                }
            }
        }

        private static void ResolveVanillaStyles()
        {
            _stylesResolved = true;

            _sliderFrameStyle = null;
            _sliderThumbStyle = null;
            _sliderFrameIsSeeThrough = false;
            _sliderFrameSprite = default;
            _sliderThumbNone = default;
            _sliderThumbHover = default;

            _slotSrcTopFrac = FallbackSlotSrcTopFrac;
            _slotSrcBotFrac = FallbackSlotSrcBotFrac;
            _slotDstMidFrac = FallbackSlotDstMidFrac;

            ResolveSliderPair(PrimarySliderStyleName, isSeeThrough: false);
            if (_sliderFrameStyle != null)
            {
                _sliderFrameSprite = ResolveSprite(_sliderFrameStyle, preferHorizontal: true, GUIComponent.ComponentState.None);
                if (!_sliderFrameSprite.IsValid)
                {
                    _sliderFrameStyle = null;
                }
            }

            if (_sliderThumbStyle != null)
            {
                _sliderThumbNone = ResolveSprite(_sliderThumbStyle, preferHorizontal: true, GUIComponent.ComponentState.None);
                if (!_sliderThumbNone.IsValid)
                {
                    _sliderThumbStyle = null;
                }
            }

            if (_sliderFrameStyle == null || _sliderThumbStyle == null)
            {
                ResolveSliderPair(FallbackSliderStyleName, isSeeThrough: true);
                if (!_sliderFrameSprite.IsValid && _sliderFrameStyle != null)
                {
                    _sliderFrameSprite = ResolveSprite(_sliderFrameStyle, preferHorizontal: true, GUIComponent.ComponentState.None);
                }
                if (!_sliderThumbNone.IsValid && _sliderThumbStyle != null)
                {
                    _sliderThumbNone = ResolveSprite(_sliderThumbStyle, preferHorizontal: true, GUIComponent.ComponentState.None);
                }
            }

            if (_sliderFrameSprite.IsValid &&
                TryDetectSlotVerticalBounds(_sliderFrameSprite.Sprite!, out float detectedTop, out float detectedBot))
            {
                _slotSrcTopFrac = detectedTop;
                _slotSrcBotFrac = detectedBot;
                _slotDstMidFrac = Math.Min(detectedBot - detectedTop, SlotTargetHeightFrac);
            }

            _sliderThumbHover = ResolveSprite(
                _sliderThumbStyle,
                preferHorizontal: true,
                GUIComponent.ComponentState.Hover,
                GUIComponent.ComponentState.None);

            GUIComponentStyle? scanlineStyle = GUIStyle.GetComponentStyle(ScanlineStyleName);
            _scanlineSprite = ResolveSprite(scanlineStyle, preferHorizontal: true, GUIComponent.ComponentState.None);
        }

        private static bool TryDetectSlotVerticalBounds(Sprite sprite, out float topFrac, out float botFrac)
        {
            topFrac = FallbackSlotSrcTopFrac;
            botFrac = FallbackSlotSrcBotFrac;

            Texture2D? tex = sprite.Texture;
            Rectangle src = sprite.SourceRect;
            if (tex == null || tex.IsDisposed || tex.Format != SurfaceFormat.Color || src.Width < 12 || src.Height < 12)
            {
                return false;
            }

            if (src.X < 0 || src.Y < 0 || src.Right > tex.Width || src.Bottom > tex.Height)
            {
                return false;
            }

            try
            {
                var pixels = new Color[src.Width * src.Height];
                tex.GetData(0, src, pixels, 0, pixels.Length);

                int xStart = (int)MathF.Round(src.Width * 0.35f);
                int xEnd = (int)MathF.Round(src.Width * 0.65f);
                int sampleCount = Math.Max(1, xEnd - xStart);

                bool IsSlotRow(int y)
                {
                    int rowOffset = y * src.Width;
                    int slotSamples = 0;

                    for (int x = xStart; x < xEnd; x++)
                    {
                        Color c = pixels[rowOffset + x];
                        int luma = (c.R + c.G + c.B) / 3;
                        if (c.A < 100 || luma < 28)
                        {
                            slotSamples++;
                        }
                    }

                    return slotSamples >= sampleCount * 0.6f;
                }

                int yMid = src.Height / 2;
                if (!IsSlotRow(yMid))
                {
                    return false;
                }

                int yMin = (int)MathF.Round(src.Height * 0.16f);
                int yMax = (int)MathF.Round(src.Height * 0.84f);

                int firstSlotRow = yMid;
                while (firstSlotRow > yMin && IsSlotRow(firstSlotRow - 1))
                {
                    firstSlotRow--;
                }

                int lastSlotRow = yMid;
                while (lastSlotRow < yMax && IsSlotRow(lastSlotRow + 1))
                {
                    lastSlotRow++;
                }

                float detectedTop = firstSlotRow / (float)src.Height;
                float detectedBot = (lastSlotRow + 1) / (float)src.Height;
                float detectedHeight = detectedBot - detectedTop;

                if (detectedHeight < 0.08f || detectedHeight > 0.58f)
                {
                    return false;
                }

                topFrac = detectedTop;
                botFrac = detectedBot;
                return true;
            }
            catch
            {
                return false;
            }
        }

        private static void ResolveSliderPair(string parentName, bool isSeeThrough)
        {
            GUIComponentStyle? parent = GUIStyle.GetComponentStyle(parentName);
            if (parent == null)
            {
                return;
            }

            if (_sliderFrameStyle == null)
            {
                GUIComponentStyle? frame = FindChildStyle(parent, parentName, FrameChildCandidates, minAspect: 1.5f, maxAspect: 12f)
                    ?? FindChildByAspect(parent, minAspect: 1.5f, maxAspect: 12f)
                    ?? (HasSpriteMatchingAspect(parent, 1.5f, 12f) ? parent : null);

                if (frame != null)
                {
                    _sliderFrameStyle = frame;
                    _sliderFrameIsSeeThrough = isSeeThrough;
                }
            }

            if (_sliderThumbStyle == null)
            {
                _sliderThumbStyle = FindChildStyle(parent, parentName, KnobChildCandidates, minAspect: 0.72f, maxAspect: 1.45f)
                    ?? FindChildByAspect(parent, minAspect: 0.72f, maxAspect: 1.45f);
            }
        }

        private static bool HasSpriteMatchingAspect(GUIComponentStyle style, float minAspect, float maxAspect)
        {
            StyleSpriteInfo info = ResolveSprite(style, preferHorizontal: true, GUIComponent.ComponentState.None);
            if (!info.IsValid || info.Sprite!.SourceRect.Height <= 0)
            {
                return false;
            }

            float aspect = info.Sprite.SourceRect.Width / (float)info.Sprite.SourceRect.Height;
            return aspect >= minAspect && aspect <= maxAspect;
        }

        private static GUIComponentStyle? FindChildByAspect(GUIComponentStyle parent, float minAspect, float maxAspect)
        {
            IDictionary? dict = GetChildStylesDictionary(parent);
            if (dict == null)
            {
                return null;
            }

            foreach (DictionaryEntry entry in dict)
            {
                if (entry.Value is GUIComponentStyle child && HasSpriteMatchingAspect(child, minAspect, maxAspect))
                {
                    return child;
                }
            }

            return null;
        }

        private static GUIComponentStyle? FindChildStyle(
            GUIComponentStyle parent,
            string parentName,
            string[] candidates,
            float minAspect,
            float maxAspect)
        {
            foreach (string candidate in candidates)
            {
                GUIComponentStyle? found = TryGetChildStyle(parent, candidate)
                    ?? GUIStyle.GetComponentStyle($"{parentName}.{candidate}");
                if (found != null && HasSpriteMatchingAspect(found, minAspect, maxAspect))
                {
                    return found;
                }
            }

            return null;
        }

        private static IDictionary? GetChildStylesDictionary(GUIComponentStyle parent)
        {
            Type type = parent.GetType();
            const BindingFlags flags = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;

            foreach (string memberName in new[] { "ChildStyles", "Children", "SubStyles" })
            {
                object? value =
                    type.GetField(memberName, flags)?.GetValue(parent) ??
                    type.GetProperty(memberName, flags)?.GetValue(parent);

                if (value is IDictionary dict)
                {
                    return dict;
                }
            }

            return null;
        }

        private static GUIComponentStyle? TryGetChildStyle(GUIComponentStyle parent, string childName)
        {
            IDictionary? dict = GetChildStylesDictionary(parent);
            if (dict != null)
            {
                foreach (DictionaryEntry entry in dict)
                {
                    if (string.Equals(entry.Key?.ToString(), childName, StringComparison.OrdinalIgnoreCase))
                    {
                        return entry.Value as GUIComponentStyle;
                    }
                }
            }

            Type type = parent.GetType();
            const BindingFlags flags = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;

            foreach (MethodInfo method in type.GetMethods(flags))
            {
                if (!string.Equals(method.Name, "GetChildStyle", StringComparison.Ordinal))
                {
                    continue;
                }

                ParameterInfo[] parameters = method.GetParameters();
                if (parameters.Length != 1)
                {
                    continue;
                }

                if (parameters[0].ParameterType == typeof(string))
                {
                    return method.Invoke(parent, new object[] { childName }) as GUIComponentStyle;
                }

                if (parameters[0].ParameterType.Name == "Identifier")
                {
                    MethodInfo? toId = parameters[0].ParameterType.GetMethod("op_Implicit", new[] { typeof(string) });
                    if (toId != null)
                    {
                        object? idArg = toId.Invoke(null, new object[] { childName });
                        if (idArg != null)
                        {
                            return method.Invoke(parent, new[] { idArg }) as GUIComponentStyle;
                        }
                    }
                }
            }

            return null;
        }

        private static StyleSpriteInfo ResolveSprite(
            GUIComponentStyle? style,
            bool preferHorizontal,
            params GUIComponent.ComponentState[] preferredStates)
        {
            if (style == null)
            {
                return default;
            }

            foreach (GUIComponent.ComponentState state in preferredStates)
            {
                if (TryFindSpriteInState(style, state, preferHorizontal, out StyleSpriteInfo info, out bool spritesFieldReadable))
                {
                    return info;
                }

                if (!spritesFieldReadable)
                {
                    Sprite? fallbackSprite = TryGetStyleSpriteSafe(style, state);
                    if (fallbackSprite?.Texture != null && !fallbackSprite.Texture.IsDisposed)
                    {
                        TryReadUiSpriteMetadata(style, state, fallbackSprite, out Rectangle slice, out bool tile);
                        return new StyleSpriteInfo(fallbackSprite, slice, tile);
                    }
                }
            }

            return default;
        }

        private static Sprite? TryGetStyleSpriteSafe(GUIComponentStyle style, GUIComponent.ComponentState state)
        {
            try
            {
                return style.GetSprite(state);
            }
            catch (InvalidOperationException)
            {
                return null;
            }
            catch (KeyNotFoundException)
            {
                return null;
            }
        }

        private static bool TryFindSpriteInState(
            GUIComponentStyle style,
            GUIComponent.ComponentState state,
            bool preferHorizontal,
            out StyleSpriteInfo info,
            out bool spritesFieldReadable)
        {
            info = default;
            spritesFieldReadable = false;

            const BindingFlags flags = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
            Type styleType = style.GetType();
            object? spritesObj =
                styleType.GetField("Sprites", flags)?.GetValue(style) ??
                styleType.GetProperty("Sprites", flags)?.GetValue(style);

            if (spritesObj == null)
            {
                return false;
            }

            Sprite? bestSprite = null;
            object? bestUiSprite = null;
            int bestScore = int.MinValue;

            void EvaluateCandidate(object? uiSpriteObj)
            {
                if (uiSpriteObj == null)
                {
                    return;
                }

                Type uiType = uiSpriteObj.GetType();
                Sprite? candidate = uiSpriteObj as Sprite ??
                    (uiType.GetField("Sprite", flags)?.GetValue(uiSpriteObj) ??
                     uiType.GetProperty("Sprite", flags)?.GetValue(uiSpriteObj)) as Sprite;

                if (candidate?.Texture == null || candidate.Texture.IsDisposed)
                {
                    return;
                }

                Rectangle src = candidate.SourceRect;
                bool aspectMatches = preferHorizontal ? src.Width > src.Height : src.Height > src.Width;

                string? orientation = (uiType.GetField("Orientation", flags)?.GetValue(uiSpriteObj) ??
                                       uiType.GetProperty("Orientation", flags)?.GetValue(uiSpriteObj))?.ToString();

                Type spriteType = candidate.GetType();
                string? spriteName = (spriteType.GetField("Name", flags)?.GetValue(candidate) ??
                                      spriteType.GetProperty("Name", flags)?.GetValue(candidate))?.ToString();

                string targetWord = preferHorizontal ? "Horizontal" : "Vertical";
                bool explicitMatch =
                    (orientation != null && orientation.Contains(targetWord, StringComparison.OrdinalIgnoreCase)) ||
                    (spriteName != null && spriteName.Contains(targetWord, StringComparison.OrdinalIgnoreCase));

                int score = (explicitMatch ? 2 : 0) + (aspectMatches ? 1 : 0);
                if (score > bestScore)
                {
                    bestScore = score;
                    bestSprite = candidate;
                    bestUiSprite = uiSpriteObj;
                }
            }

            if (spritesObj is IDictionary dict)
            {
                if (!dict.Contains(state))
                {
                    spritesFieldReadable = true;
                    return false;
                }

                object? entry = dict[state];
                if (entry == null)
                {
                    spritesFieldReadable = true;
                    return false;
                }

                int itemCount = 0;
                if (entry is IEnumerable enumerable)
                {
                    foreach (object? item in enumerable)
                    {
                        itemCount++;
                        EvaluateCandidate(item);
                    }
                }
                else
                {
                    itemCount = 1;
                    EvaluateCandidate(entry);
                }

                spritesFieldReadable = itemCount == 0 || bestSprite != null;
            }
            else if (spritesObj is IEnumerable flatEnumerable)
            {
                int matchedCount = 0;
                foreach (object? item in flatEnumerable)
                {
                    if (item != null && UiSpriteMatchesState(item, state, flags))
                    {
                        matchedCount++;
                        EvaluateCandidate(item);
                    }
                }

                spritesFieldReadable = matchedCount == 0 || bestSprite != null;
            }
            else
            {
                return false;
            }

            if (bestSprite == null || bestUiSprite == null)
            {
                return false;
            }

            ReadUiSpriteMetadata(bestUiSprite, bestSprite.SourceRect, out Rectangle slice, out bool tile);
            info = new StyleSpriteInfo(bestSprite, slice, tile);
            return true;
        }

        private static bool UiSpriteMatchesState(object uiSpriteObj, GUIComponent.ComponentState state, BindingFlags flags)
        {
            Type uiType = uiSpriteObj.GetType();
            object? singleState =
                uiType.GetField("State", flags)?.GetValue(uiSpriteObj) ??
                uiType.GetProperty("State", flags)?.GetValue(uiSpriteObj);

            if (singleState is GUIComponent.ComponentState s)
            {
                return s == state;
            }

            object? multiState =
                uiType.GetField("States", flags)?.GetValue(uiSpriteObj) ??
                uiType.GetProperty("States", flags)?.GetValue(uiSpriteObj);

            if (multiState is IEnumerable states)
            {
                foreach (object? entry in states)
                {
                    if (entry is GUIComponent.ComponentState entryState && entryState == state)
                    {
                        return true;
                    }
                }
                return false;
            }

            return state == GUIComponent.ComponentState.None;
        }

        private static void TryReadUiSpriteMetadata(
            GUIComponentStyle style,
            GUIComponent.ComponentState state,
            Sprite matchedSprite,
            out Rectangle slice,
            out bool tile)
        {
            slice = Rectangle.Empty;
            tile = false;

            const BindingFlags flags = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
            Type styleType = style.GetType();
            object? spritesObj =
                styleType.GetField("Sprites", flags)?.GetValue(style) ??
                styleType.GetProperty("Sprites", flags)?.GetValue(style);

            if (spritesObj is not IDictionary dict || !dict.Contains(state))
            {
                return;
            }

            object? entry = dict[state];
            object? uiSprite = null;

            if (entry is IEnumerable enumerable)
            {
                foreach (object? item in enumerable)
                {
                    if (item == null)
                    {
                        continue;
                    }

                    uiSprite ??= item;
                    Type itemType = item.GetType();
                    object? innerSprite =
                        itemType.GetField("Sprite", flags)?.GetValue(item) ??
                        itemType.GetProperty("Sprite", flags)?.GetValue(item);

                    if (ReferenceEquals(innerSprite, matchedSprite))
                    {
                        uiSprite = item;
                        break;
                    }
                }
            }
            else
            {
                uiSprite = entry;
            }

            if (uiSprite != null)
            {
                ReadUiSpriteMetadata(uiSprite, matchedSprite.SourceRect, out slice, out tile);
            }
        }

        private static void ReadUiSpriteMetadata(
            object uiSprite,
            Rectangle sourceRect,
            out Rectangle slice,
            out bool tile)
        {
            slice = Rectangle.Empty;
            tile = false;

            const BindingFlags flags = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
            Type uiType = uiSprite.GetType();

            object? sliceVal =
                uiType.GetField("Slice", flags)?.GetValue(uiSprite) ??
                uiType.GetProperty("Slice", flags)?.GetValue(uiSprite);

            if (sliceVal is Rectangle candidate && TryNormalizeSlice(sourceRect, candidate, out Rectangle normalized))
            {
                slice = normalized;
            }

            object? tileVal =
                uiType.GetField("Tile", flags)?.GetValue(uiSprite) ??
                uiType.GetProperty("Tile", flags)?.GetValue(uiSprite);

            if (tileVal is bool isTiled)
            {
                tile = isTiled;
            }
        }

        private static bool TryNormalizeSlice(Rectangle src, Rectangle candidate, out Rectangle normalized)
        {
            if (candidate.Width > 0 && candidate.Height > 0 &&
                candidate.X >= src.X && candidate.Y >= src.Y &&
                candidate.Right <= src.Right && candidate.Bottom <= src.Bottom &&
                (candidate.Width < src.Width || candidate.Height < src.Height))
            {
                normalized = candidate;
                return true;
            }

            int w = candidate.Width - candidate.X;
            int h = candidate.Height - candidate.Y;
            if (w > 0 && h > 0 &&
                candidate.X >= src.X && candidate.Y >= src.Y &&
                candidate.Width <= src.Right && candidate.Height <= src.Bottom &&
                (w < src.Width || h < src.Height))
            {
                normalized = new Rectangle(candidate.X, candidate.Y, w, h);
                return true;
            }

            normalized = Rectangle.Empty;
            return false;
        }

        private static float MeasureTextWidth(string text, float scale, float fallbackWidth)
        {
            GUIFont? font = GUIStyle.SmallFont ?? GUIStyle.Font;
            if (font == null)
            {
                return fallbackWidth;
            }

            return font.MeasureString(text).X * scale;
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
            if (pixel == null || pixel.IsDisposed)
            {
                int intThick = Math.Max(1, (int)MathF.Round(thickness));
                for (int i = 1; i < points.Length; i++)
                {
                    GUI.DrawLine(sb, points[i - 1], points[i], color, intThick);
                }
                return;
            }

            var origin = new Vector2(0f, 0.5f);
            float overlap = 0.75f;

            for (int i = 1; i < points.Length; i++)
            {
                Vector2 a = points[i - 1];
                Vector2 b = points[i];
                Vector2 delta = b - a;
                float len = delta.Length();

                if (len > 0.01f)
                {
                    float angle = MathF.Atan2(delta.Y, delta.X);
                    sb.Draw(pixel, a, null, color, angle, origin, new Vector2(len + overlap, thickness), SpriteEffects.None, 0f);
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
            if (gd == null || gd.IsDisposed)
            {
                return;
            }

            if (_pixelTex == null || _pixelTex.IsDisposed || _pixelTex.GraphicsDevice.IsDisposed)
            {
                _pixelTex = new Texture2D(gd, 1, 1);
                _pixelTex.SetData(new[] { Color.White });
            }

            if (_circleTex == null || _circleTex.IsDisposed || _circleTex.GraphicsDevice.IsDisposed)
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
                        data[y * size + x] = new Color((byte)255, (byte)255, (byte)255, (byte)MathF.Round(alpha * 255f));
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
            int rowH = Math.Max(Si(15), Math.Min(Si(22), (int)MathF.Round(rowSpan - Si(2))));
            int frameH = Math.Max(Si(13), Math.Min(Si(17), (int)MathF.Round(rowH * 0.78f)));

            int innerPadX = Si(6);
            int leftTextColW = Si(84); // Largura fixa para "FREQ: 1.0Hz" / "FASE: 120°" alinharem os 3 sliders
            int sideGap = Si(6);
            int trackLeft = controlsRect.X + innerPadX + leftTextColW + sideGap;
            int trackRight = controlsRect.Right - innerPadX;
            int trackW = Math.Max(Si(60), trackRight - trackLeft);

            for (int i = 0; i < ParamCount; i++)
            {
                int cy = (int)MathF.Round(innerTop + rowSpan * (i + 0.5f));
                int frameTopY = cy - frameH / 2;
                int hitTopY = cy - rowH / 2;

                _sliderTrackRects[i] = new Rectangle(trackLeft, frameTopY, trackW, frameH);
                _sliderHitRects[i] = new Rectangle(trackLeft - Si(2), hitTopY, trackW + Si(4), rowH);
            }

            confirmBtn = new Rectangle(canvas.X + Si(24), canvas.Bottom - Si(22), canvas.Width - Si(48), Si(19));
        }
    }
}
#endif