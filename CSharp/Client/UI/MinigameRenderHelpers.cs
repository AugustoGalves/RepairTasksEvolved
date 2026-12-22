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

        public static readonly Color ReferenceNeedleRed = AnalogDialRenderer.ReferenceNeedleRed;
        public static readonly Color ReferenceNeedleHighlight = AnalogDialRenderer.ReferenceNeedleHighlight;

        private static readonly Dictionary<string, GUIComponentStyle?> StyleCache =
            new Dictionary<string, GUIComponentStyle?>(StringComparer.OrdinalIgnoreCase);

        private static readonly Dictionary<(string Parent, string Child), GUIComponentStyle?> ChildStyleCache =
            new Dictionary<(string Parent, string Child), GUIComponentStyle?>();

        // Paleta oficial vinculada ao VanillaUiTheme (corrigindo o tint branco de GUIFrame/InnerFrame).
        public static Color ChassisHeader => VanillaUiTheme.ChassisSurface;
        public static Color RecessBg => VanillaUiTheme.RecessSurface;
        public static Color BorderSteel => VanillaUiTheme.BorderSteel;
        public static Color BorderHighlight => VanillaUiTheme.BorderHighlight;

        public static Color TextPrimary => VanillaUiTheme.TextBright;
        public static Color TextMuted => VanillaUiTheme.TextDim;
        public static Color HeadingVanilla => VanillaUiTheme.TextNormal;
        public static Color ButtonDarkText => VanillaUiTheme.ButtonDarkText;

        public static Color NominalGreen => VanillaUiTheme.NominalGreen;
        public static Color AmberAlert => VanillaUiTheme.AmberAlert;
        public static Color CriticalRed => VanillaUiTheme.CriticalRed;
        public static Color CyanTelemetry => VanillaUiTheme.CyanTelemetry;

        private static float UiBoost => Math.Clamp(GUI.Scale, 0.85f, 1.5f) * CompactOverlayFrame.EffectiveDisplayBoost;

        public static void DisposeCachedTextures()
        {
            AnalogDialRenderer.DisposeCachedTextures();
            StyleCache.Clear();
            ChildStyleCache.Clear();
        }

        public static GUIComponentStyle? GetStyle(string styleName)
        {
            if (string.IsNullOrWhiteSpace(styleName)) return null;
            if (StyleCache.TryGetValue(styleName, out GUIComponentStyle? cached)) return cached;

            GUIComponentStyle? resolved = GUIStyle.GetComponentStyle(styleName);
            if (resolved != null) StyleCache[styleName] = resolved;
            return resolved;
        }

        public static GUIComponentStyle? GetChildStyle(string parentStyleName, string childStyleName)
        {
            if (string.IsNullOrWhiteSpace(parentStyleName) || string.IsNullOrWhiteSpace(childStyleName)) return null;

            var key = (parentStyleName, childStyleName);
            if (ChildStyleCache.TryGetValue(key, out GUIComponentStyle? cached)) return cached;

            GUIComponentStyle? parent = GetStyle(parentStyleName);
            if (parent?.ChildStyles == null) return null;

            parent.ChildStyles.TryGetValue(childStyleName.ToIdentifier(), out GUIComponentStyle? child);
            if (child != null) ChildStyleCache[key] = child;
            return child;
        }

        public static Sprite? GetStyleSprite(
            string styleName,
            GUIComponent.ComponentState state = GUIComponent.ComponentState.None)
        {
            GUIComponentStyle? style = GetStyle(styleName);
            if (style?.Sprites == null) return null;

            if (!style.Sprites.TryGetValue(state, out var list) || list == null || list.Count == 0)
            {
                if (!style.Sprites.TryGetValue(GUIComponent.ComponentState.None, out list) || list == null || list.Count == 0)
                {
                    foreach (var anyList in style.Sprites.Values)
                    {
                        if (anyList != null && anyList.Count > 0) { list = anyList; break; }
                    }
                }
            }

            if (list == null) return null;
            for (int i = 0; i < list.Count; i++)
            {
                if (list[i]?.Sprite != null) return list[i].Sprite;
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
            if (style == null) return false;
            return TryDrawStyleSprite(sb, style, state, rect, colorOverride ?? GetStateColor(style, state));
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
            if (sprite == null || destRect.Width <= 0 || destRect.Height <= 0) return false;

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
            if (sprite == null || maxSize <= 0.5f) return false;

            float fitScale = Math.Min(maxSize / Math.Max(1f, sprite.size.X), maxSize / Math.Max(1f, sprite.size.Y));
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
            if (sprite == null || destRect.Width <= 0 || destRect.Height <= 0) return false;

            float fitScale = Math.Min(destRect.Width / Math.Max(1f, sprite.size.X), destRect.Height / Math.Max(1f, sprite.size.Y));
            sprite.Draw(sb, destRect.Center.ToVector2(), tint ?? Color.White, sprite.Origin, rotate: rotation, scale: fitScale, spriteEffect: effects);
            return true;
        }

        /// <summary>
        /// Desenha uma caixa de painel respeitando o tamanho mínimo para 9-slice do InnerFrame,
        /// evitando bordas esmagadas em células pequenas e preserva superfícies escuras sem borrão.
        /// </summary>
        public static void DrawPanelBox(SpriteBatch sb, Rectangle rect, Color fill, Color border, int borderThickness = 1)
        {
            if (rect.Width <= 0 || rect.Height <= 0) return;

            bool canNineSlice = rect.Width >= VanillaUiTheme.MinNineSliceSize && rect.Height >= VanillaUiTheme.MinNineSliceSize;
            bool isDarkSurface = fill.R <= 45 && fill.G <= 55 && fill.B <= 60;

            if (canNineSlice && !isDarkSurface &&
                (DrawComponentStyle(sb, "InnerFrame", rect, GUIComponent.ComponentState.None, fill) ||
                 DrawComponentStyle(sb, "GUIFrame", rect, GUIComponent.ComponentState.None, fill)))
            {
                if (borderThickness > 1) GUI.DrawRectangle(sb, rect, border, isFilled: false);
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
        /// Desenha um divisor fino usando HorizontalLine / VerticalLine do style.xml.
        /// </summary>
        public static void DrawVanillaDivider(SpriteBatch sb, Rectangle rect, bool vertical = false, Color? tint = null)
        {
            if (rect.Width <= 0 || rect.Height <= 0) return;
            string styleName = vertical ? "VerticalLine" : "HorizontalLine";
            Color col = tint ?? VanillaUiTheme.DividerColor;

            Sprite? sprite = GetStyleSprite(styleName);
            if (sprite?.Texture != null && !sprite.Texture.IsDisposed && sprite.SourceRect.Width > 0 && sprite.SourceRect.Height > 0)
            {
                Rectangle drawRect = vertical
                    ? new Rectangle(rect.X, rect.Y, Math.Max(2, rect.Width), rect.Height)
                    : new Rectangle(rect.X, rect.Y, rect.Width, Math.Max(2, rect.Height));
                sb.Draw(sprite.Texture, drawRect, sprite.SourceRect, col);
                return;
            }

            GUI.DrawRectangle(sb, rect, col, isFilled: true);
        }

        public static void DrawStatusLed(SpriteBatch sb, Vector2 center, float radius, Color color, bool lit)
        {
            int d = Math.Max(8, (int)MathF.Round(radius * 2.6f));
            var box = new Rectangle((int)MathF.Round(center.X - d * 0.5f), (int)MathF.Round(center.Y - d * 0.5f), d, d);

            string styleName = color == CriticalRed
                ? "IndicatorLightRed"
                : (color == AmberAlert ? "IndicatorLightYellow" : "IndicatorLightGreen");

            GUIComponent.ComponentState state = lit ? GUIComponent.ComponentState.Selected : GUIComponent.ComponentState.None;
            if (DrawStyleSpriteFit(sb, styleName, box, state, Color.White)) return;

            DrawPanelBox(sb, box, new Color(16, 20, 24, 255), lit ? color : BorderSteel, 1);
            var inner = new Rectangle(box.X + 1, box.Y + 1, Math.Max(2, box.Width - 2), Math.Max(2, box.Height - 2));
            GUI.DrawRectangle(sb, inner, lit ? color : new Color(36, 42, 48, 255), isFilled: true);
        }

        /// <summary>
        /// Desenha uma linha de indicador no estilo do cabeçalho do Reator vanilla:
        /// lâmpada indicadora circular + rótulo creme em caixa alta.
        /// </summary>
        public static void DrawIndicatorRow(
            SpriteBatch sb,
            Rectangle rect,
            string label,
            string lightStyleName,
            bool lit,
            float scale,
            Color? labelColor = null)
        {
            if (rect.Width <= 0 || rect.Height <= 0) return;

            int lightSz = Math.Min(rect.Height, VanillaUiTheme.IndicatorSize(scale));
            var lightRect = new Rectangle(rect.X, rect.Y + (rect.Height - lightSz) / 2, lightSz, lightSz);
            GUIComponent.ComponentState state = lit ? GUIComponent.ComponentState.Selected : GUIComponent.ComponentState.None;
            if (!DrawStyleSpriteFit(sb, lightStyleName, lightRect, state, Color.White))
            {
                DrawStatusLed(sb, lightRect.Center.ToVector2(), lightSz * 0.36f, lit ? NominalGreen : BorderSteel, lit);
            }

            if (!string.IsNullOrEmpty(label))
            {
                int gap = Math.Max(4, (int)MathF.Round(5f * scale));
                float textX = lightRect.Right + gap;
                float maxW = Math.Max(12f, rect.Right - textX);
                Color col = labelColor ?? VanillaUiTheme.TextNormal;
                Vector2 sz = VanillaUiTheme.MeasureText(label, UiFontRole.Caption, scale, maxW);
                VanillaUiTheme.DrawLeftText(sb, label, new Vector2(textX, rect.Center.Y - sz.Y * 0.5f), col, UiFontRole.Caption, scale, maxW);
            }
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
                var tint = new Color(190, 200, 205, 220);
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

        /// <summary>
        /// Desenha um botão retangular vanilla padronizado (GUIButton / GUIButtonSmall) com auto-fit de fonte nítida.
        /// </summary>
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

            // Para botões muito baixos sem estilo explícito diferente, usa GUIButtonSmall para evitar 9-slice esmagado.
            string effectiveStyleName = styleName;
            if (string.Equals(styleName, "GUIButton", StringComparison.OrdinalIgnoreCase) && rect.Height < 22)
            {
                effectiveStyleName = "GUIButtonSmall";
            }

            GUIComponentStyle? buttonStyle = GetStyle(effectiveStyleName) ?? GetStyle("GUIButton");
            float maxTextW = Math.Max(12f, rect.Width - Math.Max(8f, 12f * UiBoost));

            if (buttonStyle != null)
            {
                Color stateColor = !enabled ? buttonStyle.DisabledColor : GetStateColor(buttonStyle, state);
                if (!TryDrawStyleSprite(sb, buttonStyle, state, rect, stateColor))
                {
                    DrawPanelBox(sb, rect, stateColor, BorderSteel, 2);
                }

                if (hovered)
                {
                    GUI.DrawRectangle(sb, rect, accentColor * 0.72f, isFilled: false);
                }

                bool isSmallStyle = string.Equals(effectiveStyleName, "GUIButtonSmall", StringComparison.OrdinalIgnoreCase);
                GUIComponentStyle? textStyle = GetChildStyle(buttonStyle.Name ?? effectiveStyleName, "GUITextBlock");
                Color baseTextCol = textStyle?.TextColor ?? (isSmallStyle ? VanillaUiTheme.ButtonSmallText : ButtonDarkText);
                Color textCol = !enabled ? VanillaUiTheme.TextDim * 0.78f : baseTextCol;

                UiFontRole textRole = isSmallStyle ? UiFontRole.Caption : UiFontRole.Button;
                Vector2 labelCenter = rect.Center.ToVector2() + (pressed ? new Vector2(0f, 1f) : Vector2.Zero);
                VanillaUiTheme.DrawCenteredText(sb, label, labelCenter, textCol, textRole, UiBoost, maxTextW, shadow: !enabled || isSmallStyle);
                return hovered;
            }

            Color bg = !enabled
                ? new Color(82, 90, 88, 225)
                : (pressed ? new Color(140, 154, 148, 255) : (hovered ? new Color(188, 202, 196, 255) : new Color(156, 168, 162, 255)));
            Color border = !enabled ? BorderSteel : (hovered ? accentColor : new Color(84, 96, 92, 255));

            DrawPanelBox(sb, rect, bg, border, hovered ? 2 : 1);
            VanillaUiTheme.DrawCenteredText(sb, label, rect.Center.ToVector2(), ButtonDarkText, UiFontRole.Button, UiBoost, maxTextW, shadow: false);
            return hovered;
        }

        /// <summary>
        /// Reproduz o módulo clássico "ENERGIA" do Reator vanilla:
        /// moldura fina com topo interrompido pela luz indicadora + rótulo creme em caixa alta
        /// e botão circular vermelho PowerButton perfeitamente quadrado ao centro.
        /// Retorna true quando o mouse está sobre o módulo (ou botão) e habilitado.
        /// </summary>
        public static bool DrawPowerButtonModule(
            SpriteBatch sb,
            Rectangle moduleRect,
            string label,
            Vector2 mousePos,
            float scale,
            bool indicatorLit,
            out Rectangle buttonHitRect,
            string indicatorStyleName = "IndicatorLightGreen",
            bool enabled = true,
            bool isPressed = false,
            bool alignRight = false,
            bool autoFitWidth = true)
        {
            buttonHitRect = Rectangle.Empty;
            if (moduleRect.Width < 24 || moduleRect.Height < 28) return false;

            // Proporção estritamente 1:1 (quadrado fixo + LED fixo + botão circular fixo + fonte fixa em TODOS os minigames).
            int lightSize = VanillaUiTheme.PowerModuleLightSize(scale);
            int frameSize = Math.Min(VanillaUiTheme.PowerModuleFrameSize(scale), Math.Min(moduleRect.Width, Math.Max(24, moduleRect.Height - lightSize / 2)));
            int topLineY = moduleRect.Y + lightSize / 2;
            int boxX = alignRight
                ? Math.Max(moduleRect.X, moduleRect.Right - frameSize)
                : moduleRect.X + Math.Max(0, (moduleRect.Width - frameSize) / 2);

            var frameRect = new Rectangle(boxX, topLineY, frameSize, frameSize);

            int gap = Math.Max(3, (int)MathF.Round(3f * scale));
            int cornerStub = Math.Max(3, (int)MathF.Round(3f * scale));
            int headerClearance = 2;
            string upperLabel = string.IsNullOrEmpty(label) ? string.Empty : label.ToUpperInvariant();

            // Fonte SmallFont nítida em escala fixa uniforme (todos os rótulos de 1 palavra ficam do EXATO mesmo tamanho).
            GUIFont? labelFont = GUIStyle.SmallFont ?? GUIStyle.Font;
            float boost = Math.Clamp(scale / Math.Max(0.75f, GUI.Scale), 0.70f, 1.55f);
            float baseLabelScale = Math.Clamp(0.68f * boost, 0.58f, 0.92f);
            float maxLabelW = Math.Max(16f, frameRect.Width - lightSize - gap - (cornerStub + headerClearance) * 2);
            float drawLabelScale = baseLabelScale;
            Vector2 labelSz = Vector2.Zero;
            if (labelFont != null && !string.IsNullOrEmpty(upperLabel))
            {
                Vector2 rawSz = labelFont.MeasureString(upperLabel) * baseLabelScale;
                if (rawSz.X > maxLabelW && rawSz.X > 1f)
                {
                    drawLabelScale = Math.Clamp(baseLabelScale * (maxLabelW / rawSz.X), baseLabelScale * 0.58f, baseLabelScale);
                }
                labelSz = labelFont.MeasureString(upperLabel) * drawLabelScale;
            }

            int headerTotalW = lightSize + (labelSz.X > 0f ? gap + (int)MathF.Ceiling(labelSz.X) : 0);
            int headerStartX = Math.Max(frameRect.X + cornerStub + headerClearance, frameRect.Center.X - headerTotalW / 2);
            int headerEndX = Math.Min(frameRect.Right - cornerStub - headerClearance, headerStartX + headerTotalW);

            // Moldura 1px nítida e limpa (quadrado 1:1 fiel ao ENERGIA vanilla).
            Color lineCol = !enabled
                ? new Color(64, 76, 72, 80)
                : new Color(96, 112, 106, 155);
            GUI.DrawRectangle(sb, new Rectangle(frameRect.X, frameRect.Y, 1, frameRect.Height), lineCol, isFilled: true);
            GUI.DrawRectangle(sb, new Rectangle(frameRect.Right - 1, frameRect.Y, 1, frameRect.Height), lineCol, isFilled: true);
            GUI.DrawRectangle(sb, new Rectangle(frameRect.X, frameRect.Bottom - 1, frameRect.Width, 1), lineCol, isFilled: true);
            int leftTopW = Math.Max(0, headerStartX - headerClearance - frameRect.X);
            if (leftTopW > 0) GUI.DrawRectangle(sb, new Rectangle(frameRect.X, frameRect.Y, leftTopW, 1), lineCol, isFilled: true);
            int rightTopX = headerEndX + headerClearance;
            int rightTopW = Math.Max(0, frameRect.Right - rightTopX);
            if (rightTopW > 0) GUI.DrawRectangle(sb, new Rectangle(rightTopX, frameRect.Y, rightTopW, 1), lineCol, isFilled: true);

            // Indicador luminoso vanilla + rótulo creme nítido no topo da caixa.
            var lightRect = new Rectangle(headerStartX, topLineY - lightSize / 2, lightSize, lightSize);
            GUIComponent.ComponentState indState = indicatorLit ? GUIComponent.ComponentState.Selected : GUIComponent.ComponentState.None;
            if (!DrawStyleSpriteFit(sb, indicatorStyleName, lightRect, indState, Color.White))
            {
                DrawStatusLed(sb, lightRect.Center.ToVector2(), lightSize * 0.35f, indicatorLit ? NominalGreen : BorderSteel, indicatorLit);
            }

            if (labelFont != null && !string.IsNullOrEmpty(upperLabel))
            {
                Color labelCol = !enabled
                    ? VanillaUiTheme.TextDim
                    : (indicatorLit ? VanillaUiTheme.TextBright : VanillaUiTheme.TextNormal);
                var labelPos = new Vector2(
                    MathF.Round(lightRect.Right + gap),
                    MathF.Round(topLineY - labelSz.Y * 0.5f));
                labelFont.DrawString(sb, upperLabel, labelPos + VanillaUiTheme.TextShadowOffset, Color.Black * 0.78f, 0f, Vector2.Zero, drawLabelScale, SpriteEffects.None, 0f);
                labelFont.DrawString(sb, upperLabel, labelPos, labelCol, 0f, Vector2.Zero, drawLabelScale, SpriteEffects.None, 0f);
            }

            // Botão circular PowerButton 1:1 rigorosamente centralizado dentro do quadrado.
            int innerTop = lightRect.Bottom + Math.Max(2, (int)MathF.Round(2f * scale));
            int innerBottom = frameRect.Bottom - Math.Max(2, (int)MathF.Round(3f * scale));
            int availH = Math.Max(24, innerBottom - innerTop);
            int availW = Math.Max(24, frameRect.Width - Math.Max(6, (int)MathF.Round(8f * scale)));
            int btnDiameter = Math.Min(Math.Min(availW, availH), VanillaUiTheme.PowerButtonDiameter(scale));

            bool hovered = enabled && frameRect.Contains(mousePos);
            bool pressed = enabled && (isPressed || (hovered && (GameMain.Instance == null || GameMain.Instance.IsActive) && PlayerInput.PrimaryMouseButtonDown()));

            int btnCenterY = (innerTop + innerBottom) / 2;
            buttonHitRect = new Rectangle(
                frameRect.Center.X - btnDiameter / 2,
                btnCenterY - btnDiameter / 2 + (pressed ? 1 : 0),
                btnDiameter,
                btnDiameter);

            GUIComponent.ComponentState btnState = !enabled
                ? GUIComponent.ComponentState.None
                : (pressed ? GUIComponent.ComponentState.Pressed : (hovered ? GUIComponent.ComponentState.Hover : GUIComponent.ComponentState.None));

            Color btnTint = !enabled
                ? new Color(125, 125, 125, 220)
                : (hovered ? Color.White : new Color(238, 238, 238, 255));

            if (!DrawStyleSpriteFit(sb, "PowerButton", buttonHitRect, btnState, btnTint))
            {
                Vector2 c = buttonHitRect.Center.ToVector2();
                float r = btnDiameter * 0.46f;
                DrawFilledCircle(sb, c, r, BorderSteel);
                DrawFilledCircle(sb, c, r * 0.80f, enabled ? CriticalRed : new Color(110, 52, 52, 255));
            }

            return hovered;
        }

        /// <summary>
        /// Variante horizontal padronizada do PowerButton circular + indicador luminoso inline opcional
        /// + rótulo creme (e subtítulo opcional) ao lado. Mantém o mesmo diâmetro em todos os minigames.
        /// </summary>
        public static bool DrawPowerButtonInline(
            SpriteBatch sb,
            Rectangle rowRect,
            string primaryLabel,
            string? secondaryLabel,
            Color? secondaryColor,
            Vector2 mousePos,
            float scale,
            bool enabled = true,
            bool alignRight = false,
            bool isPressed = false,
            bool showIndicator = false,
            bool indicatorLit = false,
            string indicatorStyleName = "IndicatorLightGreen")
        {
            if (rowRect.Width < 24 || rowRect.Height < 18) return false;

            int btnSize = Math.Min(Math.Max(22, rowRect.Height - 2), VanillaUiTheme.PowerButtonDiameter(scale));
            int gap = Math.Max(5, (int)MathF.Round(6f * scale));
            int indSize = showIndicator ? Math.Clamp((int)MathF.Round(15f * scale), 12, Math.Max(12, btnSize - 8)) : 0;
            int indGap = showIndicator ? Math.Max(4, (int)MathF.Round(5f * scale)) : 0;
            int indBlockW = showIndicator ? (indGap + indSize) : 0;

            string upperPrimary = string.IsNullOrEmpty(primaryLabel) ? string.Empty : primaryLabel.ToUpperInvariant();
            bool hasSecondary = !string.IsNullOrEmpty(secondaryLabel);

            float maxTextW = Math.Max(20f, rowRect.Width - btnSize - indBlockW - gap - 4f);
            Vector2 pSize = VanillaUiTheme.MeasureText(upperPrimary, UiFontRole.Section, scale, maxTextW);
            Vector2 sSize = hasSecondary ? VanillaUiTheme.MeasureText(secondaryLabel!, UiFontRole.Caption, scale, maxTextW) : Vector2.Zero;
            float textBlockW = Math.Max(pSize.X, sSize.X);

            int totalW = Math.Min(rowRect.Width, btnSize + indBlockW + (textBlockW > 0f ? gap + (int)MathF.Ceiling(textBlockW) : 0));
            int startX = alignRight
                ? Math.Max(rowRect.X, rowRect.Right - totalW)
                : rowRect.X + Math.Max(0, (rowRect.Width - totalW) / 2);

            var groupRect = new Rectangle(startX, rowRect.Y, totalW, rowRect.Height);
            bool hovered = enabled && groupRect.Contains(mousePos);
            bool pressed = enabled && (isPressed || (hovered && (GameMain.Instance == null || GameMain.Instance.IsActive) && PlayerInput.PrimaryMouseButtonDown()));

            var btnRect = new Rectangle(startX, rowRect.Y + (rowRect.Height - btnSize) / 2 + (pressed ? 1 : 0), btnSize, btnSize);

            GUIComponent.ComponentState btnState = !enabled
                ? GUIComponent.ComponentState.None
                : (pressed ? GUIComponent.ComponentState.Pressed : (hovered ? GUIComponent.ComponentState.Hover : GUIComponent.ComponentState.None));

            Color btnTint = !enabled ? new Color(125, 125, 125, 220) : Color.White;
            if (!DrawStyleSpriteFit(sb, "PowerButton", btnRect, btnState, btnTint))
            {
                Vector2 c = btnRect.Center.ToVector2();
                DrawFilledCircle(sb, c, btnSize * 0.46f, BorderSteel);
                DrawFilledCircle(sb, c, btnSize * 0.36f, enabled ? CriticalRed : new Color(110, 52, 52, 255));
            }

            float cursorX = btnRect.Right;
            if (showIndicator)
            {
                int indX = btnRect.Right + indGap;
                var indRect = new Rectangle(indX, rowRect.Center.Y - indSize / 2, indSize, indSize);
                GUIComponent.ComponentState indState = indicatorLit ? GUIComponent.ComponentState.Selected : GUIComponent.ComponentState.None;
                if (!DrawStyleSpriteFit(sb, indicatorStyleName, indRect, indState, Color.White))
                {
                    DrawStatusLed(sb, indRect.Center.ToVector2(), indSize * 0.35f, indicatorLit ? NominalGreen : BorderSteel, indicatorLit);
                }
                cursorX = indRect.Right;
            }

            float textX = cursorX + gap;
            Color primaryCol = !enabled
                ? VanillaUiTheme.TextDim
                : (hovered ? VanillaUiTheme.TextBright : VanillaUiTheme.TextNormal);
            if (hasSecondary)
            {
                float lineGap = Math.Max(1f, 2f * scale);
                float stackH = pSize.Y + lineGap + sSize.Y;
                float topY = rowRect.Center.Y - stackH * 0.5f;
                VanillaUiTheme.DrawLeftText(sb, upperPrimary, new Vector2(textX, topY), primaryCol, UiFontRole.Section, scale, maxTextW, shadow: true);
                VanillaUiTheme.DrawLeftText(sb, secondaryLabel!, new Vector2(textX, topY + pSize.Y + lineGap), secondaryColor ?? CyanTelemetry, UiFontRole.Caption, scale, maxTextW, shadow: true);
            }
            else if (!string.IsNullOrEmpty(upperPrimary))
            {
                VanillaUiTheme.DrawLeftText(sb, upperPrimary, new Vector2(textX, rowRect.Center.Y - pSize.Y * 0.5f), primaryCol, UiFontRole.Section, scale, maxTextW, shadow: true);
            }

            return hovered;
        }

        /// <summary>
        /// Desenha um botão de ícone vanilla preservando aspect ratio (ex.: GUIPlusButton, GUIMinusButton,
        /// GUIButtonToggleLeft, GUIButtonToggleRight).
        /// </summary>
        public static bool DrawIconButton(
            SpriteBatch sb,
            Rectangle rect,
            string styleName,
            Vector2 mousePos,
            bool enabled = true,
            string? fallbackSymbol = null,
            float scale = 1f,
            Color? tintOverride = null)
        {
            bool hovered = enabled && rect.Contains(mousePos);
            bool pressed = hovered && (GameMain.Instance == null || GameMain.Instance.IsActive) && PlayerInput.PrimaryMouseButtonDown();

            GUIComponent.ComponentState state = !enabled
                ? GUIComponent.ComponentState.None
                : (pressed ? GUIComponent.ComponentState.Pressed : (hovered ? GUIComponent.ComponentState.Hover : GUIComponent.ComponentState.None));

            GUIComponentStyle? style = GetStyle(styleName);
            Color tint = tintOverride ?? (style != null
                ? (!enabled ? style.DisabledColor : GetStateColor(style, state))
                : (!enabled ? new Color(125, 125, 125, 160) : (pressed ? new Color(150, 150, 150, 255) : (hovered ? Color.White : new Color(205, 205, 205, 255)))));

            if (DrawStyleSpriteFit(sb, styleName, rect, state, tint)) return hovered;

            DrawPanelBox(sb, rect, VanillaUiTheme.SlotSurface, hovered ? VanillaUiTheme.BorderHighlight : BorderSteel, 1);
            if (!string.IsNullOrEmpty(fallbackSymbol))
            {
                VanillaUiTheme.DrawCenteredText(sb, fallbackSymbol, rect.Center.ToVector2(), enabled ? VanillaUiTheme.TextNormal : VanillaUiTheme.TextDim, UiFontRole.Body, scale, shadow: false);
            }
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
            => AnalogDialRenderer.DrawRotaryDial(sb, center, radius, normalizedValue, topLabel, bottomReadout, needleColor, isFocused, styleOverride, jitterOffset);

        public static void DrawFilledCircle(SpriteBatch sb, Vector2 center, float radius, Color color)
        {
            if (!float.IsFinite(radius) || radius <= 0.2f) return;

            Texture2D? circleTex = SharedTextureCache.GetCircleTexture(premultiplied: false);
            if (SharedTextureCache.IsUsable(circleTex))
            {
                float scale = (radius * 2f) / circleTex!.Width;
                sb.Draw(circleTex, center, null, color, 0f, new Vector2(circleTex.Width * 0.5f, circleTex.Height * 0.5f), scale, SpriteEffects.None, 0f);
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
                GUI.DrawRectangle(sb, new Rectangle((int)MathF.Round(center.X - halfW), (int)MathF.Round(center.Y + dy), halfW * 2, 1), color, isFilled: true);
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
                GUI.DrawLine(sb, start + dir * d, start + dir * Math.Min(totalLen, d + dashLength), color, width: width);
            }
        }

        public static void DrawPipeSegment(SpriteBatch sb, Vector2 start, Vector2 end, float thickness, Color pipeColor, Color? highlightColor = null)
        {
            int outerW = Math.Max(3, (int)MathF.Round(thickness + 2f));
            int innerW = Math.Max(1, (int)MathF.Round(thickness));
            GUI.DrawLine(sb, start, end, BorderSteel, width: outerW);
            GUI.DrawLine(sb, start, end, pipeColor, width: innerW);
            if (highlightColor.HasValue && innerW >= 3) GUI.DrawLine(sb, start, end, highlightColor.Value, width: Math.Max(1, innerW / 3));
        }

        public static void DrawToggleSwitch(SpriteBatch sb, Rectangle rect, bool isOn, Color onColor, Color offColor, string? label = null)
        {
            GUIComponent.ComponentState state = isOn ? GUIComponent.ComponentState.Selected : GUIComponent.ComponentState.None;

            if (!DrawStyleSpriteFit(sb, "SwitchHorizontal", rect, state, Color.White))
            {
                DrawPanelBox(sb, rect, RecessBg, isOn ? onColor : BorderSteel, 1);
                int pad = 2;
                int knobW = Math.Max(6, rect.Width / 2 - pad);
                int knobH = Math.Max(6, rect.Height - pad * 2);
                int knobX = isOn ? (rect.Right - pad - knobW) : (rect.X + pad);
                GUI.DrawRectangle(sb, new Rectangle(knobX, rect.Y + pad, knobW, knobH), isOn ? onColor : offColor, isFilled: true);
            }

            if (!string.IsNullOrEmpty(label))
            {
                VanillaUiTheme.DrawCenteredText(sb, label, new Vector2(rect.Center.X, rect.Y - 8f * UiBoost), isOn ? onColor : VanillaUiTheme.TextNormal, UiFontRole.Caption, UiBoost);
            }
        }

        public static GUIFont? SelectCrispFont(float desiredPixelHeight, out float drawScale)
            => CompactOverlayFrame.SelectNativeFontForHeight(desiredPixelHeight, out drawScale);

        public static Vector2 MeasureSmallText(string text, float scale = 0.70f)
        {
            GUIFont? font = GUIStyle.SmallFont ?? GUIStyle.Font;
            if (font == null || string.IsNullOrEmpty(text)) return Vector2.Zero;
            return font.MeasureString(text) * scale;
        }

        public static void DrawCenteredText(SpriteBatch sb, string text, Vector2 center, Color color, float scale = 0.72f)
        {
            GUIFont? font = GUIStyle.SmallFont ?? GUIStyle.Font;
            if (font == null || string.IsNullOrEmpty(text)) return;
            Vector2 size = font.MeasureString(text) * scale;
            var pos = new Vector2(MathF.Round(center.X - size.X * 0.5f), MathF.Round(center.Y - size.Y * 0.5f));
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
            if (style?.Sprites == null) return null;
            if (!style.Sprites.TryGetValue(state, out var spriteList) || spriteList == null || spriteList.Count == 0)
            {
                if (!style.Sprites.TryGetValue(GUIComponent.ComponentState.None, out spriteList) || spriteList == null || spriteList.Count == 0)
                    return null;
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
            if (style?.Sprites == null || rect.Width <= 0 || rect.Height <= 0) return false;
            if (!style.Sprites.TryGetValue(state, out var spriteList) || spriteList == null || spriteList.Count == 0)
            {
                if (!style.Sprites.TryGetValue(GUIComponent.ComponentState.None, out spriteList) || spriteList == null || spriteList.Count == 0)
                    return false;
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

        public static Rectangle GetDeviceProgressBarTrackRect(UISprite frameUi, Rectangle barRect, int insetY = -1)
        {
            Rectangle fSrc = frameUi.Sprite!.SourceRect;
            // Medido diretamente em Content/UI/UIAtlasDevices.png (DeviceProgressBarSlider 134x67):
            // janela interna opaca fica exatamente em X=28..105 (inset=28) e Y=10..56 (inset=10).
            int sliceL = fSrc.Width == 134 ? 30 : Math.Max(4, fSrc.Width / 5);
            int sliceR = fSrc.Width == 134 ? 30 : Math.Max(4, fSrc.Width / 5);
            float capScale = Math.Min(1f, Math.Min(barRect.Height / (float)Math.Max(1, fSrc.Height), barRect.Width / (float)Math.Max(1, sliceL + sliceR)));
            int trackInsetL = Math.Max(4, (int)MathF.Round((fSrc.Width == 134 ? 28f : sliceL * 0.85f) * capScale));
            int trackInsetR = Math.Max(4, (int)MathF.Round((fSrc.Width == 134 ? 28f : sliceR * 0.85f) * capScale));
            int effInsetY = insetY >= 0 ? insetY : Math.Max(2, (int)MathF.Round(barRect.Height * (10f / 67f)));
            return new Rectangle(
                barRect.X + trackInsetL,
                barRect.Y + effInsetY,
                Math.Max(4, barRect.Width - trackInsetL - trackInsetR),
                Math.Max(4, barRect.Height - effInsetY * 2));
        }

        /// <summary>
        /// Desenha o indicador vertical branco da DeviceProgressBar fiel ao Barotrauma vanilla:
        /// linha branca pura de 2px que ultrapassa visivelmente o topo e a base da moldura metálica (~14% cada lado).
        /// </summary>
        public static void DrawDeviceProgressBarCursor(
            SpriteBatch sb,
            Rectangle barRect,
            Rectangle trackRect,
            float valueNorm,
            float scale = 1f,
            Color? cursorColor = null)
        {
            if (barRect.Width <= 4 || barRect.Height <= 4 || trackRect.Width <= 2) return;

            float clamped = Math.Clamp(valueNorm, 0f, 1f);
            int cursorW = Math.Max(2, (int)MathF.Round(2f * Math.Clamp(GUI.Scale, 0.85f, 1.5f)));
            int overhang = VanillaUiTheme.DeviceProgressBarCursorOverhang(barRect.Height);
            int cursorY = barRect.Y - overhang;
            int cursorH = barRect.Height + overhang * 2;
            int centerX = Math.Clamp(trackRect.X + (int)MathF.Round(trackRect.Width * clamped), trackRect.X, trackRect.Right);
            int cursorX = Math.Clamp(centerX - cursorW / 2, trackRect.X - cursorW / 2, trackRect.Right - cursorW / 2);

            GUI.DrawRectangle(sb, new Rectangle(cursorX, cursorY, cursorW, cursorH), cursorColor ?? Color.White, isFilled: true);
        }

        /// <summary>
        /// Desenha uma barra DeviceProgressBar vanilla (style.xml) com recorte horizontal preciso no 9-slice,
        /// indicador vertical interno padronizado e sem alterar o ScissorRectangle ativo do SpriteBatch.
        /// </summary>
        public static void DrawDeviceProgressBar(
            SpriteBatch sb,
            Rectangle barRect,
            float valueNorm,
            Color fillColor,
            Color? frameTint = null,
            float scale = 1f,
            bool showCursor = true,
            Color? cursorColor = null)
        {
            if (barRect.Width <= 4 || barRect.Height <= 4) return;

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
                if (showCursor)
                {
                    DrawDeviceProgressBarCursor(sb, barRect, trackRect, clampedVal, scale, cursorColor);
                }
                return;
            }

            GUIComponentStyle? barStyle = GetStyle("GUIProgressBar");
            GUIComponentStyle? frameStyle = GetChildStyle("GUIProgressBar", "GUIFrame");
            GUIComponentStyle? sliderStyle = GetChildStyle("GUIProgressBar", "Slider");

            if (!DrawStyleNode(sb, frameStyle, barRect, GUIComponent.ComponentState.None, frameTint ?? Color.White))
            {
                DrawPanelBox(sb, barRect, VanillaUiTheme.RecessSurface, BorderSteel, 1);
            }

            Vector4 pad = barStyle?.Padding ?? new Vector4(3f, 3f, 3f, 3f);
            int padL = Math.Clamp((int)MathF.Round(pad.X), 1, Math.Max(1, barRect.Width / 6));
            int padT = Math.Clamp((int)MathF.Round(pad.Y), 1, Math.Max(1, barRect.Height / 4));
            int padR = Math.Clamp((int)MathF.Round(pad.Z), 1, Math.Max(1, barRect.Width / 6));
            int padB = Math.Clamp((int)MathF.Round(pad.W), 1, Math.Max(1, barRect.Height / 4));

            var innerRect = new Rectangle(
                barRect.X + padL,
                barRect.Y + padT,
                Math.Max(2, barRect.Width - padL - padR),
                Math.Max(2, barRect.Height - padT - padB));

            int fillW = (int)MathF.Round(innerRect.Width * clampedVal);
            if (fillW > 0)
            {
                var fillRect = new Rectangle(innerRect.X, innerRect.Y, fillW, innerRect.Height);
                if (!DrawStyleNode(sb, sliderStyle, fillRect, GUIComponent.ComponentState.None, fillColor))
                {
                    GUI.DrawRectangle(sb, fillRect, fillColor, isFilled: true);
                }
            }
            if (showCursor)
            {
                DrawDeviceProgressBarCursor(sb, barRect, innerRect, clampedVal, scale, cursorColor);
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
            if (sprite == null || tex == null || tex.IsDisposed || destRect.Width <= 0 || destRect.Height <= 0) return;

            int cx0 = Math.Clamp(clipX0, destRect.X, destRect.Right);
            int cx1 = Math.Clamp(clipX1, destRect.X, destRect.Right);
            if (cx1 <= cx0) return;

            Rectangle src = sprite.SourceRect;
            if (src.Width <= 0 || src.Height <= 0) return;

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

            const int sL = 30, sM = 74, sR = 30;
            const int sT = 32, sMH = 3, sB = 32;

            float capScale = Math.Min(1f, Math.Min(destRect.Height / (float)src.Height, destRect.Width / (float)(sL + sR)));
            int dL = Math.Max(1, (int)MathF.Round(sL * capScale));
            int dR = Math.Max(1, (int)MathF.Round(sR * capScale));
            if (dL + dR > destRect.Width) { dL = destRect.Width / 2; dR = destRect.Width - dL; }
            int dM = destRect.Width - dL - dR;

            float vScale = destRect.Height / (float)src.Height;
            int dT = Math.Clamp((int)MathF.Round(sT * vScale), 1, Math.Max(1, destRect.Height / 2));
            int dB = Math.Clamp((int)MathF.Round(sB * vScale), 1, Math.Max(1, destRect.Height - dT));
            int dMH = Math.Max(0, destRect.Height - dT - dB);

            var vLayout = new DeviceBarVSlice(destRect.Y, dT, dMH, dB, src.Y, sT, sMH, sB);
            DrawClippedDeviceBarRowBand(sb, tex, destRect.X, dL, src.X, sL, vLayout, cx0, cx1, color);
            if (dM > 0) DrawClippedDeviceBarRowBand(sb, tex, destRect.X + dL, dM, src.X + sL, sM, vLayout, cx0, cx1, color);
            DrawClippedDeviceBarRowBand(sb, tex, destRect.X + dL + dM, dR, src.X + sL + sM, sR, vLayout, cx0, cx1, color);
        }

        private readonly struct DeviceBarVSlice
        {
            public readonly int DestY, DT, DMH, DB, SrcY, ST, SMH, SB;
            public DeviceBarVSlice(int destY, int dT, int dMH, int dB, int srcY, int sT, int sMH, int sB)
            {
                DestY = destY; DT = dT; DMH = dMH; DB = dB; SrcY = srcY; ST = sT; SMH = sMH; SB = sB;
            }
        }

        private static void DrawClippedDeviceBarRowBand(
            SpriteBatch sb, Texture2D tex, int bandDestX, int bandDestW, int bandSrcX, int bandSrcW,
            in DeviceBarVSlice v, int clipX0, int clipX1, Color color)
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

            if (v.DT > 0) sb.Draw(tex, new Rectangle(ov0, v.DestY, dw, v.DT), new Rectangle(sx0, v.SrcY, sw, v.ST), color);
            if (v.DMH > 0) sb.Draw(tex, new Rectangle(ov0, v.DestY + v.DT, dw, v.DMH), new Rectangle(sx0, v.SrcY + v.ST, sw, v.SMH), color);
            if (v.DB > 0) sb.Draw(tex, new Rectangle(ov0, v.DestY + v.DT + v.DMH, dw, v.DB), new Rectangle(sx0, v.SrcY + v.ST + v.SMH, sw, v.SB), color);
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
                    return false;
            }

            foreach (UISprite? uiSprite in spriteList) uiSprite?.Draw(sb, rect, color);
            return true;
        }

        /// <summary>
        /// Desenha um tanque cilíndrico industrial com visor de vidro (sight-glass), nível animado de fluido,
        /// bolhas discretas, marcações graduadas e flange de conexão para os minigames de tubulação.
        /// </summary>
        public static void DrawIndustrialFluidTank(
            SpriteBatch sb,
            Rectangle tankRect,
            int nozzleY,
            int nozzleTargetX,
            int pipeThickness,
            bool isInlet,
            float fillFraction,
            Color fluidColor,
            Color labelColor,
            string label,
            float animTime,
            float scale)
        {
            if (tankRect.Width < 8 || tankRect.Height < 16) return;

            int s1 = Math.Max(1, (int)MathF.Round(1f * scale));
            int s2 = Math.Max(2, (int)MathF.Round(2f * scale));
            int capH = Math.Clamp((int)MathF.Round(5f * scale), 4, Math.Max(4, tankRect.Height / 5));
            float clampedFill = Math.Clamp(fillFraction, 0f, 1f);
            bool nozzlePressurized = isInlet || clampedFill > 0.25f;

            // 1. Duto e flange metálica conectando o tanque à grade de tubos
            int nThick = Math.Max(4, pipeThickness);
            int nCasing = nThick + s2;
            int nStartX = isInlet ? tankRect.Right - 1 : nozzleTargetX;
            int nEndX = isInlet ? nozzleTargetX : tankRect.Left + 1;
            int nWidth = Math.Max(2, nEndX - nStartX);
            Color casingDark = new Color(14, 18, 21, 255);
            Color pipeDry = new Color(68, 80, 88, 255);
            Color boreCol = nozzlePressurized ? fluidColor : pipeDry;

            GUI.DrawRectangle(sb, new Rectangle(nStartX, nozzleY - nCasing / 2, nWidth, nCasing), casingDark, isFilled: true);
            GUI.DrawRectangle(sb, new Rectangle(nStartX, nozzleY - nThick / 2, nWidth, nThick), boreCol, isFilled: true);
            if (nozzlePressurized && nThick >= 5)
            {
                int specH = Math.Max(1, nThick / 4);
                GUI.DrawRectangle(sb, new Rectangle(nStartX, nozzleY - nThick / 2 + 1, nWidth, specH), Color.White * 0.28f, isFilled: true);
            }

            // Colar de flange na parede do tanque
            int flangeW = Math.Max(3, (int)MathF.Round(3.5f * scale));
            int flangeH = nCasing + s2 * 2;
            int flangeX = isInlet ? tankRect.Right - 1 : tankRect.Left - flangeW + 1;
            var flangeRect = new Rectangle(flangeX, nozzleY - flangeH / 2, flangeW, flangeH);
            GUI.DrawRectangle(sb, flangeRect, new Color(96, 108, 114, 255), isFilled: true);
            GUI.DrawRectangle(sb, flangeRect, new Color(28, 34, 38, 255), isFilled: false);

            // 2. Corpo cilíndrico metálico do tanque com sombreamento 3D discreto
            Color shellBase = new Color(46, 54, 58, 255);
            Color shellLight = new Color(82, 94, 98, 255);
            Color shellDark = new Color(22, 27, 30, 255);
            Color shellRim = nozzlePressurized
                ? Color.Lerp(VanillaUiTheme.BorderSteel, fluidColor, 0.35f)
                : VanillaUiTheme.BorderSteel;

            // Sombra externa
            GUI.DrawRectangle(sb, new Rectangle(tankRect.X + s1, tankRect.Y + s1, tankRect.Width, tankRect.Height), Color.Black * 0.45f, isFilled: true);
            // Casco principal
            GUI.DrawRectangle(sb, tankRect, shellBase, isFilled: true);
            // Gradiente cilíndrico vertical (destaque à esquerda, sombra à direita)
            int hiBandW = Math.Max(2, tankRect.Width / 4);
            int shBandW = Math.Max(2, tankRect.Width / 3);
            GUI.DrawRectangle(sb, new Rectangle(tankRect.X + 1, tankRect.Y + 1, hiBandW, Math.Max(1, tankRect.Height - 2)), shellLight * 0.55f, isFilled: true);
            GUI.DrawRectangle(sb, new Rectangle(tankRect.Right - shBandW - 1, tankRect.Y + 1, shBandW, Math.Max(1, tankRect.Height - 2)), shellDark * 0.65f, isFilled: true);

            // Tampas superior e inferior (end-caps industriais com rebites)
            var topCap = new Rectangle(tankRect.X + 1, tankRect.Y + 1, Math.Max(2, tankRect.Width - 2), capH);
            var botCap = new Rectangle(tankRect.X + 1, tankRect.Bottom - capH - 1, Math.Max(2, tankRect.Width - 2), capH);
            GUI.DrawRectangle(sb, topCap, new Color(64, 74, 78, 255), isFilled: true);
            GUI.DrawRectangle(sb, new Rectangle(topCap.X, topCap.Y, topCap.Width, Math.Max(1, s1)), new Color(132, 146, 148, 175), isFilled: true);
            GUI.DrawRectangle(sb, new Rectangle(topCap.X, topCap.Bottom - 1, topCap.Width, 1), shellDark, isFilled: true);

            GUI.DrawRectangle(sb, botCap, new Color(36, 42, 46, 255), isFilled: true);
            GUI.DrawRectangle(sb, new Rectangle(botCap.X, botCap.Y, botCap.Width, 1), new Color(100, 112, 116, 160), isFilled: true);

            // 3. Visor de vidro recuado (sight-glass)
            int glassInsetX = Math.Max(2, (int)MathF.Round(3f * scale));
            int glassTop = topCap.Bottom + s1;
            int glassBot = botCap.Top - s1;
            int glassW = Math.Max(4, tankRect.Width - glassInsetX * 2);
            int glassH = Math.Max(8, glassBot - glassTop);
            var glassRect = new Rectangle(tankRect.X + glassInsetX, glassTop, glassW, glassH);

            GUI.DrawRectangle(sb, glassRect, new Color(9, 13, 15, 250), isFilled: true);

            // 4. Coluna de fluido animada dentro do visor
            int innerPad = 1;
            int fluidMaxH = Math.Max(1, glassRect.Height - innerPad * 2);
            int fluidInnerW = Math.Max(2, glassRect.Width - innerPad * 2);
            float slosh = clampedFill > 0.05f && clampedFill < 0.98f
                ? MathF.Sin(animTime * 3.1f + (isInlet ? 0f : 1.7f)) * 0.025f
                : 0f;
            float visualFill = Math.Clamp(clampedFill + slosh, 0f, 1f);
            int fluidH = (int)MathF.Round(fluidMaxH * visualFill);

            if (fluidH > 0)
            {
                int fluidY = glassRect.Bottom - innerPad - fluidH;
                var fluidRect = new Rectangle(glassRect.X + innerPad, fluidY, fluidInnerW, fluidH);

                // Corpo do fluido (dessaturado no estilo Barotrauma + profundidade cilíndrica)
                GUI.DrawRectangle(sb, fluidRect, fluidColor * 0.86f, isFilled: true);
                int fLightW = Math.Max(1, fluidInnerW / 3);
                int fDarkW = Math.Max(1, fluidInnerW / 3);
                GUI.DrawRectangle(sb, new Rectangle(fluidRect.X, fluidRect.Y, fLightW, fluidRect.Height), Color.Lerp(fluidColor, Color.White, 0.22f) * 0.45f, isFilled: true);
                GUI.DrawRectangle(sb, new Rectangle(fluidRect.Right - fDarkW, fluidRect.Y, fDarkW, fluidRect.Height), Color.Black * 0.28f, isFilled: true);

                // Bolhas discretas subindo no fluido quando pressurizado
                if (nozzlePressurized && fluidH >= 8 && fluidInnerW >= 4)
                {
                    int bubbleSz = Math.Max(1, (int)MathF.Round(1.4f * scale));
                    for (int b = 0; b < 3; b++)
                    {
                        float phase = (animTime * (0.48f + b * 0.14f) + b * 0.37f + (isInlet ? 0f : 0.21f)) % 1f;
                        int bx = fluidRect.X + (int)MathF.Round(fluidInnerW * (0.24f + b * 0.26f));
                        int by = fluidRect.Bottom - bubbleSz - (int)MathF.Round((fluidH - bubbleSz - 1) * phase);
                        if (by > fluidRect.Y + 1 && bx + bubbleSz < fluidRect.Right)
                        {
                            float bAlpha = MathF.Sin(phase * MathF.PI) * 0.50f;
                            GUI.DrawRectangle(sb, new Rectangle(bx, by, bubbleSz, bubbleSz), Color.White * bAlpha, isFilled: true);
                        }
                    }
                }

                // Menisco luminoso na superfície do líquido
                int meniscusH = Math.Max(1, (int)MathF.Round(1.5f * scale));
                GUI.DrawRectangle(
                    sb,
                    new Rectangle(fluidRect.X, fluidRect.Y, fluidRect.Width, meniscusH),
                    Color.Lerp(fluidColor, Color.White, 0.52f) * 0.92f,
                    isFilled: true);
            }

            // 5. Graduação do visor + reflexo especular no vidro
            int tickCount = 4;
            int tickW = Math.Max(2, glassRect.Width / 3);
            Color tickCol = new Color(175, 190, 186, 95);
            for (int t = 1; t < tickCount; t++)
            {
                int ty = glassRect.Y + (glassRect.Height * t) / tickCount;
                GUI.DrawRectangle(sb, new Rectangle(glassRect.Right - tickW - 1, ty, tickW, 1), tickCol, isFilled: true);
            }
            GUI.DrawRectangle(sb, new Rectangle(glassRect.X + 1, glassRect.Y + 1, Math.Max(1, s1), Math.Max(1, glassRect.Height - 2)), Color.White * 0.14f, isFilled: true);

            // Moldura do visor e contorno final do tanque
            GUI.DrawRectangle(sb, glassRect, new Color(24, 30, 34, 255), isFilled: false);
            GUI.DrawRectangle(sb, tankRect, shellRim, isFilled: false);

            // 6. Rótulo IN / OUT nítido acima do tanque
            if (!string.IsNullOrEmpty(label))
            {
                Vector2 labelPos = new Vector2(tankRect.Center.X, tankRect.Top - Math.Max(6, (int)MathF.Round(7f * scale)));
                VanillaUiTheme.DrawCenteredText(sb, label, labelPos, labelColor, UiFontRole.Caption, scale, tankRect.Width + (int)MathF.Round(10f * scale), shadow: true);
            }
        }
    }
}
#endif
