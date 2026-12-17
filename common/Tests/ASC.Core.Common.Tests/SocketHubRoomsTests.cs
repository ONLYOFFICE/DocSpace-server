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

namespace ASC.Core.Common.Tests;

/// <summary>
/// The room rules and the server events the release added to the Node hub (files.js, roomNames.js, controllers/files.js),
/// on the .NET hub: the private room of a user, the refused subscription parts, the admin rooms, the disconnect of a
/// room, and the checks of the plugin and webhook events.
/// </summary>
[Trait("Category", "Socket")]
public class SocketHubRoomsTests
{
    private const string Guid1 = "0f8fad5b-d9cb-469f-a165-70867728950e";

    private sealed class RecordingBackplane : ISocketBackplane
    {
        public List<SocketBroadcast> Published { get; } = [];

        public void Publish(SocketBroadcast broadcast) => Published.Add(broadcast);
    }

    private sealed class Node
    {
        private int _next;

        public Node(ISocketBackplane? backplane = null, ILogger? logger = null)
        {
            Engine = new EngineIoServer(new EngineIoOptions(), logger ?? NullLogger.Instance);
            Server = new SocketIoServer(Engine);
            Router = new SocketRouter(Server, backplane);
            Hub = new DocSpaceHub(Router);
            Events = new DocSpaceEvents(Router);
        }

        public EngineIoServer Engine { get; }
        public SocketIoServer Server { get; }
        public SocketRouter Router { get; }
        public DocSpaceHub Hub { get; }
        public DocSpaceEvents Events { get; }

        public async Task<(EngineIoConnection Connection, SocketIoSocket Socket)> ConnectAsync(object user)
        {
            SocketIoSocket? connected = null;
            Hub.Connected = socket => connected = socket;
            var connection = new EngineIoConnection(Engine, $"sid-{++_next}")
            {
                State = user
            };
            Engine.OnConnection!(connection);
            await connection.HandlePacketAsync("40");
            await connection.PollAsync(TestContext.Current.CancellationToken);
            return (connection, connected!);
        }

        public bool Post(string method, string json)
        {
            using var body = JsonDocument.Parse(json);
            return Events.Handle(method, body.RootElement);
        }
    }

    private static ValueTask Emit(EngineIoConnection connection, string eventName, string argJson) =>
        connection.HandlePacketAsync($"42[\"{eventName}\",{argJson}]");

    // A long poll waits while nothing is queued; the marker queued last makes it return what came before.
    private const string EndMarker = "42[\"#end\"]";

    private static async Task<string> Poll(EngineIoConnection connection)
    {
        connection.SendMessage(EndMarker[1..]);
        var packets = (await connection.PollAsync(TestContext.Current.CancellationToken) ?? "").Split('\x1e').ToList();
        packets[^1].Should().Be(EndMarker);
        return string.Join('\x1e', packets[..^1]);
    }

    [Fact]
    public async Task A_user_is_put_into_the_private_room_and_no_client_can_join_or_leave_a_private_room()
    {
        var node = new Node();
        var (connection, socket) = await node.ConnectAsync(new SocketUser("u1", 1));

        socket.JoinedRooms.Should().Contain("1-private-u1");

        await Emit(connection, "subscribe", """{"roomParts":["private-u2","1-private-u2","DIR-1",5]}""");
        await Emit(connection, "subscribe", """{"roomParts":5}""");
        await Emit(connection, "subscribeInSpaces", """{"roomParts":["1-private-u2","2-private-u1"]}""");
        await Emit(connection, "unsubscribe", """{"roomParts":"private-u1"}""");
        await Emit(connection, "unsubscribeInSpaces", """{"roomParts":["1-private-u1"]}""");
        // With "individual" the hub adds the id of the user to the part.
        await Emit(connection, "unsubscribe", """{"roomParts":"private","individual":true}""");
        await Emit(connection, "unsubscribeInSpaces", """{"roomParts":["1-private"],"individual":true}""");

        // Of the parts, only the string that names no private room; the number is dropped, not made "1-5".
        socket.JoinedRooms.Should().BeEquivalentTo(["1-private-u1", "1-change-my-type", "1-change-my-type-u1", "1-DIR-1"]);
    }

    [Fact]
    public async Task A_share_link_visitor_gets_no_private_room_and_no_module_room()
    {
        var node = new Node();
        var (connection, socket) = await node.ConnectAsync(new SocketUser("lnk", 1, Anonymous: true));

        await Emit(connection, "subscribe", """{"roomParts":["plugin-mail-inbox","DIR-1"]}""");
        await Emit(connection, "subscribeInSpaces", """{"roomParts":"1-plugin-mail-inbox"}""");

        socket.JoinedRooms.Should().NotContain(room => room.Contains("private") || room.Contains("plugin"));
        socket.JoinedRooms.Should().Contain("1-DIR-1");
    }

    [Fact]
    public async Task An_application_token_joins_only_the_rooms_of_files_its_own_user_room_and_restore()
    {
        var node = new Node();
        var (connection, socket) = await node.ConnectAsync(new SocketUser("u1", 1, IsOwner: true, FilesOnly: true));

        await Emit(connection, "subscribe", """{"roomParts":["DIR-1","FILE-2","restore","u1","u2","users","guests","groups","quota","backup","telegram","plugin-mail-inbox","private-u1","xDIR-1"]}""");
        await Emit(connection, "subscribe", """{"roomParts":["DIR-3"],"individual":true}""");
        await Emit(connection, "subscribe", """{"roomParts":"users"}""");
        await Emit(connection, "subscribeInSpaces", """{"roomParts":["1-users","1-private-u1","1-backup","restore"]}""");

        socket.JoinedRooms.Should().BeEquivalentTo(
            ["1-private-application-u1", "1-DIR-1", "1-FILE-2", "1-restore", "1-u1", "1-DIR-3", "1-DIR-3-u1", "restore"]);
    }

    [Fact]
    public async Task A_changed_user_type_disconnects_an_application_without_sending_it_the_profile()
    {
        var node = new Node();
        var (application, _) = await node.ConnectAsync(new SocketUser("u1", 1, FilesOnly: true));
        var (session, _) = await node.ConnectAsync(new SocketUser("u1", 1));
        await Emit(application, "subscribe", """{"roomParts":["change-my-type","change-my-type-u1"]}""");

        node.Post("change-my-type", """{"tenantId":1,"user":{"id":"u1","email":"u1@example.com"},"admin":false}""").Should().BeTrue();

        (await Poll(application)).Should().Be("41");
        (await Poll(session)).Should().Contain("u1@example.com").And.EndWith("41");
        node.Server.SocketCount.Should().Be(0);
    }

    [Fact]
    public async Task An_application_token_relays_no_restore_or_encryption()
    {
        var node = new Node();
        var (other, _) = await node.ConnectAsync(new SocketUser("u2", 1));
        var (application, _) = await node.ConnectAsync(new SocketUser("u1", 1, FilesOnly: true));
        var (session, _) = await node.ConnectAsync(new SocketUser("u1", 1));
        await Emit(other, "subscribe", """{"roomParts":["restore","storage-encryption"]}""");
        await Poll(other);

        await Emit(application, "restore-backup", "{}");
        await Emit(application, "storage-encryption", "{}");
        (await Poll(other)).Should().BeEmpty();

        await Emit(session, "restore-backup", "{}");
        (await Poll(other)).Should().Contain("restore-backup");
    }

    [Fact]
    public async Task A_restore_and_an_encryption_are_relayed_to_the_other_clients_of_the_room()
    {
        var node = new Node();
        var (other, _) = await node.ConnectAsync(new SocketUser("u2", 1));
        var (sender, _) = await node.ConnectAsync(new SocketUser("u1", 1));
        await Emit(other, "subscribeInSpaces", """{"roomParts":["1-restore","storage-encryption"]}""");
        await Emit(sender, "subscribeInSpaces", """{"roomParts":["1-restore","storage-encryption"]}""");
        await Poll(other);
        await Poll(sender);

        await Emit(sender, "restore-backup", "{}");
        (await Poll(other)).Should().Be("42[\"restore-backup\"]");
        await Emit(sender, "storage-encryption", "{}");
        (await Poll(other)).Should().Be("42[\"storage-encryption\"]");

        // An installation restore goes to another room, which this client has not joined.
        await Emit(sender, "restore-backup", """{"dump":true}""");
        (await Poll(other)).Should().BeEmpty();
        (await Poll(sender)).Should().BeEmpty("the sender knows");
    }

    [Fact]
    public async Task A_client_leaves_the_rooms_it_names()
    {
        var node = new Node();
        var (connection, socket) = await node.ConnectAsync(new SocketUser("u1", 1));
        var own = socket.JoinedRooms.ToList();
        await Emit(connection, "subscribe", """{"roomParts":["DIR-1","DIR-2"],"individual":true}""");
        await Emit(connection, "subscribeInSpaces", """{"roomParts":["1-backup-x","1-restore"]}""");
        socket.JoinedRooms.Should().BeEquivalentTo([.. own, "1-DIR-1", "1-DIR-1-u1", "1-DIR-2", "1-DIR-2-u1", "1-backup-x", "1-restore"]);

        await Emit(connection, "unsubscribe", """{"roomParts":"DIR-1","individual":true}""");
        await Emit(connection, "unsubscribeInSpaces", """{"roomParts":["1-restore"]}""");

        socket.JoinedRooms.Should().BeEquivalentTo([.. own, "1-DIR-2", "1-DIR-2-u1", "1-backup-x"]);
    }

    [Fact]
    public async Task A_backend_client_gets_the_time_for_its_ping_and_joins_no_room()
    {
        var node = new Node();
        var (connection, socket) = await node.ConnectAsync(SystemSocketUser.Instance);

        await Emit(connection, "ping", "{}");
        await Emit(connection, "subscribe", """{"roomParts":"DIR-1"}""");

        (await Poll(connection)).Should().MatchRegex("^42\\[\"pong\",\"\\d{4}-\\d{2}-\\d{2}T\\d{2}:\\d{2}:\\d{2}\\.\\d{3}Z\"\\]$");
        socket.JoinedRooms.Should().BeEmpty();
    }

    [Fact]
    public async Task A_member_may_join_a_module_room_and_only_an_admin_the_members_plugins_room()
    {
        var node = new Node();
        var (memberConnection, member) = await node.ConnectAsync(new SocketUser("u1", 1));
        var (adminConnection, admin) = await node.ConnectAsync(new SocketUser("a1", 1, IsAdmin: true));

        foreach (var connection in new[] { memberConnection, adminConnection })
        {
            await Emit(connection, "subscribe", """{"roomParts":["plugin-mail-inbox","members-webplugins"]}""");
        }

        member.JoinedRooms.Should().Contain("1-plugin-mail-inbox").And.NotContain("1-members-webplugins");
        admin.JoinedRooms.Should().Contain(["1-plugin-mail-inbox", "1-members-webplugins"]);
    }

    [Theory]
    [InlineData("1-DIR-5", 1, false, true)]
    [InlineData("1-backup", 1, false, false)]
    [InlineData("1-backup", 1, true, true)]
    [InlineData("backup", 1, true, true)]
    [InlineData("01-backup", 1, true, true)]
    [InlineData("2-backup", 1, true, false)]
    [InlineData("1-members-webplugins", 1, true, false)]
    [InlineData("members-webplugins", 1, true, false)]
    [InlineData("1-backup\n", 1, false, true)]
    public void A_room_joined_in_spaces_is_checked_as_roomNames_js_checks_it(string room, int tenantId, bool isAdmin, bool expected)
    {
        DocSpaceHub.MayJoinInSpaces(room, tenantId, isAdmin).Should().Be(expected);
    }

    [Fact]
    public async Task Disconnecting_a_room_sends_the_queued_event_first_and_the_other_sockets_stay()
    {
        var backplane = new RecordingBackplane();
        var node = new Node(backplane);
        var (connection, socket) = await node.ConnectAsync(new SocketUser("u1", 1));
        var (otherConnection, other) = await node.ConnectAsync(new SocketUser("u2", 1));

        node.Post("change-my-type", """{"tenantId":1,"user":{"id":"u1"},"admin":false}""").Should().BeTrue();

        var packets = (await Poll(connection)).Split('\x1e');
        packets.Should().HaveCount(2);
        packets[0].Should().StartWith("42[\"s:change-my-type\"");
        packets[1].Should().Be("41");
        connection.IsClosed.Should().BeFalse();
        node.Server.SocketCount.Should().Be(1);
        socket.JoinedRooms.Should().BeEmpty();
        other.JoinedRooms.Should().Contain("1-private-u2");
        otherConnection.IsClosed.Should().BeFalse();

        // Every node gets the event itself and disconnects its own sockets.
        backplane.Published.Should().NotContain(b => b.EventArray.Length == 0);
    }

    [Fact]
    public async Task A_user_who_left_every_room_they_can_leave_is_still_disconnected()
    {
        foreach (var (method, body) in new[]
        {
            ("change-my-type", """{"tenantId":1,"user":{"id":"u1"},"admin":false}"""),
            ("logout-session", """{"room":"1-u1","redirectUrl":"/"}""")
        })
        {
            var node = new Node();
            var (session, _) = await node.ConnectAsync(new SocketUser("u1", 1, IsAdmin: true));
            var (application, _) = await node.ConnectAsync(new SocketUser("u1", 1, FilesOnly: true));
            await node.ConnectAsync(new SocketUser("u2", 1));
            await node.ConnectAsync(new SocketUser("u1", 2));
            foreach (var connection in new[] { session, application })
            {
                await Emit(connection, "unsubscribe", """{"roomParts":["change-my-type","u1","private","private-application"],"individual":true}""");
                await Emit(connection, "unsubscribeInSpaces", """{"roomParts":["1-change-my-type-u1","1-u1","1-private","1-private-application"],"individual":true}""");
            }

            node.Post(method, body).Should().BeTrue();

            (await Poll(session)).Should().EndWith("41", method);
            (await Poll(application)).Should().EndWith("41", method);
            node.Server.SocketCount.Should().Be(2, "the other user and the user of the other portal stay");
        }
    }

    [Theory]
    [InlineData("7", "7")]
    [InlineData("7.000", "7")]
    [InlineData("\"onedrive-1\"", "\"onedrive-1\"")]
    [InlineData("{\"toFolderId\":7}", null)]
    [InlineData("null", null)]
    [InlineData("1e999", null)]
    public async Task A_refreshed_folder_is_relayed_as_an_id_and_nothing_else_is(string argument, string? relayed)
    {
        var logger = new RecordingLogger();
        var node = new Node(logger: logger);
        var (listener, _) = await node.ConnectAsync(new SocketUser("u2", 1));
        var (sender, _) = await node.ConnectAsync(new SocketUser("u1", 1));
        await Emit(listener, "subscribe", """{"roomParts":["DIR-7","DIR-onedrive-1","DIR-null","DIR-Infinity","DIR-[object Object]"]}""");

        await Emit(sender, "refresh-folder", argument);

        (await Poll(listener)).Should().Be(relayed is null ? "" : $"42[\"refresh-folder\",{relayed}]");
        logger.Warnings.Should().BeEmpty("what is not an id is ignored, not a failure of the handler");
    }

    [Fact]
    public async Task A_folder_id_as_long_as_a_room_name_may_be_is_relayed_and_a_longer_one_is_not()
    {
        var backplane = new RecordingBackplane();
        var node = new Node(backplane);
        var (sender, _) = await node.ConnectAsync(new SocketUser("u1", 1));

        await Emit(sender, "refresh-folder", $"\"{new string('a', 2_048)}\"");
        await Emit(sender, "refresh-folder", $"\"{new string('a', 2_049)}\"");
        // A number is as long as its sender likes: what is relayed is its value.
        await Emit(sender, "refresh-folder", "5." + new string('0', 100_000));

        backplane.Published.Should().HaveCount(2);
        backplane.Published[1].EventArray.Should().Be("[\"refresh-folder\",5]");
    }

    [Fact]
    public async Task A_restore_without_an_argument_is_not_relayed()
    {
        var node = new Node();
        var (listener, _) = await node.ConnectAsync(new SocketUser("u2", 1));
        var (sender, _) = await node.ConnectAsync(new SocketUser("u1", 1));
        await Emit(listener, "subscribe", """{"roomParts":"restore"}""");

        await sender.HandlePacketAsync("42[\"restore-backup\"]");
        await Emit(sender, "restore-backup", "null");

        (await Poll(listener)).Should().BeEmpty();
    }

    [Theory]
    [InlineData("""{"room":"1-SESS","redirectUrl":"/"}""", true)]
    [InlineData("""{"room":"1-SESS","loginEventId":0}""", true)]
    [InlineData("""{"room":"1-SESS","loginEventId":42}""", false)]
    public async Task A_logout_without_a_login_event_disconnects_the_sessions_of_the_room(string body, bool disconnects)
    {
        var node = new Node();
        var (connection, socket) = await node.ConnectAsync(new SocketUser("u1", 1));
        await Emit(connection, "subscribe", """{"roomParts":"SESS"}""");

        node.Post("logout-session", body).Should().BeTrue();

        var packets = (await Poll(connection)).Split('\x1e');
        packets[0].Should().StartWith("42[\"s:logout-session\"");
        packets.Contains("41").Should().Be(disconnects);
        socket.JoinedRooms.Contains("1-SESS").Should().Be(!disconnects);
    }

    [Theory]
    [InlineData($$"""{"tenantId":1,"module":"mail","room":"inbox","event":"new","message":1}""", "1-plugin-mail-inbox", "plugin:mail:new")]
    [InlineData($$"""{"tenantId":1,"module":"mail","userId":"{{Guid1}}","event":"direct"}""", $"1-private-{Guid1}", "plugin:mail:direct")]
    [InlineData($$"""{"tenantId":1,"module":"mail","userId":"{{Guid1}}","room":"inbox","event":"x"}""", null, null)]
    [InlineData("""{"tenantId":"1","module":"mail","room":"inbox","event":"x"}""", null, null)]
    [InlineData("""{"tenantId":1.5,"module":"mail","room":"inbox","event":"x"}""", null, null)]
    [InlineData("""{"tenantId":1,"module":"bad module","room":"inbox","event":"x"}""", null, null)]
    [InlineData("""{"tenantId":1,"module":"mail","room":"inbox","event":"x\n"}""", null, null)]
    [InlineData("""{"tenantId":1,"module":"mail","event":"noroom"}""", null, null)]
    public async Task A_plugin_event_goes_to_its_module_room_or_the_private_room_and_nowhere_when_a_name_does_not_fit(
        string body, string? room, string? eventName)
    {
        var node = new Node();
        var (connection, socket) = await node.ConnectAsync(new SocketUser(Guid1, 1));
        // The event must come through its own room: the other of the two is left.
        socket.Leave(room == "1-plugin-mail-inbox" ? $"1-private-{Guid1}" : "1-plugin-mail-inbox");
        if (room is null or "1-plugin-mail-inbox")
        {
            socket.Join("1-plugin-mail-inbox");
        }

        node.Post("plugin-event", body).Should().BeTrue();

        var packets = await Poll(connection);
        if (eventName is null)
        {
            packets.Should().NotContain("plugin:");
        }
        else
        {
            packets.Should().StartWith($"42[\"{eventName}\"");
            socket.JoinedRooms.Should().Contain(room!);
        }
    }

    [Theory]
    [InlineData($$$"""{"tenantId":1,"userIds":["{{{Guid1}}}","u1",5],"data":{"id":9}}""", 1)]
    [InlineData($$$"""{"tenantId":0,"userIds":["{{{Guid1}}}"],"data":{"id":9}}""", 0)]
    [InlineData($$$"""{"tenantId":1,"userIds":"{{{Guid1}}}","data":{"id":9}}""", 0)]
    public async Task A_webhook_event_goes_to_the_private_room_of_each_user_whose_id_is_a_guid(string body, int expected)
    {
        var node = new Node();
        var (connection, _) = await node.ConnectAsync(new SocketUser(Guid1, 1));

        node.Post("add-webhook", body).Should().BeTrue();

        var packets = await Poll(connection);
        (packets.Length == 0 ? 0 : packets.Split('\x1e').Count(p => p == """42["s:add-webhook",{"id":9}]""")).Should().Be(expected);
    }
}
