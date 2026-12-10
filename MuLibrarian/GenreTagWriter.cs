using Microsoft.Win32.SafeHandles;

namespace MuLibrarian;

internal static class GenreTagWriter
{
    public static void Write(string path, IReadOnlyList<string> genres)
    {
#if ANDROID
        using var audioFile = AndroidFolderAccess.IsTreeUri(path)
            ? TagLib.File.Create(new WritableAndroidDocument(path))
            : TagLib.File.Create(path);
#else
        using var audioFile = TagLib.File.Create(path);
#endif
        audioFile.Tag.Genres = genres.ToArray();
        audioFile.Save();
    }

#if ANDROID
    private sealed class WritableAndroidDocument(string path) : TagLib.File.IFileAbstraction
    {
        public string Name => MediaFileAccess.GetDisplayFileName(path, path);
        public Stream ReadStream => AndroidFolderAccess.OpenRead(path, requireSeek: true);
        public Stream WriteStream
        {
            get
            {
                try
                {
                    var uri = Android.Net.Uri.Parse(path) ?? throw new ArgumentException("Invalid audio document URI.");
                    var resolver = Android.App.Application.Context?.ContentResolver
                        ?? throw new InvalidOperationException("The Android content resolver is unavailable.");
                    using var descriptor = resolver.OpenFileDescriptor(uri, "rw")
                        ?? throw new IOException("Android could not open the audio file for writing.");
                    var handle = new SafeFileHandle((IntPtr)descriptor.DetachFd(), ownsHandle: true);
                    try
                    {
                        var stream = new FileStream(handle, FileAccess.ReadWrite);
                        if (!stream.CanSeek)
                        {
                            stream.Dispose();
                            throw new NotSupportedException("The document provider does not support seekable writes.");
                        }
                        return stream;
                    }
                    catch
                    {
                        handle.Dispose();
                        throw;
                    }
                }
                catch (Java.Lang.SecurityException ex)
                {
                    throw new UnauthorizedAccessException("Android denied write access to the audio file. Select the folder again with write permission.", ex);
                }
                catch (Java.IO.IOException ex)
                {
                    throw new IOException("Android could not open the audio file for writing.", ex);
                }
            }
        }
        public void CloseStream(Stream stream) => stream.Dispose();
    }
#endif
}

public sealed record GenreSaveResult(int SavedFiles, int TotalFiles, IReadOnlyList<string> Failures);
