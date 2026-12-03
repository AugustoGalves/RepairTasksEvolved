#if CLIENT
using RepairTasksEvolved.Client.Minigames.Implementations.Engine;
using RepairTasksEvolved.Client.Minigames.Implementations.SmallPump;
using RepairTasksEvolved.Minigames;

namespace RepairTasksEvolved.Client.Minigames
{
    public static class Stage5MinigameRegistrar
    {
        public static void RegisterAll()
        {
            ClientMinigameFactory.Register(MinigameId.Engine_AlignShaftAndRotor, () => new EngineAlignShaftAndRotorMinigame());
            ClientMinigameFactory.Register(MinigameId.Engine_ReplaceBearings, () => new EngineReplaceBearingsMinigame());
            ClientMinigameFactory.Register(MinigameId.Engine_LubricateComponents, () => new EngineLubricateComponentsMinigame());

            ClientMinigameFactory.Register(MinigameId.SmallPump_PipeGrid3x3, () => new SmallPumpPipeGrid3x3Minigame());
            ClientMinigameFactory.Register(MinigameId.SmallPump_UnclogImpeller, () => new SmallPumpUnclogImpellerMinigame());
            ClientMinigameFactory.Register(MinigameId.SmallPump_CleanFilter, () => new SmallPumpCleanFilterMinigame());
            ClientMinigameFactory.Register(MinigameId.SmallPump_ReplaceMechanicalSeal, () => new SmallPumpReplaceMechanicalSealMinigame());
        }
    }
}
#endif