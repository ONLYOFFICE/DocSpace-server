# Tasks

Integration tests follow `.claude/rules/tests.md`; every new operation is called over raw HTTP until the SDK is
regenerated (group 6).

## 1. Shared eligibility

- [ ] 1.1 Add the check "may this file be copied into a Knowledge room by this caller", returning the reason when not (no access, format, size), built from the checks `CopyPermissionsCheck` applies for a Knowledge target; verify with unit tests for each reason and their order
- [ ] 1.2 Add the check "is this room a source" (type, section, own storage, not private) and the `protected` flag (watermark, download restriction, Virtual Data Room); verify with unit tests per room type and setting

## 2. The right

- [ ] 2.1 Add `CreateKnowledgeBase` to the room security actions and compute it per "Right to make a knowledge base from a room"; verify with an integration test covering its four scenarios (room admin true; user and guest false; private, third-party, archived, template and AI rooms false; vectorization not set up false)
- [ ] 2.2 Document the new field in the OpenAPI model docs per `.claude/rules/openapi-dto-docs.md`; verify by building the API document and reading the field in it

## 3. Summary

- [ ] 3.1 Add `getKnowledgeBaseSourceSummary` with its response model and remarks; verify with integration tests for "A mixed room", "One reason per file", "An empty room", "Form filling room" and "No right or no room" (403, 404, 401)

## 4. The job

- [ ] 4.1 Add the background operation with its queue and per-caller record: create the Knowledge room through the existing creation path, walk the source tree, copy eligible files into the root, count copied and skipped, delete the room on failure or when nothing was copied; verify with integration tests for "Nested folders are flattened", "Nothing carried over", "Counted as an AI room", "Some files skipped" and "A file removed meanwhile"
- [ ] 4.2 Add `createKnowledgeBaseFromRoom` with its request model, the checks before queueing and remarks; verify with integration tests for "Started", "Title boundaries" (missing, empty, whitespace, 170 and 171 characters), "Nothing eligible", "No right or no room", "A second start", and the three scenarios of "Protected source rooms"
- [ ] 4.3 Verify the refusals shared with `createRoom`: an integration test that the start answers as `createRoom` does for a Knowledge room when vectorization is not set up and when the `aiagent` limit is reached
- [ ] 4.4 Add `getKnowledgeBaseCreatingStatus` with its response model and remarks; verify with integration tests for "Polling to the end", "Another account" and "Anonymous"

## 5. Side effects

- [ ] 5.1 Confirm the audit record, the webhook and the socket events of the created room and of the copied files are the ones a created Knowledge room and a file copy already produce, per `.claude/rules/socket-events.md`; verify with an integration test that reads the audit trail and the webhook log after a job
- [ ] 5.2 Measure the summary on a room of several thousand files and keep it to counting queries; verify by recording the query count and the time in the task's commit body

## 6. Documents and coverage

- [ ] 6.1 Regenerate the API documents and SDKs; verify that `sdk/docspace-api-spec/docspace-backend.yaml` holds `getKnowledgeBaseSourceSummary`, `createKnowledgeBaseFromRoom` and `getKnowledgeBaseCreatingStatus`
- [ ] 6.2 Add the rows of the seven new requirements to `openspec/specs/room-types/verification.md` at archive, each citing its test as `File.cs::Method`; until then list here every new operationId with the test that calls it: `getKnowledgeBaseSourceSummary` (3.1), `createKnowledgeBaseFromRoom` (4.2, 4.3), `getKnowledgeBaseCreatingStatus` (4.4)
- [ ] 6.3 Run `python .claude/skills/review-branch/scan.py --worktree` and keep every added requirement under 500 characters; verify that it lists none
- [ ] 6.4 Re-check the specs with `openspec validate --specs --no-interactive` and run `python -I -X utf8 .claude/skills/openspec-maintain/scripts/api_test_coverage.py --spec room-types`; verify that no operation of this change is left uncalled, against the list of 6.2
