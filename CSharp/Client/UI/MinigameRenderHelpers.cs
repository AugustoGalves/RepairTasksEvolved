#if CLIENT
using System;
using System.Collections.Generic;
using Barotrauma;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using RepairTasksEvolved.Core;

namespace RepairTasksEvolved.Client.UI
{
    public static class MinigameRenderHelpers
    {
        private const int MaxCachedRustFaceTextures = 8;

        public struct AnalogDialStyle
        {
            public float StartAngleRad;
            public float SweepAngleRad;
            public int MajorTicks;
            public int MinorTicksPerMajor;
            public float SafeZoneStart;
            public float SafeZoneEnd;
            public float DangerZoneStart;
            public bool ShowKnurl;
            public bool ShowGlassHighlight;
            public bool ShowScrewCap;
            public bool ShowRustWeathering;
            public bool UseReferenceRedNeedle;
            public int WeatherSeed;

            public static AnalogDialStyle Default => new AnalogDialStyle
            {
                StartAngleRad = -MathHelper.ToRadians(135f),
                SweepAngleRad = MathHelper.ToRadians(270f),
                MajorTicks = 7,
                MinorTicksPerMajor = 3,
                SafeZoneStart = -1f,
                SafeZoneEnd = -1f,
                DangerZoneStart = 0.80f,
                ShowKnurl = true,
                ShowGlassHighlight = true,
                ShowScrewCap = true,
                ShowRustWeathering = true,
                UseReferenceRedNeedle = true,
                WeatherSeed = 4091
            };
        }

        public static readonly Color ReferenceNeedleRed = new Color(226, 76, 56, 255);
        public static readonly Color ReferenceNeedleHighlight = new Color(252, 148, 124, 255);

        private static readonly Dictionary<string, GUIComponentStyle?> StyleCache =
            new Dictionary<string, GUIComponentStyle?>(StringComparer.OrdinalIgnoreCase);

        private static readonly Dictionary<(string Parent, string Child), GUIComponentStyle?> ChildStyleCache =
            new Dictionary<(string Parent, string Child), GUIComponentStyle?>();

        private static readonly Dictionary<int, Texture2D> DialRustFaceCache =
            new Dictionary<int, Texture2D>();
        private static readonly Queue<int> DialRustFaceOrder = new Queue<int>();

        private static GraphicsDevice? _dialDevice;
        private static Texture2D? _dialPixelTex;
        private static Texture2D? _dialCircleTex;

        // Paleta vinculada diretamente ao Content/UI/style.xml via GUIStyle
        public static Color ChassisHeader => GetStyle("GUIFrame")?.Color ?? new Color(28, 36, 44, 252);
        public static Color RecessBg => GetStyle("InnerFrame")?.Color ?? new Color(11, 15, 19, 248);
        public static Color BorderSteel => GetStyle("InnerFrame")?.OutlineColor
                                           ?? GetStyle("ItemUI")?.OutlineColor
                                           ?? new Color(76, 94, 110, 255);
        public static Color BorderHighlight => GUIStyle.TextColorDim;

        public static Color TextPrimary => GUIStyle.TextColorBright;
        public static Color TextMuted => GUIStyle.TextColorDim;
        public static Color HeadingVanilla => GUIStyle.TextColorNormal;
        public static Color ButtonDarkText => GetChildStyle("GUIButton", "GUITextBlock")?.TextColor
                                              ?? GUIStyle.TextColorDark;

        public static Color NominalGreen => GUIStyle.Green;
        public static Color AmberAlert => GUIStyle.Orange;
        public static Color CriticalRed => GUIStyle.Red;
        public static Color CyanTelemetry => GUIStyle.Blue;

        private static float UiBoost => Math.Clamp(GUI.Scale, 0.85f, 1.5f) * CompactOverlayFrame.EffectiveDisplayBoost;

        public static void DisposeCachedTextures()
        {
            _dialPixelTex = null;
            _dialCircleTex = null;

            ClearRustFaceCache();
            StyleCache.Clear();
            ChildStyleCache.Clear();
            _dialDevice = null;
        }

        private static void ClearRustFaceCache()
        {
            foreach (Texture2D tex in DialRustFaceCache.Values)
            {
                SafeDispose(tex);
            }
            DialRustFaceCache.Clear();
            DialRustFaceOrder.Clear();
        }

        private static void SafeDispose(Texture2D? tex)
        {
            if (tex == null || tex.IsDisposed) return;
            try
            {
                tex.Dispose();
            }
            catch (Exception ex)
            {
                ModLog.Warn($"Failed to dispose cached texture in MinigameRenderHelpers: {ex.Message}");
            }
        }

        public static GUIComponentStyle? GetStyle(string styleName)
        {
            if (string.IsNullOrWhiteSpace(styleName))
            {
                return null;
            }

            if (StyleCache.TryGetValue(styleName, out GUIComponentStyle? cached))
            {
                return cached;
            }

            GUIComponentStyle? resolved = GUIStyle.GetComponentStyle(styleName);
            if (resolved != null)
            {
                StyleCache[styleName] = resolved;
            }
            return resolved;
        }

        public static GUIComponentStyle? GetChildStyle(string parentStyleName, string childStyleName)
        {
            if (string.IsNullOrWhiteSpace(parentStyleName) || string.IsNullOrWhiteSpace(childStyleName))
            {
                return null;
            }

            var key = (parentStyleName, childStyleName);
            if (ChildStyleCache.TryGetValue(key, out GUIComponentStyle? cached))
            {
                return cached;
            }

            GUIComponentStyle? parent = GetStyle(parentStyleName);
            if (parent?.ChildStyles == null)
            {
                return null;
            }

            parent.ChildStyles.TryGetValue(childStyleName.ToIdentifier(), out GUIComponentStyle? child);
            if (child != null)
            {
                ChildStyleCache[key] = child;
            }
            return child;
        }

        public static Sprite? GetStyleSprite(
            string styleName,
            GUIComponent.ComponentState state = GUIComponent.ComponentState.None)
        {
            GUIComponentStyle? style = GetStyle(styleName);
            if (style?.Sprites == null)
            {
                return null;
            }

            if (!style.Sprites.TryGetValue(state, out var list) || list == null || list.Count == 0)
            {
                if (!style.Sprites.TryGetValue(GUIComponent.ComponentState.None, out list) || list == null || list.Count == 0)
                {
                    foreach (var anyList in style.Sprites.Values)
                    {
                        if (anyList != null && anyList.Count > 0)
                        {
                            list = anyList;
                            break;
                        }
                    }
                }
            }

            if (list == null)
            {
                return null;
            }

            for (int i = 0; i < list.Count; i++)
            {
                if (list[i]?.Sprite != null)
                {
                    return list[i].Sprite;
                }
            }

            return null;
        }

        public static bool DrawComponentStyle(
            SpriteBatch sb,
            string styleName,
            Rectangle rect,
            GUIComponent.ComponentState state = GUIComponent.ComponentState.None,
            Color? colorOverride = null)
        {
            GUIComponentStyle? style = GetStyle(styleName);
            if (style == null)
            {
                return false;
            }

            Color tint = colorOverride ?? GetStateColor(style, state);
            return TryDrawStyleSprite(sb, style, state, rect, tint);
        }

        public static bool DrawStyleSpriteFit(
            SpriteBatch sb,
            string styleName,
            Rectangle destRect,
            GUIComponent.ComponentState state = GUIComponent.ComponentState.None,
            Color? colorOverride = null,
            float rotation = 0f,
            SpriteEffects effects = SpriteEffects.None)
        {
            GUIComponentStyle? style = GetStyle(styleName);
            Sprite? sprite = GetStyleSprite(styleName, state);
            if (sprite == null || destRect.Width <= 0 || destRect.Height <= 0)
            {
                return false;
            }

            Color tint = colorOverride ?? (style != null ? GetStateColor(style, state) : Color.White);
            return DrawNativeSprite(sb, sprite, destRect, tint, rotation, effects);
        }

        public static Color GetStateColor(GUIComponentStyle style, GUIComponent.ComponentState state)
        {
            Color c = state switch
            {
                GUIComponent.ComponentState.Hover => style.HoverColor,
                GUIComponent.ComponentState.Pressed => style.PressedColor,
                GUIComponent.ComponentState.Selected => style.SelectedColor,
                GUIComponent.ComponentState.HoverSelected =>
                    (style.SelectedColor != Color.Transparent && style.SelectedColor.A > 0)
                        ? ((style.HoverColor != Color.Transparent && style.HoverColor.A > 0)
                            ? Color.Lerp(style.SelectedColor, style.HoverColor, 0.5f)
                            : style.SelectedColor)
                        : style.HoverColor,
                _ => style.Color
            };

            return (c == Color.Transparent || c.A == 0) ? Color.White : c;
        }

        public static bool DrawNativeSprite(
            SpriteBatch sb,
            Sprite? sprite,
            Vector2 center,
            float maxSize,
            Color? tint = null,
            float rotation = 0f,
            SpriteEffects effects = SpriteEffects.None)
        {
            if (sprite == null || maxSize <= 0.5f)
            {
                return false;
            }

            float srcW = Math.Max(1f, sprite.size.X);
            float srcH = Math.Max(1f, sprite.size.Y);
            float fitScale = Math.Min(maxSize / srcW, maxSize / srcH);

            sprite.Draw(sb, center, tint ?? Color.White, sprite.Origin, rotate: rotation, scale: fitScale, spriteEffect: effects);
            return true;
        }

        public static bool DrawNativeSprite(
            SpriteBatch sb,
            Sprite? sprite,
            Rectangle destRect,
            Color? tint = null,
            float rotation = 0f,
            SpriteEffects effects = SpriteEffects.None)
        {
            if (sprite == null || destRect.Width <= 0 || destRect.Height <= 0)
            {
                return false;
            }

            float srcW = Math.Max(1f, sprite.size.X);
            float srcH = Math.Max(1f, sprite.size.Y);
            float fitScale = Math.Min(destRect.Width / srcW, destRect.Height / srcH);

            sprite.Draw(sb, destRect.Center.ToVector2(), tint ?? Color.White, sprite.Origin, rotate: rotation, scale: fitScale, spriteEffect: effects);
            return true;
        }

        public static void DrawPanelBox(SpriteBatch sb, Rectangle rect, Color fill, Color border, int borderThickness = 1)
        {
            if (DrawComponentStyle(sb, "InnerFrame", rect, GUIComponent.ComponentState.None, fill) ||
                DrawComponentStyle(sb, "GUIFrame", rect, GUIComponent.ComponentState.None, fill))
            {
                if (borderThickness > 1)
                {
                    GUI.DrawRectangle(sb, rect, border, isFilled: false);
                }
                return;
            }

            GUI.DrawRectangle(sb, rect, fill, isFilled: true);
            for (int i = 0; i < borderThickness; i++)
            {
                var r = new Rectangle(rect.X + i, rect.Y + i, Math.Max(1, rect.Width - i * 2), Math.Max(1, rect.Height - i * 2));
                GUI.DrawRectangle(sb, r, border, isFilled: false);
            }
        }

        public static void DrawStatusLed(SpriteBatch sb, Vector2 center, float radius, Color color, bool lit)
        {
            int d = Math.Max(8, (int)MathF.Round(radius * 2.6f));
            var box = new Rectangle((int)MathF.Round(center.X - d * 0.5f), (int)MathF.Round(center.Y - d * 0.5f), d, d);

            string styleName = color == CriticalRed
                ? "IndicatorLightRed"
                : (color == AmberAlert ? "IndicatorLightYellow" : "IndicatorLightGreen");

            GUIComponent.ComponentState state = lit
                ? GUIComponent.ComponentState.Selected
                : GUIComponent.ComponentState.None;

            if (DrawStyleSpriteFit(sb, styleName, box, state, lit ? color : Color.White))
            {
                return;
            }

            DrawPanelBox(sb, box, new Color(16, 20, 24, 255), lit ? color : BorderSteel, 1);
            var inner = new Rectangle(box.X + 1, box.Y + 1, Math.Max(2, box.Width - 2), Math.Max(2, box.Height - 2));
            GUI.DrawRectangle(sb, inner, lit ? color : new Color(36, 42, 48, 255), isFilled: true);
        }

        public static void DrawChassisCornerBolts(SpriteBatch sb, Rectangle boxRect, float scale)
        {
            int inset = Math.Max(4, (int)MathF.Round(5f * scale));
            int size = Math.Max(4, (int)MathF.Round(6f * scale));

            var c0 = new Rectangle(boxRect.Left + inset, boxRect.Top + inset, size, size);
            var c1 = new Rectangle(boxRect.Right - inset - size, boxRect.Top + inset, size, size);
            var c2 = new Rectangle(boxRect.Left + inset, boxRect.Bottom - inset - size, size, size);
            var c3 = new Rectangle(boxRect.Right - inset - size, boxRect.Bottom - inset - size, size, size);

            Sprite? screwSprite = GetStyleSprite("ConnectionPanelScrew");
            if (screwSprite != null)
            {
                Color tint = new Color(190, 200, 205, 220);
                DrawNativeSprite(sb, screwSprite, c0, tint);
                DrawNativeSprite(sb, screwSprite, c1, tint);
                DrawNativeSprite(sb, screwSprite, c2, tint);
                DrawNativeSprite(sb, screwSprite, c3, tint);
                return;
            }

            GUI.DrawRectangle(sb, c0, BorderSteel, isFilled: true);
            GUI.DrawRectangle(sb, c1, BorderSteel, isFilled: true);
            GUI.DrawRectangle(sb, c2, BorderSteel, isFilled: true);
            GUI.DrawRectangle(sb, c3, BorderSteel, isFilled: true);
        }

        public static bool DrawActionButton(
            SpriteBatch sb,
            Rectangle rect,
            string label,
            Vector2 mousePos,
            Color accentColor,
            bool enabled = true,
            string styleName = "GUIButton")
        {
            bool hovered = enabled && rect.Contains(mousePos);
            bool pressed = hovered && (GameMain.Instance == null || GameMain.Instance.IsActive) && PlayerInput.PrimaryMouseButtonDown();

            GUIComponent.ComponentState state = !enabled
                ? GUIComponent.ComponentState.None
                : (pressed
                    ? GUIComponent.ComponentState.Pressed
                    : (hovered ? GUIComponent.ComponentState.Hover : GUIComponent.ComponentState.None));

            GUIComponentStyle? buttonStyle = GetStyle(styleName) ?? GetStyle("GUIButton");
            if (buttonStyle != null)
            {
                Color stateColor = !enabled ? buttonStyle.DisabledColor : GetStateColor(buttonStyle, state);
                if (!TryDrawStyleSprite(sb, buttonStyle, state, rect, stateColor))
                {
                    DrawPanelBox(sb, rect, stateColor, BorderSteel, 2);
                }

                if (hovered)
                {
                    GUI.DrawRectangle(sb, rect, accentColor * 0.75f, isFilled: false);
                }

                GUIComponentStyle? textStyle = GetChildStyle(buttonStyle.Name ?? styleName, "GUITextBlock");
                Color baseTextCol = textStyle?.TextColor ?? ButtonDarkText;
                Color textCol = !enabled ? baseTextCol * 0.65f : baseTextCol;

                DrawButtonFontCentered(sb, label, rect.Center.ToVector2(), textCol, scale: 0.78f * UiBoost);
                return hovered;
            }

            Color bg = !enabled
                ? new Color(82, 90, 88, 225)
                : (pressed ? new Color(140, 154, 148, 255) : (hovered ? new Color(188, 202, 196, 255) : new Color(156, 168, 162, 255)));
            Color border = !enabled ? BorderSteel : (hovered ? accentColor : new Color(84, 96, 92, 255));

            DrawPanelBox(sb, rect, bg, border, hovered ? 2 : 1);
            DrawButtonFontCentered(sb, label, rect.Center.ToVector2(), ButtonDarkText, scale: 0.78f * UiBoost);
            return hovered;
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
            AnalogDialStyle? styleOverride = null,
            Vector2? jitterOffset = null)
        {
            DrawAnalogDialCore(
                sb,
                center,
                radius,
                normalizedValue,
                topLabel,
                bottomReadout,
                needleColor,
                isFocused,
                styleOverride ?? AnalogDialStyle.Default,
                jitterOffset ?? Vector2.Zero);
        }

        private static GraphicsDevice? EnsureBasicDialTextures()
        {
            GraphicsDevice? gd = GameMain.Instance?.GraphicsDevice;
            if (gd == null || gd.IsDisposed)
            {
                return null;
            }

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
                if (existing != null && !existing.IsDisposed)
                {
                    return existing;
                }
                DialRustFaceCache.Remove(weatherSeed);
            }

            while (DialRustFaceCache.Count >= MaxCachedRustFaceTextures && DialRustFaceOrder.Count > 0)
            {
                int oldestSeed = DialRustFaceOrder.Dequeue();
                if (DialRustFaceCache.TryGetValue(oldestSeed, out Texture2D? oldTex))
                {
                    SafeDispose(oldTex);
                    DialRustFaceCache.Remove(oldestSeed);
                }
            }

            const int size = 128;
            var tex = new Texture2D(gd, size, size);
            Color[] data = new Color[size * size];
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
            AnalogDialStyle style,
            Vector2 jitterOffset)
        {
            GraphicsDevice? gd = EnsureBasicDialTextures();
            if (gd == null || _dialPixelTex == null || _dialCircleTex == null || !float.IsFinite(radius) || radius < 6f)
            {
                return;
            }

            Texture2D? rustFaceTex = style.ShowRustWeathering
                ? GetOrCreateRustFaceTexture(gd, style.WeatherSeed)
                : null;

            float tVal = float.IsFinite(normalizedValue) ? MathHelper.Clamp(normalizedValue, 0f, 1f) : 0f;
            Vector2 c = center + jitterOffset;

            DrawDialCircle(sb, c + new Vector2(0f, Math.Max(2f, radius * 0.10f)), radius * 1.18f, new Color(0, 0, 0, 145));

            Color bezelOuter = isFocused
                ? Color.Lerp(BorderSteel, CyanTelemetry, 0.35f)
                : new Color(84, 76, 68, 255);
            DrawDialCircle(sb, c, radius * 1.17f, bezelOuter);

            if (style.ShowKnurl)
            {
                DrawDialKnurl(sb, c, radius * 1.07f, radius * 1.18f, 32, new Color(16, 18, 20, 210));
            }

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
                DrawDialCircle(sb, c, faceR, RecessBg);
            }

            DrawCircleOutline(sb, c, faceR, new Color(12, 15, 18, 220), segments: 36, width: 2);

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
                    ? AmberAlert
                    : (isMajor ? new Color(235, 212, 196, 245) : new Color(185, 176, 168, 185));

                DrawDialSegment(sb, c, drawAng, rInner, rOuter, thick, tickColor);
            }

            float needleAngle = (style.StartAngleRad + tVal * style.SweepAngleRad) - MathHelper.PiOver2;
            Color needleFill = style.UseReferenceRedNeedle ? ReferenceNeedleRed : needleColor;

            DrawTaperedNeedle(sb, c + new Vector2(1.8f, 2.4f), needleAngle, faceR, new Color(0, 0, 0, 140), new Color(0, 0, 0, 140));
            DrawTaperedNeedle(sb, c, needleAngle, faceR, needleFill, ReferenceNeedleHighlight);

            if (style.ShowScrewCap)
            {
                Sprite? screwSprite = GetStyleSprite("ConnectionPanelScrew");
                if (screwSprite != null)
                {
                    float capSize = Math.Max(9f, radius * 0.40f);
                    DrawNativeSprite(sb, screwSprite, c, capSize, new Color(215, 218, 220, 245), needleAngle);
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
                DrawCenteredText(sb, topLabel, new Vector2(c.X, c.Y - radius * 1.16f - 9.5f * UiBoost), isFocused ? TextPrimary : TextMuted, 0.66f * UiBoost);
            }

            if (!string.IsNullOrEmpty(bottomReadout))
            {
                Color readoutCol = isFocused ? CyanTelemetry : needleFill;
                DrawCenteredText(sb, bottomReadout, new Vector2(c.X, c.Y + radius * 1.16f + 9.5f * UiBoost), readoutCol, 0.68f * UiBoost);
            }
        }

        private static void DrawTaperedNeedle(
            SpriteBatch sb,
            Vector2 center,
            float angleRad,
            float faceR,
            Color bodyColor,
            Color eyeColor)
        {
            if (_dialPixelTex == null || _dialPixelTex.IsDisposed) return;

            Vector2 dir = new Vector2(MathF.Cos(angleRad), MathF.Sin(angleRad));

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

                Vector2 p0 = center + dir * d0;
                float segLen = Math.Max(0.5f, d1 - d0);
                sb.Draw(_dialPixelTex, p0, null, bodyColor, angleRad, new Vector2(0f, 0.5f), new Vector2(segLen, thick), SpriteEffects.None, 0f);
            }

            Vector2 hubPos = center - dir * (faceR * 0.08f);
            float hubR = Math.Max(3.6f, faceR * 0.15f);
            DrawDialCircle(sb, hubPos, hubR, bodyColor);
            DrawDialCircle(sb, hubPos, hubR * 0.48f, eyeColor);
        }

        private static void DrawDialZones(SpriteBatch sb, Vector2 c, float arcR, AnalogDialStyle style)
        {
            const int segments = 32;
            for (int i = 0; i < segments; i++)
            {
                float f0 = i / (float)segments;
                float f1 = (i + 1) / (float)segments;
                float fm = (f0 + f1) * 0.5f;

                Color? zoneCol = null;
                if (style.SafeZoneStart >= 0f && fm >= style.SafeZoneStart && fm <= style.SafeZoneEnd)
                    zoneCol = NominalGreen * 0.65f;
                else if (fm >= style.DangerZoneStart)
                    zoneCol = AmberAlert * 0.85f;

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
            Vector2 dir = new Vector2(MathF.Cos(angleRad), MathF.Sin(angleRad));
            Vector2 start = origin + dir * rStart;
            float len = Math.Max(0.5f, rEnd - rStart);

            sb.Draw(_dialPixelTex, start, null, color, angleRad, new Vector2(0f, 0.5f), new Vector2(len, thickness), SpriteEffects.None, 0f);
        }

        private static void DrawDialCircle(SpriteBatch sb, Vector2 center, float radius, Color color)
        {
            if (_dialCircleTex == null || _dialCircleTex.IsDisposed || radius <= 0.1f) return;
            float scale = (radius * 2f) / _dialCircleTex.Width;
            sb.Draw(_dialCircleTex, center, null, color, 0f, new Vector2(_dialCircleTex.Width * 0.5f, _dialCircleTex.Height * 0.5f), scale, SpriteEffects.None, 0f);
        }

        public static void DrawFilledCircle(SpriteBatch sb, Vector2 center, float radius, Color color)
        {
            if (!float.IsFinite(radius) || radius <= 0.2f) return;

            if (EnsureBasicDialTextures() != null && _dialCircleTex != null && !_dialCircleTex.IsDisposed)
            {
                DrawDialCircle(sb, center, radius, color);
                return;
            }

            int r = (int)MathF.Ceiling(radius);
            float rSq = radius * radius;
            for (int dy = -r; dy <= r; dy++)
            {
                float rem = rSq - dy * dy;
                if (rem < 0f) continue;
                int halfW = (int)MathF.Round(MathF.Sqrt(rem));
                if (halfW <= 0) continue;

                int y = (int)MathF.Round(center.Y + dy);
                int x = (int)MathF.Round(center.X - halfW);
                GUI.DrawRectangle(sb, new Rectangle(x, y, halfW * 2, 1), color, isFilled: true);
            }
        }

        public static void DrawCircleOutline(SpriteBatch sb, Vector2 center, float radius, Color color, int segments = 24, int width = 1)
        {
            if (!float.IsFinite(radius) || radius <= 1f || segments < 3) return;

            Vector2 prev = center + new Vector2(radius, 0f);
            for (int i = 1; i <= segments; i++)
            {
                float angle = (i / (float)segments) * MathHelper.TwoPi;
                Vector2 next = center + new Vector2(MathF.Cos(angle) * radius, MathF.Sin(angle) * radius);
                GUI.DrawLine(sb, prev, next, color, width: width);
                prev = next;
            }
        }

        public static void DrawDashedLine(SpriteBatch sb, Vector2 start, Vector2 end, Color color, float dashLength = 6f, float gapLength = 4f, int width = 1)
        {
            Vector2 delta = end - start;
            float totalLen = delta.Length();
            if (!float.IsFinite(totalLen) || totalLen <= 0.5f) return;

            Vector2 dir = delta / totalLen;
            float step = Math.Max(2f, dashLength + gapLength);
            for (float d = 0f; d < totalLen; d += step)
            {
                float segEnd = Math.Min(totalLen, d + dashLength);
                GUI.DrawLine(sb, start + dir * d, start + dir * segEnd, color, width: width);
            }
        }

        public static void DrawPipeSegment(SpriteBatch sb, Vector2 start, Vector2 end, float thickness, Color pipeColor, Color? highlightColor = null)
        {
            int outerW = Math.Max(3, (int)MathF.Round(thickness + 2f));
            int innerW = Math.Max(1, (int)MathF.Round(thickness));
            GUI.DrawLine(sb, start, end, BorderSteel, width: outerW);
            GUI.DrawLine(sb, start, end, pipeColor, width: innerW);

            if (highlightColor.HasValue && innerW >= 3)
            {
                GUI.DrawLine(sb, start, end, highlightColor.Value, width: Math.Max(1, innerW / 3));
            }
        }

        public static void DrawToggleSwitch(SpriteBatch sb, Rectangle rect, bool isOn, Color onColor, Color offColor, string? label = null)
        {
            GUIComponent.ComponentState state = isOn
                ? GUIComponent.ComponentState.Selected
                : GUIComponent.ComponentState.None;

            if (!DrawStyleSpriteFit(sb, "SwitchHorizontal", rect, state, Color.White))
            {
                DrawPanelBox(sb, rect, RecessBg, isOn ? onColor : BorderSteel, 1);

                int pad = 2;
                int knobW = Math.Max(6, rect.Width / 2 - pad);
                int knobH = Math.Max(6, rect.Height - pad * 2);
                int knobX = isOn ? (rect.Right - pad - knobW) : (rect.X + pad);
                var knobRect = new Rectangle(knobX, rect.Y + pad, knobW, knobH);

                GUI.DrawRectangle(sb, knobRect, isOn ? onColor : offColor, isFilled: true);
            }

            if (!string.IsNullOrEmpty(label))
            {
                DrawCenteredText(sb, label, new Vector2(rect.Center.X, rect.Y - 8f * UiBoost), isOn ? onColor : TextMuted, 0.62f * UiBoost);
            }
        }

        public static GUIFont? SelectCrispFont(float desiredPixelHeight, out float drawScale)
        {
            return CompactOverlayFrame.SelectNativeFontForHeight(desiredPixelHeight, out drawScale);
        }

        public static Vector2 MeasureSmallText(string text, float scale = 0.70f)
        {
            GUIFont? font = GUIStyle.SmallFont ?? GUIStyle.Font;
            if (font == null || string.IsNullOrEmpty(text))
            {
                return Vector2.Zero;
            }
            return font.MeasureString(text) * scale;
        }

        public static void DrawCenteredText(SpriteBatch sb, string text, Vector2 center, Color color, float scale = 0.72f)
        {
            GUIFont? font = GUIStyle.SmallFont ?? GUIStyle.Font;
            if (font == null || string.IsNullOrEmpty(text)) return;

            Vector2 size = font.MeasureString(text) * scale;
            Vector2 pos = new Vector2(MathF.Round(center.X - size.X * 0.5f), MathF.Round(center.Y - size.Y * 0.5f));
            font.DrawString(sb, text, pos, color, 0f, Vector2.Zero, scale, SpriteEffects.None, 0f);
        }

        private static void DrawButtonFontCentered(SpriteBatch sb, string text, Vector2 center, Color color, float scale = 0.78f)
        {
            GUIFont? font = GUIStyle.SubHeadingFont ?? GUIStyle.Font ?? GUIStyle.SmallFont;
            if (font == null || string.IsNullOrEmpty(text)) return;

            Vector2 size = font.MeasureString(text) * scale;
            Vector2 pos = new Vector2(MathF.Round(center.X - size.X * 0.5f), MathF.Round(center.Y - size.Y * 0.5f));
            font.DrawString(sb, text, pos, color, 0f, Vector2.Zero, scale, SpriteEffects.None, 0f);
        }

        public static void DrawLeftText(SpriteBatch sb, string text, Vector2 topLeft, Color color, float scale = 0.70f)
        {
            GUIFont? font = GUIStyle.SmallFont ?? GUIStyle.Font;
            if (font == null || string.IsNullOrEmpty(text)) return;

            font.DrawString(sb, text, new Vector2(MathF.Round(topLeft.X), MathF.Round(topLeft.Y)), color, 0f, Vector2.Zero, scale, SpriteEffects.None, 0f);
        }

        public static void DrawRightText(SpriteBatch sb, string text, Vector2 topRight, Color color, float scale = 0.70f)
        {
            GUIFont? font = GUIStyle.SmallFont ?? GUIStyle.Font;
            if (font == null || string.IsNullOrEmpty(text)) return;

            Vector2 size = font.MeasureString(text) * scale;
            font.DrawString(sb, text, new Vector2(MathF.Round(topRight.X - size.X), MathF.Round(topRight.Y)), color, 0f, Vector2.Zero, scale, SpriteEffects.None, 0f);
        }

        public static UISprite? GetFirstStyleUiSprite(
            GUIComponentStyle? style,
            GUIComponent.ComponentState state = GUIComponent.ComponentState.None)
        {
            if (style?.Sprites == null)
            {
                return null;
            }

            if (!style.Sprites.TryGetValue(state, out var spriteList) || spriteList == null || spriteList.Count == 0)
            {
                if (!style.Sprites.TryGetValue(GUIComponent.ComponentState.None, out spriteList) || spriteList == null || spriteList.Count == 0)
                {
                    return null;
                }
            }

            return spriteList[0];
        }

        public static bool DrawStyleNode(
            SpriteBatch sb,
            GUIComponentStyle? style,
            Rectangle rect,
            GUIComponent.ComponentState state,
            Color color)
        {
            if (style?.Sprites == null || rect.Width <= 0 || rect.Height <= 0)
            {
                return false;
            }

            if (!style.Sprites.TryGetValue(state, out var spriteList) || spriteList == null || spriteList.Count == 0)
            {
                if (!style.Sprites.TryGetValue(GUIComponent.ComponentState.None, out spriteList) || spriteList == null || spriteList.Count == 0)
                {
                    return false;
                }
            }

            bool drew = false;
            for (int i = 0; i < spriteList.Count; i++)
            {
                UISprite uiSprite = spriteList[i];
                if (uiSprite?.Sprite != null)
                {
                    uiSprite.Draw(sb, rect, color);
                    drew = true;
                }
            }
            return drew;
        }

        public static bool TryGetDeviceProgressBarSprites(out UISprite? frameUi, out UISprite? sliderUi)
        {
            GUIComponentStyle? frameStyle = GetChildStyle("DeviceProgressBar", "GUIFrame");
            GUIComponentStyle? sliderStyle = GetChildStyle("DeviceProgressBar", "Slider");
            frameUi = GetFirstStyleUiSprite(frameStyle);
            sliderUi = GetFirstStyleUiSprite(sliderStyle);
            return frameUi?.Sprite?.Texture != null
                && !frameUi.Sprite.Texture.IsDisposed
                && sliderUi?.Sprite?.Texture != null
                && !sliderUi.Sprite.Texture.IsDisposed;
        }

        public static Rectangle GetDeviceProgressBarTrackRect(UISprite frameUi, Rectangle barRect, int insetY = 0)
        {
            Rectangle fSrc = frameUi.Sprite!.SourceRect;
            int sliceL = fSrc.Width == 134 ? 30 : Math.Max(4, fSrc.Width / 5);
            int sliceR = fSrc.Width == 134 ? 30 : Math.Max(4, fSrc.Width / 5);
            float capScale = Math.Min(1f, Math.Min(barRect.Height / (float)Math.Max(1, fSrc.Height), barRect.Width / (float)Math.Max(1, sliceL + sliceR)));
            int leftCapW = (int)MathF.Round(sliceL * capScale);
            int rightCapW = (int)MathF.Round(sliceR * capScale);

            int trackInsetL = Math.Max(4, (int)MathF.Round(leftCapW * 0.42f));
            int trackInsetR = Math.Max(4, (int)MathF.Round(rightCapW * 0.42f));
            return new Rectangle(
                barRect.X + trackInsetL,
                barRect.Y + insetY,
                Math.Max(4, barRect.Width - trackInsetL - trackInsetR),
                Math.Max(4, barRect.Height - insetY * 2));
        }

        /// <summary>
        /// Desenha uma barra DeviceProgressBar vanilla (style.xml) com recorte horizontal preciso no 9-slice,
        /// sem alterar o ScissorRectangle ativo do SpriteBatch. Inclui fallback para GUIProgressBar.
        /// </summary>
        public static void DrawDeviceProgressBar(
            SpriteBatch sb,
            Rectangle barRect,
            float valueNorm,
            Color fillColor,
            Color? frameTint = null)
        {
            if (barRect.Width <= 4 || barRect.Height <= 4)
            {
                return;
            }

            float clampedVal = Math.Clamp(valueNorm, 0f, 1f);
            if (TryGetDeviceProgressBarSprites(out UISprite? frameUi, out UISprite? sliderUi))
            {
                DrawHorizontalClippedDeviceBarSprite(sb, frameUi!, barRect, barRect.X, barRect.Right, frameTint ?? Color.White);
                Rectangle trackRect = GetDeviceProgressBarTrackRect(frameUi!, barRect);
                if (clampedVal > 0.001f)
                {
                    int needleX = Math.Clamp(trackRect.X + (int)MathF.Round(trackRect.Width * clampedVal), trackRect.X, trackRect.Right);
                    int clipFillEnd = clampedVal >= 0.999f ? barRect.Right : needleX;
                    DrawHorizontalClippedDeviceBarSprite(sb, sliderUi!, barRect, barRect.X, clipFillEnd, fillColor);
                }
                return;
            }

            GUIComponentStyle? barStyle = GetStyle("GUIProgressBar");
            GUIComponentStyle? frameStyle = GetChildStyle("GUIProgressBar", "GUIFrame");
            GUIComponentStyle? sliderStyle = GetChildStyle("GUIProgressBar", "Slider");

            if (!DrawStyleNode(sb, frameStyle, barRect, GUIComponent.ComponentState.None, frameTint ?? Color.White))
            {
                DrawPanelBox(sb, barRect, new Color(14, 18, 20, 250), BorderSteel, 1);
            }

            Vector4 pad = barStyle?.Padding ?? new Vector4(3f, 3f, 3f, 3f);
            int padL = Math.Clamp((int)MathF.Round(pad.X), 1, Math.Max(1, barRect.Width / 6));
            int padT = Math.Clamp((int)MathF.Round(pad.Y), 1, Math.Max(1, barRect.Height / 4));
            int padR = Math.Clamp((int)MathF.Round(pad.Z), 1, Math.Max(1, barRect.Width / 6));
            int padB = Math.Clamp((int)MathF.Round(pad.W), 1, Math.Max(1, barRect.Height / 4));

            Rectangle innerRect = new Rectangle(
                barRect.X + padL,
                barRect.Y + padT,
                Math.Max(2, barRect.Width - padL - padR),
                Math.Max(2, barRect.Height - padT - padB));

            int fillW = (int)MathF.Round(innerRect.Width * clampedVal);
            if (fillW > 0)
            {
                Rectangle fillRect = new Rectangle(innerRect.X, innerRect.Y, fillW, innerRect.Height);
                if (!DrawStyleNode(sb, sliderStyle, fillRect, GUIComponent.ComponentState.None, fillColor))
                {
                    GUI.DrawRectangle(sb, fillRect, fillColor, isFilled: true);
                }
            }
        }

        public static void DrawHorizontalClippedDeviceBarSprite(
            SpriteBatch sb,
            UISprite uiSprite,
            Rectangle destRect,
            int clipX0,
            int clipX1,
            Color color)
        {
            Sprite? sprite = uiSprite.Sprite;
            Texture2D? tex = sprite?.Texture;
            if (sprite == null || tex == null || tex.IsDisposed || destRect.Width <= 0 || destRect.Height <= 0)
            {
                return;
            }

            int cx0 = Math.Clamp(clipX0, destRect.X, destRect.Right);
            int cx1 = Math.Clamp(clipX1, destRect.X, destRect.Right);
            if (cx1 <= cx0)
            {
                return;
            }

            Rectangle src = sprite.SourceRect;
            if (src.Width <= 0 || src.Height <= 0)
            {
                return;
            }

            // Geometria 9-slice do DeviceProgressBar no Content/UI/style.xml (134x67 | X: 30/74/30 | Y: 32/3/32).
            if (src.Width != 134 || src.Height != 67)
            {
                if (cx0 == destRect.X && cx1 == destRect.Right)
                {
                    uiSprite.Draw(sb, destRect, color);
                }
                else
                {
                    float u0 = (cx0 - destRect.X) / (float)destRect.Width;
                    float u1 = (cx1 - destRect.X) / (float)destRect.Width;
                    int sx0 = src.X + (int)MathF.Round(src.Width * u0);
                    int sx1 = src.X + (int)MathF.Round(src.Width * u1);
                    int sw = Math.Max(1, sx1 - sx0);
                    if (sx0 + sw > src.Right) sw = Math.Max(1, src.Right - sx0);
                    sb.Draw(tex, new Rectangle(cx0, destRect.Y, cx1 - cx0, destRect.Height), new Rectangle(sx0, src.Y, sw, src.Height), color);
                }
                return;
            }

            const int sL = 30;
            const int sM = 74;
            const int sR = 30;
            const int sT = 32;
            const int sMH = 3;
            const int sB = 32;

            float capScale = Math.Min(1f, Math.Min(destRect.Height / (float)src.Height, destRect.Width / (float)(sL + sR)));
            int dL = Math.Max(1, (int)MathF.Round(sL * capScale));
            int dR = Math.Max(1, (int)MathF.Round(sR * capScale));
            if (dL + dR > destRect.Width)
            {
                dL = destRect.Width / 2;
                dR = destRect.Width - dL;
            }
            int dM = destRect.Width - dL - dR;

            float vScale = destRect.Height / (float)src.Height;
            int dT = Math.Clamp((int)MathF.Round(sT * vScale), 1, Math.Max(1, destRect.Height / 2));
            int dB = Math.Clamp((int)MathF.Round(sB * vScale), 1, Math.Max(1, destRect.Height - dT));
            int dMH = Math.Max(0, destRect.Height - dT - dB);

            int dx0 = destRect.X;
            int dx1 = dx0 + dL;
            int dx2 = dx1 + dM;

            DrawClippedDeviceBarRowBand(sb, tex, dx0, dL, src.X, sL, destRect.Y, dT, dMH, dB, src.Y, sT, sMH, sB, cx0, cx1, color);
            if (dM > 0)
            {
                DrawClippedDeviceBarRowBand(sb, tex, dx1, dM, src.X + sL, sM, destRect.Y, dT, dMH, dB, src.Y, sT, sMH, sB, cx0, cx1, color);
            }
            DrawClippedDeviceBarRowBand(sb, tex, dx2, dR, src.X + sL + sM, sR, destRect.Y, dT, dMH, dB, src.Y, sT, sMH, sB, cx0, cx1, color);
        }

        private static void DrawClippedDeviceBarRowBand(
            SpriteBatch sb,
            Texture2D tex,
            int bandDestX,
            int bandDestW,
            int bandSrcX,
            int bandSrcW,
            int destY,
            int dT,
            int dMH,
            int dB,
            int srcY,
            int sT,
            int sMH,
            int sB,
            int clipX0,
            int clipX1,
            Color color)
        {
            if (bandDestW <= 0) return;

            int ov0 = Math.Max(bandDestX, clipX0);
            int ov1 = Math.Min(bandDestX + bandDestW, clipX1);
            if (ov1 <= ov0) return;

            float u0 = (ov0 - bandDestX) / (float)bandDestW;
            float u1 = (ov1 - bandDestX) / (float)bandDestW;
            int maxSx = bandSrcX + bandSrcW;
            int sx0 = Math.Clamp(bandSrcX + (int)MathF.Round(bandSrcW * u0), bandSrcX, maxSx - 1);
            int sx1 = Math.Clamp(bandSrcX + (int)MathF.Round(bandSrcW * u1), sx0 + 1, maxSx);
            int sw = sx1 - sx0;
            int dw = ov1 - ov0;

            if (dT > 0)
            {
                sb.Draw(tex, new Rectangle(ov0, destY, dw, dT), new Rectangle(sx0, srcY, sw, sT), color);
            }
            if (dMH > 0)
            {
                sb.Draw(tex, new Rectangle(ov0, destY + dT, dw, dMH), new Rectangle(sx0, srcY + sT, sw, sMH), color);
            }
            if (dB > 0)
            {
                sb.Draw(tex, new Rectangle(ov0, destY + dT + dMH, dw, dB), new Rectangle(sx0, srcY + sT + sMH, sw, sB), color);
            }
        }

        private static bool TryDrawStyleSprite(
            SpriteBatch sb,
            GUIComponentStyle style,
            GUIComponent.ComponentState state,
            Rectangle rect,
            Color color)
        {
            if (style.Sprites == null) return false;

            if (!style.Sprites.TryGetValue(state, out var spriteList) || spriteList == null || spriteList.Count == 0)
            {
                if (!style.Sprites.TryGetValue(GUIComponent.ComponentState.None, out spriteList) || spriteList == null || spriteList.Count == 0)
                {
                    return false;
                }
            }

            foreach (UISprite? uiSprite in spriteList)
            {
                uiSprite?.Draw(sb, rect, color);
            }
            return true;
        }
    }
}
#endif