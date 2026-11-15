# PlayVia – projekt áttekintés

Tanuláshoz és bemutatóhoz készült összefoglaló a fontosabb funkciókról. Minden
pontnál ott van, hogy melyik fájl melyik sorában található a releváns kód. A
sorszámok a `development` branchre vonatkoznak.

> A `development` branchen a **Live Game Server Statistics**, **Performance**,
> **Billing**, **Backup** és **Management** részek ki vannak kommentezve (a
> tabok „Future plan” jelzést mutatnak), ezért ez a dokumentum ezekkel nem
> foglalkozik.

## Tartalom

1. [Projektstruktúra](#1-projektstruktúra)
2. [Dev Container](#2-dev-container)
3. [Autentikáció – ASP.NET Core Identity](#3-autentikáció--aspnet-core-identity)
4. [Adatbázis és hosting modellek (Local, BYOC, PlayVia Hosted)](#4-adatbázis-és-hosting-modellek-local-byoc-playvia-hosted)
5. [Egységes Docker kezelés](#5-egységes-docker-kezelés)
6. [Szerver életciklus: létrehozás, start, stop, restart (backend)](#6-szerver-életciklus-létrehozás-start-stop-restart-backend)
7. [Köztes állapotok és lépésleírások](#7-köztes-állapotok-és-lépésleírások)
8. [Status polling a frontenden](#8-status-polling-a-frontenden)
9. [Szerver létrehozás varázsló (oda-vissza lépkedés)](#9-szerver-létrehozás-varázsló-oda-vissza-lépkedés)
10. [Új szerver definíció verzió pipeline](#10-új-szerver-definíció-verzió-pipeline)
11. [User manifest → input mezők → a user konténere](#11-user-manifest--input-mezők--a-user-konténere)
12. [Seeder](#12-seeder)

---

## 1. Projektstruktúra

- **Clean Architecture**, a függőségek befelé, az üzleti logika felé mutatnak:
  
  | Projekt                  | Hivatkozik                  | Felelősség                                                     |
  | ------------------------ | --------------------------- | -------------------------------------------------------------- |
  | `PlayVia.Domain`         | semmire                     | entitások, enumok, üzleti szabályok (pl. életciklus-szabályok) |
  | `PlayVia.Application`    | Domain                      | use case-ek, interfészek, DTO-k, pipeline-ok                   |
  | `PlayVia.Infrastructure` | Application, Domain         | EF Core + PostgreSQL, Identity, Docker, Hangfire, fájltárolás  |
  | `PlayVia.Api`            | Application, Infrastructure | controllerek, DI összerakás, middleware                        |
  | `PlayVia.React`          | – (HTTP-n beszél)           | Vite + React + TypeScript frontend                             |
  | `PlayVia.Tests`          | mind                        | xUnit tesztek                                                  |

- Az **Application** csak interfészeket definiál (pl. `IContainerRuntime`,
  `IDeploymentStrategy`), az **Infrastructure** implementálja őket. Ettől
  cserélhető bármelyik külső rész úgy, hogy az üzleti logika nem változik.

- DI regisztrációk:
  
  - Application: [ApplicationServiceCollectionExtensions.cs:17-105](../src/PlayVia/PlayVia.Application/Extensions/ApplicationServiceCollectionExtensions.cs#L17-L105)
  - Infrastructure: [DependencyInjection.cs:29-151](../src/PlayVia/PlayVia.Infrastructure/DependencyInjection.cs#L29-L151)
  - API: [Program.cs:37-225](../src/PlayVia/PlayVia.Api/Program.cs#L37-L225)

- A frontend a generált API klienst használja (orval az OpenAPI-ból,
  React Query hookok): [orval.config.ts](../src/PlayVia/PlayVia.React/orval.config.ts),
  generált kód: [src/api/generated/](../src/PlayVia/PlayVia.React/src/api/generated/).

- A böngésző relatív `/api/...` címeket hív, a Vite proxy továbbítja a
  backendre, így nem kell CORS: [vite.config.ts:14-20](../src/PlayVia/PlayVia.React/vite.config.ts#L14-L20).

- `src/infrastructure/` (kisbetűs) nem C# projekt, hanem üzemeltetési fájlok:
  Compose, Dockerfile-ok, Nginx, scriptek.

## 2. Dev Container

**Felépítés** – [devcontainer.json](../.devcontainer/devcontainer.json),
[compose.dev.yml](../src/infrastructure/compose/compose.dev.yml)

- A Dev Container egy **Docker Compose projekt**, három szolgáltatással
  ([devcontainer.json:3-5](../.devcontainer/devcontainer.json#L3-L5)):
  - `dev` – ebben fut a VS Code és itt fejlesztünk
    ([compose.dev.yml:8-38](../src/infrastructure/compose/compose.dev.yml#L8-L38)).
  - `database` – PostgreSQL 18, healthcheckkel
    ([compose.dev.yml:40-56](../src/infrastructure/compose/compose.dev.yml#L40-L56)).
  - `mailpit` – fejlesztői SMTP szerver a regisztrációs/jelszó e-mailekhez
    ([compose.dev.yml:58-68](../src/infrastructure/compose/compose.dev.yml#L58-L68)).
- **Fontos pontosítás:** a .NET és a Node **nem külön konténer**. Ezeket a
  `dev` konténerbe telepítik a Dev Container *feature*-ök
  ([devcontainer.json:8-13](../.devcontainer/devcontainer.json#L8-L13)):
  - `dotnet:2` → .NET 10 SDK
  - `node:2` → Node 22 + npm
  - `git:1`
  - `docker-outside-of-docker:1` → a konténerből a **host Docker démonját**
    használjuk. Ezért tud a backend játékszerver-konténereket indítani a
    fejlesztői gépen.
  - A pontos feature verziókat a [devcontainer-lock.json](../.devcontainer/devcontainer-lock.json) rögzíti.
- Külön konténer tehát csak a **PostgreSQL** és a **Mailpit**.
- A `dev` konténer csak akkor indul, ha az adatbázis healthcheckje zöld
  ([compose.dev.yml:34-38](../src/infrastructure/compose/compose.dev.yml#L34-L38)).
- A backend környezeti változókból kapja az adatbázis és SMTP beállításokat
  ([compose.dev.yml:18-33](../src/infrastructure/compose/compose.dev.yml#L18-L33)),
  így nincs jelszó a commitolt `appsettings` fájlokban.
- Port forward: 5173 (React), 8080 (API/Swagger)
  ([devcontainer.json:25-29](../.devcontainer/devcontainer.json#L25-L29)).
- Kötelező VS Code bővítmények is innen települnek (C# Dev Kit, ESLint,
  Prettier) ([devcontainer.json:14-24](../.devcontainer/devcontainer.json#L14-L24)).

**Miért nem kell kézzel `dotnet restore` és `npm install`?**

- A `postCreateCommand` a konténer létrehozása után automatikusan lefuttatja a
  [bootstrap.sh](../src/infrastructure/scripts/bootstrap.sh)-t
  ([devcontainer.json:30](../.devcontainer/devcontainer.json#L30)), ami:
  - létrehozza a tárolási mappákat ([bootstrap.sh:6-8](../src/infrastructure/scripts/bootstrap.sh#L6-L8)),
  - `dotnet tool restore` – a rögzített `dotnet-ef` eszköz ([bootstrap.sh:9](../src/infrastructure/scripts/bootstrap.sh#L9), [.config/dotnet-tools.json](../.config/dotnet-tools.json)),
  - `dotnet restore` a teljes solutionre ([bootstrap.sh:10](../src/infrastructure/scripts/bootstrap.sh#L10)),
  - `npm ci` a lockfile alapján, pontosan reprodukálható csomagokkal ([bootstrap.sh:11](../src/infrastructure/scripts/bootstrap.sh#L11)),
  - lefuttatja a migrációkat és a development seedert ([bootstrap.sh:12](../src/infrastructure/scripts/bootstrap.sh#L12) → [migrate.sh](../src/infrastructure/scripts/migrate.sh)).
- Indítás után a **Tasks: Run Task → PlayVia: dev** párhuzamosan futtatja a
  `dotnet watch`-ot (hot reload) és a Vite dev servert
  ([.vscode/tasks.json](../.vscode/tasks.json), „PlayVia: dev” task).
  F5-tel debugolható az API + React ([.vscode/launch.json](../.vscode/launch.json)).
- Egyszeri előkészület a hoston: `.env.dev` fájl a mintából és a Mailpit
  tanúsítványok (lásd [development.md](development.md)).

## 3. Autentikáció – ASP.NET Core Identity

**Tárolás (backend)**

- A felhasználó entitás `IdentityUser<Guid>`-ből származik, saját mezőkkel
  (`DisplayName`, `NormalizedDisplayName`, `CreatedAt`):
  [ApplicationUser.cs:6-20](../src/PlayVia/PlayVia.Domain/Entities/ApplicationUser.cs#L6-L20).
- A DbContext `IdentityDbContext`, tehát az Identity táblák (`AspNetUsers`,
  `AspNetRoles`, `AspNetUserLogins`…) ugyanabban a PostgreSQL adatbázisban
  vannak, mint az üzleti táblák:
  [PlayViaDbContext.cs:12-14](../src/PlayVia/PlayVia.Infrastructure/Persistence/PlayViaDbContext.cs#L12-L14).
- Identity konfiguráció (egyedi e-mail, megerősített e-mail kötelező, lockout
  5 hibás próbálkozás után, jelszószabályok: min. 12 karakter, kis/nagybetű,
  szám, speciális karakter):
  [DependencyInjection.cs:69-84](../src/PlayVia/PlayVia.Infrastructure/DependencyInjection.cs#L69-L84).
- A jelszó **hash**-ként kerül az `AspNetUsers` táblába, ezt az Identity
  `UserManager` intézi.

**Session: HTTP-only cookie (nincs JWT)**

- Cookie alapú hitelesítés `IdentityConstants.ApplicationScheme`-mel
  ([Program.cs:196-198](../src/PlayVia/PlayVia.Api/Program.cs#L196-L198)).
- A `PlayVia.Session` cookie HTTP-only (JavaScript nem éri el), `SameSite=Lax`,
  élesben csak HTTPS-en megy ki, sliding expiration. API-ként redirect helyett
  401/403-at ad vissza:
  [Program.cs:199-216](../src/PlayVia/PlayVia.Api/Program.cs#L199-L216).
- **CSRF védelem**: minden állapotváltoztató kéréshez antiforgery token kell
  (`X-CSRF-TOKEN` header). Globális filter:
  [Program.cs:40](../src/PlayVia/PlayVia.Api/Program.cs#L40), beállítás:
  [Program.cs:188-195](../src/PlayVia/PlayVia.Api/Program.cs#L188-L195),
  token kiadás: [AuthController.cs:20-32](../src/PlayVia/PlayVia.Api/Controllers/AuthController.cs#L20-L32).
- Rate limit IP alapon a login/regisztráció végpontokon:
  [Program.cs:157-179](../src/PlayVia/PlayVia.Api/Program.cs#L157-L179).

**Bejelentkezés folyamata**

- `POST /api/auth/login` → [AuthController.cs:139-155](../src/PlayVia/PlayVia.Api/Controllers/AuthController.cs#L139-L155)
- `SignInManager.PasswordSignInAsync` (lockouttal) beállítja a cookie-t:
  [IdentityAuthService.cs:24-50](../src/PlayVia/PlayVia.Infrastructure/Services/IdentityAuthService.cs#L24-L50).
- `GET /api/auth/me` a cookie-ból azonosít: [AuthController.cs:158-174](../src/PlayVia/PlayVia.Api/Controllers/AuthController.cs#L158-L174).
- Kijelentkezés: [AuthController.cs:177-185](../src/PlayVia/PlayVia.Api/Controllers/AuthController.cs#L177-L185).
- A védett controllerek a cookie-ból kapott user ID-val dolgoznak, a kliens
  soha nem küld user ID-t:
  [ClaimsPrincipalExtensions.cs:8-11](../src/PlayVia/PlayVia.Api/Extensions/ClaimsPrincipalExtensions.cs#L8-L11),
  [OwnerControllerBase.cs:27-48](../src/PlayVia/PlayVia.Api/Controllers/OwnerControllerBase.cs#L27-L48).

**Regisztráció (e-mail first)**

- Először csak e-mail címet kér, az Identity user csak a link megerősítése
  után jön létre: [EmailFirstRegistrationService.cs:30](../src/PlayVia/PlayVia.Infrastructure/Services/EmailFirstRegistrationService.cs#L30) (start),
  [:136](../src/PlayVia/PlayVia.Infrastructure/Services/EmailFirstRegistrationService.cs#L136) (verify),
  [:193](../src/PlayVia/PlayVia.Infrastructure/Services/EmailFirstRegistrationService.cs#L193) (complete), a user létrehozása:
  [:245-250](../src/PlayVia/PlayVia.Infrastructure/Services/EmailFirstRegistrationService.cs#L245-L250).
- A függő regisztráció külön táblában van, a tokennek csak a hash-e tárolódik:
  [PendingRegistration.cs](../src/PlayVia/PlayVia.Domain/Entities/PendingRegistration.cs).
- Az e-mailt Hangfire háttérjob küldi ([EmailFirstRegistrationService.cs:280-285](../src/PlayVia/PlayVia.Infrastructure/Services/EmailFirstRegistrationService.cs#L280-L285)).
- Részletek: [authentication.md](authentication.md).

**Frontend**

- Axios kliens `withCredentials: true`-val (megy a cookie), és minden
  POST/PUT/PATCH/DELETE kéréshez automatikusan lekéri és cache-eli a CSRF
  tokent: [axios-client.ts:3-47](../src/PlayVia/PlayVia.React/src/api/axios-client.ts#L3-L47).
- Login/logout után a CSRF token cache törlődik:
  [auth-client.ts:16-23](../src/PlayVia/PlayVia.React/src/api/auth-client.ts#L16-L23),
  [:100-103](../src/PlayVia/PlayVia.React/src/api/auth-client.ts#L100-L103).
- A bejelentkezett user egy Zustand store-ban van; induláskor a `/me`
  hívással derül ki, van-e érvényes session (401 = nincs bejelentkezve):
  [auth-store.ts:16-42](../src/PlayVia/PlayVia.React/src/contexts/auth-store.ts#L16-L42),
  inicializálás: [AuthProvider.tsx](../src/PlayVia/PlayVia.React/src/components/Common/AuthProvider.tsx), [main.tsx:12](../src/PlayVia/PlayVia.React/src/main.tsx#L12).
- Védett oldalak: `RequireAuth` a loginra irányít, és megjegyzi, hová kell
  visszatérni: [RequireAuth.tsx:5-43](../src/PlayVia/PlayVia.React/src/components/Common/RequireAuth.tsx#L5-L43),
  használat a routerben: [router.tsx:20-65](../src/PlayVia/PlayVia.React/src/router.tsx#L20-L65).
- A token nincs `localStorage`-ban, mert maga a session HTTP-only cookie;
  XSS-sel nem lopható el.

## 4. Adatbázis és hosting modellek (Local, BYOC, PlayVia Hosted)

**Általános**

- PostgreSQL 18 + EF Core 10 + Npgsql, migrációk az Infrastructure-ben
  ([database.md](database.md)).
- Minden entitás közös ősosztálya: UUIDv7 kulcs, `CreatedAt`/`UpdatedAt`,
  audit mezők, `RowVersion` (optimista konkurenciakezelés, PostgreSQL `xmin`):
  [Entity.cs:3-16](../src/PlayVia/PlayVia.Domain/Entities/Entity.cs#L3-L16).
- Az időbélyegeket a `SaveChanges` állítja be központilag:
  [PlayViaDbContext.cs:89-128](../src/PlayVia/PlayVia.Infrastructure/Persistence/PlayViaDbContext.cs#L89-L128).

**Hosting mód mint adat, nem mint kód-elágazás**

- Négy hosting mód: `Local`, `Byoc`, `PlayViaHosted`, `Test` (fejlesztői mód:
  Docker a backend gépén):
  [HostingMode.cs:5-12](../src/PlayVia/PlayVia.Domain/Enums/HostingMode.cs#L5-L12).

- A hosting mód **nem** cloud provider. A kettő külön van, így egy BYOC és egy
  PlayVia Hosted szerver is használhatja ugyanazt a providert (pl. Hetznert).

- Táblák és kapcsolatuk:
  
  ```
  ServerInstance ──► DeploymentTarget ──► HostingProvider (opcionális: aws/azure/hetzner)
        │                 │
        │                 └──► Agent (opcionális: Local módhoz)
        └──► ServerDefinitionVersion (a rögzített, futtatandó csomag)
  ```
  
  - **`ServerInstance`** – egy user szervere. Nem tudja, hol fut, csak egy
    `DeploymentTargetId`-ra mutat. A runtime azonosító (`RuntimeId`) és a
    metaadatok (`RuntimeMetadataJson`) **átlátszatlanok**, a stratégia tölti ki
    őket. Test módban ez a Compose projekt neve, BYOC-nál lehet pl. egy VM ID:
    [ServerInstance.cs:7-48](../src/PlayVia/PlayVia.Domain/Entities/ServerInstance.cs#L7-L48)
    (RuntimeId: [:25-27](../src/PlayVia/PlayVia.Domain/Entities/ServerInstance.cs#L25-L27)).
  - **`DeploymentTarget`** – *hova* deployolunk: hosting mód, státusz,
    opcionális provider és agent, szabad `ConfigurationJson` a
    provider-specifikus beállításoknak:
    [DeploymentTarget.cs:7-28](../src/PlayVia/PlayVia.Domain/Entities/DeploymentTarget.cs#L7-L28).
  - **`HostingProvider`** – referenciaadat (AWS, Azure, Hetzner), most mind
    letiltva: [HostingProvider.cs:6-17](../src/PlayVia/PlayVia.Domain/Entities/HostingProvider.cs#L6-L17),
    seed: [HostingProviderConfiguration.cs:29-33](../src/PlayVia/PlayVia.Infrastructure/Persistence/Configurations/HostingProviderConfiguration.cs#L29-L33).
  - **`Agent`** – a Local módhoz tervezett PlayVia agent (token hash, státusz,
    `LastSeenAt`): [Agent.cs:6-19](../src/PlayVia/PlayVia.Domain/Entities/Agent.cs#L6-L19).
  - **`ServerDraft`** – a varázsló mentett állapota is tárol hosting módot,
    targetet és providert: [ServerDraft.cs:9-29](../src/PlayVia/PlayVia.Domain/Entities/ServerDraft.cs#L9-L29).

- Test módban minden usernek egy implicit target jár (a backend gépe); ezt
  részleges unique index biztosítja:
  [DeploymentTargetConfiguration.cs:35-39](../src/PlayVia/PlayVia.Infrastructure/Persistence/Configurations/DeploymentTargetConfiguration.cs#L35-L39),
  létrehozás: [ServerLifecycleRepository.cs:468-515](../src/PlayVia/PlayVia.Infrastructure/Servers/ServerLifecycleRepository.cs#L468-L515).
  A többi módnál a user által választott targetet ellenőrzi
  ([:470-484](../src/PlayVia/PlayVia.Infrastructure/Servers/ServerLifecycleRepository.cs#L470-L484)).

**Strategy minta a kódban**

- Egy interfész az összes hosting módhoz (create, start, stop, inspect,
  delete…), és minden művelet ismételhető (idempotens):
  [IDeploymentStrategy.cs:10-146](../src/PlayVia/PlayVia.Application/Interfaces/IDeploymentStrategy.cs#L10-L146).
- A resolver a `HostingMode` alapján választja ki a stratégiát:
  [DeploymentStrategyResolver.cs:8-36](../src/PlayVia/PlayVia.Application/Services/DeploymentStrategyResolver.cs#L8-L36).
- Regisztráció, módonként egy sor:
  [ApplicationServiceCollectionExtensions.cs:91-95](../src/PlayVia/PlayVia.Application/Extensions/ApplicationServiceCollectionExtensions.cs#L91-L95).
- Jelenlegi állapot:
  - `TestDeploymentStrategy` – működik:
    [TestDeploymentStrategy.cs:12-37](../src/PlayVia/PlayVia.Application/Services/TestDeploymentStrategy.cs#L12-L37).
  - `Local`, `Byoc`, `PlayViaHosted` – egyelőre „nem elérhető” stubok, egy
    közös ősosztállyal, ami tisztán hibát dob ahelyett, hogy úgy tenne, mintha
    működne:
    [UnsupportedDeploymentStrategy.cs:9-17](../src/PlayVia/PlayVia.Application/Services/UnsupportedDeploymentStrategy.cs#L9-L17),
    [LocalDeploymentStrategy.cs:6-11](../src/PlayVia/PlayVia.Application/Services/LocalDeploymentStrategy.cs#L6-L11),
    [ByocDeploymentStrategy.cs:7-12](../src/PlayVia/PlayVia.Application/Services/ByocDeploymentStrategy.cs#L7-L12),
    [PlayViaHostedDeploymentStrategy.cs:7-12](../src/PlayVia/PlayVia.Application/Services/PlayViaHostedDeploymentStrategy.cs#L7-L12).
  - Bővítési pontok a cloud providerekhez (gép/hálózat létrehozása):
    `IHostingProvider`, `IInfrastructureProvisioner`:
    [IDeploymentStrategy.cs:161-182](../src/PlayVia/PlayVia.Application/Interfaces/IDeploymentStrategy.cs#L161-L182).
- **Új hosting mód bekötése:** egy új `IDeploymentStrategy` implementáció és egy
  DI sor. Nem változik az adatbázis séma, a lifecycle pipeline, a controllerek
  és a frontend állapotkezelés sem. Ha egy mód nem elérhető, az
  `UnavailableReason` jelzi; ezt a backend és a varázsló is mutatja
  ([ServerLifecycleService.cs:37-44](../src/PlayVia/PlayVia.Application/Services/ServerLifecycleService.cs#L37-L44),
  [CreateServerSteps.tsx:440-477](../src/PlayVia/PlayVia.React/src/components/CreateServer/CreateServerSteps.tsx#L440-L477)).

## 5. Egységes Docker kezelés

- Minden szerver definíció verzió ugyanabban a formában érkezik: egy
  csomag, aminek a közepe egy **`docker-compose.yml`**. Hosting módtól
  függetlenül ugyanazt a csomagot kell futtatni, csak máshol.
- A konténerkezelés egy runtime-semleges interfész mögött van:
  [IContainerRuntime.cs:9-80](../src/PlayVia/PlayVia.Application/Interfaces/IContainerRuntime.cs#L9-L80)
  (create, start, stop, kill, recreate, inspect, exec, volume-ok…).
- Az egyetlen implementáció a Docker Compose. Minden Docker-specifikus dolog
  ebben az egy fájlban van:
  [DockerComposeRuntime.cs:18-27](../src/PlayVia/PlayVia.Infrastructure/Containers/DockerComposeRuntime.cs#L18-L27).
  - Determinisztikus projektnév: `playvia-<purpose>-<id>`. Így egy összeomlás
    után is megtalálja és újra tudja használni ugyanazt a deploymentet:
    [DockerComposeRuntime.cs:250](../src/PlayVia/PlayVia.Infrastructure/Containers/DockerComposeRuntime.cs#L250).
- Biztonsági policy a feltöltött (nem megbízható) Compose fájlokra: tiltja a
  privileged módot, a host network/PID használatát, a bind mountokat stb.,
  és egy megerősített másolatot készít (loopback portok, erőforráslimitek,
  logging): [ComposeSecurityPolicy.cs:22-34](../src/PlayVia/PlayVia.Infrastructure/Containers/ComposeSecurityPolicy.cs#L22-L34).
- **Ugyanez a runtime szolgál ki két felhasználást:**
  - a verziófeltöltés **smoke tesztjét** (ideiglenes deployment), lásd
    [10. fejezet](#10-új-szerver-definíció-verzió-pipeline);
  - a Test módú szerverek tartós deploymentjét
    ([TestDeploymentStrategy.cs:41-68](../src/PlayVia/PlayVia.Application/Services/TestDeploymentStrategy.cs#L41-L68)).
- A stratégia **nem tartalmaz Docker-specifikus kódot**, csak az
  `IContainerRuntime`-ot hívja (start: [TestDeploymentStrategy.cs:209-222](../src/PlayVia/PlayVia.Application/Services/TestDeploymentStrategy.cs#L209-L222)).
- **Miért nem kell a Docker részt módosítani a többi hosting módhoz?**
  - A csomag renderelése (tokenek → értékek), a Compose security policy és az
    életciklus-lépések (create/start/stop/inspect) módtól függetlenek.
  - Csak az változik, **hol** fut a `docker compose`: Local módban az agent
    futtatja a user gépén, BYOC/Hosted módban egy provisionált gépen
    (`IInfrastructureProvisioner`). A stratégia dönti el a helyet, a
    konténerkezelés ugyanaz marad.

## 6. Szerver életciklus: létrehozás, start, stop, restart (backend)

**Három külön fogalom**
([ServerLifecyclePolicy.cs:6-9](../src/PlayVia/PlayVia.Domain/Validations/ServerLifecyclePolicy.cs#L6-L9)):

- **DesiredState** – mit akar a user (`Stopped`, `Running`, `Deleted`):
  [ServerDesiredState.cs](../src/PlayVia/PlayVia.Domain/Enums/ServerDesiredState.cs)
- **RuntimeState** – mit *figyeltünk meg* ténylegesen (`Provisioning`,
  `Starting`, `Running`, `Stopping`, `Failed`…):
  [ServerRuntimeState.cs](../src/PlayVia/PlayVia.Domain/Enums/ServerRuntimeState.cs)
- **ServerOperation** – a folyamatban lévő munka: típus, státusz, aktuális
  lépés (stage), hibakód, hibaüzenet:
  [ServerOperation.cs:6-53](../src/PlayVia/PlayVia.Domain/Entities/ServerOperation.cs#L6-L53)

**A kérés útja**

1. **Endpoint** – mind `202 Accepted`-et ad vissza a létrejött operation
   azonosítójával, nem várja meg a végét:
   - Create: [MyServersController.cs:55-64](../src/PlayVia/PlayVia.Api/Controllers/MyServersController.cs#L55-L64)
   - Start: [MyServersController.cs:67-77](../src/PlayVia/PlayVia.Api/Controllers/MyServersController.cs#L67-L77)
   - Stop: [MyServersController.cs:83-94](../src/PlayVia/PlayVia.Api/Controllers/MyServersController.cs#L83-L94)
   - Restart: [ServerManagementController.cs:92-103](../src/PlayVia/PlayVia.Api/Controllers/ServerManagementController.cs#L92-L103)
   - Delete: [MyServersController.cs:97-107](../src/PlayVia/PlayVia.Api/Controllers/MyServersController.cs#L97-L107)
   - Operation lekérdezés: [MyServersController.cs:41-52](../src/PlayVia/PlayVia.Api/Controllers/MyServersController.cs#L41-L52)
2. **Elfogadás** – először validál, utána egyetlen tranzakcióban menti a
   szándékot és a `Pending` operationt, és csak a commit után küldi tovább
   végrehajtásra:
   [ServerLifecycleService.cs:10-142](../src/PlayVia/PlayVia.Application/Services/ServerLifecycleService.cs#L10-L142).
   Stop/restartnál (graceful/azonnali leállítás, figyelmeztetés a játékosoknak):
   [ServerManagementService.cs:430](../src/PlayVia/PlayVia.Application/Services/ServerManagementService.cs#L430).
3. **Szabályok** – mikor fogadható el egy művelet (pl. futó szervert nem lehet
   újra indítani, restart csak futó szerveren):
   [ServerLifecyclePolicy.cs:91-138](../src/PlayVia/PlayVia.Domain/Validations/ServerLifecyclePolicy.cs#L91-L138),
   engedélyezett állapotátmenetek:
   [ServerLifecyclePolicy.cs:12-86](../src/PlayVia/PlayVia.Domain/Validations/ServerLifecyclePolicy.cs#L12-L86).
4. **Mentés** – egy tranzakcióban: policy ellenőrzés, DesiredState beállítása,
   új operation:
   [ServerLifecycleRepository.cs:122-205](../src/PlayVia/PlayVia.Infrastructure/Servers/ServerLifecycleRepository.cs#L122-L205).
   - **Egyszerre csak egy aktív operation** lehet szerverenként; ezt egy
     részleges unique index garantálja versenyhelyzetben is:
     [ServerOperationConfiguration.cs:56-61](../src/PlayVia/PlayVia.Infrastructure/Persistence/Configurations/ServerOperationConfiguration.cs#L56-L61).
   - **Idempotency key**: egy újraküldött kérés (pl. elveszett válasz után) a
     már meglévő operationt adja vissza, nem indít újat
     ([ServerLifecycleRepository.cs:136-149](../src/PlayVia/PlayVia.Infrastructure/Servers/ServerLifecycleRepository.cs#L136-L149),
     createnél [ServerLifecycleService.cs:30-35](../src/PlayVia/PlayVia.Application/Services/ServerLifecycleService.cs#L30-L35)).
5. **Ütemezés Hangfire-rel** – a `servers` queue-n, automatikus retry nélkül,
   mert a runtime-műveleteket nem szabad vakon megismételni:
   [HangfireServerOperationDispatcher.cs:8-24](../src/PlayVia/PlayVia.Infrastructure/Servers/HangfireServerOperationDispatcher.cs#L8-L24).
6. **Végrehajtás (pipeline)** –
   [ServerLifecyclePipeline.cs:38-134](../src/PlayVia/PlayVia.Application/Services/ServerLifecyclePipeline.cs#L38-L134)
   - **Claim**: `Pending → Running` atomikusan (row version, compare-and-swap),
     így két worker nem hajthatja végre ugyanazt:
     [ServerLifecycleRepository.cs:207-256](../src/PlayVia/PlayVia.Infrastructure/Servers/ServerLifecycleRepository.cs#L207-L256).
   - Típus szerinti elágazás: [ServerLifecyclePipeline.cs:70-85](../src/PlayVia/PlayVia.Application/Services/ServerLifecyclePipeline.cs#L70-L85).
   - **Create**: validálás → verzió feloldása → fájlok előkészítése →
     konfiguráció alkalmazása → konténer létrehozása → indítás → ellenőrzés:
     [ServerLifecyclePipeline.cs:153-205](../src/PlayVia/PlayVia.Application/Services/ServerLifecyclePipeline.cs#L153-L205).
   - **Start + readiness ellenőrzés** (ha a játék indulás közben leáll, a log
     utolsó sorait is visszaadja):
     [ServerLifecyclePipeline.cs:243-301](../src/PlayVia/PlayVia.Application/Services/ServerLifecyclePipeline.cs#L243-L301).
   - **Stop** – a leállást megfigyeléssel erősíti meg, nem feltételezi:
     [ServerLifecyclePipeline.cs:366-378](../src/PlayVia/PlayVia.Application/Services/ServerLifecyclePipeline.cs#L366-L378),
     [:406-422](../src/PlayVia/PlayVia.Application/Services/ServerLifecyclePipeline.cs#L406-L422).
   - **Restart** = stop + megerősítés + ugyanannak a deploymentnek az indítása
     (ugyanazok a volume-ok, a világ megmarad):
     [ServerLifecyclePipeline.cs:380-391](../src/PlayVia/PlayVia.Application/Services/ServerLifecyclePipeline.cs#L380-L391).
   - **Hiba esetén** újra megfigyeli a valós állapotot, és ezt rögzíti. Egy
     félresikerült create után mindent eltakarít:
     [ServerLifecyclePipeline.cs:742](../src/PlayVia/PlayVia.Application/Services/ServerLifecyclePipeline.cs#L742).
7. **Recovery job** – percenként fut. Újra elküldi a beragadt `Pending`
   operationöket, a túl régóta `Running` operationöket pedig „megszakadt”
   állapotba teszi:
   [ServerOperationRecoveryJob.cs:7-42](../src/PlayVia/PlayVia.Application/Services/ServerOperationRecoveryJob.cs#L7-L42),
   regisztráció: [HangfireRecurringJobs.cs:21-26](../src/PlayVia/PlayVia.Infrastructure/Authentication/HangfireRecurringJobs.cs#L21-L26).

## 7. Köztes állapotok és lépésleírások

- **A backend az egyetlen igazságforrás.** A lépések listája, a címkék és az
  üzenetek mind a backendről jönnek, a frontend csak megjeleníti őket:
  [ServerOperationStages.cs:5-8](../src/PlayVia/PlayVia.Application/Dtos/Servers/ServerOperationStages.cs#L5-L8).
- Lépések (stage-ek) enumja, minden operation típus közösen használja:
  [ServerOperationStage.cs:7-24](../src/PlayVia/PlayVia.Domain/Enums/ServerOperationStage.cs#L7-L24).
- **Lépésterv** típusonként (pl. Create 7 lépés, Start 3, Stop 3, Restart 5).
  Ha a user kérte a játékosok figyelmeztetését, egy plusz lépés kerül bele:
  [ServerOperationStages.cs:10-101](../src/PlayVia/PlayVia.Application/Dtos/Servers/ServerOperationStages.cs#L10-L101).
- **Rövid címke** a lépéslistához (pl. „Start server”, „Confirm shutdown”):
  [ServerOperationStages.cs:124-164](../src/PlayVia/PlayVia.Application/Dtos/Servers/ServerOperationStages.cs#L124-L164).
- **Részletes üzenet** arról, ami éppen történik (pl. „Creating the server
  container. Downloading the game image can take a few minutes.”):
  [ServerOperationStages.cs:167-228](../src/PlayVia/PlayVia.Application/Dtos/Servers/ServerOperationStages.cs#L167-L228).
- **Lépésállapotok** (`completed`, `active`, `failed`, `pending`) a terv és az
  aktuális stage alapján: [ServerOperationStages.cs:230-250](../src/PlayVia/PlayVia.Application/Dtos/Servers/ServerOperationStages.cs#L230-L250).
- **Mentés lépésenként**: a pipeline minden lépés *előtt* beírja az
  adatbázisba az aktuális stage-et
  ([ServerLifecyclePipeline.cs:946-950](../src/PlayVia/PlayVia.Application/Services/ServerLifecyclePipeline.cs#L946-L950)),
  saját DbContext scope-ban, hogy egy hiba ne görgethesse vissza a progresst:
  [DatabaseServerOperationProgressReporter.cs:12-34](../src/PlayVia/PlayVia.Infrastructure/Servers/DatabaseServerOperationProgressReporter.cs#L12-L34).
- **Megjelenített státusz** (`Creating`, `Starting`, `Restarting`, `Stopping`,
  `Deleting`, `Updating`): ha van aktív operation, annak a típusából jön,
  különben a megfigyelt RuntimeState-ből:
  [MyServersMappings.cs:21-48](../src/PlayVia/PlayVia.Application/Mappings/MyServersMappings.cs#L21-L48),
  enum: [ServerLifecycleDtos.cs:8-21](../src/PlayVia/PlayVia.Application/Dtos/Servers/ServerLifecycleDtos.cs#L8-L21).
- **Engedélyezett gombok** (`canStart`, `canStop`, `canRestart`,
  `canDelete`): ugyanazzal a domain policyval számolja a backend, amivel az
  elfogadáskor is ellenőriz, így a UI és a backend nem térhet el egymástól:
  [MyServersMappings.cs:57-76](../src/PlayVia/PlayVia.Application/Mappings/MyServersMappings.cs#L57-L76).
- Progress DTO összeállítása: [MyServersMappings.cs:78-98](../src/PlayVia/PlayVia.Application/Mappings/MyServersMappings.cs#L78-L98).
- **Frontend megjelenítés**: üzenet, „Step X of Y”, progress bar, lépéslista
  ikonokkal, hibánál hibakód és log részlet:
  [ServerOperationProgress.tsx:40-163](../src/PlayVia/PlayVia.React/src/components/MyServers/ServerOperationProgress.tsx#L40-L163);
  státusz badge: [StatusBadge.tsx](../src/PlayVia/PlayVia.React/src/components/Common/StatusBadge.tsx).

## 8. Status polling a frontenden

- **Újrahasználható polling hook**:
  [use-polling-refresh.ts:45-128](../src/PlayVia/PlayVia.React/src/hooks/use-polling-refresh.ts#L45-L128)
  - A következő frissítést attól számolja, amikor az előző **befejeződött**,
    nem egy feltételezett kérésidőből
    ([:30-37](../src/PlayVia/PlayVia.React/src/hooks/use-polling-refresh.ts#L30-L37), [:95-96](../src/PlayVia/PlayVia.React/src/hooks/use-polling-refresh.ts#L95-L96)).
  - Két frissítés soha nem fut egyszerre (`inFlight` ref):
    [:76-93](../src/PlayVia/PlayVia.React/src/hooks/use-polling-refresh.ts#L76-L93).
  - Ha a böngészőfül rejtett, szünetel, és amikor újra látható, azonnal
    frissít: [:110-121](../src/PlayVia/PlayVia.React/src/hooks/use-polling-refresh.ts#L110-L121).
  - Visszaszámlálót ad a UI-nak („refresh in X s”) és „refresh now” funkciót.
- **Választható intervallum** (15/30/60/120 s), localStorage-ban megjegyezve:
  [preferences-store.ts:4-45](../src/PlayVia/PlayVia.React/src/contexts/preferences-store.ts#L4-L45).
- **My Servers lista**: a listát a beállított intervallummal frissíti, akció
  után azonnal: [MyServersPage.tsx:67-81](../src/PlayVia/PlayVia.React/src/pages/MyServersPage.tsx#L67-L81),
  akciók (start/stop/restart/delete idempotency key-jel):
  [MyServersPage.tsx:111-163](../src/PlayVia/PlayVia.React/src/pages/MyServersPage.tsx#L111-L163).
- **Szerver részletei oldal**:
  [MyServersDetailsPage.tsx:72-104](../src/PlayVia/PlayVia.React/src/pages/MyServersDetailsPage.tsx#L72-L104)
  - Amíg fut egy operation, gyakrabban frissít (5 s):
    [:53](../src/PlayVia/PlayVia.React/src/pages/MyServersDetailsPage.tsx#L53), [:77-79](../src/PlayVia/PlayVia.React/src/pages/MyServersDetailsPage.tsx#L77-L79).
  - Amikor egy operation véget ér (megváltozik vagy eltűnik az ID-ja), minden
    érintett lekérdezést újratölt:
    [:96-104](../src/PlayVia/PlayVia.React/src/pages/MyServersDetailsPage.tsx#L96-L104).
- **React Query integráció**: csak a képernyőn lévő lekérdezéseket kéri le
  újra, a már futó kérést nem szakítja meg, a drága tartalomlistázásokat
  kihagyja: [server-queries.ts:15-70](../src/PlayVia/PlayVia.React/src/utils/server-queries.ts#L15-L70).
- A start/stop/restart gomb **nem vár** a végeredményre. A `202` után a
  pollingból derül ki, hol tart az operation, ezért egy böngésző-újratöltés
  vagy hálózati hiba nem veszíti el a folyamatot.

## 9. Szerver létrehozás varázsló (oda-vissza lépkedés)

- **Lépések**: Game → Definition → Version → Configure → Hosting → Review
  ([create-server-wizard-context.ts:24-25](../src/PlayVia/PlayVia.React/src/contexts/create-server-wizard-context.ts#L24-L25),
  [:92-99](../src/PlayVia/PlayVia.React/src/contexts/create-server-wizard-context.ts#L92-L99)).
- **Az állapot a Layoutban él**, egy React Context providerben, ezért oldalak
  közötti navigáláskor nem veszik el:
  [Layout.tsx:10-12](../src/PlayVia/PlayVia.React/src/pages/Layout.tsx#L10-L12),
  provider: [create-server-wizard-context.ts:248-513](../src/PlayVia/PlayVia.React/src/contexts/create-server-wizard-context.ts#L248-L513).
- **A kiválasztás az URL-ben van**, így minden lépés linkelhető és könyvjelzőzhető:
  - `/create` → játék választás
  - `/games/:gameId/create` → definíció
  - `/games/:gameId/server-definitions/:defId/create` → verzió
  - `/games/:gameId/server-definitions/:defId/create/:versionId` → konfigurálás,
    a Hosting és a Review pedig `?step=hosting|review` paraméterrel.
  - Útvonalak: [router.tsx:53-119](../src/PlayVia/PlayVia.React/src/router.tsx#L53-L119),
    URL építés: [use-create-server-navigation.ts:11-29](../src/PlayVia/PlayVia.React/src/hooks/use-create-server-navigation.ts#L11-L29).
- **Belépés bármelyik lépésnél**: pl. a játék oldaláról vagy egy definíció
  oldaláról indulva a korábbi lépések már kész vannak. Az *entry step* az
  útvonalból jön:
  [CreateServerPage.tsx:75-86](../src/PlayVia/PlayVia.React/src/pages/CreateServerPage.tsx#L75-L86), [:240-242](../src/PlayVia/PlayVia.React/src/pages/CreateServerPage.tsx#L240-L242).
  Az adott útvonalhoz csak a szükséges adatot kéri le (játék / definíció /
  verzió endpoint): [CreateServerPage.tsx:153-204](../src/PlayVia/PlayVia.React/src/pages/CreateServerPage.tsx#L153-L204).
- **Navigáció (`goToStep`)** – egyetlen függvény intézi az előre- és a
  visszalépést is, az URL-t írja át:
  [create-server-wizard-context.ts:291-330](../src/PlayVia/PlayVia.React/src/contexts/create-server-wizard-context.ts#L291-L330).
  - Hosting/Review-ra csak hibátlan konfigurációval lehet továbblépni ([:293-297](../src/PlayVia/PlayVia.React/src/contexts/create-server-wizard-context.ts#L293-L297)).
- **Védelem kézi URL-módosítás ellen**: a `?step=` csak akkor érvényes, ha a
  szükséges kiválasztások megvannak, és nem az entry step elé mutat, különben
  az entry stepre esik vissza:
  [create-server-wizard-context.ts:274-289](../src/PlayVia/PlayVia.React/src/contexts/create-server-wizard-context.ts#L274-L289).
- **Kattintható stepper**: a már teljesített lépésekre vissza lehet kattintani:
  [CreateServerSteps.tsx:38-123](../src/PlayVia/PlayVia.React/src/components/CreateServer/CreateServerSteps.tsx#L38-L123) (gomb: [:95-103](../src/PlayVia/PlayVia.React/src/components/CreateServer/CreateServerSteps.tsx#L95-L103)).
- **Mi marad meg és mi törlődik visszalépéskor**: ha a user egy korábbi
  lépésben *mást* választ (más játék/definíció/verzió), az attól függő adatok
  törlődnek (mezők, név):
  [create-server-wizard-context.ts:379-407](../src/PlayVia/PlayVia.React/src/contexts/create-server-wizard-context.ts#L379-L407).
  Ha ugyanazt hagyja, minden beírt érték megmarad.
- **Draft mentés és folytatás**: a varázsló állapota piszkozatként menthető,
  és a My Servers oldalról folytatható. A mentett értékek felülírják a
  defaultokat azoknál a mezőknél, amelyek még léteznek:
  [create-server-wizard-context.ts:209-224](../src/PlayVia/PlayVia.React/src/contexts/create-server-wizard-context.ts#L209-L224), [:409-415](../src/PlayVia/PlayVia.React/src/contexts/create-server-wizard-context.ts#L409-L415);
  mentés: [use-create-server-submission.ts:110-146](../src/PlayVia/PlayVia.React/src/hooks/use-create-server-submission.ts#L110-L146);
  backend: [ServerDraftService.cs](../src/PlayVia/PlayVia.Application/Services/ServerDraftService.cs),
  [ServerDraftsController.cs](../src/PlayVia/PlayVia.Api/Controllers/ServerDraftsController.cs).
  A draft nem foglal erőforrást, és indításkor újra teljesen validálódik
  ([ServerLifecycleService.cs:74-95](../src/PlayVia/PlayVia.Application/Services/ServerLifecycleService.cs#L74-L95)).
- **Beküldés**: egyszer küldi el, idempotency key-jel. Ha elveszett a válasz,
  az újrapróbálás ugyanazt az operationt kapja vissza; sikeres elfogadás után
  átirányít a My Servers oldalra:
  [use-create-server-submission.ts:36-107](../src/PlayVia/PlayVia.React/src/hooks/use-create-server-submission.ts#L36-L107).

## 10. Új szerver definíció verzió pipeline

Egy verzió feltöltésekor a backend ezt kapja: ZIP csomag (benne a
`docker-compose.yml`), **user manifest** (JSON), monitoring és adapter
konfiguráció, smoke-test értékek. A pipeline elején az olcsó ellenőrzések
futnak, és csak utánuk jön a CPU/disk/Docker igényes munka:
[VersionUploadPipeline.cs:12-20](../src/PlayVia/PlayVia.Application/Services/VersionUploadPipeline.cs#L12-L20),
lépések enumja: [VersionUploadStage.cs:5-20](../src/PlayVia/PlayVia.Domain/Enums/VersionUploadStage.cs#L5-L20).

Lépések ([VersionUploadPipeline.cs:98-238](../src/PlayVia/PlayVia.Application/Services/VersionUploadPipeline.cs#L98-L238)):

1. **Kérés és cél validálása** – új vagy meglévő definíció, kvóta, jogosultság ([:103-123](../src/PlayVia/PlayVia.Application/Services/VersionUploadPipeline.cs#L103-L123)).
2. **Manifest validálása** – a user manifest parse-olása és szabályai ([:125-129](../src/PlayVia/PlayVia.Application/Services/VersionUploadPipeline.cs#L125-L129)), lásd lent.
3. **Archív vizsgálata** – méret, kvóta, korlátozott kicsomagolás (zip bomb ellen) ([:131-151](../src/PlayVia/PlayVia.Application/Services/VersionUploadPipeline.cs#L131-L151)).
4. **Tokenek keresése és ellenőrzése** – minden fájlban megkeresi a
   `{{playvia.<id>}}` tokeneket, és ellenőrzi, hogy mindegyikhez tartozik-e
   manifest mező ([:153-166](../src/PlayVia/PlayVia.Application/Services/VersionUploadPipeline.cs#L153-L166)).
5. **Adapter és feature-ök ellenőrzése** a Compose forrás alapján ([:168-183](../src/PlayVia/PlayVia.Application/Services/VersionUploadPipeline.cs#L168-L183)).
6. **Smoke-test másolat renderelése** – a tokenek helyére a smoke-test értékek kerülnek ([:185-200](../src/PlayVia/PlayVia.Application/Services/VersionUploadPipeline.cs#L185-L200)).
7. **Konténeres smoke test** – a csomagot ténylegesen elindítja Dockerben, és
   megvárja, amíg kész lesz ([:202-210](../src/PlayVia/PlayVia.Application/Services/VersionUploadPipeline.cs#L202-L210), [SmokeTestRunner.cs](../src/PlayVia/PlayVia.Application/Services/SmokeTestRunner.cs)).
8. **Artifact feldolgozás** – SHA-256 hash, tartalom szerint címzett tárolás,
   deduplikáció ([:212-214](../src/PlayVia/PlayVia.Application/Services/VersionUploadPipeline.cs#L212-L214)).
9. **Mentés egy tranzakcióban** – a verzió, a user manifest, a normalizált
   manifest és a fájl-mappingek ([:216-237](../src/PlayVia/PlayVia.Application/Services/VersionUploadPipeline.cs#L216-L237),
   repository: [VersionUploadRepository.cs:116](../src/PlayVia/PlayVia.Infrastructure/Services/VersionUploadRepository.cs#L116), [:234-235](../src/PlayVia/PlayVia.Infrastructure/Services/VersionUploadRepository.cs#L234-L235)).
- Konzisztencia: a fájlok és a DB nem lehetnek egy tranzakcióban, ezért előbb
  a megváltoztathatatlan blobok kerülnek publikálásra, és a DB commit jön
  utoljára. Hibánál takarít.
- A tárolás: `Artifact` = közös, megváltoztathatatlan tartalom SHA-256 alapján
  ([Artifact.cs:5-10](../src/PlayVia/PlayVia.Domain/Entities/Artifact.cs#L5-L10)),
  `ServerDefinitionVersionFile` = verziónkénti logikai útvonal → artifact
  ([ServerDefinitionVersionFile.cs:5-14](../src/PlayVia/PlayVia.Domain/Entities/ServerDefinitionVersionFile.cs#L5-L14)).

**User manifest → normalized (resolved) manifest**

- **User manifest** = amit a publisher ír: mezők listája (id, label, type,
  default, section, validációs szabályok). Ez írja le a felhasználónak
  szánt beállításokat.
  - Séma és támogatott mezőtípusok (`text`, `number`, `checkbox`, `select`,
    `radio`, `slider`, `textarea`, `multi-select`, `autocomplete`,
    `multi-autocomplete`): [UserManifestParser.cs:9-21](../src/PlayVia/PlayVia.Application/Services/UserManifestParser.cs#L9-L21).
  - Egyetlen parser van, ezt használja a feltöltés és a varázsló is, így egy
    szabályrendszer dönti el, mi számít érvényes manifestnek.
  - Parse-olt modell: [ManifestModels.cs:5-29](../src/PlayVia/PlayVia.Application/Dtos/VersionUploads/ManifestModels.cs#L5-L29).
- **Token szintaxis**: `{{playvia.<név>}}`, `\{{playvia...}}` escape-pel:
  [PlayViaTokenSyntax.cs:5-20](../src/PlayVia/PlayVia.Application/Validations/PlayViaTokenSyntax.cs#L5-L20).
  A scanner csak szöveget keres, semmit nem értékel ki (nem template engine):
  [PlayViaTokenScanner.cs:9-15](../src/PlayVia/PlayVia.Application/Services/PlayViaTokenScanner.cs#L9-L15).
- **Normalizálás**: a [PackageTokenResolver.cs:7-13](../src/PlayVia/PlayVia.Application/Services/PackageTokenResolver.cs#L7-L13)
  összeveti a tokeneket a manifest mezőkkel, és felírja, **melyik mező melyik
  fájl melyik sorában/oszlopában** szerepel.
- **Resolved manifest** = csak validált sablonhelyek: compose fájl neve,
  token szintaxis, mezőnként a fájlok és pozíciók, sablonfájlok listája.
  **Nincs benne** smoke-test érték, titok, abszolút útvonal vagy hash:
  [ManifestModels.cs:38-57](../src/PlayVia/PlayVia.Application/Dtos/VersionUploads/ManifestModels.cs#L38-L57).
- Mindkettő a verzión tárolódik:
  [ServerDefinitionVersion.cs:19-20](../src/PlayVia/PlayVia.Domain/Entities/ServerDefinitionVersion.cs#L19-L20).
  A user manifestből lesz a **UI**, a resolved manifestből a **renderelés**.

## 11. User manifest → input mezők → a user konténere

**1) Backend: manifest → mező DTO-k**

- A varázsló endpointjai (játék / definíció / verzió szerint):
  [GameController.cs:41](../src/PlayVia/PlayVia.Api/Controllers/GameController.cs#L41),
  [ServerDefinitionController.cs:34-66](../src/PlayVia/PlayVia.Api/Controllers/ServerDefinitionController.cs#L34-L66).
- A verzió user manifestjéből mezőlista lesz. Ha a manifest hiányzik vagy
  érvénytelen, figyelmeztetés megy a frontendre:
  [CreateServerWizardMappings.cs:60](../src/PlayVia/PlayVia.Application/Mappings/CreateServerWizardMappings.cs#L60),
  [:73-110](../src/PlayVia/PlayVia.Application/Mappings/CreateServerWizardMappings.cs#L73-L110).

**2) Frontend: DTO → UI mezők → renderelés**

- DTO → `ConfigField` konverzió típusellenőrzéssel. Egy használhatatlan mező
  esetén inkább nem mutat semmit, mint hibás formot:
  [create-server-wizard-context.ts:155-207](../src/PlayVia/PlayVia.React/src/contexts/create-server-wizard-context.ts#L155-L207).
  Típus: [config-field.ts](../src/PlayVia/PlayVia.React/src/types/config-field.ts).
- A mezők `section` szerint csoportosítva jelennek meg kártyákon:
  [CreateServerSteps.tsx:329-438](../src/PlayVia/PlayVia.React/src/components/CreateServer/CreateServerSteps.tsx#L329-L438) (csoportosítás: [:340](../src/PlayVia/PlayVia.React/src/components/CreateServer/CreateServerSteps.tsx#L340), [:373-416](../src/PlayVia/PlayVia.React/src/components/CreateServer/CreateServerSteps.tsx#L373-L416)).
- Mezőtípusonként egy `switch` választja ki a komponenst (text, number,
  select, autocomplete, multi-select, radio, checkbox, slider…):
  [ConfigurationField.tsx:44-288](../src/PlayVia/PlayVia.React/src/components/Common/ConfigurationField.tsx#L44-L288).
- Kliensoldali validáció ugyanazokkal a szabályokkal (required, min/max, regex,
  egyedi hibaüzenetek): [config-field-validation.ts:44](../src/PlayVia/PlayVia.React/src/utils/config-field-validation.ts#L44).
  Ugyanez a komponens és validáció működik a szerver Config tabján is.
- Beküldés: `{ mezőId: érték }` objektum: [use-create-server-submission.ts:23-34](../src/PlayVia/PlayVia.React/src/hooks/use-create-server-submission.ts#L23-L34).

**3) Backend: értékek → renderelt fájlok → konténer**

- A backend **újra validál** a manifest szabályai alapján (a kliens
  validációja csak kényelmi funkció), és az értékekből literális token értékek
  lesznek:
  [ServerConfigurationResolver.cs:15-39](../src/PlayVia/PlayVia.Application/Services/ServerConfigurationResolver.cs#L15-L39),
  [ManifestValueResolver.cs:9-21](../src/PlayVia/PlayVia.Application/Services/ManifestValueResolver.cs#L9-L21)
  (érték → szöveg: [:210-222](../src/PlayVia/PlayVia.Application/Services/ManifestValueResolver.cs#L210-L222)).
  Ugyanazok a szabályok futnak, mint a feltöltéskori smoke tesztnél.

- Elfogadáskor ([ServerLifecycleService.cs:54-56](../src/PlayVia/PlayVia.Application/Services/ServerLifecycleService.cs#L54-L56)),
  majd a pipeline-ban újra ([ServerLifecyclePipeline.cs:164-166](../src/PlayVia/PlayVia.Application/Services/ServerLifecyclePipeline.cs#L164-L166)).

- A konfiguráció a `ServerInstance.ConfigurationJson`-ba kerül, revízió
  számmal ([ServerInstance.cs:16-17](../src/PlayVia/PlayVia.Domain/Entities/ServerInstance.cs#L16-L17)).

- **Renderelés** a Test stratégiában:
  
  - a csomagfájlokat a tartalom szerint címzett tárolóból olvassa vissza, és
    ellenőrzi a hash-üket ([TestDeploymentStrategy.cs:128](../src/PlayVia/PlayVia.Application/Services/TestDeploymentStrategy.cs#L128));
  - a resolved manifest pozícióin kicseréli a tokeneket a user értékeire
    ([TestDeploymentStrategy.cs:166-193](../src/PlayVia/PlayVia.Application/Services/TestDeploymentStrategy.cs#L166-L193),
    [PackageRenderer.cs](../src/PlayVia/PlayVia.Application/Services/PackageRenderer.cs),
    [PlayViaTokenRenderer.cs:11](../src/PlayVia/PlayVia.Application/Services/PlayViaTokenRenderer.cs#L11));
  - mindezt a szerver saját, tartós workspace-ébe írja
    ([LocalServerWorkspaceStore.cs:7-11](../src/PlayVia/PlayVia.Infrastructure/Workspaces/LocalServerWorkspaceStore.cs#L7-L11));
  - utána a security policyn átengedett Compose fájlból létrehozza a konténert
    ([TestDeploymentStrategy.cs:56-65](../src/PlayVia/PlayVia.Application/Services/TestDeploymentStrategy.cs#L56-L65)).

- **Példa** a seedelt Minecraft csomagból:
  
  ```yaml
  # docker-compose.yml (a csomagban)
  environment:
    SERVER_NAME: "{{playvia.server-name}}"
    MAX_PLAYERS: "{{playvia.max-players}}"
  ```
  
  A manifest `server-name` és `max-players` mezőiből lesz két input a
  varázslóban. A user „Kockavilág” / `10` értékei után a konténer
  `SERVER_NAME=Kockavilág`, `MAX_PLAYERS=10` környezeti változókkal indul.

## 12. Seeder

- **Csak Development környezetben** fut, a `--migrate` mód részeként, a
  migrációk és a platform user létrehozása után:
  [Program.cs:248-263](../src/PlayVia/PlayVia.Api/Program.cs#L248-L263).
- A **platform user** (a hivatalos definíciók tulajdonosa) minden
  környezetben létrejön: [PlatformUserProvisioner.cs:9-12](../src/PlayVia/PlayVia.Infrastructure/Services/PlatformUserProvisioner.cs#L9-L12).
- Amit létrehoz: [DevelopmentSampleDataSeeder.cs:348-400](../src/PlayVia/PlayVia.Infrastructure/Services/DevelopmentSampleDataSeeder.cs#L348-L400)
  - egy játékot (IGDB 121 = Minecraft),
  - egy publikus, publikált, hivatalos szerver definíciót,
  - négy verziót (Vanilla, Fabric, Managed Vanilla, Paper):
    [DevelopmentSampleDataSeeder.cs:116-129](../src/PlayVia/PlayVia.Infrastructure/Services/DevelopmentSampleDataSeeder.cs#L116-L129).
- **Nincs kiskapu**: a verziók ugyanazon a feltöltési pipeline-on mennek
  keresztül, mint egy valódi feltöltés (validálás, renderelés, Docker smoke
  test, hash, tárolás):
  [DevelopmentSampleDataSeeder.cs:19-22](../src/PlayVia/PlayVia.Infrastructure/Services/DevelopmentSampleDataSeeder.cs#L19-L22),
  [:511-561](../src/PlayVia/PlayVia.Infrastructure/Services/DevelopmentSampleDataSeeder.cs#L511-L561).
- A minta user manifest (6 különböző mezőtípus):
  [DevelopmentSampleDataSeeder.cs:143-219](../src/PlayVia/PlayVia.Infrastructure/Services/DevelopmentSampleDataSeeder.cs#L143-L219).
- A csomagok ZIP-ként vannak a repóban:
  [Infrastructure/Assets/](../src/PlayVia/PlayVia.Infrastructure/Assets/).
- **Idempotens**: újrafuttatva csak a hiányzó adatot pótolja, a régebbi
  seedelt verziókat újraellenőrzi
  ([:403-450](../src/PlayVia/PlayVia.Infrastructure/Services/DevelopmentSampleDataSeeder.cs#L403-L450)).
- **Reseed**: `--reseed-dev-data` (task: „PlayVia: reseed development data”).
  Minden mintaadatot töröl, a hozzájuk tartozó konténerekkel és volume-okkal
  együtt, majd újra létrehozza:
  [Program.cs:229-245](../src/PlayVia/PlayVia.Api/Program.cs#L229-L245),
  [DevelopmentSampleDataSeeder.cs:221-300](../src/PlayVia/PlayVia.Infrastructure/Services/DevelopmentSampleDataSeeder.cs#L221-L300),
  [reseed-dev-data.sh](../src/infrastructure/scripts/reseed-dev-data.sh).
