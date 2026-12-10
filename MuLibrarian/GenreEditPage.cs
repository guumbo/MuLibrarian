using System.Collections.ObjectModel;

namespace MuLibrarian;

public sealed class GenreEditPage : ContentPage
{
    private readonly MediaTrack _track;
    private readonly ObservableCollection<string> _available = new();
    private readonly ObservableCollection<string> _selected = new();
    private readonly List<string> _knownGenres;
    private readonly Entry _filter;
    private readonly Label _count;
    private readonly Grid _selectionLayout;
    private readonly Button _trackSave;
    private readonly Button _albumSave;
    private readonly ToolbarItem _close;
    private bool _saving;

    public GenreEditPage(MediaTrack track)
    {
        _track = track ?? throw new ArgumentNullException(nameof(track));
        Title = "Edit Genres";
        BackgroundColor = Color.FromArgb("#87CEFA");
        _close = new ToolbarItem { Text = "Close" };
        _close.Clicked += OnCloseClicked;
        ToolbarItems.Add(_close);
        _knownGenres = MuLibrarianSession.Current.Genres.Concat(MuLibrarianSession.GetGenres(track))
            .Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        foreach (var genre in MuLibrarianSession.GetGenres(track).Distinct(StringComparer.OrdinalIgnoreCase))
            _selected.Add(genre);

        _filter = new Entry { Placeholder = "Genre Filter…" };
        _filter.TextChanged += (_, _) => ApplyFilter();
        _count = new Label { TextColor = Color.FromArgb("#191970"), VerticalOptions = LayoutOptions.Center };
        var clear = new Button { Text = "×" };
        SemanticProperties.SetDescription(clear, "Clear genre filter");
        clear.Clicked += (_, _) => _filter.Text = string.Empty;
        var add = new Button { Text = "+" };
        SemanticProperties.SetDescription(add, "Add a new genre");
        add.Clicked += OnNewGenreClicked;
        var filterRow = new Grid { ColumnDefinitions = { new ColumnDefinition(GridLength.Auto), new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Auto), new ColumnDefinition(GridLength.Auto) }, ColumnSpacing = 8 };
        filterRow.Add(new Label { Text = "♫", FontSize = 20, VerticalOptions = LayoutOptions.Center }, 0, 0);
        filterRow.Add(_filter, 1, 0);
        filterRow.Add(clear, 2, 0);
        filterRow.Add(add, 3, 0);

        var availableView = new CollectionView { ItemsSource = _available, SelectionMode = SelectionMode.None, BackgroundColor = Color.FromArgb("#F0F8FF") };
        availableView.ItemTemplate = new DataTemplate(() => CreateGenreRow(false));
        var selectedView = new CollectionView { ItemsSource = _selected, SelectionMode = SelectionMode.None, BackgroundColor = Color.FromArgb("#F0F8FF") };
        selectedView.ItemTemplate = new DataTemplate(() => CreateGenreRow(true));
        var availableHeader = new Grid { ColumnDefinitions = { new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Auto) } };
        availableHeader.Add(SectionLabel("Available"), 0, 0);
        availableHeader.Add(new Border { Padding = new Thickness(8, 4), BackgroundColor = Color.FromArgb("#F0F8FF"), Stroke = new SolidColorBrush(Color.FromArgb("#191970")), StrokeThickness = 1, StrokeShape = new Microsoft.Maui.Controls.Shapes.RoundRectangle { CornerRadius = new CornerRadius(10) }, Content = _count }, 1, 0);
        var availableColumn = new Grid { RowDefinitions = { new RowDefinition(GridLength.Auto), new RowDefinition(GridLength.Star) }, RowSpacing = 6 };
        availableColumn.Add(availableHeader, 0, 0);
        availableColumn.Add(ListBorder(availableView), 0, 1);
        var selectedColumn = new Grid { RowDefinitions = { new RowDefinition(GridLength.Auto), new RowDefinition(GridLength.Star) }, RowSpacing = 6 };
        selectedColumn.Add(SectionLabel("Selected"), 0, 0);
        selectedColumn.Add(ListBorder(selectedView), 0, 1);
        var lists = new Grid { ColumnDefinitions = { new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Star) }, ColumnSpacing = 12 };
        lists.Add(availableColumn, 0, 0);
        lists.Add(selectedColumn, 1, 0);
        _selectionLayout = new Grid { RowDefinitions = { new RowDefinition(GridLength.Auto), new RowDefinition(GridLength.Star) }, RowSpacing = 14 };
        _selectionLayout.Add(filterRow, 0, 0);
        _selectionLayout.Add(lists, 0, 1);

        _trackSave = new Button { Text = "💾", FontSize = 24, MinimumWidthRequest = 64 };
        _albumSave = new Button { Text = "💾", ImageSource = "vinyl_record.png", ContentLayout = new Button.ButtonContentLayout(Button.ButtonContentLayout.ImagePosition.Left, 2), FontSize = 24, MinimumWidthRequest = 86 };
        SemanticProperties.SetDescription(_trackSave, "Save genres to this track");
        SemanticProperties.SetDescription(_albumSave, "Save genres to all tracks on this album");
        _trackSave.Clicked += async (_, _) => await SaveAsync(false);
        _albumSave.Clicked += async (_, _) => await SaveAsync(true);
        var footer = new VerticalStackLayout { Spacing = 4 };
        footer.Children.Add(new HorizontalStackLayout { Spacing = 8, Children = { _trackSave, new Label { Text = "Save track", VerticalOptions = LayoutOptions.Center }, _albumSave, new Label { Text = "Save album", VerticalOptions = LayoutOptions.Center } } });
        footer.Children.Add(new Label { Text = "Album save replaces genres for all matching tracks. Playback stops when the current track is updated.", TextColor = Color.FromArgb("#191970"), FontSize = 12 });
        var layout = new Grid { Padding = 20, RowDefinitions = { new RowDefinition(GridLength.Auto), new RowDefinition(GridLength.Star), new RowDefinition(GridLength.Auto) }, RowSpacing = 14 };
        layout.Add(new Label { Text = $"{track.Title} — {track.Performer} — {track.Album}", TextColor = Color.FromArgb("#191970"), FontAttributes = FontAttributes.Bold, LineBreakMode = LineBreakMode.WordWrap }, 0, 0);
        layout.Add(_selectionLayout, 0, 1);
        layout.Add(footer, 0, 2);
        Content = layout;
        ApplyFilter();
    }

    private static Label SectionLabel(string text)
    {
        var label = new Label { Text = text };
        label.SetDynamicResource(StyleProperty, "SectionHeader");
        return label;
    }

    private static Border ListBorder(CollectionView view)
    {
        var border = new Border { Content = view };
        border.SetDynamicResource(StyleProperty, "ListSurfaceBorderStyle");
        return border;
    }

    private View CreateGenreRow(bool selected)
    {
        var row = new Grid { ColumnDefinitions = { new ColumnDefinition(GridLength.Auto), new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Auto) }, Padding = 4, ColumnSpacing = 8 };
        var label = new Label { VerticalOptions = LayoutOptions.Center };
        label.SetBinding(Label.TextProperty, ".");
        var move = new Button { Text = selected ? "◀" : "▶" };
        SemanticProperties.SetDescription(move, selected ? "Remove genre from selection" : "Add genre to selection");
        move.Clicked += (_, _) =>
        {
            if (move.BindingContext is not string genre) return;
            if (selected) _selected.Remove(genre);
            else if (!_selected.Contains(genre, StringComparer.OrdinalIgnoreCase)) _selected.Add(genre);
            ApplyFilter();
        };
        if (selected)
        {
            var edit = new Button { Text = "✎" };
            SemanticProperties.SetDescription(edit, "Edit selected genre");
            edit.Clicked += OnEditGenreClicked;
            row.Add(move, 0, 0);
            row.Add(label, 1, 0);
            row.Add(edit, 2, 0);
        }
        else
        {
            row.Add(label, 1, 0);
            row.Add(move, 2, 0);
        }
        return row;
    }

    private void ApplyFilter()
    {
        var filter = _filter.Text?.Trim();
        _available.Clear();
        foreach (var genre in _knownGenres.OrderBy(value => value, StringComparer.OrdinalIgnoreCase))
            if (!_selected.Contains(genre, StringComparer.OrdinalIgnoreCase) &&
                (string.IsNullOrEmpty(filter) || genre.Contains(filter, StringComparison.OrdinalIgnoreCase)))
                _available.Add(genre);
        _count.Text = $"{_available.Count} of {_knownGenres.Count}";
    }

    private async void OnNewGenreClicked(object? sender, EventArgs e) => await EditGenreAsync(null);

    private async void OnEditGenreClicked(object? sender, EventArgs e)
    {
        if ((sender as Button)?.BindingContext is string genre)
            await EditGenreAsync(genre);
    }

    private async Task EditGenreAsync(string? original)
    {
        var value = await DisplayPromptAsync(original is null ? "Add genre" : "Edit genre", "Genre name:", "OK", "Cancel", initialValue: original);
        if (value is null) return;
        var genre = value.Trim();
        if (genre.Length == 0 || genre.Contains(',') || genre.Contains(';') || genre.Contains('\n') || genre.Contains('\r'))
        {
            await DisplayAlertAsync("Invalid genre", "Enter a genre name without commas or semicolons.", "OK");
            return;
        }
        if (_selected.Any(item => !string.Equals(item, original, StringComparison.OrdinalIgnoreCase) && item.Equals(genre, StringComparison.OrdinalIgnoreCase)))
        {
            await DisplayAlertAsync("Genre already selected", "This genre is already in the selected list.", "OK");
            return;
        }
        if (original is not null) _selected.Remove(original);
        _selected.Add(genre);
        if (!_knownGenres.Contains(genre, StringComparer.OrdinalIgnoreCase)) _knownGenres.Add(genre);
        ApplyFilter();
    }

    protected override bool OnBackButtonPressed() => _saving || base.OnBackButtonPressed();

    private async void OnCloseClicked(object? sender, EventArgs e)
    {
        if (!_saving) await Navigation.PopModalAsync();
    }

    private async Task SaveAsync(bool album)
    {
        if (_saving) return;
        var genres = _selected.ToArray();
        if (album && (string.IsNullOrWhiteSpace(_track.Album) || string.IsNullOrWhiteSpace(_track.Performer) ||
            _track.Album.Equals("Unknown album", StringComparison.OrdinalIgnoreCase) || _track.Performer.Equals("Unknown performer", StringComparison.OrdinalIgnoreCase)))
        {
            await DisplayAlertAsync("Cannot identify album", "The current track must have a known performer and album to save all album tracks.", "OK");
            return;
        }
        _saving = true;
        _trackSave.IsEnabled = _albumSave.IsEnabled = _close.IsEnabled = _selectionLayout.IsEnabled = false;
        try
        {
            if (album && !await DisplayAlertAsync("Save album genres?", $"Replace the genres on every library track by {_track.Performer} on {_track.Album} with this list?", "Save album", "Cancel"))
                return;
            if (genres.Length == 0 && !await DisplayAlertAsync("Remove all genres?", album ? "Remove all genres from every matching album track?" : "Remove all genres from this track?", "Remove", "Cancel"))
                return;
            var result = await MuLibrarianSession.Current.SaveGenresAsync(_track, genres, album);
            if (result.Failures.Count > 0)
            {
                await DisplayAlertAsync("Genre save incomplete", $"Updated {result.SavedFiles} of {result.TotalFiles} file(s).\n\n{string.Join("\n", result.Failures)}", "OK");
                return;
            }
            await Navigation.PopModalAsync();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException or NotSupportedException or SQLite.SQLiteException)
        {
            await DisplayAlertAsync("Could not save genres", ex.Message, "OK");
        }
        finally
        {
            _saving = false;
            _trackSave.IsEnabled = _albumSave.IsEnabled = _close.IsEnabled = _selectionLayout.IsEnabled = true;
        }
    }
}
