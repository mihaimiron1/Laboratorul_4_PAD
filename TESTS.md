# Testele: ce verifică și ce le face să pice

Fiecare microserviciu are 5 teste unit și 5 de integrare, rulate de pipeline-ul lui înainte de deploy.

```powershell
dotnet test                                   # toate (20)
dotnet test tests/Books.UnitTests             # Books, doar unit (fără Docker)
dotnet test tests/Books.IntegrationTests      # Books, doar integrare (pornește Docker)
dotnet test tests/Authors.UnitTests           # Authors, doar unit
dotnet test tests/Authors.IntegrationTests    # Authors, doar integrare
```

## Două tipuri de teste

| | Unit (5) | Integrare (5) |
|---|---|---|
| Ce testează | `BookService` / `AuthorService` singur: regulile de validare și cache-ul | API-ul complet, prin cereri HTTP reale |
| Dependențe | False: repository în memorie, cache în memorie, ceas fixat la 3 dec 2026 (și un serviciu Books fals, la Authors) | Reale: DynamoDB Local și Valkey pornite în Docker (Testcontainers). La Authors, serviciul Books e înlocuit cu unul fals, care primește cereri HTTP reale |
| Viteză | ~50 ms în total | ~0,3 s plus ~10 s pornirea containerelor |
| Prinde | Greșeli de logică | Greșeli de integrare: maparea în DynamoDB, coduri HTTP, headere, serializare JSON |

## Books — teste unit — `tests/Books.UnitTests/BookServiceTests.cs`

| # | Test | Ce verifică | O schimbare care îl face să pice (verificată) |
|---|---|---|---|
| U1 | `Create_ValidBook_IsSavedWithNewId` | O carte validă primește un Id nou, titlul e curățat de spații și cartea ajunge în baza de date | Se scoate `.Trim()` de la titlu în `BookService.CreateAsync` |
| U2 | `Create_YearInTheFuture_IsRejected` | Anul nu poate fi în viitor (după anul curent) | Condiția `request.Year > currentYear` devine `> currentYear + 1` |
| U3 | `Create_EmptyTitle_IsRejected` | Un titlu format doar din spații e respins, iar nimic nu se salvează | `IsNullOrWhiteSpace(request.Title)` devine `IsNullOrEmpty(...)` |
| U4 | `Get_SecondCall_IsServedFromCache` | A doua citire a aceleiași cărți vine din cache, deci baza e citită o singură dată | `JsonCache` nu mai salvează în cache (`if (value is not null)` devine `if (value is null)`). Pică și I5. |
| U5 | `Update_RemovesOldVersionFromCache` | După modificare, cache-ul nu mai dă versiunea veche a cărții | Se șterge `cache.RemoveAsync($"book:{id}")` din `UpdateAsync` |

## Books — teste de integrare — `tests/Books.IntegrationTests/BooksApiTests.cs`

| # | Test | Ce verifică | O schimbare care îl face să pice (verificată) |
|---|---|---|---|
| I1 | `PostThenGet_ReturnsTheSameBook` | `POST /books` dă 201, iar `GET /books/{id}` întoarce exact aceeași carte, cu toate câmpurile | Genul nu mai e citit din DynamoDB (`FromItem` în `DynamoBookRepository`) |
| I2 | `Get_UnknownId_Returns404` | Un Id inexistent dă 404, nu 200 cu răspuns gol | `GET /books/{id}` întoarce mereu `Results.Ok(...)` |
| I3 | `Post_InvalidBook_Returns400WithTheWrongField` | Datele invalide dau 400, iar răspunsul spune care câmp e greșit (`year`) | Excepția de validare nu mai e prinsă (`throw;`) și serverul răspunde 500 |
| I4 | `SearchByAuthor_ReturnsOnlyThatAuthorsBooks` | Căutarea după autor nu ține cont de majuscule și întoarce doar cărțile acelui autor | Se scoate `.ToLowerInvariant()` din filtrul DynamoDB pentru autor |
| I5 | `SecondGet_IsServedFromCache` | Prima cerere are `X-Cache: MISS` (din DynamoDB), a doua `X-Cache: HIT` (din Valkey) | Headerul e mereu `"MISS"` |

## Authors — teste unit — `tests/Authors.UnitTests/AuthorServiceTests.cs`

| # | Test | Ce verifică | O schimbare care îl face să pice (verificată) |
|---|---|---|---|
| U6 | `Create_ValidAuthor_IsSavedWithTrimmedFields` | Un autor valid primește un Id nou, numele și țara sunt curățate de spații, iar autorul ajunge în baza de date | Se scoate `.Trim()` de la nume în `AuthorService.ToAuthor` |
| U7 | `Create_BirthYearInTheFuture_IsRejected` | Anul nașterii nu poate fi în viitor | Condiția `year > currentYear` devine `year > currentYear + 1` |
| U8 | `Create_EmptyName_IsRejected` | Un nume format doar din spații e respins, iar nimic nu se salvează | `IsNullOrWhiteSpace(request.Name)` devine `IsNullOrEmpty(...)` |
| U9 | `GetBooks_AsksBooksServiceForTheAuthorsName` | Cărțile unui autor se cer de la serviciul Books după **numele** autorului, iar pentru un autor inexistent Books nu e apelat deloc | În `GetBooksAsync` se trimite `id` în loc de `author.Name`. Pică și I10. |
| U10 | `Delete_RemovesAuthorFromCache` | După ștergere, cache-ul nu mai dă autorul șters | Se șterge `cache.RemoveAsync($"author:{id}")` din `DeleteAsync` |

## Authors — teste de integrare — `tests/Authors.IntegrationTests/AuthorsApiTests.cs`

| # | Test | Ce verifică | O schimbare care îl face să pice (verificată) |
|---|---|---|---|
| I6 | `PostThenGet_ReturnsTheSameAuthor` | `POST /authors` dă 201, iar `GET /authors/{id}` întoarce exact același autor, inclusiv `birthYear` | Anul nașterii nu mai e citit din DynamoDB (`FromItem` în `DynamoAuthorRepository`) |
| I7 | `Post_InvalidAuthor_Returns400WithTheWrongField` | Datele invalide dau 400, iar răspunsul spune care câmp e greșit (`birthYear`) | Excepția de validare nu mai e prinsă la `POST` (`throw;`) și serverul răspunde 500 |
| I8 | `ListByName_IgnoresCaseAndReturnsOnlyMatches` | `GET /authors?name=` nu ține cont de majuscule și întoarce doar autorii potriviți, ordonați după nume | Se scoate `.ToLowerInvariant()` din filtrul DynamoDB pentru nume |
| I9 | `Get_IsCached_AndUpdateClearsTheCache` | Prima citire e `MISS`, a doua `HIT`, iar după `PUT` din nou `MISS`, cu datele noi | Se șterge `cache.RemoveAsync($"author:{id}")` din `UpdateAsync` |
| I10 | `GetAuthorBooks_AsksBooksServiceByTheAuthorsName` | `GET /authors/{id}/books` trimite o cerere HTTP reală la `/books/search?author=<nume>` și dă mai departe răspunsul Books; autor inexistent → 404 | În `BooksClient` cererea devine `books/search?title=` |

Toate schimbările din coloana a patra au fost aplicate pe rând în cod. Fiecare a făcut să pice exact testul din rândul ei, iar celelalte au trecut. Excepțiile sunt U4, care pică și I5 (ambele verifică cache-ul de la Books), și U9, care pică și I10 (ambele verifică apelul Authors → Books).

## Cum arată în pipeline

1. Push pe `main` → GitHub Actions rulează **Build → Unit tests (5) → Integration tests (5)**.
2. Toate trec → bifă verde, apoi jobul **Deploy to AWS** publică noua versiune.
3. Un test pică → X roșu la pasul care a picat. Deploy-ul apare ca **skipped**, deci versiunea din cloud rămâne cea veche și funcțională.

Logul fiecărui pas arată numele testelor trecute și picate. Rezultatele se pot descărca și ca artifact (`books-test-results`, `authors-test-results`).

Cele două pipeline-uri sunt separate: o schimbare în `src/Authors.Api` sau `tests/Authors.*` pornește doar pipeline-ul Authors, iar una în `src/Books.Api` sau `tests/Books.*` doar pe cel Books. O schimbare în `src/Lab4.Common`, folosit de ambele, le pornește pe amândouă.

## Demonstrație „test care pică”

```powershell
# 1. strică intenționat o regulă, de exemplu U2: acceptă anii din viitor
#    src/Books.Api/BookService.cs:  request.Year > currentYear  ->  request.Year > currentYear + 1
git commit -am "demo: test care pică"; git push
# 2. pe GitHub: Unit tests (5) e roșu, Deploy to AWS e skipped
git revert HEAD --no-edit; git push
# 3. pipeline verde, deploy rulează din nou
```
