using System.Text.Json;

namespace MuLibrarian;

public partial class UpNextPage : MusicContentPage
{
    public UpNextPage()
    {
        InitializeComponent();
        UpNextView.ItemsSource = Session.UpNext;
        InitializeStatusBar();
    }

    protected override async void OnAppearing()
    {
        base.OnAppearing();
        await InitializeSessionAsync();
    }

    private async void OnPlayTrackClicked(object? sender, EventArgs e)
    {
        if (sender is not Button { CommandParameter: MediaTrack track })
            return;

        try
        {
            await Session.PlayQueuedTrackAsync(track);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException or NotSupportedException or ArgumentException)
        {
            Session.ReportStatus($"Could not play {track.Title}: {ex.Message}");
        }
    }

    private async void OnTrackMenuClicked(object? sender, EventArgs e)
    {
        if (sender is not Button { CommandParameter: MediaTrack track })
            return;

        var action = await DisplayActionSheetAsync(
            track.Title,
            "Cancel",
            null,
            "Delete track from device and Up Next",
            "Delete selected folders");

        if (action == "Delete track from device and Up Next")
        {
            var confirmed = await DisplayAlertAsync(
                "Delete track?",
                $"Permanently delete '{track.Title}' from the device and remove it from the library and Up Next?",
                "Delete",
                "Cancel");
            if (confirmed)
                await DeleteTracksAsync(new[] { track }, "track");
        }
        else if (action == "Delete selected folders")
        {
            var selectedTracks = Session.UpNext.Where(candidate => candidate.IsSelected).ToList();
            if (selectedTracks.Count == 0)
                selectedTracks.Add(track);
            var folders = selectedTracks
                .Where(candidate => !string.IsNullOrWhiteSpace(candidate.FolderPath))
                .Select(candidate => candidate.FolderPath)
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();
            if (folders.Count == 0)
            {
                Session.ReportStatus("The selected tracks do not have a folder path.");
                return;
            }

            try
            {
                var folderTracks = Session.Tracks
                    .Where(candidate => folders.Contains(candidate.FolderPath, StringComparer.OrdinalIgnoreCase))
                    .Concat(selectedTracks)
                    .DistinctBy(candidate => candidate.FilePath, StringComparer.OrdinalIgnoreCase)
                    .ToList();
                var folderContents = folders.ToDictionary(
                    folder => folder,
                    folder => (IReadOnlyList<string>)folderTracks
                        .Where(candidate => candidate.FolderPath.Equals(folder, StringComparison.OrdinalIgnoreCase))
                        .Select(candidate => MediaFileAccess.GetDisplayFileName(candidate.FilePath, candidate.Title))
                        .Distinct(StringComparer.OrdinalIgnoreCase)
                        .OrderBy(name => name, StringComparer.OrdinalIgnoreCase)
                        .ToList(),
                    StringComparer.OrdinalIgnoreCase);

                var dialog = new DeleteFoldersPage(folderContents);
                await Navigation.PushModalAsync(dialog);
                if (await dialog.Completion)
                    await Session.DeleteFoldersFromDeviceAsync(folders);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException or NotSupportedException or ArgumentException or SQLite.SQLiteException)
            {
                Session.ReportStatus($"Could not delete the selected folder(s): {ex.Message}");
            }
            finally
            {
                ClearSelectedTracks();
            }
        }
    }

    private async Task DeleteTracksAsync(IReadOnlyCollection<MediaTrack> tracks, string description)
    {
        try
        {
            await Session.DeleteTracksFromDeviceAsync(tracks, description);
        }
        catch (Exception ex) when (ex is InvalidOperationException or ArgumentException)
        {
            Session.ReportStatus($"Could not delete the selected {description}: {ex.Message}");
        }
    }

    private static string PlaylistDirectory => Path.Combine(FileSystem.AppDataDirectory, "Playlists");

    private async void OnSavePlaylistClicked(object? sender, EventArgs e)
    {
        if (Session.UpNext.Count == 0)
        {
            Session.ReportStatus("There are no tracks in Up Next to save.");
            return;
        }

        var name = await DisplayPromptAsync("Save playlist", "Enter a playlist name:", "Save", "Cancel", initialValue: "Up Next");
        if (string.IsNullOrWhiteSpace(name))
            return;

        try
        {
            Directory.CreateDirectory(PlaylistDirectory);
            var savedPlaylists = await ReadSavedPlaylistsAsync();
            var existing = savedPlaylists.FirstOrDefault(item => item.Playlist.Name.Equals(name.Trim(), StringComparison.OrdinalIgnoreCase));
            if (existing.Playlist is not null && !await DisplayAlertAsync("Replace playlist?", $"A playlist named '{name.Trim()}' already exists. Replace it?", "Replace", "Cancel"))
                return;

            var playlist = new SavedPlaylist
            {
                Name = name.Trim(),
                TrackPaths = Session.UpNext.Select(track => track.FilePath).ToList()
            };
            var path = existing.Playlist is null
                ? Path.Combine(PlaylistDirectory, $"{Guid.NewGuid():N}.json")
                : existing.Path;
            await File.WriteAllTextAsync(path, JsonSerializer.Serialize(playlist, new JsonSerializerOptions { WriteIndented = true }));
            Session.ReportStatus($"Saved '{playlist.Name}' with {playlist.TrackPaths.Count} track(s).");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException or InvalidOperationException or ArgumentException)
        {
            Session.ReportStatus($"Could not save the playlist: {ex.Message}");
        }
    }

    private async void OnLoadPlaylistClicked(object? sender, EventArgs e)
    {
        try
        {
            var savedPlaylists = await ReadSavedPlaylistsAsync();
            if (savedPlaylists.Count == 0)
            {
                Session.ReportStatus("No saved playlists were found.");
                return;
            }

            var selectedName = await DisplayActionSheetAsync("Load playlist into Up Next", "Cancel", null, savedPlaylists.Select(item => item.Playlist.Name).ToArray());
            if (string.IsNullOrEmpty(selectedName) || selectedName == "Cancel")
                return;

            var selected = savedPlaylists.FirstOrDefault(item => item.Playlist.Name == selectedName);
            if (selected.Playlist is null)
                return;

            var tracksByPath = Session.Tracks.ToDictionary(track => track.FilePath, StringComparer.OrdinalIgnoreCase);
            var tracks = new List<MediaTrack>();
            var missingCount = 0;
            foreach (var path in selected.Playlist.TrackPaths)
            {
                if (path is not null && tracksByPath.TryGetValue(path, out var track))
                    tracks.Add(track);
                else
                    missingCount++;
            }

            if (tracks.Count == 0)
            {
                Session.ReportStatus($"No tracks from '{selected.Playlist.Name}' are available in the library.");
                return;
            }

            Session.ReplaceQueue(tracks);
            if (missingCount > 0)
                Session.ReportStatus($"Loaded {tracks.Count} track(s) from '{selected.Playlist.Name}'; {missingCount} unavailable track(s) were skipped.");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException or InvalidOperationException or ArgumentException)
        {
            Session.ReportStatus($"Could not load a playlist: {ex.Message}");
        }
    }

    private static async Task<List<(string Path, SavedPlaylist Playlist)>> ReadSavedPlaylistsAsync()
    {
        if (!Directory.Exists(PlaylistDirectory))
            return new List<(string, SavedPlaylist)>();

        var savedPlaylists = new List<(string Path, SavedPlaylist Playlist)>();
        foreach (var path in Directory.EnumerateFiles(PlaylistDirectory, "*.json"))
        {
            var json = await File.ReadAllTextAsync(path);
            var playlist = JsonSerializer.Deserialize<SavedPlaylist>(json)
                ?? throw new JsonException($"Saved playlist '{Path.GetFileName(path)}' is empty.");
            if (string.IsNullOrWhiteSpace(playlist.Name) || playlist.TrackPaths is null)
                throw new JsonException($"Saved playlist '{Path.GetFileName(path)}' has invalid data.");
            savedPlaylists.Add((path, playlist));
        }

        return savedPlaylists.OrderBy(item => item.Playlist.Name, StringComparer.OrdinalIgnoreCase).ToList();
    }

    private sealed class SavedPlaylist
    {
        public string Name { get; set; } = string.Empty;
        public List<string> TrackPaths { get; set; } = new();
    }

    private async void OnRemoveSelectedClicked(object? sender, EventArgs e)
    {
        var selectedTracks = Session.UpNext.Where(track => track.IsSelected).ToList();
        if (selectedTracks.Count == 0)
        {
            Session.ReportStatus("Select one or more tracks to remove from Up Next.");
            return;
        }

        var deleteFiles = await DisplayAlertAsync(
            "Remove selected tracks",
            $"Remove {selectedTracks.Count} selected track(s) from Up Next? Choose Delete files to also permanently delete the audio file(s).",
            "Delete files",
            "Keep files");

        try
        {
            await Session.RemoveQueuedTracksAsync(selectedTracks, deleteFiles);
        }
        catch (Exception ex) when (ex is SQLite.SQLiteException or InvalidOperationException)
        {
            Session.ReportStatus($"Could not finish removing the selected tracks: {ex.Message}");
        }
        finally
        {
            ClearSelectedTracks();
        }
    }

    private void ClearSelectedTracks()
    {
        foreach (var track in Session.UpNext)
            track.IsSelected = false;
    }
}
