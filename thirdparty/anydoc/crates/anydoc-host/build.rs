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

#[path = "src/engine.rs"]
mod engine;

use std::{
    env, fs,
    path::{Path, PathBuf},
    process::Command,
};
use wasmtime::Engine;

const GUEST_TARGET: &str = "wasm32-wasip1";

const X86_64_V2: [&str; 5] = [
    "has_sse3",
    "has_ssse3",
    "has_sse41",
    "has_sse42",
    "has_popcnt",
];

const CARGO_ENV_OF_THE_OUTER_BUILD: [&str; 6] = [
    "CARGO_ENCODED_RUSTFLAGS",
    "RUSTFLAGS",
    "CARGO_BUILD_RUSTFLAGS",
    "CARGO_TARGET_DIR",
    "CARGO_BUILD_TARGET",
    "RUSTC_WORKSPACE_WRAPPER",
];

fn main() {
    let manifest_dir = PathBuf::from(env::var("CARGO_MANIFEST_DIR").unwrap());
    let workspace = manifest_dir.join("../..");
    let out_dir = PathBuf::from(env::var("OUT_DIR").unwrap());
    let target = env::var("TARGET").unwrap();

    rerun_if_changed(&workspace);

    if target.ends_with("-apple-darwin") {
        println!("cargo::rustc-cdylib-link-arg=-Wl,-install_name,@rpath/libanydoc_host.dylib");
    }

    let wasm = build_guest(&workspace, &out_dir);
    let module = precompile(&wasm, &target);

    fs::write(out_dir.join("anydoc_guest.cwasm"), module).unwrap();
}

fn rerun_if_changed(workspace: &Path) {
    for path in [
        "Cargo.lock",
        "Cargo.toml",
        ".cargo/config.toml",
        "rust-toolchain.toml",
        "crates/anydoc-abi",
        "crates/anydoc-guest",
        "crates/anydoc-host/src/engine.rs",
    ] {
        println!("cargo::rerun-if-changed={}", workspace.join(path).display());
    }
}

fn build_guest(workspace: &Path, out_dir: &Path) -> PathBuf {
    let target_dir = out_dir.join("guest");
    let mut command = Command::new(env::var("CARGO").unwrap());

    command.current_dir(workspace).args([
        "build",
        "--release",
        "--locked",
        "--package",
        "anydoc-guest",
        "--target",
        GUEST_TARGET,
        "--target-dir",
    ]);
    command.arg(&target_dir);

    if env::var_os("CARGO_FEATURE_TEST_HOOKS").is_some() {
        command.args(["--features", "test-hooks"]);
    }

    let remaps: Vec<String> = env::var("CARGO_ENCODED_RUSTFLAGS")
        .unwrap_or_default()
        .split('\x1f')
        .filter(|flag| flag.starts_with("--remap-path-prefix="))
        .map(|flag| {
            assert!(!flag.contains('\''), "a quote in {flag}");
            format!("'{flag}'")
        })
        .collect();

    if !remaps.is_empty() {
        command.arg("--config").arg(format!(
            "target.{GUEST_TARGET}.rustflags=[{}]",
            remaps.join(",")
        ));
    }

    for name in CARGO_ENV_OF_THE_OUTER_BUILD {
        command.env_remove(name);
    }

    let status = command.status().expect("cargo could not be started");
    assert!(status.success(), "the guest build failed: {status}");

    target_dir
        .join(GUEST_TARGET)
        .join("release")
        .join("anydoc_guest.wasm")
}

fn precompile(wasm: &Path, target: &str) -> Vec<u8> {
    let mut config = engine::config(env::var("CARGO_CFG_TARGET_OS").unwrap() == "windows");

    config
        .target(target)
        .unwrap_or_else(|error| panic!("unsupported target {target}: {error}"));

    if target.starts_with("x86_64-") {
        for flag in X86_64_V2 {
            // SAFETY: CPU feature flags only, and Wasmtime refuses the module on a CPU without them.
            unsafe { config.cranelift_flag_enable(flag) };
        }
    }

    let engine = Engine::new(&config).unwrap();
    let bytes = fs::read(wasm).unwrap();

    engine.precompile_module(&bytes).unwrap_or_else(|error| {
        panic!("the guest could not be precompiled for {target}: {error:?}")
    })
}
