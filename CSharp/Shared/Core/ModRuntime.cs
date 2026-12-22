using System;
using System.Diagnostics;
using Barotrauma;
using Microsoft.Xna.Framework;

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

    /// <summary>
    /// Wrapper centralizado sobre o DebugConsole do Barotrauma com prefixo consistente.
    /// </summary>
    public static class ModLog
    {
        public static void Info(string message)
        {
            DebugConsole.NewMessage($"{ModConstants.LogPrefix} {message}", Color.Cyan);
        }

        public static void Warn(string message)
        {
            DebugConsole.AddWarning($"{ModConstants.LogPrefix} {message}");
        }

        public static void Error(string message, Exception? exception = null)
        {
            if (exception != null)
            {
                DebugConsole.ThrowError($"{ModConstants.LogPrefix} {message}: {exception}");
                return;
            }

            DebugConsole.ThrowError($"{ModConstants.LogPrefix} {message}");
        }
    }

    /// <summary>
    /// Relógio monotônico de alta resolução baseado em Stopwatch para cálculo seguro de deltaTime.
    /// </summary>
    public static class MonotonicClock
    {
        private static readonly double InvFrequency = 1.0 / Stopwatch.Frequency;

        public static long GetTimestamp() => Stopwatch.GetTimestamp();

        public static double GetElapsedSeconds(long startTimestamp, long endTimestamp)
        {
            if (startTimestamp <= 0 || endTimestamp <= startTimestamp) return 0.0;

            return (endTimestamp - startTimestamp) * InvFrequency;
        }

        public static float ComputeClampedDelta(ref long lastTimestamp, float minDelta, float maxDelta)
        {
            long now = Stopwatch.GetTimestamp();
            if (lastTimestamp <= 0)
            {
                lastTimestamp = now;
                return minDelta;
            }

            double elapsed = (now - lastTimestamp) * InvFrequency;
            lastTimestamp = now;

            if (double.IsNaN(elapsed) || double.IsInfinity(elapsed) || elapsed < minDelta) return minDelta;

            if (elapsed > maxDelta) return maxDelta;

            return (float)elapsed;
        }
    }
}
