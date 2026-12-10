namespace MuLibrarian;

public partial class MainPage : MusicContentPage
{
    private readonly IDispatcherTimer _playbackTimer;
    private bool _isUpdatingSeekBar;

    public MainPage()
    {
        InitializeComponent();
        InitializeStatusBar();
        Session.StatusChanged += OnSessionChanged;
        _playbackTimer = Dispatcher.CreateTimer();
        _playbackTimer.Interval = TimeSpan.FromSeconds(1);
        _playbackTimer.Tick += (_, _) =>
        {
            UpdatePlaybackTime();
            Session.SavePlaybackPosition();
        };
    }

    protected override async void OnAppearing()
    {
        base.OnAppearing();
        await InitializeSessionAsync();
        UpdateTrack();
        _playbackTimer.Start();
    }

    protected override void OnDisappearing()
    {
        Session.SavePlaybackPosition(force: true);
        _playbackTimer.Stop();
        base.OnDisappearing();
    }

    private void OnSessionChanged(object? sender, EventArgs e) => MainThread.BeginInvokeOnMainThread(UpdateTrack);

    private void UpdateTrack()
    {
        PlayPauseButton.Text = Session.IsPlaybackActive ? "Ⅱ" : "▶";
        SemanticProperties.SetDescription(PlayPauseButton, Session.IsPlaybackActive ? "Pause" : "Play");
        var track = Session.CurrentTrack;
        if (track is null)
        {
            TrackDetailsButton.IsEnabled = false;
            TrackTitleLabel.Text = "Nothing playing";
            PerformerLabel.Text = "Performer —";
            AlbumLabel.Text = "Album —";
            TrackNumberLabel.Text = "—";
            GenreLabel.Text = string.Empty;
            GenreLabel.IsVisible = false;
            AlbumArtBackground.Source = ImageSource.FromFile("vinyl_default.jpg");
            AlbumArtBackground.IsVisible = true;
            UpdatePlaybackTime();
            return;
        }

        TrackDetailsButton.IsEnabled = true;
        TrackTitleLabel.Text = track.Title;
        PerformerLabel.Text = $"Performer: {track.Performer}";
        AlbumLabel.Text = $"Album: {track.Album}";
        TrackNumberLabel.Text = track.TrackNumber > 0 ? track.TrackNumber.ToString("00") : "—";
        var genre = track.Genre.Trim();
        GenreLabel.Text = string.IsNullOrWhiteSpace(genre) ? string.Empty : $"Genre: {genre}";
        GenreLabel.IsVisible = !string.IsNullOrWhiteSpace(genre);
        var imagePath = !string.IsNullOrWhiteSpace(track.AlbumArtPath) && File.Exists(track.AlbumArtPath)
            ? track.AlbumArtPath
            : "vinyl_default.jpg";
        AlbumArtBackground.Source = ImageSource.FromFile(imagePath);
        AlbumArtBackground.IsVisible = true;
        UpdatePlaybackTime();
    }

    private void UpdatePlaybackTime()
    {
        var player = Session.Player;
        if (player is null || Session.CurrentTrack is null || !double.IsFinite(player.Duration) || player.Duration <= 0)
        {
            var savedPosition = Session.CurrentTrack is null ? 0 : Session.SavedPlaybackPositionSeconds;
            ElapsedTimeLabel.Text = FormatTime(TimeSpan.FromSeconds(Math.Max(0, savedPosition)));
            RemainingTimeLabel.Text = "--:--";
            _isUpdatingSeekBar = true;
            PlaybackPositionSlider.Maximum = 1;
            PlaybackPositionSlider.Value = 0;
            PlaybackPositionSlider.IsEnabled = false;
            _isUpdatingSeekBar = false;
            return;
        }

        var duration = TimeSpan.FromSeconds(player.Duration);
        var currentPosition = double.IsFinite(player.CurrentPosition) ? Math.Clamp(player.CurrentPosition, 0, player.Duration) : 0;
        var elapsed = TimeSpan.FromSeconds(currentPosition);
        ElapsedTimeLabel.Text = FormatTime(elapsed);
        RemainingTimeLabel.Text = $"-{FormatTime(duration - elapsed)}";
        _isUpdatingSeekBar = true;
        PlaybackPositionSlider.Maximum = player.Duration;
        PlaybackPositionSlider.Value = currentPosition;
        PlaybackPositionSlider.IsEnabled = player.CanSeek;
        _isUpdatingSeekBar = false;
    }

    private void OnSeekBarValueChanged(object? sender, ValueChangedEventArgs e)
    {
        if (_isUpdatingSeekBar || Session.Player is not { CanSeek: true } player)
            return;

        try
        {
            player.Seek(e.NewValue);
            UpdatePlaybackTime();
        }
        catch (Exception ex) when (ex is IOException or InvalidOperationException or NotSupportedException)
        {
            Session.ReportStatus($"Could not seek in the current track: {ex.Message}");
        }
    }

    private static string FormatTime(TimeSpan time) =>
        time.TotalHours >= 1 ? time.ToString(@"h\:mm\:ss") : time.ToString(@"mm\:ss");

    private async void OnPlayPauseClicked(object? sender, EventArgs e)
    {
        if (Session.IsPlaybackActive)
            Session.Pause();
        else
            await RunPlaybackAsync(Session.PlayOrResumeAsync);
    }

    private void OnStopClicked(object? sender, EventArgs e) => Session.Stop();

    private async void OnTrackDetailsClicked(object? sender, EventArgs e)
    {
        if (Session.CurrentTrack is not { } track)
            return;

        try
        {
            await Navigation.PushModalAsync(new NavigationPage(new TrackDetailsPage(track)));
        }
        catch (Exception ex) when (ex is InvalidOperationException or NotSupportedException)
        {
            Session.ReportStatus($"Could not open track details: {ex.Message}");
        }
    }

    private async void OnNextTrackClicked(object? sender, EventArgs e) => await RunPlaybackAsync(() => Session.MoveTrackAsync(1));
    private async void OnPreviousTrackClicked(object? sender, EventArgs e) => await RunPlaybackAsync(() => Session.MoveTrackAsync(-1));
    private async void OnNextAlbumClicked(object? sender, EventArgs e) => await RunPlaybackAsync(() => Session.MoveAlbumAsync(1));
    private async void OnPreviousAlbumClicked(object? sender, EventArgs e) => await RunPlaybackAsync(() => Session.MoveAlbumAsync(-1));

    private async Task RunPlaybackAsync(Func<Task> action)
    {
        try
        {
            await action();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException or NotSupportedException)
        {
        }
    }
}
