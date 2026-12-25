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

internal static partial class NativeMethods
{
    private const string Library = "anydoc_host";

    [LibraryImport(Library, EntryPoint = "anydoc_abi_version")]
    internal static partial uint AbiVersion();

    [LibraryImport(Library, EntryPoint = "anydoc_init")]
    internal static partial int Init(out nint message, out nuint messageLength);

    [LibraryImport(Library, EntryPoint = "anydoc_session_create")]
    internal static partial int SessionCreate(ulong maxMemoryBytes, ulong timeoutMillis, out AnyDocSessionHandle handle);

    [LibraryImport(Library, EntryPoint = "anydoc_session_input")]
    internal static unsafe partial int SessionInput(AnyDocSessionHandle handle, ulong length, byte* extension, nuint extensionLength, out nint input);

    [LibraryImport(Library, EntryPoint = "anydoc_session_convert")]
    internal static partial int SessionConvert(AnyDocSessionHandle handle);

    [LibraryImport(Library, EntryPoint = "anydoc_session_output")]
    internal static partial int SessionOutput(AnyDocSessionHandle handle, out nint output, out nuint outputLength);

    [LibraryImport(Library, EntryPoint = "anydoc_session_error")]
    internal static partial int SessionError(AnyDocSessionHandle handle, out nint message, out nuint messageLength);

    [LibraryImport(Library, EntryPoint = "anydoc_session_cancel")]
    internal static partial int SessionCancel(AnyDocSessionHandle handle);

    [LibraryImport(Library, EntryPoint = "anydoc_session_free")]
    internal static partial int SessionFree(nint handle);

    internal static unsafe string ReadUtf8(nint pointer, nuint length)
    {
        return length == 0 ? string.Empty : Encoding.UTF8.GetString((byte*)pointer, checked((int)length));
    }
}
