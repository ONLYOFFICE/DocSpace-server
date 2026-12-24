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

use super::*;
use std::io::{Cursor, Write};

const WORD_MAIN: &str =
    "application/vnd.openxmlformats-officedocument.wordprocessingml.document.main+xml";
const WORD_TEMPLATE: &str =
    "application/vnd.openxmlformats-officedocument.wordprocessingml.template.main+xml";
const W_NS: &str = "http://schemas.openxmlformats.org/wordprocessingml/2006/main";

const ROOT_RELS: &str = r#"<?xml version="1.0" encoding="UTF-8"?><Relationships xmlns="http://schemas.openxmlformats.org/package/2006/relationships"><Relationship Id="rId1" Type="http://schemas.openxmlformats.org/officeDocument/2006/relationships/officeDocument" Target="word/document.xml"/></Relationships>"#;

struct Converted {
    status: Status,
    output: String,
    error: String,
}

fn write(destination: *mut u8, bytes: &[u8]) {
    assert!(!destination.is_null());

    unsafe { ptr::copy_nonoverlapping(bytes.as_ptr(), destination, bytes.len()) };
}

fn loaded(input: &[u8], extension: &[u8]) -> Guest {
    let mut guest = Guest::default();

    write(
        guest.alloc_input(input.len(), extension.len()),
        &[input, extension].concat(),
    );

    guest
}

fn convert(input: &[u8], extension: &str) -> Converted {
    let mut guest = loaded(input, extension.as_bytes());

    let status = guest.convert();

    Converted {
        status,
        output: String::from_utf8(guest.output().to_vec()).unwrap(),
        error: String::from_utf8(guest.error().to_vec()).unwrap(),
    }
}

fn assert_converts(converted: &Converted, text: &str) {
    assert_eq!(converted.status, Status::Ok, "error: {}", converted.error);
    assert!(converted.output.contains(text), "{}", converted.output);
    assert!(converted.error.is_empty());
}

fn assert_fails(converted: &Converted, status: Status) {
    assert_eq!(converted.status, status, "error: {}", converted.error);
    assert!(converted.output.is_empty());
    assert!(!converted.error.is_empty());
}

fn zip_of(parts: &[(&str, &[u8])]) -> Vec<u8> {
    let mut writer = zip::ZipWriter::new(Cursor::new(Vec::new()));

    for (name, bytes) in parts {
        writer
            .start_file(*name, zip::write::SimpleFileOptions::default())
            .unwrap();
        writer.write_all(bytes).unwrap();
    }

    writer.finish().unwrap().into_inner()
}

fn content_types(main: &str) -> String {
    format!(
        r#"<?xml version="1.0" encoding="UTF-8"?><Types xmlns="http://schemas.openxmlformats.org/package/2006/content-types"><Default Extension="rels" ContentType="application/vnd.openxmlformats-package.relationships+xml"/><Default Extension="xml" ContentType="application/xml"/><Override PartName="/word/document.xml" ContentType="{main}"/></Types>"#
    )
}

fn word_package(main: &str, document: Option<&str>) -> Vec<u8> {
    let types = content_types(main);
    let mut parts: Vec<(&str, &[u8])> = vec![
        ("[Content_Types].xml", types.as_bytes()),
        ("_rels/.rels", ROOT_RELS.as_bytes()),
    ];

    if let Some(document) = document {
        parts.push(("word/document.xml", document.as_bytes()));
    }

    zip_of(&parts)
}

fn word_document(body: &str) -> String {
    format!(
        r#"<?xml version="1.0" encoding="UTF-8"?><w:document xmlns:w="{W_NS}"><w:body>{body}</w:body></w:document>"#
    )
}

fn docx_with(text: &str) -> Vec<u8> {
    word_package(WORD_MAIN, Some(&word_document(&paragraph(text))))
}

fn paragraph(text: &str) -> String {
    format!("<w:p><w:r><w:t>{text}</w:t></w:r></w:p>")
}

fn pdf_of(objects: &[Vec<u8>]) -> Vec<u8> {
    let mut pdf = b"%PDF-1.4\n".to_vec();
    let mut offsets = Vec::new();

    for (index, object) in objects.iter().enumerate() {
        offsets.push(pdf.len());
        pdf.extend_from_slice(format!("{} 0 obj\n", index + 1).as_bytes());
        pdf.extend_from_slice(object);
        pdf.extend_from_slice(b"\nendobj\n");
    }

    let xref = pdf.len();
    let size = objects.len() + 1;

    pdf.extend_from_slice(format!("xref\n0 {size}\n0000000000 65535 f \n").as_bytes());
    for offset in offsets {
        pdf.extend_from_slice(format!("{offset:010} 00000 n \n").as_bytes());
    }
    pdf.extend_from_slice(
        format!("trailer\n<< /Size {size} /Root 1 0 R >>\nstartxref\n{xref}\n%%EOF\n").as_bytes(),
    );

    pdf
}

fn stream(dictionary: &str, data: &[u8]) -> Vec<u8> {
    let mut object = format!("<< {dictionary} /Length {} >>\nstream\n", data.len()).into_bytes();
    object.extend_from_slice(data);
    object.extend_from_slice(b"\nendstream");

    object
}

fn image_only_pdf() -> Vec<u8> {
    let pixels = vec![0x80u8; 64 * 64];

    pdf_of(&[
        b"<< /Type /Catalog /Pages 2 0 R >>".to_vec(),
        b"<< /Type /Pages /Kids [3 0 R] /Count 1 >>".to_vec(),
        b"<< /Type /Page /Parent 2 0 R /MediaBox [0 0 612 792] /Resources << /XObject << /Im1 5 0 R >> >> /Contents 4 0 R >>".to_vec(),
        stream("", b"q 600 0 0 780 6 6 cm /Im1 Do Q"),
        stream("/Type /XObject /Subtype /Image /Width 64 /Height 64 /ColorSpace /DeviceGray /BitsPerComponent 8", &pixels),
    ])
}

fn encrypted_package() -> Vec<u8> {
    let mut ole = cfb::CompoundFile::create(Cursor::new(Vec::new())).unwrap();

    ole.create_stream("EncryptionInfo")
        .unwrap()
        .write_all(&[4, 0, 4, 0])
        .unwrap();
    ole.create_stream("EncryptedPackage")
        .unwrap()
        .write_all(&[0; 64])
        .unwrap();
    ole.flush().unwrap();

    ole.into_inner().into_inner()
}

#[test]
fn alloc_input_returns_one_buffer_for_the_input_and_the_extension_once() {
    let mut guest = Guest::default();

    assert!(!guest.alloc_input(16, 4).is_null());
    assert!(matches!(
        &guest,
        Guest::Loaded(input) if input.document().len() == 16 && input.extension().len() == 4
    ));

    assert!(guest.alloc_input(16, 4).is_null());
    assert!(guest.alloc_input(0, 0).is_null());
}

#[test]
fn alloc_input_of_zero_bytes_is_not_null() {
    let mut guest = Guest::default();

    assert!(!guest.alloc_input(0, 0).is_null());
}

#[test]
fn alloc_input_over_the_available_memory_returns_null() {
    let mut guest = Guest::default();

    assert!(guest.alloc_input(usize::MAX, 0).is_null());
    assert!(guest.alloc_input(usize::MAX, 1).is_null());
    assert!(guest.alloc_input(isize::MAX as usize, 0).is_null());

    assert!(!guest.alloc_input(16, 0).is_null());
}

#[test]
fn alloc_input_accepts_an_extension_of_at_most_the_limit() {
    let mut guest = Guest::default();

    assert!(guest.alloc_input(4, MAX_EXTENSION_LEN + 1).is_null());
    assert!(!guest.alloc_input(4, MAX_EXTENSION_LEN).is_null());
}

#[test]
fn convert_before_alloc_input_is_an_invalid_argument() {
    let mut guest = Guest::default();

    assert_eq!(guest.convert(), Status::InvalidArgument);
    assert!(!guest.error().is_empty());
}

#[test]
fn convert_twice_is_an_invalid_argument_and_keeps_the_output() {
    let mut guest = loaded(b"name,value\nalpha,1\n", b"csv");

    assert_eq!(guest.convert(), Status::Ok);
    let output = guest.output().to_vec();

    assert_eq!(guest.convert(), Status::InvalidArgument);
    assert_eq!(guest.output(), output.as_slice());
}

#[test]
fn convert_releases_the_input() {
    let mut guest = loaded(b"name,value\n", b"csv");

    guest.convert();

    assert!(matches!(guest, Guest::Finished(_)));
}

#[test]
fn extension_that_is_not_utf8_is_an_invalid_argument() {
    let mut guest = loaded(b"text", &[0xFF]);

    assert_eq!(guest.convert(), Status::InvalidArgument);
    assert!(!guest.error().is_empty());
}

#[test]
fn docx_converts_to_markdown() {
    assert_converts(&convert(&docx_with("Hello guest"), "docx"), "Hello guest");
}

#[test]
fn dotx_is_detected_by_content() {
    assert_eq!(Format::from_extension("dotx"), None);

    let dotx = word_package(
        WORD_TEMPLATE,
        Some(&word_document(&paragraph("Template text"))),
    );

    assert_converts(&convert(&dotx, ".dotx"), "Template text");
}

#[test]
fn bytes_without_a_signature_convert_by_their_extension() {
    let csv = b"name,value\nalpha,1\nbeta,2\n";
    assert_eq!(Format::from_bytes(csv), None);

    for extension in ["csv", ".csv", "CSV"] {
        assert_converts(&convert(csv, extension), "alpha");
    }
}

#[test]
fn content_wins_over_the_extension() {
    let converted = convert(&docx_with("Named as csv"), "csv");

    assert_converts(&converted, "Named as csv");
    assert!(!converted.output.contains("PK"), "{}", converted.output);
}

#[test]
fn garbage_under_an_unknown_extension_is_unsupported() {
    let garbage = b"\x01\x02 not a document \x03";

    assert_fails(&convert(garbage, "txt"), Status::Unsupported);
}

#[test]
fn every_variant_maps_to_its_status() {
    let cases = [
        (
            ConvertError::Unsupported(String::new()),
            Status::Unsupported,
        ),
        (
            ConvertError::NeedsOcr {
                pages: vec![1],
                page_count: 1,
            },
            Status::NeedsOcr,
        ),
        (
            ConvertError::Malformed {
                part: None,
                detail: String::new(),
            },
            Status::Malformed,
        ),
        (ConvertError::Encrypted, Status::Encrypted),
        (
            ConvertError::ResourceLimit {
                limit: "max_xml_depth",
                detail: String::new(),
            },
            Status::ResourceLimit,
        ),
        (
            ConvertError::MissingPart {
                part: String::new(),
            },
            Status::MissingPart,
        ),
        (
            ConvertError::Io(std::io::ErrorKind::UnexpectedEof.into()),
            Status::Io,
        ),
    ];

    for (error, status) in cases {
        assert_eq!(status_of(&error), status, "{error:?}");
    }
}

#[test]
fn document_without_a_body_is_malformed() {
    let docx = word_package(
        WORD_MAIN,
        Some(&format!(r#"<w:document xmlns:w="{W_NS}"/>"#)),
    );

    assert_fails(&convert(&docx, "docx"), Status::Malformed);
}

#[test]
fn package_without_its_main_part_is_missing_a_part() {
    let docx = word_package(WORD_MAIN, None);

    assert_fails(&convert(&docx, "docx"), Status::MissingPart);
}

#[test]
fn encrypted_package_is_encrypted() {
    assert_fails(&convert(&encrypted_package(), "docx"), Status::Encrypted);
}

#[test]
fn nesting_past_the_xml_depth_limit_is_a_resource_limit() {
    let depth = 300;
    let body = format!("{}{}", "<w:sdt>".repeat(depth), "</w:sdt>".repeat(depth));
    let docx = word_package(WORD_MAIN, Some(&word_document(&body)));

    assert_fails(&convert(&docx, "docx"), Status::ResourceLimit);
}

fn text_and_image_pdf() -> Vec<u8> {
    let pixels = vec![0x80u8; 64 * 64];

    pdf_of(&[
        b"<< /Type /Catalog /Pages 2 0 R >>".to_vec(),
        b"<< /Type /Pages /Kids [3 0 R 4 0 R] /Count 2 >>".to_vec(),
        b"<< /Type /Page /Parent 2 0 R /MediaBox [0 0 612 792] /Resources << /Font << /F1 5 0 R >> >> /Contents 6 0 R >>".to_vec(),
        b"<< /Type /Page /Parent 2 0 R /MediaBox [0 0 612 792] /Resources << /XObject << /Im1 7 0 R >> >> /Contents 8 0 R >>".to_vec(),
        b"<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica >>".to_vec(),
        stream("", b"BT /F1 12 Tf 72 720 Td (Text page survives) Tj ET"),
        stream("/Type /XObject /Subtype /Image /Width 64 /Height 64 /ColorSpace /DeviceGray /BitsPerComponent 8", &pixels),
        stream("", b"q 600 0 0 780 6 6 cm /Im1 Do Q"),
    ])
}

fn scanned_pdf_with_a_text_layer() -> Vec<u8> {
    let pixels = vec![0x80u8; 64 * 64];
    let page = |contents: u32| {
        format!("<< /Type /Page /Parent 2 0 R /MediaBox [0 0 612 792] /Resources << /Font << /F1 5 0 R >> /XObject << /Im1 6 0 R >> >> /Contents {contents} 0 R >>").into_bytes()
    };
    let scan = |line: &str| {
        stream(
            "",
            format!("q 600 0 0 780 6 6 cm /Im1 Do Q BT 3 Tr /F1 12 Tf 72 720 Td ({line}) Tj ET")
                .as_bytes(),
        )
    };

    pdf_of(&[
        b"<< /Type /Catalog /Pages 2 0 R >>".to_vec(),
        b"<< /Type /Pages /Kids [3 0 R 4 0 R] /Count 2 >>".to_vec(),
        page(7),
        page(8),
        b"<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica >>".to_vec(),
        stream(
            "/Type /XObject /Subtype /Image /Width 64 /Height 64 /ColorSpace /DeviceGray /BitsPerComponent 8",
            &pixels,
        ),
        scan("The quarterly report shows revenue growth in every region"),
        scan("The second scanned page lists the offices that opened this year"),
    ])
}

#[test]
fn image_only_pdf_converts_to_no_text() {
    let converted = convert(&image_only_pdf(), "pdf");

    assert_eq!(converted.status, Status::Ok, "error: {}", converted.error);
    assert_eq!(converted.output, "");
}

#[test]
fn pdf_with_an_image_page_keeps_the_text_of_its_text_pages() {
    assert_eq!(Format::from_bytes(&text_and_image_pdf()), Some(Format::Pdf));

    assert_converts(&convert(&text_and_image_pdf(), "pdf"), "Text page survives");
}

#[test]
fn damaged_pdf_is_malformed() {
    let damaged = [b"%PDF-1.7\n".as_slice(), &[0xAB; 512]].concat();

    assert_fails(&convert(&damaged, "pdf"), Status::Malformed);
}

#[test]
fn anydoc_fails_a_whole_pdf_with_one_page_without_text() {
    let result = anydoc::to_markdown_bytes(&text_and_image_pdf(), Format::Pdf);

    assert!(
        matches!(result, Err(ConvertError::NeedsOcr { ref pages, page_count: 2 }) if !pages.is_empty()),
        "{result:?}"
    );
}

#[test]
fn pdf_inspector_renders_nothing_for_a_pdf_it_classifies_as_image_based() {
    let result = pdf_inspector::process_pdf_mem(&text_and_image_pdf()).unwrap();

    assert_eq!(result.markdown, None);
    assert_eq!(result.pages_needing_ocr, [1, 2]);
}

#[test]
fn pdf_inspector_extracts_every_page_when_the_text_page_ratio_threshold_is_zero() {
    let detection = pdf_inspector::DetectionConfig {
        text_page_ratio_threshold: 0.0,
        ..pdf_inspector::DetectionConfig::default()
    };

    let result = pdf_inspector::process_pdf_mem_with_options(
        &text_and_image_pdf(),
        pdf_inspector::PdfOptions::new().detection(detection),
    )
    .unwrap();

    assert_eq!(result.pdf_type, pdf_inspector::PdfType::TextBased);
    assert!(result.markdown.unwrap().contains("Text page survives"));
}

#[test]
fn scanned_pdf_with_a_text_layer_converts_to_the_text_of_its_pages() {
    let converted = convert(&scanned_pdf_with_a_text_layer(), "pdf");

    assert_converts(
        &converted,
        "The quarterly report shows revenue growth in every region",
    );
    assert!(
        converted
            .output
            .contains("The second scanned page lists the offices that opened this year")
    );
}

#[test]
fn pdf_inspector_renders_no_text_for_the_text_layer_of_a_scanned_pdf() {
    let detection = pdf_inspector::DetectionConfig {
        text_page_ratio_threshold: 0.0,
        ..pdf_inspector::DetectionConfig::default()
    };

    let result = pdf_inspector::process_pdf_mem_with_options(
        &scanned_pdf_with_a_text_layer(),
        pdf_inspector::PdfOptions::new().detection(detection),
    )
    .unwrap();

    assert!(result.markdown.unwrap().trim().is_empty());
}

#[test]
fn page_zero_is_skipped_and_the_other_pages_are_read() {
    let texts = pdf_page_texts(&scanned_pdf_with_a_text_layer(), &[0, 2]).unwrap();

    assert_eq!(texts.len(), 1, "{texts:?}");
    assert_eq!(texts[0].0, 2);
    assert!(
        texts[0]
            .1
            .contains("The second scanned page lists the offices that opened this year")
    );
}

#[test]
fn only_page_zero_reads_nothing() {
    assert!(pdf_page_texts(b"not a pdf", &[0]).unwrap().is_empty());
}

#[test]
fn panic_text_capacity_is_pinned() {
    assert_eq!(panic_text::CAPACITY, 1024);
}

#[test]
fn panic_text_keeps_a_short_message_whole() {
    use std::fmt::Write;

    let mut text = panic_text::PanicText::new();
    assert!(text.is_empty());

    let line = 7;
    write!(text, "panicked at lib.rs:{line}").unwrap();

    assert_eq!(text.as_bytes(), b"panicked at lib.rs:7");
}

#[test]
fn panic_text_cuts_a_long_message_at_the_capacity_on_a_character_boundary() {
    use std::fmt::Write;

    let mut text = panic_text::PanicText::new();
    let message = format!(
        "{}é{}",
        "a".repeat(panic_text::CAPACITY - 1),
        "b".repeat(10)
    );

    assert!(write!(text, "{message}").is_err());

    assert_eq!(
        text.as_bytes(),
        "a".repeat(panic_text::CAPACITY - 1).as_bytes()
    );
}

#[test]
fn pdf_inspector_region_extraction_reads_the_text_layer_of_a_scanned_page() {
    let pages = pdf_inspector::extract_text_in_regions_mem(
        &scanned_pdf_with_a_text_layer(),
        &[(0, vec![WHOLE_PAGE])],
    )
    .unwrap();

    let region = &pages[0].regions[0];
    assert!(!region.needs_ocr);
    assert!(
        region
            .text
            .contains("The quarterly report shows revenue growth in every region")
    );
    assert!(
        region.text.lines().any(|line| line == "[Image: Im1]"),
        "{}",
        region.text
    );
}

#[test]
fn pdf_inspector_region_extraction_renders_an_image_page_as_a_placeholder_line() {
    let pages =
        pdf_inspector::extract_text_in_regions_mem(&image_only_pdf(), &[(0, vec![WHOLE_PAGE])])
            .unwrap();

    let region = &pages[0].regions[0];
    assert!(!region.needs_ocr);
    assert_eq!(region.text.trim(), "[Image: Im1]");
}

enum PdfPage {
    Text(Vec<String>),
    Scan(Vec<String>),
    StampedScan(Vec<String>),
    Image,
}

fn text_lines(lines: &[String], render_mode: u8, size: u8) -> String {
    lines
        .iter()
        .enumerate()
        .map(|(index, line)| {
            format!(
                "BT {render_mode} Tr /F1 {size} Tf 72 {} Td ({line}) Tj ET\n",
                740 - 14 * index
            )
        })
        .collect()
}

fn pdf_of_pages(pages: &[PdfPage]) -> Vec<u8> {
    let pixels = vec![0x80u8; 64 * 64];
    let kids: Vec<String> = (0..pages.len())
        .map(|index| format!("{} 0 R", 5 + 2 * index))
        .collect();

    let mut objects = vec![
        b"<< /Type /Catalog /Pages 2 0 R >>".to_vec(),
        format!(
            "<< /Type /Pages /Kids [{}] /Count {} >>",
            kids.join(" "),
            pages.len()
        )
        .into_bytes(),
        b"<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica /Encoding /WinAnsiEncoding >>"
            .to_vec(),
        stream(
            "/Type /XObject /Subtype /Image /Width 64 /Height 64 /ColorSpace /DeviceGray /BitsPerComponent 8",
            &pixels,
        ),
    ];

    for (index, page) in pages.iter().enumerate() {
        let image = "q 600 0 0 780 6 6 cm /Im1 Do Q\n";
        let contents = match page {
            PdfPage::Text(lines) => text_lines(lines, 0, 12),
            PdfPage::Scan(lines) => format!("{image}{}", text_lines(lines, 3, 10)),
            PdfPage::StampedScan(lines) => format!(
                "{image}BT /F1 8 Tf 400 770 Td (Received) Tj ET\n{}",
                text_lines(lines, 3, 10)
            ),
            PdfPage::Image => image.to_owned(),
        };

        let images = match page {
            PdfPage::Text(_) => "",
            _ => "/XObject << /Im1 4 0 R >>",
        };

        objects.push(format!("<< /Type /Page /Parent 2 0 R /MediaBox [0 0 612 792] /Resources << /Font << /F1 3 0 R >> {images} >> /Contents {} 0 R >>", 6 + 2 * index).into_bytes());
        objects.push(stream("", contents.as_bytes()));
    }

    pdf_of(&objects)
}

fn prose(tag: &str) -> Vec<String> {
    (1..=5)
        .map(|line| format!("{tag} line {line} tells about revenue growth in every region"))
        .collect()
}

fn zero_text_page_ratio() -> pdf_inspector::PdfOptions {
    pdf_inspector::PdfOptions::new().detection(pdf_inspector::DetectionConfig {
        text_page_ratio_threshold: 0.0,
        ..pdf_inspector::DetectionConfig::default()
    })
}

fn mixed_pdf() -> Vec<u8> {
    pdf_of_pages(&[
        PdfPage::Scan(prose("Scan one")),
        PdfPage::Text(prose("Native two")),
        PdfPage::Scan(prose("Scan three")),
        PdfPage::Image,
        PdfPage::Scan(prose("Scan five")),
        PdfPage::Text(prose("Native six")),
        PdfPage::Scan(prose("Scan seven")),
    ])
}

fn acronyms() -> Vec<String> {
    (1..=20)
        .map(|line| {
            format!(
                "Sprzt {line} XML HTTP JSON PDF DOCX XLSX PPTX CSV TXT RTF HTML CSS PNG JPG GIF SVG"
            )
        })
        .collect()
}

fn symbols() -> Vec<String> {
    (1..=5)
        .map(|_| "@@@ ### $$$ %%% ^^^ &&& +++ === ~~~ !!! ??? <<< >>> ;;; :::".to_owned())
        .collect()
}

#[test]
fn mixed_pdf_keeps_the_text_layer_of_its_scanned_pages_in_page_order() {
    let converted = convert(&mixed_pdf(), "pdf");
    assert_eq!(converted.status, Status::Ok, "error: {}", converted.error);

    let tags = [
        "Scan one",
        "Native two",
        "Scan three",
        "Scan five",
        "Native six",
        "Scan seven",
    ];
    let mut previous = 0;
    for tag in tags {
        for line in prose(tag) {
            assert_eq!(
                converted.output.matches(&line).count(),
                1,
                "{line}: {}",
                converted.output
            );
        }
        let position = converted.output.find(&format!("{tag} line 1 ")).unwrap();
        assert!(position >= previous, "{tag}: {}", converted.output);
        previous = position;
    }
    assert!(!converted.output.contains("<!--"), "{}", converted.output);
    assert!(!converted.output.contains("[Image"), "{}", converted.output);
}

#[test]
fn text_layer_pdf_inspector_flags_as_garbled_is_kept() {
    let scanned = pdf_of_pages(&[PdfPage::Scan(prose("Scan one")), PdfPage::Scan(acronyms())]);
    let mixed = pdf_of_pages(&[
        PdfPage::Text(prose("Native one")),
        PdfPage::Scan(acronyms()),
    ]);

    for pdf in [scanned, mixed] {
        let converted = convert(&pdf, "pdf");

        assert_eq!(converted.status, Status::Ok, "error: {}", converted.error);
        for line in acronyms() {
            assert!(
                converted.output.contains(&line),
                "{line}: {}",
                converted.output
            );
        }
    }
}

#[test]
fn pdf_whose_text_pdf_inspector_drops_as_garbage_converts_to_no_text() {
    let pdf = pdf_of_pages(&[
        PdfPage::Text(symbols()),
        PdfPage::Text(symbols()),
        PdfPage::Text(symbols()),
    ]);

    let converted = convert(&pdf, "pdf");

    assert_eq!(converted.status, Status::Ok, "error: {}", converted.error);
    assert_eq!(converted.output, "");
}

fn mixed_pdf_with_garbage_visible_text() -> Vec<u8> {
    pdf_of_pages(&[
        PdfPage::Text(symbols()),
        PdfPage::Scan(prose("Scan two")),
        PdfPage::Scan(prose("Scan three")),
        PdfPage::Scan(prose("Scan four")),
    ])
}

#[test]
fn mixed_pdf_whose_visible_text_is_garbage_keeps_each_line_of_its_text_layer_once() {
    let converted = convert(&mixed_pdf_with_garbage_visible_text(), "pdf");
    assert_eq!(converted.status, Status::Ok, "error: {}", converted.error);

    for tag in ["Scan two", "Scan three", "Scan four"] {
        for line in prose(tag) {
            assert_eq!(
                converted.output.matches(&line).count(),
                1,
                "{line}: {}",
                converted.output
            );
        }
    }
}

#[test]
fn pdf_inspector_renders_the_text_layer_pages_of_a_mixed_pdf_under_their_markers_when_its_visible_text_is_garbage()
 {
    let options = zero_text_page_ratio().markdown(pdf_inspector::MarkdownOptions {
        include_page_numbers: true,
        ..pdf_inspector::MarkdownOptions::default()
    });
    let result = pdf_inspector::process_pdf_mem_with_options(
        &mixed_pdf_with_garbage_visible_text(),
        options,
    )
    .unwrap();

    assert_eq!(result.pdf_type, pdf_inspector::PdfType::Mixed);
    let layer_pages: Vec<u32> = result
        .ocr_reasons_by_page
        .iter()
        .filter(|page| {
            page.reasons
                .iter()
                .any(|reason| reason == pdf_inspector::OCR_REASON_INVISIBLE_TEXT_LAYER)
        })
        .map(|page| page.page)
        .collect();
    assert_eq!(layer_pages, [2, 3, 4]);

    let markdown = result.markdown.unwrap();
    for (page, tag) in [(2, "Scan two"), (3, "Scan three"), (4, "Scan four")] {
        assert!(
            markdown.contains(&format!("<!-- Page {page} -->\n\n{tag} line 1 ")),
            "{markdown}"
        );
    }
}

#[test]
fn pdf_inspector_reports_the_text_layer_pages_of_a_mixed_pdf_and_renders_none_of_their_text_while_its_visible_text_is_readable()
 {
    let result =
        pdf_inspector::process_pdf_mem_with_options(&mixed_pdf(), zero_text_page_ratio()).unwrap();

    assert_eq!(result.pdf_type, pdf_inspector::PdfType::Mixed);
    let layer_pages: Vec<u32> = result
        .ocr_reasons_by_page
        .iter()
        .filter(|page| {
            page.reasons
                .iter()
                .any(|reason| reason == pdf_inspector::OCR_REASON_INVISIBLE_TEXT_LAYER)
        })
        .map(|page| page.page)
        .collect();
    assert_eq!(layer_pages, [1, 3, 5, 7]);

    let markdown = result.markdown.unwrap();
    assert!(markdown.contains("Native two line 1"), "{markdown}");
    assert!(!markdown.contains("Scan"), "{markdown}");
}

#[test]
fn pdf_inspector_region_extraction_flags_a_readable_text_layer_as_garbled() {
    let pdf = pdf_of_pages(&[PdfPage::Scan(acronyms())]);

    let pages = pdf_inspector::extract_text_in_regions_mem(&pdf, &[(0, vec![WHOLE_PAGE])]).unwrap();

    let region = &pages[0].regions[0];
    assert!(region.needs_ocr);
    assert_eq!(region.ocr_reason.as_deref(), Some("suspected_garbled_text"));
    assert!(region.text.contains(&acronyms()[0]), "{}", region.text);
}

#[test]
fn pdf_inspector_renders_no_markdown_for_a_text_based_pdf_whose_text_is_garbage() {
    let pdf = pdf_of_pages(&[
        PdfPage::Text(symbols()),
        PdfPage::Text(symbols()),
        PdfPage::Text(symbols()),
    ]);

    let result = pdf_inspector::process_pdf_mem_with_options(&pdf, zero_text_page_ratio()).unwrap();

    assert_eq!(result.pdf_type, pdf_inspector::PdfType::TextBased);
    assert_eq!(result.markdown, None);

    let pages = pdf_inspector::extract_text_in_regions_mem(&pdf, &[(0, vec![WHOLE_PAGE])]).unwrap();
    assert!(pages[0].regions[0].text.contains("@@@"));
}

#[test]
fn pdf_inspector_page_numbers_mark_only_the_pages_with_text_and_change_nothing_else() {
    let heading = "BT /F1 24 Tf 72 740 Td (Quarterly heading) Tj ET\n\
        BT /F1 12 Tf 72 700 Td (- first bullet item) Tj ET\n\
        BT /F1 12 Tf 72 686 Td (- second bullet item) Tj ET\n\
        BT /F1 12 Tf 72 650 Td (A paragraph that breaks off at the end of the page and) Tj ET";
    let pdf = pdf_of(&[
        b"<< /Type /Catalog /Pages 2 0 R >>".to_vec(),
        b"<< /Type /Pages /Kids [3 0 R 4 0 R 5 0 R] /Count 3 >>".to_vec(),
        b"<< /Type /Page /Parent 2 0 R /MediaBox [0 0 612 792] /Resources << /Font << /F1 6 0 R >> >> /Contents 7 0 R >>".to_vec(),
        b"<< /Type /Page /Parent 2 0 R /MediaBox [0 0 612 792] /Resources << >> /Contents 8 0 R >>".to_vec(),
        b"<< /Type /Page /Parent 2 0 R /MediaBox [0 0 612 792] /Resources << /Font << /F1 6 0 R >> >> /Contents 9 0 R >>".to_vec(),
        b"<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica >>".to_vec(),
        stream("", heading.as_bytes()),
        stream("", b""),
        stream("", b"BT /F1 12 Tf 72 740 Td (continues on the third page in lower case.) Tj ET"),
    ]);
    let markdown = |include_page_numbers| {
        let options = zero_text_page_ratio().markdown(pdf_inspector::MarkdownOptions {
            include_page_numbers,
            ..pdf_inspector::MarkdownOptions::default()
        });
        pdf_inspector::process_pdf_mem_with_options(&pdf, options)
            .unwrap()
            .markdown
            .unwrap()
    };

    let numbered = markdown(true);

    assert!(numbered.starts_with("<!-- Page 1 -->\n\n"), "{numbered}");
    assert!(
        numbered.contains("\n\n<!-- Page 3 -->\n\ncontinues"),
        "{numbered}"
    );
    assert_eq!(numbered.matches("<!--").count(), 2, "{numbered}");
    assert_eq!(
        numbered
            .replace("<!-- Page 1 -->\n\n", "")
            .replace("<!-- Page 3 -->\n\n", ""),
        markdown(false)
    );
}

#[test]
fn pdf_inspector_region_extraction_reads_a_text_layer_of_at_least_40_letters_and_digits() {
    let layer = |alphanumerics: usize| {
        let text: String = "abcdefghij".chars().cycle().take(alphanumerics).collect();
        let words: Vec<String> = text
            .as_bytes()
            .chunks(5)
            .map(|word| String::from_utf8(word.to_vec()).unwrap())
            .collect();
        pdf_of_pages(&[PdfPage::Scan(vec![words.join(" ")])])
    };
    let text = |pdf: Vec<u8>| {
        let pages =
            pdf_inspector::extract_text_in_regions_mem(&pdf, &[(0, vec![WHOLE_PAGE])]).unwrap();
        pages[0].regions[0].text.clone()
    };

    assert_eq!(text(layer(39)).trim(), "[Image: Im1]");
    assert!(
        text(layer(40)).contains("abcde fghij"),
        "{}",
        text(layer(40))
    );
}

#[test]
fn page_texts_go_before_the_first_page_marker_after_them() {
    let markdown = "<!-- Page 2 -->\n\nTwo\n\n<!-- Page 5 -->\n\nFive\n";
    let pages = [
        (1, "One".to_owned()),
        (3, "Three".to_owned()),
        (4, "Four".to_owned()),
        (7, "Seven".to_owned()),
    ];

    assert_eq!(
        with_pages_in_order(markdown, &pages),
        "One\n\nTwo\n\nThree\n\nFour\n\nFive\n\nSeven"
    );
}

#[test]
fn text_that_only_resembles_a_page_marker_is_kept() {
    let markdown = "<!-- Page 1 -->\n\nSee <!-- Page 2 --> here and <!-- Page x -->\n\n";

    assert_eq!(
        with_pages_in_order(markdown, &[]),
        "See <!-- Page 2 --> here and <!-- Page x -->"
    );
}

#[test]
fn pdf_inspector_reports_no_text_layer_for_a_scanned_page_with_visible_text() {
    let pdf = pdf_of_pages(&[
        PdfPage::Text(prose("Native one")),
        PdfPage::StampedScan(prose("Scan two")),
    ]);

    let result = pdf_inspector::process_pdf_mem_with_options(&pdf, zero_text_page_ratio()).unwrap();

    assert!(
        result.ocr_reasons_by_page.iter().all(|page| page
            .reasons
            .iter()
            .all(|reason| reason != pdf_inspector::OCR_REASON_INVISIBLE_TEXT_LAYER)),
        "{:?}",
        result.ocr_reasons_by_page
    );
    let markdown = result.markdown.unwrap();
    assert!(markdown.contains("Received"), "{markdown}");
    assert!(!markdown.contains("Scan two"), "{markdown}");
}

#[test]
fn pdf_inspector_renders_visible_text_it_flags_as_garbled() {
    let mojibake: Vec<String> = (1..=20)
        .map(|line| format!("Line{line} \\311\\322\\333\\344\\325\\326 \\330\\331\\332\\334 \\335\\336\\337\\340\\341 \\342\\343\\345\\346\\347"))
        .collect();
    let pdf = pdf_of_pages(&[PdfPage::Text(prose("Native one")), PdfPage::Text(mojibake)]);

    let result = pdf_inspector::process_pdf_mem_with_options(&pdf, zero_text_page_ratio()).unwrap();

    assert!(
        result.ocr_reasons_by_page.iter().any(|page| page.page == 2
            && page
                .reasons
                .iter()
                .any(|reason| reason == "suspected_garbled_text")),
        "{:?}",
        result.ocr_reasons_by_page
    );
    let markdown = result.markdown.unwrap();
    assert!(markdown.contains("Line1 ÉÒÛäÕÖ ØÙÚÜ"), "{markdown}");
}
