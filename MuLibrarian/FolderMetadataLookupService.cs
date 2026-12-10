using System.Text.RegularExpressions;

namespace MuLibrarian;

public sealed class FolderMetadataLookupService
{
    private static readonly Regex TrackFilePattern = new(
        @"^\s*(?:\[|\()?\s*(?<number>\d{1,3})(?:\]|\))?\s*[._ -]+\s*(?<title>.+?)\s*$",
        RegexOptions.Compiled | RegexOptions.CultureInvariant);

    public FolderMetadata Lookup(string filePath)
    {
        var albumDirectory = Path.GetDirectoryName(filePath) ?? string.Empty;
        var performerDirectory = Directory.GetParent(albumDirectory)?.Name;
        var album = Path.GetFileName(albumDirectory);
        var fileName = Path.GetFileNameWithoutExtension(filePath);
        var match = TrackFilePattern.Match(fileName);

        return new FolderMetadata(
            string.IsNullOrWhiteSpace(performerDirectory) ? "Unknown performer" : performerDirectory,
            string.IsNullOrWhiteSpace(album) ? "Unknown album" : album,
            match.Success && int.TryParse(match.Groups["number"].Value, out var trackNumber) ? trackNumber : 0,
            match.Success ? match.Groups["title"].Value.Trim() : fileName);
    }
}

public sealed record FolderMetadata(string Performer, string Album, int TrackNumber, string Title);
