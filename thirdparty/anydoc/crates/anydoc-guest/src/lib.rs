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
use anydoc_abi::Status;
use pdf_inspector::{DetectionConfig, PdfError, PdfOptions};
use std::{mem, ptr};

pub const MAX_EXTENSION_LEN: usize = 64;

// A region far larger than any real page, in PDF points: region extraction takes a rectangle, and the page
// sizes are unknown without parsing the document again. Finite, as pdf-inspector does arithmetic on the bounds.
const WHOLE_PAGE: [f32; 4] = [-1.0e6, -1.0e6, 1.0e6, 1.0e6];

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
    let detection = DetectionConfig {
        text_page_ratio_threshold: 0.0,
        ..DetectionConfig::default()
    };

    let result = pdf_inspector::process_pdf_mem_with_options(
        document,
        PdfOptions::new().detection(detection),
    )
    .map_err(pdf_error)?;

    if let Some(markdown) = result.markdown.filter(|markdown| has_text(markdown)) {
        return Ok(markdown);
    }

    pdf_text_page_by_page(document, result.page_count)
}

fn pdf_text_page_by_page(document: &[u8], page_count: u32) -> Result<String, ConvertError> {
    let whole_pages: Vec<_> = (0..page_count)
        .map(|page| (page, vec![WHOLE_PAGE]))
        .collect();

    let pages =
        pdf_inspector::extract_text_in_regions_mem(document, &whole_pages).map_err(pdf_error)?;

    let texts: Vec<String> = pages
        .iter()
        .flat_map(|page| &page.regions)
        .filter(|region| !region.needs_ocr)
        .map(|region| without_image_placeholders(&region.text))
        .filter(|text| has_text(text))
        .collect();

    Ok(texts.join("\n\n"))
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

    pub fn run(extension: &str) {
        match extension {
            SPIN => loop {
                std::hint::black_box(());
            },
            PANIC => panic!("test hook panic"),
            _ => {}
        }
    }
}

#[cfg(target_family = "wasm")]
mod exports {
    use super::Guest;
    use std::cell::RefCell;

    thread_local! {
        static GUEST: RefCell<Guest> = const { RefCell::new(Guest::Empty) };
    }

    #[unsafe(no_mangle)]
    pub extern "C" fn alloc_input(len: usize, extension_len: usize) -> *mut u8 {
        GUEST.with_borrow_mut(|guest| guest.alloc_input(len, extension_len))
    }

    #[unsafe(no_mangle)]
    pub extern "C" fn convert() -> i32 {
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
        GUEST.with_borrow(|guest| guest.error().as_ptr())
    }

    #[unsafe(no_mangle)]
    pub extern "C" fn error_len() -> usize {
        GUEST.with_borrow(|guest| guest.error().len())
    }
}

#[cfg(test)]
mod tests;
