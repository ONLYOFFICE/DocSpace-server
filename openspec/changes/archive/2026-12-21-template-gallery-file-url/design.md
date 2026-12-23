# Design

## Context

See proposal.md, "Why". Today `OFormRequestManager` (Files.Core) serves both gallery operations from one list
address, `files:oform:domain` + `files:oform:path`:

- `Get(id, ext)` asks the list for the template (`filters[id][$eq]`), picks the file of the extension from the answer
  and downloads it, inside the 30-second download deadline, through the `templateGallery` client (retries, a
  circuit breaker per host, an attempt timeout, no cookies), with the 50 MB limit and the signature check
  (`file-operations`, "Creating a blank file by title", scenario "Template from the template gallery").
- `IsAvailableAsync` asks the list for one template through `customHttpClientNoCookie` with a 4-second deadline,
  and caches the answer per list address as `file-operations`, "Template gallery availability" states.

`files:oform:domain` is also the frame address the web client gets as `formGallery.domain`, and the switch that
adds the `csp:oform` section to the portal's CSP. Neither of those changes.

## Goals / Non-Goals

**Goals:**

- Create a file from the address the catalog posts, with every protection of today's file download kept.
- Never send a request to an address outside the trusted template address, and never follow one out of it.
- Keep the availability answer, its cache and its fail-safe as they are; change only what is asked.

**Non-Goals:**

- The `upload` section of `files:oform` and the `upload*` fields of `formGallery` (the old "Submit to gallery"):
  untouched.
- The fields of `FormGalleryDto`: kept; `path` and `ext` simply carry what the configuration holds.
- Desktop's own catalog API: not used by the server.

## Decisions

### 1. `formUrl` replaces `formId` in `CreateFileRequest`

`CreateFileRequest<T>.FormId` (int) is removed and `FormUrl` (string, `[StringLength(2048)]`) added; both
`createFile` and `createFileInMyDocuments` read the same class. `FilesControllerHelper.CreateFileAsync` passes it
into `FileModel.FormUrl`, and `CreateNewFileAsync` takes the gallery branch when `FormUrl` is not empty, at the
place where it checks `FormId != 0` today; a `templateId` still sends the request down the other branches first.
2048 is the longest address the catalog's files need many times over, and a bound the request model can check
before anything else.

Alternative: keep `formId` and add `formUrl`. Rejected by the owner: the id path needs the catalog's API, which the
templates team asked us to stop calling.

### 2. The trusted template address, one value

`files:oform:trustedUrl` holds one absolute http or https address, read once when the manager is created, like the
domain today: an address that is not absolute http(s) is logged once without its user info and counts as not
configured (404 for `formUrl`, `false` for the check); a missing one is not configured, which is logged once when
the domain is set, since the gallery is then off. It is read by its key, as the domain is. The path of the trusted
address counts as a folder: `https://static-oforms.onlyoffice.com/files` and `.../files/` both trust
`.../files/<anything>`, not `.../filesX`.

An address is under it when, after parsing as an absolute URI (which also resolves `.` and `..` segments): it has no
user info; scheme, host and port equal the trusted address's, the host as the parser keeps it (ordinal: the parser
lowers the ASCII letters of a host and drops an explicit default port, so those spellings are the trusted address;
other spellings that name the same host in IDN form, such as fullwidth letters or a trailing dot, are refused); its `AbsolutePath` starts
with the trusted folder path; and its path, unescaped, holds no `..` segment (the parser resolves `..` and `%2e%2e`
itself, but keeps the escaped slash of `..%2f`, which a host that unescapes it follows out of the folder). Its path
must end with the extension of the stored title, compared ignoring case; the query is not compared, so the `?v=4.pdf`
of the catalog is kept and sent. Each failure is the same 400, decided before any
request, in the manager, so both endpoints and any later caller get it. A refused address is logged by its parsed
parts only, never as the caller's text, and one on the trusted host under a throttle of its own, so addresses of
other hosts any caller sends do not hide the one that shows the templates moved. A file under the trusted address
whose extension is not the title's is the caller's mismatch: it is logged at Information, under a throttle of its own.

Alternative: a list of trusted addresses. Rejected by the owner for now; the check is written per address, so a
list later only loops it.

### 3. The download keeps its pipeline and stops following redirects

`Get(url, ext)` keeps `GetPipeline(DownloadPipelineName, DownloadTimeout)` and the second half of today's
`DownloadAsync`: the file request through the `templateGallery` client marked as a file request, the 50 MB limit,
the signature check, the copy. The list request, `ReadListAsync`, `GetFile`, `MaxListSize` and the Strapi types
(`OFromRequestData`, `OFromData`, `OFormDataAttributes`) go.

The `templateGallery` client is registered with `AllowAutoRedirect = false` (its primary handler is already a
`SocketsHttpHandler` of its own). A 3xx is then an error status of the file, a 502, and, as a file answer, does not
count towards the breaker. Without this the handler would follow redirects to any host, which would make
the trusted address check worthless. A host that does not register the client gets the default one, which follows
redirects: the download then refuses an answer whose request address is not the checked one (502), though the
request to the other address has been made.

A 404 or 410 of the file is the host saying the file is not there: the address the caller gave names no template,
so the call answers 404 (`failure-paths.md` §4); any other error status stays a 502. Since the caller chose the
address, the 404 and 410 are logged at Information under a throttle of their own: a caller asking for missing files
does not hide a failure of the host in the same interval.

With the list request gone, every request of the download is a file request, and the breaker keeps its rule that a
file answer of any status is an answered request: it now counts only requests that timed out or failed before a
valid answer (could not connect, lost the connection, got an answer that is not HTTP). A host that answers 5xx to
every file no longer opens the circuit; each creation then makes its 3 attempts within the deadline and answers 502.

Alternative: `UrlValidator.PinnedHttpClient`, which pins the connection to public addresses. Rejected: the host is
the administrator's, as `files:oform:domain` is today; an installation may serve its catalog from its own network,
which the pinned client refuses; and the pinned client has none of the gallery's retries, breaker and cookie
isolation.

### 4. The availability check asks the catalog page

`AskForListAsync` becomes a request for `files:oform:domain` itself through `customHttpClientNoCookie` (which
follows redirects: the domain is the administrator's and the answer only says whether the page is up), read by
its headers; a success status is "available", anything else a failed check. The body is not read, so the list
size limit and the JSON parse go from the check too. The cache key and the failure-log key are built from the
domain instead of the list address (`GetAvailabilityCacheKey(domain)`); a `true` cached under the old key is not
read again, so after the upgrade the first check of an installation asks the page once, which is the same as a
cold cache. Configured means both the domain and the trusted address are absolute http(s) addresses.

Alternative: ask the trusted file host. Rejected by the owner: the page is what the user sees in the frame; a file
host failure shows as the 502 of the creation.

### 5. Configuration

`buildtools/config/appsettings.json`: `files:oform:path` removed, `files:oform:trustedUrl` =
`https://static-oforms.onlyoffice.com/files/` added. `OFormSettings` stays as it is: the manager reads the key
itself. `Path` and `Ext` stay in the class, since `FormGalleryDto` maps them, and are read by nobody on the server;
their texts in `FormGalleryDto` say so.

## Risks / Trade-offs

- [The templates team moves the files to another host] → creation answers 400 until the configuration follows.
  Mitigation: the trusted address is configuration, not code; the 400 is logged as a refused address.
- [An installation upgrades the server without the client] → the old client sends `formId`, which is ignored, and
  gets a blank file named like the template. Mitigation: the client change ships in the same release; the
  proposal lists it.
- [A catalog page that answers 200 while the catalog is broken] → the check says `true`, the frame shows the
  catalog's own error or the client's 15-second timeout (client change `template-gallery-iframe`, `useCatalogFrame`),
or every creation answers 502 when a proxy of a closed network answers 200 for the page and the file host is cut off.
Accepted by the owner (2026-12-18): the check says whether the catalog page answers, not that its files can be
downloaded.
- [An installation with its own configuration sets the domain and no trusted address] → after the upgrade the gallery
is off (`false`) until the key is added. Mitigation: a warning logged once at start names the missing address; the
release notes name the new key.
- [Strapi-shaped API callers other than DocSpace] → none in this repository after the change; Desktop uses its own
  route of the Lambda.

## Migration Plan

1. Merge with the buildtools change (trusted address in, path out) and the client change `template-gallery-iframe`.
2. Regenerate the OpenAPI documents and the SDKs (`CreateFileRequest.formUrl`).
3. Rollback: revert the three together; the catalog API still answers by id as long as the templates team keeps it.
