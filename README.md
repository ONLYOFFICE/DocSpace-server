# ONLYOFFICE DocSpace Server

[![Release Notes](https://img.shields.io/github/release/ONLYOFFICE/DocSpace?style=flat-square)](https://github.com/ONLYOFFICE/DocSpace/releases)
[![License](https://img.shields.io/badge/license-AGPLv3-orange)](https://opensource.org/license/agpl-v3)
[![GitHub stars](https://img.shields.io/github/stars/ONLYOFFICE/DocSpace?style=flat-square)](https://star-history.com/#ONLYOFFICE/DocSpace)
[![Open Issues](https://img.shields.io/github/issues-raw/ONLYOFFICE/DocSpace?style=flat-square)](https://github.com/ONLYOFFICE/DocSpace/issues)

This repository contains the **backend** for [ONLYOFFICE DocSpace](https://github.com/ONLYOFFICE/DocSpace) — a room-based collaborative platform for document management.

> For the full product overview, see the [main repository README](https://github.com/ONLYOFFICE/DocSpace#readme).
> For the frontend setup and architecture, see the [client README](https://github.com/ONLYOFFICE/DocSpace-client#readme).

## Table of Contents

- [Technology Stack](#technology-stack)
- [Project Structure](#project-structure)
- [Getting Started](#getting-started)
  - [Prerequisites](#prerequisites)
  - [Quick Start](#quick-start)
  - [HTTPS & Multi-Portal Dev Setup](#https--multi-portal-dev-setup)
  - [Launch Profiles](#launch-profiles)
  - [Meetings and Team Chat](#meetings-and-team-chat)
  - [Mail](#mail)
  - [Development with VSCode](#development-with-vscode)
  - [Clear Aspire Docker Artifacts](#clear-aspire-docker-artifacts)
- [Port Allocation](#port-allocation)
- [Testing](#testing)
  - [Database Migrations](#database-migrations)
- [Troubleshooting](#troubleshooting)
- [Contributing](#contributing)
- [Licensing](#licensing)

## Technology Stack

### Core
- **Language:** C# 15.0, the net11.0 default (the services set no LangVersion; ASC.Analyzers uses latest; only the legacy net8.0 test projects outside ASC.Tests.slnx, ASC.Common.Tests and ASC.Notify.Textile.Tests, pin 12)
- **Runtime:** .NET 11.0 with ASP.NET Core
- **Orchestration:** .NET Aspire 13.1
- **DI Container:** Autofac 10.0
- **API Versioning:** Asp.Versioning 8.1
- **Object Mapping:** Riok.Mapperly 4.3

### Data & Storage
- **Database:** MySQL 9.5 (primary), PostgreSQL (supported)
- **Caching:** Redis (StackExchange.Redis 2.10, FusionCache 2.5)
- **Search:** OpenSearch
- **Storage:** Abstracted storage layer with multiple providers

### Messaging & Communication
- **Message Brokers:** RabbitMQ 7.2 (primary), Apache Kafka, ActiveMQ, RedisMQ
- **WebSockets:** Socket.IO for real-time updates, served by ASC.Web.Studio (`/socket.io`) — with several Web.Studio processes, each serves the clients connected to it, and the services reach all of them through the cache notification transport (Redis, RabbitMQ or Kafka; not the in-memory one). A client that starts on long polling (a frame that sends its OAuth token in the `Authorization` header) needs a balancer in front of `/socket.io` that keeps its session on one process, as the Node service did; a WebSocket client does not (`SocketMultiNodeTests`). The balancer can be sticky, or route by the session ID: a process with its own IP address in the environment variable `SOCKET_NODE_ADDRESS` issues `sid` values of the form `<mark>.<random>`, where the mark is the first 8 hexadecimal digits (lower case) of the MD5 of that address (`10.244.1.126` → `d457819a`; IPv6 in the compressed form, without brackets). Without the variable the `sid` has no mark
- **Webhooks:** Built-in webhook support

### Authentication & Security
- **Authentication:** JWT Bearer, OpenID Connect
- **Federation:** SAML SSO, Active Directory, LDAP
- **Security:** IP filtering, brute force protection, 2FA, rate limiting

### Observability
- **Logging:** NLog 5.5 with ElasticSearch, Syslog, AWS CloudWatch targets
- **Tracing:** OpenTelemetry 1.15 with OTLP exporter
- **Health Checks:** ASP.NET Health Checks UI for all services

### API Documentation
- **Swagger:** Swashbuckle 10.1
- **Interactive Docs:** Scalar 2.12

### AI
- **AI Integration:** Mscc.GenerativeAI.Microsoft 2.9

### Infrastructure
- **Containerization:** Docker 28.5+
- **Reverse Proxy:** OpenResty (Nginx-based)

## Project Structure

This project is organized as a **.NET solution** with a microservices architecture, containing multiple services and shared libraries.

### Solution Overview

```
server/
├── common/                     # Shared libraries and services
│   ├── ASC.AppHost/           # .NET Aspire orchestrator
│   ├── ASC.Api.Core/          # API foundation
│   ├── ASC.Core.Common/       # Core business logic
│   ├── ASC.Common/            # Common utilities
│   ├── ASC.Data.Storage/      # Storage abstraction
│   ├── ASC.Data.Backup.Core/  # Backup core library
│   ├── ASC.Data.Encryption/   # Data encryption
│   ├── ASC.Data.Reassigns/    # User data reassignment
│   ├── ASC.EventBus/          # Event bus (RabbitMQ, ActiveMQ, Redis, Kafka)
│   ├── ASC.FederatedLogin/    # Federation/SSO
│   ├── ASC.Identity/          # Identity management
│   ├── ASC.ActiveDirectory/   # Active Directory integration
│   ├── ASC.IPSecurity/        # IP security
│   ├── ASC.MessagingSystem/   # Internal messaging
│   ├── ASC.Migration/         # Migration core
│   ├── ASC.Resource.Manager/  # Resource management
│   ├── ASC.Socket.Server/     # Socket.IO v5 / Engine.IO v4 server, hosted by ASC.Web.Studio
│   ├── ASC.SsoAuth/           # SSO authentication
│   ├── ASC.Thumbnails/        # Thumbnail generation
│   ├── ASC.WebDav/            # WebDAV support
│   ├── ASC.Webhooks.Core/     # Webhook support
│   ├── ASC.Analyzers/         # Custom code analyzers
│   ├── services/              # Background services
│   │   ├── ASC.Notify/        # Notification service
│   │   ├── ASC.Studio.Notify/ # Studio notifications
│   │   ├── ASC.Data.Backup/   # Backup service
│   │   ├── ASC.Data.Backup.Worker/  # Backup worker
│   │   ├── ASC.ElasticSearch/ # Search infrastructure
│   │   ├── ASC.ApiSystem/     # API system services
│   │   ├── ASC.TelegramService/    # Telegram integration
│   │   ├── ASC.AuditTrail/   # Audit logging
│   │   └── ASC.ClearEvents/  # Event cleanup
│   └── Tools/                 # Development tools
│       ├── ASC.Migration.Runner/      # DB migration executor
│       ├── ASC.Migrations.Core/       # Migration framework
│       ├── ASC.Api.Documentation/     # API docs generator
│       └── ASC.Data.Stress/           # Stress testing
├── products/                   # Main product modules
│   ├── ASC.Files/             # Document management
│   │   ├── Server/            # Files API (port 5007)
│   │   ├── Worker/            # Files worker (port 5009)
│   │   ├── Core/              # Files business logic
│   │   └── Tests/             # Files tests
│   ├── ASC.People/            # User management
│   │   ├── Server/            # People API (port 5004)
│   │   └── Tests/             # People tests
│   └── ASC.AI/                # AI features
│       ├── Server/            # AI API (port 5157)
│       ├── Worker/            # AI worker (port 5154)
│       └── Core/              # AI business logic
├── web/                        # Web layer
│   ├── ASC.Web.Api/           # Main REST API (port 5000)
│   ├── ASC.Web.Studio/        # Studio backend (port 5003)
│   ├── ASC.Web.Core/          # Shared web core
│   └── ASC.Web.HealthChecks.UI/  # Health monitoring
├── migrations/                 # Database migrations
│   ├── mysql/                 # MySQL migrations
│   │   ├── SaaS/             # SaaS deployment
│   │   └── Standalone/       # Standalone deployment
│   └── postgre/               # PostgreSQL migrations
│       ├── SaaS/
│       └── Standalone/
├── sdk/                        # API SDKs (submodules)
│   ├── docspace-api-sdk-python/
│   ├── docspace-api-sdk-java/
│   ├── docspace-api-sdk-kotlin/
│   ├── docspace-api-sdk-swift/
│   ├── docspace-api-sdk-php/
│   ├── docspace-api-sdk-typescript/
│   ├── docspace-api-sdk-csharp/
│   └── docspace-api-postman-collections/
├── thirdparty/                 # Third-party libraries
├── ASC.Web.sln                 # Main solution
├── ASC.Tests.slnx              # Test solution
├── ASC.Migrations.sln          # Migrations solution
└── Directory.Packages.props    # Centralized NuGet versions
```

### Service Responsibilities

#### ASC.Web.Api — Main REST API
Central API gateway for all DocSpace operations: file operations, user management, room management, settings, authentication.
**Port:** 5000

#### ASC.Web.Studio — Studio Backend
Backend for the DocSpace web interface: portal management, white-label customization, plugin management.
**Port:** 5003

#### ASC.Files — Document Management
Core document management: file storage, third-party cloud integrations, document conversion, sharing, permissions, background processing.
**Ports:** 5007 (Server), 5009 (Worker)

#### ASC.People — User Management
User and group management: profiles, settings, import/export, data reassignment.
**Port:** 5004

#### ASC.AI — AI Features
AI-powered functionality: AI assistant integration, background AI processing, generative AI support.
**Ports:** 5157 (Server), 5154 (Worker)

#### ASC.AppHost — Aspire Orchestrator
.NET Aspire host that orchestrates all services and infrastructure: service discovery, Docker container management (MySQL, the PostgreSQL of the built-in forms database, Redis, RabbitMQ, OpenSearch), development tools (MailPit, DBGate, RedisInsight).

### Event Bus

The backend supports multiple message broker implementations:
- **RabbitMQ** — Primary message broker
- **ActiveMQ** — Alternative broker
- **RedisMQ** — Redis-based messaging
- **Kafka** — High-throughput streaming

### API SDKs

Official API SDKs are available as submodules for multiple languages:
- Python, Java, Kotlin, Swift, PHP, TypeScript, C#
- Postman collections for API exploration

## Getting Started

> **Note:** This is a **development/testing environment**, not suitable for production use.
> For production deployment, see [ONLYOFFICE DocSpace Downloads](https://www.onlyoffice.com/download#docspace-enterprise).

### Prerequisites

| Tool | Version | Verification Command |
|------|---------|---------------------|
| [.NET SDK](https://dotnet.microsoft.com/download) | 11.0 | `dotnet --version` |
| [Docker](https://www.docker.com/) | >= 28.5.0 | `docker --version` |

### Quick Start

```bash
# From the DocSpace root
cd server/common/ASC.AppHost
dotnet run --launch-profile development
```

**Access:**
- Aspire Dashboard: http://localhost:15208
- API Documentation (Scalar): http://localhost:8092/scalar/#ascfiles
- DB Gate: http://localhost:56161
- Mailpit: http://localhost:56162

> To run the full application with frontend, see the [client README](https://github.com/ONLYOFFICE/DocSpace-client#readme).

### Git Hooks

`lefthook.yml` defines a pre-push hook: when the commits being pushed change `openspec/` (lefthook
compares `HEAD` with its upstream; on the first push of a branch that has no upstream yet the step
always runs), it runs `npx -y @fission-ai/openspec@2.3.0 validate --all --strict` over the working tree and
stops the push if a change or spec is invalid; `--strict` also stops it on a warning, such as a
requirement text over 500 characters. It needs Node.js (npx fetches the pinned CLI on first use).

The build installs the hook. A build of `ASC.Common` (every service depends on it) runs
`npx -y lefthook@2.3.2 install` when the pre-push hook git uses is missing, is a lefthook hook older
than `lefthook.yml`, or calls a lefthook binary that is no longer in the npx cache, and prints
`Git hooks installed from lefthook.yml`. It is skipped on CI (`CI` set to anything but `false`, or
`TF_BUILD`, `GITHUB_ACTIONS` or `ContinuousIntegrationBuild` set), in `dotnet publish` (the packaging
scripts of buildtools publish; its `install/common/build-services.sh` also runs `dotnet build`, which
installs the hook outside CI unless it passes the switch below), without a `.git` and with `-p:DocSpaceSkipGitHooks=true`; without git
it does nothing. A pre-push hook of your own is kept, with a message: lefthook would rename it to
`pre-push.old`, which git does not run; remove yours and the next build installs. An install that
fails (no Node.js, no network, `core.hooksPath` set) prints its exit code once and does not fail the
build; the build tries again after a day, after `lefthook.yml` changes or after a `dotnet clean`. The same command installs the
hook by hand.

`bash .claude/scripts/test-git-hook-install.sh` checks all of this against lefthook 2.3.2 and
OpenSpec 2.3.0, also on an installed .NET SDK 10. No CI runs it: run it after changing the target or `lefthook.yml`.

The installed hook calls the lefthook binary from the npx cache. If a push prints
`Can't find lefthook in PATH`, the cache was cleared and the hook checked nothing; the next build
installs it again, or run the install command. `LEFTHOOK=0 git push` skips the hook.

### HTTPS & Multi-Portal Dev Setup

In addition to plain HTTP on `http://localhost:8092`, the AppHost exposes the same stack over HTTPS on `https://docspace.dev.localhost` (port `443`). This is what enables cookie-based auth, secure WebSockets, and **multi-portal** development (each tenant lives on its own subdomain like `https://<alias>.dev.localhost`).

Everything is set up automatically when Aspire starts — no `hosts` file edits, no admin actions:

| Concern | How it's handled |
|---------|------------------|
| **DNS** | The `.dev.localhost` suffix resolves to `127.0.0.1` via RFC 6761 (browsers) and via a Node preload script `ASC.AppHost/scripts/docspace-dns-patch.js` injected through `NODE_OPTIONS=--require=...` for SSR (login/doceditor/management/sdk) |
| **Certificate** | A self-signed cert with SAN `localhost`, `*.dev.localhost` is generated on first run by `DevCertificateGenerator` into `ASC.AppHost/certs/`, valid 2 years, auto-regenerated when expiring or when SAN list changes |
| **Trust** | Auto-installed into the Current User Trusted Root store on Windows; into the login keychain on macOS (one password prompt); on Linux the AppHost prints the `update-ca-certificates` / `certutil` commands to run manually |
| **TLS termination** | OpenResty container listens on `443`, proxies to internal HTTP `127.0.0.1:8092` with `X-Forwarded-Proto/Host/For/Ssl` headers preserved |
| **Forwarded headers** | All backend services trust loopback + Docker bridge networks via `core:hosting:forwardedHeadersOptions:knownNetworks` so `Request.Url()` sees the original `https://...` scheme and host |
| **Tenant resolution** | `core:base-domain` is set to `dev.localhost` in standalone mode → host `nct.dev.localhost` → tenant alias `nct`. The default standalone tenant is mapped to `docspace.dev.localhost` via the `CORE__LOCAL_ADDRESSES` env var |
| **Next.js dev origins** | `getAllLocalIps` (in `client/packages/shared/utils/build.js`) injects `localhost` and `*.dev.localhost` into `allowedDevOrigins`, so cross-portal subdomains are accepted by all dev servers |

**Usage:**
- Default portal: `https://docspace.dev.localhost`
- Add a new portal in the management UI with alias `foo`, then access it at `https://foo.dev.localhost`
- HTTP on `http://localhost:8092` keeps working in parallel

**Resetting the cert** (after SAN changes or when the trust marker gets out of sync):
1. Delete `server/common/ASC.AppHost/certs/` (the `.crt`, `.key`, and `.trusted` files)
2. On Windows, also remove any stale `localhost` / `docspace.dev.localhost` certs from `certmgr` → Trusted Root Certification Authorities → Current User
3. Restart Aspire — a fresh cert will be issued and re-trusted

### Launch Profiles

Navigate to `server/common/ASC.AppHost` and choose a profile:

| Profile | Command | Description |
|---------|---------|-------------|
| `development` | `dotnet run --launch-profile development` | Full development setup with all services |
| `frontend-dev` | `dotnet run --launch-profile frontend-dev` | All backend services, skips client build (for separate frontend dev) |
| `preview` | `dotnet run --launch-profile preview` | Minimal Docker-based setup |

> **Note:** Aspire launches multiple services — some run directly, others in Docker containers. Press `Ctrl+C` to stop all services.

> **Memory:** the containers are sized to fit the 8 GB Docker Desktop default. In every launch profile: OpenSearch gets a 512 MiB heap (with a matching smaller indexer bulk portion), the Java Identity containers (with `IDENTITY_JAVA=true`) a 384 MiB heap, MySQL runs without `performance_schema`, each of them under a `--memory` cap, and the Document Server uses the AppHost's MySQL, RabbitMQ and Redis instead of its bundled ones (its schema lands in the `onlyoffice` database) with its editing state on the `docspace-editors-state` volume. Only in Docker mode (`Docker=true`), where the .NET services run in containers too, those containers run Workstation GC under a `--memory` cap. DBGate, RedisInsight, the OpenSearch dashboard and the RabbitMQ management UI (~450 MiB together) can be left out with `DEV_TOOLS=false`. The sizing lives in `common/ASC.AppHost/Configuration/ContainerMemoryExtensions.cs`.

### Meetings and Team Chat

ONLYOFFICE Meet and ONLYOFFICE Chat can run next to the portals. Both are off by default; each has its own key:

```bash
MEET=true CHAT=true dotnet run --launch-profile development
```

"Meetings" and "Chat" then appear in the sidebar of every portal, served under `/meet/` and `/chat/` of the portal's own host. A portal registers itself in both on its first use. The `buildtools` checkout has to be on a branch that has the two services; otherwise the AppHost stops with a message that says so.

The settings are environment variables or appsettings values of the AppHost. A relative path is taken from `common/ASC.AppHost`.

| Key | Default | Description |
|-----|---------|-------------|
| `MEET`, `CHAT` | off | `true` (or `1`, `yes`, `on`) starts the service and installs its plugin; a start without the key removes the plugin again. A folder `Data/Studio/webplugins/meet` or `chat` that the AppHost has not installed is neither replaced nor removed. The `integration-test*` and `notify-test` profiles ignore both keys |
| `MEET_IMAGE`, `CHAT_IMAGE` | the tags in `buildtools/install/docker/.env` | The image to run |
| `MEET_PATH`, `CHAT_PATH` | — | A checkout of `onlyoffice-meet` / `onlyoffice-chat` to build the image from; the image keys go first |
| `MEET_RECORDING` | `true` | Record meetings on the server into their rooms. `false`: into a file on the person's computer |
| `MEET_TRANSCRIPTS` | `true` | Transcribe videos in the meeting container |
| `MEET_RECORDER_IMAGE`, `MEET_TRACKS_IMAGE` | the tags in `buildtools/install/docker/.env` | The images of the recorder and of the service that keeps each participant's sound |
| `PLUGINS_PATH` | `docspace-plugins` next to the DocSpace folder | A checkout of `docspace-plugins` with built `meet/dist/plugin.zip` and `chat/dist/plugin.zip` (and `mail/dist/plugin.zip` for `MAIL_PORTALS`) |
| `PLUGINS_REF` | `develop`, or `feature/plugins-sdk-3.1.0` while `develop` has no such plugin | The branch, tag or commit the plugins are built from on GitHub when there is no built archive |

> **Memory:** the 8 GB Docker Desktop default is meant for the stack without these services. The recorder gets 2 GB of shared memory, and a transcript needs 3 GB of free memory; the first one also downloads 2.5 GB of speech models. Give Docker more memory, or start with `MEET_RECORDING=false MEET_TRANSCRIPTS=false`.

> **Network:** the router listens on every interface of the computer, so with these keys `/meet/`, `/chat/` and the routes of `/gate/v1/` can be reached from the local network, like the portals themselves. The passwords and the transcriber's token are written in the source code. The gate answers 404 to a transcriber that comes through the router. Do not turn the keys on in a network you do not trust.

The data is kept between runs in the Docker volumes `onlyoffice-meet-postgres-data`, `onlyoffice-meet-recordings`, `onlyoffice-meet-tracks`, `onlyoffice-meet-transcripts`, `onlyoffice-meet-models`, `onlyoffice-chat-postgres-data`, `onlyoffice-chat-files` and `onlyoffice-meet-chat-keys`.

### Mail

ONLYOFFICE Mail (mail, a calendar and contacts) can run next to the portals. It is off by default:

```bash
MAIL=true dotnet run --launch-profile development
```

Mail has no published image yet, so the AppHost builds it from a checkout of the `onlyoffice-mail` repository on its branch `develop`: the folder `onlyoffice-mail` next to the DocSpace folder, or the one `MAIL_PATH` names. The first build compiles the server and the web client and takes some minutes. The mail servers are those of the repository's local stand (`rust/deploy/local`): mailcow's Dovecot, Postfix and SOGo images with a minimal configuration, a stand-in for mailcow's API, and Dex as the identity provider. Their files are mounted from the checkout, and their images, commands and settings are read from its `compose.yml`, so a stack follows the checkout it is started with. The AppHost stops with a message when the checkout has no stand or the stand's files are written another way.

Mail opens at http://localhost:8093. Sign in as `alice@example.com`, `bob@example.com` or `carol@example.com` with the password `password`; letters travel only between these mailboxes. Mail does not know a portal's session yet: it is a site of its own, with no page in the portals' sidebar and no route on their hosts, and its people are the stand's, not the portals'.

The settings are environment variables or appsettings values of the AppHost. A relative path is taken from `common/ASC.AppHost`.

| Key | Default | Description |
|-----|---------|-------------|
| `MAIL` | off | `true` (or `1`, `yes`, `on`) starts mail and its stand. The `integration-test*` and `notify-test` profiles ignore the key |
| `MAIL_PATH` | `onlyoffice-mail` next to the DocSpace folder | A checkout of `onlyoffice-mail` with the local stand; the image is built from its `rust/Dockerfile` |
| `MAIL_IMAGE` | — | A ready image to run instead of the build, such as the `onlyoffice-mail:dev` that `docker compose build` makes in `rust/deploy/local`. The stand's files still come from the checkout |
| `MAIL_PORTALS` | off | `true` makes it the portals' own mail, see below. Needs `MAIL=true` |
| `MAIL_PORTAL_DOMAIN` | `mail.localhost` | With `MAIL_PORTALS`: the domain the portals' mail domains are under, `<alias>.mail.localhost` |

The stack has ports of its own, 8093 for mail and 5558 for the identity provider, both published on 127.0.0.1 only, so the repository's own stand (8090 and 5557) can run at the same time. The identity provider is `http://mail-sso.localhost:5558` for the browser and for the mail server alike: a browser takes a name under `localhost` for this computer, and the mail server finds the provider's container by the same name in the stack's network.

**Mail of the portals (`MAIL_PORTALS=true`).** Mail is then not a site of its own: it is under `/mail/` of every portal's host, opened by the portal's session, and "Mail" and "Calendar" appear in the portals' sidebar. A portal gets a mail domain and each of its people a mailbox on their first use; guests of a portal have no mail. The identity provider and the two ports above are not started. Three things have to be there:

- a checkout of `onlyoffice-mail` with its change `portal-mailboxes` built: the AppHost stops with a message while the checkout's server does not know `MAIL_PORTAL_API_URL`. It gives the server that address (the portals' router), `MAIL_PORTAL_DEPLOYMENT_ID` (the id Meet and Chat know this stack by), `MAIL_PORTAL_DOMAIN` and `MAIL_WEB_BASE_PATH=/mail/`, and leaves out the stand's settings of its identity provider, of its own site and of its administrators: in a portal its administrators administer mail. The stand's SOGo gets `SOGO_CALENDARS_CLOSED=true`: as released, SOGo shows everybody's calendars to the people of all portals, and the server gives portals no mail while it does;
- the `buildtools` checkout on a branch that has `install/docker/config/mail/router`, the route the router includes;
- the plugin `mail` of `docspace-plugins`, found and installed as the plugins of [Meetings and Team Chat](#meetings-and-team-chat) are (`PLUGINS_PATH`, `PLUGINS_REF`); a start without `MAIL_PORTALS` removes it again.

Mail asks a portal to tell it who came and who left: when an administrator opens mail, it makes a webhook in the portal that points at the portal's own address under `/mail/`. On this stack that address is this computer, which the portals refuse by default, so with `MAIL_PORTALS` the AppHost gives `ASC.Web.Api` and `ASC.Web.Studio` a `webhooks:blacklist` without `127.0.0.0/8` and `::1/128`, and publishes the router on `[::1]` as well: the services resolve `localhost` to `::1` first and send to the first address only. Every other network of the default list stays refused. Do not start a stack that other people reach with this key.

The mailboxes, the calendars and the stand's certificate are kept between runs in the Docker volumes `onlyoffice-mail-mailboxes`, `onlyoffice-mail-calendars`, `onlyoffice-mail-certificates` and `onlyoffice-mail-sogo-sso`.

### Development with VSCode

**1. Install recommended extensions:**

- [C# Dev Kit](https://marketplace.visualstudio.com/items?itemName=ms-dotnettools.csdevkit) — solution explorer, IntelliSense, refactoring
- [.NET Aspire](https://marketplace.visualstudio.com/items?itemName=ms-dotnettools.dotnet-aspire) — Aspire orchestration support (run/debug from VSCode)

**2. Open the solution:**

```bash
code server/
```

VSCode will detect `ASC.Web.sln` automatically via C# Dev Kit. You can also open a filtered solution for faster loading:

- `ASC.Web.sln` — full solution (all projects)
- `ASC.Web.slnx` — XML solution format
- `ASC.Tests.slnx` — test projects only
- `ASC.Migrations.sln` — migration projects only

**3. Run and debug:**

With the .NET Aspire extension, you can start `ASC.AppHost` directly from VSCode — press `F5` or use the Run and Debug panel (`Ctrl+Shift+D`). The Aspire extension will orchestrate all services and open the Aspire Dashboard automatically.

To debug a specific service, set breakpoints in the code and attach the debugger to the running process via the Aspire Dashboard or the VSCode debugger.

### Clear Aspire Docker Artifacts

Linux/macOS (bash):
```bash
docker ps -a --format '{{.Names}}' | grep -E 'mysql|redis|cache-|rabbitmq|messaging-|opensearch|mailpit|dbgate|redisinsight|onlyoffice-editors|openresty|onlyoffice-meet-|onlyoffice-chat-|onlyoffice-mail-' | grep -v 'onlyoffice-mail-local' | xargs -r docker stop && \
docker ps -a --format '{{.Names}}' | grep -E 'mysql|redis|cache-|rabbitmq|messaging-|opensearch|mailpit|dbgate|redisinsight|onlyoffice-editors|openresty|onlyoffice-meet-|onlyoffice-chat-|onlyoffice-mail-' | grep -v 'onlyoffice-mail-local' | xargs -r docker rm && \
docker volume prune -f && docker network prune -f
```

Windows (PowerShell):
```powershell
$c = docker ps -a --format '{{.Names}}' | Where-Object { $_ -match 'mysql|redis|cache-|rabbitmq|messaging-|opensearch|mailpit|dbgate|redisinsight|onlyoffice-editors|openresty|onlyoffice-meet-|onlyoffice-chat-|onlyoffice-mail-' -and $_ -notmatch 'onlyoffice-mail-local' }; if ($c) { $c | ForEach-Object { docker stop $_ }; $c | ForEach-Object { docker rm $_ } }; docker volume prune -f; docker network prune -f
```

`docker volume prune -f` leaves named volumes. To delete the meetings, the recordings and the chat messages as well, remove the containers first, then the volumes of [Meetings and Team Chat](#meetings-and-team-chat):
```bash
docker volume rm -f onlyoffice-meet-postgres-data onlyoffice-meet-recordings onlyoffice-meet-tracks onlyoffice-meet-transcripts onlyoffice-meet-models onlyoffice-chat-postgres-data onlyoffice-chat-files onlyoffice-meet-chat-keys
```

The same for the mailboxes and the calendars of [Mail](#mail). The names that are left out above, `onlyoffice-mail-local`, are the containers of the `onlyoffice-mail` repository's own stand, which is not the AppHost's:
```bash
docker volume rm -f onlyoffice-mail-mailboxes onlyoffice-mail-calendars onlyoffice-mail-certificates onlyoffice-mail-sogo-sso
```

## Port Allocation

| Service | Port | Description |
|---------|------|-------------|
| OpenResty (reverse proxy) | 8092 | API gateway |
| Aspire Dashboard | 15208 | Backend services monitoring |
| DB Gate | 56161 | Database management UI |
| Mailpit | 56162 | Email testing interface |
| Mail | 8093 | ONLYOFFICE Mail, with `MAIL=true` |
| Mail identity provider | 5558 | Sign-in of the mail stand's people, with `MAIL=true` |
| Web API | 5000 | Main REST API |
| Web Studio | 5003 | Studio backend |
| People | 5004 | User management |
| Notify | 5005 | Notification service |
| Studio Notify | 5006 | Studio notifications |
| Files | 5007 | Document management |
| Files Worker | 5009 | File processing |
| API System | 5010 | System APIs |
| Backup | 5012 | Backup service |
| Clear Events | 5027 | Event cleanup |
| Backup Worker | 5032 | Backup worker |
| Telegram | 5050 | Telegram integration |
| AI | 5157 | AI service |
| AI Worker | 5154 | AI processing |
| Identity | 5028 | OAuth2 server and the applications API (`common/services/ASC.Identity`) |
| Identity Authorization (Java) | 8080 | Auth service, only with `IDENTITY_JAVA=true` |
| Identity Registration (Java) | 9090 | Identity service, only with `IDENTITY_JAVA=true` |
| SSO Auth | 9834 | SSO authentication |
| WebDAV | 1900 | WebDAV protocol |
| MySQL | 3306 | Database server |
| PostgreSQL (forms) | 35432 | Built-in forms database (`ConnectionStrings:formsAdmin`): the read-only portal roles cannot load the server |
| Redis | 6379 | Cache server |
| RabbitMQ | 5672, 15672 | Message broker + Management UI |
| OpenSearch | 9200, 9600 | Search engine |
| Meet | 9543 | Meeting host, HTTPS on `127.0.0.1`, only with `MEET=true` |
| Meet media | 10200/udp | Sound and video of the meetings, on every interface, only with `MEET=true` |

The identity service is the .NET one by default. `IDENTITY_JAVA=true` starts the two Java containers in its place, for
a run to compare with; `IDENTITY_DYNAMODB=true` adds a DynamoDB local for its client table on a SaaS stack. Both are read
from the AppHost's configuration, as an environment variable or an appsettings value.

## Testing

The test solution (`ASC.Tests.slnx`) contains unit and integration tests for backend services.

```bash
# Run all tests
dotnet test ASC.Tests.slnx

# Run tests for a specific project
dotnet test products/ASC.Files/Tests/ASC.Files.Tests.csproj

# Run tests for People
dotnet test products/ASC.People/Tests/ASC.People.Tests.csproj
```

On macOS, run `sudo ifconfig lo0 alias 127.0.0.2` once per boot before the webhook tests of `ASC.Web.Api.Tests`: their receiver is published on `127.0.0.2`, at a free port of the run (see [Troubleshooting](#troubleshooting)).

### Database Migrations

Migrations are managed per database engine and deployment type:

```bash
# Run MySQL standalone migrations
cd common/Tools/ASC.Migration.Runner
dotnet run
```

## Troubleshooting

<details>
<summary><b>Port 8092 is already in use</b></summary>

Kill the process using the port:
```bash
# macOS/Linux
lsof -ti:8092 | xargs kill -9

# Windows
netstat -ano | findstr :8092
taskkill /PID <PID> /F
```
</details>

<details>
<summary><b>Docker containers fail to start</b></summary>

1. Check Docker is running: `docker ps`
2. Clear Docker artifacts (see [Clear Aspire Docker Artifacts](#clear-aspire-docker-artifacts))
3. Restart Docker Desktop
4. Try starting backend again
</details>

<details>
<summary><b>dotnet run fails with SDK version error</b></summary>

Ensure you have the .NET 11.0 SDK installed: the projects target `net11.0`, so an older SDK cannot build them. `global.json` does not pin an SDK version, so the newest installed SDK is used:
```bash
dotnet --list-sdks
```
</details>

<details>
<summary><b>Webhook tests fail on macOS: the webhook receiver does not start</b></summary>

The webhook tests of `ASC.Web.Api.Tests` run their receiver (WireMock.Net, in the test process) on the loopback alias `127.0.0.2` (`WebhookReceiverHost` in `common/ASC.AppHost/Configuration/Constants.cs`), at a free port the run picks (`HostPorts`; the fixed `WebhookReceiverPort` in a run with `Docker=true`), because the webhook blacklist of the `integration-test` profile blocks `127.0.0.1`. Windows and Linux route the whole `127.0.0.0/8` to loopback; macOS only has `127.0.0.1` until the alias is added, so the server cannot bind the port and every webhook test that creates a subscription fails starting it; the rest of the suite is not affected. Add the alias (it does not survive a reboot):
```bash
sudo ifconfig lo0 alias 127.0.0.2
```
</details>

<details>
<summary><b>Backend services won't stop</b></summary>

Force stop all Docker containers:
```bash
docker stop $(docker ps -aq) && docker rm $(docker ps -aq)
```
</details>

For more issues, check our [Issue Tracker](https://github.com/ONLYOFFICE/DocSpace/issues) or [Forum](https://forum.onlyoffice.com/).

## Contributing

### Development Workflow

1. **Fork** the repository
2. **Clone** your fork: `git clone https://github.com/YOUR_USERNAME/DocSpace.git`
3. **Create** a feature branch: `git checkout -b feature/amazing-feature`
4. **Make** your changes
5. **Run** the tests of the area you changed, e.g. `dotnet test --project products/ASC.Files/Tests/ASC.Files.Tests.csproj`
6. **Commit** your changes: `git commit -m 'Add amazing feature'`
7. **Push** to your fork: `git push origin feature/amazing-feature`
8. **Open** a Pull Request

### Code Standards

- Follow C# and .NET best practices
- Run `dotnet build` to ensure no compilation errors
- Write tests for new features
- Keep commits atomic and well-described
- Use centralized package versions from `Directory.Packages.props`

### Commit Message Convention

Follow [Conventional Commits](https://www.conventionalcommits.org/):
- `feat:` New feature
- `fix:` Bug fix
- `docs:` Documentation changes
- `style:` Code style changes
- `refactor:` Code refactoring
- `test:` Test changes
- `chore:` Build/tooling changes

## Licensing

ONLYOFFICE DocSpace is released under AGPLv3 license. See the LICENSE file for more information.

## Need help for developers? 

Check our [official API documentation](https://api.onlyoffice.com/docspace/).