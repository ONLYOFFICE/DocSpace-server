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

mod common;

use anydoc_abi::Status;
use common::*;

const DOCX: &str = "Text editors";
const XLSX: &str = "SALES REPORT";
const PPTX: &str = "Presentation Editor";
const PPT: &str = "Test Presentation";
const PDF: &str = "Willingness to relocate";

const SAMPLES: [(&str, &str, &str); 17] = [
    ("sample.docx", "docx", DOCX),
    ("sample.docm", "docm", DOCX),
    ("sample.dotx", "dotx", DOCX),
    ("sample.dotm", "dotm", DOCX),
    ("sample.xlsx", "xlsx", XLSX),
    ("sample.xlsm", "xlsm", XLSX),
    ("sample.xltx", "xltx", XLSX),
    ("sample.xltm", "xltm", XLSX),
    ("sample.xlam", "xlam", XLSX),
    ("sample.ppt", "ppt", PPT),
    ("sample.ppt", "pps", PPT),
    ("sample.ppt", "pot", PPT),
    ("sample.pptx", "pptx", PPTX),
    ("sample.pptm", "pptm", PPTX),
    ("sample.ppsx", "ppsx", PPTX),
    ("sample.ppsm", "ppsm", PPTX),
    ("sample.pdf", "pdf", PDF),
];

#[test]
fn every_supported_format_converts_to_its_text() {
    for (file, extension, text) in SAMPLES {
        let converted = convert(&sample(file), extension);

        assert_eq!(
            converted.status,
            Status::Ok,
            "{file} as {extension}: {}",
            converted.error
        );
        assert!(
            converted.output.as_deref().unwrap().contains(text),
            "{file} as {extension}: {text:?} missing"
        );
    }
}

#[test]
fn blank_documents_convert_to_no_text() {
    for (file, extension) in [("blank.docx", "docx"), ("blank.pdf", "pdf")] {
        let converted = convert(&sample(file), extension);

        assert_eq!(converted.status, Status::Ok, "{file}: {}", converted.error);
        assert_eq!(
            converted.output.as_deref().map(str::trim),
            Some(""),
            "{file}"
        );
    }
}

#[test]
fn damaged_documents_are_malformed() {
    for (file, extension) in [("damaged.docx", "docx"), ("damaged.pdf", "pdf")] {
        assert_fails(&convert(&sample(file), extension), Status::Malformed);
    }
}

#[test]
fn encrypted_docx_is_encrypted() {
    assert_fails(
        &convert(&sample("encrypted.docx"), "docx"),
        Status::Encrypted,
    );
}

#[test]
fn bomb_under_the_default_limits_ends_memory_limit() {
    assert_fails(&convert(&sample("bomb.docx"), "docx"), Status::MemoryLimit);
}
