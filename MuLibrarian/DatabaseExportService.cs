namespace MuLibrarian;

public static partial class DatabaseExportService
{
    public static Task ExportFileAsync(string sourceFile, string destinationFolder)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(sourceFile);
        ArgumentException.ThrowIfNullOrWhiteSpace(destinationFolder);
        var fileName = $"MusicLibrary-{DateTime.UtcNow:yyyyMMdd-HHmmss-fff}.db3";
        return ExportPlatformFileAsync(sourceFile, destinationFolder, fileName);
    }

    private static partial Task ExportPlatformFileAsync(string sourceFile, string destinationFolder, string fileName);
}
