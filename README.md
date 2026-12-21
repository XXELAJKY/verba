# Via.Verba

Nahrada za ODMS Dictation pre Windows: nahravanie diktatov z USB mikrofonu do WAV 16 kHz mono, sprava diktatov, odoslanie. Moze bezat samostatne a neskor sa vlozi ako karta Diktovanie do Via.Scripta (cislo vetvy dohodnut s MLUN).

## Struktura
- `src/ViaVerba.Core` (net8.0): logika bez UI. Modely a nastavenia, ulozisko diktatov, HID tlacidla (`Hid/`), AES-256 (`Crypto/`), import (`Import/`), odoslanie (`Delivery/`), zmena rychlosti (`TempoSampleProvider`).
- `src/ViaVerba.App` (net8.0-windows, WPF): okno podla rozlozenia ODMS vo vzhlade Via.Scripta, nahravanie a prehravanie (NAudio), Moznosti, Odoslat, globalne skratky, DPAPI pre hesla.
- `src/ViaVerba.Core/Ai`: AI bez UI – služby a kódy (`SttService`), nastavenia (`AiSettings`), anonymizácia, prompt a štruktúrovaný výstup opravy (`AiCorrection`), klienti Azure / Whisper / Claude vrátane Message Batches (`AiClients`), tok prepisu a dávka (`AiPipeline`), prepisy (`TranscriptJob`), šablóny, normálne nálezy, slovník a samoučenie (`TemplateStore`), zápis .docx (`DocxWriter`).
- `tests/ViaVerba.Core.Tests`: testy jadra vrátane AI (`dotnet test`).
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


## 0.8.0 AI: prepis a oprava cez AI

Podľa návrhu `docs/ai-navrh.md` a handoffu Via.Scripta (rovnaké kódy služieb, prompt, polia nastavení a adresáre).

- **Nový diktát ▾** (delené tlačidlo): Klasický / **Diktát + AI** (po Ukončiť diktát prepis → anonymizácia → Claude) / **Diktát → AI** (živý prepis Azure Speech počas diktovania, v paneli vpravo aj v mini prehrávači; po ukončení oprava Claude nad hotovým textom). Ak sa v nahrávke prepisovalo alebo vkladalo, prepis sa urobí znova zo súboru.
- **Pás AI** v nástrojoch: služba alebo kombinácia (len overené a neskryté), **✨ Prepis** pre vybrané diktáty, **✨ Dávka…** (Hneď / Lacnejšie cez Message Batches, súbežnosť, odhad ceny; zlý kľúč alebo kredit dávku pozastaví, dočasná chyba sa opakuje po 10 s, 30 s, 2 min).
- **Karta Prepis**: fronta prepisov, kompaktné prehrávanie (F9, pedál a tlačidlá mikrofónu, po pauze späť o 2 s, rýchlosť), rich editor (štýly, písmo, B/I/U/S, indexy, farba, zvýraznenie, zarovnanie, zoznamy, odsadenie, tabuľka, symboly, hľadať a nahradiť Ctrl+H, lupa), panel **Opravy AI** (prijať / zamietnuť po jednej aj všetky), **Normálne nálezy** s [poľami] (Tab skáče na ďalšie), **Časti**, **Pôvodný** prepis. Uložiť rozpracované (RTF, `03_Rozpracovane`), **Hotové** → `02_Hotove_Prepisy\Priezvisko_Meno.docx`, export Word / RTF.
- **⇥ Do NIS**: okno sa zmenší, pruh vždy navrchu; klik do poľa v NIS a **Ctrl+Alt+V** vloží text (po častiach alebo celý, voliteľne Tab medzi časťami; schránka alebo písanie znak po znaku). Nastavenia v Integráciách.
- **Nastavenia → ✨ AI**: kľúče (DPAPI, `%LOCALAPPDATA%\ViaVerba\ai-keys.dat`), test a stav Nenastavené / Neoverené / Overené, región Azure (EÚ), model Claude (Opus 5.5 predvolený, Sonnet, Haiku), skrytie kombinácií, anonymizácia (predvolene zapnutá), koreň výstupov. **Šablóny a slovník**: šablóny (časti, autor, typ práce), normálne nálezy, slovník pre Claude, návrhy zo samoučenia.
- Claude sa volá priamo cez HTTP (Messages API, adaptive thinking, effort medium – pri Haiku bez neho, max_tokens 32000, JSON schéma `sections` / `changes`). Živý prepis cez Microsoft Speech SDK.
- **Whisper v PC** (Whisper.net 1.9.1): Nastavenia → ✨ AI → Inštalovať model (large-v3-turbo 1,6 GB predvolený, komprimovaný 0,6 GB, medium, small) do `%LOCALAPPDATA%\ViaVerba\whisper`; procesorová knižnica je v programe, GPU súčasti NVIDIA CUDA (12/13) sa stiahnu na požiadanie; Test (30 s) ukáže rýchlosť a službu overí. Slovník sa posiela Whisperu ako úvodná výzva. Zvuk neopustí počítač.
- **0.8.2**: ponuka ▾ pri Nový diktát obsahuje aj službu (Diktát + AI: Azure, Whisper API, Whisper v PC, s Claude alebo bez; Diktát → AI: Azure Speech v reálnom čase alebo **Whisper v PC po úsekoch** podľa páuz v reči). Voľba je zosynchronizovaná s pásom AI, neoverené služby sú sivé.
- **0.8.3** (inšpirácie z Via.Scripta): Ctrl+Enter = Hotové a ďalší prepis; pod poľom Pacient živý náhľad `Novak_Jan.docx` (bez diakritiky) a upozornenie na kolíziu; oprava hotového prepisu = nová verzia `_v2` (pôvodný sa neprepíše); mazanie prepisu s predvoleným Nie, Word do Koša Windows; rýchle bloky `;skratka` + medzera (skratky pri normálnych nálezoch); počítadlo Slov · Znakov · NS a lupa Ctrl + koliesko / Ctrl+ / Ctrl− / Ctrl+0; návod v prázdnom editore; waveform s kliknutím; lišta Do NIS s tlačidlami ⇥ Vložiť (myšou) a Preskočiť a ukazovateľom 2/4; fronta v skupinách (Opravené cez AI · Bez AI · Rozpracované · Spracúva sa · Chyby · Hotové).
- **Pedál** (Nastavenia → Zariadenie → Pedál): výber zariadenia (VID/PID, mikrofón Olympus ho potom nepoužije), sprievodca v 3 krokoch (Prehrať, Skok späť, Skok dopredu), voliteľne Hotové a Uložiť rozpracované, režim **držanie = hrá** alebo kliknutie, pauza = krok späť (0–3 s), skok 2–10 s, klávesy namiesto pedála (predvolene F9 / F10 / F11, dajú sa zmeniť, držanie klávesu = držanie pedála). V karte Prepis ovláda prepis, v Diktovaní prehrávanie diktátu.
- **0.8.4 – prepojenie Diktovania a Prepisu**: každý prepis si pamätá Id svojho diktátu (nájde ho aj po presune). V zozname diktátov stĺpec **Prepis** (✨ Na kontrolu (n) · ✎ Rozpracovaný · ✓ Hotový · ⚠ Chyba), kliknutím alebo „✨ Otvoriť prepis“ sa otvorí prepis. V karte Prepis odkaz **📁 Diktát: Priečinok A › …wav**, kliknutím sa ukáže diktát v Diktovaní. V strome uzol **✨ Prepisy** (Na kontrolu, Rozpracované, Hotové 02) s počtami. Nastavenia → AI: **automatický prepis diktátov v Na prepis** (pri Ukončiť diktát, Hotové aj presune; inak ostávajú pisárke vo Via.Scripta) a **čo s diktátom po Hotové prepise** (nechať so stavom Prepísané / do Hotové / do Archívu).
- **0.8.5 – jeden uzol Na prepis**: uzol ✨ Prepisy sa zlúčil s priečinkom **Na prepis**. Pod ním sú fázy **📥 Čaká na prepis · ✨ Na kontrolu · ✎ Rozpracované · ✓ Hotové prepisy** (a vlastné podpriečinky). Diktáty z Na prepis bez prepisu sú v karte Prepis v skupine **Čaká na prepis**: pisárka ich prepíše **ručne** (pedál, F9–F11, prepis sa uloží až pri Uložiť alebo Hotové) alebo tlačidlom **✨ Prepísať cez AI**. Kontextové menu diktátu má **Presunúť do ▸** so všetkými priečinkami a podpriečinkami (okrem ťahania myšou).
- **0.8.6**: hlavička karty Prepis v dvoch riadkoch (pacient, šablóna a diktát hore, tlačidlá pod nimi; v úzkom okne sa zalamujú, nič sa neprekrýva). **✨ Prepísať cez AI ▾** ponúka spôsob prepisu: všetky kombinácie a služby (neoverené sivé, predvolená z pásu AI označená) a ručný prepis.
- **0.8.7 – oprava logiky prepisu**: nahrávka bez rozpoznanej reči (veľmi krátka, ticho) už nekončí chybou: otvorí sa na kontrolu s prázdnou kostrou šablóny a prázdny text sa neposiela do Claude (predtým prázdna správa Claude zlyhala). Neúspešný pokus neprekryje hotový prepis toho istého diktátu a pri novom pokuse sa staré chybné prepisy odstránia. Stĺpec Prepis má tooltip s textom chyby. Pri diktáte s hotovým prepisom sa ✨ Prepísať cez AI pred novým prepisom opýta. Ručný prepis začína s nadpismi častí podľa šablóny. Počet v „Čaká na prepis“ sa počíta rýchlo z názvov súborov.
- **0.8.8 – tlačidlá mikrofónu RM-4110N**: nový RecMic II od OM System hlási kód výrobcu 33A2 (nie starý Olympus 07B4), preto ho program nenašiel a „Naučiť“ boli neaktívne. Profil Olympus/OM teraz berie oba kódy. Pri učení a za behu sa počúvajú všetky HID rozhrania mikrofónu naraz a pri naučení sa zapamätá rozhranie, z ktorého tlačidlo prišlo. V Nastaveniach → Zariadenie pribudol „Zoznam HID zariadení (diagnostika)“. Staré naučené nastavenia fungujú ďalej.
- **0.8.9 – nastavenie tlačidiel mikrofónu ako v ODMS**: Nastavenia → Zariadenie ukazujú tlačidlá RecMic (REC, STOP, PLAY, REW, FF, NEW, I, F1 až F4) a pri každom rozbaľovací zoznam funkcie. Stlačené tlačidlo sa v zozname rozsvieti a samo sa rozpozná; ak nie, „Zistiť“ ho naučí. „Predvolené funkcie“: REC nahrávať, STOP stop, PLAY prehrať, REW a FF pretáčanie, NEW nový diktát, I index, F4 ukončiť diktát (nová akcia, ako F3 / Ukončiť diktát).
- **0.8.10 – RM-4110N predvolené a jedno tlačidlo Ukončiť diktát**: pre OM System RecMic II RM-4110N sú tlačidlá REC, STOP, PLAY, REW, FF, NEW a F4 predvolene namapované (po zapojení fungujú bez učenia; v Nastaveniach je tlačidlo „Predvolené pre RM-4110N“). Tlačidlá „Hotové“ a „Ukončiť diktát“ sú zlúčené do jedného: počas nahrávania ukončí a uloží diktát do zvoleného cieľa, mimo nahrávania presunie vybrané diktáty do cieľa. Ctrl+Alt+F3 a F4 na mikrofóne vždy len ukončia nahrávanie. Mini prehrávač má už len „Ukončiť diktát“, ktoré uloží diktát a prepne na veľké okno.
- **0.8.11 – NEW na mikrofóne a poloha v mini prehrávači**: tlačidlo NEW na mikrofóne otvorí mini prehrávač s prázdnym novým diktátom na začiatku a nenahráva; nahrávanie začne až REC (živý prepis sa spustí tiež pri prvom REC). Ak sa nič nenahrá a diktát sa ukončí, prázdny diktát sa zahodí. Tlačidlo „● Nový diktát“ a Ctrl+Alt+F1 nahrávajú hneď ako predtým. Mini prehrávač má pás polohy v nahrávke (zelená = nahrané, červený kurzor = kde som, oranžové čiarky = značky; klik na pás skočí na miesto mimo nahrávania) a hrubší pásik hlasitosti.
- **0.8.12 – mikrofón podľa názvu a popis HID správ**: vstupný mikrofón sa ukladá podľa **názvu** (číslo zariadenia sa vo Windows mení po pripojení iných zariadení a nahrávalo sa potom z iného mikrofónu); ak sa mikrofón nenájde, program to oznámi. Mini prehrávač pri nahrávaní ukazuje, z ktorého mikrofónu sa nahráva (🎙). V Nastaveniach → Zariadenie → Zoznam HID pribudlo tlačidlo „Zobraziť popis správ mikrofónu“: len číta report descriptor každého rozhrania (vstupy, výstupy, feature), aby sa zistilo, či má mikrofón výstupnú správu pre LED nahrávania.
- **Zatiaľ nie je**: NEWTON Dictate (je vo Via.Scripta, doplní sa po overení rozhrania), dávkový prepis Azure (lacnejší), kontrola pravopisu v editore, napojenie na `ViaScripta.Core` (Via.Verba ostáva na .NET 8).

## Verzie

- **0.6.5 = záchranná verzia** (posledná bez AI): vydanie https://github.com/XXELAJKY/verba/releases/tag/v0.6.5, kód vo vetve `zachranna-0.6.5`. Ak by verzia 0.8.x AI nefungovala, vráťte sa k nej.
- **Od 0.8.0 AI** sa dopĺňa AI. Číslo je v `Directory.Build.props` (`VersionPrefix` 0.8.x, `VersionSuffix` AI); súbory sa volajú napr. `ViaVerba-0.8.0-AI-setup.exe`, v programe sa zobrazuje „v0.8.0 AI“.

## 0.8.13: automatické aktualizácie, AI sa neponúka, keď nie je nastavená
- **Aktualizácie z GitHubu.** Program po spustení (po 60 s) a potom každé 4 hodiny stiahne súbor `latest.json` z posledného vydania (`releases/latest/download/latest.json`), porovná číslo verzie a ak je novšia, na pozadí stiahne inštalátor a overí jeho SHA-256. V stavovom riadku sa objaví „⬇ Nová verzia … · Nainštalovať“. Po potvrdení sa program zavrie, inštalátor sa spustí ticho (`/SILENT`, pre všetkých alebo len pre aktuálneho používateľa podľa miesta inštalácie) a program sa sám znova spustí. Diktáty a nastavenia ostávajú. Počas diktovania sa neinštaluje.
- Prenosná verzia (ZIP) sa sama neinštaluje, len upozorní s odkazom na stránku vydaní.
- Okno Autor → Aktualizácie: tlačidlo „Skontrolovať aktualizácie“ a prepínač automatickej kontroly (`CheckUpdates`). Kontrola len stiahne verejný súbor, nič o používateľovi sa neodosiela. Adresa inštalátora sa prijme len z vydaní tohto repozitára cez HTTPS.
- Zostavenie (`build.yml`) pridáva k vydaniu `latest.json` (verzia, adresa, SHA-256). Inštalátor má pri tichej aktualizácii (`/VVRESTART=1`) krok, ktorý program znova spustí.
- Prvú verziu s aktualizáciami (0.8.13) treba nainštalovať ručne, ďalšie si program prinesie sám.
- **AI sa neponúka, keď nie je nastavená.** Bez overenej služby AI zmizne delená šípka „Nový diktát ▾“, pás AI, „✨ Nastaviť prepis a AI…“, „✨ Prepísať cez AI“ v ponuke, v karte Prepis „✨ Prepísať cez AI ▾“, „Opraviť znova cez AI“ a karta „Opravy AI“ (ostane len pri prepise, ktorý už opravy z AI má). Nastavenia → AI ostávajú, tam sa AI zapína.
