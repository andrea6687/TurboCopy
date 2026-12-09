using System.Globalization;

namespace TurboCopy.App;

public readonly record struct GuideItem(string Title, string Body);

public readonly record struct GuideSection(string Title, IReadOnlyList<GuideItem> Items);

public static class Strings
{
    public static bool IsItalian =>
        CultureInfo.CurrentUICulture.TwoLetterISOLanguageName.Equals("it", StringComparison.OrdinalIgnoreCase);

    public static string AppSubtitle => IsItalian
        ? "Copia parallela ad alta banda per Wi-Fi, Time Capsule e NAS"
        : "High-bandwidth parallel copy for Wi-Fi, Time Capsule and NAS";

    public static string GuideButton => IsItalian ? "Guida e Avvisi" : "Guide";
    public static string ProfileLabel => IsItalian ? "Profilo" : "Profile";
    public static string SourceTitle => IsItalian ? "Sorgente (es. Time Capsule)" : "Source (e.g. Time Capsule)";
    public static string DestinationTitle => IsItalian ? "Destinazione (es. NAS UGREEN)" : "Destination (e.g. a NAS)";
    public static string Browse => IsItalian ? "Scegli…" : "Browse…";
    public static string DropHint => IsItalian
        ? "Trascina qui una cartella oppure clicca Scegli…"
        : "Drop a folder here, or click Browse…";
    public static string RefreshVolumes => IsItalian ? "Aggiorna volumi" : "Refresh drives";
    public static string Start => IsItalian ? "Avvia Copia" : "Start copy";
    public static string Stop => IsItalian ? "Interrompi" : "Stop";
    public static string WarningTitle => IsItalian ? "Attenzione" : "Warning";
    public static string Close => IsItalian ? "Chiudi" : "Close";
    public static string SelectSource => IsItalian ? "Seleziona Sorgente" : "Select source";
    public static string SelectDestination => IsItalian ? "Seleziona Destinazione" : "Select destination";
    public static string NeedFolders => IsItalian
        ? "Seleziona sia la cartella sorgente che quella di destinazione."
        : "Select both a source folder and a destination folder.";

    public static string Resume => IsItalian ? "Riprendi (salta file identici)" : "Resume (skip identical files)";
    public static string ResumeTip => IsItalian
        ? "Salta i file già presenti in destinazione con stessa dimensione e data (±2s)."
        : "Skips files already at the destination with the same size and modification time (±2s).";
    public static string ExcludeBundle => IsItalian ? "Escludi .sparsebundle (Time Machine)" : "Exclude .sparsebundle (Time Machine)";
    public static string ExcludeBundleTip => IsItalian
        ? "Salta i pacchetti di backup Time Machine (.sparsebundle)."
        : "Skips Time Machine backup packages (.sparsebundle).";
    public static string IncludeJunk => IsItalian ? "Includi file nascosti e di sistema" : "Include hidden and system files";
    public static string IncludeJunkTip => IsItalian
        ? "Di default vengono esclusi .DS_Store, ._*, .Spotlight-V100, .Trashes, .fseventsd, Thumbs.db, desktop.ini, $RECYCLE.BIN e System Volume Information."
        : "By default .DS_Store, ._*, .Spotlight-V100, .Trashes, .fseventsd, Thumbs.db, desktop.ini, $RECYCLE.BIN and System Volume Information are skipped.";
    public static string DryRun => IsItalian ? "Simulazione (Dry Run)" : "Simulation (dry run)";
    public static string DryRunTip => IsItalian
        ? "Conta i file che verrebbero copiati o saltati senza scrivere nulla."
        : "Counts what would be copied or skipped without writing anything.";
    public static string Verify => IsItalian ? "Verifica contenuto (SHA-256)" : "Verify content (SHA-256)";
    public static string VerifyTip => IsItalian
        ? "Dopo la scrittura rilegge il file e confronta lo SHA-256 con la sorgente. Se non coincide, il file fallisce e viene ritentato."
        : "After writing, reads the file back and compares its SHA-256 with the source. A mismatch fails the file and retries it.";

    public static string Disclaimer => IsItalian
        ? "TurboCopy satura la banda copiando più file in parallelo, senza metadati (attributi estesi, ACL, link simbolici), e scrivendo prima su un file temporaneo (.turbocopy.tmp). Dopo la scrittura confronta lo SHA-256 di sorgente e destinazione. La velocità massima resta vincolata alla rete e ai dischi."
        : "TurboCopy fills the link by copying many files at once, without metadata (extended attributes, ACLs, symbolic links), writing each file to .turbocopy.tmp first. After the write it compares the source and destination SHA-256. The top speed is still the network and the disks.";

    public static string CurrentSpeedTitle => IsItalian ? "Velocità attuale" : "Current speed";
    public static string AverageSpeedTitle => IsItalian ? "Velocità media" : "Average speed";
    public static string DataCopiedTitle => IsItalian ? "Dati copiati" : "Data copied";
    public static string FilesTitle => IsItalian ? "File" : "Files";
    public static string ActiveTitle => IsItalian ? "Trasferimenti attivi" : "Active transfers";
    public static string ChartPlaceholder => IsItalian
        ? "Grafico throughput in tempo reale (MB/s)"
        : "Live throughput chart (MB/s)";

    public static string ParallelStreamsValue => IsItalian ? "Flussi paralleli: {0}" : "Parallel streams: {0}";
    public static string BufferValue => IsItalian ? "Buffer I/O: {0} MB" : "I/O buffer: {0} MB";
    public static string ParallelTip => IsItalian
        ? "Numero di file copiati contemporaneamente (2–32)."
        : "How many files are copied at the same time (2–32).";
    public static string BufferTip => IsItalian
        ? "Dimensione del blocco di lettura e scrittura per ciascun flusso (1–32 MB)."
        : "Read and write block size for each stream (1–32 MB).";
    public static string SkippedValue => IsItalian ? "Saltati: {0}" : "Skipped: {0}";
    public static string FilesValue => IsItalian ? "{0} copiati" : "{0} copied";
    public static string FilesDetail => IsItalian ? "Saltati: {0} · Errori: {1}" : "Skipped: {0} · Errors: {1}";
    public static string ExportErrors => IsItalian ? "Esporta log errori ({0})" : "Export error log ({0})";
    public static string LogFilter => IsItalian
        ? "Log (*.log)|*.log|Tutti i file (*.*)|*.*"
        : "Log (*.log)|*.log|All files (*.*)|*.*";

    public static string StatusCopying => IsItalian ? "In copia…" : "Copying…";
    public static string StatusReady => IsItalian ? "Pronto" : "Ready";
    public static string StatusStopped => IsItalian ? "Interrotto" : "Stopped";
    public static string StatusErrors => IsItalian ? "Completato con errori" : "Completed with errors";
    public static string StatusDone => IsItalian ? "Completato" : "Completed";

    public static string PresetWifiMax => IsItalian ? "Wi-Fi Massima Banda" : "Wi-Fi Max Bandwidth";
    public static string PresetWifiBalanced => IsItalian ? "Wi-Fi Bilanciato" : "Wi-Fi Balanced";
    public static string PresetGigabit => IsItalian ? "Cavo Gigabit / NAS" : "Gigabit Cable / NAS";
    public static string PresetCustom => IsItalian ? "Personalizzato" : "Custom";
    public static string GuideTitle => IsItalian
        ? "Guida alle funzioni, parametri e avvisi"
        : "Guide to features, settings and limits";

    public static IReadOnlyList<GuideSection> GuideSections { get; } = IsItalian ? ItalianGuide() : EnglishGuide();

    private static IReadOnlyList<GuideSection> ItalianGuide() =>
    [
        new("Profili e parametri di rete",
        [
            new("Flussi paralleli (2–32)", "Numero di file trasferiti in contemporanea. Con 12–16 flussi si riduce la latenza per file su Wi-Fi e SMB, soprattutto con tanti file piccoli."),
            new("Buffer I/O (1–32 MB)", "Blocco di memoria usato per leggere e scrivere ciascun flusso. 8 MB è il compromesso per il Wi-Fi; 16 MB su Ethernet Gigabit."),
            new("Profili preimpostati", "Wi-Fi Massima Banda (16 flussi / 8 MB), Wi-Fi Bilanciato (12 / 8 MB), Cavo Gigabit / NAS (8 / 16 MB).")
        ]),
        new("Opzioni di copia",
        [
            new("Riprendi (salta file identici)", "Controlla dimensione e data di modifica (±2s) in destinazione: se il file è già uguale, lo salta."),
            new("Escludi .sparsebundle", "Salta i backup Time Machine (.sparsebundle), fatti di moltissimi file piccoli."),
            new("Includi file nascosti e di sistema", "Se disattivo, ignora .DS_Store, ._*, .Spotlight-V100, .Trashes, .fseventsd, Thumbs.db, desktop.ini, $RECYCLE.BIN e System Volume Information."),
            new("Simulazione (Dry Run)", "Esplora la sorgente e mostra quanti file verrebbero copiati o saltati, senza scrivere."),
            new("Verifica contenuto (SHA-256)", "Dopo la scrittura rilegge la destinazione e confronta lo SHA-256 con i byte letti dalla sorgente. Se non coincidono, il file non viene pubblicato, conta come fallito e viene ritentato. È attiva di default. La ripresa continua a saltare per dimensione e data, non per hash.")
        ]),
        new("Avvisi e limiti",
        [
            new("Limiti fisici", "TurboCopy toglie l'attesa di una scansione iniziale e copia in parallelo, ma non supera la velocità della rete o dei dischi."),
            new("Metadati e collegamenti", "Copia i dati e la data di modifica. Non copia attributi estesi, ACL o link simbolici."),
            new("Scrittura sicura", "Ogni file viene scritto come .turbocopy.tmp e rinominato solo a trasferimento completato. Interrompere lascia il temporaneo, non un file di destinazione incompleto."),
            new("Percorsi lunghi", "Sono supportati i percorsi oltre i 260 caratteri.")
        ])
    ];

    private static IReadOnlyList<GuideSection> EnglishGuide() =>
    [
        new("Network profiles and settings",
        [
            new("Parallel streams (2–32)", "How many files move at once. 12–16 streams hide per-file latency on Wi-Fi and SMB, especially with many small files."),
            new("I/O buffer (1–32 MB)", "Memory block used to read and write each stream. 8 MB suits Wi-Fi; 16 MB suits Gigabit Ethernet."),
            new("Presets", "Wi-Fi Max Bandwidth (16 streams / 8 MB), Wi-Fi Balanced (12 / 8 MB), Gigabit Cable / NAS (8 / 16 MB).")
        ]),
        new("Copy options",
        [
            new("Resume (skip identical files)", "Compares size and modification time (±2s) at the destination and skips files that already match."),
            new("Exclude .sparsebundle", "Skips Time Machine backups (.sparsebundle), which are made of a very large number of small files."),
            new("Include hidden and system files", "When off, skips .DS_Store, ._*, .Spotlight-V100, .Trashes, .fseventsd, Thumbs.db, desktop.ini, $RECYCLE.BIN and System Volume Information."),
            new("Simulation (dry run)", "Walks the source and counts what would be copied or skipped, without writing."),
            new("Verify content (SHA-256)", "After the write, reads the destination back and compares its SHA-256 with the bytes read from the source. A mismatch is not published: the file counts as failed and is retried. On by default. Resume still skips by size and modification time, not by hash.")
        ]),
        new("Limits",
        [
            new("Physical limits", "TurboCopy avoids a blocking scan and copies in parallel, but it cannot go faster than the network or the disks."),
            new("Metadata and links", "It copies file bytes and the modification time. It does not copy extended attributes, ACLs or symbolic links."),
            new("Safe writes", "Each file is written as .turbocopy.tmp and renamed only when complete. Stopping leaves the temporary file, not a destination file that looks finished."),
            new("Long paths", "Paths longer than 260 characters are supported.")
        ])
    ];
}
