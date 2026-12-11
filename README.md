# EVE-O Preview for macOS

`EVE-O Preview for macOS` is a lightweight companion app for EVE Online multiboxing on macOS.

It helps you keep track of multiple running clients with live preview overlays and quick client switching, while staying focused on a simple, practical workflow.

## Support

Enjoying EVE-O Preview? You can say thanks and support the project by sending ISK in EVE Online to the character **`eve-o-preview`**.

Every contribution is appreciated. Thank you for helping this macOS project grow!

### Top supporters

We will publish and update a leaderboard of the top ISK supporters right here in this README.

| Rank | EVE Online character | Total ISK contributed |
| --- | --- | --- |
| - | Supporter entries will be added here | - |

## Screenshots

Main app window (actual v0.2.4 build, waiting for Screen Recording permission):

![Main app window](app-main-window-transparent.png)

The window uses native translucent materials on supported macOS versions. Its tint follows the content behind it, the system theme, and accessibility settings. This screenshot is from the working app, not the separate design demo.

EVE Online on macOS (game-client screenshot):

![EVE Online on macOS](overlay-in-action-transparent.png)

[Open the original full-resolution game screenshot](overlay-in-action.png).

## What it does

- detects running EVE Online clients
- shows live thumbnail previews
- lets you click a preview to focus the matching client
- remembers thumbnail positions
- saves local app settings
- hides the active client's preview or all previews when switching away from EVE
- highlights the active client, toggles preview frames, and zooms previews on hover
- keeps a separate preview arrangement for each active client
- optionally minimizes inactive clients (requires Accessibility)
- ships as a ready-to-test macOS `.app` and `.dmg`

## Built for macOS

This project is a dedicated macOS implementation built with:

- .NET 8
- Avalonia UI
- CoreGraphics for client discovery
- ScreenCaptureKit for native window preview streams
- AppleScript / System Events as a client activation fallback

## How to use

1. Start one or more EVE Online clients.
2. Launch `EVE-O Preview for macOS`.
3. Allow macOS permissions if prompted.
4. Use the main window to detect clients and manage settings.
5. Click a floating preview to bring the matching client to the front.

## Build

Requires macOS 12.3 or later, the .NET 8 SDK, and Xcode Command Line Tools.
The build compiles an Objective-C ScreenCaptureKit bridge for the selected architecture.

From the repository root:

```bash
./mac/scripts/build-dmg.sh
```

Build output:

- `mac/dist/EVE-O Preview.app`
- `mac/dist/eve-o-preview-mac-osx-arm64.dmg`

Optional Intel build:

```bash
RUNTIME=osx-x64 ./mac/scripts/build-dmg.sh
```

## macOS permissions

Depending on your macOS settings, the app may request access to:

- Accessibility
- Automation
- Screen Recording

Screen Recording is required for window titles and preview capture. Use **Set up Screen Recording** in Access & updates to request permission or open the matching System Settings page. Accessibility and Automation may be needed for the client activation fallback; client discovery no longer waits for System Events.

Preview streams deliver up to 5 frames per second at thumbnail resolution. The focused client's preview pauses after its first frame and resumes when focus moves elsewhere. The last frame stays visible while capture restarts after a size or display-scale change. Capture errors and missing Screen Recording permission appear inside the affected preview. After granting permission, reopen the app if macOS requests it.

### Native capture checks

From the repository root, build and run the buffer-copy and stream-lifecycle checks.

```bash
xcrun clang -mmacosx-version-min=12.3 -O2 -fobjc-arc -fblocks \
  mac/tests/WindowCaptureTests.m \
  -framework Foundation -framework AppKit -framework ApplicationServices -framework ScreenCaptureKit \
  -framework CoreGraphics -framework CoreMedia -framework CoreVideo \
  -o /tmp/eve-native-capture-tests
/tmp/eve-native-capture-tests --live
```

The live check captures only its own test window. It is skipped when Screen Recording permission is unavailable.

Run the headless overlay behavior checks without opening game windows:

```bash
dotnet run --project mac/tests/OverlayBehaviorTests -c Release
```

### Preview behavior

**Show previews over full-screen clients** is optional and off by default. It hides the Dock icon so macOS can show previews in other apps' full-screen Spaces. Open settings or quit using the menu-bar icon. Full-screen EVE clients remain in the detected client list.

Behavior and Appearance settings apply on the next client refresh (normally within two seconds). Click **Save settings** to keep preferences after restarting.

- **Hide preview of active EVE client** hides only the foreground client's thumbnail.
- **Hide previews when no EVE client is active** hides all thumbnails while another app is foreground. Hidden previews stop their capture streams.
- **Unique layout for each active EVE client**, together with **Track client locations**, remembers a complete arrangement of thumbnails for each foreground character. Switching away from EVE keeps the last layout. Characters are identified by their client window titles.
- **Minimize inactive EVE clients** only minimizes other EVE processes while an EVE client is foreground. Use **Set up Accessibility** in Access & updates first. Clicking a preview restores the selected window before activation. Disabling the option stops further minimization; it does not automatically restore all windows.
- **Zoom on hover** temporarily enlarges a preview within the current screen. Leaving it restores its original position and size; dragging saves the normal-sized position.
- **Show frames** controls preview borders. **Highlight active client** accents the border and title independently of whether the title overlay is visible.

The old disabled minimization placeholder is reset to off on upgrade, so it cannot unexpectedly minimize game windows.

### Interface and updates

The compact settings window groups controls into Clients, Behavior, Appearance, and Access & updates. Navigation moves from the sidebar to the top when the window is narrow; both system light and dark themes are supported.

On macOS 26 and later, the window uses AppKit's native `NSGlassEffectView` behind the controls. Older systems use native vibrancy. Reduce Transparency switches the native background to an opaque surface. The main header no longer repeats the app icon or name; the toolbar shares the system title-bar area.

A monochrome icon in the macOS menu bar keeps the app reachable. Closing or minimizing the settings window hides only that window, leaving preview overlays running. The icon menu offers Show, Hide, Refresh clients, Check for updates, and Quit. Reopening from the Dock restores the settings window. Quit and macOS shutdown still exit normally. If a tray menu cannot be created, Close retains normal exit behavior.

At launch, the app can check the latest stable release in `ciws/eve-o-preview-macos` on GitHub and automatically download a newer DMG for the running architecture. Downloads require an uploaded asset with a valid SHA-256 digest, are size-limited, and are verified before being made available. Failed or interrupted downloads do not replace a verified cached file. GitHub access is anonymous; no account or token is needed. Offline failures do not stop previews.

Updates are saved under `~/Library/Application Support/EveOPreview.Mac/Updates/`. The bottom bar shows download progress and offers **Show download** when ready. **Automatic installation is not implemented yet**: quit the app and install the downloaded build manually. SHA-256 checks integrity, not the developer's signing identity. Signed installation and relaunch will be added with Developer ID signing and notarization.

Disable startup checks in Access & updates and save if you prefer no automatic GitHub requests. **Check now** performs a manual check, limited to once per minute.

Update checks and rendering can be tested without touching the installed app:

```bash
dotnet run --project mac/tests/UpdateTests -c Release
dotnet run --project mac/tests/OverlayBehaviorTests -c Release -- --design
```

## Project status

This is an early public macOS release focused on the core experience:

- find running EVE clients
- preview them live
- switch between them quickly

## Known limitations

- this is still an early macOS release
- minimizing inactive clients requires Accessibility, and a minimized game's preview may stop updating
- feature parity with the Windows ecosystem is not complete
- Apple Silicon build is the default packaged output

## Credits

- macOS port and current project work by `eve-o-preview`
- full-screen, capture-performance, active-client and installation contributions by [`geglne`](https://github.com/geglne), adapted to the current interface
- inspired by the original `EVE-O Preview` idea and workflow created by the wider EVE multiboxing community

## Release

For local builds, `./mac/scripts/install.sh` installs the verified bundle; `--update` replaces an existing copy with rollback on a failed final signature check. Quit the app first. No privacy permissions are reset automatically, and quarantine protection is not removed. Set `SIGN_IDENTITY` explicitly to re-sign with your development certificate; ad-hoc builds may still require permission again.

`./mac/scripts/uninstall.sh` removes the app but keeps settings and permissions. Use `--purge` to also delete settings, or `--reset-permissions` to explicitly reset this app's privacy grants. These scripts are for local development, not automatic updates.

Current packaged build output:

- `mac/dist/eve-o-preview-mac-osx-arm64.dmg`

To release version X.Y.Z:

1. Set `<Version>X.Y.Z</Version>` in `mac/EveOPreview.Mac/EveOPreview.Mac.csproj`. This is the only place the version is defined.
2. Run `./mac/scripts/build-dmg.sh`. It copies the version into the app bundle, and **About EVE-O Preview** shows it.
3. Attach `mac/dist/eve-o-preview-mac-osx-arm64.dmg` to a GitHub release tagged `vX.Y.Z`.
