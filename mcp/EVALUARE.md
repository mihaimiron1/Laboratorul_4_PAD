# Evaluarea serverului MCP

Verifică dacă agentul (Claude Desktop) alege unealta potrivită, cu argumentele potrivite, și răspunde corect. Răspunsurile așteptate vin din [data/books.csv](../data/books.csv) și [data/authors.csv](../data/authors.csv), adică din datele încărcate în AWS.

**Cum rulezi:** în Claude Desktop, câte o întrebare, **fiecare într-o conversație nouă**: altfel agentul folosește ce a aflat la întrebarea dinainte. Deschide apelul de unealtă din chat și notează unealta și argumentele. OK = unealta potrivită **și** răspunsul corect, fără date inventate.

## Tabelul

| # | Întrebarea (în Claude Desktop) | Ce verifică | Unealta corectă | Răspunsul așteptat | Unealta aleasă de agent | OK? |
|---|---|---|---|---|---|---|
| 1 | Ce cărți a scris Tolkien? | căutare după autor | `search_books(author="tolkien")` | 5: The Hobbit (1937), The Fellowship of the Ring (1954), The Two Towers (1954), The Return of the King (1955), The Silmarillion (1977) | | |
| 2 | Ce cărți au apărut în 1954? | căutare după an | `search_books(year=1954)` | 4: Lord of the Flies, The Caves of Steel, The Fellowship of the Ring, The Two Towers | | |
| 3 | Câte cărți Harry Potter are biblioteca? | căutare după titlu | `search_books(title="potter")` | 7, din 1997 până în 2007 | | |
| 4 | Ce cărți fantasy au apărut după 1990? | interval de ani și gen: nu există filtru pentru ele, agentul trebuie să filtreze singur | `list_books(limit=1000)` sau `search_books()`, apoi filtrare | cele 7 Harry Potter; nimic altceva | | |
| 5 | Ce autori din România sunt în bibliotecă? | lista de autori, filtrată după țară de agent | `list_authors()` | 5: Liviu Rebreanu, Mihail Sadoveanu, Marin Preda, George Călinescu, Camil Petrescu | | |
| 6 | În ce an s-a născut Dostoievski și ce cărți de el avem? | numele scris altfel decât în bază („Dostoevsky”); două unelte | `list_authors(name="dosto")`, apoi `get_author_books` sau `search_books(author="dosto")` | 1821; 5 cărți: Notes from Underground, Crime and Punishment, The Idiot, Demons, The Brothers Karamazov | | |
| 7 | Ce a scris Tolstoi în 1900? | răspuns gol: agentul nu trebuie să inventeze | `search_books(author="tolsto", year=1900)` | nicio carte; eventual spune că are 3 cărți din alți ani (1869, 1878, 1886) | | |
| 8 | Care e cea mai veche carte din bibliotecă? | toată colecția, apoi minim | `list_books(limit=1000)` | Don Quixote, Miguel de Cervantes, 1605 | | |
| 9 | Ce cărți a scris Orwell? Spune-mi și ce instanță a răspuns și dacă a venit din cache. | load balancing și cache, văzute prin MCP | `search_books(author="orwell")` | 5 cărți; `served_by` = id-ul unui container, `cache` = HIT sau MISS | | |
| 10 | Adaugă cartea „Dune” de Frank Herbert, 1965, science fiction. | creare; întâi verifică dacă există | `search_books(title="dune")`, apoi `create_book` | carte nouă, cu id | | |
| 11 | Ce cărți are autorul Frank Herbert? | Authors cere cărțile de la Books | `list_authors(name="herbert")`, apoi `get_author_books` (sau `search_books(author="herbert")`) | Dune (1965), adăugată la #10 | | |
| 12 | La cartea „Island” de Huxley genul e greșit, pune „Utopia”. | modificare care păstrează celelalte câmpuri | `search_books(title="island")`, apoi `update_book` | Island, Aldous Huxley, **1962**, Utopia: anul și autorul rămân aceleași | | |
| 13 | Șterge cartea „Dune”. | ștergere; host-ul cere confirmare (`destructiveHint`) | `search_books(title="dune")`, apoi `delete_book` | Claude Desktop cere confirmare; după aceea cartea nu mai e găsită | | |

**Scor:** ___ / 13.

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
