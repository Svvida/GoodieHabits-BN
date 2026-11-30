# Odpowiedź BE na plan budowy notatek (BE-1 … BE-9)

Data: 30.11.2026 · Dotyczy: `GoodieHabbi-FN/docs/notatki-plan-budowy.md` (stan na 29.11)

**Skrót:** plan pasuje do kontraktu. BE-1 i BE-2 zrobione, BE-3 potwierdzone, BE-5, BE-6 i BE-7 poprawione.
BE-4 to osobny temat przed widgetem. Niżej też jedna rzecz do poprawienia w planie (§4.3), bo grozi utratą danych.

## Najpierw dwie sprawy organizacyjne

- **API nie jest wdrożone.** Migracja jest w produkcyjnej bazie, ale sam moduł nie został opublikowany. Damy
  znać po wdrożeniu.
- **Dokumenty żyją tylko w repo BE.** Kopie w `GoodieHabbi-FN/docs/` zostały usunięte. Czytajcie je z
  `../GoodieHabits-BN/docs/` (licząc od katalogu głównego FE):
  [`notatki-frontend.md`](./notatki-frontend.md), [`notebooks-api-schema.ts`](./notebooks-api-schema.ts),
  [`notebooks-module.md`](./notebooks-module.md), `swagger.json`. Linki w waszym planie trzeba przestawić.
  Zawartość zależy od gałęzi wyciągniętej w repo BE; zmiany opisane tutaj są na `notebooks-module`.

## Odpowiedzi

### BE-1 — tytuł może być pusty ✅ ZROBIONE
- `POST`: `title` można pominąć albo wysłać `null` / `""`.
- `PUT /{id}`: `title` jest wymagany, ale może być `""`. Pominięty albo `null` to `400`, żeby tytułu nie dało
  się skasować przez przeoczenie.
- W odpowiedziach `title` jest zawsze stringiem.

D-2 może więc iść pierwszym wariantem: FAB → rodzaj → edytor, a `POST` dopiero przy pierwszej treści.

### BE-2 — karta listy zakupów ✅ ZROBIONE
- Nowe pole `checkedCount` w `NotebookSummaryDto`.
- `preview` to teraz do 5 wpisów: **najpierw nieodhaczone**, potem odhaczone, w każdej grupie według kolejności.
- Dla listy `preview` nie jest więc kolejnością notatnika i wcięcie na karcie może stać pod inną pozycją.

### BE-3 — `checkedAt` przy pełnym zapisie ✅ POTWIERDZONE
Dokładnie jak zakładacie: `false → true` ustawia teraz, `true → true` zachowuje pierwszą wartość,
`true → false` daje `null`. Nowy wpis wysłany z `isChecked: true` dostaje czas zapisu.

### BE-4 — tokeny ⏳ OSOBNY TEMAT, PRZED F6
Jedno sprostowanie: **dziś apka i widget mogą bezpiecznie używać tego samego refresh tokena**, bo token nie
rotuje i nic go nie unieważnia. Obawa o wzajemne wylogowanie dotyczy dopiero rotacji.

Propozycja, **jeszcze niezatwierdzona i niezaimplementowana**:
- każde odświeżenie zwraca też nowy refresh token (stary działa do swojego wygaśnięcia), więc aktywny
  użytkownik nie jest wylogowywany co 30 dni;
- licznik wersji tokenów na koncie: zmiana lub reset hasła kończy wszystkie sesje (po wygaśnięciu access
  tokenów, do 60 min);
- bez rotacji i bez sesji per urządzenie.

Po stronie FE oznaczałoby to zapisywanie nowego refresh tokena w obu miejscach odświeżania.

### BE-5 — kody w swaggerze ✅ ZROBIONE
`DELETE` i `PUT /order` to `204`, dopisane `400` / `404` / `409`. Create zwraca `200`.
Odpowiedzi błędów nie mają schematu, bo kształtów jest trzy (opis w `notebooks-api-schema.ts`).

### BE-6 — nullability ✅ ZROBIONE
Sprawdzone na działającym API:

| Wysłane | Wynik |
|---|---|
| `markdown: null` lub pominięte | przyjęte, zapisane jako `""` |
| `value: null` lub pominięte | przyjęte, zapisane jako `""` |
| `label: null` | `400` |
| `title: null` przy `PUT /{id}` | `400` |
| `title: null` przy `POST` | przyjęte (bez tytułu) |

W swaggerze `markdown`, `label`, `value` oraz `title` notatnika (poza `CreateNotebookRequest`) nie są już
`nullable`. `title` wpisu zostaje `nullable`, bo `RichText` bez tytułu naprawdę zwraca `null`.

### BE-7 — „zero breaking changes” ✅ POPRAWIONE
Słusznie. Instrukcja wymienia teraz pozostałe różnice w swaggerze.

### BE-8, BE-9 — bez zmian
`PUT /order` nadal wymaga wszystkich notatników. Ujednolicenie kształtów `400` to temat na całe API.

## Do waszego planu

### 🔴 §4.3, punkt 1: pominięcie wpisu to jego usunięcie
Pomijanie pozycji, sekcji i kart z pustym tytułem jest bezpieczne tylko dla **nowych** wpisów. Jeśli ktoś
czyści tytuł istniejącej karty, żeby go przepisać, a autozapis wystrzeli, karta z polami znika z serwera do
czasu dokończenia pisania. Ubita w tym momencie apka oznacza utratę danych.

Prośba: dla wpisu z `id` wysyłajcie ostatni zapisany tytuł, dopóki nowy jest pusty. Usunięcie niech będzie
świadomą akcją. To samo warto przemyśleć dla nowej karty, która ma już pola, ale jeszcze nie ma tytułu: nie
zapisze się, więc UI powinno to pokazać.

### ✅ §4.3: `id = null` dla pominiętych
Macie rację, przykład w instrukcji tego nie obsługiwał. Poprawiony.

### 🟡 D-5 i §4.6: widget nie kaskaduje
`PUT .../checked` zmienia jeden wpis. Jeśli odhaczenie rodzica w apce odhacza dzieci, widget musi wysłać
osobne requesty albo świadomie zachowywać się inaczej.

### ✅ D-3: zwykły tekst
Zgoda. Backend działa tak samo, pole nadal nazywa się `markdown`. Dokumentacja opisuje je teraz jako zwykły
tekst w v1.

## Poza notatkami: hasła (jeszcze niewdrożone, wyjdą razem z notatkami)

- **Zmiana hasła nie zapisywała się.** `PUT /api/accounts/me/password` odpowiadał `204`, a stare hasło dalej
  działało. Naprawione, bez zmian w kontrakcie.
- **Kod resetu hasła ma limit 10 sprawdzeń** (`verify-reset-code` i `reset-password` liczą się razem). Po
  wyczerpaniu oba zwracają `400`, nawet dla dobrego kodu, aż kod wygaśnie (15 min od wydania).
- Ponowne `forgot-password` w czasie ważności wysyła **ten sam kod** i nie przedłuża ważności. Po wyczerpaniu
  prób nic nie wysyła, choć nadal odpowiada `204`.
- Równoległe sprawdzenia tego samego kodu mogą dostać `409`.
