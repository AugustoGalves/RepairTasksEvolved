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
            ClientMinigameFactory.Register(MinigameId.Engine_ShaftSkillCheck, () => new EngineShaftSkillCheckMinigame());
            ClientMinigameFactory.Register(MinigameId.SmallPump_PipeGrid3x3, () => new SmallPumpPipeGrid3x3Minigame());
        }
    }
}
#endif