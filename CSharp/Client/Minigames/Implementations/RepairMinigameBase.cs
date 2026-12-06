#if CLIENT
using System;
using System.Globalization;
using Barotrauma;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Input;
using RepairTasksEvolved.Core;

namespace RepairTasksEvolved.Client.Minigames.Implementations
{
    public abstract class RepairMinigameBase : IRepairMinigame
    {
        protected MinigameContext Context { get; private set; } = null!;
        protected Random Rng => Context.Rng;

        public RepairSessionOutcome? PendingOutcome { get; private set; }
        public string StatusReadout { get; protected set; } = string.Empty;

        protected float Scale => Math.Clamp(GUI.Scale, 0.85f, 1.5f) * (Context?.DisplayBoost ?? MinigameContext.DefaultDisplayBoost);
        protected float S(float referencePixels) => referencePixels * Scale;
        protected int Si(float referencePixels) => (int)MathF.Round(referencePixels * Scale);

        protected int ActiveDialIndex { get; set; } = -1;
        private float _lastDialDragY;
        private bool _isPrimaryMouseHeld;

        protected static string T(string key, string fallback)
        {
            LocalizedString loc = TextManager.Get(key);
            return loc.Loaded ? loc.Value : fallback;
        }

        protected static string Tf(string key, string fallback, params object[] args)
        {
            string format = T(key, fallback);
            return string.Format(CultureInfo.InvariantCulture, format, args);
        }

        public void Initialize(MinigameContext context)
        {
            Context = context;
            PendingOutcome = null;
            ActiveDialIndex = -1;
            _isPrimaryMouseHeld = false;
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
            OnMouseDown(button, mousePos, canvasRect);
        }

        void IRepairMinigame.OnMouseUp(MinigameMouseButton button, Vector2 mousePos, Rectangle canvasRect)
        {
            if (button == MinigameMouseButton.Left)
            {
                _isPrimaryMouseHeld = false;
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
            if (key == Keys.Space || key == Keys.Enter)
            {
                OnConfirmShortcut();
            }
        }

        protected virtual void OnConfirmShortcut() { }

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

        protected bool TryBeginDialDrag(Vector2 mousePos, Vector2[] dialCenters, float dialRadius)
        {
            for (int i = 0; i < dialCenters.Length; i++)
            {
                if (Vector2.Distance(mousePos, dialCenters[i]) <= dialRadius + S(6f))
                {
                    ActiveDialIndex = i;
                    _lastDialDragY = mousePos.Y;
                    return true;
                }
            }
            return false;
        }

        protected bool UpdateDialDrag(Vector2 mousePos, Action<int, int> stepDial)
        {
            if (ActiveDialIndex < 0)
            {
                return false;
            }

            if (!IsPrimaryMouseDown())
            {
                ActiveDialIndex = -1;
                return false;
            }

            float dy = _lastDialDragY - mousePos.Y;
            float threshold = S(3f);
            if (MathF.Abs(dy) >= threshold)
            {
                int steps = (int)(dy / threshold);
                _lastDialDragY -= steps * threshold;
                stepDial(ActiveDialIndex, steps);
                return true;
            }

            return false;
        }

        protected bool HandleDialScroll(int scrollDelta, Vector2 mousePos, Vector2[] dialCenters, float dialRadius, Action<int, int> stepDial)
        {
            int dir = scrollDelta > 0 ? 1 : -1;
            for (int i = 0; i < dialCenters.Length; i++)
            {
                if (Vector2.Distance(mousePos, dialCenters[i]) <= dialRadius + S(8f))
                {
                    stepDial(i, dir);
                    return true;
                }
            }
            return false;
        }

        protected void CompleteSuccess()
        {
            if (!PendingOutcome.HasValue)
            {
                PendingOutcome = RepairSessionOutcome.Success;
            }
        }

        protected void CompleteFailure()
        {
            if (!PendingOutcome.HasValue)
            {
                PendingOutcome = RepairSessionOutcome.Failed;
            }
        }

        protected static float WrapAngleDegrees(float deg)
        {
            deg %= 360f;
            if (deg < 0f) deg += 360f;
            return deg;
        }

        protected static float ShortestAngleDiffDegrees(float a, float b)
        {
            float diff = (a - b + 180f) % 360f - 180f;
            return diff < -180f ? diff + 360f : diff;
        }

        protected bool IsMouseHeldInCanvas(Rectangle canvasRect, Vector2 mousePos)
        {
            return IsPrimaryMouseDown() && canvasRect.Contains(mousePos);
        }
    }
}
#endif