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

            Reactor? reactor = item.GetComponent<Reactor>();
            if (reactor != null)
            {
                if (reactor.FissionRate > 1.0f || reactor.Voltage > LiveVoltageThreshold)
                {
                    return true;
                }
            }

            PowerContainer? battery = item.GetComponent<PowerContainer>();
            if (battery != null)
            {
                if (battery.Charge > 0.05f || battery.Voltage > LiveVoltageThreshold)
                {
                    return true;
                }
            }

            PowerTransfer? transfer = item.GetComponent<PowerTransfer>();
            if (transfer != null)
            {
                if (transfer.Voltage > LiveVoltageThreshold || (transfer.HasPower && transfer.PowerLoad > 0.1f))
                {
                    return true;
                }
            }

            foreach (Powered powered in item.GetComponents<Powered>())
            {
                if (powered.Voltage > LiveVoltageThreshold)
                {
                    return true;
                }
            }

            return false;
        }
    }
}