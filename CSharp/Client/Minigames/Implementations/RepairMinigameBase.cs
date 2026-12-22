#if CLIENT
using System;
using System.Globalization;
using Barotrauma;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Input;
using RepairTasksEvolved.Client.UI;
using RepairTasksEvolved.Core;

namespace RepairTasksEvolved.Client.Minigames.Implementations
{
    /// <summary>
    /// Classe base para minigames de reparo no cliente.
    /// Centraliza escala de UI, localização, entrada de mouse/teclado e vibração do submarino.
    /// </summary>
    public abstract class RepairMinigameBase : IRepairMinigame
    {
        private static readonly Vector2 ShadowOffset = new Vector2(1f, 1f);

        protected MinigameContext Context { get; private set; } = null!;
        protected Random Rng => Context.Rng;

        public RepairSessionOutcome? PendingOutcome { get; private set; }
        public string StatusReadout { get; protected set; } = string.Empty;

        protected float Scale => CompactOverlayFrame.ComputeUiScale(Context?.DisplayBoost ?? CompactOverlayFrame.EffectiveDisplayBoost);
        protected float S(float referencePixels) => referencePixels * Scale;
        protected int Si(float referencePixels) => (int)MathF.Round(referencePixels * Scale);

        protected int ActiveDialIndex { get; set; } = -1;
        protected bool IsPrimaryMouseHeld => _isPrimaryMouseHeld;
        protected bool IsSecondaryMouseHeld => _isSecondaryMouseHeld;

        private float _lastDialDragY;
        private bool _isPrimaryMouseHeld;
        private bool _isSecondaryMouseHeld;
        private RepairSessionOutcome? _transitionOutcome;
        private float _transitionTimer;
        private float _transitionDuration;

        public RepairSessionOutcome? ActiveTransitionOutcome => _transitionOutcome;
        public float TransitionProgress => _transitionDuration > 0f
            ? Math.Clamp(1f - _transitionTimer / _transitionDuration, 0f, 1f)
            : 0f;
        public virtual RepairSessionOutcome? OverlayFeedbackOutcome => _transitionOutcome;
        public virtual float OverlayFeedbackProgress => TransitionProgress;
        public string? OutcomeBannerText { get; protected set; }
        protected bool IsEndingTransition => _transitionOutcome.HasValue;

        public virtual bool ShouldHideDefaultCursor(Rectangle canvasRect, Vector2 mousePos) => false;

        public virtual bool ShouldCloseOnRightClick(Rectangle windowRect, Rectangle canvasRect, Vector2 mousePos) => true;

        protected static string T(string key, string fallback) =>
            CrewNoteResolver.GetLocalized(key, fallback);

        protected static string Tf(string key, string fallback, params object[] args)
        {
            string pattern = T(key, fallback);
            try
            {
                return string.Format(CultureInfo.InvariantCulture, pattern, args);
            }
            catch (FormatException)
            {
                try
                {
                    return string.Format(CultureInfo.InvariantCulture, fallback, args);
                }
                catch (FormatException)
                {
                    return fallback;
                }
            }
        }

        protected static void DrawCrispCenteredText(SpriteBatch sb, string text, Vector2 center, Color color, float smallFontEquivalentScale, bool shadow = true)
        {
            if (string.IsNullOrEmpty(text) || smallFontEquivalentScale <= 0f) return;

            GUIFont? refFont = GUIStyle.SmallFont ?? GUIStyle.Font;
            if (refFont == null) return;

            float desiredHeight = CompactOverlayFrame.GetCachedFontLineHeight(refFont) * smallFontEquivalentScale;
            GUIFont? font = CompactOverlayFrame.SelectNativeFontForHeight(desiredHeight, out float drawScale);
            if (font == null) return;

            Vector2 size = font.MeasureString(text) * drawScale;
            Vector2 pos = new Vector2(MathF.Round(center.X - size.X * 0.5f), MathF.Round(center.Y - size.Y * 0.5f));

            if (shadow)
            {
                font.DrawString(sb, text, pos + ShadowOffset, Color.Black * 0.80f, 0f, Vector2.Zero, drawScale, SpriteEffects.None, 0f);
            }
            font.DrawString(sb, text, pos, color, 0f, Vector2.Zero, drawScale, SpriteEffects.None, 0f);
        }

        protected static void DrawCrispLeftText(SpriteBatch sb, string text, Vector2 topLeft, Color color, float smallFontEquivalentScale, bool shadow = true)
        {
            if (string.IsNullOrEmpty(text) || smallFontEquivalentScale <= 0f) return;

            GUIFont? refFont = GUIStyle.SmallFont ?? GUIStyle.Font;
            if (refFont == null) return;

            float desiredHeight = CompactOverlayFrame.GetCachedFontLineHeight(refFont) * smallFontEquivalentScale;
            GUIFont? font = CompactOverlayFrame.SelectNativeFontForHeight(desiredHeight, out float drawScale);
            if (font == null) return;

            Vector2 pos = new Vector2(MathF.Round(topLeft.X), MathF.Round(topLeft.Y));

            if (shadow)
            {
                font.DrawString(sb, text, pos + ShadowOffset, Color.Black * 0.80f, 0f, Vector2.Zero, drawScale, SpriteEffects.None, 0f);
            }
            font.DrawString(sb, text, pos, color, 0f, Vector2.Zero, drawScale, SpriteEffects.None, 0f);
        }

        protected Vector2 GetJitter(float strength)
        {
            if (Context?.MotionTracker == null) return Vector2.Zero;

            float skillAttenuation = 1f - 0.5f * Context.EffectiveSkillFactor;
            return Context.MotionTracker.MechanicalJitterPixels * (strength * skillAttenuation);
        }

        protected static int CountTrue(bool[]? flags)
        {
            if (flags == null) return 0;

            int count = 0;
            for (int i = 0; i < flags.Length; i++)
            {
                if (flags[i]) count++;
            }
            return count;
        }

        public void Initialize(MinigameContext context)
        {
            Context = context;
            PendingOutcome = null;
            StatusReadout = string.Empty;
            ActiveDialIndex = -1;
            _lastDialDragY = 0f;
            _isPrimaryMouseHeld = false;
            _isSecondaryMouseHeld = false;
            _transitionOutcome = null;
            _transitionTimer = 0f;
            _transitionDuration = 0f;
            OutcomeBannerText = null;
            OnInitialize();
        }

        protected abstract void OnInitialize();

        public abstract void Update(float deltaTime, Rectangle canvasRect, Vector2 mousePos);
        public abstract void Draw(SpriteBatch spriteBatch, Rectangle canvasRect, Vector2 mousePos);

        void IRepairMinigame.OnMouseDown(MinigameMouseButton button, Vector2 mousePos, Rectangle canvasRect)
        {
            if (button == MinigameMouseButton.Left)
            {
                _isPrimaryMouseHeld = true;
            }
            else if (button == MinigameMouseButton.Right)
            {
                _isSecondaryMouseHeld = true;
            }
            OnMouseDown(button, mousePos, canvasRect);
        }

        void IRepairMinigame.OnMouseUp(MinigameMouseButton button, Vector2 mousePos, Rectangle canvasRect)
        {
            if (button == MinigameMouseButton.Left)
            {
                _isPrimaryMouseHeld = false;
            }
            else if (button == MinigameMouseButton.Right)
            {
                _isSecondaryMouseHeld = false;
            }
            OnMouseUp(button, mousePos, canvasRect);
        }

        public virtual void OnMouseDown(MinigameMouseButton button, Vector2 mousePos, Rectangle canvasRect) { }

        public virtual void OnMouseUp(MinigameMouseButton button, Vector2 mousePos, Rectangle canvasRect)
        {
            if (button == MinigameMouseButton.Left)
            {
                ActiveDialIndex = -1;
            }
        }

        public virtual void OnMouseScroll(int scrollDelta, Vector2 mousePos, Rectangle canvasRect) { }

        public virtual void OnKeyDown(Keys key)
        {
            if (key == Keys.Space)
            {
                OnConfirmShortcut();
            }
        }

        protected virtual void OnConfirmShortcut() { }

        protected static bool IsFineMode()
        {
            if ((GameMain.Instance != null && !GameMain.Instance.IsActive) ||
                GUI.KeyboardDispatcher?.Subscriber != null)
            {
                return false;
            }

            KeyboardState ks = Keyboard.GetState();
            return ks.IsKeyDown(Keys.LeftShift) || ks.IsKeyDown(Keys.RightShift);
        }

        protected bool IsMouseHeldInCanvas(Rectangle canvasRect, Vector2 mousePos, bool allowOutsideWhileDragging = true)
        {
            if (!IsPrimaryMouseDown()) return false;

            if (allowOutsideWhileDragging && _isPrimaryMouseHeld) return true;

            return canvasRect.Contains((int)mousePos.X, (int)mousePos.Y);
        }

        protected bool IsPrimaryMouseDown()
        {
            if (GameMain.Instance != null && !GameMain.Instance.IsActive)
            {
                _isPrimaryMouseHeld = false;
                return false;
            }

            bool rawLeftDown = Mouse.GetState().LeftButton == ButtonState.Pressed;
            bool barotraumaLeftDown = PlayerInput.PrimaryMouseButtonDown();

            if (!rawLeftDown && !barotraumaLeftDown)
            {
                _isPrimaryMouseHeld = false;
                return false;
            }

            if (barotraumaLeftDown)
            {
                _isPrimaryMouseHeld = true;
            }

            return _isPrimaryMouseHeld || rawLeftDown;
        }

        protected bool IsSecondaryMouseDown()
        {
            if (GameMain.Instance != null && !GameMain.Instance.IsActive)
            {
                _isSecondaryMouseHeld = false;
                return false;
            }

            bool rawRightDown = Mouse.GetState().RightButton == ButtonState.Pressed;
            bool barotraumaRightDown = PlayerInput.SecondaryMouseButtonDown();

            if (!rawRightDown && !barotraumaRightDown)
            {
                _isSecondaryMouseHeld = false;
                return false;
            }

            if (barotraumaRightDown)
            {
                _isSecondaryMouseHeld = true;
            }

            return _isSecondaryMouseHeld || rawRightDown;
        }

        protected bool TryBeginDialDrag(Vector2 mousePos, Vector2[]? dialCenters, float dialRadius)
        {
            if (dialCenters == null) return false;

            float hitRadius = dialRadius + S(6f);
            for (int i = 0; i < dialCenters.Length; i++)
            {
                if (Vector2.Distance(mousePos, dialCenters[i]) <= hitRadius)
                {
                    ActiveDialIndex = i;
                    _lastDialDragY = mousePos.Y;
                    _isPrimaryMouseHeld = true;
                    return true;
                }
            }
            return false;
        }

        protected bool UpdateDialDrag(Vector2 mousePos, Action<int, int>? stepDial)
        {
            if (ActiveDialIndex < 0 || stepDial == null) return false;

            if (!IsPrimaryMouseDown())
            {
                ActiveDialIndex = -1;
                return false;
            }

            float dy = _lastDialDragY - mousePos.Y;
            float threshold = Math.Max(1f, S(3f));
            if (!float.IsFinite(dy) || MathF.Abs(dy) < threshold) return false;

            int steps = (int)(dy / threshold);
            _lastDialDragY -= steps * threshold;
            stepDial(ActiveDialIndex, steps);
            return true;
        }

        protected bool HandleDialScroll(int scrollDelta, Vector2 mousePos, Vector2[]? dialCenters, float dialRadius, Action<int, int>? stepDial)
        {
            if (dialCenters == null || stepDial == null || scrollDelta == 0) return false;

            int dir = scrollDelta > 0 ? 1 : -1;
            float hitRadius = dialRadius + S(8f);
            for (int i = 0; i < dialCenters.Length; i++)
            {
                if (Vector2.Distance(mousePos, dialCenters[i]) <= hitRadius)
                {
                    stepDial(i, dir);
                    return true;
                }
            }
            return false;
        }

        protected void CompleteSuccess() => PendingOutcome ??= RepairSessionOutcome.Success;
        protected void CompleteFailure() => PendingOutcome ??= RepairSessionOutcome.Failed;

        protected void TriggerSuccessTransition(float duration = 0.54f, bool playAudio = true)
        {
            if (_transitionOutcome.HasValue || PendingOutcome.HasValue) return;
            _transitionOutcome = RepairSessionOutcome.Success;
            _transitionDuration = Math.Max(0.15f, duration);
            _transitionTimer = _transitionDuration;
            if (playAudio) Context.Audio.PlayBeepSuccess();
        }

        protected void TriggerFailureTransition(float duration = 0.46f, bool playAudio = true)
        {
            if (_transitionOutcome.HasValue || PendingOutcome.HasValue) return;
            _transitionOutcome = RepairSessionOutcome.Failed;
            _transitionDuration = Math.Max(0.15f, duration);
            _transitionTimer = _transitionDuration;
            if (playAudio) Context.Audio.PlayBuzzError();
        }

        internal bool TickOutcomeTransition(float deltaTime)
        {
            if (!_transitionOutcome.HasValue) return false;
            _transitionTimer -= deltaTime;
            if (_transitionTimer <= 0f)
            {
                RepairSessionOutcome finalOutcome = _transitionOutcome.Value;
                _transitionOutcome = null;
                if (finalOutcome == RepairSessionOutcome.Success) CompleteSuccess();
                else CompleteFailure();
            }
            return true;
        }

        protected static float WrapAngleDegrees(float deg)
        {
            if (!float.IsFinite(deg)) return 0f;
            deg %= 360f;
            return deg < 0f ? deg + 360f : deg;
        }

        protected static float ShortestAngleDiffDegrees(float a, float b)
        {
            if (!float.IsFinite(a) || !float.IsFinite(b)) return 0f;
            float diff = (a - b + 180f) % 360f;
            if (diff < 0f) diff += 360f;
            return diff - 180f;
        }
    }
}
#endif
