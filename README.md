# Via.Verba

Nahrada za ODMS Dictation pre Windows: nahravanie diktatov z USB mikrofonu do WAV 16 kHz mono, sprava diktatov, odoslanie. Moze bezat samostatne a neskor sa vlozi ako karta Diktovanie do Via.Scripta (cislo vetvy dohodnut s MLUN).

## Struktura
- `src/ViaVerba.Core` (net8.0): logika bez UI. Modely a nastavenia, ulozisko diktatov, HID tlacidla (`Hid/`), AES-256 (`Crypto/`), import (`Import/`), odoslanie (`Delivery/`), zmena rychlosti (`TempoSampleProvider`).
- `src/ViaVerba.App` (net8.0-windows, WPF): okno podla rozlozenia ODMS vo vzhlade Via.Scripta, nahravanie a prehravanie (NAudio), Moznosti, Odoslat, globalne skratky, DPAPI pre hesla.
- `tests/ViaVerba.Core.Tests`: 19 testov jadra (`dotnet test`).
- `docs/prototype/index.html`: klikatelny prototyp.

## Ako to funguje
- **Subor vlastnosti `.json`** je vedla kazdeho WAV (id, autor, priorita, komentar, znacky, zariadenie, SHA-256, historia). Ide vzdy s WAV do Prepisu, Davky aj cloudu.
- **Priecinky** (A, B, Hotove, Archiv, Kos) su nastavitelne. Priecinok **Na prepis** je vstup Prepisu z Via.Scripta; "Do prepisu" don presunie WAV aj JSON. Nove nahravky sa daju ukladat rovno tam.
- **Odoslanie**: e-mail, FTP a cloud ako synchronizovany priecinok (OneDrive, Google Drive, Dropbox, Nextcloud) bez prihlasenia v aplikacii. Hesla k e-mailu a FTP chrani DPAPI.
- **Sifrovanie** `.venc` (AES-256-GCM, PBKDF2) je vlastny format, nie je kompatibilny s ODMS.

## Zname obmedzenia
- **Tlacidla mikrofonov** (RM-4xxx, Philips SpeechMike): vyrobne profily su neoverene, mapovanie sa uci na realnom zariadeni (Moznosti -> Zariadenie). Ak bezi ODMS, drzi zariadenie.
- **DSS/DS2** su uzavrete formaty. Prevod ide cez externy dekoder v priecinku `tools\` vedla aplikacie (`dss-decode`, pre DSS SP aj `ffmpeg`). Dekoder nie je sucastou repozitara, jeho licenciu treba schvalit. Bez neho sa subor rozpozna a import skonci vysvetlenim.
- Aplikacia zatial nebola spustena na Windows (zostavuje sa a jadro je testovane na Linuxe).

## Anonymizacia
Repozitar obsahuje len anonymizovany kod a fiktivne data (autor `Autor Test`, adresy `*.priklad.test`). Ziadne realne diktaty, mena pacientov ani prihlasovacie udaje.


## Prechod z ODMS: zistenie nastavení

V Možnosti → Priečinky je tlačidlo **Zistiť nastavenia ODMS…**. Prehľadá obvyklé miesta ODMS (AppData, ProgramData, Dokumenty\\ODMS a register Olympus / OM Digital Solutions), nájde priečinky a autora a ponúkne ich na prevzatie. Pri každom nájdenom priečinku si zvolíte rolu (A, B, Hotové, Archív, Kôš, Na prepis). ODMS sa nemení, hodnoty s názvom podobným heslu sa nikdy nečítajú a nič sa neprevezme bez potvrdenia. E-mail a FTP sa len označia, nastavia sa v karte Odoslanie a cloud.

Kde presne ODMS R7/R8 nastavenia drží, zatiaľ nie je overené. Na PC s ODMS spustite `tools/Zisti-ODMS-nastavenia.ps1` (len na čítanie, meno používateľa sa maskuje) alebo v aplikácii „Uložiť diagnostiku…“ a výsledok pošlite, nájdené miesta potom doplníme.
