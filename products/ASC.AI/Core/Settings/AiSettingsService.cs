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

using ASC.AI.Core.Knowledge;

namespace ASC.AI.Core.Settings;

[Scope]
public class AiSettingsService(
    UserManager userManager,
    AuthContext authContext,
    AiSettingsStore aiSettingsStore,
    AiAccessibility accessibility,
    VectorizationGlobalSettings vectorizationGlobalSettings,
    EmbeddingProviderProbe embeddingProviderProbe,
    MessageService messageService,
    SettingsManager settingsManager,
    AiConfigNotifier aiConfigNotifier,
    AiGateway gateway)
{
    public async Task<VectorizationSettings> SetVectorizationSettingsAsync(EmbeddingProviderType type, string? key)
    {
        await ThrowIfNotAccess();

        var set = false;
        var settings = await aiSettingsStore.GetVectorizationSettingsAsync();

        switch (type)
        {
            case EmbeddingProviderType.None:
                settings.Type = type;
                settings.Key = null;
                break;
            default:
                {
                    ArgumentException.ThrowIfNullOrEmpty(key);

                    var url = type switch
                    {
                        EmbeddingProviderType.OpenAi => VectorizationGlobalSettings.OpenAiBaseUrl,
                        EmbeddingProviderType.OpenRouter => VectorizationGlobalSettings.OpenRouterBaseUrl,
                        _ => throw new ArgumentOutOfRangeException(nameof(type), type, null)
                    };

                    try
                    {
                        await embeddingProviderProbe.PingAsync(type, url, key);
                    }
                    // Only a refused key was mapped; any other answer of the provider, no answer and a timeout went on as
                    // exceptions nothing maps, a 500. A key the provider refuses or will not serve (no credits, no access
                    // to the models) is the caller's input: 400. The rest is a failure of the provider: 502.
                    catch (HttpRequestException httpException) when (httpException.StatusCode is
                        HttpStatusCode.Unauthorized or HttpStatusCode.PaymentRequired or HttpStatusCode.Forbidden)
                    {
                        throw new ArgumentException(ErrorMessages.InvalidKey);
                    }
                    catch (Exception e) when (e is HttpRequestException or TaskCanceledException)
                    {
                        throw new CustomHttpException(HttpStatusCode.BadGateway, "The embedding provider could not be reached or failed to answer", e);
                    }

                    settings.Type = type;
                    settings.Key = key;

                    set = true;
                    break;
                }
        }

        await aiSettingsStore.SetVectorizationSettingsAsync(settings);

        settings.NeedReset = false;

        if (set)
        {
            messageService.Send(MessageAction.SetVectorizationSettings, type.ToStringFast());
        }
        else
        {
            messageService.Send(MessageAction.ResetVectorizationSettings);
        }

        await aiConfigNotifier.NotifyChangedAsync();

        return settings;
    }

    public async Task<VectorizationSettings> GetVectorizationSettingsAsync()
    {
        await ThrowIfNotAccess();

        return await aiSettingsStore.GetVectorizationSettingsAsync();
    }

    public async Task<AiSettings> GetAiSettingsAsync()
    {
        var aiStatusTask = accessibility.GetStatusAsync();
        var toolPermissionModeTask = ReadToolPermissionModeAsync();

        await Task.WhenAll(aiStatusTask, toolPermissionModeTask);

        var aiStatus = await aiStatusTask;
        var toolPermissionMode = await toolPermissionModeTask;

        if (aiStatus.Enabled && aiStatus.GatewayEnabled)
        {
            return new AiSettings
            {
                VectorizationEnabled = true,
                AiReady = true,
                EmbeddingModel = vectorizationGlobalSettings.Model.Id,
                SystemAiEnabled = true,
                RecommendedModelForForms = aiSettingsStore.GetRecommendedModelForForms(),
                ToolPermissionMode = toolPermissionMode
            };
        }

        var vectorizationSettingsTask = aiSettingsStore.GetVectorizationSettingsAsync();
        var vectorizationEnabledTask = aiSettingsStore.IsVectorizationEnabledAsync();

        await Task.WhenAll(vectorizationSettingsTask, vectorizationEnabledTask);

        var vectorizationNeedReset = (await vectorizationSettingsTask).NeedReset;
        var vectorizationEnabled = !vectorizationNeedReset && (await vectorizationEnabledTask);

        return new AiSettings
        {
            VectorizationEnabled = vectorizationEnabled,
            VectorizationNeedReset = vectorizationNeedReset,
            AiReady = aiStatus.Enabled,
            EmbeddingModel = vectorizationGlobalSettings.Model.Id,
            SystemAiEnabled = aiStatus.GatewayEnabled,
            RecommendedModelForForms = aiSettingsStore.GetRecommendedModelForForms(),
            ToolPermissionMode = toolPermissionMode
        };
    }

    public async Task<ToolPermissionMode> GetToolPermissionModeAsync()
    {
        await ThrowIfNotToolPermissionModeAccess();

        return await ReadToolPermissionModeAsync();
    }

    public async Task<ToolPermissionMode> SetToolPermissionModeAsync(ToolPermissionMode mode)
    {
        await ThrowIfNotToolPermissionModeAccess();

        if (!ToolPermissionModeExtensions.IsDefined(mode))
        {
            throw new ArgumentOutOfRangeException(nameof(mode), mode, null);
        }

        var current = await settingsManager.LoadForCurrentUserAsync<AiUserSettings>();

        await settingsManager.SaveForCurrentUserAsync(current with { ToolPermissionMode = mode });

        messageService.Send(MessageAction.UserUpdatedAiSettings, mode.ToStringFast());

        return mode;
    }

    public async Task<AiUserSettings> GetAiUserSettingsAsync()
    {
        return await settingsManager.LoadForCurrentUserAsync<AiUserSettings>();
    }

    public async Task<AiUserSettings> SetAiUserSettingsAsync(bool? chatRecommendedModelVisible)
    {
        var current = await settingsManager.LoadForCurrentUserAsync<AiUserSettings>();

        if (chatRecommendedModelVisible is null)
        {
            return current;
        }

        var settings = current with
        {
            ChatRecommendedModelVisible = chatRecommendedModelVisible.Value
        };

        await settingsManager.SaveForCurrentUserAsync(settings);

        messageService.Send(MessageAction.UserUpdatedAiSettings);

        return settings;
    }

    private async Task<ToolPermissionMode> ReadToolPermissionModeAsync()
    {
        var settings = await settingsManager.LoadForCurrentUserAsync<AiUserSettings>();

        return settings.ToolPermissionMode;
    }

    private async Task ThrowIfNotToolPermissionModeAccess()
    {
        if (await userManager.IsGuestAsync(authContext.CurrentAccount.ID))
        {
            throw new SecurityException();
        }
    }

    private async Task ThrowIfNotAccess()
    {
        // Settings are managed externally when the gateway is configured — nobody can edit them.
        // Otherwise, only DocSpace admins have access.
        if (gateway.Configured || !await userManager.IsDocSpaceAdminAsync(authContext.CurrentAccount.ID))
        {
            throw new SecurityException(ErrorMessages.AiSettingsAccessDenied);
        }
    }
}
