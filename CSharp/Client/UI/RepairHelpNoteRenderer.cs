#if CLIENT
using System;
using System.Collections.Generic;
using Barotrauma;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace RepairTasksEvolved.Client.UI
{
    /// <summary>
    /// Renderiza o post-it de ajuda industrial encaixado na lateral externa da janela do minigame.
    /// Usa a textura 9-slice nativa "Paper" do Barotrauma (style.xml) e faz cache completo do word-wrap.
    /// </summary>
    internal sealed class RepairHelpNoteRenderer
    {
        private readonly struct WrappedLine
        {
            public readonly string Text;
            public readonly float OffsetX;
            public readonly float OffsetY;
            public readonly Color Color;
            public readonly bool IsBulletDot;
            public readonly float BulletDotY;

            public WrappedLine(string text, float offsetX, float offsetY, Color color, bool isBulletDot = false, float bulletDotY = 0f)
            {
                Text = text;
                OffsetX = offsetX;
                OffsetY = offsetY;
                Color = color;
                IsBulletDot = isBulletDot;
                BulletDotY = bulletDotY;
            }
        }

        // Paleta de papel envelhecido/dessaturado coerente com o estilo industrial do Barotrauma.
        private static readonly Color PaperTint = new Color(224, 206, 146, 248);
        private static readonly Color PaperFallbackFill = new Color(214, 196, 138, 246);
        private static readonly Color PaperFallbackBorder = new Color(118, 104, 68, 220);
        private static readonly Color TapeFill = new Color(186, 190, 178, 168);
        private static readonly Color TapeHighlight = new Color(232, 236, 226, 110);
        private static readonly Color TapeBorder = new Color(96, 102, 94, 115);
        private static readonly Color InkHeader = new Color(46, 38, 28, 230);
        private static readonly Color InkStep = new Color(28, 26, 22, 248);
        private static readonly Color InkNote = new Color(76, 54, 34, 236);
        private static readonly Color InkDivider = new Color(112, 94, 60, 145);
        private static readonly Color CloseIdle = new Color(74, 60, 42, 215);
        private static readonly Color CloseHover = new Color(168, 48, 38, 255);

        private readonly List<WrappedLine> _wrappedLines = new List<WrappedLine>(24);
        private readonly List<string> _wrapScratch = new List<string>(8);

        private RepairHelpNoteContent _content;
        private bool _hasContent;

        private Rectangle _lastRootRect = Rectangle.Empty;
        private float _lastScale = -1f;
        private int _lastViewportW = -1;
        private int _lastViewportH = -1;

        private Rectangle _noteRect = Rectangle.Empty;
        private Rectangle _closeRect = Rectangle.Empty;
        private int _dividerOffsetY = -1;
        private int _headerBottomY = -1;
        private GUIFont? _bodyFont;
        private float _bodyScale = 1f;
        private GUIFont? _headerFont;
        private float _headerScale = 1f;

        public Rectangle NoteRect => _noteRect;
        public Rectangle CloseRect => _closeRect;

        public void SetContent(in RepairHelpNoteContent content)
        {
            _content = content;
            _hasContent = true;
            InvalidateLayout();
        }

        public void InvalidateLayout()
        {
            _lastRootRect = Rectangle.Empty;
            _lastScale = -1f;
        }

        public bool Contains(Point point) => _hasContent && _noteRect.Width > 0 && _noteRect.Contains(point);

        public bool IsCloseButtonHit(Point point) => _hasContent && _closeRect.Width > 0 && _closeRect.Contains(point);

        public void EnsureLayout(Rectangle rootRect, float uiScale)
        {
            if (!_hasContent || rootRect == Rectangle.Empty) return;

            int vpW = Math.Max(320, GameMain.GraphicsWidth);
            int vpH = Math.Max(240, GameMain.GraphicsHeight);
            if (rootRect == _lastRootRect &&
                MathF.Abs(uiScale - _lastScale) < 0.001f &&
                vpW == _lastViewportW &&
                vpH == _lastViewportH)
            {
                return;
            }

            _lastRootRect = rootRect;
            _lastScale = uiScale;
            _lastViewportW = vpW;
            _lastViewportH = vpH;

            int noteW = Math.Clamp((int)MathF.Round(194f * uiScale), 178, Math.Max(186, vpW / 3));
            int padX = Math.Max(13, (int)MathF.Round(15f * uiScale));
            int padTop = Math.Max(15, (int)MathF.Round(16f * uiScale));
            int padBot = Math.Max(13, (int)MathF.Round(15f * uiScale));
            int contentW = Math.Max(80, noteW - padX * 2);

            GUIFont? baseSmall = GUIStyle.SmallFont ?? GUIStyle.Font;
            float baseSmallH = baseSmall != null ? CompactOverlayFrame.GetCachedFontLineHeight(baseSmall) : 14f;

            float desiredHeaderH = baseSmallH * (0.70f * uiScale);
            float desiredBodyH = baseSmallH * (0.76f * uiScale);
            _headerFont = CompactOverlayFrame.SelectNativeFontForHeight(desiredHeaderH, out _headerScale);
            _bodyFont = CompactOverlayFrame.SelectNativeFontForHeight(desiredBodyH, out _bodyScale);

            float headerLineH = _headerFont != null ? CompactOverlayFrame.GetCachedFontLineHeight(_headerFont) * _headerScale : 12f * uiScale;
            float bodyLineH = _bodyFont != null ? CompactOverlayFrame.GetCachedFontLineHeight(_bodyFont) * _bodyScale : 13f * uiScale;
            float lineStep = MathF.Ceiling(bodyLineH * 1.12f);

            _wrappedLines.Clear();
            _dividerOffsetY = -1;

            int cursorY = padTop;
            _headerBottomY = cursorY + (int)MathF.Ceiling(headerLineH) + Math.Max(3, (int)MathF.Round(4f * uiScale));
            cursorY = _headerBottomY + Math.Max(5, (int)MathF.Round(6f * uiScale));

            // 1. Introdução opcional (ex.: recado curto direcionado ao mecânico).
            if (!string.IsNullOrWhiteSpace(_content.Intro) && _bodyFont != null)
            {
                WrapIntoScratch(_content.Intro, _bodyFont, _bodyScale, contentW);
                for (int i = 0; i < _wrapScratch.Count; i++)
                {
                    _wrappedLines.Add(new WrappedLine(_wrapScratch[i], padX, cursorY, InkNote));
                    cursorY += (int)lineStep;
                }
                cursorY += Math.Max(4, (int)MathF.Round(5f * uiScale));
            }

            // 2. Passos diretos em tópicos com recuo limpo.
            int bulletIndent = Math.Max(8, (int)MathF.Round(9f * uiScale));
            int bulletTextW = Math.Max(60, contentW - bulletIndent);
            int stepGap = Math.Max(3, (int)MathF.Round(4f * uiScale));

            if (_bodyFont != null && _content.Steps != null)
            {
                for (int s = 0; s < _content.Steps.Length; s++)
                {
                    WrapIntoScratch(_content.Steps[s], _bodyFont, _bodyScale, bulletTextW);
                    for (int i = 0; i < _wrapScratch.Count; i++)
                    {
                        bool firstLine = i == 0;
                        float dotY = cursorY + bodyLineH * 0.48f;
                        _wrappedLines.Add(new WrappedLine(
                            _wrapScratch[i],
                            padX + bulletIndent,
                            cursorY,
                            InkStep,
                            isBulletDot: firstLine,
                            bulletDotY: dotY));
                        cursorY += (int)lineStep;
                    }
                    if (s < _content.Steps.Length - 1)
                    {
                        cursorY += stepGap;
                    }
                }
            }

            // 3. Nota / observação opcional no rodapé com linha divisória rabiscada.
            if (!string.IsNullOrWhiteSpace(_content.FooterNote) && _bodyFont != null)
            {
                cursorY += Math.Max(5, (int)MathF.Round(6f * uiScale));
                _dividerOffsetY = cursorY;
                cursorY += Math.Max(6, (int)MathF.Round(7f * uiScale));

                WrapIntoScratch(_content.FooterNote, _bodyFont, _bodyScale, contentW);
                for (int i = 0; i < _wrapScratch.Count; i++)
                {
                    _wrappedLines.Add(new WrappedLine(_wrapScratch[i], padX, cursorY, InkNote));
                    cursorY += (int)lineStep;
                }
            }

            int noteH = Math.Clamp(cursorY + padBot, (int)MathF.Round(100f * uiScale), Math.Max(140, vpH - 24));

            // Posiciona colado à lateral direita; se estourar a tela, espelha para a esquerda.
            int sideGap = Math.Max(6, (int)MathF.Round(7f * uiScale));
            int screenMargin = 8;
            int rightX = rootRect.Right + sideGap;
            int leftX = rootRect.Left - sideGap - noteW;

            int noteX;
            if (rightX + noteW <= vpW - screenMargin)
            {
                noteX = rightX;
            }
            else if (leftX >= screenMargin)
            {
                noteX = leftX;
            }
            else
            {
                noteX = Math.Clamp(rightX, screenMargin, Math.Max(screenMargin, vpW - noteW - screenMargin));
            }

            int desiredTop = rootRect.Top + Math.Max(18, (int)MathF.Round(24f * uiScale));
            int noteY = Math.Clamp(desiredTop, screenMargin, Math.Max(screenMargin, vpH - noteH - screenMargin));

            _noteRect = new Rectangle(noteX, noteY, noteW, noteH);

            int closeSz = Math.Max(14, (int)MathF.Round(15f * uiScale));
            _closeRect = new Rectangle(
                _noteRect.Right - padX - closeSz + Math.Max(2, (int)MathF.Round(3f * uiScale)),
                _noteRect.Y + Math.Max(10, (int)MathF.Round(11f * uiScale)),
                closeSz,
                closeSz);
        }

        public void Draw(SpriteBatch sb, Rectangle rootRect, float uiScale, Vector2 rawMousePos)
        {
            if (!_hasContent) return;

            EnsureLayout(rootRect, uiScale);
            if (_noteRect.Width <= 0 || _noteRect.Height <= 0) return;

            // 1. Fundo do post-it usando o sprite nativo "Paper" (9-slice) sem outline retangular artificial.
            bool drewVanillaPaper = MinigameRenderHelpers.DrawComponentStyle(
                sb,
                "Paper",
                _noteRect,
                GUIComponent.ComponentState.None,
                PaperTint);
            if (!drewVanillaPaper)
            {
                int shX = Math.Max(2, (int)MathF.Round(3f * uiScale));
                int shY = Math.Max(3, (int)MathF.Round(4f * uiScale));
                GUI.DrawRectangle(sb, new Rectangle(_noteRect.X + shX, _noteRect.Y + shY, _noteRect.Width, _noteRect.Height), Color.Black * 0.42f, isFilled: true);
                GUI.DrawRectangle(sb, _noteRect, PaperFallbackFill, isFilled: true);
                GUI.DrawRectangle(sb, _noteRect, PaperFallbackBorder, isFilled: false);
            }

            // 2. Fita adesiva translúcida segurando o bilhete no topo.
            int tapeW = Math.Max(28, (int)MathF.Round(42f * uiScale));
            int tapeH = Math.Max(7, (int)MathF.Round(9f * uiScale));
            var tapeRect = new Rectangle(
                _noteRect.Center.X - tapeW / 2,
                _noteRect.Y - tapeH / 2 + Math.Max(2, (int)MathF.Round(3f * uiScale)),
                tapeW,
                tapeH);
            GUI.DrawRectangle(sb, tapeRect, TapeFill, isFilled: true);
            GUI.DrawRectangle(sb, new Rectangle(tapeRect.X + 1, tapeRect.Y + 1, Math.Max(1, tapeRect.Width - 2), Math.Max(1, tapeH / 3)), TapeHighlight, isFilled: true);
            GUI.DrawRectangle(sb, tapeRect, TapeBorder, isFilled: false);

            int padX = Math.Max(13, (int)MathF.Round(15f * uiScale));

            // 3. Cabeçalho e linha sublinhada.
            if (_headerFont != null && !string.IsNullOrEmpty(_content.Header))
            {
                Vector2 hPos = new Vector2(_noteRect.X + padX, _noteRect.Y + Math.Max(13, (int)MathF.Round(14f * uiScale)));
                _headerFont.DrawString(sb, _content.Header, hPos, InkHeader, 0f, Vector2.Zero, _headerScale, SpriteEffects.None, 0f);
            }

            if (_headerBottomY > 0)
            {
                int ruleY = _noteRect.Y + _headerBottomY;
                GUI.DrawRectangle(sb, new Rectangle(_noteRect.X + padX, ruleY, Math.Max(12, _noteRect.Width - padX * 2), 1), InkDivider, isFilled: true);
            }

            // 6. Botão discreto "×" para fechar o post-it.
            Point rawPt = new Point((int)rawMousePos.X, (int)rawMousePos.Y);
            bool closeHovered = _closeRect.Contains(rawPt);
            Color closeCol = closeHovered ? CloseHover : CloseIdle;
            int xPad = Math.Max(3, _closeRect.Width / 4);
            float xThick = Math.Max(1.4f, 1.5f * uiScale);
            GUI.DrawLine(
                sb,
                new Vector2(_closeRect.Left + xPad, _closeRect.Top + xPad),
                new Vector2(_closeRect.Right - xPad, _closeRect.Bottom - xPad),
                closeCol,
                depth: 0f,
                width: xThick);
            GUI.DrawLine(
                sb,
                new Vector2(_closeRect.Right - xPad, _closeRect.Top + xPad),
                new Vector2(_closeRect.Left + xPad, _closeRect.Bottom - xPad),
                closeCol,
                depth: 0f,
                width: xThick);

            // 7. Divisor tracejado antes da nota extra (se houver).
            if (_dividerOffsetY > 0)
            {
                int divY = _noteRect.Y + _dividerOffsetY;
                int startX = _noteRect.X + padX;
                int endX = _noteRect.Right - padX;
                int dashW = Math.Max(4, (int)MathF.Round(5f * uiScale));
                int dashGap = Math.Max(3, (int)MathF.Round(4f * uiScale));
                for (int x = startX; x < endX; x += dashW + dashGap)
                {
                    int w = Math.Min(dashW, endX - x);
                    GUI.DrawRectangle(sb, new Rectangle(x, divY, w, 1), InkDivider, isFilled: true);
                }
            }

            // 8. Linhas de texto em cache (zero alocação por frame).
            if (_bodyFont != null)
            {
                int dotSz = Math.Max(3, (int)MathF.Round(3f * uiScale));
                int dotX = _noteRect.X + padX + Math.Max(1, (int)MathF.Round(2f * uiScale));

                for (int i = 0; i < _wrappedLines.Count; i++)
                {
                    WrappedLine line = _wrappedLines[i];
                    if (line.IsBulletDot)
                    {
                        int dy = (int)MathF.Round(_noteRect.Y + line.BulletDotY - dotSz * 0.5f);
                        GUI.DrawRectangle(sb, new Rectangle(dotX, dy, dotSz, dotSz), InkStep, isFilled: true);
                    }

                    Vector2 pos = new Vector2(
                        MathF.Round(_noteRect.X + line.OffsetX),
                        MathF.Round(_noteRect.Y + line.OffsetY));
                    _bodyFont.DrawString(sb, line.Text, pos, line.Color, 0f, Vector2.Zero, _bodyScale, SpriteEffects.None, 0f);
                }
            }
        }

        private void WrapIntoScratch(string text, GUIFont font, float scale, int maxWidthPx)
        {
            _wrapScratch.Clear();
            if (string.IsNullOrWhiteSpace(text)) return;

            string[] words = text.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            if (words.Length == 0) return;

            string current = words[0];
            for (int i = 1; i < words.Length; i++)
            {
                string candidate = current + " " + words[i];
                if (font.MeasureString(candidate).X * scale <= maxWidthPx)
                {
                    current = candidate;
                }
                else
                {
                    _wrapScratch.Add(current);
                    current = words[i];
                }
            }

            if (!string.IsNullOrEmpty(current))
            {
                _wrapScratch.Add(current);
            }
        }
    }
}
#endif
