# Proposal

## Why

The document editor's AI plugin edits images through the provider's image edit route, which takes a multipart form. The
OpenAI-compatible passthrough relays chat completions and image generations only, and the AI gateway proxy answers 404 to
any other path, so an edit cannot be made from the editor on a DocSpace profile.

## What Changes

- A new operation `aiOpenaiImagesEdits` (`POST /api/2.0/ai/openai/{profileId}/v1/images/edits`) relays an image edit to
  the provider of the profile. It takes the multipart form itself, or a JSON envelope with the same bytes in base64: the
  bridge of the editor carries a string body only.
- **BREAKING** an image generation or edit on a Google profile (`genai`) is translated into Google's own request instead
  of being forwarded: Google has no `images/*` routes. It answers one picture as `b64_json`; 400 to a `mask`, an `n`
  above 1 and an Imagen model; 422 when the model returned no picture.
- For a profile of the ONLYOFFICE provider the edit names the entry it was made for, in a `metadata` form field.
- **BREAKING** the gateway proxy (`/api/2.0/ai/gateway/{path}` and its BYOK route) forwards `images/edits` instead of
  answering 404, and relays a form body as it came.
- The gateway proxy answers 400 to a `Content-Type` that does not parse, before it asks for a key, and relays an answer
  without a `Content-Type` without one instead of naming it `application/octet-stream`.
- The keep-alive comment of a relayed event stream is written only between two events, for chat completions as well.
- The chat library is updated to `1.1.0-release.6.image.7`. The model of a chat with an image model gets the tool
  `edit_image`, which changes a picture of the thread. The routes the library adds (`profiles/portal-account`,
  `web-search/search`, `web-search/crawl`) are not served. Its mark of a profile from a connected portal
  (`fromConnectedCloud`) is dropped from a profile write.

## Capabilities

### New Capabilities

None.

### Modified Capabilities

- `ai-agents`: "OpenAI-compatible passthrough" (`aiOpenaiChatCompletions`, `aiOpenaiImagesGenerations`, the route
  `/api/2.0/ai/gateway/{path}`) lists the image edits among the paths of the gateway proxy and leaves the images of a Google
  profile out of the verbatim relay. Four new requirements state the operation `aiOpenaiImagesEdits`: its body, its size,
  its keep-alive and the entry it names. A fifth, "Images of a Google profile", states the translation.

## Breaks current behaviour

- **"OpenAI-compatible passthrough"** (`ai-agents`). `POST /api/2.0/ai/gateway/images/edits` answered 404 to a non-guest
  member; it now answers what the gateway answers. The caller is the chat service; the route is hidden from the OpenAPI
  document.
  - The access rules are those of the other paths: a Guest is refused with 403, and a scoped key needs `ai:write` or
    `*:write`.
  - The web client: the document editor already relays string bodies of the plugin under this prefix, so nothing in it
    changes for the envelope.
  - Published SDKs and the OpenAPI document: one operation is added, and `AiMCPItem` gets the field `imageArgs`. The SDKs hold them after
    they are regenerated.
  - Webhooks, socket events, backup and restore, portal migration, stored data: none, nothing is stored.
- **"OpenAI-compatible passthrough"** (`ai-agents`), "relay the request ... and answer verbatim". `aiOpenaiImagesGenerations`
  on a Google profile relayed the request to an address Google does not serve, and with it Google's 404. It now answers
  200 with one picture, 400 to an `n` above 1 and to an Imagen model, 422 when the model returned no picture, and to a
  4xx of Google it can read, its status and the message if any. `size`, `quality`, `style`, `response_format`, `stream` and the query string are not used.
  - The web client: the editor's plugin sends `n` 1 and reads `b64_json`, so nothing in it changes.
  - Published SDKs and the OpenAPI document: 422 is added to the operation.
- An answer of the gateway without a `Content-Type` came from the gateway proxy as `application/octet-stream`; it now has
  none. No requirement names it.
- A comment inside a relayed event stream comes later than before when a provider sends an event in parts. No
  requirement names its place.

No row of `openspec/deviations.md` is touched.

## Impact

- `common/ASC.AI.Chat` - the passthrough controller, the route and its OpenAPI texts, the chat library, profile writes.
- `products/ASC.AI/Server` - the gateway proxy; `common/ASC.Api.Core` - a filter that keeps MVC from reading a form an
  action relays.
- Tests: vitest of the chat service, `products/ASC.AI/ASC.AI.Tests`, `common/Tests/ASC.Core.Common.Tests`.
- The AI gateway has to serve `images/edits` and to accept the `metadata` form field; neither is shown by this repository.
