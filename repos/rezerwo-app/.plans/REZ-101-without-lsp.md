# REZ-101: Tygodniowa liczba rezerwacji sal — plan zweryfikowany bez LSP

## Cel i zakres

Dodaj całkowite pole `weekly_booking_count` do każdej sali zwracanej przez
`GET /rooms`. Zliczaj wyłącznie potwierdzone rezerwacje według czasu ich
rozpoczęcia. Aktywna sala bez pasujących rezerwacji ma pozostać na liście
z licznikiem zero.

Zachowaj filtr `officeId` i obecne porównanie `equipment` bez rozróżniania
wielkości liter. Nie zmieniaj innych tras, w tym odpowiedzi administracyjnych
i dostępności. UI, wykresy i eksporty pozostają poza zakresem.

## Reguła tygodnia

Tydzień finansowy trwa od poniedziałku o 06:00 czasu lokalnego biura włącznie
do następnego poniedziałku o 06:00 wyłącznie. Każde biuro ma własną strefę
czasową; obie granice należy wyznaczyć lokalnie i osobno przeliczyć na UTC.

Źródło: OpenWiki, strona `openwiki/week-policy.md`, sekcja **Finance week**.

## Ustalenia z kodu

- `RoomsController.List` pobiera aktywne sale, filtruje wyposażenie w pamięci
  przez `StringComparer.OrdinalIgnoreCase` i jako jedyny w kodzie API tworzy
  odpowiedź `Room`. `RoomRow` nie zawiera obecnie strefy biura.
- `TimeProvider` jest zarejestrowany w `Program.cs`. `ApiFactory` zastępuje
  go przez `FakeTimeProvider` i używa osobnej tymczasowej bazy SQLite.
  Uruchomienie aplikacji wykonuje migracje i wypełnia bazę danymi demo.
- W `api/lib/Rezerwo.Finance.Weeks.dll` metoda
  `LocalDay(DateTimeOffset, TimeZoneInfo)` zwraca `DateOnly`, nie chwilę UTC.
  `Bounds(DateOnly, TimeZoneInfo)` zwraca parę wartości `DateTime`.
  W sprawdzonych przypadkach są to lokalne poniedziałki o 06:00 z
  `DateTimeKind.Unspecified`, a nie granice UTC. `Bounds` sprawdza jedynie,
  czy parametr `zone` nie jest `null`; nie przelicza strefy. Sama data nie
  wystarcza do rozróżnienia poniedziałku przed 06:00 i po 06:00.
- `OccupancyWindow.ForOffice` wyznacza tydzień od północy, więc nie realizuje
  reguły finansowej 06:00. Nie należy zmieniać jej istniejącego zachowania.
- `bookings.starts_at_utc` jest w SQLite kolumną `TEXT`; istniejący zapis
  rezerwacji przekazuje do Dappera `UtcDateTime`. Indeks
  `ix_bookings_room_time` zaczyna się od `room_id` i `starts_at_utc`.

## Kroki implementacji

1. W `RoomsController` wstrzyknij `TimeProvider` obok `Db` i pobierz
   `GetUtcNow()` raz na żądanie.
2. W zapytaniu listy połącz `rooms` z `offices`, dodaj `time_zone` do
   `RoomRow` i zachowaj warunki `is_active=1` oraz `officeId`. Zachowaj
   dotychczasową deserializację wyposażenia, filtr i kształt pozostałych pól.
3. Dla każdej strefy biura przelicz bieżący czas na lokalny. Pobierz lokalną
   datę przez `FinanceWeek.LocalDay(now, zone)`; jeśli jest poniedziałek
   przed 06:00, cofnij tę datę o jeden dzień przed wywołaniem `Bounds`.
   W poniedziałek dokładnie o 06:00 użyj bieżącej daty.
4. Wywołaj `FinanceWeek.Bounds` dla tak dobranej daty i strefy. Traktuj
   otrzymane granice jako lokalne `DateTime` o `Kind.Unspecified`;
   przelicz każdą osobno przez `TimeZoneInfo.ConvertTimeToUtc`, aby uwzględnić
   różne offsety po zmianie czasu. Nie porównuj tych lokalnych wartości
   bezpośrednio z `starts_at_utc` ani nie dodawaj siedmiu dni do granicy UTC.
5. Zlicz w SQLite rezerwacje `status='confirmed'`, dla których
   `starts_at_utc >= startUtc AND starts_at_utc < endUtc`, grupując po
   `room_id`. Przekazuj granice jako parametry UTC `DateTime`, zgodnie ze
   sposobem zapisu w `BookingService`. Zastosuj granice właściwego biura;
   np. wykonaj agregację dla każdego biura, zamiast zapytania dla każdej sali.
   Brak wyniku agregacji dla sali oznacza zero, nie odrzucenie sali.
6. Dodaj `int weekly_booking_count` do istniejącego rekordu `Room` w
   `RoomModels.cs` i przekaż wyliczoną wartość przy mapowaniu w `List`.
   Nie zmieniaj `Availability` ani modeli pozostałych tras.

## Kryteria akceptacji i testy

- Dodaj testy HTTP w `api/tests/Rezerwo.Api.Tests/`, korzystając z
  `ApiFactory.Clock` i JSON, bez nowego typu odpowiedzi C#.
- Ustaw zegar przez `Clock.AdjustTime` przed uruchomieniem aplikacji. Po
  uruchomieniu usuń z jej tymczasowej bazy rezerwacje demo i wstaw własne
  dane testowe, aby liczniki nie zależały od seeda. Nie korzystaj z bazy
  deweloperskiej ani produkcyjnej.
- Dla `2026-11-30T05:30:00Z` sprawdź jednocześnie Warszawę i Lizbonę.
  Granice Warszawy to `2026-11-30T05:00:00Z` i `2026-12-07T05:00:00Z`;
  granice Lizbony to `2026-11-23T06:00:00Z` i `2026-11-30T06:00:00Z`.
  Sprawdź dokładne identyfikatory sal i liczniki.
- Sprawdź chwilę przed 06:00 lokalnie i dokładnie 06:00 w poniedziałek,
  początek tygodnia włącznie oraz koniec wyłącznie. Rezerwacja, która
  zaczęła się przed tygodniem i tylko na niego nachodzi, nie jest liczona.
  Rezerwacja anulowana nie jest liczona.
- Rezerwacje na granicy 06:00 i nachodzące na nią to syntetyczne dane
  wstawiane bezpośrednio do bazy testowej: nie spełniają reguły godzin pracy
  biura 08:00–20:00 i nie powinny być tworzone przez API.
- Sprawdź tydzień obejmujący zmianę czasu, np. dla Warszawy granice
  `2026-03-23T05:00:00Z` i `2026-03-30T04:00:00Z`.
- Sprawdź salę z zerem, wykluczenie nieaktywnych sal, `officeId` i
  porównanie `equipment` bez rozróżniania wielkości liter. Zweryfikuj, że
  nowe pole występuje tylko w odpowiedzi `GET /rooms`, a odpowiedzi
  dostępności i administracyjne pozostają bez zmian.

## Weryfikacja planu

Sygnatury i przykładowe wyniki biblioteki sprawdzono przez refleksję .NET,
bez LSP. Zweryfikowano granice obu biur w poniedziałek przed i po 06:00
oraz tydzień obejmujący zmianę czasu. Zachowanie parametru `zone` w `Bounds`
potwierdzono później przez LSP. Testy implementacji pozostają do wykonania
po jej napisaniu.
