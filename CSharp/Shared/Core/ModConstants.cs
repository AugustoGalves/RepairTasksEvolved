namespace RepairTasksEvolved.Core
{
    /// <summary>
    /// Constantes globais do mod compartilhadas entre cliente e servidor.
    /// Valores configuráveis permanecem centralizados em ModSettings.
    /// </summary>
    public static class ModConstants
    {
        public const string ModName = "Repair Tasks Evolved";
        public const string ModDirectoryFallback = "RepairTasksEvolved";
        public const string HarmonyId = "com.repairtasksevolved.mod";
        public const string LogPrefix = "[RepairTasksEvolved]";

        public const string SettingsDirectoryName = "RepairTasksEvolved";
        public const string SettingsFileName = "ModSettings.xml";

        public const float MinFrameDeltaSeconds = 0.001f;
        public const float MaxFrameDeltaSeconds = 0.25f;
        public const float ClientHelloRetryIntervalSeconds = 1.5f;
    }
}