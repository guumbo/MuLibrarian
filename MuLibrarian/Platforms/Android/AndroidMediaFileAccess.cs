namespace MuLibrarian;

public static partial class MediaFileAccess
{
    private static partial Stream OpenPlatformRead(string path) =>
        AndroidFolderAccess.IsTreeUri(path) ? AndroidFolderAccess.OpenRead(path) : File.OpenRead(path);

    private static partial void DeletePlatformFile(string path)
    {
        if (AndroidFolderAccess.IsTreeUri(path))
            AndroidFolderAccess.DeleteDocument(path);
        else
            File.Delete(path);
    }

    private static partial void DeletePlatformFolder(string folderPath, IReadOnlyCollection<string> filePaths, IReadOnlyList<string> roots)
    {
        if (filePaths.Any(AndroidFolderAccess.IsTreeUri))
            AndroidFolderAccess.DeleteFolder(folderPath, filePaths, roots);
        else
            Directory.Delete(folderPath, recursive: true);
    }

    private static partial string GetPlatformDisplayFileName(string path, string fallback) =>
        AndroidFolderAccess.IsTreeUri(path)
            ? AndroidFolderAccess.GetDisplayName(path, fallback)
            : Path.GetFileName(path) is { Length: > 0 } fileName ? fileName : fallback;

    private static partial string GetPlatformDisplayPath(string path) => AndroidFolderAccess.GetDisplayPath(path);

    private static partial long GetPlatformFileLength(string path) =>
        AndroidFolderAccess.IsTreeUri(path) ? AndroidFolderAccess.GetFileLength(path) : new FileInfo(path).Length;
}
