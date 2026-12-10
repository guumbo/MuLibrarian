using System.Collections.ObjectModel;

namespace MuLibrarian;

public partial class GenrePlaylistPage : MusicContentPage
{
    private readonly ObservableCollection<string> _filteredGenres = new();
    private readonly ObservableCollection<string> _selectedGenres = new();

    public GenrePlaylistPage()
    {
        InitializeComponent();
        AvailableGenresView.ItemsSource = _filteredGenres;
        SelectedGenresView.ItemsSource = _selectedGenres;
        InitializeStatusBar();
    }

    protected override async void OnAppearing()
    {
        base.OnAppearing();
        await InitializeSessionAsync();
        Session.RefreshBrowse();
        ApplyGenreFilter();
    }

    private void OnGenreFilterChanged(object? sender, TextChangedEventArgs e) => ApplyGenreFilter();

    private void ApplyGenreFilter()
    {
        _filteredGenres.Clear();
        var filter = GenreFilterEntry.Text?.Trim();
        foreach (var genre in Session.Genres.Where(name =>
                     !_selectedGenres.Contains(name, StringComparer.OrdinalIgnoreCase) &&
                     (string.IsNullOrEmpty(filter) || name.Contains(filter, StringComparison.OrdinalIgnoreCase))))
            _filteredGenres.Add(genre);

        GenreCountLabel.Text = $"{_filteredGenres.Count} of {Session.Genres.Count}";
    }

    private void OnClearGenreFilterClicked(object? sender, EventArgs e) => GenreFilterEntry.Text = string.Empty;

    private void OnAddGenreClicked(object? sender, EventArgs e)
    {
        if ((sender as Button)?.BindingContext is not string genre)
            return;

        if (!_selectedGenres.Contains(genre, StringComparer.OrdinalIgnoreCase))
            _selectedGenres.Add(genre);
        ApplyGenreFilter();
    }

    private void OnRemoveSelectedGenreClicked(object? sender, EventArgs e)
    {
        if ((sender as Button)?.BindingContext is string genre && _selectedGenres.Remove(genre))
            ApplyGenreFilter();
    }

    private List<MediaTrack> GetSelectedGenreTracks() => _selectedGenres
        .SelectMany(Session.GetGenrePlaylist)
        .DistinctBy(track => track.FilePath, StringComparer.OrdinalIgnoreCase)
        .ToList();

    private async void OnGenerateGenrePlaylistClicked(object? sender, EventArgs e)
    {
        if (_selectedGenres.Count == 0)
        {
            Session.ReportStatus("Add at least one genre to the selection first.");
            return;
        }
        var playlist = GetSelectedGenreTracks();
        if (playlist.Count == 0)
        {
            Session.ReportStatus("No tracks are tagged with the selected genres.");
            return;
        }
        try
        {
            await Session.PlayPlaylistAsync(playlist);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException or NotSupportedException)
        {
        }
    }

    private void OnQueueGenrePlaylistClicked(object? sender, EventArgs e)
    {
        if (_selectedGenres.Count == 0)
        {
            Session.ReportStatus("Add at least one genre to the selection first.");
            return;
        }

        var playlist = GetSelectedGenreTracks();
        if (playlist.Count == 0)
            Session.ReportStatus("No tracks are tagged with the selected genres.");
        else
        {
            Session.Queue(playlist);
            Session.ReportStatus($"Added {playlist.Count} tracks from {_selectedGenres.Count} selected genre(s) to Up Next.");
        }
    }
}
