# TurboCopy

🇬🇧 [English version](README.md)

**Copia cartelle grandi su un NAS, una Time Capsule o qualsiasi disco di rete molto più in fretta del Finder.**

![Finestra di TurboCopy con sorgente e destinazione, opzioni di copia e velocità in tempo reale](assets/hero.png)

Il Finder copia un file alla volta e prima conta tutto, quindi copiare migliaia di file via Wi-Fi o su una vecchia Time Capsule è lentissimo. TurboCopy parte subito e copia molti file in parallelo con buffer grandi, così sfrutta tutta la banda che il collegamento ha davvero.

- **Parte subito**: copia mentre sta ancora esplorando le cartelle, senza scansione iniziale bloccante.
- **Flussi paralleli** (2–32) e **buffer I/O** (1–32 MB), con profili pronti: **Wi-Fi Massima Banda**, **Wi-Fi Bilanciato**, **Cavo Gigabit / NAS**.
- **Scrittura sicura**: ogni file viene scritto in un file temporaneo `.turbocopy.tmp` e rinominato solo quando è completo.
- **Ripresa**: rilanciandola, i file già copiati (stessa dimensione e data) vengono saltati.
- **Copie pulite**: `.DS_Store`, `._*`, `.Spotlight-V100`, `.Trashes`, `.fseventsd` saltati di default; i pacchetti `.sparsebundle` di Time Machine si possono escludere.
- **Simulazione** per vedere cosa verrebbe copiato, **grafico della velocità** in tempo reale e **log degli errori** esportabile.
- Trascina una cartella su sorgente o destinazione, oppure scegli un disco montato con un clic. L'ultima sorgente viene ricordata.

## Schermate

| Finestra principale |
|---|
| ![Finestra principale: sorgente e destinazione, opzioni, flussi paralleli e buffer, velocità e dati copiati](assets/main-window.png) |

## Requisiti

- Un Mac con **macOS 14** o successivo (provato su macOS 26, Apple Silicon).
- **Xcode** o i Command Line Tools (Swift 5.9 o successivo), per compilarla.

## Installazione

```bash
git clone https://github.com/andrea6687/TurboCopy.git
cd TurboCopy
./install.sh
```

Lo script compila l'app e la installa come `~/Applications/TurboCopy.app` (firmata in locale, non autenticata da Apple). Se l'app è aperta si ferma e non cambia nulla: chiudila prima. `./scripts/build_app.sh` crea solo `build/TurboCopy.app` senza installarla.

## Come si usa

1. Scegli **Sorgente** e **Destinazione**: trascina una cartella, premi **Scegli…** oppure clicca uno dei dischi elencati sotto ogni campo.
2. Scegli un **Profilo** o imposta tu **Flussi paralleli** e **Buffer I/O**.
3. La prima volta attiva **Simulazione (Dry Run)** per vedere cosa verrebbe copiato, poi premi **Avvia Copia**.

- Fermare una copia è sicuro: premendo **Interrompi** il file temporaneo `.turbocopy.tmp` in corso viene eliminato senza toccare la destinazione. Solo in caso di crash o caduta della rete può restare un `.turbocopy.tmp` incompleto, e il file viene rifatto al giro dopo.
- Con **Riprendi** attivo, i file con stessa dimensione e data nella destinazione vengono saltati; gli altri vengono sovrascritti.
- **Esporta log errori** salva l'elenco dei file che non è riuscita a copiare.

## Come funziona

`TurboCopyCore` esplora la sorgente su un thread e passa i file a un gruppo di copiatori in parallelo. Ognuno copia con `read`/`write` POSIX e un buffer grande, senza attributi estesi, info del Finder o anteprime di Quick Look, poi ripristina la data di modifica e rinomina il file temporaneo. Su SMB/AFP è la latenza per ogni file a rallentare il Finder; con molti file in volo insieme non si sente più.

Il limite resta il collegamento e i dischi: TurboCopy non va più veloce del Wi-Fi, del cavo o del disco più lento.

## Limiti e sicurezza

- Attributi estesi, tag del Finder, ACL e link simbolici **non** vengono copiati: serve per spostare dati, non per backup di sistema.
- I file nella destinazione con lo stesso nome ma dimensione o data diversa vengono **sovrascritti**.
- La destinazione non può stare dentro la sorgente.
- L'app è firmata in locale, non autenticata da Apple: funziona sul Mac che l'ha compilata.

## Privacy

TurboCopy non raccoglie nulla e non invia nulla su internet. Legge e scrive solo le cartelle che scegli tu. Vedi [PRIVACY.md](PRIVACY.md).

## Per chi sviluppa

```bash
swift build -c release
swift test
```

- `Sources/TurboCopyCore`: motore di copia (`CopyEngine.swift`).
- `Sources/TurboCopyApp`: app SwiftUI. `scripts/build_app.sh` crea il bundle e il suo `Info.plist`.
- `Resources/AppIcon.icns` è l'icona; `assets/make_hero.swift` genera `assets/hero.png`.

## Licenza

[MIT](LICENSE) © Andrea Sportello
