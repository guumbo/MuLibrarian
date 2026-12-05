using System.Collections.Concurrent;
using System.Diagnostics;
using System.Text.Json;
using Microsoft.Maui.Storage;
using SQLite;

namespace MusicPlayer;

public sealed class MusicLibraryService
{
    private static readonly HashSet<string> SupportedExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".mp3", ".m4a", ".aac", ".flac", ".wav", ".ogg", ".opus", ".wma", ".aiff"
    };

    internal static bool IsSupportedExtension(string extension) => SupportedExtensions.Contains(extension);

    private readonly SQLiteAsyncConnection _database;
    private readonly string _databasePath;
    private readonly FolderMetadataLookupService _folderMetadataLookup = new();

    public MusicLibraryService()
    {
        _databasePath = Path.Combine(FileSystem.AppDataDirectory, "music-library.db3");
        _database = new SQLiteAsyncConnection(_databasePath);
        _database.CreateTableAsync<MediaTrack>().GetAwaiter().GetResult();
        _database.CreateTableAsync<ScanPerformanceRecord>().GetAwaiter().GetResult();
        var columns = _database.GetTableInfoAsync(nameof(MediaTrack)).GetAwaiter().GetResult();
        if (!columns.Any(column => column.Name == nameof(MediaTrack.Genre)))
            _database.ExecuteAsync("ALTER TABLE MediaTrack ADD COLUMN Genre TEXT NOT NULL DEFAULT ''").GetAwaiter().GetResult();
        if (!columns.Any(column => column.Name == nameof(MediaTrack.AlbumArtPath)))
            _database.ExecuteAsync("ALTER TABLE MediaTrack ADD COLUMN AlbumArtPath TEXT NOT NULL DEFAULT ''").GetAwaiter().GetResult();
        if (!columns.Any(column => column.Name == nameof(MediaTrack.Bitrate)))
            _database.ExecuteAsync("ALTER TABLE MediaTrack ADD COLUMN Bitrate INTEGER NOT NULL DEFAULT 0").GetAwaiter().GetResult();
    }

    public List<string> LoadFolders()
    {
        var serialized = Preferences.Default.Get("music-library.folders", "[]");
        return JsonSerializer.Deserialize<List<string>>(serialized) ?? new List<string>();
    }

    public void SaveFolders(IEnumerable<string> folders) =>
        Preferences.Default.Set("music-library.folders", JsonSerializer.Serialize(folders));

    public Task<List<MediaTrack>> GetTracksAsync() => _database.Table<MediaTrack>().OrderBy(track => track.Performer).ThenBy(track => track.Album).ThenBy(track => track.TrackNumber).ToListAsync();

    public Task<List<ScanPerformanceRecord>> GetScanPerformanceAsync() =>
        _database.Table<ScanPerformanceRecord>().OrderByDescending(record => record.CompletedUtc).Take(20).ToListAsync();

    public async Task ExportDatabaseAsync(string destinationFolder)
    {
        var backupPath = Path.Combine(FileSystem.CacheDirectory, $"music-library-export-{Guid.NewGuid():N}.db3");
        try
        {
            await _database.BackupAsync(backupPath, "main");
            await DatabaseExportService.ExportFileAsync(backupPath, destinationFolder);
        }
        finally
        {
            if (File.Exists(backupPath))
                File.Delete(backupPath);
        }
    }

    public Task DeleteTrackAsync(MediaTrack track) => _database.DeleteAsync(track);

    public async Task UpdateGenreAsync(string filePath, string genre)
    {
        var updated = await _database.ExecuteAsync("UPDATE MediaTrack SET Genre = ? WHERE FilePath = ?", genre, filePath);
        if (updated != 1)
            throw new InvalidOperationException("The track is no longer in the library database.");
    }

    public async Task<LibraryScanResult> ScanAsync(IReadOnlyCollection<string> folders, IProgress<LibraryScanProgress>? progress = null)
    {
        var scanStartedUtc = DateTime.UtcNow;
        var totalTimer = Stopwatch.StartNew();
        using var cancellation = new CancellationTokenSource();
        using var discoveredFiles = new BlockingCollection<ScannedAudioFile>(boundedCapacity: 256);
        var discoveryState = new AudioDiscoveryState();
        var scanWorkerReady = new TaskCompletionSource<Thread>(TaskCreationOptions.RunContinuationsAsynchronously);
        var scanTask = Task.Factory.StartNew(
            () => ScanDiscoveredFiles(discoveredFiles, discoveryState, scanWorkerReady, progress, cancellation.Token),
            CancellationToken.None,
            TaskCreationOptions.LongRunning,
            TaskScheduler.Default);
        var discoveryTask = Task.Factory.StartNew(
            () => DiscoverAudioFiles(folders, discoveredFiles, discoveryState, scanWorkerReady.Task, cancellation.Token),
            CancellationToken.None,
            TaskCreationOptions.LongRunning,
            TaskScheduler.Default);

        _ = scanTask.ContinueWith(
            task =>
            {
                if (task.IsFaulted || task.IsCanceled)
                    cancellation.Cancel();
            },
            CancellationToken.None,
            TaskContinuationOptions.ExecuteSynchronously,
            TaskScheduler.Default);

        await Task.WhenAll(scanTask, discoveryTask).ConfigureAwait(false);
        var discovery = discoveryTask.Result;
        var scan = scanTask.Result;
        var warnings = discovery.Warnings.Concat(scan.Warnings).ToList();

        progress?.Report(new LibraryScanProgress("Saving updates to library…", null));
        var databaseTimer = Stopwatch.StartNew();
        var previousTracks = await _database.Table<MediaTrack>().ToListAsync();
        var scannedPaths = scan.Tracks.Select(track => track.FilePath).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var staleTracks = warnings.Count == 0
            ? previousTracks.Where(track => IsWithinFolders(track.FilePath, folders) && !scannedPaths.Contains(track.FilePath)).ToList()
            : new List<MediaTrack>();
        var totalDatabaseUpdates = staleTracks.Count + scan.Tracks.Count;
        var completedDatabaseUpdates = 0;
        progress?.Report(new LibraryScanProgress($"Saving updates to library: 0/{totalDatabaseUpdates}", totalDatabaseUpdates == 0 ? 1 : 0));
        foreach (var oldTrack in staleTracks)
        {
            await _database.DeleteAsync(oldTrack);
            completedDatabaseUpdates++;
            ReportDatabaseProgress();
        }
        foreach (var track in scan.Tracks)
        {
            await _database.InsertOrReplaceAsync(track);
            completedDatabaseUpdates++;
            ReportDatabaseProgress();
        }
        progress?.Report(new LibraryScanProgress("Finalizing library scan…", null));
        databaseTimer.Stop();

        void ReportDatabaseProgress()
        {
            if (completedDatabaseUpdates == totalDatabaseUpdates || completedDatabaseUpdates % 50 == 0)
            {
                var progressValue = totalDatabaseUpdates == 0 ? 1 : (double)completedDatabaseUpdates / totalDatabaseUpdates;
                progress?.Report(new LibraryScanProgress(
                    $"Saving updates to library: {completedDatabaseUpdates}/{totalDatabaseUpdates}",
                    progressValue));
            }
        }

#if ANDROID
        if (warnings.Count == 0)
        {
            foreach (var folder in folders.Where(AndroidFolderAccess.IsTreeUri))
            {
                var legacyCache = AndroidFolderAccess.GetLegacyCacheRoot(folder);
                if (Directory.Exists(legacyCache))
                    Directory.Delete(legacyCache, recursive: true);
            }
        }
#endif

        var duplicates = scan.Tracks
            .GroupBy(track => new
            {
                Folder = Normalize(Path.GetFullPath(track.FolderPath)),
                Performer = Normalize(track.Performer),
                Album = Normalize(track.Album),
                track.TrackNumber,
                Title = Normalize(track.Title)
            })
            .Where(group => group.Count() > 1)
            .Sum(group => group.Count() - 1);

        totalTimer.Stop();
        var completedUtc = DateTime.UtcNow;
        var isNetworkShare = folders.Any(folder => folder.StartsWith("\\\\", StringComparison.Ordinal));
        var sourceType = isNetworkShare ? "Network share" : folders.Any(IsAndroidTreeUri) ? "Android SAF" : "Local storage";
        await _database.InsertAsync(new ScanPerformanceRecord
        {
            StartedUtc = scanStartedUtc,
            CompletedUtc = completedUtc,
            SourceType = sourceType,
            RootFolderCount = folders.Count,
            DiscoveryWorkers = 1,
            MetadataWorkers = 1,
            DiscoveredFiles = (int)Math.Min(int.MaxValue, discovery.DiscoveredFiles),
            ScannedFiles = scan.ProcessedFiles,
            WarningCount = warnings.Count,
            DiscoveryMilliseconds = discovery.DurationMilliseconds,
            MetadataReadMilliseconds = scan.MetadataReadMilliseconds,
            MetadataWorkerMilliseconds = scan.WorkerDurationMilliseconds,
            DatabaseMilliseconds = databaseTimer.ElapsedMilliseconds,
            TotalMilliseconds = totalTimer.ElapsedMilliseconds
        });

        return new LibraryScanResult(scan.Tracks, duplicates, warnings);

        static bool IsAndroidTreeUri(string folder)
        {
#if ANDROID
            return AndroidFolderAccess.IsTreeUri(folder);
#else
            return false;
#endif
        }
    }

    private static AudioDiscoveryResult DiscoverAudioFiles(
        IReadOnlyCollection<string> folders,
        BlockingCollection<ScannedAudioFile> discoveredFiles,
        AudioDiscoveryState state,
        Task<Thread> scanWorkerTask,
        CancellationToken cancellationToken)
    {
        var warnings = new List<string>();
        var discoveredPaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var scanThread = scanWorkerTask.WaitAsync(cancellationToken).GetAwaiter().GetResult();
        var discoveryPrioritySet = false;
        var discoveryTimer = Stopwatch.StartNew();
        try
        {
            Thread.CurrentThread.Priority = ThreadPriority.AboveNormal;
            discoveryPrioritySet = true;
            foreach (var folder in folders)
            {
                cancellationToken.ThrowIfCancellationRequested();
#if ANDROID
                if (AndroidFolderAccess.IsTreeUri(folder))
                {
                    try
                    {
                        AndroidFolderAccess.EnumerateAudioFiles(folder, document =>
                        {
                            var metadataPath = Path.Combine("SAF", document.RelativePath);
                            AddDiscoveredFile(new ScannedAudioFile(
                                document.Uri,
                                metadataPath,
                                Path.GetDirectoryName(metadataPath) ?? "SAF",
                                Path.GetFileName(metadataPath)));
                        });
                    }
                    catch (UnauthorizedAccessException ex)
                    {
                        warnings.Add($"Access denied to selected folder: {ex.Message}");
                    }
                    catch (IOException ex)
                    {
                        warnings.Add($"Could not read selected folder: {ex.Message}");
                    }
                    continue;
                }
#endif
                var fullFolder = Path.GetFullPath(folder);
                if (!Directory.Exists(fullFolder))
                {
                    warnings.Add($"Folder no longer exists: {folder}");
                    continue;
                }

                var pendingDirectories = new Stack<string>();
                pendingDirectories.Push(fullFolder);
                while (pendingDirectories.Count > 0)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    var directory = pendingDirectories.Pop();
                    try
                    {
                        foreach (var child in Directory.EnumerateDirectories(directory))
                            pendingDirectories.Push(child);
                        foreach (var file in Directory.EnumerateFiles(directory))
                        {
                            cancellationToken.ThrowIfCancellationRequested();
                            if (SupportedExtensions.Contains(Path.GetExtension(file)))
                            {
                                var fullPath = Path.GetFullPath(file);
                                AddDiscoveredFile(new ScannedAudioFile(
                                    fullPath,
                                    fullPath,
                                    Path.GetDirectoryName(fullPath) ?? string.Empty,
                                    Path.GetFileName(fullPath)));
                            }
                        }
                    }
                    catch (UnauthorizedAccessException ex)
                    {
                        warnings.Add($"Access denied to {directory}: {ex.Message}");
                    }
                    catch (IOException ex)
                    {
                        warnings.Add($"Could not read {directory}: {ex.Message}");
                    }
                }
            }
        }
        finally
        {
            discoveryTimer.Stop();
            discoveredFiles.CompleteAdding();
            if (discoveryPrioritySet)
                scanThread.Priority = Thread.CurrentThread.Priority;
        }

        return new AudioDiscoveryResult(warnings, discoveryTimer.ElapsedMilliseconds, Interlocked.Read(ref state.DiscoveredCount));

        void AddDiscoveredFile(ScannedAudioFile file)
        {
            if (!discoveredPaths.Add(file.FilePath))
                return;

            discoveredFiles.Add(file, cancellationToken);
            Interlocked.Increment(ref state.DiscoveredCount);
        }
    }

    private MetadataScanResult ScanDiscoveredFiles(
        BlockingCollection<ScannedAudioFile> discoveredFiles,
        AudioDiscoveryState state,
        TaskCompletionSource<Thread> scanWorkerReady,
        IProgress<LibraryScanProgress>? progress,
        CancellationToken cancellationToken)
    {
        Thread.CurrentThread.Priority = ThreadPriority.Lowest;
        scanWorkerReady.TrySetResult(Thread.CurrentThread);
        var refreshedTracks = new List<MediaTrack>();
        var warnings = new List<string>();
        var processedFiles = 0;
        long metadataReadMilliseconds = 0;
        var workerTimer = Stopwatch.StartNew();
        var lastProgressReport = Stopwatch.GetTimestamp();
        progress?.Report(new LibraryScanProgress("Scanning audio metadata…", null));

        foreach (var file in discoveredFiles.GetConsumingEnumerable(cancellationToken))
        {
            var fileTimer = Stopwatch.StartNew();
            var discoveredCount = Interlocked.Read(ref state.DiscoveredCount);
            if (processedFiles == 0 || Stopwatch.GetElapsedTime(lastProgressReport) >= TimeSpan.FromMilliseconds(250))
            {
                double? progressValue = discoveredCount > 0 ? Math.Min(1d, (double)processedFiles / discoveredCount) : null;
                progress?.Report(new LibraryScanProgress($"Scanning: {processedFiles}/{discoveredCount} — {file.DisplayName}", progressValue));
                lastProgressReport = Stopwatch.GetTimestamp();
            }

            try
            {
#if ANDROID
                using var taggedFile = AndroidFolderAccess.IsTreeUri(file.FilePath)
                    ? TagLib.File.Create(AndroidFolderAccess.CreateFileAbstraction(file.FilePath, file.MetadataPath))
                    : TagLib.File.Create(file.FilePath);
#else
                using var taggedFile = TagLib.File.Create(file.FilePath);
#endif
                var tag = taggedFile.Tag;
                var rawGenres = tag.Genres?.ToArray() ?? Array.Empty<string>();
                var audioBitrate = taggedFile.Properties.AudioBitrate;
                var needsWindowsMetadata = audioBitrate <= 0 || rawGenres.Any(IsNumericGenreCode);
                var windowsMetadata = needsWindowsMetadata
                    ? ReadWindowsMetadataAsync(file.FilePath, warnings).GetAwaiter().GetResult()
                    : new WindowsMusicMetadata(0, null);
                var inferred = _folderMetadataLookup.Lookup(file.MetadataPath);
                var performer = FirstValue(tag.Performers) ?? FirstValue(tag.AlbumArtists) ?? inferred.Performer;
                var album = string.IsNullOrWhiteSpace(tag.Album) ? inferred.Album : tag.Album;
                var albumArtPath = tag.Pictures.FirstOrDefault() is { } picture
                    ? SaveAlbumArt(performer, album, picture)
                    : string.Empty;
                refreshedTracks.Add(new MediaTrack
                {
                    FilePath = file.FilePath,
                    FolderPath = file.FolderPath,
                    Performer = performer,
                    Album = album,
                    TrackNumber = tag.Track == 0 || tag.Track > int.MaxValue ? inferred.TrackNumber : (int)tag.Track,
                    Title = string.IsNullOrWhiteSpace(tag.Title) ? inferred.Title : tag.Title,
                    Bitrate = audioBitrate > 0 ? audioBitrate : windowsMetadata.Bitrate,
                    Genre = ReadGenres(rawGenres, windowsMetadata.Genre),
                    AlbumArtPath = albumArtPath
                });
            }
            catch (TagLib.CorruptFileException ex)
            {
                warnings.Add($"Unreadable audio metadata in {file.DisplayName}: {ex.Message}");
            }
            catch (TagLib.UnsupportedFormatException ex)
            {
                warnings.Add($"Unsupported audio format in {file.DisplayName}: {ex.Message}");
            }
            catch (IndexOutOfRangeException ex)
            {
                warnings.Add($"Malformed audio metadata in {file.DisplayName}: {ex.Message}");
            }
            catch (NotSupportedException ex)
            {
                warnings.Add($"Could not scan {file.DisplayName}: {ex.Message}");
            }
            catch (IOException ex)
            {
                warnings.Add($"Could not read {file.DisplayName}: {ex.Message}");
            }
            catch (UnauthorizedAccessException ex)
            {
                warnings.Add($"Access denied to {file.DisplayName}: {ex.Message}");
            }
            finally
            {
                fileTimer.Stop();
                metadataReadMilliseconds += fileTimer.ElapsedMilliseconds;
                processedFiles++;
                if (Stopwatch.GetElapsedTime(lastProgressReport) >= TimeSpan.FromMilliseconds(250))
                {
                    discoveredCount = Interlocked.Read(ref state.DiscoveredCount);
                    double? progressValue = discoveredCount > 0 ? Math.Min(1d, (double)processedFiles / discoveredCount) : null;
                    progress?.Report(new LibraryScanProgress($"Scanned: {processedFiles}/{discoveredCount}", progressValue));
                    lastProgressReport = Stopwatch.GetTimestamp();
                }
            }
        }

        workerTimer.Stop();
        progress?.Report(new LibraryScanProgress(
            $"Scanning audio metadata ({processedFiles}/{processedFiles})…",
            1));

        return new MetadataScanResult(refreshedTracks, warnings, processedFiles, metadataReadMilliseconds, workerTimer.ElapsedMilliseconds);
    }

    private static string SaveAlbumArt(string performer, string album, TagLib.IPicture picture)
    {
        var extension = picture.MimeType.ToLowerInvariant() switch
        {
            "image/png" => ".png",
            "image/webp" => ".webp",
            "image/gif" => ".gif",
            _ => ".jpg"
        };
        var albumKey = System.Security.Cryptography.SHA256.HashData(
            System.Text.Encoding.UTF8.GetBytes($"{performer}\0{album}"));
        var directory = Path.Combine(FileSystem.AppDataDirectory, "album-art");
        Directory.CreateDirectory(directory);
        var artPath = Path.Combine(directory, Convert.ToHexString(albumKey) + extension);
        if (!File.Exists(artPath))
            File.WriteAllBytes(artPath, picture.Data.Data);
        return artPath;
    }

    private static string ReadGenres(IEnumerable<string> rawGenres, string? windowsGenre)
    {
        var genres = new List<string>();
        var unmappedNumericCodes = new List<string>();
        foreach (var rawGenre in rawGenres ?? Array.Empty<string>())
        {
            if (string.IsNullOrWhiteSpace(rawGenre))
                continue;

            var genre = rawGenre.Trim();
            var mappedGenre = TagLib.Genres.IndexToAudio(genre);
            if (!string.IsNullOrWhiteSpace(mappedGenre))
                genres.Add(mappedGenre.Trim());
            else if (IsNumericGenreCode(genre))
                unmappedNumericCodes.Add(genre);
            else
                genres.Add(genre);
        }

        if (unmappedNumericCodes.Count > 0)
        {
            if (!string.IsNullOrWhiteSpace(windowsGenre))
                genres.Add(windowsGenre);
            else
                genres.AddRange(unmappedNumericCodes);
        }

        return string.Join("; ", genres.Distinct(StringComparer.OrdinalIgnoreCase));
    }

    private static bool IsNumericGenreCode(string genre)
    {
        var value = genre;
        if (value.Length >= 2 && value[0] == '(' && value[^1] == ')')
            value = value[1..^1];
        return byte.TryParse(value, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out _);
    }

    private static async Task<WindowsMusicMetadata> ReadWindowsMetadataAsync(string file, List<string> warnings)
    {
#if WINDOWS
        try
        {
            var metadata = await ReadWindowsMetadataCoreAsync(file).WaitAsync(TimeSpan.FromSeconds(5));
            return metadata;
        }
        catch (TimeoutException)
        {
            warnings.Add($"Windows metadata lookup timed out for {Path.GetFileName(file)}.");
            return new WindowsMusicMetadata(0, null);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException or System.Runtime.InteropServices.COMException)
        {
            warnings.Add($"Could not read Windows music properties in {Path.GetFileName(file)}: {ex.Message}");
            return new WindowsMusicMetadata(0, null);
        }
#else
        await Task.CompletedTask;
        return new WindowsMusicMetadata(0, null);
#endif
    }

#if WINDOWS
    private static async Task<WindowsMusicMetadata> ReadWindowsMetadataCoreAsync(string file)
    {
        var storageFile = await Windows.Storage.StorageFile.GetFileFromPathAsync(file);
        var properties = await storageFile.Properties.GetMusicPropertiesAsync();
        var genres = properties.Genre.Where(genre => !string.IsNullOrWhiteSpace(genre)).Select(genre => genre.Trim());
        var genreText = string.Join("; ", genres);
        return new WindowsMusicMetadata(
            (int)Math.Min(properties.Bitrate, (uint)int.MaxValue),
            string.IsNullOrWhiteSpace(genreText) ? null : genreText);
    }
#endif

    private static string? FirstValue(IEnumerable<string>? values) =>
        values?.FirstOrDefault(value => !string.IsNullOrWhiteSpace(value))?.Trim();

    private static string Normalize(string value) => value.Trim().ToUpperInvariant();

    private static bool IsWithinFolders(string file, IEnumerable<string> folders)
    {
#if ANDROID
        if (AndroidFolderAccess.IsTreeUri(file))
            return folders.Any(folder => AndroidFolderAccess.IsTreeUri(folder) &&
                (file.Equals(folder, StringComparison.OrdinalIgnoreCase) ||
                 file.StartsWith(folder.TrimEnd('/') + "/", StringComparison.OrdinalIgnoreCase)));
#endif
        var fullFile = Path.GetFullPath(file);
        return folders.Any(folder =>
        {
#if ANDROID
            var root = AndroidFolderAccess.IsTreeUri(folder)
                ? AndroidFolderAccess.GetLegacyCacheRoot(folder)
                : Path.GetFullPath(folder);
#else
            var root = Path.GetFullPath(folder);
#endif
            root = root.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            return fullFile.StartsWith(root + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase) ||
                   fullFile.Equals(root, StringComparison.OrdinalIgnoreCase);
        });
    }

    private sealed record ScannedAudioFile(string FilePath, string MetadataPath, string FolderPath, string DisplayName);
    private sealed record WindowsMusicMetadata(int Bitrate, string? Genre);
    private sealed record AudioDiscoveryResult(List<string> Warnings, long DurationMilliseconds, long DiscoveredFiles);
    private sealed record MetadataScanResult(List<MediaTrack> Tracks, List<string> Warnings, int ProcessedFiles, long MetadataReadMilliseconds, long WorkerDurationMilliseconds);
    private sealed class AudioDiscoveryState
    {
        public long DiscoveredCount;
    }
}

public sealed record LibraryScanProgress(string Message, double? Progress);

public sealed record LibraryScanResult(List<MediaTrack> Tracks, int DuplicateCount, List<string> Warnings);
