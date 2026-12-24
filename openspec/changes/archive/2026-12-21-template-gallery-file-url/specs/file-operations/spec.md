# Spec Delta

## MODIFIED Requirements

### Requirement: Creating a blank file by title

`createFile` (`POST api/2.0/files/{folderId}/file`) and `createFileInMyDocuments` (`POST
api/2.0/files/@my/file`) SHALL create a file from the blank template, normalising its title. A title over 165
characters SHALL be rejected (400); a section root or a folder id the caller cannot resolve SHALL be refused
(403). A `formUrl` without a `templateId` SHALL copy that gallery file: 400 outside the trusted template
address, 404 with none set or no such file, 502 if the download fails (bug 78009).

#### Scenario: Title normalisation

- **WHEN** a file is created with the title `Autotest Document`, `Autotest Document.docx`, `Autotest Document.txt` or `Autotest Document.md`
- **THEN** the stored titles are `Autotest Document.docx`, `Autotest Document.docx`, `Autotest Document.docx` and `Autotest Document.md`, each with a positive id
- **AND** the rule is: a title without an extension gets `.docx`; `.docx`, `.xlsx`, `.pptx` and `.pdf` are kept; an extension the portal cannot create from a template (for example `.txt`) is replaced by `.docx`, except `.md` and `.markdown`, which are kept as given (bug 80324)

#### Scenario: Template chosen by culture

- **WHEN** a blank file is created
- **THEN** the template is taken from the template set of the caller's culture when one exists and from the default set otherwise
- **AND** the release notes v3.0 describe the `en-US` templates as Letter and the default ones as A4

#### Scenario: Every blank format

- **WHEN** the Owner, a DocSpace admin, a Room admin or a User creates `test.docx`, `test.pptx`, `test.xlsx` or `test.pdf` in their own My documents
- **THEN** the file is created with that title and `getFileInfo` returns it with `version` 1 and the matching `fileExst`

#### Scenario: File in a room

- **WHEN** a file is created in a Custom room
- **THEN** its `folderId` is the room id

#### Scenario: Refused folders and over-long title

- **WHEN** a file is created in the Archive, Trash, Rooms, AI Agents or Forms root, or in a folder id that does not exist
- **THEN** the system rejects the request (403)
- **AND** a title of 166 characters plus `.docx` is rejected (400)

#### Scenario: Template from the template gallery

- **WHEN** a file is created with a `formUrl` and no `templateId`, the address lies under the trusted template address and its path ends with the extension of the stored title, and the host answers it with a PDF with a PDF header in its first 1024 bytes or a DOCX, XLSX or PPTX with a ZIP signature, of at most 50 MB
- **THEN** the file at that address is the content of the new file, and the server asks no other address for it; a failed attempt may be repeated, up to 3 attempts in all
- **AND** an address lies under the trusted template address when its scheme, host and port are the trusted address's, the host as the address parser keeps it (the case of ASCII letters and an explicit default port do not matter; other letters, such as fullwidth ones, or a trailing dot make another host) and its path lies inside the trusted address's path, which counts as a folder; the query of the address is kept
- **AND** the call answers 502 when the host cannot be reached, does not answer before the download deadline, drops the connection while answering, answers with an error status other than 404 or 410 or with a redirect, which is not followed, returns a file over 50 MB (announced or read), a PDF without a PDF header in its first 1024 bytes or a DOCX, XLSX or PPTX without a ZIP signature
- **AND** the call answers 502 immediately, for 30 seconds, after a failed download request leaves at least half of 5 or more requests to the host within 30 seconds failed (timed out or failed before a valid answer), which opens its circuit; the circuit of a host is shared by all portals of a server process, and an error status of a template file, a 5xx included, counts towards it as an answered request, not as a failure

#### Scenario: Gallery file the host does not have

- **WHEN** a file is created with a `formUrl` and no `templateId`, the address lies under the trusted template address and the host answers it with 404 or 410
- **THEN** the system answers 404

#### Scenario: Gallery address the server does not trust

- **WHEN** a trusted template address is configured and a file is created with no `templateId` and a `formUrl` that is not an absolute address, carries user info, has another scheme, host or port than the trusted template address (the host compared as the address parser keeps it), has a path outside the trusted address's path (a sibling path that only starts with the same characters, or one that climbs out of it with `..`, also next to an escaped slash), or whose path does not end with the extension of the stored title, or the stored title has no extension (which `enableExternalExt` allows)
- **THEN** the system rejects the request (400) and makes no request to that address

#### Scenario: Empty gallery address

- **WHEN** a file is created with a `formUrl` that is empty or absent
- **THEN** the file is created as without it, from the blank template or from the `templateId`

#### Scenario: Gallery address at its length limit

- **WHEN** a file is created with a `formUrl` of 2048 characters and no `templateId`
- **THEN** the address is checked against the trusted template address
- **AND** a `formUrl` of 2049 characters is rejected (400), with a `templateId` too

#### Scenario: No trusted template address

- **WHEN** a file is created with a `formUrl` and no `templateId` on an installation that configures no trusted template address
- **THEN** the system answers 404 and makes no request to that address

#### Scenario: Template id and gallery address

- **WHEN** a file is created with a `templateId` and a `formUrl` of at most 2048 characters
- **THEN** the file is created from the template and the `formUrl` is not checked

#### Scenario: Gallery template by its id

- **WHEN** a file is created with a `formId` and no `formUrl`
- **THEN** `formId` is ignored and the file is created from the blank template or from the `templateId`

#### Scenario: Non-PDF file in a Form filling room

- **WHEN** a `.docx`, a text file or an HTML file is created directly in a Form filling room
- **THEN** the system answers 403 and stores nothing
- **AND** a Form filling room refuses the creation of anything but a PDF form

### Requirement: Template gallery availability

`getTemplateGalleryAvailable` (`GET api/2.0/files/templateGallery/available`) SHALL tell a signed-in caller
the last answer of the server's check of the template gallery, kept as the scenarios state, and SHALL
refuse an anonymous caller (401). It SHALL be `false` when no gallery is configured or a check fails with no
`true` known from the last day. A `true` is kept for the installation; a
failed check SHALL NOT replace it for a day after the last answer while the cache holds it (bug 78009).

#### Scenario: Gallery answers

- **WHEN** a trusted template address is configured and the gallery's catalog page answers with a success status
- **THEN** the call returns `true`, and a second call within the cache time does not ask the gallery again

#### Scenario: No gallery configured

- **WHEN** no gallery is configured, or the gallery is configured without a trusted template address
- **THEN** the call returns `false` without asking the gallery

#### Scenario: Check fails with nothing known

- **WHEN** the catalog page answers with an error status, not in time, cannot be reached, the check fails for a reason other than the gallery, or the check runs past the hard timeout of the cache
- **THEN** the call returns `false`
- **AND** that `false` stays with the process that checked, for up to a minute: another process of the installation asks the gallery itself
- **AND** after that minute, while a new check takes longer than 200 ms, the call returns the expired `false`; it does so also when another process got `true` more than 10 minutes ago, until the check ends

#### Scenario: Check fails with available known

- **WHEN** the call returned `true` and a later check gets an error status
- **THEN** the call still returns `true`
- **AND** it keeps the `true` for a day after the last answer, however many checks fail meanwhile; a process started anew keeps a `true` of the distributed cache the same way, and without a distributed cache a restart forgets it
- **AND** a failed check a day or more after the last answer returns `false`

#### Scenario: Caller

- **WHEN** a signed-in user, a guest included, calls it
- **THEN** the answer is a boolean
- **AND** an anonymous caller gets 401
