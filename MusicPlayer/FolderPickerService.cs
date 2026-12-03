namespace MusicPlayer;

public static partial class FolderPickerService
{
    public static Task<string?> PickFolderAsync() => PickPlatformFolderAsync();

    private static partial Task<string?> PickPlatformFolderAsync();
}
