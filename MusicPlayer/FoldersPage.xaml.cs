#if WINDOWS
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
#endif

namespace MusicPlayer;

public partial class FoldersPage : MusicContentPage
{
    public FoldersPage()
    {
        InitializeComponent();
        FoldersView.ItemsSource = Session.Folders;
#if WINDOWS
        FoldersScrollView.HandlerChanged += OnFolderScrollHandlerChanged;
        FoldersView.HandlerChanged += OnFolderScrollHandlerChanged;
#endif
        InitializeStatusBar();
    }

#if WINDOWS
    private void OnFolderScrollHandlerChanged(object? sender, EventArgs e) =>
        Dispatcher.Dispatch(ApplyFolderScrollbarColors);

    private void ApplyFolderScrollbarColors()
    {
        var pending = new Stack<DependencyObject>();
        if (FoldersScrollView.Handler?.PlatformView is DependencyObject scrollView)
            pending.Push(scrollView);
        if (FoldersView.Handler?.PlatformView is DependencyObject collectionView)
            pending.Push(collectionView);

        var midnightBlue = Windows.UI.Color.FromArgb(255, 25, 25, 112);
        while (pending.Count > 0)
        {
            var element = pending.Pop();
            if (element is ScrollViewer scrollViewer)
            {
                scrollViewer.Resources["ScrollBarThumbBackground"] = new Microsoft.UI.Xaml.Media.SolidColorBrush(midnightBlue);
                scrollViewer.Resources["ScrollBarThumbBackgroundPointerOver"] = new Microsoft.UI.Xaml.Media.SolidColorBrush(midnightBlue);
                scrollViewer.Resources["ScrollBarThumbBackgroundPressed"] = new Microsoft.UI.Xaml.Media.SolidColorBrush(midnightBlue);
            }

            for (var index = 0; index < VisualTreeHelper.GetChildrenCount(element); index++)
                pending.Push(VisualTreeHelper.GetChild(element, index));
        }
    }
#endif

    protected override async void OnAppearing()
    {
        base.OnAppearing();
        await InitializeSessionAsync();
        ScanButton.IsEnabled = !Session.IsBusy;
    }

    private async void OnPickFolderClicked(object? sender, EventArgs e)
    {
        try
        {
            var folder = await FolderPickerService.PickFolderAsync();
            if (string.IsNullOrWhiteSpace(folder)) return;
            Session.AddFolder(folder);
            FolderEntry.Text = MediaFileAccess.GetDisplayPath(folder);
        }
        catch (UnauthorizedAccessException ex)
        {
            Session.ReportStatus($"Could not access the selected folder: {ex.Message}");
        }
        catch (InvalidOperationException ex)
        {
            Session.ReportStatus($"Could not open the folder picker: {ex.Message}");
        }
        catch (IOException ex)
        {
            Session.ReportStatus($"Could not select the folder: {ex.Message}");
        }
    }

    private void OnFolderSelectionChanged(object? sender, Microsoft.Maui.Controls.SelectionChangedEventArgs e)
    {
        var folder = e.CurrentSelection.FirstOrDefault() as string;
        FolderEntry.Text = folder is null ? string.Empty : MediaFileAccess.GetDisplayPath(folder);
    }

    private void OnRemoveFolderClicked(object? sender, EventArgs e)
    {
        if (FoldersView.SelectedItem is string folder)
        {
            Session.RemoveFolder(folder);
            FoldersView.SelectedItem = null;
        }
    }

    private async void OnScanClicked(object? sender, EventArgs e)
    {
        if (Session.Folders.Count == 0)
        {
            Session.ReportStatus("Add at least one folder before scanning.");
            return;
        }

        ScanButton.IsEnabled = false;
#if ANDROID
        var scanServiceStarted = false;
#endif
        try
        {
#if ANDROID
            AndroidLibraryScanServiceController.Start();
            scanServiceStarted = true;
#endif
            var progress = new Progress<LibraryScanProgress>(Session.UpdateScanProgress);
            await Session.ScanAsync(progress);
        }
        catch (SQLite.SQLiteException ex)
        {
            Session.ReportStatus($"Could not update the library database: {ex.Message}");
        }
        catch (IOException ex)
        {
            Session.ReportStatus($"Scan failed while reading files: {ex.Message}");
        }
        catch (UnauthorizedAccessException ex)
        {
            Session.ReportStatus($"Scan access denied: {ex.Message}");
        }
        catch (InvalidOperationException ex)
        {
            Session.ReportStatus($"Could not keep the scan running: {ex.Message}");
        }
        catch (ArgumentException ex)
        {
            Session.ReportStatus($"A folder path is invalid: {ex.Message}");
        }
        finally
        {
#if ANDROID
            if (scanServiceStarted)
                AndroidLibraryScanServiceController.Stop();
#endif
            ScanButton.IsEnabled = true;
        }
    }

}
