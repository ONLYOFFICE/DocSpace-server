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

namespace ASC.Common.Web;

public class HttpException : Exception
{
    public int StatusCode { get; }

    public HttpException(int httpStatusCode)
    {
        StatusCode = httpStatusCode;
    }

    public HttpException(HttpStatusCode httpStatusCode)
    {
        StatusCode = (int)httpStatusCode;
    }

    public HttpException(int httpStatusCode, string message) : base(message)
    {
        StatusCode = httpStatusCode;
    }

    public HttpException(HttpStatusCode httpStatusCode, string message) : base(message)
    {
        StatusCode = (int)httpStatusCode;
    }

    public HttpException(int httpStatusCode, string message, Exception inner) : base(message, inner)
    {
        StatusCode = httpStatusCode;
    }

    public HttpException(HttpStatusCode httpStatusCode, string message, Exception inner) : base(message, inner)
    {
        StatusCode = (int)httpStatusCode;
    }
}

public class CustomHttpException : HttpException
{
    public CustomHttpException(HttpStatusCode httpStatusCode, string message) : base(httpStatusCode, message)
    {
    }

    // Keeps the cause for the code that inspects it after the status is chosen: background callers of a document service
    // conversion read the error code of the DocumentServiceException inside.
    public CustomHttpException(HttpStatusCode httpStatusCode, string message, Exception inner) : base(httpStatusCode, message, inner)
    {
    }
}

/// <summary>
/// A 502 for an address that a user of the portal chose: a photo URL, a storage account connected to the portal, a
/// Document Server address an admin is setting. It is a failure of that address, not of a service behind the portal,
/// so the handler does not log it as critical: any caller can repeat such a request while the address does not answer.
/// The message is the text the caller gets, so it never carries the message of the cause.
/// </summary>
public class UserAddressFailedException(string message, Exception inner = null)
    : CustomHttpException(HttpStatusCode.BadGateway, message, inner);
