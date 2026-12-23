// Copyright (C) Ascensio System SIA, 2009-2026
//
// This program is a free software product. You can redistribute it and/or
// modify it under the terms of the GNU Affero General Public License (AGPL)
// version 3 as published by the Free Software Foundation, together with the
// additional terms provided in the LICENSE file.
//
// This program is distributed WITHOUT ANY WARRANTY, without even the implied
// warranty of MERCHANTABILITY or FITNESS FOR A PARTICULAR PURPOSE. For
// details, see the GNU AGPL at: https://www.gnu.org/licenses/agpl-3.0.html
//
// You can contact Ascensio System SIA by email at info@onlyoffice.com
// or by postal mail at 20A-6 Ernesta Birznieka-Upisha Street, Riga,
// LV-1050, Latvia, European Union.
//
// The interactive user interfaces in modified versions of the Program
// are required to display Appropriate Legal Notices in accordance with
// Section 5 of the GNU AGPL version 3.
//
// No trademark rights are granted under this License.
//
// All non-code elements of the Product, including illustrations,
// icon sets, and technical writing content, are licensed under the
// Creative Commons Attribution-ShareAlike 4.0 International License:
// https://creativecommons.org/licenses/by-sa/4.0/legalcode
//
// This license applies only to such non-code elements and does not
// modify or replace the licensing terms applicable to the Program's
// source code, which remains licensed under the GNU Affero General
// Public License v3.
//
// SPDX-License-Identifier: AGPL-3.0-only

use anydoc::{ConvertError, Format};
use anydoc_abi::{MAX_EXTENSION_LEN, Status};
use pdf_inspector::{
    DetectionConfig, MarkdownOptions, OCR_REASON_INVISIBLE_TEXT_LAYER, PdfError, PdfOptions,
};
use std::{mem, ptr};

// A region far larger than any real page, in PDF points: region extraction takes a rectangle, and the page
// sizes are unknown without parsing the document again.
const WHOLE_PAGE: [f32; 4] = [-1.0e6, -1.0e6, 1.0e6, 1.0e6];

const PAGE_MARKER_START: &str = "<!-- Page ";
const PAGE_MARKER_END: &str = " -->\n\n";

#[derive(Default)]
pub enum Guest {
    #[default]
    Empty,
    Loaded(Input),
    Finished(Result<String, Failure>),
}

impl Guest {
    pub fn alloc_input(&mut self, len: usize, extension_len: usize) -> *mut u8 {
        if !matches!(self, Self::Empty) {
            return ptr::null_mut();
        }

        let Some(mut input) = Input::allocate(len, extension_len) else {
            return ptr::null_mut();
        };

        let pointer = input.as_mut_ptr();
        *self = Self::Loaded(input);

        pointer
    }

    pub fn convert(&mut self) -> Status {
        if matches!(self, Self::Finished(_)) {
            return Status::InvalidArgument;
        }

        let outcome = match mem::take(self) {
            Self::Loaded(input) => run(&input),
            _ => Err(Failure::invalid_argument(
                "convert called before alloc_input",
            )),
        };

        let status = match &outcome {
            Ok(_) => Status::Ok,
            Err(failure) => failure.status,
        };

        *self = Self::Finished(outcome);
        status
    }

    pub fn output(&self) -> &[u8] {
        match self {
            Self::Finished(Ok(markdown)) => markdown.as_bytes(),
            _ => &[],
        }
    }

    pub fn error(&self) -> &[u8] {
        match self {
            Self::Finished(Err(failure)) => failure.message.as_bytes(),
            _ => &[],
        }
    }
}

pub struct Input {
    buffer: Vec<u8>,
    document_len: usize,
}

impl Input {
    fn allocate(document_len: usize, extension_len: usize) -> Option<Self> {
        if extension_len > MAX_EXTENSION_LEN {
            return None;
        }

        let len = document_len.checked_add(extension_len)?;

        let mut buffer = Vec::new();
        buffer.try_reserve_exact(len).ok()?;
        buffer.resize(len, 0);

        Some(Self {
            buffer,
            document_len,
        })
    }

    fn as_mut_ptr(&mut self) -> *mut u8 {
        self.buffer.as_mut_ptr()
    }

    fn document(&self) -> &[u8] {
        &self.buffer[..self.document_len]
    }

    fn extension(&self) -> &[u8] {
        &self.buffer[self.document_len..]
    }
}

pub struct Failure {
    status: Status,
    message: String,
}

impl Failure {
    fn invalid_argument(message: &str) -> Self {
        Self {
            status: Status::InvalidArgument,
            message: message.to_owned(),
        }
    }
}

impl From<ConvertError> for Failure {
    fn from(error: ConvertError) -> Self {
        Self {
            status: status_of(&error),
            message: error.to_string(),
        }
    }
}

fn status_of(error: &ConvertError) -> Status {
    match error {
        ConvertError::Unsupported(_) => Status::Unsupported,
        ConvertError::NeedsOcr { .. } => Status::NeedsOcr,
        ConvertError::Malformed { .. } => Status::Malformed,
        ConvertError::Encrypted => Status::Encrypted,
        ConvertError::ResourceLimit { .. } => Status::ResourceLimit,
        ConvertError::MissingPart { .. } => Status::MissingPart,
        ConvertError::Io(_) => Status::Io,
        _ => Status::Internal,
    }
}

fn run(input: &Input) -> Result<String, Failure> {
    let extension = str::from_utf8(input.extension())
        .map_err(|_| Failure::invalid_argument("the extension is not valid UTF-8"))?;

    #[cfg(feature = "test-hooks")]
    test_hooks::run(extension);

    let document = input.document();

    Ok(match detect(document, extension)? {
        Format::Pdf => pdf_to_markdown(document)?,
        format => anydoc::to_markdown_bytes(document, format)?,
    })
}

fn pdf_to_markdown(document: &[u8]) -> Result<String, ConvertError> {
    let options = PdfOptions::new()
        .detection(DetectionConfig {
            text_page_ratio_threshold: 0.0,
            ..DetectionConfig::default()
        })
        .markdown(MarkdownOptions {
            include_page_numbers: true,
            ..MarkdownOptions::default()
        });

    let result =
        pdf_inspector::process_pdf_mem_with_options(document, options).map_err(pdf_error)?;

    let Some(markdown) = result.markdown else {
        return Ok(String::new());
    };

    let pages: Vec<u32> = if has_text(&markdown) {
        let rendered = marked_pages(&markdown);
        result
            .ocr_reasons_by_page
            .iter()
            .filter(|page| {
                !rendered.contains(&page.page)
                    && page
                        .reasons
                        .iter()
                        .any(|reason| reason == OCR_REASON_INVISIBLE_TEXT_LAYER)
            })
            .map(|page| page.page)
            .collect()
    } else {
        (1..=result.page_count).collect()
    };

    let texts = pdf_page_texts(document, &pages)?;

    Ok(with_pages_in_order(&markdown, &texts))
}

fn pdf_page_texts(document: &[u8], pages: &[u32]) -> Result<Vec<(u32, String)>, ConvertError> {
    if pages.is_empty() {
        return Ok(Vec::new());
    }

    let whole_pages: Vec<_> = pages
        .iter()
        .filter_map(|page| page.checked_sub(1))
        .map(|index| (index, vec![WHOLE_PAGE]))
        .collect();

    if whole_pages.is_empty() {
        return Ok(Vec::new());
    }

    let pages =
        pdf_inspector::extract_text_in_regions_mem(document, &whole_pages).map_err(pdf_error)?;

    Ok(pages
        .iter()
        .map(|page| {
            let texts: Vec<String> = page
                .regions
                .iter()
                .map(|region| without_image_placeholders(&region.text))
                .filter(|text| has_text(text))
                .collect();

            (page.page + 1, texts.join("\n\n"))
        })
        .filter(|(_, text)| has_text(text))
        .collect())
}

fn with_pages_in_order(markdown: &str, pages: &[(u32, String)]) -> String {
    let added: usize = pages.iter().map(|(_, text)| text.len() + 4).sum();
    let mut output = String::with_capacity(markdown.len() + added);
    let mut pages = pages.iter().peekable();
    let mut rest = markdown;

    while let Some((start, end, page)) = next_page_marker(rest) {
        output.push_str(&rest[..start]);
        while let Some((_, text)) = pages.next_if(|(number, _)| *number < page) {
            push_block(&mut output, text);
        }
        rest = &rest[end..];
    }

    output.push_str(rest);
    for (_, text) in pages {
        push_block(&mut output, text);
    }

    output.truncate(output.trim_end().len());
    let leading = output.len() - output.trim_start().len();
    output.drain(..leading);

    output
}

fn marked_pages(markdown: &str) -> Vec<u32> {
    let mut pages = Vec::new();
    let mut rest = markdown;

    while let Some((_, end, page)) = next_page_marker(rest) {
        pages.push(page);
        rest = &rest[end..];
    }

    pages
}

fn next_page_marker(text: &str) -> Option<(usize, usize, u32)> {
    let mut from = 0;

    while let Some(found) = text[from..].find(PAGE_MARKER_START) {
        let start = from + found;
        let number = &text[start + PAGE_MARKER_START.len()..];
        let digits = number.bytes().take_while(u8::is_ascii_digit).count();

        if number[digits..].starts_with(PAGE_MARKER_END)
            && let Ok(page) = number[..digits].parse()
        {
            let end = start + PAGE_MARKER_START.len() + digits + PAGE_MARKER_END.len();
            return Some((start, end, page));
        }

        from = start + PAGE_MARKER_START.len();
    }

    None
}

fn push_block(output: &mut String, block: &str) {
    if !output.is_empty() {
        let newlines = output.len() - output.trim_end_matches('\n').len();
        output.push_str(&"\n\n"[newlines.min(2)..]);
    }

    output.push_str(block);
    output.push_str("\n\n");
}

fn without_image_placeholders(text: &str) -> String {
    let lines: Vec<&str> = text
        .lines()
        .filter(|line| !is_image_placeholder(line))
        .collect();

    lines.join("\n").trim().to_owned()
}

fn is_image_placeholder(line: &str) -> bool {
    let line = line.trim();
    line.starts_with("[Image: ") && line.ends_with(']')
}

fn has_text(markdown: &str) -> bool {
    !markdown.trim().is_empty()
}

fn pdf_error(error: PdfError) -> ConvertError {
    match error {
        PdfError::Encrypted => ConvertError::Encrypted,
        PdfError::Io(error) => ConvertError::Io(error),
        PdfError::NotAPdf(detail) => malformed(format!("not a PDF: {detail}")),
        PdfError::InvalidStructure => malformed("invalid PDF structure".to_owned()),
        PdfError::Parse(detail) => malformed(detail),
    }
}

fn malformed(detail: String) -> ConvertError {
    ConvertError::Malformed { part: None, detail }
}

fn detect(input: &[u8], extension: &str) -> Result<Format, ConvertError> {
    let extension = extension.strip_prefix('.').unwrap_or(extension);

    Format::from_bytes(input)
        .or_else(|| Format::from_extension(extension))
        .ok_or_else(|| {
            ConvertError::Unsupported(format!(
                "unrecognized file content and extension {extension:?}"
            ))
        })
}

#[cfg(feature = "test-hooks")]
mod test_hooks {
    pub const SPIN: &str = "__spin__";
    pub const PANIC: &str = "__panic__";
    pub const ABORT: &str = "__abort__";

    pub fn run(extension: &str) {
        match extension {
            SPIN => loop {
                std::hint::black_box(());
            },
            PANIC => panic!("test hook panic {}", std::hint::black_box(42)),
            ABORT => std::process::abort(),
            _ => {}
        }
    }
}

#[cfg(any(target_family = "wasm", test))]
mod panic_text {
    use std::fmt;

    pub const CAPACITY: usize = 1024;

    pub struct PanicText {
        bytes: [u8; CAPACITY],
        len: usize,
    }

    impl PanicText {
        pub const fn new() -> Self {
            Self {
                bytes: [0; CAPACITY],
                len: 0,
            }
        }

        pub fn as_bytes(&self) -> &[u8] {
            &self.bytes[..self.len]
        }

        pub fn is_empty(&self) -> bool {
            self.len == 0
        }
    }

    impl fmt::Write for PanicText {
        fn write_str(&mut self, text: &str) -> fmt::Result {
            let mut end = text.len().min(CAPACITY - self.len);
            while !text.is_char_boundary(end) {
                end -= 1;
            }

            self.bytes[self.len..self.len + end].copy_from_slice(&text.as_bytes()[..end]);
            self.len += end;

            if end < text.len() {
                Err(fmt::Error)
            } else {
                Ok(())
            }
        }
    }
}

#[cfg(target_family = "wasm")]
mod exports {
    use super::{Guest, panic_text::PanicText};
    use std::{cell::RefCell, fmt::Write, panic::PanicHookInfo, sync::Once};

    thread_local! {
        static GUEST: RefCell<Guest> = const { RefCell::new(Guest::Empty) };
        static PANIC: RefCell<PanicText> = const { RefCell::new(PanicText::new()) };
    }

    static PANIC_HOOK: Once = Once::new();

    // WASI has no stderr here, so the hook keeps the first panic's message and place for the host to read
    // after the trap, in a buffer reserved up front: the panic may come while the allocator is in use.
    fn install_panic_hook() {
        PANIC_HOOK.call_once(|| std::panic::set_hook(Box::new(record_panic)));
    }

    fn record_panic(info: &PanicHookInfo<'_>) {
        let _ = PANIC.try_with(|text| {
            if let Ok(mut text) = text.try_borrow_mut()
                && text.is_empty()
            {
                let _ = write!(text, "{info}");
            }
        });
    }

    fn with_error<R>(read: fn(&[u8]) -> R) -> R {
        let panic = PANIC.try_with(|text| {
            text.try_borrow()
                .ok()
                .filter(|text| !text.is_empty())
                .map(|text| read(text.as_bytes()))
        });

        if let Ok(Some(answer)) = panic {
            return answer;
        }

        GUEST.with(|guest| {
            guest
                .try_borrow()
                .map_or_else(|_| read(&[]), |guest| read(guest.error()))
        })
    }

    #[unsafe(no_mangle)]
    pub extern "C" fn alloc_input(len: usize, extension_len: usize) -> *mut u8 {
        install_panic_hook();
        GUEST.with_borrow_mut(|guest| guest.alloc_input(len, extension_len))
    }

    #[unsafe(no_mangle)]
    pub extern "C" fn convert() -> i32 {
        install_panic_hook();
        GUEST.with_borrow_mut(|guest| guest.convert() as i32)
    }

    #[unsafe(no_mangle)]
    pub extern "C" fn output_ptr() -> *const u8 {
        GUEST.with_borrow(|guest| guest.output().as_ptr())
    }

    #[unsafe(no_mangle)]
    pub extern "C" fn output_len() -> usize {
        GUEST.with_borrow(|guest| guest.output().len())
    }

    #[unsafe(no_mangle)]
    pub extern "C" fn error_ptr() -> *const u8 {
        with_error(<[u8]>::as_ptr)
    }

    #[unsafe(no_mangle)]
    pub extern "C" fn error_len() -> usize {
        with_error(<[u8]>::len)
    }
}

#[cfg(test)]
mod tests;
