using Android.Provider;
using Microsoft.Maui.Storage;
using System.Security.Cryptography;
using System.Text;

namespace MuLibrarian;

internal static class AndroidFolderAccess
{
    public static bool IsTreeUri(string folder)
    {
        if (!Uri.TryCreate(folder, UriKind.Absolute, out var uri) ||
            !uri.Scheme.Equals("content", StringComparison.OrdinalIgnoreCase))
            return false;

        var androidUri = Android.Net.Uri.Parse(folder);
        return androidUri?.Path?.Contains("/tree/", StringComparison.Ordinal) == true;
    }

    public static string GetLegacyCacheRoot(string folder)
    {
        var key = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(folder)));
        return Path.Combine(FileSystem.AppDataDirectory, "selected-folders", key);
    }

    public static string GetDisplayPath(string path)
    {
        if (!Uri.TryCreate(path, UriKind.Absolute, out var parsedUri) ||
            !parsedUri.Scheme.Equals("content", StringComparison.OrdinalIgnoreCase))
            return path;

        var androidUri = Android.Net.Uri.Parse(path);
        if (androidUri is null || !string.Equals(androidUri.Authority, "com.android.externalstorage.documents", StringComparison.OrdinalIgnoreCase))
            return path;

        var uriPath = androidUri.Path ?? string.Empty;
        var documentId = uriPath.Contains("/document/", StringComparison.Ordinal)
            ? DocumentsContract.GetDocumentId(androidUri)
            : uriPath.Contains("/tree/", StringComparison.Ordinal)
                ? DocumentsContract.GetTreeDocumentId(androidUri)
                : null;
        if (string.IsNullOrWhiteSpace(documentId))
            return path;

        var separatorIndex = documentId.IndexOf(':');
        if (separatorIndex <= 0)
            return path;

        var volumeId = documentId[..separatorIndex];
        var rootPath = volumeId.Equals("primary", StringComparison.OrdinalIgnoreCase)
            ? "/storage/emulated/0"
            : $"/storage/{volumeId}";
        var relativePath = documentId[(separatorIndex + 1)..].Replace('\\', '/');
        var segments = relativePath.Split('/', StringSplitOptions.RemoveEmptyEntries);
        return segments.Length == 0 ? rootPath : $"{rootPath}/{string.Join('/', segments)}";
    }

    public static void EnumerateAudioFiles(string folder, Action<AndroidAudioDocument> onAudioFile)
    {
        if (!IsTreeUri(folder))
            throw new ArgumentException("The selected folder URI is invalid.", nameof(folder));

        var treeUri = Android.Net.Uri.Parse(folder)
            ?? throw new ArgumentException("The selected folder URI is invalid.", nameof(folder));
        var rootDocumentId = DocumentsContract.GetTreeDocumentId(treeUri);
        if (string.IsNullOrWhiteSpace(rootDocumentId))
            throw new IOException("The selected folder URI does not contain a document identifier.");

        var pendingDirectories = new Stack<(string DocumentId, string RelativePath)>();
        pendingDirectories.Push((rootDocumentId, string.Empty));
        var projection = new[]
        {
            DocumentsContract.Document.ColumnDocumentId,
            DocumentsContract.Document.ColumnDisplayName,
            DocumentsContract.Document.ColumnMimeType
        };
        var resolver = GetContentResolver();

        try
        {
            while (pendingDirectories.Count > 0)
            {
                var (documentId, relativePath) = pendingDirectories.Pop();
                var childrenUri = DocumentsContract.BuildChildDocumentsUriUsingTree(treeUri, documentId)
                    ?? throw new IOException($"Could not list documents in {relativePath}.");
                using var cursor = resolver.Query(childrenUri, projection, null, null, null)
                    ?? throw new IOException($"Could not list documents in {relativePath}.");

                var idColumn = cursor.GetColumnIndexOrThrow(DocumentsContract.Document.ColumnDocumentId);
                var nameColumn = cursor.GetColumnIndexOrThrow(DocumentsContract.Document.ColumnDisplayName);
                var mimeTypeColumn = cursor.GetColumnIndexOrThrow(DocumentsContract.Document.ColumnMimeType);
                while (cursor.MoveToNext())
                {
                    var childId = cursor.GetString(idColumn);
                    var displayName = Path.GetFileName(cursor.GetString(nameColumn) ?? string.Empty);
                    var mimeType = cursor.GetString(mimeTypeColumn);
                    if (string.IsNullOrWhiteSpace(childId) || string.IsNullOrWhiteSpace(displayName) ||
                        displayName is "." or "..")
                        continue;

                    var childRelativePath = Path.Combine(relativePath, displayName);
                    if (mimeType == DocumentsContract.Document.MimeTypeDir)
                    {
                        pendingDirectories.Push((childId, childRelativePath));
                        continue;
                    }

                    if (!MusicLibraryService.IsSupportedExtension(Path.GetExtension(displayName)))
                        continue;

                    var documentUri = DocumentsContract.BuildDocumentUriUsingTree(treeUri, childId)
                        ?? throw new IOException($"Could not resolve {displayName}.");
                    onAudioFile(new AndroidAudioDocument(documentUri.ToString()!, childRelativePath));
                }
            }
        }
        catch (Java.Lang.SecurityException ex)
        {
            throw new UnauthorizedAccessException("Android denied access to the selected folder.", ex);
        }
    }

    public static Stream OpenRead(string documentUri, bool requireSeek = false)
    {
        if (!Uri.TryCreate(documentUri, UriKind.Absolute, out var uri) ||
            !uri.Scheme.Equals("content", StringComparison.OrdinalIgnoreCase))
            throw new ArgumentException("The selected audio document URI is invalid.", nameof(documentUri));

        try
        {
            var stream = GetContentResolver().OpenInputStream(Android.Net.Uri.Parse(documentUri)!)
                ?? throw new IOException("Android could not open the selected audio document.");
            if (requireSeek && !stream.CanSeek)
            {
                stream.Dispose();
                throw new NotSupportedException("This Android document provider does not support seeking for metadata reads.");
            }
            return stream;
        }
        catch (Java.Lang.SecurityException ex)
        {
            throw new UnauthorizedAccessException("Android denied access to the selected audio document.", ex);
        }
    }

    public static void DeleteFolder(string folderPath, IReadOnlyCollection<string> filePaths, IReadOnlyList<string> roots)
    {
        var components = folderPath.Split(new[] { '/', '\\' }, StringSplitOptions.RemoveEmptyEntries);
        if (components.Length == 0 || !components[0].Equals("SAF", StringComparison.OrdinalIgnoreCase))
            throw new ArgumentException("The selected Android folder path is invalid.", nameof(folderPath));

        var treeDocumentId = filePaths
            .Where(IsTreeUri)
            .Select(path => DocumentsContract.GetTreeDocumentId(Android.Net.Uri.Parse(path)!))
            .FirstOrDefault();
        if (string.IsNullOrWhiteSpace(treeDocumentId))
            throw new InvalidOperationException("Could not identify the Android selected-folder source for this folder.");

        var treeUri = roots
            .Where(IsTreeUri)
            .Select(root => Android.Net.Uri.Parse(root)!)
            .FirstOrDefault(root => string.Equals(DocumentsContract.GetTreeDocumentId(root), treeDocumentId, StringComparison.Ordinal));
        if (treeUri is null)
            throw new UnauthorizedAccessException("The selected Android folder is no longer available in the granted folder list.");

        try
        {
            var documentId = treeDocumentId;
            foreach (var component in components.Skip(1))
                documentId = FindChildDirectoryId(treeUri, documentId, component);

            var folderUri = DocumentsContract.BuildDocumentUriUsingTree(treeUri, documentId)
                ?? throw new IOException($"Could not resolve the selected folder '{folderPath}'.");
            DeleteDocumentRecursively(treeUri, folderUri);
        }
        catch (Java.Lang.SecurityException ex)
        {
            throw new UnauthorizedAccessException("Android denied permission to delete the selected folder.", ex);
        }
    }

    public static string GetDisplayName(string documentUri, string fallback)
    {
        try
        {
            var uri = Android.Net.Uri.Parse(documentUri)
                ?? throw new ArgumentException("The selected audio document URI is invalid.", nameof(documentUri));
            using var cursor = GetContentResolver().Query(
                uri,
                new[] { DocumentsContract.Document.ColumnDisplayName },
                null,
                null,
                null);
            if (cursor is not null && cursor.MoveToFirst())
            {
                var displayName = cursor.GetString(0);
                if (!string.IsNullOrWhiteSpace(displayName))
                    return displayName;
            }
            return fallback;
        }
        catch (Java.Lang.SecurityException ex)
        {
            throw new UnauthorizedAccessException("Android denied access to the selected audio document name.", ex);
        }
    }

    public static long GetFileLength(string documentUri)
    {
        try
        {
            var uri = Android.Net.Uri.Parse(documentUri)
                ?? throw new ArgumentException("The selected audio document URI is invalid.", nameof(documentUri));
            using var descriptor = GetContentResolver().OpenAssetFileDescriptor(uri, "r")
                ?? throw new IOException("Android could not read the selected audio document properties.");
            if (descriptor.Length < 0)
                throw new NotSupportedException("This Android document provider does not report the audio file size.");
            return descriptor.Length;
        }
        catch (Java.Lang.SecurityException ex)
        {
            throw new UnauthorizedAccessException("Android denied access to the selected audio document properties.", ex);
        }
    }

    private static void DeleteDocumentRecursively(Android.Net.Uri treeUri, Android.Net.Uri documentUri)
    {
        var documentId = DocumentsContract.GetDocumentId(documentUri);
        var childrenUri = DocumentsContract.BuildChildDocumentsUriUsingTree(treeUri, documentId)
            ?? throw new IOException("Could not list the contents of the selected folder.");
        var children = new List<(Android.Net.Uri Uri, bool IsDirectory)>();
        using (var cursor = GetContentResolver().Query(
                   childrenUri,
                   new[] { DocumentsContract.Document.ColumnDocumentId, DocumentsContract.Document.ColumnMimeType },
                   null,
                   null,
                   null)
               ?? throw new IOException("Could not list the contents of the selected folder."))
        {
            while (cursor.MoveToNext())
            {
                var childId = cursor.GetString(0)
                    ?? throw new IOException("Android returned an invalid document identifier.");
                var childUri = DocumentsContract.BuildDocumentUriUsingTree(treeUri, childId)
                    ?? throw new IOException("Could not resolve a child document in the selected folder.");
                children.Add((childUri, cursor.GetString(1) == DocumentsContract.Document.MimeTypeDir));
            }
        }

        foreach (var child in children)
        {
            if (child.IsDirectory)
                DeleteDocumentRecursively(treeUri, child.Uri);
            else if (!DocumentsContract.DeleteDocument(GetContentResolver(), child.Uri))
                throw new IOException($"Android could not delete document '{child.Uri}'.");
        }

        if (!DocumentsContract.DeleteDocument(GetContentResolver(), documentUri))
            throw new IOException($"Android could not delete folder '{documentUri}'.");
    }

    private static string FindChildDirectoryId(Android.Net.Uri treeUri, string parentDocumentId, string name)
    {
        var childrenUri = DocumentsContract.BuildChildDocumentsUriUsingTree(treeUri, parentDocumentId)
            ?? throw new IOException($"Could not list documents in '{name}'.");
        using var cursor = GetContentResolver().Query(
            childrenUri,
            new[] { DocumentsContract.Document.ColumnDocumentId, DocumentsContract.Document.ColumnDisplayName, DocumentsContract.Document.ColumnMimeType },
            null,
            null,
            null)
            ?? throw new IOException($"Could not list documents in '{name}'.");

        while (cursor.MoveToNext())
        {
            var childName = cursor.GetString(1);
            if (cursor.GetString(2) == DocumentsContract.Document.MimeTypeDir &&
                childName?.Equals(name, StringComparison.OrdinalIgnoreCase) == true)
                return cursor.GetString(0) ?? throw new IOException($"Android returned an invalid document identifier for '{name}'.");
        }

        throw new DirectoryNotFoundException($"Could not find folder '{name}' in the selected Android folder.");
    }

    public static void DeleteDocument(string documentUri)
    {
        var uri = Android.Net.Uri.Parse(documentUri)
            ?? throw new ArgumentException("The selected audio document URI is invalid.", nameof(documentUri));

        try
        {
            if (!DocumentsContract.DeleteDocument(GetContentResolver(), uri))
                throw new IOException("Android could not delete the selected audio document.");
        }
        catch (Java.Lang.SecurityException ex)
        {
            throw new UnauthorizedAccessException("Android denied permission to delete the selected audio document.", ex);
        }
    }

    public static void CopyFileToFolder(string folderTreeUri, string sourceFile, string fileName)
    {
        if (!IsTreeUri(folderTreeUri))
            throw new ArgumentException("Choose a writable Android folder for the database export.", nameof(folderTreeUri));

        var treeUri = Android.Net.Uri.Parse(folderTreeUri)
            ?? throw new ArgumentException("The selected export folder URI is invalid.", nameof(folderTreeUri));
        try
        {
            var destinationUri = DocumentsContract.CreateDocument(
                GetContentResolver(),
                treeUri,
                "application/vnd.sqlite3",
                fileName)
                ?? throw new IOException("Android could not create the database export in the selected folder.");
            using var input = File.OpenRead(sourceFile);
            using var output = GetContentResolver().OpenOutputStream(destinationUri, "w")
                ?? throw new IOException("Android could not open the database export for writing.");
            input.CopyTo(output);
            output.Flush();
        }
        catch (Java.Lang.SecurityException ex)
        {
            throw new UnauthorizedAccessException("Android denied write access to the selected export folder.", ex);
        }
    }

    public static TagLib.File.IFileAbstraction CreateFileAbstraction(string documentUri, string displayPath) =>
        new AndroidDocumentFileAbstraction(documentUri, displayPath);

    private static Android.Content.ContentResolver GetContentResolver() =>
        Android.App.Application.Context?.ContentResolver
        ?? throw new InvalidOperationException("The Android content resolver is unavailable.");

    private sealed class AndroidDocumentFileAbstraction(string documentUri, string displayPath) : TagLib.File.IFileAbstraction
    {
        public string Name => displayPath;
        public Stream ReadStream => OpenRead(documentUri, requireSeek: true);
        public Stream WriteStream => throw new NotSupportedException("Writing to selected music documents is not supported.");
        public void CloseStream(Stream stream) => stream.Dispose();
    }
}

internal sealed record AndroidAudioDocument(string Uri, string RelativePath);
