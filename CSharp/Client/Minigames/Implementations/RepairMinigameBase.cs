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
        protected MinigameContext Context { get; private set; } = null!;
        protected Random Rng => Context.Rng;

        public RepairSessionOutcome? PendingOutcome { get; private set; }
        public string StatusReadout { get; protected set; } = string.Empty;

        protected float Scale => Math.Clamp(GUI.Scale, 0.85f, 1.5f) * (Context?.DisplayBoost ?? CompactOverlayFrame.EffectiveDisplayBoost);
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
            => string.Format(CultureInfo.InvariantCulture, T(key, fallback), args);

        /// <summary>
        /// Calcula o deslocamento visual de vibração do submarino atenuado pela habilidade.
        /// </summary>
        protected Vector2 GetJitter(float strength)
        {
            float skillAttenuation = 1f - 0.5f * Context.EffectiveSkillFactor;
            return Context.MotionTracker.MechanicalJitterPixels * (strength * skillAttenuation);
        }

        protected static int CountTrue(bool[] flags)
        {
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
            float hitRadius = dialRadius + S(6f);
            for (int i = 0; i < dialCenters.Length; i++)
            {
                if (Vector2.Distance(mousePos, dialCenters[i]) <= hitRadius)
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
            if (MathF.Abs(dy) < threshold)
            {
                return false;
            }

            int steps = (int)(dy / threshold);
            _lastDialDragY -= steps * threshold;
            stepDial(ActiveDialIndex, steps);
            return true;
        }

        protected bool HandleDialScroll(int scrollDelta, Vector2 mousePos, Vector2[] dialCenters, float dialRadius, Action<int, int> stepDial)
        {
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

        protected static float WrapAngleDegrees(float deg)
        {
            deg %= 360f;
            return deg < 0f ? deg + 360f : deg;
        }

        protected static float ShortestAngleDiffDegrees(float a, float b)
        {
            float diff = (a - b + 180f) % 360f - 180f;
            return diff < -180f ? diff + 360f : diff;
        }
    }
}
#endif