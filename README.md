# Via.Verba

Nahrada za ODMS Dictation pre Windows: nahravanie diktatov z USB mikrofonu do WAV 16 kHz mono, sprava diktatov, odoslanie. Moze bezat samostatne a neskor sa vlozi do Via.Scripta (vetva Diktovanie, cislo vetvy dohodnut s MLUN).

## Struktura
- `src/ViaVerba.Core` (net8.0): logika bez UI. Modely, ulozisko, HID tlacidla (`Hid/`), AES-256 (`Crypto/`), import DSS/DS2 (`Import/`), odoslanie e-mail/FTP (`Delivery/`).
- `src/ViaVerba.App` (net8.0-windows, WPF): okno aplikacie, NAudio nahravanie a prehravanie, globalne skratky.
- `tests/ViaVerba.Core.Tests`: 13 testov jadra (`dotnet test`).
- `docs/prototype/index.html`: klikatelny prototyp.

## Zname obmedzenia
- **DSS/DS2** su uzavrete formaty. Rozpoznaju sa, prevod vyzaduje kodek z ODMS/DSS Player (zatial len rozhranie `IDssConverter`).
- **Sifrovanie** `.venc` je vlastny format (AES-256-GCM), nie je kompatibilny s ODMS.
- **Tlacidla mikrofonov** (RM-4xxx, Philips SpeechMike): vyrobne profily su neoverene, mapovanie sa uci na realnom zariadeni (`HidButtonMapper.NewlySetBits`).
- Zmena rychlosti prehravania zatial nie je implementovana (`AudioEngineService.SetPlaybackSpeed` hodnotu len uklada).

## Anonymizacia
Repozitar obsahuje len anonymizovany kod a fiktivne data (autor `Autor Test`, adresy `*.priklad.test`). Ziadne realne diktaty, mena pacientov ani prihlasovacie udaje.
