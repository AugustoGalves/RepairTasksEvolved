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
        private const int MaxSparks = 32;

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

        private readonly SparkParticle[] _sparks = new SparkParticle[MaxSparks];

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
            EnsureRenderTextures();

            _locksCompleted = 0;
            _cursorPos = 0.08f;
            _direction = 1;
            _hitFlashTimer = 0f;
            _lastLockNormPos = 0.5f;
            _shaftScrollPhase = 0f;
            _animTime = 0f;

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

        private bool IsCursorInTargetZone()
        {
            return MathF.Abs(_cursorPos - _targetCenter) <= _targetHalfWidth;
        }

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
                _lastLockNormPos = _cursorPos;
                _locksCompleted++;
                _hitFlashTimer = 0.34f;
                Context.Audio.PlayTorqueClick();

                SpawnLockSparks(_lastLockNormPos, 14);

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
            EnsureRenderTextures();
            GetLayout(canvasRect, out Rectangle housingRect, out Rectangle engageBtn);

            bool inZone = IsCursorInTargetZone();

            // 1. Painel superior de telemetria + indicadores dos 5 estágios
            var topStrip = new Rectangle(canvasRect.X + Si(8), canvasRect.Y + Si(5), canvasRect.Width - Si(16), Si(22));
            MinigameRenderHelpers.DrawPanelBox(sb, topStrip, MinigameRenderHelpers.ChassisHeader, MinigameRenderHelpers.BorderSteel, 1);

            Vector2 headerLedPos = new Vector2(topStrip.X + S(9), topStrip.Center.Y);
            MinigameRenderHelpers.DrawStatusLed(
                sb,
                headerLedPos,
                S(2.5f),
                inZone ? MinigameRenderHelpers.NominalGreen : MinigameRenderHelpers.CyanTelemetry,
                true);

            MinigameRenderHelpers.DrawLeftText(
                sb,
                T("rte.ui.eng_shaft.header", "DRIVE SHAFT COUPLING"),
                new Vector2(topStrip.X + S(16), topStrip.Y + S(5)),
                MinigameRenderHelpers.TextPrimary,
                0.60f * Scale);

            int pipW = Si(12);
            int pipH = Si(12);
            int pipGap = Si(3);
            int totalPipW = RequiredLocks * pipW + (RequiredLocks - 1) * pipGap;
            int pipStartX = topStrip.Right - Si(7) - totalPipW;
            int pipY = topStrip.Center.Y - pipH / 2;

            for (int i = 0; i < RequiredLocks; i++)
            {
                bool locked = i < _locksCompleted;
                bool isNext = i == _locksCompleted;
                var pipRect = new Rectangle(pipStartX + i * (pipW + pipGap), pipY, pipW, pipH);

                Color pipFill = locked
                    ? new Color(24, 68, 46, 255)
                    : (isNext ? new Color(22, 36, 44, 255) : new Color(12, 16, 20, 255));
                Color pipBorder = locked
                    ? MinigameRenderHelpers.NominalGreen
                    : (isNext ? MinigameRenderHelpers.CyanTelemetry * 0.85f : MinigameRenderHelpers.BorderSteel);

                MinigameRenderHelpers.DrawPanelBox(sb, pipRect, pipFill, pipBorder, 1);

                Vector2 pinLedPos = pipRect.Center.ToVector2();
                Color pinLedCol = locked
                    ? MinigameRenderHelpers.NominalGreen
                    : (isNext ? (inZone ? MinigameRenderHelpers.NominalGreen : MinigameRenderHelpers.AmberAlert) : new Color(44, 54, 62, 255));
                MinigameRenderHelpers.DrawStatusLed(sb, pinLedPos, S(2.1f), pinLedCol, locked || isNext);
            }

            // 2. Carcaça mecânica principal
            Vector2 jitter = Context.MotionTracker.MechanicalJitterPixels * (0.35f * (1f - 0.5f * Context.EffectiveSkillFactor));
            float recoilY = _hitFlashTimer > 0f
                ? MathF.Sin((_hitFlashTimer / 0.34f) * MathHelper.Pi) * S(1.6f)
                : 0f;

            var jitteredHousing = new Rectangle(
                housingRect.X + (int)MathF.Round(jitter.X),
                housingRect.Y + (int)MathF.Round(jitter.Y + recoilY),
                housingRect.Width,
                housingRect.Height);

            Color housingBorder = _hitFlashTimer > 0f
                ? MinigameRenderHelpers.NominalGreen
                : (inZone ? MinigameRenderHelpers.CyanTelemetry : MinigameRenderHelpers.BorderSteel);

            MinigameRenderHelpers.DrawPanelBox(sb, jitteredHousing, new Color(13, 18, 22, 255), housingBorder, 2);
            DrawChassisCornerBolts(sb, jitteredHousing);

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
                new Color(8, 12, 15, 255),
                new Color(48, 62, 72, 255),
                1);

            // Fundo escuro limpo do trilho
            GUI.DrawRectangle(sb, trackRect, new Color(6, 10, 13, 255), isFilled: true);

            // Escala Vernier externa (acima e abaixo do trilho)
            DrawVernierScale(sb, jitteredHousing, trackRect);

            // Janela alvo verde simplificada
            DrawTargetSplineWindow(sb, trackRect, inZone);

            // Cursor da chaveta
            DrawCouplingKeyCursor(sb, trackRect, inZone);

            // Efeitos de impacto ao travar
            DrawLockEffects(sb, trackRect);

            // 3. Barra segmentada de progresso (5 estágios)
            var stageBar = new Rectangle(canvasRect.X + Si(8), housingRect.Bottom + Si(5), canvasRect.Width - Si(16), Si(12));
            DrawSegmentedTorqueBar(sb, stageBar);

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
            GUI.DrawRectangle(
                sb,
                new Rectangle(shaftRect.X, shaftRect.Y + Si(2), shaftRect.Width, sheenH),
                new Color(34, 45, 54, 150),
                isFilled: true);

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

                int topStart = trackRect.Y - Si(3);
                GUI.DrawLine(sb, new Vector2(tx, Math.Max(housing.Y + 3, topStart - tickLen)), new Vector2(tx, topStart), tickCol, 1);

                int botStart = trackRect.Bottom + Si(3);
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

            // Preenchimento verde limpo e uniforme
            GUI.DrawRectangle(sb, zoneRect, greenMain * (inZone ? 0.34f : 0.22f), isFilled: true);

            // Barras superior e inferior de delimitação
            int capH = Math.Max(2, Si(3));
            GUI.DrawRectangle(sb, new Rectangle(zoneRect.X, zoneRect.Y, zoneRect.Width, capH), greenMain, isFilled: true);
            GUI.DrawRectangle(sb, new Rectangle(zoneRect.X, zoneRect.Bottom - capH, zoneRect.Width, capH), greenMain, isFilled: true);

            // Contorno fino nas laterais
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
            var keyRect = new Rectangle(
                cursorCenterX - keyW / 2,
                trackRect.Y - extendY,
                keyW,
                trackRect.Height + extendY * 2);

            GUI.DrawRectangle(sb, keyRect, keyColor, isFilled: true);
            GUI.DrawRectangle(sb, keyRect, new Color(12, 16, 20, 230), isFilled: false);

            // Linha central branca de precisão
            GUI.DrawLine(
                sb,
                new Vector2(cursorCenterX, keyRect.Y + 1),
                new Vector2(cursorCenterX, keyRect.Bottom - 1),
                Color.White,
                1);
        }

        private void DrawLockEffects(SpriteBatch sb, Rectangle trackRect)
        {
            if (_hitFlashTimer > 0f && _circleTex != null)
            {
                float progress = 1f - Math.Clamp(_hitFlashTimer / 0.34f, 0f, 1f);
                float alpha = (1f - progress) * 0.55f;
                int lockX = (int)MathF.Round(trackRect.X + _lastLockNormPos * trackRect.Width);
                Vector2 center = new Vector2(lockX, trackRect.Center.Y);

                float radius = S(5f) + progress * S(24f);
                DrawFilledCircle(sb, _circleTex, center, radius, MinigameRenderHelpers.NominalGreen * (alpha * 0.35f));
                DrawFilledCircle(sb, _circleTex, center, radius * 0.45f, Color.White * (alpha * 0.55f));
            }

            if (_circleTex != null)
            {
                for (int i = 0; i < MaxSparks; i++)
                {
                    if (_sparks[i].Life <= 0f) continue;

                    float alpha = Math.Clamp(_sparks[i].Life / Math.Max(0.01f, _sparks[i].MaxLife), 0f, 1f);
                    float radius = S(1.8f) * alpha + 0.7f;
                    DrawFilledCircle(sb, _circleTex, _sparks[i].Position, radius, _sparks[i].Color * alpha);
                }
            }
        }

        private void DrawSegmentedTorqueBar(SpriteBatch sb, Rectangle barRect)
        {
            MinigameRenderHelpers.DrawPanelBox(sb, barRect, new Color(12, 16, 20, 255), MinigameRenderHelpers.BorderSteel, 1);

            int pad = 2;
            int gap = Math.Max(2, Si(2));
            int usableW = Math.Max(10, barRect.Width - pad * 2 - gap * (RequiredLocks - 1));
            int cellW = Math.Max(4, usableW / RequiredLocks);
            int cellH = Math.Max(4, barRect.Height - pad * 2);

            for (int i = 0; i < RequiredLocks; i++)
            {
                int cx = barRect.X + pad + i * (cellW + gap);
                int w = (i == RequiredLocks - 1) ? Math.Max(cellW, barRect.Right - pad - cx) : cellW;
                var cellRect = new Rectangle(cx, barRect.Y + pad, w, cellH);

                bool filled = i < _locksCompleted;
                bool active = i == _locksCompleted;

                if (filled)
                {
                    GUI.DrawRectangle(sb, cellRect, MinigameRenderHelpers.NominalGreen, isFilled: true);
                    GUI.DrawLine(
                        sb,
                        new Vector2(cellRect.X, cellRect.Y),
                        new Vector2(cellRect.Right, cellRect.Y),
                        Color.White * 0.45f,
                        1);
                }
                else if (active)
                {
                    float pulse = 0.25f + 0.15f * MathF.Sin(_animTime * 6f);
                    GUI.DrawRectangle(sb, cellRect, MinigameRenderHelpers.CyanTelemetry * pulse, isFilled: true);
                }
                else
                {
                    GUI.DrawRectangle(sb, cellRect, new Color(18, 25, 30, 255), isFilled: true);
                }
            }
        }

        private void DrawChassisCornerBolts(SpriteBatch sb, Rectangle boxRect)
        {
            if (_circleTex == null) return;

            int inset = Si(6);
            float r = S(2.1f);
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
                DrawFilledCircle(sb, _circleTex, corners[i], r + 0.6f, boltOuter);
                DrawFilledCircle(sb, _circleTex, corners[i], r, boltInner);
            }
        }

        private void SpawnLockSparks(float normPos, int count)
        {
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

                    _sparks[i] = new SparkParticle
                    {
                        Position = new Vector2(-10000f - normPos, 0f),
                        Velocity = new Vector2((float)Math.Cos(angle) * speed, (float)Math.Sin(angle) * speed),
                        Life = life,
                        MaxLife = life,
                        Color = Color.Lerp(MinigameRenderHelpers.NominalGreen, Color.White, 0.45f)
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
                    if (_sparks[i].Position.X <= -9000f)
                    {
                        continue;
                    }

                    _sparks[i].Life -= deltaTime;
                    _sparks[i].Position += _sparks[i].Velocity * deltaTime;
                    _sparks[i].Velocity.Y += 220f * deltaTime;
                    _sparks[i].Velocity *= 0.95f;
                }
            }
        }

        private static void DrawFilledCircle(SpriteBatch sb, Texture2D circle, Vector2 center, float radius, Color color)
        {
            if (radius <= 0.1f) return;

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
            if (gd == null) return;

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

        private void GetLayout(Rectangle canvas, out Rectangle housingRect, out Rectangle engageBtn)
        {
            int padX = Si(8);
            int topOffset = Si(32);
            int bottomReserve = Si(45);

            housingRect = new Rectangle(
                canvas.X + padX,
                canvas.Y + topOffset,
                canvas.Width - padX * 2,
                Math.Max(Si(46), canvas.Height - topOffset - bottomReserve));

            engageBtn = new Rectangle(
                canvas.X + padX,
                canvas.Bottom - Si(24),
                canvas.Width - padX * 2,
                Si(20));

            int trackPadX = Si(14);
            int trackWidth = Math.Max(24, housingRect.Width - trackPadX * 2);
            int trackCenterY = housingRect.Center.Y;

            for (int i = 0; i < MaxSparks; i++)
            {
                if (_sparks[i].Life > 0f && _sparks[i].Position.X <= -9000f)
                {
                    float norm = Math.Clamp(-_sparks[i].Position.X - 10000f, 0f, 1f);
                    float sx = housingRect.X + trackPadX + norm * trackWidth;
                    _sparks[i].Position = new Vector2(sx, trackCenterY);
                }
            }
        }
    }
}
#endif