# Package notes

Stable, non-obvious knowledge per package family — only what neither the code nor the changelog tells
you. Read the sections of the packages being assessed.

Per family, at most four parts:
- **Release notes** — where the real notes are, when that is not the GitHub releases of the nuspec repo.
- **Verification** — checks and tests specific to the package, beyond "build and run the suites".
- **Traps** — facts about our setup a search will not reveal: configs outside the repo, deliberate pins,
  code paths the library silently skips for us.
- **Blockers for the next attempt** — what an assessment found that must change before the update can be
  taken. Undated, no test results. Delete the entry once the update is taken.

What does NOT belong here: assessment or update logs ("assessed X → Y", "taken, tests green") — git history
of `Directory.Packages.props` records that; lists of classes that use a package — they go stale, and the
skill re-checks usage through LSP on every run anyway.

---

## Magick.NET (`Magick.NET-Q8-AnyCPU`)

- **Release notes:** each release lists the ImageMagick security fixes (GHSA) and bundled native library
  versions — check for a newly bundled library (license).
- **Verification:** People `--filter-namespace "*_06_Photos*"`; Files `"*Thumbnails*"`, `"*_03_Rooms.Logos*"`, `"*_03_Rooms.Covers*"`.

## SkiaSharp (+ `NativeAssets.Linux`, `NativeAssets.Linux.NoDependencies`)

- **Release notes:** GitHub releases are summaries; the real notes are
  `https://mono.github.io/SkiaSharp/docs/releases/<version>.html` — read skipped patch versions too.
- **Verification:** no tests cover it. Smoke app with the code of `SkiaSharpWhiteLabelLogoConverter`: render
  an SVG with `<text>` through `Svg.Skia`, re-encode a JPEG, feed garbage bytes (`FromEncodedData` → null).
- **Traps:** `Svg.Skia` pulls `HarfBuzzSharp` on its own version line. Web.Api references both Linux native
  packages; both ship `libSkiaSharp.so` to the same path, and NoDependencies has no fontconfig.

## Refit (`Refit`, `Refit.HttpClientFactory`)

- **Release notes:** release lines are one-liners; read the PRs (`https://api.github.com/repos/reactiveui/refit/pulls/N`) for features.
- **Verification:** `dotnet build common/ASC.Core.Common/ASC.Core.Common.csproj --no-dependencies --no-incremental -p:RefitRequireGeneratedRequests=true`
  fails if a method falls back to reflection. Tests: `common/Tests/ASC.Core.Common.Tests`, Web.Api `"*DocsCloud*"`.

## Swashbuckle.AspNetCore / Microsoft.OpenApi

- **Verification:** generation output changes silently. Build
  `common/Tools/ASC.Api.Documentation/ASC.Api.Documentation.slnx` once with the old pins and once with the
  new, copy `json/*.json` and `common/ASC.AI.Chat/app/generated/openapi-schemas.json` aside after each, diff
  old vs new (never new vs the committed JSON — it lags the code), then `git checkout --` them.
- **Traps:** our document filters key on schema shape (`SwaggerSuccessApiResponseFilter`) — a new shape can
  silently re-wrap responses. `Microsoft.OpenApi` is pinned above Swashbuckle's need for the
  `dotnet-getdocument` tool; read the comment above the pin before moving it.

## Scalar.AspNetCore (+ `.Swashbuckle`)

- **Release notes:** monorepo with shared releases — `--changelog integrations/dotnet/aspnetcore/CHANGELOG.md`.
- **Verification:** served by Web.Studio behind the proxy at `http://localhost:8092/scalar/` (not 5003);
  grep the served HTML for the config keys of new options.
- **Traps:** `x-thirdparty-variant` is unreadable through `ShowExtensions` (raw tree of the twin operation).

## OpenTelemetry (core + contrib instrumentations, `Exporter.InfluxDB`)

- **Release notes:** core — `open-telemetry/opentelemetry-dotnet`, `--tag-prefix core-` (`coreunstable-` for
  Prometheus etc.). Contrib — `--repo open-telemetry/opentelemetry-dotnet-contrib --tag-prefix Instrumentation.<Name>-`;
  bodies often say only "updated core", the details are in `src/<Component>/CHANGELOG.md`.
- **Verification:** `OTEL_FILE_LOGGING=true` test run + `otel_summary.py`.
- **Traps:** EF instrumentation does not recognise our provider `Microting.EntityFrameworkCore.MySql`
  (`db.system=other_sql`, no SQL sanitisation) — MySQL sanitisation fixes do not reach us.

## ZiggyCreatures.FusionCache

- **Verification:** `otel_summary.py` shows the `ZiggyCreatures.Caching.Fusion` scope version; hit/miss metrics per cache name.
- **Traps:** most fixes are tied to options (eager refresh, distributed locker, `Clear`, `SizeLimit`) — check
  whether `ServiceCollectionExtension.AddHybridCache/AddMemoryCache` sets them before claiming a benefit.

## NLog (`NLog`, `NLog.Web.AspNetCore`, `NLog.DiagnosticSource`; extensions `NLog.Targets.*`, `AWS.Logger.NLog`)

- **Release notes:** for a major the project page is the authority (NLog 6:
  `https://nlog-project.org/2025/04/29/nlog-6-0-major-changes.html`).
- **Verification:** smoke app loading a copy of `nlog.config` with the new versions and every extension
  package; after tests check `../Logs/test/` (`../Logs/test/<worktree>/` from a git worktree) — fresh timestamps, `*.sql.log` format, archive names and compression.
- **Traps:** the effective config is `../buildtools/config/nlog.config`, loaded with `throwConfigExceptions="true"`:
  one unknown attribute stops logging in every service.
- **Blockers for the next attempt (NLog 6):** the config does not load (`enableArchiveFileCompression`
  removed); `${replace:regex=true}` and `regex-matches` need the new `NLog.RegEx` package and
  `${regex-replace}` — which makes the config unloadable on NLog 5, so config and update ship together;
  archives change from `name.MM-dd.N.zip` to `name_MM-dd_NN.log`, uncompressed (decide: `archiveSuffixFormat`,
  legacy `NLog.Targets.ConcurrentFile`, or external compression); nullable warnings in ASC.AI `Program.cs`
  (`GetLogger(typeof(Startup).Namespace ?? AppName)`); extension targets are built for NLog 4.6.8/5.x.

## Autofac (`Autofac.Extensions.DependencyInjection`, `Autofac.Configuration`; core `Autofac` is not pinned)

- **Release notes:** three repositories — `autofac/Autofac`, `autofac/Autofac.Extensions.DependencyInjection`, `autofac/Autofac.Configuration`.
- **Traps:** registrations come from `../buildtools/config/autofac*.json` through Autofac.Configuration. The
  unpinned core resolves to the nuspec minimum of the integration packages, not to the newest patch.

## StackExchange.Redis (+ `StackExchange.Redis.Extensions.*`)

- **Release notes:** docs at `https://seredis.dev`. Extensions keep migration guides in the repo,
  `doc/migration-vNN-to-vMM.md` — read every guide between the old and the new major.
- **Verification:** no isolated Redis tests; a smoke against a throw-away container
  (`docker run -d --rm -p 127.0.0.1:56379:6379 redis:7.0`) can cover the dependent pins (FusionCache backplane,
  DistributedLock.Redis, RedisRateLimiting, Caching.StackExchangeRedis, HealthChecks.Redis, OTel instrumentation).
- **Traps:** `../buildtools/config/redis.json` sets `SyncTimeout` explicitly, so default-timeout changes do not reach us.
- **Blockers for the next attempt (SE.Redis 3):** `Execute("FLUSHALL")` in the AppHost "Clear Cache" dev command
  (`ConnectionStringManager`) needs `AllowAdmin`; RESP3 by default, and a separate pub/sub connection in
  the later 3.x line — check the production Redis version and connection limits; new analyzers
  SER305–SER308 may add warnings. The dependent pins (FusionCache backplane, DistributedLock.Redis,
  RedisRateLimiting, Caching.StackExchangeRedis, HealthChecks.Redis, OTel instrumentation, Redis.Extensions)
  are built against SE.Redis 2.x: `licenses.py --plan` lists the ones still on 2.x under OTHER PINS BUILT
  AGAINST AN OLDER MAJOR; check each for a release built against 3.x, and smoke the rest before taking 3.
  Read release notes only of listed versions — `outdated.py` skips unlisted ones, a changelog does not.

## AWS SDK (`AWSSDK.*`)

- **Release notes:** no GitHub releases per service. Yearly changelog
  `https://raw.githubusercontent.com/aws/aws-sdk-net/main/changelogs/SDK.CHANGELOG.<year>.md`, entries
  `* Core 4.0.102.10` / `* S3 (4.0.104.1)`; a service revision without an entry is only a rebuild against the new Core.
- **Verification:** S3 is not exercised by the integration tests (local storage) — only start-up and unit tests cover it.

## Test infrastructure (`xunit.v3*`, `xunit.runner.visualstudio`, `Microsoft.NET.Test.Sdk`, `Aspire.Hosting.Testing`, `Moq`)

- **Release notes:** xunit — `https://xunit.net/releases/v3/<version>` (the GitHub release only links there);
  Aspire — `https://aspire.dev/whats-new/aspire-<major>-<minor>/`, breaking-changes section.
- **Verification:** `ASC.Tests.slnx` build (compare its pre-existing warnings by id) and one integration assembly.
- **Traps:** keep `Aspire.Hosting.Testing` on the same version as the AppHost SDK and `Aspire.Hosting.*`.
  Moq is used only by legacy projects outside `ASC.Tests.slnx`.

## FluentAssertions

- **Traps:** FluentAssertions 8 moved from Apache-2.0 to a commercial Xceed license (the nuspec says only
  `type=file`), so staying on the 7.x line is deliberate — 8.x is a license blocker, not a code question.
  `outdated.py` still proposes the newest 8.x as the target; take only 7.x minors/patches (Apache-2.0).
  Every test suite of `ASC.Tests.slnx` uses it (seven projects, all but the `ASC.Tests.Common` harness;
  `grep -l FluentAssertions` over `*.csproj` rechecks), so a replacement (AwesomeAssertions, Shouldly,
  plain xUnit asserts) is a migration of the whole test code base, decided separately.

## Google.Cloud.Storage.V1 (+ `Google.Apis.*`, `Google.Api.Gax*`)

- **Release notes:** `https://raw.githubusercontent.com/googleapis/google-cloud-dotnet/main/apis/Google.Cloud.Storage.V1/docs/history.md`
  (`## Version X, released ...`); entries are one line — open the PR they cite for the actual change.
- **Verification:** no tests use GCS (integration tests run on local storage); a real bucket is needed to
  prove uploads and signed URLs. The build proves the API surface (removed members fail compilation).
- **Traps:** `GoogleCloudStorage` uses the library upload only in `UploadObjectAsync`; chunked uploads call
  `CreateObjectUploader(...).InitiateSessionAsync()` for the session URI and then PUT the chunks with our own
  HTTP requests, so library-side upload changes (validation, hashing) do not reach them. We set no
  `UploadValidationMode` and catch neither `UploadValidationException` nor `GoogleApiException`.

## Roslyn (`Microsoft.CodeAnalysis.Common`, `Microsoft.CodeAnalysis.CSharp`)

- **Traps:** they are referenced only by `ASC.Analyzers`, with `VersionOverride` in its csproj and no central pin: with transitive pinning a central pin also forced the Roslyn that `Microsoft.EntityFrameworkCore.Design` brings, whose Workspaces packages pin Common/CSharp exactly, and a different value dropped `Microsoft.CodeAnalysis.Common` from those projects. The services load `ASC.Analyzers` as an analyzer, so it runs
  inside the compiler of whatever SDK builds the code, not on the Roslyn it references. Its `VersionOverride` must not exceed the
  Roslyn of the oldest SDK feature band we support (11.0.1xx: 11.0.100 ships Roslyn 5.12.0; distro packages install that
  band), otherwise that compiler skips the analyzer with CS9057 — a new warning, and the analyzer silently stops
  checking. A local build on a newer SDK stays green and hides it. Recheck: the file version of
  `<dotnet root>/sdk/<version>/Roslyn/bincore/Microsoft.CodeAnalysis.dll` of the oldest SDK used by CI/packaging.
  Without a central pin, the test projects that reference WireMock.Net get Roslyn 4.8.0 through WireMock.Net.ProtoBuf ->
  ProtoBufJsonConverter; that is deliberate (the comment in `Directory.Packages.props`). Recheck after a WireMock.Net
  update: `Microsoft.CodeAnalysis.Common` in `web/ASC.Web.Api.Tests/obj/project.assets.json`, and the restore audit.

## Microsoft.Build

- **Traps:** 18.10 and later ship only `net11.0` and `net472` groups, so the pin follows the TFM: on net10.0 NuGet fell back to the net472 assets with NU1701. Recheck: the `targetFramework` groups of the target version's nuspec against the TFM in `Directory.Packages.props`.

## FirebaseAdmin

- **Blockers for the next attempt:** from 3.6 `Message.Token` is `[Obsolete]` in favour of `Fid` — a Firebase
  Installation ID, a different identifier from the FCM registration tokens our mobile apps register and
  `FirebaseHelper` sends to. Bumping to 3.6+ raises CS0618 there; either suppress it deliberately or move the
  apps and the stored device ids to FID first. 3.5.x has everything else without the obsoletion.
