#if CLIENT
using System;
using System.Collections.Generic;
using Barotrauma;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using RepairTasksEvolved.Core;

namespace RepairTasksEvolved.Client.UI
{
    /// <summary>
    /// Renderizador dedicado para mostradores rotativos analógicos industriais (estilo manômetro desgastado).
    /// </summary>
    public static class AnalogDialRenderer
    {
        private const int MaxCachedRustFaceTextures = 8;

        public static readonly Color ReferenceNeedleRed = new Color(226, 76, 56, 255);
        public static readonly Color ReferenceNeedleHighlight = new Color(252, 148, 124, 255);

        private static readonly Dictionary<int, Texture2D> DialRustFaceCache = new Dictionary<int, Texture2D>();
        private static readonly Queue<int> DialRustFaceOrder = new Queue<int>();

        private static GraphicsDevice? _dialDevice;
        private static Texture2D? _dialPixelTex;
        private static Texture2D? _dialCircleTex;

        private static float UiBoost => Math.Clamp(GUI.Scale, 0.85f, 1.5f) * CompactOverlayFrame.EffectiveDisplayBoost;

        public static void DisposeCachedTextures()
        {
            _dialPixelTex = null;
            _dialCircleTex = null;
            ClearRustFaceCache();
            _dialDevice = null;
        }

        public static void DrawRotaryDial(
            SpriteBatch sb,
            Vector2 center,
            float radius,
            float normalizedValue,
            string topLabel,
            string bottomReadout,
            Color needleColor,
            bool isFocused,
            MinigameRenderHelpers.AnalogDialStyle? styleOverride = null,
            Vector2? jitterOffset = null)
        {
            DrawAnalogDialCore(
                sb, center, radius, normalizedValue, topLabel, bottomReadout, needleColor, isFocused,
                styleOverride ?? MinigameRenderHelpers.AnalogDialStyle.Default,
                jitterOffset ?? Vector2.Zero);
        }

        private static void ClearRustFaceCache()
        {
            foreach (Texture2D tex in DialRustFaceCache.Values)
            {
                if (tex == null || tex.IsDisposed) continue;
                try { tex.Dispose(); }
                catch (Exception ex) { ModLog.Warn($"Failed to dispose cached dial face texture: {ex.Message}"); }
            }
            DialRustFaceCache.Clear();
            DialRustFaceOrder.Clear();
        }

        private static GraphicsDevice? EnsureBasicDialTextures()
        {
            GraphicsDevice? gd = GameMain.Instance?.GraphicsDevice;
            if (gd == null || gd.IsDisposed) return null;

            if (_dialDevice != gd)
            {
                ClearRustFaceCache();
                _dialDevice = gd;
            }

            _dialPixelTex = SharedTextureCache.GetPixelTexture();
            _dialCircleTex = SharedTextureCache.GetCircleTexture(premultiplied: false);
            return gd;
        }

        private static Texture2D? GetOrCreateRustFaceTexture(GraphicsDevice gd, int weatherSeed)
        {
            if (DialRustFaceCache.TryGetValue(weatherSeed, out Texture2D? existing))
            {
                if (existing != null && !existing.IsDisposed) return existing;
                DialRustFaceCache.Remove(weatherSeed);
            }

            while (DialRustFaceCache.Count >= MaxCachedRustFaceTextures && DialRustFaceOrder.Count > 0)
            {
                int oldestSeed = DialRustFaceOrder.Dequeue();
                if (DialRustFaceCache.TryGetValue(oldestSeed, out Texture2D? oldTex))
                {
                    if (oldTex != null && !oldTex.IsDisposed)
                    {
                        try { oldTex.Dispose(); }
                        catch (Exception ex) { ModLog.Warn($"Failed to evict dial face texture: {ex.Message}"); }
                    }
                    DialRustFaceCache.Remove(oldestSeed);
                }
            }

            const int size = 128;
            var tex = new Texture2D(gd, size, size);
            var data = new Color[size * size];
            var rng = new Random(weatherSeed);

            var steelBase = new Vector3(68f, 84f, 94f);
            var rustColor = new Vector3(136f, 78f, 54f);
            var darkGrime = new Vector3(30f, 34f, 38f);

            float half = size * 0.5f;
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float dx = (x - half) / half;
                    float dy = (y - half) / half;
                    float r = MathF.Sqrt(dx * dx + dy * dy);

                    float grain = (float)(rng.NextDouble() - 0.5) * 18f;
                    float rustMask = Math.Clamp(
                        0.5f * MathF.Sin(dx * 5.2f + weatherSeed) * MathF.Cos(dy * 4.7f - weatherSeed * 0.5f)
                        + 0.35f * MathF.Sin((dx + dy) * 11f)
                        + (float)(rng.NextDouble() * 0.35),
                        0f, 1f);

                    Vector3 col = Vector3.Lerp(steelBase, rustColor, Math.Clamp((rustMask - 0.48f) * 2.1f, 0f, 0.85f));
                    col += new Vector3(grain);

                    float vignette = Math.Clamp((r - 0.45f) / 0.55f, 0f, 1f);
                    col = Vector3.Lerp(col, darkGrime, vignette * 0.72f);

                    float alpha = r <= 1.0f ? Math.Clamp((1.0f - r) * 18f, 0f, 1f) : 0f;
                    data[y * size + x] = new Color(
                        (byte)Math.Clamp(col.X, 0f, 255f),
                        (byte)Math.Clamp(col.Y, 0f, 255f),
                        (byte)Math.Clamp(col.Z, 0f, 255f),
                        (byte)(alpha * 255f));
                }
            }

            for (int s = 0; s < 14; s++)
            {
                int x0 = rng.Next(12, size - 12);
                int y0 = rng.Next(12, size - 12);
                float ang = (float)(rng.NextDouble() * Math.PI * 2.0);
                int len = rng.Next(10, 34);
                for (int k = 0; k < len; k++)
                {
                    int px = (int)(x0 + MathF.Cos(ang) * k);
                    int py = (int)(y0 + MathF.Sin(ang) * k);
                    if (px >= 0 && px < size && py >= 0 && py < size)
                    {
                        Color prev = data[py * size + px];
                        data[py * size + px] = new Color(
                            (byte)Math.Min(255, prev.R + 28),
                            (byte)Math.Min(255, prev.G + 28),
                            (byte)Math.Min(255, prev.B + 26),
                            prev.A);
                    }
                }
            }

            tex.SetData(data);
            DialRustFaceCache[weatherSeed] = tex;
            DialRustFaceOrder.Enqueue(weatherSeed);
            return tex;
        }

        private static void DrawAnalogDialCore(
            SpriteBatch sb,
            Vector2 center,
            float radius,
            float normalizedValue,
            string topLabel,
            string bottomReadout,
            Color needleColor,
            bool isFocused,
            MinigameRenderHelpers.AnalogDialStyle style,
            Vector2 jitterOffset)
        {
            GraphicsDevice? gd = EnsureBasicDialTextures();
            if (gd == null || _dialPixelTex == null || _dialCircleTex == null || !float.IsFinite(radius) || radius < 6f)
            {
                return;
            }

            Texture2D? rustFaceTex = style.ShowRustWeathering ? GetOrCreateRustFaceTexture(gd, style.WeatherSeed) : null;
            float tVal = float.IsFinite(normalizedValue) ? MathHelper.Clamp(normalizedValue, 0f, 1f) : 0f;
            Vector2 c = center + jitterOffset;

            DrawDialCircle(sb, c + new Vector2(0f, Math.Max(2f, radius * 0.10f)), radius * 1.18f, new Color(0, 0, 0, 145));

            Color bezelOuter = isFocused
                ? Color.Lerp(VanillaUiTheme.BorderSteel, VanillaUiTheme.CyanTelemetry, 0.35f)
                : new Color(84, 76, 68, 255);
            DrawDialCircle(sb, c, radius * 1.17f, bezelOuter);

            if (style.ShowKnurl) DrawDialKnurl(sb, c, radius * 1.07f, radius * 1.18f, 32, new Color(16, 18, 20, 210));

            if (rustFaceTex != null)
            {
                var bezelRect = new Rectangle(
                    (int)MathF.Round(c.X - radius * 1.12f),
                    (int)MathF.Round(c.Y - radius * 1.12f),
                    (int)MathF.Round(radius * 2.24f),
                    (int)MathF.Round(radius * 2.24f));
                sb.Draw(rustFaceTex, bezelRect, new Color(165, 148, 134, 155));
            }

            DrawDialCircle(sb, c, radius * 1.02f, new Color(24, 28, 32, 255));

            float faceR = radius * 0.92f;
            if (rustFaceTex != null)
            {
                var faceRect = new Rectangle(
                    (int)MathF.Round(c.X - faceR),
                    (int)MathF.Round(c.Y - faceR),
                    (int)MathF.Round(faceR * 2f),
                    (int)MathF.Round(faceR * 2f));
                sb.Draw(rustFaceTex, faceRect, Color.White);
            }
            else
            {
                DrawDialCircle(sb, c, faceR, VanillaUiTheme.RecessSurface);
            }

            MinigameRenderHelpers.DrawCircleOutline(sb, c, faceR, new Color(12, 15, 18, 220), segments: 36, width: 2);

            int totalMajor = Math.Max(2, style.MajorTicks);
            int subDiv = Math.Max(1, style.MinorTicksPerMajor);
            int totalSteps = (totalMajor - 1) * subDiv;

            DrawDialZones(sb, c, faceR * 0.89f, style);

            for (int i = 0; i <= totalSteps; i++)
            {
                float frac = i / (float)totalSteps;
                bool isMajor = (i % subDiv) == 0;
                float drawAng = (style.StartAngleRad + frac * style.SweepAngleRad) - MathHelper.PiOver2;

                float rOuter = faceR * 0.94f;
                float rInner = isMajor ? faceR * 0.67f : faceR * 0.80f;
                float thick = isMajor ? Math.Max(1.8f, radius * 0.07f) : Math.Max(1.0f, radius * 0.035f);

                Color tickColor = frac >= style.DangerZoneStart
                    ? VanillaUiTheme.AmberAlert
                    : (isMajor ? new Color(235, 212, 196, 245) : new Color(185, 176, 168, 185));

                DrawDialSegment(sb, c, drawAng, rInner, rOuter, thick, tickColor);
            }

            float needleAngle = (style.StartAngleRad + tVal * style.SweepAngleRad) - MathHelper.PiOver2;
            Color needleFill = style.UseReferenceRedNeedle ? ReferenceNeedleRed : needleColor;

            DrawTaperedNeedle(sb, c + new Vector2(1.8f, 2.4f), needleAngle, faceR, new Color(0, 0, 0, 140), new Color(0, 0, 0, 140));
            DrawTaperedNeedle(sb, c, needleAngle, faceR, needleFill, ReferenceNeedleHighlight);

            if (style.ShowScrewCap)
            {
                Sprite? screwSprite = MinigameRenderHelpers.GetStyleSprite("ConnectionPanelScrew");
                if (screwSprite != null)
                {
                    float capSize = Math.Max(9f, radius * 0.40f);
                    MinigameRenderHelpers.DrawNativeSprite(sb, screwSprite, c, capSize, new Color(215, 218, 220, 245), needleAngle);
                }
                else
                {
                    DrawDialCircle(sb, c, radius * 0.21f, new Color(110, 114, 118));
                    DrawDialCircle(sb, c, radius * 0.11f, new Color(232, 236, 240));
                }
            }

            if (style.ShowGlassHighlight)
            {
                DrawDialCircle(sb, c + new Vector2(-faceR * 0.30f, -faceR * 0.34f), faceR * 0.26f, new Color(255, 255, 255, 22));
                if (style.ShowRustWeathering)
                {
                    Vector2 crackStart = c + new Vector2(-faceR * 0.62f, -faceR * 0.28f);
                    Vector2 crackMid = c + new Vector2(-faceR * 0.22f, -faceR * 0.42f);
                    Vector2 crackEnd = c + new Vector2(faceR * 0.08f, -faceR * 0.68f);
                    GUI.DrawLine(sb, crackStart, crackMid, new Color(235, 242, 248, 52), width: 1);
                    GUI.DrawLine(sb, crackMid, crackEnd, new Color(235, 242, 248, 38), width: 1);
                }
            }

            if (!string.IsNullOrEmpty(topLabel))
            {
                VanillaUiTheme.DrawCenteredText(
                    sb, topLabel,
                    new Vector2(c.X, c.Y - radius * 1.16f - 10.5f * UiBoost),
                    isFocused ? VanillaUiTheme.TextBright : VanillaUiTheme.TextNormal,
                    UiFontRole.Body, UiBoost);
            }

            if (!string.IsNullOrEmpty(bottomReadout))
            {
                Color readoutCol = isFocused ? VanillaUiTheme.CyanTelemetry : needleColor;
                VanillaUiTheme.DrawCenteredText(
                    sb, bottomReadout,
                    new Vector2(c.X, c.Y + radius * 1.16f + 10.5f * UiBoost),
                    readoutCol, UiFontRole.Caption, UiBoost);
            }
        }

        private static void DrawTaperedNeedle(SpriteBatch sb, Vector2 center, float angleRad, float faceR, Color bodyColor, Color eyeColor)
        {
            if (_dialPixelTex == null || _dialPixelTex.IsDisposed) return;

            var dir = new Vector2(MathF.Cos(angleRad), MathF.Sin(angleRad));
            const int slices = 12;
            float startDist = -faceR * 0.14f;
            float endDist = faceR * 0.90f;

            for (int i = 0; i < slices; i++)
            {
                float t0 = i / (float)slices;
                float t1 = (i + 1) / (float)slices;
                float tm = (t0 + t1) * 0.5f;

                float d0 = MathHelper.Lerp(startDist, endDist, t0);
                float d1 = MathHelper.Lerp(startDist, endDist, t1);
                float thick = MathHelper.Lerp(Math.Max(4.5f, faceR * 0.19f), Math.Max(1.4f, faceR * 0.03f), tm);

                sb.Draw(_dialPixelTex, center + dir * d0, null, bodyColor, angleRad, new Vector2(0f, 0.5f), new Vector2(Math.Max(0.5f, d1 - d0), thick), SpriteEffects.None, 0f);
            }

            Vector2 hubPos = center - dir * (faceR * 0.08f);
            float hubR = Math.Max(3.6f, faceR * 0.15f);
            DrawDialCircle(sb, hubPos, hubR, bodyColor);
            DrawDialCircle(sb, hubPos, hubR * 0.48f, eyeColor);
        }

        private static void DrawDialZones(SpriteBatch sb, Vector2 c, float arcR, MinigameRenderHelpers.AnalogDialStyle style)
        {
            const int segments = 32;
            for (int i = 0; i < segments; i++)
            {
                float f0 = i / (float)segments;
                float f1 = (i + 1) / (float)segments;
                float fm = (f0 + f1) * 0.5f;

                Color? zoneCol = null;
                if (style.SafeZoneStart >= 0f && fm >= style.SafeZoneStart && fm <= style.SafeZoneEnd)
                    zoneCol = VanillaUiTheme.NominalGreen * 0.65f;
                else if (fm >= style.DangerZoneStart)
                    zoneCol = VanillaUiTheme.AmberAlert * 0.85f;

                if (!zoneCol.HasValue) continue;

                float a0 = (style.StartAngleRad + f0 * style.SweepAngleRad) - MathHelper.PiOver2;
                float a1 = (style.StartAngleRad + f1 * style.SweepAngleRad) - MathHelper.PiOver2;
                Vector2 p0 = c + new Vector2(MathF.Cos(a0), MathF.Sin(a0)) * arcR;
                Vector2 p1 = c + new Vector2(MathF.Cos(a1), MathF.Sin(a1)) * arcR;
                GUI.DrawLine(sb, p0, p1, zoneCol.Value, Math.Max(1.6f, arcR * 0.09f));
            }
        }

        private static void DrawDialKnurl(SpriteBatch sb, Vector2 c, float rInner, float rOuter, int count, Color color)
        {
            for (int i = 0; i < count; i++)
                DrawDialSegment(sb, c, (i / (float)count) * MathHelper.TwoPi, rInner, rOuter, 1.35f, color);
        }

        private static void DrawDialSegment(SpriteBatch sb, Vector2 origin, float angleRad, float rStart, float rEnd, float thickness, Color color)
        {
            if (_dialPixelTex == null || _dialPixelTex.IsDisposed) return;
            var dir = new Vector2(MathF.Cos(angleRad), MathF.Sin(angleRad));
            sb.Draw(_dialPixelTex, origin + dir * rStart, null, color, angleRad, new Vector2(0f, 0.5f), new Vector2(Math.Max(0.5f, rEnd - rStart), thickness), SpriteEffects.None, 0f);
        }

        private static void DrawDialCircle(SpriteBatch sb, Vector2 center, float radius, Color color)
        {
            if (_dialCircleTex == null || _dialCircleTex.IsDisposed || radius <= 0.1f) return;
            float scale = (radius * 2f) / _dialCircleTex.Width;
            sb.Draw(_dialCircleTex, center, null, color, 0f, new Vector2(_dialCircleTex.Width * 0.5f, _dialCircleTex.Height * 0.5f), scale, SpriteEffects.None, 0f);
        }
    }
}
#endif
