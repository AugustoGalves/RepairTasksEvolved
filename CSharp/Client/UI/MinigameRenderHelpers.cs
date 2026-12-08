#if CLIENT
using System;
using Barotrauma;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using RepairTasksEvolved.Client.Minigames;

namespace RepairTasksEvolved.Client.UI
{
    public static class MinigameRenderHelpers
    {
        // Vanilla GUIStyle-backed palette (automatically adapts to vanilla style changes)
        public static Color ChassisDark => GUIStyle.GetComponentStyle("ItemUI")?.Color ?? new Color(18, 23, 28, 246);
        public static Color ChassisHeader => new Color(28, 36, 44, 252);
        public static Color RecessBg => new Color(11, 15, 19, 248);
        public static Color BorderSteel => GUIStyle.GetComponentStyle("ItemUI")?.OutlineColor ?? new Color(76, 94, 110, 255);
        public static Color BorderHighlight => GUIStyle.TextColorDim;
        public static Color TextPrimary => GUIStyle.TextColorBright;
        public static Color TextMuted => GUIStyle.TextColorDim;
        public static Color HeadingVanilla => new Color(196, 186, 143, 255);

        public static Color NominalGreen => GUIStyle.Green;
        public static Color AmberAlert => GUIStyle.Orange;
        public static Color CriticalRed => GUIStyle.Red;
        public static Color CyanTelemetry => GUIStyle.Blue;

        private static float UiBoost => Math.Clamp(GUI.Scale, 0.85f, 1.5f) * CompactOverlayFrame.EffectiveDisplayBoost;

        public static void DrawPanelBox(SpriteBatch sb, Rectangle rect, Color fill, Color border, int borderThickness = 1)
        {
            GUI.DrawRectangle(sb, rect, fill, isFilled: true);
            for (int i = 0; i < borderThickness; i++)
            {
                var r = new Rectangle(rect.X + i, rect.Y + i, Math.Max(1, rect.Width - i * 2), Math.Max(1, rect.Height - i * 2));
                GUI.DrawRectangle(sb, r, border, isFilled: false);
            }
        }

        public static void DrawStatusLed(SpriteBatch sb, Vector2 center, float radius, Color color, bool lit)
        {
            Color core = lit ? color : new Color(36, 42, 48, 255);
            int d = Math.Max(4, (int)(radius * 2f));
            var box = new Rectangle((int)(center.X - radius), (int)(center.Y - radius), d, d);
            GUI.DrawRectangle(sb, box, core, isFilled: true);
            GUI.DrawRectangle(sb, box, BorderSteel, isFilled: false);

            if (lit)
            {
                var glow = new Rectangle(box.X - 2, box.Y - 2, box.Width + 4, box.Height + 4);
                GUI.DrawRectangle(sb, glow, new Color(color.R, color.G, color.B, (byte)70), isFilled: false);
            }
        }

        public static bool DrawActionButton(
            SpriteBatch sb,
            Rectangle rect,
            string label,
            Vector2 mousePos,
            Color accentColor,
            bool enabled = true)
        {
            bool hovered = enabled && rect.Contains(mousePos);
            bool pressed = hovered && PlayerInput.PrimaryMouseButtonDown();

            GUIComponentStyle? buttonStyle = GUIStyle.GetComponentStyle("GUIButton");
            if (buttonStyle != null)
            {
                GUIComponent.ComponentState state = !enabled
                    ? GUIComponent.ComponentState.None
                    : (pressed
                        ? GUIComponent.ComponentState.Pressed
                        : (hovered ? GUIComponent.ComponentState.Hover : GUIComponent.ComponentState.None));

                Color stateColor = !enabled
                    ? buttonStyle.DisabledColor
                    : (pressed
                        ? buttonStyle.PressedColor
                        : (hovered ? buttonStyle.HoverColor : buttonStyle.Color));

                if (!enabled && (stateColor == Color.Transparent || stateColor.A == 0))
                {
                    stateColor = new Color(115, 124, 120, 210);
                }
                else if (stateColor == Color.Transparent || stateColor.A == 0)
                {
                    stateColor = pressed
                        ? new Color(152, 166, 160, 255)
                        : (hovered ? new Color(214, 226, 220, 255) : new Color(178, 190, 184, 255));
                }

                if (buttonStyle.Sprites != null &&
                    buttonStyle.Sprites.TryGetValue(state, out var spriteList) &&
                    spriteList != null &&
                    spriteList.Count > 0)
                {
                    foreach (UISprite uiSprite in spriteList)
                    {
                        uiSprite.Draw(sb, rect, stateColor);
                    }
                }
                else if (buttonStyle.Sprites != null &&
                         buttonStyle.Sprites.TryGetValue(GUIComponent.ComponentState.None, out var defaultSprites) &&
                         defaultSprites != null &&
                         defaultSprites.Count > 0)
                {
                    foreach (UISprite uiSprite in defaultSprites)
                    {
                        uiSprite.Draw(sb, rect, stateColor);
                    }
                }
                else
                {
                    DrawPanelBox(sb, rect, stateColor, BorderSteel, 2);
                }

                Color darkText = !enabled
                    ? new Color(36, 44, 42, 200)
                    : new Color(18, 26, 26, 255);

                DrawButtonFontCentered(sb, label, rect.Center.ToVector2(), darkText, scale: 0.78f * UiBoost);
                return hovered;
            }

            Color bg = !enabled
                ? new Color(82, 90, 88, 225)
                : (pressed
                    ? new Color(140, 154, 148, 255)
                    : (hovered ? new Color(188, 202, 196, 255) : new Color(156, 168, 162, 255)));
            Color border = !enabled ? BorderSteel : (hovered ? accentColor : new Color(84, 96, 92, 255));
            Color textCol = !enabled ? new Color(36, 44, 42, 200) : new Color(18, 26, 26, 255);

            DrawPanelBox(sb, rect, bg, border, hovered ? 2 : 1);
            DrawButtonFontCentered(sb, label, rect.Center.ToVector2(), textCol, scale: 0.78f * UiBoost);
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
            bool isFocused)
        {
            normalizedValue = MathHelper.Clamp(normalizedValue, 0f, 1f);

            int dia = (int)(radius * 2f);
            var bezel = new Rectangle((int)(center.X - radius), (int)(center.Y - radius), dia, dia);
            DrawPanelBox(sb, bezel, RecessBg, isFocused ? CyanTelemetry : BorderSteel, isFocused ? 2 : 1);

            const int tickCount = 9;
            for (int i = 0; i < tickCount; i++)
            {
                float t = i / (float)(tickCount - 1);
                float angle = MathHelper.ToRadians(-135f + t * 270f) - MathHelper.PiOver2;
                Vector2 dir = new Vector2(MathF.Cos(angle), MathF.Sin(angle));
                Vector2 p1 = center + dir * (radius * 0.72f);
                Vector2 p2 = center + dir * (radius * 0.92f);
                GUI.DrawLine(sb, p1, p2, BorderHighlight, width: 1);
            }

            float valAngle = MathHelper.ToRadians(-135f + normalizedValue * 270f) - MathHelper.PiOver2;
            Vector2 tip = center + new Vector2(MathF.Cos(valAngle), MathF.Sin(valAngle)) * (radius * 0.78f);
            GUI.DrawLine(sb, center, tip, needleColor, width: 2);

            GUI.DrawRectangle(sb, new Rectangle((int)center.X - 2, (int)center.Y - 2, 4, 4), TextPrimary, isFilled: true);

            if (!string.IsNullOrEmpty(topLabel))
            {
                DrawCenteredText(sb, topLabel, new Vector2(center.X, center.Y - radius - 9.5f * UiBoost), TextMuted, 0.66f * UiBoost);
            }

            if (!string.IsNullOrEmpty(bottomReadout))
            {
                DrawCenteredText(sb, bottomReadout, new Vector2(center.X, center.Y + radius + 9.5f * UiBoost), needleColor, 0.68f * UiBoost);
            }
        }

        public static void DrawLinearGauge(
            SpriteBatch sb,
            Rectangle rect,
            float normalizedValue,
            float? targetMin,
            float? targetMax,
            Color barColor,
            bool vertical = false)
        {
            normalizedValue = MathHelper.Clamp(normalizedValue, 0f, 1f);
            DrawPanelBox(sb, rect, RecessBg, BorderSteel, 1);

            if (targetMin.HasValue && targetMax.HasValue)
            {
                float t0 = MathHelper.Clamp(targetMin.Value, 0f, 1f);
                float t1 = MathHelper.Clamp(targetMax.Value, 0f, 1f);
                Rectangle band = vertical
                    ? new Rectangle(rect.X + 2, rect.Bottom - (int)(rect.Height * t1), rect.Width - 4, Math.Max(2, (int)(rect.Height * (t1 - t0))))
                    : new Rectangle(rect.X + (int)(rect.Width * t0), rect.Y + 2, Math.Max(2, (int)(rect.Width * (t1 - t0))), rect.Height - 4);

                GUI.DrawRectangle(sb, band, new Color(NominalGreen.R, NominalGreen.G, NominalGreen.B, (byte)65), isFilled: true);
                GUI.DrawRectangle(sb, band, NominalGreen, isFilled: false);
            }

            if (vertical)
            {
                int fillH = (int)((rect.Height - 4) * normalizedValue);
                var fillRect = new Rectangle(rect.X + 2, rect.Bottom - 2 - fillH, rect.Width - 4, Math.Max(0, fillH));
                GUI.DrawRectangle(sb, fillRect, barColor, isFilled: true);
            }
            else
            {
                int fillW = (int)((rect.Width - 4) * normalizedValue);
                var fillRect = new Rectangle(rect.X + 2, rect.Y + 2, Math.Max(0, fillW), rect.Height - 4);
                GUI.DrawRectangle(sb, fillRect, barColor, isFilled: true);
            }
        }

        public static void DrawSegmentedWire(SpriteBatch sb, Vector2 start, Vector2 end, Color color, int thickness = 3)
        {
            const int segments = 14;
            float sag = Math.Min(26f, Vector2.Distance(start, end) * 0.22f);
            Vector2 prev = start;

            for (int i = 1; i <= segments; i++)
            {
                float t = i / (float)segments;
                Vector2 pt = Vector2.Lerp(start, end, t);
                pt.Y += MathF.Sin(t * MathF.PI) * sag;
                GUI.DrawLine(sb, prev, pt, color, width: thickness);
                prev = pt;
            }
        }

        public static void DrawCircleOutline(SpriteBatch sb, Vector2 center, float radius, Color color, int segments = 32, int width = 1)
        {
            if (radius <= 1f)
            {
                return;
            }

            Vector2 prev = center + new Vector2(radius, 0f);
            for (int i = 1; i <= segments; i++)
            {
                float angle = (i / (float)segments) * MathHelper.TwoPi;
                Vector2 next = center + new Vector2(MathF.Cos(angle) * radius, MathF.Sin(angle) * radius);
                GUI.DrawLine(sb, prev, next, color, width: width);
                prev = next;
            }
        }

        public static void DrawCenteredText(SpriteBatch sb, string text, Vector2 center, Color color, float scale = 0.72f)
        {
            GUIFont font = GUIStyle.SmallFont ?? GUIStyle.Font;
            if (font == null || string.IsNullOrEmpty(text))
            {
                return;
            }

            Vector2 size = font.MeasureString(text) * scale;
            Vector2 pos = new Vector2(MathF.Round(center.X - size.X * 0.5f), MathF.Round(center.Y - size.Y * 0.5f));
            font.DrawString(sb, text, pos, color, rotation: 0f, origin: Vector2.Zero, scale: scale, spriteEffects: SpriteEffects.None, layerDepth: 0f);
        }

        private static void DrawButtonFontCentered(SpriteBatch sb, string text, Vector2 center, Color color, float scale = 0.78f)
        {
            GUIFont font = GUIStyle.Font ?? GUIStyle.SmallFont;
            if (font == null || string.IsNullOrEmpty(text))
            {
                return;
            }

            Vector2 size = font.MeasureString(text) * scale;
            Vector2 pos = new Vector2(MathF.Round(center.X - size.X * 0.5f), MathF.Round(center.Y - size.Y * 0.5f));
            font.DrawString(sb, text, pos, color, rotation: 0f, origin: Vector2.Zero, scale: scale, spriteEffects: SpriteEffects.None, layerDepth: 0f);
        }

        public static void DrawLeftText(SpriteBatch sb, string text, Vector2 topLeft, Color color, float scale = 0.70f)
        {
            GUIFont font = GUIStyle.SmallFont ?? GUIStyle.Font;
            if (font == null || string.IsNullOrEmpty(text))
            {
                return;
            }

            font.DrawString(sb, text, new Vector2(MathF.Round(topLeft.X), MathF.Round(topLeft.Y)), color, 0f, Vector2.Zero, scale, SpriteEffects.None, 0f);
        }
    }
}
#endif