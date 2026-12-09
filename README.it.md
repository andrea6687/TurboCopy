# TurboCopy

> ⚠️ **Versione alpha.** Software sperimentale, in fase iniziale di sviluppo: può contenere errori e causare perdita di dati. Lo usi a tuo rischio: fai sempre un backup prima. È fornito «così com'è», senza garanzie di alcun tipo (vedi [LICENSE](LICENSE)).

🇬🇧 [English version](README.md)

**Copia cartelle grandi su un NAS, una Time Capsule o qualsiasi disco di rete molto più in fretta del Finder.**

![Finestra di TurboCopy con sorgente e destinazione, opzioni di copia e velocità in tempo reale](assets/hero.png)

Il Finder copia un file alla volta e prima conta tutto, quindi copiare migliaia di file via Wi-Fi o su una vecchia Time Capsule è lentissimo. TurboCopy parte subito e copia molti file in parallelo con buffer grandi, così sfrutta tutta la banda che il collegamento ha davvero.

TurboCopy non è affiliato ad Apple né a UGREEN. Time Capsule è un marchio di Apple.

- **Parte subito**: copia mentre sta ancora esplorando le cartelle, senza scansione iniziale bloccante.
- **Flussi paralleli** (2–32) e **buffer I/O** (1–32 MB), con profili pronti: **Wi-Fi Massima Banda**, **Wi-Fi Bilanciato**, **Cavo Gigabit / NAS**.
- **Scrittura sicura**: ogni file viene scritto in un file temporaneo `.turbocopy.tmp` e rinominato solo quando è completo.
- **Controllo del contenuto**: i byte letti dalla sorgente vengono hashati con SHA-256 e la destinazione viene riletta dopo la scrittura. Se i digest non coincidono, il file non viene pubblicato, conta come fallito e viene ritentato. È attivo di default e si può spegnere. La ripresa salta ancora per dimensione e data di modifica (±2 secondi), non per hash.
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
- Windows 10/11: vedi [Windows](#windows).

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

`TurboCopyCore` esplora la sorgente su un thread e passa i file a un gruppo di copiatori in parallelo. Ognuno copia con `read`/`write` POSIX e un buffer grande riusato per tutti i file di quel flusso, senza attributi estesi, info del Finder o anteprime di Quick Look. Con il controllo del contenuto attivo, rilegge la destinazione e confronta i digest SHA-256 prima di ripristinare la data di modifica e rinominare il file temporaneo. Su SMB/AFP è la latenza per ogni file a rallentare il Finder; con molti file in volo insieme non si sente più.

Il limite resta il collegamento e i dischi: TurboCopy non va più veloce del Wi-Fi, del cavo o del disco più lento.

## Limiti e sicurezza

- Attributi estesi, tag del Finder, ACL e link simbolici **non** vengono copiati: serve per spostare dati, non per backup di sistema.
- I file nella destinazione con lo stesso nome ma dimensione o data diversa vengono **sovrascritti**.
- La destinazione non può stare dentro la sorgente.
- L'app è firmata in locale, non autenticata da Apple: funziona sul Mac che l'ha compilata.

## Windows

La versione Windows è un'app C# / .NET 8 con WPF, nella cartella [`windows/`](windows/). Copia come sul Mac: parte subito, copia più file in parallelo, scrive ogni file su `.turbocopy.tmp` e lo rinomina solo a trasferimento completo, controlla lo SHA-256 allo stesso modo (attivo di default), e può riprendere. I link simbolici non vengono copiati. La finestra è in italiano se Windows è in italiano, altrimenti in inglese. Premendo **Interrompi** resta il file `.turbocopy.tmp` e non viene pubblicato un file di destinazione che sembra completo; il file viene rifatto al giro dopo.

### Requisiti

- **Windows 10** versione 1809 o successiva, oppure **Windows 11**, a 64 bit (x64 o ARM64).
- Per eseguire una build pubblicata non serve il runtime .NET: l'exe è autonomo.
- Per compilarla serve il **.NET 8 SDK**.

### Download

Gli exe sono gli artifact del workflow GitHub Actions **Windows**: `TurboCopy-win-x64` e `TurboCopy-win-arm64`. La build non è firmata.

### SmartScreen

Windows SmartScreen, o il browser, può avvisare che l'editore è sconosciuto perché l'exe non è firmato. È previsto. Se ti fidi di questa fonte, scegli **Ulteriori informazioni** e poi **Esegui comunque**.

### Compilare dai sorgenti

Dalla radice del repository, su Windows:

```bash
dotnet build windows/TurboCopy.sln -c Release
dotnet test windows/TurboCopy.sln -c Release
dotnet publish windows/TurboCopy.App/TurboCopy.App.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true
```

L'exe è `windows/TurboCopy.App/bin/Release/net8.0-windows10.0.17763.0/win-x64/publish/TurboCopy.exe`. Per ARM64 usa `-r win-arm64`. Su Linux lo stesso `dotnet test` esegue i test del Core; per ottenere l'exe Windows serve un runtime identifier Windows, come sopra.

### Limiti

- Come sul Mac: niente flussi di dati alternativi, ACL o link simbolici. Serve a spostare dati, non a fare un backup di sistema.
- Un file in destinazione con lo stesso nome ma dimensione o data diversa viene sovrascritto.
- La destinazione non può stare dentro la sorgente.
- I percorsi più lunghi di 260 caratteri sono supportati.
- Di default vengono saltati `.DS_Store`, `._*`, `.Spotlight-V100`, `.Trashes`, `.fseventsd`, `.TemporaryItems`, `.AppleDouble`, `.AppleDB`, `.VolumeIcon.icns`, e anche `Thumbs.db`, `desktop.ini`, `$RECYCLE.BIN` e `System Volume Information`. I pacchetti `.sparsebundle` si possono escludere.
- L'exe non è firmato: SmartScreen avvisa.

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
- L'app Windows e i suoi test sono in `windows/`. Vedi [Windows](#windows).

## Licenza

[MIT](LICENSE) © Andrea Sportello
