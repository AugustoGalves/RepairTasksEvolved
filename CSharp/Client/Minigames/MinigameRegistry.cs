#if CLIENT
using System;
using System.Collections.Generic;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Input;
using RepairTasksEvolved.Client.Minigames.Implementations.Battery;
using RepairTasksEvolved.Client.Minigames.Implementations.Cabinet;
using RepairTasksEvolved.Client.Minigames.Implementations.Door;
using RepairTasksEvolved.Client.Minigames.Implementations.Engine;
using RepairTasksEvolved.Client.Minigames.Implementations.LargePump;
using RepairTasksEvolved.Client.Minigames.Implementations.NavigationTerminal;
using RepairTasksEvolved.Client.Minigames.Implementations.OxygenGenerator;
using RepairTasksEvolved.Client.Minigames.Implementations.PowerDistributor;
using RepairTasksEvolved.Client.Minigames.Implementations.Reactor;
using RepairTasksEvolved.Client.Minigames.Implementations.SmallPump;
using RepairTasksEvolved.Client.Minigames.Implementations.StatusMonitor;
using RepairTasksEvolved.Client.Minigames.Implementations.Turret;
using RepairTasksEvolved.Client.Minigames.Implementations.TurretLoader;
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
                    if (instance != null) return instance;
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

    public static class MinigameRegistrar
    {
        public static void RegisterAll()
        {
            // Status Monitor (2)
            ClientMinigameFactory.Register(MinigameId.Monitor_CalibrateSensors, () => new MonitorCalibrateSensorsMinigame());
            ClientMinigameFactory.Register(MinigameId.Monitor_ReconnectCables, () => new MonitorReconnectCablesMinigame());

            // Navigation Terminal (3)
            ClientMinigameFactory.Register(MinigameId.Nav_CalibrateGyroscope, () => new NavCalibrateGyroscopeMinigame());
            ClientMinigameFactory.Register(MinigameId.Nav_AlignCoordinates, () => new NavAlignCoordinatesMinigame());
            ClientMinigameFactory.Register(MinigameId.Nav_ReconnectComponents, () => new NavReconnectComponentsMinigame());

            // Power Distributor / Junction Box (2)
            ClientMinigameFactory.Register(MinigameId.Dist_ReconnectWires, () => new DistReconnectWiresMinigame());
            ClientMinigameFactory.Register(MinigameId.Dist_TightenTerminals, () => new DistTightenTerminalsMinigame());

            // Engine (2)
            ClientMinigameFactory.Register(MinigameId.Engine_ShaftSkillCheck, () => new EngineShaftSkillCheckMinigame());
            ClientMinigameFactory.Register(MinigameId.Engine_RefillOil, () => new EngineRefillOilMinigame());

            // Small Pump (1)
            ClientMinigameFactory.Register(MinigameId.SmallPump_PipeGrid5x5, () => new SmallPumpPipeGrid5x5Minigame());

            // Large / Ballast Pump (2)
            ClientMinigameFactory.Register(MinigameId.LargePump_PipeGrid5x5, () => new LargePumpPipeGrid5x5Minigame());
            ClientMinigameFactory.Register(MinigameId.LargePump_CleanFilter, () => new LargePumpCleanFilterMinigame());

            // Battery (1)
            ClientMinigameFactory.Register(MinigameId.Battery_BalanceCells, () => new BatteryBalanceCellsMinigame());

            // Oxygen Generator (2)
            ClientMinigameFactory.Register(MinigameId.O2_CalibrateMix, () => new O2CalibrateMixMinigame());
            ClientMinigameFactory.Register(MinigameId.O2_SealLeaks, () => new O2SealLeaksMinigame());

            // Nuclear Reactor (2)
            ClientMinigameFactory.Register(MinigameId.Reactor_Minesweeper, () => new ReactorMinesweeperMinigame());
            ClientMinigameFactory.Register(MinigameId.Reactor_PipeGrid7x7, () => new ReactorPipeGrid7x7Minigame());

            // Doors & Hatches (1)
            ClientMinigameFactory.Register(MinigameId.Door_WeldBreaches, () => new DoorWeldBreachesMinigame());

            // Secure & Toxin Cabinets (1)
            ClientMinigameFactory.Register(MinigameId.Cabinet_Lockpick, () => new CabinetLockpickMinigame());

            // Turret Ammo Loaders (2)
            ClientMinigameFactory.Register(MinigameId.Loader_AlignFeeder, () => new LoaderAlignFeederMinigame());
            ClientMinigameFactory.Register(MinigameId.Loader_CalibrateTiming, () => new LoaderCalibrateTimingMinigame());

            // Exterior Turrets (1)
            ClientMinigameFactory.Register(MinigameId.Turret_InstallGears, () => new TurretInstallGearsMinigame());
        }
    }
}
#endif
