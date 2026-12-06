#if CLIENT
using System.Collections.Generic;

namespace RepairTasksEvolved.Client.Minigames.Implementations.LargePump
{
    public sealed class LargePumpPipeGrid4x4Minigame : PipeGridMinigameBase
    {
        private static readonly (int r, int c)[] DefaultPath =
        {
            (1, 0), (0, 0), (0, 1), (1, 1), (1, 2), (2, 2), (2, 3)
        };

        protected override int GridSize => 4;
        protected override int InletRow => 1;
        protected override int InletCol => 0;
        protected override int OutletRow => 2;
        protected override int OutletCol => 3;
        protected override int MinPathLength => 6;
        protected override int MaxPathLength => 10;
        protected override int BasePipeThickness => 8;
        protected override int BaseMinCellSize => 20;
        protected override string ConnectedLocalizationKey => "rte.ui.lpump_g.connected";
        protected override string ConnectLocalizationKey => "rte.ui.lpump_g.connect";
        protected override IReadOnlyList<(int r, int c)> FallbackPath => DefaultPath;

        protected override int GetPreAlignedCount()
        {
            return Context.EffectiveSkillFactor >= 0.70f ? 3 : (Context.EffectiveSkillFactor >= 0.45f ? 2 : 1);
        }
    }
}
#endif