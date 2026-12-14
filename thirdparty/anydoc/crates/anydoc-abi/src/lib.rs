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

#![no_std]

pub const ABI_VERSION: u32 = 1;

#[repr(i32)]
#[derive(Clone, Copy, Debug, PartialEq, Eq)]
pub enum Status {
    Ok = 0,
    Unsupported = 1,
    NeedsOcr = 2,
    Malformed = 3,
    Encrypted = 4,
    ResourceLimit = 5,
    MissingPart = 6,
    Io = 7,
    MemoryLimit = 100,
    Timeout = 101,
    Cancelled = 102,
    Internal = 103,
    InvalidArgument = 104,
}

#[cfg(test)]
mod tests {
    use super::*;

    const ALL: [Status; 13] = [
        Status::Ok,
        Status::Unsupported,
        Status::NeedsOcr,
        Status::Malformed,
        Status::Encrypted,
        Status::ResourceLimit,
        Status::MissingPart,
        Status::Io,
        Status::MemoryLimit,
        Status::Timeout,
        Status::Cancelled,
        Status::Internal,
        Status::InvalidArgument,
    ];

    fn pinned(status: Status) -> i32 {
        match status {
            Status::Ok => 0,
            Status::Unsupported => 1,
            Status::NeedsOcr => 2,
            Status::Malformed => 3,
            Status::Encrypted => 4,
            Status::ResourceLimit => 5,
            Status::MissingPart => 6,
            Status::Io => 7,
            Status::MemoryLimit => 100,
            Status::Timeout => 101,
            Status::Cancelled => 102,
            Status::Internal => 103,
            Status::InvalidArgument => 104,
        }
    }

    #[test]
    fn every_status_keeps_its_numeric_value() {
        for status in ALL {
            assert_eq!(status as i32, pinned(status), "{status:?}");
        }
    }

    #[test]
    fn abi_version_is_pinned() {
        assert_eq!(ABI_VERSION, 1);
    }
}
