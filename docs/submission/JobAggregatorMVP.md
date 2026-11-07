# JobAggregatorMVP — Software Requirements Specification

- **Project type:** Personal MVP
- **Author:** Nguyễn Thành Đạt
- **Purpose:** Collect, normalize, and search job postings from multiple sources through a single web application.
- **AWS region in the architecture and SAM configuration:** `ap-southeast-1` (Singapore)
- **Architecture:** [Original editable AWS diagram](JobAggregatorMVP.drawio.xml)
- **Source:** [JobAggregator repository](https://github.com/DatNguyenSE/JobAggregator)

## 1. Scope and objectives

Job postings from recruitment sites and Facebook groups use different formats. JobAggregatorMVP collects supported listings, normalizes them into a searchable catalog, and allows users to revisit past collection runs. The application separates interactive search from collection and AI processing so that a browser request can return before a collection run finishes.

The scope includes account registration and sign-in, catalog search, collection from Vieclam24h and Facebook groups, run tracking, retry from retained input, and administration of Free and Pro access. The repository tracks billing, credit purchases, and vector search/RAG as deferred work.

## 2. Actors and functional requirements

| ID | Actor | Required behavior |
| --- | --- | --- |
| FR-01 | Visitor | Register with email and password, verify the account, sign in, or recover a password. Google sign-in is available through Cognito. |
| FR-02 | Authenticated user | Restore a session and view the current application profile. Account security includes MFA setup and a supported account-linking flow. |
| FR-03 | Free or Pro user | Search the stored job catalog without starting a new collection run. |
| FR-04 | Pro user | Request collection from Vieclam24h or a supported Facebook group, subject to source and plan rules. |
| FR-05 | Pro user | View collection status and personal run history. Retry eligible runs using retained input, subject to ownership checks. |
| FR-06 | Administrator | View users, grant or revoke Pro, update plan policy, and review administrative changes. |
| FR-07 | Administrator | Suspend or restore eligible accounts. The repository identifies incomplete Cognito synchronization and failure-recovery behavior for this operation. |

### 2.1. Access and quota rules

- Free users can search existing data. Starting collection requires the applicable Pro permission.
- The documented default Facebook policy is four groups per day and up to 20 posts examined per run. The post cap measures inputs examined. The number of valid job records can be lower.
- Vieclam24h collection uses a separate source path and does not consume the Facebook group quota.
- Status, history, and retry operations check ownership. Administrative operations require the administrative role.
- A supported account-linking flow proves ownership of both identities. The repository records support for linking a Google identity without independent data to a primary email account. Existing Pro access or history on the Google account introduces conflicts that the current flow rejects.

## 3. Frontend and API

The frontend is an Angular 20 standalone application in `job-aggregator-ui/`. It has authentication, job search, run history, and administrative views. Route guards guide navigation. Backend authorization remains authoritative. The Amplify client library manages Cognito sessions, and an HTTP interceptor sends the access token to the configured application API.

| Interface | Purpose |
| --- | --- |
| `GET /api/me` | Read the current application account and access information. |
| `POST /api/jobs/search` | Query existing catalog data by search criteria. |
| `POST /api/jobs/scrape` | Start an eligible collection run. |
| `GET /api/jobs/search/{requestId}` | Retrieve the status of a run. |
| `GET /api/jobs/runs` | List the current user's run history. |
| `GET /api/jobs/facebook-groups` | Retrieve Facebook group catalog entries. |
| `POST /api/jobs/scrape/{id}/retry` | Request reprocessing of an eligible run. |
| `/api/account/security`, `/api/account/link/start`, `/api/account/link/complete` | Read account security information and manage the supported identity-linking flow. |
| `/api/admin/users`, `/api/admin/users/{id}/subscription`, `/api/admin/users/{id}/status`, `/api/admin/policies/pro` | Manage access, account status, and Pro policy. |
| API Gateway WebSocket | Deliver progress updates. The SAM template declares connection and disconnection handlers. |

## 4. AWS architecture and service responsibilities

The supplied draw.io file is the source for the architecture diagram. The table distinguishes services depicted in that design from behavior verified in repository configuration or code. Current AWS resource state was not inspected.

| Service | Role in JobAggregatorMVP | Evidence and scope |
| --- | --- | --- |
| AWS Amplify | Hosts and serves the Angular web client in the diagram. The client calls API Gateway for application operations. | The diagram shows hosting. The frontend separately uses the Amplify SDK for Cognito sessions. |
| Amazon Cognito | Provides the user pool, application client, sign-in flows, Google federation, JWTs, and an administrative group. | The SAM template declares Cognito resources, and the application uses the resulting identity for backend access checks. |
| Amazon API Gateway REST API | Routes browser requests to the User API Lambda for catalog, account, collection, and administration operations. | REST routes are declared in SAM. |
| AWS Lambda — User API | Runs the ASP.NET Core .NET 8 API, applies application-level access and plan rules, reads the catalog, and accepts collection requests. | Implemented in the Presentation project and declared in SAM. |
| Amazon EventBridge | Triggers the Data Fetcher in the supplied architecture. | The checked-in SAM template triggers DataFetcher from the Scraping Queue. The template does not establish the EventBridge trigger depicted in the drawing. |
| AWS Lambda — Data Fetcher | Selects a source strategy, retrieves job data, writes raw data to S3, and publishes a storage reference for downstream processing. | The handler is declared in SAM. The Facebook path uses Apify. |
| Amazon S3 | Stores raw collection output so later stages can retrieve or reprocess it using an object reference. | The raw data bucket is declared in SAM. Downstream processing receives the object reference through SQS. |
| Amazon SQS | Buffers work between application stages. The drawing shows the queue from Data Fetcher to AI Processor. | SAM declares separate Scraping and AI Processing queues and associates each with its Lambda handler. |
| SQS dead-letter queues | Retain messages that reach the configured redrive threshold for inspection and recovery. | SAM declares one DLQ per queue with `maxReceiveCount: 3`. The drawing depicts one DLQ alongside the processing queue. |
| AWS Lambda — AI Processor | Reads raw input from S3, runs the applicable extraction and normalization logic, and persists structured jobs in PostgreSQL. It can publish run progress. | The processing handler and S3, SQS, and Bedrock integration are represented in the repository. |
| Amazon Bedrock | Provides model inference for job extraction and normalization, including analysis of supported Facebook post content and images. | The template grants the processor `bedrock:InvokeModel`, and the repository describes the Facebook extraction path. |
| Amazon Textract | Appears in the AI and Data Extraction Zone as a document text extraction component. | The checked-in SAM template and documented extraction flow establish Bedrock. Active use of Textract remains unverified. |
| Amazon RDS for PostgreSQL | Provides the relational database in the supplied architecture. The User API reads and updates application data, and the AI Processor writes normalized jobs. | Code uses EF Core with Npgsql. The application connects to local PostgreSQL during development and Amazon RDS for PostgreSQL in production. |
| Amazon VPC and VPC Endpoint | The diagram places the User API, AI Processor, and PostgreSQL in a private subnet and depicts an endpoint path to S3 and the extraction zone. | The checked-in SAM template does not establish the depicted VPC attachment or endpoint configuration. |
| Amazon API Gateway WebSocket | Provides the live progress channel with Lambda handlers for connect and disconnect. | SAM declares the WebSocket API. It is additional implementation detail outside the supplied diagram. |
| AWS Secrets Manager | Supplies Google OAuth credentials to the Cognito identity-provider configuration. | SAM uses dynamic Secrets Manager references for the Google client ID and client secret. |
| Amazon CloudWatch | Provides the operational location for reviewing function logs and investigating invocation or processing failures. | The diagram shows CloudWatch in the management and observability area. Specific alarms and retention settings were not verified. |

Apify is an external dependency for the Facebook collection strategy. Source availability and the number of accessible posts depend on the upstream source and query.

## 5. End-to-end processing

### 5.1. Flow in the supplied AWS architecture

1. EventBridge triggers the Data Fetcher Lambda.
2. Data Fetcher retrieves source data through Apify.
3. Data Fetcher writes raw data to S3.
4. Data Fetcher sends the S3 URI through SQS.
5. SQS invokes the AI Processor Lambda. The diagram shows a DLQ for unsuccessful messages that reach the redrive threshold.
6. The AI Processor retrieves raw data from S3 through the VPC endpoint path depicted in the diagram.
7. The processing flow uses the AI and Data Extraction Zone depicted with Textract and Bedrock.
8. The AI Processor stores normalized output in PostgreSQL.
9. The user loads the web client from Amplify. The client calls API Gateway, with Cognito providing identity.
10. API Gateway routes the request to the User API Lambda.
11. The User API accesses the PostgreSQL database.

### 5.2. Collection flow in the repository

1. A signed-in user submits a source and search criteria. The API checks permission and the applicable quota.
2. The API starts the collection flow through the Scraping Queue. DataFetcher consumes the message and selects the source strategy.
3. For Facebook groups, the scraper calls Apify and maps available post data, including text, links, dates, and images where present. Vieclam24h uses its own strategy.
4. DataFetcher stores raw JSON in S3 and publishes an object reference to the AI Processing Queue.
5. The AI Processor reads the stored input and normalizes results. The repository includes duplicate detection and persistence of job posts.
6. Users can check run status, receive progress updates through WebSocket, and revisit their run history. Eligible runs can be retried from retained data.

## 6. Data model

| Domain | Representative records | Purpose |
| --- | --- | --- |
| Job catalog | `JobPost`, `JobLocation`, `SearchKeyword`, `FacebookGroup` | Store normalized postings and searchable source information. |
| Collection runs | `JobSearchRequest`, raw object references | Track processing, history, and inputs retained for retry. |
| Accounts and access | `AppUser`, `AccountIdentity`, `AccountLinkRequest`, `UserSubscription`, `PlanPolicy` | Represent application accounts, identity linking, plan access, and quota policy. |
| Operations | `AdminAudit`, `WebSocketConnection` | Record administrative changes and track connections used for progress. |

The solution separates HTTP and Lambda handlers in Presentation, collection and application rules in BusinessLogic, and PostgreSQL access and migrations in DataAccess.

## 7. Nonfunctional requirements

| ID | Requirement | Verification |
| --- | --- | --- |
| NFR-01 | Authenticate and authorize protected requests by identity, role, plan, and run ownership. | Test missing and invalid JWTs, Free users requesting collection, and cross-account status and retry requests. |
| NFR-02 | Keep interactive requests separate from collection and model execution. | Verify that run submission returns before processing completes and that status can be retrieved separately. |
| NFR-03 | Retain raw inputs and apply duplicate detection during processing and retry. | Retry a representative run and inspect the resulting catalog and run records. |
| NFR-04 | Surface operational failures through status, logs, and queue redrive where applicable. | Trigger a controlled worker failure and inspect the logs, run status, and queue behavior. |
| NFR-05 | Restrict access to credentials and deployment configuration. | Check that deployment secrets are supplied through protected configuration and excluded from the frontend and submission artifacts. |

The project has no confirmed latency, availability, throughput, or cost target in the reviewed materials.

## 8. Deployment and operations

The backend targets .NET 8 and is packaged through AWS SAM. The configured deployment region is Singapore. The frontend build and its API, Cognito, and redirect settings must match the selected environment. PostgreSQL migrations, source credentials, Cognito OAuth configuration, and the backend's AWS permissions must be reviewed before deployment.

For operational checks, inspect User API logs for request failures, Data Fetcher logs for upstream failures, and AI Processor logs for S3 access, Bedrock inference, or database failures. If a run remains pending, check the source queue, processing queue, DLQ, stored object reference, and status endpoint before requesting a retry. Check WebSocket connection handling separately from REST status retrieval.

## 9. Acceptance criteria

| Case | Expected outcome |
| --- | --- |
| Account access | Email and Google sign-in produce a valid application session. Protected calls enforce authentication and role. |
| Catalog search | A valid query returns matching stored jobs. Searching does not create a collection run. |
| Collection permissions | Free users cannot start collection. Eligible Pro users can submit supported source requests. |
| Facebook collection | An eligible run retrieves source posts, stores raw data, publishes a processing message, and persists qualifying jobs. |
| History and retry | The owner can view run status and history and retry eligible retained data. Another account is denied access to those operations. |
| Administrative access | Authorized administrators can update Pro access and policy. Account suspension and restoration require separate verification of synchronization behavior. |
| Failure handling | A controlled provider or worker failure produces observable diagnostics and the configured redrive behavior where applicable. |

The repository includes `tests/Auth.Checks` and `tests/FacebookFlow.Checks`. Project notes record checks of sign-in, MFA setup, and a sample Apify retrieval. This document does not certify end-to-end results on AWS.

## 10. Known limitations and handover

- Repository notes identify incomplete recovery for partial synchronization failures between Cognito and PostgreSQL during account suspension or restoration.
- The deployment's WebSocket authentication and ownership controls need verification before public exposure.
- Confirm which database is active, whether EventBridge and Textract are enabled, and whether the VPC topology in the diagram matches the running environment before making deployment claims.
- Project dates, actual AWS usage and costs, and full release acceptance results remain to be supplied.
- The submission consists of this specification and the editable XML copied from the original draw.io file.

