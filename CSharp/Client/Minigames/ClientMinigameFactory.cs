#if CLIENT
using System;
using System.Collections.Generic;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Input;
using RepairTasksEvolved.Client.UI;
using RepairTasksEvolved.Core;
using RepairTasksEvolved.Minigames;

namespace RepairTasksEvolved.Client.Minigames
{
    public static class ClientMinigameFactory
    {
        private static readonly Dictionary<MinigameId, Func<IRepairMinigame>> Builders =
            new Dictionary<MinigameId, Func<IRepairMinigame>>();

        public static void Register(MinigameId id, Func<IRepairMinigame> builder)
        {
            if (builder == null)
            {
                throw new ArgumentNullException(nameof(builder));
            }

            Builders[id] = builder;
        }

        public static IRepairMinigame Create(MinigameId id)
        {
            if (Builders.TryGetValue(id, out Func<IRepairMinigame>? builder))
            {
                try
                {
                    IRepairMinigame? instance = builder();
                    if (instance != null)
                    {
                        return instance;
                    }
                }
                catch (Exception ex)
                {
                    ModLog.Error($"Failed to construct minigame '{id}'", ex);
                }
            }

            return new UnregisteredPlaceholderMinigame();
        }

        private sealed class UnregisteredPlaceholderMinigame : IRepairMinigame
        {
            public RepairSessionOutcome? PendingOutcome => null;
            public string StatusReadout => "MODULE PENDING";

            public void Initialize(MinigameContext context) { }
            public void Update(float deltaTime, Rectangle canvasRect, Vector2 mousePos) { }
            public void OnMouseDown(MinigameMouseButton button, Vector2 mousePos, Rectangle canvasRect) { }
            public void OnMouseUp(MinigameMouseButton button, Vector2 mousePos, Rectangle canvasRect) { }
            public void OnMouseScroll(int scrollDelta, Vector2 mousePos, Rectangle canvasRect) { }
            public void OnKeyDown(Keys key) { }

            public bool ShouldCloseOnRightClick(Rectangle windowRect, Rectangle canvasRect, Vector2 mousePos) => true;

            public void Draw(SpriteBatch spriteBatch, Rectangle canvasRect, Vector2 mousePos)
            {
                MinigameRenderHelpers.DrawCenteredText(
                    spriteBatch,
                    "ENGINEERING MODULE NOT LOADED",
                    canvasRect.Center.ToVector2(),
                    MinigameRenderHelpers.AmberAlert);
            }
        }
    }
}
#endif