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

namespace ASC.Web.Core;

public class WalletServiceDescriptionManager
{
    private const string AgentSourceType = "Agent";

    // The accounting service books the AI consumption paid with the customer's own provider keys under a service
    // of its own: the AI service name with this suffix.
    private const string ByokSuffix = "-byok";

    // The AI services that have a BYOK variant.
    private static readonly HashSet<string> _byokServices = ["ai-tools", "ai-search"];

    private static readonly Dictionary<string, string> _mapping = new()
    {
        { "chat", "total_tokens" },
        { "embedding", "prompt_tokens" },
        { "search", "num_results" },
        { "image", "total_tokens" }
    };

    // The kinds of AI search operation that have a description and a unit of their own.
    private static readonly HashSet<string> _aiSearchTypes = ["search", "fetch"];

    public static (string, string, int) GetServiceDescriptionAndUom(Operation operation, Dictionary<string, string> metadata)
    {
        if (operation == null)
        {
            return (string.Empty, string.Empty, 0);
        }

        var serviceName = operation.Service;
        var quantity = operation.Quantity;

        // for testing purposes
        if (serviceName != null && serviceName.EndsWith("-1-hour"))
        {
            serviceName = serviceName.Replace("-1-hour", "");
        }

        // A BYOK operation is described as the operation of its AI service; the client marks it by the byok flag.
        serviceName = GetBaseServiceName(serviceName);

        if (operation.Type == OperationType.AiCredit && operation.Credit > 0)
        {
            serviceName = null;
            operation.Type = OperationType.Deposit;
        }

        // An AI quota is sold under a service of its own, but in the history it is the quota that matters.
        switch (operation.Type)
        {
            case OperationType.AiPurchase:
                serviceName = "ai-quota";
                break;
            case OperationType.AiQuotaExpiration:
                serviceName = "ai-quota-expiration";
                quantity = 0;
                break;
        }

        if (serviceName == "ai-tools")
        {
            if (metadata != null && metadata.TryGetValue(BillingClient.MetadataType, out var type))
            {
                serviceName = type;

                if (_mapping.TryGetValue(type, out var quantityField) &&
                    metadata.TryGetValue(quantityField, out var quantityStr) &&
                    int.TryParse(quantityStr, out var quantityValue))
                {
                    quantity = quantityValue;
                }
            }
        }

        // AI search bills web searches and page crawls under one service: only the type tells them apart.
        // An operation without a known type stays plain AI search.
        if (serviceName == "ai-search" &&
            metadata != null &&
            metadata.TryGetValue(BillingClient.MetadataType, out var searchType) &&
            _aiSearchTypes.Contains(searchType))
        {
            serviceName = searchType;
        }

        if (string.IsNullOrEmpty(serviceName))
        {
            switch (operation.Type)
            {
                case OperationType.Deposit:
                    serviceName = "top-up";
                    quantity = 0;
                    break;
                case OperationType.GoodwillCredit:
                    serviceName = "bonus";
                    quantity = 0;
                    break;
                case OperationType.GoodwillExpiration:
                    serviceName = "bonus-expiration";
                    quantity = 0;
                    break;
                case OperationType.Refund:
                    serviceName = "refund";
                    quantity = 0;
                    break;
                case OperationType.AiCredit:
                    serviceName = "ai-wallet-top-up";
                    quantity = 0;
                    break;
                case OperationType.AiDebit:
                    serviceName = "ai-wallet-return";
                    quantity = 0;
                    break;
            }
        }

        var description = (Resource.ResourceManager.GetString($"AccountingCustomerOperationServiceDesc_{serviceName}") ?? "");
        var uom = Resource.ResourceManager.GetString($"AccountingCustomerOperationServiceUOM_{serviceName}");

        return (description, uom, quantity);
    }

    // culture: a letter resolves the texts for its recipient; null takes the current UI culture
    public static (string serviceName, string title, string serviceUnit) GetServiceTitleAndUom(string serviceName, Dictionary<string, string> customUom, CultureInfo culture = null)
    {
        // for testing purposes
        if (serviceName != null && serviceName.EndsWith("-1-hour"))
        {
            serviceName = serviceName.Replace("-1-hour", "");
        }

        // A BYOK service keeps its own name, so it stays apart from its AI service, and borrows the title and the
        // unit of that service.
        var baseServiceName = GetBaseServiceName(serviceName);

        var unit = customUom?.GetValueOrDefault(baseServiceName, baseServiceName) ?? baseServiceName;

        var title = Resource.ResourceManager.GetString($"AccountingCustomerOperationServiceDesc_{baseServiceName}", culture);
        var serviceUnit = Resource.ResourceManager.GetString($"AccountingCustomerOperationServiceUOM_{unit}", culture);

        return (serviceName, title, serviceUnit);
    }

    /// <summary>
    /// Marks the description or the title of a BYOK service as BYOK, for the reports, which have no other place
    /// for the mark; any other service keeps its text as it is.
    /// </summary>
    public static string MarkByok(string text, string serviceName, CultureInfo culture = null)
    {
        return string.IsNullOrEmpty(text) || !IsByokService(serviceName)
            ? text
            : string.Format(Resource.ResourceManager.GetString(nameof(Resource.AccountingCustomerOperationServiceByok), culture), text);
    }

    /// <summary>
    /// Whether the service is the BYOK variant of an AI service.
    /// </summary>
    public static bool IsByokService(string serviceName)
    {
        return serviceName != null &&
               serviceName.EndsWith(ByokSuffix, StringComparison.Ordinal) &&
               _byokServices.Contains(serviceName[..^ByokSuffix.Length]);
    }

    /// <summary>
    /// The AI service a BYOK service belongs to; any other service name comes back unchanged.
    /// </summary>
    public static string GetBaseServiceName(string serviceName)
    {
        return IsByokService(serviceName) ? serviceName[..^ByokSuffix.Length] : serviceName;
    }

    public static string GetServiceDetails(Dictionary<string, string> metadata)
    {
        if (metadata == null)
        {
            return string.Empty;
        }

        if (metadata.TryGetValue(BillingClient.MetadataDetails, out var details))
        {
            return details;
        }

        return metadata.TryGetValue(BillingClient.MetadataModel, out var model) ? model : string.Empty;
    }

    /// <summary>
    /// Reads the source of an AI operation from its metadata. Supports both the current
    /// source_id/source_type/source_title triple and the legacy agent_id/agent_title pair,
    /// which is always reported as the <c>Agent</c> source type.
    /// </summary>
    public static (string sourceId, string sourceType, string sourceTitle) GetSourceInfo(Dictionary<string, string> metadata)
    {
        if (metadata == null)
        {
            return (null, null, null);
        }

        metadata.TryGetValue(BillingClient.MetadataSourceId, out var sourceId);
        metadata.TryGetValue(BillingClient.MetadataSourceType, out var sourceType);
        metadata.TryGetValue(BillingClient.MetadataSourceTitle, out var sourceTitle);

        if (sourceId != null || sourceType != null || sourceTitle != null)
        {
            return (sourceId, sourceType, sourceTitle);
        }

        metadata.TryGetValue(BillingClient.MetadataAgentId, out var agentId);
        metadata.TryGetValue(BillingClient.MetadataAgentTitle, out var agentTitle);

        return agentId == null && agentTitle == null
            ? (null, null, null)
            : (agentId, AgentSourceType, agentTitle);
    }

    /// <summary>
    /// Reads the tokens an AI operation consumed from its metadata. Returns <c>null</c> when the metadata
    /// carries no token counts at all, so a non-AI operation has no usage rather than an all-zero one.
    /// </summary>
    public static OperationTokenUsage GetTokenUsage(Dictionary<string, string> metadata)
    {
        if (metadata == null)
        {
            return null;
        }

        var found = false;

        var usage = new OperationTokenUsage
        {
            TotalTokens = ReadTokens(BillingClient.MetadataTotalTokens),
            PromptTokens = ReadTokens(BillingClient.MetadataPromptTokens),
            CompletionTokens = ReadTokens(BillingClient.MetadataCompletionTokens),
            CachedTokens = ReadTokens(BillingClient.MetadataCachedTokens),
            CacheWriteTokens = ReadTokens(BillingClient.MetadataCacheWriteTokens),
            ReasoningTokens = ReadTokens(BillingClient.MetadataReasoningTokens),
            ImageTokens = ReadTokens(BillingClient.MetadataImageTokens)
        };

        return found ? usage : null;

        long ReadTokens(string key)
        {
            if (!metadata.TryGetValue(key, out var value) ||
                !long.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var tokens))
            {
                return 0;
            }

            found = true;
            return tokens;
        }
    }

    /// <summary>
    /// Reads what the provider charged for the whole quantity of an AI operation from its metadata.
    /// Returns <c>null</c> when the metadata carries no cost or one that is not a number.
    /// </summary>
    public static decimal? GetProviderCost(Dictionary<string, string> metadata)
    {
        return metadata != null &&
               metadata.TryGetValue(BillingClient.MetadataCost, out var value) &&
               decimal.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out var cost)
            ? cost
            : null;
    }

    public static bool IsByok(Dictionary<string, string> metadata)
    {
        return metadata != null &&
               metadata.TryGetValue(BillingClient.MetadataByok, out var value) &&
               bool.TryParse(value, out var byok) &&
               byok;
    }

    public static string GetProvider(Dictionary<string, string> metadata)
    {
        return metadata?.GetValueOrDefault(BillingClient.MetadataProvider);
    }

    /// <summary>
    /// Returns the localized name of the source type, or the raw value for an unknown one.
    /// </summary>
    public static string GetSourceTypeTitle(string sourceType)
    {
        return string.IsNullOrEmpty(sourceType)
            ? string.Empty
            : Resource.ResourceManager.GetString($"AccountingCustomerOperationSourceType_{sourceType}") ?? sourceType;
    }
}
