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


## Postup diktovania a priečinky (0.2)

- **Strom vľavo**: Rozpracované (len počas diktovania alebo po výpadku), Priečinok A a B s podpriečinkami, Na prepis · Via.Scripta, Hotové, Archív, Kôš. Pravý klik: Otvoriť v Prieskumníkovi, Nový podpriečinok, Nastavenia priečinka, Vysypať kôš. Diktáty sa dajú presúvať myšou.
- **Nový diktát** nahráva do Rozpracovaných. Pauza, pretáčanie, prehranie a pokračovanie (Prepísať, Vložiť, Pripojiť). **■ Ukončiť diktát** presunie diktát do priečinka „Po ukončení uložiť do“ (A, B alebo Na prepis), prepne naň strom a diktát vyberie.
- **Hotové**: v Možnosti → Priečinky sa dá nastaviť, či tlačidlo presúva do Hotových, alebo rovno Na prepis. Oba priečinky zostávajú samostatné.
- **Archivácia a mazanie pre každý priečinok**: automatická archivácia po N dňoch, mazanie do koša alebo natrvalo (s potvrdením), automatické vysypanie koša po N dňoch (predvolene nikdy). Nespracované diktáty (Nové, Rozpracované, Čaká na prepis) sa automaticky nikdy nearchivujú ani nemažú. Z koša sa diktát obnoví do pôvodného (aj pod)priečinka.
- **Výpadok programu**: nahrávaný úsek sa každú sekundu zapisuje na disk. Po spustení sa neukončený diktát obnoví v Rozpracovaných.
- **Prevzatie z ODMS**: nič nie je predvolene vybrané, odporúča sa vytvoriť nové priečinky s rovnakými názvami. Pred vyplnením sa ukáže súhrn zmien a kontrola (dve roly v jednom priečinku, priečinok používaný aj ODMS).
- **Tlačidlo STOP na mikrofóne** pozastaví nahrávanie ako v ODMS. Diktát sa ukončí tlačidlom ■ Ukončiť diktát alebo Ctrl+Alt+F3.


## 0.3: NIS STAPRO FONS Enterprise, prepínač Hotové / K prepisu, upratané ovládanie

- **NIS FONS**: Nastavenia → Integrácie. Výstup je pevne `C:\Users\Public\Documents\DSSPlayer\Message\FolderA` (vytvorí sa, ak neexistuje). Po zapnutí pribudne v strome priečinok NIS FONS Enterprise, pri nahrávaní voľba „a do NIS FONS“ (predvolená hodnota v nastaveniach) a tlačidlo → NIS FONS pre neskoršie rozhodnutie. Do FONS ide kópia (cez .part), originál zostáva vo Via.Verba. Overené so STAPRO: FONS preberá WAV, na názve súboru nezáleží a po prevzatí súbor z priečinka zmaže.
- **Hotové / K prepisu**: šípka ▾ pri tlačidle prepína, kam tlačidlo presúva; text tlačidla to ukazuje.
- **Ovládanie bez duplicít**: klasické menu ODMS je preč (vo Via.Scripta bude horné menu). V hlavičke sú Import, Nastavenia a Pomoc; diktáty ovláda panel nástrojov, priečinky pravý klik alebo ⋯ v strome. F5 obnoví zoznam, Del zmaže, Ctrl+I importuje.


## 0.4: Uložiť do (NIS FONS / Na prepis / Hotové)

- Panel nahrávania: **● Nový diktát** · prehrávač · **● nahrávať** · **■ Stop** (diktát zostáva otvorený) · **Ukončiť diktát** (čierne) · **Hotové** (červené) · prepínač **Uložiť do: NIS FONS | Na prepis | Hotové**.
- Platí vždy len jeden cieľ a program si pamätá poslednú voľbu. Obe tlačidlá ukazujú, kam diktát pôjde.
- **NIS FONS**: nahrávka ide do priečinka FONS (FONS si ju prevezme a zmaže), záloha s históriou zostáva vo Via.Verba v Archíve. Poloha NIS FONS je len pri zapnutej integrácii.
- Výber „Po ukončení uložiť do A/B“ je zrušený; do A a B sa diktát presúva myšou. „Na prepis · Via.Scripta“ sa volá len „Na prepis“.


## 0.5: Mini prehrávač a upratané nastavenia

- **Mini prehrávač**: po Novom diktáte sa okno zbalí do pruhu vždy navrchu (◀◀ ▶ ▶▶ ● ■, Ukončiť diktát, Hotové, Uložiť do, čas, úroveň). „⤢ Celé okno“ v mini prepne do hlavného okna bez ukončenia diktátu; „⤡ Mini prehrávač“ v hlavičke hlavného okna (vždy viditeľné) prepne späť. Mini funguje aj mimo diktátu ako malý prehrávač vybraného diktátu. Ukončiť diktát otvorí celé okno na cieľovom priečinku. Poloha sa pamätá. Vypína sa v Nastaveniach → Používateľ.
- **⚙ Nastavenia**: jediný vstup do nastavení, vpravo v páse s Autorom.
- Nový diktát, Ukončiť diktát a Hotové sú obdĺžniky s jemne zaoblenými rohmi; pole Autor je širšie (meno s titulmi).

- **0.5.2**: v mini prehrávači **Ukončiť diktát** uloží diktát do zvoleného cieľa a mini zostane pripravený na ďalší diktát (v lište sa ukáže, kam sa uložil); **Hotové** uloží a prepne do celého okna. V hlavnom okne sa Ukončiť diktát správa ako doteraz.
- **Výstup zvuku**: tlačidlo **🎙 Diktafón / 🔈 Reproduktory** pri prehrávači aj v mini prehrávači (predvolene diktafón, ako ODMS). Reproduktor mikrofónu sa nájde podľa názvu (RecMic, Olympus, OM System, SpeechMike, Philips) alebo sa vyberie v Nastaveniach mikrofónu; ak sa nenájde, hrá sa cez reproduktory počítača. Prepnutie počas prehrávania pokračuje z tej istej pozície. Neoverené na zariadení.
- **⚙ pri mikrofóne** (Správca zariadenia) otvorí len nastavenia mikrofónu.


## 0.6

- Modrá hlavička: **⤡ Mini prehrávač · ⇩ Import · ⇪ Odoslať… · ? Pomoc · ⓘ Autor**.
- **ⓘ Autor**: autori (VIAIMAGIA.COM, Claude, Gemini), podpora vývoja (QR, buymeacoffee.com/viaimagia.com), kontakt, pole „Licencia pre:“ (doplní sa neskôr) a použité knižnice s licenciami. Texty licencií sú v priečinku `licenses` pri programe.
- Panel nahrávania: ⚑ značka a 🗑 zmazať hneď za prehrávačom; 🎙 Diktafón / 🔈 Reproduktory pri Rýchlosti; ⚙ pri mikrofóne otvorí len nastavenia mikrofónu.

- **Verzia**: je v `Directory.Build.props` (jediné miesto). Zobrazuje sa dole vpravo (kliknutím okno Autor), v titulku okna, v okne Autor a vo vlastnostiach `ViaVerba.exe`; dátum zostavenia sa doplní pri builde. 


## 0.6.3: ikona a inštalátor

- **Ikona** (`assets/ViaVerba.svg`, `.ico`): tvar ikony Via.Scripta (krúžok, tyrkysový stred, bodka), ružová farba a dva oblúky hlasu. Je v `ViaVerba.exe`, v oknách, v hlavičke a v mini prehrávači.
- **Distribúcia**: `build-installer.ps1` (Windows, .NET 8 SDK, Inno Setup 7.1) vytvorí v priečinku `publish` obyčajnú verziu `ViaVerba-<verzia>-win-x64.zip` aj inštalátor `ViaVerba-<verzia>-setup.exe`.
- **Inštalátor** sa opýta: len pre mňa (bez správcu) alebo pre všetkých (Program Files, správca). Hromadne: `/VERYSILENT /ALLUSERS`. Ponuka Štart, voliteľne plocha, odinštalácia; diktáty a nastavenia používateľa sa pri odinštalovaní nemažú.
- **Úvodný banner** (`SplashWindow`, náhľad `docs/splash-navrh.png`): ikona, Via.Verba, zvuková vlna rozvetvená do NIS FONS / Na prepis / Hotové, priebeh načítania, „Licencované pre: [ORGANIZÁCIA]“ a verzia. Zobrazí sa pri spustení aspoň 1,5 s, potom hlavné okno; hlásenie o neukončených diktátoch sa ukáže až v hlavnom okne.


## Verzie

- **0.6.5 = záchranná verzia** (posledná bez AI): vydanie https://github.com/XXELAJKY/verba/releases/tag/v0.6.5, kód vo vetve `zachranna-0.6.5`. Ak by verzia 0.8.x AI nefungovala, vráťte sa k nej.
- **Od 0.8.0 AI** sa dopĺňa AI. Číslo je v `Directory.Build.props` (`VersionPrefix` 0.8.x, `VersionSuffix` AI); súbory sa volajú napr. `ViaVerba-0.8.0-AI-setup.exe`, v programe sa zobrazuje „v0.8.0 AI“.
