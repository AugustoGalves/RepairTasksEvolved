#if CLIENT
using System;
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

        private int _locksCompleted;
        private float _cursorPos;
        private int _direction;
        private float _targetCenter;
        private float _targetHalfWidth;
        private float _sweepSpeed;
        private float _hitFlashTimer;

        protected override void OnInitialize()
        {
            _locksCompleted = 0;
            _cursorPos = 0.08f;
            _direction = 1;
            _hitFlashTimer = 0f;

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
            if (_hitFlashTimer > 0f)
            {
                _hitFlashTimer = Math.Max(0f, _hitFlashTimer - deltaTime);
            }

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
                _locksCompleted++;
                _hitFlashTimer = 0.28f;
                Context.Audio.PlayTorqueClick();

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
            GetLayout(canvasRect, out Rectangle housingRect, out Rectangle engageBtn);

            // 1. Painel superior de telemetria + LEDs de estágio
            var topStrip = new Rectangle(canvasRect.X + Si(8), canvasRect.Y + Si(6), canvasRect.Width - Si(16), Si(22));
            MinigameRenderHelpers.DrawPanelBox(sb, topStrip, MinigameRenderHelpers.ChassisHeader, MinigameRenderHelpers.BorderSteel, 1);

            MinigameRenderHelpers.DrawLeftText(
                sb,
                T("rte.ui.eng_shaft.header", "DRIVE SHAFT COUPLING"),
                new Vector2(topStrip.X + S(7), topStrip.Y + S(5)),
                MinigameRenderHelpers.TextMuted,
                0.62f * Scale);

            int pipW = Si(11);
            int pipH = Si(10);
            int pipGap = Si(3);
            int totalPipW = RequiredLocks * pipW + (RequiredLocks - 1) * pipGap;
            int pipStartX = topStrip.Right - Si(7) - totalPipW;
            int pipY = topStrip.Center.Y - pipH / 2;

            for (int i = 0; i < RequiredLocks; i++)
            {
                bool locked = i < _locksCompleted;
                var pipRect = new Rectangle(pipStartX + i * (pipW + pipGap), pipY, pipW, pipH);
                Color pipFill = locked ? MinigameRenderHelpers.NominalGreen : MinigameRenderHelpers.RecessBg;
                Color pipBorder = locked ? MinigameRenderHelpers.NominalGreen : MinigameRenderHelpers.BorderSteel;
                MinigameRenderHelpers.DrawPanelBox(sb, pipRect, pipFill, pipBorder, 1);
            }

            // 2. Calha óptica principal do eixo (com micro-vibração mecânica do submarino)
            Vector2 jitter = Context.MotionTracker.MechanicalJitterPixels * (0.35f * (1f - 0.5f * Context.EffectiveSkillFactor));
            var jitteredHousing = new Rectangle(
                housingRect.X + (int)MathF.Round(jitter.X),
                housingRect.Y + (int)MathF.Round(jitter.Y),
                housingRect.Width,
                housingRect.Height);

            bool inZone = IsCursorInTargetZone();
            Color housingBorder = _hitFlashTimer > 0f
                ? MinigameRenderHelpers.NominalGreen
                : (inZone ? MinigameRenderHelpers.CyanTelemetry : MinigameRenderHelpers.BorderSteel);

            MinigameRenderHelpers.DrawPanelBox(sb, jitteredHousing, MinigameRenderHelpers.RecessBg, housingBorder, 2);

            // Trilho interno do eixo
            int trackPadX = Si(10);
            int trackPadY = Si(12);
            var trackRect = new Rectangle(
                jitteredHousing.X + trackPadX,
                jitteredHousing.Y + trackPadY,
                Math.Max(20, jitteredHousing.Width - trackPadX * 2),
                Math.Max(18, jitteredHousing.Height - trackPadY * 2));

            GUI.DrawRectangle(sb, trackRect, new Color(14, 20, 24, 255), isFilled: true);
            GUI.DrawRectangle(sb, trackRect, MinigameRenderHelpers.BorderSteel * 0.65f, isFilled: false);

            // Escala vernier superior e inferior
            for (int tick = 0; tick <= 20; tick++)
            {
                float t = tick / 20f;
                int tx = (int)MathF.Round(trackRect.X + t * trackRect.Width);
                bool major = tick % 5 == 0;
                int tickLen = major ? Si(6) : Si(3);
                Color tickCol = major ? MinigameRenderHelpers.TextMuted : MinigameRenderHelpers.BorderSteel;

                GUI.DrawLine(sb, new Vector2(tx, jitteredHousing.Y + 2), new Vector2(tx, jitteredHousing.Y + 2 + tickLen), tickCol, 1);
                GUI.DrawLine(sb, new Vector2(tx, jitteredHousing.Bottom - 2 - tickLen), new Vector2(tx, jitteredHousing.Bottom - 2), tickCol, 1);
            }

            // Janela alvo de acoplamento (Verde)
            float zoneMin = Math.Clamp(_targetCenter - _targetHalfWidth, 0f, 1f);
            float zoneMax = Math.Clamp(_targetCenter + _targetHalfWidth, 0f, 1f);
            int zoneX = (int)MathF.Round(trackRect.X + zoneMin * trackRect.Width);
            int zoneW = Math.Max(6, (int)MathF.Round((zoneMax - zoneMin) * trackRect.Width));
            var zoneRect = new Rectangle(zoneX, trackRect.Y + 1, zoneW, trackRect.Height - 2);

            GUI.DrawRectangle(sb, zoneRect, MinigameRenderHelpers.NominalGreen * 0.28f, isFilled: true);
            GUI.DrawRectangle(sb, new Rectangle(zoneRect.X, zoneRect.Y, zoneRect.Width, Si(3)), MinigameRenderHelpers.NominalGreen, isFilled: true);
            GUI.DrawRectangle(sb, new Rectangle(zoneRect.X, zoneRect.Bottom - Si(3), zoneRect.Width, Si(3)), MinigameRenderHelpers.NominalGreen, isFilled: true);

            // Linha central de precisão dentro da janela alvo
            int targetCenterX = (int)MathF.Round(trackRect.X + _targetCenter * trackRect.Width);
            GUI.DrawLine(sb, new Vector2(targetCenterX, trackRect.Y + 2), new Vector2(targetCenterX, trackRect.Bottom - 2), MinigameRenderHelpers.NominalGreen * 0.85f, 1);

            // Cursor da chaveta do eixo
            int cursorCenterX = (int)MathF.Round(trackRect.X + _cursorPos * trackRect.Width);
            int keyW = Si(8);
            var keyRect = new Rectangle(cursorCenterX - keyW / 2, trackRect.Y - Si(3), keyW, trackRect.Height + Si(6));
            Color keyColor = inZone ? MinigameRenderHelpers.NominalGreen : MinigameRenderHelpers.AmberAlert;

            GUI.DrawRectangle(sb, keyRect, keyColor, isFilled: true);
            GUI.DrawRectangle(sb, keyRect, Color.Black * 0.7f, isFilled: false);
            GUI.DrawLine(sb, new Vector2(cursorCenterX, keyRect.Y + 1), new Vector2(cursorCenterX, keyRect.Bottom - 1), Color.White, 1);

            // 3. Barra de progresso de sincronização
            var stageBar = new Rectangle(canvasRect.X + Si(8), housingRect.Bottom + Si(6), canvasRect.Width - Si(16), Si(12));
            float progressNorm = (float)_locksCompleted / RequiredLocks;
            MinigameRenderHelpers.DrawLinearGauge(sb, stageBar, progressNorm, null, null, MinigameRenderHelpers.NominalGreen, vertical: false);

            // 4. Botão industrial de engate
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

        private void GetLayout(Rectangle canvas, out Rectangle housingRect, out Rectangle engageBtn)
        {
            int padX = Si(8);
            int topOffset = Si(33);
            int bottomReserve = Si(46);

            housingRect = new Rectangle(
                canvas.X + padX,
                canvas.Y + topOffset,
                canvas.Width - padX * 2,
                Math.Max(Si(44), canvas.Height - topOffset - bottomReserve));

            engageBtn = new Rectangle(
                canvas.X + padX,
                canvas.Bottom - Si(25),
                canvas.Width - padX * 2,
                Si(21));
        }
    }
}
#endif