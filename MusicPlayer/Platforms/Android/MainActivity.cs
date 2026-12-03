using Android.App;
using Android.Content.PM;
using Android.OS;

namespace MusicPlayer
{
    [Activity(Theme = "@style/AppTheme", MainLauncher = true, LaunchMode = LaunchMode.SingleTop, ConfigurationChanges = ConfigChanges.ScreenSize | ConfigChanges.Orientation | ConfigChanges.UiMode | ConfigChanges.ScreenLayout | ConfigChanges.SmallestScreenSize | ConfigChanges.Density)]
    public class MainActivity : MauiAppCompatActivity
    {
        private const int FolderPickerRequestCode = 8241;
        private TaskCompletionSource<string?>? _folderPickerCompletion;

        public Task<string?> PickFolderAsync()
        {
            if (_folderPickerCompletion is not null)
                throw new InvalidOperationException("A folder picker is already open.");

            var completion = new TaskCompletionSource<string?>(TaskCreationOptions.RunContinuationsAsynchronously);
            _folderPickerCompletion = completion;
            var intent = new Android.Content.Intent(Android.Content.Intent.ActionOpenDocumentTree);
            intent.AddFlags(Android.Content.ActivityFlags.GrantReadUriPermission |
                            Android.Content.ActivityFlags.GrantWriteUriPermission |
                            Android.Content.ActivityFlags.GrantPersistableUriPermission);
            try
            {
                StartActivityForResult(intent, FolderPickerRequestCode);
            }
            catch (Android.Content.ActivityNotFoundException ex)
            {
                _folderPickerCompletion = null;
                throw new InvalidOperationException("No Android document picker is available.", ex);
            }
            catch (Java.Lang.SecurityException ex)
            {
                _folderPickerCompletion = null;
                throw new UnauthorizedAccessException("Android could not open the folder picker.", ex);
            }
            return completion.Task;
        }

        protected override void OnActivityResult(int requestCode, Android.App.Result resultCode, Android.Content.Intent? data)
        {
            base.OnActivityResult(requestCode, resultCode, data);
            if (requestCode != FolderPickerRequestCode || _folderPickerCompletion is not { } completion)
                return;

            _folderPickerCompletion = null;
            if (resultCode != Android.App.Result.Ok || data?.Data is not { } folderUri)
            {
                completion.TrySetResult(null);
                return;
            }

            try
            {
                var permissionFlags = data.Flags &
                    (Android.Content.ActivityFlags.GrantReadUriPermission | Android.Content.ActivityFlags.GrantWriteUriPermission);
                if ((permissionFlags & Android.Content.ActivityFlags.GrantReadUriPermission) == 0)
                {
                    completion.TrySetException(new UnauthorizedAccessException("Android did not grant read access to the selected folder."));
                    return;
                }
                ContentResolver?.TakePersistableUriPermission(folderUri, permissionFlags);
                completion.TrySetResult(folderUri.ToString());
            }
            catch (Java.Lang.SecurityException ex)
            {
                completion.TrySetException(new UnauthorizedAccessException("Could not retain access to the selected folder.", ex));
            }
        }
    }
}
