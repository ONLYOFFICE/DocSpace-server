# Tasks

## 1. Red tests

- [x] 1.1 In `web/ASC.Web.Api.Tests/Tests/05_Security/AuditTrail/AuditPrivateRoomTitleTests.cs` set the neutral title to
  "Encrypted room" and make `AuditPrivateRoomTitleTests.cs::RoomCreated_KeepsTheRecordAndNamesTheRoomNeutrally` assert the
  whole `context` "Rooms: Encrypted room"; `AuditPrivateRoomTitleTests.cs::RoomQuotaChanged_HidesTheRoomInTheList` then
  asserts the new title. Mark the class tests of this bug `[Trait("Bug", "85753")]`. Verify: both red against the current
  server, failing on the text.
- [x] 1.2 Add `products/ASC.Files/Tests/Tests/08_Private/PrivateRoomAuditTitleTests.cs::FileKeysSet_ShortTitleInsideTheRecipientId_KeepsTheId`
  (the Files suite, which has the helpers for encrypted files): a private room titled with three characters taken from
  inside the recipient's user id, a file in it, `setEncryptionInfo` for the recipient; the `FileKeysSet` event's `action`
  contains the recipient's id whole. Verify: red, the id shows the neutral title in its middle (the bug's screenshot).
- [x] 1.3 Add `AuditPrivateRoomTitleTests.cs::MemberInvited_ShortTitleInsideTheName_KeepsTheName`: the member renames
  themselves (the owner cannot), the room is titled with three letters from inside that name; the invitation event
  contains the name whole. Verify: red, the name shows the neutral title in its middle.
- [x] 1.4 Change the English literal of
  `products/ASC.Files/Tests/Tests/08_Private/ExternalLinks/PrivateLinkAuditTests.cs::TheLinkIsOnRecordWhenCreatedAndOpened_OnceForTheSession_WithoutTheTitles`
  and of `common/Tests/ASC.Notify.Tests/Invites/SaasRoomInviteExistingUserPrivateRoomLetterTests.cs` (`AssertDefaultCultureText`)
  to "Encrypted room". The per-culture `AssertContent` of that class compares with the title as the action escapes it
  (`HtmlEncode`): against the base, the nine cultures whose title has a character such as é, ó or ü (az, cs, fr, nl, pl,
  sk, sq-AL, tr, vi) were red, because the letter carries it as an entity. Verify: red for en-US only.

## 2. Resources

- [x] 2.1 English values: `AuditReportResource` `PrivateRoomTitle` = "Encrypted room", `PrivacyRoomKeyCreated/Updated/Deleted`
  = "Encryption key {0} created / updated / deleted"; `FilesPatternResource.PrivateRoomTitle` and
  `WebstudioNotifyPatternResource.PrivateRoomTitle` = "Encrypted room"; the `FilesCommonResource` error messages that say
  "private room(s)" say "encrypted room(s)". Update the quoted values in the three `.Designer.cs` doc comments by hand.
  Verify: tests 1.1, 1.4 and the existing `PrivateRoomTitleInLettersTests.cs::PrivateRoom_IsNamedNeutrally,
  InvitationLetters_WithNoTitle_NameTheRoomNeutrally, RoleChangedLetters_WithNoTitle_NameTheRoomNeutrally` green.
- [x] 2.2 The same keys in all 29 cultures of each file, the term taken from `../client/public/locales/<culture>/Common.json`
  (design decision 2). Verify: every culture value of the changed keys differs from its old value and keeps its `{0}`/`{1}`
  placeholders (a script over the resx files); the letter suite's per-culture `AssertContent` of
  `SaasRoomInviteExistingUserPrivateRoomLetterTests.cs` green for the cultures it runs.

## 3. Title mask

- [x] 3.1 Change the matching rule of the audit title mask (design decision 4). Verify: 1.2 and 1.3 green; the rest of
  `AuditPrivateRoomTitleTests.cs` (`RoomRenamed_HidesTheOldTitleAndTheNewOne, FolderCreatedAndMoved_HideTheFoldersAndTheRoom,
  MemberInvited_KeepsTheNameOfTheMemberAndHidesTheRoom, OrdinaryRoom_KeepsItsTitle`) green; `dotnet format style` clean on the
  file, no new warnings.

## 4. Specs and checks

- [x] 4.1 `openspec/specs/private-rooms/verification.md`: the rows "Audit trail hides titles…" and "Letters use the neutral
  title…" cite the tests of 1.1–1.4 by name; a row for the short-title scenario cites 1.2 and 1.3. Remove
  `[Trait("Category", "Bug")]` from green tests, keep `[Trait("Bug", "85753")]`.
- [x] 4.2 Run `openspec validate --specs --no-interactive` and
  `python -I -X utf8 .claude/skills/openspec-maintain/scripts/api_test_coverage.py --spec private-rooms`: no operation of the
  change (`getAuditEventsByFilter`, `setEncryptionInfo`, `setRoomSecurity`) left uncalled; the change adds no operation.
- [x] 4.3 Batch check of `.claude/rules/fixing-findings.md` §6: `scan.py --worktree --gate --base <commit before the batch>`.
  With the change's files added, the gate's one hit is an untracked file of the working copy that is not part of the
  branch (`chore-openspec-archive-2026-12-review.md`); no other section has an open hint.

## 5. Hand-over fixes

- [x] 5.1 Pin the mask by a unit table, `common/Tests/ASC.Core.Common.Tests/PrivateTitleMaskTests.cs`: each end of the
  title, letters, combining marks, digits and characters outside the BMP, a title that is a word of a name, short titles,
  the title fields. Verify: green; red under a mutation that drops the lookbehind, the lookahead, `\p{M}` or `\p{Cs}`.
- [x] 5.2 Pin the English letter title by a literal
  (`PrivateRoomTitleInLettersTests.cs::NeutralTitle_InEnglish_IsEncryptedRoom`) and narrow the texts of the change to what
  the mask does. Verify: the letter and audit classes green.

## 6. Review fixes after merge

- [x] 6.1 Revert the title mask to the base (review finding R1): undoes 3.1 and the rows of 5.1 that kept a glued title.
  Remove the tests of 1.2 and 1.3, which assert the ids and names whole, until the defect has a bug number; record it
  as PR12 in `openspec/deviations.md` and in the suspected defects of `private-rooms/verification.md`. Verify:
  `PrivateTitleMaskTests.cs::TitleOfThreeOrMore_IsTakenWhereverItStands` green, and red against the reverted mask.
- [x] 6.2 `FilesCommonResource.ErrorMessage_PrivateRoomTypeNotSupported` says "cannot be encrypted" (review finding R3;
  English only, no culture translates it).

## 7. Bug 85837

- [x] 7.1 The mask leaves whole the parts of an event that the writers of its action fill with a user id, a user name,
  an email or a group name (`PrivateTitleMask.UserParts`); the delta gains the scenario "Short title inside a user id or
  a name". Verify: the tests of 1.2 and 1.3 return under `[Trait("Bug", "85837")]`, red without the fix and green with
  it; `PrivateTitleMaskTests.cs::UserPart_KeepsATitleThatIsAPieceOfIt` red without the map,
  `OtherPart_LosesATitleThatIsAPieceOfIt` red under a mutation that widens it. PR12 closed in `openspec/deviations.md`.
- [x] 7.2 Hand-over fixes: `UserFileUpdated` and `RoomInviteResend` join the map; the form filling events stay out
  (design, Risks). Verify: their rows in both theories, each red under a mutation of its arm.

## Workflow follow-up

- Archive the change after merge (`openspec-archive-change`), which folds the delta into `private-rooms/spec.md`.
