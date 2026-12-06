#if CLIENT
using System.Collections.Generic;

namespace RepairTasksEvolved.Client.Minigames.Implementations.SmallPump
{
    public sealed class SmallPumpPipeGrid3x3Minigame : PipeGridMinigameBase
    {
        private static readonly (int r, int c)[] DefaultPath =
        {
            (1, 0), (0, 0), (0, 1), (1, 1), (1, 2)
        };

        protected override int GridSize => 3;
        protected override int InletRow => 1;
        protected override int InletCol => 0;
        protected override int OutletRow => 1;
        protected override int OutletCol => 2;
        protected override int MinPathLength => 5;
        protected override int MaxPathLength => 7;
        protected override int BasePipeThickness => 9;
        protected override int BaseMinCellSize => 24;
        protected override string ConnectedLocalizationKey => "rte.ui.spump_g.connected";
        protected override string ConnectLocalizationKey => "rte.ui.spump_g.connect";
        protected override IReadOnlyList<(int r, int c)> FallbackPath => DefaultPath;
    }
}
#endif