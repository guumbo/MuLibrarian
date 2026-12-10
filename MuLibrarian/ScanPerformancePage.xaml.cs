using System.Globalization;

namespace MuLibrarian;

public partial class ScanPerformancePage : ContentPage
{
    private bool backNavigationInProgress;

    public ScanPerformancePage()
    {
        InitializeComponent();
    }

    private async void OnCloseClicked(object? sender, EventArgs e) => await Navigation.PopModalAsync();

    protected override bool OnBackButtonPressed()
    {
        if (!backNavigationInProgress)
            NavigateBackToNowPlaying();
        return true;
    }

    private async void NavigateBackToNowPlaying()
    {
        backNavigationInProgress = true;
        try
        {
            await Navigation.PopModalAsync();
            await Shell.Current.GoToAsync("//now-playing");
        }
        catch (Exception ex) when (ex is InvalidOperationException or NotSupportedException)
        {
            MuLibrarianSession.Current.ReportStatus($"Could not navigate back: {ex.Message}");
        }
        finally
        {
            backNavigationInProgress = false;
        }
    }

    protected override async void OnAppearing()
    {
        base.OnAppearing();
        try
        {
            var records = await MuLibrarianSession.Current.GetScanPerformanceAsync();
            PerformanceView.ItemsSource = records.Select(FormatRecord).ToList();
            RecommendationLabel.Text = BuildRecommendation(records);
        }
        catch (SQLite.SQLiteException ex)
        {
            RecommendationLabel.Text = $"Could not load scan performance history: {ex.Message}";
        }
    }

    private static string BuildRecommendation(IReadOnlyList<ScanPerformanceRecord> records)
    {
        const string baseline = "The current scanner uses 1 discovery worker and 1 metadata worker. Discovery and metadata overlap, so their times are not additive. Worker recommendations below are test candidates, not proven optimal settings.";
        if (records.Count == 0)
            return $"{baseline}{Environment.NewLine}{Environment.NewLine}Run a scan to record a baseline before changing worker counts.";

        var latest = records[0];
        var nextTest = latest.DatabaseMilliseconds >= latest.DiscoveryMilliseconds && latest.DatabaseMilliseconds >= latest.MetadataReadMilliseconds
            ? "Database updates took the longest measured phase; batch/transaction tuning is a better next test than adding file workers."
            : latest.MetadataReadMilliseconds >= latest.DiscoveryMilliseconds
                ? "Metadata reading took longer than discovery; compare a run with 2 metadata workers against this 1-worker baseline. SD-card providers may serialize reads, so keep the setting only if elapsed time improves."
                : "Directory discovery took longer than metadata reads; compare 2 discovery workers over separate performer folders only if the Android document provider permits concurrent queries.";

        return $"{baseline}{Environment.NewLine}{Environment.NewLine}Latest scan: {latest.CompletedUtc.ToLocalTime():g}. {nextTest}";
    }

    private static string FormatRecord(ScanPerformanceRecord record)
    {
        var started = record.StartedUtc.ToLocalTime().ToString("g", CultureInfo.CurrentCulture);
        return $"{started} — {record.SourceType}; {record.RootFolderCount} roots; {record.DiscoveredFiles:N0} discovered, {record.ScannedFiles:N0} scanned, {record.WarningCount} warnings.{Environment.NewLine}" +
               $"Workers: discovery {record.DiscoveryWorkers}, metadata {record.MetadataWorkers}. Time: total {FormatDuration(record.TotalMilliseconds)}, discovery worker {FormatDuration(record.DiscoveryMilliseconds)}, metadata reads {FormatDuration(record.MetadataReadMilliseconds)} (worker {FormatDuration(record.MetadataWorkerMilliseconds)}), database {FormatDuration(record.DatabaseMilliseconds)}.";
    }

    private static string FormatDuration(long milliseconds) =>
        TimeSpan.FromMilliseconds(milliseconds).ToString(@"h\:mm\:ss\.fff");
}
