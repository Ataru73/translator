# Screen Translator

Traduce dall'inglese all'italiano il testo di giochi e applicazioni Windows: cattura un'area dello schermo,
la legge con l'OCR di Windows e mostra la traduzione in un overlay. Non tocca i file né la memoria del gioco.

## Installazione

Servono Windows 10 2004 o successivo a 64 bit e la lingua inglese di Windows (per l'OCR).

Apri `ScreenTranslator-<versione>-x64.msi`: si installa per l'utente corrente, senza diritti di amministratore, e
include già .NET. Si rimuove da Impostazioni > App; impostazioni e cache restano in `%LOCALAPPDATA%\ScreenTranslator`.

### Creare l'installer

Serve .NET SDK 10. Il file viene creato in `artifacts\`.

```powershell
pwsh installer/build.ps1
```

Per un nuovo rilascio aumenta `Version` in `Directory.Build.props`: l'installer sostituirà la versione presente.
La versione di .NET inclusa è quella dell'SDK installato: tienilo aggiornato prima di creare un rilascio.

## Avvio dal codice

```powershell
dotnet run --project src/Translator
```

## Uso

1. Metti il gioco in modalità **finestra senza bordi**.
2. Seleziona l'area dei sottotitoli.
3. Traduci una volta, oppure attiva la traduzione continua.

| Scorciatoia | Azione |
|---|---|
| Ctrl+Shift+F9 | Seleziona area |
| Ctrl+Shift+F10 | Traduci ora |
| Ctrl+Shift+F11 | Traduzione continua sì/no |
| Ctrl+Shift+F12 | Nascondi traduzione |

## Motori

- **MyMemory** (predefinito): online, senza registrazione, quota giornaliera limitata.
- **DeepL**: online, richiede una chiave API, salvata cifrata per l'utente Windows.
- **Ollama**: locale. Dopo averlo installato: `ollama pull gemma3:4b`.

## Privacy

Con MyMemory e DeepL il testo letto nell'area viene inviato al servizio. La modalità continua legge solo la finestra
che si trova al centro dell'area all'avvio e va in pausa se ne compare un'altra. Il controllo riguarda il centro:
una finestra che copre solo un bordo viene letta. "Traduci ora" legge sempre ciò che è visibile.

Impostazioni e cache delle traduzioni (in chiaro) sono in `%LOCALAPPDATA%\ScreenTranslator`.

## Limiti attuali

- Il fullscreen esclusivo può dare una cattura nera.
- Se il gioco gira come amministratore, le scorciatoie funzionano solo avviando anche il traduttore come amministratore.
- L'area è fissa sullo schermo: se sposti la finestra, va riselezionata.

## Test

```powershell
dotnet test
```
