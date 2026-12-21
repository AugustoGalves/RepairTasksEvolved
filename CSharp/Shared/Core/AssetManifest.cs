using System;
using System.IO;

namespace RepairTasksEvolved.Core
{
    /// <summary>
    /// Manifesto único dos caminhos relativos dos assets gráficos do mod.
    /// Sincronizado com filelist.xml.
    /// </summary>
    public static class AssetManifest
    {
        public const string Screwdriver = "Sprites/Items/Screwdriver.png";
        public const string Screwdriver2 = "Sprites/Items/Screwdriver2.png";

        public const string BallastTankFilterClean = "Sprites/LargePump/BallardTankFilterClean.png";
        public const string BallastTankFilterDirty = "Sprites/LargePump/BallardTankFilterDirty.png";
        public const string Sprayer = "Sprites/LargePump/Sprayer.png";

        public const string ElectricPanelOpenedCropped = "Sprites/PowerDistributor/ElectricPanelOpenedCropped.png";
        public const string SsrHeatsinkAssembly = "Sprites/PowerDistributor/SsrHeatsinkAssembly.png";

        public static string NormalizeRelativePath(string relativePath)
        {
            if (string.IsNullOrWhiteSpace(relativePath))
            {
                return string.Empty;
            }

            return relativePath.Trim().Replace('\\', '/').TrimStart('/');
        }

        public static string ResolveFullPath(string relativePath)
        {
            string normalized = NormalizeRelativePath(relativePath);
            if (string.IsNullOrEmpty(normalized))
            {
                return string.Empty;
            }

            string[] segments = normalized.Split('/', StringSplitOptions.RemoveEmptyEntries);
            string fullPath = PluginEntry.GetModRootDirectory();
            for (int i = 0; i < segments.Length; i++)
            {
                fullPath = Path.Combine(fullPath, segments[i]);
            }

            return fullPath;
        }
    }
}