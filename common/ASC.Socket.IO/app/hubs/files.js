// Copyright (C) Ascensio System SIA, 2009-2026
//
// This program is a free software product. You can redistribute it and/or
// modify it under the terms of the GNU Affero General Public License (AGPL)
// version 3 as published by the Free Software Foundation, together with the
// additional terms provided in the LICENSE file.
//
// This program is distributed WITHOUT ANY WARRANTY; without even the implied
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

module.exports = (io) => {
  const logger = require("../log.js");
  const { mayJoinInSpaces } = require("./roomNames.js");
  const moment = require("moment");
  const filesIO = io; //TODO: Restore .of("/files");

  const commonRooms = ["storage-encryption"];
  const adminRoomParts = ["backup", "members-webplugins"];

  filesIO.on("connection", (socket) => {
    const session = socket.handshake.session;

    if (!session) {
      logger.error("empty session");
      return;
    }

    if (session.system) {
      logger.info(`connect system as socketId='${socket.id}'`);

      socket.on("ping", (date) => {
        logger.info(`ping (client ${socket.id}) at ${date}`);
        filesIO.to(socket.id).emit("pong", moment.utc());
      });

      socket.on("disconnect", (reason) => {
        logger.info(
          `disconnect system as socketId='${socket.id}' due to ${reason}`
        );
      });

      return;
    }

    if (!session.user && !session.anonymous) {
      logger.error("invalid session: unknown user");
      return;
    }

    if (!session.portal) {
      logger.error("invalid session: unknown portal");
      return;
    }

    const isAdmin = () => {
      return socket.handshake.session?.user?.isAdmin;
    }

    const isOwner = () => {
      return socket.handshake.session?.user?.isOwner;
    }

    const userId = () => {
      return socket.handshake.session?.user?.id;
    }
    const tenantId = () => {
      return socket.handshake.session?.portal?.tenantId;
    }
    
    const linkId = () => {
      return socket.handshake.session?.linkId;
    }

    const getRoom = (roomPart) => {
      return commonRooms.includes(roomPart) ? roomPart : `${tenantId()}-${roomPart}`;
    };

    const connectMessage = !session.anonymous ? 
      `connect user='${userId()}' on tenant='${tenantId()}' socketId='${socket.id}'` : 
      `connect anonymous user by share key on tenant='${tenantId()}' socketId='${socket.id}'`;

    logger.info(connectMessage);

    // A room only the server puts a connection into: events addressed to one user (plugin modules today)
    // go here. Clients cannot join it themselves - every subscribe path drops "private-" parts below.
    if (session.user && !session.anonymous) {
      const privateRoom = `${tenantId()}-private-${userId()}`;
      logger.info(`client ${socket.id} join private room ${privateRoom}`);
      socket.join(privateRoom);
    }

    socket.on("disconnect", (reason) => {
      const disconnectMessage = !session.anonymous ? 
        `disconnect user='${userId()}' on tenant='${tenantId()}' socketId='${socket.id}' due to ${reason}` :
        `disconnect anonymous user by share key on tenant='${tenantId()}' socketId='${socket.id}' due to ${reason}`;

      logger.info(disconnectMessage)
    });

    socket.on("subscribe", ({ roomParts, individual }) => {
      changeSubscription(roomParts, individual, subscribe);
    });

    socket.on("unsubscribe", ({ roomParts, individual }) => {
      changeSubscription(roomParts, individual, unsubscribe);
    });

    socket.on("subscribeInSpaces", ({ roomParts, individual }) => {
      changeSubscription(roomParts, individual, subscribeInSpaces);
    });

    socket.on("unsubscribeInSpaces", ({ roomParts, individual }) => {
      changeSubscription(roomParts, individual, unsubscribeInSpaces);
    });

    socket.on("refresh-folder", (folderId) => {
      const room = getRoom(`DIR-${folderId}`);
      logger.info(`refresh folder ${folderId} in room ${room}`);
      socket.to(room).emit("refresh-folder", folderId);
    });

    socket.on("restore-backup", (data) => {
      const sess = socket.handshake.session;
      const tenant = sess?.portal?.tenantId || "unknown";
      const user = sess?.user?.id || "unknown";
      const sessId = sess?.id;
      const room = data.dump ? `restore` : getRoom("restore");

      logger.info(`WS: restore backup in room ${room} session=[sessionId='sess:${sessId}' tenantId=${tenant}|${tenantId()} userId='${user}'|'${userId()}']`);

      socket.to(room).emit("restore-backup");
    });

    socket.on("storage-encryption", (data) => {
      const sess = socket.handshake.session;
      const tenant = sess?.portal?.tenantId || "unknown";
      const user = sess?.user?.id || "unknown";
      const sessId = sess?.id;
      const room = `storage-encryption`;

      logger.info(`WS: storage encryption in room ${room} session=[sessionId='sess:${sessId}' tenantId=${tenant}|${tenantId()} userId='${user}'|'${userId()}']`);

      socket.to(room).emit("storage-encryption");
    });

    // subscribe takes a part ("private-x"), subscribeInSpaces a full name ("1-private-x"): anchor on both, so a
    // module room such as "plugin-mail-inbox-private-x" stays allowed
    const isPrivateRoomPart = (part) => typeof part === "string" && /^(\d+-)?private-/.test(part);
    // module rooms carry what a module chose to show the portal's users; a share-link visitor is not one of them
    const isModuleRoomPart = (part) => typeof part === "string" && /^(\d+-)?plugin-/.test(part);
    const isRefusedRoomPart = (part) => isPrivateRoomPart(part) || (session.anonymous && isModuleRoomPart(part));

    function changeSubscription(roomParts, individual, changeFunc) {
      if (!roomParts) return;

      if (Array.isArray(roomParts)) {
        roomParts = roomParts.filter((p) => typeof p === "string" && !isRefusedRoomPart(p));
        if (roomParts.length === 0) return;
      } else if (typeof roomParts !== "string" || isRefusedRoomPart(roomParts)) {
        logger.warn(`client ${socket.id} tried to change a refused room subscription: ${roomParts}`);
        return;
      }

      changeFunc(roomParts);

      if (individual) {
        if (Array.isArray(roomParts)) {
          changeFunc(roomParts.map((p) => `${p}-${userId()}`));
          
          if (linkId()) {
            changeFunc(roomParts.map((p) => `${p}-${linkId()}`));
          }
          
        } else {
          changeFunc(`${roomParts}-${userId()}`);
          
          if (linkId()) {
            changeFunc(`${roomParts}-${linkId()}`);
          }
        }
      }
    }

    function subscribe(roomParts) {
      if (!roomParts) return;

      if (Array.isArray(roomParts)) 
      {
        if(!isAdmin() && !isOwner())
        {
          roomParts = roomParts.filter(rp=> !adminRoomParts.includes(rp));
        }
        const rooms = roomParts.map((p) => getRoom(p));
        logger.info(`client ${socket.id} join rooms [${rooms.join(",")}]`);
        socket.join(rooms);
      } 
      else 
      {
        if(adminRoomParts.includes(roomParts) && !isAdmin() && !isOwner())
        {
            return;
        }
        const room = getRoom(roomParts);
        logger.info(`client ${socket.id} join room ${room}`);
        socket.join(room);
      }
    }

    changeSubscription("change-my-type", true, subscribe);

    function unsubscribe(roomParts) {
      if (!roomParts) return;

      if (Array.isArray(roomParts))
      {
        const rooms = roomParts.map((p) => getRoom(p));
        logger.info(`client ${socket.id} leave rooms [${rooms.join(",")}]`);
        socket.leave(rooms);
      } else {
        const room = getRoom(roomParts);
        logger.info(`client ${socket.id} leave room ${room}`);
        socket.leave(room);
      }
    }

    function subscribeInSpaces(roomParts) {
      if (!roomParts) return;

      if (Array.isArray(roomParts)) 
      {
        roomParts = roomParts.filter(rp=> mayJoinInSpaces(rp, { tenantId: Number(tenantId()), isAdmin: !!(isAdmin() || isOwner()) }));
        logger.info(`client ${socket.id} join rooms [${roomParts.join(",")}]`);
        socket.join(roomParts);
      } 
      else 
      {
        if(!mayJoinInSpaces(roomParts, { tenantId: Number(tenantId()), isAdmin: !!(isAdmin() || isOwner()) }))
        {
            return;
        }
        logger.info(`client ${socket.id} join room ${roomParts}`);
        socket.join(roomParts);
      }
    }

    function unsubscribeInSpaces(roomParts) {
      if (!roomParts) return;

      if (Array.isArray(roomParts))
      {
        logger.info(`client ${socket.id} leave rooms [${roomParts.join(",")}]`);
        socket.leave(roomParts);
      } else {
        logger.info(`client ${socket.id} leave room ${roomParts}`);
        socket.leave(roomParts);
      }
    }

    filesIO.to(socket.id).emit("connection-init");
  });

  function startEdit({ fileId, room, editingBy } = {}) {
    logger.info(`start edit file ${fileId} in room ${room}`);
    filesIO.to(room).emit("s:start-edit-file", { fileId, editingBy });
  }

  function stopEdit({ fileId, room } = {}) {
    logger.info(`stop edit file ${fileId} in room ${room}`);
    filesIO.to(room).emit("s:stop-edit-file", fileId);
  }

  function modifyFolder(room, cmd, id, type, data) {
    filesIO.to(room).emit("s:modify-folder", { cmd, id, type, data });
  }

  function modifyFormRoom(room, cmd, id, type, data, isOneMember) {
    filesIO.to(room).emit("s:modify-room", { cmd, id, type, data, isOneMember });
  }

  function createForm({ id, room, data, userIds, isOneMember } = {}) {
    logger.info(`create new form ${id} in room ${room}`);
      if (userIds) {
          userIds.forEach(userId => modifyFormRoom(`${room}-${userId}`, "create-form", id, "file", data, isOneMember));
      }
      else {
          modifyFormRoom(room, "create-form", id, "file", data, isOneMember);
      }
  }

  function createFile({ id, room, data, userIds } = {}) {
    logger.info(`create new file ${id} in room ${room}`);

    if(userIds)
    {
      userIds.forEach(userId => modifyFolder(`${room}-${userId}`, "create", id, "file", data));
    }
    else
    {
      modifyFolder(room, "create", id, "file", data);
    }
  }

  function createThreadFile({ id, room, threadId, kind, userIds } = {}) {
    logger.info(`create ${kind} file ${id} of thread ${threadId} in room ${room}`);
    userIds?.forEach((userId) =>
      filesIO.to(`${room}-${userId}`).emit("s:modify-thread-files", { cmd: "create", id, threadId, kind })
    );
  }

  function createFolder({ id, room, data, userIds } = {}) {
    logger.info(`create new folder ${id} in room ${room}`);
    if(userIds)
    {
      userIds.forEach(userId => modifyFolder(`${room}-${userId}`, "create", id, "folder", data));
    } 
    else 
    {
      modifyFolder(room, "create", id, "folder", data);
    }
  }

  function updateFile({ id, room, data, userIds } = {}) {
    logger.info(`update file ${id} in room ${room}`);
    
    if(userIds)
    {
      userIds.forEach(userId => modifyFolder(`${room}-${userId}`, "update", id, "file", data));
    }
    else
    {
      modifyFolder(room, "update", id, "file", data);
    }
  }

  function updateFolder({ id, room, data, userIds } = {}) {
    logger.info(`update folder ${id} in room ${room}`);

    if(userIds)
    {
      userIds.forEach(userId =>  modifyFolder(`${room}-${userId}`, "update", id, "folder", data));
    }
    else
    {
      modifyFolder(room, "update", id, "folder", data);
    }
  }

  function deleteFile({ id, room, data, userIds } = {}) {
    logger.info(`delete file ${id} in room ${room}`);

    if(userIds)
    {
      userIds.forEach(userId => modifyFolder(`${room}-${userId}`, "delete", id, "file", data));
    }
    else
    {
      modifyFolder(room, "delete", id, "file", data);
    }
  }

  function deleteFolder({ id, room, data, userIds } = {}) {
    logger.info(`delete folder ${id} in room ${room}`);
    
    if(userIds)
    {
      userIds.forEach(userId => modifyFolder(`${room}-${userId}`, "delete", id, "folder", data));
    }
    else
    {
      modifyFolder(room, "delete", id, "folder", data);
    }
  }

  function markAsNewFile({ fileId, count, room } = {}) {
    logger.info(`markAsNewFile ${fileId} in room ${room}:${count}`);
    filesIO.to(room).emit("s:markasnew-file", { fileId, count });
  }

  function markAsNewFiles(items = []) {
    items.forEach(markAsNewFile);
  }

  function markAsNewFolder({ folderId, userIds, room } = {}) {
    logger.info(`markAsNewFolder ${folderId}`);
    userIds.forEach(({count, owner}) =>{
      filesIO.to(`${room}-${owner}`).emit("s:markasnew-folder", { folderId, count });
    });
  }

  function markAsNewFolders(items = []) {
    items.forEach(markAsNewFolder);
  }

  function changeQuotaUsedValue({ featureId, value, room } = {}) {
    logger.info(`changeQuotaUsedValue in room ${room}`, { featureId, value });
    filesIO.to(room).emit("s:change-quota-used-value", { featureId, value });
  }

  function changeQuotaFeatureValue({ featureId, value, room } = {}) {
     logger.info(`changeQuotaFeatureValue in room ${room}`, { featureId, value });
     filesIO.to(room).emit("s:change-quota-feature-value", { featureId, value });
  }

  function changeUserQuotaFeatureValue({ customQuotaFeature,enableQuota, usedSpace, quotaLimit, userIds, room } = {}) {

    logger.info(`changeUserQuotaFeatureValue feature ${customQuotaFeature}, room ${room}`, { customQuotaFeature, enableQuota, usedSpace, quotaLimit });

    if (userIds) {
      userIds.forEach(userId => changeCustomQuota(`${room}-${userId}`, customQuotaFeature, enableQuota, usedSpace, quotaLimit));
    }
    else {
      changeCustomQuota(room, customQuotaFeature,enableQuota, usedSpace, quotaLimit);
    }
  }

  function changeCustomQuota(room, customQuotaFeature, enableQuota, usedSpace, quotaLimit) {
      
      if (customQuotaFeature === "tenant_custom_quota") {
          filesIO.to(room).emit("s:change-user-quota-used-value", { customQuotaFeature, enableQuota, quota: quotaLimit });
      } else {
          filesIO.to(room).emit("s:change-user-quota-used-value", { customQuotaFeature, usedSpace, quotaLimit });
      }
  }

  function changeInvitationLimitValue({ value, room } = {}) {
    logger.info(`changed user invitation limit in room ${room}, value ${value}`);
    filesIO.to(room).emit("s:change-invitation-limit-value", value);
  }

  function changeWebPlugin({ room, webPluginName, enabled } = {}) {
    logger.info(`changed web plugin in room ${room}, webPluginName ${webPluginName}, enabled ${enabled}`);
    filesIO.to(room).emit("s:change-web-plugin", { webPluginName, enabled });
  }

  function changePersonalWebPlugin({ room, webPluginName, enabled } = {}) {
    logger.info(`changed personal web plugin in room ${room}, webPluginName ${webPluginName}, enabled ${enabled}`);
    filesIO.to(room).emit("s:change-personal-web-plugin", { webPluginName, enabled });
  }

  function changeMembersWebPlugin({ room, userId, webPluginName, enabled } = {}) {
    logger.info(`changed a member's web plugin in room ${room}, userId ${userId}, webPluginName ${webPluginName}, enabled ${enabled}`);
    filesIO.to(room).emit("s:change-members-web-plugin", { userId, webPluginName, enabled });
  }

  function changeAppEnabled({ room, id, enabled } = {}) {
    logger.info(`changed app enabled in room ${room}, id ${id}, enabled ${enabled}`);
    filesIO.to(room).emit("s:change-app-enabled", { id, enabled });
  }

  function topUpWallet({ room, auto } = {}) {
    logger.info(`wallet topped up ${room}, auto ${auto}`);
    filesIO.to(room).emit("s:top-up-wallet", { auto });
  }

  function walletLowBalance({ room } = {}) {
    logger.info(`wallet low balance ${room}`);
    filesIO.to(room).emit("s:wallet-low-balance", {});
  }

  // The tariff of the portal changed (its end, its quotas): the clients read it again. No data is sent.
  function changeTariff({ room } = {}) {
    logger.info(`tariff changed ${room}`);
    filesIO.to(room).emit("s:change-tariff", {});
  }

  // A personal limit goes to the personal room of each of its users (`${room}-${userId}`, where room is the tenant ID),
  // a limit of the whole portal to the quota room.
  function changeServiceLimits({ room, serviceName, id, userIds } = {}) {
    logger.info(`change service limits of ${serviceName} in room ${room}${userIds ? ` for ${userIds.length} users` : ""}`);

    const data = { serviceName, id };

    if (userIds) {
      userIds.forEach((userId) => filesIO.to(`${room}-${userId}`).emit("s:change-service-limits", data));
      return;
    }

    filesIO.to(room).emit("s:change-service-limits", data);
  }

  function updateHistory({ room, id, type } = {}) {
    logger.info(`update ${type} history ${id} in room ${room}`);
    filesIO.to(room).emit("s:update-history", { id, type });
  }

  function logoutSession({ room, loginEventId, redirectUrl } = {}) {
    logger.info(`logout user ${room} session ${loginEventId}, redirectUrl ${redirectUrl}`);
    filesIO.to(room).emit("s:logout-session", { loginEventId, redirectUrl });

    if (!loginEventId) {
      filesIO.in(room).disconnectSockets();
    }
  }

  // The user's own setting of how documents open in a mobile browser changed (QuotaSocketManager): it goes to all of
  // that user's connections, the calling tab included, in the private room only the server puts a connection into.
  // It carries no mode: the client re-reads the files settings, so events that arrive out of order still end on the
  // stored mode.
  function changeDeepLinkHandlingMode({ tenantId, userId } = {}) {
    if (!Number.isInteger(tenantId) || tenantId <= 0 || !guid.test(userId ?? "")) {
      logger.warn(`change-deep-link-handling-mode skipped: tenantId=${tenantId}`);
      return;
    }

    logger.info(`change deep link handling mode of user ${userId} in tenant ${tenantId}`);
    filesIO.to(`${tenantId}-private-${userId}`).emit("s:change-deep-link-handling-mode");
  }

  function backupProgress({ tenantId, dump, percentage } = {}) 
  {
    var room;
    
    if(dump)
    {
      room = `backup`;
    }
    else
    {
      room = `${tenantId}-backup`;
    }
    
    filesIO.to(room).emit("s:backup-progress", {progress: percentage});
  }
  
  function changeMyType({ tenantId, user, admin, hasPersonalFolder } = {}) {
    var room = `${tenantId}-change-my-type-${user.id}`;
    filesIO.to(room).emit("s:change-my-type",  {id: user.id, data: user, admin: admin, hasPersonalFolder: hasPersonalFolder});
    filesIO.in(room).disconnectSockets();
  }

  function addUser({ tenantId, user } = {}) {
    var room = `${tenantId}-users`;
    filesIO.to(room).emit("s:add-user",  {id: user.id, data: user});
  }

  function updateUser({ tenantId, user } = {}) {
    var room = `${tenantId}-users`;
    filesIO.to(room).emit("s:update-user", {id: user.id, data: user});
  }

  function deleteUser({ tenantId, userId } = {}) {
    var room = `${tenantId}-users`;
    filesIO.to(room).emit("s:delete-user", userId);
  }

  function addGroup({ tenantId, group } = {}) {
    var room = `${tenantId}-groups`;
    filesIO.to(room).emit("s:add-group",  {id: group.id, data: group});
  }

  function updateGroup({ tenantId, group } = {}) {
    var room = `${tenantId}-groups`;
    filesIO.to(room).emit("s:update-group", {id: group.id, data: group});
  }

  function deleteGroup({ tenantId, groupId } = {}) {
    var room = `${tenantId}-groups`;
    filesIO.to(room).emit("s:delete-group", groupId);
  }

  function addGuest({ tenantId, room, guest } = {}) {
    var room = `${tenantId}-guests-${room}`;
    filesIO.to(room).emit("s:add-guest",  {id: guest.id, data: guest});
  }

  function updateGuest({ tenantId, room, guest } = {}) {
    var room = `${tenantId}-guests-${room}`;
    filesIO.to(room).emit("s:update-guest", {id: guest.id, data: guest});
  }

  function deleteGuest({ tenantId, room, guestId } = {}) {
    var room = `${tenantId}-guests-${room}`;
    filesIO.to(room).emit("s:delete-guest", guestId);
  }

 function connectTelegram({ tenantId, userId } = {}) {
    var room = `${tenantId}-telegram`;
    filesIO.to(room).emit("s:telegram", userId);
  }
  
  function updateTelegram({ tenantId, userId, username } = {}) {
    var room = `${tenantId}-telegram-${userId}`;
    filesIO.to(room).emit("s:update-telegram", username);
  }

  function restoreProgress({ tenantId, dump, percentage } = {})
  {
    if(dump)
      {
        var room = `restore`;
      }
      else
      {
        var room = `${tenantId}-restore`;
      }
    filesIO.to(room).emit("s:restore-progress", {progress: percentage});
  }

  function endBackup({ tenantId, dump, result } = {})
  {

    if(dump)
      {
        var room = `backup`;
      }
      else
      {
        var room = `${tenantId}-backup`;
      }
    
    filesIO.to(room).emit("s:backup-progress", result);
  }

  function endRestore({ tenantId, dump, result } = {}) {
    if(dump)
      {
        var room = `restore`;
      }
      else
      {
        var room = `${tenantId}-restore`;
      }
    filesIO.to(room).emit("s:restore-progress", result);
  }

  function encryptionProgress({ room, percentage, error } = {}) {
    logger.info(`${room} progress ${percentage}, error ${error}`);
    filesIO.to(room).emit("s:encryption-progress", { percentage, error });
  }

  function selfRestrictionForFile({ id, room, data } = {}) {
    logger.info(`self restriction for file ${id} in room ${room}`);
    filesIO.to(room).emit("s:self-restriction-file", { id, data });
  }

  function selfRestrictionForFolder({ id, room, data } = {}) {
    logger.info(`self restriction for folder ${id} in room ${room}`);
    filesIO.to(room).emit("s:self-restriction-folder", { id, data });
  }

  function commitChatMessage({ room, messageId }) {
    logger.info(`commit chat message ${messageId} in room ${room}`);
    filesIO.to(room).emit("s:commit-chat-message", { messageId });
  }

  function updateChat({ room, chatId, chatTitle, userId }) {
    const userRoom = `${room}-${userId}`;
    logger.info(`update chat ${chatId} in room ${room}`);
    filesIO.to(userRoom).emit("s:update-chat", { chatId, chatTitle });
  }

  function exportChat({ room, resultFile, error }) {
    filesIO.to(room).emit("s:export-chat", { resultFile, error });
  }

  function changeAccessRightsForFile({ id, room, data, userId } = {}) {
    logger.info(`change access rights for file ${id} in room ${room} to user ${userId}`);
    filesIO.to(`${room}-${userId}`).emit("s:change-access-rights-file", { id, data });
  }

  function changeAccessRightsForFolder({ id, room, data, userId } = {}) {
    logger.info(`change access rights for folder ${id} in room ${room} to user ${userId}`);
    filesIO.to(`${room}-${userId}`).emit("s:change-access-rights-folder", { id, data });
  }

  function quotaExceeded(data) {
    logger.info(`quota exceeded. scope: ${data.scope} id: ${data.id}`);
    filesIO.to(data.room).emit(`s:quota_exceeded`, { data });
  }

  function changeAiConfig({ room } = {}) {
    logger.info(`change ai config in room ${room}`);
    filesIO.to(room).emit("s:change-ai-config");
  }

  function changeAiAccessSettings({ room, enabled } = {}) {
    logger.info(`change ai access settings in room ${room}, enabled: ${enabled}`);
    filesIO.to(room).emit("s:change-ai-access-settings", { enabled });
  }

  function changePrivateRoomLinksSettings({ room, enabled } = {}) {
    logger.info(`change private room links settings in room ${room}, enabled: ${enabled}`);
    filesIO.to(room).emit("s:change-private-room-links-settings", { enabled });
  }

  function changeRecoveryKey({ room, id, state } = {}) {
    logger.info(`change recovery key in room ${room}, id: ${id}, state: ${state}`);
    filesIO.to(room).emit("s:change-recovery-key", { id, state });
  }

  // The pin record is the user's own: all of that user's connections, and no value; the client re-reads it.
  function changeRecoveryKeyPin({ tenantId, userId } = {}) {
    if (!Number.isInteger(tenantId) || tenantId <= 0 || !guid.test(userId ?? "")) {
      logger.warn(`change-recovery-key-pin skipped: tenantId=${tenantId}`);
      return;
    }

    logger.info(`change recovery key pin of user ${userId} in tenant ${tenantId}`);
    filesIO.to(`${tenantId}-private-${userId}`).emit("s:change-recovery-key-pin");
  }

  // The list of recovery administrators: the connections of each named user, and no value; the client re-reads it.
  function changeRecoveryKeyAdmins({ tenantId, userIds } = {}) {
    if (!Number.isInteger(tenantId) || tenantId <= 0 || !Array.isArray(userIds) || !userIds.every((id) => guid.test(id ?? ""))) {
      logger.warn(`change-recovery-key-admins skipped: tenantId=${tenantId}`);
      return;
    }

    logger.info(`change recovery key admins for ${userIds.length} users in tenant ${tenantId}`);
    userIds.forEach((userId) => filesIO.to(`${tenantId}-private-${userId}`).emit("s:change-recovery-key-admins"));
  }

  function changeExternalSharingSettings({
    room,
    externalShare,
    defaultShareLinkInternal,
    externalShareApplyToDocuments,
    externalShareApplyToRooms,
    blockExistingLinksOnRestrict,
  } = {}) {
    logger.info(`change external sharing settings in room ${room}`);
    filesIO.to(room).emit("s:change-external-sharing-settings", {
      externalShare,
      defaultShareLinkInternal,
      externalShareApplyToDocuments,
      externalShareApplyToRooms,
      blockExistingLinksOnRestrict,
    });
  }

  function externalDbSettings({ tenantId, externalDbEnabled } = {}) {
    var room = `${tenantId}-external-db-settings`;
    logger.info(`external db settings changed in room ${room}, enabled: ${externalDbEnabled}`);
    filesIO.to(room).emit("s:external-db-settings", { externalDbEnabled });
  }

  function formSuggestedQuestions({ room, attachmentId, questions } = {}) {
    logger.info(`form suggested questions in room ${room}, attachment: ${attachmentId}`);
    filesIO.to(room).emit("s:form-suggested-questions", { attachmentId, questions });
  }

  // Events pushed by integration modules (POST api/2.0/portal/moduleEvents, forwarded by ModuleEventsController
  // in ASC.Web.Api). tenantId is the one the sender was checked against, module is the sender itself. A module
  // only reaches its own namespace: events "plugin:{module}:{event}", rooms "{tenantId}-plugin-{module}-{room}"
  // (clients subscribe to "plugin-{module}-{room}") or, addressed to one user, that user's private room.
  const pluginName = /^[A-Za-z0-9_.:-]{1,128}$/;
  const pluginModule = /^[A-Za-z0-9_.-]{1,64}$/;
  const guid = /^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$/i;

  function pluginEvent({ tenantId, module, room, userId, event, message } = {}) {
    const valid =
      Number.isInteger(tenantId) && tenantId > 0 &&
      pluginModule.test(module ?? "") && pluginName.test(event ?? "") &&
      (userId ? guid.test(userId) && !room : pluginName.test(room ?? ""));

    if (!valid) {
      logger.warn(`plugin event skipped: tenantId=${tenantId}, module=${module}, room=${room}, userId=${userId}, event=${event}`);
      return;
    }

    const target = userId ? `${tenantId}-private-${userId}` : `${tenantId}-plugin-${module}-${room}`;
    logger.info(`plugin event plugin:${module}:${event} in room ${target}`);
    filesIO.to(target).emit(`plugin:${module}:${event}`, { message });
  }

  // A webhook subscription and its delivery journal are visible to the DocSpace admins and to the owner of the
  // subscription only, so the server names the users (WebhookSocketManager): each gets the event in the private room
  // only the server puts a connection into. The data holds ids only, for the client to re-read the subscription
  // (GET settings/webhook) or its journal (GET settings/webhooks/log).
  function webhookEvent(name, { tenantId, userIds, data } = {}) {
    if (!Number.isInteger(tenantId) || tenantId <= 0 || !Array.isArray(userIds)) {
      logger.warn(`${name} skipped: tenantId=${tenantId}`);
      return;
    }

    logger.info(`${name} ${data?.id} in tenant ${tenantId} for ${userIds.length} users`);
    userIds
      .filter((userId) => guid.test(userId))
      .forEach((userId) => filesIO.to(`${tenantId}-private-${userId}`).emit(`s:${name}`, data));
  }

  const addWebhook = (body) => webhookEvent("add-webhook", body);
  const updateWebhook = (body) => webhookEvent("update-webhook", body);
  const deleteWebhook = (body) => webhookEvent("delete-webhook", body);
  const addWebhookLog = (body) => webhookEvent("add-webhook-log", body);
  const updateWebhookLog = (body) => webhookEvent("update-webhook-log", body);

  return {
    startEdit,
    stopEdit,
    createFile,
    createThreadFile,
    createForm,
    createFolder,
    deleteFile,
    deleteFolder,
    updateFile,
    updateFolder,
    changeQuotaUsedValue,
    changeQuotaFeatureValue,
    changeUserQuotaFeatureValue,
    markAsNewFiles,
    markAsNewFolders,
    changeInvitationLimitValue,
    changeWebPlugin,
    changePersonalWebPlugin,
    changeMembersWebPlugin,
    changeAppEnabled,
    topUpWallet,
    walletLowBalance,
    changeTariff,
    changeServiceLimits,
    updateHistory,
    logoutSession,
    changeDeepLinkHandlingMode,
    changeMyType,
    addUser,
    updateUser,
    deleteUser,
    addGroup,
    updateGroup,
    deleteGroup,
    addGuest,
    updateGuest,
    deleteGuest,
    connectTelegram,
    updateTelegram,
    backupProgress,
    restoreProgress,
    endBackup,
    endRestore,
    encryptionProgress,
    selfRestrictionForFile,
    selfRestrictionForFolder,
    commitChatMessage,
    updateChat,
    exportChat,
    changeAccessRightsForFile,
    changeAccessRightsForFolder,
    quotaExceeded,
    changeAiConfig,
    changeAiAccessSettings,
    changePrivateRoomLinksSettings,
    changeRecoveryKey,
    changeRecoveryKeyPin,
    changeRecoveryKeyAdmins,
    changeExternalSharingSettings,
    externalDbSettings,
    formSuggestedQuestions,
    pluginEvent,
    addWebhook,
    updateWebhook,
    deleteWebhook,
    addWebhookLog,
    updateWebhookLog
  };
};
