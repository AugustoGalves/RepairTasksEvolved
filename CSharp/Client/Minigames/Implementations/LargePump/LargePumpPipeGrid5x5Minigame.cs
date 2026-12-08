#if CLIENT
namespace RepairTasksEvolved.Client.Minigames.Implementations.LargePump
{
    public sealed class LargePumpPipeGrid5x5Minigame : PipeGridMinigameBase
    {
        protected override int BasePipeThickness => 8;
        protected override string ConnectedLocalizationKey => "rte.ui.lpump_g.connected";
        protected override string ConnectLocalizationKey => "rte.ui.lpump_g.connect";
    }
}
#endif