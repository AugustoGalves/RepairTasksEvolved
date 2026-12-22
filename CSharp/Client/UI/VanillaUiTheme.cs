#if CLIENT
using System;
using Barotrauma;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace RepairTasksEvolved.Client.UI
{
    public enum UiFontRole
    {
        Title,
        Section,
        Button,
        Body,
        Caption,
        Mono,
        Digital
    }

    /// <summary>
    /// Design System central alinhado ao Content/UI/style.xml e aos painéis nativos do Barotrauma.
    /// Define paleta oficial, hierarquia tipográfica sem upscaling borrado e métricas de controles.
    /// </summary>
    public static class VanillaUiTheme
    {
        // Abaixo deste tamanho (px), sprites 9-slice como InnerFrame/GUIFrame esmagam bordas.
        public const int MinNineSliceSize = 26;

        // Superfícies escuras no padrão dos painéis de dispositivos vanilla (Reator, Sonar, Bomba).
        public static readonly Color PanelSurface = new Color(10, 14, 15, 244);
        public static readonly Color ChassisSurface = new Color(20, 28, 28, 248);
        public static readonly Color RecessSurface = new Color(7, 10, 11, 250);
        public static readonly Color SlotSurface = new Color(15, 21, 22, 246);
        public static readonly Color SlotHoverSurface = new Color(24, 34, 34, 250);
        public static readonly Color DividerColor = new Color(138, 154, 146, 165);

        // Bordas metálicas e molduras finas (PowerButtonFrame / InnerFrame).
        public static readonly Color BorderSteel = new Color(70, 88, 84, 255);
        public static readonly Color BorderSubtle = new Color(54, 68, 64, 215);
        public static readonly Color BorderHighlight = new Color(169, 212, 187, 255); // style.xml sage

        // Tipografia e texto de botão direto do style.xml.
        public static Color TextNormal => GUIStyle.TextColorNormal;
        public static Color TextBright => GUIStyle.TextColorBright;
        public static Color TextDim => GUIStyle.TextColorDim;
        public static readonly Color ButtonDarkText = new Color(16, 34, 33, 255);    // GUIButton / DeviceButton
        public static readonly Color ButtonSmallText = new Color(171, 192, 161, 255); // GUIButtonSmall

        // Acentos semânticos oficiais do GUIStyle.
        public static Color NominalGreen => GUIStyle.Green;
        public static Color AmberAlert => GUIStyle.Orange;
        public static Color CriticalRed => GUIStyle.Red;
        public static Color CyanTelemetry => GUIStyle.Blue;

        public static readonly Vector2 TextShadowOffset = new Vector2(1f, 1f);

        // Métricas padronizadas de layout e botões (módulo PowerButton 1:1 estrito igual ao ENERGIA vanilla).
        public static int PrimaryButtonHeight(float scale) => Math.Max(22, (int)MathF.Round(26f * scale));
        public static int CompactButtonHeight(float scale) => Math.Max(18, (int)MathF.Round(21f * scale));
        public static int DeviceProgressBarHeight(float scale) => Math.Max(22, (int)MathF.Round(23f * scale));
        public static int DeviceProgressBarCursorOverhang(int barHeight) => Math.Max(4, (int)MathF.Round(barHeight * 0.14f));
        public static int PowerButtonDiameter(float scale) => Math.Max(38, (int)MathF.Round(46f * scale));
        public static int PowerButtonRowHeight(float scale) => PowerButtonDiameter(scale) + Math.Max(4, (int)MathF.Round(4f * scale));
        public static int PowerModuleLightSize(float scale) => Math.Max(14, (int)MathF.Round(16f * scale));
        public static int PowerModuleFrameSize(float scale) => Math.Max(62, (int)MathF.Round(72f * scale));
        public static int PowerModuleWidth(float scale) => PowerModuleFrameSize(scale);
        public static int PowerModuleHeight(float scale) => PowerModuleFrameSize(scale) + PowerModuleLightSize(scale) / 2;
        public static int PowerModuleMinHeight(float scale) => PowerModuleHeight(scale);
        public static int PowerModuleFrameTopY(Rectangle moduleRect, float scale) => moduleRect.Y + PowerModuleLightSize(scale) / 2;
        public static int PowerModuleButtonCenterY(Rectangle moduleRect, float scale)
        {
            int lightSize = PowerModuleLightSize(scale);
            int frameSize = PowerModuleFrameSize(scale);
            int topLineY = moduleRect.Y + lightSize / 2;
            int innerTop = topLineY + lightSize / 2 + Math.Max(2, (int)MathF.Round(2f * scale));
            int innerBottom = topLineY + frameSize - Math.Max(2, (int)MathF.Round(3f * scale));
            return (innerTop + innerBottom) / 2;
        }
        public static int IconButtonSize(float scale) => Math.Max(18, (int)MathF.Round(22f * scale));
        public static int IndicatorSize(float scale) => Math.Max(12, (int)MathF.Round(16f * scale));
        public static int StandardPadding(float scale) => Math.Max(6, (int)MathF.Round(8f * scale));

        /// <summary>
        /// Seleciona a fonte nativa mais próxima da altura alvo para o papel tipográfico,
        /// evitando upscaling borrado sobre SmallFont.
        /// </summary>
        public static GUIFont? ResolveFont(UiFontRole role, float scale, out float drawScale)
        {
            GUIFont? smallRef = GUIStyle.SmallFont ?? GUIStyle.Font;
            if (smallRef == null)
            {
                drawScale = 1f;
                return null;
            }

            // O Barotrauma já escala as fontes nativas pela resolução; normalizamos pelo fator de boost do overlay.
            float boost = Math.Clamp(scale / Math.Max(0.75f, GUI.Scale), 0.70f, 1.55f);
            float baseSmallH = CompactOverlayFrame.GetCachedFontLineHeight(smallRef);

            if (role == UiFontRole.Mono)
            {
                GUIFont? mono = GUIStyle.MonospacedFont ?? GUIStyle.SmallFont ?? GUIStyle.Font;
                if (mono == null) { drawScale = 1f; return null; }
                float desiredH = baseSmallH * 0.88f * boost;
                float nativeH = Math.Max(1f, CompactOverlayFrame.GetCachedFontLineHeight(mono));
                drawScale = Math.Clamp(desiredH / nativeH, 0.50f, 1.02f);
                return mono;
            }

            if (role == UiFontRole.Digital)
            {
                GUIFont? digital = GUIStyle.DigitalFont ?? GUIStyle.MonospacedFont ?? GUIStyle.SubHeadingFont ?? smallRef;
                float desiredH = baseSmallH * 1.15f * boost;
                float nativeH = Math.Max(1f, CompactOverlayFrame.GetCachedFontLineHeight(digital));
                drawScale = Math.Clamp(desiredH / nativeH, 0.35f, 1.02f);
                return digital;
            }

            if (role == UiFontRole.Button)
            {
                GUIFont? sub = GUIStyle.SubHeadingFont ?? GUIStyle.Font ?? smallRef;
                float desiredH = baseSmallH * 0.96f * boost;
                float nativeH = Math.Max(1f, CompactOverlayFrame.GetCachedFontLineHeight(sub));
                drawScale = Math.Clamp(desiredH / nativeH, 0.55f, 1.02f);
                return sub;
            }

            float mult = role switch
            {
                UiFontRole.Title => 1.18f,
                UiFontRole.Section => 0.98f,
                UiFontRole.Body => 0.90f,
                _ => 0.78f
            };

            return CompactOverlayFrame.SelectNativeFontForHeight(baseSmallH * mult * boost, out drawScale);
        }

        public static float FitScale(GUIFont font, string text, float baseScale, float maxWidth, float minScaleRatio = 0.52f)
        {
            if (font == null || string.IsNullOrEmpty(text) || maxWidth <= 4f) return baseScale;
            float measuredW = font.MeasureString(text).X * baseScale;
            if (measuredW <= maxWidth || measuredW <= 1f) return baseScale;
            float fitted = baseScale * (maxWidth / measuredW);
            return Math.Clamp(fitted, baseScale * minScaleRatio, baseScale);
        }

        public static Vector2 MeasureText(string text, UiFontRole role, float scale, float maxWidth = 0f)
        {
            if (string.IsNullOrEmpty(text)) return Vector2.Zero;
            GUIFont? font = ResolveFont(role, scale, out float drawScale);
            if (font == null) return Vector2.Zero;
            if (maxWidth > 4f) drawScale = FitScale(font, text, drawScale, maxWidth);
            return font.MeasureString(text) * drawScale;
        }

        public static void DrawCenteredText(
            SpriteBatch sb, string text, Vector2 center, Color color, UiFontRole role,
            float scale, float maxWidth = 0f, bool shadow = true)
        {
            if (string.IsNullOrEmpty(text)) return;
            GUIFont? font = ResolveFont(role, scale, out float drawScale);
            if (font == null) return;
            if (maxWidth > 4f) drawScale = FitScale(font, text, drawScale, maxWidth);

            Vector2 size = font.MeasureString(text) * drawScale;
            var pos = new Vector2(MathF.Round(center.X - size.X * 0.5f), MathF.Round(center.Y - size.Y * 0.5f));
            if (shadow) font.DrawString(sb, text, pos + TextShadowOffset, Color.Black * 0.78f, 0f, Vector2.Zero, drawScale, SpriteEffects.None, 0f);
            font.DrawString(sb, text, pos, color, 0f, Vector2.Zero, drawScale, SpriteEffects.None, 0f);
        }

        public static void DrawLeftText(
            SpriteBatch sb, string text, Vector2 topLeft, Color color, UiFontRole role,
            float scale, float maxWidth = 0f, bool shadow = false)
        {
            if (string.IsNullOrEmpty(text)) return;
            GUIFont? font = ResolveFont(role, scale, out float drawScale);
            if (font == null) return;
            if (maxWidth > 4f) drawScale = FitScale(font, text, drawScale, maxWidth);

            var pos = new Vector2(MathF.Round(topLeft.X), MathF.Round(topLeft.Y));
            if (shadow) font.DrawString(sb, text, pos + TextShadowOffset, Color.Black * 0.78f, 0f, Vector2.Zero, drawScale, SpriteEffects.None, 0f);
            font.DrawString(sb, text, pos, color, 0f, Vector2.Zero, drawScale, SpriteEffects.None, 0f);
        }

        public static void DrawRightText(
            SpriteBatch sb, string text, Vector2 topRight, Color color, UiFontRole role,
            float scale, float maxWidth = 0f, bool shadow = false)
        {
            if (string.IsNullOrEmpty(text)) return;
            GUIFont? font = ResolveFont(role, scale, out float drawScale);
            if (font == null) return;
            if (maxWidth > 4f) drawScale = FitScale(font, text, drawScale, maxWidth);

            Vector2 size = font.MeasureString(text) * drawScale;
            var pos = new Vector2(MathF.Round(topRight.X - size.X), MathF.Round(topRight.Y));
            if (shadow) font.DrawString(sb, text, pos + TextShadowOffset, Color.Black * 0.78f, 0f, Vector2.Zero, drawScale, SpriteEffects.None, 0f);
            font.DrawString(sb, text, pos, color, 0f, Vector2.Zero, drawScale, SpriteEffects.None, 0f);
        }
    }
}
#endif
