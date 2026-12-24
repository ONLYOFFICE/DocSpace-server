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

use anydoc_abi::{ABI_VERSION, Status};
use anydoc_host::*;
use common::*;
use std::{ptr, sync::Barrier, thread, time::Duration};

const DOCX_TEXT: &str = "Text editors";

#[test]
fn abi_version_is_the_abi_crate_version() {
    assert_eq!(anydoc_abi_version(), ABI_VERSION);
}

#[test]
fn init_loads_the_module_and_reports_no_message() {
    let (mut message, mut len) = (ptr::null(), usize::MAX);

    assert_eq!(
        status(unsafe { anydoc_init(&mut message, &mut len) }),
        Status::Ok
    );
    assert_eq!(len, 0);
}

#[test]
fn real_docx_converts_through_the_c_functions() {
    assert_converts(&convert(&sample("sample.docx"), ".docx"), DOCX_TEXT);
}

#[test]
fn two_threads_converting_at_once_share_the_engine_and_both_succeed() {
    let document = sample("sample.docx");
    let barrier = Barrier::new(2);

    thread::scope(|scope| {
        let workers: Vec<_> = (0..2)
            .map(|_| {
                scope.spawn(|| {
                    let session = Session::create(DEFAULT_MEMORY, DEFAULT_TIMEOUT);
                    assert_eq!(session.input(&document, "docx"), Status::Ok);

                    barrier.wait();
                    (session.convert(), session.output())
                })
            })
            .collect();

        for worker in workers {
            let (status, output) = worker.join().unwrap();

            assert_eq!(status, Status::Ok);
            assert!(output.unwrap().contains(DOCX_TEXT));
        }
    });
}

#[test]
fn decompression_bomb_ends_memory_limit() {
    let converted = convert_with(&sample("bomb.docx"), "docx", 256 * MIB, DEFAULT_TIMEOUT);

    assert_fails(&converted, Status::MemoryLimit);
}

#[test]
fn input_over_the_memory_limit_ends_memory_limit() {
    let session = Session::create(64 * MIB, DEFAULT_TIMEOUT);

    assert_eq!(
        session.input(&vec![0; 100 * MIB as usize], "docx"),
        Status::MemoryLimit
    );
    assert!(!session.error().is_empty());
    assert_eq!(session.convert(), Status::InvalidArgument);
}

#[test]
fn memory_limit_below_the_initial_memory_of_the_module_fails_the_session() {
    assert_eq!(
        Session::try_create(MIB, DEFAULT_TIMEOUT).err(),
        Some(Status::MemoryLimit)
    );
}

#[test]
fn zero_limits_are_invalid_arguments() {
    assert_eq!(
        Session::try_create(0, DEFAULT_TIMEOUT).err(),
        Some(Status::InvalidArgument)
    );
    assert_eq!(
        Session::try_create(DEFAULT_MEMORY, Duration::ZERO).err(),
        Some(Status::InvalidArgument)
    );
}

#[test]
fn null_out_pointers_are_invalid_arguments() {
    let session = Session::create(DEFAULT_MEMORY, DEFAULT_TIMEOUT);

    unsafe {
        assert_eq!(
            status(anydoc_session_create(DEFAULT_MEMORY, 1000, ptr::null_mut())),
            Status::InvalidArgument
        );
        assert_eq!(
            status(anydoc_session_input(
                session.0,
                4,
                ptr::null(),
                0,
                ptr::null_mut()
            )),
            Status::InvalidArgument
        );
        assert_eq!(
            status(anydoc_session_input(
                session.0,
                4,
                ptr::null(),
                3,
                &mut ptr::null_mut()
            )),
            Status::InvalidArgument
        );
        assert_eq!(
            status(anydoc_session_error(session.0, ptr::null_mut(), &mut 0)),
            Status::InvalidArgument
        );
        assert_eq!(
            status(anydoc_session_output(
                session.0,
                &mut ptr::null(),
                ptr::null_mut()
            )),
            Status::InvalidArgument
        );
        assert_eq!(
            status(anydoc_init(ptr::null_mut(), ptr::null_mut())),
            Status::InvalidArgument
        );
    }
}

fn assert_every_function_refuses(handle: usize) {
    let (mut pointer, mut len) = (ptr::null(), 0);
    let mut input = ptr::null_mut();

    unsafe {
        assert_eq!(
            status(anydoc_session_input(
                handle,
                4,
                "docx".as_ptr(),
                4,
                &mut input
            )),
            Status::InvalidArgument
        );
        assert_eq!(
            status(anydoc_session_output(handle, &mut pointer, &mut len)),
            Status::InvalidArgument
        );
        assert_eq!(
            status(anydoc_session_error(handle, &mut pointer, &mut len)),
            Status::InvalidArgument
        );
    }

    assert_eq!(
        status(anydoc_session_convert(handle)),
        Status::InvalidArgument
    );
    assert_eq!(
        status(anydoc_session_cancel(handle)),
        Status::InvalidArgument
    );
    assert_eq!(status(anydoc_session_free(handle)), Status::InvalidArgument);
}

#[test]
fn every_function_refuses_a_null_handle() {
    assert_every_function_refuses(0);
}

#[test]
fn freed_handle_is_refused_and_a_second_free_is_an_invalid_argument() {
    let session = Session::create(DEFAULT_MEMORY, DEFAULT_TIMEOUT);
    let handle = session.0;

    assert_eq!(status(anydoc_session_free(handle)), Status::Ok);
    assert_every_function_refuses(handle);

    std::mem::forget(session);
}

#[test]
fn convert_before_the_input_is_an_invalid_argument() {
    let session = Session::create(DEFAULT_MEMORY, DEFAULT_TIMEOUT);

    assert_eq!(session.convert(), Status::InvalidArgument);
    assert_eq!(session.output(), None);
}

#[test]
fn second_input_is_an_invalid_argument() {
    let session = Session::create(DEFAULT_MEMORY, DEFAULT_TIMEOUT);

    assert_eq!(session.input(b"a,b\n", "csv"), Status::Ok);
    assert_eq!(session.input(b"a,b\n", "csv"), Status::InvalidArgument);
}

#[test]
fn second_convert_is_an_invalid_argument_and_keeps_the_output() {
    let session = Session::create(DEFAULT_MEMORY, DEFAULT_TIMEOUT);
    assert_eq!(session.input(b"name,value\nalpha,1\n", "csv"), Status::Ok);
    assert_eq!(session.convert(), Status::Ok);
    let output = session.output().unwrap();

    assert_eq!(session.convert(), Status::InvalidArgument);
    assert_eq!(session.output(), Some(output));
}

#[test]
fn extension_of_at_most_64_bytes_is_accepted() {
    let session = Session::create(DEFAULT_MEMORY, DEFAULT_TIMEOUT);
    assert_eq!(
        session.input(b"x", &"x".repeat(65)),
        Status::InvalidArgument
    );
    assert_eq!(session.input(b"x", &"x".repeat(64)), Status::Ok);
}

#[test]
fn failed_conversion_keeps_its_error_message_and_has_no_output() {
    let converted = convert(b"\x01\x02 not a document", "txt");

    assert_fails(&converted, Status::Unsupported);
}
