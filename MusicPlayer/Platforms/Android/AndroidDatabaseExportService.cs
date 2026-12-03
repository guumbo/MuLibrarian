namespace MusicPlayer;

public static partial class DatabaseExportService
{
    private static partial Task ExportPlatformFileAsync(string sourceFile, string destinationFolder, string fileName) =>
        Task.Run(() => AndroidFolderAccess.CopyFileToFolder(destinationFolder, sourceFile, fileName));
}
