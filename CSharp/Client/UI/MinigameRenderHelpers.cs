#if CLIENT
using System;
using System.Collections.Generic;
using Barotrauma;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace RepairTasksEvolved.Client.UI
{
    public static class MinigameRenderHelpers
    {
        private static readonly Dictionary<string, ItemPrefab?> ItemPrefabCache =
            new Dictionary<string, ItemPrefab?>(StringComparer.OrdinalIgnoreCase);

        private static readonly Dictionary<string, GUIComponentStyle?> StyleCache =
            new Dictionary<string, GUIComponentStyle?>(StringComparer.OrdinalIgnoreCase);

        // Paleta vinculada diretamente ao Content/UI/style.xml via GUIStyle
        public static Color ChassisDark => GetStyle("ItemUI")?.Color ?? new Color(18, 23, 28, 246);
        public static Color ChassisHeader => GetStyle("GUIFrame")?.Color ?? new Color(28, 36, 44, 252);
        public static Color RecessBg => GetStyle("InnerFrame")?.Color ?? new Color(11, 15, 19, 248);
        public static Color BorderSteel => GetStyle("InnerFrame")?.OutlineColor
                                           ?? GetStyle("ItemUI")?.OutlineColor
                                           ?? new Color(76, 94, 110, 255);
        public static Color BorderHighlight => GUIStyle.TextColorDim;

        // Cores de texto nativas do style.xml
        public static Color TextPrimary => GUIStyle.TextColorBright;
        public static Color TextMuted => GUIStyle.TextColorDim;
        public static Color HeadingVanilla => GUIStyle.TextColorNormal;
        public static Color ButtonDarkText => GetChildStyle("GUIButton", "GUITextBlock")?.TextColor
                                              ?? GUIStyle.TextColorDark;

        // Cores semânticas nativas do style.xml
        public static Color NominalGreen => GUIStyle.Green;
        public static Color AmberAlert => GUIStyle.Orange;
        public static Color CriticalRed => GUIStyle.Red;
        public static Color CyanTelemetry => GUIStyle.Blue;

        private static float UiBoost => Math.Clamp(GUI.Scale, 0.85f, 1.5f) * CompactOverlayFrame.EffectiveDisplayBoost;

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
            GUIComponentStyle? parent = GetStyle(parentStyleName);
            if (parent?.ChildStyles == null)
            {
                return null;
            }

            parent.ChildStyles.TryGetValue(childStyleName.ToIdentifier(), out GUIComponentStyle? child);
            return child;
        }

        /// <summary>
        /// Obtém o primeiro Sprite válido de um estilo do style.xml para o estado solicitado (com fallback para None).
        /// </summary>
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

        /// <summary>
        /// Desenha um estilo do style.xml respeitando 9-slice, tiling e estados (None, Hover, Pressed, Selected, HoverSelected).
        /// </summary>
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

        /// <summary>
        /// Desenha o Sprite de um estilo do style.xml ajustado proporcionalmente dentro de destRect (ideal para ícones, botões redondos, chaves e LEDs).
        /// </summary>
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

        public static ItemPrefab? ResolveItemPrefab(string? itemIdentifier)
        {
            if (string.IsNullOrWhiteSpace(itemIdentifier))
            {
                return null;
            }

            if (ItemPrefabCache.TryGetValue(itemIdentifier, out ItemPrefab? cached))
            {
                return cached;
            }

            Identifier id = itemIdentifier.ToIdentifier();
            ItemPrefab? found = ItemPrefab.Prefabs.Find(m => m.Identifier == id)
                                ?? ItemPrefab.Find(null, id);

            if (found != null || ItemPrefab.Prefabs.Find(_ => true) != null)
            {
                ItemPrefabCache[itemIdentifier] = found;
            }

            return found;
        }

        public static bool DrawNativeItemIcon(
            SpriteBatch sb,
            string itemIdentifier,
            Vector2 center,
            float maxSize,
            Color? tint = null,
            float rotation = 0f,
            bool preferInventoryIcon = true)
        {
            return DrawNativeItemIcon(sb, ResolveItemPrefab(itemIdentifier), center, maxSize, tint, rotation, SpriteEffects.None, preferInventoryIcon);
        }

        public static bool DrawNativeItemIcon(
            SpriteBatch sb,
            string itemIdentifier,
            Vector2 center,
            float maxSize,
            float rotation,
            Color? tint = null,
            bool preferInventoryIcon = true)
        {
            return DrawNativeItemIcon(sb, ResolveItemPrefab(itemIdentifier), center, maxSize, tint, rotation, SpriteEffects.None, preferInventoryIcon);
        }

        public static bool DrawNativeItemIcon(
            SpriteBatch sb,
            string itemIdentifier,
            Vector2 center,
            float maxSize,
            Color? tint,
            float rotation,
            SpriteEffects spriteEffects,
            bool preferInventoryIcon = true)
        {
            return DrawNativeItemIcon(sb, ResolveItemPrefab(itemIdentifier), center, maxSize, tint, rotation, spriteEffects, preferInventoryIcon);
        }

        public static bool DrawNativeItemIcon(
            SpriteBatch sb,
            string itemIdentifier,
            Rectangle destRect,
            Color? tint = null,
            float rotation = 0f,
            bool preferInventoryIcon = true)
        {
            return DrawNativeItemIcon(sb, ResolveItemPrefab(itemIdentifier), destRect, tint, rotation, preferInventoryIcon);
        }

        public static bool DrawNativeItemIcon(
            SpriteBatch sb,
            Identifier itemIdentifier,
            Vector2 center,
            float maxSize,
            Color? tint = null,
            float rotation = 0f,
            bool preferInventoryIcon = true)
        {
            return DrawNativeItemIcon(sb, itemIdentifier.IsEmpty ? null : ResolveItemPrefab(itemIdentifier.Value), center, maxSize, tint, rotation, SpriteEffects.None, preferInventoryIcon);
        }

        public static bool DrawNativeItemIcon(
            SpriteBatch sb,
            Identifier itemIdentifier,
            Vector2 center,
            float maxSize,
            float rotation,
            Color? tint = null,
            bool preferInventoryIcon = true)
        {
            return DrawNativeItemIcon(sb, itemIdentifier.IsEmpty ? null : ResolveItemPrefab(itemIdentifier.Value), center, maxSize, tint, rotation, SpriteEffects.None, preferInventoryIcon);
        }

        public static bool DrawNativeItemIcon(
            SpriteBatch sb,
            Identifier itemIdentifier,
            Rectangle destRect,
            Color? tint = null,
            float rotation = 0f,
            bool preferInventoryIcon = true)
        {
            return DrawNativeItemIcon(sb, itemIdentifier.IsEmpty ? null : ResolveItemPrefab(itemIdentifier.Value), destRect, tint, rotation, preferInventoryIcon);
        }

        public static bool DrawNativeItemIcon(
            SpriteBatch sb,
            ItemPrefab? prefab,
            Vector2 center,
            float maxSize,
            Color? tint = null,
            float rotation = 0f,
            bool preferInventoryIcon = true)
        {
            return DrawNativeItemIcon(sb, prefab, center, maxSize, tint, rotation, SpriteEffects.None, preferInventoryIcon);
        }

        public static bool DrawNativeItemIcon(
            SpriteBatch sb,
            ItemPrefab? prefab,
            Vector2 center,
            float maxSize,
            Color? tint,
            float rotation,
            SpriteEffects spriteEffects,
            bool preferInventoryIcon = true)
        {
            if (prefab == null || maxSize <= 0.5f)
            {
                return false;
            }

            Sprite? sprite = preferInventoryIcon
                ? (prefab.InventoryIcon ?? prefab.Sprite)
                : (prefab.Sprite ?? prefab.InventoryIcon);

            if (sprite == null)
            {
                return false;
            }

            Color baseColor = (preferInventoryIcon && prefab.InventoryIcon != null)
                ? prefab.InventoryIconColor
                : prefab.SpriteColor;

            Color finalTint = tint.HasValue
                ? MultiplyColors(baseColor, tint.Value)
                : baseColor;

            float srcW = Math.Max(1f, sprite.size.X);
            float srcH = Math.Max(1f, sprite.size.Y);
            float fitScale = Math.Min(maxSize / srcW, maxSize / srcH);

            sprite.Draw(sb, center, finalTint, sprite.Origin, rotate: rotation, scale: fitScale, spriteEffect: spriteEffects);
            return true;
        }

        public static bool DrawNativeItemIcon(
            SpriteBatch sb,
            ItemPrefab? prefab,
            Rectangle destRect,
            Color? tint = null,
            float rotation = 0f,
            bool preferInventoryIcon = true)
        {
            if (prefab == null || destRect.Width <= 0 || destRect.Height <= 0)
            {
                return false;
            }

            Sprite? sprite = preferInventoryIcon
                ? (prefab.InventoryIcon ?? prefab.Sprite)
                : (prefab.Sprite ?? prefab.InventoryIcon);

            if (sprite == null)
            {
                return false;
            }

            Color baseColor = (preferInventoryIcon && prefab.InventoryIcon != null)
                ? prefab.InventoryIconColor
                : prefab.SpriteColor;

            Color finalTint = tint.HasValue
                ? MultiplyColors(baseColor, tint.Value)
                : baseColor;

            float srcW = Math.Max(1f, sprite.size.X);
            float srcH = Math.Max(1f, sprite.size.Y);
            float fitScale = Math.Min(destRect.Width / srcW, destRect.Height / srcH);

            sprite.Draw(sb, destRect.Center.ToVector2(), finalTint, sprite.Origin, rotate: rotation, scale: fitScale);
            return true;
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

        /// <summary>
        /// Desenha LED indicador usando diretamente IndicatorLightGreen / IndicatorLightRed / IndicatorLightYellow do style.xml.
        /// </summary>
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

            Rectangle[] corners =
            {
                new Rectangle(boxRect.Left + inset, boxRect.Top + inset, size, size),
                new Rectangle(boxRect.Right - inset - size, boxRect.Top + inset, size, size),
                new Rectangle(boxRect.Left + inset, boxRect.Bottom - inset - size, size, size),
                new Rectangle(boxRect.Right - inset - size, boxRect.Bottom - inset - size, size, size)
            };

            Sprite? screwSprite = GetStyleSprite("ConnectionPanelScrew");
            if (screwSprite != null)
            {
                for (int i = 0; i < corners.Length; i++)
                {
                    DrawNativeSprite(sb, screwSprite, corners[i], new Color(190, 200, 205, 220));
                }
                return;
            }

            for (int i = 0; i < corners.Length; i++)
            {
                GUI.DrawRectangle(sb, corners[i], BorderSteel, isFilled: true);
            }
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
            bool pressed = hovered && PlayerInput.PrimaryMouseButtonDown();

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
                GUI.DrawLine(sb, center + dir * (radius * 0.72f), center + dir * (radius * 0.92f), BorderHighlight, width: 1);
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

            if (!DrawComponentStyle(sb, "DeviceProgressBar", rect, GUIComponent.ComponentState.None, RecessBg) &&
                !DrawComponentStyle(sb, "GUIProgressBar", rect, GUIComponent.ComponentState.None, RecessBg))
            {
                DrawPanelBox(sb, rect, RecessBg, BorderSteel, 1);
            }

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

            GUIComponentStyle? sliderStyle = GetChildStyle("DeviceProgressBar", "Slider") ?? GetStyle("GUIProgressBar");
            if (vertical)
            {
                int fillH = (int)((rect.Height - 4) * normalizedValue);
                var fillRect = new Rectangle(rect.X + 2, rect.Bottom - 2 - fillH, rect.Width - 4, Math.Max(0, fillH));
                if (fillRect.Height > 0 && (sliderStyle == null || !TryDrawStyleSprite(sb, sliderStyle, GUIComponent.ComponentState.None, fillRect, barColor)))
                {
                    GUI.DrawRectangle(sb, fillRect, barColor, isFilled: true);
                }
            }
            else
            {
                int fillW = (int)((rect.Width - 4) * normalizedValue);
                var fillRect = new Rectangle(rect.X + 2, rect.Y + 2, Math.Max(0, fillW), rect.Height - 4);
                if (fillRect.Width > 0 && (sliderStyle == null || !TryDrawStyleSprite(sb, sliderStyle, GUIComponent.ComponentState.None, fillRect, barColor)))
                {
                    GUI.DrawRectangle(sb, fillRect, barColor, isFilled: true);
                }
            }
        }

        public static void DrawFilledCircle(SpriteBatch sb, Vector2 center, float radius, Color color)
        {
            if (radius <= 0.2f) return;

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
            if (radius <= 1f) return;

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
            if (totalLen <= 0.5f) return;

            Vector2 dir = delta / totalLen;
            float step = Math.Max(2f, dashLength + gapLength);
            for (float d = 0f; d < totalLen; d += step)
            {
                float segEnd = Math.Min(totalLen, d + dashLength);
                GUI.DrawLine(sb, start + dir * d, start + dir * segEnd, color, width: width);
            }
        }

        public static void DrawArrow(SpriteBatch sb, Vector2 start, Vector2 end, Color color, float headSize = 6f, int width = 2)
        {
            Vector2 delta = end - start;
            float len = delta.Length();
            if (len <= 0.5f) return;

            GUI.DrawLine(sb, start, end, color, width: width);

            Vector2 dir = delta / len;
            Vector2 perp = new Vector2(-dir.Y, dir.X);
            Vector2 basePt = end - dir * headSize;

            GUI.DrawLine(sb, end, basePt + perp * (headSize * 0.55f), color, width: width);
            GUI.DrawLine(sb, end, basePt - perp * (headSize * 0.55f), color, width: width);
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

        public static void DrawBoltHead(SpriteBatch sb, Vector2 center, float radius, float angleRadians, Color metalColor, Color slotColor)
        {
            Sprite? screwSprite = GetStyleSprite("ConnectionPanelScrew");
            if (screwSprite != null)
            {
                float scale = (radius * 2f) / Math.Max(1f, screwSprite.size.X);
                screwSprite.Draw(sb, center, metalColor, screwSprite.Origin, rotate: angleRadians, scale: scale);
                return;
            }

            DrawFilledCircle(sb, center, radius, metalColor);
            DrawCircleOutline(sb, center, radius, BorderSteel, segments: 14, width: 1);

            Vector2 dir = new Vector2(MathF.Cos(angleRadians), MathF.Sin(angleRadians)) * (radius * 0.68f);
            GUI.DrawLine(sb, center - dir, center + dir, slotColor, width: Math.Max(1, (int)MathF.Round(radius * 0.28f)));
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

        // --- Tipografia unificada vinculada ao style.xml ---

        public static GUIFont? SelectCrispFont(float desiredPixelHeight, out float drawScale)
        {
            GUIFont?[] candidates =
            {
                GUIStyle.SmallFont,
                GUIStyle.Font,
                GUIStyle.SubHeadingFont,
                GUIStyle.LargeFont
            };

            GUIFont? chosen = null;
            float chosenHeight = 0f;

            for (int i = 0; i < candidates.Length; i++)
            {
                GUIFont? candidate = candidates[i];
                if (candidate == null) continue;

                float nativeHeight = candidate.MeasureString("Ag").Y;
                if (nativeHeight <= 1f) continue;

                if (chosen == null)
                {
                    chosen = candidate;
                    chosenHeight = nativeHeight;
                }

                if (nativeHeight >= desiredPixelHeight * 0.96f)
                {
                    chosen = candidate;
                    chosenHeight = nativeHeight;
                    break;
                }

                if (nativeHeight > chosenHeight)
                {
                    chosen = candidate;
                    chosenHeight = nativeHeight;
                }
            }

            if (chosen == null || chosenHeight <= 1f)
            {
                drawScale = 1f;
                return GUIStyle.Font ?? GUIStyle.SmallFont;
            }

            drawScale = Math.Clamp(desiredPixelHeight / chosenHeight, 0.45f, 1.05f);
            return chosen;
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

        public static void DrawShadowedText(SpriteBatch sb, string text, Vector2 center, Color color, float scale = 0.72f)
        {
            GUIFont? font = GUIStyle.SmallFont ?? GUIStyle.Font;
            if (font == null || string.IsNullOrEmpty(text)) return;

            Vector2 size = font.MeasureString(text) * scale;
            Vector2 pos = new Vector2(MathF.Round(center.X - size.X * 0.5f), MathF.Round(center.Y - size.Y * 0.5f));
            font.DrawString(sb, text, pos + new Vector2(1f, 1f), GUIStyle.TextColorDark, 0f, Vector2.Zero, scale, SpriteEffects.None, 0f);
            font.DrawString(sb, text, pos, color, 0f, Vector2.Zero, scale, SpriteEffects.None, 0f);
        }

        private static Color MultiplyColors(Color a, Color b)
        {
            return new Color(
                (byte)((a.R * b.R) / 255),
                (byte)((a.G * b.G) / 255),
                (byte)((a.B * b.B) / 255),
                (byte)((a.A * b.A) / 255));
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

            foreach (UISprite uiSprite in spriteList)
            {
                uiSprite.Draw(sb, rect, color);
            }
            return true;
        }
    }
}
#endif