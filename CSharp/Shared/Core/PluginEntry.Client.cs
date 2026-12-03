#if CLIENT
using RepairTasksEvolved.Client;

namespace RepairTasksEvolved.Core
{
    public sealed partial class PluginEntry
    {
        public ClientSessionController ClientController { get; } = new ClientSessionController();

        partial void InitializeClient()
        {
            ClientController.Initialize();
        }

        partial void UpdateClient(float deltaTime)
        {
            ClientController.Update(deltaTime);
        }

        partial void DisposeClient()
        {
            ClientController.Dispose();
        }
    }
}
#endif