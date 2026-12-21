using System.Diagnostics;

namespace RepairTasksEvolved.Core
{
    /// <summary>
    /// Relógio monotônico de alta resolução baseado em Stopwatch para cálculo seguro de deltaTime.
    /// </summary>
    public static class MonotonicClock
    {
        private static readonly double InvFrequency = 1.0 / Stopwatch.Frequency;

        public static long GetTimestamp() => Stopwatch.GetTimestamp();

        public static double GetElapsedSeconds(long startTimestamp, long endTimestamp)
        {
            if (startTimestamp <= 0 || endTimestamp <= startTimestamp)
            {
                return 0.0;
            }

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

            if (double.IsNaN(elapsed) || double.IsInfinity(elapsed) || elapsed < minDelta)
            {
                return minDelta;
            }

            if (elapsed > maxDelta)
            {
                return maxDelta;
            }

            return (float)elapsed;
        }
    }
}