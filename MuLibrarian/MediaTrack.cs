using System.ComponentModel;
using System.Runtime.CompilerServices;
using SQLite;

namespace MuLibrarian;

public sealed class MediaTrack : INotifyPropertyChanged
{
    private bool _isCurrent;
    private bool _isSelected;

    public event PropertyChangedEventHandler? PropertyChanged;

    [Ignore]
    public bool IsCurrent
    {
        get => _isCurrent;
        set
        {
            if (_isCurrent == value) return;
            _isCurrent = value;
            OnPropertyChanged();
        }
    }

    [Ignore]
    public bool IsSelected
    {
        get => _isSelected;
        set
        {
            if (_isSelected == value) return;
            _isSelected = value;
            OnPropertyChanged();
        }
    }

    private void OnPropertyChanged([CallerMemberName] string? propertyName = null) =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
    [PrimaryKey]
    public string FilePath { get; set; } = string.Empty;

    [Indexed]
    public string FolderPath { get; set; } = string.Empty;

    [Indexed]
    public string Performer { get; set; } = "Unknown performer";

    [Indexed]
    public string Album { get; set; } = "Unknown album";

    public int TrackNumber { get; set; }
    public string Title { get; set; } = "Unknown track";
    public int Bitrate { get; set; }

    [NotNull]
    public string Genre { get; set; } = string.Empty;

    [NotNull]
    public string AlbumArtPath { get; set; } = string.Empty;

    [Ignore]
    public string TrackNumberDisplay => TrackNumber > 0 ? TrackNumber.ToString("00") : "—";

    [Ignore]
    public string TrackTitleDisplay => $"{TrackNumberDisplay} {Title}";

    [Ignore]
    public string BitrateDisplay => Bitrate > 0 ? $"{Bitrate} kbps" : "Rescan library to load bitrate";

    [Ignore]
    public string GenreDisplay => string.IsNullOrWhiteSpace(Genre) ? "Genre unavailable" : Genre;

    [Ignore]
    public string DisplayText => $"{Performer} — {Album} — {TrackNumber:00}. {Title}";
}

public sealed class AlbumGroup(string performer, string title, List<MediaTrack> tracks)
{
    public string Performer { get; } = performer;
    public string Title { get; } = title;
    public List<MediaTrack> Tracks { get; } = tracks;
    public string Genres => string.Join(", ", Tracks
        .SelectMany(MuLibrarianSession.GetGenres)
        .Distinct(StringComparer.OrdinalIgnoreCase)
        .OrderBy(genre => genre, StringComparer.OrdinalIgnoreCase));
}
