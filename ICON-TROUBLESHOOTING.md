# MAUI icon and splash troubleshooting notes

These notes record the μ Librarian investigation in December 2026. They are a reusable starting point, not proof that another app has the same cause.

## Artwork and build inputs

- `MuLibrarian\Resources\AppIcon\appicon.svg` is the icon background, and `appiconfg.svg` is the foreground specified in `MuLibrarian\MuLibrarian.csproj`. The foreground contains the circular artwork and μ♪. `Resources\Splash\splash.svg` is a separate matching splash image; changing it does not by itself fix the taskbar icon.
- SVG text failed to build with this version of MAUI Resizetizer and its SkiaSharp dependencies. Use path outlines instead. Verify a drawn outline against the requested reference rather than assuming it is an exact font glyph.
- A foreground-only change did not regenerate the icon in an incremental build on this setup. Updating the main icon input or performing a clean build regenerated it. Verify the generated icon's artwork and timestamps, not just the source SVG or build success.
- Android adaptive icons have separate foreground and background layers. Check the actual launcher icon and splash on a device; a fast launch can make the splash hard to see.

## Windows: old icon despite a rebuild

1. Before icon verification, check for and uninstall older installed/package copies of this app that use the same package identity. An older installed release can register the old icon even when Windows Machine is running a newly built executable. **Ask before uninstalling**: package removal can delete that installation's local data; export or back up user data first. Do not delete source folders or build outputs as a substitute for uninstalling the app.
2. Remove or update stale Start Menu/Desktop shortcuts that target another checkout or old build. Confirm the shortcut target and icon path; an obsolete shortcut can continue to show an old icon after the app package or executable changes.
3. Check the actual running executable path and start time, generated `appicon.ico`, executable icon and shortcut icon. This project sets the window icon from `appicon.ico` in `MauiProgram.cs` on window creation. Confirm whether Visual Studio launched Debug or Release, then rebuild and launch that same configuration.
4. If the taskbar or Alt+Tab disagrees with the file, inspect the running window's small and large icons with `WM_GETICON`. In this investigation both window icons contained the new artwork even while the shell displayed an old one. Don't conclude that the cache is responsible merely from a screenshot or a matching executable icon.
5. A later icon change again showed a stale image even though the file and live window had the new icon. Notifying the shell with `SHChangeNotify` for the icon, executable and shortcut, followed by an association-change notification, was followed by the correct icon appearing. This is a useful non-destructive refresh to try, but does not prove which notification caused the refresh. Avoid restarting Explorer or deleting caches without the user's consent.
5. Do not assume the app is pinned. Avoid repeated rebuilds or cache clearing without new evidence, and don't launch or stop the user's app without first explaining the action.

## Windows language resources

`SatelliteResourceLanguages` filters .NET satellite assemblies, but did not filter the WinUI native `.mui` files copied by this project's self-contained Windows App SDK. The project filters the WinUI `.mui` items after the App SDK creates its payload items, retaining `en-us`. Verify a **fresh output directory**, including both English MUI files, rather than judging an incremental build with leftover folders. This does not remove generated PNG icon assets; do not assume those are absent from publish output.

## Communication

Compare the user's screenshot to the requested image before declaring success. Separate what was observed from what is suspected, and report which changes and device behaviors have actually been tested. Save relevant notes in the next project or provide their path to a future conversation; a new conversation may not automatically have access to this one.
