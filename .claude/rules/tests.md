---
paths:
  - "products/*/Tests/**/*.cs"
  - "products/*/*.Tests/**/*.cs"
  - "common/Tests/**/*.cs"
  - "web/ASC.Web.Api.Tests/**/*.cs"
  - "web/ASC.Web.Api.Billing.Tests/**/*.cs"
---

# Integration Tests

Applies to `products/*/Tests/`, `products/ASC.AI/ASC.AI.Tests/`, `web/ASC.Web.Api.Tests/`, `web/ASC.Web.Api.Billing.Tests/` and `common/Tests/`. Style rules
(`csharp-style.md`) apply here too — including the mandatory `dotnet format style` check
after editing any `.cs` file.

## Checklist

- Written and seen red before the fix (`prove-red.sh --before`), its last line in the commit; the fix is taken away again only in the listed cases; a feature is proven once, when it is ready (`--since`); if impossible here, "not proven red" and why (Able to fail)
- A test that pins a value a caller depends on is red under `--each --mutate` one step on each side, or the texts state a range (Able to fail)
- Each run is one the schedule asks for: the new test before the fix, its folder after it, the touched suites once before the hand-over, no proof per commit (When to run what)
- It asserts the effect (letters, rows, stored state), not that nothing threw or an empty snapshot (Able to fail)
- Only what lies outside the process is stubbed, at the HTTP boundary, as the real contract says (Able to fail)
- A right is checked with the lowest role holding it; routes, counts and messages compared exactly (Able to fail)
- A decision the stand cannot reach has a unit test of its own; one of the AppHost configuration, which no unit-test project reaches, is kept a function of its inputs and named "not proven" in the commit (`failure-paths.md` §11)
- A test that the code uses only one client, host or name makes every other name fail, not only the default one (Able to fail)
- Async writes are polled on a deadline, returning the last state, no timeout token on the call (Has to be polled)
- A failure is asserted on the `ApiException`'s `ErrorCode` and `ErrorContent!`, never `?.` (Asserting failures)
- Calls go through the SDK; raw HTTP only for the listed carve-outs (Endpoints the SDK does not expose)
- SDK signatures are read from `sdk/docspace-api-sdk-csharp`, never guessed or taken from the NuGet cache (The SDK is the source of truth)
- What is not specific to one product stays in `ASC.Tests.Common`: a suite extends the base instead of copying it; an AI-suite class cleans up in a `DisposeAsync` override that calls base in a `finally` (The shared harness)
- Each test works on the portal of its own `BaseTest.InitializeAsync` and shares no state with other tests; a class shares one portal only through `SharedPortal`, and only when no test of it depends on what another left (One portal per test)
- A role is switched by authenticating the shared client as an invited user (`InviteContact`, `Authenticate`); a guest comes from `BaseTest.InviteGuest`, never `InviteContact` (Roles)
- An invitation's access is one `FileSecurity.AvailableRoomAccesses` allows for that room and subject type, and `RoomManager` goes to a `RoomAdmin` only (Access-level matrices)
- All suites of one feature are in its own folder (One feature, one folder)
- An integration class covers one endpoint and stays under ~24 cases, `InlineData` rows and `MemberData` sizes counted (Class size)
- A test of an open bug carries `[Trait("Bug", "N")]`, asserts the intended behaviour and is red, never skipped (Known bugs)
- A payment test past the tariff check is in `ASC.Web.Api.Billing.Tests`, scripts only its own portal and asserts what the stack did (Payment services)

## The shared harness lives in `common/Tests/ASC.Tests.Common`

Everything that is not specific to one product is there, and every suite references it:

| Type | Role |
|---|---|
| `AspireHostFixture<TClients>` | starts the Aspire host once per assembly, registers portals, disables start docs, warms up |
| `PortalClientsBase` / `PortalContext` | the per-portal HTTP clients, `Origin` binding, disposal |
| `Initializer` | owner credentials, client-side password hashing, `HttpClient.Authenticate(user)`, `FakerMember` |
| `RawApiClient` / `RawApiResponse<T>` | raw JSON access for endpoints the SDK does not expose |
| `PortalSocket` | a real Socket.IO client on the socket hub of the running Web.Studio, for tests of what an API call pushes to clients (`products/ASC.Files/Tests/Tests/05_Features/Socket/`); wait for the hub first (`WaitForSocketHubAsync`), a suite may start before Web.Studio is up |
| `FindSocketHubRefusalsAsync` | the notifications the socket hub of Web.Studio had no method for in this run, read from its log; `SocketContractTests` of each suite asks at the end, in a collection with `DisableParallelization`, because a failure in the fixture's disposal is reported once per test |
| `User`, `Timing`, `RegisterPortalModel` … | the small shared data types |

A suite adds only its own two files: an `AspireAppFixture` (naming the Aspire resources it needs in
`Resources`, building its bundle in `CreateClients`, touching its hot path in `WarmUpAsync`) and a
`PortalClients` deriving from `PortalClientsBase`, which calls `CreateClient(ResourceNames.X)` per
service and wires the typed SDK clients onto it. ApiSystem and Web.Api are always started — portal
registration and authentication — so `WebApiHttpClient` and `WebApi` come from the base.
Services only some classes need go in `LazyResources` instead: they start with the stack but the run
does not wait for them, and a class that uses them overrides `NeedsLazyResources` (in the Files, the Web.Api and
the AI `BaseTest`), which awaits `WaitForLazyResourcesAsync().WaitAsync(TestContext.Current.CancellationToken)`
before the portal is registered. A lazy Nextcloud still gets its `NEXTCLOUD_*` settings published at start-up.
A service every test may need but the set-up and the warm-up do not goes into `LateResources`: the run
waits for it while those go on (the Files suite: the identity services).

The document server has no health check of its own and restarts its converter ~70 s after the container
starts, so a class that converts through it (an export to .docx/.pdf) overrides `NeedsDocumentServer` in the
AI `BaseTest`; its setup awaits `WaitForDocumentServerAsync()`, which waits for that restart once per run.
Set it on the classes that convert; a shared base gets it only when every class under it converts (the
TextToDocx base), so the others do not wait.

In the AI suite a test class cleans up in an override of `BaseTest.DisposeAsync` (calling base in a
`finally`), never in `Dispose`: xUnit v3 calls only `DisposeAsync` on an `IAsyncLifetime` class. The other
suites' `BaseTest.DisposeAsync` is not virtual yet; a class there that owns something to release needs that
made virtual first.

Do not copy any of this back into a suite. If a suite needs something the base does not do, extend
the base.

## The SDK is the source of truth for signatures

Tests call the API through the generated `DocSpace.API.SDK` (pinned in
`Directory.Packages.props`, currently 4.1.0). **Read its source from the repo, never guess a
signature and never dig through the NuGet cache.** Paths are relative to the repo root
(`server/`):

| What | Path |
|---|---|
| .NET SDK — endpoints | `sdk/docspace-api-sdk-csharp/src/DocSpace.API.SDK/Api/<Area>/<Name>Api.cs` |
| .NET SDK — models | `sdk/docspace-api-sdk-csharp/src/DocSpace.API.SDK/Model/<Name>.cs` |
| .NET SDK — model docs | `sdk/docspace-api-sdk-csharp/docs/<Name>.md` (quick property list) |
| TypeScript SDK | `sdk/docspace-api-sdk-typescript/api/` |
| TypeScript test suite | `../tests/api-tests/src/tests/` (sibling of `server/`) |

Both SDKs are generated from the same OpenAPI document, so the TypeScript suite and these
tests expose the same surface and TS tests translate almost one-to-one. When a translation
is unclear, compare the two generated clients side by side.

Two consequences worth remembering:

- Most calls return `ApiResponse<T>` with `.Response`; some (`ResendEmailInvitationsAsync`,
  `TerminateRoomIndexExportAsync`) return plain `Task` — there is no status code to assert,
  so a positive test just awaits the call.
- Parameters named after C# keywords are escaped: `@private`, `@public`, `@internal`.

## One portal per test

`BaseTest.InitializeAsync` registers a brand-new portal and binds a fresh `PortalClients`
bundle to it, which is what makes test classes safe to run in parallel. Never share state
between tests; never assume a portal is empty of other tests' data — it is already yours
alone.

The Aspire host starts once per assembly (`TestAssemblyFixture` → `AspireAppFixture`).
Portals are **not** deleted afterwards.

### A class that shares its portal (Files suite)

A class may register one portal for all its tests: it takes `SharedPortal` as a class fixture
(`IClassFixture<SharedPortal>`) and returns it from `BaseTest.Shared`. The tests of a class run one
after another, so the shared clients are never used by two tests at once, and `InitializeAsync`
puts the clients back as the portal handed them out before each test. Measured on 11 classes of
`01_Files/CopySave` and `01_Files/Create` on 2026-12-18: the summed time of their tests went from 51 s to 35 s.

- Each test still creates the entries it acts on (its room, its file). What the class prepares once
  is what the tests only read or act as: a member per role through `BaseTest.SharedMember`, an entry
  through `SharedPortal.OnceAsync`, and only when every test leaves it as it found it.
- No test takes its data from another test, and none relies on the order: every test of the class
  passes when run alone. Check a class you convert in other orders: run it with
  `DOCSPACE_TEST_CASE_ORDER=reverse` and with `shuffle:<seed>` for a few seeds
  (`TestOrderFromEnvironment`, on in the Files suite).
- A member from `SharedMember` is new only for the first test that asks for it: what happens on a
  member's first request (the My documents folder made on first access) is exercised once per class,
  not once per test. A test of that first request invites its own member.
- A class keeps the portal per test when a test of it changes a setting, a quota, the tariff or a
  member of the portal; counts what the portal holds or expects a section to be empty; expects a
  title to be free in a folder another test of the class writes to (`FileCreateVariantsTests`:
  four tests create `Autotest Document` in the owner's My documents); changes a member it would
  get from `SharedMember`; or relies on the first state of the portal, before its first template, custom
  field or first access of a kind (`MetadataFirstUseTests`: a portal without templates skips the
  metadata queries, and another test of the class would have created one). Such a test can pass in every
  order on a shared portal and still no longer reach the path it guards.

## Roles: invite, then authenticate

There is no per-role client. Switch identity by re-authenticating the shared client:

```csharp
var user = await InviteContact(EmployeeType.User);
await _filesClient.Authenticate(user);       // act as the user
await _filesClient.Authenticate(Owner);      // back to the owner
await _filesClient.Authenticate(null);       // anonymous
```

`_filesClient`, `_peopleClient` and `_webApiClient` carry independent auth headers — a test
can be the owner on one and a member on another.

**Guests cannot be created with `InviteContact`.** Use `BaseTest.InviteGuest`, which goes
through `POST /api/2.0/people/active` and returns an activated guest with a known password,
so tests can also sign in as it. When a theory is parameterised by `EmployeeType`, route it
through a dispatcher rather than branching at every call site (see
`RoomsPermissionsTestBase.InviteMember`).

## Asserting failures

The SDK throws `ApiException` on any non-2xx. No helper is needed:

```csharp
var exception = await Assert.ThrowsAsync<ApiException>(
    async () => await _roomsApi.DeleteRoomAsync(room.Id, new DeleteRoomRequest(false), TestContext.Current.CancellationToken));

exception.ErrorCode.Should().Be(403);
exception.ErrorContent!.ToString().Should().Contain("Access denied");
```

`ErrorCode` is the HTTP status. Always pass `TestContext.Current.CancellationToken`. Read `ErrorContent` with
`!`, never `?.`: with `?.` an empty body skips the whole assertion, and a check of the message can never fail.

## A test has to be able to fail

A guard test that stays green without the change it guards protects nothing, and reading the test
does not tell: reviews kept finding tests that passed with the fix reverted. So see it fail, and do it
at the cheapest moment: before the fix is written.

**Test first, for a fix.** (A feature: "A feature is proven once" below.) Write the test, say how it will fail, and run it once on the code without the fix:

```bash
.claude/scripts/prove-red.sh --before --test common/Tests/ASC.Core.Common.Tests/ASC.Core.Common.Tests.csproj -- --filter-class "*NotifyRepeatOptInTests"
```

- Read the list it prints: each new test that shows the defect is in it, and fails on its assertion for
  the reason the fix addresses. A wrong access level in the Arrange, a missing method or a 500 from
  the set-up is red too, and proves nothing.
- A test that does not compile yet needs the bare signature or DTO property first, so that it fails on
  the assertion.
- A test that is green already does not show the defect: correct the test, or the defect is not there.
  A test of behaviour that must stay is expected green; the commit does not count it as proof.
- Paste the last line ("RED before the fix: ...") into the commit message. It names the project and the
  failed tests: a new test that is not in it is not proven, and the commit says why. The green comes
  from the run after the fix ("When to run what"). Outside the cases below, no run takes the fix away
  again.

**Taking the fix away again** is for when the red before the fix is missing or not enough:

- the code was written before its test, or the test came later (a gap a review found);
- the test's Arrange, stub or assertion changed after its red run, beyond a rename or formatting;
- the fix closes a blocker, or decides what a caller may see or do (`visibility-filters.md`,
  `access-checks.md`): a red before the fix shows that the test sees the defect, not that the final
  code is what it depends on, and a mistake here costs the most;
- a reviewer doubts a particular test.

Then `.claude/scripts/prove-red.sh` takes the product part of the change away, runs the test and expects
red, puts the change back and expects green: two builds and two runs. Run it once per batch (one bug,
all findings of one review, or one whole feature; never a commit or a task group), with one filter for
all its tests, and check its list of failed tests for each of them. Paste its last line into
the commit message.

```bash
.claude/scripts/prove-red.sh --test common/Tests/ASC.Core.Common.Tests/ASC.Core.Common.Tests.csproj -- --filter-class "*NotifyRepeatOptInTests"
.claude/scripts/prove-red.sh --commit c1bf173086 --test common/Tests/ASC.Core.Common.Tests/ASC.Core.Common.Tests.csproj -- --filter-class "*NotifyRepeatOptInTests"
```

The first form takes away the uncommitted product changes and leaves the test files and a local edit
of the environment (`global.json`, `--exclude PATH`) in place; the second takes away the product part
of a commit. When the
test calls what the change adds, the whole change cannot be taken away (exit 3): pass `--patch` with
only the behavioural hunk. When the run is impossible here (environment, cost), the commit says "not
proven red" and why.

**A feature is proven once.** Its tests are written along with it, over many commits, and need no red
run of their own: while it is being written, run the test you are working on. When the feature is ready
and committed, take all of it away in one run per test project, over all its new tests:

```bash
.claude/scripts/prove-red.sh --since origin/develop --test products/ASC.Files/Tests/ASC.Files.Tests.csproj -- --filter-namespace "*_03_Rooms.Covers*"
```

- `--since` names the branch the feature was cut from. A new test missing from the list of failed tests
  passes without the feature: correct it, or say in the commit that it guards behaviour that must stay.
- A test that fails only because the endpoint or the class is not there shows nothing about its
  assertion. For what the feature decides (who may do it, a limit, an end date), and when nothing builds
  without the feature (exit 3), add one `--each` series with a mutation per decision.
- A defect of the feature found before it is ready is part of it and gets no proof of its own; one found
  after that is a fix, test first.

A test that pins a value a caller depends on — a threshold, a limit, an end date, a count that decides
what someone gets, loses or pays — is proven red by a mutation of that value by one step on each side,
not by taking the change away. A test that stays green under one of them pins a range, and the texts
say the range (`claims.md` §6). Other values (a log interval, the size of a buffer) get no mutation:
their texts name the constant. Mutate a decision where a unit test reaches it (`failure-paths.md`
§11), not through an Aspire suite. `--each` runs every mutation on its own with one green run for the
whole series, so pass all mutations of a batch in one call per test project. The example mutates a
threshold of 5 in a service one step down and one step up (`Foo.cs` and `FooTests` stand for the real
names):

```bash
.claude/scripts/prove-red.sh --each \
  --mutate 'products/ASC.Files/Core/Services/Foo.cs:MinimumThroughput = 5=>MinimumThroughput = 4' \
  --mutate 'products/ASC.Files/Core/Services/Foo.cs:MinimumThroughput = 5=>MinimumThroughput = 6' \
  --test common/Tests/ASC.Core.Common.Tests/ASC.Core.Common.Tests.csproj -- --filter-class "*FooTests"
```

A text that holds `=>` itself (a lambda, an expression body) takes the form that reads OLD and NEW
whole: `--mutate products/ASC.Files/Core/Services/Foo.cs --old 'Threshold => 5' --new 'Threshold => 4'`,
and a second one with `--new 'Threshold => 6'` in the same `--each` call.

A test that asserts that the code uses only one client, host or name ("the check asks with the
client without cookies") makes every other name fail, a deny-all default, not only the default one.
Seen in review: such a test made only the default client fail, so a switch to any other named
client kept it green; the next round found the gallery's own client still passing.

What leaves a test unable to fail:

- **Asserting that nothing threw.** Assert the effect instead: letters (Mailpit, `RecordingEventBus`),
  audit and `short_links` rows, the stored state. Six calls that do not throw stay green whether the
  repeat is suppressed or not.
- **An environment the test only imagines.** The rate limiter is off in the stacks
  (`rateLimiterOptions.enable: "false"` in `buildtools/config/appsettings.json`, and `BaseStartup`
  adds it only when true), so no test relies on a 429. `integration-test` runs no payment services
  (see "Payment services"). A test comment that says what the environment does is checked like code.
- **An empty "nothing changed".** A refusal checked by comparing snapshots needs an Arrange that
  creates what the refused call could change, and an assertion that the snapshot is not empty.
- **Going around the path under test.** Enter where the product enters: the engine with a stub
  channel, not the request's failure callback; the service with its real `Init`, not values typed
  into the check; the handler that writes a state, not an SQL insert of it. Write to the database in
  Arrange only for a state the API cannot produce, and then the code that produces it gets a test of its
  own. Such a write, and a read of what the API does not expose, goes through
  `Fixture.CreateDbContextAsync<TContext>()` with LINQ, `ExecuteUpdateAsync` or `Add` + `SaveChangesAsync`:
  the context is the services' own model on the provider the stack runs on, so the test runs on MySQL
  and on PostgreSQL alike. No raw SQL: a dialect (`UTC_TIMESTAMP()`, backticks, `LAST_INSERT_ID()`) ties
  the test to one database; compute a date in the test (`DateTime.UtcNow.AddDays(-4)`) instead.
- **Substituting our own code.** Stub only what lies outside the process, at the HTTP boundary
  (WireMock.Net), so that our client, its auth handler, the parsing and the error mapping run. A mock
  of our own interface (`ITariffService`, `IBillingClient`) belongs only in a unit test of the class
  that calls it. A suite that replaces a service of ours keeps one test on the real one, with its
  real DI registration.
- **A stub that answers what is convenient.** The stub's behaviour comes from the real service's
  contract: its documentation, the comments of our client, the remarks of our endpoints, the
  TypeScript suite that runs against the real service. A stub that disagrees with them is a finding.
  It honours the parameters our code sends (paging, filters), or the test does not rely on them. It
  can answer a 4xx, a 5xx, a timeout (`WithDelay`), a dropped connection (`WithFault`) and an
  unreadable 200.
- **A check looser than the right.** Check a right with the lowest role that can hold it: a "member
  who is the payer" is a User, not an admin. Compare routes, counts and messages exactly, never with
  `StartWith`.

The test also has to fail only for a reason:

- Filter assertions over shared state (the log entries of a pass, global tables) by the test's own
  tenant.
- A pass over every portal of the database gets no fixed time budget. Wait for the effect in the
  test's own portal on a deadline (see "Anything written asynchronously has to be polled"), or
  restrict the pass to that portal through a test entry point.
- Never give something a short fixed budget to arrive ("the request reached the stub within one
  second"): poll on a deadline.

### A decision the stand cannot reach

It gets a unit test of its own: `failure-paths.md` §11, which loads with the product code where the
decision is written.

## Endpoints the SDK does not expose

Controller actions marked `[ApiExplorerSettings(IgnoreApi = true)]` are absent from the
OpenAPI document and therefore from the SDK. Call them over raw HTTP through the matching
`HttpClient` (`_peopleClient`, `_filesClient`, …). Same for deliberately malformed bodies,
which a typed DTO cannot express — see `RoomsPermissionsTestBase.SendRawTagsDelete`.

**Raw HTTP is the exception, never the convenient alternative.** Anything the SDK can express
goes through the SDK, including every negative case: a raw request bypasses the generated
client that real callers use, so it keeps passing after the OpenAPI contract breaks — which is
one of the things these tests exist to catch. Once a raw helper exists in a suite it is tempting
to route everything through it; don't. The carve-outs are narrow:

- a body the DTO cannot carry — malformed JSON, a missing body, a wrong-typed value
  (`"rooms":["1"]`, a null array element, a float where an int is required);
- a value a required non-nullable constructor parameter rejects client-side, so no request is
  ever sent;
- a route or query the typed signature cannot produce — a non-integer id where the parameter is
  `int`, `?includeMembers=abc` where it is `bool?`;
- transport-level cases: an unsupported verb, a wrong `Content-Type`.

Note what is *not* on that list: string length, blank or unknown string values, and null on a
nullable property. The DTO accepts all of those and the server does the rejecting, so they are
ordinary typed calls.

One more carve-out, on the response side: a generated model can be too narrow to carry what the
endpoint returns. When the assertion needs a field the model drops, read the raw JSON — and say
so in a comment, because that is an SDK defect worth reporting, not a preference.

A list typed with the base `FileEntryBaseDto` is not such a case. `FolderContentDto.Files` and
`.Folders`, the preflight answers and the other entry lists arrive as their concrete models,
picked by the `entryKind` discriminator, so take the fields from those:
`content.Folders.OfType<FolderDto>()` carries `Id`, `RoomType`, `Logo`, `Pinned`;
`OfType<ThirdPartyFolderDto>()` the third-party rooms with their string ids.
`FolderListing` (`products/ASC.Files/Tests/Tests/06_Operations/`) reads a listing that way.

Decide these by evidence, not by feel: read the `[DataMember(..., EmitDefaultValue = ...)]`
attributes on the generated model and the constructor, which together determine what an
all-default instance actually puts on the wire. `EmitDefaultValue = true` means a default
instance serialises to `{"icon":null}`, not `{}` — so those two requests are genuinely different
and only the raw one can send the second.

## Anything written asynchronously has to be polled

"New item" badges, background file operations, template creation and index updates are all
written after the request that triggered them returns. A bare read right after the change races
with the write and fails intermittently — or, worse, passes until the machine is busy.

Poll on a **deadline**, and let the loop end by returning the last observed state:

```csharp
var deadline = DateTime.UtcNow.AddSeconds(10);

while (true)
{
    var titles = TitlesOf((await _roomsApi.GetNewRoomItemsAsync(roomId, TestContext.Current.CancellationToken)).Response);

    if (until(titles) || DateTime.UtcNow >= deadline)
    {
        return titles;
    }

    await Task.Delay(500, TestContext.Current.CancellationToken);
}
```

Do **not** pass a timeout `CancellationToken` to the API call inside the loop. When it fires, the
test dies with `TaskCanceledException : A task was canceled` instead of an assertion that shows
what was actually there — which turns a two-minute diagnosis into a twenty-minute one.

## Access-level matrices must match the product

`FileSecurity.AvailableRoomAccesses`
(`products/ASC.Files/Core/Core/Security/FileSecurity.cs`) is the authority on which
`FileShare` values an invitation accepts, per room type and subject type. Inviting outside
that table fails in Arrange and the test is simply wrong. For `SubjectType.User`:

| Room | Allowed |
|---|---|
| CustomRoom | RoomManager, ContentCreator, Editing, Review, Comment, Read |
| PublicRoom | RoomManager, ContentCreator |
| FillingFormsRoom | RoomManager, ContentCreator, FillForms |
| EditingRoom | RoomManager, ContentCreator, Editing, Read |
| VirtualDataRoom | RoomManager, ContentCreator, Editing, Read, FillForms |
| AiRoom | RoomManager, ContentCreator, Read |
| AiProjectRoom | ContentCreator only — no RoomManager, no Read; never a Guest; no `SubjectType.Group` and no invitation link at all (403) |

Plus one rule that is not in that table: **`RoomManager` can only be granted to a
`RoomAdmin`** — the API rejects it for a `User` or a `Guest`.

Shared matrices live in `RoomAccessData`; check the table before adding a new one, and read
it again when a matrix is reused against a different room type. Read it from the source file
every time — it changes, and a copy of it kept anywhere else goes stale silently.

## One feature, one folder

Every feature gets its own subfolder holding **all** of its suites — functional, validation and
permission alike. Do not scatter one feature across sibling folders, and do not collect
unrelated features into a shared `Permissions/` bucket.

```
Tests/03_Rooms/
├── Covers/                       ← the covers feature, end to end
│   ├── RoomCoverGalleryTests.cs
│   ├── RoomCoverChangeTests.cs
│   ├── RoomCoverValidationTests.cs
│   └── RoomCoverPermissionsTests.cs
├── FormFilling/
├── Permissions/                  ← permissions of the rooms feature itself
├── RoomsPermissionsTestBase.cs   ← shared by the subfolders, so it sits above them
├── RoomAccessData.cs
└── RoomsApiTests.cs
```

The namespace follows the folder (`ASC.Files.Tests.Tests._03_Rooms.Covers`), as everywhere else
in the repo. Keep anything shared by several feature folders **one level up**: a child namespace
resolves its parent without a `using`, which matters here because usings are only allowed in
`GlobalUsings.cs`.

## Class size drives parallelism

xUnit parallelises **test collections**, and by default a collection is a class. Cases
inside one class run sequentially: a `[Theory]` with 16 cases is 16 sequential tests. xUnit 4
can run them concurrently (`"parallelMode": "all"` in `xunit.runner.json`), but the repo does not
set it.

With no runner configuration (the repo has none), xUnit runs up to one class per logical core at a
time — 24 on the development machine — and the cases of each class one after another. So a run
lasts at least as long as its longest class. That matters in the integration suites, whose cases
run against the Aspire stack: Files had ~3 850 cases with a median of 0.75 s (2026-09), about two
and a half minutes of work per core, so one class of 200 such cases would alone take as long as the
whole run while the other cores sit idle. ~24 cases keeps a class at tens of seconds, a small piece
the scheduler can spread over the cores. It is an upper bound, not a target: once classes are much
shorter than the run, splitting further gains nothing. A unit-test class — nothing started,
milliseconds per case (`ConfigurationValueExtensionsTests`, `PersistedEnumValuesTests`) — has no
limit.

So, in an integration suite: **one class per endpoint, and keep it under ~24 cases** (cases,
not methods — count `InlineData` rows and `MemberData` sizes). Split by endpoint or by scenario
group, put shared helpers in an intermediate base class, and shared `TheoryData` in a static data
class referenced explicitly:

```csharp
[MemberData(nameof(RoomAccessData.InvitedMemberAccesses), MemberType = typeof(RoomAccessData))]
```

Reference layout: `products/ASC.Files/Tests/Tests/03_Rooms/Permissions/`.

## Known bugs

A test that covers a bug gets `[Trait("Bug", "12345")]`. Do not skip it and do not assert the
buggy behaviour — assert what the product is supposed to do, so the test is red while the bug
is open and turns green when it is fixed. When porting from the TypeScript suite,
`test.fail(...)` marks exactly these.

**The trait stays after the fix.** It is the permanent link between the test and the bug
record, which is what makes a regression immediately attributable: if that test goes red
again, the bug number is right there. Only the `<summary>` changes — describe the old
behaviour in the past tense and say how it was fixed.

## When to run what

Every run of an integration suite starts the whole stack, and builds the services unless `--no-build` is
given, so a run answers a question nobody has answered yet, and one run answers as many as it can.

| Moment | Run | Not |
|---|---|---|
| Before the fix | the new tests only, once, red (`prove-red.sh --before`) | the suite around them |
| While the fix is not green | the one failing test | its class or folder |
| The fix is written | the folder of the feature, once; it holds the new tests | the test, then its class, then its folder |
| A feature is being written | the one test being worked on | `prove-red.sh` or the folder on each commit or task group |
| The feature is ready | one `prove-red.sh --since <base>` per test project over all its new tests, then its folder once | a proof per commit, per task or per test |
| A batch of findings | all its new tests red in one run per project, all fixes, one green run per project | a red and a green run per finding |
| Before the hand-over | each suite whose product code the branch changed, once, on the final code | a suite the branch does not reach |
| The whole solution | for a release, the run marks of the specs (`openspec-maintain`), or on request | every branch |

- A result holds until the code it ran changes. An edit of comments, remarks, specs, rules or commit
  messages asks for no new run; say which tree the result belongs to.
- A library every service uses (`common/`) reaches every suite. Name the suites that go through the
  changed members (`findReferences`) and run those; the rest is listed as not run.
- A failure in a suite is looked into by running that test alone, not the suite again.
- Report what ran, with its counts, and what did not run: a suite left out goes under "Not verified".

## Running

```bash
dotnet test ASC.Tests.slnx
dotnet test products/ASC.Files/Tests/ASC.Files.Tests.csproj --no-build -- --filter-class "*RoomCreate*"
```

Filters use **Microsoft.Testing.Platform** syntax and go after `--`: `--filter-class`,
`--filter-method`. VSTest's `--filter Name~...` does not apply.

The webhook tests of `ASC.Web.Api.Tests` (the `Webhooks` folder) subscribe to `WebhookReceiver`, a
WireMock.Net server in the test process, started on first use on the loopback alias `127.0.0.2`
(`WebhookReceiverHost` in `common/ASC.AppHost/Configuration/Constants.cs`; `127.0.0.1` stays blocked by
the webhook blacklist), on the run's free port for `WebhookReceiverPort` (`HostPorts.Of`). Windows and Linux answer on all of
`127.0.0.0/8`; macOS does not, and without `sudo ifconfig lo0 alias 127.0.0.2` (lost on reboot)
the server cannot bind. The rest of the suite still runs, but every test that creates a
subscription fails on starting it — an environment problem, not a product regression.

Those tests read what the receiver and the delivery log got through `DocSpace.Webhooks.SDK` (`.nuget/packages`): a
payload that stops matching the contract fails the parse. An optional value of a model is nullable, so a field left
out reads as `null`, not as 0 (`Model.QuotaLimit.Should().BeNull()`). `DeliveredPayload<T>.Json` is the same payload as
it went out, for the two things a model cannot say: that a field no model declares is not there, and the format of a
value on the wire. Use it for those only.

Note that Rider does **not** use MTP for xUnit — it runs its own ReSharper test runner, so
timings and parallelism there differ from `dotnet test`. Anything that must hold in both
belongs in code (e.g. `[assembly: CollectionBehavior(...)]`), not on the command line.

## Payment services: two stacks

The `integration-test` stack runs **no** billing, accounting or docscloud service, so a payment test there only
sees 403 "Tariff service is not configured" or a check before it. Everything past that check goes to
`web/ASC.Web.Api.Billing.Tests` (SaaS stack, the three services stubbed by `PaymentServiceStub`):

- Script **only the test's own portal** through `Payments` (`Paid`, `Customer`, `Balance`, `On`). Requests that
  name no portal (the checkout template, the price catalogue) are answered once for the whole run - never script them.
- **Assert on what the stack did, not on the stub**: `PaymentCalls` lists only requests that name the portal (a
  route by id is checked in the store, `HasServiceLimit`); a billing body is compared by field (`BillingValue`),
  not by substring; a status reachable on several paths also checks `ErrorContent`.
- Re-read cached data (tariff, customer, balance) with `refresh=true` after scripting a payment.
- The stub profile overrides the payment addresses, key, secret, region, default quota and the first accounting
  currency; never depend on the rest of `buildtools/config` (an unsupported currency is `XXX`).
