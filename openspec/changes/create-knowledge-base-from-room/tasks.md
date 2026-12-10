# Tasks

Integration tests follow `.claude/rules/tests.md`; every new operation is called over raw HTTP until the SDK is
regenerated at the release (6.1).

## 1. Shared eligibility

- [x] 1.1 Add the check "may this file be copied into a Knowledge room by this caller", returning the reason when not (no access, format, size), built from the checks `CopyPermissionsCheck` applies for a Knowledge target; verify with unit tests for each reason and their order
- [x] 1.2 Add the check "is this room a source" (type, section, own storage, not private) and the `protected` flag (watermark, download restriction, Virtual Data Room); verify with unit tests per room type and setting

## 2. The right

- [x] 2.1 Add `CreateKnowledgeBase` to the room security actions and compute it per "Right to make a knowledge base from a room"; verify with an integration test covering its four scenarios (room admin true; user and guest false; private, third-party, archived, template and AI rooms false; vectorization not set up false)
- [x] 2.2 Document the new field in the OpenAPI model docs per `.claude/rules/openapi-dto-docs.md`; verify by building the API document and reading the field in it

## 3. Summary

- [x] 3.1 Add `getKnowledgeBaseSourceSummary` with its response model and remarks; verify with integration tests for "A mixed room", "The files are named", "One reason per file", "An empty room", "Form filling room" and "No right or no room" (403, 404, 401)

## 4. The job

- [x] 4.1 Add the background operation with its queue and per-caller record: create the Knowledge room through the existing creation path, walk the source tree, copy eligible files into the root, count copied and skipped, on failure or when nothing was copied delete the copies and the room, keeping a room someone else added a file or a folder to; verify with integration tests for "Nested folders are flattened", "Nothing carried over", "Counted as an AI room", "Some files skipped" and "No file could be copied" (`KnowledgeBaseJobTests`). The job's own refusal when it finds nothing eligible any more (`CreateKnowledgeBaseOperation.DoJob`) has no test: the stand cannot change the room between the start and the job
- [x] 4.2 Add `createKnowledgeBaseFromRoom` with its request model, the checks before queueing and remarks; verify with integration tests for "Started", "Title boundaries" (missing, empty, whitespace, 170 and 171 characters), "Nothing eligible", "No right or no room", "A second start", and the three scenarios of "Protected source rooms"
- [ ] 4.3 Verify the refusals shared with `createRoom`: an integration test that the start is refused when vectorization is not set up (`KnowledgeBaseRightTests`, `KnowledgeBaseStartTests`). The refusal at the `aiagent` limit has no integration test: the quota list is cached in the service for ten minutes, so a test cannot bring a portal to the limit; the start calls `CountAIAgentChecker.CheckAppend` before anything is created (`KnowledgeBaseFromRoomService.StartAsync`), and its verification row will be CODE-ONLY for that reason when 6.2 adds it (decided by the feature owner on 2026-12-09)
- [x] 4.4 Add `getKnowledgeBaseCreatingStatus` with its response model and remarks; verify with integration tests for "Polling to the end", "Another account" and "Anonymous"
- [ ] 4.5 Bound the job record by its windows on every path that answers: the status answers a job neither ended nor in progress as stopped, a job waiting behind another one of its worker keeps the account, a job whose record is gone does not run or stops before its next publish, and the status shows the latest start. The decisions are verified by unit tests (`KnowledgeBaseWorkerTests`: `SelectAccountJob`, `DecideStart`, `ToAnswer` and the values of the windows); "A job whose worker stopped" has no integration test, since the stand cannot stop a worker in the middle of a job, and neither has a job replaced while it runs. Open: the wiring of the fence and of the heartbeat in `CreateKnowledgeBaseOperation.DoJob` is not proven
- [x] 4.6 Refuse `security.CreateKnowledgeBase` to a form filler of a Virtual Data Room, whose listing shows only the forms of its step; verify with an integration test (`KnowledgeBaseRightTests.CreateKnowledgeBase_RoomAdminWhoFillsFormsInAVirtualDataRoom_IsFalse`)

## 5. Side effects

- [ ] 5.1 Confirm the audit record, the webhook and the socket events of the created room and of the copied files are the ones a created Knowledge room and a file copy already produce, per `.claude/rules/socket-events.md`; verify with an integration test that reads the audit trail and the webhook log after a job. Open: the audit test is green, the webhook test (`KnowledgeBaseSideEffectsTests`) has not been run yet, since its target needs the 127.0.0.2 alias the development machine lacks, and no test reads the socket events
- [x] 5.2 Keep the summary exact rather than cheap: it reads the files of the room and checks the caller's access to each, because the count of files left out for access cannot come from a counting query. Decided by the feature owner on 2026-12-09 in place of the planned "counting queries only"; no measurement on a room of several thousand files was taken

## 6. Documents and coverage

- [x] 6.1 Regenerate the API document of the Files service; verify that `common/Tools/ASC.Api.Documentation/ASC.Api.Documentation/json/files_2.0.json` holds `getKnowledgeBaseSourceSummary`, `createKnowledgeBaseFromRoom` and `getKnowledgeBaseCreatingStatus`, and regenerate the webhook contract `common/ASC.Webhooks.Core/Contract/docspace-webhooks.yaml` from it (`dotnet run --project common/Tools/ASC.Webhooks.Contract`); verify that it lists `POST api/2.0/files/rooms/{id}/knowledgebase` under `file.copied`, `knowledgeBase.created` and `knowledgeBase.deleted`. The SDK submodules and `sdk/docspace-api-spec/docspace-backend.yaml` are left to the release generation (decided by the feature owner on 2026-12-09); the published copy of the contract in that submodule goes with them
- [ ] 6.2 Add the rows of the seven new requirements to `openspec/specs/room-types/verification.md` at archive, each citing its test as `File.cs::Method`; until then list here every new operationId with the test that calls it: `getKnowledgeBaseSourceSummary` (3.1), `createKnowledgeBaseFromRoom` (4.2, 4.3), `getKnowledgeBaseCreatingStatus` (4.4)
- [x] 6.3 Run `python .claude/skills/review-branch/scan.py --worktree` and keep every added requirement under 500 characters; verify that it lists none
- [ ] 6.4 Re-check the specs with `openspec validate --specs --no-interactive` and run `python -I -X utf8 .claude/skills/openspec-maintain/scripts/api_test_coverage.py --spec room-types`; verify that no operation of this change is left uncalled, against the list of 6.2. Open: runs with 6.2 at archive
