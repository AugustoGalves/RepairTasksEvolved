#if CLIENT
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Input;
using RepairTasksEvolved.Core;

namespace RepairTasksEvolved.Client.Minigames
{
    public enum MinigameMouseButton : byte
    {
        Left = 0,
        Middle = 1,
        Right = 2
    }

    public interface IRepairMinigame
    {
        RepairSessionOutcome? PendingOutcome { get; }
        string StatusReadout { get; }

        void Initialize(MinigameContext context);
        void Update(float deltaTime, Rectangle canvasRect, Vector2 mousePos);
        void Draw(SpriteBatch spriteBatch, Rectangle canvasRect, Vector2 mousePos);

        void OnMouseDown(MinigameMouseButton button, Vector2 mousePos, Rectangle canvasRect);
        void OnMouseUp(MinigameMouseButton button, Vector2 mousePos, Rectangle canvasRect);
        void OnMouseScroll(int scrollDelta, Vector2 mousePos, Rectangle canvasRect);
        void OnKeyDown(Keys key);

        bool ShouldCloseOnRightClick(Rectangle windowRect, Rectangle canvasRect, Vector2 mousePos) => true;
    }
}
#endif