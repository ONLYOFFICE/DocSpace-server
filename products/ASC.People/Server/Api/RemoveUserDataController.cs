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

namespace ASC.People.Api;

/// <remarks>
/// Remove user data API.
/// </remarks>
public class RemoveUserDataController(PermissionContext permissionContext,
        UserManager userManager,
        QueueWorkerRemove queueWorkerRemove,
        QueueDeletePersonalFolder queueDeletePersonalFolder,
        SecurityContext securityContext,
        StudioNotifyService studioNotifyService,
        MessageService messageService,
        AuthContext authContext,
        TenantManager tenantManager,
        WebItemSecurity webItemSecurity)
    : ApiControllerBase
{
    /// <remarks>
    /// Returns the progress of the job that deletes the data of a user.
    /// To start the job, use `POST api/2.0/people/remove/start`.
    /// Requires a DocSpace admin or a People administrator. Other callers get 403.
    /// Only the portal owner can read the job of a DocSpace admin or People administrator.
    /// Other callers get 403 for it, also after the job deleted the profile.
    /// The call is read-only. This is the call to poll. Repeat it until `isCompleted` is true.
    /// If no job exists for the user, the response has no progress object. If the job fails, `error` holds the reason.
    /// Private rooms stay with the user if neither the job's initiator nor the portal owner has an encryption key. The
    /// `keptPrivateRoomIds` field lists such rooms.
    /// A DocSpace admin who is a member of such a room can give it a new owner with `POST api/2.0/files/owner`.
    /// If `POST api/2.0/people/remove/start` started the job, the job still waits, and the account exists, `PUT
    /// api/2.0/people/remove/terminate` cancels it. It does not cancel a job that a deletion of the account uses.
    /// You cannot stop a running job.
    /// </remarks>
    /// <summary>Get the deletion progress</summary>
    /// <path>api/2.0/people/remove/progress/{userId}</path>
    [Tags("People / User data")]
    [SwaggerResponse(200, "The state of the queued deletion, or an empty body when nothing is queued for the user", typeof(TaskProgressResponseDto))]
    [SwaggerResponse(403, "The caller is neither a DocSpace admin nor a People administrator, or the account is a DocSpace admin or a People administrator and the caller is not the portal owner")]
    [HttpGet("remove/progress/{userId:guid}")]
    public async Task<TaskProgressResponseDto> GetRemoveProgress(UserIdRequestDto inDto)
    {
        await permissionContext.DemandPermissionsAsync(Constants.Action_EditUser);

        var tenant = tenantManager.GetCurrentTenant();
        await UserJobAccess.DemandOwnerForAdministratorAsync(userManager, webItemSecurity, tenant, securityContext.CurrentAccount.ID, inDto.UserId);

        var progressItem = await queueWorkerRemove.GetProgressItemStatus(tenant.Id, inDto.UserId);

        return progressItem.MapToDto();
    }

    /// <remarks>
    /// Emails the caller a link that confirms the deletion of their own profile. Any signed-in user can call it. The
    /// portal owner and LDAP accounts get 403. The call changes no data and sends an email. Within 10 minutes after the
    /// email, a repeated call sends no new email but returns the same text. A later call emails a new link. Every link
    /// sent stays valid for 7 days. To delete the profile, the app calls `DELETE api/2.0/people/@self` with the
    /// confirmation token from the link. To delete another account, use `DELETE api/2.0/people/{userId}`. The call
    /// returns a text that you can show to the user, with the email address of the link. The address is wrapped in HTML
    /// bold tags. Remove them before you show the text outside a web page.
    /// </remarks>
    /// <summary>
    /// Send the deletion instructions
    /// </summary>
    /// <path>api/2.0/people/self/delete</path>
    [Tags("People / User data")]
    [SwaggerResponse(200, "The message stating which address the confirmation link was sent to", typeof(string))]
    [SwaggerResponse(403, "The caller is the portal owner or an LDAP account and cannot delete their own profile")]
    [HttpPut("self/delete")]
    public async Task<string> SendInstructionsToDelete()
    {
        var user = await userManager.GetUsersAsync(securityContext.CurrentAccount.ID);
        var tenant = tenantManager.GetCurrentTenant();

        if (user.IsLDAP() || user.IsOwner(tenant))
        {
            throw new SecurityException();
        }

        if (await studioNotifyService.SendMsgProfileDeletionAsync(user))
        {
            messageService.Send(MessageAction.UserSentDeleteInstructions);
        }

        return string.Format(Resource.SuccessfullySentNotificationDeleteUserInfoMessage, "<b>" + user.Email + "</b>");
    }

    /// <remarks>
    /// Starts a job that deletes the data and the profile of a disabled user. The job deletes the personal files of the
    /// account. It also deletes the account's chat threads in AI projects, with their files. It moves the rooms and
    /// third-party storage accounts to the caller. A private room moves to the caller if the caller holds an encryption
    /// key. Otherwise, it moves to the portal owner if the owner holds one. If neither holds one, it stays with the
    /// account, and `keptPrivateRoomIds` of the progress names it. Files and folders that the account shared from the
    /// personal section move to a new folder of the caller. First, disable the account through `PUT
    /// api/2.0/people/status/{status}`. Requires a DocSpace admin or a People administrator. Other callers get 403. A
    /// People administrator who is not a DocSpace admin cannot delete the data of a room admin. Only the portal owner
    /// can delete the data of a DocSpace admin or People administrator. Other callers get 403 for it. The job fails for
    /// a caller who administers only the People module. The call queues work, and the deletion cannot be undone. Repeat
    /// `GET api/2.0/people/remove/progress/{userId}` with the same user ID until `isCompleted` is true. While the
    /// progress shows a running job, a repeated call returns that job and starts nothing new. After the job succeeds, a
    /// repeated call returns 400. After a failed job, a repeated call starts a new one. The portal emails the caller
    /// when the job succeeds or fails. While a job that this call queued still waits, `PUT
    /// api/2.0/people/remove/terminate` cancels it. It does not cancel a job that a deletion of the account uses. You
    /// cannot stop a running job. To move the data to a user you choose, use `POST api/2.0/people/reassign/start`
    /// instead. The call returns 400 if the user is unknown, the portal owner, the caller, or not disabled.
    /// </remarks>
    /// <summary>Start the data deletion</summary>
    /// <path>api/2.0/people/remove/start</path>
    [RaisesWebhook(WebhookTrigger.FolderCreated, When = "when the job moves shared files to a new folder of the caller, but no `user.deleted`")]
    [Tags("People / User data")]
    [SwaggerResponse(200, "The state of the queued deletion", typeof(TaskProgressResponseDto))]
    [SwaggerResponse(400, "The request body cannot be read or has no `userId`, no user has the specified ID, or the account is the portal owner, the caller, or is not disabled")]
    [SwaggerResponse(403, "The caller is neither a DocSpace admin nor a People administrator, the account is a room admin and the caller is not a DocSpace admin, or the account is a DocSpace admin or a People administrator and the caller is not the portal owner")]
    [HttpPost("remove/start")]
    public async Task<TaskProgressResponseDto> StartRemove(TerminateRequestDto inDto)
    {
        await permissionContext.DemandPermissionsAsync(Constants.Action_EditUser);

        var user = await userManager.GetUsersAsync(inDto.UserId);

        if (user == null || user.Id == Constants.LostUser.Id)
        {
            throw new ArgumentException("User with id = " + inDto.UserId + " not found");
        }

        var currentUser = await userManager.GetUsersAsync(authContext.CurrentAccount.ID);
        var currentUserType = await userManager.GetUserTypeAsync(currentUser.Id);

        var tenant = tenantManager.GetCurrentTenant();
        if (user.IsOwner(tenant) || user.IsMe(authContext) || user.Status != EmployeeStatus.Terminated)
        {
            throw new ArgumentException("Can not delete user with id = " + inDto.UserId);
        }

        var userType = await userManager.GetUserTypeAsync(user);

        if (userType is EmployeeType.RoomAdmin && currentUserType is not EmployeeType.DocSpaceAdmin)
        {
            throw new SecurityException(Resource.ErrorAccessDenied);
        }

        await UserJobAccess.DemandOwnerForAdministratorAsync(userManager, webItemSecurity, tenant, currentUser.Id, user.Id);

        var isGuest = await userManager.IsGuestAsync(user.Id);

        var progressItem = await queueWorkerRemove.StartAsync(tenant.Id, user, securityContext.CurrentAccount.ID, true, true, isGuest);

        return progressItem.MapToDto();
    }

    /// <remarks>
    /// Cancels a waiting job that deletes the data of a user, if `POST api/2.0/people/remove/start` started it. Such a
    /// job is removed and deletes nothing. The call does not stop a running job. It removes only the progress record,
    /// and the job still deletes the data and the profile. The call does not cancel a job that the deletion of the
    /// account uses. The deletion queues that job, or takes over one that already waits. After a failed deletion of an
    /// account, such a job can remain and delete the data of the existing account. To finish the deletion, repeat
    /// `DELETE api/2.0/people/{userId}`. If the account is already deleted, the call changes nothing, and the job
    /// continues. Requires a DocSpace admin or a People administrator. Other callers get 403. Only the portal owner can
    /// make the call for a DocSpace admin or People administrator. Other callers get 403 for it, also after the job
    /// deleted the profile. The call changes data and returns no body. If no job exists for the user, nothing changes.
    /// So you can repeat the call. If the data deletion queue is busy, the call returns 503 and cancels nothing. After a
    /// cancel, `GET api/2.0/people/remove/progress/{userId}` has no progress object. The object of a running job can
    /// appear there again when the job reports its next step. Its final `status` can then be `Canceled`, although the
    /// job deleted the data. The call returns 400 if the body has no `userId`.
    /// </remarks>
    /// <summary>Terminate the data deletion</summary>
    /// <path>api/2.0/people/remove/terminate</path>
    [Tags("People / User data")]
    [SwaggerResponse(200, "The waiting deletion was cancelled, the progress record of a running one was removed, or nothing changed. No content is returned")]
    [SwaggerResponse(400, "The request body cannot be read or has no `userId`")]
    [SwaggerResponse(403, "The caller is neither a DocSpace admin nor a People administrator, or the account is a DocSpace admin or a People administrator and the caller is not the portal owner")]
    [SwaggerResponse(503, "The data deletion queue is busy; nothing is cancelled, repeat the call after the time in `Retry-After`")]
    [HttpPut("remove/terminate")]
    public async Task TerminateRemove(TerminateRequestDto inDto)
    {
        await permissionContext.DemandPermissionsAsync(Constants.Action_EditUser);

        var tenant = tenantManager.GetCurrentTenant();
        await UserJobAccess.DemandOwnerForAdministratorAsync(userManager, webItemSecurity, tenant, securityContext.CurrentAccount.ID, inDto.UserId);

        if (await userManager.UserExistsAsync(inDto.UserId))
        {
            await queueWorkerRemove.CancelAsync(tenant.Id, inDto.UserId);
        }
    }

    /// <remarks>
    /// Starts a job that deletes the personal folder of the caller.
    /// Only a guest can call it. Other callers get 403. If the guest has no personal folder, the call also returns 403.
    /// The job moves shared files and folders to a new folder of the member who last changed the personal folder. If
    /// that member is a guest, the portal owner gets the new folder.
    /// The call queues work, and the deletion cannot be undone. You cannot cancel the job.
    /// Repeat `GET api/2.0/people/delete/personal/progress` until `isCompleted` is true.
    /// While the job runs, a repeated call returns that job. After the job succeeds, a repeated call returns 403. If
    /// the job fails and the folder remains, a repeated call starts a new job.
    /// </remarks>
    /// <summary>Delete the personal folder</summary>
    /// <path>api/2.0/people/delete/personal/start</path>
    [RaisesWebhook(WebhookTrigger.FolderCreated, When = "when the job moves shared files of the caller to a new folder of another member")]
    [Tags("People / User data")]
    [SwaggerResponse(200, "The state of the queued personal folder deletion", typeof(TaskProgressResponseDto))]
    [SwaggerResponse(403, "The caller is not a guest, or is a guest whose personal folder has not been created")]
    [HttpPost("delete/personal/start")]
    public async Task<TaskProgressResponseDto> StartDeletePersonalFolder()
    {
        var currentUser = await userManager.GetUsersAsync(securityContext.CurrentAccount.ID);
        var userType = await userManager.GetUserTypeAsync(currentUser);

        var tenantId = tenantManager.GetCurrentTenantId();

        if (userType != EmployeeType.Guest)
        {
            throw new SecurityException(Resource.ErrorAccessDenied);
        }

        var progressItem = await queueDeletePersonalFolder.StartAsync(tenantId, securityContext.CurrentAccount.ID);

        return progressItem.MapToDto();
    }

    /// <remarks>
    /// Returns the progress of the job that deletes the personal folder of the caller.
    /// To start the job, use `POST api/2.0/people/delete/personal/start`. Any signed-in user can call it.
    /// The call is read-only. This is the call to poll. Repeat it until `isCompleted` is true.
    /// If no job exists for the caller, the response has no progress object.
    /// If the job fails, `error` holds the reason. You cannot cancel the job.
    /// </remarks>
    /// <summary>Get the personal folder deletion progress</summary>
    /// <path>api/2.0/people/delete/personal/progress</path>
    [Tags("People / User data")]
    [SwaggerResponse(200, "The state of the queued personal folder deletion, or an empty body when nothing is queued for the caller", typeof(TaskProgressResponseDto))]
    [HttpGet("delete/personal/progress")]
    public async Task<TaskProgressResponseDto> GetDeletePersonalFolderProgress()
    {
        var tenant = tenantManager.GetCurrentTenant();
        var progressItem = await queueDeletePersonalFolder.GetProgressItemStatus(tenant.Id, securityContext.CurrentAccount.ID);

        return progressItem.MapToDto();
    }
}