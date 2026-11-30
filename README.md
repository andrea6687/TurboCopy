# TurboCopy

Tool nativo macOS (Swift + SwiftUI) per la copia massiva ad alte prestazioni su **Wi-Fi**, **Time Capsule (AFP/SMB)** e **NAS**.

## Perché è più veloce del Finder
- **Nessuna scansione preliminare bloccante:** inizia a copiare immediatamente mentre esplora le cartelle.
- **Flussi paralleli configurabili (4–32 worker):** abbatte la latenza per-file su SMB/AFP e satura la banda Wi-Fi o Gigabit disponibile.
- **I/O POSIX diretto con buffer grandi (2–32 MiB):** evita l'overhead di `xattr`, FinderInfo e anteprime QuickLook.
- **Scrittura atomica e ripresa automatica:** scrive su file temporaneo e rinomina a trasferimento completato; al rilancio salta i file già copiati (stessa dimensione e data).
- **Pulizia automatica:** salta per default `.DS_Store`, `._*`, `.Spotlight-V100`, `.Trashes`, con opzione per escludere i pacchetti `.sparsebundle` di Time Machine.

## Compilazione ed esecuzione
Requisiti: macOS 14+ e Xcode / Swift 5.9+.

```bash
# Esegui i test
swift test

# Crea il bundle TurboCopy.app in ./build/TurboCopy.app
./scripts/build_app.sh
open build/TurboCopy.app
```

> **Nota sulle prestazioni:** TurboCopy satura la banda reale disponibile del tuo collegamento (Wi-Fi o Ethernet) eliminando i colli di bottiglia sequenziali del Finder, ma la velocità massima resta comunque limitata dal collegamento radio e dal disco di origine/destinazione.
