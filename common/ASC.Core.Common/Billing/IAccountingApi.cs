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

namespace ASC.Core.Billing;

/// <summary>
/// Type-safe REST contract for the external accounting service, implemented by Refit.
/// All paths are relative — the base address, authentication and resilience are configured in
/// <see cref="AccountingHttpClientExtension.AddAccountingHttpClient"/>. The public wrapper is <see cref="AccountingClient"/>.
/// </summary>
public interface IAccountingApi
{
    [Get("/customer/by-name/{portalId}/balance")]
    Task<Balance> GetCustomerBalanceAsync(string portalId, CancellationToken cancellationToken = default);

    [Get("/customer/by-name/{portalId}/goodwill")]
    Task<GoodwillBalance> GetCustomerGoodwillAsync(string portalId, CancellationToken cancellationToken = default);

    [Get("/customer/by-name/{portalId}/ai-balance")]
    Task<AiBalance> GetCustomerAiBalanceAsync(string portalId, CancellationToken cancellationToken = default);

    [Put("/customer/by-name/{portalId}/ai-fallback")]
    Task<AiBalance> UpdateCustomerAiFallbackAsync(string portalId, [Body] AiFallbackUpdateOperation data);

    [Post("/operation/ai-credit")]
    Task<AiTransferResult> TopUpAiWalletAsync([Body] AiTransferOperation data);

    [Post("/operation/ai-debit")]
    Task<AiTransferResult> WithdrawFromAiWalletAsync([Body] AiTransferOperation data);

    [Post("/session/open")]
    Task<Session> OpenCustomerSessionAsync([Body] SessionOpenOperation data);

    [Post("/session/{sessionId}/close")]
    Task CloseCustomerSessionAsync(long sessionId);

    [Post("/session/{sessionId}/extend")]
    Task<Session> ExtendCustomerSessionAsync(long sessionId, [Body] SessionExtendOperation data);

    [Post("/session/complete")]
    Task CompleteCustomerSessionAsync([Body] SessionCompleteOperation data);

    [Get("/customer/by-name/{portalId}/operations")]
    Task<Report> GetCustomerOperationsAsync(string portalId, [Query] OperationFilter filter);

    [Get("/customer/by-name/{portalId}/usage/monthly")]
    Task<List<CustomerMonthlyUsage>> GetCustomerMonthlyUsageAsync(string portalId, [Query] MonthlyUsageFilter filter);

    [Get("/customer/by-name/{portalId}/usage")]
    Task<UsageReport> GetCustomerServiceUsageAsync(string portalId, UsageFilter filter);

    /// <summary>
    /// All operations matching the filter, page by page. Refit generates the loop: every page is a request with
    /// the next <paramref name="offset"/>, which advances by the items received and stops at
    /// <see cref="BaseReport{T}.TotalQuantity"/> or on an empty page. Leave <see cref="PagedFilter.Offset"/> unset -
    /// the offset travels in its own query parameter.
    /// </summary>
    [Get("/customer/by-name/{portalId}/operations")]
    [Paged(Items = nameof(Report.Collection), Total = nameof(Report.TotalQuantity))]
    PagedEnumerable<Report, Operation> GetCustomerOperationPages(string portalId, [Query] OperationFilter filter, [PageToken, AliasAs("offset")] int offset = 0);

    /// <summary>
    /// All service usage records matching the filter, page by page; paging as in <see cref="GetCustomerOperationPages"/>.
    /// </summary>
    [Get("/customer/by-name/{portalId}/usage")]
    [Paged(Items = nameof(UsageReport.Collection), Total = nameof(UsageReport.TotalQuantity))]
    PagedEnumerable<UsageReport, CustomerServiceUsage> GetCustomerServiceUsagePages(string portalId, UsageFilter filter, [PageToken, AliasAs("offset")] int offset = 0);

    [Get("/customer/by-name/{portalId}/deposits")]
    Task<DepositReport> GetCustomerDepositsAsync(string portalId, [Query] DepositFilter filter);

    /// <summary>
    /// All balance top-ups matching the filter, page by page; paging as in <see cref="GetCustomerOperationPages"/>.
    /// </summary>
    [Get("/customer/by-name/{portalId}/deposits")]
    [Paged(Items = nameof(DepositReport.Collection), Total = nameof(DepositReport.TotalQuantity))]
    PagedEnumerable<DepositReport, Deposit> GetCustomerDepositPages(string portalId, [Query] DepositFilter filter, [PageToken, AliasAs("offset")] int offset = 0);

    [Get("/currency/all")]
    Task<List<Currency>> GetAllCurrenciesAsync();

    [Get("/service/by-name/{serviceName}")]
    Task<ServiceInfo> GetServiceInfoAsync(string serviceName);

    /// <summary>
    /// Services with their unit price and currency, page by page; paging as in <see cref="GetCustomerOperationPages"/>.
    /// <paramref name="status"/> filters by the approval status of the service (Draft, Approved, Rejected),
    /// <paramref name="names"/> by the service names, sent as repeated <c>names</c> parameters;
    /// <paramref name="limit"/> is the page size.
    /// </summary>
    [Get("/service")]
    [Paged(Items = nameof(ServiceReport.Collection), Total = nameof(ServiceReport.TotalQuantity))]
    PagedEnumerable<ServiceReport, ServiceInfo> GetServicePages([Query] string status, [Query(CollectionFormat.Multi)] IEnumerable<string> names, [Query] int limit, [PageToken, AliasAs("offset")] int offset = 0);

    [Get("/servicePrice/by-service/{serviceId}")]
    Task<List<ServicePriceInfo>> GetServicePricesAsync(int serviceId, [Query] bool active);

    [Get("/serviceLimit/{id}")]
    Task<ServiceLimit> GetServiceLimitAsync(int id);

    [Get("/serviceLimit/by-customer-name/{portalId}/by-group-name/{groupName}/total")]
    Task<ServiceLimit> GetTotalServiceLimitAsync(string portalId, string groupName, [Query] bool includeUsage);

    [Get("/serviceLimit/by-customer-name/{portalId}/by-group-name/{groupName}/global")]
    Task<ServiceLimit> GetGlobalServiceLimitAsync(string portalId, string groupName);

    [Get("/serviceLimit/by-customer-name/{portalId}/by-group-name/{groupName}/participants")]
    Task<ServiceLimitReport> GetParticipantServiceLimitsAsync(string portalId, string groupName, [Query] ServiceLimitFilter filter);

    /// <summary>
    /// The limit in force for every participant of the customer on a service group, page by page; paging as in
    /// <see cref="GetCustomerOperationPages"/>. Leave <see cref="ServiceLimitFilter.Offset"/> unset - the offset
    /// travels in its own query parameter.
    /// </summary>
    [Get("/serviceLimit/by-customer-name/{portalId}/by-group-name/{groupName}/participants")]
    [Paged(Items = nameof(ServiceLimitReport.Collection), Total = nameof(ServiceLimitReport.TotalQuantity))]
    PagedEnumerable<ServiceLimitReport, ServiceLimit> GetParticipantServiceLimitPages(string portalId, string groupName, [Query] ServiceLimitFilter filter, [PageToken, AliasAs("offset")] int offset = 0);

    [Post("/serviceLimit")]
    Task<ServiceLimit> CreateServiceLimitAsync([Body] ServiceLimitCreateOperation data);

    [Put("/serviceLimit/{id}")]
    Task<ServiceLimit> UpdateServiceLimitAsync(int id, [Body] ServiceLimitUpdateOperation data);

    [Put("/serviceLimit/participants")]
    Task<int> SetParticipantServiceLimitsAsync([Body] ServiceLimitParticipantSetOperation data);

    [Post("/serviceLimit/by-customer-name/{portalId}/by-group-name/{groupName}/participants/disable")]
    Task<int> DisableParticipantServiceLimitsAsync(string portalId, string groupName);

    [Delete("/serviceLimit/{id}")]
    Task DeleteServiceLimitAsync(int id);
}
