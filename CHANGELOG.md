# Istorija verzija / Build history

## [1.3.1] - 2026-12-27
- Ispravljeni su pokvareni prevodi u srpskom i engleskom resursnom fajlu (100 srpskih i 15 engleskih vrednosti) koji su na ekranima Dostignuća, Vodič kroz igru, Nova partija, u hintovima partije, ažuriranjima i pojedinim greškama prikazivali box znakove umesto slova i interpunkcije. Nemački prevodi nisu bili pogođeni.
- Popravljeno je odsecanje teksta na karticama „Vodič kroz igru“ i „Napredak“ u glavnom meniju: kartice sada imaju automatsku visinu, minimalnu visinu i prelamanje teksta, uključujući duže nemačke stringove.
- Dodati su testovi koji odbijaju CP437/UTF-8 mojibake i nedozvoljene kodne tačke u izvornim i kompajliranim resursima za srpski, engleski i nemački jezik.
- Verzija je podignuta na 1.3.1; izdanje 1.3.0 ostaje nepromenjeno.
- Kompatibilnost: LAN protokol ostaje v4; za LAN igru su potrebni 1.3.0 ili noviji na oba uređaja, a stariji v3 klijenti se odbijaju.

## [1.3.0] - 2026-12-27
- **Napredak:** dodato je 16 lokalnih dostignuća (prva partija, Jamb, ručni Jamb, 60+ bonus, Max–Min bonus, Kenta, pobede protiv Normal/Hard/Expert/Master bota, partija za četiri igrača, 10 kolona, 5 kockica, LAN partija i 10/100 partija) i lista rekorda po igraču. Dostignuća su zajednička za profil i ostaju sačuvana kada se obriše istorija partija.
- **Vodič kroz igru:** novi ekran sa šest kratkih koraka objašnjava cilj, bacanje, zadržavanje, upis, kolone i bonuse; dostupan je iz glavnog menija.
- **Lokalne partije za 3 i 4 igrača:** pored 2 igrača, u lokalnoj partiji sada se može igrati sa 3 ili 4 igrača. Prikazuje se aktivni list, tabela plasmana i rezultati svih igrača na kraju partije. Partije protiv bota i LAN ostaju za dva igrača.
- **Rang lista:** zadržani su tabovi po broju kolona (4–10), a dodati su filteri po broju kockica (5/6) i režimu (sam, lokalno, bot, LAN), statistika (ukupno partija, skor protiv bota, prosek, najbolji rezultat) i rekordi igrača. Rezultati se čuvaju odvojeno po varijanti, broju kockica i režimu.
- **LAN igra (protokol v4):** TLS veza sa efemernim sertifikatom, PIN vezan za sertifikat domaćina i verifikacioni kod kada PIN nije postavljen. Dodati su zaštita od previše PIN pokušaja (5 pokušaja/30 s po adresi), ograničen broj paralelnih handshake-ova (8), stabilni kodovi grešaka, pregled rezultata (`PreviewScore`), zahtev za revanš koji mora odgovarati aktuelnoj partiji, automatsko pronalaženje domaćina na mreži (UDP port 47777) i sigurno ponovno povezivanje tokenom. Posle prekida veze bezbedni zahtevi se ponavljaju, a izmene se ne šalju dvaput i prikazuju se kao neizvestan ishod uz osveženo stanje. LAN zahteva 1.3.0 na oba uređaja.
- **Ažuriranja:** ručna provera u Pomoći uvek radi, a automatska provera pri pokretanju je opciona i podrazumevano isključena u Podešavanjima. Preuzimanje prihvata samo HTTPS adrese sa tačno navedenih GitHub domena, obavezan `sha256` digest od 64 heksadecimalna znaka, ručno proverava svako preusmeravanje i ograničeno je na 256 MB pre installa sa `--restart`.
- **Podešavanja:** fajl podešavanja sada ima broj šeme, čuva `.bak` kopiju i pri oštećenju se automatski oporavlja ili bezbedno vraća na podrazumevane vrednosti uz obaveštenje pri pokretanju. Uklonjeno je zastarelo podešavanje za FPS animacija i dodata je tema **Visoki kontrast** (osam tema ukupno).
- **Lokalizacija:** srpski, engleski i nemački prevodi pokrivaju iste ključeve i placeholdere, uključujući nove ekrane, greške, LAN i podešavanja. Formatiranje brojeva prati izabrani jezik.
- **Baza i stabilnost:** nova migracija dodaje metapodatke rang liste i istoriju partija, čisti duplikate i uvodi jedinstveni indeks po partiji i igraču. Završavanje partije je pouzdanije (ponovni pokušaj upisa na sledećem učitavanju), imena igrača se dosledno proveravaju (najviše 32 znaka, bez kontrolnih znakova, jedinstvena u partiji), a učitavanje oštećenih snimaka je ojačano.
- **Ispravke i kvalitet:** ispravljeni su mojibake znakovi u dokumentaciji i opisu kolone; interfejs partije je premešten na jedan ViewModel bez dupliranja logike. Release donosi CycloneDX SBOM (`sbom.cdx.json`), SHA-256 zapise i build provenance attestation za installer, prenosivu verziju i SBOM. CI proverava formatiranje, ranjivosti NuGet paketa, usklađenost EF migracija i pokrivenost linija od najmanje 85%.
- **Licenca:** projekat je od ove verzije pod GNU GPL v3.0 ili novijom (`GPL-3.0-or-later`). Ranije objavljene verzije ostaju pod MIT licencom.

## [1.2.6] - 2026-12-15
- `MainWindow` je prebačen na `MainWindowViewModel` (navigacija/breadcrumb, fullscreen stanje i update dugme/proces).
- Dodat je nemački jezik (`Strings.de.resx`, `AppLanguage.German`) i izbor jezika u podešavanjima.
- LAN bez PIN-a sada prikazuje kratak verifikacioni kod hosta koji gost potvrđuje pre povezivanja (zaštita od MITM-a i kada PIN nije podešen).
- Popravljeno je očuvanje UTF-8 BOM-a u PowerShell skriptama sa srpskim prevodima (sprečava mojibake u E2E testovima).
- Winget PR za 1.2.5 je poslat: https://github.com/microsoft/winget-pkgs/pull/506931
- Baseline screenshotovi su osveženi nakon dodavanja nemačkog jezika.

## [1.2.5] - 2026-12-15
- LAN PIN sada kriptografski vezuje TLS sertifikat hosta (HMAC-SHA256 preko SHA-256 sertifikata u Welcome poruci), pa klijent koji zna PIN odbija MITM zamenu sertifikata; protokol je verzije 3.
- Dodat je automatski visual regression: `tools/wpf-visual-regression.ps1` poredi sveže screenshotove sa baseline-om uz toleranciju i pokrece se u CI-ju; baseline screenshotovi su regenerisani.
- `GameView` je sada na `GameViewModel`-u: stanje partije, busy guard, dostupni potezi, LAN poll brojači, klasifikacija poteza (local/remote/bot) i svi pozivi `IGameService`-a su u ViewModelu; View zadržava render, animacije, bot pacing i popup-e.
- LAN host sada piše strukturirani JSONL log (`logs/lan.jsonl`) sa `RequestId` korelacijom, metodom, ishodom i trajanjem svakog zahteva.
- Dodati su performance regresioni testovi za cold start + prvi potez i odluku Normal bota.
- Stryker pragovi su podignuti na break 70% / low 80% / high 90%.
- Release workflow sada objavljuje i portable `Yamb.exe` pored `YambSetup.exe`; winget manifesti za 1.2.4 su generisani u `packaging/winget`.
- Nastavljen je MVVM refaktor: `NewGameViewModel` sada drži korake, izbor režima, imena igrača, varijantu, LAN ulogu/adresu/PIN i validaciju; `SettingsViewModel` drži sva podešavanja, safe mode i custom paletu sa kontrast upozorenjem; `HelpViewModel` drži pretragu, navigaciju stranicama i ceo update flow (provera, preuzimanje, progres i greške). Pogledi su svedeni na UI sync/render, uz nove jedinične testove.
- Dodat je izvoz i uvoz sačuvanih partija u JSON backup fajl (`SavedGamesBackup`, verzija formata 1) sa dugmadima Export/Import na ekranu sačuvanih partija; uvoz validira format i oštećene partije.
- Dodato je dugme „Uključi safe mode“ u podešavanjima koje jednim klikom isključuje animacije i zvuk.
- Popravljen auto-update: `UpdateInstaller` sada zatvara preuzeti fajl pre `File.Move`-a, pa preuzimanje i provera SHA-256 digest-a rade na Windowsu bez `IOException` greske.

## [1.2.4] - 2026-12-15
- Dodato je self-signed code signing podesavanje: `tools/new-selfsigned-cert.ps1` pravi sertifikat i javni `.cer`, `build-release.ps1` potpisuje preko `signtool`-a ili PowerShell fallback-a (`Set-AuthenticodeSignature`) kada `signtool` nije instaliran; GitHub release workflow sada potpisuje installer preko self-signed PFX secrets.
- Repozitorijum je preimenovan u `Gligorijes/Yamb`; azurirani su linkovi, README, winget skripta i URL za proveru azuriranja.
- LAN saobracaj je sada sifrovan TLS-om (efemerni self-signed sertifikat hosta), protokol je verzije 2; gost se automatski ponovo povezuje pomocu reconnect tokena, a host prihvata rejoin bez novog PIN-a/potvrde.
- Dodat je pravi in-app auto-update: preuzimanje `YambSetup.exe` sa GitHub izdanja, provera SHA-256 digest-a kada ga GitHub objavi, potvrda pre instalacije; instalater saceka da se stari proces zatvori (`--wait-pid`) i ponovo pokrene Yamb (`--restart`).
- Uveden je lagani MVVM sloj (`ObservableObject`, `LeaderboardViewModel`) i prvi ekran (rang lista) je prebacen na ViewModel sa jedinicnim testovima.
- Sacuvane partije sada cuvaju pun `GameRuleset` i `RulesVersion`, pa promena pravila u buducim verzijama ne menja stare partije; stariji snimci bez pravila se i dalje ucitavaju i normalizuju.
- Bot experience fajl sada cuva verziju formata i verziju modela (`ModelVersion`); stariji v3 fajlovi se ucitavaju, a fajl iz novije verzije se ne prepisuje.
- Custom theme editor prikazuje upozorenje kada kontrast teksta ili akcenta padne ispod WCAG AA praga.
- `GameService` sada zakljucava samo partiju koja se menja (per-game lock) umesto jednog globalnog semafora za sve partije.
- Bot indikator razmisljanja sada prikazuje izabranu tezinu bota, a LAN timeout-i i limiti su centralizovani u `LanProtocol`.
- Dodati su iscrpni testovi za sve kombinacije kockica (5 i 6) i sve podskupove popunjenih polja u kolonama.
- Podignuti su `Microsoft.Extensions.*` paketi sa 11.0.0 na 11.0.1, cime je otklonjena visoka ranjivost tranzitivnog paketa `System.Text.Json` 11.0.0.
- CI sada pokrece NuGet vulnerability audit (`tools/check-vulnerable-packages.ps1`) na svakom push-u i pull request-u.
- Popravljen je nedostajuci `OutlineBtn` stil zbog kog je otvaranje nove partije pucalo na udaljenoj grani.
- LAN veza sada ima heartbeat (Ping svakih 5 s), ogranicenje velicine poruka na 1 MB, odbijanje nevalidnih enum vrednosti i predugackih ID-jeva/imenja, rate limit i jasniju poruku pri prekidu veze; dodat je i savet za Windows Firewall u LAN uputstvu.
- Dodati su WPF testovi za LAN protokol i host validaciju, kao i dodatni testovi za pravila sa 5 kockica.
- Dodata je petokolonska varijanta table, pa izbor sada pokriva sve veličine od 4 do 10 kolona.
- Konzolni režim protiv bota sada traži dva igrača (čovek + bot) i više ne pada pri pokretanju; numerički izbor tabele više ne tumači broj kao nepostojeću enum vrednost.
- U tabeli su sada klikabilna samo legalna polja; najava je i dalje dostupna posle prvog bacanja.
- Help tekst objašnjava da varijante sa manje kolona preskaču kolone kojih nema.
- Lokalna telemetrija je jasno označena kao lokalna, a ne anonimna.
- Rang lista je razdvojena po broju kolona (4–10), sa zasebnim tabovima u WPF-u i migracijom postojećih rezultata u grupu za 7 kolona; ekran posle partije otvara tabelu za upravo odigrani broj kolona.
- Bot sada u svakom čvoru razmatra i „upiši sada”, uklonjena je opcija „zadrži sve kockice”, ispravljeni su obračun preostalih poteza, Max–Min potencijal jedinica, sigurnost zadržavanja kockica i keširanje plana po potezu.
- Najava razmatra sve kandidate umesto fiksnog top-7 spiska i fiksnog praga.
- Dodati su nivoi težine bota (Normal, Hard, Expert, Master); Expert i Master koriste egzaktne ishode na korenu, full-game rollout simulator i sve kandidate za najavu, a Master ima budžet 1500 ms i više kandidata/rollouta.
- Rollout politika vrednuje bonuse (gornja sekcija, Max–Min), a svi kandidati u istom krugu dele isti tok kockica.
- Bot za poslednji potez računa tačan finalni skor; dodat je `BotAdvisor.AuditMove` i benchmark opcije `--audit-every` / `--audit-budget` za regret audit i analizu poteza u izgubljenim partijama.
- Dodat je `Yamb.Bot.Benchmark` (deterministički `--seed`, `--fixed-rollouts`, izlazni direktorijum) i `Yamb.Bot.Trainer` za offline self-play treniranje lokalnog iskustva bota.
- Konzola sada podrazumevano koristi istu `%LOCALAPPDATA%\Yamb` bazu kao WPF.
- Lokalizacija je prebačena sa ručnog C# dictionary-ja na `.resx` resurse (`Strings.resx` i `Strings.en.resx`).
- DI kontejneri u WPF i konzoli validiraju scope i build (`ValidateOnBuild`, `ValidateScopes`).
- Bot self-play test koristi fiksni seed, a vremenski pragovi u rollout testovima su ublaženi.


## [1.2.3] - 2026-12-07
- Uklonjen slajder za FPS animacija; animacije uvek rade glatko na maksimalnoj brzini.

## [1.2.2] - 2026-12-04
- Instalater je redizajniran u tamnu temu sa zaglavljem inspirisanim igrom: pet kockica, naziv "Yamb", opis "Balkanska igra kockicama" i verzija na jednom mestu.
- Pre instalacije sada se bira jezik instalatera (srpski ili engleski).
- Dodat je jasan izbor instalacionog foldera sa dugmetom "Promeni...", precica na Desktopu i opcija da se Yamb odmah pokrene posle instalacije.
- Status instalacije i uklanjanja se sada prikazuje unutar prozora, umesto u odvojenim porukama.
- Dugme "Zatvori" sada ispravno zatvara instalater; `Esc` radi isto, a `Enter` pokrece instalaciju.
- Uklanjanje vise ne prikazuje dodatnu poruku o uspehu jer je rezultat vidljiv u prozoru.
- Dodat je updater u aplikaciji (bez sopstvenog servera): pozadinska provera GitHub izdanja i dugme "Ažuriraj" pored verzije kada postoji nova verzija.
- Dodat je LAN multiplayer MVP (dva računara na istoj mreži): domaćin kreira partiju, gost se pridružuje preko IP:port adrese, potezi se sinhronizuju preko hosta.

## [1.2.1] - 2026-12-04
- Kockice sada imaju kraće i kontrolisanije bacanje: kratak pad, blago rasipanje i tumbanje, mali odskok i suptilan 3D gradijent na površini.
- Dodati su tihi, umirujući zvučni efekti za bacanje, zadržavanje kockice, upis rezultata, Jamb, pobedu i poraz; zvuk se može isključiti u podešavanjima.
- Dodata je `tools/bump-version.ps1` komanda koja jednim potezom menja verziju u oba projekta, `app.manifest`-u, `BuildInfo` fallback-u, testovima, E2E skripti, `build-release.ps1`, README-u, release dokumentaciji i CHANGELOG-u.
- Release workflow sada proverava verziju i u installer projektu, `app.manifest`-u i `BuildInfo` fallback-u, ne samo u WPF projektu.
- `build` broj u objavljenim installerima sada dolazi iz GitHub Actions run broja umesto da uvek bude `1`.
- `build-release.ps1` podržava potpisivanje sertifikatom iz Windows store-a preko `YAMB_SIGNING_THUMBPRINT` i proverava da je potpis validan posle potpisivanja.
- Dodata je `tools/check-signing.ps1` skripta za pregled dostupnih code-signing sertifikata i proveru potpisa artifacts fajlova.
- Uključeni su .NET analizeri i build tretira upozorenja kao greške (NuGet audit upozorenja ostaju upozorenja).
- Verzije NuGet paketa su centralizovane u `Directory.Packages.props`, a Dependabot prati NuGet i GitHub Actions.
- Dodat je CodeQL workflow za C# bezbednosnu analizu na svaki push na `main`, pull request i nedeljno.
- Instalater sada podržava `--silent` bez eksplicitne putanje (instalira u podrazumevani per-user folder) i upisuje `QuietUninstallString` za tiho uklanjanje.
- Dodata je `tools/new-winget-manifest.ps1` skripta i `docs/WINGET.md` uputstvo za objavljivanje na winget.
- README sada ima „Install“ sekciju sa SmartScreen uputstvom, a `docs/UPGRADE_CHECKLIST.md` pokriva ručne provere nadogradnje i čistog Windowsa.
- Ažurirani su NuGet paketi i GitHub Actions preko Dependabota: Microsoft.Extensions `11.0.0`, test stack i SQLitePCLRaw `3.0.5`.

## [1.2.0] - 2026-12-03
- Aplikacija je prebačena sa .NET 8 (čija je LTS podrška istekla 10. novembra 2026) na **.NET 10 LTS**; svi projekti, testovi, instalater i CI sada ciljaju `net10.0` / `net10.0-windows`.
- Microsoft.Extensions i EF Core paketi su podignuti na `10.0.15`, a SDK je pinovan kroz `global.json`.
- Release workflow je sada tag-driven: svaki tag oblika `v<major>.<minor>.<patch>` sam pravi izdanje, proverava da se verzija poklapa sa projektom i kači samo `YambSetup.exe`. Ručno pokretanje prima tag kao ulaz.
- Workflow odbija da menja zamrznuti `v1.0.0` release i nikada ne kači prenosivi `Yamb.exe`.
- Tag `v1.1.0` je pomeren na commit sa kojeg je installer za to izdanje stvarno napravljen.
- Dodata je `docs/RELEASE.md` sa procedurom izdanja i uputstvom za potpisivanje (PFX ili Azure Trusted Signing).
- Ispravljeno je da release workflow ispravno pronađe `dotnet` na CI runneru kada je `DOTNET_ROOT` postavljen.
- E2E fullscreen provera više ne zahteva ćelije veće od 40 px na malim rezolucijama; provera čitljivosti se izvodi na desktopima od 1600×900 i većim.

## [1.1.0] - 2026-12-03
- Verzija je podignuta na `1.1.0` i prikazuje se u „Pomoć → O aplikaciji”; novo izdanje nosi samo `YambSetup.exe`, dok `v1.0.0` ostaje netaknut.
- Redizajniran je WPF interfejs: novi shell sa levom navigacionom trakom, ujednačena zaglavlja i kartice na svim ekranima, osveženi meni, podešavanja, pomoć, rezultati, sačuvane partije i ekran partije, uz očuvane tokove i UIA identifikatore.
- Ispravljeno je da se sadržaj menija sekao preko navigacione trake, kao i da je skrovita traka u celom ekranu i dalje ostavljala prazan prostor.
- Uklonjene su dekorativne pilule i prateći tekst iz menija i zaglavlja partije; navigaciona traka sada ostaje vidljiva u celom ekranu, a sadržaj se širi sa prozorom.
- Dodata je kartica „Podrška razvoju” u podešavanjima sa dugmetom ka Ko-fi stranici; donacije su opcione i ne utiču na sadržaj igre.
- README sada opisuje kako se može podržati razvoj projekta.
- Ikone su preimenovane u `assets/icons` radi dosledne strukture projekta.
- Ažurirani su EF Core i SQLitePCLRaw paketi na zakrpljene verzije (`8.0.34`, odnosno `2.1.14`) zbog CVE-2025-6965.
- Neočekivane greške se sada upisuju u `%LOCALAPPDATA%\Yamb\logs\crash.log` i prikazuju u dijalogu sa detaljima koji se mogu kopirati; ništa se ne šalje automatski.
- Samo jedna igra može da radi po direktorijumu podataka: pokretanje druge kopije fokusira već otvoren prozor. E2E i snimci koriste izdvojeni direktorijum, pa ne smetaju pokrenutoj igri.
- Dodata je Per-MonitorV2 svest o DPI-ju, tako da interfejs ostaje oštar na monitorima sa različitim skaliranjem.
- Dodata je opcija „Smanji animacije” u podešavanjima; kada je uključena, animacije se preskaču i odmah se prikazuje konačno stanje.
- Dodata je opciona provera ažuriranja u Pomoći, putem javnog GitHub Releases API-ja; provera se pokreće samo na zahtev i ne šalje podatke igre.
- Telemetrija se sada skraćuje u serijama umesto prepisivanja cele datoteke posle svakog događaja.
- Instaler sada ostavlja kopiju sebe u instalacionom direktorijumu, pa uninstall radi i kada se preuzeti `YambSetup.exe` obriše; veličina uninstall unosa se računa od stvarnih fajlova.
- `build-release.ps1` ima opciono potpisivanje koda ako je sertifikat dostupan; bez njega build ostaje nepoptisan i SmartScreen može upozoriti pri prvom pokretanju.
- Workflow za izdanje objavljuje `v1.1.0` sa samo `YambSetup.exe` assetom; prethodni `v1.0.0` release, tag, naslov, napomene i datum ostaju nepromenjeni.
- Dodati su WPF unit testovi za čiste pomoćne klase, uz zadržan prag pokrivenosti; konzolni front end je označen kao nasleđeni developerski alat.
- Snimci u `docs/screenshots` regenerisani su sa novim podešavanjima, uključujući karticu podrške.

## [1.0.0] - 2026-11-30
- Sprečeno je da poslednji potez ostane bez legalnog polja: zadržavanje kockica se odbija kada bi zaključalo jedino otvorenu Ručnu kolonu, a stari snimci se oporavljaju otpuštanjem zadržanih kockica na trećem bacanju — u domenu, WPF interfejsu i konzolnom/WPF botu.
- Pomoć sada ispravno navodi `Min = 30` i opisuje i 5- i 6-kockične igre; test podaci više ne koriste zastareli `Min = 5`.
- Ispravljena je greška u pomoći: teorijski maksimum za Ful je 58, ne 48, i pravilo Ručne kolone sada tačno opisuje poslednje bacanje bez zadržanih kockica.
- Dodat je integracioni test koji odigra celu partiju za svih šest varijanti tabele i 5/6 kockica.
- Snimci partija se sada validiraju pri učitavanju; oštećena partija javlja jasnu poruku umesto pada.
- Kraj igre se upisuje samo jednom u tabelu rezultata i ne može se ponovo upisati rezultat posle završetka.
- Dodate su EF migracije i zaključavanje istovremenih izmena partije i leaderboarda.
- FPS slider sada stvarno utiče na trajanje bacanja; broj bacanja se čita iz pravila, ne iz UI konstante.
- E2E testovi koriste izdvojeni direktorijum podataka i sada se pokreću u CI-ju; prozor se može menjati veličine.
- Dodati su ikona aplikacije, `LICENSE`, `CONTRIBUTING` i issue templateovi.
- Botovo iskustvo sada razlikuje tačno popunjene redove i daje veći kredit kasnijim odlukama u partiji.
- Analitika i domenski događaji više nisu no-op: upisuju se u lokalne JSONL datoteke, a `CellFilledEvent` se sada zaista pokreće pri upisu polja.
- Pravi EF Core migracije zamenjuju ručni SQL runner; postojeće baze se označavaju kao bazna migracija bez gubitka podataka.
- Konzolni front end sada koristi ista pravila i bot savetnika kao WPF: podržava sve varijante tabele, 5/6 kockica, režim protiv bota i dinamički prikaz kolona.
- `GameView.xaml.cs` i `BotAdvisor.cs` su razbijeni na parcijalne fajlove po odgovornosti (raspored, ažuriranja, evaluacija, ishodi bacanja, plan).
- CI ima obavezni prag pokrivenosti od 80% linija i nedeljno/ručno Stryker mutation testiranje domena.
- Dodato je 5 novih testova za telemetriju, objavljivanje događaja i EF migracije.
- Podrazumevana tema je sada neutralna svetla (bela i svetloplava), a tamna tema koristi tamnoplavu i belu; uklonjeni su glow i teške senke, a boje kockica su zadržane.
- Dodata je „Prilagođeno” tema sa editorom boja: pozadina, površine, akcent, tekst i šest boja kockica, sa hex unosom, brzim uzorcima i trenutnim pregledom; paleta se čuva u `settings.json`.
- Ispravljen je maksimum za kolonu Minimum: umesto pogrešnih 5 sada iznosi 30, pa se i snimci partija više ne klempe na 5.
- Bot sada uzorkuje ishode bacanja bez pristrasnosti: retki Yamb i kente se više ne precenjuju desetostruko pri proceni držanja i završavanja poteza.
- Bot sada procenjuje sve podskupove kockica za zadržavanje i bira ``stop`` naspram ``roll`` poređenjem očekivanih vrednosti, umesto fiksnog „premium” praga.
- Bonus za gornju sekciju se računa od već skupljenih poena, hitnost kolona se meri brojem preostalih poteza, a pragovi se izvode iz pravila umesto hardkodovanih konstanti.
- Iskustvo bota je ograničeno na ±1.5 poena i primenjuje se samo nakon dovoljno uzoraka, da ne bi potisnulo jasno bolji potez; ključevi stanja su grublji pa se učenje zaista akumulira.
- Konzolni bot sada završava potez na trećem bacanju i koristi sveže dostupne poteze posle svakog bacanja.
- Dodat je `tools/build-release.ps1` koji pravi dva samostalna Windows x64 artefakta: prenosivi `Yamb.exe` i `YambSetup.exe` installer sa izborom direktorijuma, prečicama i uninstall unosom u registry.
- Instalacija i uklanjanje ne diraju `%LOCALAPPDATA%\Yamb`, pa se sačuvane partije, podešavanja i istorija zadržavaju.

## [1.0.0-alpha.11] - 2026-11-24
- Bot učenje je profesionalizovano: sada generalizuje slične pozicije umesto tačnih snimaka table, prati broj partija po naučenoj odluci i sve više veruje iskustvu kako se igra više partija.
- Bot sada uči i kada da završi potez, pored izbora poteza, zadržavanja kockica i najave; nagrada iz završene partije sada jače razlikuje pobedu i poraz.
- Dodat je slider za brzinu animacija u podešavanjima (24–999 fps, podrazumevano 165) koji se primenjuje na sve animacije i čuva se između pokretanja.

## [1.0.0-alpha.10] - 2026-11-20
- Bot sada odbija slabije kombinacije ako ima bolju alternativu: Minimum iznad 9, Maksimum ispod 26, Ful ispod 48 i rani Triling ispod 32 uzimaju se samo kada zaista nema boljeg poteza.
- Animacije sada rade sa željenom frekvencijom od 165 fps, uklonjeno je nepotrebno kašnjenje posle bacanja i senka na privremenim kockama, a kocke se ne rekonstruišu kad se nisu promenile.
- Smanjen je broj redundantnih `GetGameAsync` poziva oko bacanja kocaka i bot poteza.

## [1.0.0-alpha.9] - 2026-11-20
- Bot sada igra strategijski „grandmaster“: rano otvara ograničene kolone, čuva Slobodnu kolonu za kasniju fazu i kažnjava trošenje vrednih redova u pogrešnom trenutku.
- Bot sada cilja 60+ poena u svakoj brojnoj koloni za bonus od 30, prati projekciju ka tom cilju i agresivnije maksimizira razliku Maks–Min.
- Bot odmah upisuje jaku kentu dobijenu u prvom ili drugom bacanju, umesto da je rizikuje i pretori u slabiju kentu u trećem bacanju.
- Dodato je lagano učenje iz završenih partija protiv bota: odluke i ishod se čuvaju u `%LOCALAPPDATA%\Yamb\bot-experience.json` i koriste kao mala korekcija ocene poteza.

## [1.0.0-alpha.8] - 2026-11-20
- Bot sada znatno brže bira kocke za zadržavanje i najavu: pretraga je ograničena na najperspektivnije kombinacije, uz uzorkovanje ishoda bacanja i snažnije keširanje.
- Zadržana je strategija iz alpha.7: rekurzivno planiranje do poslednjeg bacanja, stvarne bonuse i dozvoljene najave.
- Dodata animirana indikacija „Bot razmišlja...“ u zaglavlju partije, vidljiva tokom svih bot poteza.
- Osveženi vizuelni detalji igre: zaobljenije dugmad i ćelije tabele, fokus okvir ćelija i suptilna animacija ulaska tabele.

## [1.0.0-alpha.7] - 2026-11-20
- Bot sada koristi rekurzivno planiranje do poslednjeg bacanja i bira držanje kockica prema očekivanom rezultatu cele runde.
- Bot pri oceni poteza računa stvarne bonuse, uključujući bonus za brojeve i kombinaciju Maks–Min.
- Ispravljeno: bot sada može da najavi red iz kolone Najava i ne razmatra nedozvoljene ćelije Maksimuma posle najave.
- Bot odluke se računaju u pozadini, sa keširanjem rezultata i otpornošću na neočekivane greške.

## [1.0.0-alpha.6] - 2026-11-18
- Unapređen bot: sada procenjuje sve kombinacije zadržavanja kockica i bira potez prema očekivanom rezultatu posle bacanja.
- Bot pažljivije bira najavu i prioritizuje redove koji isplaćuju u koloni Maksimum.
- Pregled poena sada se prikazuje i kada se ćelija dobije fokus, ne samo pri hoveru mišem.

## [1.0.0-alpha.5] - 2026-11-18
- Ispravljeno: brojna polja sada koriste najviše pet kockica, pa šest istih kockica ne može dati veći rezultat.
- Postojeće sačuvane partije sa pogrešnim brojem se pri učitavanju ispravljaju na najviše pet kockica.

## [1.0.0-alpha.4] - 2026-11-18
- Dodat režim igre protiv bota sa posebnom karticom pri izboru broja igrača.
- Bot baca kocke, bira kocke za zadržavanje i upisuje najbolji dostupni rezultat.
- Rezultati bota se ne računaju u rang listu.
- Ispravljeno sečenje teksta na karticama tema i režima igre.
- Unapređeni pregledi tema, animacije prelaza i animacija bacanja kockica.

## [1.0.0-alpha.3] - 2026-11-18
- Kompletan vizueli redizajn menija, podešavanja, igre, pomoći, sačuvanih partija i rang liste.
- Dodate teme Ponoć, Smaragd, Zalazak i Roze pored tamne i svetle teme.
- Nova mreža tema sa bojama, opisima, trenutnom primenom i lokalizovanim nazivima.
- Unapređeni globalni stilovi: gradijenti, senke, hover efekti, skrolbari i ambijentalni sjaj.
- Osveženi dokazi o verziji, snimci ekrana i automatizovane provere za šest tema.

## [1.0.0-alpha.2] - 2026-11-16
- Najava se posle trećeg bacanja potvrđuje ručno, bez automatskog upisa.
- Rang lista prikazuje 50 rezultata i svakog igrača unosi zasebno.
- Novi izbor sačuvanih partija sa detaljima, nastavkom i brisanjem.
- Posebna čestitka za ručni Jamb u koloni Ručno.
- Prečice na tastaturi, F1 pomoć, pretraga pomoći i vraćanje podešavanja.
- Bezbednije čuvanje podešavanja i lokalizovane poruke o greškama.

## [1.0.0-alpha.1] - 2026-11-15
- Prva numerisana alpha verzija; verzija se prikazuje u Pomoći i o igri.
- Nova tamna tema sa krem paletom i svetla tema sa plavom paletom.
- Detaljna pravila za svih 10 kolona, uključujući uslove, tok i strategiju.
- Dodata stranica „O igri“ sa opisom igre i trenutnom verzijom.

### Ranije izmene bez numeracije / Earlier unversioned work
- Podrška za 5 i 6 kockica, čuvanje izbora i prikaz u jednom redu.
- Redizajn glavnog menija sa statusnim oznakama i ikonicama.
- Sekcijski zbrojevi, YAMB zbir i jedinstveni ukupni rezultat.
- Automatsko i ručno računanje, rang lista, podešavanja i čuvanje partije.
