#if CLIENT
using System;
using System.Globalization;
using Barotrauma;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using RepairTasksEvolved.Client.UI;
using RepairTasksEvolved.Core;

namespace RepairTasksEvolved.Client.Minigames.Implementations.LargePump
{
    public sealed partial class LargePumpCleanFilterMinigame
    {
        public override void Draw(SpriteBatch sb, Rectangle canvasRect, Vector2 mousePos)
        {
            if (_cleanTexture == null || _dirtyWorkingTexture == null || canvasRect == Rectangle.Empty) return;

            EnsureLayout(canvasRect);
            Rectangle filterRect = GetFilterScreenRect();

            sb.Draw(_cleanTexture, filterRect, Color.White);
            sb.Draw(_dirtyWorkingTexture, filterRect, Color.White);

            DrawDebrisParticles(sb);
            DrawWaterParticles(sb);

            bool overFinish = UiGeometry.ContainsPoint(_finishBtnRect, mousePos);
            bool active = !_isReadyToFinish && !IsEndingTransition && !_completedTriggered && IsPrimaryMouseDown() && !overFinish;
            bool insideCanvas = !IsEndingTransition && !_completedTriggered && UiGeometry.ContainsPoint(canvasRect, mousePos) && !overFinish;

            if (!_isReadyToFinish && UiGeometry.ContainsPoint(filterRect, mousePos) && !overFinish)
            {
                float screenRadius = _brushRadiusTex * ((float)filterRect.Width / WorkingTextureSize);
                Color ringColor = active
                    ? MinigameRenderHelpers.CyanTelemetry * 0.72f
                    : MinigameRenderHelpers.CyanTelemetry * 0.45f;
                MinigameRenderHelpers.DrawCircleOutline(sb, mousePos, screenRadius, ringColor, segments: 32, width: 2);
            }

            DrawCleanProgressBarAndButton(sb, mousePos);

            if (insideCanvas)
            {
                if (active)
                {
                    DrawWaterJetCone(sb, GetSprayerNozzleScreenPos(mousePos, isSpraying: true), mousePos);
                }

                Texture2D? sprayerTex = GetSprayerTexture();
                if (sprayerTex != null && !sprayerTex.IsDisposed)
                {
                    DrawSprayerCursor(sb, sprayerTex, mousePos, active);
                }
            }
        }

        private Vector2 GetSprayerNozzleScreenPos(Vector2 mousePos, bool isSpraying)
        {
            Vector2 baseOffset = new Vector2(S(13f), S(5f));
            if (isSpraying)
            {
                float pulse = MathF.Sin(_sprayAnimPhase) * S(0.6f);
                return mousePos + baseOffset + new Vector2(S(1.1f) + pulse, S(1.1f));
            }
            return mousePos + baseOffset;
        }

        private void DrawSprayerCursor(SpriteBatch sb, Texture2D tex, Vector2 mousePos, bool isSpraying)
        {
            Vector2 nozzleScreenPos = GetSprayerNozzleScreenPos(mousePos, isSpraying);

            float targetHeight = S(54f);
            float spriteScale = targetHeight / Math.Max(1, tex.Height);
            Vector2 origin = new Vector2(
                tex.Width * SprayerNozzleNormalized.X,
                tex.Height * SprayerNozzleNormalized.Y);

            float rotation = isSpraying ? -0.085f : 0f;

            sb.Draw(
                tex,
                nozzleScreenPos + new Vector2(S(2.5f), S(3f)),
                null,
                Color.Black * 0.35f,
                rotation,
                origin,
                spriteScale,
                SpriteEffects.None,
                0f);

            sb.Draw(
                tex,
                nozzleScreenPos,
                null,
                Color.White,
                rotation,
                origin,
                spriteScale,
                SpriteEffects.None,
                0f);
        }

        private void DrawWaterJetCone(SpriteBatch sb, Vector2 nozzlePos, Vector2 impactPos)
        {
            Vector2 dir = impactPos - nozzlePos;
            float dist = dir.Length();
            if (dist < 2f) return;

            dir /= dist;
            Vector2 perp = new Vector2(-dir.Y, dir.X);

            float spreadHalf = S(7.5f) + MathF.Sin(_sprayAnimPhase * 1.4f) * S(1.2f);
            Color coreColor = new Color(220, 246, 255, 165);
            Color mistColor = new Color(155, 225, 252, 95);

            GUI.DrawLine(sb, nozzlePos, impactPos, coreColor, Math.Max(2, Si(2.4f)));
            GUI.DrawLine(sb, nozzlePos + perp * S(1.2f), impactPos + perp * spreadHalf, mistColor, Math.Max(1, Si(1.6f)));
            GUI.DrawLine(sb, nozzlePos - perp * S(1.2f), impactPos - perp * spreadHalf, mistColor, Math.Max(1, Si(1.6f)));
        }

        private void DrawCleanProgressBarAndButton(SpriteBatch sb, Vector2 mousePos)
        {
            float normalizedFill = _isReadyToFinish
                ? 1f
                : MathHelper.Clamp(_currentProgress / TargetCleanRatio, 0f, 1f);

            Color fillColor = _isReadyToFinish
                ? GUIStyle.Green
                : Color.Lerp(GUIStyle.Orange, GUIStyle.Green, normalizedFill);

            MinigameRenderHelpers.DrawDeviceProgressBar(sb, _progressBarRect, normalizedFill, fillColor, scale: Scale, showCursor: true);

            int pctDisplay = _isReadyToFinish ? 100 : (int)MathF.Floor(_currentProgress * 100f);
            int targetPct = (int)MathF.Round(TargetCleanRatio * 100f);
            int progressKey = _isReadyToFinish ? -1 : ((pctDisplay << 8) | targetPct);
            GUIFont? refFont = GUIStyle.SmallFont ?? GUIStyle.Font;
            float scale = Scale;

            bool progressTextChanged = _cachedProgressLabelKey != progressKey;
            if (progressTextChanged)
            {
                _cachedProgressLabelKey = progressKey;
                _cachedProgressLabel = _isReadyToFinish
                    ? _txtReady
                    : FormatProgress(pctDisplay, targetPct);
            }

            if (progressTextChanged ||
                _cachedProgressBarW != _progressBarRect.Width ||
                MathF.Abs(_lastProgressLabelScaleBase - scale) >= 0.0001f ||
                !ReferenceEquals(_lastProgressLabelFont, refFont))
            {
                _cachedProgressBarW = _progressBarRect.Width;
                _lastProgressLabelScaleBase = scale;
                _lastProgressLabelFont = refFont;
                _cachedProgressLabelScale = ComputeFittedScale(
                    refFont,
                    _cachedProgressLabel,
                    Math.Max(20f, _progressBarRect.Width - Si(18)),
                    0.62f * scale,
                    0.42f * scale);
            }

            // Texto posicionado acima da DeviceProgressBar (estilo vanilla, sem o cursor branco cortar o texto).
            int cursorOverhang = VanillaUiTheme.DeviceProgressBarCursorOverhang(_progressBarRect.Height);
            Vector2 lblSz = VanillaUiTheme.MeasureText(_cachedProgressLabel, UiFontRole.Body, Scale, Math.Max(24f, _progressBarRect.Width - Si(8)));
            float lblY = _progressBarRect.Y - cursorOverhang - lblSz.Y - Math.Max(2f, 2f * Scale);
            VanillaUiTheme.DrawCenteredText(
                sb,
                _cachedProgressLabel,
                new Vector2(_progressBarRect.Center.X, lblY + lblSz.Y * 0.5f),
                _isReadyToFinish ? VanillaUiTheme.NominalGreen : VanillaUiTheme.TextNormal,
                UiFontRole.Body,
                Scale,
                Math.Max(24f, _progressBarRect.Width - Si(8)),
                shadow: true);

            int divX = (_progressBarRect.Right + _finishBtnRect.Left) / 2;
            int frameTop = VanillaUiTheme.PowerModuleFrameTopY(_finishBtnRect, Scale);
            int frameH = VanillaUiTheme.PowerModuleFrameSize(Scale);
            MinigameRenderHelpers.DrawVanillaDivider(sb, new Rectangle(divX, frameTop, 2, frameH), vertical: true);

            // Módulo PowerButton estilo Reator vanilla (caixa quadrada + LED + texto acima do botão circular).
            MinigameRenderHelpers.DrawPowerButtonModule(
                sb,
                _finishBtnRect,
                _txtFinish,
                mousePos,
                Scale,
                indicatorLit: _isReadyToFinish,
                out _,
                indicatorStyleName: "IndicatorLightGreen",
                enabled: !_completedTriggered && !IsEndingTransition,
                isPressed: _finishPressTimer > 0f,
                alignRight: true,
                autoFitWidth: true);
        }

        private string FormatProgress(int pctDisplay, int targetPct)
        {
            if (_progressFormatInvalid)
            {
                return Tf("rte.ui.lpump_flt.progress", "CLEAN: {0}% / {1}%", pctDisplay, targetPct);
            }

            try
            {
                return string.Format(CultureInfo.InvariantCulture, _txtProgressPattern, pctDisplay, targetPct);
            }
            catch (FormatException ex)
            {
                _progressFormatInvalid = true;
                ModLog.Warn($"Invalid format string for 'rte.ui.lpump_flt.progress' ('{_txtProgressPattern}'): {ex.Message}");
                return Tf("rte.ui.lpump_flt.progress", "CLEAN: {0}% / {1}%", pctDisplay, targetPct);
            }
        }

        private static float ComputeFittedScale(GUIFont? refFont, string text, float maxWidth, float desiredScale, float minScale)
        {
            if (string.IsNullOrEmpty(text) || maxWidth <= 8f || refFont == null) return desiredScale;

            float widthAtDesired = refFont.MeasureString(text).X * desiredScale;
            if (widthAtDesired <= maxWidth || widthAtDesired <= 1f) return desiredScale;

            return Math.Clamp(desiredScale * (maxWidth / widthAtDesired), minScale, desiredScale);
        }

        private void SpawnWaterSprayParticles(Vector2 nozzlePos, Vector2 targetPos, bool hittingFilter)
        {
            Vector2 axis = targetPos - nozzlePos;
            float baseAngle = axis.LengthSquared() > 0.01f
                ? MathF.Atan2(axis.Y, axis.X)
                : MathHelper.Pi + 0.35f;

            for (int i = 0; i < 5; i++)
            {
                float angleOffset = (float)(Rng.NextDouble() * 0.44 - 0.22);
                float angle = baseAngle + angleOffset;
                float speed = S(210f + (float)Rng.NextDouble() * 140f);
                Vector2 vel = new Vector2(MathF.Cos(angle), MathF.Sin(angle)) * speed;

                Color dropletColor = Rng.NextDouble() > 0.35
                    ? new Color(195, 240, 255, 200)
                    : new Color(240, 250, 255, 215);

                _waterParticles[_waterWriteIdx] = new WaterParticle
                {
                    Position = nozzlePos + new Vector2((float)(Rng.NextDouble() * 3.0 - 1.5), (float)(Rng.NextDouble() * 3.0 - 1.5)),
                    Velocity = vel,
                    Color = dropletColor,
                    Life = 0f,
                    MaxLife = 0.09f + (float)Rng.NextDouble() * 0.07f,
                    Size = S(1.8f + (float)Rng.NextDouble() * 1.4f),
                    IsStreak = true
                };
                _waterWriteIdx = (_waterWriteIdx + 1) % MaxWaterParticles;
            }

            if (hittingFilter)
            {
                for (int i = 0; i < 3; i++)
                {
                    float splashAngle = (float)(Rng.NextDouble() * MathHelper.TwoPi);
                    float splashSpeed = S(35f + (float)Rng.NextDouble() * 65f);

                    _waterParticles[_waterWriteIdx] = new WaterParticle
                    {
                        Position = targetPos + new Vector2((float)(Rng.NextDouble() * 12.0 - 6.0), (float)(Rng.NextDouble() * 12.0 - 6.0)),
                        Velocity = new Vector2(MathF.Cos(splashAngle) * splashSpeed, MathF.Sin(splashAngle) * splashSpeed - S(15f)),
                        Color = new Color(175, 232, 255, 175),
                        Life = 0f,
                        MaxLife = 0.16f + (float)Rng.NextDouble() * 0.14f,
                        Size = S(2.0f + (float)Rng.NextDouble() * 1.5f),
                        IsStreak = false
                    };
                    _waterWriteIdx = (_waterWriteIdx + 1) % MaxWaterParticles;
                }
            }
        }

        private void UpdateWaterParticles(float deltaTime)
        {
            float gravity = S(140f);
            for (int i = 0; i < MaxWaterParticles; i++)
            {
                ref WaterParticle p = ref _waterParticles[i];
                if (p.Life >= p.MaxLife) continue;

                p.Life += deltaTime;
                if (p.Life >= p.MaxLife) continue;

                if (!p.IsStreak)
                {
                    p.Velocity.Y += gravity * deltaTime;
                }

                p.Position += p.Velocity * deltaTime;
            }
        }

        private void DrawWaterParticles(SpriteBatch sb)
        {
            for (int i = 0; i < MaxWaterParticles; i++)
            {
                WaterParticle p = _waterParticles[i];
                if (p.Life >= p.MaxLife || p.MaxLife <= 0f) continue;

                float alpha = 1f - (p.Life / p.MaxLife);
                Color c = new Color(p.Color.R, p.Color.G, p.Color.B, (byte)(p.Color.A * alpha));

                if (p.IsStreak)
                {
                    Vector2 tail = p.Position - p.Velocity * 0.022f;
                    GUI.DrawLine(sb, tail, p.Position, c, Math.Max(1, (int)MathF.Round(p.Size)));
                }
                else
                {
                    int sz = Math.Max(2, (int)MathF.Round(p.Size));
                    GUI.DrawRectangle(sb, new Rectangle((int)p.Position.X, (int)p.Position.Y, sz, sz), c, isFilled: true);
                }
            }
        }

        private void SpawnDebrisParticles(Vector2 texPos, Rectangle filterRect, Color baseColor, int count)
        {
            Vector2 screenPos = new Vector2(
                filterRect.X + (texPos.X / WorkingTextureSize) * filterRect.Width,
                filterRect.Y + (texPos.Y / WorkingTextureSize) * filterRect.Height);

            for (int i = 0; i < count; i++)
            {
                _debrisParticles[_debrisWriteIdx] = new DebrisParticle
                {
                    Position = screenPos + new Vector2((float)(Rng.NextDouble() * 14.0 - 7.0), (float)(Rng.NextDouble() * 14.0 - 7.0)),
                    Velocity = new Vector2((float)(Rng.NextDouble() * 80.0 - 40.0), (float)(Rng.NextDouble() * 60.0 - 25.0)),
                    Color = baseColor,
                    Life = 0f,
                    MaxLife = 0.35f + (float)Rng.NextDouble() * 0.25f,
                    Size = S(3.0f + (float)Rng.NextDouble() * 2.0f)
                };
                _debrisWriteIdx = (_debrisWriteIdx + 1) % MaxDebrisParticles;
            }
        }

        private void UpdateDebrisParticles(float deltaTime)
        {
            for (int i = 0; i < MaxDebrisParticles; i++)
            {
                ref DebrisParticle p = ref _debrisParticles[i];
                if (p.Life >= p.MaxLife) continue;

                p.Life += deltaTime;
                if (p.Life >= p.MaxLife) continue;

                p.Velocity.Y += 240f * deltaTime;
                p.Position += p.Velocity * deltaTime;
            }
        }

        private void DrawDebrisParticles(SpriteBatch sb)
        {
            for (int i = 0; i < MaxDebrisParticles; i++)
            {
                DebrisParticle p = _debrisParticles[i];
                if (p.Life >= p.MaxLife || p.MaxLife <= 0f) continue;

                float alpha = 1f - (p.Life / p.MaxLife);
                Color c = new Color(p.Color.R, p.Color.G, p.Color.B, (byte)(255 * alpha));
                int sz = Math.Max(2, (int)p.Size);
                GUI.DrawRectangle(sb, new Rectangle((int)p.Position.X, (int)p.Position.Y, sz, sz), c, isFilled: true);
            }
        }

        private void EnsureLayout(Rectangle canvasRect)
        {
            float scale = Scale;
            if (canvasRect == Rectangle.Empty ||
                (canvasRect == _lastLayoutCanvas &&
                 MathF.Abs(_lastLayoutScale - scale) < 0.0001f &&
                 MathF.Abs(_lastLayoutAspect - _textureAspect) < 0.0001f))
            {
                return;
            }

            _lastLayoutCanvas = canvasRect;
            _lastLayoutScale = scale;
            _lastLayoutAspect = _textureAspect;

            int padX = Math.Max(4, Si(6));
            int padBot = Math.Max(4, Si(5));
            int barH = VanillaUiTheme.DeviceProgressBarHeight(Scale);
            int rowH = VanillaUiTheme.PowerModuleHeight(Scale);
            int gap = Math.Max(10, Si(12));

            _bottomBarRect = new Rectangle(
                canvasRect.X + padX,
                canvasRect.Bottom - padBot - rowH,
                Math.Max(80, canvasRect.Width - padX * 2),
                rowH);

            int btnW = VanillaUiTheme.PowerModuleWidth(Scale);
            int progW = Math.Max(Si(60), _bottomBarRect.Width - btnW - gap);

            _finishBtnRect = new Rectangle(_bottomBarRect.Right - btnW, _bottomBarRect.Y, btnW, rowH);
            int btnCenterY = VanillaUiTheme.PowerModuleButtonCenterY(_finishBtnRect, Scale);
            int barTop = Math.Min(_bottomBarRect.Bottom - barH - VanillaUiTheme.DeviceProgressBarCursorOverhang(barH), btnCenterY - barH / 2 + Si(2));
            _progressBarRect = new Rectangle(_bottomBarRect.X, barTop, progW, barH);

            int maxW = Math.Max(Si(100), canvasRect.Width - Si(6));
            int bottomReserve = Math.Max(Si(30), _bottomBarRect.Height + Si(10));
            int maxH = Math.Max(Si(100), canvasRect.Height - bottomReserve);

            int drawW, drawH;
            if (_textureAspect >= 1f)
            {
                drawW = Math.Min(maxW, (int)MathF.Round(maxH * _textureAspect));
                drawH = Math.Max(1, (int)MathF.Round(drawW / _textureAspect));
            }
            else
            {
                drawH = Math.Min(maxH, (int)MathF.Round(maxW / _textureAspect));
                drawW = Math.Max(1, (int)MathF.Round(drawH * _textureAspect));
            }

            _baseFilterRect = new Rectangle(
                canvasRect.Center.X - drawW / 2,
                canvasRect.Y + Si(2) + (maxH - drawH) / 2,
                drawW,
                drawH);
        }

        private Rectangle GetFilterScreenRect()
        {
            Vector2 jitter = GetJitter(0.45f);
            return new Rectangle(
                _baseFilterRect.X + (int)MathF.Round(jitter.X),
                _baseFilterRect.Y + (int)MathF.Round(jitter.Y),
                _baseFilterRect.Width,
                _baseFilterRect.Height);
        }

        private static Vector2 ScreenToTexture(Vector2 screenPos, Rectangle filterRect)
        {
            float u = (screenPos.X - filterRect.X) / Math.Max(1, filterRect.Width);
            float v = (screenPos.Y - filterRect.Y) / Math.Max(1, filterRect.Height);
            return new Vector2(
                MathHelper.Clamp(u * WorkingTextureSize, 0f, WorkingTextureSize - 1f),
                MathHelper.Clamp(v * WorkingTextureSize, 0f, WorkingTextureSize - 1f));
        }

        private void UpdateStatusReadout()
        {
            if (_completedTriggered)
            {
                if (_cachedStatusKey != -2)
                {
                    _cachedStatusKey = -2;
                    StatusReadout = _txtStatusDone;
                }
                return;
            }

            if (_isReadyToFinish)
            {
                if (_cachedStatusKey != -1)
                {
                    _cachedStatusKey = -1;
                    StatusReadout = _txtStatusReady;
                }
                return;
            }

            int pct = (int)MathF.Floor(_currentProgress * 100f);
            int targetPct = (int)MathF.Round(TargetCleanRatio * 100f);
            int key = (pct << 8) | targetPct;
            if (_cachedStatusKey == key) return;

            _cachedStatusKey = key;
            if (_statusFormatInvalid)
            {
                StatusReadout = Tf("rte.ui.lpump_flt.status", "FILTER: {0}% / {1}%", pct, targetPct);
                return;
            }

            try
            {
                StatusReadout = string.Format(CultureInfo.InvariantCulture, _txtStatusPattern, pct, targetPct);
            }
            catch (FormatException ex)
            {
                _statusFormatInvalid = true;
                ModLog.Warn($"Invalid format string for 'rte.ui.lpump_flt.status' ('{_txtStatusPattern}'): {ex.Message}");
                StatusReadout = Tf("rte.ui.lpump_flt.status", "FILTER: {0}% / {1}%", pct, targetPct);
            }
        }

        internal static void DisposeStaticTextures()
        {
            if (_sharedCleanTexture != null && !_sharedCleanTexture.IsDisposed)
            {
                _sharedCleanTexture.Dispose();
            }
            _sharedCleanTexture = null;
            _sharedCleanDevice = null;
            _cachedCleanPixels = null;
            _cachedDirtyTemplatePixels = null;
            _templateCached = false;
        }

        private void DisposeTextures()
        {
            _cleanTexture = null;
            _cachedSprayerTexture = null;

            _dirtyWorkingTexture?.Dispose();
            _dirtyWorkingTexture = null;
        }

        public void Dispose()
        {
            DisposeTextures();
        }
    }
}
#endif
