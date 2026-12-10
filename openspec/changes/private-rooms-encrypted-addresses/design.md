# Design

## Context

Found with CodeGraph (index of 2026-12-10) and read in the source:

- `PathProvider.GetFolderUrl` (`products/ASC.Files/Core/Helpers/PathProvider.cs`) maps a folder whose root folder type is
  `PrivateRooms` to `private/{id}/filter?folder={id}`, with the folder's own id in both places. Callers:
  `NotifyClient.SendShareNoticeAsync` (a shared folder or room) and `SendEditorMentions`, `Configuration.GetGoBack`
  (`editorConfig.customization.goback.url`, through `ConfigurationDto.Convert`), `ProductEntryPoint.GetAuditEventsAsync`,
  and through `GetFolderUrlByIdAsync` `FileHandler.CreateFile`, `FileHandler.RedirectAsync` and
  `FilesSpaceUsageStatManager.GetStatDataAsync`.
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

- [The server ships without the client: the letters and `shareLink` would name `/encrypted-rooms` and
  `/share/encrypted`, which an older client does not serve] → both land in the same release, server first. The
  client change's migration plan has the order.
- [A caller of the API uses the 4.1 routes from a pre-release build] → the routes were never released. The
  regenerated OpenAPI document names the new ones.

## Migration Plan

Merge with the client and buildtools changes of the same name in one release. Rollback reverts all three. Nothing
stored changes.
