# Security Policy

🇮🇹 Italiano più sotto.

## Reporting a vulnerability

Please **don't open a public issue** for security problems.

GitHub private vulnerability reporting will be turned on when this repository is published. After publication, go to the [Security tab](https://github.com/andrea6687/TurboCopy/security) and choose **Report a vulnerability**. You'll get an answer as soon as possible, usually within a week.

Examples of what to report:

- a way for TurboCopy to write, overwrite or delete files outside the destination the user chose (for example through symbolic links or `..` in names);
- a way to change or delete anything in the source;
- a copy reported as complete when the destination file is incomplete.

## Supported versions

Only the latest version on the `main` branch is supported.

## Running it safely

`install.sh` only builds the code in this folder and copies the app to `~/Applications`. Read it before running it if you prefer. It needs no administrator rights and sends nothing anywhere.

---

## Italiano

Per i problemi di sicurezza **non aprire una issue pubblica**. La segnalazione privata delle vulnerabilità di GitHub verrà attivata alla pubblicazione: da quel momento usa la [scheda Security](https://github.com/andrea6687/TurboCopy/security) → **Report a vulnerability**.

È supportata solo l'ultima versione su `main`. Segnala in particolare: scritture o cancellazioni fuori dalla destinazione scelta (per esempio tramite link simbolici o `..` nei nomi), modifiche alla sorgente, copie date per complete con il file di destinazione incompleto. `install.sh` compila solo il codice di questa cartella e copia l'app in `~/Applications`, senza permessi da amministratore e senza inviare dati.
