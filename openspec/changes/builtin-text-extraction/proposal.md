# Proposal

## Why

The single-process (monolith) delivery is to stop shipping OpenSearch, but text extraction for AI chat
attachments and for knowledge vectorization runs inside OpenSearch today (the ingest-attachment pipeline,
called through `_simulate`). Without it those features have no extractor. Extraction is the first piece of
OpenSearch-dependent logic to replace; full-text search itself is a separate change.

## What Changes

- A built-in text extractor: the anydoc converter compiled to WebAssembly and run in-process under Wasmtime,
  with a per-call memory limit, a wall-clock timeout and cancellation. It produces Markdown.
- The built-in extractor is used when the portal has no OpenSearch connection configured; with one configured
  the OpenSearch extractor stays as it is.
- Parsing runs on a small pool of dedicated threads with two queues, chat attachments ahead of vectorization
  except on every fourth job the threads take, so it neither blocks request threads nor starves the thread pool. The pool size is the process-wide cap on
  parallel parsing; in the monolith it covers both callers.
- The Rust sources (guest, host with a C ABI, managed binding) live in `thirdparty/anydoc/` and are built
  outside the server build into a NuGet package placed in `.nuget/packages`.
- One entry point for both callers: chat attachments go through the same plain-text path as vectorization, so
  `.txt`, `.md`, `.json` and `.csv` are read as UTF-8 and never reach either extractor. The plain-text path
  refuses a file whose first 8192 characters hold a C0 control character (binary bytes under a text name) and a
  file larger than the extraction size limit, whichever extractor the process has.
- Knowledge vectorization of a `.md` file whose text cannot be extracted ends `Failed`, as it already does for
  every other format, instead of `Completed` with no chunks.
- **BREAKING** (see below): attachment text of plain-text files, renamed binary files, size limit of the
  built-in extraction.

## Breaks current behaviour

- **Creating chat attachments** (`aiAttachmentsSaveFile`, `aiAttachmentsSaveFilesMany`; requirement modified: a
  file over the extraction size limit joins the reasons of 400, and the scenario "Attach by id" promises a whole
  attachment only for a file larger than the request body limit, no longer for any large file;
  new requirements "Text of chat attachments", "Built-in text extraction limits" and "Size limit of plain-text
  files" added):
  - On every installation, SaaS included, a `.txt`, `.md`, `.json` or `.csv` file is read as UTF-8 instead of
    being passed to OpenSearch. A file in a single-byte encoding without a byte order mark (a CSV saved by a
    Russian-locale Excel is Windows-1251) now comes back with replacement characters where OpenSearch guessed
    the encoding. Whitespace of the draft text is the file's own. Such a file larger than the extraction size
    limit (64 MiB unless configured otherwise) answers 400; before, it was sent to OpenSearch whole.
  - A document of another format saved under one of those names (a `.docx` renamed to `.txt`) now answers 400;
    OpenSearch detected the format by content and extracted it.
  - With the built-in extraction only: a document of another format over the extraction size limit, or one
    whose parsing exceeds the memory or time limit, answers 400; the draft text is Markdown rather than OpenSearch's plain text.
  - Who sees it: the AI chat (the web client's attachment picker and the `ASC.AI.Chat` service that calls these
    operations), and every caller of the published API: both operations are in `docspace-backend.yaml` of
    `sdk/docspace-api-spec`, in the SDKs and in the Postman collection. The branch changes their descriptions and
    400 texts in `common/ASC.AI.Chat/app/openapi.ts` and `aichat_2.0.json`; the documents of `sdk/` are
    regenerated in a separate pass. No webhook or socket event changes.
- **Vectorization of knowledge** (`aiVectorizationStartTask`; modified with one scenario): a `.txt` or `.md`
  file with binary bytes now ends `Failed`; before, it was cut into chunks of garbage and ended `Completed`.
  A `.txt` or `.md` file larger than the extraction size limit (64 MiB unless configured otherwise) now ends
  `Failed` too; a Knowledge room may refuse it earlier by `ai:vectorization:maxContentLengthBytes`. `.csv` and
  `.json` keep their own readers and are not affected. Files already vectorized keep their chunks until they
  are vectorized again.
- Backup and restore, the portal migration and stored data: nothing changes; no table, column or stored value
  is added or rewritten.
- `openspec/deviations.md`: no row is touched. A28 and A30 (ai-agents attachments) are about the composer cap
  and the model request, not extraction, and stay as they are.

## Capabilities

### New Capabilities

None. Extraction is not an API of its own; what callers see is described under the operations that use it.

### Modified Capabilities

- `ai-agents`: `aiAttachmentsSaveFile`, `aiAttachmentsSaveFilesMany` ("Creating chat attachments" modified with the
  size limit; new requirements on the text of plain-text attachments, on the built-in extraction's limits and on the
  size limit of plain-text files) and `aiVectorizationStartTask` (a `.txt` or `.md` file
  with binary bytes ends `Failed`).

## Impact

- Code: `products/ASC.Files/Core/Text/` (extractor interface, plain-text path, the Markdown strategy), the new
  project `products/ASC.Files/TextExtraction/` (built-in extractor, extraction thread pool, its settings, DI
  registration), `products/ASC.AI/Server/Service/AttachmentsStorageService.cs`,
  `products/ASC.Files/Core/Vectorization/VectorizationTask.cs` (cancellation).
- New: `thirdparty/anydoc/` (Rust workspace, managed binding, build tool), package `ASC.AnyDoc` in
  `.nuget/packages` with `nuget.config` source mapping and a `Directory.Packages.props` pin.
- Deployment: the package carries native libraries for `linux-x64`, `linux-arm64`, `win-x64` and, for
  development only, `osx-arm64`. That every delivery carries the library is checked only in part (task 7.8, open):
  the `linux-x64` and `linux-arm64` publishes of the Monolith and the `win-x64` publish of the AI service hold it,
  and `packages-build.sh` removes none of it; loading it from the Windows installer's `dotnet store` and the
  installer's store script (`net10.0` against the `net11.0` of `ASC.AnyDoc`) are not checked.
- Configuration: a new optional section for the built-in extractor (threads, memory, timeout, input size); safe
  defaults in code.
