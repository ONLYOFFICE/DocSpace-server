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

internal static class AnyDocLibrary
{
    internal const uint AbiVersion = 1;

    private static readonly Lazy<bool> _initialization = new(Initialize, LazyThreadSafetyMode.ExecutionAndPublication);

    internal static void EnsureInitialized()
    {
        _ = _initialization.Value;
    }

    internal static void CheckAbiVersion(uint libraryVersion)
    {
        if (libraryVersion != AbiVersion)
        {
            throw new InvalidOperationException(
                $"ASC.AnyDoc expects ABI version {AbiVersion} of the native library anydoc_host, which implements version {libraryVersion}. The package carries a native library of another build.");
        }
    }

    internal static void CheckInit(int status, string message)
    {
        if (status != (int)AnyDocErrorCode.Ok)
        {
            throw new AnyDocException((AnyDocErrorCode)status, message);
        }
    }

    private static bool Initialize()
    {
        CheckAbiVersion(NativeMethods.AbiVersion());

        var status = NativeMethods.Init(out var message, out var messageLength);
        CheckInit(status, NativeMethods.ReadUtf8(message, messageLength));

        return true;
    }
}
