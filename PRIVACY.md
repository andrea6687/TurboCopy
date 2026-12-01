# Privacy

🇮🇹 Italiano più sotto.

TurboCopy does not collect, store or send any personal data. It has no analytics, no crash reporting, no accounts and no update check, and it never connects to the internet.

## What it touches

- It reads the **source** folder and writes to the **destination** folder you choose, nothing else. Network disks are reached through the connection macOS already has (SMB, AFP), not by TurboCopy itself.
- It keeps one preference: the last source used. On macOS that is `com.andreasportello.TurboCopy`, key `ultimaSorgente`. On Windows it is `%APPDATA%\TurboCopy\settings.json`.
- The error log is written only when you press **Esporta log errori**, where you choose.

## Removing everything

Delete `~/Applications/TurboCopy.app` and, if you want, the preference with `defaults delete com.andreasportello.TurboCopy`. On Windows, delete the exe and the folder `%APPDATA%\TurboCopy`. Stray `.turbocopy.tmp` files left by an interrupted copy can be deleted from the destination.

---

## Italiano

TurboCopy non raccoglie, non salva e non invia dati personali. Non ha statistiche d'uso, segnalazione dei crash, account o controllo degli aggiornamenti, e non si collega mai a internet.

- Legge la cartella **sorgente** e scrive nella **destinazione** che scegli, nient'altro. I dischi di rete li raggiunge tramite il collegamento che macOS ha già (SMB, AFP).
- Salva una sola preferenza: l'ultima sorgente usata. Su macOS è `com.andreasportello.TurboCopy`, chiave `ultimaSorgente`. Su Windows è `%APPDATA%\TurboCopy\settings.json`.
- Il log degli errori viene scritto solo quando premi **Esporta log errori**, dove scegli tu.
- **Per rimuovere tutto:** cancella `~/Applications/TurboCopy.app` e, se vuoi, la preferenza con `defaults delete com.andreasportello.TurboCopy`. Su Windows cancella l'exe e la cartella `%APPDATA%\TurboCopy`. Eventuali file `.turbocopy.tmp` rimasti da una copia interrotta si possono cancellare dalla destinazione.
