# Cloud III S Wireless i QuadCast 2

[English](BADANIE.en.md)

## Słuchawki

W trakcie prób słuchawki miały odbiornik 2,4 GHz `03F0:06BE`, rewizja USB `4124`. Sterowanie działa przez HID `01C0:0001` z raportami długości 64 bajtów. Punktem odniesienia w testach było NGENUITY 2.1.2. HyperX wymienia ten model także w NGENUITY Legacy. Kod hyperprosz dopuszcza odbiorniki `06BE` i `02CC`. Próby sprzętowe wykonano na `06BE`. [Kompatybilność NGENUITY](https://hyperx.com/pages/ngenuity/text-link), [protokół Cloud III S Wireless](https://github.com/Tomlacko/cloud3s-web-control/blob/main/docs/PROTOCOL.md), [pomiary na 02CC](https://github.com/Sapd/HeadsetControl/issues/486).

| Funkcja | Mechanizm i stan w hyperprosz 1.02 |
| --- | --- |
| Bateria, ładowanie i połączenie | Odczyt HID z fizycznego odbiornika. |
| Wyciszenie mikrofonu, podsłuch, głos lub tony | Odczyt i zapis HID z odczytem potwierdzającym. Testowany egzemplarz odrzucił próbę włączenia podsłuchu przy sprzętowym wyciszeniu. W takim przypadku aplikacja podaje odczyt i wskazuje przełącznik sprzętowy. |
| Automatyczne wyłączenie | 10, 20 lub 30 minut i Nigdy. Odczyt i zapis HID. Starsze wersje NGENUITY kodowały Nigdy inaczej. |
| Głośność odtwarzania, poziom mikrofonu, wyciszenie Windows | Windows Core Audio dla urządzeń słuchawek. Aplikacja sprawdza odczyt sprzętowy przed odciszeniem wejścia Windows. Test zmiany samego poziomu potwierdził aktywne wyciszenie sprzętowe po próbie. |
| Korektor i profile | Dziesięć pasm sprzętowych i profile JSON. Aktualna krzywa jest niedostępna przez HID. Testy sprawdzają raporty, ograniczenia i pliki profili. |
| DTS Headphone:X | Przetwarzanie w Windows. Program otwiera ustawienia dźwięku. Publiczne API wyboru formatu wymaga aplikacji będącej właścicielem tego formatu. |
| Efekty mikrofonu w nowym NGENUITY | Przetwarzanie przez silnik i sterownik Windows. W tej wersji brak sterowania tym silnikiem. |
| Firmware słuchawek i odbiornika | Aktualizacje producenta korzystają z oddzielnego trybu Airoha i oficjalnych pakietów. Aktualizacje firmware pozostają funkcją narzędzi producenta. |
| OMEN Instant Pair, odbiornik 3 w 1 i Bluetooth | Oddzielne transporty. hyperprosz obsługuje dedykowany odbiornik USB. |

[Funkcje słuchawek HyperX](https://hyperx.com/products/hyperx-cloud-iii-s-wireless-gaming-headset), [głos i tony](https://supportcenter.hyperx.com/articles/cloud-iii-s-wireless/cloud-iii-s-wireless-voice-tone-notifications/6913ff46ec8794484d33d769), [dźwięk przestrzenny Windows](https://learn.microsoft.com/en-us/uwp/api/windows.media.audio.spatialaudiodeviceconfiguration.setdefaultspatialaudioformatasync), [DTS Sound Unbound](https://dts.com/dts-sound-unbound/).

## Mikrofon

Testowany QuadCast 2 ma `03F0:07B4` i osobny kontroler `03F0:09AF`. QuadCast 2 S ma oddzielny profil sprzętu. Windows wystawia aktywne wejście mikrofonowe. Kolekcja `FFC0:0001` urządzenia `07B4` przyjmuje 64-bajtowe raporty `77`. Na podłączonym egzemplarzu odczyt charakterystyki, wyciszenia i wzmocnienia oraz zapis dwóch pierwszych ustawień przeszedł przez tę kolekcję. Osobna kolekcja `FF90:FF00` kontrolera `09AF` odrzuciła próby odczytu.

| Funkcja | Mechanizm i stan |
| --- | --- |
| Wzmocnienie i wyciszenie Windows | Poziom wejścia Windows zgadzał się ze sprzętowym odczytem wzmocnienia podczas zmiany z 85 na 83. Zmiany obu odczytów łączą się w jeden komunikat NVDA. |
| Wyciszenie sprzętowe | Odczyt, zapis i śledzenie zdarzeń HID. Czujnik dotykowy zmienia ten sam stan. |
| Kierunkowość | Odczyt i zapis czterech wartości oraz śledzenie zdarzeń HID. Podłączony QuadCast 2 potwierdził wszystkie cztery tryby. |
| Podświetlenie | Raporty funkcji na `03F0:09AF`, kolekcja `FF90:FF00`. Kontroler przyjął ramki wygaszenia w krótkiej próbie. Wygaszenie wymaga okresowego ponawiania podczas pracy aplikacji. Protokół LED nie zwraca odczytu jasności. |
| Filtr górnoprzepustowy | Raporty `77 87` i `77 07` na `07B4`. Próba potwierdziła zmianę oraz przywrócenie początkowej wartości. |
| Odsłuch | WASAPI w trybie współdzielonym przekazuje próbki QuadCast 2 do domyślnego wyjścia Windows. Odczyt miksu `77 8A` z QuadCast 2 S został odrzucony przez ten egzemplarz. |
| Korektor pasmowy i pogłos | Obsługi sprzętowej dla tego modelu nie potwierdzono w instrukcji ani w opisach protokołu. |

[Sterowanie LED QuadCast 2](https://github.com/ShayanGsh/castlight#how-it-works) · [Komendy OpenHyperX](https://github.com/chase-irql/OpenHyperX/blob/main/src/OpenHyperX.Devices.QuadCast/QuadCastCommandIds.cs) · [WASAPI](https://learn.microsoft.com/en-us/windows/win32/coreaudio/wasapi)

[QuadCast 2 u producenta](https://hyperx.com/products/hyperx-quadcast-2-usb-microphone), [zdarzenie wyciszenia w sterowniku Linuksa](https://kernel.googlesource.com/pub/scm/linux/kernel/git/torvalds/linux/+/refs/heads/master/drivers/hid/hid-hyperx.c), [identyfikatory w zgłoszeniu OpenRGB](https://gitlab.com/CalcProgrammer1/OpenRGB/-/issues/5149), [mapa poleceń OpenHyperX](https://github.com/chase-irql/OpenHyperX/blob/0ff65425bbe18218fe6024ad048dea4a96d83bc9/quadcast/hyperx_quadcast.md).

## Powiadomienia

Raporty sprzętowe i powiadomienia Core Audio są odbierane także po schowaniu okna do zasobnika. Ustawienia wybierają poszczególne typy mowy niezależnie dla Cloud III S i QuadCast 2. Biblioteka Prism przekazuje tekst do wybranego backendu NVDA. Przy ustawianiu poziomu program czeka 320 ms od ostatniej zmiany, a zdarzenia wyciszenia i kierunkowości podaje bez tej zwłoki. [Dokumentacja Prism](https://github.com/ethindp/prism), [zdarzenia Core Audio](https://learn.microsoft.com/en-us/windows/win32/api/endpointvolume/nn-endpointvolume-iaudioendpointvolumecallback).

Zakładki korzystają z natywnej dostępności kontrolki Windows. Nazwy i stan zaznaczenia nagłówków są dostępne przez MSAA. To obchodzi powtarzanie fokusu całej listy przez dostawcę WinForms. [Zgłoszenie WinForms](https://github.com/dotnet/winforms/issues/13004#issuecomment-2681524769)

Aplikacja korzysta z palety XMLatora i trybu kolorów WinForms na Windows 11. Autostart jest wpisem `Run` dla zalogowanego użytkownika i uruchamia EXE ze znacznikiem `--startup`. Zasobnik rejestruje ikonę przez `Shell_NotifyIcon`. Jego komunikaty podaje Prism. [Tryby kolorów WinForms](https://learn.microsoft.com/en-us/dotnet/api/system.windows.forms.application.setcolormode?view=windowsdesktop-10.0), [klucze Run](https://learn.microsoft.com/en-us/windows/win32/setupapi/run-and-runonce-registry-keys), [powiadomienia ikony](https://learn.microsoft.com/en-us/windows/win32/api/shellapi/nf-shellapi-shell_notifyicona).
