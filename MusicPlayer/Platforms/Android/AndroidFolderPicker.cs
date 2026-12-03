using Android.App;
using Android.Content;
using Android.Content.PM;
using Android.OS;
using Microsoft.Maui.ApplicationModel;

namespace MusicPlayer;

public static partial class FolderPickerService
{
    private static partial Task<string?> PickPlatformFolderAsync()
    {
        var activity = Platform.CurrentActivity as MainActivity
            ?? throw new InvalidOperationException("The Android activity is unavailable.");
        return activity.PickFolderAsync();
    }
}
