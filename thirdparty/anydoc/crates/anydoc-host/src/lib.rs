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

//! Converts a document to Markdown inside a WebAssembly sandbox, through a C ABI.
//!
//! Every function returns an `anydoc_abi::Status` code except [`anydoc_abi_version`]. No function unwinds across
//! the boundary: a panic of the host is `Internal`.
//!
//! A session converts one document: create, input, write the document into the returned buffer, convert, read the
//! output or the error, free. A handle is never reused: a call with a null or freed handle is `InvalidArgument`, and
//! so is a call out of this order.
//!
//! Pointer lifetimes:
//! - the message of [`anydoc_init`] lives as long as the process;
//! - the input buffer of [`anydoc_session_input`] is valid for writes of exactly `len` bytes until
//!   [`anydoc_session_convert`] or [`anydoc_session_free`];
//! - the output of [`anydoc_session_output`] and the message of [`anydoc_session_error`] stay valid and unchanged
//!   until [`anydoc_session_free`].
//!
//! Threads: a session is used by one thread at a time, except [`anydoc_session_cancel`], which may be called from
//! any thread while [`anydoc_session_convert`] runs. Different sessions run in parallel.

mod engine;
mod failure;
mod runtime;
mod session;

use anydoc_abi::{ABI_VERSION, Status};
use runtime::Runtime;
use session::{Limits, Session};
use std::{
    collections::BTreeMap,
    panic::{self, AssertUnwindSafe},
    slice,
    sync::{
        Arc, Mutex,
        atomic::{AtomicUsize, Ordering},
    },
    time::Duration,
};

static SESSIONS: Mutex<BTreeMap<usize, Arc<Session>>> = Mutex::new(BTreeMap::new());

static NEXT_HANDLE: AtomicUsize = AtomicUsize::new(1);

fn guard(function: impl FnOnce() -> Result<(), Status>) -> i32 {
    let status = match panic::catch_unwind(AssertUnwindSafe(function)) {
        Ok(Ok(())) => Status::Ok,
        Ok(Err(status)) => status,
        Err(_) => Status::Internal,
    };

    status as i32
}

fn session(handle: usize) -> Result<Arc<Session>, Status> {
    SESSIONS
        .lock()
        .map_err(|_| Status::Internal)?
        .get(&handle)
        .cloned()
        .ok_or(Status::InvalidArgument)
}

fn with_session(handle: usize, function: impl FnOnce(&Session) -> Result<(), Status>) -> i32 {
    guard(|| {
        let session = session(handle)?;
        function(&session)
    })
}

/// # Safety
///
/// `destination` is null or valid for writes.
unsafe fn write<T>(destination: *mut T, value: T) -> Result<(), Status> {
    if destination.is_null() {
        return Err(Status::InvalidArgument);
    }

    // SAFETY: not null, and valid for writes by the caller's contract.
    unsafe { destination.write(value) };

    Ok(())
}

/// # Safety
///
/// `pointer` and `len` are null or valid for writes.
unsafe fn write_bytes(
    pointer: *mut *const u8,
    len: *mut usize,
    (bytes, bytes_len): (*const u8, usize),
) -> Result<(), Status> {
    if pointer.is_null() || len.is_null() {
        return Err(Status::InvalidArgument);
    }

    // SAFETY: neither is null, and both are valid for writes by the caller's contract.
    unsafe {
        pointer.write(bytes);
        len.write(bytes_len);
    }

    Ok(())
}

/// The ABI version this library implements.
#[unsafe(no_mangle)]
pub extern "C" fn anydoc_abi_version() -> u32 {
    ABI_VERSION
}

/// Loads the embedded module once per process: `ModuleLoad` when this CPU or build cannot run it, with the runtime's
/// message in `message` and `message_len`; an empty message otherwise.
///
/// # Safety
///
/// `message` and `message_len` are null or valid for writes.
#[unsafe(no_mangle)]
pub unsafe extern "C" fn anydoc_init(message: *mut *const u8, message_len: *mut usize) -> i32 {
    guard(|| {
        let runtime = Runtime::global();
        let text = runtime.err().map_or("", |failure| failure.message.as_str());

        // SAFETY: the caller's contract of this function.
        unsafe { write_bytes(message, message_len, (text.as_ptr(), text.len())) }?;

        runtime.map(|_| ()).map_err(|failure| failure.status)
    })
}

/// Creates a session whose guest memory is capped at `max_memory_bytes` and whose every guest call ends after
/// `timeout_millis`; both are positive. Loads the module first when [`anydoc_init`] has not run, and fails with its
/// status when it cannot.
///
/// # Safety
///
/// `handle` is null or valid for writes.
#[unsafe(no_mangle)]
pub unsafe extern "C" fn anydoc_session_create(
    max_memory_bytes: u64,
    timeout_millis: u64,
    handle: *mut usize,
) -> i32 {
    guard(|| {
        if handle.is_null() || max_memory_bytes == 0 || timeout_millis == 0 {
            return Err(Status::InvalidArgument);
        }

        let runtime = Runtime::global().map_err(|failure| failure.status)?;

        let limits = Limits {
            max_memory_bytes,
            timeout: Duration::from_millis(timeout_millis),
        };

        let session = Session::create(runtime, limits).map_err(|failure| failure.status)?;
        let id = NEXT_HANDLE.fetch_add(1, Ordering::Relaxed);

        SESSIONS
            .lock()
            .map_err(|_| Status::Internal)?
            .insert(id, Arc::new(session));

        // SAFETY: the caller's contract of this function.
        unsafe { write(handle, id) }
    })
}

/// Allocates the input buffer of `len` bytes in guest memory and stores the file extension (at most
/// `MAX_EXTENSION_LEN` bytes, with or without the dot) after it. The caller writes the document into `*input`.
/// `MemoryLimit` when the buffer does not fit the session's memory limit.
///
/// # Safety
///
/// `extension` is null with `extension_len` 0, or valid for `extension_len` reads;
/// `input` is null or valid for writes.
#[unsafe(no_mangle)]
pub unsafe extern "C" fn anydoc_session_input(
    handle: usize,
    len: u64,
    extension: *const u8,
    extension_len: usize,
    input: *mut *mut u8,
) -> i32 {
    with_session(handle, |session| {
        if input.is_null() || (extension.is_null() && extension_len != 0) {
            return Err(Status::InvalidArgument);
        }

        let extension = match extension_len {
            0 => &[][..],
            // SAFETY: not null, and valid for `extension_len` reads by the caller's contract.
            _ => unsafe { slice::from_raw_parts(extension, extension_len) },
        };

        let pointer = session.input(len, extension)?;

        // SAFETY: the caller's contract of this function.
        unsafe { write(input, pointer) }
    })
}

/// Converts the input: `Ok`, a status of the document (unsupported, malformed, encrypted, ...), `MemoryLimit`,
/// `Timeout`, `Cancelled`, or `Internal` for a trap of the guest.
#[unsafe(no_mangle)]
pub extern "C" fn anydoc_session_convert(handle: usize) -> i32 {
    with_session(handle, Session::convert)
}

/// The UTF-8 Markdown of a successful conversion.
///
/// # Safety
///
/// `output` and `output_len` are null or valid for writes.
#[unsafe(no_mangle)]
pub unsafe extern "C" fn anydoc_session_output(
    handle: usize,
    output: *mut *const u8,
    output_len: *mut usize,
) -> i32 {
    with_session(handle, |session| {
        let bytes = session.output()?;

        // SAFETY: the caller's contract of this function.
        unsafe { write_bytes(output, output_len, bytes) }
    })
}

/// The UTF-8 message of the failed step; empty when nothing failed.
///
/// # Safety
///
/// `message` and `message_len` are null or valid for writes.
#[unsafe(no_mangle)]
pub unsafe extern "C" fn anydoc_session_error(
    handle: usize,
    message: *mut *const u8,
    message_len: *mut usize,
) -> i32 {
    with_session(handle, |session| {
        let bytes = session.error()?;

        // SAFETY: the caller's contract of this function.
        unsafe { write_bytes(message, message_len, bytes) }
    })
}

/// Cancels the session from any thread: a running conversion ends `Cancelled`, a later one does not start.
#[unsafe(no_mangle)]
pub extern "C" fn anydoc_session_cancel(handle: usize) -> i32 {
    with_session(handle, |session| {
        session.cancel();
        Ok(())
    })
}

/// Releases the session and every pointer it returned.
#[unsafe(no_mangle)]
pub extern "C" fn anydoc_session_free(handle: usize) -> i32 {
    guard(|| {
        let removed = SESSIONS
            .lock()
            .map_err(|_| Status::Internal)?
            .remove(&handle);

        removed.map(|_| ()).ok_or(Status::InvalidArgument)
    })
}
