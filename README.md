# TurboCopy

> ⚠️ **Alpha software.** Experimental and in early development: it may contain bugs and cause data loss. Use it at your own risk and always back up first. Provided "as is", without warranty of any kind (see [LICENSE](LICENSE)).

🇮🇹 [Versione italiana](README.it.md)

**A Mac app for fast, verified copies of large folders to a NAS (SMB or AFP).**

![TurboCopy window with source and destination, copy options and live speed](assets/hero.png)

On a Mac mini over Wi-Fi to an AFP NAS, with verification turned off, TurboCopy was about 1.5–2.5× faster than Finder, `cp` and `ditto` on large files, and about 3.5× faster than `cp` on one run with many small files. SHA-256 verification is on by default: it re-reads the destination and adds time on large files. Turn it off in the window when you want that faster path.

TurboCopy is not affiliated with Apple or UGREEN.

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

`TurboCopyCore` walks the source on one thread and feeds a queue of files to a pool of workers. Each worker copies with plain POSIX `read`/`write` and one large buffer reused for every file on that worker, without extended attributes, Finder info or Quick Look previews. With content check left on, it then reads the destination back and compares SHA-256 digests before restoring the modification date and renaming the temporary file.

On SMB and AFP, a copy that moves one file at a time spends a lot of time waiting between files. Copying several at once shortens that wait. It does not fill the link on its own: in the measurements above, with verification off, large files were about 1.5–2.5× faster than Finder, `cp` and `ditto`, and one run of many small files was about 3.5× faster than `cp`. Verification re-reads the destination, so large files take longer when it stays on. TurboCopy cannot go faster than the Wi-Fi, the cable or the slowest disk.

## Limitations and safety

- Extended attributes, Finder tags, ACLs and symbolic links are **not** copied: it is meant for bulk data, not for system backups.
- Files at the destination with the same name and a different size or date are **overwritten**.
- The destination can't be inside the source.
- The app is signed locally, not notarized: it runs on the Mac that built it.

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

## License

[MIT](LICENSE) © Andrea Sportello
