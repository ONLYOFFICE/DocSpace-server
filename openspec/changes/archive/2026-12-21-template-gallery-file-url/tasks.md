# Tasks

## 1. Trusted template address and the download by address

- [x] 1.1 Add `TrustedUrl` to `OFormSettings` and read `files:oform:trustedUrl` once in `OFormRequestManager` as an
  absolute http(s) address, logged once without its user info and treated as not configured otherwise (design
  decision 2); verify with unit tests in `common/Tests/ASC.Core.Common.Tests/OFormRequestManagerTests.cs`: a missing,
  an empty and a relative trusted address answer `Get` with 404 and make no request, and the bad one is logged once
  without its user info. 6.2 replaced the property by a read of the key.
- [x] 1.2 Add the "under the trusted address" check (design decision 2) and use it at the start of `Get(url, ext)`;
  verify with unit tests in `OFormRequestManagerTests.cs`, each asserting 400 and no request to the stub host: user
  info, another scheme, another host, another port, a sibling path (`/filesX`), `..` and `%2e%2e` segments, a `..`
  before an escaped slash (`..%2f`), a relative address, a path with another extension than `ext`; and that an address
  under it with a query
  (`.../83312.pdf?v=4.pdf`) reaches the stub with that query, also when the trusted address has no trailing slash.
- [x] 1.3 Replace the list request of `DownloadAsync` with the file request of the address, and delete `ReadListAsync`,
  `GetFile`, `MaxListSize`, `GetListUrl` and the Strapi types (`OFromRequestData.cs`, `OFromData.cs`,
  `OFormDataAttributes.cs`); verify by rewriting the `Get_*` tests of `OFormRequestManagerTests.cs` cited in the
  `file-operations` verification rows of "Creating a blank file by title" (`Get_GalleryAnswersWithThePdf_ReturnsIt`,
  `Get_GalleryAnswersWithTheOfficeFile_ReturnsIt`, `Get_PdfHeaderAfterOtherBytes_ReturnsIt`,
  `Get_FileOfExactlyTheLimit_ReturnsIt`, `Get_FormatWithoutASignatureCheck_ReturnsTheFileAsSent`, every
  `Get_File*_Returns502`, the deadline, retry, breaker and logging tests) to stub only the file host
  (`Get_ListDoesNotAnswerBeforeTheDownloadDeadline_Returns502` becomes
  `Get_FileDoesNotAnswerBeforeTheDownloadDeadline_Returns502`; the breaker tests fail requests on a raw server with an
  answer that is not HTTP, since a 5xx of a file does not count), and by deleting
  the list-only ones (`Get_GalleryHasNoSuchForm_Returns404`, `Get_TemplateHasNoFileOfTheFormat_Returns404`,
  `Get_ListAnswersWithAnError_Returns502`, `Get_ListAnswersWithoutItsForms_Returns502`, `Get_ListIsAPageOfAProxy_Returns502`,
  `Get_ListConnectionDropsMidBody_Returns502`, `Get_ListLargerThanItsLimitWithoutItsLength_Returns502`,
  `Get_ListAnnouncedLargerThanItsLimit_Returns502WithoutReadingIt`, `Get_ListOfExactlyItsLimit_ReturnsTheFile`,
  `Get_ExtensionWithQueryCharacters_ReachesTheGalleryAsOneValue`, `Get_GalleryNamesTheFileByAPathOnItsHost_ReturnsIt`,
  `Get_FileHostKeepsFailing_LeavesTheCircuitOfTheListHostClosed`, `Get_ListAnswers4xxEveryTime_LeavesTheCircuitClosed`,
  `Get_ListAnswersAfterRetriesAndTheFileKeepsFailing_AsksSixTimes`); the suite passes with
  `dotnet test common/Tests/ASC.Core.Common.Tests --filter OFormRequestManagerTests`.
- [x] 1.4 Register the `templateGallery` client with `AllowAutoRedirect = false` in `AddTemplateGalleryPipelines`
  (design decision 3); verify with a unit test `Get_FileHostRedirects_Returns502WithoutFollowing` (the stub answers
  302 to a second stub, which gets no request) and with `HostHttpClientRegistrationTests.cs::FilesServer_RegistersTheTemplateGalleryClient`
  extended to assert the handler follows no redirect.

## 2. `formUrl` in the create endpoints

- [x] 2.1 Replace `CreateFileRequest<T>.FormId` with `FormUrl` (`[StringLength(2048)]`), pass it through
  `FilesController.CreateFile`, `CreateFileInMyDocuments`, `FilesControllerHelper.CreateFileAsync` and
  `FileModel.FormUrl` into `CreateNewFileAsync`, which takes the gallery branch when it is not empty; rewrite the
  property text and the `SwaggerResponse` 400, 404 and 502 texts of both actions for `formUrl`
  (`.claude/rules/openapi-endpoint-docs.md`, `.claude/rules/openapi-dto-docs.md`); verify that the solution builds with
  no new warning (`dotnet build ASC.Web.slnx`) and `dotnet format style` leaves the files unchanged.
- [x] 2.2 Add `products/ASC.Files/Tests/Tests/01_Files/Create/FileCreateFromGalleryTests.cs` (raw HTTP until the SDK
  has `formUrl`, per `.claude/rules/tests.md`) for `createFile` and `createFileInMyDocuments`:
  `CreateFile_FormUrlOnAnotherHost_Returns400`, `CreateFile_FormUrlWithAnotherExtension_Returns400`,
  `CreateFile_FormUrlOf2049Characters_Returns400`, `CreateFile_FormUrlOf2048CharactersOnAnotherHost_IsCheckedAndReturns400`
  (told apart from the length check by `ErrorContent`), `CreateFile_EmptyFormUrl_CreatesTheBlankFile`,
  `CreateFile_FormIdWithoutFormUrl_IsIgnoredAndCreatesTheBlankFile` (the bytes of the blank template), and
  `CreateFileInMyDocuments_FormUrlOnAnotherHost_Returns400`; prove each red with `prove-red.sh` and put its last line in
  the commit. Proven by hand mutations of the method of `prove-red.sh`, which Git Bash could not run on the machine
  (commit f46b6d058f), except `CreateFile_FormIdWithoutFormUrl_IsIgnoredAndCreatesTheBlankFile`: the request has no
  `formId` field left to mutate, so that one is not proven red and is listed under the Known limitations of the
  hand-over block of the commit of group 7. The tests moved to `01_Files/TemplateGallery/` in 6.4.
- [x] 2.3 Update the `file-operations` verification rows of "Creating a blank file by title" that cite the `formId`
  tests to the tests of 1.2–1.4 and 2.2 (each `File.cs::Method`), with the 404 of a missing trusted address as
  unit-tested only (the stand cannot change its configuration per test); verify with
  `python -I -X utf8 .claude/skills/openspec-maintain/scripts/api_test_coverage.py --spec file-operations`.

## 3. Availability from the catalog page

- [x] 3.1 Make the availability check ask `files:oform:domain` through `customHttpClientNoCookie`, reading only the
  headers, with "configured" meaning both the domain and the trusted address are absolute http(s) addresses, and key
  the availability cache and the failure-log marks by the domain (design decision 4); verify by rewriting the
  `IsAvailableAsync_*` tests of `OFormRequestManagerTests.cs` cited in the `file-operations` verification rows of
  "Template gallery availability" to stub the page (`IsAvailableAsync_GalleryAnswersWithItsList_IsTrueAndAskedOnce`
  becomes `IsAvailableAsync_CatalogPageAnswers_IsTrueAndAskedOnce`, the fail-safe, multi-node and logging tests kept
  with the page stub), replacing `IsAvailableAsync_GalleryAnswersWithoutItsList_IsFalse` by
  `IsAvailableAsync_CatalogPageAnswersWithAnError_IsFalse`, deleting `IsAvailableAsync_ListLargerThanItsLimit_IsFalse`
  and `IsAvailableAsync_ConnectionDropsMidBody_IsFalse`, and adding
  `IsAvailableAsync_NoTrustedAddress_IsFalseWithoutAskingThePage`, `IsAvailableAsync_CatalogPageRedirectsToASuccess_IsTrue`
  and `IsAvailableAsync_CatalogPageWhoseBodyNeverEnds_IsTrueWithoutReadingIt`.
- [x] 3.2 Keep `TemplateGalleryAvailableTests.cs::GetTemplateGalleryAvailable_SignedInUser_ReturnsABoolean`,
  `GetTemplateGalleryAvailable_Guest_ReturnsABoolean` and `GetTemplateGalleryAvailable_Anonymous_Returns401` green and
  update the `file-operations` verification rows of "Template gallery availability" to the tests of 3.1; verify with
  `dotnet test` on `products/ASC.Files/Tests` filtered to `TemplateGalleryAvailableTests`.

## 4. Configuration, documents and SDKs

- [x] 4.1 In `../buildtools/config/appsettings.json`, on the buildtools branch `feature/template-gallery-iframe`,
  remove `files:oform:path` and add `files:oform:trustedUrl` = `https://static-oforms.onlyoffice.com/files/`; verify
  that a local portal creates a file from a catalog pick and that `getTemplateGalleryAvailable` answers `true`.
  Checked on a local portal with the client branch `feature/template-gallery-iframe` (2026-12-17):
  `getTemplateGalleryAvailable` answered `true`; a pick of a DOCX in My documents and of a PDF form in a new form
  room each created a file of exactly the bytes of the catalog file; a `formUrl` on another host answered 400.
- 4.2 and 4.3, the regenerated OpenAPI documents and SDKs and the tests that move to them, are left to the
  workflow follow-up below: they wait for the SDK release, not for this change.

## 5. Integration

- [x] 5.1 Re-check the touched specs with `openspec validate --specs --no-interactive` and run
  `python -I -X utf8 .claude/skills/openspec-maintain/scripts/api_test_coverage.py --spec file-operations`; no operation
  of the change is left uncalled: `createFile` and `createFileInMyDocuments` by `FileCreateFromGalleryTests.cs` and,
  since 6.4, `FileCreateInMyDocumentsFromGalleryTests.cs` (raw HTTP until 4.3), `getTemplateGalleryAvailable` by
  `TemplateGalleryAvailableTests.cs`.
  `TemplateGalleryAvailableTests` called the operation over raw HTTP although the SDK has it, so the script counted it
  as not called; it now calls `GetTemplateGalleryAvailableWithHttpInfoAsync` and reads the raw `response` value, and
  the anonymous case expects the `ApiException` 401. The script reports 0 operations not called.
- [x] 5.2 Run the batch check of `.claude/rules/fixing-findings.md` §6 (`scan.py --worktree --gate --base <branch
  point>`) and offer the `review-branch` hand-over check. `scan.py --worktree --gate --base 0438a299e4` exits 0; its
  hints are not defects: the availability cache has explicit durations and is keyed by the gallery domain, one for the
  installation; the two configuration reads are addresses, parsed and logged when invalid, not numbers; the download
  body is read with the 50 MB limit, the deadline and the signature first; `FileCreateFromGalleryTests` sends `formUrl`
  over raw HTTP because the SDK request has no such field until 4.2.

## 6. Hand-over check fixes

- [x] 6.1 Compare the host of a `formUrl` with the trusted host as the parser keeps it, not in IDN form, so a
  spelling the parser keeps apart, such as fullwidth letters, is refused; answer a 404 or 410 of the file with 404; refuse the
  answer of a redirect a client without the gallery's policy followed; verify with
  `OFormRequestManagerTests.cs::Get_TrustedHostSpelledWithOtherLetters_Returns400WithoutAskingIt, Get_FileIsNotOnItsHost_Returns404, Get_ClientWithoutThePolicyFollowsARedirect_Returns502`.
- [x] 6.2 Read `files:oform:trustedUrl` by its key and log once that the gallery is off when the domain is set and
  the trusted address is not; log a refused address by its parsed parts only, and one of the trusted host under a
  throttle of its own; verify with `OFormRequestManagerTests.cs::NoTrustedAddressWithAGalleryDomain_IsLoggedOnce, Get_RefusedTextWithLineBreaks_IsLoggedWithoutIt, Get_RefusedAddressesOfOtherHosts_DoNotHideOneOfTheTrustedHost`.
- [x] 6.3 Rewrite the texts the review found untrue or incomplete: the failures the breaker counts, the attempts of
  a creation, the 404 of a file the host does not have, the length limit and the empty `formUrl` in the descriptions
  of both actions, `FormGalleryDto.Path` and `Ext`; pin the parser's handling of dot segments with
  `OFormRequestManagerTests.cs::Uri_ResolvesEscapedDotSegmentsButKeepsAnEscapedSlash`; remove the BOM the branch added
  to `FileStorageService.cs`.
- [x] 6.4 Move `FileCreateFromGalleryTests.cs` to `01_Files/TemplateGallery/` and its `createFileInMyDocuments` test to
  `FileCreateInMyDocumentsFromGalleryTests.cs`; split the length boundaries of the spec delta into scenarios of their
  own and state the configured trusted address in the WHENs that need it.

## 7. Review fixes (review of 4e7ba1374d, 2026-12-18)

- [x] 7.1 Log what the caller chose apart from the failures of the host: a 404 or 410 of the file and a file under
  the trusted address in another format than the title's at Information, each under a throttle of its own; log a
  rooted path that parses as a file address as not an address; verify with
  `OFormRequestManagerTests.cs::Get_MissingFileThenAFailureOfTheHost_BothAreLogged, Get_FileInAnotherFormatThanTheTitle_IsLoggedApartFromAnAddressOffTheTrustedOne, Get_RootedPath_IsLoggedAsNotAnAddress`.
- [x] 7.2 Pin what the texts say of the host comparison and of the breaker:
  `OFormRequestManagerTests.cs::Get_TrustedAddressInCapitalsOrWithItsDefaultPort_ReachesIt, Get_AttemptsKeepTimingOut_OpenTheCircuit`;
  narrow the texts of the host comparison, of the requests a creation makes and of the conditions of the delta's
  scenarios (no `templateId`, a title without an extension), and add the scenario of a `templateId` with a `formUrl`.
- [x] 7.3 Set `files:oform:trustedUrl` in the integration-test profiles of the AppHost
  (`Constants.TemplateGalleryTrustedUrl`), so the `createFile` tests do not depend on `buildtools/config`; send the
  `formId` of an older client through the SDK; add
  `FileCreateFromGalleryTests.cs::CreateFile_TemplateIdWithAFormUrlOnAnotherHost_CopiesTheTemplate`; remove the BOM of
  `FileCreateFromGalleryTests.cs`.
- [x] 7.4 Name in the descriptions of both actions the 400 of a `formUrl` over 2048 characters next to a `templateId`
  and the ignored `formId`; name the administrator of an installation without a trusted address among the affected and
  the accepted availability check among the risks of the design.

## Workflow follow-up

- Ship with the client change `template-gallery-iframe` (the client sends `formUrl`) and the buildtools branch of the
  same name.
- Regenerate the OpenAPI documents and the SDKs with the `generate-sdk` skill, so that
  `sdk/docspace-api-spec/docspace-backend.yaml`, `json/files_2.0.json` and `SDK/json/api-docs.json` of
  `common/Tools/ASC.Api.Documentation` have `CreateFileRequest.formUrl` and no `formId`. Blocked for C#: the `accepted`
  field of the AI chat's `aiQueueMessages` answer (`common/ASC.AI.Chat/app/openapi.ts`) is a boolean with
  `const: true`, which the generator turns into an enum that does not compile.
- Once the `DocSpace.API.SDK` package of `Directory.Packages.props` has `formUrl`, move the `formUrl` tests of
  `FileCreateFromGalleryTests.cs` and `FileCreateInMyDocumentsFromGalleryTests.cs` to `_filesApi.CreateFileAsync` and
  `CreateFileInMyDocumentsAsync`, asserting `ApiException.ErrorCode` and `ErrorContent`; the `formId` test then goes
  back to raw HTTP, since the regenerated request has no such field.
