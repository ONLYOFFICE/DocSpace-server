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

use crate::{
    failure::{Failure, Interrupted},
    runtime::Runtime,
};
use anydoc_abi::{MAX_EXTENSION_LEN, Status};
use std::{
    ops::Range,
    sync::{
        Arc, Mutex, MutexGuard,
        atomic::{AtomicBool, Ordering},
    },
    time::{Duration, Instant},
};
use wasmtime::{
    Engine, Instance, Memory, ResourceLimiter, Store, StoreLimits, StoreLimitsBuilder, TypedFunc,
    UpdateDeadline, WasmParams, WasmResults,
};
use wasmtime_wasi::{WasiCtxBuilder, p1::WasiP1Ctx};

#[derive(Debug, Clone, Copy)]
pub struct Limits {
    pub max_memory_bytes: u64,
    pub timeout: Duration,
}

pub struct Session {
    engine: Engine,
    cancelled: Arc<AtomicBool>,
    state: Mutex<State>,
}

impl Session {
    pub fn create(runtime: &Runtime, limits: Limits) -> Result<Self, Failure> {
        let cancelled = Arc::new(AtomicBool::new(false));
        let max_memory_bytes = usize::try_from(limits.max_memory_bytes).unwrap_or(usize::MAX);

        let host = Host {
            wasi: WasiCtxBuilder::new().build_p1(),
            limiter: Limiter {
                inner: StoreLimitsBuilder::new()
                    .memory_size(max_memory_bytes)
                    .instances(1)
                    .memories(1)
                    .tables(1)
                    .table_elements(MAX_TABLE_ELEMENTS)
                    .build(),
                max_memory_bytes,
                memory_denied: false,
            },
            timeout: limits.timeout,
            deadline: Instant::now() + limits.timeout,
            cancelled: cancelled.clone(),
        };

        let mut store = Store::new(&runtime.engine, host);
        store.limiter(|host| &mut host.limiter);
        store.epoch_deadline_callback(|state| state.data().check_deadline());
        store.set_epoch_deadline(1);

        let instance = runtime
            .instance_pre
            .instantiate(&mut store)
            .map_err(|error| store.data().failure_of(error))?;

        let exports = Exports::of(&instance, &mut store)
            .map_err(|error| Failure::new(Status::Internal, format!("{error:#}")))?;
        let initialize = instance
            .get_typed_func::<(), ()>(&mut store, "_initialize")
            .map_err(|error| Failure::new(Status::Internal, format!("{error:#}")))?;

        call(&mut store, &initialize, ())?;

        let state = State {
            store,
            exports,
            stage: Stage::Ready,
        };

        Ok(Self {
            engine: runtime.engine.clone(),
            cancelled,
            state: Mutex::new(state),
        })
    }

    fn state(&self) -> Result<MutexGuard<'_, State>, Status> {
        self.state.lock().map_err(|_| Status::Internal)
    }

    pub fn input(&self, len: u64, extension: &[u8]) -> Result<*mut u8, Status> {
        let mut state = self.state()?;
        let result = state.input(len, extension);

        state.settle(result)
    }

    pub fn convert(&self) -> Result<(), Status> {
        let cancelled = self.cancelled.load(Ordering::Relaxed);
        let mut state = self.state()?;
        let result = state.convert(cancelled);

        state.settle(result)
    }

    pub fn output(&self) -> Result<(*const u8, usize), Status> {
        let state = self.state()?;
        let output = state.output().ok_or(Status::InvalidArgument)?;

        Ok((output.as_ptr(), output.len()))
    }

    pub fn error(&self) -> Result<(*const u8, usize), Status> {
        let state = self.state()?;
        let error = state.error();

        Ok((error.as_ptr(), error.len()))
    }

    pub fn cancel(&self) {
        self.cancelled.store(true, Ordering::Relaxed);
        self.engine.increment_epoch();
    }
}

pub struct Host {
    pub(crate) wasi: WasiP1Ctx,
    limiter: Limiter,
    timeout: Duration,
    deadline: Instant,
    cancelled: Arc<AtomicBool>,
}

impl Host {
    fn check_deadline(&self) -> wasmtime::Result<UpdateDeadline> {
        if self.cancelled.load(Ordering::Relaxed) {
            return Err(wasmtime::Error::new(Interrupted::Cancelled));
        }

        if Instant::now() >= self.deadline {
            return Err(wasmtime::Error::new(Interrupted::Timeout));
        }

        Ok(UpdateDeadline::Continue(1))
    }

    fn failure_of(&self, error: wasmtime::Error) -> Failure {
        if let Some(interrupted) = error.downcast_ref::<Interrupted>() {
            let status = match interrupted {
                Interrupted::Timeout => Status::Timeout,
                Interrupted::Cancelled => Status::Cancelled,
            };

            return Failure::new(status, interrupted.to_string());
        }

        self.limited(Failure::new(Status::Internal, format!("{error:?}")))
    }

    fn limited(&self, failure: Failure) -> Failure {
        if !self.limiter.memory_denied {
            return failure;
        }

        Failure::new(
            Status::MemoryLimit,
            format!(
                "the conversion exceeded the memory limit of {} bytes: {}",
                self.limiter.max_memory_bytes, failure.message
            ),
        )
    }
}

const MAX_TABLE_ELEMENTS: usize = 10_000;

struct Limiter {
    inner: StoreLimits,
    max_memory_bytes: usize,
    memory_denied: bool,
}

impl ResourceLimiter for Limiter {
    fn memory_growing(
        &mut self,
        current: usize,
        desired: usize,
        maximum: Option<usize>,
    ) -> wasmtime::Result<bool> {
        let allowed = self.inner.memory_growing(current, desired, maximum)?;
        self.memory_denied |= !allowed;

        Ok(allowed)
    }

    fn table_growing(
        &mut self,
        current: usize,
        desired: usize,
        maximum: Option<usize>,
    ) -> wasmtime::Result<bool> {
        self.inner.table_growing(current, desired, maximum)
    }

    fn instances(&self) -> usize {
        self.inner.instances()
    }

    fn tables(&self) -> usize {
        self.inner.tables()
    }

    fn memories(&self) -> usize {
        self.inner.memories()
    }
}

struct Exports {
    memory: Memory,
    alloc_input: TypedFunc<(u32, u32), u32>,
    convert: TypedFunc<(), i32>,
    output_ptr: TypedFunc<(), u32>,
    output_len: TypedFunc<(), u32>,
    error_ptr: TypedFunc<(), u32>,
    error_len: TypedFunc<(), u32>,
}

impl Exports {
    fn of(instance: &Instance, store: &mut Store<Host>) -> wasmtime::Result<Self> {
        Ok(Self {
            memory: instance
                .get_memory(&mut *store, "memory")
                .ok_or_else(|| wasmtime::format_err!("the module exports no memory"))?,
            alloc_input: instance.get_typed_func(&mut *store, "alloc_input")?,
            convert: instance.get_typed_func(&mut *store, "convert")?,
            output_ptr: instance.get_typed_func(&mut *store, "output_ptr")?,
            output_len: instance.get_typed_func(&mut *store, "output_len")?,
            error_ptr: instance.get_typed_func(&mut *store, "error_ptr")?,
            error_len: instance.get_typed_func(&mut *store, "error_len")?,
        })
    }
}

enum Stage {
    Ready,
    Loaded,
    Converted(Range<usize>),
    Failed(String),
}

enum Error {
    Misuse,
    Failed(Failure),
}

impl From<Failure> for Error {
    fn from(failure: Failure) -> Self {
        Self::Failed(failure)
    }
}

fn call<P: WasmParams, R: WasmResults>(
    store: &mut Store<Host>,
    function: &TypedFunc<P, R>,
    params: P,
) -> Result<R, Failure> {
    let host = store.data_mut();
    host.deadline = Instant::now() + host.timeout;
    store.set_epoch_deadline(1);

    function
        .call(&mut *store, params)
        .map_err(|error| store.data().failure_of(error))
}

struct State {
    store: Store<Host>,
    exports: Exports,
    stage: Stage,
}

impl State {
    fn guest_range(&self, offset: u32, len: usize) -> Result<Range<usize>, Failure> {
        let start = offset as usize;

        start
            .checked_add(len)
            .filter(|end| *end <= self.exports.memory.data_size(&self.store))
            .map(|end| start..end)
            .ok_or_else(|| {
                Failure::new(
                    Status::Internal,
                    format!("the guest returned a range outside its memory: {start} + {len}"),
                )
            })
    }

    fn settle<T>(&mut self, result: Result<T, Error>) -> Result<T, Status> {
        result.map_err(|error| match error {
            Error::Misuse => Status::InvalidArgument,
            Error::Failed(failure) => {
                self.stage = Stage::Failed(failure.message);
                failure.status
            }
        })
    }

    fn input(&mut self, len: u64, extension: &[u8]) -> Result<*mut u8, Error> {
        if !matches!(self.stage, Stage::Ready) || extension.len() > MAX_EXTENSION_LEN {
            return Err(Error::Misuse);
        }

        let extension_len = extension.len() as u32;

        let Some(document_len) = u32::try_from(len)
            .ok()
            .filter(|len| len.checked_add(extension_len).is_some())
        else {
            return Err(Failure::new(
                Status::MemoryLimit,
                format!("an input of {len} bytes does not fit the guest memory"),
            )
            .into());
        };

        let offset = call(
            &mut self.store,
            &self.exports.alloc_input,
            (document_len, extension_len),
        )
        .map_err(|failure| self.with_panic_message(failure))?;

        if offset == 0 {
            let limiter = &self.store.data().limiter;

            let failure = if limiter.memory_denied {
                Failure::new(
                    Status::MemoryLimit,
                    format!(
                        "an input of {len} bytes exceeds the memory limit of {} bytes",
                        limiter.max_memory_bytes
                    ),
                )
            } else {
                Failure::new(Status::Internal, "the guest refused to allocate the input")
            };

            return Err(failure.into());
        }

        let range = self.guest_range(offset, (document_len + extension_len) as usize)?;

        let memory = self.exports.memory.data_mut(&mut self.store);
        let (document, tail) = memory[range].split_at_mut(document_len as usize);
        tail.copy_from_slice(extension);
        let pointer = document.as_mut_ptr();

        self.stage = Stage::Loaded;

        Ok(pointer)
    }

    fn convert(&mut self, cancelled: bool) -> Result<(), Error> {
        if !matches!(self.stage, Stage::Loaded) {
            return Err(Error::Misuse);
        }

        if cancelled {
            return Err(Failure::new(Status::Cancelled, Interrupted::Cancelled.to_string()).into());
        }

        let code = call(&mut self.store, &self.exports.convert, ())
            .map_err(|failure| self.with_panic_message(failure))?;

        let status = Status::from_code(code).ok_or_else(|| {
            Failure::new(
                Status::Internal,
                format!("the guest returned an unknown status {code}"),
            )
        })?;

        if status != Status::Ok {
            let failure = self.guest_failure(status)?;
            return Err(failure.into());
        }

        let offset = call(&mut self.store, &self.exports.output_ptr, ())
            .map_err(|failure| self.with_panic_message(failure))?;
        let len = call(&mut self.store, &self.exports.output_len, ())
            .map_err(|failure| self.with_panic_message(failure))?;

        self.stage = Stage::Converted(self.guest_range(offset, len as usize)?);

        Ok(())
    }

    fn guest_failure(&mut self, status: Status) -> Result<Failure, Failure> {
        let message = self.guest_error()?;

        Ok(self.store.data().limited(Failure::new(status, message)))
    }

    fn guest_error(&mut self) -> Result<String, Failure> {
        let offset = call(&mut self.store, &self.exports.error_ptr, ())?;
        let len = call(&mut self.store, &self.exports.error_len, ())?;
        let range = self.guest_range(offset, len as usize)?;

        Ok(String::from_utf8_lossy(&self.exports.memory.data(&self.store)[range]).into_owned())
    }

    // After a trap the guest's error exports return the message and place of the panic that caused it, if any.
    fn with_panic_message(&mut self, failure: Failure) -> Failure {
        if matches!(failure.status, Status::Timeout | Status::Cancelled) {
            return failure;
        }

        match self.guest_error() {
            Ok(panic) if !panic.is_empty() => {
                Failure::new(failure.status, format!("{panic}\n\n{}", failure.message))
            }
            _ => failure,
        }
    }

    fn output(&self) -> Option<&[u8]> {
        match &self.stage {
            Stage::Converted(range) => Some(&self.exports.memory.data(&self.store)[range.clone()]),
            _ => None,
        }
    }

    fn error(&self) -> &str {
        match &self.stage {
            Stage::Failed(message) => message,
            _ => "",
        }
    }
}
