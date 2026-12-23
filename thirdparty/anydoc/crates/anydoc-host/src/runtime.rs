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

use crate::{engine, failure::Failure, session::Host};
use anydoc_abi::Status;
use std::{sync::OnceLock, thread, time::Duration};
use wasmtime::{Config, Engine, InstancePre, Linker, Module};

pub const EPOCH_TICK: Duration = Duration::from_millis(10);

const WINDOWS: bool = cfg!(target_os = "windows");

static EMBEDDED_MODULE: &[u8] = include_bytes!(concat!(env!("OUT_DIR"), "/anydoc_guest.cwasm"));

static GLOBAL: OnceLock<Result<Runtime, Failure>> = OnceLock::new();

pub struct Runtime {
    pub(crate) engine: Engine,
    pub(crate) instance_pre: InstancePre<Host>,
}

impl Runtime {
    pub fn global() -> Result<&'static Self, &'static Failure> {
        GLOBAL
            .get_or_init(|| Self::new(&engine::config(WINDOWS)))
            .as_ref()
    }

    fn new(config: &Config) -> Result<Self, Failure> {
        let engine = Engine::new(config).map_err(module_load)?;

        // SAFETY: the bytes are the unmodified output of `Engine::precompile_module` in build.rs.
        let module =
            unsafe { Module::deserialize(&engine, EMBEDDED_MODULE) }.map_err(module_load)?;

        let mut linker = Linker::new(&engine);
        wasmtime_wasi::p1::add_to_linker_sync(&mut linker, |host: &mut Host| &mut host.wasi)
            .map_err(module_load)?;
        let instance_pre = linker.instantiate_pre(&module).map_err(module_load)?;

        start_epoch_ticker(&engine)?;

        Ok(Self {
            engine,
            instance_pre,
        })
    }
}

fn module_load(error: wasmtime::Error) -> Failure {
    Failure::new(
        Status::ModuleLoad,
        format!("the embedded module cannot be loaded: {error:#}"),
    )
}

fn start_epoch_ticker(engine: &Engine) -> Result<(), Failure> {
    let engine = engine.weak();

    thread::Builder::new()
        .name("anydoc-epoch".to_owned())
        .spawn(move || {
            loop {
                thread::sleep(EPOCH_TICK);

                let Some(engine) = engine.upgrade() else {
                    break;
                };
                engine.increment_epoch();
            }
        })
        .map(|_| ())
        .map_err(|error| {
            Failure::new(
                Status::Internal,
                format!("the epoch thread cannot be started: {error}"),
            )
        })
}

#[cfg(test)]
mod tests {
    use super::*;

    #[test]
    fn embedded_module_loads_with_the_engine_settings_it_was_built_with() {
        assert!(Runtime::new(&engine::config(WINDOWS)).is_ok());
    }

    #[test]
    fn module_built_with_other_engine_settings_is_refused_with_a_message() {
        let mut config = engine::config(WINDOWS);
        config.epoch_interruption(false);

        let Err(failure) = Runtime::new(&config) else {
            panic!("the module was accepted");
        };

        assert_eq!(failure.status, Status::ModuleLoad);
        assert!(failure.message.contains("epoch"), "{}", failure.message);
    }

    #[test]
    fn module_built_for_another_trap_mode_is_refused_with_a_message() {
        let Err(failure) = Runtime::new(&engine::config(!WINDOWS)) else {
            panic!("the module was accepted");
        };

        assert_eq!(failure.status, Status::ModuleLoad);
        assert!(
            failure.message.contains("Signals-based traps"),
            "{}",
            failure.message
        );
    }

    #[cfg(target_arch = "x86_64")]
    #[test]
    fn module_built_for_x86_64_v2_is_refused_on_a_cpu_without_one_of_its_features() {
        thread_local! {
            static MISSING: std::cell::Cell<&'static str> = const { std::cell::Cell::new("") };
        }

        fn detect(feature: &str) -> Option<bool> {
            Some(MISSING.with(|missing| missing.get()) != feature)
        }

        for feature in ["sse3", "ssse3", "sse4.1", "sse4.2", "popcnt"] {
            MISSING.with(|missing| missing.set(feature));
            let mut config = engine::config(WINDOWS);

            // SAFETY: the engine only loads the module, it runs none of its code.
            unsafe { config.detect_host_feature(detect) };

            let Err(failure) = Runtime::new(&config) else {
                panic!("the module was accepted without {feature}");
            };

            assert_eq!(failure.status, Status::ModuleLoad, "{feature}");
            assert!(
                failure.message.contains("not available on the host"),
                "{feature}: {}",
                failure.message
            );
        }
    }

    #[test]
    fn traps_are_raised_by_the_cpu_everywhere_but_on_windows() {
        for windows in [true, false] {
            let engine = Engine::new(&engine::config(windows)).unwrap();

            assert_eq!(
                engine.get_signals_based_traps(),
                !windows,
                "windows: {windows}"
            );
        }
    }
}
