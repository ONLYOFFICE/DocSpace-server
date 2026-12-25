## MODIFIED Requirements

### Requirement: OpenAI-compatible passthrough

`aiOpenaiChatCompletions` and `aiOpenaiImagesGenerations` SHALL relay the request to the provider of the profile in the
path and answer verbatim (not for a Google profile) to DocSpace admins, Room admins and Users (Guest 403,
anonymous 401, AI off 403). A malformed `profileId` answers 400, an unknown one 404; `stream` true streams; an
image generation on a text-only model 400. The gateway proxy exposes only models, chat completions, image generation
and edits, search and contents (others 404).

#### Scenario: Chat completion with every optional field

- **WHEN** the owner posts a completion request with temperature, max tokens and a Cyrillic prompt
- **THEN** the system answers 200 with a `chat.completion` whose text survives the round trip

#### Scenario: Guest refused

- **WHEN** a Guest posts a completion or an image generation
- **THEN** the system answers 403

#### Scenario: Image body that is not a JSON object

- **WHEN** the owner posts an image generation whose body is empty, malformed or not a JSON object, sent
  with any `Content-Type`
- **THEN** the system answers 400 and the provider is not called

#### Scenario: Form through the gateway proxy

- **WHEN** a member posts a multipart form with a `Content-Length` to `gateway/images/edits` or
  `gateway/byok/{profileId}/images/edits`
- **THEN** the gateway gets the bytes and the `Content-Type` of the form as they were sent

#### Scenario: Content type that does not parse

- **WHEN** a member posts a body to the gateway proxy with a `Content-Type` that is not a media type
- **THEN** the system answers 400, no key of the gateway is asked for and the gateway is not called

#### Scenario: Answer of the gateway without a content type

- **WHEN** the gateway answers the proxy without a `Content-Type`
- **THEN** the answer of the proxy has none either

## ADDED Requirements

### Requirement: Image edits through the passthrough

`aiOpenaiImagesEdits` SHALL relay a multipart form to the image edit route of the provider of the profile in the path,
for the callers and with the refusals of "OpenAI-compatible passthrough". The body is the form, or a JSON envelope
with its base64 (`multipartBase64`), its `contentType` and an optional boolean `stream`. Another content type, a
malformed envelope, an empty form, one of over 100 parts and one without a boundary of 1 to 70 characters SHALL
answer 400 without calling the provider.

#### Scenario: Both forms of the body

- **WHEN** a User posts an image edit as multipart, and the same form in the envelope, on a third-party profile
- **THEN** both answer 200 and the provider gets the bytes and the `Content-Type` of the form

#### Scenario: Neither a form nor an envelope

- **WHEN** the owner posts a JSON body without `multipartBase64`, an empty `multipartBase64`, a `contentType` without a
  boundary, a `stream` that is not a boolean, or a body of another content type
- **THEN** the system answers 400 and the provider is not called

#### Scenario: Number of parts

- **WHEN** a User posts a form of 100 parts, and one of 101, raw or in the envelope
- **THEN** the first is relayed and the second answers 400

#### Scenario: Length of the boundary

- **WHEN** a User posts a form whose boundary has 70 characters, and one whose boundary has 71
- **THEN** the first is relayed and the second answers 400

#### Scenario: Guest edits an image

- **WHEN** a Guest posts an image edit
- **THEN** the system answers 403 and the provider is not called

### Requirement: Size of an image edit

`aiOpenaiImagesEdits` SHALL answer 413 to a form over 100 MiB, or over 28 MiB for a profile of the ONLYOFFICE provider,
without calling the provider. For the envelope the limit holds for the decoded form; the envelope itself may be as long
as the base64 of the limit plus 4096 bytes. An envelope with over 64 KiB besides the base64 SHALL answer 400.

#### Scenario: Form at the limit and over it

- **WHEN** a request declares a multipart body of exactly the limit, and one a byte longer
- **THEN** the first is read and the second answers 413

#### Scenario: Envelope at its limit and over it

- **WHEN** a request declares an envelope as long as the base64 of the limit plus 4096 bytes, and one a byte longer
- **THEN** the first is read and the second answers 413

#### Scenario: Envelope with much besides the base64

- **WHEN** an envelope holds 64 KiB besides the text of `multipartBase64`, and one a byte more
- **THEN** the first is read and the second answers 400

#### Scenario: Decoded form over the limit

- **WHEN** an envelope within its own limit carries a form of 28 MiB and a byte for the ONLYOFFICE provider
- **THEN** the system answers 413 and the gateway is not called

### Requirement: Keep-alive of an image edit

While the provider has sent no headers, `aiOpenaiImagesEdits` SHALL answer 200 and keep the answer alive: 10 seconds
after a streamed request arrived with SSE comments, 20 seconds after another one with JSON whitespace. An envelope is
streamed by its `stream` or by the field `stream` of its form; a raw form by that field or, without one, by an `Accept`
of `text/event-stream`. A failure after that 200 is reported in the body. In a relayed stream a comment stands only between two events.

#### Scenario: Edit that is not streamed

- **WHEN** the provider sends no headers for 20 seconds and then answers 200, a 4xx or a 5xx with JSON
- **THEN** the answer is a 200 whose body, after the whitespace, is the provider's JSON for a 200 or a 4xx and an error
  object without the provider's body for a 5xx

#### Scenario: Provider that is silent on a stream

- **WHEN** the provider sends no headers for 10 seconds after a request with `stream` true and then fails
- **THEN** the answer is a 200 event stream with one error event

#### Scenario: JSON answer to a streamed edit

- **WHEN** the provider answers a request with `stream` true with 200 and JSON, before or after the 10 seconds
- **THEN** the answer is an event stream where each image of its `data` that has `b64_json` is an `image_edit.completed`
  event; an answer without one is an error event, with the provider's own error when it holds one

#### Scenario: Answer to a streamed edit without a content type

- **WHEN** the provider answers a request with `stream` true with 200 and no `Content-Type`
- **THEN** a body that starts with a line of an event stream arrives as that stream, and any other one is read as JSON

#### Scenario: Envelope that does not mention the stream of its form

- **WHEN** an envelope without `stream`, or with `stream` false, carries a form whose field `stream` is `true`, and the
  provider sends no headers for 10 seconds and then streams
- **THEN** the answer is a 200 event stream with the events of the provider

#### Scenario: Silence inside an event

- **WHEN** a provider sends the `event:` line of an event and is silent for 30 seconds before its `data:`
- **THEN** no comment is written between the two lines

#### Scenario: Client that reads slowly

- **WHEN** the end of an event still waits for the client to read, for 30 seconds
- **THEN** no comment is written before that end

### Requirement: Images of a Google profile

For a Google profile (`genai`) `aiOpenaiImagesGenerations` and `aiOpenaiImagesEdits` SHALL ask Google through its own API
and answer one picture as `b64_json`. Read are `model` (else the profile's), `prompt`, `n` and the `image`, `mask` and
`stream` of an edit. A `mask`, an `n` above 1 and an Imagen model SHALL answer 400 without calling Google; a 4xx of
Google it can read, its status and the message if any; no picture 422.

#### Scenario: Generation and edit

- **WHEN** a member posts a generation, and an edit with a source picture, on a Google profile
- **THEN** both answer 200 with one `b64_json`, and Google gets the prompt and, for the edit, the source picture

#### Scenario: What Google cannot do

- **WHEN** a request asks for two pictures or names an Imagen model, or an edit carries a `mask`
- **THEN** the system answers 400 naming the reason and Google is not called

#### Scenario: Edit without a picture or a prompt

- **WHEN** the form of an edit has no `image`, an empty one, or no `prompt`
- **THEN** the system answers 400 and Google is not called

#### Scenario: No picture in the answer

- **WHEN** the model answers with text only
- **THEN** the system answers 422

#### Scenario: Refusal of Google

- **WHEN** Google answers a generation with 403
- **THEN** the system answers 403 with the message of Google

#### Scenario: Source picture without an image type

- **WHEN** the part of the source picture has no `Content-Type`, or one that is no image type, and one has
  `image/jpeg` with a parameter
- **THEN** Google gets the first two as `image/png` and the last as `image/jpeg`

#### Scenario: Streamed edit

- **WHEN** the form of an edit has `stream` `true`
- **THEN** the picture arrives as one `image_edit.completed` event

### Requirement: Entry an image edit is made for

For a profile of the ONLYOFFICE provider `aiOpenaiImagesEdits` SHALL add a `metadata` field to the form, a JSON string
with the id, type and title of the entry named by `entityId` and `entityKind`. Nothing is added when no entry is named or
the caller cannot read it, when the form has a field `metadata` of its own, when its closing delimiter is missing or does
not start a line, or for another provider.

#### Scenario: Edit in a document

- **WHEN** a member edits an image on a profile of the ONLYOFFICE provider with `entityId` of a file and `entityKind` `file`
- **THEN** the gateway gets the form with one more field `metadata` ahead of its end and every other byte unchanged

#### Scenario: File called metadata

- **WHEN** the same edit carries a file whose `filename` is `metadata`, and no field of that name
- **THEN** the gateway gets the form with the field `metadata` added

#### Scenario: Entry the caller cannot read

- **WHEN** the entry answers 403 to the caller
- **THEN** the edit is relayed without `metadata`
