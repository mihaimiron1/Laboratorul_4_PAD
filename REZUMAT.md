# Rezumat proiect — Laboratorul 4 PAD

Document pentru reluarea lucrului pe alt calculator (inclusiv de către Claude Code). Starea e cea din **3 decembrie 2026**, commit `cd8d819` pe `main`.

## 1. Pentru Claude Code: context despre utilizator și reguli de lucru

- Utilizatorul e student la UTM, materia **PAD** (Programarea Aplicațiilor Distribuite). **Răspunde-i în română.**
- Lucrează singur. Vrea să se dezvolte spre **data analyst / data science / ML** și să învețe **MCP**. Partea de Python (MCP, pandas) e cea care îl interesează cel mai mult.
- **Commit și push doar când cere explicit** („Da, push”). După fiecare grup de modificări, întreabă-l dacă face commit.
- **Credențialele le introduce el:** `aws login`, variabilele din GitHub, contul Claude. Nu folosi tokenul git salvat pentru apeluri la API-ul GitHub; repo-ul e public, iar statusul pipeline-urilor se poate citi fără autentificare.
- La prezentare, profesorul **strică intenționat codul** ca să vadă că testele pică. Utilizatorul trebuie să știe pentru fiecare test ce verifică și ce schimbare îl face să pice (`TESTS.md`).
- Windows, **Windows PowerShell 5.1** (vezi capcanele din secțiunea 9).

## 2. Scopul laboratorului

Laboratorul 3 nu fusese făcut, așa că Lab 3 și Lab 4 s-au construit împreună.

**Cerințele din Lab 3** (aplicație distribuită):
- mai multe copii ale bazei de date, cu aceleași date, sincronizate;
- round-robin și load balancing;
- cache;
- de verificat dacă baza are replicare și backup, și cum se alege noul primary când cade cel principal.

**Cerințele din Lab 4:**
- aplicația din Lab 3 pusă **în cloud** („nu pe server!”, deci servicii gestionate, nu o mașină virtuală);
- **CI/CD:** push → pipeline → testele rulează → **deploy doar dacă trec**;
- **teste:** 5 unit și 5 de integrare (bonus). Utilizatorul trebuie să explice ce face fiecare și ce schimbare îl face să pice;
- **fiecare microserviciu deployat separat**, cu adresa lui, plus gateway;
- providerul de cloud poate impune schimbarea bazei de date (MongoDB nu e permis), iar profesorul acceptă asta;
- **bonus MCP („versiunea 2”):**
  - server MCP **local**, aplicația **în cloud**;
  - câte o unealtă (tool) pentru fiecare endpoint, cu descrieri bune;
  - conectat în Claude (Connectors / Claude Desktop);
  - se notează dacă agentul reușește să extragă date: căutare după autor, an etc.;
- prezentarea se face **de pe alt calculator**, cu proiectul clonat de pe GitHub. Codul nu trebuie să conțină căi specifice unui PC.

## 3. Deciziile luate

| Decizie | Alegerea | Motiv |
|---|---|---|
| Limbaj servicii | **.NET 10 / C#** (minimal APIs) | ales de utilizator |
| Cloud | **AWS**, cont pe planul Free (100 $ credit, până pe 2027-06-03) | |
| Regiune | **eu-north-1** (Stockholm) | Contul e blocat pe această regiune de o politică a organizației (SCP); proiectul AWS se numește „Sunrise Sprint”. eu-central-1 e interzis. |
| Bază de date | **DynamoDB** în loc de MongoDB | serviciu gestionat; replicarea, alegerea liderului și backup-ul sunt incluse |
| Cache | **ElastiCache Serverless (Valkey 8)**, cu TLS | cache comun pentru toate instanțele |
| Rulare | **ECS Fargate**, câte 2 containere per serviciu | „în cloud, nu pe server”: fără mașini virtuale de administrat |
| Load balancer | **Application Load Balancer**, `round_robin` | |
| Gateway | **Amazon API Gateway (HTTP API)** | o singură adresă pentru `/books` și `/authors` |
| CI/CD | **GitHub Actions** cu **OIDC** (fără chei AWS salvate în GitHub) | |
| Infrastructură | **CloudFormation**, `infra/lab4.yml` | totul se recreează cu o comandă |
| MCP | **Python**, SDK `mcp` 2.3 (spec **2026-07-28**), transport **stdio**, rulat cu **uv** | ales de utilizator, pentru direcția data/ML |
| Global Tables (replicare în mai multe regiuni) | **nu** | planul Free nu permite funcții multi-regiune; replicarea se explică prin cele 3 copii din regiune |

## 4. Arhitectura

```
 Claude Desktop ──stdio──► mcp/server.py (local, Python) ──HTTPS──► API Gateway (AWS)
                                                                         │
                                         Application Load Balancer (round-robin)
                                ┌────────────────┴────────────────┐
                        Books ×2 (ECS Fargate)           Authors ×2 (ECS Fargate)
                                │      ▲                          │
                                │      └── HTTP: /books/search ───┘   (Authors cere cărțile de la Books)
                                └───────────┬─────────────────────┘
                                    Valkey (ElastiCache, cache comun)
                                            │
                              DynamoDB: lab4-books, lab4-authors
```

- **Books:** CRUD pentru cărți plus căutare. Cache-aside în Valkey.
  - Chei: `book:{id}`; `list:{gen}:{limit}` și `search:{gen}:...` pentru liste și căutări.
  - Orice scriere schimbă „generația” (`books:generation`), deci toate listele din cache devin invalide deodată.
- **Authors:** CRUD pentru autori.
  - `GET /authors/{id}` e în cache (`author:{id}`); lista de autori nu trece prin cache.
  - `GET /authors/{id}/books` cheamă Books prin HTTP: `Services__BooksUrl` = adresa ALB, port 8001.
- **Headere în fiecare răspuns:**
  - `X-Instance-Id`: containerul care a răspuns (dovadă de round-robin);
  - `X-Cache: HIT/MISS`: dacă răspunsul a venit din cache sau din baza de date.
- **Endpoint-uri comune:** `/health` (pentru health check-ul ALB) și `/instance`.
- **Răspunsul la întrebările din Lab 3:**
  - **Replicare:** DynamoDB ține 3 copii ale fiecărei partiții, în 3 zone de disponibilitate. O scriere e confirmată după ce ajunge în majoritatea copiilor.
  - **Primary:** pentru fiecare partiție, copiile aleg un lider prin **Paxos**. Dacă liderul cade, celelalte aleg automat altul.
  - **Backup:** point-in-time recovery, activat pe ambele tabele (restaurare la orice secundă din ultimele 35 de zile), plus backup la cerere.
  - **Failover la nivel de aplicație:** se demonstrează live cu `infra/failover-demo.ps1` (secțiunea 7).

## 5. Ce există în repo

```
src/Lab4.Common          cod comun: client DynamoDB (real sau local), cache (Valkey sau memorie),
                         JsonCache (cache-aside, TTL 5 min), X-Instance-Id, /health, /instance
src/Books.Api            Book, BookService (validare + cache), IBookRepository, DynamoBookRepository,
                         BookEndpoints, Dockerfile
src/Authors.Api          Author, AuthorService (validare + cache + apelul la Books), IAuthorRepository,
                         DynamoAuthorRepository, BooksClient (HTTP către Books), AuthorEndpoints, Dockerfile
tests/Books.UnitTests         5 teste unit (fără Docker)
tests/Books.IntegrationTests  5 teste de integrare (Testcontainers: DynamoDB Local + Valkey)
tests/Authors.UnitTests       5 teste unit
tests/Authors.IntegrationTests 5 teste de integrare (+ un serviciu Books fals care primește cereri HTTP reale)
.github/workflows/books.yml   pipeline Books: build → unit → integrare → deploy (doar dacă trec)
.github/workflows/authors.yml pipeline Authors, la fel
infra/lab4.yml           CloudFormation: toată infrastructura AWS
infra/deploy.ps1         creează sau actualizează stack-ul, urcă imaginile, pornește sau oprește containerele
infra/failover-demo.ps1  demonstrație: oprește un container, celălalt preia, ECS pornește altul
docker-compose.yml       varianta locală: DynamoDB Local, Valkey, 2×Books, 2×Authors, nginx
local/nginx.conf         gateway și load balancer local (round-robin)
mcp/                     serverul MCP (Python): server.py, api_client.py, teste, register-claude.ps1
data/                    books.csv (93), authors.csv (35), seed.py (pandas, încarcă prin API)
README.md                documentația principală
TESTS.md                 cele 20 de teste: ce verifică și ce schimbare le face să pice (verificat)
mcp/README.md            cum funcționează serverul MCP
mcp/EVALUARE.md          13 întrebări de evaluare a agentului, rezultate și scenariul de prezentare
```

### Endpoint-uri

| Serviciu | Metodă și cale | Notă |
|---|---|---|
| Books | `GET /books?limit=100` | lista cărților, ordonată după an și titlu (limit 1–1000) |
| Books | `GET /books/search?author=&year=&title=` | author și title: parte din text, fără majuscule; year: exact |
| Books | `GET/PUT/DELETE /books/{id}`, `POST /books` | body: `{title, author, year, genre}`; year între 1 și anul curent |
| Authors | `GET /authors?name=` | lista autorilor, filtru după nume |
| Authors | `GET/PUT/DELETE /authors/{id}`, `POST /authors` | body: `{name, country, birthYear}` |
| Authors | `GET /authors/{id}/books` | cărțile autorului, cerute de la Books |

## 6. Cloud (AWS) — ce rulează acum

Stack-ul CloudFormation **`lab4`**, regiunea **eu-north-1**.

| Resursă | Nume |
|---|---|
| Gateway (adresa publică principală) | https://ibm9v1n911.execute-api.eu-north-1.amazonaws.com |
| Books, adresa proprie | http://lab4-alb-1777450584.eu-north-1.elb.amazonaws.com:8001 |
| Authors, adresa proprie | http://lab4-alb-1777450584.eu-north-1.elb.amazonaws.com:8002 |
| Cluster ECS și servicii | `lab4`, cu serviciile `books` și `authors` |
| Tabele DynamoDB | `lab4-books`, `lab4-authors` (cu PITR) |
| Cache | `lab4-cache` (ElastiCache Serverless Valkey) |
| Imagini | ECR: `lab4/books-api`, `lab4/authors-api` |
| Loguri | CloudWatch: `/lab4` |
| Rolul pentru GitHub | `lab4-github-deploy` (OIDC; acceptă ambele formate de `sub`, inclusiv `repo:owner@id/name@id:...`) |

**GitHub:** repo-ul are variabilele `AWS_ROLE_ARN` și `AWS_REGION=eu-north-1`, setate de utilizator.

**Costuri:**
- cu containerele pornite: ~2,5–3 $/zi;
- cu `-DesiredCount 0` (Load Balancer-ul și cache-ul rămân): ~0,8 $/zi.

**Starea la 3 decembrie:**
- **containerele sunt pornite** (2 per serviciu);
- ultimul push (`cd8d819`) a trecut prin ambele pipeline-uri: 20/20 teste, apoi deploy reușit;
- baza conține 93 de cărți și 35 de autori.

```powershell
./infra/deploy.ps1 -DesiredCount 2               # pornește containerele (~3-5 minute)
./infra/deploy.ps1 -DesiredCount 0               # le oprește; datele rămân
./infra/deploy.ps1 -PushImages -DesiredCount 2   # recreează sau actualizează tot și urcă imaginile local
aws cloudformation delete-stack --stack-name lab4 --region eu-north-1   # șterge TOT, inclusiv datele
```

Toate au nevoie de AWS CLI v2 și de `aws login` (rolul `AccountFullAccessRole`).

## 7. Ce s-a făcut și s-a verificat

1. **Serviciile Books și Authors**, cu cache, `X-Instance-Id` și `X-Cache`. Verificat local (docker compose) și în AWS: round-robin, HIT din cache comun între instanțe, apelul Authors → Books, 400 la date invalide.
2. **20 de teste** (5 unit + 5 integrare pentru fiecare serviciu). Fiecare schimbare din `TESTS.md` a fost aplicată în cod și a făcut să pice exact testul ei. Excepții, notate în `TESTS.md`: U4 pică și I5, U9 pică și I10.
3. **CI/CD:** câte un pipeline per serviciu. La push pe `main`, rulează build, apoi testele unit, apoi cele de integrare (Testcontainers pe runner), apoi deploy în ECS. Deploy-ul are `needs: test`, deci la un test picat apare **skipped**. Fiecare pipeline pornește doar la schimbări în codul și testele lui; `src/Lab4.Common` le pornește pe amândouă.
4. **Infrastructura AWS**, toată în CloudFormation, plus scriptul `deploy.ps1`.
5. **Serverul MCP** (`mcp/`, 12 unelte, câte una pe endpoint):
   - uneltele: `list_books`, `search_books`, `get_book`, `create_book`, `update_book`, `delete_book`, `list_authors`, `get_author`, `get_author_books`, `create_author`, `update_author`, `delete_author`;
   - descrieri detaliate și parametri descriși cu `Field`;
   - annotations: citire / creare / modificare / ștergere, cu `destructiveHint` la ștergere;
   - erorile ajung la model ca mesaje clare (`ToolError`);
   - `api_client.py` trimite cererile HTTP; adresa vine din `LIBRARY_API_URL`, implicit API Gateway din AWS;
   - testat cu `smoke_test.py` (prin stdio) și `crud_test.py` (16/16, toate uneltele, apoi curăță ce a creat);
   - **conectat în Claude Desktop** pe PC-ul utilizatorului, cu `mcp/register-claude.ps1`.
6. **Datele de test:** `data/seed.py` (pandas) citește CSV-urile, elimină rândurile invalide și dublurile, apoi trimite doar ce lipsește, prin API. Poate fi rulat de mai multe ori. Frank Herbert e autor fără cărți, intenționat, pentru demo-ul „Adaugă Dune”.
7. **Evaluarea MCP** (`mcp/EVALUARE.md`): 13 întrebări, **13/13** la prima rulare (toate într-o singură conversație).
8. **Demo-ul de failover** (`infra/failover-demo.ps1`), rulat în AWS: 30 de cereri, 0 erori. Containerul oprit a mai răspuns ~14 s cât s-a închis, apoi a răspuns doar celălalt, iar după ~50 s a apărut containerul nou pornit de ECS.

## 8. Cum rulezi totul pe alt calculator

### Ce instalezi

| Pentru | Ce instalezi |
|---|---|
| Demonstrația MCP (minimul pentru prezentare) | Git, **uv** (`winget install astral-sh.uv`), **Claude Desktop** (te loghezi cu contul tău) |
| Teste și rulare locală | **.NET SDK 10**, **Docker Desktop** |
| Comenzi AWS (pornire/oprire containere, failover) | **AWS CLI v2**, apoi `aws login` |

### Pași

```powershell
git clone https://github.com/mihaimiron1/Laboratorul_4_PAD
cd Laboratorul_4_PAD

# 1. Înregistrează serverul MCP în Claude Desktop (scrie căile acestui PC în configurația Claude Desktop)
./mcp/register-claude.ps1
#    dacă Windows refuză scriptul:
#    powershell -ExecutionPolicy Bypass -File .\mcp\register-claude.ps1
# 2. Închide COMPLET Claude Desktop (iconița de lângă ceas -> Quit) și deschide-l din nou.
#    Settings -> Extensions (Developer) -> Local MCP servers: trebuie să apară "library".
# 3. Într-un chat nou: "Ce cărți a scris Tolkien?"

# Verificare fără Claude Desktop (pornește serverul exact cum îl pornește Claude Desktop):
uv run --directory mcp smoke_test.py
```

**Ce face `register-claude.ps1`:**
- găsește `uv` și folderul `mcp/`;
- rulează `uv sync`, care descarcă Python și pachetele;
- găsește fișierul de configurare al Claude Desktop, în această ordine:
  1. `%LOCALAPPDATA%\Claude-Data\claude_<id>\claude_desktop_config.json` (versiunile noi);
  2. `%LOCALAPPDATA%\Packages\Claude_<id>\LocalCache\Roaming\Claude\` (Store / MSIX);
  3. `%APPDATA%\Claude\`;
- adaugă intrarea `mcpServers.library`, păstrează restul setărilor, face backup `.bak` și scrie fișierul în UTF-8 fără BOM;
- dacă `library` tot nu apare: în Claude Desktop, **Edit Config** arată calea corectă, iar scriptul o primește cu `-ConfigPath <cale>`.

**Varianta locală, fără AWS:**

```powershell
docker compose up --build -d                       # gateway http://localhost:8090, Books :5001, Authors :5002
uv run data/seed.py --api-url http://localhost:8090   # încarcă datele în DynamoDB Local
./mcp/register-claude.ps1 -ApiUrl http://localhost:8090   # MCP-ul folosește varianta locală
dotnet test                                         # cele 20 de teste (Docker trebuie să fie pornit)
```

## 9. Capcane întâlnite (și rezolvate)

- **Windows PowerShell 5.1:**
  - orice linie pe stderr a unei comenzi native devine eroare sub `$ErrorActionPreference="Stop"`. Scripturile folosesc `Continue` și verifică `$LASTEXITCODE`;
  - argumentele cu virgulă trebuie puse între ghilimele (`"Name=is-default,Values=true"`);
  - un pipe către o comandă nativă re-encodează textul; `docker login` trece prin `cmd /c`;
  - `Set-Content -Encoding utf8` adaugă BOM;
  - `Get-Content` citește ca ANSI și strică textul chirilic sau cu diacritice; se folosește `[IO.File]::ReadAllText(..., UTF8)`;
  - mesajele de commit cu ghilimele se strică dacă sunt date cu `-m`; se folosește `git commit -F fișier`.
- **Docker și ECR pe Windows:** tokenul ECR e prea lung pentru Windows Credential Manager. `deploy.ps1` folosește un `DOCKER_CONFIG` temporar.
- **GitHub OIDC:** GitHub trimite acum `sub` și în formatul `repo:owner@id/name@id:ref:...`. Rolul acceptă ambele formate.
- **ElastiCache Serverless:** fără limite minime, altfel se plătește mereu 1 GB.
- **Docker Desktop pe PC-ul utilizatorului (3 dec):** nu pornea, pentru că nu putea șterge fișierele socket rămase de la rularea anterioară. S-a ocolit mutând `%LOCALAPPDATA%\Docker\run` și `%LOCALAPPDATA%\docker-secrets-engine` în foldere `*.broken-20261203*`. Problema revine la următoarea pornire a Docker; un restart Windows probabil o rezolvă, apoi folderele `.broken` pot fi șterse.
- **ALB round-robin prin gateway** nu alternează perfect, pentru că există câte un nod per zonă. Pentru demo, folosește adresa proprie `:8001` sau mai multe cereri.

## 10. Ce mai e de făcut

**Înainte de prezentare (obligatoriu):**
1. **Pregătirea apărării**, în principal de învățat:
   - ce verifică fiecare din cele 20 de teste și ce schimbare îl face să pice (`TESTS.md`). De exersat demo-ul „test care pică” (secțiunea de la finalul `TESTS.md`);
   - drumul unei cereri: Claude → MCP (stdio, JSON-RPC) → API Gateway → ALB → container → Valkey → DynamoDB;
   - replicarea (3 copii, Paxos), backup-ul (PITR), CI/CD cu OIDC;
   - MCP: unelte, descrieri, annotations, de ce modelul nu atinge baza de date.
2. **Proba pe calculatorul de prezentare**, cu o zi înainte: pașii din secțiunea 8 și logarea în Claude Desktop.
3. **Dimineața prezentării:** `./infra/deploy.ps1 -DesiredCount 2`, de pe un PC cu AWS CLI logat.
4. **După prezentare:** `./infra/deploy.ps1 -DesiredCount 0`, sau ștergerea stack-ului.

**De verificat (mic):**
- întrebarea #6 din `mcp/EVALUARE.md` („Dostoievski”), rulată într-o **conversație nouă**: agentul trebuie să găsească „Dostoevsky” căutând o parte din nume;
- dacă Claude Desktop cere confirmare înainte de `delete_book` (întrebarea #13).

**Opțional:**
- Swagger/OpenAPI pentru fiecare serviciu (~20 min), dacă se vrea ceva vizibil în browser;
- filtre noi în API (gen, interval de ani), propuse de agent la evaluare. Nu sunt necesare, pentru că agentul filtrează corect singur.

**Scenariul de prezentare propus:**
1. Arhitectura (README).
2. Adresele separate și round-robin cu `X-Instance-Id`.
3. `failover-demo.ps1`.
4. GitHub Actions: un test stricat intenționat face pipeline-ul să pice, iar deploy-ul apare *skipped*; apoi revert și pipeline-ul e din nou verde.
5. Claude Desktop, după scenariul din `mcp/EVALUARE.md`.
6. Consola AWS: DynamoDB → Backups (PITR).
