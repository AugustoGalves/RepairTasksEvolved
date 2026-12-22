#if CLIENT
using System;
using System.Collections.Generic;
using System.Reflection;
using Barotrauma;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Input;
using RepairTasksEvolved.Client.Audio;
using RepairTasksEvolved.Client.Minigames;
using RepairTasksEvolved.Client.Minigames.Implementations;
using RepairTasksEvolved.Client.Physics;
using RepairTasksEvolved.Config;
using RepairTasksEvolved.Core;
using RepairTasksEvolved.Minigames;

namespace RepairTasksEvolved.Client.UI
{
    public sealed class CompactOverlayFrame : IDisposable
    {
        public const float GlobalSizeMultiplier = 1.32f;

        private static readonly Color VanillaHeaderIconColor = new Color(169, 186, 178, 255);
        private static readonly Color VanillaHeaderIconHoverColor = Color.White;
        private static readonly Color VanillaHeaderIconPressedColor = new Color(130, 145, 138, 255);
        private static readonly Color VanillaDragHandleColor = new Color(169, 186, 178, 235);
        private static readonly Color VanillaDragHandleLockedColor = new Color(95, 108, 102, 130);
        private static readonly Vector2 TextShadowOffset = new Vector2(1f, 1f);

        private static bool _isPositionLocked;
        private static Vector2? _lockedRelativeCenter;

        private static bool _vanillaSpritesResolved;
        private static Sprite? _cachedDragHandleSprite;
        private static Sprite? _cachedSettingsSprite;
        private static Sprite? _cachedHelpSprite;

        private static readonly Dictionary<GUIFont, float> FontLineHeightCache =
            new Dictionary<GUIFont, float>();

        private static bool _contextMenuReflectionResolved;
        private static MethodInfo? _closeContextMenuMethod;
        private static PropertyInfo? _currentContextMenuProp;
        private static FieldInfo? _currentContextMenuField;

        private static LanguageIdentifier _resolvedLanguage;
        private static string _resolvedResetText = "Reset position";
        private static string _resolvedLockText = "Lock position";
        private static string _resolvedUnlockText = "Unlock position";

        private static readonly Keys[] WatchedKeys =
        {
            Keys.Space, Keys.Enter, Keys.W, Keys.S, Keys.A, Keys.D, Keys.Q, Keys.E, Keys.R,
            Keys.Up, Keys.Down, Keys.Left, Keys.Right,
            Keys.D1, Keys.D2, Keys.D3, Keys.D4
        };

        private readonly RepairSession _session;
        private readonly MinigameDescriptor _descriptor;
        private readonly IRepairMinigame _minigame;
        private readonly MinigameContext _context;
        private readonly string _titleText;
        private readonly string _cancelHintText;
        private readonly string _defaultStatusPattern;

        private readonly GUIFrame _rootFrame;
        private readonly GUIDragHandle _dragHandle;
        private readonly GUIButton _settingsButton;
        private readonly GUIButton _helpButton;
        private readonly GUIFrame _canvasHolder;
        private readonly RepairHelpNoteRenderer _helpNoteRenderer = new RepairHelpNoteRenderer();

        private bool _isHelpNoteOpen;
        private bool _helpNoteResolved;

        private string _statusText = string.Empty;
        private string _cachedDefaultStatusText = string.Empty;
        private int _lastSkillPct = -1;
        private int _lastVibPct = -1;

        private bool _wasLeftDown;
        private bool _isLeftMouseForwarded;
        private bool _wasRightDown;
        private bool _isRightMouseForwarded;
        private bool _wasEscapeDown;
        private bool _contextMenuOpenedBySelf;
        private bool _cursorHiddenByOverlay;
        private Vector2 _appliedCursorOffset;
        private bool _disposed;
        private int _lateralSign = 1;
        private float _lastAppliedUiScale = -1f;
        private int _lastTopBarHeight = -1;

        // Caches de medição de texto do header/footer (evita MeasureString todo frame)
        private GUIFont? _cachedTitleFont;
        private float _cachedTitleInputScale = -1f;
        private float _cachedTitleScale = -1f;
        private float _cachedTitleMaxW = -1f;
        private Vector2 _cachedTitleSize;

        private GUIFont? _cachedFooterFont;
        private float _cachedFooterScale = -1f;
        private Vector2 _cachedHintSize;

        private string? _cachedStatusMeasuredText;
        private float _cachedStatusScale = -1f;
        private float _cachedStatusMaxW = -1f;
        private Vector2 _cachedStatusSize;

        public static float EffectiveDisplayBoost
        {
            get
            {
                float userMult = float.IsFinite(ModSettings.Current.OverlayScaleMultiplier)
                    ? Math.Clamp(ModSettings.Current.OverlayScaleMultiplier, ModSettings.MinOverlayScaleMultiplier, ModSettings.MaxOverlayScaleMultiplier)
                    : ModSettings.DefaultOverlayScaleMultiplier;
                return MinigameContext.DefaultDisplayBoost * GlobalSizeMultiplier * userMult;
            }
        }

        public static float ComputeUiScale(float displayBoost) =>
            Math.Clamp(GUI.Scale, 0.85f, 1.5f) * displayBoost;

        private static float EffectiveScale => ComputeUiScale(EffectiveDisplayBoost);
        private static float VanillaHudScale => Math.Clamp(GUI.Scale, 0.75f, 1.5f);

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
            EnsureVanillaContextTextsResolved();

            _titleText = CrewNoteResolver.GetLocalized(descriptor.TitleLocalizationKey, descriptor.Id.ToString()).ToUpperInvariant();
            _cancelHintText = CrewNoteResolver.GetLocalized("rte.cancel_hint", "RMB / ESC: Cancel");
            _defaultStatusPattern = CrewNoteResolver.GetLocalized("rte.ui.overlay.default_status", "SKL {0}% | VIB {1}%");

            Character? ch = session.Character;
            if (ch != null && ch.AnimController != null)
            {
                _lateralSign = ch.AnimController.Dir >= 0 ? -1 : 1;
            }

            Point size = GetDescriptorPixelSize();
            float uiScale = EffectiveScale;
            GetHeaderAndLayoutMetrics(
                uiScale,
                out int topBarHeight,
                out int handleSize,
                out int handleY,
                out int gearSize,
                out int gearX,
                out int gearY,
                out int canvasTop,
                out int footerHeight,
                out int sidePad);

            _rootFrame = new GUIFrame(new RectTransform(size, GUI.Canvas, Anchor.Center), style: "ItemUI")
            {
                Color = Color.White,
                CanBeFocused = false
            };

            _dragHandle = new GUIDragHandle(
                new RectTransform(new Point(handleSize, handleSize), _rootFrame.RectTransform, Anchor.TopCenter)
                {
                    AbsoluteOffset = new Point(0, handleY)
                },
                _rootFrame.RectTransform,
                style: null)
            {
                Color = Color.Transparent,
                HoverColor = Color.Transparent,
                PressedColor = Color.Transparent,
                OutlineColor = Color.Transparent,
                CanBeFocused = true
            };

            _settingsButton = new GUIButton(
                new RectTransform(new Point(gearSize, gearSize), _rootFrame.RectTransform, Anchor.TopLeft)
                {
                    AbsoluteOffset = new Point(gearX, gearY)
                },
                string.Empty,
                style: null)
            {
                Color = Color.Transparent,
                HoverColor = Color.Transparent,
                PressedColor = Color.Transparent,
                OutlineColor = Color.Transparent,
                ToolTip = TextManager.Get("uigamesettings").Fallback("Settings"),
                OnClicked = (_, __) =>
                {
                    _isHelpNoteOpen = false;
                    OpenVanillaSettingsContextMenu();
                    return true;
                }
            };

            _helpButton = new GUIButton(
                new RectTransform(new Point(gearSize, gearSize), _rootFrame.RectTransform, Anchor.TopRight)
                {
                    AbsoluteOffset = new Point(gearX, gearY)
                },
                string.Empty,
                style: null)
            {
                Color = Color.Transparent,
                HoverColor = Color.Transparent,
                PressedColor = Color.Transparent,
                OutlineColor = Color.Transparent,
                ToolTip = CrewNoteResolver.GetTooltipText(),
                OnClicked = (_, __) =>
                {
                    ToggleHelpNote();
                    return true;
                }
            };

            int canvasWidth = Math.Max(80, size.X - sidePad * 2);
            int canvasHeight = Math.Max(80, size.Y - canvasTop - footerHeight);
            _canvasHolder = new GUIFrame(
                new RectTransform(new Point(canvasWidth, canvasHeight), _rootFrame.RectTransform, Anchor.TopCenter)
                {
                    AbsoluteOffset = new Point(0, canvasTop)
                },
                style: null)
            {
                Color = Color.Transparent,
                OutlineColor = Color.Transparent,
                OutlineThickness = 0,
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
            _lastTopBarHeight = topBarHeight;

            // Captura estado inicial de botões para evitar clique/cancelamento fantasma no frame de abertura.
            _wasLeftDown = IsPrimaryMouseDown();
            _wasRightDown = IsSecondaryMouseDown();
            _wasEscapeDown = PlayerInput.KeyDown(Keys.Escape);

            _minigame.Initialize(_context);
        }

        public void Dispose()
        {
            if (_disposed) return;

            _disposed = true;
            _isHelpNoteOpen = false;
            SetOverlayCursorHidden(false);
            CloseActiveContextMenu();
            GUI.PreventPauseMenuToggle = false;
            _settingsButton.OnClicked = null;
            _helpButton.OnClicked = null;
            _rootFrame.Visible = false;
            _rootFrame.ClearChildren();
            _rootFrame.RectTransform.Parent = null;
            (_minigame as IDisposable)?.Dispose();
        }

        internal static void ResetStaticCaches()
        {
            _vanillaSpritesResolved = false;
            _cachedDragHandleSprite = null;
            _cachedSettingsSprite = null;
            _cachedHelpSprite = null;
            _resolvedLanguage = LanguageIdentifier.None;
            FontLineHeightCache.Clear();
            CrewNoteResolver.ResetCache();
        }

        private void SetOverlayCursorHidden(bool hide)
        {
            if (hide)
            {
                GUI.HideCursor = true;
                _cursorHiddenByOverlay = true;
            }
            else if (_cursorHiddenByOverlay)
            {
                GUI.HideCursor = false;
                _cursorHiddenByOverlay = false;
            }
        }

        private static void GetHeaderAndLayoutMetrics(
            float uiScale,
            out int topBarHeight,
            out int handleSize,
            out int handleY,
            out int gearSize,
            out int gearX,
            out int gearY,
            out int canvasTop,
            out int footerHeight,
            out int sidePad)
        {
            float hudScale = VanillaHudScale;
            GUIComponentStyle? itemUiStyle = GUIStyle.GetComponentStyle("ItemUI");

            topBarHeight = (itemUiStyle != null && itemUiStyle.Padding.Y >= 16f)
                ? (int)MathF.Round(itemUiStyle.Padding.Y)
                : (int)MathF.Round(32f * hudScale);

            handleSize = Math.Max(16, (int)MathF.Round(25f * hudScale));
            handleY = Math.Max(1, (topBarHeight - handleSize) / 2);

            gearSize = Math.Max(14, (int)MathF.Round(20f * hudScale));
            gearX = Math.Max(4, (int)MathF.Round(6f * hudScale));
            gearY = Math.Max(1, (topBarHeight - gearSize) / 2);

            int titleBandHeight = (int)MathF.Round(24f * uiScale);
            canvasTop = topBarHeight + titleBandHeight;
            footerHeight = (int)MathF.Round(25f * uiScale);
            sidePad = (int)MathF.Round(12f * uiScale);
        }

        private void SetOutcome(RepairSessionOutcome outcome)
        {
            _isHelpNoteOpen = false;
            SetOverlayCursorHidden(false);
            CloseActiveContextMenu();
            ResolvedOutcome = outcome;
            GUI.PreventPauseMenuToggle = false;
        }

        private void ToggleHelpNote()
        {
            SetHelpNoteOpen(!_isHelpNoteOpen);
        }

        private void SetHelpNoteOpen(bool open)
        {
            if (_isHelpNoteOpen == open) return;

            if (open)
            {
                CloseActiveContextMenu();
                if (!_helpNoteResolved)
                {
                    RepairHelpNoteContent content = CrewNoteResolver.BuildForSession(_session, _descriptor);
                    _helpNoteRenderer.SetContent(content);
                    _helpNoteResolved = true;
                }
                _isHelpNoteOpen = true;
                _context.Audio.PlayWireSnap();
            }
            else
            {
                _isHelpNoteOpen = false;
                _context.Audio.PlaySwitchToggle();
            }
        }

        private static bool IsPrimaryMouseDown()
        {
            if (GameMain.Instance != null && !GameMain.Instance.IsActive) return false;

            return PlayerInput.PrimaryMouseButtonDown() ||
                   Mouse.GetState().LeftButton == ButtonState.Pressed;
        }

        private static bool IsSecondaryMouseDown()
        {
            if (GameMain.Instance != null && !GameMain.Instance.IsActive) return false;

            return PlayerInput.SecondaryMouseButtonDown() ||
                   Mouse.GetState().RightButton == ButtonState.Pressed;
        }

        private static void EnsureVanillaContextTextsResolved()
        {
            LanguageIdentifier currentLang = GameSettings.CurrentConfig.Language;
            if (_resolvedLanguage == currentLang && _resolvedLanguage != LanguageIdentifier.None) return;
            _resolvedLanguage = currentLang;

            _resolvedResetText = TryGetDirectText("item.resetuiposition", "resetuiposition", "resetposition") ?? "Reset position";
            _resolvedLockText = TryGetDirectText("item.lockuiposition", "lockuiposition", "lockposition") ?? "Lock position";
            _resolvedUnlockText = TryGetDirectText("item.unlockuiposition", "unlockuiposition", "unlockposition") ?? "Unlock position";
        }

        private static string? TryGetDirectText(params string[] keys)
        {
            for (int i = 0; i < keys.Length; i++)
            {
                Identifier id = keys[i].ToIdentifier();
                LocalizedString loc = TextManager.Get(id);
                string val = loc.Value;
                if (loc.Loaded && !string.IsNullOrWhiteSpace(val) && !val.Equals(keys[i], StringComparison.OrdinalIgnoreCase))
                {
                    return val;
                }
            }
            return null;
        }

        private static void EnsureVanillaSpritesResolved()
        {
            if (_vanillaSpritesResolved &&
                (_cachedDragHandleSprite == null || (_cachedDragHandleSprite.Texture != null && !_cachedDragHandleSprite.Texture.IsDisposed)) &&
                (_cachedSettingsSprite == null || (_cachedSettingsSprite.Texture != null && !_cachedSettingsSprite.Texture.IsDisposed)) &&
                (_cachedHelpSprite == null || (_cachedHelpSprite.Texture != null && !_cachedHelpSprite.Texture.IsDisposed)))
            {
                return;
            }

            _vanillaSpritesResolved = true;
            _cachedDragHandleSprite = MinigameRenderHelpers.GetStyleSprite("GUIDragIndicatorHorizontal")
                                   ?? MinigameRenderHelpers.GetStyleSprite("GUIDragIndicator");
            _cachedSettingsSprite = MinigameRenderHelpers.GetStyleSprite("GUIButtonSettings");
            _cachedHelpSprite = MinigameRenderHelpers.GetStyleSprite("HelpIcon")
                             ?? MinigameRenderHelpers.GetStyleSprite("GUIButtonInfo");
        }

        private void CloseActiveContextMenu()
        {
            if (!_contextMenuOpenedBySelf) return;

            _contextMenuOpenedBySelf = false;
            if (GUIContextMenu.CurrentContextMenu == null) return;

            try
            {
                if (!_contextMenuReflectionResolved)
                {
                    const BindingFlags flags = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static;
                    _closeContextMenuMethod = typeof(GUIContextMenu).GetMethod("CloseContextMenu", flags, null, Type.EmptyTypes, null);
                    _currentContextMenuProp = typeof(GUIContextMenu).GetProperty("CurrentContextMenu", flags);
                    _currentContextMenuField = typeof(GUIContextMenu).GetField("<CurrentContextMenu>k__BackingField", flags)
                        ?? typeof(GUIContextMenu).GetField("currentContextMenu", flags);
                    _contextMenuReflectionResolved = true;
                }

                if (_closeContextMenuMethod != null)
                {
                    _closeContextMenuMethod.Invoke(null, null);
                    return;
                }

                if (_currentContextMenuProp != null && _currentContextMenuProp.CanWrite)
                {
                    _currentContextMenuProp.SetValue(null, null);
                    return;
                }

                _currentContextMenuField?.SetValue(null, null);
            }
            catch (Exception ex)
            {
                ModLog.Warn($"Failed to close GUIContextMenu cleanly: {ex.Message}");
            }
        }

        private static GUIComponent? FindHoveredContextMenuChild(GUIComponent root, Point mousePt)
        {
            GUIComponent? deepest = null;
            foreach (GUIComponent child in root.Children)
            {
                if (child == null || !child.Visible || child is GUIScissorComponent || !child.Rect.Contains(mousePt))
                {
                    continue;
                }

                GUIComponent? nested = FindHoveredContextMenuChild(child, mousePt);
                deepest = nested ?? child;
            }
            return deepest;
        }

        public void Update(float deltaTime)
        {
            if (_disposed || ResolvedOutcome.HasValue) return;

            GUI.PreventPauseMenuToggle = true;

            float uiScale = EffectiveScale;
            if (MathF.Abs(uiScale - _lastAppliedUiScale) > 0.001f)
            {
                _lastAppliedUiScale = uiScale;
                Point size = GetDescriptorPixelSize();
                GetHeaderAndLayoutMetrics(
                    uiScale,
                    out int topBarHeight,
                    out int handleSize,
                    out int handleY,
                    out int gearSize,
                    out int gearX,
                    out int gearY,
                    out int canvasTop,
                    out int footerHeight,
                    out int sidePad);

                _lastTopBarHeight = topBarHeight;

                _rootFrame.RectTransform.NonScaledSize = size;
                _dragHandle.RectTransform.NonScaledSize = new Point(handleSize, handleSize);
                _dragHandle.RectTransform.AbsoluteOffset = new Point(0, handleY);

                _settingsButton.RectTransform.NonScaledSize = new Point(gearSize, gearSize);
                _settingsButton.RectTransform.AbsoluteOffset = new Point(gearX, gearY);

                _helpButton.RectTransform.NonScaledSize = new Point(gearSize, gearSize);
                _helpButton.RectTransform.AbsoluteOffset = new Point(gearX, gearY);
                _helpNoteRenderer.InvalidateLayout();

                _canvasHolder.RectTransform.AbsoluteOffset = new Point(0, canvasTop);
                _canvasHolder.RectTransform.NonScaledSize = new Point(
                    Math.Max(80, size.X - sidePad * 2),
                    Math.Max(80, size.Y - canvasTop - footerHeight));
                _canvasHolder.OutlineThickness = 0;
            }

            GUIContextMenu? activeMenu = GUIContextMenu.CurrentContextMenu;
            if (activeMenu == null)
            {
                _contextMenuOpenedBySelf = false;
            }

            _dragHandle.Enabled = !_isPositionLocked && activeMenu == null;
            _rootFrame.AddToGUIUpdateList();

            if (activeMenu != null)
            {
                activeMenu.AddToGUIUpdateList(order: 100);
            }

            bool windowActive = GameMain.Instance == null || GameMain.Instance.IsActive;
            bool textInputFocused = GUI.KeyboardDispatcher?.Subscriber != null;
            Vector2 rawMousePos = PlayerInput.MousePosition;
            Point rawMousePt = new Point((int)rawMousePos.X, (int)rawMousePos.Y);

            if (_isHelpNoteOpen)
            {
                _helpNoteRenderer.EnsureLayout(_rootFrame.Rect, uiScale);
            }
            bool mouseOnHelpNote = _isHelpNoteOpen && _helpNoteRenderer.Contains(rawMousePt);

            if (activeMenu != null && activeMenu.Rect.Contains(rawMousePt))
            {
                GUI.MouseOn = FindHoveredContextMenuChild(activeMenu, rawMousePt) ?? activeMenu;
            }
            else if (activeMenu == null && (_rootFrame.Rect.Contains(rawMousePt) || mouseOnHelpNote || GUI.IsMouseOn(_dragHandle)))
            {
                if (_settingsButton.Rect.Contains(rawMousePt))
                {
                    GUI.MouseOn = _settingsButton;
                }
                else if (_helpButton.Rect.Contains(rawMousePt))
                {
                    GUI.MouseOn = _helpButton;
                }
                else if (_dragHandle.Rect.Contains(rawMousePt))
                {
                    GUI.MouseOn = _dragHandle;
                }
                else if (GUI.MouseOn == null || !GUI.MouseOn.IsChildOf(_rootFrame))
                {
                    GUI.MouseOn = _rootFrame;
                }
            }

            Rectangle canvasRect = GetCanvasRect();
            RepairMinigameBase? minigameBase = _minigame as RepairMinigameBase;
            bool inOutcomeTransition = minigameBase?.ActiveTransitionOutcome.HasValue == true;
            if (inOutcomeTransition && _isHelpNoteOpen)
            {
                _isHelpNoteOpen = false;
                mouseOnHelpNote = false;
            }

            // Perturbação física do cursor causada por aceleração e impactos do submarino (somente na área do minigame).
            bool onHeaderControl = _dragHandle.Rect.Contains(rawMousePt) ||
                                   _settingsButton.Rect.Contains(rawMousePt) ||
                                   _helpButton.Rect.Contains(rawMousePt) ||
                                   mouseOnHelpNote;
            bool applyMotionToCursor = activeMenu == null &&
                                       !inOutcomeTransition &&
                                       !onHeaderControl &&
                                       (canvasRect.Contains(rawMousePt) || _isLeftMouseForwarded || _isRightMouseForwarded);

            Vector2 targetCursorOffset = applyMotionToCursor
                ? _context.MotionTracker.GetCursorOffsetPixels(_descriptor.MotionSensitivity, _context.EffectiveSkillFactor, EffectiveScale)
                : Vector2.Zero;
            float blendAlpha = 1f - MathF.Exp(-22f * Math.Clamp(deltaTime, 0f, 0.1f));
            _appliedCursorOffset = Vector2.Lerp(_appliedCursorOffset, targetCursorOffset, blendAlpha);
            if (_appliedCursorOffset.LengthSquared() < 0.01f && targetCursorOffset == Vector2.Zero)
            {
                _appliedCursorOffset = Vector2.Zero;
            }

            Vector2 mousePos = ComputeEffectiveMousePosition(rawMousePos);

            if (!inOutcomeTransition)
            {
                bool rightDown = IsSecondaryMouseDown();
                if (rightDown && !_wasRightDown)
                {
                    _wasRightDown = true;
                    if (activeMenu != null)
                    {
                        CloseActiveContextMenu();
                    }
                    else if (mouseOnHelpNote)
                    {
                        SetHelpNoteOpen(false);
                    }
                    else if (_minigame.ShouldCloseOnRightClick(_rootFrame.Rect, canvasRect, rawMousePos))
                    {
                        SetOutcome(RepairSessionOutcome.Cancelled);
                        return;
                    }
                    else if (!onHeaderControl && canvasRect.Contains(rawMousePt))
                    {
                        _isRightMouseForwarded = true;
                        _minigame.OnMouseDown(MinigameMouseButton.Right, mousePos, canvasRect);
                    }
                }
                else if (!rightDown && _wasRightDown)
                {
                    if (_isRightMouseForwarded)
                    {
                        _isRightMouseForwarded = false;
                        Vector2 clampedPos = new Vector2(
                            Math.Clamp(mousePos.X, canvasRect.Left, canvasRect.Right),
                            Math.Clamp(mousePos.Y, canvasRect.Top, canvasRect.Bottom));
                        _minigame.OnMouseUp(MinigameMouseButton.Right, clampedPos, canvasRect);
                    }
                }
                _wasRightDown = rightDown;

                bool escDown = windowActive && !textInputFocused && PlayerInput.KeyDown(Keys.Escape);
                if (escDown && !_wasEscapeDown)
                {
                    _wasEscapeDown = true;
                    if (activeMenu != null)
                    {
                        CloseActiveContextMenu();
                    }
                    else if (_isHelpNoteOpen)
                    {
                        SetHelpNoteOpen(false);
                    }
                    else
                    {
                        SetOutcome(RepairSessionOutcome.Cancelled);
                        return;
                    }
                }
                _wasEscapeDown = escDown;

                bool leftDown = IsPrimaryMouseDown();
                if (leftDown && !_wasLeftDown)
                {
                    if (activeMenu == null && mouseOnHelpNote)
                    {
                        if (_helpNoteRenderer.IsCloseButtonHit(rawMousePt))
                        {
                            SetHelpNoteOpen(false);
                        }
                    }
                    else if (activeMenu == null && !onHeaderControl && canvasRect.Contains(rawMousePt))
                    {
                        _isLeftMouseForwarded = true;
                        _minigame.OnMouseDown(MinigameMouseButton.Left, mousePos, canvasRect);
                    }
                }
                else if (!leftDown && _wasLeftDown)
                {
                    if (_isLeftMouseForwarded)
                    {
                        _isLeftMouseForwarded = false;
                        Vector2 clampedPos = new Vector2(
                            Math.Clamp(mousePos.X, canvasRect.Left, canvasRect.Right),
                            Math.Clamp(mousePos.Y, canvasRect.Top, canvasRect.Bottom));
                        _minigame.OnMouseUp(MinigameMouseButton.Left, clampedPos, canvasRect);
                    }
                }
                _wasLeftDown = leftDown;

                int scrollDelta = windowActive ? PlayerInput.ScrollWheelSpeed : 0;
                if (scrollDelta != 0 && activeMenu == null && _rootFrame.Rect.Contains(rawMousePt))
                {
                    _minigame.OnMouseScroll(scrollDelta, mousePos, canvasRect);
                }

                if (windowActive && !textInputFocused && activeMenu == null)
                {
                    DispatchActionKeys();
                }
            }

            _minigame.Update(deltaTime, canvasRect, mousePos);
            minigameBase?.TickOutcomeTransition(deltaTime);

            if (!string.IsNullOrEmpty(_minigame.StatusReadout))
            {
                _statusText = _minigame.StatusReadout;
            }
            else
            {
                int skillPct = (int)(_context.EffectiveSkillFactor * 100f);
                int vibPct = (int)(_context.SubmarineInstability * 100f);
                if (skillPct != _lastSkillPct || vibPct != _lastVibPct)
                {
                    _lastSkillPct = skillPct;
                    _lastVibPct = vibPct;
                    try
                    {
                        _cachedDefaultStatusText = string.Format(System.Globalization.CultureInfo.InvariantCulture, _defaultStatusPattern, skillPct, vibPct);
                    }
                    catch (FormatException)
                    {
                        _cachedDefaultStatusText = $"SKL {skillPct}% | VIB {vibPct}%";
                    }
                }
                _statusText = _cachedDefaultStatusText;
            }

            if (_minigame.PendingOutcome.HasValue)
            {
                SetOutcome(_minigame.PendingOutcome.Value);
                return;
            }

            bool minigameHidesCursor = activeMenu == null &&
                (_minigame as RepairMinigameBase)?.ShouldHideDefaultCursor(canvasRect, mousePos) == true;
            bool cursorPerturbed = activeMenu == null && _appliedCursorOffset.LengthSquared() > 0.04f;
            SetOverlayCursorHidden(minigameHidesCursor || cursorPerturbed);
        }

        public void Draw(SpriteBatch spriteBatch)
        {
            if (_disposed) return;

            _rootFrame.DrawManually(spriteBatch);

            DrawHeaderIcons(spriteBatch);
            DrawTitleAndFooter(spriteBatch);

            Rectangle canvasRect = GetCanvasRect();
            Vector2 rawMousePos = PlayerInput.MousePosition;
            Vector2 mousePos = ComputeEffectiveMousePosition(rawMousePos);
            _minigame.Draw(spriteBatch, canvasRect, mousePos);

            if (_minigame is RepairMinigameBase mgBase && mgBase.OverlayFeedbackOutcome.HasValue)
            {
                DrawOutcomeTransitionOverlay(spriteBatch, canvasRect, mgBase.OverlayFeedbackOutcome.Value, mgBase.OverlayFeedbackProgress, mgBase.OutcomeBannerText);
            }

            if (_isHelpNoteOpen)
            {
                _helpNoteRenderer.Draw(spriteBatch, _rootFrame.Rect, EffectiveScale, rawMousePos);
            }

            GUIContextMenu? activeMenu = GUIContextMenu.CurrentContextMenu;
            bool hasContextMenu = activeMenu != null;
            if (hasContextMenu)
            {
                Rectangle prevScissor = spriteBatch.GraphicsDevice.ScissorRectangle;
                Rectangle fullScreen = new Rectangle(0, 0, GameMain.GraphicsWidth, GameMain.GraphicsHeight);
                spriteBatch.GraphicsDevice.ScissorRectangle = fullScreen;
                try
                {
                    activeMenu!.DrawManually(spriteBatch, alsoChildren: true);
                }
                finally
                {
                    spriteBatch.GraphicsDevice.ScissorRectangle = prevScissor;
                }
            }

            bool hideVanillaCursor = !hasContextMenu &&
                (_minigame as RepairMinigameBase)?.ShouldHideDefaultCursor(canvasRect, mousePos) == true;

            if (!hideVanillaCursor)
            {
                if (!hasContextMenu && _appliedCursorOffset.LengthSquared() > 0.04f)
                {
                    DrawPerturbedNativeCursor(spriteBatch, mousePos);
                }
                else
                {
                    GUI.DrawCursor(spriteBatch);
                }
            }
        }

        private Vector2 ComputeEffectiveMousePosition(Vector2 rawMousePos)
        {
            if (_appliedCursorOffset == Vector2.Zero) return rawMousePos;
            return new Vector2(
                Math.Clamp(rawMousePos.X + _appliedCursorOffset.X, 0f, Math.Max(1f, GameMain.GraphicsWidth - 1f)),
                Math.Clamp(rawMousePos.Y + _appliedCursorOffset.Y, 0f, Math.Max(1f, GameMain.GraphicsHeight - 1f)));
        }

        private static void DrawPerturbedNativeCursor(SpriteBatch spriteBatch, Vector2 cursorPosition)
        {
            // Espelha exatamente Barotrauma.GUI.DrawCursor: GUIStyle.CursorSprite[GUI.MouseCursor] com escala GUI.Scale / 1.5f.
            Sprite? cursorSprite = GUIStyle.CursorSprite?[GUI.MouseCursor] ?? GUIStyle.CursorSprite?[CursorState.Default];
            if (cursorSprite != null)
            {
                cursorSprite.Draw(
                    spriteBatch,
                    cursorPosition,
                    Color.White,
                    cursorSprite.Origin,
                    rotate: 0f,
                    scale: GUI.Scale / 1.5f);
                return;
            }

            GUI.DrawCursor(spriteBatch);
        }

        private void DrawOutcomeTransitionOverlay(SpriteBatch sb, Rectangle canvasRect, RepairSessionOutcome outcome, float progress, string? customLabel = null)
        {
            float p = Math.Clamp(progress, 0f, 1f);
            float u = 1f - p;
            float ease = UiGeometry.EaseOutCubic(p);
            int cornerLen = Math.Max(12, (int)MathF.Round(18f * EffectiveScale));
            int thickness = Math.Max(2, (int)MathF.Round(2f * EffectiveScale));

            if (outcome == RepairSessionOutcome.Success)
            {
                float flashPulse = MathF.Sin(Math.Clamp(p * 1.4f, 0f, 1f) * MathF.PI);
                float settleFade = p > 0.82f ? Math.Clamp((1f - p) / 0.18f, 0f, 1f) : 1f;
                Color green = VanillaUiTheme.NominalGreen;

                // 1. Pulso sutil de iluminação + moldura travada em verde nominal.
                GUI.DrawRectangle(sb, canvasRect, green * (0.12f * flashPulse), isFilled: true);
                GUI.DrawRectangle(sb, canvasRect, green * (0.72f * (0.45f + 0.55f * u)), isFilled: false, thickness: thickness);

                // 2. Varredura luminosa dupla (diagnóstico concluído).
                int scanY = canvasRect.Y + (int)MathF.Round(canvasRect.Height * ease);
                int scanH = Math.Max(2, (int)MathF.Round(3f * EffectiveScale));
                int trailH = Math.Max(8, (int)MathF.Round(22f * EffectiveScale));
                int clampedScanY = Math.Clamp(scanY, canvasRect.Y + 2, canvasRect.Bottom - scanH - 2);
                int trailTop = Math.Max(canvasRect.Y + 2, clampedScanY - trailH);
                if (clampedScanY > trailTop)
                {
                    GUI.DrawRectangle(sb, new Rectangle(canvasRect.X + 2, trailTop, Math.Max(4, canvasRect.Width - 4), clampedScanY - trailTop), green * (0.14f * u), isFilled: true);
                }
                GUI.DrawRectangle(sb, new Rectangle(canvasRect.X + 2, clampedScanY, Math.Max(4, canvasRect.Width - 4), scanH), green * (0.75f * u), isFilled: true);

                // 3. Cantoneiras mecânicas deslizando para travar nos 4 cantos.
                int insetSlide = (int)MathF.Round((1f - UiGeometry.EaseOutCubic(Math.Clamp(p * 2.6f, 0f, 1f))) * 8f * EffectiveScale);
                var lockRect = new Rectangle(
                    canvasRect.X + insetSlide,
                    canvasRect.Y + insetSlide,
                    Math.Max(16, canvasRect.Width - insetSlide * 2),
                    Math.Max(16, canvasRect.Height - insetSlide * 2));
                DrawCornerBrackets(sb, lockRect, cornerLen, thickness, green * (0.92f * settleFade));

                // 4. Selo industrial discreto centralizado (LED verde aceso + texto de confirmação).
                float bannerAlpha = UiGeometry.EaseOutCubic(Math.Clamp(p * 4.2f, 0f, 1f)) * settleFade;
                string okLabel = !string.IsNullOrWhiteSpace(customLabel)
                    ? customLabel!
                    : CrewNoteResolver.GetLocalized("rte.ui.outcome.verified", "REPAIR VERIFIED");
                DrawOutcomeBanner(sb, canvasRect, okLabel, green, "IndicatorLightGreen", bannerAlpha);
                return;
            }

            float strobe = 0.55f + 0.45f * MathF.Sin(p * MathF.PI * 5f);
            Color red = VanillaUiTheme.CriticalRed;
            GUI.DrawRectangle(sb, canvasRect, red * (0.16f * u * strobe), isFilled: true);
            GUI.DrawRectangle(sb, canvasRect, red * (0.78f * (0.35f + 0.65f * strobe) * Math.Max(0.25f, u)), isFilled: false, thickness: thickness);
            DrawCornerBrackets(sb, canvasRect, cornerLen, thickness, red * (0.92f * strobe));

            float failFade = p > 0.82f ? Math.Clamp((1f - p) / 0.18f, 0f, 1f) : 1f;
            float failAlpha = UiGeometry.EaseOutCubic(Math.Clamp(p * 4.5f, 0f, 1f)) * failFade;
            string failLabel = !string.IsNullOrWhiteSpace(customLabel)
                ? customLabel!
                : CrewNoteResolver.GetLocalized("rte.ui.outcome.fault", "REPAIR FAULT");
            DrawOutcomeBanner(sb, canvasRect, failLabel, red, "IndicatorLightRed", failAlpha);
        }

        private void DrawOutcomeBanner(SpriteBatch sb, Rectangle canvasRect, string text, Color accent, string indicatorStyle, float alpha)
        {
            if (alpha <= 0.02f || string.IsNullOrEmpty(text)) return;

            int ledSize = Math.Max(12, (int)MathF.Round(15f * EffectiveScale));
            int gap = Math.Max(5, (int)MathF.Round(6f * EffectiveScale));
            int padX = Math.Max(10, (int)MathF.Round(12f * EffectiveScale));
            int padY = Math.Max(5, (int)MathF.Round(6f * EffectiveScale));

            float maxTextW = Math.Max(40f, canvasRect.Width * 0.80f - ledSize - gap);
            string upper = text.ToUpperInvariant();
            Vector2 textSz = VanillaUiTheme.MeasureText(upper, UiFontRole.Section, EffectiveScale, maxTextW);

            int boxW = Math.Min(canvasRect.Width - 16, padX * 2 + ledSize + gap + (int)MathF.Ceiling(textSz.X));
            int boxH = Math.Max(ledSize + padY * 2, (int)MathF.Ceiling(textSz.Y) + padY * 2);
            var box = new Rectangle(canvasRect.Center.X - boxW / 2, canvasRect.Center.Y - boxH / 2, boxW, boxH);

            GUI.DrawRectangle(sb, box, VanillaUiTheme.PanelSurface * (0.90f * alpha), isFilled: true);
            GUI.DrawRectangle(sb, box, accent * (0.85f * alpha), isFilled: false, thickness: 1);

            var ledRect = new Rectangle(box.X + padX, box.Center.Y - ledSize / 2, ledSize, ledSize);
            if (!MinigameRenderHelpers.DrawStyleSpriteFit(sb, indicatorStyle, ledRect, GUIComponent.ComponentState.Selected, Color.White * alpha))
            {
                MinigameRenderHelpers.DrawStatusLed(sb, ledRect.Center.ToVector2(), ledSize * 0.35f, accent * alpha, lit: true);
            }

            VanillaUiTheme.DrawLeftText(
                sb, upper,
                new Vector2(ledRect.Right + gap, box.Center.Y - textSz.Y * 0.5f),
                VanillaUiTheme.TextBright * alpha,
                UiFontRole.Section, EffectiveScale, maxTextW, shadow: true);
        }

        private static void DrawCornerBrackets(SpriteBatch sb, Rectangle rect, int len, int thick, Color color)
        {
            int l = Math.Min(len, Math.Min(rect.Width / 3, rect.Height / 3));
            if (l <= 2) return;
            int t = Math.Max(1, thick);
            // TL
            GUI.DrawRectangle(sb, new Rectangle(rect.X, rect.Y, l, t), color, true);
            GUI.DrawRectangle(sb, new Rectangle(rect.X, rect.Y, t, l), color, true);
            // TR
            GUI.DrawRectangle(sb, new Rectangle(rect.Right - l, rect.Y, l, t), color, true);
            GUI.DrawRectangle(sb, new Rectangle(rect.Right - t, rect.Y, t, l), color, true);
            // BL
            GUI.DrawRectangle(sb, new Rectangle(rect.X, rect.Bottom - t, l, t), color, true);
            GUI.DrawRectangle(sb, new Rectangle(rect.X, rect.Bottom - l, t, l), color, true);
            // BR
            GUI.DrawRectangle(sb, new Rectangle(rect.Right - l, rect.Bottom - t, l, t), color, true);
            GUI.DrawRectangle(sb, new Rectangle(rect.Right - t, rect.Bottom - l, t, l), color, true);
        }

        internal static GUIFont? SelectNativeFontForHeight(float desiredPixelHeight, out float drawScale)
        {
            GUIFont? chosen = null;
            float chosenHeight = 0f;

            if (EvaluateFontCandidate(GUIStyle.SmallFont, desiredPixelHeight, ref chosen, ref chosenHeight))
            {
                drawScale = Math.Clamp(desiredPixelHeight / chosenHeight, 0.45f, 1.02f);
                return chosen;
            }
            if (EvaluateFontCandidate(GUIStyle.Font, desiredPixelHeight, ref chosen, ref chosenHeight))
            {
                drawScale = Math.Clamp(desiredPixelHeight / chosenHeight, 0.45f, 1.02f);
                return chosen;
            }
            if (EvaluateFontCandidate(GUIStyle.SubHeadingFont, desiredPixelHeight, ref chosen, ref chosenHeight))
            {
                drawScale = Math.Clamp(desiredPixelHeight / chosenHeight, 0.45f, 1.02f);
                return chosen;
            }
            EvaluateFontCandidate(GUIStyle.LargeFont, desiredPixelHeight, ref chosen, ref chosenHeight);

            if (chosen == null || chosenHeight <= 1f)
            {
                drawScale = 1f;
                return GUIStyle.Font ?? GUIStyle.SmallFont;
            }

            drawScale = Math.Clamp(desiredPixelHeight / chosenHeight, 0.45f, 1.02f);
            return chosen;
        }

        internal static float GetCachedFontLineHeight(GUIFont font)
        {
            if (FontLineHeightCache.TryGetValue(font, out float cached)) return cached;

            float height = font.MeasureString("Ag").Y;
            if (height > 1f)
            {
                FontLineHeightCache[font] = height;
            }
            return height;
        }

        private static bool EvaluateFontCandidate(
            GUIFont? candidate,
            float desiredPixelHeight,
            ref GUIFont? chosen,
            ref float chosenHeight)
        {
            if (candidate == null) return false;

            float nativeHeight = GetCachedFontLineHeight(candidate);
            if (nativeHeight <= 1f) return false;

            if (chosen == null || nativeHeight > chosenHeight)
            {
                chosen = candidate;
                chosenHeight = nativeHeight;
            }

            return nativeHeight >= desiredPixelHeight * 0.96f;
        }

        private void DrawHeaderIcons(SpriteBatch sb)
        {
            Vector2 mousePos = PlayerInput.MousePosition;
            bool leftDown = IsPrimaryMouseDown();

            Rectangle sr = _settingsButton.Rect;
            bool gearHovered = sr.Contains(mousePos);
            Color gearTint = gearHovered
                ? (leftDown ? VanillaHeaderIconPressedColor : VanillaHeaderIconHoverColor)
                : VanillaHeaderIconColor;

            if (_cachedSettingsSprite != null)
            {
                float fitScale = Math.Min(
                    (float)sr.Width / Math.Max(1f, _cachedSettingsSprite.size.X),
                    (float)sr.Height / Math.Max(1f, _cachedSettingsSprite.size.Y));
                _cachedSettingsSprite.Draw(
                    sb,
                    sr.Center.ToVector2(),
                    gearTint,
                    _cachedSettingsSprite.Origin,
                    rotate: 0f,
                    scale: fitScale);
            }
            else
            {
                Vector2 c = sr.Center.ToVector2();
                float rHub = Math.Max(4f, sr.Width * 0.24f);
                int hubDia = (int)MathF.Round(rHub * 2f);
                GUI.DrawRectangle(sb, new Rectangle((int)(c.X - rHub), (int)(c.Y - rHub), hubDia, hubDia), gearTint, isFilled: true);
                for (int i = 0; i < 8; i++)
                {
                    float ang = i * (MathHelper.TwoPi / 8f);
                    Vector2 dir = new Vector2(MathF.Cos(ang), MathF.Sin(ang));
                    GUI.DrawLine(sb, c + dir * (rHub * 0.6f), c + dir * (rHub * 1.45f), gearTint, 3);
                }
                int hole = Math.Max(4, (int)MathF.Round(rHub * 0.85f));
                GUI.DrawRectangle(sb, new Rectangle((int)(c.X - hole * 0.5f), (int)(c.Y - hole * 0.5f), hole, hole), new Color(24, 32, 28, 255), isFilled: true);
            }

            Rectangle hr = _helpButton.Rect;
            bool helpHovered = hr.Contains(mousePos);
            Color helpTint = helpHovered
                ? (leftDown ? VanillaHeaderIconPressedColor : VanillaHeaderIconHoverColor)
                : (_isHelpNoteOpen ? VanillaHeaderIconHoverColor : VanillaHeaderIconColor);

            if (_cachedHelpSprite != null)
            {
                float fitScale = Math.Min(
                    (float)hr.Width / Math.Max(1f, _cachedHelpSprite.size.X),
                    (float)hr.Height / Math.Max(1f, _cachedHelpSprite.size.Y));
                _cachedHelpSprite.Draw(
                    sb,
                    hr.Center.ToVector2(),
                    helpTint,
                    _cachedHelpSprite.Origin,
                    rotate: 0f,
                    scale: fitScale);
            }
            else
            {
                VanillaUiTheme.DrawCenteredText(sb, "?", hr.Center.ToVector2(), helpTint, UiFontRole.Body, EffectiveScale, hr.Width, shadow: true);
            }

            Rectangle dr = _dragHandle.Rect;
            bool dragHovered = dr.Contains(mousePos) && !gearHovered && !helpHovered;
            Color gripTint = _isPositionLocked
                ? VanillaDragHandleLockedColor
                : (dragHovered ? VanillaHeaderIconHoverColor : VanillaDragHandleColor);

            if (_cachedDragHandleSprite != null)
            {
                float fitScale = Math.Min(
                    (float)dr.Width / Math.Max(1f, _cachedDragHandleSprite.size.X),
                    (float)dr.Height / Math.Max(1f, _cachedDragHandleSprite.size.Y));
                _cachedDragHandleSprite.Draw(
                    sb,
                    dr.Center.ToVector2(),
                    gripTint,
                    _cachedDragHandleSprite.Origin,
                    rotate: 0f,
                    scale: fitScale);
            }
            else
            {
                float centerX = dr.Center.X;
                float centerY = dr.Center.Y;
                for (int row = 0; row < 2; row++)
                {
                    int dy = (int)MathF.Round(centerY + (row == 0 ? -3f : 3f));
                    for (int col = -1; col <= 1; col++)
                    {
                        int dx = (int)MathF.Round(centerX + col * 5f);
                        GUI.DrawRectangle(sb, new Rectangle(dx - 1, dy - 1, 3, 3), gripTint, isFilled: true);
                    }
                }
            }
        }

        private void DrawTitleAndFooter(SpriteBatch sb)
        {
            Rectangle rootRect = _rootFrame.Rect;
            Rectangle canvasRect = _canvasHolder.Rect;

            GUIFont? baseSubHeading = GUIStyle.SubHeadingFont ?? GUIStyle.LargeFont ?? GUIStyle.Font;
            if (baseSubHeading != null && !string.IsNullOrEmpty(_titleText))
            {
                float legacyScale = Math.Clamp(GUI.Scale, 0.85f, 1.35f) * GlobalSizeMultiplier;
                float desiredHeight = GetCachedFontLineHeight(baseSubHeading) * legacyScale;
                GUIFont? titleFont = SelectNativeFontForHeight(desiredHeight, out float scale);

                if (titleFont != null)
                {
                    float maxTitleW = rootRect.Width * 0.90f;
                    if (!ReferenceEquals(_cachedTitleFont, titleFont) ||
                        MathF.Abs(_cachedTitleInputScale - scale) > 0.001f ||
                        MathF.Abs(_cachedTitleMaxW - maxTitleW) > 0.5f)
                    {
                        Vector2 measured = titleFont.MeasureString(_titleText) * scale;
                        float fitScale = scale;
                        if (measured.X > maxTitleW && measured.X > 1f)
                        {
                            fitScale *= maxTitleW / measured.X;
                            measured = titleFont.MeasureString(_titleText) * fitScale;
                        }
                        _cachedTitleFont = titleFont;
                        _cachedTitleInputScale = scale;
                        _cachedTitleMaxW = maxTitleW;
                        _cachedTitleScale = fitScale;
                        _cachedTitleSize = measured;
                    }

                    int topBarBottom = rootRect.Top + Math.Max(20, _lastTopBarHeight);
                    float titleCenterY = (topBarBottom + canvasRect.Top) * 0.5f;
                    Vector2 titlePos = new Vector2(
                        MathF.Round(rootRect.Center.X - _cachedTitleSize.X * 0.5f),
                        MathF.Round(titleCenterY - _cachedTitleSize.Y * 0.5f));

                    titleFont.DrawString(sb, _titleText, titlePos + TextShadowOffset, Color.Black * 0.75f, 0f, Vector2.Zero, _cachedTitleScale, SpriteEffects.None, 0f);
                    titleFont.DrawString(sb, _titleText, titlePos, MinigameRenderHelpers.HeadingVanilla, 0f, Vector2.Zero, _cachedTitleScale, SpriteEffects.None, 0f);
                }
            }

            GUIFont? baseSmall = GUIStyle.SmallFont ?? GUIStyle.Font;
            if (baseSmall != null)
            {
                float desiredFooterHeight = GetCachedFontLineHeight(baseSmall) * (0.68f * EffectiveScale);
                GUIFont? footerFont = SelectNativeFontForHeight(desiredFooterHeight, out float footerScale);

                if (footerFont != null)
                {
                    float hintScale = footerScale * 0.92f;
                    bool footerFontChanged = !ReferenceEquals(_cachedFooterFont, footerFont) ||
                                             MathF.Abs(_cachedFooterScale - footerScale) > 0.001f;
                    if (footerFontChanged)
                    {
                        _cachedFooterFont = footerFont;
                        _cachedFooterScale = footerScale;
                        _cachedHintSize = string.IsNullOrEmpty(_cancelHintText)
                            ? Vector2.Zero
                            : footerFont.MeasureString(_cancelHintText) * hintScale;
                        _cachedStatusMeasuredText = null;
                    }

                    // Alinha ambos os textos exatamente às bordas laterais do canvas e com respiro inferior limpo.
                    float footerBottomSafe = rootRect.Bottom - MathF.Round(3f * EffectiveScale);
                    float footerCenterY = (canvasRect.Bottom + footerBottomSafe) * 0.5f;
                    float leftX = canvasRect.Left + MathF.Round(2f * EffectiveScale);
                    float rightX = canvasRect.Right - MathF.Round(2f * EffectiveScale);

                    float hintWidth = _cachedHintSize.X;
                    if (!string.IsNullOrEmpty(_cancelHintText))
                    {
                        Vector2 hPos = new Vector2(
                            MathF.Round(rightX - _cachedHintSize.X),
                            MathF.Round(footerCenterY - _cachedHintSize.Y * 0.5f));
                        footerFont.DrawString(sb, _cancelHintText, hPos + TextShadowOffset, Color.Black * 0.65f, 0f, Vector2.Zero, hintScale, SpriteEffects.None, 0f);
                        footerFont.DrawString(sb, _cancelHintText, hPos, VanillaUiTheme.TextDim, 0f, Vector2.Zero, hintScale, SpriteEffects.None, 0f);
                    }

                    if (!string.IsNullOrEmpty(_statusText))
                    {
                        float maxStatusW = Math.Max(40f, (rightX - leftX) - hintWidth - 12f * EffectiveScale);
                        if (!string.Equals(_cachedStatusMeasuredText, _statusText, StringComparison.Ordinal) ||
                            MathF.Abs(_cachedStatusMaxW - maxStatusW) > 0.5f)
                        {
                            float statusScale = footerScale;
                            Vector2 sSize = footerFont.MeasureString(_statusText) * statusScale;
                            if (sSize.X > maxStatusW && sSize.X > 1f)
                            {
                                statusScale *= maxStatusW / sSize.X;
                                sSize = footerFont.MeasureString(_statusText) * statusScale;
                            }
                            _cachedStatusMeasuredText = _statusText;
                            _cachedStatusMaxW = maxStatusW;
                            _cachedStatusScale = statusScale;
                            _cachedStatusSize = sSize;
                        }

                        Vector2 sPos = new Vector2(
                            MathF.Round(leftX),
                            MathF.Round(footerCenterY - _cachedStatusSize.Y * 0.5f));
                        footerFont.DrawString(sb, _statusText, sPos + TextShadowOffset, Color.Black * 0.65f, 0f, Vector2.Zero, _cachedStatusScale, SpriteEffects.None, 0f);
                        footerFont.DrawString(sb, _statusText, sPos, VanillaUiTheme.TextNormal, 0f, Vector2.Zero, _cachedStatusScale, SpriteEffects.None, 0f);
                    }
                }
            }
        }

        private void OpenVanillaSettingsContextMenu()
        {
            EnsureVanillaContextTextsResolved();

            LocalizedString resetLabel = _resolvedResetText;
            LocalizedString lockLabel = _isPositionLocked ? _resolvedUnlockText : _resolvedLockText;

            GUIContextMenu.CreateContextMenu(
                new ContextMenuOption(resetLabel, isEnabled: true, onSelected: () =>
                {
                    _isPositionLocked = false;
                    _lockedRelativeCenter = null;
                    ResetToDefaultPosition();
                }),
                new ContextMenuOption(lockLabel, isEnabled: true, onSelected: () =>
                {
                    _isPositionLocked = !_isPositionLocked;
                    _lockedRelativeCenter = _isPositionLocked ? _rootFrame.RectTransform.RelativeOffset : null;
                })
            );

            _contextMenuOpenedBySelf = GUIContextMenu.CurrentContextMenu != null;
        }

        private void ResetToDefaultPosition()
        {
            _rootFrame.RectTransform.AbsoluteOffset = Point.Zero;
            _rootFrame.RectTransform.RelativeOffset = new Vector2(0.26f * _lateralSign, 0f);
        }

        private Rectangle GetCanvasRect()
        {
            Rectangle r = _canvasHolder.Rect;
            int pad = Math.Max(4, (int)MathF.Round(4f * EffectiveScale));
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
            return new Point((int)MathF.Round(baseW * scale), (int)MathF.Round(baseH * scale));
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
