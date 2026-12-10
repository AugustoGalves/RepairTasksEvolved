#if CLIENT
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Xml.Linq;
using Barotrauma;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Input;
using RepairTasksEvolved.Client.Audio;
using RepairTasksEvolved.Client.Minigames;
using RepairTasksEvolved.Client.Minigames.Implementations;
using RepairTasksEvolved.Client.Physics;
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

        private static LanguageIdentifier _resolvedLanguage;
        private static string _resolvedResetText = "Reset position";
        private static string _resolvedLockText = "Lock position";
        private static string _resolvedUnlockText = "Unlock position";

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
        private readonly GUIDragHandle _dragHandle;
        private readonly GUIButton _settingsButton;
        private readonly GUIFrame _canvasHolder;

        private string _statusText = string.Empty;
        private string _cachedDefaultStatusText = string.Empty;
        private int _lastSkillPct = -1;
        private int _lastVibPct = -1;

        private bool _wasLeftDown;
        private bool _isLeftMouseForwarded;
        private bool _wasRightDown;
        private bool _isRightMouseForwarded;
        private bool _wasEscapeDown;
        private int _lateralSign = 1;
        private float _lastAppliedUiScale = -1f;
        private int _lastTopBarHeight = -1;

        public static float EffectiveDisplayBoost => MinigameContext.DefaultDisplayBoost * GlobalSizeMultiplier;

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

            EnsureVanillaSpritesResolved(session.Item);
            EnsureVanillaContextTextsResolved();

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
                    OpenVanillaSettingsContextMenu();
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
                style: "InnerFrame")
            {
                Color = new Color(12, 16, 20, 225),
                OutlineColor = MinigameRenderHelpers.BorderSteel,
                OutlineThickness = Math.Max(1, (int)MathF.Round(uiScale * 0.85f)),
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

            _minigame.Initialize(_context);
        }

        public void Dispose()
        {
            CloseActiveContextMenu();
            GUI.PreventPauseMenuToggle = false;
            (_minigame as IDisposable)?.Dispose();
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
            footerHeight = (int)MathF.Round(22f * uiScale);
            sidePad = (int)MathF.Round(12f * uiScale);
        }

        private void SetOutcome(RepairSessionOutcome outcome)
        {
            CloseActiveContextMenu();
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

        private static bool IsSecondaryMouseDown()
        {
            if (GameMain.Instance != null && !GameMain.Instance.IsActive)
            {
                return false;
            }

            return PlayerInput.SecondaryMouseButtonDown() ||
                   Mouse.GetState().RightButton == ButtonState.Pressed;
        }

        private static void EnsureVanillaContextTextsResolved()
        {
            LanguageIdentifier currentLang = GameSettings.CurrentConfig.Language;
            if (_resolvedLanguage == currentLang && _resolvedLanguage != LanguageIdentifier.None)
            {
                return;
            }
            _resolvedLanguage = currentLang;

            string? resetDirect = TryGetDirectText(
                "resetuiposition", "resetposition", "itemui.resetposition",
                "resetitemuiposition", "ui.resetposition", "hud.resetposition");
            string? lockDirect = TryGetDirectText(
                "lockuiposition", "lockposition", "itemui.lockposition",
                "lockitemuiposition", "ui.lockposition", "hud.lockposition");
            string? unlockDirect = TryGetDirectText(
                "unlockuiposition", "unlockposition", "itemui.unlockposition",
                "unlockitemuiposition", "ui.unlockposition", "hud.unlockposition");

            if (!string.IsNullOrEmpty(resetDirect) &&
                !string.IsNullOrEmpty(lockDirect) &&
                !string.IsNullOrEmpty(unlockDirect))
            {
                _resolvedResetText = resetDirect;
                _resolvedLockText = lockDirect;
                _resolvedUnlockText = unlockDirect;
                return;
            }

            string textsRoot = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Content", "Texts");
            if (!Directory.Exists(textsRoot))
            {
                textsRoot = Path.Combine("Content", "Texts");
            }

            if (Directory.Exists(textsRoot))
            {
                string langName = currentLang.Value.Value;
                var candidateFiles = new List<string>();

                foreach (string file in Directory.EnumerateFiles(textsRoot, "*.xml", SearchOption.AllDirectories))
                {
                    if (file.IndexOf(langName, StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        candidateFiles.Add(file);
                    }
                }

                var englishFiles = Directory.EnumerateFiles(textsRoot, "*English*.xml", SearchOption.AllDirectories).ToList();

                Identifier resetTag = FindTagInXmlFiles(englishFiles, new[] { "Reset position", "Reset UI position" });
                Identifier lockTag = FindTagInXmlFiles(englishFiles, new[] { "Lock position", "Lock UI position" });
                Identifier unlockTag = FindTagInXmlFiles(englishFiles, new[] { "Unlock position", "Unlock UI position" });

                if (!resetTag.IsEmpty)
                {
                    resetDirect ??= TryGetDirectText(resetTag.Value) ?? FindTagValueInXmlFiles(candidateFiles, resetTag);
                }
                if (!lockTag.IsEmpty)
                {
                    lockDirect ??= TryGetDirectText(lockTag.Value) ?? FindTagValueInXmlFiles(candidateFiles, lockTag);
                }
                if (!unlockTag.IsEmpty)
                {
                    unlockDirect ??= TryGetDirectText(unlockTag.Value) ?? FindTagValueInXmlFiles(candidateFiles, unlockTag);
                }
            }

            _resolvedResetText = !string.IsNullOrEmpty(resetDirect) ? resetDirect : "Reset position";
            _resolvedLockText = !string.IsNullOrEmpty(lockDirect) ? lockDirect : "Lock position";
            _resolvedUnlockText = !string.IsNullOrEmpty(unlockDirect) ? unlockDirect : "Unlock position";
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

        private static Identifier FindTagInXmlFiles(IEnumerable<string> files, string[] exactEnglishTexts)
        {
            foreach (string file in files)
            {
                try
                {
                    XDocument doc = XDocument.Load(file);
                    if (doc.Root == null) continue;

                    foreach (XElement elem in doc.Root.Elements())
                    {
                        string text = elem.Value.Trim();
                        if (exactEnglishTexts.Any(t => text.Equals(t, StringComparison.OrdinalIgnoreCase)))
                        {
                            return elem.Name.LocalName.ToIdentifier();
                        }
                    }
                }
                catch
                {
                }
            }
            return Identifier.Empty;
        }

        private static string? FindTagValueInXmlFiles(IEnumerable<string> files, Identifier tag)
        {
            foreach (string file in files)
            {
                try
                {
                    XDocument doc = XDocument.Load(file);
                    if (doc.Root == null) continue;

                    foreach (XElement elem in doc.Root.Elements())
                    {
                        if (elem.Name.LocalName.Equals(tag.Value, StringComparison.OrdinalIgnoreCase))
                        {
                            string text = elem.Value.Trim();
                            if (!string.IsNullOrEmpty(text))
                            {
                                return text;
                            }
                        }
                    }
                }
                catch
                {
                }
            }
            return null;
        }

        private static void EnsureVanillaSpritesResolved(Item? item)
        {
            if (!_vanillaSpritesResolved)
            {
                _vanillaSpritesResolved = true;

                GUIComponentStyle? itemUiStyle = GUIStyle.GetComponentStyle("ItemUI");
                if (itemUiStyle?.ChildStyles != null)
                {
                    _cachedDragHandleSprite = ExtractFirstSprite(FindInStyleDictionary(
                        itemUiStyle.ChildStyles,
                        new[] { "ItemUIDragHandle", "DragHandle", "GUIDragHandle", "MoveHandle" },
                        new[] { "drag", "handle", "grip", "move" }));

                    _cachedSettingsSprite = ExtractFirstSprite(FindInStyleDictionary(
                        itemUiStyle.ChildStyles,
                        new[] { "ItemUISettingsButton", "SettingsButton", "GUISettingsButton", "ContextMenuButton", "SettingsIcon" },
                        new[] { "setting", "gear", "option", "context", "menu" }));
                }

                if (_cachedDragHandleSprite == null)
                {
                    _cachedDragHandleSprite = ExtractFirstSprite(SearchAllLoadedStylesRecursive(
                        new[] { "ItemUIDragHandle", "DragHandle", "GUIDragHandle" },
                        new[] { "draghandle", "movehandle" }));
                }

                if (_cachedSettingsSprite == null)
                {
                    _cachedSettingsSprite = ExtractFirstSprite(SearchAllLoadedStylesRecursive(
                        new[] { "ItemUISettingsButton", "SettingsButton", "GUISettingsButton", "ItemSettingsButton" },
                        new[] { "settingsbutton", "settingsicon", "gear" }));
                }
            }

            if (_cachedDragHandleSprite == null || _cachedSettingsSprite == null)
            {
                if (item != null)
                {
                    ExtractSpritesFromLiveItem(item);
                }

                if (_cachedDragHandleSprite == null || _cachedSettingsSprite == null)
                {
                    for (int i = 0; i < Item.ItemList.Count; i++)
                    {
                        ExtractSpritesFromLiveItem(Item.ItemList[i]);
                        if (_cachedDragHandleSprite != null && _cachedSettingsSprite != null)
                        {
                            break;
                        }
                    }
                }
            }
        }

        private static Sprite? ExtractFirstSprite(GUIComponentStyle? style)
        {
            if (style?.Sprites == null) return null;
            foreach (var list in style.Sprites.Values)
            {
                UISprite? uiSprite = list?.FirstOrDefault(s => s?.Sprite != null);
                if (uiSprite?.Sprite != null)
                {
                    return uiSprite.Sprite;
                }
            }
            return null;
        }

        private static GUIComponentStyle? FindInStyleDictionary(
            Dictionary<Identifier, GUIComponentStyle> dict,
            string[] exactNames,
            string[] partialMatches)
        {
            foreach (string exact in exactNames)
            {
                if (dict.TryGetValue(exact.ToIdentifier(), out GUIComponentStyle? found) &&
                    found != null &&
                    HasDrawableSprite(found))
                {
                    return found;
                }
            }

            foreach (var kvp in dict)
            {
                if (kvp.Value == null || !HasDrawableSprite(kvp.Value)) continue;
                string key = kvp.Key.Value;
                if (partialMatches.Any(sub => key.IndexOf(sub, StringComparison.OrdinalIgnoreCase) >= 0))
                {
                    return kvp.Value;
                }
            }

            return null;
        }

        private static GUIComponentStyle? SearchAllLoadedStylesRecursive(string[] exactNames, string[] partialMatches)
        {
            const BindingFlags flags = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static;
            foreach (FieldInfo field in typeof(GUIStyle).GetFields(flags))
            {
                if (field.GetValue(null) is not IDictionary dict)
                {
                    continue;
                }

                foreach (DictionaryEntry entry in dict)
                {
                    if (entry.Value is not GUIComponentStyle rootStyle) continue;

                    GUIComponentStyle? match = MatchStyleOrChildren(rootStyle, entry.Key?.ToString() ?? rootStyle.Name ?? string.Empty, exactNames, partialMatches);
                    if (match != null)
                    {
                        return match;
                    }
                }
            }

            return null;
        }

        private static GUIComponentStyle? MatchStyleOrChildren(
            GUIComponentStyle style,
            string styleKey,
            string[] exactNames,
            string[] partialMatches)
        {
            if (HasDrawableSprite(style))
            {
                if (exactNames.Any(e => styleKey.Equals(e, StringComparison.OrdinalIgnoreCase)) ||
                    partialMatches.Any(p => styleKey.IndexOf(p, StringComparison.OrdinalIgnoreCase) >= 0))
                {
                    return style;
                }
            }

            if (style.ChildStyles != null)
            {
                foreach (var child in style.ChildStyles)
                {
                    if (child.Value == null) continue;
                    GUIComponentStyle? childMatch = MatchStyleOrChildren(child.Value, child.Key.Value, exactNames, partialMatches);
                    if (childMatch != null)
                    {
                        return childMatch;
                    }
                }
            }

            return null;
        }

        private static void ExtractSpritesFromLiveItem(Item item)
        {
            const BindingFlags flags = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance;
            foreach (var comp in item.Components)
            {
                if (comp == null) continue;
                PropertyInfo? prop = comp.GetType().GetProperty("GuiFrame", flags);
                if (prop?.GetValue(comp) is not GUIFrame liveFrame)
                {
                    continue;
                }

                if (_cachedDragHandleSprite == null)
                {
                    GUIDragHandle? liveDrag = liveFrame.GetAnyChild<GUIDragHandle>();
                    Sprite? sp = ExtractFirstSprite(liveDrag?.Style);
                    if (sp != null)
                    {
                        _cachedDragHandleSprite = sp;
                    }
                }

                if (_cachedSettingsSprite == null)
                {
                    foreach (GUIButton btn in liveFrame.GetAllChildren<GUIButton>())
                    {
                        if (btn?.Style != null &&
                            btn.Rect.Left - liveFrame.Rect.Left < 40 &&
                            btn.Rect.Top - liveFrame.Rect.Top < 40)
                        {
                            Sprite? sp = ExtractFirstSprite(btn.Style);
                            if (sp != null)
                            {
                                _cachedSettingsSprite = sp;
                                break;
                            }
                        }
                    }
                }
            }
        }

        private static bool HasDrawableSprite(GUIComponentStyle? style)
        {
            return style?.Sprites != null &&
                   style.Sprites.Values.Any(list => list != null && list.Count > 0);
        }

        private static void CloseActiveContextMenu()
        {
            if (GUIContextMenu.CurrentContextMenu == null)
            {
                return;
            }

            const BindingFlags flags = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static;
            MethodInfo? closeMethod = typeof(GUIContextMenu).GetMethod("CloseContextMenu", flags, null, Type.EmptyTypes, null);
            if (closeMethod != null)
            {
                closeMethod.Invoke(null, null);
                return;
            }

            PropertyInfo? prop = typeof(GUIContextMenu).GetProperty("CurrentContextMenu", flags);
            if (prop != null && prop.CanWrite)
            {
                prop.SetValue(null, null);
                return;
            }

            FieldInfo? backingField = typeof(GUIContextMenu).GetField("<CurrentContextMenu>k__BackingField", flags)
                ?? typeof(GUIContextMenu).GetField("currentContextMenu", flags);
            backingField?.SetValue(null, null);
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

                _canvasHolder.RectTransform.AbsoluteOffset = new Point(0, canvasTop);
                _canvasHolder.RectTransform.NonScaledSize = new Point(
                    Math.Max(80, size.X - sidePad * 2),
                    Math.Max(80, size.Y - canvasTop - footerHeight));
                _canvasHolder.OutlineThickness = Math.Max(1, (int)MathF.Round(uiScale * 0.85f));
            }

            GUIContextMenu? activeMenu = GUIContextMenu.CurrentContextMenu;

            _dragHandle.Enabled = !_isPositionLocked && activeMenu == null;
            _rootFrame.AddToGUIUpdateList();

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

            if (activeMenu != null && activeMenu.Rect.Contains(mousePt))
            {
                GUI.MouseOn = FindHoveredContextMenuChild(activeMenu, mousePt) ?? activeMenu;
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

            Rectangle canvasRect = GetCanvasRect();

            bool rightDown = IsSecondaryMouseDown();
            if (rightDown && !_wasRightDown)
            {
                _wasRightDown = true;
                if (activeMenu != null)
                {
                    CloseActiveContextMenu();
                }
                else if (_minigame.ShouldCloseOnRightClick(_rootFrame.Rect, canvasRect, mousePos))
                {
                    SetOutcome(RepairSessionOutcome.Cancelled);
                    return;
                }
                else if (!_dragHandle.Rect.Contains(mousePt) &&
                         !_settingsButton.Rect.Contains(mousePt) &&
                         canvasRect.Contains(mousePt))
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

            bool escDown = !textInputFocused && PlayerInput.KeyDown(Keys.Escape);
            if (escDown && !_wasEscapeDown)
            {
                _wasEscapeDown = true;
                if (activeMenu != null)
                {
                    CloseActiveContextMenu();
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
                if (activeMenu == null &&
                    !_dragHandle.Rect.Contains(mousePt) &&
                    !_settingsButton.Rect.Contains(mousePt) &&
                    canvasRect.Contains(mousePt))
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
                    _cachedDefaultStatusText = $"SKL {skillPct}% | VIB {vibPct}%";
                }
                _statusText = _cachedDefaultStatusText;
            }

            if (_minigame.PendingOutcome.HasValue)
            {
                SetOutcome(_minigame.PendingOutcome.Value);
            }
        }

        public void Draw(SpriteBatch spriteBatch)
        {
            _rootFrame.DrawManually(spriteBatch);

            DrawHeaderIcons(spriteBatch);
            DrawTitleAndFooter(spriteBatch);

            Rectangle canvasRect = GetCanvasRect();
            Vector2 mousePos = PlayerInput.MousePosition;
            _minigame.Draw(spriteBatch, canvasRect, mousePos);

            GUIContextMenu? activeMenu = GUIContextMenu.CurrentContextMenu;
            bool hasContextMenu = activeMenu != null;
            if (hasContextMenu)
            {
                Rectangle fullScreen = new Rectangle(0, 0, GameMain.GraphicsWidth, GameMain.GraphicsHeight);
                spriteBatch.GraphicsDevice.ScissorRectangle = fullScreen;
                try
                {
                    activeMenu!.DrawManually(spriteBatch, alsoChildren: true);
                }
                finally
                {
                    spriteBatch.GraphicsDevice.ScissorRectangle = fullScreen;
                }
            }

            bool hideVanillaCursor = !hasContextMenu &&
                (_minigame as RepairMinigameBase)?.ShouldHideDefaultCursor(canvasRect, mousePos) == true;

            if (!hideVanillaCursor)
            {
                GUI.DrawCursor(spriteBatch);
            }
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

        private static bool EvaluateFontCandidate(
            GUIFont? candidate,
            float desiredPixelHeight,
            ref GUIFont? chosen,
            ref float chosenHeight)
        {
            if (candidate == null) return false;

            float nativeHeight = candidate.MeasureString("Ag").Y;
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

            Rectangle dr = _dragHandle.Rect;
            bool dragHovered = dr.Contains(mousePos) && !gearHovered;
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
                float desiredHeight = baseSubHeading.MeasureString("Ag").Y * legacyScale;
                GUIFont? titleFont = SelectNativeFontForHeight(desiredHeight, out float scale);

                if (titleFont != null)
                {
                    float maxTitleW = rootRect.Width * 0.90f;
                    Vector2 measured = titleFont.MeasureString(_titleText) * scale;
                    if (measured.X > maxTitleW && measured.X > 1f)
                    {
                        scale *= maxTitleW / measured.X;
                        measured = titleFont.MeasureString(_titleText) * scale;
                    }

                    int topBarBottom = rootRect.Top + Math.Max(20, _lastTopBarHeight);
                    float titleCenterY = (topBarBottom + canvasRect.Top) * 0.5f;
                    Vector2 titlePos = new Vector2(
                        MathF.Round(rootRect.Center.X - measured.X * 0.5f),
                        MathF.Round(titleCenterY - measured.Y * 0.5f));

                    titleFont.DrawString(sb, _titleText, titlePos + TextShadowOffset, Color.Black * 0.75f, 0f, Vector2.Zero, scale, SpriteEffects.None, 0f);
                    titleFont.DrawString(sb, _titleText, titlePos, MinigameRenderHelpers.HeadingVanilla, 0f, Vector2.Zero, scale, SpriteEffects.None, 0f);
                }
            }

            GUIFont? baseSmall = GUIStyle.SmallFont ?? GUIStyle.Font;
            if (baseSmall != null)
            {
                float desiredFooterHeight = baseSmall.MeasureString("Ag").Y * (0.74f * EffectiveScale);
                GUIFont? footerFont = SelectNativeFontForHeight(desiredFooterHeight, out float footerScale);

                if (footerFont != null)
                {
                    float footerCenterY = (canvasRect.Bottom + rootRect.Bottom) * 0.5f - 1f;
                    float sidePad = rootRect.Width * 0.045f;

                    float hintWidth = 0f;
                    if (!string.IsNullOrEmpty(_cancelHintText))
                    {
                        Vector2 hSize = footerFont.MeasureString(_cancelHintText) * footerScale;
                        hintWidth = hSize.X;
                        Vector2 hPos = new Vector2(
                            MathF.Round(rootRect.Right - sidePad - hSize.X),
                            MathF.Round(footerCenterY - hSize.Y * 0.5f));
                        footerFont.DrawString(sb, _cancelHintText, hPos, MinigameRenderHelpers.TextPrimary, 0f, Vector2.Zero, footerScale, SpriteEffects.None, 0f);
                    }

                    if (!string.IsNullOrEmpty(_statusText))
                    {
                        float statusScale = footerScale;
                        Vector2 sSize = footerFont.MeasureString(_statusText) * statusScale;
                        float maxStatusW = Math.Max(40f, rootRect.Width - sidePad * 2f - hintWidth - 10f * EffectiveScale);
                        if (sSize.X > maxStatusW && sSize.X > 1f)
                        {
                            statusScale *= maxStatusW / sSize.X;
                            sSize = footerFont.MeasureString(_statusText) * statusScale;
                        }

                        Vector2 sPos = new Vector2(
                            MathF.Round(rootRect.X + sidePad),
                            MathF.Round(footerCenterY - sSize.Y * 0.5f));
                        footerFont.DrawString(sb, _statusText, sPos, MinigameRenderHelpers.CyanTelemetry, 0f, Vector2.Zero, statusScale, SpriteEffects.None, 0f);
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