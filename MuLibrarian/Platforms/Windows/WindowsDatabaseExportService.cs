namespace MuLibrarian;

public static partial class DatabaseExportService
{
    private static partial Task ExportPlatformFileAsync(string sourceFile, string destinationFolder, string fileName)
    {
        if (!Directory.Exists(destinationFolder))
            throw new DirectoryNotFoundException($"The export folder does not exist: {destinationFolder}");

        var destinationPath = Path.Combine(destinationFolder, fileName);
        File.Copy(sourceFile, destinationPath, overwrite: false);
        return Task.CompletedTask;
    }
}
