namespace MuLibrarian;

public static partial class MediaFileAccess
{
    private static partial Stream OpenPlatformRead(string path) => File.OpenRead(path);

    private static partial void DeletePlatformFile(string path) => File.Delete(path);

    private static partial void DeletePlatformFolder(string folderPath, IReadOnlyCollection<string> filePaths, IReadOnlyList<string> roots) =>
        Directory.Delete(folderPath, recursive: true);

    private static partial string GetPlatformDisplayFileName(string path, string fallback) =>
        Path.GetFileName(path) is { Length: > 0 } fileName ? fileName : fallback;

    private static partial string GetPlatformDisplayPath(string path) => path;

    private static partial long GetPlatformFileLength(string path) => new FileInfo(path).Length;
}
