using RoundRectangle = Microsoft.Maui.Controls.Shapes.RoundRectangle;

namespace MusicPlayer;

public partial class TrackDetailsPage : ContentPage
{
    private readonly MediaTrack _track;
    private bool _hasLoaded;
    private Label? _genreValue;

    public TrackDetailsPage(MediaTrack track)
    {
        _track = track ?? throw new ArgumentNullException(nameof(track));
        InitializeComponent();
        TrackHeading.Text = track.Title;
    }

    private async void OnCloseClicked(object? sender, EventArgs e) => await Navigation.PopModalAsync();

    protected override async void OnAppearing()
    {
        base.OnAppearing();
        if (_hasLoaded)
        {
            if (_genreValue is not null)
                _genreValue.Text = _track.GenreDisplay;
            return;
        }

        _hasLoaded = true;
        await LoadDetailsAsync();
    }

    private async Task LoadDetailsAsync()
    {
        var tagsTask = Task.Run(() => ReadTags(_track));
        var fileNameTask = Task.Run(() => MediaFileAccess.GetDisplayFileName(_track.FilePath, Path.GetFileName(_track.FilePath)));
        var fileLengthTask = Task.Run(() => MediaFileAccess.GetFileLength(_track.FilePath));

        try
        {
            var tags = await tagsTask;
            AddRows(TagsLayout,
                ("Title", tags.Title),
                ("Artist", tags.Performers),
                ("Album artist", tags.AlbumArtists),
                ("Album", tags.Album),
                ("Track", tags.Track),
                ("Disc", tags.Disc),
                ("Genre", tags.Genres),
                ("Year", tags.Year),
                ("Composer", tags.Composers),
                ("Comment", tags.Comment),
                ("Copyright", tags.Copyright),
                ("Lyrics", tags.Lyrics));
            AddRows(AudioPropertiesLayout,
                ("Duration", tags.Duration),
                ("Bitrate", tags.Bitrate),
                ("Sample rate", tags.SampleRate),
                ("Channels", tags.Channels));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NotSupportedException or TagLib.CorruptFileException or TagLib.UnsupportedFormatException or IndexOutOfRangeException)
        {
            DetailsErrorLabel.Text = $"Could not read embedded audio tags: {ex.Message}";
            DetailsErrorLabel.IsVisible = true;
            AddRows(TagsLayout, ("Title", _track.Title), ("Artist", _track.Performer), ("Album", _track.Album), ("Track", _track.TrackNumberDisplay), ("Genre", _track.GenreDisplay));
            AddRows(AudioPropertiesLayout, ("Bitrate", _track.BitrateDisplay));
        }

        try
        {
            var fileName = await fileNameTask;
            var fileLength = await fileLengthTask;
            AddRows(FilePropertiesLayout,
                ("File name", fileName),
                ("Type", Path.GetExtension(fileName)),
                ("Size", $"{fileLength:N0} bytes"),
                ("Location", MediaFileAccess.GetDisplayPath(_track.FilePath)));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NotSupportedException or ArgumentException)
        {
            DetailsErrorLabel.Text = string.IsNullOrEmpty(DetailsErrorLabel.Text)
                ? $"Could not read file properties: {ex.Message}"
                : $"{DetailsErrorLabel.Text}{Environment.NewLine}Could not read file properties: {ex.Message}";
            DetailsErrorLabel.IsVisible = true;
            AddRows(FilePropertiesLayout, ("Location", MediaFileAccess.GetDisplayPath(_track.FilePath)));
        }
    }

    private static TagDetails ReadTags(MediaTrack track)
    {
#if ANDROID
        using var audioFile = AndroidFolderAccess.IsTreeUri(track.FilePath)
            ? TagLib.File.Create(AndroidFolderAccess.CreateFileAbstraction(track.FilePath, track.FilePath))
            : TagLib.File.Create(track.FilePath);
#else
        using var audioFile = TagLib.File.Create(track.FilePath);
#endif
        var tag = audioFile.Tag;
        var properties = audioFile.Properties;
        return new TagDetails(
            Value(tag.Title),
            Values(tag.Performers),
            Values(tag.AlbumArtists),
            Value(tag.Album),
            tag.Track > 0 ? tag.Track.ToString() : "Not set",
            tag.Disc > 0 ? tag.Disc.ToString() : "Not set",
            Values(tag.Genres),
            tag.Year > 0 ? tag.Year.ToString() : "Not set",
            Values(tag.Composers),
            Value(tag.Comment),
            Value(tag.Copyright),
            Value(tag.Lyrics),
            properties.Duration > TimeSpan.Zero ? properties.Duration.ToString(@"h\:mm\:ss") : "Unknown",
            properties.AudioBitrate > 0 ? $"{properties.AudioBitrate} kbps" : "Unknown",
            properties.AudioSampleRate > 0 ? $"{properties.AudioSampleRate:N0} Hz" : "Unknown",
            properties.AudioChannels > 0 ? properties.AudioChannels.ToString() : "Unknown");
    }

    private static string Value(string? value) => string.IsNullOrWhiteSpace(value) ? "Not set" : value;

    private static string Values(IEnumerable<string>? values)
    {
        var result = values?.Where(value => !string.IsNullOrWhiteSpace(value)).ToArray();
        return result is { Length: > 0 } ? string.Join(", ", result) : "Not set";
    }

    private async void OnEditGenreClicked(object? sender, EventArgs e)
    {
        try
        {
            await Navigation.PushModalAsync(new NavigationPage(new GenreEditPage(_track)));
        }
        catch (Exception ex) when (ex is InvalidOperationException or NotSupportedException)
        {
            DetailsErrorLabel.Text = $"Could not open the genre editor: {ex.Message}";
            DetailsErrorLabel.IsVisible = true;
        }
    }

    private void AddRows(VerticalStackLayout container, params (string Name, string Value)[] rows)
    {
        foreach (var (name, value) in rows)
        {
            var row = new VerticalStackLayout { Spacing = 1 };
            var caption = new Label { Text = name, FontSize = 12, TextColor = Color.FromArgb("#F0F8FF"), FontAttributes = FontAttributes.Bold, VerticalOptions = LayoutOptions.Center };
            View header = caption;
            if (name == "Genre")
            {
                var button = new Button { Text = "✎", FontSize = 20, Padding = 0, WidthRequest = 44, HeightRequest = 40, BackgroundColor = Colors.Transparent, TextColor = Color.FromArgb("#F0F8FF") };
                SemanticProperties.SetDescription(button, "Edit genres");
                button.Clicked += OnEditGenreClicked;
                var headerLayout = new HorizontalStackLayout { Spacing = 4 };
                headerLayout.Children.Add(button);
                headerLayout.Children.Add(caption);
                header = headerLayout;
            }
            row.Children.Add(new Border
            {
                BackgroundColor = Color.FromArgb("#6495ED"),
                StrokeThickness = 0,
                StrokeShape = new RoundRectangle { CornerRadius = new CornerRadius(5) },
                Padding = new Thickness(6, 2),
                Content = header
            });
            var valueLabel = new Label { Text = value, FontSize = 15, TextColor = Color.FromArgb("#191970"), LineBreakMode = LineBreakMode.WordWrap };
            if (name == "Genre") _genreValue = valueLabel;
            row.Children.Add(valueLabel);
            container.Children.Add(row);
        }
    }

    private sealed record TagDetails(
        string Title,
        string Performers,
        string AlbumArtists,
        string Album,
        string Track,
        string Disc,
        string Genres,
        string Year,
        string Composers,
        string Comment,
        string Copyright,
        string Lyrics,
        string Duration,
        string Bitrate,
        string SampleRate,
        string Channels);
}
