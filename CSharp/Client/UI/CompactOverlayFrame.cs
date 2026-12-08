#if CLIENT
using System;
using System.Linq;
using System.Reflection;
using Barotrauma;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Input;
using RepairTasksEvolved.Client.Audio;
using RepairTasksEvolved.Client.Minigames;
using RepairTasksEvolved.Client.Physics;
using RepairTasksEvolved.Core;
using RepairTasksEvolved.Minigames;

namespace RepairTasksEvolved.Client.UI
{
    public sealed class CompactOverlayFrame : IDisposable
    {
        // Multiplicador global de tamanho da UI de todos os minigames (1.0f = original, 1.32f = +32%)
        public const float GlobalSizeMultiplier = 1.32f;

        private static bool _isPositionLocked;
        private static Vector2? _lockedRelativeCenter;

        private static bool _vanillaSpritesResolved;
        private static UISprite? _cachedSettingsSprite;
        private static UISprite? _cachedDragHandleSprite;

        private static readonly Keys[] WatchedKeys =
        {
            Keys.Space, Keys.Enter, Keys.W, Keys.S, Keys.A, Keys.D, Keys.Q, Keys.E,
            Keys.Up, Keys.Down, Keys.Left, Keys.Right,
            Keys.D1, Keys.D2, Keys.D3, Keys.D4
        };

        private readonly RepairSession _session;
        private readonly MinigameDescriptor _descriptor;
        private readonly IRepairMinigame _minigame;
        private readonly MinigameContext _context;
        private readonly string _titleText;
        private readonly string _cancelHintText;

        private readonly GUIFrame _rootFrame;
        private readonly GUILayoutGroup _headerGroup;
        private readonly GUIButton _settingsButton;
        private readonly GUIDragHandle _dragHandle;
        private readonly GUIFrame _canvasHolder;

        private readonly bool _hasSettingsSprite;
        private readonly bool _hasDragHandleSprite;

        private string _statusText = string.Empty;
        private bool _wasLeftDown;
        private bool _wasRightDown;
        private bool _wasEscapeDown;
        private int _lateralSign = 1;
        private float _lastAppliedUiScale = -1f;

        public static float EffectiveDisplayBoost => MinigameContext.DefaultDisplayBoost * GlobalSizeMultiplier;
        private static float EffectiveScale => Math.Clamp(GUI.Scale, 0.85f, 1.5f) * EffectiveDisplayBoost;

        public RepairSession Session => _session;
        public RepairSessionOutcome? ResolvedOutcome { get; private set; }

        public CompactOverlayFrame(
            RepairSession session,
            MinigameDescriptor descriptor,
            SubmarineMotionTracker motionTracker,
            MinigameAudioController audio)
        {
            _session = session;
            _descriptor = descriptor;
            _minigame = ClientMinigameFactory.Create(descriptor.Id);
            _context = new MinigameContext(session, descriptor, motionTracker, audio, EffectiveDisplayBoost);

            EnsureVanillaSpritesResolved();

            LocalizedString titleLoc = TextManager.Get(descriptor.TitleLocalizationKey);
            _titleText = (titleLoc.Loaded ? titleLoc.Value : descriptor.Id.ToString()).ToUpperInvariant();

            LocalizedString hintLoc = TextManager.Get("rte.cancel_hint");
            _cancelHintText = hintLoc.Loaded ? hintLoc.Value : "RMB / ESC: Cancel";

            Character? ch = session.Character;
            if (ch != null && ch.AnimController != null)
            {
                _lateralSign = ch.AnimController.Dir >= 0 ? -1 : 1;
            }

            Point size = GetDescriptorPixelSize();
            float uiScale = EffectiveScale;

            _rootFrame = new GUIFrame(new RectTransform(size, GUI.Canvas, Anchor.Center), style: "ItemUI")
            {
                CanBeFocused = false
            };

            int headerHeight = (int)MathF.Round(24f * uiScale);
            int headerMargin = (int)MathF.Round(8f * uiScale);
            _headerGroup = new GUILayoutGroup(
                new RectTransform(
                    new Point(size.X - headerMargin * 2, headerHeight),
                    _rootFrame.RectTransform,
                    Anchor.TopCenter)
                {
                    AbsoluteOffset = new Point(0, (int)MathF.Round(6f * uiScale))
                },
                isHorizontal: true,
                childAnchor: Anchor.CenterLeft)
            {
                Stretch = false,
                CanBeFocused = false
            };

            GUIComponentStyle? settingsStyle = ResolveVanillaSettingsStyle(session.Item);
            GUIComponentStyle? dragHandleStyle = ResolveVanillaDragHandleStyle(session.Item);

            _hasSettingsSprite = HasDrawableSprite(settingsStyle) || _cachedSettingsSprite != null;
            _hasDragHandleSprite = HasDrawableSprite(dragHandleStyle) || _cachedDragHandleSprite != null;

            _settingsButton = new GUIButton(
                new RectTransform(new Point(headerHeight, headerHeight), _headerGroup.RectTransform),
                string.Empty,
                style: null)
            {
                ToolTip = TextManager.Get("uigamesettings").Fallback("Settings"),
                OnClicked = (_, __) =>
                {
                    OpenNativeSettingsContextMenu();
                    return true;
                }
            };
            if (settingsStyle != null)
            {
                _settingsButton.ApplyStyle(settingsStyle);
                _settingsButton.Color = new Color(215, 225, 220, 255);
                _settingsButton.HoverColor = Color.White;
                _settingsButton.PressedColor = new Color(160, 172, 166, 255);
            }
            else
            {
                _settingsButton.Color = Color.Transparent;
                _settingsButton.HoverColor = Color.Transparent;
                _settingsButton.PressedColor = Color.Transparent;
                _settingsButton.OutlineColor = Color.Transparent;
            }

            int dragWidth = Math.Max(40, _headerGroup.Rect.Width - headerHeight - (int)MathF.Round(4f * uiScale));
            _dragHandle = new GUIDragHandle(
                new RectTransform(new Point(dragWidth, headerHeight), _headerGroup.RectTransform),
                _rootFrame.RectTransform,
                style: null)
            {
                CanBeFocused = true
            };
            if (dragHandleStyle != null)
            {
                _dragHandle.ApplyStyle(dragHandleStyle);
            }

            _canvasHolder = new GUIFrame(
                new RectTransform(new Vector2(0.90f, 0.67f), _rootFrame.RectTransform, Anchor.TopCenter)
                {
                    RelativeOffset = new Vector2(0f, 0.22f)
                },
                style: null)
            {
                Color = new Color(8, 11, 14, 215),
                OutlineColor = MinigameRenderHelpers.BorderSteel,
                CanBeFocused = false
            };

            if (_isPositionLocked && _lockedRelativeCenter.HasValue)
            {
                _rootFrame.RectTransform.RelativeOffset = _lockedRelativeCenter.Value;
            }
            else
            {
                ResetToDefaultPosition();
            }

            _lastAppliedUiScale = uiScale;
            _minigame.Initialize(_context);
        }

        public void Dispose()
        {
            GUI.PreventPauseMenuToggle = false;
            (_minigame as IDisposable)?.Dispose();
        }

        private void SetOutcome(RepairSessionOutcome outcome)
        {
            ResolvedOutcome = outcome;
            GUI.PreventPauseMenuToggle = false;
        }

        private static bool IsPrimaryMouseDown()
        {
            if (GameMain.Instance != null && !GameMain.Instance.IsActive)
            {
                return false;
            }

            return PlayerInput.PrimaryMouseButtonDown() ||
                   Mouse.GetState().LeftButton == ButtonState.Pressed;
        }

        private static void EnsureVanillaSpritesResolved()
        {
            if (_vanillaSpritesResolved) return;
            _vanillaSpritesResolved = true;
            _cachedSettingsSprite = GetVanillaGuiSprite("SettingsButton", "GUISettingsButton");
            _cachedDragHandleSprite = GetVanillaGuiSprite("DragHandle", "GUIDragHandle");
        }

        private static GUIFrame? GetLiveItemGuiFrame(Item? item)
        {
            if (item == null)
            {
                return null;
            }

            const BindingFlags flags = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance;
            foreach (var comp in item.Components)
            {
                if (comp == null) continue;
                PropertyInfo? prop = comp.GetType().GetProperty("GuiFrame", flags);
                if (prop?.GetValue(comp) is GUIFrame frame)
                {
                    return frame;
                }
            }

            return null;
        }

        private static GUIComponentStyle? ResolveVanillaSettingsStyle(Item? item)
        {
            GUIFrame? liveFrame = GetLiveItemGuiFrame(item);
            if (liveFrame != null)
            {
                GUIButton? liveBtn = liveFrame.GetAllChildren<GUIButton>()
                    .FirstOrDefault(b => b != null && b.Style != null && !string.IsNullOrEmpty(b.Style.Name) &&
                        (b.Style.Name.IndexOf("setting", StringComparison.OrdinalIgnoreCase) >= 0 ||
                         b.Style.Name.IndexOf("gear", StringComparison.OrdinalIgnoreCase) >= 0));
                if (liveBtn?.Style != null && HasDrawableSprite(liveBtn.Style))
                {
                    return liveBtn.Style;
                }
            }

            return ResolveVanillaStyle("ItemUI", "GUISettingsButton", "SettingsButton", "ItemSettingsButton", "SettingsIcon", "GUISettingsIcon");
        }

        private static GUIComponentStyle? ResolveVanillaDragHandleStyle(Item? item)
        {
            GUIFrame? liveFrame = GetLiveItemGuiFrame(item);
            if (liveFrame != null)
            {
                GUIDragHandle? liveDrag = liveFrame.GetAnyChild<GUIDragHandle>();
                if (liveDrag?.Style != null && HasDrawableSprite(liveDrag.Style))
                {
                    return liveDrag.Style;
                }
            }

            return ResolveVanillaStyle("ItemUI", "GUIDragHandle", "DragHandle", "ItemDragHandle", "MoveHandle");
        }

        private static GUIComponentStyle? ResolveVanillaStyle(string parentStyleName, params string[] candidateNames)
        {
            GUIComponentStyle? parentStyle = GUIStyle.GetComponentStyle(parentStyleName);
            if (parentStyle?.ChildStyles != null)
            {
                foreach (string name in candidateNames)
                {
                    if (parentStyle.ChildStyles.TryGetValue(name.ToIdentifier(), out var childStyle) &&
                        childStyle != null &&
                        HasDrawableSprite(childStyle))
                    {
                        return childStyle;
                    }
                }
            }

            foreach (string name in candidateNames)
            {
                GUIComponentStyle? globalStyle = GUIStyle.GetComponentStyle(name);
                if (globalStyle != null && HasDrawableSprite(globalStyle))
                {
                    return globalStyle;
                }
            }

            return null;
        }

        private static bool HasDrawableSprite(GUIComponentStyle? style)
        {
            return style?.Sprites != null &&
                   style.Sprites.Values.Any(list => list != null && list.Count > 0);
        }

        public void Update(float deltaTime)
        {
            if (ResolvedOutcome.HasValue)
            {
                return;
            }

            GUI.PreventPauseMenuToggle = true;

            float uiScale = EffectiveScale;
            if (MathF.Abs(uiScale - _lastAppliedUiScale) > 0.001f)
            {
                _lastAppliedUiScale = uiScale;
                Point size = GetDescriptorPixelSize();
                int headerHeight = (int)MathF.Round(24f * uiScale);
                int headerMargin = (int)MathF.Round(8f * uiScale);

                _rootFrame.RectTransform.NonScaledSize = size;
                _headerGroup.RectTransform.NonScaledSize = new Point(size.X - headerMargin * 2, headerHeight);
                _settingsButton.RectTransform.NonScaledSize = new Point(headerHeight, headerHeight);
                _dragHandle.RectTransform.NonScaledSize = new Point(Math.Max(40, size.X - headerMargin * 2 - headerHeight), headerHeight);
            }
            _dragHandle.Enabled = !_isPositionLocked;

            _rootFrame.AddToGUIUpdateList();

            GUIContextMenu? activeMenu = GUIContextMenu.CurrentContextMenu;
            if (activeMenu != null)
            {
                activeMenu.AddToGUIUpdateList(order: 100);
            }

            if (_isPositionLocked)
            {
                _lockedRelativeCenter = _rootFrame.RectTransform.RelativeOffset;
            }

            bool textInputFocused = GUI.KeyboardDispatcher?.Subscriber != null;
            Vector2 mousePos = PlayerInput.MousePosition;
            Point mousePt = new Point((int)mousePos.X, (int)mousePos.Y);

            bool overContextMenu = activeMenu != null && activeMenu.Rect.Contains(mousePt);

            if (overContextMenu && activeMenu != null)
            {
                GUIComponent? hoveredMenuChild = activeMenu.GetAllChildren()
                    .LastOrDefault(c => c != null && c.Visible && c.Rect.Contains(mousePt));
                GUI.MouseOn = hoveredMenuChild ?? activeMenu;
            }
            else if (activeMenu == null && (_rootFrame.Rect.Contains(mousePt) || GUI.IsMouseOn(_dragHandle)))
            {
                if (_settingsButton.Rect.Contains(mousePt))
                {
                    GUI.MouseOn = _settingsButton;
                }
                else if (_dragHandle.Rect.Contains(mousePt))
                {
                    GUI.MouseOn = _dragHandle;
                }
                else if (GUI.MouseOn == null || !GUI.MouseOn.IsChildOf(_rootFrame))
                {
                    GUI.MouseOn = _rootFrame;
                }
            }

            bool rightDown = PlayerInput.SecondaryMouseButtonDown() || Mouse.GetState().RightButton == ButtonState.Pressed;
            if (rightDown && !_wasRightDown)
            {
                _wasRightDown = true;
                if (activeMenu == null)
                {
                    SetOutcome(RepairSessionOutcome.Cancelled);
                    return;
                }
            }
            _wasRightDown = rightDown;

            bool escDown = !textInputFocused && PlayerInput.KeyDown(Keys.Escape);
            if (escDown && !_wasEscapeDown)
            {
                _wasEscapeDown = true;
                if (activeMenu == null)
                {
                    SetOutcome(RepairSessionOutcome.Cancelled);
                    return;
                }
            }
            _wasEscapeDown = escDown;

            Rectangle canvasRect = GetCanvasRect();
            bool leftDown = IsPrimaryMouseDown();

            if (leftDown && !_wasLeftDown)
            {
                if (!overContextMenu && _settingsButton.Rect.Contains(mousePt) && activeMenu == null)
                {
                    OpenNativeSettingsContextMenu();
                }
                else if (activeMenu == null &&
                         !_headerGroup.Rect.Contains(mousePt) &&
                         !_dragHandle.Rect.Contains(mousePt) &&
                         !_settingsButton.Rect.Contains(mousePt) &&
                         canvasRect.Contains(mousePt))
                {
                    _minigame.OnMouseDown(MinigameMouseButton.Left, mousePos, canvasRect);
                }
            }
            else if (!leftDown && _wasLeftDown)
            {
                Vector2 clampedPos = new Vector2(
                    Math.Clamp(mousePos.X, canvasRect.Left, canvasRect.Right),
                    Math.Clamp(mousePos.Y, canvasRect.Top, canvasRect.Bottom));
                _minigame.OnMouseUp(MinigameMouseButton.Left, clampedPos, canvasRect);
            }
            _wasLeftDown = leftDown;

            int scrollDelta = PlayerInput.ScrollWheelSpeed;
            if (scrollDelta != 0 && activeMenu == null && _rootFrame.Rect.Contains(mousePt))
            {
                _minigame.OnMouseScroll(scrollDelta, mousePos, canvasRect);
            }

            if (!textInputFocused && activeMenu == null)
            {
                DispatchActionKeys();
            }

            _minigame.Update(deltaTime, canvasRect, mousePos);

            _statusText = !string.IsNullOrEmpty(_minigame.StatusReadout)
                ? _minigame.StatusReadout
                : string.Format("SKL {0}% | VIB {1}%", (int)(_context.EffectiveSkillFactor * 100), (int)(_context.SubmarineInstability * 100));

            if (_minigame.PendingOutcome.HasValue)
            {
                SetOutcome(_minigame.PendingOutcome.Value);
            }
        }

        public void Draw(SpriteBatch spriteBatch)
        {
            _rootFrame.DrawManually(spriteBatch);

            DrawHeaderFallbackIcons(spriteBatch);
            DrawTitleAndFooter(spriteBatch);

            Rectangle canvasRect = GetCanvasRect();
            Vector2 mousePos = PlayerInput.MousePosition;
            _minigame.Draw(spriteBatch, canvasRect, mousePos);

            if (GUIContextMenu.CurrentContextMenu != null)
            {
                GUIContextMenu.CurrentContextMenu.DrawManually(spriteBatch);
            }

            GUI.DrawCursor(spriteBatch);
        }

        private static UISprite? GetVanillaGuiSprite(params string[] fieldNames)
        {
            const BindingFlags flags = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static;
            Type styleType = typeof(GUIStyle);

            foreach (string name in fieldNames)
            {
                FieldInfo? field = styleType.GetField(name, flags);
                if (field?.GetValue(null) is UISprite uiSprite)
                {
                    return uiSprite;
                }

                PropertyInfo? prop = styleType.GetProperty(name, flags);
                if (prop?.GetValue(null) is UISprite propSprite)
                {
                    return propSprite;
                }
            }

            return null;
        }

        private void DrawHeaderFallbackIcons(SpriteBatch sb)
        {
            Vector2 mousePos = PlayerInput.MousePosition;

            Rectangle sr = _settingsButton.Rect;
            Color metallicGear = sr.Contains(mousePos)
                ? new Color(188, 204, 198, 255)
                : new Color(138, 154, 148, 255);

            if (_cachedSettingsSprite != null)
            {
                _cachedSettingsSprite.Draw(sb, sr, metallicGear);
            }
            else if (!_hasSettingsSprite)
            {
                Vector2 c = sr.Center.ToVector2();
                float rHub = Math.Max(4.5f, sr.Width * 0.24f);
                int hubDia = (int)MathF.Round(rHub * 2f);
                GUI.DrawRectangle(sb, new Rectangle((int)(c.X - rHub), (int)(c.Y - rHub), hubDia, hubDia), metallicGear, isFilled: true);
                for (int i = 0; i < 8; i++)
                {
                    float ang = i * (MathHelper.TwoPi / 8f);
                    Vector2 dir = new Vector2(MathF.Cos(ang), MathF.Sin(ang));
                    GUI.DrawLine(sb, c + dir * (rHub * 0.6f), c + dir * (rHub * 1.45f), metallicGear, 3);
                }
                int hole = Math.Max(4, (int)MathF.Round(rHub * 0.85f));
                GUI.DrawRectangle(sb, new Rectangle((int)(c.X - hole * 0.5f), (int)(c.Y - hole * 0.5f), hole, hole), new Color(24, 32, 28, 255), isFilled: true);
            }

            Rectangle dr = _dragHandle.Rect;
            Color gripCol = _isPositionLocked
                ? new Color(75, 86, 82, 140)
                : (dr.Contains(mousePos) ? new Color(195, 210, 204, 255) : new Color(145, 160, 154, 235));

            if (_cachedDragHandleSprite != null)
            {
                _cachedDragHandleSprite.Draw(sb, dr, gripCol);
            }
            else if (!_hasDragHandleSprite)
            {
                float centerX = _rootFrame.Rect.Center.X;
                float centerY = dr.Center.Y;
                for (int row = 0; row < 2; row++)
                {
                    int dy = (int)MathF.Round(centerY + (row == 0 ? -3f : 3f));
                    for (int col = -1; col <= 1; col++)
                    {
                        int dx = (int)MathF.Round(centerX + col * 5f);
                        GUI.DrawRectangle(sb, new Rectangle(dx - 1, dy - 1, 3, 3), gripCol, isFilled: true);
                    }
                }
            }
        }

        private void DrawTitleAndFooter(SpriteBatch sb)
        {
            Rectangle rootRect = _rootFrame.Rect;
            Rectangle canvasRect = _canvasHolder.Rect;

            GUIFont titleFont = GUIStyle.SubHeadingFont ?? GUIStyle.LargeFont ?? GUIStyle.Font;
            if (titleFont != null && !string.IsNullOrEmpty(_titleText))
            {
                float maxTitleW = rootRect.Width * 0.90f;
                float scale = Math.Clamp(GUI.Scale, 0.85f, 1.35f) * GlobalSizeMultiplier;
                Vector2 measured = titleFont.MeasureString(_titleText) * scale;
                if (measured.X > maxTitleW && measured.X > 1f)
                {
                    scale *= maxTitleW / measured.X;
                    measured = titleFont.MeasureString(_titleText) * scale;
                }

                float titleCenterY = (_headerGroup.Rect.Bottom + canvasRect.Top) * 0.5f;
                Vector2 titlePos = new Vector2(
                    MathF.Round(rootRect.Center.X - measured.X * 0.5f),
                    MathF.Round(titleCenterY - measured.Y * 0.5f));

                titleFont.DrawString(sb, _titleText, titlePos + new Vector2(1f, 1f), Color.Black * 0.75f, 0f, Vector2.Zero, scale, SpriteEffects.None, 0f);
                titleFont.DrawString(sb, _titleText, titlePos, MinigameRenderHelpers.HeadingVanilla, 0f, Vector2.Zero, scale, SpriteEffects.None, 0f);
            }

            GUIFont smallFont = GUIStyle.SmallFont ?? GUIStyle.Font;
            if (smallFont != null)
            {
                float footerScale = 0.74f * EffectiveScale;
                float footerCenterY = (canvasRect.Bottom + rootRect.Bottom) * 0.5f - 2f;
                float sidePad = rootRect.Width * 0.05f;

                if (!string.IsNullOrEmpty(_statusText))
                {
                    Vector2 sSize = smallFont.MeasureString(_statusText) * footerScale;
                    Vector2 sPos = new Vector2(
                        MathF.Round(rootRect.X + sidePad),
                        MathF.Round(footerCenterY - sSize.Y * 0.5f));
                    smallFont.DrawString(sb, _statusText, sPos, MinigameRenderHelpers.CyanTelemetry, 0f, Vector2.Zero, footerScale, SpriteEffects.None, 0f);
                }

                if (!string.IsNullOrEmpty(_cancelHintText))
                {
                    Vector2 hSize = smallFont.MeasureString(_cancelHintText) * footerScale;
                    Vector2 hPos = new Vector2(
                        MathF.Round(rootRect.Right - sidePad - hSize.X),
                        MathF.Round(footerCenterY - hSize.Y * 0.5f));
                    smallFont.DrawString(sb, _cancelHintText, hPos, MinigameRenderHelpers.TextPrimary, 0f, Vector2.Zero, footerScale, SpriteEffects.None, 0f);
                }
            }
        }

        private void OpenNativeSettingsContextMenu()
        {
            LocalizedString lockLabel = _isPositionLocked
                ? TextManager.Get("unlock").Fallback("Unlock position")
                : TextManager.Get("lock").Fallback("Lock position");

            LocalizedString resetLabel = TextManager.Get("reset").Fallback("Reset position");

            GUIContextMenu.CreateContextMenu(
                new ContextMenuOption(lockLabel, isEnabled: true, onSelected: () =>
                {
                    _isPositionLocked = !_isPositionLocked;
                    _lockedRelativeCenter = _isPositionLocked ? _rootFrame.RectTransform.RelativeOffset : null;
                }),
                new ContextMenuOption(resetLabel, isEnabled: true, onSelected: () =>
                {
                    _isPositionLocked = false;
                    _lockedRelativeCenter = null;
                    ResetToDefaultPosition();
                })
            );
        }

        private void ResetToDefaultPosition()
        {
            _rootFrame.RectTransform.AbsoluteOffset = Point.Zero;
            _rootFrame.RectTransform.RelativeOffset = new Vector2(0.26f * _lateralSign, 0f);
        }

        private Rectangle GetCanvasRect()
        {
            Rectangle r = _canvasHolder.Rect;
            int pad = Math.Max(4, (int)(4 * EffectiveScale));
            return new Rectangle(
                r.X + pad,
                r.Y + pad,
                Math.Max(40, r.Width - pad * 2),
                Math.Max(40, r.Height - pad * 2));
        }

        private Point GetDescriptorPixelSize()
        {
            float scale = EffectiveScale;
            float baseW = Math.Max(260f, _descriptor.OverlayWidth) + 52f;
            float baseH = Math.Max(220f, _descriptor.OverlayHeight) + 54f;
            return new Point(
                (int)MathF.Round(baseW * scale),
                (int)MathF.Round(baseH * scale));
        }

        private void DispatchActionKeys()
        {
            for (int i = 0; i < WatchedKeys.Length; i++)
            {
                Keys key = WatchedKeys[i];
                if (PlayerInput.KeyHit(key))
                {
                    _minigame.OnKeyDown(key);
                }
            }
        }
    }
}
#endif