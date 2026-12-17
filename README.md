# hyperprosz

[English](README.en.md)

Przenośny program dla Windows do obsługi słuchawek HyperX Cloud III S Wireless i mikrofonu HyperX QuadCast 2. Ma polski i angielski interfejs, ciemny motyw z palety XMLatora i komunikaty NVDA.

[Pobierz hyperprosz.exe](https://github.com/proszczok2002/hyperprosz/releases/latest/download/hyperprosz.exe) · [Wydania, opisy zmian i sumy SHA-256](https://github.com/proszczok2002/hyperprosz/releases)

## Uruchomienie

1. Zapisz `hyperprosz.exe` w katalogu, w którym możesz zapisywać pliki. Pakiet jest samodzielny i przeznaczony dla 64-bitowego Windows na procesorach x64.
2. Podłącz odbiornik USB Cloud III S Wireless i ustaw w słuchawkach tryb 2,4 GHz. QuadCast 2 podłącz przez USB.
3. Otwórz EXE. Przy pierwszym uruchomieniu program tworzy `config.ini` obok siebie. Przenoś oba pliki razem, żeby zabrać ustawienia.
4. **F5** odświeża stan. Strzałki na liście kart i **Ctrl+Tab** zmieniają zakładkę. **Tab** i **Shift+Tab** przechodzą między polami, **F6** ustawia fokus na komunikacie, a **F7** odczytuje ostatnią zmianę sprzętu. **F1** otwiera pomoc.

## Sprzęt

**Stosuj zmiany ustawień w locie** jest nad zakładkami i domyślnie jest zaznaczone. Obejmuje ustawienia słuchawek, mikrofonu i korektora. Wpisaną liczbę zatwierdź klawiszem **Enter** albo przejściem do następnego pola. Po odznaczeniu pola używaj **Zastosuj** w wybranej grupie. Ponowne zaznaczenie włącza zapis kolejnych zmian. Tryb zapisuje się w `config.ini`.

**Słuchawki** pokazują połączenie, baterię i ładowanie. Możesz zmienić sprzętowe wyciszenie mikrofonu, podsłuch, głos lub tony oraz czas automatycznego wyłączenia. W sekcji Windows ustawisz głośność i wyciszenie wyjścia oraz poziom i wyciszenie wejścia.

**Korektor** ma 10 pasm od 32 Hz do 16 kHz, trzy profile startowe, zapis i wczytanie własnego profilu JSON oraz wysłanie profilu płaskiego. Przy zmianie pasma lub wczytaniu profilu tryb w locie wysyła cały profil z edytora.

**QuadCast 2** pokazuje charakterystykę i sprzętowe wyciszenie. Możesz wybrać tryb kardioidalny, dookólny, stereo lub dwukierunkowy oraz sterować wyciszeniem sprzętowym, poziomem wejścia i odrębnym wyciszeniem Windows. [Zakres obsługi i źródła](BADANIE.md)

## Ustawienia i NVDA

Wybierz **Ustawienia…**. Zmiany w tym oknie zatwierdzasz przyciskiem **Zapisz**. Na karcie **Ogólne** ustawisz polski, angielski lub język Windows, motyw ciemny, jasny lub systemowy, i autostart. Ciemny motyw jest domyślny. Język dotyczy też tekstu wysyłanego do NVDA.

Naciśnij **Alt+V** i wybierz **Ustawienia komunikatów…**, żeby trafić na karty Cloud III S i QuadCast 2. Możesz przełączyć każdy z 16 typów komunikatów. W nowych ustawieniach wszystkie komunikaty słuchawek są odznaczone. Z istniejącego INI aplikacja odczytuje zapisane wybory. Poziomy i wyciszenie mikrofonów mają własne pola. Krótkie komunikaty podają stan, na przykład „Mikrofon wyciszony sprzętowo”. Pełny odczyt z zasobnika grupuje stany według urządzeń. Spacja zmienia zaznaczenie, **Zapisz** zatwierdza, a **Escape** anuluje. Menu **NVDA** ma również próbę mowy.

Pierwsze tworzenie INI importuje wybory ze starszego pliku `%LOCALAPPDATA%\hyperprosz\komunikaty.json`, jeśli taki plik istnieje. Komunikaty słuchawek otrzymują nowe wartości domyślne.

## Ustawienia mikrofonu

Na karcie **Ustawienia mikrofonu** znajdziesz charakterystykę, wyciszenie sprzętowe i podświetlenie. **Ustawienia dźwięku mikrofonu** zawierają poziom i wyciszenie w Windows, odsłuch oraz sprzętowy **Filtr górnoprzepustowy mikrofonu**. Karta **Korektor słuchawek** reguluje pasma Cloud III S.

**Wyłącz podświetlenie QuadCast 2** wygasza LED-y podczas pracy hyperprosz, także w zasobniku. Mikrofon odzyskuje własne podświetlenie, gdy wyłączysz tę opcję lub zakończysz aplikację. **Włącz odsłuch przez domyślne wyjście Windows** kieruje dźwięk mikrofonu na bieżące domyślne wyjście. Odsłuch działa w ramach sesji i ma osobny poziom, domyślnie 25 procent. Użyj słuchawek, żeby głośniki nie wracały przez mikrofon.

## Zasobnik i autostart

**Alt+F4** chowa okno do zasobnika. Program dalej śledzi sprzęt. W jednej sesji Windows działa jedna kopia hyperprosz. Ponowne otwarcie EXE wskazuje uruchomioną ikonę. **Uruchamiaj z Windows** zaczyna pracę w zasobniku bez głównego okna. Ikona ma stałą nazwę z wersją programu. Gdy ustawisz fokus na ikonie, NVDA poda krótko połączenie słuchawek, poziom baterii i charakterystykę QuadCast 2.

Naciśnij **Windows+B**, przejdź strzałkami do ikony hyperprosz i użyj **Shift+F10** lub klawisza menu. Gdy ikona jest schowana, otwórz listę ukrytych ikon. Enter na ikonie otwiera główne okno. Z menu wybierz **Odczytaj stan sprzętu i NVDA**, aby usłyszeć bieżący stan. Z tego menu otworzysz też ustawienia, sprawdzisz aktualizacje lub całkowicie zakończysz program.

W **Ustawienia… → Ogólne** zaznacz skróty, których chcesz używać. Po zapisaniu działają także z zasobnika i w innych aplikacjach. Każdy ma osobny przełącznik i jest domyślnie wyłączony.

- **Ctrl+Shift+F8** ustawia następną charakterystykę QuadCast 2 od razu. Kolejność to kardioidalna, dookólna, stereo i dwukierunkowa. NVDA podaje charakterystykę potwierdzoną przez USB.
- **Ctrl+Shift+F10** przełącza sprzętowe wyciszenie QuadCast 2 przez USB. Komunikaty o wyciszeniu przyciskiem dotykowym ustawisz osobno.
- **Ctrl+Shift+F11** pokazuje i chowa okno. JAWS używa tej kombinacji do odczytu zawartości zasobnika, więc możesz przypisać inną.

Obok każdego pola jest przycisk **Zmień…**. Klawiszem **Tab** przechodzisz po modyfikatorach i liście klawiszy, **Spacja** zaznacza modyfikator, a strzałki wybierają klawisz. **Przywróć domyślną kombinację** przywraca klawisze dla wybranej akcji. Po naciśnięciu **OK** użyj **Zapisz** w ustawieniach. Jeśli Windows zgłosi, że kombinacja jest zajęta, hyperprosz poda, którego skrótu dotyczy problem.

Karty są widoczne dla wykrytych urządzeń. Po odłączeniu znikają, a po ponownym wykryciu wracają w tej samej kolejności. Gdy nie ma żadnego obsługiwanego sprzętu, dostępne są nadal ustawienia aplikacji, przycisk odświeżenia i status.

## Aktualizacje

**Ustawienia… → Ogólne → Aktualizacje** mają przełącznik **Sprawdzaj aktualizacje automatycznie** i pole **Częstotliwość sprawdzania w tle**. Domyślny odstęp to **5 min**. Sprawdzanie działa także w zasobniku. Dawne odstępy jednodniowe, tygodniowe i 30-dniowe są przeliczane na minuty. **Sprawdź aktualizacje teraz** jest dostępne również w menu pomocy i zasobnika.

Gdy na GitHubie pojawi się odpowiednie nowsze wydanie, dostaniesz pytanie **Tak** lub **Nie** z numerem wersji i opisem zmian w języku aplikacji. Przy autostarcie pytanie ma własne okno, a główne okno aplikacji jest schowane w zasobniku. Po wybraniu **Tak** możesz śledzić postęp i anulować pobieranie. Po odrzuceniu oferty automatyczna kontrola tej samej wersji jest cicha do końca sesji. Ręczne sprawdzenie pozwala wrócić do oferty.

Aktualizator porównuje rozmiar, SHA-256, nazwę produktu i wersję pobranego EXE. Przy podmianie zachowuje `config.ini`. Nowa wersja uruchamia się w zasobniku i pokazuje **Co zmieniono**. Fokus trafia na opis zmian tylko do odczytu. **Skopiuj do schowka** kopiuje cały opis, **Otwórz hyperprosz** pokazuje główne okno, a **Zamknij** lub **Esc** zostawia program w zasobniku. Gdy nowy EXE nie wystartuje, program przywraca poprzedni plik. Aktualizacja dotyczy aplikacji hyperprosz.

**Wsparcie i kontakt…** znajduje się obok ustawień. Otwiera okno z przyciskami PayPal, Revolut, GitHub i strony autora.

## Kod i budowa

Kod aplikacji jest w [src](src), testy w [tests](tests). Na Windows x64 z zainstalowanym SDK .NET 10 uruchom:

```powershell
.\build.ps1 -Publish
```

Pakiet EXE, SHA-256 i licencje znajdziesz w `dist`. Samo `.\build.ps1` kompiluje kod i wykonuje audyt dostępności oraz testy bez urządzeń. `-Hardware` dodaje odczyty sprzętu, `-VerifyNvda` próby z uruchomionym NVDA, a `-Publish -VerifyUpdate` izolowaną próbę aktualizacji. Testy zapisów przywracają odczytane wartości.

Aplikacja dołącza Prism 0.18.4 z jego licencją MPL 2.0 i licencjami zależności. [Kod Prism 0.18.4](https://github.com/ethindp/prism/tree/v0.18.4) · [Licencje dołączonych bibliotek](vendor/prism/LICENCJE.txt)
