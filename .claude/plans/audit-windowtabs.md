# Audit WindowTabs

Stato: passata di lettura mirata (grep + punti caldi). Non è lettura completa di tutti i file.

## Alta
1. **Finestre fuori schermo** (`Shared/Win32.fs` `hideOffScreen`, `WindowGroup.hideChildWindows`, `TabStripDecorator.fs` dragExit): causa non confermata. Il log `hideOffScreen` è vuoto: serve riproduzione dell'utente.
2. **`main EVENT_OBJECT_LOCATIONCHANGE` 64-165 ms sul thread UI**: `saveTopWindowPlacement`, `adjustChildWindows`, `updateTsPlacement`. Fix: misurare per sotto-passo, poi coalescere/differire.
3. **Nessun test**: ogni fix è rischio regressione. Fix: estrarre logica pura (FilterService, ordine tab) e testarla.

## Media
4. `WindowGroup.fs:411` `Thread.Sleep(250)` sul thread UI in `addWindow` con `withDelay` (solo exe in `delayTabExeNames`, nuovo gruppo). Fix: `cancelablePostBack 250`.
5. Sei `setWinEventHook` per finestra (`WindowGroup.fs` ~418, `Program.fs:166`): hook condivisi per gruppo riducono il carico eventi.
6. `Shared/Invoker.fs:23` `form.Invoke` sincrono: rischio deadlock se chiamato da thread in attesa della UI. Fix: `BeginInvoke` dove il risultato non serve.
7. `GetWindowIcon` (`Shared/Win32.fs:314`) con timeout 50 ms x3 sul thread UI: già differito all'apertura, ma ripetuto a ogni `setTabInfo`.
8. `restoreTabOrder` O(n²) (`WindowGroup.fs:580`) e salto visibile della scheda.

## Bassa
9. `TabStripSprite.fs:43,297,301`: `new SolidBrush` senza `use` a ogni paint. `pen` (37) e `borderPen` (140) ricreati a ogni accesso.
10. `TabStripSprite.fs:287,292`: `Bitmap`/`Graphics` di `bgImage` senza dispose del `Graphics`. Perdita GDI nel tempo.
11. Timer `DragToGroupPlugin.fs:57` a 30 ms: verificare che sia fermo fuori dal drag.
12. 13 `with _ ->` che inghiottono eccezioni: loggare almeno in debug.
13. Log temporanei (`DbgLog.write`) su ogni evento: costo I/O, `receive` scrive titoli finestra. Da togliere a fine debug.

## Non letto
`TabStrip.fs` (logica), `SuperBarPlugin.fs`, `TaskSwitch.fs`, `Workspace/`, `Settings.fs` concorrenza, DPI/multi-monitor.


---

# Seconda passata (lettura statica, nessuna misura a runtime)

Letti: `Shared/Drawing.fs`, `Shared/Sprite.fs`, `Shared/Win32.fs` (update), `TabStrip.fs` (update), `Settings.fs`, `DragDropController.fs`, `SuperBarPlugin.fs` (anteprima), grep trasversali su timer/thread/lock/GDI/`with _`.
Verificati i fix della prima passata: punti 4, 9, 10 applicati; riga 0 massimizzata risolta alla radice.

## Alta
- **A1 - Bitmap/Graphics mai rilasciati nel rendering** (`Shared/Sprite.fs:12-18`, `Shared/Drawing.fs:174-190`). `ISprite.render` clona l'immagine e chiama `image.graphics` (nuovo `Graphics`) senza dispose, per ogni sprite (strip + ogni tab + pulsanti) a ogni frame. `Img` non e' `IDisposable`, quindi anche i bitmap dei figli e `clip()` restano al GC. `TabStrip.fs:276-286` lo ammette e ci mette sopra un `GC.Collect()` ogni 2 s: e' il sintomo, non la cura.
  Correzione: `Img` implementa `IDisposable` (bitmap), `Graphics` con `use`, `render` rilascia l'immagine di ogni figlio dopo il disegno; poi valutare di togliere `GC.Collect()`. Rischio medio: ogni chiamante che riusa un `Img` dopo il render va controllato.

## Media
- **M1 - Doppia copia per frame** (`Shared/Win32.fs:417-427`). `update` crea un secondo `Bitmap` solo per riempirlo di `Transparent` e ridisegnarci sopra l'immagine, poi `UpdateLayeredWindow` ne fa un `HBITMAP` ancora. Il fondo trasparente e' gia' quello del bitmap nuovo: la copia sembra superflua (da verificare sul formato pixel prima di toglierla).
- **M2 - Scrittura settings non atomica** (`Settings.fs:~50-55`). `File.WriteAllText` diretto: un crash o spegnimento a meta' lascia un JSON troncato e al riavvio compare `MessageBox` + `failwith` (l'app non parte). Correzione: scrivere su file temporaneo e `File.Replace`/`Move`.
- **M3 - Cache settings non thread-safe** (`Settings.fs`: `valueCache`, `cachedSettingsString`). `getValue`/`setValue` toccano `Dictionary` senza lock; se arrivano da thread di background (filtri, view manager) si puo' corrompere la cache. Da verificare chi chiama da fuori dal thread UI prima di decidere (lock semplice o assert sul thread).
- **M4 - Anteprima SuperBar** (`GroupPlugins/SuperBarPlugin.fs:~280-292`). `new SolidBrush(Color.Transparent)` non rilasciato, `with _ -> None` nasconde ogni errore; il `previewGfx` non e' rilasciato se l'eccezione parte prima del `Dispose`. Correzione: `use`.

## Bassa
- **B1 - `Mon.Finalize` chiama `DeleteObject(hMonitor)`** (`Shared/Drawing.fs:172`). Un `HMONITOR` non e' un oggetto GDI: la chiamata e' inutile (e fuorviante). Togliere il finalizzatore.
- **B2 - `tabBrush`/`borderPen`/`tabTextBrush`/`pen`** (`TabStripSprite.fs:37,142,187`) restituiscono oggetti GDI mai rilasciati dal chiamante. Si risolve con A1 + `use` ai punti d'uso.
- **B3 - `DragDropController.fs:166`** `with _ -> ()` su `setImage`: ignora qualunque errore, non solo "immagine troppo piccola". Restringere l'eccezione.
- **B4 - Timer**: `DragToGroupPlugin.fs:57` (30 ms) e `DragDropController.fs:83` sono creati una volta; il costo dipende da se girano fuori dal drag (non verificato).
- **B5 - Punti 6, 7, 5, 8, 12 della prima passata**: invariati e confermati come non urgenti (vedi sopra).

## Ancora non letto
`TabStrip.fs` righe 30-268 e 305-463 (hit-test, drag, tooltip), `TaskSwitch.fs`, `HotKeyManager.fs`, `Launcher.fs`, `Workspace/*`, `WindowDecorator.fs`, DPI misto/multi-monitor, `ManagerViewService/*`.

## Ordine consigliato
A1 (con test a mano su apertura/chiusura/trascinamento) -> M2 -> M1 -> M4 -> B1 -> M3 (dopo verifica dei chiamanti).
