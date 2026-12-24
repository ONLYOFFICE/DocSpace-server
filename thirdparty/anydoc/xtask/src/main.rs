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

const ZIG_VERSION: &str = "0.17.1";

const ZIGBUILD_VERSION: &str = "0.25.0";

const HOST_PACKAGE: &str = "anydoc-host";

const RUNTIMES_DIR: &str = "src/ASC.AnyDoc/runtimes";

const NOTICES: &str = "src/ASC.AnyDoc/THIRD-PARTY-NOTICES.txt";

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
    "usage: cargo xtask build-native --rid <win-x64|linux-x64|linux-arm64|osx-arm64>
       cargo xtask notices";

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
        ["notices"] => notices(),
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
    let target_dir = workspace.join("target");
    let cargo = env::var_os("CARGO").unwrap_or_else(|| "cargo".into());
    let mut command = Command::new(cargo);

    let target = match rid.linker {
        Linker::Cargo => {
            command.arg("build");
            rid.triple.to_owned()
        }
        Linker::Zig => {
            check_zigbuild()?;
            command
                .arg("zigbuild")
                .env("CARGO_ZIGBUILD_ZIG_COMMAND", zig()?);
            format!("{}.{GLIBC}", rid.triple)
        }
    };

    command
        .current_dir(&workspace)
        .env("CARGO_ENCODED_RUSTFLAGS", remap_path_prefixes(&workspace)?)
        .args(["--release", "--locked", "--package", HOST_PACKAGE])
        .arg("--target-dir")
        .arg(&target_dir)
        .arg("--target")
        .arg(&target);

    let status = command
        .status()
        .map_err(|error| format!("cargo could not be started: {error}"))?;

    if !status.success() {
        return Err(format!(
            "the build of {HOST_PACKAGE} for {target} failed: {status}"
        ));
    }

    let built = target_dir
        .join(rid.triple)
        .join("release")
        .join(rid.library);
    let destination = workspace.join(RUNTIMES_DIR).join(rid.name).join("native");

    copy(&built, &destination)
}

fn notices() -> Result<(), String> {
    let workspace = workspace();
    let cargo = env::var_os("CARGO").unwrap_or_else(|| "cargo".into());

    let status = Command::new(cargo)
        .current_dir(&workspace)
        .args([
            "about",
            "generate",
            "--workspace",
            "--locked",
            "--fail",
            "--config",
            "about.toml",
            "--output-file",
            NOTICES,
            "about.hbs",
        ])
        .status()
        .map_err(|error| format!("cargo could not be started: {error}"))?;

    if !status.success() {
        return Err(format!("cargo about failed: {status}"));
    }

    println!("{}", workspace.join(NOTICES).display());
    Ok(())
}

fn remap_path_prefixes(workspace: &Path) -> Result<String, String> {
    let cargo_home = env::var_os("CARGO_HOME")
        .map(PathBuf::from)
        .or_else(|| env::home_dir().map(|home| home.join(".cargo")))
        .ok_or("the cargo home could not be found")?;

    Ok([(cargo_home.as_path(), "/cargo"), (workspace, "/anydoc")]
        .iter()
        .map(|(from, to)| format!("--remap-path-prefix={}={to}", from.display()))
        .collect::<Vec<_>>()
        .join("\x1f"))
}

fn check_zigbuild() -> Result<(), String> {
    let version = run_for_output(Path::new("cargo-zigbuild"), "--version")?;
    let expected = format!("cargo-zigbuild {ZIGBUILD_VERSION}");

    if version != expected {
        return Err(format!("{expected} is required, found {version}"));
    }

    Ok(())
}

fn zig() -> Result<PathBuf, String> {
    let name = env::var_os("CARGO_ZIGBUILD_ZIG_PATH").unwrap_or_else(|| "zig".into());
    let zig = find_program(Path::new(&name))
        .ok_or_else(|| format!("{} could not be found", name.display()))?;
    let version = run_for_output(&zig, "version")?;

    if version != ZIG_VERSION {
        return Err(format!(
            "zig {ZIG_VERSION} is required, {} is {version}",
            zig.display()
        ));
    }

    Ok(zig)
}

fn find_program(name: &Path) -> Option<PathBuf> {
    if name.components().count() > 1 {
        return std::path::absolute(name).ok().filter(|path| path.is_file());
    }

    let file = format!("{}{}", name.display(), env::consts::EXE_SUFFIX);

    env::split_paths(&env::var_os("PATH")?)
        .map(|directory| directory.join(&file))
        .find(|path| path.is_file())
}

fn run_for_output(program: &Path, arg: &str) -> Result<String, String> {
    let output = Command::new(program)
        .arg(arg)
        .output()
        .map_err(|error| format!("{} could not be started: {error}", program.display()))?;

    if !output.status.success() {
        return Err(format!(
            "{} {arg} failed: {}",
            program.display(),
            output.status
        ));
    }

    Ok(String::from_utf8_lossy(&output.stdout).trim().to_owned())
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
