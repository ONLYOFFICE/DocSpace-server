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

namespace ASC.Identity.Clients;

/// <summary>Records what a member did to a client in the audit trail of the member's portal.</summary>
public interface IClientAudit
{
    /// <param name="caller">The member the signature names; the record goes to their portal under their id.</param>
    /// <param name="action">One of the client actions, <see cref="MessageAction.CreateClient"/> and the ones after it.</param>
    /// <param name="clientId">The client the action was about; null leaves the record without a target.</param>
    Task SendAsync(SignatureCaller caller, MessageAction action, string clientId = null);

    /// <summary>Records in the login history of the member's portal that the member let a client in, under the member's email.</summary>
    Task SendLoginAsync(SignatureCaller caller);
}

/// <summary>
/// Sends through <see cref="MessageService"/> with the portal and the user of the signature: this service has no
/// portal session, so the current tenant and account are not the caller's.
/// </summary>
public sealed class ClientAudit(MessageService messageService, IFusionCacheProvider cacheProvider, ILogger<ClientAudit> logger) : IClientAudit
{
    public async Task SendAsync(SignatureCaller caller, MessageAction action, string clientId = null)
    {
        // The action has already taken effect; a record that cannot be written must not turn it into an error.
        try
        {
            await messageService.SendAsync(
                new MessageUserData(caller.TenantId, caller.UserId),
                MessageInitiator.IdentityService,
                action,
                clientId is null ? null : MessageTarget.Create(clientId));
        }
        catch (Exception e)
        {
            Log(caller, action, clientId, e);
        }
    }

    public async Task SendLoginAsync(SignatureCaller caller)
    {
        try
        {
            await messageService.SendLoginAsync(new MessageUserData(caller.TenantId, caller.UserId), caller.UserEmail, MessageAction.LoginSuccessViaOAuth);
        }
        catch (Exception e)
        {
            Log(caller, MessageAction.LoginSuccessViaOAuth, null, e);
        }
    }

    // Every action writes it while the audit is down: once a period per portal and process.
    private void Log(SignatureCaller caller, MessageAction action, string clientId, Exception e)
    {
        if (cacheProvider.TakeWarning(WarningMarks.GetWarningCacheKey(caller.TenantId, "clientaudit", ""), WarningMarks.DependencyDown))
        {
            logger.ErrorClientAudit(action, clientId, e);
        }
    }
}
