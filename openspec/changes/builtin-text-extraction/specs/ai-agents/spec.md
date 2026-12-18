# Spec Delta

## ADDED Requirements

### Requirement: Text of chat attachments

A draft that `aiAttachmentsSaveFile` or `aiAttachmentsSaveFilesMany` makes from a `.txt`, `.md`, `.json` or
`.csv` file SHALL carry the file's bytes read as UTF-8, a UTF-8, UTF-16 or UTF-32 byte order mark honoured. Such
a file SHALL answer 400 when its first 8192 characters hold a C0 control character (U+0000 to U+001F) other than tab, line feed,
vertical tab, form feed, carriage return, Ctrl-Z (U+001A) or escape (U+001B). A file of any other format is
extracted by the portal.

#### Scenario: UTF-8 text

- **WHEN** the owner attaches a `.txt` file of UTF-8 text by its id
- **THEN** the system answers 200 with a draft whose text is the file's text unchanged

#### Scenario: Text in a single-byte encoding

- **WHEN** the owner attaches a `.csv` file saved in Windows-1251 without a byte order mark
- **THEN** the system answers 200 and each byte that is not valid UTF-8 comes back as U+FFFD

#### Scenario: Binary bytes under a text name

- **WHEN** the owner attaches a `.txt` file whose bytes start with a ZIP signature, or a `.docx` document renamed to `.txt`
- **THEN** the system answers 400 and stores no draft

#### Scenario: Control character at the edge of the checked prefix

- **WHEN** the owner attaches a `.txt` file whose only control character is the 8192nd character, and another whose only control character is the 8193rd
- **THEN** the first answers 400 and the second 200

#### Scenario: Allowed control characters

- **WHEN** the owner attaches a `.txt` file holding tab, line feed, vertical tab, form feed, carriage return, Ctrl-Z and escape
- **THEN** the system answers 200

### Requirement: Built-in text extraction limits

When the portal has no full-text search service configured, a document that is not plain text SHALL be
extracted in-process into Markdown. Such a document larger than the extraction size limit (64 MiB unless
configured otherwise), or one whose parsing exceeds the extraction memory or time limit, SHALL answer 400 in
`aiAttachmentsSaveFile` and `aiAttachmentsSaveFilesMany`, and SHALL end `Failed` when it is vectorized.

#### Scenario: File at the size limit

- **WHEN** the portal uses the built-in extraction and the owner attaches a document of exactly the size limit
- **THEN** the system answers 200 with the document's text as Markdown

#### Scenario: File over the size limit

- **WHEN** the portal uses the built-in extraction and the owner attaches a document one byte over the size limit
- **THEN** the system answers 400 and stores no draft

#### Scenario: File whose storage reports no size

- **WHEN** the portal uses the built-in extraction and the owner attaches a document from a storage that reports no size for it, such as a Google Docs document in a third-party room
- **THEN** the system answers 200 with the document's text when the bytes read are within the size limit, and 400 when they are over it

#### Scenario: Decompression bomb

- **WHEN** the portal uses the built-in extraction and a document that expands past the memory limit is attached, or vectorized
- **THEN** the attach answers 400, the vectorization ends `Failed`, and the portal keeps serving other requests

#### Scenario: Search service configured

- **WHEN** the portal has a full-text search service configured
- **THEN** documents that are not plain text are extracted by that service, and the built-in size, memory and time limits do not apply to them

### Requirement: Size limit of plain-text files

A `.txt`, `.md`, `.json` or `.csv` file larger than the extraction size limit (64 MiB unless configured
otherwise) SHALL answer 400 in `aiAttachmentsSaveFile` and `aiAttachmentsSaveFilesMany` and store no draft,
whether or not a full-text search service is configured, and also when its storage reports no size for it. A
`.txt` or `.md` file over that limit SHALL end `Failed` when it is vectorized.

#### Scenario: Plain-text file at the size limit

- **WHEN** the owner attaches a `.txt` file of exactly the size limit
- **THEN** the system answers 200 with the file's text

#### Scenario: Plain-text file over the size limit

- **WHEN** the owner attaches a `.txt` file one byte over the size limit, on a portal with or without a full-text search service
- **THEN** the system answers 400 and stores no draft

## MODIFIED Requirements

### Requirement: Vectorization of knowledge

`aiVectorizationStartTask` SHALL queue the indexing of `files` (a non-empty list of numeric ids, 400
otherwise) and answer 200 with no job handle: a missing file fails the whole request (404), a file outside an
agent's Knowledge folder or a Knowledge room is refused even for its owner (403), a Guest 403, anonymous 401,
AI off 403. Repeats and duplicates are accepted; an indexed file is skipped. `vectorizationStatus` and a
socket update report progress; an unreadable file ends `Failed`.

#### Scenario: Damaged file

- **WHEN** a damaged DOCX or PDF is vectorized
- **THEN** its `vectorizationStatus` becomes `Failed`

#### Scenario: Binary bytes under a text name

- **WHEN** a `.txt` or `.md` file whose first 8192 characters hold a C0 control character (U+0000 to U+001F) other than tab, line feed, vertical tab, form feed, carriage return, Ctrl-Z or escape is vectorized
- **THEN** its `vectorizationStatus` becomes `Failed` and no chunk of it is stored

#### Scenario: File without text

- **WHEN** a blank DOCX or PDF, or an empty text file, is vectorized
- **THEN** its `vectorizationStatus` becomes `Completed` and no chunk of it is stored

#### Scenario: File in My documents

- **WHEN** the owner submits a file that lies in My documents or in an ordinary room
- **THEN** the system answers 403

#### Scenario: Knowledge room without vectorization

- **WHEN** vectorization is not enabled and the owner creates a Knowledge room
- **THEN** the system answers 403

#### Scenario: Rights on a Knowledge room's files

- **WHEN** a member works with a file of a Knowledge room
- **THEN** only read, download, copy, delete and vectorization are offered
