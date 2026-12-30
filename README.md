# GomViec (JobAggregatorMVP)

**English** · [Tiếng Việt](README.vi.md)

Job postings in Vietnam are spread over job sites and Facebook groups, each in its own format. GomViec collects
postings from **Vieclam24h** and **public Facebook groups**, uses an AI model to turn free text and images into
the same set of fields, stores them in one PostgreSQL catalog, and lets signed-in users search that catalog.

[![.NET 10](https://img.shields.io/badge/.NET-10.0-purple.svg)](https://dotnet.microsoft.com/)
[![Angular 20](https://img.shields.io/badge/Angular-20-red.svg)](https://angular.dev/)
[![PostgreSQL](https://img.shields.io/badge/PostgreSQL-local%20%2F%20Amazon%20RDS-blue.svg)](https://aws.amazon.com/rds/postgresql/)
[![AWS SAM](https://img.shields.io/badge/AWS-SAM%20%2F%20CloudFormation-orange.svg)](template.yaml)

<!--
  Live demo and screenshots are not in the repository yet.
  When they are available:
    1. Put the demo URL on a line here, for example:  **Live demo:** https://<distribution>.cloudfront.net
    2. Save the screenshots as docs/images/home.png, docs/images/scrape.png and docs/images/admin.png,
       then remove this comment and the one in the "Screenshots" section below.
-->

## What it does

| Area | What a user can do |
| :--- | :--- |
| Search | Search the stored jobs of one source or all of them, by keyword, occupation, experience, province and district. A search only reads the database: it never starts a scrape and uses no quota. |
| Scrape | Ask for N matching jobs from Vieclam24h (by keyword) or from one Facebook group. The run is queued, the page follows its progress, and the result says how many posts were read, matched and rejected, and why the run stopped. |
| AI extraction | Facebook posts go through Amazon Bedrock (Amazon Nova Lite), which decides whether a post is a job and extracts title, salary, requirements, location and contact, including text inside the post's images. |
| History | See your own runs, daily quota usage and statistics. A failed or partial run can be processed again from its stored raw data, without reading the source again. |
| Applying | Mark a job as applied or rejected, and send an application by email from your own Gmail account with your CV attached. |
| Profile | Save a job-search profile (occupations, skills, area, shifts, salary) and filter the catalog by any part of it. |
| Administration | List accounts, grant or remove the Pro plan, suspend an account (mirrored to Cognito), change the Pro limits, pause scraping, and see system-wide figures. Every change needs a reason and is written to an audit log. |

Plans: a **Free** account searches the stored jobs. A **Pro** account can also scrape, within a daily limit of
Facebook groups and a limit of jobs per run. An **Admin** manages accounts and limits.

<!-- Screenshots: add them here once the files exist.
![Home](docs/images/home.png)
![Scrape](docs/images/scrape.png)
![Administration](docs/images/admin.png)
-->

## Architecture

Searching and scraping are separate paths. A search is one database query. A scrape is accepted by the API,
then runs in the background through two queues, so a slow source or a slow AI call never holds a request open.

```mermaid
flowchart TD
    UI["Angular 20 SPA"]

    subgraph Backend[".NET 10"]
        API["User API (minimal API)"]
        Fetcher["Data Fetcher"]
        AI["AI Processor"]
    end

    DB[("PostgreSQL")]
    Raw[("Raw data: disk or Amazon S3")]
    Source["Vieclam24h / Apify (Facebook groups)"]
    Bedrock["Amazon Bedrock (Nova Lite)"]

    UI -->|search, start a run, poll its status| API
    API -->|read and write| DB
    API -->|scraping queue| Fetcher
    Fetcher -->|read posts| Source
    Fetcher -->|store what was read| Raw
    Fetcher -->|processing queue| AI
    AI -->|classify and extract| Bedrock
    AI -->|save jobs, close the run| DB
```

On a developer machine there are no queues: the two background steps run inside the API process.

On AWS the API, the fetcher and the scheduled tasks are Lambda functions, the database is Amazon RDS for
PostgreSQL in private subnets, and in production the AI Processor runs as a Fargate task. Functions inside the
VPC reach the internet over IPv6, so no NAT gateway is needed. The frontend is served from S3 through CloudFront.

![AWS architecture](docs/architecture/diagrams/aws-architecture.png)

The reasons behind these choices are recorded as [architecture decision records](docs/adr/README.md).

## Tech stack

| Layer | Technology |
| :--- | :--- |
| Frontend | Angular 20 (standalone components, signals, lazy routes), AWS Amplify for Cognito sign-in |
| API | ASP.NET Core 10 minimal API, hosted on AWS Lambda or Kestrel |
| Data | PostgreSQL, Entity Framework Core 10 (Npgsql), migrations |
| Background work | Amazon SQS, AWS Lambda, AWS Fargate, EventBridge Scheduler |
| AI | Amazon Bedrock, Amazon Nova Lite (text and images) |
| Sign-in | Amazon Cognito: email and password, TOTP MFA, Google sign-in with account linking |
| Infrastructure | AWS SAM and CloudFormation (`template.yaml`, `infra/`), CloudFront, S3, Secrets Manager, KMS |
| Caching | `HybridCache`, in memory, for the one read that is the same for every account |
| Observability | CloudWatch logs, alarms and dashboard; optionally OpenTelemetry traces and logs sent over OTLP to Grafana (Tempo, Loki) |
| CI/CD | GitHub Actions with OIDC, cfn-lint, Checkov, gitleaks, canary deployment of the API |

## Run it locally

You need the [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0), [Node.js 20 or later](https://nodejs.org/),
a local [PostgreSQL](https://www.postgresql.org/download/) on port 5432, and the EF Core tool
(`dotnet tool install --global dotnet-ef`).

Signing in through the web app needs an Amazon Cognito user pool. Scraping Facebook needs an Apify key and
access to Amazon Bedrock. Searching and scraping Vieclam24h need neither.

**1. Database.** Create the local settings file from the sample (the real file is not in Git), set the
connection string and the Cognito values in it, then apply the migrations:

```powershell
Copy-Item src/JobAggregator.Presentation/appsettings.Development.sample.json src/JobAggregator.Presentation/appsettings.Development.json
dotnet ef database update --project src/JobAggregator.Infrastructure --startup-project src/JobAggregator.Presentation
```

**2. Backend.** The API listens on `http://localhost:5233`, with Swagger at `/swagger`:

```powershell
cd src/JobAggregator.Presentation
$env:ASPNETCORE_ENVIRONMENT = 'Development'
dotnet run --no-launch-profile -- --urls http://localhost:5233
```

**3. Frontend.** The app opens on `http://localhost:4200`:

```powershell
cd job-aggregator-ui
npm install
npm start
```

After signing in, the home page searches the stored jobs, `/scrape` starts a run, `/history` lists your runs and
`/admin` is the administration area.

To call the API from Swagger or curl without a Cognito session, set `Auth__EnableLocalDevTokens=true` and use
one of the stand-in tokens (`dev-admin`, `dev-user-pro`, `dev-user-free`, `dev-user-limited`). They only work
in the Development environment. Details are in
[`docs/operations/local-development.md`](docs/operations/local-development.md).

## Project structure

```text
src/                               The backend, one solution (JobAggregator.slnx), Clean Architecture
  JobAggregator.Domain/            Entities and business constants; depends on nothing
  JobAggregator.Application/       Use cases and rules by feature (Accounts/, Admin/, ApplyByEmail/, Catalog/, Scraping/),
                                   and the interfaces they need (Abstractions/)
  JobAggregator.Infrastructure/    EF Core and PostgreSQL, AWS (SQS, S3, Bedrock, KMS, Scheduler), the scrape sources, Google
  JobAggregator.Presentation/      HTTP routes, sign-in middleware, Lambda handlers, the Cognito adapter; wires it all together
job-aggregator-ui/                 Angular app, one folder per feature
tests/                             xUnit unit tests and integration checks against PostgreSQL
infra/, template.yaml              AWS infrastructure as code
docs/                              Specification, decision records, operations guides
```

Dependencies point inwards: Presentation → Infrastructure → Application → Domain. The use cases read and write
through one repository per aggregate and a unit of work (`IUnitOfWork`), and reach AWS and the scrape sources only
through interfaces of their own; Application does not reference EF Core. The endpoints call each use case through
its interface (`IScrapeRunService`, `IJobSearchService`, ...). Architecture tests in
`tests/JobAggregator.UnitTests/Architecture/` keep these rules ([ADR 0011](docs/adr/0011-clean-architecture.md)).

The endpoints only translate HTTP. The rules live in services, each named after what it does:

| Looking for | Open |
| :--- | :--- |
| Starting, retrying and reading a scrape run | `src/JobAggregator.Application/Scraping/ScrapeRunService.cs` |
| Searching the stored jobs | `src/JobAggregator.Application/Catalog/JobSearchService.cs` |
| Run history, quota usage, statistics | `src/JobAggregator.Application/Scraping/ScrapeHistoryService.cs` |
| Facebook groups and the daily group quota | `src/JobAggregator.Application/Scraping/FacebookGroupService.cs` |
| Sign-in, profile, Google linking | `src/JobAggregator.Application/Accounts/` |
| Admin users, plans, catalog settings, overview | `src/JobAggregator.Application/Admin/` |
| Fetching posts and processing them with AI | `src/JobAggregator.Application/Scraping/Fetching/` and `Scraping/Processing/`; the sources themselves in `src/JobAggregator.Infrastructure/Scraping/` |
| The interfaces the use cases depend on (repositories, unit of work, AWS, sources) | `src/JobAggregator.Application/Abstractions/` |
| Database: context, repositories, unit of work, migrations | `src/JobAggregator.Infrastructure/Persistence/` |
| Applying by email (Gmail, CV) | `src/JobAggregator.Application/ApplyByEmail/` |
| HTTP routes | `src/JobAggregator.Presentation/Jobs/`, `Auth/` and `Apply/` |
| Angular structure and its dependency rules | [`job-aggregator-ui/ARCHITECTURE.md`](job-aggregator-ui/ARCHITECTURE.md) |

## Tests

| What | Command |
| :--- | :--- |
| Unit tests (xUnit, no database) | `dotnet test tests/JobAggregator.UnitTests -c Release` |
| Sign-in and CORS checks | `dotnet run --project tests/Auth.Checks -c Release` |
| Scrape pipeline checks, some against PostgreSQL | `dotnet run --project tests/FacebookFlow.Checks -c Release` (see the flags in `.github/workflows/ci.yml`) |
| Angular unit tests | `cd job-aggregator-ui` then `npx ng test --watch=false --browsers=ChromeHeadless` |
| Angular lint, including the dependency rules | `cd job-aggregator-ui` then `npm run lint` |

CI runs all of them on every push, together with template linting (cfn-lint, Checkov) and secret scanning
(gitleaks).

## Deploying to AWS

The infrastructure is code: `template.yaml` (SAM) for the application and `infra/*.yaml` for the account, CI,
network and database. The order and the commands are in the
[release guide](docs/operations/release-guide.md).

- **CD** (`.github/workflows/deploy.yml`): a merge into `main` deploys `dev`. `prod` waits for approval, deploys
  the API as a canary and runs the database migrations inside the VPC. GitHub signs in to AWS with OIDC, so no
  access key is stored.
- **Secrets** are in AWS Secrets Manager and are read when a function starts. The template and
  `samconfig.toml` only hold secret names.

## Documentation

The detailed documentation is in Vietnamese. Start with [`docs/SPEC.md`](docs/SPEC.md), the specification and
the source of truth for the business rules. The full map is in [`docs/README.md`](docs/README.md).

| Topic | Document |
| :--- | :--- |
| Specification | [`docs/SPEC.md`](docs/SPEC.md) |
| Status, plan and roadmap | [`docs/status-and-roadmap.md`](docs/status-and-roadmap.md) |
| Architecture | [Well-Architected self-review](docs/architecture/well-architected.md), [decision records](docs/adr/README.md), [cost estimate](docs/architecture/cost-estimate.md), [Facebook scrape flow](docs/architecture/facebook-scrape-flow.md) |
| Operations | [Local development](docs/operations/local-development.md), [release guide](docs/operations/release-guide.md), [runbooks](docs/operations/runbooks.md), [service objectives](docs/operations/slo.md) |
