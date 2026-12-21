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

namespace ASC.AnyDoc;

/// <summary>
/// The status codes of the native library, one to one with <c>anydoc_abi::Status</c>.
/// </summary>
public enum AnyDocErrorCode
{
    /// <summary>The call succeeded.</summary>
    Ok = 0,

    /// <summary>The format is neither detected by content nor known by the extension.</summary>
    Unsupported = 1,

    /// <summary>The document has no text layer to read.</summary>
    NeedsOcr = 2,

    /// <summary>The document is damaged.</summary>
    Malformed = 3,

    /// <summary>The document is encrypted.</summary>
    Encrypted = 4,

    /// <summary>The document exceeds a limit of the converter itself.</summary>
    ResourceLimit = 5,

    /// <summary>A part the format requires is missing.</summary>
    MissingPart = 6,

    /// <summary>
    /// The document is damaged in a way the converter meets as a failed read of its own data, such as a PDF stream that
    /// ends before its rows do. The input lies in the sandbox's memory, so no storage is read.
    /// </summary>
    Io = 7,

    /// <summary>The input or the conversion exceeded the session's memory limit.</summary>
    MemoryLimit = 100,

    /// <summary>The conversion exceeded the session's timeout.</summary>
    Timeout = 101,

    /// <summary>The conversion was cancelled.</summary>
    Cancelled = 102,

    /// <summary>
    /// The converter crashed inside the sandbox (a trap or a panic of the guest), or the host failed: a lock poisoned by
    /// an earlier panic, an input the guest refused to allocate, a status or a memory range the guest returned that the
    /// host does not accept, an export of the module it did not find, the epoch thread that did not start, or a panic
    /// of the host itself. After a panic of the guest the message gives the panic's text and place, at most 1024 bytes,
    /// then the trap.
    /// </summary>
    Internal = 103,

    /// <summary>A call was out of order or had an invalid argument.</summary>
    InvalidArgument = 104,

    /// <summary>The embedded module cannot run on this CPU or with this build.</summary>
    ModuleLoad = 105,
}
