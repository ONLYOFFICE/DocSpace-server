# Tasks

Branch `feature/private-rooms-encrypted-addresses` from `release/v4.1.0`, paired with the branch of the same name in
`../client`.

## 1. Addresses

- [x] 1.1 Write `encrypted-rooms/{id}/filter?folder={id}` for the `PrivateRooms` root in `PathProvider.GetFolderUrl`
  (the section root only, see design.md). Verify with the build of `ASC.Files.Core`; no test reads the address of the section root.
  Task 5.1 later shortened the address to `encrypted/{id}/filter?folder={id}`
- [x] 1.2 Build `share/encrypted?key=…` in `ExternalShare` (`PrivateLinkPath`). Update
  `PrivateLinkAddressTests.cs::FileLink_IsTheVisitorsPage_WithoutAFragment_InTheAnswer_TheListing_AndTheShortAddress`,
  `::FolderLink_IsTheVisitorsPage_WithTheFolder`, `::RoomLink_IsTheVisitorsPage` and
  `::UnknownShortAddress_RedirectsToTheRoot_WithAnEmptyFragment` to the new path, and the class comment

## 2. Routes

- [x] 2.1 Move `GetPrivateRoomsFolder` to `[HttpGet("@encrypted")]`, with its `<path>`. The pinned `DocSpace.API.SDK` 4.1.0
  calls `@private`, so the calls of `GetPrivateRoomsFolder*` in `PrivateRoomSectionTests.cs`,
  `PrivateRoomIsolationTests.cs` and `PrivateRoomSectionMetadataFilterTests.cs` go raw to `@encrypted` through
  `PrivacyRoomTestBase.GetEncryptedRoomsSection`, which says why, until the SDK is regenerated
- [x] 2.2 Move `PrivateRoomLinks` to `[HttpPut("settings/external/encrypted")]`, with its `<path>`. Update
  `PrivateLinkGateTests.cs` and `PrivateLinkSocketTests.cs`, which call the route raw, and the comment in
  `PrivateLinkGateTests.cs`

## 3. Visitor page policy

- [x] 3.1 Extend `PrivateLinkProxyCspTests.cs::ThePrivateLinkPage_GetsTheNarrowValue_AndAnotherPage_TheFullOne` to ask
  for `share/encrypted` and `share/private`. Update the comment of `PrivateLinkCspTests.cs`. Run it on the stand with
  the `../buildtools` rule of the client change's task 1.2

## 4. Generated documents and gate

- [x] 4.1 Re-emit the OpenAPI documents (`generate-sdk`, stage A) and check that the two routes appear only under their
  new paths: `files_2.0.json` renames the keys `/api/2.0/files/@private` and `.../settings/external/private` and
  nothing else of this change. The emission also carries about 7,500 lines of other branches' documentation that the
  committed documents never got, so it is not committed here (see Workflow follow-up)
- [x] 4.2 Run `openspec validate --specs --no-interactive` and
  `python -I -X utf8 .claude/skills/openspec-maintain/scripts/api_test_coverage.py --spec private-rooms`. Check that
  `getPrivateRoomsFolder` is called by the test of 2.1 and the settings operation by the tests of 2.2. Run
  `python .claude/skills/review-branch/scan.py --worktree` for the requirement lengths

## 5. Shorter slug

- [x] 5.1 The client shortened its section slug to `/encrypted` (owner, 2026-12-10, before any release): write
  `encrypted/{id}/filter?folder={id}` for the `PrivateRooms` root in `PathProvider.GetFolderUrl`. Verify with the build
  of `ASC.Files.Core` and a CodeGraph sync; no test reads the address of the section root

## Workflow follow-up

- Commit the documents with the next regular regeneration, then regenerate `sdk/docspace-api-spec` and the SDKs
  (`generate-sdk`, stage B), and move the section tests from `GetEncryptedRoomsSection` back to `FoldersApi`.
- Archive together with the client change after 4.1 ships.
- On archive, change `files/@private` in the Purpose of `openspec/specs/private-rooms/spec.md` to `files/@encrypted`:
  the delta modifies requirements only, so the archive leaves the Purpose as it is.
- After 4.1, the requirement "The former address of the visitor's page keeps its policy for one release" is removed with
  the client's redirects.
