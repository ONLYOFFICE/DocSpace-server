---
paths:
  - "**/*.cs"
  - "**/*.csproj"
  - "**/*.props"
  - ".editorconfig"
---

# Build warnings are not optional

A warning in a file you touched is unfinished work. The API projects build with **zero** warnings
today, so "no new warnings" is a realistic bar, not an aspiration.

## Checklist

- Every touched project was built with `--no-dependencies --no-incremental` and shows no new warning (See them)
- A build that could not run (`MSB3027`, locked DLLs) is reported as "not built", never as clean (See them)
- A changed `*.Core` DTO is followed by a `--no-incremental` build of the controller project that uses it (Documentation warnings)
- API002-API006 are answered with real texts per the openapi rules, not placeholders; API007 by the library's XML file (Documentation warnings)
- An action hidden by its own `IgnoreApi` in a published controller still has its docs (Documentation warnings)
- No warning silenced; the one exception is a commented `.editorconfig` entry for a codebase-wide analyzer (Never silence)
- `IDE*` warnings in the code you changed are fixed; the pre-existing baseline is left alone (Style warnings)

## See them

After editing `.cs` files, build every project you touched:

```bash
dotnet build <csproj> --no-dependencies --no-incremental
```

`--no-incremental` matters: a build that skips `CoreCompile` prints no warnings at all, so a
"clean" incremental build proves nothing. A build that cannot run (`MSB3027`, DLLs locked by a
running DocSpace) is reported as "not built" — never as clean.

## Documentation warnings

The repo's own analyzer, `common/ASC.Analyzers` (`ApiControllerXmlDocumentationAnalyzer`), reports
missing API documentation as warnings:

| Id | Fires when |
|---|---|
| API002 | a public `[Http*]` action has no XML doc |
| API003 | the action has no `<summary>` |
| API004 | the action has no `<remarks>` |
| API005 | a property of a DTO used as a parameter or a result has no `<summary>` (a `[FromServices]` or `[FromKeyedServices]` parameter is a service, not a DTO, and a parameter of a `System`/`Microsoft` type such as `string` or `CancellationToken` is no DTO either; neither is checked) |
| API006 | that property (a scalar, enum or system collection) has no `<example>`; a property typed by a type parameter of a generic DTO (`Pair<T>.Value`) needs none, whatever the type argument |
| API007 | such a DTO comes from a referenced assembly whose XML documentation file was not found or could not be read, so API005/API006 could not check it |

Plus the compiler's `CS1570` (malformed XML doc), `CS1572` / `CS1573` (`<param>` that does not match,
or is missing for, a parameter). `CS1591` is switched off repo-wide — do not add docs just to satisfy
it outside the API types.

These warnings only say the text must **exist**. What it must say is decided by
`openapi-endpoint-docs.md` (the operation) and `openapi-dto-docs.md` (properties) — a placeholder
written to silence API006 is a violation of those rules.

The analyzer is attached only to `ASC.Files`, `ASC.People`, `ASC.AI`, `ASC.Web.Api`, `ASC.Data.Backup`
and `ASC.ApiSystem`. A DTO declared in a `*.Core` project is checked only when the controller project
that uses it is built, and the warning then points at the **action method**, not at the DTO. After
changing such a DTO, build the consuming controller project too, with `--no-dependencies --no-incremental`
once the `*.Core` project is built. The base libraries produce reference assemblies, and an edit that
leaves the public surface alone (a doc comment, a method body) does not change them, so an incremental
build of the controller project compiles nothing and runs no analyzer.

API007 means the library that declares the DTO writes no XML documentation file, or the file could not
be read: set `GenerateDocumentationFile` in that library rather than leaving its DTOs unchecked. When the
type comes from a NuGet package, that file cannot be added: the type is a foreign class on the HTTP
boundary, which `api-models.md` forbids, so the action takes or returns a DTO of `ApiModels` instead.

A controller hidden as a whole with `[ApiExplorerSettings(IgnoreApi = true)]` is skipped; an action
hidden by its own attribute inside a published controller is not, so API002–API006 still fire on it
and on its DTOs. What such an action needs to satisfy them is in `openapi-endpoint-docs.md` §0.

## Never silence

Forbidden: `NoWarn` additions, `#pragma warning disable`, `[SuppressMessage]`, or lowering a severity
in `.editorconfig` to make a warning go away. The single exception is an analyzer that is wrong for
the whole codebase: then the `.editorconfig` change carries a comment saying why, as the existing
entries for `CA2000` and `AV0014` do.

## Style warnings

`IDE*` warnings (visible with `-p:EnforceCodeStyleInBuild=true`, never committed) follow
`csharp-style.md` → Style Verification. That mode has a pre-existing baseline (e.g. `IDE0060` in
`ASC.Files.Core`): fix what is in the code you changed, leave the rest alone.
