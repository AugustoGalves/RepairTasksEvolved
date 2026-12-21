using Barotrauma;
using Barotrauma.Items.Components;

namespace RepairTasksEvolved.Server
{
    public static class ElectricalStateInspector
    {
        private const float ReactorPowerTolerance = 0.10f;
        private const float LiveVoltageThreshold = 0.10f;

        public static bool IsEnergized(Item? item)
        {
            if (item == null || item.Removed)
            {
                return false;
            }

            if (item.GetComponent<Reactor>() is Reactor reactor)
            {
                return float.IsFinite(reactor.CurrPowerConsumption) &&
                       !MathUtils.NearlyEqual(reactor.CurrPowerConsumption, 0.0f, ReactorPowerTolerance);
            }

            if (item.GetComponent<Powered>() is Powered powered)
            {
                return float.IsFinite(powered.Voltage) && powered.Voltage >= LiveVoltageThreshold;
            }

            // Espelha Repairable.CheckCharacterSuccess: sem componente Powered, não há isenção de item desenergizado.
            return true;
        }
    }
}