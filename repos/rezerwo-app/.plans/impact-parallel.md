# REZ-101: mapa wpływu — analiza równoległa

## Podstawa i zakres

Źródłem jest `.plans/REZ-101-without-lsp.md`, wybrany zamiast niedostępnego
`REZ-101-with-lsp`. Plan dodaje tylko do `GET /rooms` całkowite
`weekly_booking_count`: liczbę potwierdzonych rezerwacji według początku,
z zerem dla pustej aktywnej sali. Tydzień trwa od poniedziałku 06:00
włącznie do następnego poniedziałku 06:00 wyłącznie w strefie danego biura.
UI, wykresy, eksporty i inne trasy są poza zakresem. Ścieżki poniżej są
względne wobec wskazanego projektu.

## Ustalenia i zależności

### rezerwo-app

| Plik | Symbol | Wpływ i wymagane zmiany |
|---|---|---|
| `api/src/Rezerwo.Api/Rooms/RoomsController.cs` | `RoomsController.List`, `RoomRow` | Lista nie liczy dziś rezerwacji ani nie pobiera strefy. Plan wymaga wstrzyknięcia `TimeProvider`, jednokrotnego odczytu czasu, połączenia sal z biurami i dodania strefy do projekcji. Trzeba zachować aktywne sale oraz filtry `officeId` i `equipment` bez rozróżniania wielkości liter. |
| `api/src/Rezerwo.Api/Rooms/RoomsController.cs` | `RoomsController.List` — agregacja | Dla każdego biura wyznaczyć granice właściwej strefy i zliczyć `status='confirmed'` według `starts_at_utc` w półotwartym przedziale. Sala bez wyniku agregacji ma pozostać na liście z zerem; plan sugeruje agregację na biuro, a nie zapytanie na każdą salę. |
| `api/src/Rezerwo.Api/Rooms/RoomModels.cs` | `Room` | Dodać `int weekly_booking_count` do odpowiedzi listy; nie rozszerzać modeli używanych przez pozostałe trasy. |
| `api/src/Rezerwo.Api/Rezerwo.Api.csproj`, `api/lib/Rezerwo.Finance.Weeks.dll` | `FinanceWeek.LocalDay`, `FinanceWeek.Bounds` | Plan opisuje `LocalDay` jako zwracającą `DateOnly`, a `Bounds` jako zwracającą lokalne granice `DateTime` o `Kind.Unspecified`, nie UTC. W poniedziałek przed 06:00 trzeba dobrać poprzedni tydzień; obie lokalne granice osobno przeliczyć na UTC. Nie zakładać stałych 168 godzin UTC przy zmianie czasu. |
| `api/src/Rezerwo.Api/Rooms/RoomsController.cs` | `RoomsController.Availability`, `FinanceWeek.LocalDay`, `FinanceWeek.FollowingMidnightUtc` | Dostępność używa biblioteki do zakresu dnia. Jej odpowiedź pozostaje bez zmian; współdzielonych metod nie należy zmieniać na potrzeby licznika. |
| `api/src/Rezerwo.Api/Rooms/OccupancyWindow.cs`, `api/tests/Rezerwo.Api.Tests/OccupancyWindowTests.cs` | `OccupancyWindow.ForOffice`, `Office_local_midnight_rotates_the_bucket` | Istniejące okno zaczyna się w poniedziałek o północy; test utrwala tę granicę. To odrębna reguła — plan zakazuje zmiany jej zachowania. |
| `api/db/migrations/001_init.up.sql`, `api/src/Rezerwo.Api/Bookings/BookingService.cs` | `offices.time_zone`, `bookings.starts_at_utc`, `ix_bookings_room_time`, `BookingService.Create` | Schemat dostarcza strefy, status i początek; indeks zaczyna się od `room_id, starts_at_utc`. Plan przewiduje parametry UTC `DateTime`, zgodnie z zapisem przez `UtcDateTime`, bez migracji. |
| `api/src/Rezerwo.Api/Program.cs`, `api/tests/Rezerwo.Api.Tests/ApiFactory.cs` | `TimeProvider`, `ApiFactory.Clock` | Zegar jest rejestrowany w aplikacji, a fabryka testowa podstawia `FakeTimeProvider` i osobną bazę SQLite. Plan wymaga ustawienia czasu przed uruchomieniem aplikacji oraz wyczyszczenia rezerwacji demo przed wstawieniem własnych danych. |
| `web/packages/api-client/src/index.ts` | `ApiRoom`, `mapRoom`, `getRooms` | Klient pobiera listę, ale mapuje tylko znane pola, więc nie przekaże nowego licznika do swojego typu `Room`. Ponieważ plan wyklucza UI, samo dodanie pola do API nie wymaga zmiany mapowania. |
| `api/src/Rezerwo.Api/Billing/BookingExportKey.cs`, `api/src/Rezerwo.Api/Bookings/RecurrenceSlot.cs` | `BookingExportKey.Build`, `RecurrenceSlot.NextWeeklyOccurrence` | Pierwszy używa numeracji ISO dla lokalnej daty, drugi dodaje siedem dni do poprzedniego wystąpienia. Żaden nie jest finansowym licznikiem REZ-101; eksport i cykliczność nie są objęte zmianą. |

### rezerwo-e2e

| Plik | Symbol | Wpływ i wymagane zmiany |
|---|---|---|
| `tests/api-rooms.spec.ts` | `GET /rooms zwraca uzgodniony zestaw pól sali` | Test porównuje dokładny zestaw kluczy; po dodaniu `weekly_booking_count` zawiedzie. Jeśli kontrakt API zostanie zmieniony zgodnie z planem, jego oczekiwany zestaw pól musi zostać zaktualizowany. |
| `playwright.config.ts`, `README.md` | projekt `api`, `REZERWO_API_URL` | Test kontraktu jest opcjonalny: projekt `api` pojawia się po ustawieniu URL. Zwykłe scenariusze UI używają danych przykładowych i nie wymagają API, więc nie wykryją tej zmiany kontraktu. |
| `tests/fixtures/occupancy-response.ts` | `occupancyAt`, `occupancyResponse` | Przykład utrwala Warszawę o północy i licznik 1. Dla wskazanej chwili `2026-12-13T23:00:00Z`, przy regule 06:00, obie zawarte w fixture rezerwacje przypadają w bieżącym tygodniu finansowym, więc wynik dla nich wynosiłby 2. Nie znaleziono użycia fixture'a w testach; nie jest to dowód zachowania API. |
| `tests/fixtures/admin-kpi.json`, `tests/support/booking-summary.ts` | `nextGroupAt`, `ledgerBucket` | Pierwszy wskazuje przełączenie grupy o lokalnej północy, drugi grupuje według daty poniedziałku bez godziny i strefy. Nie opisują wprost reguły 06:00; nie znaleziono użyć w testach. |
| `tests/fixtures/finance-csv.ts`, `tests/fixtures/dashboard-calendar.ts`, `tests/fixtures/recurring-booking.ts` | `financeCsv`, `dashboardCalendar`, `weeklySeries` | Eksport ma daty bez granicy godzinowej, kalendarz wskazuje pierwszy dzień i konwencję końca daty, a seria oznacza powtarzanie co siedem dni. Nie należy utożsamiać tych znaczeń z przedziałem finansowym; nie znaleziono użyć fixture'ów. |

### rezerwo-reports

| Plik | Symbol | Wpływ i wymagane zmiany |
|---|---|---|
| `definicje.md`, `raport_tygodniowy.py` | `Week`, `_week_bounds`, `rows_for_report`, `rows_as_json` | Raport bezpośrednio czyta SQLite, wybiera poniedziałek 00:00 w strefie biura i zwraca `bookings_in_week`; plan API określa 06:00 i `weekly_booking_count`. To rozbieżność definicji, nie potwierdzona integracja. W poniedziałek 00:00–06:00 raport i planowane API wybierają różne bieżące tygodnie, więc wyniki mogą się różnić. |
| `raport_tygodniowy.py` | `rows_for_report(requested_day=...)`, `--tydzien` | Wejście jest datą, bez godziny; sama data poniedziałku nie rozstrzyga stanu przed i po 06:00. Jeśli raport miałby kiedyś przyjąć nową regułę, semantyka tego argumentu wymaga decyzji. |
| `tests/test_raport.py` | `test_report_shows_new_week_at_0030_on_monday_office_time`, `test_boundary_and_dst_week_end_are_local_boundaries` | Testy utrwalają przełączenie i granice o północy, również przy zmianie czasu. Zmiana samego raportu na 06:00 wymagałaby zmiany tych oczekiwań; sam plan API nie zmienia raportu ani jego testów. |
| `sql/office_utilization.sql` | `period_start` | Grupuje po lokalnym tygodniu od północy przez `date_trunc`; nie uwzględnia 06:00. Zapytanie korzysta ze składni PostgreSQL i `booking_fact`; nie znaleziono wywołania w projekcie raportów. |
| `sql/manager_digest.sql`, `sql/room_history.sql` | `cutoff.date_from`, `period` | Grupują po lokalnych datach i kalendarzowych tygodniach, bez chwili początku. Same sumy dzienne nie rozdzielą ogólnie rezerwacji poniedziałkowych przed i po 06:00. Nie znaleziono wywołań SQL w projekcie. |
| `exports/finance_partition.py`, `tests/test_export_contract.py` | `partition_key`, `test_first_batch_after_holiday_rotates_partition` | Klucz używa siedmiodniowych przedziałów od daty `2025-01-06`; test utrwala zmianę daty. Funkcja nie przyjmuje godziny ani strefy i nie jest potwierdzonym odbiorcą pola API. |
| `exports/rolling_activity.py`, `sql/data_freshness.sql` | `last_week_activity`, `seen_last_week` | Używają ruchomej granicy siedmiu dni, nie poniedziałkowego początku tygodnia. Funkcja ogranicza również górę przez `< now`; SQL ma tylko dolną granicę. Brak znalezionych wywołań w projekcie. |

Brak znalezionych wywołań odnosi się do zakresu sprawdzonego projektu;
nie wyklucza zewnętrznych odbiorców.

## Luki testów i kwestie do rozstrzygnięcia

- **API:** istniejące `api/tests/Rezerwo.Api.Tests/HttpSmokeTests.cs` sprawdzają
  podstawowe odpowiedzi, ale nie licznik. Potrzebne są zaplanowane testy HTTP
  na izolowanych danych: dokładne identyfikatory i wartości, zero, anulowana,
  nieaktywna sala, oba filtry oraz brak nowego pola w innych odpowiedziach.
- **Granice:** sprawdzić poniedziałek tuż przed 06:00 i dokładnie o 06:00,
  włączenie początku, wyłączenie końca oraz rezerwację zaczętą przed tygodniem,
  która tylko na niego nachodzi. Graniczne rezerwacje należy wstawić bezpośrednio
  do bazy testowej: godzina 06:00 leży poza godzinami pracy biura.
- **Strefy i DST:** przy `2026-11-30T05:30:00Z` Warszawa i Lizbona są po
  przeciwnych stronach swoich granic. Osobno sprawdzić obie granice tygodnia
  obejmującego zmianę czasu, zgodnie z konkretnymi wartościami z planu.
- **E2E:** test dokładnych kluczy nie sprawdza typu ani wartości licznika.
  Można rozszerzyć kontrakt o sprawdzenie liczby całkowitej, ale szczegółowe
  scenariusze granic powinny mieć kontrolowany zegar i dane w testach HTTP API.
- **Raport:** jego testy pokrywają regułę północy, nie 06:00 ani jednoczesne
  granice dwóch biur. Ewentualna zgodność metryk wymaga osobnego uzgodnienia
  definicji, nazwy pola i testów; plan nie zleca zmiany raportu.
- **Klient web:** obecny test `web/packages/api-client/src/index.test.ts` nie
  zawiera licznika. Zmiany typu, mapowania, fixture'ów i testu są potrzebne
  tylko wtedy, gdy późniejszy zakres wymaga przekazania pola do UI.

To analiza statyczna wykonana równolegle; testów nie uruchamiano i kodu nie
zmieniano.
