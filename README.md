# μ Librarian

μ Librarian is a local music library and player built with .NET MAUI for Windows and Android. Pick a performer, select some albums, add them to the Up Next list and play the list. Or select some genres, generate a playlist on the Up Next tab. Initially you need to add local music folders, scan their tracks, then you can browse your collection by performer, album, genre, or folder.

I created this project as a learning experience to see if GitHub Copilot could create a useful program for my cell phone. I intentionally did not touch any of the code. I started with a blank .Net Maui application with a blank content page. Within a single day I had a functional media player. By the start of the third day I had to stop myself from adding features. What you get is a somewhat clunky very functional media player which I actually like to use. I liked it so much I made the Windows Machine emulator version become a full blown windows application.

## Features

- Play music with track and album navigation, playback controls, and a position scroll bar.
- View track details, album artwork, and available metadata.
- Build an Up Next queue and save or load it as a named playlist.
- Generate or queue a playlist from selected genres.
- Restore the previous queue, track, and saved playback position.
- Review scan warnings and scan performance history.

Saved playlists refer to tracks by their file paths. Tracks that have been moved or removed are skipped when a playlist is loaded. Removing tracks from Up Next offers a choice between keeping or deleting the underlying files; read the confirmation before choosing.

The previous playback queue is stored in the app's local data as `playback-state.json`. Existing playback state from earlier versions is restored and saved in this file on first use.

## Requirements

- Windows 10 version 1809 or later, or Android 5.0 (API 21) or later, as specified by the project. Device and format support may vary.
- Music files accessible on the device. Android may request permission to access audio files and selected folders.

## Getting Started as a Windows or Android user

Download the latest release from the [Releases](https://github.com/guumbo/MuLibrarian/releases) page:

- **Windows:** run `MuLibrarian_Setup.msi`.
- **Android:** install the signed `.apk` on your device. You may need to allow installs from your browser or file manager.

## Getting Started as a Developer

1. Open the Folders page and add the folders containing your music.
2. Scan the folders to build the library.
3. Browse by performer, album, genre, or folder, then play or add tracks to Up Next.
4. Use the Up Next toolbar to save or load a named playlist.

## Building from source

1. Install Visual Studio with .NET MAUI support, a .NET 10 SDK, and the workloads needed for your target platform.
2. Open `MuLibrarian.slnx` and allow NuGet packages to restore.
3. Select the Windows Machine or an Android device/emulator target, then build and run.

The project targets `net10.0-android` and, on Windows, `net10.0-windows10.0.19041.0`. Windows builds are configured as unpackaged applications. See [ICON-TROUBLESHOOTING.md](ICON-TROUBLESHOOTING.md) for notes on icon generation and Windows resource output.
