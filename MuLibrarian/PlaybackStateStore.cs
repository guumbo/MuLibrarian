using System.Text.Json;

namespace MuLibrarian;

internal sealed class PersistedPlaybackState
{
    public List<string> QueuePaths { get; set; } = new();
    public string? CurrentTrackPath { get; set; }
    public double PlaybackPositionSeconds { get; set; }
}

internal static class PlaybackStateStore
{
    public static PersistedPlaybackState Deserialize(string json)
    {
        var state = JsonSerializer.Deserialize<PersistedPlaybackState>(json)
            ?? throw new JsonException("Saved playback state is empty.");
        if (state.QueuePaths is null)
            throw new JsonException("Saved playback queue is invalid.");
        return state;
    }

    public static void Save(string path, PersistedPlaybackState state)
    {
        var temporaryPath = path + ".tmp";
        File.WriteAllText(temporaryPath, JsonSerializer.Serialize(state));
        File.Move(temporaryPath, path, overwrite: true);
    }
}
