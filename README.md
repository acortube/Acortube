# Acortube

**English** | [한국어](README.ko.md)

**A desktop YouTube downloader (GUI) for Windows, macOS and Linux, powered by yt-dlp**

Paste a link, pick the quality and format, and Acortube downloads it.
The downloading is done by [yt-dlp](https://github.com/yt-dlp/yt-dlp); Acortube is the friendly window on top of it.

## Features

- **Video**: Best quality down to 4K, 1440p, 1080p or 720p, with an estimated file size for each. MP4, MKV and WebM.
- **Audio only**: MP3, M4A, Opus, FLAC, WAV, or the original stream as is
- **Playlists**: Tick items in the list or select a range (`1-10, 15, 20-`). Creating a folder and numbering files are optional.
- **Subtitles / dubbing**: Choose from the subtitles each video actually has (uploaded, auto-generated or auto-translated) and from its dubbed audio tracks (other-language audio, YouTube auto-dubbing, etc.).
  - Save subtitles embedded in the video, as a separate `.srt` file, or both.
  - Videos without audio in the chosen language fall back to the original audio.
- **Tags**: Set or turn off title, artist, album, year and cover for audio (MP3, M4A) and video (MP4, MKV), per video.
  - Titles like "AJR - Way Less Sad (Official Video)" are pre-filled as artist `AJR` and title `Way Less Sad`. You can edit them.
  - Turn tags off to save a clean file with no tags or cover.
  - Playlists are cleaned up automatically for each video.
- **Editing-friendly (H.264)**: Prefers a codec that opens well in video editors and older devices.
- **Download queue**: Several downloads at once, cancel and resume, a clear reason when something fails, and a log viewer.
  - One progress bar per item, even when video and audio are downloaded separately.
  - Waiting downloads are restored and resumed after a restart.
  - Files that already exist are marked "skipped", with an [Overwrite] button.
  - Removing an item from the list also cleans up its partial files (`.part`, etc.).
- **Instant download**: With the toolbar switch on, clicking [Paste link] starts downloading right away with the current settings. Playlists open a selection window.
- **Browser extension**: Adds an [Acortube] button to YouTube video pages in Chrome, Edge and Whale, plus right-click → [Send to Acortube], to download in the app right away (`acortube://` links).
- **Subscriptions (auto backup)**: Subscribe to a channel or playlist, and new videos are downloaded automatically with the settings you chose.
  - Choose what to get at first: only new videos from now on, the 5 latest too, or everything already there.
  - Shorts and past live streams can be skipped. Each subscription saves into its own folder.
  - Checks run shortly after launch and then every few hours (1–24). Optionally keep running in the tray when the window is closed.
- **History**: Open downloaded files or their folder, or download again
- **Automatic tool setup**: On first run, install yt-dlp, ffmpeg and Deno with one click. yt-dlp updates are checked once a day.
- **Languages**: English and Korean. Choose under [Settings → Language], or leave it on "Auto" to follow the system language. Takes effect after a restart.
- **Also**: Dark and light themes (Settings → Appearance, or follow the system setting), drag and drop links onto the window, a notification when downloads finish, single-instance app, and an About window (F1) with "Copy info" for bug reports

## Installing

**Download the latest version from [Releases](https://github.com/acortube/Acortube/releases/latest).** Nothing else (such as .NET or Python) is needed.

| File | For | Description |
|---|---|---|
| `Acortube-<version>-Setup-win64.exe` | Windows 10/11 | **Installer (recommended)**. Installs like any program; open it from the Start menu. |
| `Acortube-<version>-Portable-win64.zip` | Windows 10/11 | **Portable**. No installation: extract to a new folder and run `Acortube.exe`. |
| `Acortube-<version>-macOS-arm64.dmg` | macOS 12+ (Apple Silicon: M1/M2/M3/M4) | **Mac app** for Apple Silicon Macs. |
| `Acortube-<version>-macOS-x64.dmg` | macOS 12+ (Intel) | **Mac app** for Intel Macs. |
| `Acortube-<version>-linux-x64.tar.gz` | Linux (64-bit PC) | **Linux build**. Extract and run `./Acortube`. |
| `Acortube-<version>-linux-arm64.tar.gz` | Linux (ARM, e.g. Raspberry Pi 5) | **Linux build** (ARM). |

### Windows

1. Run the installer. Choose "Install for me only" to install without admin rights.
   - The files are not code-signed, so SmartScreen may warn you. Click **More info → Run anyway**.
2. The **[Tool status]** window opens on first launch. Click **[Install missing tools]** to download yt-dlp, ffmpeg and Deno automatically (about 200 MB, only once).

- To update, just run the new installer. Settings, history and installed tools live in `%APPDATA%\Acortube`, so they are kept.
- Uninstall from [Settings → Apps → Installed apps]. The uninstaller asks whether to remove settings and tools too.

### macOS

1. Open the DMG and drag **Acortube** into **Applications**. (Not sure which one? Apple menu → About This Mac: "Apple M…" = arm64, "Intel" = x64.)
2. The app is not signed by Apple, so macOS blocks it the first time. To open it:
   - Open Acortube once, close the warning, then go to **System Settings → Privacy & Security** and click **Open Anyway** next to Acortube, or
   - In Terminal: `xattr -dr com.apple.quarantine /Applications/Acortube.app`
3. On first launch, click **[Install missing tools]** to download yt-dlp, ffmpeg and Deno automatically (only once).

- Settings, history and tools live in `~/Library/Application Support/Acortube`.

### Linux

1. Extract and run `Acortube` in the folder: `tar xzf Acortube-<version>-linux-x64.tar.gz && ./Acortube-<version>-linux-x64/Acortube`
2. The first launch adds Acortube to your app menu and links `acortube://` (browser extension) to it. If you move the folder, just launch it once again.
3. Click **[Install missing tools]** for yt-dlp and Deno. Install ffmpeg with your package manager (`sudo apt install ffmpeg`, `sudo dnf install ffmpeg`, `sudo pacman -S ffmpeg`).

- Settings, history and tools live in `~/.config/acortube`.

### iPhone

There is no iPhone version. The App Store does not allow YouTube downloaders, and iOS does not let apps run tools like yt-dlp and ffmpeg.

### Android (phone)

The phone app now lives in its own repository, **[Acortube Mobile](https://github.com/acortube/Acortube-Mobile)**. Get the APK from [its Releases](https://github.com/acortube/Acortube-Mobile/releases/latest).

## Usage

1. Copy a YouTube link and click the red **[Paste link]** button at the top. Press Ctrl+L to type a link, or drag one onto the window.
2. In the toolbar, choose the download type (video/audio), quality (bitrate for audio), format, save location, subtitles/dubbing and tags.
3. A video card (thumbnail, info, estimated size) appears at the top of the list. Click **[Download]** on the card. You can load several links and set options per card.

With [Instant] on, steps 2 and 3 are skipped.

### Subscriptions (auto backup)

1. Open the **[Subscriptions]** tab and enter a channel (`https://www.youtube.com/@name`) or playlist (`list=`) link, then click **[Subscribe]**. You can also click **[Subscribe]** on a loaded channel or playlist card.
2. Choose what to download at first and the folder name. The download settings are the ones selected in the toolbar at that moment.
3. New videos are checked automatically and added to the download list. Uncheck a subscription to pause it; right-click for **Check now**, **Open save folder**, **Use current toolbar settings** or **Unsubscribe**.

Check interval and **Keep running in the tray when the window is closed** are under [Settings → Subscriptions (auto backup)]. To quit completely while running in the tray, right-click the tray icon → [Quit].

### Browser extension

1. In Acortube, click **[Settings → Browser integration → Open extension folder]**.
2. In your browser, open `chrome://extensions` (Edge: `edge://extensions`, Whale: `whale://extensions`) and turn on **Developer mode**.
3. Click **[Load unpacked]** and choose the folder opened in step 1.

Now you can send a video with the **[Acortube]** button on YouTube video pages, the right-click menu on YouTube links and pages, or the Acortube toolbar icon. The first time, the browser asks whether to open Acortube; allow it. With Instant download on it downloads right away; otherwise the settings window opens.

You can also make `acortube://download?url=<URL-encoded address>` links yourself. On Windows they are linked automatically every time Acortube starts (the copy you started last receives them). On Mac they are built into the app.

### Troubleshooting

| Problem | Solution |
|---|---|
| "Bot check" error | If you use a VPN (Cloudflare WARP, etc.), turn it off and try again. If that doesn't help, choose Firefox under [Settings → Browser cookies] |
| "Age-restricted" or "members-only" errors | Under [Settings → Browser cookies], choose Firefox logged in to YouTube. Recent Chrome, Edge and Whale on Windows encrypt their cookies, so they usually can't be read |
| 403 errors, downloads suddenly stop working | YouTube has often changed. [Tool status] → [Update yt-dlp] |
| Only up to 360p is available | Often happens when Deno is missing. Install it from [Tool status] |
| The video won't open in an editor | Turn on **Prefer editing-friendly (H.264)** in Settings and download again |
| Resume a canceled download | Click **[Retry]** in the list; it resumes where it stopped |
| Quality list or sizes look wrong | Check `last_info.json` and `last_error.txt` in [Tool status] → [Diagnostics folder] |

## File locations

| What | Windows | macOS | Linux |
|---|---|---|---|
| Settings, history, installed tools (`bin`) | `%APPDATA%\Acortube` | `~/Library/Application Support/Acortube` | `~/.config/acortube` |
| Default save location | `Downloads\Acortube` | same | same |

## Project structure

Acortube is written in C# (.NET 10) with [Avalonia](https://avaloniaui.net/), so the same code runs on Windows, macOS and Linux.
Up to 0.3.0 it was a Python/PySide6 app; that code is kept in the `v0.3.0` tag.

```
Acortube.sln
src/
  Acortube.Core/             Logic with no UI (class library)
    Settings.cs              Settings (settings.json, same format as the Python version)
    I18n.cs, Locales/*.json  Translation: T("Korean source") → current language
    Paths.cs, Utils.cs       Paths, formatting, file name cleanup
    Deps.cs                  Finds yt-dlp / ffmpeg / JS runtime, checks versions
    Installer.cs             Automatic tool install, yt-dlp -U updates
    Options.cs               Download options → yt-dlp command-line arguments
    Progress.cs              Parses yt-dlp output
    DownloadJob.cs           One download = one yt-dlp process
    Fetcher.cs, Metadata.cs  Video / playlist info (yt-dlp -J) and parsing it
    QueueManager.cs          Queue with a concurrency limit
    Errors.cs, Tags.cs       Readable error messages, tag guessing
    Stores.cs                Download history, saved queue
    Subscriptions.cs         Channel / playlist subscriptions (auto backup)
  Acortube/                  Avalonia app (windows, dialogs, tray)
tests/Acortube.Tests/        Unit tests (xUnit)
installer/Acortube.iss       Windows installer script (Inno Setup)
build_installer.bat          Tests, builds, and makes the installer and portable zip in one go
.github/workflows/macos.yml  Builds the macOS DMGs (Apple Silicon / Intel)
.github/workflows/linux.yml  Builds the Linux tar.gz files (x64 / arm64)
```

yt-dlp is **called as a separate executable** rather than bundled as a library. YouTube changes often, and this way `yt-dlp -U` is enough to keep up without rebuilding the app.

### Building

You need the [.NET 10 SDK](https://dotnet.microsoft.com/download).

```
dotnet run --project src/Acortube       # run
dotnet test                              # tests
build_installer.bat                      # Windows: installer and portable zip in dist
```

The browser extension source is a separate repository ([Acortube-Extension](https://github.com/acortube/Acortube-Extension)). Put it in an `Acortube-Extension` folder next to this repository; the dev build and `build_installer.bat` use it from there.

## Adding a translation

UI text is wrapped in `T("Korean text")`, using the Korean source as the key (`src/Acortube.Core/I18n.cs`).

1. Copy `src/Acortube.Core/Locales/en.json` to a new file such as `ja.json` and translate the values (right-hand side). Keep placeholders like `{name}` as they are.
2. Add `("ja", "日本語")` to `Languages` in `I18n.cs`.
3. Run `dotnet test` to check for missing translations and placeholder errors.

Text without a translation falls back to the Korean source. During development you can force a language with the environment variable `TUBEGET_LANG=en`.

## License

Acortube's code is released under the [MIT License](LICENSE). You are free to use, modify and share it.

- Tools Acortube uses (yt-dlp, FFmpeg, .NET, Avalonia, etc.) keep their own licenses; see [NOTICE.md](NOTICE.md).
- Only download content you have the right to save. You are responsible for how you use Acortube.
