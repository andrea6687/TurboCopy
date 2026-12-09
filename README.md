# TurboCopy

> ⚠️ **Alpha software.** Experimental and in early development: it may contain bugs and cause data loss. Use it at your own risk and always back up first. Provided "as is", without warranty of any kind (see [LICENSE](LICENSE)).

🇮🇹 [Versione italiana](README.it.md)

**Copy large folders to a NAS, a Time Capsule or any network disk much faster than Finder.**

![TurboCopy window with source and destination, copy options and live speed](assets/hero.png)

Finder copies one file at a time and first counts everything, so copying thousands of files over Wi-Fi or to an old Time Capsule crawls. TurboCopy starts at once and copies many files in parallel with large buffers, so it fills the bandwidth your connection really has.

TurboCopy is not affiliated with Apple or UGREEN. Time Capsule is a trademark of Apple.

- **Starts immediately**: it copies while it is still exploring the folders, no blocking scan.
- **Parallel streams** (2–32) and **I/O buffer** (1–32 MB), with ready-made profiles: **Wi-Fi Massima Banda**, **Wi-Fi Bilanciato**, **Cavo Gigabit / NAS**.
- **Safe writes**: each file is written to a temporary `.turbocopy.tmp` file and renamed only when complete.
- **Checked content**: the bytes read from the source are hashed with SHA-256, and the destination is read back after the write. If the digests differ, the file is not published, counts as failed, and is retried. This is on by default and can be turned off. Resume still skips by size and modification time (±2 seconds), not by hash.
- **Resume**: run it again and files already copied (same size and date) are skipped.
- **Clean copies**: `.DS_Store`, `._*`, `.Spotlight-V100`, `.Trashes`, `.fseventsd` are skipped by default; Time Machine `.sparsebundle` packages can be excluded.
- **Dry run** to see what would be copied, **live speed chart**, and an **error log** you can export.
- Drag a folder onto source or destination, or pick a mounted disk with one click. The last source is remembered.

## Screenshots

| Main window |
|---|
| ![Main window: source and destination, options, parallel streams and buffer, speed and copied data](assets/main-window.png) |

The interface is in Italian.

## Requirements

- A Mac with **macOS 14** or later (tested on macOS 26, Apple Silicon).
- **Xcode** or the Command Line Tools (Swift 5.9 or later), to build it.
- Windows 10/11: see [Windows](#windows).

## Install

```bash
git clone https://github.com/andrea6687/TurboCopy.git
cd TurboCopy
./install.sh
```

The script builds the app and installs it as `~/Applications/TurboCopy.app` (signed locally, not notarized). If the app is running it stops and changes nothing: quit it first. `./scripts/build_app.sh` only builds `build/TurboCopy.app` without installing it.

## Using it

1. Choose the **Sorgente** (source) and the **Destinazione** (destination): drag a folder, press **Scegli…**, or click one of the disks listed below each field.
2. Pick a **Profilo** or set **Flussi paralleli** and **Buffer I/O** yourself.
3. Turn on **Simulazione (Dry Run)** the first time to see what would be copied, then press **Avvia Copia**.

- Stopping a copy is safe: pressing **Interrompi** deletes the in-progress `.turbocopy.tmp` file without touching the destination. Only if the app crashes or the network drops mid-transfer can a partial `.turbocopy.tmp` file remain, and the file is redone on the next run.
- With **Riprendi** on, files with the same size and date at the destination are skipped; the others are overwritten.
- **Esporta log errori** saves the list of files that could not be copied.

## How it works

`TurboCopyCore` walks the source on one thread and feeds a queue of files to a pool of workers. Each worker copies with plain POSIX `read`/`write` and one large buffer reused for every file on that worker, without extended attributes, Finder info or Quick Look previews. With content check left on, it then reads the destination back and compares SHA-256 digests before restoring the modification date and renaming the temporary file. Over SMB/AFP the per-file latency is what slows Finder down; many files in flight at once hide it.

The real limit is still the link and the disks: TurboCopy cannot go faster than your Wi-Fi, cable or the slowest disk.

## Limitations and safety

- Extended attributes, Finder tags, ACLs and symbolic links are **not** copied: it is meant for bulk data, not for system backups.
- Files at the destination with the same name and a different size or date are **overwritten**.
- The destination can't be inside the source.
- The app is signed locally, not notarized: it runs on the Mac that built it.

## Windows

The Windows app is C# / .NET 8 and WPF, in [`windows/`](windows/). It follows the Mac copy engine: it starts immediately, copies several files at once, writes each file to `.turbocopy.tmp` and renames it only when the file is complete, checks SHA-256 the same way (on by default), and it can resume. Symbolic links are not copied. The window is in Italian when Windows is set to Italian, and in English otherwise. Pressing **Stop** leaves `.turbocopy.tmp` in place and does not publish a destination file that looks complete; the file is redone on the next run.

### Requirements

- **Windows 10 version 1809** or later, or **Windows 11**, 64-bit (x64 or ARM64).
- A published build does not need a separate .NET install: the exe is self-contained.
- Building from source needs the **.NET 8 SDK**.

### Download

The exes are the artifacts of the GitHub Actions workflow **Windows**: `TurboCopy-win-x64` and `TurboCopy-win-arm64`. The build is not code-signed.

### SmartScreen

Windows SmartScreen, or the browser, can warn that the publisher is unknown because the exe is not signed. That is expected. If you trust this source, choose **More info** and then **Run anyway**.

### Build from source

From the repository root, on Windows:

```bash
dotnet build windows/TurboCopy.sln -c Release
dotnet test windows/TurboCopy.sln -c Release
dotnet publish windows/TurboCopy.App/TurboCopy.App.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true
```

The exe is `windows/TurboCopy.App/bin/Release/net8.0-windows10.0.17763.0/win-x64/publish/TurboCopy.exe`. For ARM64 use `-r win-arm64`. On Linux the same `dotnet test` runs the Core tests; publishing the Windows exe needs a Windows runtime identifier, as above.

### Limitations

- Same data limits as on Mac: no alternate data streams, ACLs or symbolic links. It is for bulk data, not a system backup.
- A file at the destination with the same name and a different size or date is overwritten.
- The destination cannot be inside the source.
- Paths longer than 260 characters are supported.
- Skipped by default: `.DS_Store`, `._*`, `.Spotlight-V100`, `.Trashes`, `.fseventsd`, `.TemporaryItems`, `.AppleDouble`, `.AppleDB`, `.VolumeIcon.icns`, plus `Thumbs.db`, `desktop.ini`, `$RECYCLE.BIN` and `System Volume Information`. `.sparsebundle` packages can be excluded.
- The exe is not signed, so SmartScreen warns.

## Privacy

TurboCopy collects nothing and sends nothing over the internet. It only reads and writes the folders you choose. See [PRIVACY.md](PRIVACY.md).

## For developers

```bash
swift build -c release
swift test
```

- `Sources/TurboCopyCore`: copy engine (`CopyEngine.swift`).
- `Sources/TurboCopyApp`: SwiftUI app. `scripts/build_app.sh` builds the bundle and its Info.plist.
- `Resources/AppIcon.icns` is the icon; `assets/make_hero.swift` builds `assets/hero.png`.
- The Windows app and its tests are in `windows/`. See [Windows](#windows).

## License

[MIT](LICENSE) © Andrea Sportello
