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

/// <summary>Who a socket belongs to: what common/ASC.Socket.IO kept in the express-session of the socket.</summary>
/// <param name="Id">The user id; for an anonymous visitor of a shared link, the link id.</param>
/// <param name="TenantId">The portal the socket belongs to.</param>
/// <param name="IsAdmin">A DocSpace admin: may join the "backup" room.</param>
/// <param name="IsOwner">The portal owner: may join the "backup" room.</param>
/// <param name="LinkId">The shared link a signed-in user opened, which adds the "-{linkId}" individual rooms.</param>
/// <param name="Anonymous">A visitor of a shared link who is not signed in.</param>
/// <param name="FilesOnly">Connected with an OAuth token of an application, which holds a files scope and not the
/// user's whole access: joins the rooms of files and folders, its own user room and "restore", nothing else.</param>
public sealed record SocketUser(
    string Id,
    int TenantId,
    bool IsAdmin = false,
    bool IsOwner = false,
    string? LinkId = null,
    bool Anonymous = false,
    bool FilesOnly = false);

/// <summary>A backend service connected with the machine key instead of a user (files.js "session.system").</summary>
public sealed class SystemSocketUser
{
    public static readonly SystemSocketUser Instance = new();

    private SystemSocketUser()
    {
    }
}

/// <summary>
/// Port of the connection logic of common/ASC.Socket.IO/app/hubs/files.js: the commands a client sends (subscribe and
/// friends), the room naming "{tenant}-{part}", the individual rooms "-{userId}"/"-{linkId}", the private room
/// "{tenant}-private-{userId}" only the server puts a connection into, the admin rooms ("backup",
/// "members-webplugins"), the events a client relays to the other members of a room, and "connection-init".
/// </summary>
public sealed partial class DocSpaceHub
{
    private static readonly string[] _commonRooms = ["storage-encryption"];
    private static readonly string[] _adminRoomParts = ["backup", "members-webplugins"];

    // What a client may send, by the kind of its socket.
    private readonly FrozenDictionary<string, Action<SocketIoSocket, JsonElement>> _systemHandlers;
    private readonly FrozenDictionary<string, Action<SocketIoSocket, JsonElement>> _filesHandlers;
    private readonly FrozenDictionary<string, Action<SocketIoSocket, JsonElement>> _userHandlers;

    public DocSpaceHub(SocketRouter router)
    {
        // files.js: a system client only plays ping-pong; "pong" carries moment.utc(), which JSON writes as an ISO date
        // with milliseconds.
        _systemHandlers = new Dictionary<string, Action<SocketIoSocket, JsonElement>>
        {
            ["ping"] = (socket, _) => socket.Connection.SendMessage("2" + SocketRouter.EventArray("pong", w =>
                w.WriteStringValue(DateTime.UtcNow.ToString("yyyy-MM-dd'T'HH:mm:ss.fff'Z'", System.Globalization.CultureInfo.InvariantCulture))))
        }.ToFrozenDictionary(StringComparer.Ordinal);

        var handlers = new Dictionary<string, Action<SocketIoSocket, JsonElement>>
        {
            ["subscribe"] = (socket, arg) => Change(UserOf(socket), arg, part =>
            {
                if (MayJoin(UserOf(socket), part))
                {
                    socket.Join(Room(UserOf(socket), part));
                }
            }),
            ["unsubscribe"] = (socket, arg) => Change(UserOf(socket), arg, part => socket.Leave(Room(UserOf(socket), part))),
            ["subscribeInSpaces"] = (socket, arg) => Change(UserOf(socket), arg, room =>
            {
                var user = UserOf(socket);
                if (MayJoinInSpaces(room, user.TenantId, user.IsAdmin || user.IsOwner))
                {
                    socket.Join(room);
                }
            }),
            ["unsubscribeInSpaces"] = (socket, arg) => Change(UserOf(socket), arg, socket.Leave),
            // The id goes back as a value of the type the client sent: a number stays a number, 5.0 is relayed as 5. No
            // folder has an id of another kind, and no socket can be in the room of a longer one.
            ["refresh-folder"] = (socket, arg) =>
            {
                if (JsValue.IsId(arg, router.Server.Engine.Options.MaxRoomNameLength))
                {
                    router.Emit(Room(UserOf(socket), $"DIR-{JsValue.ToJsString(arg)}"), SocketRouter.EventArray("refresh-folder", w => JsValue.WriteId(w, arg)), socket.Id);
                }
            }
        };
        _filesHandlers = handlers.ToFrozenDictionary(StringComparer.Ordinal);

        handlers["restore-backup"] = (socket, arg) =>
        {
            // files.js read data.dump, which throws for no argument and for null: nothing was relayed.
            if (arg.ValueKind is not (JsonValueKind.Undefined or JsonValueKind.Null))
            {
                router.Emit(JsValue.IsTruthy(JsValue.Get(arg, "dump")) ? "restore" : Room(UserOf(socket), "restore"), SocketRouter.EventArray("restore-backup"), socket.Id);
            }
        };
        handlers["storage-encryption"] = (socket, _) =>
            router.Emit("storage-encryption", SocketRouter.EventArray("storage-encryption"), socket.Id);
        _userHandlers = handlers.ToFrozenDictionary(StringComparer.Ordinal);

        router.Server.OnConnecting = SetUp;
        router.Server.OnConnection = Greet;
    }

    /// <summary>Raised for every connected socket; the host logs it.</summary>
    public Action<SocketIoSocket>? Connected { get; set; }

    /// <summary>Gives the socket its handlers and the rooms it is in without asking.</summary>
    private void SetUp(SocketIoSocket socket)
    {
        if (socket.User is SystemSocketUser)
        {
            socket.Handlers = _systemHandlers;
            return;
        }

        if (socket.User is not SocketUser user)
        {
            return;
        }

        socket.Handlers = user.FilesOnly ? _filesHandlers : _userHandlers;
        var tenant = user.TenantId.ToString(System.Globalization.CultureInfo.InvariantCulture);

        if (user.FilesOnly)
        {
            // Neither the private room (webhook and plugin events) nor change-my-type (the user's profile): no files scope
            // covers them. The room an application is in brings no event, only the disconnect.
            socket.Join(ApplicationRoom(tenant, user.Id));
            return;
        }

        if (!user.Anonymous)
        {
            socket.Join(PrivateRoom(tenant, user.Id));
        }

        // files.js: changeSubscription("change-my-type", true, subscribe) on connect.
        socket.Join(Room(user, "change-my-type"));
        socket.Join(Room(user, $"change-my-type-{user.Id}"));
        if (user.LinkId is not null)
        {
            socket.Join(Room(user, $"change-my-type-{user.LinkId}"));
        }
    }

    private void Greet(SocketIoSocket socket)
    {
        if (socket.User is SocketUser)
        {
            socket.Connection.SendMessage("2" + SocketRouter.EventArray("connection-init"));
        }
        Connected?.Invoke(socket);
    }

    private static SocketUser UserOf(SocketIoSocket socket) => (SocketUser)socket.User;

    private static string Room(SocketUser user, string part) => _commonRooms.Contains(part)
        ? part
        : string.Create(System.Globalization.CultureInfo.InvariantCulture, $"{user.TenantId}-{part}");

    private static bool MayJoin(SocketUser user, string part) => !_adminRoomParts.Contains(part) || user.IsAdmin || user.IsOwner;

    // The user's own room brings the logout of their sessions (and the name of a wallet service whose limits
    // changed), "restore" the restore of the portal.
    private static bool IsFilesPart(SocketUser user, string part) => FilesRoomPart().IsMatch(part) || part == "restore" || part == user.Id;

    // A part no client may subscribe to or leave: the private room, the module rooms for a share-link visitor, and
    // for an application's token everything its files scope does not open.
    private static bool IsRefused(SocketUser user, string part) => PrivateRoomPart().IsMatch(part) ||
        (user.Anonymous && ModuleRoomPart().IsMatch(part)) ||
        (user.FilesOnly && !IsFilesPart(user, part));

    private static void Change(SocketUser user, JsonElement arg, Action<string> apply)
    {
        // files.js destructures { roomParts, individual } from the argument and returns on a falsy roomParts.
        var roomParts = JsValue.Get(arg, "roomParts");
        if (!JsValue.IsTruthy(roomParts))
        {
            return;
        }

        // An array keeps its string parts that are not refused; a single part must be a string and not refused.
        List<string> parts;
        if (roomParts.ValueKind == JsonValueKind.Array)
        {
            parts = roomParts.EnumerateArray()
                .Where(p => p.ValueKind == JsonValueKind.String && !IsRefused(user, p.GetString()!))
                .Select(p => p.GetString()!)
                .ToList();
        }
        else if (roomParts.ValueKind == JsonValueKind.String && !IsRefused(user, roomParts.GetString()!))
        {
            parts = [roomParts.GetString()!];
        }
        else
        {
            return;
        }

        if (parts.Count == 0)
        {
            return;
        }

        var individual = JsValue.IsTruthy(JsValue.Get(arg, "individual"));

        foreach (var part in parts)
        {
            apply(part);
        }

        if (!individual)
        {
            return;
        }

        foreach (var part in parts)
        {
            apply($"{part}-{user.Id}");
        }

        if (user.LinkId is not null)
        {
            foreach (var part in parts)
            {
                apply($"{part}-{user.LinkId}");
            }
        }
    }

    /// <summary>The room of a user's sockets, those of applications left out. No client can join or leave it.</summary>
    internal static string PrivateRoom(string tenant, string userId) => $"{tenant}-private-{userId}";

    /// <summary>
    /// The room of a user's <see cref="SocketUser.FilesOnly"/> sockets: they are disconnected through it, no event is sent
    /// to it. It is named as a private room, so no client can join or leave it.
    /// </summary>
    internal static string ApplicationRoom(string tenant, string userId) => $"{tenant}-private-application-{userId}";

    /// <summary>
    /// roomNames.js <c>mayJoinInSpaces</c>: the full room name a <c>subscribeInSpaces</c> may join. Never a
    /// "members-webplugins" room; an admin room ("backup", "members-webplugins") only for an admin of its own portal
    /// or with no portal prefix; any other room.
    /// </summary>
    public static bool MayJoinInSpaces(string room, int tenantId, bool isAdmin)
    {
        if (MembersPluginsRoom().IsMatch(room))
        {
            return false;
        }

        var adminRoom = AdminRoom().Match(room);
        if (!adminRoom.Success)
        {
            return true;
        }

        // Number(prefix) === tenantId; leading zeros do not count, as in Number("007").
        return isAdmin && (!adminRoom.Groups[1].Success ||
            adminRoom.Groups[1].Value.TrimStart('0') == tenantId.ToString(System.Globalization.CultureInfo.InvariantCulture));
    }

    // "private" alone as well: with "individual" the user id is added to it after the check.
    // JavaScript's \d and $ are ASCII digits and the very end; .NET's are any Unicode digit and "before a final \n".
    [GeneratedRegex(@"^([0-9]+-)?private(-|\z)", RegexOptions.CultureInvariant)]
    private static partial Regex PrivateRoomPart();

    [GeneratedRegex("^([0-9]+-)?plugin-", RegexOptions.CultureInvariant)]
    private static partial Regex ModuleRoomPart();

    [GeneratedRegex("^(DIR|FILE)-", RegexOptions.CultureInvariant)]
    private static partial Regex FilesRoomPart();

    [GeneratedRegex(@"^(?:([0-9]+)-)?(backup|members-webplugins)\z", RegexOptions.CultureInvariant)]
    private static partial Regex AdminRoom();

    [GeneratedRegex(@"^([0-9]+-)?members-webplugins\z", RegexOptions.CultureInvariant)]
    private static partial Regex MembersPluginsRoom();
}
