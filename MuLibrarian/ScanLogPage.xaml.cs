namespace MuLibrarian;

public partial class ScanLogPage : MusicContentPage
{
    public ScanLogPage()
    {
        InitializeComponent();
        WarningsView.ItemsSource = Session.ScanWarnings;
        Session.ScanWarnings.CollectionChanged += (_, _) => UpdateEmptyState();
        InitializeStatusBar();
        UpdateEmptyState();
    }

    protected override async void OnAppearing()
    {
        base.OnAppearing();
        await InitializeSessionAsync();
        UpdateEmptyState();
    }

    private void UpdateEmptyState() => EmptyLogLabel.IsVisible = Session.ScanWarnings.Count == 0;

    private async void OnPerformanceClicked(object? sender, EventArgs e)
    {
        try
        {
            await Navigation.PushModalAsync(new NavigationPage(new ScanPerformancePage()));
        }
        catch (Exception ex) when (ex is InvalidOperationException or NotSupportedException)
        {
            Session.ReportStatus($"Could not open scan performance history: {ex.Message}");
        }
    }

    private async void OnExportDatabaseClicked(object? sender, EventArgs e)
    {
        try
        {
            var destination = await FolderPickerService.PickFolderAsync();
            if (string.IsNullOrWhiteSpace(destination))
                return;

            await Session.ExportDatabaseAsync(destination);
            Session.ReportStatus("SQLite database exported successfully.");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NotSupportedException or InvalidOperationException or ArgumentException or SQLite.SQLiteException)
        {
            Session.ReportStatus($"Could not export the SQLite database: {ex.Message}");
        }
    }
}
