#if CLIENT
using System;
using System.Collections.Generic;
using Barotrauma;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using RepairTasksEvolved.Client.UI;
using RepairTasksEvolved.Config;
using RepairTasksEvolved.Core;

namespace RepairTasksEvolved.Client.Minigames.Implementations.StatusMonitor
{
    public sealed class MonitorCalibrateSensorsMinigame : RepairMinigameBase
    {
        private const int TotalStages = ModBalanceConfig.Minigames.MonitorCalibrate.TotalStages;
        private const int ParamCount = 3;
        private const int AmpSteps = ModBalanceConfig.Minigames.MonitorCalibrate.AmpSteps;
        private const int FreqSteps = ModBalanceConfig.Minigames.MonitorCalibrate.FreqSteps;
        private const int PhaseSteps = ModBalanceConfig.Minigames.MonitorCalibrate.PhaseSteps;

        // Sliders metálicos vanilla do UIAtlasDevices.png (style.xml)
        private const string PrimarySliderStyleName = "DeviceSlider";
        private const string FallbackSliderStyleName = "DeviceSliderSeeThrough";
        private const string ScanlineStyleName = "ScanLinesSeamless";

        // Ajuste fino da espessura vertical do interior sombreado do trilho (menor = rasgo mais fino)
        private const float SlotTargetHeightFrac = 0.18f;
        private const float FallbackSlotSrcTopFrac = 0.30f;
        private const float FallbackSlotSrcBotFrac = 0.70f;
        private const float FallbackSlotDstMidFrac = 0.22f;

        private static readonly Color FallbackVanillaTextColor = new Color(228, 217, 167, 255);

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

        // Referências e sprites pré-resolvidos do style.xml (zero reflexão)
        private static GraphicsDevice? _resolvedDevice;
        private static bool _stylesResolved;
        private static bool _sliderFrameIsSeeThrough;
        private static GUIComponentStyle? _sliderFrameStyle;
        private static GUIComponentStyle? _sliderThumbStyle;

        private static Sprite? _sliderFrameSprite;
        private static Sprite? _sliderThumbNone;
        private static Sprite? _sliderThumbHover;
        private static Sprite? _scanlineSprite;

        private static float _slotSrcTopFrac = FallbackSlotSrcTopFrac;
        private static float _slotSrcBotFrac = FallbackSlotSrcBotFrac;
        private static float _slotDstMidFrac = FallbackSlotDstMidFrac;

        private readonly Rectangle[] _sliderTrackRects = new Rectangle[ParamCount];
        private readonly Rectangle[] _sliderHitRects = new Rectangle[ParamCount];
        private readonly string[] _paramLabels = new string[ParamCount];
        private readonly string[] _paramCombinedTexts = new string[ParamCount];

        private Rectangle _lastLayoutCanvas = Rectangle.Empty;
        private float _lastLayoutScale = -1f;
        private Rectangle _cachedScopeRect = Rectangle.Empty;
        private Rectangle _cachedControlsRect = Rectangle.Empty;
        private Rectangle _cachedConfirmBtn = Rectangle.Empty;

        private string _txtHeader = "MATCH SENSOR WAVEFORM";
        private string _txtLocked = "LOCKED";
        private string _txtTuning = "TUNING";
        private string _txtConfirm = "CONFIRM";
        private string _txtTgt = "TGT";
        private string _txtCal = "CAL";
        private string _txtSyncLock = "SYNC: LOCK";
        private float _lockedStatusW;
        private float _tuningStatusW;
        private string _channelText = "CH 1/2";
        private int _cachedChannel = -1;
        private string _syncText = "SYNC: 0%";
        private float _syncTextW;
        private int _cachedSyncPct = int.MinValue;
        private bool _cachedSyncLocked;
        private float _cachedSyncScale = -1f;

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
            CableRenderHelpers.EnsureTextures();
            EnsureStylesResolved();

            _completedStages = 0;
            _waveTime = 0f;
            _animTime = 0f;
            _stageFlashTimer = 0f;
            _lastLayoutCanvas = Rectangle.Empty;
            _lastLayoutScale = -1f;
            _cachedChannel = -1;
            _cachedSyncPct = int.MinValue;
            _cachedSyncScale = -1f;

            _txtHeader = T("rte.ui.mon_cal.header", "MATCH SENSOR WAVEFORM");
            _txtLocked = T("rte.ui.mon_cal.locked", "LOCKED");
            _txtTuning = T("rte.ui.mon_cal.tuning", "TUNING");
            _txtConfirm = T("rte.ui.mon_cal.confirm", "CONFIRM");
            _txtTgt = T("rte.ui.mon_cal.tgt", "TGT");
            _txtCal = T("rte.ui.mon_cal.cal", "CAL");
            _txtSyncLock = T("rte.ui.mon_cal.sync_lock", "SYNC: LOCK");
            _paramLabels[0] = T("rte.ui.mon_cal.amp", "AMP");
            _paramLabels[1] = T("rte.ui.mon_cal.freq", "FREQ");
            _paramLabels[2] = T("rte.ui.mon_cal.phase", "PHASE");

            GenerateStageWaveform(avoidPreviousTarget: false);
            RefreshCachedReadouts();
            StatusReadout = string.Empty;
        }

        private void RefreshCachedReadouts()
        {
            _paramCombinedTexts[0] = $"{_paramLabels[0]}: {AmpLabels[_playerAmpIdx]}";
            _paramCombinedTexts[1] = $"{_paramLabels[1]}: {FreqLabels[_playerFreqIdx]}";
            _paramCombinedTexts[2] = $"{_paramLabels[2]}: {PhaseLabels[_playerPhaseIdx]}";

            int currentChannel = Math.Min(TotalStages, _completedStages + 1);
            if (_cachedChannel != currentChannel)
            {
                _cachedChannel = currentChannel;
                _channelText = Tf("rte.ui.mon_cal.channel", "CH {0}/{1}", currentChannel, TotalStages);
            }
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
            RefreshCachedReadouts();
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
                _paramCombinedTexts[paramIndex] = $"{_paramLabels[paramIndex]}: {GetParamReadout(paramIndex)}";
                Context.Audio.PlaySwitchToggle();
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
            float thumbAspect = IsSpriteValid(_sliderThumbNone) && _sliderThumbNone!.SourceRect.Height > 0
                ? _sliderThumbNone.SourceRect.Width / (float)_sliderThumbNone.SourceRect.Height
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
            Color c = MinigameRenderHelpers.HeadingVanilla;
            return c == default ? FallbackVanillaTextColor : c;
        }

        private static bool IsSpriteValid(Sprite? sprite)
            => sprite?.Texture != null && !sprite.Texture.IsDisposed;

        public override void Draw(SpriteBatch sb, Rectangle canvasRect, Vector2 mousePos)
        {
            CableRenderHelpers.EnsureTextures();
            EnsureStylesResolved();

            GetLayout(canvasRect, out Rectangle scopeRect, out Rectangle controlsRect, out Rectangle confirmBtn);

            bool isLocked = IsWaveAligned();
            Color vanillaText = GetVanillaTextColor();

            MinigameRenderHelpers.DrawLeftText(
                sb,
                _txtHeader,
                new Vector2(canvasRect.X + S(6), canvasRect.Y + S(5)),
                vanillaText,
                0.65f * Scale);

            string statusText = isLocked ? _txtLocked : _txtTuning;
            float statusScale = 0.62f * Scale;
            float statusW = isLocked ? _lockedStatusW : _tuningStatusW;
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
                DrawParameterRow(sb, i, controlsRect, _paramCombinedTexts[i], isLocked, mousePos, vanillaText);
            }

            MinigameRenderHelpers.DrawActionButton(
                sb,
                confirmBtn,
                _txtConfirm,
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

            if (IsSpriteValid(_scanlineSprite))
            {
                DrawTiledSprite(sb, _scanlineSprite!, screen, Color.White * 0.22f);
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
            MinigameRenderHelpers.DrawLeftText(
                sb,
                _channelText,
                new Vector2(screen.X + S(4), screen.Y + S(1)),
                new Color(120, 175, 185, 225),
                hudScale);

            MinigameRenderHelpers.DrawLeftText(
                sb,
                _txtTgt,
                new Vector2(screen.X + S(38), screen.Y + S(1)),
                MinigameRenderHelpers.AmberAlert * 0.90f,
                hudScale);

            MinigameRenderHelpers.DrawLeftText(
                sb,
                _txtCal,
                new Vector2(screen.X + S(59), screen.Y + S(1)),
                isLocked ? MinigameRenderHelpers.NominalGreen : MinigameRenderHelpers.CyanTelemetry,
                hudScale);

            int syncPct = (int)MathF.Round(ComputeSyncRatio() * 100f);
            if (!isLocked)
            {
                syncPct = Math.Min(99, syncPct);
            }
            if (isLocked != _cachedSyncLocked || syncPct != _cachedSyncPct || MathF.Abs(hudScale - _cachedSyncScale) > 0.001f)
            {
                _cachedSyncLocked = isLocked;
                _cachedSyncPct = syncPct;
                _cachedSyncScale = hudScale;
                _syncText = isLocked ? _txtSyncLock : Tf("rte.ui.mon_cal.sync_pct", "SYNC: {0}%", syncPct);
                _syncTextW = MeasureTextWidth(_syncText, hudScale, fallbackWidth: S(46));
            }
            MinigameRenderHelpers.DrawLeftText(
                sb,
                _syncText,
                new Vector2(screen.Right - S(4) - _syncTextW, screen.Y + S(1)),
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

            const int steps = 64;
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
            CableRenderHelpers.DrawOscilloscopeTracePass(sb, targetPoints, Math.Max(3.2f, S(3.5f)), targetColor * 0.22f);
            CableRenderHelpers.DrawOscilloscopeTracePass(sb, targetPoints, Math.Max(1.4f, S(1.5f)), targetColor * 0.90f);

            for (int idx = 8; idx < steps; idx += 16)
            {
                CableRenderHelpers.DrawFilledCircle(sb, targetPoints[idx], S(1.7f), targetColor);
            }

            Color playerColor = isLocked ? MinigameRenderHelpers.NominalGreen : MinigameRenderHelpers.CyanTelemetry;
            Color playerOuterGlow = playerColor * 0.24f;
            Color playerInnerGlow = playerColor * 0.52f;
            Color playerHotCore = Color.Lerp(playerColor, Color.White, 0.55f);

            CableRenderHelpers.DrawOscilloscopeTracePass(sb, playerPoints, Math.Max(3.6f, S(4.0f)), playerOuterGlow);
            CableRenderHelpers.DrawOscilloscopeTracePass(sb, playerPoints, Math.Max(2.0f, S(2.2f)), playerInnerGlow);
            CableRenderHelpers.DrawOscilloscopeTracePass(sb, playerPoints, Math.Max(1.15f, S(1.25f)), playerHotCore);

            CableRenderHelpers.DrawFilledCircle(sb, targetPoints[steps], S(2.0f), targetColor * 0.45f);
            CableRenderHelpers.DrawFilledCircle(sb, targetPoints[steps], S(1.1f), targetColor);

            CableRenderHelpers.DrawFilledCircle(sb, playerPoints[steps], S(2.6f), playerOuterGlow);
            CableRenderHelpers.DrawFilledCircle(sb, playerPoints[steps], S(1.3f), Color.White);
        }

        private void DrawParameterRow(
            SpriteBatch sb,
            int paramIndex,
            Rectangle controlsRect,
            string combinedText,
            bool isLocked,
            Vector2 mousePos,
            Color vanillaText)
        {
            Rectangle track = _sliderTrackRects[paramIndex];
            Rectangle hitTrack = _sliderHitRects[paramIndex];

            int maxSteps = GetStepCount(paramIndex);
            int currentIdx = GetPlayerIndex(paramIndex);
            float ratio = maxSteps > 1 ? currentIdx / (float)(maxSteps - 1) : 0f;

            float textY = track.Center.Y - S(5.5f);
            Color textColor = isLocked ? MinigameRenderHelpers.NominalGreen : vanillaText;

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

            if (_sliderFrameIsSeeThrough && IsSpriteValid(_sliderFrameSprite))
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

            bool useHoverVisual = hovered && !isDragging;
            Sprite? thumbSprite = useHoverVisual ? _sliderThumbHover : _sliderThumbNone;
            Color thumbTint = useHoverVisual ? Color.White : new Color(235, 235, 235, 255);

            if (!DrawSpriteCenteredFit(sb, thumbSprite, thumbRect, thumbTint))
            {
                MinigameRenderHelpers.DrawPanelBox(sb, thumbRect, new Color(165, 165, 160, 255), new Color(18, 18, 18, 255), 1);
            }
        }

        private static bool DrawSliderFrameVanilla(SpriteBatch sb, Sprite? sprite, Rectangle dest, Color tint)
        {
            if (!IsSpriteValid(sprite) || dest.Width <= 0 || dest.Height <= 0)
            {
                return false;
            }

            Texture2D tex = sprite!.Texture!;
            Rectangle src = sprite.SourceRect;
            if (src.Width <= 0 || src.Height <= 0)
            {
                return false;
            }

            if (src.Width < 6 || src.Height < 6)
            {
                sb.Draw(tex, dest, src, tint);
                return true;
            }

            int capSrcW = Math.Clamp((int)MathF.Round(src.Height * 0.34f), 2, Math.Max(2, src.Width / 3));
            int midSrcW = src.Width - capSrcW * 2;
            float capScale = dest.Height / (float)Math.Max(1, src.Height);
            int capDstW = Math.Clamp((int)MathF.Round(capSrcW * capScale), 1, dest.Width / 2);
            int midDstW = dest.Width - capDstW * 2;

            int topSrcH = Math.Clamp((int)MathF.Round(src.Height * _slotSrcTopFrac), 1, src.Height - 3);
            int botSrcY = Math.Clamp((int)MathF.Round(src.Height * _slotSrcBotFrac), topSrcH + 2, src.Height - 1);
            int midSrcH = botSrcY - topSrcH;
            int botSrcH = src.Height - botSrcY;

            int midDstH = Math.Clamp((int)MathF.Round(dest.Height * _slotDstMidFrac), 2, Math.Max(2, dest.Height - 4));
            int topDstH = (dest.Height - midDstH) / 2;
            int botDstH = dest.Height - midDstH - topDstH;

            Span<int> sx = stackalloc int[3];
            Span<int> sw = stackalloc int[3];
            Span<int> dx = stackalloc int[3];
            Span<int> dw = stackalloc int[3];

            sx[0] = src.X; sx[1] = src.X + capSrcW; sx[2] = src.Right - capSrcW;
            sw[0] = capSrcW; sw[1] = midSrcW; sw[2] = capSrcW;
            dx[0] = dest.X; dx[1] = dest.X + capDstW; dx[2] = dest.X + capDstW + midDstW;
            dw[0] = capDstW; dw[1] = midDstW; dw[2] = capDstW;

            Span<int> sy = stackalloc int[3];
            Span<int> sh = stackalloc int[3];
            Span<int> dy = stackalloc int[3];
            Span<int> dh = stackalloc int[3];

            sy[0] = src.Y; sy[1] = src.Y + topSrcH; sy[2] = src.Y + botSrcY;
            sh[0] = topSrcH; sh[1] = midSrcH; sh[2] = botSrcH;
            dy[0] = dest.Y; dy[1] = dest.Y + topDstH; dy[2] = dest.Y + topDstH + midDstH;
            dh[0] = topDstH; dh[1] = midDstH; dh[2] = botDstH;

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

        private static bool DrawSpriteCenteredFit(SpriteBatch sb, Sprite? sprite, Rectangle destRect, Color tint)
        {
            if (!IsSpriteValid(sprite) || destRect.Width <= 0 || destRect.Height <= 0)
            {
                return false;
            }

            Texture2D tex = sprite!.Texture!;
            Rectangle src = sprite.SourceRect;
            if (src.Width <= 0 || src.Height <= 0)
            {
                return false;
            }

            float uniformScale = MathF.Min(destRect.Width / (float)src.Width, destRect.Height / (float)src.Height);
            var origin = new Vector2(src.Width * 0.5f, src.Height * 0.5f);
            var center = new Vector2(destRect.Center.X, destRect.Center.Y);
            sb.Draw(tex, center, src, tint, 0f, origin, uniformScale, SpriteEffects.None, 0f);
            return true;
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

        private static void EnsureStylesResolved()
        {
            GraphicsDevice? gd = GameMain.Instance?.GraphicsDevice;
            if (_stylesResolved && (gd == null || gd.IsDisposed || ReferenceEquals(_resolvedDevice, gd)))
            {
                return;
            }

            _resolvedDevice = gd;
            _stylesResolved = true;

            _sliderFrameStyle = null;
            _sliderThumbStyle = null;
            _sliderFrameIsSeeThrough = false;
            _sliderFrameSprite = null;
            _sliderThumbNone = null;
            _sliderThumbHover = null;

            _slotSrcTopFrac = FallbackSlotSrcTopFrac;
            _slotSrcBotFrac = FallbackSlotSrcBotFrac;
            _slotDstMidFrac = FallbackSlotDstMidFrac;

            ResolveSliderPair(PrimarySliderStyleName, isSeeThrough: false);
            if (_sliderFrameStyle != null)
            {
                _sliderFrameSprite = ResolveSprite(_sliderFrameStyle, preferHorizontal: true, GUIComponent.ComponentState.None);
                if (!IsSpriteValid(_sliderFrameSprite))
                {
                    _sliderFrameStyle = null;
                }
            }

            if (_sliderThumbStyle != null)
            {
                _sliderThumbNone = ResolveSprite(_sliderThumbStyle, preferHorizontal: true, GUIComponent.ComponentState.None);
                if (!IsSpriteValid(_sliderThumbNone))
                {
                    _sliderThumbStyle = null;
                }
            }

            if (_sliderFrameStyle == null || _sliderThumbStyle == null)
            {
                ResolveSliderPair(FallbackSliderStyleName, isSeeThrough: true);
                if (!IsSpriteValid(_sliderFrameSprite) && _sliderFrameStyle != null)
                {
                    _sliderFrameSprite = ResolveSprite(_sliderFrameStyle, preferHorizontal: true, GUIComponent.ComponentState.None);
                }
                if (!IsSpriteValid(_sliderThumbNone) && _sliderThumbStyle != null)
                {
                    _sliderThumbNone = ResolveSprite(_sliderThumbStyle, preferHorizontal: true, GUIComponent.ComponentState.None);
                }
            }

            if (IsSpriteValid(_sliderFrameSprite) &&
                TryDetectSlotVerticalBounds(_sliderFrameSprite!, out float detectedTop, out float detectedBot))
            {
                _slotSrcTopFrac = detectedTop;
                _slotSrcBotFrac = detectedBot;
                _slotDstMidFrac = Math.Min(detectedBot - detectedTop, SlotTargetHeightFrac);
            }

            _sliderThumbHover = ResolveSprite(
                _sliderThumbStyle,
                preferHorizontal: true,
                GUIComponent.ComponentState.Hover,
                GUIComponent.ComponentState.None,
                allowFallback: true);

            GUIComponentStyle? scanlineStyle = MinigameRenderHelpers.GetStyle(ScanlineStyleName);
            _scanlineSprite = ResolveSprite(scanlineStyle, preferHorizontal: true, GUIComponent.ComponentState.None);
        }

        internal static void ResetStaticCaches()
        {
            _resolvedDevice = null;
            _stylesResolved = false;
            _sliderFrameIsSeeThrough = false;
            _sliderFrameStyle = null;
            _sliderThumbStyle = null;
            _sliderFrameSprite = null;
            _sliderThumbNone = null;
            _sliderThumbHover = null;
            _scanlineSprite = null;
            _slotSrcTopFrac = FallbackSlotSrcTopFrac;
            _slotSrcBotFrac = FallbackSlotSrcBotFrac;
            _slotDstMidFrac = FallbackSlotDstMidFrac;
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
            catch (Exception ex)
            {
                ModLog.Warn($"MonitorCalibrateSensorsMinigame: failed to detect slider slot bounds: {ex.Message}");
                return false;
            }
        }

        private static void ResolveSliderPair(string parentName, bool isSeeThrough)
        {
            GUIComponentStyle? parent = MinigameRenderHelpers.GetStyle(parentName);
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
            Sprite? sprite = ResolveSprite(style, preferHorizontal: true, GUIComponent.ComponentState.None);
            if (!IsSpriteValid(sprite) || sprite!.SourceRect.Height <= 0)
            {
                return false;
            }

            float aspect = sprite.SourceRect.Width / (float)sprite.SourceRect.Height;
            return aspect >= minAspect && aspect <= maxAspect;
        }

        private static GUIComponentStyle? FindChildByAspect(GUIComponentStyle parent, float minAspect, float maxAspect)
        {
            if (parent.ChildStyles == null)
            {
                return null;
            }

            foreach (GUIComponentStyle? child in parent.ChildStyles.Values)
            {
                if (child != null && HasSpriteMatchingAspect(child, minAspect, maxAspect))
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
            for (int i = 0; i < candidates.Length; i++)
            {
                string candidate = candidates[i];
                GUIComponentStyle? found = null;
                if (parent.ChildStyles != null)
                {
                    parent.ChildStyles.TryGetValue(candidate.ToIdentifier(), out found);
                }
                found ??= MinigameRenderHelpers.GetStyle($"{parentName}.{candidate}");

                if (found != null && HasSpriteMatchingAspect(found, minAspect, maxAspect))
                {
                    return found;
                }
            }

            return null;
        }

        private static Sprite? ResolveSprite(
            GUIComponentStyle? style,
            bool preferHorizontal,
            GUIComponent.ComponentState primaryState,
            GUIComponent.ComponentState fallbackState = GUIComponent.ComponentState.None,
            bool allowFallback = false)
        {
            if (style == null)
            {
                return null;
            }

            Sprite? found = FindBestSpriteInState(style, primaryState, preferHorizontal);
            if (found != null)
            {
                return found;
            }

            if (allowFallback && fallbackState != primaryState)
            {
                return FindBestSpriteInState(style, fallbackState, preferHorizontal);
            }

            return null;
        }

        private static Sprite? FindBestSpriteInState(
            GUIComponentStyle style,
            GUIComponent.ComponentState state,
            bool preferHorizontal)
        {
            if (style.Sprites != null &&
                style.Sprites.TryGetValue(state, out var list) &&
                list != null)
            {
                Sprite? best = null;
                for (int i = 0; i < list.Count; i++)
                {
                    Sprite? candidate = list[i]?.Sprite;
                    if (!IsSpriteValid(candidate))
                    {
                        continue;
                    }

                    Rectangle src = candidate!.SourceRect;
                    bool aspectMatches = preferHorizontal ? src.Width > src.Height : src.Height > src.Width;
                    if (aspectMatches)
                    {
                        return candidate;
                    }

                    best ??= candidate;
                }

                if (best != null)
                {
                    return best;
                }
            }

            Sprite? direct = TryGetStyleSpriteSafe(style, state);
            return IsSpriteValid(direct) ? direct : null;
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

        private static float MeasureTextWidth(string text, float scale, float fallbackWidth)
        {
            float w = MinigameRenderHelpers.MeasureSmallText(text, scale).X;
            return w > 0f ? w : fallbackWidth;
        }

        private void GetLayout(
            Rectangle canvas,
            out Rectangle scopeRect,
            out Rectangle controlsRect,
            out Rectangle confirmBtn)
        {
            if (canvas == _lastLayoutCanvas && MathF.Abs(Scale - _lastLayoutScale) < 0.001f)
            {
                scopeRect = _cachedScopeRect;
                controlsRect = _cachedControlsRect;
                confirmBtn = _cachedConfirmBtn;
                return;
            }

            _lastLayoutCanvas = canvas;
            _lastLayoutScale = Scale;

            float statusScale = 0.62f * Scale;
            _lockedStatusW = MeasureTextWidth(_txtLocked, statusScale, fallbackWidth: S(44));
            _tuningStatusW = MeasureTextWidth(_txtTuning, statusScale, fallbackWidth: S(44));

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
            _cachedScopeRect = scopeRect;
            _cachedControlsRect = controlsRect;
            _cachedConfirmBtn = confirmBtn;
        }
    }
}
#endif