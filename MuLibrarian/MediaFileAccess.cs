namespace MuLibrarian;

public static partial class MediaFileAccess
{
    public static Stream OpenRead(string path) => OpenPlatformRead(path);

    public static void DeleteFile(string path) => DeletePlatformFile(path);

    public static void DeleteFolder(string folderPath, IReadOnlyCollection<string> filePaths, IReadOnlyList<string> roots) =>
        DeletePlatformFolder(folderPath, filePaths, roots);

    public static string GetDisplayFileName(string path, string fallback) => GetPlatformDisplayFileName(path, fallback);

    public static string GetDisplayPath(string path) => GetPlatformDisplayPath(path);

    public static long GetFileLength(string path) => GetPlatformFileLength(path);

    private static partial Stream OpenPlatformRead(string path);
    private static partial void DeletePlatformFile(string path);
    private static partial void DeletePlatformFolder(string folderPath, IReadOnlyCollection<string> filePaths, IReadOnlyList<string> roots);
    private static partial string GetPlatformDisplayFileName(string path, string fallback);
    private static partial string GetPlatformDisplayPath(string path);
    private static partial long GetPlatformFileLength(string path);
}
