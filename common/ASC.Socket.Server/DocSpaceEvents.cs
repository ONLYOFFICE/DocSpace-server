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

namespace ASC.Socket.Server;

/// <summary>
/// Port of the server-to-client events of common/ASC.Socket.IO: each method of the "files" hub (in Node
/// <c>POST /controller/files/{method}</c>, app/controllers/files.js) and what app/hubs/files.js emits for it - the
/// room, the event name and the payload, with the JavaScript reading of the body kept (a missing field is left out of
/// an object and written as null in an argument list, a room is built from <c>String(value)</c>).
/// </summary>
public sealed partial class DocSpaceEvents
{
    private readonly SocketRouter _router;
    private readonly FrozenDictionary<string, Action<JsonElement>> _methods;

    public DocSpaceEvents(SocketRouter router)
    {
        _router = router;
        _methods = new Dictionary<string, Action<JsonElement>>(StringComparer.Ordinal)
        {
            ["start-edit"] = b => Emit(Room(b), "s:start-edit-file", w => Obj(w, b, "fileId", "editingBy")),
            ["stop-edit"] = b => Emit(Room(b), "s:stop-edit-file", w => JsValue.WriteElement(w, Get(b, "fileId"))),
            ["create-file"] = b => ModifyFolder(b, "create", "file"),
            ["create-thread-file"] = CreateThreadFile,
            ["create-form"] = CreateForm,
            ["create-folder"] = b => ModifyFolder(b, "create", "folder"),
            ["update-file"] = b => ModifyFolder(b, "update", "file"),
            ["update-folder"] = b => ModifyFolder(b, "update", "folder"),
            ["delete-file"] = b => ModifyFolder(b, "delete", "file"),
            ["delete-folder"] = b => ModifyFolder(b, "delete", "folder"),
            ["mark-as-new-file"] = b => ForEach(b, MarkAsNewFile),
            ["mark-as-new-folder"] = b => ForEach(b, MarkAsNewFolder),
            ["change-quota-used-value"] = b => Emit(Room(b), "s:change-quota-used-value", w => Obj(w, b, "featureId", "value")),
            ["change-quota-feature-value"] = b => Emit(Room(b), "s:change-quota-feature-value", w => Obj(w, b, "featureId", "value")),
            ["change-user-quota-used-value"] = ChangeUserQuota,
            ["change-invitation-limit-value"] = b => Emit(Room(b), "s:change-invitation-limit-value", w => JsValue.WriteElement(w, Get(b, "value"))),
            ["change-web-plugin"] = b => Emit(Room(b), "s:change-web-plugin", w => Obj(w, b, "webPluginName", "enabled")),
            ["change-personal-web-plugin"] = b => Emit(Room(b), "s:change-personal-web-plugin", w => Obj(w, b, "webPluginName", "enabled")),
            ["change-members-web-plugin"] = b => Emit(Room(b), "s:change-members-web-plugin", w => Obj(w, b, "userId", "webPluginName", "enabled")),
            ["change-app-enabled"] = b => Emit(Room(b), "s:change-app-enabled", w => Obj(w, b, "id", "enabled")),
            ["top-up-wallet"] = b => Emit(Room(b), "s:top-up-wallet", w => Obj(w, b, "auto")),
            ["wallet-low-balance"] = b => Emit(Room(b), "s:wallet-low-balance", w => Obj(w, b)),
            ["change-tariff"] = b => Emit(Room(b), "s:change-tariff", w => Obj(w, b)),
            ["change-service-limits"] = b => ForRoomOrUsers(b, "s:change-service-limits", w => Obj(w, b, "serviceName", "id")),
            ["update-history"] = b => Emit(Room(b), "s:update-history", w => Obj(w, b, "id", "type")),
            ["logout-session"] = LogoutSession,
            ["change-deep-link-handling-mode"] = b => PrivateUserEvent("change-deep-link-handling-mode", b),
            ["change-my-type"] = ChangeMyType,
            ["add-user"] = b => Emit($"{Str(b, "tenantId")}-users", "s:add-user", w => IdData(w, Get(b, "user"))),
            ["update-user"] = b => Emit($"{Str(b, "tenantId")}-users", "s:update-user", w => IdData(w, Get(b, "user"))),
            ["delete-user"] = b => Emit($"{Str(b, "tenantId")}-users", "s:delete-user", w => JsValue.WriteElement(w, Get(b, "userId"))),
            ["add-group"] = b => Emit($"{Str(b, "tenantId")}-groups", "s:add-group", w => IdData(w, Get(b, "group"))),
            ["update-group"] = b => Emit($"{Str(b, "tenantId")}-groups", "s:update-group", w => IdData(w, Get(b, "group"))),
            ["delete-group"] = b => Emit($"{Str(b, "tenantId")}-groups", "s:delete-group", w => JsValue.WriteElement(w, Get(b, "groupId"))),
            ["add-guest"] = b => Emit($"{Str(b, "tenantId")}-guests-{Str(b, "room")}", "s:add-guest", w => IdData(w, Get(b, "guest"))),
            ["update-guest"] = b => Emit($"{Str(b, "tenantId")}-guests-{Str(b, "room")}", "s:update-guest", w => IdData(w, Get(b, "guest"))),
            ["delete-guest"] = b => Emit($"{Str(b, "tenantId")}-guests-{Str(b, "room")}", "s:delete-guest", w => JsValue.WriteElement(w, Get(b, "guestId"))),
            ["telegram"] = b => Emit($"{Str(b, "tenantId")}-telegram", "s:telegram", w => JsValue.WriteElement(w, Get(b, "userId"))),
            ["update-telegram"] = b => Emit($"{Str(b, "tenantId")}-telegram-{Str(b, "userId")}", "s:update-telegram", w => JsValue.WriteElement(w, Get(b, "username"))),
            ["backup-progress"] = b => Emit(DumpRoom(b, "backup"), "s:backup-progress", w => Progress(w, b)),
            ["restore-progress"] = b => Emit(DumpRoom(b, "restore"), "s:restore-progress", w => Progress(w, b)),
            ["end-backup"] = b => Emit(DumpRoom(b, "backup"), "s:backup-progress", w => JsValue.WriteElement(w, Get(b, "result"))),
            ["end-restore"] = b => Emit(DumpRoom(b, "restore"), "s:restore-progress", w => JsValue.WriteElement(w, Get(b, "result"))),
            ["encryption-progress"] = b => Emit(Room(b), "s:encryption-progress", w => Obj(w, b, "percentage", "error")),
            ["self-restriction-file"] = b => Emit(Room(b), "s:self-restriction-file", w => Obj(w, b, "id", "data")),
            ["self-restriction-folder"] = b => Emit(Room(b), "s:self-restriction-folder", w => Obj(w, b, "id", "data")),
            ["commit-chat-message"] = b => Emit(Room(b), "s:commit-chat-message", w => Obj(w, b, "messageId")),
            ["update-chat"] = b => Emit($"{Str(b, "room")}-{Str(b, "userId")}", "s:update-chat", w => Obj(w, b, "chatId", "chatTitle")),
            ["chat-export"] = b => Emit(Room(b), "s:export-chat", w => Obj(w, b, "resultFile", "error")),
            ["change-access-rights-file"] = b => Emit($"{Str(b, "room")}-{Str(b, "userId")}", "s:change-access-rights-file", w => Obj(w, b, "id", "data")),
            ["change-access-rights-folder"] = b => Emit($"{Str(b, "room")}-{Str(b, "userId")}", "s:change-access-rights-folder", w => Obj(w, b, "id", "data")),
            ["quota_exceeded"] = b => Emit(Room(b), "s:quota_exceeded", w =>
            {
                w.WriteStartObject();
                JsValue.WriteProperty(w, "data", b);
                w.WriteEndObject();
            }),
            ["change-ai-config"] = b => Emit(Room(b), "s:change-ai-config", null),
            ["change-ai-access-settings"] = b => Emit(Room(b), "s:change-ai-access-settings", w => Obj(w, b, "enabled")),
            ["change-private-room-links-settings"] = b => Emit(Room(b), "s:change-private-room-links-settings", w => Obj(w, b, "enabled")),
            ["change-recovery-key"] = b => Emit(Room(b), "s:change-recovery-key", w => Obj(w, b, "id", "state")),
            ["change-recovery-key-pin"] = b => PrivateUserEvent("change-recovery-key-pin", b),
            ["change-recovery-key-admins"] = b => PrivateUsersEvent("change-recovery-key-admins", b),
            ["change-recovery-key-coverage"] = b => PrivateUsersEvent("change-recovery-key-coverage", b),
            ["change-room-file-keys"] = b => Emit(Room(b), "s:change-room-file-keys", w => Obj(w, b, "id")),
            ["change-external-sharing-settings"] = b => Emit(Room(b), "s:change-external-sharing-settings", w => Obj(w, b,
                "externalShare", "defaultShareLinkInternal", "externalShareApplyToDocuments", "externalShareApplyToRooms", "blockExistingLinksOnRestrict")),
            ["external-db-settings"] = b => Emit($"{Str(b, "tenantId")}-external-db-settings", "s:external-db-settings", w => Obj(w, b, "externalDbEnabled")),
            ["form-suggested-questions"] = b => Emit(Room(b), "s:form-suggested-questions", w => Obj(w, b, "attachmentId", "questions")),
            ["plugin-event"] = PluginEvent,
            ["add-webhook"] = b => WebhookEvent("add-webhook", b),
            ["update-webhook"] = b => WebhookEvent("update-webhook", b),
            ["delete-webhook"] = b => WebhookEvent("delete-webhook", b),
            ["add-webhook-log"] = b => WebhookEvent("add-webhook-log", b),
            ["update-webhook-log"] = b => WebhookEvent("update-webhook-log", b)
        }.ToFrozenDictionary(StringComparer.Ordinal);
    }

    /// <summary>The methods the hub serves: the method names the notifiers send.</summary>
    public IEnumerable<string> Methods => _methods.Keys;

    /// <summary>Emits what the method emits for the body. False for a method the hub does not serve.</summary>
    public bool Handle(string method, JsonElement body)
    {
        if (!_methods.TryGetValue(method, out var handler))
        {
            return false;
        }

        handler(body);
        return true;
    }

    private void Emit(string? room, string eventName, Action<Utf8JsonWriter>? writeArgument)
    {
        // files.js: io.to(undefined) and io.to(null) reached no socket. Sending to a room named "undefined" would reach whoever joined
        // one by that name.
        if (room is null)
        {
            return;
        }

        _router.Emit(room, SocketRouter.EventArray(eventName, writeArgument));
    }

    /// <summary>The room a body names, or null when it names none (JavaScript's undefined or null).</summary>
    private static string? Room(JsonElement body)
    {
        var room = JsValue.Get(body, "room");
        return room.ValueKind is JsonValueKind.Undefined or JsonValueKind.Null ? null : JsValue.ToJsString(room);
    }

    private static JsonElement Get(JsonElement body, string name) => JsValue.Get(body, name);

    private static string Str(JsonElement body, string name) => JsValue.ToJsString(JsValue.Get(body, name));

    /// <summary>An object of the named fields of the body, in that order, without the missing ones.</summary>
    private static void Obj(Utf8JsonWriter writer, JsonElement body, params string[] names)
    {
        writer.WriteStartObject();
        foreach (var name in names)
        {
            JsValue.WriteProperty(writer, name, JsValue.Get(body, name));
        }
        writer.WriteEndObject();
    }

    /// <summary><c>{ id: x.id, data: x }</c> of add-user and its siblings.</summary>
    private static void IdData(Utf8JsonWriter writer, JsonElement entity)
    {
        writer.WriteStartObject();
        JsValue.WriteProperty(writer, "id", JsValue.Get(entity, "id"));
        JsValue.WriteProperty(writer, "data", entity);
        writer.WriteEndObject();
    }

    private static void Progress(Utf8JsonWriter writer, JsonElement body)
    {
        writer.WriteStartObject();
        JsValue.WriteProperty(writer, "progress", JsValue.Get(body, "percentage"));
        writer.WriteEndObject();
    }

    /// <summary>The installation-wide room of a dump, the portal's room otherwise.</summary>
    private static string DumpRoom(JsonElement body, string room) =>
        JsValue.IsTruthy(JsValue.Get(body, "dump")) ? room : $"{Str(body, "tenantId")}-{room}";

    /// <summary>
    /// files.js: a truthy userIds sends to "{room}-{userId}" per entry, otherwise to the room. The event is the same
    /// for every recipient, so it is written once.
    /// </summary>
    private void ForRoomOrUsers(JsonElement body, string eventName, Action<Utf8JsonWriter> writeArgument)
    {
        var userIds = Get(body, "userIds");
        if (!JsValue.IsTruthy(userIds))
        {
            Emit(Room(body), eventName, writeArgument);
            return;
        }

        if (userIds.ValueKind != JsonValueKind.Array)
        {
            return;
        }

        var room = Str(body, "room");
        var eventArray = SocketRouter.EventArray(eventName, writeArgument);
        foreach (var userId in userIds.EnumerateArray())
        {
            _router.Emit($"{room}-{JsValue.ToJsString(userId)}", eventArray);
        }
    }

    private void ModifyFolder(JsonElement body, string cmd, string type) =>
        ForRoomOrUsers(body, "s:modify-folder", w =>
        {
            w.WriteStartObject();
            w.WriteString("cmd", cmd);
            JsValue.WriteProperty(w, "id", Get(body, "id"));
            w.WriteString("type", type);
            JsValue.WriteProperty(w, "data", Get(body, "data"));
            w.WriteEndObject();
        });

    private void CreateForm(JsonElement body) =>
        ForRoomOrUsers(body, "s:modify-room", w =>
        {
            w.WriteStartObject();
            w.WriteString("cmd", "create-form");
            JsValue.WriteProperty(w, "id", Get(body, "id"));
            w.WriteString("type", "file");
            JsValue.WriteProperty(w, "data", Get(body, "data"));
            JsValue.WriteProperty(w, "isOneMember", Get(body, "isOneMember"));
            w.WriteEndObject();
        });

    private static void ForEach(JsonElement items, Action<JsonElement> handle)
    {
        if (items.ValueKind != JsonValueKind.Array)
        {
            return;
        }

        foreach (var item in items.EnumerateArray())
        {
            handle(item);
        }
    }

    private void MarkAsNewFile(JsonElement item) =>
        Emit(Room(item), "s:markasnew-file", w => Obj(w, item, "fileId", "count"));

    private void MarkAsNewFolder(JsonElement item)
    {
        var room = Str(item, "room");
        ForEach(Get(item, "userIds"), user => Emit($"{room}-{Str(user, "owner")}", "s:markasnew-folder", w =>
        {
            w.WriteStartObject();
            JsValue.WriteProperty(w, "folderId", Get(item, "folderId"));
            JsValue.WriteProperty(w, "count", Get(user, "count"));
            w.WriteEndObject();
        }));
    }

    private void ChangeUserQuota(JsonElement body)
    {
        var feature = Get(body, "customQuotaFeature");
        var isTenantQuota = feature.ValueKind == JsonValueKind.String && feature.GetString() == "tenant_custom_quota";
        ForRoomOrUsers(body, "s:change-user-quota-used-value", w =>
        {
            w.WriteStartObject();
            JsValue.WriteProperty(w, "customQuotaFeature", feature);
            if (isTenantQuota)
            {
                JsValue.WriteProperty(w, "enableQuota", Get(body, "enableQuota"));
                JsValue.WriteProperty(w, "quota", Get(body, "quotaLimit"));
            }
            else
            {
                JsValue.WriteProperty(w, "usedSpace", Get(body, "usedSpace"));
                JsValue.WriteProperty(w, "quotaLimit", Get(body, "quotaLimit"));
            }
            w.WriteEndObject();
        });
    }

    private void ChangeMyType(JsonElement body)
    {
        var user = Get(body, "user");
        var room = $"{Str(body, "tenantId")}-change-my-type-{Str(user, "id")}";
        Emit(room, "s:change-my-type", w =>
        {
            w.WriteStartObject();
            JsValue.WriteProperty(w, "id", JsValue.Get(user, "id"));
            JsValue.WriteProperty(w, "data", user);
            JsValue.WriteProperty(w, "admin", Get(body, "admin"));
            JsValue.WriteProperty(w, "hasPersonalFolder", Get(body, "hasPersonalFolder"));
            w.WriteEndObject();
        });

        // The new type changes what the connection may join: the client connects again.
        _router.DisconnectSockets(room);
        DisconnectUser(Str(body, "tenantId"), Str(user, "id"));
    }

    private void LogoutSession(JsonElement body)
    {
        var room = Room(body);
        Emit(room, "s:logout-session", w => Obj(w, body, "loginEventId", "redirectUrl"));

        // Without a login event every session of the user ends: their sockets go too.
        if (room is not null && !JsValue.IsTruthy(Get(body, "loginEventId")))
        {
            _router.DisconnectSockets(room);

            // The room is "{tenant}-{userId}": a socket that did not subscribe to it, or left it, ends as well.
            var dash = room.IndexOf('-');
            if (dash > 0)
            {
                DisconnectUser(room[..dash], room[(dash + 1)..]);
            }
        }
    }

    /// <summary>Disconnects the sockets of a user through the rooms only the server puts a socket into, so no client can leave them.</summary>
    private void DisconnectUser(string tenant, string userId)
    {
        _router.DisconnectSockets(DocSpaceHub.PrivateRoom(tenant, userId));
        _router.DisconnectSockets(DocSpaceHub.ApplicationRoom(tenant, userId));
    }

    /// <summary>files.js <c>createThreadFile</c>: to <c>{room}-{userId}</c> of each user, nothing without userIds.</summary>
    private void CreateThreadFile(JsonElement body)
    {
        var room = Str(body, "room");
        ForEach(Get(body, "userIds"), userId => Emit($"{room}-{JsValue.ToJsString(userId)}", "s:modify-thread-files", w =>
        {
            w.WriteStartObject();
            w.WriteString("cmd", "create");
            JsValue.WriteProperty(w, "id", Get(body, "id"));
            JsValue.WriteProperty(w, "threadId", Get(body, "threadId"));
            JsValue.WriteProperty(w, "kind", Get(body, "kind"));
            w.WriteEndObject();
        }));
    }

    /// <summary>
    /// A record of the user's own changed (how documents open in a mobile browser, the pin record of the recovery key):
    /// <c>s:{name}</c> to the user's private room, with no payload; the client re-reads it. Skipped unless the tenant is
    /// a positive integer and the user id a GUID.
    /// </summary>
    private void PrivateUserEvent(string name, JsonElement body)
    {
        var tenantId = Get(body, "tenantId");
        var userId = Get(body, "userId");
        if (!JsValue.IsPositiveInteger(tenantId) || !JsValue.Test(GuidPattern(), userId))
        {
            return;
        }

        Emit($"{JsValue.ToJsString(tenantId)}-private-{JsValue.ToJsString(userId)}", $"s:{name}", null);
    }

    /// <summary>
    /// An event of the recovery key for several users (the list of recovery administrators, the wraps of the key):
    /// <c>s:{name}</c> with no payload to the private room of each named user, who re-reads what changed. Skipped as a
    /// whole unless the tenant is a positive integer and userIds an array of GUIDs.
    /// </summary>
    private void PrivateUsersEvent(string name, JsonElement body)
    {
        var tenantId = Get(body, "tenantId");
        var userIds = Get(body, "userIds");
        if (!JsValue.IsPositiveInteger(tenantId) || userIds.ValueKind != JsonValueKind.Array ||
            !userIds.EnumerateArray().All(id => JsValue.Test(GuidPattern(), id)))
        {
            return;
        }

        var tenant = JsValue.ToJsString(tenantId);
        foreach (var userId in userIds.EnumerateArray())
        {
            Emit($"{tenant}-private-{JsValue.ToJsString(userId)}", $"s:{name}", null);
        }
    }

    /// <summary>
    /// An event of an integration module: <c>plugin:{module}:{event}</c> to <c>{tenant}-plugin-{module}-{room}</c>, or,
    /// addressed to one user, to that user's private room. Skipped when a name does not fit its pattern.
    /// </summary>
    private void PluginEvent(JsonElement body)
    {
        var tenantId = Get(body, "tenantId");
        var module = Get(body, "module");
        var room = Get(body, "room");
        var userId = Get(body, "userId");
        var eventName = Get(body, "event");

        var valid = JsValue.IsPositiveInteger(tenantId) &&
            JsValue.Test(PluginModule(), module) && JsValue.Test(PluginName(), eventName) &&
            (JsValue.IsTruthy(userId)
                ? JsValue.Test(GuidPattern(), userId) && !JsValue.IsTruthy(room)
                : JsValue.Test(PluginName(), room));
        if (!valid)
        {
            return;
        }

        var tenant = JsValue.ToJsString(tenantId);
        var target = JsValue.IsTruthy(userId)
            ? $"{tenant}-private-{JsValue.ToJsString(userId)}"
            : $"{tenant}-plugin-{JsValue.ToJsString(module)}-{JsValue.ToJsString(room)}";
        Emit(target, $"plugin:{JsValue.ToJsString(module)}:{JsValue.ToJsString(eventName)}", w => Obj(w, body, "message"));
    }

    /// <summary>
    /// A webhook subscription or its journal changed: <c>s:{name}</c> with the data to the private room of each user
    /// whose id is a GUID. Skipped unless the tenant is a positive integer and userIds an array.
    /// </summary>
    private void WebhookEvent(string name, JsonElement body)
    {
        var tenantId = Get(body, "tenantId");
        var userIds = Get(body, "userIds");
        if (!JsValue.IsPositiveInteger(tenantId) || userIds.ValueKind != JsonValueKind.Array)
        {
            return;
        }

        var tenant = JsValue.ToJsString(tenantId);
        var eventArray = SocketRouter.EventArray($"s:{name}", w => JsValue.WriteElement(w, Get(body, "data")));
        foreach (var userId in userIds.EnumerateArray())
        {
            if (JsValue.Test(GuidPattern(), userId))
            {
                _router.Emit($"{tenant}-private-{JsValue.ToJsString(userId)}", eventArray);
            }
        }
    }

    [GeneratedRegex("^[A-Za-z0-9_.:-]{1,128}\\z", RegexOptions.CultureInvariant)]
    private static partial Regex PluginName();

    [GeneratedRegex("^[A-Za-z0-9_.-]{1,64}\\z", RegexOptions.CultureInvariant)]
    private static partial Regex PluginModule();

    [GeneratedRegex("^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}\\z", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex GuidPattern();
}
