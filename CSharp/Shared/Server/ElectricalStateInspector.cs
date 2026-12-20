using Barotrauma;
using Barotrauma.Items.Components;

namespace RepairTasksEvolved.Server
{
    public static class ElectricalStateInspector
    {
        private const float LiveVoltageThreshold = 0.10f;

        public static bool IsEnergized(Item? item)
        {
            if (item == null || item.Removed)
            {
                return false;
            }

            if (item.GetComponent<Reactor>() is Reactor reactor)
            {
                return !MathUtils.NearlyEqual(reactor.CurrPowerConsumption, 0.0f, LiveVoltageThreshold);
            }

            if (item.GetComponent<Powered>() is Powered powered)
            {
                return powered.Voltage >= LiveVoltageThreshold;
            }

            // Espelha Repairable.CheckCharacterSuccess: sem componente Powered, não há isenção de item desenergizado.
            return true;
        }
    }
}