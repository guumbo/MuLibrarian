using System.Collections.ObjectModel;

namespace MusicPlayer;

public partial class AlbumsPage : MusicContentPage
{
    private readonly ObservableCollection<AlbumGroup> _filteredAlbums = new();

    public AlbumsPage()
    {
        InitializeComponent();
        AlbumsView.ItemsSource = _filteredAlbums;
        InitializeStatusBar();
    }

    protected override async void OnAppearing()
    {
        base.OnAppearing();
        await InitializeSessionAsync();
        Session.RefreshBrowse();
        ApplyAlbumFilter();
    }

    private void OnAlbumFilterChanged(object? sender, TextChangedEventArgs e) => ApplyAlbumFilter();

    private void ApplyAlbumFilter()
    {
        _filteredAlbums.Clear();
        var filter = AlbumFilterEntry.Text;
        foreach (var album in Session.Albums.Where(album =>
                     MusicPlayerSession.MatchesLikeFilter(album.Title, filter) ||
                     MusicPlayerSession.MatchesLikeFilter(album.Performer, filter)))
            _filteredAlbums.Add(album);
    }

    private void OnClearFilterClicked(object? sender, EventArgs e)
    {
        AlbumFilterEntry.Text = string.Empty;
        Session.SelectedPerformer = null;
        Session.RefreshBrowse();
        ApplyAlbumFilter();
        Session.ReportStatus("Showing albums from all performers.");
    }

    private async void OnAlbumPlayClicked(object? sender, EventArgs e)
    {
        if ((sender as Button)?.BindingContext is not AlbumGroup album) return;
        try
        {
            await Session.PlayAlbumAsync(album.Tracks);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException or NotSupportedException)
        {
        }
    }

    private void OnAlbumQueueClicked(object? sender, EventArgs e)
    {
        if ((sender as Button)?.BindingContext is AlbumGroup album)
            Session.Queue(album.Tracks);
    }
}
