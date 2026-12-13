# Piano: fluidità apertura/chiusura schede (KiCad)

Base: checkpoint-1 (commit 25958a5). Mod Windhawk 1.5 in windhawk/checkpoint-1/.

## Cosa fa Windows
- Apertura: CreateWindowEx (invisibile, EVENT_OBJECT_CREATE) → l'app posiziona → ShowWindow → EVENT_OBJECT_SHOW → foreground → animazione DWM di apertura (~150-200 ms).
  Oggi WT agisce dopo SHOW: la finestra è già disegnata non massimizzata, poi WT la massimizza → ridimensionamento visibile, doppio layout wx, salto -12 → -1 del mod.
- Chiusura KiCad: SW_HIDE (HIDE) → la rimostra un attimo (SHOW) → DestroyWindow (DESTROY / HSHELL_WINDOWDESTROYED).
  WT fa remove → add → remove della stessa scheda: due relayout della striscia e un ridimensionamento.
- ShowWindow su finestra massimizzata la rimette nel posto standard (-12) finché il mod non la sposta.

## Fasi
0. Misura base: tempi SHOW→scheda visibile, numero di SetWindowPos sulla nuova finestra, remove/add per chiusura, durata di updateAppWindows, topMoved (~67 ms), isMaximizedExport.update (~21 ms).
1. Chiusura senza rimbalzo: HIDE di una finestra raggruppata → "chiusura in attesa" per ~300 ms invece di rimuovere.
   SHOW entro il tempo → nulla; DESTROY → rimuovi subito; scadenza → rimuovi.
   Punti: Program.receive (WinEvent), removeUntabableWindows, ensureWindowIsGrouped; aggancio anche EVENT_OBJECT_DESTROY.
2. [FATTO già nel mod 1.5 (ShowWindow_Hook + FindMaximizedWindow); verificato con rects14/rec20: editor aperti con IsZoomed=1 al primo campione, nessun salto visibile della barra del titolo] Apertura già massimizzata dentro KiCad (mod 1.6): al primo ShowWindow di una finestra top-level non posseduta (no owner, con WS_CAPTION), se un'altra finestra visibile dello stesso processo è massimizzata → SW_SHOWMAXIMIZED e posizione del mod subito.
   WT resta fallback per app senza mod. Dialoghi (owned) esclusi.
3. [FATTO: titolo e icona di classe subito, DWMWA_TRANSITIONS_FORCEDISABLED, mod 1.6 tiene _Changing durante ShowWindow massimizzato] Striscia senza lampi: DWMWA_TRANSITIONS_FORCEDISABLED sulla striscia; riempire titolo e icona della nuova scheda subito (oggi placeholder vuoto e poi info reali dopo 1 ms = due disegni); anteprima resta pigra.
4. [FATTO: SuperBar e tsPlacement accorpati, setPlacement in un solo ridisegno, colore barra titolo in cache] Costo per evento: accorpare le raffiche di SHOW/HIDE in un solo updateAppWindows per giro di message loop; topMoved e isMaximizedExport solo quando lo stato cambia davvero.
5. [FATTO 13/12/2026 rec21/rects16: striscia ferma a (0,4,2293,50), nessun remove/add spurio, withUpdate ~1,6 s totali contro 8,6 s] Verifica: campionatore + ffmpeg, apertura/chiusura dei 4 editor KiCad.
   Criteri: 0 remove/add in chiusura, 1 solo ridimensionamento in apertura, striscia fissa (0,4,2293,50), nessun fotogramma senza striscia.

## Rischi
- Fase 1: app che si nascondono nella tray tengono la scheda ~300 ms in più.
- Fase 2: tocca tutte le finestre top-level di KiCad; filtro owner/stile da verificare su dialoghi e finestre di avvio.
- Fase 4: accorpare eventi può ritardare di un giro di loop la comparsa della scheda.
