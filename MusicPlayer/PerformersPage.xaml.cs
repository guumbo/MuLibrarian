using System.Collections.ObjectModel;

namespace MusicPlayer;

public partial class PerformersPage : MusicContentPage
{
    private readonly ObservableCollection<string> _filteredPerformers = new();

    public PerformersPage()
    {
        InitializeComponent();
        PerformersView.ItemsSource = _filteredPerformers;
        InitializeStatusBar();
    }

    protected override async void OnAppearing()
    {
        base.OnAppearing();
        await InitializeSessionAsync();
        Session.RefreshBrowse();
        ApplyPerformerFilter();
    }

    private void OnPerformerFilterChanged(object? sender, TextChangedEventArgs e) => ApplyPerformerFilter();

    private void ApplyPerformerFilter()
    {
        _filteredPerformers.Clear();
        foreach (var performer in Session.Performers.Where(name => MusicPlayerSession.MatchesLikeFilter(name, PerformerFilterEntry.Text)))
            _filteredPerformers.Add(performer);
    }

    private async void OnPerformerSelected(object? sender, SelectionChangedEventArgs e)
    {
        if (e.CurrentSelection.FirstOrDefault() is not string performer)
            return;

        Session.SelectedPerformer = performer;
        Session.RefreshBrowse();
        Session.ReportStatus($"Showing albums by {performer}.");
        await Shell.Current.GoToAsync("//albums");
    }

    private void OnClearPerformerFilterClicked(object? sender, EventArgs e)
    {
        PerformerFilterEntry.Text = string.Empty;
        Session.SelectedPerformer = null;
        PerformersView.SelectedItem = null;
        Session.RefreshBrowse();
        Session.ReportStatus("Showing all performers.");
    }
}
