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


namespace ASC.Web.Api.Log;

internal static partial class PaymentControllerLogger
{
    [LoggerMessage(LogLevel.Error, "The top-ups of tenant {tenantId} could not be read from the accounting service")]
    public static partial void ErrorTopUpsNotRead(this ILogger<PaymentController> logger, int tenantId, Exception exception);

    [LoggerMessage(LogLevel.Error, "The top-up {depositId} of tenant {tenantId} could not be read from the accounting service")]
    public static partial void ErrorTopUpNotRead(this ILogger<PaymentController> logger, int tenantId, long depositId, Exception exception);

    [LoggerMessage(LogLevel.Warning, "The amount to pay in {currency} could not be read again after the subscription of tenant {tenantId} was moved to the wallet, it is taken as unchanged")]
    public static partial void WarningAmountNotReadAfterTheMove(this ILogger<PaymentController> logger, int tenantId, string currency, Exception exception);

    [LoggerMessage(LogLevel.Error, "The invoice link of the top-up {depositId} of tenant {tenantId} could not be read from the billing service")]
    public static partial void ErrorInvoiceLinkNotRead(this ILogger<PaymentController> logger, int tenantId, long depositId, Exception exception);
}
