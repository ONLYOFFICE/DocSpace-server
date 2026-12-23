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

#![cfg(feature = "test-hooks")]

mod common;

use anydoc_abi::Status;
use common::*;
use std::{
    thread,
    time::{Duration, Instant},
};

const SPIN: &str = "__spin__";
const PANIC: &str = "__panic__";
const ABORT: &str = "__abort__";
const TRAP: &str = "error while executing at wasm backtrace";

fn loaded(extension: &str, timeout: Duration) -> Session {
    let session = Session::create(DEFAULT_MEMORY, timeout);
    assert_eq!(session.input(b"", extension), Status::Ok);

    session
}

#[test]
fn endless_conversion_ends_timeout_within_the_timeout_and_50_ms() {
    let timeout = Duration::from_millis(200);
    let session = loaded(SPIN, timeout);

    let started = Instant::now();
    let status = session.convert();
    let elapsed = started.elapsed();

    assert_eq!(status, Status::Timeout, "error: {}", session.error());
    assert!(elapsed >= timeout, "{elapsed:?}");
    assert!(elapsed < timeout + Duration::from_millis(50), "{elapsed:?}");
    assert!(!session.error().is_empty());
}

#[test]
fn cancel_from_another_thread_ends_cancelled_not_timeout() {
    let session = loaded(SPIN, DEFAULT_TIMEOUT);
    let started = Instant::now();

    let status = thread::scope(|scope| {
        scope.spawn(|| {
            thread::sleep(Duration::from_millis(100));
            assert_eq!(session.cancel(), Status::Ok);
        });

        session.convert()
    });

    assert_eq!(status, Status::Cancelled, "error: {}", session.error());
    assert!(
        started.elapsed() < Duration::from_secs(1),
        "{:?}",
        started.elapsed()
    );
}

#[test]
fn cancel_before_convert_ends_cancelled_without_running() {
    let session = loaded(SPIN, DEFAULT_TIMEOUT);

    assert_eq!(session.cancel(), Status::Ok);

    assert_eq!(session.convert(), Status::Cancelled);
}

#[test]
fn interrupted_session_refuses_a_second_convert() {
    let session = loaded(SPIN, Duration::from_millis(20));

    assert_eq!(session.convert(), Status::Timeout);
    assert_eq!(session.convert(), Status::InvalidArgument);
    assert_eq!(session.output(), None);
}

#[test]
fn guest_panic_is_internal_with_the_panic_text_the_trapped_instance_still_returns_and_the_trap() {
    let session = loaded(PANIC, DEFAULT_TIMEOUT);

    assert_eq!(session.convert(), Status::Internal);

    let error = session.error();
    let (panic, trap) = error.split_once("\n\n").expect(&error);
    assert!(panic.contains("test hook panic 42"), "{error}");
    assert!(panic.contains("lib.rs:"), "{error}");
    assert!(trap.starts_with(TRAP), "{error}");
    assert!(trap.contains("unreachable"), "{error}");
}

#[test]
fn guest_abort_without_a_panic_is_an_internal_error_with_the_trap_only() {
    let session = loaded(ABORT, DEFAULT_TIMEOUT);

    assert_eq!(session.convert(), Status::Internal);

    let error = session.error();
    assert!(error.starts_with(TRAP), "{error}");
    assert!(error.contains("unreachable"), "{error}");
    assert!(!error.contains("panicked"), "{error}");
}

#[test]
fn other_sessions_keep_converting_after_a_guest_panic() {
    let session = loaded(PANIC, DEFAULT_TIMEOUT);
    assert_eq!(session.convert(), Status::Internal);

    assert_converts(&convert(&sample("sample.docx"), "docx"), "Text editors");
}
