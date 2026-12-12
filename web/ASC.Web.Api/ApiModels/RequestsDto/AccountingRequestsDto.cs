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

namespace ASC.Web.Api.ApiModels.RequestsDto;

/// <summary>
/// The query parameters for reading a page of the portal's wallet movements: the same filters as the operations
/// report, plus the paging window.
/// </summary>
public class CustomerOperationsRequestDto : CustomerOperationsReportRequestDto
{
    /// <summary>
    /// The number of movements to skip before the first one returned, for walking through a long history page by
    /// page. Counted after the filters and the ordering are applied, and starts at 0 when omitted.
    /// </summary>
    /// <example>0</example>
    [FromQuery(Name = "offset")]
    public int? Offset { get; set; }

    /// <summary>
    /// The maximum number of movements returned in one page. Defaults to 25 when omitted; the answer echoes the
    /// window back next to `totalQuantity`, `totalPage` and `currentPage`, so the next `offset` can be computed
    /// without counting the items.
    /// </summary>
    /// <example>25</example>
    [FromQuery(Name = "limit")]
    public int? Limit { get; set; }
}

/// <summary>
/// The filters that select which wallet movements are reported: the services, the period, the participant, the
/// direction and the outcome of the movement, and the ordering.
/// </summary>
/// <example>
/// {
///   "startDate": "2024-01-01T00:00:00Z",
///   "endDate": "2024-01-31T23:59:59Z",
///   "participantName": "My Own Corporation",
///   "credit": true,
///   "debit": false
/// }
/// </example>
public class CustomerOperationsReportRequestDto
{
    /// <summary>
    /// The wallet services whose movements are kept, named the way the billing catalogue names them - `backup`,
    /// `ai-tools`, `ai-search`, `disk-storage`, `docscloud`. Take the values from the `serviceName` field of
    /// `GET api/2.0/portal/payment/walletservices`; the match ignores case, a name this installation does not sell
    /// fails the call with 404, and an omitted list keeps every service. A bare string is accepted in place of an
    /// array for backward compatibility.
    /// </summary>
    /// <example>[backup]</example>
    [JsonConverter(typeof(SingleOrArrayStringJsonConverter))]
    public List<string> ServiceName { get; set; }

    /// <summary>
    /// The beginning of the reported period, inclusive. Read in the portal time zone rather than in UTC, so a
    /// movement at the edge of the period falls where the portal sees it; defaults to the portal creation date.
    /// </summary>
    /// <example>2024-01-01T00:00:00Z</example>
    public DateTime? StartDate { get; set; }

    /// <summary>
    /// The end of the reported period, inclusive. Read in the portal time zone rather than in UTC, and defaults to
    /// the moment the call is made.
    /// </summary>
    /// <example>2024-01-31T23:59:59Z</example>
    public DateTime? EndDate { get; set; }

    /// <summary>
    /// The participant whose movements are kept - the account the accounting service records as the cause of a
    /// movement. A movement caused by a portal user carries that user ID here, and one caused by the portal itself
    /// carries the customer name; surrounding whitespace is trimmed, and an omitted value keeps every participant.
    /// </summary>
    /// <example>My Own Corporation</example>
    public string ParticipantName { get; set; }

    /// <summary>
    /// Whether movements that add money to the wallet - top-ups, bonus credits and corrections in the portal's
    /// favour - are kept. Both directions are reported when neither this nor `debit` is given.
    /// </summary>
    /// <example>true</example>
    public bool? Credit { get; set; }

    /// <summary>
    /// Whether movements that take money out of the wallet - the charges of the wallet services, expired bonuses and
    /// refunds of wallet money to the customer - are kept. Both directions are reported when neither this nor
    /// `credit` is given.
    /// </summary>
    /// <example>false</example>
    public bool? Debit { get; set; }

    /// <summary>
    /// The kind of movement to keep, which says what caused the money to move rather than how it ended. Every kind
    /// is reported when it is omitted.
    /// </summary>
    /// <example>ServicePayment</example>
    public ASC.Core.Billing.OperationType? Type { get; init; }

    /// <summary>
    /// The outcome to keep. A movement that is still being settled is reported as pending and may change later,
    /// while the other outcomes are final; every outcome is reported when this is omitted.
    /// </summary>
    /// <example>Completed</example>
    public OperationStatus? Status { get; init; }

    /// <summary>
    /// The name of the field the movements are sorted by, spelled as the accounting service names it, such as
    /// `StartDate` or `ServiceName`. Surrounding whitespace is trimmed, and the accounting service applies its own
    /// ordering when this is omitted.
    /// </summary>
    /// <example>StartDate</example>
    public string OrderBy { get; init; }

    /// <summary>
    /// The direction the field named in `orderBy` is sorted in. Newest or largest first is what the accounting
    /// service does by default, so leaving this out sorts the same way as asking for descending explicitly.
    /// </summary>
    /// <example>Descending</example>
    public OperationOrderType? OrderType { get; init; }
}

/// <summary>
/// The filters that select which wallet service consumption is reported: the services, the period, the participant,
/// the outcome, the usage metadata and the ordering.
/// </summary>
/// <example>
/// {
///   "serviceName": "backup",
///   "startDate": "2024-01-01T00:00:00Z",
///   "endDate": "2024-01-31T23:59:59Z",
///   "participantName": "My Own Corporation"
/// }
/// </example>
public class CustomerServiceUsageReportRequestDto
{
    /// <summary>
    /// The wallet services whose consumption is reported, named the way the billing catalogue names them -
    /// `backup`, `ai-tools`, `ai-search`, `disk-storage`, `docscloud`. Take the values from the `serviceName` field
    /// of `GET api/2.0/portal/payment/walletservices`; the match ignores case, a name this installation does not
    /// sell fails the call with 404, and an omitted list reports every service. A bare string is accepted in place
    /// of an array for backward compatibility.
    /// </summary>
    /// <example>[backup]</example>
    [JsonConverter(typeof(SingleOrArrayStringJsonConverter))]
    public List<string> ServiceName { get; set; }

    /// <summary>
    /// The beginning of the reported period, inclusive. Read in the portal time zone rather than in UTC, and
    /// defaults to the portal creation date.
    /// </summary>
    /// <example>2024-01-01T00:00:00Z</example>
    public DateTime? StartDate { get; set; }

    /// <summary>
    /// The end of the reported period, inclusive. Read in the portal time zone rather than in UTC, and defaults to
    /// the moment the call is made.
    /// </summary>
    /// <example>2024-01-31T23:59:59Z</example>
    public DateTime? EndDate { get; set; }

    /// <summary>
    /// The participant whose consumption is reported - the account the accounting service records as the consumer.
    /// Consumption caused by a portal user carries that user ID here; surrounding whitespace is trimmed, and an
    /// omitted value reports every participant.
    /// </summary>
    /// <example>My Own Corporation</example>
    public string ParticipantName { get; set; }

    /// <summary>
    /// The outcome to keep. Consumption that is still being settled is reported as pending and may change later,
    /// while the other outcomes are final; every outcome is reported when this is omitted.
    /// </summary>
    /// <example>Completed</example>
    public OperationStatus? Status { get; init; }

    /// <summary>
    /// The usage annotations a wallet service records alongside its consumption, as the key and value pairs that
    /// must all match for a record to be reported. The keys are chosen by the service that writes them, so read
    /// them off the `metadata` of the records returned by `GET api/2.0/portal/payment/customer/usage` rather than
    /// guessing; an omitted map reports every record.
    /// </summary>
    /// <example>{"key1": "value1", "key2": "value2"}</example>
    public Dictionary<string, string> Metadata { get; set; }

    /// <summary>
    /// The name of the field the per-service totals are sorted by, spelled as the accounting service names it, such
    /// as `ServiceName` or `StartDate`. Surrounding whitespace is trimmed, and the accounting service applies its
    /// own ordering when this is omitted.
    /// </summary>
    /// <example>ServiceName</example>
    public string OrderBy { get; init; }

    /// <summary>
    /// The direction the field named in `orderBy` is sorted in. Newest or largest first is what the accounting
    /// service does by default, so leaving this out sorts the same way as asking for descending explicitly.
    /// </summary>
    /// <example>Descending</example>
    public OperationOrderType? OrderType { get; init; }
}

/// <summary>
/// The period covered by the monthly wallet spending report.
/// </summary>
/// <example>
/// {
///   "startDate": "2025-01-01T00:00:00Z",
///   "endDate": "2025-12-31T23:59:59Z"
/// }
/// </example>
public class CustomerMonthlyUsageReportRequestDto
{
    /// <summary>
    /// The beginning of the reported period, inclusive. The months are cut in the portal time zone rather than in
    /// UTC, so spending at the turn of a month falls where the portal sees it; defaults to the portal creation date.
    /// </summary>
    /// <example>2025-01-01T00:00:00Z</example>
    public DateTime? StartDate { get; set; }

    /// <summary>
    /// The end of the reported period, inclusive. Cut in the portal time zone in the same way as `startDate`, and
    /// defaults to the moment the call is made.
    /// </summary>
    /// <example>2025-12-31T23:59:59Z</example>
    public DateTime? EndDate { get; set; }
}

/// <summary>
/// The period covered by the monthly wallet spending totals.
/// </summary>
/// <example>
/// {
///   "startDate": "2025-01-01T00:00:00Z",
///   "endDate": "2025-12-31T23:59:59Z"
/// }
/// </example>
public class CustomerMonthlyUsageRequestDto
{
    /// <summary>
    /// The beginning of the reported period, inclusive. The months are cut in the portal time zone rather than in
    /// UTC, so spending at the turn of a month falls where the portal sees it; defaults to the portal creation date.
    /// </summary>
    /// <example>2025-01-01T00:00:00Z</example>
    [FromQuery(Name = "startDate")]
    public DateTime? StartDate { get; set; }

    /// <summary>
    /// The end of the reported period, inclusive. Cut in the portal time zone in the same way as `startDate`, and
    /// defaults to the moment the call is made.
    /// </summary>
    /// <example>2025-12-31T23:59:59Z</example>
    [FromQuery(Name = "endDate")]
    public DateTime? EndDate { get; set; }
}

/// <summary>
/// The query parameters that select which wallet service consumption is added up and how the totals are paged.
/// </summary>
/// <example>
/// {
///   "serviceName": "backup",
///   "startDate": "2025-01-01T00:00:00Z",
///   "endDate": "2025-12-31T23:59:59Z",
///   "offset": 0,
///   "limit": 25
/// }
/// </example>
public class CustomerServiceUsageRequestDto
{
    /// <summary>
    /// The wallet services whose consumption is added up, named the way the billing catalogue names them -
    /// `backup`, `ai-tools`, `ai-search`, `disk-storage`, `docscloud`. Take the values from the `serviceName` field
    /// of `GET api/2.0/portal/payment/walletservices`; the match ignores case, a name this installation does not
    /// sell fails the call with 404, and an omitted list covers every service.
    /// </summary>
    /// <example>[backup]</example>
    public List<string> ServiceName { get; set; }

    /// <summary>
    /// The participant whose consumption is added up - the account the accounting service records as the consumer.
    /// Consumption caused by a portal user carries that user ID here; surrounding whitespace is trimmed, and an
    /// omitted value covers every participant.
    /// </summary>
    /// <example>My Own Corporation</example>
    public string ParticipantName { get; set; }

    /// <summary>
    /// The outcome to keep. Consumption that is still being settled is reported as pending and may change later,
    /// while the other outcomes are final; every outcome is counted when this is omitted.
    /// </summary>
    /// <example>Completed</example>
    public OperationStatus? Status { get; init; }

    /// <summary>
    /// The beginning of the reported period, inclusive. Read in the portal time zone rather than in UTC, and
    /// defaults to the portal creation date.
    /// </summary>
    /// <example>2025-01-01T00:00:00Z</example>
    public DateTime? StartDate { get; set; }

    /// <summary>
    /// The end of the reported period, inclusive. Read in the portal time zone rather than in UTC, and defaults to
    /// the moment the call is made.
    /// </summary>
    /// <example>2025-12-31T23:59:59Z</example>
    public DateTime? EndDate { get; set; }

    /// <summary>
    /// The usage annotations a wallet service records alongside its consumption, as the key and value pairs that
    /// must all match for a record to be counted, passed as `metadata[key]=value`. The keys are chosen by the service
    /// that writes them, so read them off the `metadata` of the records already returned rather than guessing; an
    /// omitted map counts every record.
    /// </summary>
    /// <example>{"key1": "value1", "key2": "value2"}</example>
    public Dictionary<string, string> Metadata { get; set; }

    /// <summary>
    /// The number of per-service totals to skip before the first one returned. Counted after the filters and the
    /// ordering are applied, and starts at 0 when omitted.
    /// </summary>
    /// <example>0</example>
    [FromQuery(Name = "offset")]
    public int? Offset { get; set; }

    /// <summary>
    /// The maximum number of per-service totals returned in one page. Defaults to 25 when omitted; the answer echoes
    /// the window back with its paging information, so the next `offset` can be computed without counting the items.
    /// </summary>
    /// <example>25</example>
    [FromQuery(Name = "limit")]
    public int? Limit { get; set; }

    /// <summary>
    /// The name of the field the per-service totals are sorted by, spelled as the accounting service names it, such
    /// as `ServiceName` or `StartDate`. Surrounding whitespace is trimmed, and the accounting service applies its
    /// own ordering when this is omitted.
    /// </summary>
    /// <example>ServiceName</example>
    public string OrderBy { get; init; }

    /// <summary>
    /// The direction the field named in `orderBy` is sorted in. Newest or largest first is what the accounting
    /// service does by default, so leaving this out sorts the same way as asking for descending explicitly.
    /// </summary>
    /// <example>Descending</example>
    public OperationOrderType? OrderType { get; init; }

    /// <summary>
    /// Whether the AI consumption paid with the portal's own provider keys - `ai-tools-byok`, `ai-search-byok` - is
    /// added into the total of its AI service instead of being a total of its own.
    /// </summary>
    /// <example>true</example>
    public bool? MergeByok { get; set; }
}

/// <summary>
/// The query parameters for reading a page of the portal's wallet top-ups: the period, the outcome, who started
/// them, their metadata and the paging window.
/// </summary>
/// <example>
/// {
///   "startDate": "2025-01-01T00:00:00Z",
///   "endDate": "2025-12-31T23:59:59Z",
///   "status": "Completed",
///   "initiator": "Automatic",
///   "metadata": {"details": "Automatic top up"},
///   "offset": 0,
///   "limit": 25
/// }
/// </example>
public class GetCustomerDepositsRequestDto
{
    /// <summary>
    /// The beginning of the period, inclusive, as an ISO 8601 timestamp. A value with neither `Z` nor an offset is
    /// read in the portal time zone, not in the caller's; defaults to the portal creation date.
    /// </summary>
    /// <example>2025-01-01T00:00:00Z</example>
    [FromQuery(Name = "startDate")]
    public DateTime? StartDate { get; set; }

    /// <summary>
    /// The end of the period, inclusive, as an ISO 8601 timestamp. A value with neither `Z` nor an offset is read in
    /// the portal time zone, not in the caller's; defaults to the moment the call is made.
    /// </summary>
    /// <example>2025-12-31T23:59:59Z</example>
    [FromQuery(Name = "endDate")]
    public DateTime? EndDate { get; set; }

    /// <summary>
    /// The outcome to keep. A top-up that is still being settled is reported as pending and may change later, while
    /// the other outcomes are final; every outcome is reported when this is omitted.
    /// </summary>
    /// <example>Completed</example>
    [FromQuery(Name = "status")]
    public OperationStatus? Status { get; init; }

    /// <summary>
    /// Who started the top-ups to keep: a portal user, or the portal itself, by the automatic top-up or to renew a
    /// subscription. Top-ups of both kinds are reported when this is omitted.
    /// </summary>
    /// <example>Automatic</example>
    [FromQuery(Name = "initiator")]
    public DepositInitiator? Initiator { get; init; }

    /// <summary>
    /// The metadata pairs a top-up must all carry to be reported, passed as `metadata[key]=value`. A top-up the portal
    /// made on its own carries the key `details`. Its value is a display text that can change, so a filter by it may
    /// stop matching. To find the portal's own top-ups, use `initiator`. An omitted map keeps every top-up.
    /// </summary>
    /// <example>{"details": "Automatic top up"}</example>
    [FromQuery(Name = "metadata")]
    public Dictionary<string, string> Metadata { get; init; }

    /// <summary>
    /// The number of top-ups to skip before the first one returned, for walking through a long history page by page.
    /// Counted after the filters are applied, and starts at 0 when omitted.
    /// </summary>
    /// <example>0</example>
    [Range(0, int.MaxValue)]
    [FromQuery(Name = "offset")]
    public int? Offset { get; set; }

    /// <summary>
    /// The maximum number of top-ups returned in one page. Defaults to 25 when omitted; the answer echoes the window
    /// back next to `totalQuantity`, `totalPage` and `currentPage`, so the next `offset` can be computed without
    /// counting the items.
    /// </summary>
    /// <example>25</example>
    [Range(1, ApiContext.MaxCount)]
    [FromQuery(Name = "limit")]
    public int? Limit { get; set; }
}

/// <summary>
/// The wallet top-up whose invoice is asked for.
/// </summary>
public class GetDepositInvoiceRequestDto
{
    /// <summary>
    /// The ID of the top-up, taken from the `id` field of `GET api/2.0/portal/payment/customer/deposits`.
    /// </summary>
    /// <example>15342</example>
    [FromRoute(Name = "id")]
    public long Id { get; init; }
}

/// <summary>
/// The parameters that select whose prices are read from the accounting service.
/// </summary>
public class ServicePricesRequestDto
{
    /// <summary>
    /// The service whose price list is read, named the way the billing catalogue names it, such as `ai-tools` or
    /// `backup`. Take the value from the `serviceName` field of `GET api/2.0/portal/payment/walletservices`.
    /// </summary>
    /// <example>ai-tools</example>
    [StringLength(255)]
    [FromRoute(Name = "serviceName")]
    public string ServiceName { get; init; }

    /// <summary>
    /// Whether the answer is narrowed to the prices in force at the moment of the call. Leaving it false also
    /// returns the retired and the not yet started ones, which is what pricing a movement recorded in the past
    /// needs.
    /// </summary>
    /// <example>false</example>
    [FromQuery(Name = "active")]
    public bool Active { get; init; }
}

/// <summary>
/// The bounds the service limit requests are validated against.
/// </summary>
public static class ServiceLimitConstraints
{
    /// <summary>
    /// The largest amount threshold a service limit may have, in the currency of the AI services.
    /// </summary>
    public const double MaxAmountValue = 10_000;

    /// <summary>
    /// The most users one call may set a personal limit for: the whole list goes to the accounting service in one
    /// request and into one audit record.
    /// </summary>
    public const int MaxUserIds = 1000;
}

/// <summary>
/// The parameters that select one service limit of the portal, for reading or deleting it.
/// </summary>
public class ServiceLimitIdRequestDto
{
    /// <summary>
    /// The ID of the service limit, as returned in `id` by the operation that created it or by the reads of limits.
    /// </summary>
    /// <example>42</example>
    [Range(1, int.MaxValue)]
    [FromRoute(Name = "id")]
    public int Id { get; init; }
}

/// <summary>
/// How the list of the limits in force for the portal users is paged and sorted.
/// </summary>
public class GetParticipantServiceLimitsRequestDto
{
    /// <summary>
    /// The number of limits to skip before the first one returned, counted in the sort order of the list.
    /// </summary>
    /// <example>0</example>
    [Range(0, int.MaxValue)]
    [FromQuery(Name = "offset")]
    public int? Offset { get; init; }

    /// <summary>
    /// The largest number of limits one page holds.
    /// </summary>
    /// <example>25</example>
    [Range(1, ApiContext.MaxCount)]
    [FromQuery(Name = "limit")]
    public int? Limit { get; init; }

    /// <summary>
    /// The field the list is sorted by: the user a limit applies to, or the moment it was created.
    /// </summary>
    /// <example>Created</example>
    [EnumDataType(typeof(ServiceLimitOrderBy))]
    [FromQuery(Name = "orderBy")]
    public ServiceLimitOrderBy? OrderBy { get; init; }

    /// <summary>
    /// The direction the field named in `orderBy` is sorted in.
    /// </summary>
    /// <example>Descending</example>
    [EnumDataType(typeof(OperationOrderType))]
    [FromQuery(Name = "orderType")]
    public OperationOrderType? OrderType { get; init; }
}

/// <summary>
/// The spending limit to create on the AI services: for the portal as a whole, for every user, or for one user.
/// </summary>
/// <example>
/// {
///   "scope": "Custom",
///   "userId": "3f2504e0-4f89-11d3-9a0c-0305e82c3301",
///   "amountValue": 50,
///   "period": "Day"
/// }
/// </example>
public class CreateServiceLimitRequestDto
{
    /// <summary>
    /// Whom the limit applies to.
    /// </summary>
    /// <example>Custom</example>
    [Required]
    [EnumDataType(typeof(ServiceLimitScope))]
    public ServiceLimitScope? Scope { get; init; }

    /// <summary>
    /// The ID of the portal user a personal limit is set for, as returned in `id` by the people operations.
    /// </summary>
    /// <example>3f2504e0-4f89-11d3-9a0c-0305e82c3301</example>
    public Guid? UserId { get; init; }

    /// <summary>
    /// The most money the AI services may cost per period, in their currency, which cannot be chosen. Zero blocks the
    /// AI services completely.
    /// </summary>
    /// <example>50</example>
    [Range(0, ServiceLimitConstraints.MaxAmountValue)]
    public decimal? AmountValue { get; init; }

    /// <summary>
    /// The largest quantity the AI services may consume per period, in their common unit. Zero blocks the AI services
    /// completely.
    /// </summary>
    /// <example>1000</example>
    [Range(0, int.MaxValue)]
    public int? QuantityValue { get; init; }

    /// <summary>
    /// The window the thresholds apply to, in UTC. A day, week or month is calendar-aligned rather than rolling - a
    /// daily limit resets at midnight UTC, a weekly one on Monday - while a lifetime limit counts from its creation and
    /// never resets.
    /// </summary>
    /// <example>Day</example>
    [EnumDataType(typeof(ServiceLimitPeriod))]
    public ServiceLimitPeriod Period { get; init; } = ServiceLimitPeriod.Day;
}

/// <summary>
/// The new thresholds and state of an existing service limit.
/// </summary>
/// <example>
/// {
///   "id": 42,
///   "amountValue": 100,
///   "enabled": true
/// }
/// </example>
public class UpdateServiceLimitRequestDto
{
    /// <summary>
    /// The ID of the service limit, as returned in `id` by the operation that created it or by the reads of limits.
    /// </summary>
    /// <example>42</example>
    [Required]
    [Range(1, int.MaxValue)]
    public int Id { get; init; }

    /// <summary>
    /// The most money the AI services may cost per period, in their currency. Zero blocks the AI services completely.
    /// </summary>
    /// <example>100</example>
    [Range(0, ServiceLimitConstraints.MaxAmountValue)]
    public decimal? AmountValue { get; init; }

    /// <summary>
    /// The largest quantity the AI services may consume per period, in their common unit. Zero blocks the AI services
    /// completely.
    /// </summary>
    /// <example>2000</example>
    [Range(0, int.MaxValue)]
    public int? QuantityValue { get; init; }

    /// <summary>
    /// Whether the limit is in force: false switches it off at once, true switches it back on.
    /// </summary>
    /// <example>true</example>
    public bool? Enabled { get; init; }
}

/// <summary>
/// The personal spending limit on the AI services to set for each of several portal users.
/// </summary>
/// <example>
/// {
///   "userIds": ["3f2504e0-4f89-11d3-9a0c-0305e82c3301", "7c9e6679-7425-40de-944b-e07fc1f90ae7"],
///   "amountValue": 40,
///   "period": "Day"
/// }
/// </example>
public class SetParticipantServiceLimitsRequestDto
{
    /// <summary>
    /// The IDs of the portal users the limit is set for, as returned in `id` by the people operations.
    /// </summary>
    /// <example>["3f2504e0-4f89-11d3-9a0c-0305e82c3301", "7c9e6679-7425-40de-944b-e07fc1f90ae7"]</example>
    [Required]
    [MinLength(1)]
    [MaxLength(ServiceLimitConstraints.MaxUserIds)]
    public List<Guid> UserIds { get; init; }

    /// <summary>
    /// The most money the AI services may cost each user per period, in their currency, which cannot be chosen. Zero
    /// blocks the AI services completely.
    /// </summary>
    /// <example>40</example>
    [Range(0, ServiceLimitConstraints.MaxAmountValue)]
    public decimal? AmountValue { get; init; }

    /// <summary>
    /// The largest quantity the AI services may consume per period for each user, in their common unit. Zero blocks the
    /// AI services completely.
    /// </summary>
    /// <example>1000</example>
    [Range(0, int.MaxValue)]
    public int? QuantityValue { get; init; }

    /// <summary>
    /// The window the thresholds apply to, in UTC. A day, week or month is calendar-aligned rather than rolling - a
    /// daily limit resets at midnight UTC, a weekly one on Monday - while a lifetime limit counts from its creation and
    /// never resets.
    /// </summary>
    /// <example>Day</example>
    [EnumDataType(typeof(ServiceLimitPeriod))]
    public ServiceLimitPeriod Period { get; init; } = ServiceLimitPeriod.Day;
}


/// <summary>
/// Deserializes a value that historically was a single JSON string but is now a list:
/// accepts both <c>"backup"</c> and <c>["backup"]</c>, keeping the request contract
/// backward compatible for existing clients. Always serializes as an array.
/// </summary>
public class SingleOrArrayStringJsonConverter : JsonConverter<List<string>>
{
    public override List<string> Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        if (reader.TokenType == JsonTokenType.String)
        {
            return [reader.GetString()];
        }

        return JsonSerializer.Deserialize<List<string>>(ref reader, options);
    }

    public override void Write(Utf8JsonWriter writer, List<string> value, JsonSerializerOptions options)
    {
        JsonSerializer.Serialize(writer, value, options);
    }
}
