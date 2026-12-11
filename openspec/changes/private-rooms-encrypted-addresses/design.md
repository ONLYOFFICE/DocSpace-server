# Design

## Context

Found with CodeGraph (index of 2026-12-10) and read in the source:

- `PathProvider.GetFolderUrl` (`products/ASC.Files/Core/Helpers/PathProvider.cs`) picks the address by the folder's
  root folder type and maps `PrivateRooms` to `private/{id}/filter?folder={id}`. Only the section root has that root
  folder type (`PrivateRoomSectionTests` asserts `current.rootFolderType` of `getPrivateRoomsFolder`): a private room
  and its folders have the Rooms root type ("Private root"), so letters, `editorConfig.customization.goback.url` and
  audit links name them `rooms/shared/{id}/filter?folder={id}`, which this change does not touch. The `PrivateRooms`
  case is renamed to `encrypted/…` so that the server spells the section the way the client serves it; no
  requirement names it.
- `ExternalShare.GetLinkDataAsync` (`products/ASC.Files/Core/Core/Security/ExternalShare.cs`) builds the visitor
  address from the constant `PrivateLinkPath = "share/private"`. Callers: `FileEntryDto.GetAsync`,
  `FileSharing.ToAceAsync`, `FileStorageService.GetPureSharesAsync`, `GetPrimaryExternalLinkAsync`,
  `SetExternalLinkAsync`.
- `FoldersControllerCommon.GetPrivateRoomsFolder` (`[HttpGet("@private")]`, added in c866c055e1) and
  `SettingsController.PrivateRoomLinks` (`[HttpPut("settings/external/private")]`, added in 0b45c6d101): each is the
  only route to its method, and neither is in v4.0.2-server.
- The visitor page's CSP is chosen by the proxy in `../buildtools/config/nginx/onlyoffice.conf` by the request path.
  `CspSettingsHelper` only stores the narrow value under `csp:<host>:private`.

## Goals / Non-Goals

**Goals:**
- The server writes the addresses the client serves from 4.1 on.

**Non-Goals:**
- Aliases for the two routes, a server-side redirect of `share/private`, renaming DTO fields, enums or the cache key.

## Decisions

1. **Rename in place, no alias.** Both routes are new in 4.1, so an alias would ship a dead route. The operationIds
   (`getPrivateRoomsFolder`, the settings operation) stay, so the specs that name them do not change.
2. **The redirect of former addresses belongs to the client.** The client serves `/private…` and `/share/private` as
   redirects during 4.1 (client change, design decision 1), so the server writes only the new spelling. This keeps
   "A link of a private item opens the visitor's page" true for existing links, whose stored key is unchanged.
3. **The narrow CSP covers both paths during 4.1.** The server's part is the stored value, which does not change. The
   proxy rule in `../buildtools` matches both paths. `PrivateLinkProxyCspTests` asks for both.

## Risks / Trade-offs

- [The server ships without the client: `shareLink` would name `/share/encrypted`, which an older client does not serve] → both land in the same release, server first. The
  client change's migration plan has the order.
- [A caller of the API uses the 4.1 routes from a pre-release build] → the routes were never released. The committed
  OpenAPI documents and the SDKs keep the old routes until the next regular regeneration (tasks.md, Workflow follow-up).

## Migration Plan

Merge with the client and buildtools changes of the same name in one release. Rollback reverts all three. Nothing
stored changes.
