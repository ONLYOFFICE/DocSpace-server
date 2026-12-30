---
name: generate-sdk
description: "Generating the DocSpace API SDKs: running the generator for the chosen languages, and on request re-emitting the OpenAPI documents first (rebuild of ASC.Api.Documentation.slnx). USE FOR: generate SDK, regenerate SDK, update SDK, regenerate openapi json, api-docs.json, openapi-generator, postman collection, markdown api reference. DO NOT USE FOR: hand-editing generated code in the generated SDK directories, changing controllers/DTOs to fix the spec, writing custom generator templates, the webhook SDKs in the webhooks/ folders of the SDK submodules (generate-webhook-sdk)."
---

# Generating SDKs

The skill does exactly three things, and nothing else:

1. **Delete the `*.json` OpenAPI documents** in the resolved documents directory — only when asked.
2. **Re-emit those documents** by rebuilding `ASC.Api.Documentation.slnx` — only when asked, and
   always together with 1, in that order. Steps 1 + 2 are **stage A**.
3. **Run the generator tool** for the requested languages with the requested parameters — **stage B**.

Step 1 without step 2 leaves no documents to generate from, so the two are never split: the build of
the service projects is what writes the documents back. Stage B alone is fine when the API surface has
not changed. Measured on a warm machine (16 GB, .NET 10 / Maven 3.9 / generator 7.24): stage A
**~4 min**; stage B **~35–48 s for one language, ~70–95 s for two, ~2 min 30 s for eleven**. The
per-language cost collapses in a batch because the `mvn clean package` and the joiner run are paid
once per invocation, not once per language. Run both stages in the background rather than blocking
on them.

## Ground rules

- **Never state or assume where anything is written.** Both the OpenAPI documents directory and each
  language's SDK output directory are repo configuration. Resolve them at run time (see below), act
  on what you resolved, and report the resolved paths. If config moves the output, the skill keeps
  working with no edit — so do not hardcode a destination, and do not "fix" a path that disagrees
  with your expectation. The one exception is the package destinations table under
  *Reporting the result*: those are recorded because nothing in the config reveals them, and it says
  how to re-derive them from the command sources when they stop matching.
- **No IDE.** Everything runs through `dotnet`, `mvn` and `openapi-generator-cli`, which behave the
  same on Windows, Linux and macOS. Never fall back to "open the solution and rebuild it". The one
  spot with a known OS wrinkle is stage A's yarn step, flagged there.
- **Launch the tool as `dotnet <dll>`**, never the native apphost — its file name differs per OS.
- Prefer the harness Read/Glob/Grep tools over shell text utilities when inspecting config, so the
  steps do not depend on `grep`/`ls`/`cat` being present.
- **Keep the full log.** These runs are long and their output is the only evidence of what happened,
  so never pipe them through `tail`/`head`/`Select-Object -Last` alone — that discards the log for
  good and buffers the rest until the command exits, leaving the user staring at an empty file. Tee
  to a file and trim only the copy you read yourself, in the form that matches the shell you are in
  — `tee`/`tail` do not exist in PowerShell, and `Tee-Object` does not exist in a POSIX shell:

  ```bash
  # POSIX shell — Linux, macOS, Git Bash on Windows
  <command> 2>&1 | tee <scratchpad>/<stage>.log | tail -40
  ```

  ```powershell
  # PowerShell — any OS
  <command> 2>&1 | Tee-Object -FilePath <scratchpad>/<stage>.log | Select-Object -Last 40
  ```

  Report the log path so the user can follow along with `tail -f <path>` (POSIX) or
  `Get-Content <path> -Wait -Tail 50` (PowerShell).
- **Do not chain commands with `&&`.** It works in bash and PowerShell 7+, but not in Windows
  PowerShell 5.1. Where a command needs a different working directory, set the working directory
  instead of chaining a `cd` in front of it (the working directory persists between calls in both
  shell tools), or issue the two commands as separate calls and check the first one's exit code.
- The only fixed paths are where the tooling itself lives, relative to the repo root:
  `common/Tools/ASC.Api.Documentation/ASC.Api.Documentation.slnx` (solution),
  `.../ASC.Api.Documentation/ASC.Api.Documentation.csproj` (the generator tool),
  `.../ASC.Api.Documentation/SDK/` (Maven project + generator configs).

## Algorithm

1. **Languages** — take them from the user's request. If it does not name any, ask
   (`AskUserQuestion`, multiSelect) out of the commands registered in `Program.cs`: `CSharp`,
   `Python`, `PostmanCollection`, `TypeScript`, `Java`, `Kotlin`, `Php`, `Swift6`, `Go`, `Ruby`,
   `Rust`, `Markdown` — plus an "all" option. Names are case-sensitive. `Markdown` is not an SDK: it renders
   the API reference into `sdk/docspace-api-spec`. It is a normal stage-B command like the others —
   the build no longer runs it, so it has to be asked for explicitly whenever the reference needs
   refreshing. Pass through any extra parameters the user gives.
   The same command renders the **webhooks reference** from the webhooks contract named in
   `markdown.webhooks.contract` of `appsettings.json` (`common/ASC.Webhooks.Core/Contract/docspace-webhooks.yaml`):
   a page per trigger, per trigger family and per delivery model, published in
   `static/docspace/api-backend/webhooks/` beside `usage-api/` and listed in the `## Webhooks` section of
   `llms.txt`. A trigger page links the API operations that raise it to their pages in the API reference, so
   both references come from one run. The pages show the contract as committed: when a `[RaisesWebhook]`
   attribute or a payload DTO changed, regenerate the contract first (step 1 of the `generate-webhook-sdk` skill,
   after stage A here). The model pages are cut by the same generator and slicer as the API models; the trigger,
   family and index pages are written by `WebhookMarkdown`, because openapi-generator renders `paths` only, not
   the `webhooks` section of a document.
2. **Always ask whether to regenerate the OpenAPI documents** (`AskUserQuestion`, yes/no) — never
   assume. Yes when controllers/DTOs/Swagger annotations changed since the last regeneration; no
   when only generator configs or templates changed.
3. If yes → stage A, and stop on failure. Then stage B.
4. Run the case check over every SDK directory that ran (see *Case-only renames* below) and fix what
   it finds before reporting.
5. Report the resolved paths, which documents changed, which languages ran, and the diffs — including
   the indexes outside the SDK submodules that the run dirtied (see *Reporting the result*).

## Resolving the paths (do this before touching anything)

| What | Configured in | How to read it |
| --- | --- | --- |
| OpenAPI documents directory | `OpenApiDocumentsDirectory` in each service csproj | `dotnet msbuild <service csproj> -getProperty:OpenApiDocumentsDirectory -p:GenerateApiDocs=true` |
| Document file name per service | `OpenApiGenerateDocumentsOptions` (`--file-name …`) in the same csproj | same command with `-getProperty:OpenApiGenerateDocumentsOptions`, or Grep the csprojs |
| Documents the joiner consumes, and the joined spec it writes | the tool's `appsettings.json` — `join` section and `pathToFile` | Read the file; entries are path segment arrays, resolved relative to the **current working directory** the tool was started in (`Path.GetFullPath` with no base) |
| The published contract the joiner also writes on **every** run | `publish` in the same `appsettings.json` | Read it. Same segment-array form. Today it lands inside the `sdk/docspace-api-spec` submodule, so every invocation of the tool dirties that submodule — see *Reporting the result* |
| Where the Markdown reference is rendered and bundled | `outputDir` in `SDK/tools/toolsMarkdown.json` (staging) and `markdown.bundle` in `appsettings.json` (the durable output) | Read both. `Markdown` is the exception to the row below: it has no `outputFolder`, so its `outputDir` *is* honoured — but only as staging, which `RemoveStaging` deletes once the bundle is written |
| The tool's build output directory (where stage B must run) | MSBuild, from the tool csproj | `dotnet msbuild <tool csproj> -getProperty:TargetDir` — never spell out `bin/Debug/net11.0`: the configuration varies and the TFM is set centrally in `Directory.Packages.props` |
| SDK output directory per language | `outputFolder` in `SDK/src/main/java/com/example/codegen/My<Lang>ClientCodegen.java`, relative to `SDK/` | Read/Grep that file. The file name is not always the command name — PHP is `MyPHPClientCodegen.java`, not `MyPhpClientCodegen.java`. List the `codegen/` directory instead of guessing |
| Package name/version per language | `SDK/tools/tools<Lang>.json` | Read it. Note `outputDir` there does **not** decide the location — the codegen's `outputFolder` overrides it. `Markdown` is the exception (no codegen `outputFolder`; see the row above) |

`dotnet msbuild -getProperty:` only evaluates, it builds nothing — safe to run first. The services all
point at one shared documents directory; read it from any of them rather than assuming.

## Stage A — re-emit the OpenAPI documents

1. Resolve the documents directory as above, and list it (Glob) to record which documents exist now.
2. Delete the `*.json` in **that resolved directory only**. Deleting first means a project that fails
   to emit shows up as a missing file instead of a silently stale one. Use whichever form matches the
   shell you are in, with the resolved path substituted:

```bash
# POSIX shell — Linux, macOS, Git Bash on Windows
rm -f <resolved documents dir>/*.json
```

```powershell
# PowerShell — any OS
Get-ChildItem <resolved documents dir> -Filter *.json | Remove-Item -Force
```

The PowerShell form is deliberately not `Remove-Item <dir>/*.json`: a wildcard that matches nothing
raises an error there, while `rm -f` stays silent, so an already-empty directory would look like a
failure on one OS and a success on the other.

Do not delete anything under `SDK/json/` — that directory holds a hand-maintained joiner input plus
the joined output, and `appsettings.json` is what says so.

3. Rebuild:

```bash
dotnet build common/Tools/ASC.Api.Documentation/ASC.Api.Documentation.slnx -t:Rebuild -p:GenerateApiDocs=true
```

- `-p:GenerateApiDocs=true` — pass it explicitly, always. It flips `OpenApiGenerateDocuments`
  (`Directory.Build.props`), which every service csproj defaults to `false`. The property group there
  also keys on `SolutionName`/`SolutionFileName`, so building *this* slnx may well set it anyway —
  but that is incidental, it does not hold for building a single service csproj, and relying on it
  (or on the `<Properties Name="MSBuild">` block inside the slnx) means a build that silently emits
  nothing the moment either condition changes.
- `-t:Rebuild` (not a plain build) — forces the document tool to re-run.
- One document is not .NET: the `EmitAiChatOpenApi` target in the tool's csproj runs
  `yarn install --immutable` + `yarn openapi` in the Node service under `common/ASC.AI.Chat`, writing
  into the same documents directory. That emitter reads the AI service's document from there, so
  `ASC.AI` must build first — the slnx `BuildDependency` guarantees the order. Yarn
  peer-dependency warnings are normal and not a failure.

  That yarn step also rewrites a **tracked** file of its own outside the documents directory —
  `common/ASC.AI.Chat/app/generated/openapi-schemas.json` — so stage A shows up in
  `git status` in two places, not one. Expected, not a stray edit.
- **The yarn step is the one part not proven OS-neutral.** The tool's csproj builds its working
  directory as `$(MSBuildProjectDirectory)\..\..\..\ASC.AI.Chat` — backslashes — and hands it to `Exec`.
  Stage A is only verified on Windows. If it fails on Linux/macOS with a path that looks like one
  mashed-together segment, that is the cause, and the fix belongs in the csproj, not here: do not
  work around it by running yarn by hand, because then `aichat_2.0.json` is emitted outside the
  build and nothing guarantees `ASC.AI` ran first.
- **The build does not render the Markdown API reference.** It only emits the `json/*.json`
  documents. The reference is produced by the `Markdown` command in stage B like any other target,
  so run it there when the reference has to follow the documents. That command stages `*.md` and
  `json/split/` inside the documents directory and deletes them again once the bundle is written, so
  an aborted run can leave those behind — they are staging, not output.

4. Verify the directory came back with the same set of documents you recorded in step 1. A missing one
   means that project's build (or yarn) failed: do not continue to stage B — build that project alone
   with the same `-p:GenerateApiDocs=true` and report the failure. Which documents actually matter to
   the SDK is the `join` set in `appsettings.json`; documents outside that set are not part of the
   spec.

## Stage B — generate the SDKs

Run the tool **from its build output directory** — it reads `appsettings.json` from the current
working directory, and every path inside that file is resolved against that same working directory.
Resolve the directory, do not type it out:

```bash
dotnet build common/Tools/ASC.Api.Documentation/ASC.Api.Documentation/ASC.Api.Documentation.csproj
dotnet msbuild common/Tools/ASC.Api.Documentation/ASC.Api.Documentation/ASC.Api.Documentation.csproj -getProperty:TargetDir
# then, with the working directory set to what TargetDir printed:
dotnet ASC.Api.Documentation.dll <Language> [parameters]
```

**Never `dotnet run --project`** for this tool, however much tidier it looks: `dotnet run` sets the
working directory to the project directory, not the output directory, so the tool finds the project's
copy of `appsettings.json` and then resolves every `..`-relative path in it one level too high — the
joiner fails on missing documents, or worse, writes somewhere unintended.

The tool has two modes.

**Interactive** — started with no arguments, it offers "Generate All SDK" or a multi-select. It needs
a real terminal: with stdin not a TTY it dies immediately (verified: exit 127,
`System.NotSupportedException: Cannot show selection prompt since the current terminal isn't
interactive`, no Maven build), so the skill cannot use it. Someone running the tool by hand can.

**By argument** — name one or more languages. The joiner runs once per process before arguments are
even parsed, and `RunCommands` in `Program.cs` pays for one `mvn clean package` per process no matter
how many languages follow, then loops the generator over them **sequentially, stopping at the first
non-zero exit code**. So batch them into one call instead of looping, and on a failure read the log to
see which languages were reached — a batch that dies halfway leaves the later ones untouched:

```bash
dotnet ASC.Api.Documentation.dll TypeScript Java Php
```

Argument validation, all three paths measured:

| Input | Result | Cost |
| --- | --- | --- |
| `Typescript Java` (typo in a batch of two or more) | exit 1, `Unknown SDK: … Available (case-sensitive): …` | instant, no Maven |
| `CSharp Java -c Release` (option with several languages) | exit 1, `Options cannot be combined with several SDKs …` | instant, no Maven |
| `Typescript` (typo, single language) | exit **127**, parser error with a `Did you mean 'TypeScript'?` hint | **the joiner and the whole `mvn clean package` run first** — ~13 s warm, longer cold |

The single-language path skips the pre-check (`requestedSdks.Length > 1` in `Program.cs` guards it),
so a one-language typo is the only spelling mistake that costs a build. Check the name against the
command list above before launching.

`CSharp` additionally accepts `-c|--configuration` (default `Debug`) — the one option any command
takes today. As the table shows, a language that carries an option needs its own invocation, and that
invocation pays its own Maven build. Pass through whatever extra parameters the user gave; do not
invent any.

**Never substitute an underlying tool for the tool itself.** Do not try to save the repeated
`mvn clean package` by calling `openapi-generator-cli` (or `mvn`, or `npm`) directly, however
tempting it looks with several languages queued up. Some commands do more than generate: `CSharp`
then runs `dotnet build` and copies a
`.nupkg`, `TypeScript` then runs `npm install` + `npm pack`, which writes a `.tgz`. Which commands have
such steps, and where they write, is the tool's business and changes without notice — calling the
generator yourself silently skips them and produces a half-updated SDK with exit code 0. The
duplicated Maven build is the price of not encoding that knowledge here.

## Case-only renames

When a schema is renamed by case alone — `IPRestrictionArrayWrapper` → `IpRestrictionArrayWrapper`,
`STRINGArrayWrapper` → `StringArrayWrapper` — and stage B runs on a case-insensitive file system
(Windows, default macOS, where git has `core.ignorecase=true`), the generator overwrites the old file
in place. The content carries the new name, the file keeps the old one, and git records only a content
change. Nothing fails locally. It surfaces later, on Linux:

- Java CI: `class IpRestrictionArrayWrapper is public, should be declared in a file named
  IpRestrictionArrayWrapper.java` — the build is red;
- PHP: the PSR-4 autoloader looks for `IpRestrictionArrayWrapper.php` and finds nothing at runtime;
- C#, Kotlin, Swift build, but file and type names disagree;
- every SDK: `docs/*.md` links in the README point at a file name that does not exist on GitHub.

So after stage B, run the check over the resolved output directory of **every** language that ran:

```bash
python .claude/skills/generate-sdk/scripts/fix_case_renames.py <sdk dir> [<sdk dir> ...]
```

It compares each source file's primary type (`.java`, `.kt`, `.cs`, `.swift`, `.php`) with its file
name, and each relative Markdown link with the file it points to, and lists case-only mismatches.
Exit code 0 means clean. On mismatches rerun with `--apply`: it does `git mv` to the expected case,
leaving the renames staged in the submodule. A `CONFLICT` line (exit 2) means the two signals disagree
about one file — do not guess, report it.

A directory that is not a repository root (`Rust` before it gets a submodule) is skipped: an
untracked directory has no stale tracked name to fix.

The check does not cover modules whose file names are derived and lower-cased (`Python`, `Go`,
`Ruby`, `Rust`, `TypeScript` sources) — a case-only rename cannot leave them stale, only their `docs/*.md`,
which the link check does cover.

## Prerequisites

`dotnet`, a JDK, `mvn`, `openapi-generator-cli` (`npm i -g @openapitools/openapi-generator-cli`), and
Node + Yarn. **Stage A needs `dotnet` plus Node + Yarn** — it shells out to yarn for the AI document;
the JDK, Maven and `openapi-generator-cli` are stage B's. Individual
commands may need more — `TypeScript` also validates `npm` — and each one checks what it needs up front, failing with `Tool '<name>' was not found in PATH` before it
does any work.

Do not verify `openapi-generator-cli` from the repo root: `openapi-generator-cli version` **writes an
`openapitools.json` into the current directory** if there isn't one, leaving an untracked file behind.
Run that check from the `SDK/` directory (which owns a committed `openapitools.json`) or from a temp
directory, and delete the stray file if one appears.

`SDK/scripts/installTools.bat` covers Maven +
openapi-generator-cli on Windows; elsewhere install Maven through the system package manager
(`brew install maven`, `apt install maven`, …) — the npm and dotnet parts are the same everywhere.

## Reporting the result

For each language that ran, resolve its output directory from the codegen config and inspect it there.
**First check that the directory is its own repository root**, then ask for its status:

```bash
git -C <resolved sdk output dir> rev-parse --show-toplevel   # equal to the dir → it is a submodule
git -C <resolved sdk output dir> status --short
```

The check is not ceremony. `git -C` on a directory that is **not** a repo root walks up and answers
for the enclosing repository instead, so `status --short` returns this repo's changes with
`../..`-prefixed paths — a plausible-looking report about the wrong thing. Not every language has a
submodule: `Rust` is generated into an `sdk/` directory that no submodule occupies, so
generating it (or `all`) leaves a plain untracked directory in this repo, and only the
`rev-parse` check distinguishes that case from a submodule with no changes. Do not commit that
directory here.

A directory that is a submodule has to be reviewed and committed inside it, after which the submodule
pointer is bumped here.

**The joiner writes two files on every invocation, whatever languages followed** — even a
single-language stage B, even a run that then failed on an unknown option:

| File | Configured as | Where it lands |
| --- | --- | --- |
| the joined spec | `pathToFile` | `SDK/json/api-docs.json`, inside this repo |
| the published contract (YAML, without the generator workarounds) | `publish` | the **`sdk/docspace-api-spec` submodule** |

Report both. The second one is easy to miss precisely because nothing asked for it: `git status` here
shows only a moved submodule pointer, and the actual change is one level down. The `Markdown`
command adds to the same submodule through the Markdown bundle (`markdown.bundle`).

**Post-generation steps write packages that `git status` of the SDK directory alone will not
explain.** Verified destinations, both of which are *tracked* files that a run leaves modified:

| Language | Package | Lands in | Whose index |
| --- | --- | --- | --- |
| `CSharp` | `DocSpace.API.SDK.<ver>.nupkg` | `.nuget/packages/` at this repo's root | **this** repo — a generation run dirties a tracked binary here |
| `TypeScript` | `onlyoffice-docspace-api-sdk-<ver>.tgz` | the root of `sdk/docspace-api-sdk-typescript`, where `npm pack` writes it | the TypeScript SDK submodule — nothing copies it anywhere else (ui-kit lives in a repository of its own now) |

So a `CSharp`/`TypeScript` run touches up to **three** indexes: the language's own SDK submodule
(for TypeScript including the `.tgz`), `sdk/docspace-api-spec` (the joiner's published contract —
unavoidable, every run) and this repo (the `.nupkg`, plus the submodule pointers). Say so when
reporting. These destinations are the tool's business and can change: re-read them out of the
matching `Commands/Generate<Lang>SdkCommand.cs` instead of trusting this table if anything looks off.

## Consumers keep building against the old SDK until the NuGet cache is dropped

The repo consumes the C# SDK as the **package** `DocSpace.API.SDK`, version-pinned in
`Directory.Packages.props` and served from the `.nuget/packages` source — not as a project reference
to `sdk/docspace-api-sdk-csharp`. A generation run rewrites the `.nupkg` **under the same version
number**, and NuGet, seeing a version it already has, never re-extracts it: every consumer keeps
compiling against the stale copy in `~/.nuget/packages/docspace.api.sdk/<ver>/`.

This fails silently. The generator exits 0, the SDK sources on disk are correct, the consumer builds
clean — and still behaves as if nothing was regenerated. Verified: after `data` stopped being
required on `HistoryDto`, the integration tests went on throwing
`Required property 'data' not found in JSON` until the cache entry was removed.

So whenever a `CSharp` run is meant to change behaviour a consumer in this repo depends on, finish
the job:

```bash
rm -rf ~/.nuget/packages/docspace.api.sdk/<version>      # the version from Directory.Packages.props
dotnet restore <consumer csproj>
dotnet build <consumer csproj>
```

Then confirm the new binary really is in place before reporting success — the source tree is not
evidence, the extracted package is:

```bash
strings ~/.nuget/packages/docspace.api.sdk/<version>/lib/<tfm>/DocSpace.API.SDK.dll | grep '<something your change removed or added>'
```

None of this applies when the version number was bumped: a new version is a new cache entry.

## Failure modes

- `Duplicate operationId '...'`, `Duplicate path and method`, `Component conflict in ...`,
  `Tag starts with lowercase` — joiner validation (`OpenApi/OpenapiJoiner.cs`). Fix the controller /
  DTO / Swagger attributes and redo stage A; never patch a document by hand.
- `Swagger file not found: ...json` — a document listed in `appsettings.json` → `join` is missing;
  stage A did not produce it.
- `'<opId>' and '<opId>' both publish as <file>.md` — the `Markdown` command. Two operation ids
  differ only in case or punctuation and would overwrite each other as files. The joiner's duplicate
  check does not catch this; fix the operation ids on the controllers and redo stage A.
- Stage A "succeeded" but no document changed — `GenerateApiDocs=true` was missing, or the build was
  incremental instead of `-t:Rebuild`.
- The tool exits with a config or path error, or the joiner reports documents missing that stage A
  clearly produced — it was launched from the wrong working directory (most often via
  `dotnet run --project`); it must run from the `TargetDir` it was built into.
- Sources regenerated but the SDK's package was not refreshed, exit code still 0 — `openapi-generator-cli`
  was called directly instead of the tool, so that language's post-generation steps never ran. Rerun
  the language through the tool.
- Everything regenerated and green, but a consumer in this repo still behaves as before the change —
  the stale NuGet cache entry, see the section above. Nothing in the logs hints at it.
- Linux CI fails with `class X is public, should be declared in a file named X.java` (or PHP cannot
  autoload a model) while the local build was green — a case-only rename on a case-insensitive file
  system, see *Case-only renames*. Run the check with `--apply` and commit the renames in the
  submodule.

Known-harmless noise, do not chase it and do not report it as a failure:

- `WARN o.o.c.l.PostmanCollectionCodegen - Error formatting JSON` followed by a stack of
  `com.fasterxml.jackson.core.JsonParseException: Unrecognized token 'body_example'` — the
  `PostmanCollection` generator cannot pretty-print its own example placeholders. It emits ~15 of
  these per run, continues, and exits 0.
- `WARN o.o.codegen.DefaultCodegen - Could not compute datatypeWithEnum from file, null` and
  `No application/json content media type found in response` — generator chatter about form/file
  parameters.
- `Model <name>_request not generated since it's marked as unused ... skipFormModel` — expected: form
  request models are deliberately skipped.
- Grepping logs for `error`/`Exception` produces false positives from generated **file paths**
  (`Client/Exception`, `lib/ApiException.php`). Judge a run by the tool's exit code, not by a grep.
