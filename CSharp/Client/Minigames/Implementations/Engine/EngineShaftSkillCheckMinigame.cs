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
        private const int MaxFaults = 3;

        private enum FeedbackKind
        {
            None,
            Hit,
            GreatHit,
            Miss
        }

        private enum TerminalState
        {
            Running,
            Succeeded,
            Failed
        }

        private int _requiredHits;
        private int _hitsCompleted;
        private int _faultCount;

        private float _needleAngleDeg;
        private float _angularSpeedDegPerSec;
        private int _direction;

        private float _zoneStartDeg;
        private float _zoneWidthDeg;
        private bool _enteredCurrentZone;

        private float _inputCooldownTimer;
        private float _feedbackTimer;
        private FeedbackKind _feedbackKind;
        private float _missShakeTimer;

        private TerminalState _terminalState;
        private float _terminalTimer;

        protected override void OnInitialize()
        {
            _requiredHits = Context.EffectiveSkillFactor >= 0.70f ? 4 : 5;
            _hitsCompleted = 0;
            _faultCount = 0;

            _needleAngleDeg = (float)(Rng.NextDouble() * 360.0);
            _direction = Rng.Next(2) == 0 ? 1 : -1;

            float baseSpeed = MathHelper.Lerp(232f, 184f, Context.EffectiveSkillFactor);
            _angularSpeedDegPerSec = baseSpeed;

            _zoneWidthDeg = MathHelper.Lerp(44f, 60f, Context.EffectiveSkillFactor);
            _enteredCurrentZone = false;

            _inputCooldownTimer = 0.12f;
            _feedbackTimer = 0f;
            _feedbackKind = FeedbackKind.None;
            _missShakeTimer = 0f;

            _terminalState = TerminalState.Running;
            _terminalTimer = 0f;

            PickNextTargetZone(initial: true);
            UpdateStatusReadout();
        }

        private void PickNextTargetZone(bool initial = false)
        {
            float baseWidth = MathHelper.Lerp(44f, 60f, Context.EffectiveSkillFactor);
            float instabilityShrink = Context.SubmarineInstability * 6f;
            _zoneWidthDeg = Math.Clamp(baseWidth - instabilityShrink, 38f, 62f);

            float minLeadDeg = initial ? 105f : 115f;
            float randomSpanDeg = 165f;
            float offset = minLeadDeg + (float)(Rng.NextDouble() * randomSpanDeg);

            _zoneStartDeg = WrapAngleDegrees(_needleAngleDeg + _direction * offset);
            _enteredCurrentZone = false;
        }

        public override void Update(float deltaTime, Rectangle canvasRect, Vector2 mousePos)
        {
            if (_feedbackTimer > 0f)
            {
                _feedbackTimer = Math.Max(0f, _feedbackTimer - deltaTime);
                if (_feedbackTimer <= 0f)
                {
                    _feedbackKind = FeedbackKind.None;
                }
            }

            if (_missShakeTimer > 0f)
            {
                _missShakeTimer = Math.Max(0f, _missShakeTimer - deltaTime);
            }

            if (_inputCooldownTimer > 0f)
            {
                _inputCooldownTimer = Math.Max(0f, _inputCooldownTimer - deltaTime);
            }

            if (_terminalState != TerminalState.Running)
            {
                _terminalTimer += deltaTime;
                if (_terminalTimer >= 0.35f)
                {
                    if (_terminalState == TerminalState.Succeeded)
                    {
                        CompleteSuccess();
                    }
                    else
                    {
                        CompleteFailure();
                    }
                }
                return;
            }

            float motionBoost = Context.SubmarineInstability * 38f;
            float currentSpeed = _angularSpeedDegPerSec + motionBoost;

            float prevOffsetFromStart = WrapAngleDegrees(_needleAngleDeg - _zoneStartDeg);
            float zoneEndDeg = WrapAngleDegrees(_zoneStartDeg + _zoneWidthDeg);
            float prevDistFromEnd = WrapAngleDegrees(zoneEndDeg - _needleAngleDeg);

            _needleAngleDeg = WrapAngleDegrees(_needleAngleDeg + currentSpeed * _direction * deltaTime);

            if (_direction > 0)
            {
                float newOffsetFromStart = WrapAngleDegrees(_needleAngleDeg - _zoneStartDeg);
                if (newOffsetFromStart <= _zoneWidthDeg)
                {
                    _enteredCurrentZone = true;
                }
                else if (_enteredCurrentZone)
                {
                    RegisterMiss();
                }
                else if (prevOffsetFromStart > 180f && newOffsetFromStart > _zoneWidthDeg && newOffsetFromStart < 180f)
                {
                    RegisterMiss();
                }
            }
            else
            {
                float newDistFromEnd = WrapAngleDegrees(zoneEndDeg - _needleAngleDeg);
                if (newDistFromEnd <= _zoneWidthDeg)
                {
                    _enteredCurrentZone = true;
                }
                else if (_enteredCurrentZone)
                {
                    RegisterMiss();
                }
                else if (prevDistFromEnd > 180f && newDistFromEnd > _zoneWidthDeg && newDistFromEnd < 180f)
                {
                    RegisterMiss();
                }
            }
        }

        public override void OnMouseDown(MinigameMouseButton button, Vector2 mousePos, Rectangle canvasRect)
        {
            if (button != MinigameMouseButton.Left)
            {
                return;
            }

            TriggerSkillCheck();
        }

        public override void OnKeyDown(Keys key)
        {
            if (key == Keys.Space)
            {
                TriggerSkillCheck();
            }
        }

        private void TriggerSkillCheck()
        {
            if (_terminalState != TerminalState.Running || _inputCooldownTimer > 0f)
            {
                return;
            }

            _inputCooldownTimer = 0.08f;

            float offset = WrapAngleDegrees(_needleAngleDeg - _zoneStartDeg);
            if (offset <= _zoneWidthDeg)
            {
                float coreStart = _zoneWidthDeg * 0.35f;
                float coreEnd = _zoneWidthDeg * 0.65f;
                bool isGreat = offset >= coreStart && offset <= coreEnd;
                RegisterHit(isGreat);
            }
            else
            {
                RegisterMiss();
            }
        }

        private void RegisterHit(bool isGreat)
        {
            _hitsCompleted = Math.Min(_requiredHits, _hitsCompleted + 1);
            _feedbackKind = isGreat ? FeedbackKind.GreatHit : FeedbackKind.Hit;
            _feedbackTimer = 0.42f;

            Context.Audio.PlayTorqueClick();
            Context.Audio.PlayBeepSuccess();

            if (_hitsCompleted >= _requiredHits)
            {
                _terminalState = TerminalState.Succeeded;
                _terminalTimer = 0f;
                StatusReadout = T("rte.ui.eng_check.complete", "SHAFT ALIGNED [OK]");
                return;
            }

            if (_hitsCompleted % 2 == 0)
            {
                _direction = -_direction;
            }

            PickNextTargetZone();
            UpdateStatusReadout();
        }

        private void RegisterMiss()
        {
            _faultCount++;
            _hitsCompleted = Math.Max(0, _hitsCompleted - 1);
            _feedbackKind = FeedbackKind.Miss;
            _feedbackTimer = 0.48f;
            _missShakeTimer = 0.25f;

            Context.Audio.PlayBuzzError();

            if (_faultCount >= MaxFaults)
            {
                _terminalState = TerminalState.Failed;
                _terminalTimer = 0f;
                StatusReadout = T("rte.ui.eng_check.failed", "ALIGNMENT FAILED");
                return;
            }

            PickNextTargetZone();
            UpdateStatusReadout();
        }

        private void UpdateStatusReadout()
        {
            StatusReadout = Tf(
                "rte.ui.eng_check.status",
                "ALIGN: {0}/{1} | FAULTS: {2}/{3}",
                _hitsCompleted,
                _requiredHits,
                _faultCount,
                MaxFaults);
        }

        public override void Draw(SpriteBatch sb, Rectangle canvasRect, Vector2 mousePos)
        {
            Vector2 jitter = Context.SubmarineInstability > 0.5f
                ? Context.MotionTracker.MechanicalJitterPixels * 0.30f
                : Vector2.Zero;

            if (_missShakeTimer > 0f)
            {
                float shakeAmp = S(4.5f) * (_missShakeTimer / 0.25f);
                jitter.X += MathF.Sin(_missShakeTimer * 75f) * shakeAmp;
            }

            // Barra superior: pips de progresso (esquerda) e indicadores de falha (direita)
            int topBarY = canvasRect.Y + Si(8) + (int)jitter.Y;
            int pipW = Si(14);
            int pipH = Si(7);
            int pipGap = Si(4);
            int startPipX = canvasRect.X + Si(12) + (int)jitter.X;

            for (int i = 0; i < _requiredHits; i++)
            {
                bool filled = i < _hitsCompleted;
                Color fill = filled
                    ? MinigameRenderHelpers.NominalGreen
                    : MinigameRenderHelpers.RecessBg;
                Color border = filled
                    ? MinigameRenderHelpers.NominalGreen
                    : MinigameRenderHelpers.BorderSteel;

                var pipRect = new Rectangle(startPipX + i * (pipW + pipGap), topBarY, pipW, pipH);
                MinigameRenderHelpers.DrawPanelBox(sb, pipRect, fill, border, 1);
            }

            float ledRadius = S(3.5f);
            float ledSpacing = S(11f);
            float rightEdgeX = canvasRect.Right - Si(14) + jitter.X;
            for (int f = 0; f < MaxFaults; f++)
            {
                int idxFromRight = MaxFaults - 1 - f;
                bool faulted = f < _faultCount;
                Vector2 ledPos = new Vector2(rightEdgeX - idxFromRight * ledSpacing, topBarY + pipH * 0.5f);
                MinigameRenderHelpers.DrawStatusLed(sb, ledPos, ledRadius, MinigameRenderHelpers.CriticalRed, faulted);
            }

            // Mostrador circular central estilo Dead by Daylight
            Vector2 center = new Vector2(
                canvasRect.Center.X + jitter.X,
                canvasRect.Center.Y + S(2f) + jitter.Y);

            float maxRadius = Math.Min(canvasRect.Width * 0.34f, canvasRect.Height * 0.34f);
            float outerRadius = Math.Max(S(36f), maxRadius);
            float trackRadius = outerRadius * 0.80f;
            float innerRadius = outerRadius * 0.62f;

            Color bezelColor = _terminalState == TerminalState.Succeeded || _feedbackKind == FeedbackKind.Hit || _feedbackKind == FeedbackKind.GreatHit
                ? MinigameRenderHelpers.NominalGreen
                : (_terminalState == TerminalState.Failed || _feedbackKind == FeedbackKind.Miss
                    ? MinigameRenderHelpers.CriticalRed
                    : MinigameRenderHelpers.BorderSteel);

            MinigameRenderHelpers.DrawCircleOutline(sb, center, outerRadius, bezelColor, segments: 48, width: 2);
            MinigameRenderHelpers.DrawCircleOutline(sb, center, trackRadius, new Color(42, 54, 64, 255), segments: 44, width: Math.Max(4, Si(6)));
            MinigameRenderHelpers.DrawCircleOutline(sb, center, innerRadius, MinigameRenderHelpers.BorderHighlight, segments: 36, width: 1);

            // Marcações radiais de referência (12 divisões de 30°)
            for (int t = 0; t < 12; t++)
            {
                float tickRad = MathHelper.ToRadians(t * 30f - 90f);
                Vector2 dir = new Vector2(MathF.Cos(tickRad), MathF.Sin(tickRad));
                Vector2 p0 = center + dir * (innerRadius * 0.86f);
                Vector2 p1 = center + dir * innerRadius;
                GUI.DrawLine(sb, p0, p1, MinigameRenderHelpers.TextMuted, width: 1);
            }

            // Arco da zona de acerto (verde) + núcleo de precisão (branco/ciano)
            Color zoneColor = _feedbackKind == FeedbackKind.Miss
                ? MinigameRenderHelpers.AmberAlert
                : MinigameRenderHelpers.NominalGreen;
            int zoneThickness = Math.Max(5, Si(7));

            DrawArcRing(sb, center, trackRadius, _zoneStartDeg, _zoneWidthDeg, zoneColor, zoneThickness, segments: 16);

            float coreStartDeg = WrapAngleDegrees(_zoneStartDeg + _zoneWidthDeg * 0.35f);
            float coreWidthDeg = _zoneWidthDeg * 0.30f;
            DrawArcRing(sb, center, trackRadius, coreStartDeg, coreWidthDeg, new Color(220, 255, 235, 255), Math.Max(3, zoneThickness - 2), segments: 6);

            // Ponteiro giratório
            float needleRad = MathHelper.ToRadians(_needleAngleDeg - 90f);
            Vector2 needleDir = new Vector2(MathF.Cos(needleRad), MathF.Sin(needleRad));

            bool insideZoneNow = WrapAngleDegrees(_needleAngleDeg - _zoneStartDeg) <= _zoneWidthDeg;
            Color needleColor = _feedbackKind == FeedbackKind.Miss
                ? MinigameRenderHelpers.CriticalRed
                : (insideZoneNow ? new Color(235, 255, 240, 255) : MinigameRenderHelpers.CriticalRed);

            Vector2 needleStart = center - needleDir * (innerRadius * 0.22f);
            Vector2 needleTip = center + needleDir * (outerRadius - S(2f));
            GUI.DrawLine(sb, needleStart, needleTip, needleColor, width: Math.Max(2, Si(2.5f)));

            // Cubo central do eixo
            int hubSize = Math.Max(6, Si(8));
            GUI.DrawRectangle(
                sb,
                new Rectangle((int)(center.X - hubSize * 0.5f), (int)(center.Y - hubSize * 0.5f), hubSize, hubSize),
                MinigameRenderHelpers.TextPrimary,
                isFilled: true);
            MinigameRenderHelpers.DrawCircleOutline(sb, center, hubSize * 0.85f, MinigameRenderHelpers.CyanTelemetry, segments: 16, width: 1);

            // Legenda inferior de ação / feedback
            string bottomText;
            Color bottomColor;
            if (_terminalState == TerminalState.Succeeded)
            {
                bottomText = T("rte.ui.eng_check.complete", "SHAFT ALIGNED [OK]");
                bottomColor = MinigameRenderHelpers.NominalGreen;
            }
            else if (_terminalState == TerminalState.Failed)
            {
                bottomText = T("rte.ui.eng_check.failed", "ALIGNMENT FAILED");
                bottomColor = MinigameRenderHelpers.CriticalRed;
            }
            else if (_feedbackKind == FeedbackKind.GreatHit)
            {
                bottomText = T("rte.ui.eng_check.great", "PERFECT ALIGNMENT!");
                bottomColor = MinigameRenderHelpers.CyanTelemetry;
            }
            else if (_feedbackKind == FeedbackKind.Hit)
            {
                bottomText = T("rte.ui.eng_check.hit", "ALIGNED!");
                bottomColor = MinigameRenderHelpers.NominalGreen;
            }
            else if (_feedbackKind == FeedbackKind.Miss)
            {
                bottomText = T("rte.ui.eng_check.miss", "MISALIGNED! (-1)");
                bottomColor = MinigameRenderHelpers.CriticalRed;
            }
            else
            {
                bottomText = T("rte.ui.eng_check.hint", "[SPACE] / [LMB] ALIGN");
                bottomColor = MinigameRenderHelpers.TextMuted;
            }

            MinigameRenderHelpers.DrawCenteredText(
                sb,
                bottomText,
                new Vector2(canvasRect.Center.X + jitter.X, canvasRect.Bottom - S(11f) + jitter.Y),
                bottomColor,
                0.64f * Scale);
        }

        private static void DrawArcRing(
            SpriteBatch sb,
            Vector2 center,
            float radius,
            float startDeg,
            float sweepDeg,
            Color color,
            int thickness,
            int segments)
        {
            if (sweepDeg <= 0.1f || segments <= 0)
            {
                return;
            }

            float prevRad = MathHelper.ToRadians(startDeg - 90f);
            Vector2 prevPt = center + new Vector2(MathF.Cos(prevRad) * radius, MathF.Sin(prevRad) * radius);

            for (int i = 1; i <= segments; i++)
            {
                float t = i / (float)segments;
                float curDeg = startDeg + sweepDeg * t;
                float curRad = MathHelper.ToRadians(curDeg - 90f);
                Vector2 curPt = center + new Vector2(MathF.Cos(curRad) * radius, MathF.Sin(curRad) * radius);
                GUI.DrawLine(sb, prevPt, curPt, color, width: thickness);
                prevPt = curPt;
            }
        }
    }
}
#endif