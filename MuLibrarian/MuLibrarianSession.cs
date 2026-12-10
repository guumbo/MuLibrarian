using System.Collections.ObjectModel;
using System.Text.Json;
using Plugin.Maui.Audio;

namespace MuLibrarian;

public sealed class MuLibrarianSession
{
    private readonly MusicLibraryService _library = new();
    private readonly IAudioManager _audioManager = AudioManager.Current;
    private bool _initialized;
    private Stream? _playbackStream;
    private List<MediaTrack> _currentAlbumTracks = new();
    private int _albumPosition;
    private int _currentQueueIndex = -1;
    private double _savedPlaybackPositionSeconds;
    private double _lastPersistedPlaybackPositionSeconds;
    private string? _resumeTrackPath;
    private string? _playbackStateError;
    private const string PlaybackStatePreferenceKey = "music-player.playback-state";
    private static string PlaybackStatePath => Path.Combine(FileSystem.AppDataDirectory, "playback-state.json");

    public static MuLibrarianSession Current { get; } = new();

    public ObservableCollection<string> Folders { get; } = new();
    public ObservableCollection<string> Performers { get; } = new();
    public ObservableCollection<string> Genres { get; } = new();
    public ObservableCollection<MediaTrack> UpNext { get; } = new();
    public ObservableCollection<AlbumGroup> Albums { get; } = new();
    public ObservableCollection<string> ScanWarnings { get; } = new();
    public List<MediaTrack> Tracks { get; private set; } = new();
    public IAudioPlayer? Player { get; private set; }
    public bool IsPlaybackActive { get; private set; }
    public MediaTrack? CurrentTrack { get; private set; }
    public int CurrentQueueIndex => _currentQueueIndex;
    public double SavedPlaybackPositionSeconds => _savedPlaybackPositionSeconds;
    public string? SelectedPerformer { get; set; }
    private string _status = "Add music folders and scan to build your library.";
    public string Status => _playbackStateError is null || _status == _playbackStateError
        ? _status : $"{_status} {_playbackStateError}";
    public bool IsBusy { get; private set; }
    public double? ScanningProgress { get; private set; }
    public event EventHandler? StatusChanged;

    private MuLibrarianSession()
    {
        foreach (var folder in _library.LoadFolders())
            Folders.Add(folder);
    }

    public async Task InitializeAsync()
    {
        if (_initialized)
            return;

        try
        {
            Tracks = await _library.GetTracksAsync();
            RefreshBrowse();
            var restoreError = RestorePlaybackState();
            if (restoreError is not null)
                SetStatus(restoreError);
            else if (CurrentTrack is null)
                SetStatus($"{Tracks.Count} tracks in your library.");
            _initialized = true;
        }
        catch (SQLite.SQLiteException ex)
        {
            SetStatus($"Could not load the library: {ex.Message}");
            throw;
        }
    }

    public void ReportStatus(string status) => SetStatus(status);

    public Task<List<ScanPerformanceRecord>> GetScanPerformanceAsync() => _library.GetScanPerformanceAsync();

    public Task ExportDatabaseAsync(string destinationFolder) => _library.ExportDatabaseAsync(destinationFolder);

    public void AddFolder(string folder)
    {
        if (!Folders.Contains(folder, StringComparer.OrdinalIgnoreCase))
        {
            Folders.Add(folder);
            _library.SaveFolders(Folders);
        }
    }

    public void RemoveFolder(string folder)
    {
        Folders.Remove(folder);
        _library.SaveFolders(Folders);
    }

    public async Task ScanAsync(IProgress<LibraryScanProgress> progress)
    {
        if (IsBusy)
            throw new InvalidOperationException("Another library operation is already in progress.");
        IsBusy = true;
        ScanningProgress = null;
        ScanWarnings.Clear();
        StatusChanged?.Invoke(this, EventArgs.Empty);
        try
        {
            var result = await _library.ScanAsync(Folders.ToList(), progress);
            Tracks = result.Tracks;
            RefreshBrowse();
            foreach (var warning in result.Warnings)
                ScanWarnings.Add(warning);
            var warningSummary = result.Warnings.Count == 0 ? string.Empty : $" {result.Warnings.Count} warning(s) are available in Scan Log.";
            SetStatus($"Scan complete: {Tracks.Count} tracks; {result.DuplicateCount} duplicate track entries in the same folder.{warningSummary}");
        }
        finally
        {
            IsBusy = false;
            ScanningProgress = null;
            StatusChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    public void UpdateScanProgress(LibraryScanProgress update)
    {
        ScanningProgress = update.Progress;
        if (update.Message is not null)
            _status = update.Message;
        StatusChanged?.Invoke(this, EventArgs.Empty);
    }

    public void RefreshBrowse()
    {
        var selectedPerformer = SelectedPerformer;
        Performers.Clear();
        foreach (var name in Tracks.Select(track => track.Performer).Distinct(StringComparer.OrdinalIgnoreCase).OrderBy(name => name))
            Performers.Add(name);

        Genres.Clear();
        foreach (var genre in Tracks.SelectMany(GetGenres).Distinct(StringComparer.OrdinalIgnoreCase).OrderBy(value => value))
            Genres.Add(genre);

        Albums.Clear();
        var filtered = selectedPerformer is null ? Tracks : Tracks.Where(track => track.Performer.Equals(selectedPerformer, StringComparison.OrdinalIgnoreCase));
        foreach (var album in filtered.GroupBy(track => new { track.Performer, track.Album }).OrderBy(group => group.Key.Performer).ThenBy(group => group.Key.Album))
            Albums.Add(new AlbumGroup(album.Key.Performer, album.Key.Album, album.OrderBy(track => track.TrackNumber).ThenBy(track => track.Title).ToList()));
    }

    public static IEnumerable<string> GetGenres(MediaTrack track) => track.Genre
        .Split(new[] { ';', ',' }, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

    public async Task<GenreSaveResult> SaveGenresAsync(MediaTrack track, IReadOnlyList<string> genres, bool album)
    {
        if (IsBusy)
            throw new InvalidOperationException("Wait for the current library operation to finish.");
        var targets = album
            ? Tracks.Where(item => item.Performer.Equals(track.Performer, StringComparison.OrdinalIgnoreCase) && item.Album.Equals(track.Album, StringComparison.OrdinalIgnoreCase)).ToList()
            : Tracks.Where(item => item.FilePath.Equals(track.FilePath, StringComparison.OrdinalIgnoreCase)).ToList();
        if (targets.Count == 0 || !targets.Any(item => item.FilePath.Equals(track.FilePath, StringComparison.OrdinalIgnoreCase)))
            throw new InvalidOperationException("The current track is no longer in the library. Rescan the library and try again.");

        IsBusy = true;
        ScanningProgress = null;
        StatusChanged?.Invoke(this, EventArgs.Empty);
        var saved = 0;
        var failures = new List<string>();
        var genreText = string.Join("; ", genres);
        try
        {
            if (CurrentTrack is { } current && targets.Any(item => item.FilePath.Equals(current.FilePath, StringComparison.OrdinalIgnoreCase)))
                Stop();
            foreach (var target in targets)
            {
                try
                {
                    await Task.Run(() => GenreTagWriter.Write(target.FilePath, genres));
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NotSupportedException or InvalidOperationException or ArgumentException or TagLib.CorruptFileException or TagLib.UnsupportedFormatException or IndexOutOfRangeException)
                {
                    failures.Add($"{target.Title} ({MediaFileAccess.GetDisplayPath(target.FilePath)}): file save failed and may be incomplete; check the file and rescan: {ex.Message}");
                    continue;
                }

                foreach (var item in Tracks.Concat(UpNext).Concat(_currentAlbumTracks).Append(track))
                    if (item.FilePath.Equals(target.FilePath, StringComparison.OrdinalIgnoreCase)) item.Genre = genreText;
                if (CurrentTrack is { } playing && playing.FilePath.Equals(target.FilePath, StringComparison.OrdinalIgnoreCase))
                    playing.Genre = genreText;
                saved++;
                try
                {
                    await _library.UpdateGenreAsync(target.FilePath, genreText);
                }
                catch (Exception ex) when (ex is SQLite.SQLiteException or InvalidOperationException)
                {
                    failures.Add($"{target.Title}: file updated, but library update failed; rescan the library: {ex.Message}");
                }
            }
            RefreshBrowse();
            SetStatus($"Updated genres in {saved} of {targets.Count} file(s)." + (failures.Count > 0 ? $" {failures.Count} error(s); see the genre editor." : ""));
            return new GenreSaveResult(saved, targets.Count, failures);
        }
        finally
        {
            IsBusy = false;
            StatusChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    public static bool MatchesLikeFilter(string value, string? filter) =>
        string.IsNullOrWhiteSpace(filter) || value.Contains(filter.Trim(), StringComparison.OrdinalIgnoreCase);

    public List<MediaTrack> GetGenrePlaylist(string genre) => Tracks
        .Where(track => GetGenres(track).Any(value => value.Equals(genre, StringComparison.OrdinalIgnoreCase)))
        .OrderBy(track => track.Performer).ThenBy(track => track.Album).ThenBy(track => track.TrackNumber).ThenBy(track => track.Title).ToList();

    public void Queue(IEnumerable<MediaTrack> tracks)
    {
        foreach (var track in tracks)
            UpNext.Add(track);
        PersistPlaybackState();
        SetStatus($"Added tracks to Up Next ({UpNext.Count} in the playlist).");
    }

    public void ReplaceQueue(IReadOnlyList<MediaTrack> tracks)
    {
        foreach (var track in UpNext)
            track.IsCurrent = false;

        UpNext.Clear();
        foreach (var track in tracks)
            UpNext.Add(track);

        _currentAlbumTracks = tracks.ToList();
        var currentIndex = CurrentTrack is null
            ? -1
            : UpNext.ToList().FindIndex(track => track.FilePath.Equals(CurrentTrack.FilePath, StringComparison.OrdinalIgnoreCase));
        SetCurrentQueueIndex(currentIndex);
        SetStatus($"Loaded {tracks.Count} track(s) into Up Next.");
    }

    public async Task DeleteFoldersFromDeviceAsync(IReadOnlyCollection<string> folderPaths)
    {
        var folders = folderPaths
            .Where(folder => !string.IsNullOrWhiteSpace(folder))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();
        if (folders.Count == 0)
            return;

        var folderSet = folders.ToHashSet(StringComparer.OrdinalIgnoreCase);
        var currentTrackDeleted = CurrentTrack is { } currentTrack && folderSet.Contains(currentTrack.FolderPath);
        if (currentTrackDeleted)
        {
            Stop();
            CurrentTrack = null;
        }

        var deletedFolders = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var failures = new List<string>();
        foreach (var folder in folders)
        {
            var folderTracks = Tracks.Concat(UpNext)
                .Where(track => track.FolderPath.Equals(folder, StringComparison.OrdinalIgnoreCase))
                .DistinctBy(track => track.FilePath, StringComparer.OrdinalIgnoreCase)
                .ToList();
            if (CurrentTrack is { } playingTrack && playingTrack.FolderPath.Equals(folder, StringComparison.OrdinalIgnoreCase))
                folderTracks.Add(playingTrack);

            try
            {
                MediaFileAccess.DeleteFolder(folder, folderTracks.Select(track => track.FilePath).ToList(), Folders.ToList());
                deletedFolders.Add(folder);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NotSupportedException or InvalidOperationException or ArgumentException)
            {
                failures.Add($"{folder}: {ex.Message}");
            }
        }

        if (deletedFolders.Count > 0)
        {
            var libraryTracks = Tracks
                .Where(track => deletedFolders.Contains(track.FolderPath))
                .DistinctBy(track => track.FilePath, StringComparer.OrdinalIgnoreCase)
                .ToList();
            foreach (var track in libraryTracks)
            {
                try
                {
                    await _library.DeleteTrackAsync(track);
                }
                catch (SQLite.SQLiteException ex)
                {
                    failures.Add($"{track.FilePath}: the folder was deleted, but its library entry could not be removed: {ex.Message}");
                }
            }

            for (var index = UpNext.Count - 1; index >= 0; index--)
            {
                if (deletedFolders.Contains(UpNext[index].FolderPath))
                    UpNext.RemoveAt(index);
            }
            Tracks.RemoveAll(track => deletedFolders.Contains(track.FolderPath));
            RefreshBrowse();
        }

        _currentAlbumTracks = UpNext.ToList();
        var currentIndex = CurrentTrack is null
            ? -1
            : UpNext.ToList().FindIndex(track => track.FilePath.Equals(CurrentTrack.FilePath, StringComparison.OrdinalIgnoreCase));
        SetCurrentQueueIndex(currentIndex);

        var status = $"Deleted {deletedFolders.Count} of {folders.Count} selected folder(s), including their physical files, and removed their tracks from the library and Up Next.";
        if (failures.Count > 0)
            status += $" {failures.Count} operation(s) failed: {failures[0]}";
        SetStatus(status);
    }

    public async Task DeleteTracksFromDeviceAsync(IReadOnlyCollection<MediaTrack> tracks, string description)
    {
        var targets = tracks
            .GroupBy(track => track.FilePath, StringComparer.OrdinalIgnoreCase)
            .Select(group => group.First())
            .ToList();
        if (targets.Count == 0)
            return;

        var targetPaths = targets.Select(track => track.FilePath).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var currentTrackDeleted = CurrentTrack is { } currentTrack && targetPaths.Contains(currentTrack.FilePath);
        if (currentTrackDeleted)
        {
            Stop();
            CurrentTrack = null;
        }

        var deletedPaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var failures = new List<string>();
        foreach (var track in targets)
        {
            try
            {
                MediaFileAccess.DeleteFile(track.FilePath);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NotSupportedException or InvalidOperationException or ArgumentException)
            {
                failures.Add($"{track.FilePath}: {ex.Message}");
                continue;
            }

            deletedPaths.Add(track.FilePath);
            try
            {
                await _library.DeleteTrackAsync(track);
            }
            catch (SQLite.SQLiteException ex)
            {
                failures.Add($"{track.FilePath}: the file was deleted, but its library entry could not be removed: {ex.Message}");
            }
        }

        if (deletedPaths.Count > 0)
        {
            for (var index = UpNext.Count - 1; index >= 0; index--)
            {
                if (deletedPaths.Contains(UpNext[index].FilePath))
                    UpNext.RemoveAt(index);
            }
            Tracks.RemoveAll(track => deletedPaths.Contains(track.FilePath));
            RefreshBrowse();
        }

        _currentAlbumTracks = UpNext.ToList();
        var currentIndex = CurrentTrack is null
            ? -1
            : UpNext.ToList().FindIndex(track => track.FilePath.Equals(CurrentTrack.FilePath, StringComparison.OrdinalIgnoreCase));
        SetCurrentQueueIndex(currentIndex);

        var status = $"Deleted {deletedPaths.Count} of {targets.Count} selected {description} track(s) from the device and removed them from the library and Up Next.";
        if (failures.Count > 0)
            status += $" {failures.Count} deletion(s) failed: {failures[0]}";
        SetStatus(status);
    }

    public async Task RemoveQueuedTracksAsync(IReadOnlyCollection<MediaTrack> tracks, bool deleteFiles)
    {
        var selectedTracks = tracks.Where(UpNext.Contains).ToList();
        if (selectedTracks.Count == 0)
            return;

        var currentTrackRemoved = CurrentTrack is { } currentTrack &&
            selectedTracks.Any(track => track.FilePath.Equals(currentTrack.FilePath, StringComparison.OrdinalIgnoreCase));
        if (currentTrackRemoved)
        {
            Stop();
            CurrentTrack = null;
        }

        var deletedPaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var failures = new List<string>();
        if (deleteFiles)
        {
            foreach (var track in selectedTracks.GroupBy(track => track.FilePath, StringComparer.OrdinalIgnoreCase).Select(group => group.First()))
            {
                try
                {
                    MediaFileAccess.DeleteFile(track.FilePath);
                    deletedPaths.Add(track.FilePath);
                    await _library.DeleteTrackAsync(track);
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NotSupportedException or InvalidOperationException or ArgumentException or SQLite.SQLiteException)
                {
                    failures.Add($"{track.FilePath}: {ex.Message}");
                }
            }
        }

        var previousCount = UpNext.Count;
        for (var index = UpNext.Count - 1; index >= 0; index--)
        {
            if (deletedPaths.Contains(UpNext[index].FilePath))
                UpNext.RemoveAt(index);
        }
        foreach (var track in selectedTracks.Where(track => !deletedPaths.Contains(track.FilePath)))
            UpNext.Remove(track);

        var removedCount = previousCount - UpNext.Count;
        if (deletedPaths.Count > 0)
        {
            Tracks.RemoveAll(track => deletedPaths.Contains(track.FilePath));
            RefreshBrowse();
        }

        _currentAlbumTracks = UpNext.ToList();
        var currentIndex = CurrentTrack is null
            ? -1
            : UpNext.ToList().FindIndex(track => track.FilePath.Equals(CurrentTrack.FilePath, StringComparison.OrdinalIgnoreCase));
        SetCurrentQueueIndex(currentIndex);

        var status = $"Removed {removedCount} track(s) from Up Next.";
        if (deleteFiles)
            status += $" Deleted {deletedPaths.Count} audio file(s).";
        if (failures.Count > 0)
            status += $" {failures.Count} file operation(s) failed: {failures[0]}";
        SetStatus(status);
    }

    public Task PlayAlbumAsync(IReadOnlyList<MediaTrack> tracks) =>
        PlayPlaylistAsync(tracks.OrderBy(track => track.TrackNumber).ThenBy(track => track.Title).ToList());

    public async Task PlayPlaylistAsync(IReadOnlyList<MediaTrack> tracks)
    {
        UpNext.Clear();
        foreach (var track in tracks)
        {
            track.IsCurrent = false;
            UpNext.Add(track);
        }
        _currentQueueIndex = -1;
        _currentAlbumTracks = tracks.ToList();
        _albumPosition = 0;
        if (UpNext.Count > 0)
            await PlayTrackAsync(UpNext[0], 0);
        else
        {
            Stop();
            CurrentTrack = null;
            _savedPlaybackPositionSeconds = 0;
            _resumeTrackPath = null;
            SetCurrentQueueIndex(-1);
            SetStatus("The playlist is empty.");
        }
    }

    public Task PlayQueuedTrackAsync(MediaTrack track)
    {
        var queueIndex = UpNext.IndexOf(track);
        if (queueIndex < 0)
            throw new ArgumentException("The selected track is no longer in Up Next.", nameof(track));

        _currentAlbumTracks = UpNext.ToList();
        return PlayTrackAsync(track, queueIndex);
    }

    private Task PlayTrackAsync(MediaTrack track, int queueIndex = -1)
    {
        try
        {
            var resumePosition = string.Equals(_resumeTrackPath, track.FilePath, StringComparison.OrdinalIgnoreCase)
                ? _savedPlaybackPositionSeconds
                : 0;
            _resumeTrackPath = null;
            _savedPlaybackPositionSeconds = resumePosition;
            var previousPlayer = Player;
            Player = null;
            previousPlayer?.Stop();
            previousPlayer?.Dispose();
            _playbackStream?.Dispose();
            _playbackStream = MediaFileAccess.OpenRead(track.FilePath);
            var playbackPlayer = _audioManager.CreatePlayer(_playbackStream);
            Player = playbackPlayer;
            var completionHandled = 0;
            playbackPlayer.PlaybackEnded += (_, _) =>
            {
                if (Interlocked.Exchange(ref completionHandled, 1) == 0)
                    OnPlaybackEnded(playbackPlayer);
            };
            CurrentTrack = track;
            if (_currentAlbumTracks.Count == 0)
                _currentAlbumTracks = UpNext.Count > 0 ? UpNext.ToList() : Tracks;
            _albumPosition = Math.Max(0, _currentAlbumTracks.FindIndex(candidate => candidate.FilePath == track.FilePath));
            var currentQueueIndex = queueIndex >= 0 && queueIndex < UpNext.Count
                ? queueIndex
                : FindQueueIndex(track);
            SetCurrentQueueIndex(currentQueueIndex);
            Player.Play();
            SetPlaybackActive(true);
            SetStatus($"Playing {track.Title}");
            if (resumePosition > 0 && Player.CanSeek)
            {
                var position = double.IsFinite(Player.Duration) && Player.Duration > 0
                    ? Math.Min(resumePosition, Player.Duration)
                    : resumePosition;
                Player.Seek(position);
                SavePlaybackPosition(force: true);
            }
#if ANDROID
            AndroidMediaPlaybackServiceController.Start(track.Title, track.Performer);
#endif
            return Task.CompletedTask;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException or NotSupportedException)
        {
            SetStatus($"Could not play {track.Title}: {ex.Message}");
            throw;
        }
    }

    public async Task PlayOrResumeAsync()
    {
        if (Player is not null)
        {
            Player.Play();
            SetPlaybackActive(true);
#if ANDROID
            if (CurrentTrack is { } currentTrack)
                AndroidMediaPlaybackServiceController.Start(currentTrack.Title, currentTrack.Performer);
#endif
            return;
        }
        if (CurrentTrack is not null)
        {
            var queueIndex = FindQueueIndex(CurrentTrack);
            await PlayTrackAsync(CurrentTrack, queueIndex);
        }
        else if (_currentQueueIndex >= 0 && _currentQueueIndex < UpNext.Count)
            await PlayTrackAsync(UpNext[_currentQueueIndex], _currentQueueIndex);
        else if (UpNext.Count > 0)
            await PlayTrackAsync(UpNext[0], 0);
        else if (Tracks.Count > 0)
            await PlayPlaylistAsync(Tracks);
    }

    public void Pause()
    {
        SavePlaybackPosition(force: true);
        Player?.Pause();
        SetPlaybackActive(false);
#if ANDROID
        AndroidMediaPlaybackServiceController.Stop();
#endif
    }

    public void Stop()
    {
        SavePlaybackPosition(force: true);
        var player = Player;
        Player = null;
        player?.Stop();
        player?.Dispose();
        SetPlaybackActive(false);
        _playbackStream?.Dispose();
        _playbackStream = null;
#if ANDROID
        AndroidMediaPlaybackServiceController.Stop();
#endif
    }

    public async Task MoveTrackAsync(int direction)
    {
        if (UpNext.Count == 0)
        {
            if (Tracks.Count == 0) return;
            await PlayPlaylistAsync(Tracks);
            return;
        }

        var currentIndex = _currentQueueIndex < 0 ? 0 : _currentQueueIndex;
        var nextIndex = currentIndex + direction;
        if (nextIndex < 0 || nextIndex >= UpNext.Count)
            return;

        await PlayTrackAsync(UpNext[nextIndex], nextIndex);
    }

    public async Task MoveAlbumAsync(int direction)
    {
        if (UpNext.Count == 0 || CurrentTrack is null)
            return;

        var playlist = UpNext.ToList();
        var groups = playlist
            .GroupBy(track => $"{track.Performer}\0{track.Album}", StringComparer.OrdinalIgnoreCase)
            .ToList();
        if (groups.Count < 2)
            return;

        var currentGroup = groups.FindIndex(group =>
            group.Any(track => track.FilePath.Equals(CurrentTrack.FilePath, StringComparison.OrdinalIgnoreCase)));
        if (currentGroup < 0)
            return;

        var nextGroup = (currentGroup + direction + groups.Count) % groups.Count;
        var nextTrack = groups[nextGroup].First();
        var nextQueueIndex = UpNext.IndexOf(nextTrack);
        if (nextQueueIndex < 0)
            return;

        _currentAlbumTracks = playlist;
        await PlayTrackAsync(nextTrack, nextQueueIndex);
    }

    private void OnPlaybackEnded(IAudioPlayer playbackPlayer)
    {
        if (!ReferenceEquals(playbackPlayer, Player))
            return;

        MainThread.BeginInvokeOnMainThread(async () =>
        {
            if (!ReferenceEquals(playbackPlayer, Player))
                return;

            SetPlaybackActive(false);
            try
            {
                await PlayNextQueuedAsync();
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException or NotSupportedException)
            {
                SetStatus($"Could not play next track: {ex.Message}");
            }
        });
    }

    private async Task PlayNextQueuedAsync()
    {
        if (UpNext.Count == 0) return;
        var nextIndex = _currentQueueIndex < 0 ? 0 : _currentQueueIndex + 1;
        if (nextIndex >= UpNext.Count) return;
        await PlayTrackAsync(UpNext[nextIndex], nextIndex);
    }

    private int FindQueueIndex(MediaTrack track) =>
        UpNext.ToList().FindIndex(candidate => candidate.FilePath.Equals(track.FilePath, StringComparison.OrdinalIgnoreCase));

    public void SavePlaybackPosition(bool force = false)
    {
        if (Player is not { } player || CurrentTrack is null || !double.IsFinite(player.CurrentPosition))
            return;

        var position = Math.Max(0, player.CurrentPosition);
        if (!force && Math.Abs(position - _lastPersistedPlaybackPositionSeconds) < 5)
            return;

        _savedPlaybackPositionSeconds = position;
        if (PersistPlaybackState(position))
            _lastPersistedPlaybackPositionSeconds = position;
    }

    private string? RestorePlaybackState()
    {
        try
        {
            var serialized = File.Exists(PlaybackStatePath)
                ? File.ReadAllText(PlaybackStatePath)
                : Preferences.Default.Get(PlaybackStatePreferenceKey, string.Empty);
            if (string.IsNullOrWhiteSpace(serialized))
                return null;
            var state = PlaybackStateStore.Deserialize(serialized);

            var tracksByPath = Tracks.ToDictionary(track => track.FilePath, StringComparer.OrdinalIgnoreCase);
            foreach (var path in state.QueuePaths)
            {
                if (!string.IsNullOrWhiteSpace(path) && tracksByPath.TryGetValue(path, out var track))
                    UpNext.Add(track);
            }

            if (!string.IsNullOrWhiteSpace(state.CurrentTrackPath) && tracksByPath.TryGetValue(state.CurrentTrackPath, out var currentTrack))
                CurrentTrack = currentTrack;

            _savedPlaybackPositionSeconds = double.IsFinite(state.PlaybackPositionSeconds)
                ? Math.Max(0, state.PlaybackPositionSeconds)
                : 0;
            _lastPersistedPlaybackPositionSeconds = _savedPlaybackPositionSeconds;
            _resumeTrackPath = CurrentTrack?.FilePath;
            _currentAlbumTracks = UpNext.ToList();
            var queueIndex = CurrentTrack is null ? -1 : FindQueueIndex(CurrentTrack);
            SetCurrentQueueIndex(queueIndex);
            return null;
        }
        catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException or InvalidOperationException or System.Runtime.InteropServices.COMException)
        {
            UpNext.Clear();
            CurrentTrack = null;
            _playbackStateError = $"Could not restore the saved Up Next playlist: {ex.Message}";
            return _playbackStateError;
        }
    }

    private bool PersistPlaybackState(double? playbackPositionSeconds = null)
    {
        var state = new PersistedPlaybackState
        {
            QueuePaths = UpNext.Select(track => track.FilePath).ToList(),
            CurrentTrackPath = CurrentTrack?.FilePath,
            PlaybackPositionSeconds = playbackPositionSeconds ?? _savedPlaybackPositionSeconds
        };

        try
        {
            PlaybackStateStore.Save(PlaybackStatePath, state);
            _playbackStateError = null;
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException or ArgumentException or System.Runtime.InteropServices.COMException)
        {
            _playbackStateError = $"Could not save playback state: {ex.Message}";
            StatusChanged?.Invoke(this, EventArgs.Empty);
            return false;
        }
    }

    private void SetPlaybackActive(bool isActive)
    {
        if (IsPlaybackActive == isActive)
            return;

        IsPlaybackActive = isActive;
        StatusChanged?.Invoke(this, EventArgs.Empty);
    }

    private void SetCurrentQueueIndex(int index)
    {
        _currentQueueIndex = index;
        for (var i = 0; i < UpNext.Count; i++)
            UpNext[i].IsCurrent = i == index;
        PersistPlaybackState();
        StatusChanged?.Invoke(this, EventArgs.Empty);
    }

    private void SetStatus(string status)
    {
        _status = status;
        StatusChanged?.Invoke(this, EventArgs.Empty);
    }
}
