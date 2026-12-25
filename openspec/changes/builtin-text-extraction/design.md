# Design

## Context

See proposal.md - Why. Current state the design builds on:

- `ITextExtractor` (`products/ASC.Files/Core/Text/ITextExtractor.cs`) has one implementation,
  `OpenSearchTextExtractor`, which posts the file to the OpenSearch ingest pipeline `attachments` through
  `_simulate`. Its contract: `null` for a document that could not be parsed, `""` for a parsed document without
  text, an exception for a failed request. `OpenSearchTextExtractorTests` (unit suite `ASC.Core.Common.Tests`)
  pins it.
- Two callers:
  - `DocumentTextExtractor` reads `.txt`, `.csv` and `.md` as UTF-8 itself and passes every other extension to
    `ITextExtractor`. Vectorization reaches it through `TextProcessor` → Markdown or Generic strategy; the CSV
    and JSON strategies read the stream themselves. Vectorization runs in the AI worker's
    `DistributedTaskQueue<VectorizationTask>` (20 threads, `RegisterQueue<VectorizationTask>(20)`), never on a
    request thread.
  - `AttachmentsStorageService.BuildParamAsync` calls `ITextExtractor` directly, for every supported extension
    including the plain-text ones, on the request thread of `POST internal/ai/attachments`, with no size check.
- The monolith (`common/services/ASC.Monolith`) hosts the AI server and the AI worker in one process.
- "OpenSearch configured" means `elastic:Scheme`, `elastic:Host` and `elastic:Port` are set; otherwise
  `Client.Instance` is `null`.
- Full-text indexing of files extracts text inside OpenSearch at index time and does not use `ITextExtractor`;
  it is out of this change.
- Deployed RIDs: `linux-x64` and `linux-arm64` (docker, deb/rpm keep only these `runtimes/` folders), `win-x64`
  (Windows installer). No musl.
- Requirements relied on (`openspec/specs/ai-agents/spec.md`): "Creating chat attachments" (an archive, an empty
  document or a file without text 400; archive bytes under a text name 400) and "Vectorization of knowledge"
  (a damaged DOCX or PDF ends `Failed`; a blank one ends `Completed` without chunks).

## Goals / Non-Goals

**Goals:**

- Extract text without OpenSearch, in-process, with a hostile file unable to take the process down through the
  parser (memory, time, crash).
- One process-wide cap on parallel parsing that covers both callers in the monolith.
- Keep the extractor contract (`null` / `""` / throw) and the existing requirements, except what proposal.md
  lists under "Breaks current behaviour".
- A server build that needs no Rust toolchain.

**Non-Goals:**

- Full-text search without OpenSearch.
- New supported formats: `ai:vectorization:supportedFormats` is unchanged, although anydoc also reads odt, ods,
  odp, rtf, epub and doc.
- Encoding detection on the plain-text path (Windows-1251 and other single-byte encodings without BOM).
- Moving attachment extraction out of the request (an attachment status and a readiness event): the request
  still waits for the text.
- CI for the native package: there are no Windows, macOS or ARM runners on Gitea.

## Decisions

### D1. anydoc as the converter

Compared: xberg (heavy, painful to build on Linux), the ONLYOFFICE document server converter (loses much
content in Markdown) and anydoc (Rust, `Format::from_bytes` detection, Markdown output). anydoc has no .NET
binding, so we write one; its API is small (`to_markdown_bytes(bytes, format)`, `Format`, `ConvertError`).

Measured against the document server 10.0.0 (Docker, conversion to `md`) on 68 files: 61 everyday documents, the
docx, xlsx, pptx and pdf samples of 3.7, and the generated large docx, xlsx and PDF of 3.8. Per conversion, the
peak of `x2t` was 170 MB (median of the files under 5 MB) and up to 3.8 GB on the large ones; anydoc added 6 MB
(median) and at most about 0.5 GB to its process, on Windows and Linux alike. The document server converted no xlsx,
xltx or pptx to `md` (error `-7`) and failed two large files (error `-3`), both converted by anydoc. Idle, its
container held 1.19 GB; a .NET process with anydoc loaded peaked at 75 MB on Linux and 99 MB on Windows.

### D2. Isolation: WebAssembly in-process (Wasmtime), not a child process

| | Wasm in-process | Child process per call |
|---|---|---|
| Memory limit | `StoreLimits` | counting `#[global_allocator]` in the child |
| Timeout, cancel | epoch interruption | `Process.Kill` |
| Crash of the parser | trap, reported as an error | the child dies |
| Bug in the runtime or host | takes the process down | the child dies |
| Parser exploit | sees only its linear memory | runs with the service's rights: configs with DB credentials, network, file system |
| Speed | slower than native | native plus a process spawn per call |
| Delivery | one native library per RID, like Magick.NET and SkiaSharp | an executable per RID: NuGet drops the `+x` bit, noexec mounts, antivirus on every spawn |

Both stop bombs and hangs. Wasm is chosen for the sandbox (worst case of a parser exploit) and for delivering a
plain library through the existing `runtimes/` pipeline. The managed API (D6) does not expose that it runs
wasm, so switching to a process later changes only the package. A benchmark against native (task 3.8) guards
the speed assumption.

### D3. Selection by configuration, at startup

DI registers `OpenSearchTextExtractor` when `elastic:Scheme/Host/Port` are set, the built-in extractor otherwise.
No runtime fallback when OpenSearch is configured but down: the same file would otherwise come out as plain text
or Markdown depending on the moment, and an unreachable OpenSearch already throws.

### D4. Package layout and build

- `thirdparty/anydoc/`: Cargo workspace (`anydoc-abi` status codes and ABI version, `anydoc-guest`,
  `anydoc-host`, `xtask`), `rust-toolchain.toml`, committed `Cargo.lock`, `anydoc = "=0.2.5"` from crates.io; the
  managed binding project with its xUnit tests.
- Built by hand outside `ASC.Web.slnx`, `thirdparty.sln` and `ASC.Tests.slnx`; the resulting `ASC.AnyDoc.<ver>.nupkg`
  is committed to `.nuget/packages`, mapped in `nuget.config` and pinned in `Directory.Packages.props`.
- The managed wrapper ships in the same package as the native libraries, so ABI and wrapper always match.
- One project references the package: `products/ASC.Files/TextExtraction` (`ASC.Files.TextExtraction`), which holds
  `BuiltinTextExtractor`, `TextExtractionPool`, `TextExtractionSettings` and `AddTextExtractor`. `ASC.Files.Core`
  keeps `ITextExtractor`, `DocumentTextExtractor`, the strategies and `OpenSearchTextExtractor` and does not
  reference it, so a project that references `ASC.Files.Core` without `ASC.Files.TextExtraction` does not get the
  native library (`TextExtractionPackagingTests.cs::ProjectWithoutTextExtraction_DoesNotCarryTheAnyDocPackage, AiWorker_CarriesTheAnyDocPackage`).
  The AI server and the AI worker reference the project, the Monolith through them.
- Own version, independent of anydoc's (recorded in `Cargo.lock`): `1.0.0`. Until the package is released it is
  repacked under `1.0.0` when its libraries are rebuilt (as in 11c3e935a6); a released package gets a new version.
- `cargo xtask build-native --rid <rid>` builds the guest (`wasm32-wasip1`), precompiles it for the RID's target
  triple and CPU level (D6), builds the host and copies it to `runtimes/<rid>/native/`. One Rust tool instead of `.ps1` and `.sh`.
- Machines: Windows amd64 → `win-x64`; Linux amd64 → `linux-x64` and `linux-arm64` with `cargo-zigbuild` and a
  glibc version in the target (`x86_64-unknown-linux-gnu.2.27`); ARM Mac → `osx-arm64` (development only).
  zigbuild links against an old glibc and cross-compiles without a sysroot or docker; docker with an old base
  image is the fallback if Wasmtime does not build under zig.
- glibc baseline 2.27 (`GLIBC` in the xtask), for both Linux RIDs: .NET 11's own minimum on x64 and arm64
  (supported-os.md, "Libc": glibc 2.27, Ubuntu 18.04). Every target of `../buildtools` runs a newer one: RHEL 8
  (2.28) is the oldest the rpm installer accepts, Ubuntu 22.04 (2.35) and Debian 12 (2.36) the oldest the deb
  installer accepts, arm64 only on those two, and the docker images run `aspnet:10.0-noble` (2.39). So the library
  loads wherever .NET 11 does.
- Not built: `win-arm64`, `osx-x64`, musl (nothing deploys them).

### D5. Guest

- Target `wasm32-wasip1` with an empty WASI context: clocks and random work, no preopened directory, no
  environment, no arguments, no sockets (wasip1 has none). `wasm32-unknown-unknown` would panic in any
  dependency that reads the clock.
- Exports: `alloc_input(len, extension_len) -> ptr` (one buffer, once: the input followed by the extension of at
  most 64 bytes), `convert() -> status`, output and error message as pointer and length (`output_ptr`,
  `output_len`, `error_ptr`, `error_len`). The host writes the extension into guest memory as .NET writes the
  input, so `convert` reads only the buffer the guest allocated itself. The module is a WASI reactor: the host
  calls its `_initialize` export before any other.
- Format: `Format::from_bytes` first, `Format::from_extension` of the passed extension second (anydoc's own
  order in `to_markdown`). Detection by content covers `.dotx/.dotm/.xltx/.xltm/.xlam`, which
  `from_extension` does not know.
- PDF: the guest converts it with `pdf-inspector` (anydoc's own PDF backend, pinned to the version anydoc resolves
  to in `Cargo.lock`) instead of anydoc's PDF frontend, which fails the whole document with `NeedsOcr` when any page
  has no text layer: a blank PDF and a hundred-page PDF with one scanned page would both be `null`. The guest returns
  the text of the text pages, and `""` when no page has text, as OpenSearch (Tika without OCR) does. pdf-inspector
  renders nothing for a document it classifies as scanned or image-based, and its detection over-reports short text
  pages, so the guest sets the detection's text page ratio threshold to zero: every document goes through its
  extraction. That extraction renders visible text only, so a scanned page with an invisible text layer (an OCR
  layer) gets none of its text, and pdf-inspector reports such a page with `invisible_text_layer`; in a mixed PDF
  whose first visible text is mostly not letters and digits it renders those layers too, under the page marks of their
  pages, and still reports the pages. The guest reads the reported pages that have no page mark in the rendered text
  again with pdf-inspector's region extraction over the whole page, every page when the rendered text is
  empty, and puts each page's text before the text of the next page that has some, by the page marks pdf-inspector
  writes when asked for page numbers; the guest removes the marks, which change nothing else in the text. A
  text-based PDF gets no second pass. A reported page 0 names no page (pdf-inspector counts from 1) and is skipped,
  so the other pages are still read (`tests.rs::page_zero_is_skipped_and_the_other_pages_are_read`). The guest keeps the text of a page read again even when pdf-inspector flags it as
  garbled: the flag also catches readable text, and garbled visible text reaches the output anyway. A document whose
  text pdf-inspector drops as garbage gives `""` without a second pass. Not read: a layer of fewer than 40 letters and
  digits, which region extraction ignores, and the layer of a page that pdf-inspector does not report with
  `invisible_text_layer`, such as a scan with visible text over it.
- A panic is a trap; the host reports it as `Internal`. The empty WASI context has no stderr, so the guest installs a
  panic hook on its first `alloc_input` or `convert`; the hook writes the first panic's text and place into a buffer
  of 1024 bytes reserved up front (cut on a character boundary, no allocation of its own), and after a trap
  `error_ptr`/`error_len` return that text. On a trap of `alloc_input`, `convert`, `output_ptr` or `output_len` the
  host reads it through those exports of the trapped instance, checks the range as any other, and puts it before the
  trap's own text; a trap without a panic, such as an abort, keeps the trap's text alone. Timeout and cancellation
  read nothing back. The ABI version does not change: the guest is built into the host library, and the C ABI of
  the host is the same (`hooks.rs::guest_panic_is_internal_with_the_panic_text_the_trapped_instance_still_returns_and_the_trap`,
  `guest_abort_without_a_panic_is_an_internal_error_with_the_trap_only`; `tests.rs::panic_text_capacity_is_pinned`).
- A `test-hooks` feature, for the host's tests only, makes `convert` spin for the extension `__spin__`, panic for
  `__panic__` and abort for `__abort__`, so the timeout, cancellation and trap tests run the real `convert` path. The build script of the
  host builds the guest with it only when the host's own `test-hooks` feature is on.
- Built with `-C target-feature=+simd128` (`.cargo/config.toml` of the workspace, for `wasm32-wasip1` only).
  anydoc's dependencies `memchr`, `zlib-rs`, `simd-adler32`, `sha2` and `encoding_rs` choose their wasm SIMD paths
  at compile time by `target_feature = "simd128"`, which `wasm32-wasip1` leaves off; without it every one of them
  runs its scalar fallback. Wasmtime accepts wasm SIMD by default.

### D6. Host ABI and managed API

- A global `Engine` with epoch interruption; the module is precompiled at build time (`.cwasm`, embedded with
  `include_bytes!`) and loaded with `Module::deserialize`, so the runtime carries no Cranelift and pays no
  compilation on first use.
- CPU level of the precompiled module: `Config::target` is always set, so Cranelift infers no feature of the build
  machine. x86-64 is compiled for x86-64-v2 (`has_sse3`, `has_ssse3`, `has_sse41`, `has_sse42`, `has_popcnt`):
  below SSE4.1 operations such as `f32.ceil` become calls into the host, and wasm SIMD is lowered to SSE2 only.
  x86-64-v2 is also .NET 11's own minimum on x64, so it narrows nothing. AVX2 is not enabled: some hypervisors
  hide it from guests. aarch64 uses its baseline, which includes NEON.
- `Module::deserialize` checks every enabled feature against the CPU it runs on and refuses the module when one
  is missing, as it does for a module built with other engine settings. The host reports that as `ModuleLoad`
  with Wasmtime's message: `anydoc_init(&ptr, &len)` loads the module once per process, and
  `anydoc_session_create` fails with the same status after a failed init. The build script and the runtime take
  the engine settings (wasm features, epoch interruption) from one shared source file, so they cannot drift apart.
- Traps on Windows are checked by the generated code (`signals_based_traps(false)`), not raised by the CPU. .NET on
  Windows marks its executables compatible with the CET shadow stack, and Windows kills the process (`0xC0000409`)
  when Wasmtime resumes the host from a hardware exception of the guest: the decompression bomb of the corpus did.
  Linux and macOS keep CPU traps; the tests of 5.3 pass there in both modes. The shared engine settings take the target
  OS (`cfg!` in the runtime, `CARGO_CFG_TARGET_OS` in the build script), so the module and the runtime agree, and a module of the other mode is refused with
  `ModuleLoad` (`runtime.rs::traps_are_raised_by_the_cpu_everywhere_but_on_windows`,
  `module_built_for_another_trap_mode_is_refused_with_a_message`). The cost on Windows is in the note of 3.8.
- A new `Store` and instance per call (no pooling allocator unless profiling asks for it).
- Session API: `anydoc_abi_version()`, `anydoc_init(&ptr, &len)`,
  `session_create(max_memory_bytes, timeout_millis, &h)`, `session_input(h, len, ext, &ptr)` (the host writes the
  extension after the input), `session_convert(h)`, `session_output(h, &ptr, &len)`, `session_error(h, &ptr, &len)`,
  `session_cancel(h)` (thread-safe), `session_free(h)`; the contract is documented in the crate's doc comments. Every
  function but `anydoc_abi_version` returns a status, so an input the memory limit refuses (`MemoryLimit`) is told
  apart from a call out of order (`InvalidArgument`). A handle is an id in a process-wide table and is never reused:
  a null or freed handle is `InvalidArgument`, never a dangling pointer.
- Input lives in guest memory: .NET reads the storage stream straight into the buffer the host returns for the
  guest's input, and decodes the Markdown straight from guest memory into a `string`. The guest sees only its
  own linear memory, so one copy of the input is unavoidable; this way it is the only one, it is counted by the
  memory limit, and no large managed array is left for the GC or kept by `ArrayPool`.
- The binding hands the input out as `Memory<byte>` (`AnyDocSession.GetInputMemory`, a `MemoryManager<byte>`
  over the guest pointer), so the stream is read into it asynchronously, with a cancellation token, and not on a
  parsing thread (D7, D9). A session is used by one thread at a time but not by one thread only: it sits behind
  a mutex in the host's table. A pin of the buffer holds the session's `SafeHandle`, so the sandbox is not
  released while an operation that pinned the buffer still writes to it
  (`InputMemoryTests.cs::Pin_HandleDisposedWhilePinned_KeepsTheSessionUntilUnpinned`); the caller still ends
  the read, by itself or by its cancellation, before it converts or disposes the session.
- Pointer lifetimes: the input pointer is valid until `session_convert`, the output and the error message until
  `session_free`. The engine keeps linear memory in place (`memory_may_move(false)`), so a grow inside the guest
  never moves a pointer the host returned.
- Every extern function is wrapped in `catch_unwind`; no panic crosses the FFI boundary.
- Limits: `StoreLimits` (memory = `MaxMemoryBytes`, one instance, table limits); one epoch ticker thread
  every 10 ms; a per-store deadline from the timeout; a cancel flag. The status tells `MemoryLimit`, `Timeout` and
  `Cancelled` apart. A conversion that fails after the limiter refused a memory grow is `MemoryLimit`, whether the
  guest trapped or reported the failure itself: anydoc reports a failed allocation while decompressing a part as
  `Malformed` ("out of memory").
- Managed: `LibraryImport`, a `SafeHandle` per session, the ABI version checked on first load, `AnyDocLimits`,
  `AnyDocException` with a stable `Code`, cancellation through `CancellationToken.Register` → `session_cancel`.

### D7. Dedicated threads, two queues

- N dedicated threads (not thread-pool threads) read two channels; a free thread takes the interactive channel
  first, except on every fourth job the threads take, which tries the background channel first (below). Callers
  enqueue and `await` the result, so a request thread goes back to the pool while it waits.
- Why not a `SemaphoreSlim` around a call on a pool thread: the pool keeps about one thread per core ready and
  adds more at about one or two a second; N pool threads blocked for seconds of CPU, next to the 20 vectorization
  threads and every request of the monolith, can exhaust it. Dedicated threads leave the pool to requests and are
  the concurrency cap themselves.
- Priority: chat attachments are interactive, vectorization is background. Without it a chat attachment waits
  behind up to 20 queued vectorization jobs. The priority is fixed when the extractor is built, not passed per
  call: the built-in extractor is registered once per `ExtractionPriority` as a keyed service over the one pool,
  and a consumer takes its own with `[FromKeyedServices]` (attachments the interactive one, the vectorization
  strategies the background one). One pool keeps the cap of N sessions and lets each queue use the threads the
  other leaves free; two pools would add their sizes and keep the interactive threads idle most of the time.
- No strict priority (review round 3, R12): with it a background job waited as long as interactive jobs kept
  arriving. The threads count the jobs they take, all together, and every fourth one (`BackgroundEvery`, a
  constant, not a setting) tries the background channel first, so while both channels wait a background job is
  passed over at most three times in a row
  (`TextExtractionPoolTests.cs::RunAsync_BothQueuesWaiting_EveryFourthJobTakenIsABackgroundOne`). A thread that
  finds the channel it tries first empty takes from the other one, so no thread idles while a job waits. The
  count is an `int` that wraps around; 2^32 is a multiple of 4, so the wrap keeps every fourth job.
- No queue-wait timeout: a waiting request is cancelled by `RequestAborted`, a background job by its task's
  token; a cancelled queued job ends its task at once and is skipped by the thread that reaches it, a running one
  gets its token cancelled and ends its task when the work returns.
- The threads only parse (review R3). A document is read before it is queued, asynchronously, on the caller's
  side (D9): a storage that answers slowly or not at all takes no parsing thread, and the read ends with the
  caller's token. Reading on the parsing thread, as the first version did, put a synchronous `Stream.Read`
  outside the token and the time limit, so one stalled S3 or WebDAV stream held a thread for good.
- A turn per document (`TextExtractionPool.EnterAsync`, which runs the extraction it is given, hands it an
  `ExtractionTurn` as the only public way to the threads, in the queue of the same priority, and gives the turn
  back when the extraction ends): as many documents per priority as the pool has threads are read, wait for a
  thread or are parsed at once; a further one waits for its turn under its token, with no
  sandbox and with its stream not opened yet (D8). The cap exists because a document read ahead of the queue
  holds a sandbox with its content, and up to 20 vectorization jobs can ask at once. It is per priority: with one
  cap for both, a chat attachment would wait for its turn behind the vectorization jobs and the two queues would
  decide nothing.
- Disposing the pool waits for the threads 10 seconds in all, not 10 seconds for each
  (`TextExtractionPoolTests.cs::Dispose_JobsThatDoNotStop_WaitsForAllTheThreadsTogether`).
- N is set explicitly, 3 by default, not derived from `ProcessorCount`: the memory of N parses (Risks) then does not
  grow with the cores of the host, and in a container or the monolith the processor count does not say what share
  of the CPU parsing may take. The default of 3 is the decision of the branch's author, MaksimChegulov (it was 2,
  then 5 in review round 3): a parse loads the CPU, and more threads than the container has cores do not make it
  faster. N is per process: in the microservices AI.Server and AI.Worker each have a pool of their own, in the
  monolith there is one. An administrator sets another value with `files:textExtraction:threads` (1..16).

### D8. Extractor interface

`ITextExtractor.ExtractAsync(DocumentContent document, CancellationToken cancellationToken)`, where
`DocumentContent(Func<CancellationToken, Task<Stream>> Open, long Length, string Extension)` holds the way to
open the document's stream, its size and the extension of its file name. The reader opens the stream when it is
about to read and disposes it; the callers (`AttachmentsStorageService`, `VectorizationTask`) pass
`fileDao.GetFileStreamAsync` and open nothing themselves, so a document that waits for its turn (D7) keeps no
storage connection open. `IFileDao.GetFileStreamAsync` takes no token: the opening itself is not cancelled. `ITextExtractor` and `DocumentTextExtractor` are keyed by `ExtractionPriority`
(D7); with OpenSearch configured both keys give the one OpenSearch extractor, which ignores the extension and
passes the token to its request.

### D9. Built-in extractor

- `Length` over `maxInputBytes` → `null` before the stream is opened; a stream that yields more or less than
  `Length` → `null`.
- Markdown longer than `MaxOutputBytes` (64 MiB of UTF-8) → `null` and one warning with its length, before it is
  decoded (D12).
- With its turn (D7) the document gets its sandbox and is read into the sandbox's input buffer with
  `ReadAsync`, 81920 bytes at most per read: a stream that implements only the array overload is asked for an
  array of the size of the read, which must not be the size of the document
  (`BuiltinTextExtractorTests.cs::ExtractAsync_DocumentLargerThanOneRead_AsksTheStreamFor81920BytesAtMost`).
- `Length` 0 is a size the storage did not report: a Google Docs document, which the portal downloads as an
  export, and a Box, OneDrive or WebDAV file without a size get `ContentLength` 0. Such a stream is read into
  a managed buffer of at most `maxInputBytes` + 1 bytes, whose capacity stops there as well
  (`StreamExtensionsTests.cs::ReadAtMostAsync_StreamOverTheLimit_KeepsTheBufferAtTheLimitAndOneByteMore`): one
  byte over → `null` and a warning, otherwise the input is allocated at the length read. A stale size above 0 still gives `null` (the first line).
- A read that brings no byte for 30 seconds (`IdleTimeoutStream`), or a document that has not arrived whole
  within `TextExtractionSettings.ReadTimeout` of its turn, its opening included (5 minutes, not configurable;
  `TextExtractionSettingsTests.cs::EmptySection_GivesTheDefaultsWithoutAWarning`), ends the extraction with a
  `TimeoutException`: the extractor failed, the document is not at fault, so it is not `null`. A large file over
  a slow connection is read whole only when it arrives within those 5 minutes
  (`BuiltinTextExtractorTests.cs::ExtractAsync_StorageSendsAByteAtATime_ThrowsTimeoutAfterTheReadTimeoutAndClosesTheStream`).
  Both limits work through the read's cancellation token, so a stream that does not watch the token is not
  interrupted while it reads; an opening that does not watch it is left to finish outside the turn
  (`BuiltinTextExtractorTests.cs::ExtractAsync_StorageIgnoringTheTokenNeverOpensTheDocument_ThrowsTimeoutAfterTheReadTimeoutAndGivesTheTurnToTheNext`).
  Without them, as many stalled streams as the pool has threads would keep the turns of their priority for good.
  Both limits and the opening live in `DocumentContent.ReadAsync` (`ASC.Files.Core.Text`), which the plain-text path
  of D10 reads through too.
- Error mapping, keeping the `null` / throw contract: `Unsupported`, `Malformed`, `Encrypted`, `MissingPart`, `Io`,
  `NeedsOcr`, `ResourceLimit`, `MemoryLimit`, `Timeout`, `Internal` → `null` and one warning with the code (the
  document is at fault); `InvalidArgument` → throw. `Io` threw until review round 3 (R8): the input lies in the
  sandbox's memory and no storage is read there, so `Io` comes from the document, a PDF stream with a PNG predictor
  whose rows end early (`BuiltinTextExtractorTests.cs::ExtractAsync_PdfWhoseCrossReferenceStreamEndsBeforeItsRows_ReturnsNoTextAndOneWarningWithIo`);
  `Cancelled` → `OperationCanceledException`. A sandbox that cannot be created — a native library that does
  not load or implements another ABI version, `anydoc_init` failing (`ModuleLoad`: the CPU or the build cannot
  run the embedded module), limits the session refuses — fails every document alike, since the binding keeps the
  failure of its first load for the life of the process (`LibraryTests.cs::Lazy_ExecutionAndPublication_RethrowsTheFirstFailureWithoutRunningTheFactoryAgain`)
  and the limits come from the settings. `BuiltinTextExtractor` throws it as `TextExtractionUnavailableException`
  (`ASC.Core.Common.AI`), not as the `InvalidOperationException` of the ABI check, which the API handler reads
  as 403, and logs the cause as an error the first time and then at most once a minute per priority
  (`BuiltinTextExtractorTests.cs::ExtractAsync_SandboxThatCannotBeCreated_ThrowsUnavailableForEveryDocumentAndLogsTheCauseOnce`).
  The API answers it 503 with a fixed text and without a critical log per request
  (`CustomExceptionHandlerTextExtractionTests.cs::TextExtractionUnavailable_Returns503WithoutTheCauseAndIsNotCritical`);
  `VectorizationTask` marks the file `Failed` without logging the error again.
- `maxInputBytes` is the extractor's own resource guard, separate from `ai:vectorization:maxContentLengthBytes`,
  which decides what a Knowledge room admits.

### D10. One entry point and the plain-text path

- `DocumentTextExtractor` is what both callers use; `ITextExtractor` becomes its backend. Attachments switch to
  it; `.json` joins `.txt`, `.csv` and `.md` on its plain-text path (the built-in extractor reads none of them).
- History: the plain-text path came with the `TextProcessor` refactoring (`52640be769`), attachments later
  (`75703cf116`) called `ITextExtractor` directly; no reason was recorded for the difference.
- The plain-text path reads UTF-8 with BOM detection (UTF-16 and UTF-32 with a BOM decode correctly).
- Binary check: the first 8192 decoded characters are searched for U+0000-U+0008, U+000E-U+0019 and
  U+001C-U+001F; one hit → `null`. Allowed: tab, LF, VT (CSV exports with line breaks in cells), FF, CR, Ctrl-Z
  (DOS end of file), ESC (ANSI colours in logs). Checked on decoded text, not bytes, so UTF-16 text with a BOM
  passes. A prefix, not the whole file: binary formats show their signature and NUL bytes at the start, and one
  stray control character deep in a large log would otherwise refuse the file. The check runs before the rest
  of the file is decoded; its bytes are read first, within the size limit below.
- Size limit: a plain-text file is held to `maxInputBytes` (D12) whichever extractor the process has. `Length`
  over it → `null` and a warning before the stream is opened; otherwise the stream is read into a managed buffer
  of at most `maxInputBytes` + 1 bytes (`StreamExtensions.ReadAtMostAsync`, as in D9), and one byte over →
  `null` and a warning, also when the storage reported no size or a smaller one. The first version of the path
  read the file whole, with no limit, on the request thread of an attachment (review R2).
- Read deadline: the plain-text path opens and reads the file through `DocumentContent.ReadAsync`, as the built-in
  extractor does (D9): a read that brings no byte for 30 seconds, or a file not read within
  `TextExtractionSettings.ReadTimeout` (5 minutes) of the call, its opening included, ends it with a
  `TimeoutException`, with either extractor. Before, it read under the caller's token only, so a `.txt` attachment on
  a storage that stopped answering held the request until the client went away (review round 3, R9).
  `DocumentTextExtractorTests.cs::ExtractAsync_PlainTextStorageSendsNothing_ThrowsTimeoutAfterTheReadTimeoutAndClosesTheStream`,
  `ExtractAsync_PlainTextStorageIgnoringTheTokenNeverOpensTheFile_ThrowsTimeoutAfterTheReadTimeout`. The CSV and JSON
  strategies of vectorization read the stream themselves and are not held to it; what a Knowledge room admits
  is bounded by `ai:vectorization:maxContentLengthBytes`.
- Reads at once: a plain-text file is read and decoded with one of `files:textExtraction:threads` places of its
  priority, whichever extractor the process has; a further one waits under its token, its stream not opened and
  its read deadline not started
  (`DocumentTextExtractorTests.cs::ExtractAsync_MorePlainTextFilesThanReads_OpensTheNextOneWhenAReadEnds`,
  `TextExtractorRegistrationTests.cs::AddTextExtractor_DocumentTextExtractor_ReadsAsManyPlainTextFilesPerPriorityAsThreads`).
  The places are a semaphore of `DocumentTextExtractor`, not turns of the pool (D7): a text file needs no parsing
  thread and would wait behind parses of up to `timeout` each. As with the turns, storages that send slowly keep
  their places until the read deadline, and the other text files of that priority wait meanwhile.
- Why the check exists: "Creating chat attachments" refuses archive bytes under a text name
  (`SaveFile_ZipMagicBytesUnderATxtName_AreRefused`); OpenSearch did that by failing to parse them, the plain-text
  path would otherwise store them as text.
- A binary file under a text name is not handed to the backend: a renamed `.docx` now answers 400. Re-reading
  the stream for that rare case is not worth it.
- Windows-1251 without BOM decodes with U+FFFD: a known limitation (Non-Goals).

### D11. Markdown strategy

`MarkdownDocumentProcessingStrategy` throws `InvalidDataException` on `null`, as the Generic strategy does; an
empty text still yields no chunks. Otherwise a binary `.md` would end `Completed` with no chunks.

### D12. Configuration

Section `files:textExtraction`, read by the built-in extractor and, for `maxInputBytes`, by the plain-text path
(D10), through `ConfigurationValueExtensions` with bounds: `threads` (default 3, 1..16),
`maxMemoryBytes` (512 MiB, 64 MiB..1 GiB), `timeout` (60 s, 1..600 s), `maxInputBytes` (64 MiB, 1 MiB..half of `maxMemoryBytes`, the default lowered to that half when it is smaller:
the document is held in the sandbox's memory beside its parse). An
unreadable value falls back to the default and an out-of-range one to the nearest bound, each with a warning;
neither stops the host.

The Markdown is a range of the sandbox's memory (`State::convert` in `anydoc-host` `session.rs`), so `maxMemoryBytes` bounds
it, and it is read into one .NET string. Its own limit is `TextExtractionSettings.MaxOutputBytes`, 64 MiB of UTF-8,
not configurable: `BuiltinTextExtractor` asks the session for the length (`AnyDocSession.GetOutputLength`) and
decodes nothing longer; such a document gives `null` and one warning with the length, as a document over a limit
of the sandbox does (D9). The limit is not derived from `maxInputBytes`: a small compressed document can give far
more Markdown than its size, a large one little. 64 MiB keeps the output string at 128 MiB at most and bounds what
the vectorization holds and sends for embedding per file.

The upper bound of `maxMemoryBytes` was 4 GiB, the most a 32-bit wasm memory holds; review R2 lowered it to 1 GiB
and review round 3 (R4) to 768 MiB, while no limit of its own held the Markdown. Markdown of 2 GiB or more failed
`checked((int)length)` in `NativeMethods.ReadUtf8` with an `OverflowException` that no fault code covers: a 500 for
an attachment. Markdown of more than 0x3FFFFFDF characters is longer than the longest .NET string (checked by hand
on .NET 11.0.1: 0x3FFFFFDF characters allocate, 0x3FFFFFE0 throw `OutOfMemoryException`; not a test, it needs
2 GiB per run), and the 1 GiB bound was 33 characters above that limit. With `MaxOutputBytes` the string is held
far below both, so the bound is 1 GiB again: like the heap of a forked parser JVM in Apache Tika, the memory of a
parse is a budget the administrator sets per thread, and the process may hold `threads` × `maxMemoryBytes` for the
sandboxes. `maxInputBytes`, at most half of `maxMemoryBytes`, is then at most 512 MiB, within the `int` length of
`AnyDocSession.GetInputMemory`.

### D13. Existing data

Stored drafts keep their text and vectorized files keep their chunks; nothing is rewritten. A file is extracted
by the new path only when it is attached or vectorized again.

## Risks / Trade-offs

- [A bug in Wasmtime or our host crashes the process] → small host surface, `catch_unwind` on every extern
  function, host tests with bombs, timeouts and cancellation; a switch to a child process stays confined to the
  package (D2).
- [Wasm is too slow on large PDF or XLSX files] → task 3.8 benchmarks native against wasm on large samples,
  with and without `simd128` and the x86-64-v2 level, before the server work starts.
- [A server CPU without x86-64-v2] → none in practice: .NET 11 itself requires x86-64-v2 on x64 and does not
  start without it ("Minimum hardware requirements updated", .NET 11 breaking changes), so the level cuts no host
  that runs the server. `ModuleLoad` stays the guard if the level is ever raised above what .NET requires: the
  built-in extraction throws `TextExtractionUnavailableException`, its log names the cause, and the rest of the
  service keeps running (D6, D9).
- [Wasmtime does not build under zigbuild] → task 1.3 checks it first; docker with an old base image is the
  fallback.
- [Memory: N parallel parses] → worst case ≈ N × (`maxMemoryBytes` + the output string) for the parses, plus
  N × `maxInputBytes` for the documents that are read or wait for a thread, whose sandboxes hold only the input
  (2N documents have a turn, N per priority, and N threads parse), plus the managed buffer of each document of
  unknown size, up to `maxInputBytes` + 1 bytes, held while it is read and copied into its sandbox (D9). The
  output string is UTF-16 decoded from at most `MaxOutputBytes` (64 MiB) of Markdown, so it takes at most 128 MiB
  while the sandbox still holds the Markdown (`AnyDocSession.ReadOutput`, D12). With the default limits of
  `TextExtractionSettings` (`maxMemoryBytes` 512 MiB, `maxInputBytes` 64 MiB) all the terms come to about
  N × (512 + 128 + 64 + 64) MiB: a parse, its output string, a document that waits in its sandbox and the buffer
  of a document of unknown size. That is about 3 × 768 MiB = 2304 MiB (2.25 GiB) with the default 3 threads and
  about 16 × 768 MiB = 12 GiB with 16. At the upper bounds (16 threads, `maxMemoryBytes` 1 GiB, `maxInputBytes`
  512 MiB) the terms come to 16 × (1024 + 128 + 512 + 512) MiB = 16 × 2176 MiB = 34 GiB. The sandboxes alone,
  without the output strings and the buffers, come to 3 × (512 + 64) MiB = 1728 MiB with the defaults,
  16 × (512 + 64) MiB = 9 GiB with 16 threads and 16 × (1024 + 512) MiB = 24 GiB at the upper bounds. N is per
  process: in the microservices AI.Server and AI.Worker each hold such a pool, the monolith one. The threads
  setting is the knob.
- [Memory: the text of a vectorized file outside the pool] → `GenericDocumentProcessingStrategy` holds the whole
  text of a file, from the built-in extractor at most `MaxOutputBytes` of Markdown, while
  `TextChunkingHelper.Split` cuts it into chunks, after the parse has given its thread back; the threads setting
  does not bound how many such texts are held at once.
- [Memory: plain-text files are read outside the pool] → each holds at most `maxInputBytes` + 1 bytes and the
  text decoded from them, and while its buffer grows also the smaller one it outgrows. As many are read at once per
  priority as the threads setting says (D10): with the defaults 3 × (64 + 128) MiB = 576 MiB per priority, for ASCII
  text, whose string takes twice its bytes (CODE-ONLY, arithmetic, not measured). The places do not bound the
  strings already read: an attachment request keeps the texts of all its files until they are stored and answered,
  a vectorization job its text until it is cut into chunks. The CSV and JSON strategies of vectorization read the
  stream themselves, bounded by the vectorization queue only.
- [False positives of the binary check] → prefix of 8192 characters and an allow-list of the control characters
  real text files carry.
- [Windows-1251 CSV attachments now come back garbled, SaaS included] → accepted (Non-Goals); a charset
  detector is a later change for both paths.
- [A vectorization job waits in the extraction queue past its 3-minute heartbeat timeout
  (`VectorizationTask.Timeout`)] → the heartbeat pulses on a timer of its own and keeps running (task 7.7).
- [The queue's cleaner cancels a running task not published for `TimeUntilUnregisterInSeconds` (60 s by default,
  10 minutes for the queue of `VectorizationTask`, `AiWorkerServiceExtensions`);
  `VectorizationTask` publishes only after a batch of embeddings, so a wait in the extraction queue plus a parse
  longer than that ends the task] → the 10 minutes make it rarer, they do not exclude it: the wait for a turn has
  no limit. The risk is pre-existing and stays open: the queue does not renew the lease of a task it runs, a running
  task answers for its own publications (decided 2026-12-25). What would close it is `VectorizationTask` calling
  `PublishChanges` itself while it waits for the extraction and the parse; this change does not do it (tasks.md,
  Workflow follow-up). Before the branch (`d5d515f748`) `OpenSearchTextExtractor.ExtractAsync`
  sent `_simulate` with `CancellationToken.None`, so a task waited for OpenSearch's answer, however long, and
  `VectorizationTask` already called `PublishChanges` only after its first batch of embeddings. The lease is renewed
  only by `PublishChanges`.
- [.NET turns the CET shadow stack on for Linux as well] → Linux would then crash on a guest trap as Windows did;
  the bomb test of 5.3 crashes the test process when it happens, so 5.3 runs on `linux-x64` with each .NET update,
  and the fix is the target condition of the trap mode in the engine settings (D6).
- [A committed nupkg with four native libraries grows the repository] → one package per anydoc or ABI update;
  size checked when it is built. The CPU-trap libraries are 28.3 MB on `linux-x64` and 23.7 MB on `osx-arm64`;
  the `win-x64` one with code-checked traps is 41.7 MB (26.8 MB with CPU traps; 14.0 and 9.5 MB deflated).

## Migration Plan

- No data migration. Installations with OpenSearch configured keep the OpenSearch extractor; installations
  without it get the built-in one on upgrade.
- Rollback: revert the package reference and DI registration; nothing is stored in a new form.
