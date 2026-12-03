using SQLite;

namespace MusicPlayer;

public sealed class ScanPerformanceRecord
{
    [PrimaryKey, AutoIncrement]
    public int Id { get; set; }

    public DateTime StartedUtc { get; set; }
    public DateTime CompletedUtc { get; set; }
    public string SourceType { get; set; } = string.Empty;
    public int RootFolderCount { get; set; }
    public int DiscoveryWorkers { get; set; }
    public int MetadataWorkers { get; set; }
    public int DiscoveredFiles { get; set; }
    public int ScannedFiles { get; set; }
    public int WarningCount { get; set; }
    public long DiscoveryMilliseconds { get; set; }
    public long MetadataReadMilliseconds { get; set; }
    public long MetadataWorkerMilliseconds { get; set; }
    public long DatabaseMilliseconds { get; set; }
    public long TotalMilliseconds { get; set; }
}
