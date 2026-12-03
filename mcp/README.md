# Serverul MCP — Library

Server MCP **local** (Python, SDK `mcp` 2.x, specificația **2026-07-28**) care dă unui agent AI acces la aplicația din cloud. Fiecare unealtă (tool) apelează un endpoint al API-ului din AWS, prin API Gateway.

```
Claude Desktop ──stdio──► server.py (local) ──HTTPS──► API Gateway (AWS) ──► Books / Authors
```

| Fișier | Ce conține |
|---|---|
| `server.py` | uneltele MCP: numele, descrierea și parametrii lor |
| `api_client.py` | apelul HTTP către API; transformă erorile în mesaje clare pentru model |
| `smoke_test.py` | pornește serverul prin stdio, ca Claude Desktop, și apelează două unelte |
| `crud_test.py` | apelează toate cele 12 unelte pe date de test (create → read → update → delete) și verifică erorile |

## Uneltele (12, câte una pe endpoint)

| Unealtă | Endpoint | Tip |
|---|---|---|
| `list_books` | `GET /books?limit=` | citire |
| `search_books` | `GET /books/search?author=&year=&title=` | citire |
| `get_book` | `GET /books/{id}` | citire |
| `create_book` | `POST /books` | creare |
| `update_book` | `PUT /books/{id}` | modificare (înlocuiește tot) |
| `delete_book` | `DELETE /books/{id}` | ștergere |
| `list_authors` | `GET /authors?name=` | citire |
| `get_author` | `GET /authors/{id}` | citire |
| `get_author_books` | `GET /authors/{id}/books` | citire (Authors cere cărțile de la Books) |
| `create_author` | `POST /authors` | creare |
| `update_author` | `PUT /authors/{id}` | modificare (înlocuiește tot) |
| `delete_author` | `DELETE /authors/{id}` | ștergere |

## Cum ajung datele din bază

Modelul nu atinge baza de date. Alege doar unealta și argumentele (un JSON). Restul e cod obișnuit:

```
model → create_book(...) în server.py → call_api → POST https://…/books
      → API Gateway → Load Balancer → container Books → BookService (validare)
      → DynamoBookRepository (PutItem) → DynamoDB
```

## Rulare

```powershell
cd mcp
uv run smoke_test.py        # test automat al întregului lanț
uv run mcp dev server.py    # MCP Inspector în browser: apelezi uneltele de mână
```

Implicit, serverul folosește API-ul din AWS. Pentru varianta locală (docker compose), setează adresa înainte:

```powershell
$env:LIBRARY_API_URL = "http://localhost:8090"
```

Containerele din AWS trebuie să fie pornite: `./infra/deploy.ps1 -DesiredCount 2`.

## Ce face o descriere bună

- **Ce face**, într-o propoziție.
- **Când** s-o folosească agentul, cu exemple de întrebări ale utilizatorului.
- **Când NU**, adică ce altă unealtă să folosească în loc (`list_books` față de `search_books`, `get_author_books` față de `search_books(author)`).
- **Fiecare parametru:** ce înseamnă, formatul lui, un exemplu și limitele (în `Field(...)`).
- **Ce întoarce**, inclusiv cazul în care nu găsește nimic.
- **Annotations:** citire, creare, modificare sau ștergere. Pentru ștergeri, `destructiveHint=True`, ca host-ul să ceară confirmare.

## Pașii următori

### 1. Conectarea la Claude Desktop (pe orice calculator)
Claude Desktop pornește singur serverele MCP locale. Le găsește în lista `mcpServers` din fișierul lui de configurare, `claude_desktop_config.json`. Lista conține căi absolute, care diferă de la un calculator la altul, așa că nu sunt scrise în cod. Le scrie scriptul, pe calculatorul pe care rulează:

```powershell
./mcp/register-claude.ps1
```

Ce face scriptul:
- găsește `uv` și folderul `mcp/` al repo-ului clonat;
- pregătește mediul Python, ca primul start din Claude Desktop să fie rapid;
- adaugă intrarea `library` în configurația Claude Desktop, păstrând celelalte setări și salvând un backup `.bak`.

Apoi închide complet Claude Desktop, inclusiv din iconița de lângă ceas, și deschide-l din nou. Serverul `library` apare la conectori, cu cele 12 unelte.

Opțional, pentru varianta locală (docker compose): `./mcp/register-claude.ps1 -ApiUrl http://localhost:8090`.

### 2. Evaluarea (1 h)
Fă un tabel cu ~10 întrebări reale și rulează-le în Claude Desktop:

| # | Întrebarea | Unealta corectă | Răspunsul așteptat | Unealta aleasă de agent | OK? |
|---|---|---|---|---|---|
| 1 | Ce cărți a scris Orwell? | search_books(author) | Animal Farm, 1984 | | |
| 2 | Ce cărți au apărut în 1949? | search_books(year) | 1984 | | |
| 3 | Adaugă cartea „Dune” de Frank Herbert, 1965 | create_book | carte nouă cu id | | |
| … | | | | | |

Unde agentul greșește, rescrie descrierea și rulează din nou. Notează scorul înainte și după. Tabelul e și scenariul pentru demonstrația la profesor.
