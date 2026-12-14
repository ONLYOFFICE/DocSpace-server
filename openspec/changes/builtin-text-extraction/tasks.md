# Tasks

Each task names the decision of design.md it implements (D1-D13). The Rust work (groups 1-6) lives in
`thirdparty/anydoc/` and is built outside the server build; the server work (groups 7-9) starts once the package
of group 6 is in `.nuget/packages`.

## 1. Rust workspace

- [ ] 1.1 Create `thirdparty/anydoc/` as a Cargo workspace with crates `anydoc-abi`, `anydoc-guest`, `anydoc-host` and `xtask`, a `rust-toolchain.toml` pinning the toolchain and the targets `wasm32-wasip1`, `x86_64-pc-windows-msvc`, `x86_64-unknown-linux-gnu`, `aarch64-unknown-linux-gnu`, `aarch64-apple-darwin`, and a `.gitignore` for `target/`; verify `cargo check --workspace` passes and `Cargo.lock` is committed (D4)
- [ ] 1.2 Add `anydoc = "=0.2.5"` to the guest and the pinned `wasmtime` and `wasmtime-wasi` versions to the host; verify `cargo tree` shows exactly those versions (D4)
- [ ] 1.3 Smoke-check the toolchain before writing code: build an empty `anydoc-host` cdylib that links `wasmtime` with `cargo zigbuild --release --target x86_64-unknown-linux-gnu.2.28` and `--target aarch64-unknown-linux-gnu.2.28` on the Linux amd64 machine; verify both `.so` files load (`ldd`/`objdump -T` show no glibc symbol newer than the target). If zigbuild fails, record the error here and switch 4.2 to a docker image with an old glibc (D4)
- [ ] 1.4 `anydoc-abi`: the status codes (one per `ConvertError` variant, plus `MemoryLimit`, `Timeout`, `Cancelled`, `Internal`, `InvalidArgument`) as a `#[repr(i32)]` enum and the `ABI_VERSION` constant; verify a unit test pins every numeric value, since the managed side mirrors them (D6)

## 2. Guest (`anydoc-guest`, `wasm32-wasip1`)

- [ ] 2.1 Export `alloc_input(len) -> ptr`: one input buffer per instance, a second call or a length over the remaining memory returns a null pointer; verify with native `cargo test` of the guest logic (D5, D6)
- [ ] 2.2 Export `convert(ext_ptr, ext_len) -> status`: format by `Format::from_bytes`, then `Format::from_extension` of the passed extension without the dot, then `Unsupported`; run `to_markdown_bytes`; keep the Markdown and the error message in guest memory; verify native tests for a docx, a `.dotx` (detected by content, unknown to `from_extension`), bytes with no signature under `csv`, and garbage under `txt` (`Unsupported`) (D5)
- [ ] 2.3 Export the output and the error message as pointer + length; map every `ConvertError` variant to its `anydoc-abi` code; verify a native test per variant that anydoc can be made to return (D5, D6)
- [ ] 2.4 Build the guest for `wasm32-wasip1` and check its imports: verify `wasm-tools print` (or `wasm-objdump -x`) lists only `wasi_snapshot_preview1` imports (D5)

## 3. Host (`anydoc-host`, C ABI)

- [ ] 3.1 A process-global `Engine` with epoch interruption and no compiler at runtime, loading the embedded precompiled module with `Module::deserialize`; one epoch ticker thread incrementing every 10 ms; verify a test that two threads converting at once share the engine and both succeed (D6)
- [ ] 3.2 Session API: `anydoc_abi_version`, `anydoc_session_create(limits)`, `anydoc_session_input(h, len) -> ptr`, `anydoc_session_convert(h, ext_ptr, ext_len)`, `anydoc_session_output(h, &ptr, &len)`, `anydoc_session_error(h, &ptr, &len)`, `anydoc_session_free(h)`; a fresh `Store` and instance per session with an empty WASI context (no preopens, env or args); document pointer lifetimes in a C header comment; verify a Rust integration test converting a real docx through the C functions (D5, D6)
- [ ] 3.3 Limits: `StoreLimits` with memory = `max_memory_bytes`, one instance, bounded tables; epoch deadline from `timeout`; verify tests: a decompression bomb ends `MemoryLimit`, an endless conversion (a test-only guest export or a crafted file) ends `Timeout` within timeout + 50 ms (D6)
- [ ] 3.4 `anydoc_session_cancel(h)`, callable from any thread while `convert` runs, sets a flag and forces the epoch deadline; the status is `Cancelled`, not `Timeout`; verify a test cancelling from a second thread (D6)
- [ ] 3.5 Wrap every extern function in `catch_unwind`, map a trap to `Internal`, and make every function safe on a null or freed handle (returns `InvalidArgument`); verify tests for a guest panic, a null handle, and double `free` (D6)
- [ ] 3.6 Embed the module: `build.rs` of the host builds the guest, precompiles it with `Engine::precompile_module` for the crate's target triple and embeds it with `include_bytes!`; verify a cross build for another triple embeds a module that `Module::deserialize` accepts on that target (D4, D6)
- [ ] 3.7 Host test corpus in `thirdparty/anydoc/testdata/`: one sample per extension of `ai:vectorization:supportedFormats` that is not plain text (`.docx .docm .dotx .dotm .xlsx .xlsm .xltx .xltm .xlam .ppt .pps .pot .pptx .pptm .ppsx .ppsm .pdf`), a blank docx and pdf, a damaged docx and pdf, a bomb, an encrypted docx; verify every sample converts with the expected status (D5)
- [ ] 3.8 Benchmark native anydoc against the wasm host on the three largest samples plus a 30 MiB PDF and a 30 MiB XLSX; record the times in `thirdparty/anydoc/README.md`; if wasm is more than 5x slower or over 10 s on any of them, stop and bring the numbers back before group 7 (D2)

## 4. Build tool and native builds

- [ ] 4.1 `cargo xtask build-native --rid <rid>` for `win-x64`, `linux-x64`, `linux-arm64`, `osx-arm64`: builds the host for the RID's triple (zigbuild with the glibc suffix for Linux) and copies the library to `src/ASC.AnyDoc/runtimes/<rid>/native/`; verify it on each machine and that an unknown RID fails with a message (D4)
- [ ] 4.2 Settle the glibc baseline: the lowest of what .NET 11 requires on Linux and what the deb/rpm targets and docker base images of `../buildtools` run; put it into the xtask's Linux triples and the README; verify `objdump -T` of both Linux libraries shows no newer glibc symbol (D4)
- [ ] 4.3 `thirdparty/anydoc/README.md`: prerequisites (Rust toolchain, `cargo-zigbuild`, zig), the commands per machine, how to update anydoc or Wasmtime, the release steps of group 6; verify by following it on a clean checkout of one machine (D4)

## 5. Managed binding (`ASC.AnyDoc`)

- [ ] 5.1 Project `thirdparty/anydoc/src/ASC.AnyDoc` (net11.0, outside every server solution): `LibraryImport` declarations, `AnyDocErrorCode` mirroring `anydoc-abi`, `AnyDocException(Code)`, `AnyDocLimits(MaxMemoryBytes, Timeout)`, a `SafeHandle` per session, an ABI version check on first load that throws a clear error on mismatch; verify it builds without warnings (D6)
- [ ] 5.2 `AnyDocSession` API: `Create(limits)`, `GetInputSpan(int length)`, `Convert(string extension, CancellationToken)` (registers `session_cancel`), `ReadOutput() -> string` decoding UTF-8 straight from guest memory, `Dispose`; verify no managed array of the input size is allocated (`GC.GetAllocatedBytesForCurrentThread` around a 10 MiB conversion stays well below 10 MiB plus the output string) (D6)
- [ ] 5.3 xUnit project `thirdparty/anydoc/tests/ASC.AnyDoc.Tests` over the corpus of 3.7: every sample, `MemoryLimit`, `Timeout`, `Cancelled`, the ABI check, disposal twice, parallel sessions; verify `dotnet test` passes on `win-x64`, `linux-x64` and `osx-arm64` against the native libraries of group 4 (D6)
- [ ] 5.4 Package metadata: id `ASC.AnyDoc`, version `1.0.0`, MIT notice of anydoc and Apache-2.0 notice of Wasmtime in the package, `runtimes/*` included, native `.pdb` excluded; verify `dotnet pack` output lists the managed assembly and four native libraries (D4)

## 6. Package release

- [ ] 6.1 Collect the four `runtimes/<rid>/native/` libraries from the three machines, run `dotnet pack`, and run 5.3 once more against the packed package on `linux-x64`; verify the package size and record it in the README (D4)
- [ ] 6.2 Put `ASC.AnyDoc.1.0.0.nupkg` into `.nuget/packages`, add `ASC.AnyDoc` to the local source of `packageSourceMapping` in `nuget.config`, pin it in `Directory.Packages.props`; delete the prototype `FireCrawl.AnyDoc.*.nupkg` files from the working tree; verify `dotnet restore ASC.Web.slnx` resolves it from the local folder (D4)

## 7. Server: built-in extraction

- [ ] 7.1 Change `ITextExtractor.ExtractAsync` to `(Stream content, long contentLength, string fileExtension, ExtractionPriority priority, CancellationToken cancellationToken)`; adapt `OpenSearchTextExtractor` (token passed to the request) and the test fakes `FixedTextExtractor` (`TextProcessorNoTextTests.cs`) and the `FakeTextExtractor` classes of `Csv`, `Json` and `MarkdownDocumentProcessingStrategyTests.cs`; verify `OpenSearchTextExtractorTests` and `TextProcessorNoTextTests` pass unchanged in what they assert (D8)
- [ ] 7.2 Settings class for section `files:textExtraction` read through `ConfigurationValueExtensions`: `threads` (default `max(1, cores/2)`, 1..cores), `maxMemoryBytes` (512 MiB, 64 MiB..4 GiB), `timeout` (60 s, 1..600 s), `maxInputBytes` (64 MiB, 1 MiB..1 GiB); verify unit tests for each default, each bound and an out-of-range value falling back with a warning (D12)
- [ ] 7.3 Extraction thread pool: N dedicated threads, an interactive and a background channel, a free thread takes the interactive one first; `await`able result; a cancelled queued job is removed, a running one is cancelled through the session; graceful stop on host shutdown; verify unit tests: at most N jobs run at once, an interactive job queued after background jobs starts first, cancellation in the queue and while running, shutdown with queued jobs (D7)
- [ ] 7.4 `BuiltinTextExtractor`: `contentLength` over `maxInputBytes` → `null` before reading; copy the stream in chunks into `GetInputSpan`, a stream longer than `contentLength` → `null`; error mapping of D9 with one warning carrying the code; run on the pool of 7.3; verify unit tests in `ASC.Core.Common.Tests` against the real package: the contract of `OpenSearchTextExtractorTests` (damaged docx and pdf → `null` and one warning, blank docx and pdf → `""`, docx with text → its text), one sample per non-plain extension of `supportedFormats`, a bomb → `null`, a timeout → `null`, exactly `maxInputBytes` → text, one byte over → `null`, a stream longer than declared → `null`, cancellation → `OperationCanceledException` (D9)
- [ ] 7.5 DI: register `OpenSearchTextExtractor` when `elastic:Scheme`, `elastic:Host` and `elastic:Port` are set, `BuiltinTextExtractor` and its pool otherwise, decided once at startup; verify unit tests resolving `ITextExtractor` from a container built with and without those keys (D3)
- [ ] 7.6 Pass a `CancellationToken` through `VectorizationTask.DoJob` → `TextProcessor.ProcessAsync` → strategies → `DocumentTextExtractor` → `ITextExtractor` with `ExtractionPriority.Background`; verify existing `products/ASC.Files/Tests/Tests/09_Text/*` and `TextProcessorNoTextTests` pass (D7, D8)
- [ ] 7.7 Check the vectorization heartbeat (`VectorizationTask.Timeout`, `PulseInterval`): find whether the pulse is published while `DoJob` waits in the extraction queue; if it is not, publish it while waiting; verify with a unit test of a job that waits longer than `PulseInterval` (design.md Risks)
- [ ] 7.8 Verify the native library reaches every delivery: `dotnet publish` of `ASC.Monolith` for `linux-x64` and `linux-arm64` (framework-dependent, as the buildtools Dockerfile does) and of the AI service for `win-x64` contain `runtimes/<rid>/native/` with the library; `buildtools/install/common/packages-build.sh` keeps those folders (D4)

## 8. Server: one entry point and the plain-text path

- [ ] 8.1 `DocumentTextExtractor`: add `.json` to the plain-text path; take `ExtractionPriority` and `CancellationToken` and pass them on; verify the existing strategy tests pass (D10)
- [ ] 8.2 Binary check on the plain-text path: decode UTF-8 with BOM detection, search the first 8192 characters for U+0000-U+0008, U+000E-U+0019, U+001C-U+001F with `SearchValues<char>`, one hit → `null`, decided before the rest is read; verify unit tests: ZIP signature under `.txt` → `null`; a control character at index 8191 → `null` and at index 8192 → text; tab, LF, VT, FF, CR, U+001A and U+001B → text; UTF-16 LE and BE with BOM → text; Windows-1251 bytes → text with U+FFFD (D10)
- [ ] 8.3 `AttachmentsStorageService.BuildParamAsync` calls `DocumentTextExtractor` with the file's extension, `ExtractionPriority.Interactive` and the request's `RequestAborted` token instead of `ITextExtractor`; verify `AttachmentComposerRuleTests.cs::SaveFile_ZipMagicBytesUnderATxtName_AreRefused` and `AttachmentStoredFileTests.cs::SaveFile_StoredFileThePortalCannotReadAsText_IsRefused`, `SaveFile_RealDocxIsExtractedAndAnEmptyOneIsRefused`, `SaveFile_PathIsTheDocSpaceFileId_AndTheServerExtractsTheTextItself` still pass (D10)
- [ ] 8.4 `MarkdownDocumentProcessingStrategy` throws `InvalidDataException` on `null`, keeps no chunks for an empty text; verify a new `TextProcessorNoTextTests` case for a `.md` the extractor returns `null` for, and that `ProcessAsync_PlainTextFileWithoutText_ReturnsNoChunk` still passes (D11)
- [ ] 8.5 Unit test for the modified "Vectorization of knowledge" scenario "Binary bytes under a text name": in `TextProcessorNoTextTests`, a `.txt` and a `.md` with a control character in the first 8192 characters throw `InvalidDataException`, a `.csv` and a `.json` with the same bytes do not reach the check (D10, D11)

## 9. Spec, verification and integration tests

- [ ] 9.1 Integration tests for "Text of chat attachments" in `products/ASC.AI/ASC.AI.Tests/Tests/AttachmentTests/` following `.claude/rules/tests.md`: UTF-8 text unchanged; Windows-1251 CSV → 200 with U+FFFD; ZIP signature under `.txt` and a renamed `.docx` under `.txt` → 400 with no draft stored; control character as the 8192nd character → 400 and as the 8193rd → 200; allowed control characters → 200; verify each is red before 8.2/8.3 where the behaviour changes (`prove-red.sh`) and green after
- [ ] 9.2 Update the integration tests that cite "Vectorization of knowledge" in `openspec/specs/ai-agents/verification.md`: re-run `SettingsAiDisabledTests.cs::StartVectorizationTask_AiDisabled_Returns403` and confirm the rows citing `TextProcessorNoTextTests.cs::ProcessAsync_DocumentTheExtractorCannotParse_Throws`, `ProcessAsync_DocumentWithText_ReturnsItsChunks`, `ProcessAsync_PlainTextFileWithText_ReturnsItsChunks`, `ProcessAsync_BlankDocument_ReturnsNoChunk`, `ProcessAsync_PlainTextFileWithoutText_ReturnsNoChunk` still hold after 7.1 and 8.4; verify the suite passes
- [ ] 9.3 `verification.md` rows for the change: "Text of chat attachments" → the tests of 9.1; "Built-in text extraction limits" → the unit tests of 7.4 and 7.5, with `AttachmentSaveFileTests.cs::SaveFile_FileWithNoText_IsRefused` for the 400 of a `null` text (decision: no AppHost stack without OpenSearch, so the built-in extractor is proven at extractor level); "Vectorization of knowledge" new scenario → 8.5 and `VectorizationTask.cs::DoJob` CODE-ONLY for `Failed`; every citation by name, `File.cs::Method`
- [ ] 9.4 Check `ASC.AI.Chat` (`common/ASC.AI.Chat/app/openapi.ts`, the descriptions of `aiAttachmentsSaveFile` and `aiAttachmentsSaveFilesMany`) for texts that describe extraction or refusals and update them to the new behaviour; verify the chat service's tests pass
- [ ] 9.5 Run `openspec validate --specs --no-interactive` and `openspec validate builtin-text-extraction --strict`; run `python -I -X utf8 .claude/skills/openspec-maintain/scripts/api_test_coverage.py --spec ai-agents` and confirm `aiAttachmentsSaveFile`, `aiAttachmentsSaveFilesMany` and `aiVectorizationStartTask` are each called by a test (the change adds no operationId); verify all pass
- [ ] 9.6 Batch check of `.claude/rules/fixing-findings.md` §6 and `scan.py --worktree --gate`; zero new build and analyzer warnings in `ASC.Web.slnx` and `ASC.Tests.slnx`; offer the `review-branch` hand-over check

## Workflow follow-up

- Archive the change after review with `openspec-archive-change`.
- A later change: an AppHost stack without OpenSearch to run the attachment suite against the built-in extractor.
- A later change: encoding detection on the plain-text path (Windows-1251 and other single-byte encodings).
