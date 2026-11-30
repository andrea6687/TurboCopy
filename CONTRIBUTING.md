# Contributing

🇮🇹 Italiano più sotto.

Thanks for helping! Speed measurements and reports from different disks and networks are the most useful contribution.

## Reporting a bug

Open an [issue](https://github.com/andrea6687/TurboCopy/issues/new/choose) with the bug template and include:

- your macOS version and Mac (Apple Silicon or Intel);
- source and destination type (internal disk, USB, SMB, AFP, Time Capsule, NAS model) and Wi-Fi or Ethernet;
- profile, parallel streams and buffer;
- what happened, and the exported error log if there is one.

Remove file names or paths you don't want to share before posting.

## Suggesting an idea

Open an issue with the feature template and explain the problem you want to solve, not only the solution.

## Sending code

1. Open an issue first for anything bigger than a small fix, so we can agree on the approach.
2. **Protect user data.** Never touch the source, never write outside the destination, and never leave a destination file looking complete when it isn't.
3. Run `swift build` and `swift test`. If you change the engine, add a test and say in the pull request on which disks and network you measured it.
4. The app's interface is in Italian; keep new text consistent with it. Update both READMEs if the behavior changes.

---

## Italiano

Grazie per l'aiuto! Le misure di velocità e le segnalazioni con dischi e reti diverse sono il contributo più utile.

- **Problema:** apri una [issue](https://github.com/andrea6687/TurboCopy/issues/new/choose) con il modello "bug" indicando versione di macOS, tipo di sorgente e destinazione (disco interno, USB, SMB, AFP, Time Capsule, modello di NAS), Wi-Fi o Ethernet, profilo, flussi e buffer, cosa è successo e il log degli errori esportato (togli nomi o percorsi che non vuoi condividere).
- **Idea:** apri una issue con il modello "feature" e spiega il problema da risolvere.
- **Codice:** per modifiche non piccole apri prima una issue. Non toccare mai la sorgente, non scrivere fuori dalla destinazione e non lasciare file incompleti che sembrano completi. Esegui `swift build` e `swift test` e aggiorna entrambi i README se cambia il comportamento.
