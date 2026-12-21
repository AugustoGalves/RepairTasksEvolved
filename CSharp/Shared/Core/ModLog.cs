using System;
using Barotrauma;
using Microsoft.Xna.Framework;

namespace RepairTasksEvolved.Core
{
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
}