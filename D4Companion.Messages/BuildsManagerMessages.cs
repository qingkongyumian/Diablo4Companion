namespace D4Companion.Messages
{
    public class MaxrollBuildsLoadedMessage
    {

    }

    public class RemoteDataSyncedMessage
    {
        public bool AnyFileUpdated { get; init; }
        public string CuratedVersion { get; init; } = string.Empty;
        public string BossLootVersion { get; init; } = string.Empty;
        public string Message { get; init; } = string.Empty;
    }
}
