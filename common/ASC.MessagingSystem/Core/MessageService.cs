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

using Guid = System.Guid;

namespace ASC.MessagingSystem.Core;

[Scope]
public class MessageService(
    IConfiguration configuration,
    IHttpContextAccessor httpContextAccessor,
    MessageFactory messageFactory,
    DbMessageSender sender,
    MessagePolicy messagePolicy,
    ILogger<MessageService> logger)
{
    private bool? _enabled;
    private DbMessageSender Sender
    {
        get
        {
            _enabled ??= configuration["messaging:enabled"] == "true";
            return _enabled.Value ? sender : null;
        }
    }

    private HttpRequest Request => httpContextAccessor?.HttpContext?.Request;

    private static readonly JsonSerializerOptions _serializerOptions = new() { DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull };

    #region HttpRequest

    public void Send(MessageAction action)
    {
        SendRequestMessage(action);
    }

    public void Send(MessageAction action, string d1)
    {
        SendRequestMessage(action, description: d1);
    }

    public void Send(MessageAction action, string d1, IEnumerable<string> d2)
    {
        SendRequestMessage(action, description: [d1, string.Join(", ", d2)]);
    }

    public void SendLoginMessage(MessageAction action, string loginName)
    {
        SendRequestMessage(action, loginName: loginName);
    }

    public void SendLoginMessage(MessageAction action, string loginName, params string[] d)
    {
        SendRequestMessage(action, loginName: loginName, description: d);
    }

    #endregion

    #region HttpRequest & Target

    public async Task SendAsync(MessageAction action, MessageTarget target)
    {
        await SendRequestMessageAsync(action, target);
    }

    public void Send(MessageAction action, MessageTarget target)
    {
        SendRequestMessage(action, target);
    }

    public void Send(MessageAction action, MessageTarget target, DateTime? dateTime, string d1)
    {
        SendRequestMessage(action, target, dateTime: dateTime, description: d1);
    }

    public void Send(MessageAction action, MessageTarget target, string d1)
    {
        SendRequestMessage(action, target, description: d1);
    }

    public void Send(MessageAction action, MessageTarget target, string d1, Guid userId)
    {
        if (TryAddNotificationParam(action, userId, out var parametr))
        {
            SendRequestMessage(action, target, description: [d1, parametr]);
        }
        else
        {
            SendRequestMessage(action, target, description: d1);
        }
    }

    public void Send(MessageAction action, MessageTarget target, string d1, string d2, IEnumerable<FilesAuditReference> references = null, DateTime? dateTime = null)
    {
        SendRequestMessage(action, target, description: [d1, d2], references: references, dateTime: dateTime);
    }

    public void Send(MessageAction action, MessageTarget target, string[] description, IEnumerable<FilesAuditReference> references = null)
    {
        SendRequestMessage(action, target, description: description, references: references);
    }

    public void Send(MessageAction action, MessageTarget target, IEnumerable<string> d1)
    {
        SendRequestMessage(action, target, description: string.Join(", ", d1));
    }

    public void Send(MessageAction action, MessageTarget target, IEnumerable<string> d1, List<Guid> userIds, EmployeeType userType)
    {
        if (TryAddNotificationParam(action, userIds, out var parametr, userType))
        {
            SendRequestMessage(action, target, description: [string.Join(", ", d1), parametr]);
        }
        else
        {
            SendRequestMessage(action, target, description: string.Join(", ", d1));
        }
    }

    public void SendLoginMessage(MessageAction action, string loginName, MessageTarget target)
    {
        SendRequestMessage(action, target, loginName);
    }

    /// <summary>
    /// Sends an event of an action that is stored in the call and waits for the store. Returns the id of the stored
    /// record; 0 while the audit trail is off or the message policy keeps the event out, when nothing is to be stored;
    /// and null when the event was to be stored and was not: neither an HTTP request nor an <paramref name="initiator"/>,
    /// or the store failed. A background job names itself as the initiator.
    /// </summary>
    public async Task<int?> SendStoredAsync(MessageAction action, MessageTarget target, string[] description, IEnumerable<FilesAuditReference> references = null, MessageInitiator? initiator = null)
    {
        if (Sender == null)
        {
            return 0;
        }

        if (Request == null && initiator == null)
        {
            logger.DebugEmptyHttpRequest(action);

            return null;
        }

        var message = messageFactory.Create(Request, initiator?.ToStringFast(), null, action, target, references, description);
        if (!messagePolicy.Check(message))
        {
            return 0;
        }

        var id = await Sender.SendAsync(message);

        return id > 0 ? id : null;
    }

    #endregion

    private void SendRequestMessage(MessageAction action, MessageTarget target = null, string loginName = null, DateTime? dateTime = null,
        IEnumerable<FilesAuditReference> references = null, params string[] description)
    {
        if (Sender == null)
        {
            return;
        }

        if (Request == null)
        {
            logger.DebugEmptyHttpRequest(action);

            return;
        }

        var message = messageFactory.Create(Request, loginName, dateTime, action, target, references, description);
        if (!messagePolicy.Check(message))
        {
            return;
        }

        _ = Sender.SendAsync(message);
    }

    private async Task SendRequestMessageAsync(MessageAction action, MessageTarget target = null, string loginName = null, DateTime? dateTime = null,
        IEnumerable<FilesAuditReference> references = null, params string[] description)
    {
        if (Sender == null)
        {
            return;
        }

        if (Request == null)
        {
            logger.DebugEmptyHttpRequest(action);

            return;
        }

        var message = messageFactory.Create(Request, loginName, dateTime, action, target, references, description);
        if (!messagePolicy.Check(message))
        {
            return;
        }

        await Sender.SendAsync(message);
    }

    #region HttpHeaders

    public void SendHeadersMessage(MessageAction action)
    {
        SendRequestHeadersMessage(action);
    }

    public void SendHeadersMessage(MessageAction action, params string[] description)
    {
        SendRequestHeadersMessage(action, description: description);
    }

    public void SendHeadersMessage(MessageAction action, MessageTarget target, IDictionary<string, StringValues> httpHeaders, string d1)
    {
        SendRequestHeadersMessage(action, target, httpHeaders, null, d1);
    }

    public void SendHeadersMessage(MessageAction action, MessageTarget target, IDictionary<string, StringValues> httpHeaders, IEnumerable<string> d1, IEnumerable<FilesAuditReference> references = null)
    {
        SendRequestHeadersMessage(action, target, httpHeaders, references, d1?.ToArray());
    }

    public void SendHeadersMessage(MessageAction action, MessageTarget target, IDictionary<string, StringValues> httpHeaders, IEnumerable<string> d1, List<Guid> userIds, EmployeeType userType)
    {
        if (TryAddNotificationParam(action, userIds, out var parametr, userType))
        {
            SendRequestHeadersMessage(action, target, httpHeaders, description: [string.Join(", ", d1), parametr]);
        }
        else
        {
            SendRequestHeadersMessage(action, target, httpHeaders, description: string.Join(", ", d1));
        }
    }

    private void SendRequestHeadersMessage(MessageAction action, MessageTarget target = null, IDictionary<string, StringValues> httpHeaders = null,
        IEnumerable<FilesAuditReference> references = null, params string[] description)
    {
        if (Sender == null)
        {
            return;
        }

        if (httpHeaders == null && Request != null)
        {
            httpHeaders = MessageSettings.GetHttpHeaders(Request);
        }

        var message = messageFactory.Create(httpHeaders, action, target, references, description);
        if (!messagePolicy.Check(message))
        {
            return;
        }

        _ = Sender.SendAsync(message);
    }

    #endregion

    #region Initiator

    public void Send(MessageInitiator initiator, MessageAction action, params string[] description)
    {
        SendInitiatorMessage(initiator.ToStringFast(), action, null, null, description);
    }

    #endregion

    #region Initiator & Target

    public void Send(MessageInitiator initiator, MessageAction action, MessageTarget target, IEnumerable<FilesAuditReference> references = null, params string[] description)
    {
        SendInitiatorMessage(initiator.ToStringFast(), action, target, references, description);
    }

    #endregion

    private void SendInitiatorMessage(string initiator, MessageAction action, MessageTarget target, IEnumerable<FilesAuditReference> references = null, params string[] description)
    {
        if (Sender == null)
        {
            return;
        }

        var message = messageFactory.Create(Request, initiator, null, action, target, references, description);
        if (!messagePolicy.Check(message))
        {
            return;
        }

        _ = Sender.SendAsync(message);
    }

    public async Task<int> SendLoginMessageAsync(MessageUserData userData, MessageAction action, string initiator, params string[] description)
    {
        if (Sender == null)
        {
            return 0;
        }

        var message = messageFactory.Create(Request, userData, action, initiator, description);
        if (!messagePolicy.Check(message))
        {
            return 0;
        }

        return await Sender.SendAsync(message);
    }

    /// <summary>
    /// Sends a message for a caller that is not the request's portal session, e.g. one a signature names:
    /// the portal and the user are <paramref name="userData"/>; address, user agent and page come from the request.
    /// </summary>
    public async Task SendAsync(MessageUserData userData, MessageInitiator initiator, MessageAction action, MessageTarget target, params string[] description)
    {
        if (Sender == null)
        {
            return;
        }

        var message = messageFactory.Create(Request, userData, initiator.ToStringFast(), action, target, description);
        if (!messagePolicy.Check(message))
        {
            return;
        }

        await Sender.SendAsync(message);
    }

    /// <summary>
    /// Records a login of a caller that is not the request's portal session: <paramref name="login"/> is the name the
    /// login history shows. The entry is not an active connection of the user.
    /// </summary>
    public async Task SendLoginAsync(MessageUserData userData, string login, MessageAction action)
    {
        if (Sender == null)
        {
            return;
        }

        var message = messageFactory.Create(Request, userData, login, action, null);
        if (!messagePolicy.Check(message))
        {
            return;
        }

        await Sender.SendAsync(message);
    }

    public async Task SendAsync(MessageUserData userData, MessageAction action, string ip, string browser, string platform, params string[] description)
    {
        if (Sender == null)
        {
            return;
        }

        var message = messageFactory.Create(userData, action, ip, browser, platform, description);
        if (!messagePolicy.Check(message))
        {
            return;
        }

        await Sender.SendAsync(message);
    }

    private static bool TryAddNotificationParam(MessageAction action, Guid userId, out string parameter)
    {
        return TryAddNotificationParam(action, [userId], out parameter);
    }

    private static bool TryAddNotificationParam(MessageAction action, List<Guid> userIds, out string parameter, EmployeeType userType = 0)
    {
        parameter = "";

        switch (action)
        {
            case MessageAction.UsersUpdatedType:
                parameter = JsonSerializer.Serialize(new EventDescription<int>
                {
                    UserIds = userIds,
                    UserRole = (int)userType
                }, _serializerOptions);
                break;
            case MessageAction.UserCreated or MessageAction.UserUpdated:
                parameter = JsonSerializer.Serialize(new EventDescription<int>
                {
                    UserIds = userIds
                }, _serializerOptions);
                break;
            default:
                return false;
        }

        return true;
    }
}

public class EventDescription<T>
{
    public T RoomId { get; set; }
    public string RoomTitle { get; set; }
    public string RoomOldTitle { get; set; }
    public string RootFolderTitle { get; set; }
    public int UserRole { get; set; }
    public List<Guid> UserIds { get; set; }
    public Guid? CreateBy { get; set; }
    public T ParentId { get; set; }
    public string ParentTitle { get; set; }
    public int? ParentType { get; set; }
    public int? Type { get; set; }
    public string ToParentTitle { get; set; }
    public int? ToParentType { get; set; }
    public string FromParentTitle { get; set; }
    public int? FromParentType { get; set; }
    public int? FromFolderId { get; set; }
    public bool? IsAgent { get; set; }

    /// <summary>
    /// Set on an event of an AI agent, an AI project, a skill set or a knowledge base: the audit trail gives the event
    /// the context "AI Chat: &lt;title&gt;". Its location follows the action, not this mark.
    /// </summary>
    public bool? IsAiChat { get; set; }

    /// <summary>
    /// Set only on an event of a private room: the titles in this event the audit trail must not show. The history of
    /// the room, which its members read, shows them.
    /// </summary>
    public List<string> PrivateTitles { get; set; }
}