# Proposal

## Why

The web client renamed private rooms to "Encrypted rooms" in every text, and this server followed in its own texts
(`encrypted-room-title`). Both kept the addresses: the server still writes `share/private?key=…` into `shareLink`,
spells the section root `private/<id>/filter`, and it serves two routes added in 4.1 under `private`. The client moves its
section to `/encrypted` and its visitor page to `/share/encrypted` in its change of the same name
(`../client/openspec/changes/private-rooms-encrypted-addresses`). The server has to write the same addresses, and no
release carries any of these yet.

## What Changes

- The portal address the server writes for the root folder of the private rooms section becomes
  `encrypted/<id>/filter?folder=<id>`. A private room and its folders keep their Rooms address
  (`rooms/shared/<id>/filter?folder=<id>`), because their root folder type is the Rooms root. The client moves such an
  address into the section ("Private rooms open inside the section" in its sidebar-section spec), so letters, the
  editor's back link and audit links do not change for them.
- **BREAKING**: the `shareLink` of a link of a private item becomes `share/encrypted?key=<key>`, with `&folder=<id>`
  for a folder.
- **BREAKING** (API, added in 4.1): `getPrivateRoomsFolder` moves from `GET api/2.0/files/@private` to
  `GET api/2.0/files/@encrypted`. The private room links setting moves from
  `PUT api/2.0/files/settings/external/private` to `PUT api/2.0/files/settings/external/encrypted`. The operationIds
  stay, and neither route gets an alias.
- `share/private` keeps the narrow CSP of the visitor's page for the 4.1 release. The client redirects it there, and
  the proxy rule that serves it is in `../buildtools`.
- The OpenAPI documents are re-emitted to check that only the two routes move. They are committed, and the SDKs
  regenerated, with the next regular regeneration.

## Capabilities

### New Capabilities

None.

### Modified Capabilities

- `private-rooms`:
  - "A link of a private item opens the visitor's page" (`shareLink` of `setExternalLink`, `getPrimaryExternalLink`
    and the share listings);
  - "The page of a link visitor admits no third-party script" (`GET security/csp`, the visitor's page);
  - "The portal switches external links of private rooms" (`PUT files/settings/external/private`).
  - adds "The former address of the visitor's page keeps its policy for one release" (the proxy at `share/private`
    in 4.1).
  `getPrivateRoomsFolder` is named by its operationId in the spec, so its requirements do not change.

## Breaks current behaviour

- "A link of a private item opens the visitor's page": `shareLink` of every link of a private item reads
  `share/encrypted?…`.
  - The web client builds the same page path in its change of the same name. Links copied before the change open
    through the client's redirect during 4.1.
  - Stored data holds the link key, not the address, so nothing stored changes.
  - Webhooks, socket events, backup and restore, and the portal migration carry no such address.
- "The portal switches external links of private rooms": `PUT files/settings/external/private` answers 404. The web
  client calls the new route in the same release. The published SDKs and the OpenAPI document get the new route by
  regeneration. The route is new in 4.1, so no released SDK has it.
- `getPrivateRoomsFolder` at `files/@private` answers 404. The web client never calls it (it reads the section root's
  id from the root folders). It is new in 4.1.
- No row of `openspec/deviations.md` is touched.

## Out of scope

- `api/2.0/privacyroom/*`: released since v1.0, and used by the desktop application's crypto engine. Its contract
  is being agreed in the client change `private-rooms-remove-dead-api-calls`.
- DTO fields (`private`, `privateRoomLinks`), `privacyFilter`, `searchArea=PrivateRooms` and the folder type keep
  their names.
- The CSP cache key `csp:<host>:private` is internal and stays.

## Impact

- Files: the section root's case of the folder address helper, the external link address, the two route attributes and their XML docs (`<path>`).
- Tests: `08_Private/ExternalLinks/*` (address, CSP, proxy CSP, gate, socket).
- Generated: `common/Tools/ASC.Api.Documentation/.../files_2.0.json`, `sdk/docspace-api-spec`, and the SDKs.
- Paired: `../client` (same change name) and `../buildtools` (the nginx rule of the visitor page).
