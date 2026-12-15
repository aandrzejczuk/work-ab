# REZ-101: mapa wpływu początku tygodnia

## Zakres i punkt odniesienia

Plan REZ-101 dotyczy wyłącznie nowego `weekly_booking_count` w `GET /rooms`:
bieżący tydzień trwa od poniedziałku 06:00 do następnego poniedziałku 06:00
w strefie biura, z końcem wyłącznym. Liczone są potwierdzone rezerwacje
według chwili rozpoczęcia. UI, raporty i eksporty są poza zakresem implementacji.
Poniższe porównanie opisuje skutki tej konkretnej reguły, a nie nakazuje
zmiany wszystkich innych znaczeń tygodnia.

Ścieżki są względne wobec głównego katalogu danego projektu. „Brak użyć”
oznacza brak znalezionych wywołań w sprawdzonych trzech projektach, nie dowód
braku zewnętrznych konsumentów.

## Ustalenia

### rezerwo-app

| Plik | Symbol | Skutek lub zależność |
|---|---|---|
| `api/src/Rezerwo.Api/Rooms/RoomsController.cs` | `RoomsController.List` | Obecnie zwraca aktywne sale, filtruje biuro i wyposażenie, nie liczy rezerwacji ani nie wyznacza tygodnia. Plan dodaje licznik; nie jest to zmiana istniejącego licznika. |
| `api/src/Rezerwo.Api/Rooms/RoomModels.cs` | `Room` | Typ odpowiedzi `List` nie zawiera licznika. Dodanie pola zmieni kontrakt JSON `GET /rooms`; plan wymaga zachowania innych tras. |
| `api/db/migrations/001_init.up.sql` | `offices.time_zone`, `rooms.office_id`, `bookings.starts_at_utc`, `bookings.status` | Dane łączą salę ze strefą biura i pozwalają filtrować potwierdzone początki rezerwacji. Granice trzeba wyznaczyć osobno dla biura i każdą przeliczyć na UTC, także przy zmianie czasu. |
| `api/src/Rezerwo.Api/Rooms/OccupancyWindow.cs` | `OccupancyWindow.ForOffice` | Wyznacza poniedziałek **00:00**, a nie 06:00, osobno przeliczając granice na UTC. Nie realizuje reguły planu; poza testem nie znaleziono użyć. Sama implementacja REZ-101 nie zmienia tej metody. |
| `api/tests/Rezerwo.Api.Tests/OccupancyWindowTests.cs` | `Office_local_midnight_rotates_the_bucket` | Oczekuje przełączenia w Warszawie o północy. Bezpośrednia zmiana `ForOffice` na 06:00 spowodowałaby niepowodzenie testu; dodanie osobnej logiki licznika nie zmienia jego oczekiwań. |
| `api/src/Rezerwo.Api/Rooms/RoomsController.cs` | `RoomsController.Availability`, `FinanceWeek.LocalDay`, `FinanceWeek.FollowingMidnightUtc` | Dostępność używa tych metod do zakresu **dnia**, nie tygodniowego licznika. Współdzielona biblioteka `Rezerwo.Finance.Weeks.dll` jest referencją z `api/src/Rezerwo.Api/Rezerwo.Api.csproj`; zmiana semantyki metod używanych przez dostępność mogłaby zmienić odpowiedź tej trasy. Ich sygnatur i implementacji nie zweryfikowano. |
| `api/tests/Rezerwo.Api.Tests/HttpSmokeTests.cs` | `Seeded_http_endpoints_do_not_return_server_errors`, `Lisbon_room_availability_resolves_office_time_zone` | Sprawdzają status `GET /rooms`, a drugi test dodatkowo wyszukuje salę i sprawdza status dostępności. Nie weryfikują liczników ani granic tygodnia. |
| `web/packages/api-client/src/index.ts` | `ApiRoom`, `mapRoom`, `getRooms` | W trybie API klient pobiera `GET /rooms`, lecz `mapRoom` wybiera znane pola i pomija nowy licznik; w trybie mock używa `sampleRooms`. Samo dodanie pola nie udostępni więc wartości UI. |
| `web/apps/booking/components/BookingPage.tsx`, `web/apps/admin/components/AdminPage.tsx` | `BookingPage`, `AdminPage` | Oba widoki używają `getRooms`, ale nie wyświetlają tygodniowego licznika. Licznik `confirmed` w panelu jest liczony z całej pobranej listy rezerwacji biura, bez filtra tygodnia. |
| `web/packages/api-client/src/index.test.ts` | `maps rooms and uses the seeded employee as the default user` | Testuje wynik mapowania na obiekt klienta, a nie dokładny zestaw pól odpowiedzi API; fixture nie zawiera licznika. |
| `api/src/Rezerwo.Api/Billing/BookingExportKey.cs` | `BookingExportKey.Build` | Klucz używa roku i numeru tygodnia ISO dla lokalnej **daty** początku rezerwacji. Nie uwzględnia 06:00; w sprawdzonych projektach nie znaleziono wywołań. Jest to odrębna semantyka klucza eksportu. |
| `api/src/Rezerwo.Api/Bookings/RecurrenceSlot.cs` | `RecurrenceSlot.NextWeeklyOccurrence` | Dodaje siedem dni do daty poprzedniego wystąpienia; nie wyznacza początku tygodnia. W sprawdzonych projektach nie znaleziono wywołań. |
| `api/src/Rezerwo.Api/Billing/BillingService.cs` | `BillingMgr.FindCenters`, `BillingMgr.LoadBookings` | Rozliczenia wybierają miesiąc ze `starts_at_utc`, nie tydzień. Planowany licznik nie zmienia tego rozliczenia. |

### rezerwo-e2e

| Plik | Symbol | Skutek lub zależność |
|---|---|---|
| `tests/api-rooms.spec.ts` | `GET /rooms zwraca uzgodniony zestaw pól sali` | Test porównuje dokładny zestaw kluczy; po dodaniu `weekly_booking_count` zakończy się niepowodzeniem, nawet przy poprawnej wartości. `playwright.config.ts` dodaje projekt `api` tylko po ustawieniu `REZERWO_API_URL`. |
| `tests/admin-rooms.spec.ts`, `tests/booking.spec.ts` | testy widoków admin i booking | Sprawdzają istniejące listy, filtry i rezerwację, nie granicę tygodnia ani licznik. README opisuje uruchamianie na danych przykładowych, bez API; nie wykrywają więc nowej wartości z API. |
| `tests/fixtures/occupancy-response.ts` | `occupancyAt`, `occupancyResponse` | Fixture zakłada granicę Warszawy `2026-12-13T23:00:00Z`, czyli poniedziałek 00:00. Przy regule 06:00 w tej chwili trwa jeszcze poprzedni tydzień: obie rezerwacje, o `22:59:59Z` i `23:00:00Z`, należą do niego, więc licznik wyniósłby 2 zamiast 1. Fixture nie jest importowany przez znalezione testy. |
| `tests/fixtures/admin-kpi.json` | `nextGroupAt` | Oczekuje następnej grupy `2027-P01` w poniedziałek 00:00 czasu Warszawy; to nie jest chwila przełączenia finansowego tygodnia z planu. Nie znaleziono użyć fixture'a. |
| `tests/support/booking-summary.ts` | `ledgerBucket` | Zwraca datę poniedziałku na podstawie samej daty wejściowej, bez godziny i strefy; nie rozróżnia poniedziałku przed 06:00 od czasu po 06:00. Nie znaleziono wywołań. |
| `tests/fixtures/finance-csv.ts` | `financeCsv` | Przykładowy eksport wybiera wiersz według daty tygodnia; nie sprawdza granicy godzinowej. Nie znaleziono użyć. |
| `tests/fixtures/dashboard-calendar.ts` | `dashboardCalendar.firstDayOfWeek` | Ustawia poniedziałek jako pierwszy dzień wizualnego kalendarza; nie określa godziny rozpoczęcia tygodnia finansowego. Nie znaleziono użyć. |
| `tests/fixtures/recurring-booking.ts` | `weeklySeries` | Opisuje wystąpienia co siedem dni, a nie granicę grupowania finansowego. Nie znaleziono użyć. |

### rezerwo-reports

| Plik | Symbol | Skutek lub zależność |
|---|---|---|
| `definicje.md` | `Week`, `Bookings in a week`, `Field name in other systems` | Definiuje poniedziałek 00:00 i nazwę `bookings_in_week`, deklarując zgodność liczb między systemami. Plan API przyjmuje 06:00 oraz `weekly_booking_count`: zarówno granica, jak i nazwa są różne. |
| `raport_tygodniowy.py` | `_week_bounds`, `rows_for_report`, `rows_as_json` | Raport czyta bezpośrednio schemat SQLite, a nie `GET /rooms`; osobno wyznacza granice poniedziałek 00:00 i zwraca `bookings_in_week`. W poniedziałek 00:00–06:00 czasu biura raport wybiera już nowy tydzień, a planowany licznik API poprzedni. Przykładowo 14.12.2026 o 00:30 w Warszawie raport wybiera tydzień od 14.12, a API według planu od 7.12. Przy danych obejmujących obie strony granicy wyniki mogą się różnić również po 06:00. |
| `raport_tygodniowy.py` | `rows_for_report(requested_day=...)`, `_week_bounds(local_day, zone)` | Parametr `--tydzien` jest datą dowolnego dnia tygodnia, bez godziny. Sama data poniedziałku nie rozstrzyga, czy chodzi o chwilę przed 06:00; wybór semantyki daty wymaga osobnej decyzji, jeśli raport ma używać nowej reguły. |
| `tests/test_raport.py` | `test_report_shows_new_week_at_0030_on_monday_office_time` | Oczekuje starego przełączenia o północy: dla 00:30 lokalnie oczekuje 2, podczas gdy wybór poprzedniego tygodnia według planu daje 1. Zmiana samego raportu na regułę 06:00 złamałaby ten test. |
| `tests/test_raport.py` | `test_boundary_and_dst_week_end_are_local_boundaries` | Sprawdza wykluczenie początku następnego poniedziałku o północy, także w tygodniu zmiany czasu. Przy 06:00 oba syntetyczne początki wokół północy należałyby jeszcze do poprzedniego tygodnia; obecne oczekiwania przestałyby pasować. |
| `tests/test_raport.py` | `test_json_export_uses_bookings_in_week` | Utrwala nazwę pola JSON raportu; dodanie innego pola do API samo w sobie nie zmienia tego testu. |
| `sql/office_utilization.sql` | `period_start`, `date_trunc('week', ...)` | Grupuje potwierdzone początki według lokalnego tygodnia kalendarzowego od północy, nie od 06:00. Dla początku rezerwacji w poniedziałek przed 06:00 przypisanie do okresu różniłoby się od reguły planu. SQL używa składni PostgreSQL i `booking_fact`; nie stwierdzono jego uruchamiania przez raport SQLite. |
| `sql/manager_digest.sql` | `cutoff.date_from`, `confirmed_bookings` | Sumuje `room_occupancy_day` według lokalnych dat od poniedziałku; nie ma w zapytaniu godziny ani strefy. Na podstawie samych sum dziennych nie da się ogólnie rozdzielić poniedziałkowych rezerwacji sprzed i od 06:00. Nie znaleziono wywołania tego SQL w projekcie. |
| `sql/room_history.sql` | `period`, `strftime('%Y-P%W', booking_day_local)` | Grupuje dzienne sumy według kalendarzowego numeru tygodnia SQLite, bez godziny; dodatkowo `%Y`/`%W` nie jest tym samym co rok i numer ISO, zwłaszcza na przełomie roku. Nie znaleziono wywołania tego SQL w projekcie. |
| `exports/finance_partition.py`, `tests/test_export_contract.py` | `partition_key`, `test_first_batch_after_holiday_rotates_partition` | Partycje są siedmiodniowymi przedziałami liczonymi od daty `2025-01-06`; test utrwala zmianę daty z 12 na 13 stycznia. To osobny klucz partii, bez godziny i strefy, nie potwierdzony odbiorca licznika API. |
| `exports/rolling_activity.py`, `sql/data_freshness.sql` | `last_week_activity`, `seen_last_week` | Oba używają ruchomej granicy siedmiu dni, nie początku tygodnia kalendarzowego ani finansowego. Funkcja ma również wyłączną górną granicę `now`; SQL nie ma górnej granicy. Sama zmiana początku tygodnia REZ-101 ich nie zmienia. |

## Przypuszczenia i kwestie do rozstrzygnięcia

- Jeśli raport i API mają przedstawiać tę samą metrykę mimo wyłączenia raportów
  z REZ-101, potrzebne będzie osobne uzgodnienie reguły, nazwy pola i migracji
  odbiorców; obecne definicje są sprzeczne. Nie zakładam, że należy teraz
  zmieniać raport, eksport lub ich testy.
- Jeśli `OccupancyWindow.ForOffice`, fixture'y albo zapytania SQL są używane
  przez systemy poza sprawdzonym kodem, ich odbiorcy mogą zależeć od północy.
  Nie potwierdzono takich integracji ani uruchamiania niepodłączonych fixture'ów.
- Jeśli dane zawsze spełniają godziny pracy 08:00–20:00, rzeczywiste początki
  rezerwacji nie przypadają między północą a 06:00, ale bieżący wynik nadal
  może się różnić podczas tego przedziału, bo API i raport wybierają wtedy
  różne tygodnie. Dane syntetyczne i inne źródła mogą naruszać to założenie.
- Plan plikowy `REZ-101-changes.md` traktuje `FinanceWeek.LocalDay` jako chwilę
  UTC; plan główny wyraźnie wymaga wcześniejszego sprawdzenia sygnatury i
  semantyki. Nie należy na podstawie samej nazwy zakładać, że plikowy szkic
  prawidłowo wyznacza granice.

Analiza statyczna; nie uruchamiano testów ani nie zmieniano kodu.
