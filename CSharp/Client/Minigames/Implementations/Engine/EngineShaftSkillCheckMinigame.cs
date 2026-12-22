#if CLIENT
using System;
using Barotrauma;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Input;
using RepairTasksEvolved.Client.UI;
using RepairTasksEvolved.Config;

namespace RepairTasksEvolved.Client.Minigames.Implementations.Engine
{
    public sealed class EngineShaftSkillCheckMinigame : RepairMinigameBase
    {
        private const int RequiredLocks = ModBalanceConfig.Minigames.EngineShaft.RequiredLocks;
        private const int MaxSparks = 32;

        private readonly CableRenderHelpers.SparkParticle[] _sparks = new CableRenderHelpers.SparkParticle[MaxSparks];

        private Rectangle _lastCanvasRect = Rectangle.Empty;
        private float _lastLayoutScale = -1f;
        private Rectangle _cachedHousingRect = Rectangle.Empty;
        private Rectangle _cachedEngageBtn = Rectangle.Empty;

        private string _txtEngageReady = string.Empty;
        private string _txtInputHint = string.Empty;
        private int _lastStatusLocks = -1;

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
            CableRenderHelpers.EnsureTextures();

            _locksCompleted = 0;
            _cursorPos = 0.08f;
            _direction = 1;
            _hitFlashTimer = 0f;
            _lastLockNormPos = 0.5f;
            _shaftScrollPhase = 0f;
            _animTime = 0f;

            _lastCanvasRect = Rectangle.Empty;
            _lastLayoutScale = -1f;
            _cachedHousingRect = Rectangle.Empty;
            _cachedEngageBtn = Rectangle.Empty;

            _txtEngageReady = T("rte.ui.eng_shaft.engage_ready", "COUPLE");
            _txtInputHint = T("rte.ui.eng_shaft.hint", "[SPACE] / CLICK: COUPLE");
            _lastStatusLocks = -1;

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

        private bool IsCursorInTargetZone() => MathF.Abs(_cursorPos - _targetCenter) <= _targetHalfWidth;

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
            if (IsEndingTransition) return;

            float stageMultiplier = 1f + (_locksCompleted * ModBalanceConfig.Minigames.EngineShaft.StageSpeedMultiplierStep);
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
        }

        public override void OnMouseDown(MinigameMouseButton button, Vector2 mousePos, Rectangle canvasRect)
        {
            if (button != MinigameMouseButton.Left) return;

            UpdateLayout(canvasRect);
            if (_cachedEngageBtn.Contains(mousePos) || _cachedHousingRect.Contains(mousePos))
            {
                AttemptCouplingLock();
            }
        }

        public override void OnKeyDown(Keys key)
        {
            if (key == Keys.Space)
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
            if (IsEndingTransition) return;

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
                    TriggerSuccessTransition(0.54f, playAudio: true);
                    return;
                }

                _direction = -_direction;
                PickNextTargetZone();
                UpdateStatusReadout();
            }
            else
            {
                SpawnLockSparks(_cursorPos, 14, VanillaUiTheme.CriticalRed);
                TriggerFailureTransition(0.46f, playAudio: true);
            }
        }

        private void UpdateStatusReadout()
        {
            if (_locksCompleted == _lastStatusLocks) return;

            _lastStatusLocks = _locksCompleted;
            StatusReadout = Tf("rte.ui.eng_shaft.status", "LOCKS: {0}/{1}", _locksCompleted, RequiredLocks);
        }

        public override void Draw(SpriteBatch sb, Rectangle canvasRect, Vector2 mousePos)
        {
            CableRenderHelpers.EnsureTextures();
            UpdateLayout(canvasRect);
            ResolvePendingSparks();

            bool inZone = IsCursorInTargetZone();

            // 1. Carcaça mecânica principal no topo (sem faixa desperdiçada acima)
            Vector2 jitter = Context.MotionTracker.MechanicalJitterPixels * (0.35f * (1f - 0.5f * Context.EffectiveSkillFactor));
            float recoilY = _hitFlashTimer > 0f
                ? MathF.Sin((_hitFlashTimer / 0.34f) * MathHelper.Pi) * S(1.6f)
                : 0f;

            var jitteredHousing = new Rectangle(
                _cachedHousingRect.X + (int)MathF.Round(jitter.X),
                _cachedHousingRect.Y + (int)MathF.Round(jitter.Y + recoilY),
                _cachedHousingRect.Width,
                _cachedHousingRect.Height);

            Color housingBorder = _hitFlashTimer > 0f
                ? MinigameRenderHelpers.NominalGreen
                : (inZone ? MinigameRenderHelpers.CyanTelemetry : MinigameRenderHelpers.BorderSteel);

            MinigameRenderHelpers.DrawPanelBox(sb, jitteredHousing, VanillaUiTheme.ChassisSurface, housingBorder, 2);
            CableRenderHelpers.DrawSimpleCornerBolts(sb, jitteredHousing, Si(6), S(2.1f));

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
                VanillaUiTheme.RecessSurface,
                VanillaUiTheme.BorderSteel,
                1);

            // Fundo escuro limpo do trilho
            GUI.DrawRectangle(sb, trackRect, VanillaUiTheme.RecessSurface, isFilled: true);

            // Escala Vernier externa (acima e abaixo do trilho)
            DrawVernierScale(sb, jitteredHousing, trackRect);

            // Janela alvo verde simplificada
            DrawTargetSplineWindow(sb, trackRect, inZone);

            // Cursor da chaveta
            DrawCouplingKeyCursor(sb, trackRect, inZone);

            // Efeitos de impacto ao travar
            DrawLockEffects(sb, trackRect);

            // 2. Barra inferior estilo Reator: barramento de LEDs distribuídos + dica [ESPAÇO] | VerticalLine | módulo ACOPLAR à direita
            int dockLeft = _cachedHousingRect.X + Si(2);
            int divX = _cachedEngageBtn.Left - Si(8);
            int dockW = divX - dockLeft - Si(10);
            if (dockW > Si(64))
            {
                int frameTop = VanillaUiTheme.PowerModuleFrameTopY(_cachedEngageBtn, Scale);
                int frameH = VanillaUiTheme.PowerModuleFrameSize(Scale);
                MinigameRenderHelpers.DrawVanillaDivider(sb, new Rectangle(divX, frameTop, 2, frameH), vertical: true);

                int bulbSize = Math.Max(Si(16), Si(18));
                float infoMaxW = Math.Max(40f, dockW);
                Vector2 hintSz = VanillaUiTheme.MeasureText(_txtInputHint, UiFontRole.Caption, Scale, infoMaxW);
                float lineGap = Math.Max(6f, 7f * Scale);
                float stackH = bulbSize + lineGap + hintSz.Y;
                int bulbY = (int)MathF.Round(VanillaUiTheme.PowerModuleButtonCenterY(_cachedEngageBtn, Scale) - stackH * 0.5f);

                // Distribui os LEDs ao longo da largura esquerda conectados por um barramento horizontal.
                int spanW = Math.Max(bulbSize, dockW - bulbSize);
                int stepX = RequiredLocks > 1 ? spanW / (RequiredLocks - 1) : 0;
                int railY = bulbY + bulbSize / 2;
                int railStartX = dockLeft + bulbSize / 2;
                int railEndX = dockLeft + stepX * (RequiredLocks - 1) + bulbSize / 2;
                if (railEndX > railStartX)
                {
                    GUI.DrawRectangle(sb, new Rectangle(railStartX, railY - 1, railEndX - railStartX, 3), VanillaUiTheme.BorderSubtle, isFilled: true);
                    if (_locksCompleted > 0)
                    {
                        int litIdx = Math.Min(RequiredLocks - 1, _locksCompleted - 1);
                        int litEndX = dockLeft + stepX * litIdx + bulbSize / 2;
                        if (litEndX > railStartX)
                        {
                            GUI.DrawRectangle(sb, new Rectangle(railStartX, railY - 1, litEndX - railStartX, 3), VanillaUiTheme.NominalGreen * 0.85f, isFilled: true);
                        }
                    }
                }

                for (int i = 0; i < RequiredLocks; i++)
                {
                    bool locked = i < _locksCompleted;
                    var bulbRect = new Rectangle(dockLeft + i * stepX, bulbY, bulbSize, bulbSize);
                    DrawVanillaDeviceBulb(sb, bulbRect, locked);
                }

                VanillaUiTheme.DrawLeftText(
                    sb,
                    _txtInputHint,
                    new Vector2(dockLeft, bulbY + bulbSize + lineGap),
                    VanillaUiTheme.TextDim,
                    UiFontRole.Caption,
                    Scale,
                    infoMaxW,
                    shadow: true);
            }

            // 3. Módulo PowerButton estilo Reator vanilla (ancorado à direita, texto curto fixo)
            MinigameRenderHelpers.DrawPowerButtonModule(
                sb,
                _cachedEngageBtn,
                _txtEngageReady,
                mousePos,
                Scale,
                indicatorLit: inZone,
                out _,
                indicatorStyleName: "IndicatorLightGreen",
                enabled: !IsEndingTransition,
                alignRight: true,
                autoFitWidth: true);
        }

        private static void DrawVanillaDeviceBulb(SpriteBatch sb, Rectangle destRect, bool isLit)
        {
            if (destRect.Width <= 0 || destRect.Height <= 0) return;

            GUIComponent.ComponentState state = isLit
                ? GUIComponent.ComponentState.Selected
                : GUIComponent.ComponentState.None;

            if (!MinigameRenderHelpers.DrawStyleSpriteFit(sb, "IndicatorLightGreen", destRect, state, Color.White))
            {
                float sizePx = Math.Min(destRect.Width, destRect.Height);
                Color fallbackCol = isLit ? MinigameRenderHelpers.NominalGreen : new Color(90, 98, 106, 255);
                MinigameRenderHelpers.DrawStatusLed(sb, destRect.Center.ToVector2(), sizePx * 0.28f, fallbackCol, lit: isLit);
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
            GUI.DrawRectangle(sb, new Rectangle(shaftRect.X, shaftRect.Y + Si(2), shaftRect.Width, sheenH), new Color(34, 45, 54, 150), isFilled: true);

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
            int topStart = trackRect.Y - Si(3);
            int botStart = trackRect.Bottom + Si(3);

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

                GUI.DrawLine(sb, new Vector2(tx, Math.Max(housing.Y + 3, topStart - tickLen)), new Vector2(tx, topStart), tickCol, 1);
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

            GUI.DrawRectangle(sb, zoneRect, greenMain * (inZone ? 0.34f : 0.22f), isFilled: true);

            int capH = Math.Max(2, Si(3));
            GUI.DrawRectangle(sb, new Rectangle(zoneRect.X, zoneRect.Y, zoneRect.Width, capH), greenMain, isFilled: true);
            GUI.DrawRectangle(sb, new Rectangle(zoneRect.X, zoneRect.Bottom - capH, zoneRect.Width, capH), greenMain, isFilled: true);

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
            var keyRect = new Rectangle(cursorCenterX - keyW / 2, trackRect.Y - extendY, keyW, trackRect.Height + extendY * 2);

            GUI.DrawRectangle(sb, keyRect, keyColor, isFilled: true);
            GUI.DrawRectangle(sb, keyRect, new Color(12, 16, 20, 230), isFilled: false);

            // Linha central branca de precisão
            GUI.DrawLine(sb, new Vector2(cursorCenterX, keyRect.Y + 1), new Vector2(cursorCenterX, keyRect.Bottom - 1), Color.White, 1);
        }

        private void DrawLockEffects(SpriteBatch sb, Rectangle trackRect)
        {
            if (_hitFlashTimer > 0f)
            {
                float progress = 1f - Math.Clamp(_hitFlashTimer / 0.34f, 0f, 1f);
                float alpha = (1f - progress) * 0.55f;
                int lockX = (int)MathF.Round(trackRect.X + _lastLockNormPos * trackRect.Width);
                var center = new Vector2(lockX, trackRect.Center.Y);

                float radius = S(5f) + progress * S(24f);
                CableRenderHelpers.DrawFilledCircle(sb, center, radius, MinigameRenderHelpers.NominalGreen * (alpha * 0.35f));
                CableRenderHelpers.DrawFilledCircle(sb, center, radius * 0.45f, Color.White * (alpha * 0.55f));
            }

            for (int i = 0; i < MaxSparks; i++)
            {
                if (_sparks[i].Life <= 0f || _sparks[i].Position.X <= -9000f) continue;

                float alpha = Math.Clamp(_sparks[i].Life / Math.Max(0.01f, _sparks[i].MaxLife), 0f, 1f);
                float radius = S(1.8f) * alpha + 0.7f;
                CableRenderHelpers.DrawFilledCircle(sb, _sparks[i].Position, radius, _sparks[i].Color * alpha);
            }
        }

        private void SpawnLockSparks(float normPos, int count, Color? sparkColor = null)
        {
            bool hasLayout = _lastCanvasRect != Rectangle.Empty;
            Vector2 origin;
            if (hasLayout)
            {
                int trackPadX = Si(14);
                int trackWidth = Math.Max(24, _cachedHousingRect.Width - trackPadX * 2);
                origin = new Vector2(_cachedHousingRect.X + trackPadX + Math.Clamp(normPos, 0f, 1f) * trackWidth, _cachedHousingRect.Center.Y);
            }
            else
            {
                origin = new Vector2(-10000f - normPos, 0f);
            }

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

                    _sparks[i] = new CableRenderHelpers.SparkParticle
                    {
                        Position = origin,
                        Velocity = new Vector2((float)Math.Cos(angle) * speed, (float)Math.Sin(angle) * speed),
                        Life = life,
                        MaxLife = life,
                        Color = Color.Lerp(sparkColor ?? MinigameRenderHelpers.NominalGreen, Color.White, 0.35f)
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
                    if (_sparks[i].Position.X <= -9000f) continue;

                    _sparks[i].Life -= deltaTime;
                    _sparks[i].Position += _sparks[i].Velocity * deltaTime;
                    _sparks[i].Velocity.Y += 220f * deltaTime;
                    _sparks[i].Velocity *= 0.95f;
                }
            }
        }

        private void ResolvePendingSparks()
        {
            int trackPadX = Si(14);
            int trackWidth = Math.Max(24, _cachedHousingRect.Width - trackPadX * 2);
            int trackCenterY = _cachedHousingRect.Center.Y;

            for (int i = 0; i < MaxSparks; i++)
            {
                if (_sparks[i].Life > 0f && _sparks[i].Position.X <= -9000f)
                {
                    float norm = Math.Clamp(-_sparks[i].Position.X - 10000f, 0f, 1f);
                    float sx = _cachedHousingRect.X + trackPadX + norm * trackWidth;
                    _sparks[i].Position = new Vector2(sx, trackCenterY);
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

            int padX = VanillaUiTheme.StandardPadding(Scale);
            int topOffset = Si(8);
            int moduleH = VanillaUiTheme.PowerModuleHeight(Scale);
            int moduleW = VanillaUiTheme.PowerModuleWidth(Scale);
            int gapY = Si(8);
            int bottomReserve = moduleH + gapY + Si(4);

            _cachedHousingRect = new Rectangle(
                canvas.X + padX,
                canvas.Y + topOffset,
                canvas.Width - padX * 2,
                Math.Max(Si(62), canvas.Height - topOffset - bottomReserve));

            _cachedEngageBtn = new Rectangle(
                canvas.Right - padX - moduleW,
                canvas.Bottom - moduleH - Si(4),
                moduleW,
                moduleH);
        }
    }
}
#endif
