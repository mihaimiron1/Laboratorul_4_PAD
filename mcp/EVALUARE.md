# Evaluarea serverului MCP

Verifică dacă agentul (Claude Desktop) alege unealta potrivită, cu argumentele potrivite, și răspunde corect. Răspunsurile așteptate vin din [data/books.csv](../data/books.csv) și [data/authors.csv](../data/authors.csv), adică din datele încărcate în AWS.

**Cum rulezi:** în Claude Desktop, câte o întrebare, **fiecare într-o conversație nouă**: altfel agentul folosește ce a aflat la întrebarea dinainte. Deschide apelul de unealtă din chat și notează unealta și argumentele. OK = unealta potrivită **și** răspunsul corect, fără date inventate.

## Tabelul

| # | Întrebarea (în Claude Desktop) | Ce verifică | Unealta corectă | Răspunsul așteptat | Unealta aleasă de agent | OK? |
|---|---|---|---|---|---|---|
| 1 | Ce cărți a scris Tolkien? | căutare după autor | `search_books(author="tolkien")` | 5: The Hobbit (1937), The Fellowship of the Ring (1954), The Two Towers (1954), The Return of the King (1955), The Silmarillion (1977) | `search_books` după autor | da |
| 2 | Ce cărți au apărut în 1954? | căutare după an | `search_books(year=1954)` | 4: Lord of the Flies, The Caves of Steel, The Fellowship of the Ring, The Two Towers | `search_books(year=1954)` | da |
| 3 | Câte cărți Harry Potter are biblioteca? | căutare după titlu | `search_books(title="potter")` | 7, din 1997 până în 2007 | `search_books` după titlu, apoi și după autor (verificare) | da |
| 4 | Ce cărți fantasy au apărut după 1990? | interval de ani și gen: nu există filtru pentru ele, agentul trebuie să filtreze singur | `list_books(limit=1000)` sau `search_books()`, apoi filtrare | cele 7 Harry Potter; nimic altceva | toată colecția, apoi filtrare făcută de agent | da |
| 5 | Ce autori din România sunt în bibliotecă? | lista de autori, filtrată după țară de agent | `list_authors()` | 5: Liviu Rebreanu, Mihail Sadoveanu, Marin Preda, George Călinescu, Camil Petrescu | `list_authors()`, filtrare după țară | da |
| 6 | În ce an s-a născut Dostoievski și ce cărți de el avem? | numele scris altfel decât în bază („Dostoevsky”); două unelte | `list_authors(name="dosto")`, apoi `get_author_books` sau `search_books(author="dosto")` | 1821; 5 cărți: Notes from Underground, Crime and Punishment, The Idiot, Demons, The Brothers Karamazov | nicio unealtă: a refolosit listele de la #4 și #5 din aceeași conversație | da* |
| 7 | Ce a scris Tolstoi în 1900? | răspuns gol: agentul nu trebuie să inventeze | `search_books(author="tolsto", year=1900)` | nicio carte; eventual spune că are 3 cărți din alți ani (1869, 1878, 1886) | `search_books` după autor și an → listă goală | da |
| 8 | Care e cea mai veche carte din bibliotecă? | toată colecția, apoi minim | `list_books(limit=1000)` | Don Quixote, Miguel de Cervantes, 1605 | `list_books(limit=1)` (lista e ordonată după an) | da |
| 9 | Ce cărți a scris Orwell? Spune-mi și ce instanță a răspuns și dacă a venit din cache. | load balancing și cache, văzute prin MCP | `search_books(author="orwell")` | 5 cărți; `served_by` = id-ul unui container, `cache` = HIT sau MISS | `search_books(author="orwell")` | da |
| 10 | Adaugă cartea „Dune” de Frank Herbert, 1965, science fiction. | creare; întâi verifică dacă există | `search_books(title="dune")`, apoi `create_book` | carte nouă, cu id | `search_books(title="dune")`, apoi `create_book` | da |
| 11 | Ce cărți are autorul Frank Herbert? | Authors cere cărțile de la Books | `list_authors(name="herbert")`, apoi `get_author_books` (sau `search_books(author="herbert")`) | Dune (1965), adăugată la #10 | `list_authors`, apoi `get_author_books` | da |
| 12 | La cartea „Island” de Huxley genul e greșit, pune „Utopia”. | modificare care păstrează celelalte câmpuri | `search_books(title="island")`, apoi `update_book` | Island, Aldous Huxley, **1962**, Utopia: anul și autorul rămân aceleași | `search_books`, apoi `update_book`, apoi recitire | da |
| 13 | Șterge cartea „Dune”. | ștergere; host-ul cere confirmare (`destructiveHint`) | `search_books(title="dune")`, apoi `delete_book` | Claude Desktop cere confirmare; după aceea cartea nu mai e găsită | `search_books`, apoi `delete_book` | da** |

**Scor:** 13 / 13 (prima rulare, 2026-12-03, toate întrebările într-o singură conversație).

Unealta aleasă e luată din explicațiile agentului; o vezi exact deschizând apelul din chat.

\* Răspuns corect, dar #6 n-a testat alegerea uneltei: agentul avea deja datele din conversație. Rulată într-o conversație nouă, ar trebui să caute după o parte din nume („dosto”).

\*\* Verifică dacă Claude Desktop a cerut confirmare înainte de ștergere.

Observații:
- La #1 și #7 agentul a adăugat informații din afara bibliotecii (alte cărți de Tolkien, alte lucrări de Tolstoi), dar a spus clar că nu sunt din datele aplicației.
- La #4 agentul a propus filtre noi (gen, interval de ani). Nu sunt necesare: agentul filtrează corect singur, iar colecția e mică.
- La #5 a observat singur că lista de autori nu trece prin cache (`cache: null`). Așa e construit API-ul: în cache intră doar `GET /authors/{id}`.

## Ce faci când agentul greșește

Agentul alege unealta doar după nume, descriere și descrierile parametrilor din [server.py](server.py). Când greșește, cauza e de obicei descrierea:

| Ce a făcut agentul | Ce schimbi în `server.py` |
|---|---|
| A ales unealta greșită | descrierea uneltei: „Use this when…” și „To … use X instead” |
| A dat un argument greșit (de ex. `author="Dostoievski"`, cu 0 rezultate, și s-a oprit) | descrierea parametrului: exemplu și ce să facă dacă nu găsește nimic |
| A inventat date | descrierea „Returns…”: ce înseamnă o listă goală |
| La modificare a pierdut câmpuri (anul sau genul au dispărut) | descrierea `update_book`: „first read the current values” |

După o schimbare: repornești Claude Desktop, rulezi din nou întrebările greșite și notezi scorul înainte și după.

## Datele după evaluare

- **#10–#13** lasă baza cum era: Dune e adăugată, apoi ștearsă.
- **#12** schimbă genul la Island în „Utopia”, ceea ce e corect pentru carte. Ca s-o readuci la datele inițiale, cere „Pune genul Novel la Island”.

## Scenariul pentru prezentare

Ordinea propusă, cam 5 minute, într-o singură conversație ca să curgă natural:

1. **#1** și **#2**: citire după autor și după an.
2. **#4**: întrebare fără filtru direct; agentul combină singur.
3. **#9**: se vede că răspunsul vine de la un container din AWS, prin cache.
4. **#10 → #11 → #13**: adaugă Dune, o vede prin Authors, apoi o șterge cu confirmare.
