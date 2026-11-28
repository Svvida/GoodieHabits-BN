# Notatki — instrukcja dla zespołu FE

Nowy moduł backendu: **notatki, listy zakupów i katalogi** — zamiennik Google Keep, razem z widgetem na
telefon.
Typy TypeScript: [`docs/notebooks-api-schema.ts`](./notebooks-api-schema.ts).
Pełny kontrakt: [`docs/swagger.json`](./swagger.json). Decyzje i uzasadnienia: [`docs/notebooks-module.md`](./notebooks-module.md).

**TL;DR**
1. 🟢 11 nowych endpointów pod `/api/notebooks`. Nic istniejącego się nie zmieniło — **zero breaking changes**.
   (W `swagger.json` endpoint `GET /api/user-profiles/{id}` ma teraz poprawnie opisane cztery warianty
   odpowiedzi — to poprawka dokumentacji, API działa jak dotąd.)
2. 🔴 Zapis edytora (`PUT /notebooks/{id}/entries`) to **pełne zastąpienie listy**. Czego nie wyślesz — znika.
   Po każdym zapisie **przejmij `id` z odpowiedzi**, wysyłaj `isChecked` i trzymaj **jeden zapis naraz**.
3. 🟡 Treść wpisu (`body`) rozróżnia pole `type`, które musi się zgadzać z `kind` wpisu.
4. 🟡 Markdown renderujesz **z wyłączonym HTML-em**. Backend go nie sanityzuje.
5. 🟡 Każdy zapis zwraca **cały notatnik** — repaint robisz z jednej odpowiedzi. Wyjątki: `DELETE` i
   `PUT /order` zwracają `204`.

---

## 1. Model: notatnik i jego wpisy

**Notatnik** ma tytuł, kolor, przypięcie, archiwum i **rodzaj** (`kind`), który wybiera renderer i jest
**niezmienny po utworzeniu**. W środku jest **płaska, uporządkowana lista wpisów**.

| `kind` notatnika | Do czego | Dozwolone wpisy |
|---|---|---|
| `Note` | szybka notatka (np. na widget) | `RichText`, `Section` |
| `Checklist` | lista zakupów | `ChecklistItem`, `RichText`, `Section` |
| `Catalog` | „jak prać pościel" — karty z polami | `CatalogItem`, `RichText`, `Section` |

| `kind` wpisu | `title` | `body` |
|---|---|---|
| `RichText` | opcjonalny | **wymagany** `{ type: "RichText", markdown }` |
| `ChecklistItem` | wymagany | opcjonalny `{ type: "ChecklistItem", quantity?, unit?, note? }` |
| `CatalogItem` | wymagany | opcjonalny `{ type: "CatalogItem", fields: [{ label, value }], note? }` |
| `Section` | wymagany | **brak** — to nagłówek dla wpisów pod nim |

Zwykła notatka to po prostu notatnik `Note` z jednym wpisem `RichText`.

```json
{
  "id": 17, "title": "Pranie", "kind": "Catalog", "colorHex": null, "isPinned": false, "isArchived": false,
  "entries": [
    { "id": 32, "kind": "Section", "title": "Sypialnia", "indent": 0, "isChecked": false, "checkedAt": null, "body": null },
    { "id": 33, "kind": "CatalogItem", "title": "Pościel", "indent": 0, "isChecked": false, "checkedAt": null,
      "body": { "type": "CatalogItem", "fields": [ { "label": "Temperatura", "value": "30 °C" } ], "note": null } }
  ]
}
```

Dwie rzeczy, o które łatwo się potknąć:

- **Nie ma pola `position`/`order` — kolejność w tablicy JEST kolejnością.** Dotyczy wpisów i notatników.
- **`type` w `body` może stać w dowolnym miejscu obiektu**, ale musi być. Brak albo nieznana wartość = `400`
  z błędem pod kluczem `$.entries[0].body`. `type` niezgodny z `kind` wpisu = `400`.

Pusta opcjonalna treść (pozycja bez ilości/jednostki/notatki, katalog bez pól) wraca jako `body: null`, nie `{}`.

---

## 2. Siatka notatników i widget

```
GET /api/notebooks                 → siatka (bez archiwum): przypięte najpierw, potem ręczna kolejność
GET /api/notebooks?archived=true   → archiwum
GET /api/notebooks/{id}            → cały notatnik
```

Lista zwraca **karty z podglądem** (`NotebookSummaryDto`): metadane, `entryCount`, `uncheckedCount` (nieodhaczone
pozycje listy; dla notatek i katalogów `0`) i `preview` — **pierwsze 5 wpisów według kolejności**.

- ⚠️ `preview` zawiera **także odhaczone** pozycje. Jeśli na karcie chcesz pokazywać tylko to, co zostało do
  kupienia, odfiltruj po stronie klienta (i użyj `uncheckedCount` do „+3 więcej").
- ⚠️ Markdown w podglądzie jest **ucięty do 300 znaków** — czasem w środku składni (`**pogrub`). Renderuj
  podgląd tolerancyjnie albo jako zwykły tekst. Pełna treść jest w `GET /{id}`.
- **Widget nie ma osobnego endpointu.** „Moje przypięte" = `GET /api/notebooks` i filtr `isPinned`;
  widget jednej notatki = `GET /api/notebooks/{id}`. Po odhaczeniu z widgetu odpowiedź to cały notatnik —
  odśwież widget z niej, bez dodatkowego `GET`.

**Tworzenie** (`POST /api/notebooks`) wstawia notatnik **na górę siatki** (jak Keep). Możesz od razu wysłać
`entries` — szybka notatka albo lista w jednym wywołaniu. `kind` domyślnie `Note`. Limit: **200 notatników** →
dalej `409`.

**Edycja metadanych** (`PUT /api/notebooks/{id}` z `{ title, colorHex }`) to **pełne zastąpienie**:
⚠️ pominięty albo `null` `colorHex` **resetuje kolor**. Kolor to `#RRGGBB`; wraca zawsze wielkimi literami.

**Przypięcie / archiwum**: `PATCH /{id}/pinned { isPinned }`, `PATCH /{id}/archived { isArchived }` —
idempotentne. Archiwizacja **nie odpina** — jeśli chcesz zachowania z Keepa („archiwizuj = odepnij"), wyślij
oba wywołania.

### Zmiana kolejności

```ts
PUT /api/notebooks/order   { notebookIds: number[] }   → 204
```

- Lista musi zawierać **dokładnie wszystkie** notatniki użytkownika — **łącznie z archiwalnymi** — bez
  duplikatów. Pobierz więc obie listy (`GET` i `GET ?archived=true`) i wyślij je sklejone.
- Brak/nadmiar/cudze id = `400`. Najczęściej znaczy to „lista jest nieaktualna" (np. notatnik utworzony na
  innym ekranie) — **przeładuj i powtórz**.
- Przypięte układasz jak każde inne — „przypięte najpierw" backend nakłada przy odczycie.

---

## 3. Edytor: zapis całej listy

```ts
PUT /api/notebooks/{id}/entries   { entries: NotebookEntryInput[] }   → NotebookDto
```

To **jeden endpoint na wszystko**: dodanie, edycja, usunięcie, wcięcie i zmiana kolejności. Wpis **z `id`**
jest aktualizowany w miejscu (id zostaje — widget i odhaczanie na nim polegają), wpis **bez `id`** jest
tworzony, a istniejące wpisy, **których nie wysłałeś, są usuwane**. Zapis jest atomowy: błąd w jednym wpisie =
nic się nie zmienia.

Trzy zasady, bez których edytor będzie gubił dane:

1. 🔴 **Przejmuj `id` z odpowiedzi.** Nowy wpis dostaje id dopiero w odpowiedzi. Jeśli następny zapis wyśle go
   znowu bez id, backend usunie stary i utworzy nowy — id się zmieni, a widget straci wpis.
2. 🔴 **Wysyłaj `isChecked`.** Pole domyślnie jest `false`, więc zapis listy bez niego **odznacza wszystko**.
3. 🔴 **Jeden zapis naraz.** Przy debounce'owanym zapisie nie wysyłaj kolejnego, zanim nie wróci poprzedni —
   inaczej dwa zapisy z tym samym nowym wpisem (bez id) utworzą go dwa razy. Wzorzec:

   ```ts
   // Każdy lokalny wpis ma własny klucz klienta (key), niezależny od id z serwera.
   let inFlight = false;
   let dirty = false;

   async function save() {
     if (inFlight) { dirty = true; return; }           // zapisz jeszcze raz po powrocie
     inFlight = true;
     const sent = local.map(e => ({ ...e }));           // migawka tego, co wysyłamy
     try {
       const res = await api.put(`/notebooks/${id}/entries`, { entries: sent.map(toInput) });
       // Odpowiedź ma te same wpisy w tej samej kolejności co `sent` → mapuj po indeksie MIGAWKI,
       // a id przypisuj po kluczu — użytkownik mógł w międzyczasie coś dopisać.
       const idByKey = new Map(sent.map((e, i) => [e.key, res.data.entries[i].id]));
       local = local.map(e => (e.id == null && idByKey.has(e.key) ? { ...e, id: idByKey.get(e.key) } : e));
     } finally {
       inFlight = false;
     }
     if (dirty) { dirty = false; await save(); }
   }
   ```

- **Pusta tablica czyści notatnik.** Zawsze wysyłaj całą listę, nigdy deltę.
- `id`, który nie jest wpisem **tego** notatnika = `404` (backend nigdy nie tworzy wpisu „po cichu").
- Zmiana `kind` wpisu w miejscu jest dozwolona (o ile pasuje do rodzaju notatnika) — id zostaje.
- Limit: **500 wpisów** na notatnik.

### Wcięcia (podpunkty)

`indent: 1` oznacza „pod pozycją powyżej" — jeden poziom, jak w Keepie. Zasady (inaczej `400`):

- wcięte mogą być tylko `ChecklistItem` i `CatalogItem`,
- **pierwszy wpis nie może być wcięty**,
- wcięty wpis musi stać **bezpośrednio po innej pozycji** (wciętej lub nie) — nie po `Section` ani `RichText`.

⚠️ Gdy użytkownik usuwa pozycję-rodzica, a nad jej dziećmi zostaje nagłówek albo tekst (albo nic), **wyzeruj
wcięcie dzieci** przed zapisem — inaczej zapis odbije się `400`.

---

## 4. Lista zakupów: odhaczanie

```ts
PUT /api/notebooks/{id}/entries/{entryId}/checked   { isChecked: true }   → NotebookDto
```

Wysyłasz **intencję**, nie przełącznik — dwa razy `true` zostawia jedno odhaczenie, a `checkedAt` zostaje
z pierwszego razu. Bezpieczne do powtórzenia z kolejki offline. Odhaczyć da się tylko `ChecklistItem`.

**Odhaczone na dół — tylko w widoku.** Backend trzyma kolejność, w jakiej ją zapisałeś. Zalecamy sortować
odhaczone na dół **przy renderowaniu**, a do zapisu wysyłać kolejność danych. Grupuj przy tym rodzica z jego
wciętymi dziećmi — inaczej odhaczony rodzic odjedzie od swoich nieodhaczonych podpunktów (a ich wcięcie przy
następnym zapisie złamie zasady z §3).

`uncheckedCount` z karty to gotowy licznik „zostało do kupienia".

---

## 5. Katalog: karty z polami

`CatalogItem` to karta z parami `{ label, value }` — „Temperatura / 30 °C", „Cykl / delikatny". Kolejność pól
to kolejność w tablicy.

- `label` jest **wymagany** (≤ 60 znaków), `value` **może być pusty** (≤ 500) — to pole jeszcze nieuzupełnione.
- Maks. **30 pól** na kartę, plus opcjonalna `note` (≤ 500).
- Etykiety to wolny tekst — nie ma zdefiniowanych szablonów. Jeśli chcesz podpowiadać etykiety, zbierz je
  z istniejących kart w tym notatniku.

---

## 6. Tekst (markdown)

`RichText` przechowuje **markdown** — format na zawsze, eksportowalny, renderowany przez każdą bibliotekę.

- 🔴 **Renderuj z wyłączonym surowym HTML-em**, a linki ogranicz do `http(s)://` i `mailto:`. Backend zapisuje
  tekst dosłownie i go **nie sanityzuje** — to renderer jest zabezpieczeniem.
- Limit: **20 000 znaków** na wpis. Pusty string to legalna pusta notatka.
- ⚠️ Backend **przycina białe znaki na obu końcach** każdego stringa w requeście — markdown też. Wcięta
  pierwsza linia albo blok kodu na samym początku straci wcięcie. Na razie świadomie tak zostaje.

---

## 7. Wyszukiwanie

```
GET /api/notebooks?search=pościel 30
```

- Tekst jest dzielony na słowa i **każde słowo musi wystąpić** gdzieś w notatniku — w tytule albo w dowolnym
  wpisie (tytuły, notatki, markdown, etykiety i wartości pól). „pościel 30" znajdzie katalog prania, choć
  słowa są w różnych miejscach.
- Wynik ma **ten sam kształt** co siatka (karty z podglądem), w tej samej kolejności.
- **Bez `archived` wyszukiwanie obejmuje też archiwum** (jak Keep) — grupuj wyniki po `isArchived`.
  Z jawnym `archived=false|true` przeszukuje tylko jedną stronę.
- Wielkość liter **nie ma znaczenia** (też dla polskich liter: „POŚCIEL" = „Pościel").
- ⚠️ **Ogonki mają znaczenie**: „maka" **nie** znajdzie „mąka". Klawiatura telefonu zwykle wpisuje ogonki,
  więc na razie tak zostaje.
- `%` i `_` są zwykłymi znakami, nie wildcardami.
- Limit: **100 znaków, 10 słów** (inaczej `400`). Debounce'uj pole wyszukiwania (~300 ms).

---

## 8. Offline i ponawianie

| Operacja | Bezpieczna do powtórzenia? |
|---|---|
| `PUT .../entries` (zapis listy) | ✅ tak — ten sam payload = ten sam stan |
| `PUT .../checked` (odhaczenie) | ✅ tak — niesie intencję |
| `PATCH pinned/archived`, `PUT /{id}`, `PUT /order` | ✅ tak |
| `POST /notebooks`, `POST .../entries` (dopisanie) | ❌ nie — ponowienie po zgubionej odpowiedzi utworzy duplikat |

Duplikat po `POST` jest rzadki, widoczny i usuwalny jednym tapnięciem — akceptujemy to. Jeśli kolejkujesz
zapisy offline, preferuj `PUT .../entries` nad seriami `POST`.

---

## 9. Limity

| Co | Limit |
|---|---|
| notatniki na użytkownika | 200 (`409`) |
| wpisy w notatniku | 500 |
| tytuł notatnika / wpisu | 100 / 200 |
| markdown | 20 000 |
| `note` pozycji / karty | 500 |
| `unit` | 20 |
| `quantity` | 0 – 1 000 000 |
| pola karty | 30 (etykieta 60, wartość 500) |
| wyszukiwanie | 100 znaków, 10 słów |

---

## 10. Błędy

`400` przychodzi w **trzech kształtach**, zależnie od warstwy, która odrzuciła request — obsłuż wszystkie:

```jsonc
// 1. Zły JSON / brak lub nieznany "type" w body
{ "title": "One or more validation errors occurred.", "status": 400,
  "errors": { "$.entries[0].body": ["The \"type\" property is required here (RichText, ChecklistItem, CatalogItem)."] } }

// 2. Walidacja pól
{ "title": "One or more validation errors occurred.", "statusCode": 400,
  "errors": { "Entries": ["The first entry cannot be indented."], "Entries[0].Indent": ["A Section entry cannot be indented."] } }

// 3. Reguły domeny, 404, 409
{ "message": "A Catalog notebook cannot contain ChecklistItem entries.", "statusCode": 400, "timestamp": "…" }
```

Uwaga: kształt 1 ma `status`, a 2 i 3 mają `statusCode`.

| Kod | Kiedy |
|---|---|
| `400` | niedozwolony rodzaj wpisu, złe wcięcie, `type` ≠ `kind`, przekroczony limit, zły kolor, nieaktualna lista w `PUT /order` |
| `404` | cudzy albo nieistniejący notatnik; wpis spoza tego notatnika (w zapisie listy i w odhaczaniu) |
| `409` | 201. notatnik |

Cudze zasoby to zawsze `404`, nigdy `403` — nie zdradzamy, że istnieją.
