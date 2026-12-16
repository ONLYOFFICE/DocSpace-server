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

use std::{
    env,
    ffi::OsString,
    fs,
    path::{Path, PathBuf},
    process::{Command, ExitCode},
};

const GLIBC: &str = "2.27";

const HOST_PACKAGE: &str = "anydoc-host";

const RUNTIMES_DIR: &str = "src/ASC.AnyDoc/runtimes";

struct Rid {
    name: &'static str,
    triple: &'static str,
    linker: Linker,
    library: &'static str,
}

#[derive(Clone, Copy)]
enum Linker {
    Cargo,
    Zig,
}

const RIDS: [Rid; 4] = [
    Rid {
        name: "win-x64",
        triple: "x86_64-pc-windows-msvc",
        linker: Linker::Cargo,
        library: "anydoc_host.dll",
    },
    Rid {
        name: "linux-x64",
        triple: "x86_64-unknown-linux-gnu",
        linker: Linker::Zig,
        library: "libanydoc_host.so",
    },
    Rid {
        name: "linux-arm64",
        triple: "aarch64-unknown-linux-gnu",
        linker: Linker::Zig,
        library: "libanydoc_host.so",
    },
    Rid {
        name: "osx-arm64",
        triple: "aarch64-apple-darwin",
        linker: Linker::Cargo,
        library: "libanydoc_host.dylib",
    },
];

const USAGE: &str =
    "usage: cargo xtask build-native --rid <win-x64|linux-x64|linux-arm64|osx-arm64>";

fn main() -> ExitCode {
    match run(env::args_os().skip(1).collect()) {
        Ok(()) => ExitCode::SUCCESS,
        Err(message) => {
            eprintln!("error: {message}");
            ExitCode::FAILURE
        }
    }
}

fn run(args: Vec<OsString>) -> Result<(), String> {
    let args: Vec<String> = args
        .into_iter()
        .map(|arg| {
            arg.into_string()
                .map_err(|arg| format!("not UTF-8: {arg:?}"))
        })
        .collect::<Result<_, _>>()?;

    match args
        .iter()
        .map(String::as_str)
        .collect::<Vec<_>>()
        .as_slice()
    {
        ["build-native", "--rid", rid] => build_native(find_rid(rid)?),
        _ => Err(USAGE.to_owned()),
    }
}

fn find_rid(name: &str) -> Result<&'static Rid, String> {
    RIDS.iter().find(|rid| rid.name == name).ok_or_else(|| {
        let known: Vec<&str> = RIDS.iter().map(|rid| rid.name).collect();
        format!("unknown RID {name}; known: {}", known.join(", "))
    })
}

fn build_native(rid: &Rid) -> Result<(), String> {
    let workspace = workspace();
    let cargo = env::var_os("CARGO").unwrap_or_else(|| "cargo".into());
    let mut command = Command::new(cargo);

    let target = match rid.linker {
        Linker::Cargo => {
            command.arg("build");
            rid.triple.to_owned()
        }
        Linker::Zig => {
            command.arg("zigbuild");
            format!("{}.{GLIBC}", rid.triple)
        }
    };

    command
        .current_dir(&workspace)
        .args([
            "--release",
            "--locked",
            "--package",
            HOST_PACKAGE,
            "--target",
        ])
        .arg(&target);

    let status = command
        .status()
        .map_err(|error| format!("cargo could not be started: {error}"))?;

    if !status.success() {
        return Err(format!(
            "the build of {HOST_PACKAGE} for {target} failed: {status}"
        ));
    }

    let built = workspace
        .join("target")
        .join(rid.triple)
        .join("release")
        .join(rid.library);
    let destination = workspace.join(RUNTIMES_DIR).join(rid.name).join("native");

    copy(&built, &destination)
}

fn copy(file: &Path, directory: &Path) -> Result<(), String> {
    fs::create_dir_all(directory)
        .map_err(|error| format!("{} could not be created: {error}", directory.display()))?;

    let destination = directory.join(file.file_name().unwrap());

    fs::copy(file, &destination).map_err(|error| {
        format!(
            "{} could not be copied to {}: {error}",
            file.display(),
            destination.display()
        )
    })?;

    println!("{}", destination.display());
    Ok(())
}

fn workspace() -> PathBuf {
    Path::new(env!("CARGO_MANIFEST_DIR"))
        .parent()
        .unwrap()
        .to_path_buf()
}
