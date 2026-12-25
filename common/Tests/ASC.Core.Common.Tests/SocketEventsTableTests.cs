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
/// Every server event of the hub, as app/hubs/files.js of the Node service emitted it: the rooms it goes to and the
/// exact event array. The expected values were written from that source, not from <see cref="DocSpaceEvents"/>; a new
/// method of the hub needs a row here.
/// </summary>
[Trait("Category", "Socket")]
public class SocketEventsTableTests
{
    private sealed class RecordingBackplane : ISocketBackplane
    {
        public List<SocketBroadcast> Published { get; } = [];

        public void Publish(SocketBroadcast broadcast) => Published.Add(broadcast);
    }

    /// <summary>The method, its body, the rooms the event goes to (separated by a space), the event.</summary>
    public static TheoryData<string, string, string, string?> Events { get; } = new()
    {
        { "start-edit", """{"room":"1-FILE-5","fileId":5,"editingBy":"u1"}""", "1-FILE-5", """["s:start-edit-file",{"fileId":5,"editingBy":"u1"}]""" },
        { "stop-edit", """{"room":"1-FILE-5","fileId":5}""", "1-FILE-5", """["s:stop-edit-file",5]""" },
        { "create-file", """{"room":"1-DIR-7","id":11,"data":"d"}""", "1-DIR-7", """["s:modify-folder",{"cmd":"create","id":11,"type":"file","data":"d"}]""" },
        { "create-file", """{"room":"1-DIR-7","id":11,"userIds":["u1","u2"]}""", "1-DIR-7-u1 1-DIR-7-u2", """["s:modify-folder",{"cmd":"create","id":11,"type":"file"}]""" },
        { "create-folder", """{"room":"1-DIR-7","id":11,"data":"d"}""", "1-DIR-7", """["s:modify-folder",{"cmd":"create","id":11,"type":"folder","data":"d"}]""" },
        { "create-folder", """{"room":"1-DIR-7","id":11,"userIds":["u1","u2"]}""", "1-DIR-7-u1 1-DIR-7-u2", """["s:modify-folder",{"cmd":"create","id":11,"type":"folder"}]""" },
        { "update-file", """{"room":"1-DIR-7","id":11,"data":"d"}""", "1-DIR-7", """["s:modify-folder",{"cmd":"update","id":11,"type":"file","data":"d"}]""" },
        { "update-file", """{"room":"1-DIR-7","id":11,"userIds":["u1","u2"]}""", "1-DIR-7-u1 1-DIR-7-u2", """["s:modify-folder",{"cmd":"update","id":11,"type":"file"}]""" },
        { "update-folder", """{"room":"1-DIR-7","id":11,"data":"d"}""", "1-DIR-7", """["s:modify-folder",{"cmd":"update","id":11,"type":"folder","data":"d"}]""" },
        { "update-folder", """{"room":"1-DIR-7","id":11,"userIds":["u1","u2"]}""", "1-DIR-7-u1 1-DIR-7-u2", """["s:modify-folder",{"cmd":"update","id":11,"type":"folder"}]""" },
        { "delete-file", """{"room":"1-DIR-7","id":11,"data":"d"}""", "1-DIR-7", """["s:modify-folder",{"cmd":"delete","id":11,"type":"file","data":"d"}]""" },
        { "delete-file", """{"room":"1-DIR-7","id":11,"userIds":["u1","u2"]}""", "1-DIR-7-u1 1-DIR-7-u2", """["s:modify-folder",{"cmd":"delete","id":11,"type":"file"}]""" },
        { "delete-folder", """{"room":"1-DIR-7","id":11,"data":"d"}""", "1-DIR-7", """["s:modify-folder",{"cmd":"delete","id":11,"type":"folder","data":"d"}]""" },
        { "delete-folder", """{"room":"1-DIR-7","id":11,"userIds":["u1","u2"]}""", "1-DIR-7-u1 1-DIR-7-u2", """["s:modify-folder",{"cmd":"delete","id":11,"type":"folder"}]""" },
        { "create-thread-file", """{"room":"1-T","id":11,"threadId":"t","kind":"form","userIds":["u1","u2"]}""", "1-T-u1 1-T-u2", """["s:modify-thread-files",{"cmd":"create","id":11,"threadId":"t","kind":"form"}]""" },
        { "create-thread-file", """{"room":"1-T","id":11}""", "", null },
        { "create-form", """{"room":"1-DIR-7","id":11,"data":"d","isOneMember":true}""", "1-DIR-7", """["s:modify-room",{"cmd":"create-form","id":11,"type":"file","data":"d","isOneMember":true}]""" },
        { "create-form", """{"room":"1-DIR-7","id":11,"data":"d","isOneMember":false,"userIds":["u1"]}""", "1-DIR-7-u1", """["s:modify-room",{"cmd":"create-form","id":11,"type":"file","data":"d","isOneMember":false}]""" },
        { "mark-as-new-file", """[{"room":"1-FILE-5-u1","fileId":5,"count":2}]""", "1-FILE-5-u1", """["s:markasnew-file",{"fileId":5,"count":2}]""" },
        { "mark-as-new-folder", """[{"room":"1-DIR-7","folderId":7,"userIds":[{"owner":"u1","count":3}]}]""", "1-DIR-7-u1", """["s:markasnew-folder",{"folderId":7,"count":3}]""" },
        { "change-quota-used-value", """{"room":"1-quota","featureId":"total_size","value":9}""", "1-quota", """["s:change-quota-used-value",{"featureId":"total_size","value":9}]""" },
        { "change-quota-feature-value", """{"room":"1-quota","featureId":"total_size","value":9}""", "1-quota", """["s:change-quota-feature-value",{"featureId":"total_size","value":9}]""" },
        { "change-user-quota-used-value", """{"room":"1-quota","customQuotaFeature":"tenant_custom_quota","enableQuota":true,"usedSpace":1,"quotaLimit":9}""", "1-quota", """["s:change-user-quota-used-value",{"customQuotaFeature":"tenant_custom_quota","enableQuota":true,"quota":9}]""" },
        { "change-user-quota-used-value", """{"room":"1-quota","customQuotaFeature":"user_custom_quota","enableQuota":true,"usedSpace":1,"quotaLimit":9,"userIds":["u1","u2"]}""", "1-quota-u1 1-quota-u2", """["s:change-user-quota-used-value",{"customQuotaFeature":"user_custom_quota","usedSpace":1,"quotaLimit":9}]""" },
        { "change-invitation-limit-value", """{"room":"1-quota","value":4}""", "1-quota", """["s:change-invitation-limit-value",4]""" },
        { "change-web-plugin", """{"room":"1-quota","webPluginName":"p","enabled":true}""", "1-quota", """["s:change-web-plugin",{"webPluginName":"p","enabled":true}]""" },
        { "change-personal-web-plugin", """{"room":"1-quota","webPluginName":"p","enabled":true}""", "1-quota", """["s:change-personal-web-plugin",{"webPluginName":"p","enabled":true}]""" },
        { "change-members-web-plugin", """{"room":"1-members-webplugins","userId":"u1","webPluginName":"p","enabled":false}""", "1-members-webplugins", """["s:change-members-web-plugin",{"userId":"u1","webPluginName":"p","enabled":false}]""" },
        { "change-app-enabled", """{"room":"1-apps","id":"a","enabled":true}""", "1-apps", """["s:change-app-enabled",{"id":"a","enabled":true}]""" },
        { "top-up-wallet", """{"room":"1-quota","auto":true}""", "1-quota", """["s:top-up-wallet",{"auto":true}]""" },
        { "wallet-low-balance", """{"room":"1-quota","x":1}""", "1-quota", """["s:wallet-low-balance",{}]""" },
        { "change-tariff", """{"room":"1-quota","x":1}""", "1-quota", """["s:change-tariff",{}]""" },
        { "change-service-limits", """{"room":"1","serviceName":"s","id":3,"userIds":["u1","u2"]}""", "1-u1 1-u2", """["s:change-service-limits",{"serviceName":"s","id":3}]""" },
        { "change-service-limits", """{"room":"1-quota","serviceName":"s","id":3}""", "1-quota", """["s:change-service-limits",{"serviceName":"s","id":3}]""" },
        { "update-history", """{"room":"1-DIR-7","id":7,"type":"folder"}""", "1-DIR-7", """["s:update-history",{"id":7,"type":"folder"}]""" },
        { "logout-session", """{"room":"1-u1","loginEventId":42,"redirectUrl":"/"}""", "1-u1", """["s:logout-session",{"loginEventId":42,"redirectUrl":"/"}]""" },
        { "change-deep-link-handling-mode", """{"tenantId":1,"userId":"0f8fad5b-d9cb-469f-a165-70867728950e"}""", "1-private-0f8fad5b-d9cb-469f-a165-70867728950e", """["s:change-deep-link-handling-mode"]""" },
        { "change-deep-link-handling-mode", """{"tenantId":1,"userId":"u1"}""", "", null },
        { "change-my-type", """{"tenantId":1,"user":{"id":"u1"},"admin":true,"hasPersonalFolder":false}""", "1-change-my-type-u1", """["s:change-my-type",{"id":"u1","data":{"id":"u1"},"admin":true,"hasPersonalFolder":false}]""" },
        { "add-user", """{"tenantId":1,"user":{"id":"u1","n":2}}""", "1-users", """["s:add-user",{"id":"u1","data":{"id":"u1","n":2}}]""" },
        { "add-group", """{"tenantId":1,"group":{"id":"g1","n":2}}""", "1-groups", """["s:add-group",{"id":"g1","data":{"id":"g1","n":2}}]""" },
        { "add-guest", """{"tenantId":1,"room":"u9","guest":{"id":"g1","n":2}}""", "1-guests-u9", """["s:add-guest",{"id":"g1","data":{"id":"g1","n":2}}]""" },
        { "update-user", """{"tenantId":1,"user":{"id":"u1","n":2}}""", "1-users", """["s:update-user",{"id":"u1","data":{"id":"u1","n":2}}]""" },
        { "update-group", """{"tenantId":1,"group":{"id":"g1","n":2}}""", "1-groups", """["s:update-group",{"id":"g1","data":{"id":"g1","n":2}}]""" },
        { "update-guest", """{"tenantId":1,"room":"u9","guest":{"id":"g1","n":2}}""", "1-guests-u9", """["s:update-guest",{"id":"g1","data":{"id":"g1","n":2}}]""" },
        { "delete-user", """{"tenantId":1,"userId":"u1"}""", "1-users", """["s:delete-user","u1"]""" },
        { "delete-group", """{"tenantId":1,"groupId":"g1"}""", "1-groups", """["s:delete-group","g1"]""" },
        { "delete-guest", """{"tenantId":1,"room":"u9","guestId":"g1"}""", "1-guests-u9", """["s:delete-guest","g1"]""" },
        { "telegram", """{"tenantId":1,"userId":"u1"}""", "1-telegram", """["s:telegram","u1"]""" },
        { "update-telegram", """{"tenantId":1,"userId":"u1","username":"n"}""", "1-telegram-u1", """["s:update-telegram","n"]""" },
        { "backup-progress", """{"tenantId":1,"dump":false,"percentage":30}""", "1-backup", """["s:backup-progress",{"progress":30}]""" },
        { "backup-progress", """{"tenantId":1,"dump":true,"percentage":30}""", "backup", """["s:backup-progress",{"progress":30}]""" },
        { "end-backup", """{"tenantId":1,"dump":false,"result":{"progress":100}}""", "1-backup", """["s:backup-progress",{"progress":100}]""" },
        { "end-backup", """{"tenantId":1,"dump":true,"result":{"progress":100}}""", "backup", """["s:backup-progress",{"progress":100}]""" },
        { "restore-progress", """{"tenantId":1,"dump":false,"percentage":30}""", "1-restore", """["s:restore-progress",{"progress":30}]""" },
        { "restore-progress", """{"tenantId":1,"dump":true,"percentage":30}""", "restore", """["s:restore-progress",{"progress":30}]""" },
        { "end-restore", """{"tenantId":1,"dump":false,"result":{"progress":100}}""", "1-restore", """["s:restore-progress",{"progress":100}]""" },
        { "end-restore", """{"tenantId":1,"dump":true,"result":{"progress":100}}""", "restore", """["s:restore-progress",{"progress":100}]""" },
        { "encryption-progress", """{"room":"storage-encryption","percentage":5,"error":"e"}""", "storage-encryption", """["s:encryption-progress",{"percentage":5,"error":"e"}]""" },
        { "self-restriction-file", """{"room":"1-FILE-5-u1","id":5,"data":"d"}""", "1-FILE-5-u1", """["s:self-restriction-file",{"id":5,"data":"d"}]""" },
        { "change-access-rights-file", """{"room":"1-FILE-5","userId":"u1","id":5,"data":"d"}""", "1-FILE-5-u1", """["s:change-access-rights-file",{"id":5,"data":"d"}]""" },
        { "self-restriction-folder", """{"room":"1-DIR-7-u1","id":5,"data":"d"}""", "1-DIR-7-u1", """["s:self-restriction-folder",{"id":5,"data":"d"}]""" },
        { "change-access-rights-folder", """{"room":"1-DIR-7","userId":"u1","id":5,"data":"d"}""", "1-DIR-7-u1", """["s:change-access-rights-folder",{"id":5,"data":"d"}]""" },
        { "commit-chat-message", """{"room":"1-chat","messageId":8}""", "1-chat", """["s:commit-chat-message",{"messageId":8}]""" },
        { "update-chat", """{"room":"1-chat","userId":"u1","chatId":"c","chatTitle":"t"}""", "1-chat-u1", """["s:update-chat",{"chatId":"c","chatTitle":"t"}]""" },
        { "chat-export", """{"room":"1-chat","resultFile":{"id":1},"error":null}""", "1-chat", """["s:export-chat",{"resultFile":{"id":1},"error":null}]""" },
        { "quota_exceeded", """{"room":"1-quota","scope":"user","id":"u1"}""", "1-quota", """["s:quota_exceeded",{"data":{"room":"1-quota","scope":"user","id":"u1"}}]""" },
        { "change-ai-config", """{"room":"1-quota"}""", "1-quota", """["s:change-ai-config"]""" },
        { "change-ai-access-settings", """{"room":"1-quota","enabled":true}""", "1-quota", """["s:change-ai-access-settings",{"enabled":true}]""" },
        { "change-private-room-links-settings", """{"room":"1-quota","enabled":true}""", "1-quota", """["s:change-private-room-links-settings",{"enabled":true}]""" },
        { "change-recovery-key", """{"room":"1-quota","id":"0f8fad5b-d9cb-469f-a165-70867728950e","state":"active"}""", "1-quota", """["s:change-recovery-key",{"id":"0f8fad5b-d9cb-469f-a165-70867728950e","state":"active"}]""" },
        { "change-recovery-key-pin", """{"tenantId":1,"userId":"0f8fad5b-d9cb-469f-a165-70867728950e"}""", "1-private-0f8fad5b-d9cb-469f-a165-70867728950e", """["s:change-recovery-key-pin"]""" },
        { "change-recovery-key-pin", """{"tenantId":1,"userId":"u1"}""", "", null },
        { "change-recovery-key-pin", """{"tenantId":0,"userId":"0f8fad5b-d9cb-469f-a165-70867728950e"}""", "", null },
        { "change-recovery-key-admins", """{"tenantId":1,"userIds":["0f8fad5b-d9cb-469f-a165-70867728950e","7c9e6679-7425-40de-944b-e07fc1f90ae7"]}""", "1-private-0f8fad5b-d9cb-469f-a165-70867728950e 1-private-7c9e6679-7425-40de-944b-e07fc1f90ae7", """["s:change-recovery-key-admins"]""" },
        { "change-recovery-key-admins", """{"tenantId":1,"userIds":["0f8fad5b-d9cb-469f-a165-70867728950e","u1"]}""", "", null },
        { "change-recovery-key-coverage", """{"tenantId":1,"userIds":["0f8fad5b-d9cb-469f-a165-70867728950e","7c9e6679-7425-40de-944b-e07fc1f90ae7"]}""", "1-private-0f8fad5b-d9cb-469f-a165-70867728950e 1-private-7c9e6679-7425-40de-944b-e07fc1f90ae7", """["s:change-recovery-key-coverage"]""" },
        { "change-recovery-key-coverage", """{"tenantId":1,"userIds":["u1"]}""", "", null },
        { "change-recovery-key-coverage", """{"tenantId":0,"userIds":["0f8fad5b-d9cb-469f-a165-70867728950e"]}""", "", null },
        { "change-room-file-keys", """{"room":"1-DIR-7","id":7}""", "1-DIR-7", """["s:change-room-file-keys",{"id":7}]""" },
        { "change-external-sharing-settings", """{"room":"1-quota","externalShare":true,"defaultShareLinkInternal":false,"externalShareApplyToDocuments":true,"externalShareApplyToRooms":false,"blockExistingLinksOnRestrict":true}""", "1-quota", """["s:change-external-sharing-settings",{"externalShare":true,"defaultShareLinkInternal":false,"externalShareApplyToDocuments":true,"externalShareApplyToRooms":false,"blockExistingLinksOnRestrict":true}]""" },
        { "external-db-settings", """{"tenantId":1,"externalDbEnabled":true}""", "1-external-db-settings", """["s:external-db-settings",{"externalDbEnabled":true}]""" },
        { "form-suggested-questions", """{"room":"1-FILE-5","attachmentId":5,"questions":["q"]}""", "1-FILE-5", """["s:form-suggested-questions",{"attachmentId":5,"questions":["q"]}]""" },
        { "plugin-event", """{"tenantId":1,"module":"mail","room":"inbox","event":"new","message":{"a":1}}""", "1-plugin-mail-inbox", """["plugin:mail:new",{"message":{"a":1}}]""" },
        { "plugin-event", """{"tenantId":1,"module":"mail","userId":"0f8fad5b-d9cb-469f-a165-70867728950e","event":"new"}""", "1-private-0f8fad5b-d9cb-469f-a165-70867728950e", """["plugin:mail:new",{}]""" },
        { "add-webhook", """{"tenantId":1,"userIds":["0f8fad5b-d9cb-469f-a165-70867728950e"],"data":{"id":9}}""", "1-private-0f8fad5b-d9cb-469f-a165-70867728950e", """["s:add-webhook",{"id":9}]""" },
        { "update-webhook", """{"tenantId":1,"userIds":["0f8fad5b-d9cb-469f-a165-70867728950e"],"data":{"id":9}}""", "1-private-0f8fad5b-d9cb-469f-a165-70867728950e", """["s:update-webhook",{"id":9}]""" },
        { "delete-webhook", """{"tenantId":1,"userIds":["0f8fad5b-d9cb-469f-a165-70867728950e"],"data":{"id":9}}""", "1-private-0f8fad5b-d9cb-469f-a165-70867728950e", """["s:delete-webhook",{"id":9}]""" },
        { "add-webhook-log", """{"tenantId":1,"userIds":["0f8fad5b-d9cb-469f-a165-70867728950e"],"data":{"id":9}}""", "1-private-0f8fad5b-d9cb-469f-a165-70867728950e", """["s:add-webhook-log",{"id":9}]""" },
        { "update-webhook-log", """{"tenantId":1,"userIds":["0f8fad5b-d9cb-469f-a165-70867728950e"],"data":{"id":9}}""", "1-private-0f8fad5b-d9cb-469f-a165-70867728950e", """["s:update-webhook-log",{"id":9}]""" },
    };

    [Theory]
    [MemberData(nameof(Events))]
    public void Handle_EachServerMethod_SendsItsPayloadToItsRooms(string method, string json, string rooms, string? eventArray)
    {
        var (events, published) = Create();
        using var body = JsonDocument.Parse(json);

        events.Handle(method, body.RootElement).Should().BeTrue();

        published.Select(broadcast => broadcast.Room).Should().Equal(rooms.Split(' ', StringSplitOptions.RemoveEmptyEntries));
        published.Select(broadcast => broadcast.EventArray).Should().AllBe(eventArray!);
    }

    [Fact]
    public void EventsTable_EveryHubMethod_HasARow()
    {
        var (events, _) = Create();

        Events.Select(row => row.Data.Item1).Distinct().Should().BeEquivalentTo(events.Methods);
    }

    private static (DocSpaceEvents Events, List<SocketBroadcast> Published) Create()
    {
        var backplane = new RecordingBackplane();
        var server = new SocketIoServer(new EngineIoServer(new EngineIoOptions(), NullLogger.Instance));
        return (new DocSpaceEvents(new SocketRouter(server, backplane)), backplane.Published);
    }
}
