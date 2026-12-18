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

        // Tom vermelho/coral-avermelhado da agulha na segunda imagem de referência
        public static readonly Color ReferenceNeedleRed = new Color(226, 76, 56, 255);
        public static readonly Color ReferenceNeedleHighlight = new Color(252, 148, 124, 255);

        private static readonly Dictionary<string, ItemPrefab?> ItemPrefabCache =
            new Dictionary<string, ItemPrefab?>(StringComparer.OrdinalIgnoreCase);

        private static readonly Dictionary<string, GUIComponentStyle?> StyleCache =
            new Dictionary<string, GUIComponentStyle?>(StringComparer.OrdinalIgnoreCase);

        private static Texture2D? _dialPixelTex;
        private static Texture2D? _dialCircleTex;
        private static Texture2D? _dialRustFaceTex;
        private static int _dialRustSeed = int.MinValue;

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

        // Assinatura original preservada para não exigir alterações nos minigames existentes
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
                isFocused,
                styleOverride ?? AnalogDialStyle.Default,
                jitterOffset ?? Vector2.Zero);
        }

        private static void EnsureDialTextures(int weatherSeed)
        {
            GraphicsDevice? gd = GameMain.Instance?.GraphicsDevice;
            if (gd == null) return;

            if (_dialPixelTex == null || _dialPixelTex.IsDisposed)
            {
                _dialPixelTex = new Texture2D(gd, 1, 1);
                _dialPixelTex.SetData(new[] { Color.White });
            }

            if (_dialCircleTex == null || _dialCircleTex.IsDisposed)
            {
                const int size = 64;
                _dialCircleTex = new Texture2D(gd, size, size);
                Color[] data = new Color[size * size];
                float c = (size - 1) * 0.5f;
                float maxR = size * 0.5f - 1f;

                for (int y = 0; y < size; y++)
                {
                    for (int x = 0; x < size; x++)
                    {
                        float d = Vector2.Distance(new Vector2(x, y), new Vector2(c, c));
                        float a = Math.Clamp(maxR - d + 0.5f, 0f, 1f);
                        data[y * size + x] = new Color((byte)255, (byte)255, (byte)255, (byte)(a * 255f));
                    }
                }
                _dialCircleTex.SetData(data);
            }

            if (_dialRustFaceTex == null || _dialRustFaceTex.IsDisposed || _dialRustSeed != weatherSeed)
            {
                _dialRustFaceTex?.Dispose();
                _dialRustSeed = weatherSeed;

                const int size = 128;
                _dialRustFaceTex = new Texture2D(gd, size, size);
                Color[] data = new Color[size * size];
                var rng = new Random(weatherSeed);

                // Base metálica azulada/ardósia do mostrador da referência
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

                        // Vinheta de borda e sombra interna do bisel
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

                // Riscos finos de uso naval no mostrador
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

                _dialRustFaceTex.SetData(data);
            }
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
            bool isHovered,
            AnalogDialStyle style,
            Vector2 jitterOffset)
        {
            EnsureDialTextures(style.WeatherSeed);
            if (_dialPixelTex == null || _dialCircleTex == null || radius < 6f) return;

            float tVal = MathHelper.Clamp(normalizedValue, 0f, 1f);
            Vector2 c = center + jitterOffset;

            // 1. Sombra projetada e bisel metálico oxidado (referência Barotrauma)
            DrawDialCircle(sb, c + new Vector2(0f, Math.Max(2f, radius * 0.10f)), radius * 1.18f, new Color(0, 0, 0, 145));

            Color bezelOuter = isFocused
                ? Color.Lerp(BorderSteel, CyanTelemetry, 0.35f)
                : new Color(84, 76, 68, 255);
            DrawDialCircle(sb, c, radius * 1.17f, bezelOuter);

            if (style.ShowKnurl)
            {
                DrawDialKnurl(sb, c, radius * 1.07f, radius * 1.18f, 32, new Color(16, 18, 20, 210));
            }

            if (style.ShowRustWeathering && _dialRustFaceTex != null)
            {
                var bezelRect = new Rectangle(
                    (int)MathF.Round(c.X - radius * 1.12f),
                    (int)MathF.Round(c.Y - radius * 1.12f),
                    (int)MathF.Round(radius * 2.24f),
                    (int)MathF.Round(radius * 2.24f));
                sb.Draw(_dialRustFaceTex, bezelRect, new Color(165, 148, 134, 155));
            }

            DrawDialCircle(sb, c, radius * 1.02f, new Color(24, 28, 32, 255));

            // 2. Mostrador interno com desgaste metálico e borda chanfrada
            float faceR = radius * 0.92f;
            if (style.ShowRustWeathering && _dialRustFaceTex != null)
            {
                var faceRect = new Rectangle(
                    (int)MathF.Round(c.X - faceR),
                    (int)MathF.Round(c.Y - faceR),
                    (int)MathF.Round(faceR * 2f),
                    (int)MathF.Round(faceR * 2f));
                sb.Draw(_dialRustFaceTex, faceRect, Color.White);
            }
            else
            {
                DrawDialCircle(sb, c, faceR, RecessBg);
            }

            DrawCircleOutline(sb, c, faceR, new Color(12, 15, 18, 220), segments: 36, width: 2);

            // 3. Zonas de arco (âmbar/vermelho) e escala graduada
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

            // 4. Ponteiro cônico vermelho (com olhal na base e sombra)
            float needleAngle = (style.StartAngleRad + tVal * style.SweepAngleRad) - MathHelper.PiOver2;
            Color needleFill = style.UseReferenceRedNeedle ? ReferenceNeedleRed : needleColor;

            DrawTaperedNeedle(sb, c + new Vector2(1.8f, 2.4f), needleAngle, faceR, new Color(0, 0, 0, 140), new Color(0, 0, 0, 140));
            DrawTaperedNeedle(sb, c, needleAngle, faceR, needleFill, ReferenceNeedleHighlight);

            // 5. Pivô central / parafuso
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

            // 6. Reflexo de vidro + risco sutil (estilo vidro trincado do Barotrauma)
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

            // 7. Rótulos mantendo o espaçamento e UiBoost originais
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
            if (_dialPixelTex == null) return;

            Vector2 dir = new Vector2(MathF.Cos(angleRad), MathF.Sin(angleRad));
            Vector2 perp = new Vector2(-dir.Y, dir.X);

            // Haste cônica (mais larga perto do pivô, afilada na ponta)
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

            // Base circular / olhal da agulha como na referência
            Vector2 hubPos = center - dir * (faceR * 0.08f);
            float hubR = Math.Max(3.6f, faceR * 0.15f);
            DrawDialCircle(sb, hubPos, hubR, bodyColor);
            DrawDialCircle(sb, hubPos, hubR * 0.48f, eyeColor);
            _ = perp;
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
            if (_dialPixelTex == null) return;
            Vector2 dir = new Vector2(MathF.Cos(angleRad), MathF.Sin(angleRad));
            Vector2 start = origin + dir * rStart;
            float len = Math.Max(0.5f, rEnd - rStart);

            sb.Draw(_dialPixelTex, start, null, color, angleRad, new Vector2(0f, 0.5f), new Vector2(len, thickness), SpriteEffects.None, 0f);
        }

        private static void DrawDialCircle(SpriteBatch sb, Vector2 center, float radius, Color color)
        {
            if (_dialCircleTex == null || radius <= 0.1f) return;
            float scale = (radius * 2f) / _dialCircleTex.Width;
            sb.Draw(_dialCircleTex, center, null, color, 0f, new Vector2(_dialCircleTex.Width * 0.5f, _dialCircleTex.Height * 0.5f), scale, SpriteEffects.None, 0f);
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