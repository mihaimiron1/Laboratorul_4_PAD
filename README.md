# Laboratorul 4 PAD — Lab 3 în cloud (AWS) cu CI/CD, teste și MCP

Două microservicii .NET 10 (**Books** și **Authors**), fiecare cu adresa lui, cu mai multe instanțe în spatele unui load balancer (round-robin), cache distribuit (Valkey) și bază de date gestionată de AWS (DynamoDB).

## Arhitectura

```
                 ┌──────────── GitHub Actions (CI/CD) ────────────┐
 push ──► build ─► 5 unit tests ─► 5 integration tests ─► (doar dacă trec) deploy
                                                                   │
 MCP server (local, Python) ──HTTP──► Gateway (API Gateway în AWS / nginx local)
                                         │  round-robin
                               ┌─────────┴──────────┐
                         Books ×2               Authors ×2       ← fiecare cu adresa lui
                               └─────────┬──────────┘
                              Valkey (cache comun)
                                         │
                                     DynamoDB
```

| Cerința din Lab 3 | Cum e rezolvată |
|---|---|
| Aceleași date în toate bazele, sincronizate | DynamoDB păstrează automat 3 copii ale fiecărei date, în 3 zone de disponibilitate. O scriere e confirmată după ce ajunge în majoritatea copiilor. |
| Cine devine primary când cade cel principal | Pentru fiecare partiție, cele 3 copii aleg un lider prin algoritmul de consens Paxos. Liderul primește scrierile. Dacă liderul cade, celelalte copii aleg automat altul. |
| Backup | Point-in-time recovery (restaurare la orice secundă din ultimele 35 de zile) + backup la cerere. |
| Round-robin / load balancing | Local: nginx. În AWS: Application Load Balancer. Fiecare răspuns are headerul `X-Instance-Id`. |
| Cache | Cache-aside în Valkey, comun pentru toate instanțele. Headerul `X-Cache: HIT/MISS` arată sursa răspunsului. Orice scriere invalidează cache-ul. |

## Structura

```
src/Lab4.Common        cod comun: DynamoDB, cache, X-Instance-Id, /health, /instance
src/Books.Api          microserviciul Books
src/Authors.Api        microserviciul Authors (apelează Books pentru /authors/{id}/books)
tests/Books.UnitTests         5 teste unit (fără Docker)
tests/Books.IntegrationTests  5 teste de integrare (DynamoDB Local + Valkey în Docker)
local/nginx.conf       gateway + load balancer local
.github/workflows/     un pipeline pentru fiecare microserviciu
TESTS.md               ce verifică fiecare test și ce schimbare îl face să pice
```

## Endpoint-uri

**Books**
| Metodă | Cale | Descriere |
|---|---|---|
| GET | `/books?limit=100` | lista cărților |
| GET | `/books/search?author=&year=&title=` | căutare (author și title: parte din text, fără majuscule; year: exact) |
| GET | `/books/{id}` | o carte |
| POST | `/books` | adaugă `{ "title", "author", "year", "genre" }` |
| PUT | `/books/{id}` | modifică |
| DELETE | `/books/{id}` | șterge |

**Authors**
| Metodă | Cale | Descriere |
|---|---|---|
| GET | `/authors?name=` | lista autorilor (filtru după nume) |
| GET | `/authors/{id}` | un autor |
| GET | `/authors/{id}/books` | cărțile autorului (cerute de la serviciul Books) |
| POST | `/authors` | adaugă `{ "name", "country", "birthYear" }` |
| PUT | `/authors/{id}` | modifică |
| DELETE | `/authors/{id}` | șterge |

Ambele servicii au și `GET /health` și `GET /instance`.

## Rulare locală

Cerințe: .NET SDK 10, Docker Desktop pornit.

```powershell
docker compose up --build -d
```

| Adresă | Ce e |
|---|---|
| http://localhost:8090 | gateway (`/books`, `/authors`) |
| http://localhost:5001 | Books (load balancer peste 2 instanțe) |
| http://localhost:5002 | Authors (load balancer peste 2 instanțe) |
| localhost:8000 | DynamoDB Local |
| localhost:6379 | Valkey |

Demonstrație round-robin și cache:

```powershell
1..4 | % { (Invoke-WebRequest http://localhost:8090/books/search?author=orwell).Headers['X-Instance-Id','X-Cache'] -join ' ' }
```

## Teste

```powershell
dotnet test
```

Detalii în [TESTS.md](TESTS.md).
