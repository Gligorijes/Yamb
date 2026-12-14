# Istorija verzija / Build history

## [Unreleased]
- Dodata je petokolonska varijanta table, pa izbor sada pokriva sve veličine od 4 do 10 kolona.
- Konzolni režim protiv bota sada traži dva igrača (čovek + bot) i više ne pada pri pokretanju.
- Konzolni izbor tabele prihvata numeričke opcije bez tumačenja broja kao nepostojeće enum vrednosti.
- DbContext se sada pravi po operaciji preko `IDbContextFactory`, umesto da živi koliko i aplikacija.
- WPF i konzolni host sada validiraju DI scope i ne drže scoped servise u root provider-u.
- U tabeli su sada klikabilna samo legalna polja; najava je i dalje dostupna posle prvog bacanja.
- Help tekst objašnjava da varijante sa manje kolona preskaču kolone kojih nema.
- Greške sada nose stabilne kodove, pa prevod više ne zavisi od tačnog engleskog teksta poruke.
- Lokalna telemetrija je jasno označena kao lokalna, a ne anonimna.
- Installer čuva kopiju sebe u instalacionom direktorijumu, pa deinstalacija radi i ako je originalni setup obrisan.
- Rang lista je sada razdvojena po broju kolona (4–10), pa se rezultati za 7 kolona više ne mešaju sa 4 ili 10 kolona; postojeći rezultati se migriraju u grupu za 7 kolona.
- WPF rang lista ima izbor broja kolona, a ekran posle završene partije otvara tabelu za upravo odigrani broj kolona.
- Bot sada u svakom čvoru razmatra i „upiši sada”, a ne samo „baci ponovo”; uklonjena je i opcija „zadrži sve kockice” koja je trošila prazno bacanje.
- Ispravljeni su obračun preostalih poteza, Max–Min potencijal jedinica, sigurnost zadržavanja kockica i keširanje plana po potezu.
- Najava sada razmatra sve kandidate umesto fiksnog top-7 spiska i fiksnog praga.
- Dodati su nivoi težine bota (Normal, Hard, Expert, Master) u podešavanjima i konzoli; Expert koristi egzaktne ishode na korenu i rollout simulaciju ostatka partije u okviru 500 ms budžeta, a Master proširuje budžet na 1500 ms, broj kandidata i broj rollouts.
- Rollout politika sada vrednuje i bonuse (gornja sekcija, Max–Min), a svi kandidati u istom krugu dele isti tok kockica radi pravednijeg poređenja.
- Bot testovi više ne koriste refleksiju za privatne metode; interni API je dostupan test projektu.
- JSONL log više ne čita ceo fajl pri svakom upisu, već samo kada stvarno treba skratiti log.
- Aplikacija, testovi i installer su prešli na .NET 10 LTS; CI i Stryker su ažurirani na odgovarajuće verzije.
- Konzola sada podrazumevano koristi istu `%LOCALAPPDATA%\Yamb` bazu kao WPF; `appsettings.json` više ne nameće `yamb.db` u radnom direktorijumu.
- Benchmarkski alat je uključen u solution, poštuje `--seed`, može da pravi izlazni direktorijum i podržava `--fixed-rollouts` za reproducibilne partije.
- Bot self-play test koristi fiksni seed, a vremenski pragovi u rollout testovima su ublaženi radi stabilnijeg CI-ja.
- Bot sada za poslednji potez računa tačan finalni skor umesto heurističke procene.
- Dodat je `Yamb.Bot.Trainer` za offline self-play treniranje lokalnog iskustva bota (`bot-experience.json`).
- Benchmark alat podržava `--audit-every` i `--audit-budget` za nezavisnu rollout procenu regret-a i analizu poteza u izgubljenim partijama.
- `build-release.ps1` podržava opciono Authenticode potpisivanje preko `-CertificatePath` / `-CertificatePassword`; bez sertifikata artefakti ostaju nepotpisani.
- Lokalizacija je prebačena sa ručnog C# dictionary-ja na `.resx` resurse (`Strings.resx` i `Strings.en.resx`).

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
