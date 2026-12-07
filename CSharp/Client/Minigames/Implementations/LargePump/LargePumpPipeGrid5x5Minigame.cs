#if CLIENT
using System.Collections.Generic;

namespace RepairTasksEvolved.Client.Minigames.Implementations.LargePump
{
    public sealed class LargePumpPipeGrid5x5Minigame : PipeGridMinigameBase
    {
        private static readonly (int r, int c)[] DefaultPath =
        {
            (2, 0), (1, 0), (1, 1), (1, 2), (2, 2), (3, 2), (3, 3), (3, 4), (2, 4)
        };

        protected override int GridSize => 5;
        protected override int InletRow => 2;
        protected override int InletCol => 0;
        protected override int OutletRow => 2;
        protected override int OutletCol => 4;
        protected override int MinPathLength => 9;
        protected override int MaxPathLength => 15;
        protected override int BasePipeThickness => 6;
        protected override int BaseMinCellSize => 18;
        protected override string ConnectedLocalizationKey => "rte.ui.spump_g.connected";
        protected override string ConnectLocalizationKey => "rte.ui.spump_g.connect";
        protected override IReadOnlyList<(int r, int c)> FallbackPath => DefaultPath;
    }
}
#endif