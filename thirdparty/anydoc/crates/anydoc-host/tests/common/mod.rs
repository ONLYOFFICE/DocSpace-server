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

#![allow(dead_code)]

use anydoc_abi::Status;
use anydoc_host::*;
use std::{fs, path::PathBuf, ptr, slice, time::Duration};

pub const MIB: u64 = 1024 * 1024;

pub const DEFAULT_MEMORY: u64 = 512 * MIB;

pub const DEFAULT_TIMEOUT: Duration = Duration::from_secs(60);

pub fn status(code: i32) -> Status {
    Status::from_code(code).unwrap_or_else(|| panic!("unknown status {code}"))
}

pub fn sample(name: &str) -> Vec<u8> {
    let path = PathBuf::from(env!("CARGO_MANIFEST_DIR"))
        .join("../../testdata")
        .join(name);

    fs::read(&path).unwrap_or_else(|error| panic!("{}: {error}", path.display()))
}

pub struct Session(pub usize);

impl Session {
    pub fn create(max_memory_bytes: u64, timeout: Duration) -> Self {
        Self::try_create(max_memory_bytes, timeout).unwrap()
    }

    pub fn try_create(max_memory_bytes: u64, timeout: Duration) -> Result<Self, Status> {
        let mut handle = 0;
        let code = unsafe {
            anydoc_session_create(max_memory_bytes, timeout.as_millis() as u64, &mut handle)
        };

        match status(code) {
            Status::Ok => Ok(Self(handle)),
            failed => Err(failed),
        }
    }

    pub fn input(&self, document: &[u8], extension: &str) -> Status {
        let mut input = ptr::null_mut();
        let code = unsafe {
            anydoc_session_input(
                self.0,
                document.len() as u64,
                extension.as_ptr(),
                extension.len(),
                &mut input,
            )
        };

        if status(code) == Status::Ok {
            unsafe { ptr::copy_nonoverlapping(document.as_ptr(), input, document.len()) };
        }

        status(code)
    }

    pub fn convert(&self) -> Status {
        status(anydoc_session_convert(self.0))
    }

    pub fn output(&self) -> Option<String> {
        let (mut pointer, mut len) = (ptr::null(), 0);
        let code = unsafe { anydoc_session_output(self.0, &mut pointer, &mut len) };

        (status(code) == Status::Ok).then(|| {
            String::from_utf8(unsafe { slice::from_raw_parts(pointer, len) }.to_vec()).unwrap()
        })
    }

    pub fn error(&self) -> String {
        let (mut pointer, mut len) = (ptr::null(), 0);
        let code = unsafe { anydoc_session_error(self.0, &mut pointer, &mut len) };
        assert_eq!(status(code), Status::Ok);

        String::from_utf8(unsafe { slice::from_raw_parts(pointer, len) }.to_vec()).unwrap()
    }

    pub fn cancel(&self) -> Status {
        status(anydoc_session_cancel(self.0))
    }
}

impl Drop for Session {
    fn drop(&mut self) {
        anydoc_session_free(self.0);
    }
}

pub struct Converted {
    pub status: Status,
    pub output: Option<String>,
    pub error: String,
}

pub fn convert_with(document: &[u8], extension: &str, memory: u64, timeout: Duration) -> Converted {
    let session = Session::create(memory, timeout);

    let status = match session.input(document, extension) {
        Status::Ok => session.convert(),
        failed => failed,
    };

    Converted {
        status,
        output: session.output(),
        error: session.error(),
    }
}

pub fn convert(document: &[u8], extension: &str) -> Converted {
    convert_with(document, extension, DEFAULT_MEMORY, DEFAULT_TIMEOUT)
}

pub fn assert_converts(converted: &Converted, text: &str) {
    assert_eq!(converted.status, Status::Ok, "error: {}", converted.error);

    let output = converted.output.as_deref().unwrap();
    assert!(output.contains(text), "{text:?} not in {output}");
    assert!(converted.error.is_empty(), "{}", converted.error);
}

pub fn assert_fails(converted: &Converted, status: Status) {
    assert_eq!(converted.status, status, "error: {}", converted.error);
    assert!(converted.output.is_none());
    assert!(!converted.error.is_empty());
}
