# Proposal

## Why

The web client now shows the template catalog of templates.onlyoffice.com in a frame (client change
`template-gallery-iframe`). When a user picks a template there, the catalog posts the template's file address
(`https://static-oforms.onlyoffice.com/files/<locale>/<ext>/<id>.<ext>?v=<n>.<ext>`) and its name, but no catalog
id. The server can create a file from the gallery only by that id: it asks the catalog's Strapi-shaped API for the
template and downloads the file the answer names. The templates team asked DocSpace to stop calling that API and to
download the templates from a trusted address set in the configuration instead.

## What Changes

- **BREAKING** `createFile` and `createFileInMyDocuments` take `formUrl`, the address of a gallery template file, in
  place of `formId`. The server downloads it only when it lies under the trusted address of the installation's
  gallery; any other address is refused (400) before a request is made. The size limit, the format signature check,
  the deadline, the retries and the circuit breaker of today's download stay.
- **BREAKING** `formId` is removed from the request, and with it the lookup of a template in the catalog's API by
  its id. A request that still sends `formId` creates a blank file, since an unknown field is ignored.
- `getTemplateGalleryAvailable` checks the catalog page, the address the client opens in its frame, instead of the
  catalog's API list. The caching, the day a known `true` is kept and the 401 for an anonymous caller stay.
- The download of a template file no longer follows redirects: an answer with a redirect is an error status of the
  file (502), so a trusted address cannot lead the server to another host.
- The configuration gets the trusted address of the template files and loses the path of the catalog's API.

## Capabilities

### New Capabilities

None.

### Modified Capabilities

- `file-operations`, found by `createFile` (`POST api/2.0/files/{folderId}/file`), `createFileInMyDocuments`
  (`POST api/2.0/files/@my/file`) and their request field `formId`, and by `getTemplateGalleryAvailable`
  (`GET api/2.0/files/templateGallery/available`):
  - "Creating a blank file by title": its `formId` sentence and the scenario "Template from the template gallery"
    are replaced by the trusted file address;
  - "Template gallery availability": the check asks the catalog page instead of the template list.

## Breaks current behaviour

- **Creating a blank file by title** (modified). A caller that sends `formId` gets a blank file instead of the
  gallery template, with 200, where it got the template, a 404 or a 502 before. A caller that sends `formUrl` gets
  the template when the address is under the trusted address, 400 when it is not (also an address that is not
  absolute, has user info, or names a file of another format than the title), 404 when the installation
  configures no trusted address or the host answers the file with 404 or 410, and 502 on the other download
  failures of today. A redirect of the file host is now a 502 where it was followed before. With no list request
  left, the circuit of a host opens only on requests that timed out or failed before a valid answer: a host that
  answers 5xx to every file no longer opens it, as a list answering 5xx did. Affected:
  - the web client (`../client`): `createFile` in `packages/shared/api/files`, the `/doceditor/create` page and the
    form space flow send `formId`; they move to `formUrl` in the client change `template-gallery-iframe`, which
    must ship together with this one;
  - the published SDKs and the OpenAPI document: `CreateFileRequest.formId` disappears and `formUrl` appears, so
    they are regenerated;
  - webhooks, socket events, backup and restore, the portal migration and stored data: none. The created file is
    an ordinary file, as before; no event, table or stored value names the gallery or its id.
- **Template gallery availability** (modified). The answer is the same boolean; what makes it `true` changes from
  "the catalog API answers its template list" to "the catalog page answers with a success status". An installation
  whose catalog page is up and whose API is down now answers `true`; one without a trusted file address answers
  `false`. Affected: the web client, which hides the gallery on `false`; and the administrator of an installation
with its own configuration that sets the domain and no trusted address, whose gallery is off after the upgrade until
the key is added (logged once at start).
- **Settings** (no requirement): `formGallery.path` of `getPortalSettings` is read from the configuration and
  becomes empty once the path of the catalog's API is removed from it; its text, and that of `formGallery.ext`, say
  the portal does not use them. The web client of this release reads only `formGallery.domain`.

No row of `openspec/deviations.md` concerns the gallery. Bug 78009, named by both requirements, stays fixed: the
502, the availability cache and the day a `true` is kept are unchanged.

## Impact

- `products/ASC.Files/Core/Services/OFormService/`: the download by address, the trusted address check, the
  availability check of the catalog page; the Strapi list types go.
- `products/ASC.Files/Server/ApiModels/RequestDto/CreateFileRequestDto.cs`, `FilesController.cs`,
  `FilesControllerHelper.cs`, `FileStorageService.CreateNewFileAsync`: `formUrl` in place of `formId`.
- `common/Tests/ASC.Core.Common.Tests/OFormRequestManagerTests.cs` and the integration tests of `createFile`; the
  integration-test profiles of `common/ASC.AppHost` set `files:oform:trustedUrl` themselves.
- `../buildtools/config/appsettings.json`: the trusted address in, the API path out.
- `sdk/docspace-api-spec` and the SDKs: regenerated.
