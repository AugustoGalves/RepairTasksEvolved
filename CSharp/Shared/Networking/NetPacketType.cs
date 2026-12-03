namespace RepairTasksEvolved.Networking
{
    public enum NetPacketType : byte
    {
        ClientHello = 1,
        SyncSettings = 2,
        StartMinigame = 3,
        SubmitResult = 4,
        EndMinigame = 5,
        NotifyMessage = 6,
        UpdateSettings = 7
    }
}
