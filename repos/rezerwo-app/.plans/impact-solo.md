# REZ-101: analiza wpływu

## Podstawa i zakres

Wskazany plan `REZ-101-with-lsp` nie był dostępny. Za zgodą uczestnika podstawą jest `.plans/REZ-101.md`, sprawdzony względem kodu trzech projektów. Analiza nie potwierdza sygnatur ani semantyki metod biblioteki `FinanceWeek`.

Plan dotyczy wyłącznie `GET /rooms`: dodaje całkowite `weekly_booking_count` dla każdej aktywnej sali. Liczy potwierdzone rezerwacje według `starts_at_utc`, w przedziale od poniedziałku 06:00 włącznie do następnego poniedziałku 06:00 wyłącznie, w strefie biura. Pokazywanie licznika w UI i zmiana raportów nie należą do zakresu REZ-101.

## rezerwo-app

| Miejsce | Wpływ |
|---|---|
| `api/src/Rezerwo.Api/Rooms/RoomsController.cs`, `List`, `RoomRow` | Obecnie zapytanie pobiera tylko sale i nie zna strefy ani liczby rezerwacji. Potrzebne są czas z wstrzykniętego `TimeProvider`, strefa biura, granice dla każdego biura i zliczenie według sali. Zachować `is_active=1`, `officeId`, filtr `equipment` niewrażliwy na wielkość liter oraz sale bez pasujących rezerwacji z zerem. Przy agregacji przez `LEFT JOIN` warunki rezerwacji nie mogą usuwać pustych sal, a liczyć trzeba rezerwacje, nie wiersz sali. |
| `api/src/Rezerwo.Api/Rooms/RoomModels.cs`, `Room` | Dodać `int weekly_booking_count` do odpowiedzi listy. W kodzie API `Room` jest konstruowany w `List`; `AdminRoomsController` korzysta z `RoomRequest` i zwraca inne odpowiedzi. Nie rozszerzać dostępności ani tras administracyjnych. |
| `api/src/Rezerwo.Api/Program.cs`, `api/tests/Rezerwo.Api.Tests/ApiFactory.cs` | `TimeProvider` jest już zarejestrowany, a fabryka podmienia go na `FakeTimeProvider`. Pobrać bieżącą chwilę raz na żądanie; każdą lokalną granicę przeliczyć osobno na UTC, bo tydzień obejmujący zmianę czasu nie musi mieć 168 godzin. |
| `api/src/Rezerwo.Api/Rezerwo.Api.csproj`, `api/lib/Rezerwo.Finance.Weeks.dll`, `RoomsController.Availability` | Dostępność już używa `FinanceWeek.LocalDay` i `FollowingMidnightUtc`; biblioteka jest referencją DLL. Przed ewentualnym ponownym użyciem trzeba sprawdzić rzeczywiste typy i semantykę. Nie zmieniać jej współdzielonego zachowania: odpowiedź dostępności ma pozostać bez zmian. Szkic `REZ-101-changes.md` zakłada, że `LocalDay` zwraca chwilę UTC; nie należy tego przyjmować bez weryfikacji. |
| `api/db/migrations/001_init.up.sql`, `Infrastructure/SqliteExtensions.cs` | Dane wejściowe już istnieją: `rooms.office_id`, `offices.time_zone`, `bookings.room_id`, `status`, `starts_at_utc`; istnieje indeks `ix_bookings_room_time`. Migracja nie wynika z samego dodania wyliczanego pola. Warto sprawdzić plan zapytania i liczbę zapytań przy wielu salach, aby uniknąć N+1 lub niepotrzebnego skanowania historii. |
| `web/packages/api-client/src/index.ts`, `apps/booking/components/BookingPage.tsx`, `apps/admin/components/AdminPage.tsx` | Obie aplikacje korzystają z `getRooms`, ale `mapRoom` jawnie wybiera pola i ignoruje nowe pole. Samo rozszerzenie JSON nie wymaga zmiany UI ani `Room` klienta; licznik nie będzie jednak dostępny klientom przez ten adapter. Udostępnienie go w kliencie, danych mock i panelu to osobne zadanie. Obecne `confirmed` w panelu liczy potwierdzone pozycje z pobranych rezerwacji, nie licznik tygodniowy z planu. |

Zmiana jest dodatkiem do kontraktu, ale odbiorcy walidujący dokładny zestaw pól mogą ją odrzucić; znany przypadek jest w E2E poniżej. Sam `GET /rooms` nie ma atrybutu ograniczającego go do managera. Nowy agregat będzie więc widoczny tym samym odbiorcom co lista sal; jeśli ma mieć węższy zakres dostępu, wymaga to osobnej decyzji.

## rezerwo-e2e

- `tests/api-rooms.spec.ts` porównuje dokładny posortowany zestaw kluczy każdego obiektu. Po wdrożeniu pola test zawiedzie; dla zgodności z nowym kontraktem trzeba dodać `weekly_booking_count` do oczekiwanego zestawu i sprawdzić, że wartość jest nieujemną liczbą całkowitą. Sama zmiana oczekiwania nie zastępuje testów poprawności liczenia.
- `playwright.config.ts` dodaje projekt `api` tylko po ustawieniu `REZERWO_API_URL`. Domyślne `npm test` bez tego ustawienia nie wykrywa regresji kontraktu; potrzebne jest osobne uruchomienie projektu `api` przeciw właściwej wersji działającego API.
- `tests/booking.spec.ts` oraz `tests/admin-rooms.spec.ts` sprawdzają interfejs na danych przykładowych, nie wartości z rzeczywistego API. Nie wymagają zmiany z powodu niewidocznego w UI pola i nie dowodzą jego poprawności. `web/packages/api-client/src/index.test.ts` również mockuje odpowiedź bez nowego pola.

## rezerwo-reports

Raport czyta schemat SQLite bezpośrednio, a nie odpowiedź `GET /rooms`, więc dodanie pola API nie wymusza zmiany jego kodu ani eksportu. Istnieje jednak istotna rozbieżność semantyczna:

- `definicje.md` określa tydzień od poniedziałku 00:00 czasu biura i nazwę `bookings_in_week`, deklarując zgodność liczb między systemami. Plan API określa 06:00 i `weekly_booking_count`.
- `raport_tygodniowy.py`, `_week_bounds` i `rows_for_report`, rzeczywiście stosuje granice 00:00; `rows_as_json` eksportuje `bookings_in_week`. Na przykład w poniedziałek 14.12.2026 o 00:30 w Warszawie raport wybierze tydzień od 14.12, a planowane API tydzień od 7.12. Różne zestawy rezerwacji mogą dać różne wyniki. Także po 06:00 granice przedziałów pozostają różne, choć przy danych przestrzegających godzin pracy rezerwacje w przedziale 00:00–06:00 nie powinny występować.
- `tests/test_raport.py` utrwala zarówno przełączenie tygodnia o 00:30, granice północy i DST, jak i nazwę pola JSON. Te testy nie zmienią się od samej zmiany API; nie sprawdzają zgodności z nowym licznikiem.
- `sql/office_utilization.sql` grupuje dane `booking_fact` według tygodnia kalendarzowego, a `sql/manager_digest.sql` i `sql/room_history.sql` agregują po lokalnym dniu z `room_occupancy_day`. Nie wykazano ich wywołania przez tygodniowy raport ani zależności od `GET /rooms`. Jeśli mają przedstawiać tę samą metrykę, wymagają osobnego przeglądu źródła i rozdzielczości danych: agregacja dzienna sama nie pozwala rozdzielić poniedziałku o 06:00.

**Decyzja poza zakresem implementacji:** ustalić z właścicielem metryki, czy API i raport mają pozostać różnymi metrykami, czy należy uzgodnić regułę, nazwę i kontrakt eksportu. Nie zmieniać raportu ani jego utrwalonych testów tylko po to, by dopasować je do planu API.

## Luki i testy przed wdrożeniem

1. Dodać test HTTP `GET /rooms` na odizolowanych danych SQLite, z odczytem JSON i dokładnym przypisaniem identyfikatorów sal do liczników. `HttpSmokeTests.cs` sprawdza obecnie status i dostępność strefy Lizbony, ale nie licznik ani pełny kontrakt.
2. Użyć `ApiFactory.Clock` i `Clock.AdjustTime` dla chwili wcześniejszej niż domyślna. Sprawdzić tę samą chwilę między poniedziałkowymi granicami Warszawy i Lizbony, w tym moment tuż przed 06:00 i dokładnie o 06:00 czasu biura.
3. Pokryć początek włącznie, koniec wyłącznie, rezerwację zaczętą przed tygodniem, anulowaną, salę bez pasujących rezerwacji oraz nieaktywną salę. Dane o 06:00 są syntetyczne: nie spełniają normalnych godzin pracy biura i nie powinny być tworzone przez API rezerwacji.
4. Pokryć tydzień ze zmianą czasu i niezależnie zweryfikować obie lokalne granice; dodać testy `officeId`, mieszanej wielkości liter w `equipment` oraz ich kombinacji. Sprawdzić, że pozostałe trasy nie dostają nowego pola.
5. Sprawdzić porównania dat w SQLite dla formatów faktycznie obsługiwanych przez aplikację. Kolumna jest typu `TEXT`, a parser raportu dopuszcza zarówno separator `T`, jak i spację; porównywanie tekstowe różnych formatów bez normalizacji może błędnie traktować granice. Nie zakładać na tej podstawie, że takie mieszane dane już istnieją.
6. Po wdrożeniu uruchomić test kontraktu E2E z `REZERWO_API_URL`. Jeśli później zostanie uzgodniona wspólna metryka z raportem, dodać niezależny test porównawczy na tych samych danych, obejmujący poniedziałek przed 06:00, różne strefy i zmianę czasu.

Analiza statyczna; testów ani usług nie uruchamiano. Brak pliku `REZ-101-with-lsp` oznacza, że ewentualnych dodatkowych ustaleń z tego planu nie zweryfikowano.
