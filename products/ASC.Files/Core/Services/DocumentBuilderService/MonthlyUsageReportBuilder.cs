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

namespace ASC.Files.Core.Services.DocumentBuilderService;

/// <summary>
/// Aggregated usage grouped by month.
/// </summary>
[Scope]
public class MonthlyUsageReportBuilder(
    TenantManager tenantManager,
    UserManager userManager,
    TenantUtil tenantUtil,
    TempPath tempPath,
    ReportHeaderService reportHeaderService,
    TariffService tariffService)
    : CustomerReportBuilderBase(tenantManager, userManager, tenantUtil, tempPath, reportHeaderService)
{
    protected override Task<DocumentBuilderInputData> BuildCoreAsync(RenderContext context, CustomerOperationsReportTaskData taskData)
    {
        var columns = new List<ReportColumn>
        {
            new(Resource.AccountingCustomerOperationMonth),
            new(Resource.AccountingCustomerOperationDebit, ReportColumnAlign.Right, Sum: true),
            new(Resource.AccountingCustomerOperationCurrency, Currency: true)
        };

        var definition = new ReportDefinition(
            Resource.AccountingMonthlyUsageReportSheetName,
            Resource.AccountingMonthlyUsageReportSheetName,
            Resource.AccountingMonthlyUsageReportName,
            columns,
            async writer =>
            {
                var filter = new MonthlyUsageFilter
                {
                    UtcStartDate = context.UtcStartDate,
                    UtcEndDate = context.UtcEndDate,
                    TimeZone = context.Tenant.TimeZone ?? "UTC"
                };

                var records = await tariffService.GetCustomerMonthlyUsageAsync(context.Tenant.Id, filter);

                if (records is { Count: > 0 })
                {
                    var months = GetPeriodMonths(
                        TenantUtil.DateTimeFromUtc(context.UtcStartDate),
                        TenantUtil.DateTimeFromUtc(context.UtcEndDate),
                        TenantUtil.DateTimeNow());

                    await writer.WriteAsync(SerializeMonthly(months, records, context.Culture, context.Options));
                }
            });

        return RenderAsync(context, definition);
    }

    // The rows the client shows for the period: every month of it in the portal's time zone, never
    // past the current one, the newest first. Billing returns only the months with spending.
    private static List<DateTime> GetPeriodMonths(DateTime localStartDate, DateTime localEndDate, DateTime localNow)
    {
        var firstMonth = new DateTime(localStartDate.Year, localStartDate.Month, 1);
        var endMonth = new DateTime(localEndDate.Year, localEndDate.Month, 1);
        var currentMonth = new DateTime(localNow.Year, localNow.Month, 1);
        var lastMonth = endMonth < currentMonth ? endMonth : currentMonth;

        var months = new List<DateTime>();

        for (var month = lastMonth; month >= firstMonth; month = month.AddMonths(-1))
        {
            months.Add(month);
        }

        return months;
    }

    internal static string SerializeMonthly(List<DateTime> months, List<CustomerMonthlyUsage> records, CultureInfo culture, JsonSerializerOptions jsonSerializerOptions)
    {
        var sb = new StringBuilder();

        var recordsByMonth = records.ToLookup(r => (r.Year, r.Month));

        // A month without spending is a zero row in the currency of the first record, as on the client.
        var fallbackCurrency = records[0].Currency;

        foreach (var month in months)
        {
            // a month with spending in several currencies has a row for each of them
            var rows = recordsByMonth[(month.Year, month.Month)]
                .Select(r => (r.TotalAmount, r.Currency))
                .DefaultIfEmpty((TotalAmount: 0m, Currency: fallbackCurrency));

            foreach (var (amount, currency) in rows)
            {
                var properties = new List<PropertyValue>
                {
                    new(month.ToString("MMMM yyyy", culture), "@"),
                    MoneyValue(amount),
                    new(currency, "@")
                };

                _ = sb.AppendLine(JsonSerializer.Serialize(properties, jsonSerializerOptions) + ",");
            }
        }

        return sb.ToString();
    }
}
