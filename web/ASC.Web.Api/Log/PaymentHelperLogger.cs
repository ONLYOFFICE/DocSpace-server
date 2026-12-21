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

internal static partial class PaymentHelperLogger
{
    [LoggerMessage(LogLevel.Warning, "The gateway prices of model {revisionId} have no BYOK provider {provider}")]
    public static partial void WarningByokProviderNotPriced(this ILogger<PaymentHelper> logger, Guid revisionId, string provider);

    [LoggerMessage(LogLevel.Warning, "The clients of tenant {tenantId} were not told that the wallet changed")]
    public static partial void WarningWalletChangeNotSent(this ILogger<PaymentHelper> logger, int tenantId, Exception exception);

    [LoggerMessage(LogLevel.Warning, "The AI balance of tenant {tenantId} could not be read after the accounting service refused a change; the refusal is answered")]
    public static partial void WarningAiWalletNotReadAfterRefusal(this ILogger<PaymentHelper> logger, int tenantId, Exception exception);

    [LoggerMessage(LogLevel.Error, "The top-up of tenant {tenantId} failed in billing; whether the customer was charged is unknown")]
    public static partial void ErrorTopUpOutcomeUnknown(this ILogger<PaymentHelper> logger, int tenantId, Exception exception);

    [LoggerMessage(LogLevel.Warning, "The low-balance threshold of tenant {tenantId} was not saved after a top-up")]
    public static partial void WarningLowBalanceThresholdNotSaved(this ILogger<PaymentHelper> logger, int tenantId, Exception exception);
}
