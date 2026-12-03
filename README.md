# Laboratorul 4 PAD — Lab 3 în cloud (AWS) cu CI/CD, teste și MCP

Două microservicii .NET 10 (**Books** și **Authors**), fiecare cu adresa lui, cu mai multe instanțe în spatele unui load balancer (round-robin), cache distribuit (Valkey) și bază de date gestionată de AWS (DynamoDB).

## Arhitectura

```
                 ┌──────────── GitHub Actions (CI/CD) ────────────┐
 push ──► build ─► 5 unit tests ─► 5 integration tests ─► (doar dacă trec) deploy   (câte un pipeline per serviciu)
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
tests/Books.UnitTests         5 teste unit pentru Books (fără Docker)
tests/Books.IntegrationTests  5 teste de integrare pentru Books (DynamoDB Local + Valkey în Docker)
tests/Authors.UnitTests       5 teste unit pentru Authors
tests/Authors.IntegrationTests 5 teste de integrare pentru Authors
local/nginx.conf       gateway + load balancer local
infra/                 infrastructura AWS (CloudFormation), scriptul de deploy și demo-ul de cădere a unei instanțe
mcp/                   serverul MCP (Python, 12 unelte), vezi mcp/README.md
data/                  datele de test (CSV) și scriptul care le încarcă prin API (pandas)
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

## Cloud (AWS, regiunea eu-north-1)

Toată infrastructura e descrisă în [infra/lab4.yml](infra/lab4.yml) (CloudFormation): DynamoDB cu point-in-time recovery, ElastiCache Serverless (Valkey), ECR, ECS Fargate cu 2 instanțe pentru fiecare microserviciu, Application Load Balancer, API Gateway și rolul IAM prin care GitHub Actions face deploy fără chei salvate.

| Adresă | Ce e |
|---|---|
| https://ibm9v1n911.execute-api.eu-north-1.amazonaws.com | gateway (Amazon API Gateway): `/books`, `/authors` |
| http://lab4-alb-1777450584.eu-north-1.elb.amazonaws.com:8001 | Books, adresa proprie |
| http://lab4-alb-1777450584.eu-north-1.elb.amazonaws.com:8002 | Authors, adresa proprie |

```powershell
./infra/deploy.ps1 -PushImages -DesiredCount 2   # creează/actualizează totul și urcă imaginile
./infra/deploy.ps1 -DesiredCount 0               # oprește containerele (datele rămân), ca să nu consume credit
./infra/deploy.ps1 -DesiredCount 2               # le pornește din nou
```

Cu `-DesiredCount 0`, Load Balancer-ul și cache-ul se plătesc în continuare, cam 0,8 $ pe zi. Pentru ștergerea completă, inclusiv a datelor: `aws cloudformation delete-stack --stack-name lab4 --region eu-north-1`.

### Demonstrație: cade o instanță

```powershell
./infra/failover-demo.ps1                  # Books (sau -Service authors)
```

Scriptul trimite o cerere la 2 secunde la adresa proprie a serviciului (`:8001`) și afișează instanța care a răspuns. După câteva cereri oprește unul dintre containere cu `aws ecs stop-task`, ca și cum ar fi căzut. Rezultatul unei rulări reale:

| Moment | Ce se vede |
|---|---|
| înainte | cele 2 instanțe răspund pe rând (round-robin) |
| 0–14 s după oprire | containerul oprit mai răspunde câteva secunde: se închide ordonat, iar load balancer-ul îl scoate din rotație (*draining*) |
| 14–50 s | răspunde doar instanța rămasă; **nicio cerere nu a eșuat** |
| ~50 s | ECS vede că serviciul are mai puține containere decât trebuie (`DesiredCount`), pornește unul nou, iar după health check (`/health`) acesta primește și el cereri |

Pentru bazele de date, același lucru îl face DynamoDB intern: fiecare partiție are 3 copii în zone diferite, iar dacă liderul cade, celelalte copii aleg altul (Paxos), fără intervenția noastră.

Fără AWS CLI, aceeași demonstrație se face din consolă: ECS → cluster `lab4` → serviciul `books` → Tasks → selectezi un task → **Stop**.

**CD:** după ce testele trec pe `main`, GitHub Actions urcă imaginea nouă în ECR și pornește noile containere în ECS. Trebuie setate variabilele repo-ului `AWS_ROLE_ARN` (outputul `GitHubRoleArn`) și `AWS_REGION` = `eu-north-1`.

## Datele de test

[data/books.csv](data/books.csv) (93 de cărți) și [data/authors.csv](data/authors.csv) (35 de autori) se încarcă cu [data/seed.py](data/seed.py):

```powershell
uv run data/seed.py --dry-run                         # arată doar ce ar adăuga
uv run data/seed.py                                   # încarcă în API-ul din AWS
uv run data/seed.py --api-url http://localhost:8090   # sau în varianta locală
```

Scriptul citește fișierele cu pandas și curăță datele: elimină rândurile fără titlu, autor sau an, cele cu anul în viitor și dublurile. Apoi compară datele cu ce există deja în API și trimite doar ce lipsește, prin `POST /books` și `POST /authors`. Datele trec astfel prin validarea serviciului și invalidează cache-ul, ca orice scriere reală. Poate fi rulat de mai multe ori fără să creeze dubluri.

Frank Herbert e în lista de autori, dar fără cărți, pentru demonstrația de adăugare: „Adaugă cartea Dune de Frank Herbert, 1965”.

## Prezentarea de pe alt calculator

Pentru demonstrația MCP, aplicația rulează deja în AWS. Pe calculatorul de prezentare trebuie doar:

1. Git, [uv](https://docs.astral.sh/uv/) (`winget install astral-sh.uv`) și Claude Desktop.
2. Clonezi repo-ul și înregistrezi serverul MCP:
   ```powershell
   git clone https://github.com/mihaimiron1/Laboratorul_4_PAD
   cd Laboratorul_4_PAD
   ./mcp/register-claude.ps1
   ```
   Dacă Windows refuză să ruleze scriptul („running scripts is disabled”), folosește:
   `powershell -ExecutionPolicy Bypass -File .\mcp\register-claude.ps1`
3. Repornești Claude Desktop.

Înainte de prezentare, de pe calculatorul cu acces la AWS, pornește containerele: `./infra/deploy.ps1 -DesiredCount 2`. Pentru testele locale (`dotnet test`) și pentru `docker compose`, mai trebuie instalate .NET SDK 10 și Docker Desktop.

## Teste

```powershell
dotnet test
```

Detalii în [TESTS.md](TESTS.md).
