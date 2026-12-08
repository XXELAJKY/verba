# Via.Verba 0.8.x AI – návrh (prototyp)

Zosúladené s handoffom Via.Scripta (AI 1, AI 2, Dávka): rovnaké kódy služieb (`newton`, `azure`, `whisper`, `wlocal`, kombá `+claude`), len overené služby, anonymizácia predvolene zapnutá, schvaľovanie opráv, kľúče spoločné s Via.Scripta (`%LOCALAPPDATA%\ViaScripta\ai-keys.dat`, DPAPI), adresáre `01_Nahravky_WAV`, `02_Hotove_Prepisy`, `03_Rozpracovane`.

## Režimy diktovania (šípka ▾ pri tlačidle Nový diktát)
Druh diktátu sa vyberá v rozbaľovacej ponuke tlačidla Nový diktát; tlačidlo ukazuje zvolený druh (● Nový diktát / ● Diktát + AI / ● Diktát → AI, AI fialovo). Kombinácia služieb (napr. Azure + Claude) sa volí v páse Autor.

1. **Klasický** – ako doteraz.
2. **Nahrať + AI** – po Ukončiť diktát: prepis (zvolené kombo) → anonymizácia → Claude → editor so schválením opráv.
   - **1a Dávka** – viac nahrávok naraz: služba/kombo, režim Hneď / Lacnejšie (Claude Message Batches), súbežnosť, odhad ceny, fronta prepis → anonymizácia → oprava → kontrola.
3. **Priamo cez AI** – živý prepis počas diktovania (Azure Speech real-time, sk-SK, swedencentral); po ukončení oprava Claude nad hotovým textom rovnakým promptom → editor. Nová vec, v jadre Via.Scripta zatiaľ nie je.

## Karta Prepis (namiesto vyskakovacieho okna)
- Druhá karta aplikácie vedľa Diktovanie: vľavo fronta prepisov na kontrolu, v strede editor, vpravo panely Opravy AI / Normálne nálezy / Časti.
- Kompaktné prehrávanie nahrávky nad editorom: ⏮ ◀◀ ▶ ▶▶, posuvník, rýchlosť, návrat o 2 s po pauze, „sledovať text“ (zvýrazní časť, ktorá hrá), F9, pedál a tlačidlá mikrofónu.
- Rich editor: späť/znova, štýl odseku, písmo, veľkosť, B/I/U/S, horný a dolný index, farba a zvýraznenie, zarovnanie, odrážky a číslovanie, odsadenie, tabuľka (merania), symboly, hľadať a nahradiť (Ctrl+H), vymazať formát, kontrola pravopisu, lupa.
- Normálne nálezy: knižnica predvolených textov podľa modality (RTG, CT, MR, USG) s [poliami] na doplnenie; vloženie na miesto kurzora, Tab skáče na ďalšie pole. Spravujú sa v Nastaveniach → Šablóny a slovník.

## Editor prepisu (RTF)
- Text rozdelený do častí šablóny (štruktúrovaný výstup `sections[title,text]`), zmeny od AI zvýraznené, panel „Návrh opráv AI“ (`changes[type,original,corrected]`) s prijatím/zamietnutím po jednej aj všetkých.
- Formátovanie (B/I/U, nadpis, zoznam, písmo), prehranie nahrávky.
- Uložiť rozpracované → `03_Rozpracovane` (RTF), Hotové → `02_Hotove_Prepisy` (`Priezvisko_Meno.docx`), export RTF a Word.

## Odovzdanie textu do NIS
- V editore **⇥ Do NIS**: editor sa skryje, objaví sa pruh vždy navrchu. Používateľ klikne do poľa v NIS (alebo v inom programe) a stlačí **Ctrl+Alt+V** (globálna skratka) – text sa vloží tam, kde je kurzor.
- **Po častiach** (každé stlačenie vloží ďalšiu časť šablóny, Späť o časť) alebo **celý text naraz**; voliteľne **Tab medzi časťami** – jedným stlačením vyplní celý formulár, ak poradie polí sedí.
- Spôsob: **schránka + Ctrl+V** (rýchle, pôvodná schránka sa obnoví) alebo **písanie znak po znaku** (SendInput Unicode) pre polia, ktoré vkladanie blokujú. Predvolene čistý text, voliteľne s nadpismi.
- Po Hotovo sa do histórie prepisu zapíše „Odovzdané do NIS“. Nastavenia v Integráciách.
- Neskôr: priame napojenie na NIS (napr. FONS) cez rozhranie, ak ho dodávateľ sprístupní.

## Šablóny, slovník, samoučenie
- Šablóny: názov, časti (jedna na riadok), platnosť pre autora / typ práce.
- Slovník pre Claude: výraz → správne / vysvetlenie (pribalí sa k promptu).
- Samoučenie: opravy po AI sa zaznamenajú, opakované sa navrhnú do slovníka; nič bez schválenia.
- Plánované: Claude vyplní priamo pripravené šablóny Word (polia/záložky).

## Nastavenia → AI
Stav služieb Nenastavené / Neoverené / Overené + test, model Claude (Opus 5.5 predvolený, Sonnet, Haiku), skrytie kombinácií, GDPR (anonymizácia, cloud len EÚ; Whisper API a Amazon – overiť DPA).

## Stav v programe (0.8.0 AI)
Naprogramované podľa prototypu: delené tlačidlo Nový diktát (3 druhy), živý prepis Azure Speech, prepis po ukončení, pás AI (✨ Prepis, ✨ Dávka), dávka Hneď / Lacnejšie (Message Batches), karta Prepis (fronta, prehrávanie, rich editor, Opravy AI, Normálne nálezy, Časti, Pôvodný), Hotové → .docx, export RTF / Word, odovzdanie do NIS (Ctrl+Alt+V), Nastavenia → AI, Šablóny a slovník, samoučenie, Whisper v PC (inštalácia modelu, GPU súčasti na požiadanie, test rýchlosti), voľba služby priamo v ponuke Nový diktát, živý prepis aj cez Whisper v PC po úsekoch (0.8.2).

Rozhodnutia pri programovaní (dajú sa zmeniť):
- Via.Verba zostáva na .NET 8 s vlastnou AI vrstvou v `ViaVerba.Core/Ai`, ktorá kopíruje názvy a tvar z Via.Scripta (kódy služieb, `AiSettings`, prompt so `<sablona>` a `<prepis>`, schéma `sections` / `changes`, adresáre 02 a 03). Pri zlúčení sa nahradí `ViaScripta.Core`.
- Kľúče sú v `%LOCALAPPDATA%\ViaVerba\ai-keys.dat` (DPAPI). Súbor Via.Scripta sa zámerne nemení, kým nepoznáme jeho presný formát.
- Systémový prompt je vlastný (zdroják Via.Scripta nemáme); pri zlúčení prevziať `AiCorrectionPrompt.System`.
- Živý prepis: Azure Speech real-time (Speech SDK), lebo kľúč Azure už je potrebný na prepis súborov.
- Pacient sa zadáva v karte Prepis (anonymizácia, názov súboru). Rodné čísla sa anonymizujú vždy, aj bez mena.

## Otvorené
- Napojenie na `ViaScripta.Core` (net10.0) – Via.Verba je net8.0: buď prejsť na .NET 10, alebo spoločnú knižnicu (zatiaľ vlastná vrstva so zhodnými názvami).
- Živý prepis (streaming): v programe je Azure real-time; Amazon Transcribe alebo lokálny Whisper po úsekoch ako ďalšia možnosť.
- NEWTON Dictate vo Via.Verba; kontrola pravopisu (slovenský slovník) v editore; prvý test na Windows s reálnymi kľúčmi.
- Zápis do change logu Via.Scripta s označením „· Diktovanie“.
