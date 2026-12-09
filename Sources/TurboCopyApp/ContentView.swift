import SwiftUI
import AppKit
import UniformTypeIdentifiers
import TurboCopyCore

enum CopyPreset: String, CaseIterable, Identifiable {
    case wifiMax = "Wi-Fi Massima Banda"
    case wifiBalanced = "Wi-Fi Bilanciato"
    case gigabit = "Cavo Gigabit / NAS"
    case custom = "Personalizzato"

    var id: String { rawValue }

    var workers: Int? {
        switch self {
        case .wifiMax: return 16
        case .wifiBalanced: return 12
        case .gigabit: return 8
        case .custom: return nil
        }
    }

    var bufferMB: Int? {
        switch self {
        case .wifiMax: return 8
        case .wifiBalanced: return 8
        case .gigabit: return 16
        case .custom: return nil
        }
    }
}

@MainActor
final class TurboCopyViewModel: ObservableObject {
    @Published var sourcePath: String = ""
    @Published var destinationPath: String = ""
    @Published var preset: CopyPreset = .wifiMax
    @Published var workers: Double = 16
    @Published var bufferMB: Double = 8
    @Published var resume: Bool = true
    @Published var includeJunk: Bool = false
    @Published var excludeSparsebundle: Bool = true
    @Published var dryRun: Bool = false
    @Published var verify: Bool = true

    @Published var isRunning: Bool = false
    @Published var snapshot: CopyProgressSnapshot?
    @Published var speedHistoryMBps: [Double] = []
    @Published var mountedVolumes: [URL] = []
    @Published var alertMessage: String?

    private var engine = CopyEngine()

    init() {
        refreshVolumes()
        // Riprende l'ultima sorgente usata, se il suo disco è ancora collegato.
        if let ultima = UserDefaults.standard.string(forKey: "ultimaSorgente"),
           FileManager.default.fileExists(atPath: ultima) {
            sourcePath = ultima
        }
    }

    func refreshVolumes() {
        let keys: [URLResourceKey] = [.volumeNameKey, .volumeIsInternalKey]
        let urls = FileManager.default.mountedVolumeURLs(
            includingResourceValuesForKeys: keys,
            options: [.skipHiddenVolumes]
        ) ?? []
        mountedVolumes = urls.filter { $0.path != "/" }
    }

    func applyPreset(_ newPreset: CopyPreset) {
        preset = newPreset
        if let w = newPreset.workers { workers = Double(w) }
        if let b = newPreset.bufferMB { bufferMB = Double(b) }
    }

    func pickFolder(isSource: Bool) {
        let panel = NSOpenPanel()
        panel.canChooseFiles = false
        panel.canChooseDirectories = true
        panel.allowsMultipleSelection = false
        panel.canCreateDirectories = !isSource
        panel.prompt = isSource ? "Seleziona Sorgente" : "Seleziona Destinazione"
        if panel.runModal() == .OK, let url = panel.url {
            if isSource {
                sourcePath = url.path
            } else {
                destinationPath = url.path
            }
        }
    }

    func startCopy() {
        guard !isRunning else { return }
        guard !sourcePath.isEmpty, !destinationPath.isEmpty else {
            alertMessage = "Seleziona sia la cartella sorgente che quella di destinazione."
            return
        }
        UserDefaults.standard.set(sourcePath, forKey: "ultimaSorgente")

        let config = CopyConfiguration(
            sourcePath: sourcePath,
            destinationPath: destinationPath,
            workers: Int(workers),
            bufferMB: Int(bufferMB),
            retries: 3,
            resume: resume,
            includeJunk: includeJunk,
            excludeSparsebundle: excludeSparsebundle,
            dryRun: dryRun,
            verify: verify
        )

        isRunning = true
        speedHistoryMBps = []
        snapshot = nil
        let currentEngine = CopyEngine()
        self.engine = currentEngine

        DispatchQueue.global(qos: .userInitiated).async { [weak self] in
            do {
                let finalSnap = try currentEngine.run(config: config) { snap in
                    Task { @MainActor in
                        guard let self else { return }
                        self.snapshot = snap
                        let mbps = snap.currentBytesPerSecond / 1_048_576.0
                        if !snap.isFinished {
                            self.speedHistoryMBps.append(mbps)
                            if self.speedHistoryMBps.count > 60 {
                                self.speedHistoryMBps.removeFirst()
                            }
                        }
                    }
                }
                Task { @MainActor in
                    self?.snapshot = finalSnap
                    self?.isRunning = false
                }
            } catch {
                Task { @MainActor in
                    self?.isRunning = false
                    self?.alertMessage = error.localizedDescription
                }
            }
        }
    }

    func stopCopy() {
        engine.cancel()
    }

    func exportErrorLog() {
        guard let errors = snapshot?.recentErrors, !errors.isEmpty else { return }
        let panel = NSSavePanel()
        panel.nameFieldStringValue = "turbocopy_errors.log"
        if panel.runModal() == .OK, let url = panel.url {
            let text = errors.map { "\($0.path)\t\($0.message)" }.joined(separator: "\n")
            try? text.write(to: url, atomically: true, encoding: .utf8)
        }
    }
}

struct ContentView: View {
    @StateObject private var vm = TurboCopyViewModel()
    @State private var showingGuide = false

    var body: some View {
        VStack(spacing: 14) {
            headerBar

            HStack(spacing: 14) {
                PathDropCard(
                    title: "Sorgente (es. cartella)",
                    systemImage: "externaldrive.connected.to.line.below",
                    path: $vm.sourcePath,
                    volumes: vm.mountedVolumes,
                    disabled: vm.isRunning,
                    onBrowse: { vm.pickFolder(isSource: true) }
                )

                PathDropCard(
                    title: "Destinazione (es. NAS UGREEN)",
                    systemImage: "server.rack",
                    path: $vm.destinationPath,
                    volumes: vm.mountedVolumes,
                    disabled: vm.isRunning,
                    onBrowse: { vm.pickFolder(isSource: false) }
                )
            }

            optionsPanel
            disclaimerBanner
            telemetryPanel
            footerControls
        }
        .padding(20)
        .background(Color(nsColor: .windowBackgroundColor))
        .sheet(isPresented: $showingGuide) {
            GuideSheetView()
        }
        .alert("Attenzione", isPresented: Binding(
            get: { vm.alertMessage != nil },
            set: { if !$0 { vm.alertMessage = nil } }
        )) {
            Button("OK", role: .cancel) {}
        } message: {
            Text(vm.alertMessage ?? "")
        }
    }

    private var headerBar: some View {
        HStack {
            HStack(spacing: 10) {
                if let appIcon = NSApp.applicationIconImage {
                    Image(nsImage: appIcon)
                        .resizable()
                        .frame(width: 36, height: 36)
                        .clipShape(RoundedRectangle(cornerRadius: 8))
                } else {
                    Image(systemName: "bolt.horizontal.circle.fill")
                        .font(.system(size: 28))
                        .foregroundStyle(.blue.gradient)
                }
                VStack(alignment: .leading, spacing: 2) {
                    Text("TurboCopy")
                        .font(.title2.bold())
                    Text("Copie veloci e verificate di cartelle grandi verso un NAS")
                        .font(.caption)
                        .foregroundStyle(.secondary)
                }
            }

            Spacer()

            Button {
                showingGuide = true
            } label: {
                Label("Guida e Avvisi", systemImage: "info.circle")
            }
            .buttonStyle(.bordered)
            .help("Spiegazione di tutte le funzioni, dei parametri e dei limiti")

            Picker("Profilo", selection: Binding(
                get: { vm.preset },
                set: { vm.applyPreset($0) }
            )) {
                ForEach(CopyPreset.allCases) { p in
                    Text(p.rawValue).tag(p)
                }
            }
            .frame(width: 210)
            .disabled(vm.isRunning)
            .help("Imposta automaticamente il numero di flussi paralleli e il buffer I/O per il tipo di rete")

            statusBadge
        }
    }

    @ViewBuilder
    private var statusBadge: some View {
        let (label, color): (String, Color) = {
            if vm.isRunning { return ("In copia…", .blue) }
            guard let snap = vm.snapshot else { return ("Pronto", .secondary) }
            if snap.wasCancelled { return ("Interrotto", .orange) }
            if snap.filesFailed > 0 { return ("Completato con errori", .orange) }
            return ("Completato", .green)
        }()

        Text(label)
            .font(.caption.weight(.semibold))
            .padding(.horizontal, 10)
            .padding(.vertical, 5)
            .background(color.opacity(0.15), in: Capsule())
            .foregroundStyle(color)
    }

    private var optionsPanel: some View {
        VStack(spacing: 10) {
            VStack(alignment: .leading, spacing: 8) {
                HStack(spacing: 20) {
                    Toggle("Riprendi (salta file identici)", isOn: $vm.resume)
                        .help("Salta i file già presenti in destinazione con stessa dimensione e data (±2s). Ideale per riprendere una copia interrotta.")
                    Toggle("Escludi .sparsebundle (Time Machine)", isOn: $vm.excludeSparsebundle)
                        .help("Salta i pacchetti di backup Time Machine (.sparsebundle), che contengono decine di migliaia di piccoli file e rallentano molto il Wi-Fi.")
                    Toggle("Includi file nascosti macOS", isOn: $vm.includeJunk)
                        .help("Di default vengono esclusi .DS_Store, ._*, .Spotlight-V100 e .Trashes per velocizzare la copia. Attiva solo se ti servono.")
                    Spacer()
                }
                HStack(spacing: 20) {
                    Toggle("Simulazione (Dry Run)", isOn: $vm.dryRun)
                        .help("Scansiona e conteggia i file che verrebbero copiati o saltati senza scrivere nulla su disco.")
                    Toggle("Verifica contenuto (SHA-256)", isOn: $vm.verify)
                        .help("Dopo la scrittura rilegge il file e confronta lo SHA-256 con la sorgente. Se non coincide, il file fallisce e viene ritentato.")
                    Spacer()
                }
            }
            .toggleStyle(.checkbox)
            .font(.callout)
            .disabled(vm.isRunning)

            HStack(spacing: 24) {
                HStack {
                    Text("Flussi paralleli: \(Int(vm.workers))")
                        .font(.callout.monospacedDigit())
                        .frame(width: 140, alignment: .leading)
                    Slider(value: $vm.workers, in: 2...32, step: 1) { _ in
                        vm.preset = .custom
                    }
                        .help("Numero di file copiati contemporaneamente. Con tanti file piccoli, più flussi riducono l'attesa tra un file e l'altro. Sui file grandi ne bastano meno.")
                }
                HStack {
                    Text("Buffer I/O: \(Int(vm.bufferMB)) MB")
                        .font(.callout.monospacedDigit())
                        .frame(width: 120, alignment: .leading)
                    Slider(value: $vm.bufferMB, in: 1...32, step: 1) { _ in
                        vm.preset = .custom
                    }
                    .help("Dimensione del blocco di lettura/scrittura in RAM per ciascun flusso. 8 MB è un punto di partenza in Wi-Fi; 16 MB su Gigabit.")
                }
            }
            .disabled(vm.isRunning)
        }
        .padding(14)
        .background(.quaternary.opacity(0.45), in: RoundedRectangle(cornerRadius: 12))
    }

    private var disclaimerBanner: some View {
        HStack(alignment: .top, spacing: 8) {
            Image(systemName: "exclamationmark.triangle.fill")
                .foregroundStyle(.orange)
                .font(.caption)
                .padding(.top, 2)
            Text("Nota: TurboCopy copia più file in parallelo, senza metadati macOS (xattr/FinderInfo), e scrive su un file temporaneo (.turbocopy.tmp). La verifica SHA-256, attiva di default, rilegge la destinazione e sui file grandi costa tempo. La velocità resta vincolata al Wi-Fi e ai dischi.")
                .font(.caption)
                .foregroundStyle(.secondary)
            Spacer(minLength: 0)
        }
        .padding(.horizontal, 12)
        .padding(.vertical, 8)
        .background(Color.orange.opacity(0.08), in: RoundedRectangle(cornerRadius: 8))
    }

    private var telemetryPanel: some View {
        let snap = vm.snapshot
        let instMBs = (snap?.currentBytesPerSecond ?? 0) / 1_048_576.0
        let avgMBs = (snap?.averageBytesPerSecond ?? 0) / 1_048_576.0
        let instMbps = ((snap?.currentBytesPerSecond ?? 0) * 8) / 1_000_000.0

        return VStack(spacing: 12) {
            HStack(spacing: 12) {
                MetricCard(
                    title: "Velocità attuale",
                    value: String(format: "%.1f MB/s", instMBs),
                    subtitle: String(format: "%.0f Mbps", instMbps),
                    accent: .blue
                )
                MetricCard(
                    title: "Velocità media",
                    value: String(format: "%.1f MB/s", avgMBs),
                    subtitle: formatDuration(snap?.elapsedSeconds ?? 0),
                    accent: .teal
                )
                MetricCard(
                    title: "Dati copiati",
                    value: formatBytes(snap?.bytesCopied ?? 0),
                    subtitle: "Saltati: \(formatBytes(snap?.bytesSkipped ?? 0))",
                    accent: .indigo
                )
                MetricCard(
                    title: "File",
                    value: "\(snap?.filesCopied ?? 0) copiati",
                    subtitle: "Saltati: \(snap?.filesSkipped ?? 0) · Errori: \(snap?.filesFailed ?? 0)",
                    accent: (snap?.filesFailed ?? 0) > 0 ? .orange : .green
                )
            }

            SpeedSparkline(samples: vm.speedHistoryMBps)
                .frame(height: 92)

            if let active = snap?.activeFiles, !active.isEmpty {
                VStack(alignment: .leading, spacing: 4) {
                    Text("Trasferimenti attivi")
                        .font(.caption.weight(.semibold))
                        .foregroundStyle(.secondary)
                    ForEach(active.prefix(4), id: \.self) { file in
                        Text("• \(file)")
                            .font(.caption.monospaced())
                            .lineLimit(1)
                            .truncationMode(.middle)
                            .foregroundStyle(.secondary)
                    }
                }
                .frame(maxWidth: .infinity, alignment: .leading)
                .padding(.horizontal, 4)
            }
        }
        .padding(14)
        .background(.quaternary.opacity(0.35), in: RoundedRectangle(cornerRadius: 12))
    }

    private var footerControls: some View {
        HStack {
            Button {
                vm.refreshVolumes()
            } label: {
                Label("Aggiorna volumi", systemImage: "arrow.clockwise")
            }
            .disabled(vm.isRunning)

            if let errors = vm.snapshot?.recentErrors, !errors.isEmpty {
                Button("Esporta log errori (\(errors.count))") {
                    vm.exportErrorLog()
                }
            }

            Spacer()

            if vm.isRunning {
                ProgressView()
                    .scaleEffect(0.7)
                    .padding(.trailing, 6)
                Button(role: .destructive) {
                    vm.stopCopy()
                } label: {
                    Label("Interrompi", systemImage: "stop.fill")
                        .frame(minWidth: 120)
                }
                .buttonStyle(.borderedProminent)
                .tint(.red)
            } else {
                Button {
                    vm.startCopy()
                } label: {
                    Label("Avvia Copia", systemImage: "play.fill")
                        .frame(minWidth: 140)
                }
                .buttonStyle(.borderedProminent)
                .controlSize(.large)
                .disabled(vm.sourcePath.isEmpty || vm.destinationPath.isEmpty)
            }
        }
    }

    private func formatBytes(_ bytes: Int64) -> String {
        let f = ByteCountFormatter()
        f.countStyle = .binary
        return f.string(fromByteCount: bytes)
    }

    private func formatDuration(_ sec: TimeInterval) -> String {
        let s = max(0, Int(sec))
        let h = s / 3600
        let m = (s % 3600) / 60
        let r = s % 60
        return h > 0 ? String(format: "%dh %02dm %02ds", h, m, r) : String(format: "%dm %02ds", m, r)
    }
}

private struct PathDropCard: View {
    let title: String
    let systemImage: String
    @Binding var path: String
    let volumes: [URL]
    let disabled: Bool
    let onBrowse: () -> Void

    @State private var isTargeted = false

    var body: some View {
        VStack(alignment: .leading, spacing: 10) {
            HStack {
                Label(title, systemImage: systemImage)
                    .font(.headline)
                Spacer()
                Button("Scegli…", action: onBrowse)
                    .disabled(disabled)
            }

            Text(path.isEmpty ? "Trascina qui una cartella oppure clicca Scegli…" : path)
                .font(.callout.monospaced())
                .foregroundStyle(path.isEmpty ? .secondary : .primary)
                .lineLimit(2)
                .truncationMode(.middle)
                .frame(maxWidth: .infinity, minHeight: 36, alignment: .leading)
                .padding(8)
                .background(.background.opacity(0.8), in: RoundedRectangle(cornerRadius: 8))

            if !volumes.isEmpty {
                ScrollView(.horizontal, showsIndicators: false) {
                    HStack(spacing: 6) {
                        ForEach(volumes, id: \.path) { vol in
                            Button(vol.lastPathComponent) {
                                path = vol.path
                            }
                            .buttonStyle(.bordered)
                            .controlSize(.small)
                            .disabled(disabled)
                        }
                    }
                }
            }
        }
        .padding(14)
        .frame(maxWidth: .infinity)
        .background(
            RoundedRectangle(cornerRadius: 12)
                .fill(.quaternary.opacity(isTargeted ? 0.8 : 0.45))
        )
        .overlay(
            RoundedRectangle(cornerRadius: 12)
                .stroke(isTargeted ? Color.accentColor : Color.clear, lineWidth: 2)
        )
        .onDrop(of: [.fileURL], isTargeted: $isTargeted) { providers in
            guard !disabled, let first = providers.first else { return false }
            _ = first.loadObject(ofClass: URL.self) { url, _ in
                guard let url else { return }
                Task { @MainActor in
                    path = url.path
                }
            }
            return true
        }
    }
}

private struct MetricCard: View {
    let title: String
    let value: String
    let subtitle: String
    let accent: Color

    var body: some View {
        VStack(alignment: .leading, spacing: 4) {
            Text(title)
                .font(.caption)
                .foregroundStyle(.secondary)
            Text(value)
                .font(.title3.bold().monospacedDigit())
                .foregroundStyle(accent)
            Text(subtitle)
                .font(.caption2.monospacedDigit())
                .foregroundStyle(.secondary)
                .lineLimit(1)
        }
        .frame(maxWidth: .infinity, alignment: .leading)
        .padding(10)
        .background(.background.opacity(0.65), in: RoundedRectangle(cornerRadius: 10))
    }
}

private struct SpeedSparkline: View {
    let samples: [Double]

    var body: some View {
        GeometryReader { geo in
            let maxVal = max(samples.max() ?? 10.0, 10.0)
            ZStack {
                RoundedRectangle(cornerRadius: 8)
                    .fill(.background.opacity(0.65))

                if samples.count >= 2 {
                    Path { path in
                        let w = geo.size.width
                        let h = geo.size.height - 12
                        let step = w / CGFloat(max(samples.count - 1, 1))
                        for (idx, val) in samples.enumerated() {
                            let x = CGFloat(idx) * step
                            let y = 6 + h * (1.0 - CGFloat(min(val / maxVal, 1.0)))
                            if idx == 0 {
                                path.move(to: CGPoint(x: x, y: y))
                            } else {
                                path.addLine(to: CGPoint(x: x, y: y))
                            }
                        }
                    }
                    .stroke(Color.blue, style: StrokeStyle(lineWidth: 2, lineCap: .round, lineJoin: .round))
                } else {
                    Text("Grafico throughput in tempo reale (MB/s)")
                        .font(.caption)
                        .foregroundStyle(.tertiary)
                }
            }
        }
    }
}

private struct GuideSheetView: View {
    @Environment(\.dismiss) private var dismiss

    var body: some View {
        VStack(alignment: .leading, spacing: 14) {
            HStack {
                Label("Guida alle funzioni, parametri e avvisi", systemImage: "info.circle.fill")
                    .font(.title3.bold())
                Spacer()
                Button("Chiudi") { dismiss() }
                    .keyboardShortcut(.cancelAction)
            }

            Divider()

            ScrollView {
                VStack(alignment: .leading, spacing: 12) {
                    GuideSection(
                        title: "Profili e Parametri di Rete",
                        items: [
                            ("Flussi paralleli (2–32)", "Numero di file trasferiti in contemporanea. Più flussi riducono l'attesa tra un file e l'altro su Wi-Fi, AFP e SMB, soprattutto con tanti file piccoli."),
                            ("Buffer I/O (1–32 MB)", "Dimensione del blocco di memoria usato per leggere e scrivere ciascun flusso. 8 MB è un punto di partenza in Wi-Fi; 16 MB su Ethernet Gigabit."),
                            ("Profili preimpostati", "Wi-Fi Massima Banda (16 flussi / 8 MB), Wi-Fi Bilanciato (12 / 8 MB), Cavo Gigabit / NAS (8 / 16 MB).")
                        ]
                    )

                    GuideSection(
                        title: "Opzioni di Copia",
                        items: [
                            ("Riprendi (salta file identici)", "Controlla dimensione e data di modifica (±2s) in destinazione: se il file è già uguale, lo salta senza riscriverlo. Permette di riprendere copie interrotte."),
                            ("Escludi .sparsebundle", "Salta i backup Time Machine (.sparsebundle), formati da decine di migliaia di bande da 8 MB che allungano molto i tempi su Wi-Fi."),
                            ("Includi file nascosti macOS", "Se disattivo (consigliato), ignora .DS_Store, ._*, .Spotlight-V100, .Trashes e .fseventsd."),
                            ("Simulazione (Dry Run)", "Esplora la sorgente e mostra quanti file verrebbero copiati o saltati senza scrivere nulla in destinazione."),
                            ("Verifica contenuto (SHA-256)", "Dopo la scrittura rilegge la destinazione e confronta lo SHA-256 con i byte letti dalla sorgente. Se non coincidono, il file non viene pubblicato, conta come fallito e viene ritentato. È attiva di default. La ripresa continua a saltare per dimensione e data, non per hash.")
                        ]
                    )

                    GuideSection(
                        title: "Avvisi e Limiti Reali (Disclaimer)",
                        items: [
                            ("Limiti fisici", "Con la verifica spenta, su un Mac mini in Wi-Fi verso un NAS AFP, i file grandi sono andati circa 1,5–2,5 volte più veloci di Finder, cp e ditto. Tanti file piccoli, circa 3,5 volte più veloci di cp, in una sola prova. La verifica SHA-256 rilegge la destinazione e sui file grandi costa tempo. Non si supera il Wi-Fi né i dischi."),
                            ("Metadati e collegamenti", "Copia i dati e la data di modifica (mtime) tramite chiamate POSIX dirette; non copia attributi estesi macOS (xattr/tag Finder) né link simbolici."),
                            ("Scrittura sicura", "Ogni file viene scritto come .turbocopy.tmp.<id> e rinominato solo a trasferimento completato, evitando file corrotti se cade la rete.")
                        ]
                    )
                }
            }
        }
        .padding(20)
        .frame(width: 600, height: 500)
    }
}

private struct GuideSection: View {
    let title: String
    let items: [(String, String)]

    var body: some View {
        VStack(alignment: .leading, spacing: 6) {
            Text(title)
                .font(.headline)
            ForEach(items, id: \.0) { name, desc in
                VStack(alignment: .leading, spacing: 2) {
                    Text(name)
                        .font(.callout.weight(.semibold))
                    Text(desc)
                        .font(.caption)
                        .foregroundStyle(.secondary)
                }
                .padding(.vertical, 2)
            }
        }
        .padding(12)
        .frame(maxWidth: .infinity, alignment: .leading)
        .background(.quaternary.opacity(0.4), in: RoundedRectangle(cornerRadius: 10))
    }
}
