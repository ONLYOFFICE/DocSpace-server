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

using Constants = ASC.Core.Configuration.Constants;

namespace ASC.Web.Studio.Core.Notify;

[Scope]
public class StudioNotifyService(
    IServiceProvider serviceProvider,
    UserManager userManager,
    StudioNotifyHelper studioNotifyHelper,
    StudioNotifyServiceHelper studioNotifyServiceHelper,
    TenantExtra tenantExtra,
    TenantManager tenantManager,
    CoreBaseSettings coreBaseSettings,
    CommonLinkUtility commonLinkUtility,
    ExternalResourceSettingsHelper externalResourceSettingsHelper,
    DisplayUserSettingsHelper displayUserSettingsHelper,
    UserInvitationLimitHelper userInvitationLimitHelper,
    SettingsManager settingsManager,
    MessageService messageService,
    IUrlShortener urlShortener,
    ILoggerFactory loggerFactory)
{
    public static string EMailSenderName => Constants.NotifyEMailSenderSysName;
    public static string TelegramSenderName => Constants.NotifyTelegramSenderSysName;

    private readonly ILogger _log = loggerFactory.CreateLogger("ASC.Notify");

    public async Task SendMsgToAdminFromNotAuthUserAsync(string email, string message, string culture)
    {
        var userMessageToAdminNotifyAction = serviceProvider.GetService<UserMessageToAdminNotifyAction>();
        userMessageToAdminNotifyAction.Init(email, message, culture);

        await studioNotifyServiceHelper.SendNoticeAsync(userMessageToAdminNotifyAction);
    }

    public async Task SendMsgToSalesAsync(string email, string userName, string message)
    {
        var salesEmail = externalResourceSettingsHelper.Common.GetDefaultRegionalFullEntry("paymentemail");

        var userMessageToSalesNotifyAction = serviceProvider.GetService<UserMessageToSalesNotifyAction>();
        userMessageToSalesNotifyAction.Init(email, userName, message);

        await studioNotifyServiceHelper.SendNoticeToAsync(userMessageToSalesNotifyAction, await studioNotifyHelper.RecipientFromEmailAsync(salesEmail, false), [EMailSenderName]);
    }

    #region User Password

    public async Task UserPasswordChangeAsync(UserInfo userInfo, bool initialPasswordAssignment)
    {
        var auditEventDate = DateTime.UtcNow;

        auditEventDate = new DateTime(
            auditEventDate.Year,
            auditEventDate.Month,
            auditEventDate.Day,
            auditEventDate.Hour,
            auditEventDate.Minute,
            auditEventDate.Second,
            0,
            DateTimeKind.Utc);

        var passwordChangeV115NotifyAction = serviceProvider.GetService<PasswordChangeV115NotifyAction>();
        await passwordChangeV115NotifyAction.Init(userInfo, auditEventDate);

        var passwordSetNotifyAction = serviceProvider.GetService<PasswordSetNotifyAction>();
        await passwordSetNotifyAction.Init(userInfo, auditEventDate);

        await studioNotifyServiceHelper.SendNoticeToAsync(initialPasswordAssignment ? passwordSetNotifyAction : passwordChangeV115NotifyAction, await studioNotifyHelper.RecipientFromEmailAsync(userInfo.Email, false), [EMailSenderName]);

        var displayUserName = userInfo.DisplayUserName(false, displayUserSettingsHelper);

        messageService.Send(MessageAction.UserSentPasswordChangeInstructions, MessageTarget.Create(userInfo.Id), auditEventDate, displayUserName);
    }

    public async Task SendUserPasswordChangedAsync(UserInfo userInfo, AuditEvent auditEvent)
    {
        var passwordChangedNotifyAction = serviceProvider.GetService<PasswordChangedNotifyAction>();
        passwordChangedNotifyAction.Init(userInfo, auditEvent);

        await studioNotifyServiceHelper.SendNoticeToAsync(passwordChangedNotifyAction, await studioNotifyHelper.RecipientFromEmailAsync(userInfo.Email, false), [EMailSenderName]);
    }

    public async Task SendSuspiciousLoginAsync(UserInfo userInfo, BaseEvent loginEvent)
    {
        var suspiciousLoginNotifyAction = serviceProvider.GetService<SuspiciousLoginNotifyAction>();
        suspiciousLoginNotifyAction.Init(userInfo, loginEvent);

        var recipient = new DirectRecipient(userInfo.Id.ToString(), null, [userInfo.Email], false);
        await studioNotifyServiceHelper.SendNoticeToAsync(suspiciousLoginNotifyAction, [recipient], [EMailSenderName, TelegramSenderName]);
    }

    #endregion

    #region User Email

    public async Task SendEmailChangeInstructionsAsync(UserInfo user, string email)
    {
        var auditEventDate = DateTime.UtcNow;

        auditEventDate = new DateTime(
            auditEventDate.Year,
            auditEventDate.Month,
            auditEventDate.Day,
            auditEventDate.Hour,
            auditEventDate.Minute,
            auditEventDate.Second,
            0,
            DateTimeKind.Utc);

        var emailChangeV115NotifyAction = serviceProvider.GetService<EmailChangeV115NotifyAction>();
        await emailChangeV115NotifyAction.Init(user, email, auditEventDate);

        await studioNotifyServiceHelper.SendNoticeToAsync(emailChangeV115NotifyAction, await studioNotifyHelper.RecipientFromEmailAsync(email, false), [EMailSenderName]);

        var displayUserName = user.DisplayUserName(false, displayUserSettingsHelper);

        messageService.Send(MessageAction.UserSentEmailChangeInstructions, MessageTarget.Create(user.Id), auditEventDate, displayUserName);
    }

    // false when the same letter already went out within the repeat period: no link is built and nothing is sent
    public async Task<bool> SendEmailActivationInstructionsAsync(UserInfo user, string email)
    {
        var activateEmailNotifyAction = serviceProvider.GetService<ActivateEmailNotifyAction>();

        // the link is bound to this account, so a profile recreated with the same address is a new letter
        var objectId = user.Id.ToString();
        await using var acceptance = await studioNotifyServiceHelper.TryAcceptAsync(activateEmailNotifyAction, objectId, AddressRecipient(email), EMailSenderName);
        if (!acceptance.Accepted)
        {
            return false;
        }

        await activateEmailNotifyAction.Init(user, email);

        await studioNotifyServiceHelper.SendNoticeToAsync(activateEmailNotifyAction, objectId, await studioNotifyHelper.RecipientFromEmailAsync(email, false), [EMailSenderName]);
        acceptance.Complete();

        return true;
    }

    // asked before the invitation link is built: refused for a repeat, which builds no link and spends no invitation;
    // the caller completes the answer once the letter is sent and disposes it, which releases it after a failure
    public async Task<NotifyAcceptance> TryAcceptEmailRoomInviteAsync(string email, string roomUniqId, EmployeeType inviteType, bool isLegacyAgent)
    {
        INotifyAction action = isLegacyAgent ? serviceProvider.GetService<SaasLegacyAgentInviteNotifyAction>() : serviceProvider.GetService<SaasRoomInviteNotifyAction>();

        return await studioNotifyServiceHelper.TryAcceptAsync(action, roomUniqId, AddressRecipient(email), EMailSenderName, inviteType.ToStringFast(), tenantManager.GetCurrentTenant().Alias);
    }

    public async Task SendEmailRoomInviteAsync(
        string email,
        string roomUniqId,
        string roomTitle,
        string confirmationUrl,
        EmployeeType inviteType,
        bool isLegacyAgent,
        string culture = null,
        bool limitation = false,
        NotifyAcceptance acceptance = null)
    {
        var saasAgentInviteNotifyAction = serviceProvider.GetService<SaasLegacyAgentInviteNotifyAction>();
        saasAgentInviteNotifyAction.Init(culture, roomTitle, confirmationUrl, inviteType);

        var saasRoomInviteNotifyAction = serviceProvider.GetService<SaasRoomInviteNotifyAction>();
        saasRoomInviteNotifyAction.Init(culture, roomTitle, confirmationUrl, inviteType);

        await studioNotifyServiceHelper.SendNoticeToAsync(isLegacyAgent ? saasAgentInviteNotifyAction : saasRoomInviteNotifyAction, roomUniqId, await studioNotifyHelper.RecipientFromEmailAsync(email, false), [EMailSenderName]);

        // the letter has left: what fails from here on must not take its acceptance back
        acceptance?.Complete();

        if (limitation)
        {
            await userInvitationLimitHelper.ReduceLimit();
        }
    }

    public async Task SendEmailRoomInviteExistingUserAsync(UserInfo user, string roomUniqId, string roomTitle, string roomUrl, bool isLegacyAgent)
    {
        var saasAgentInviteExistingUserNotifyAction = serviceProvider.GetService<SaasLegacyAgentInviteExistingUserNotifyAction>();
        saasAgentInviteExistingUserNotifyAction.Init(user, roomTitle, roomUrl);

        var saasRoomInviteExistingUserNotifyAction = serviceProvider.GetService<SaasRoomInviteExistingUserNotifyAction>();
        saasRoomInviteExistingUserNotifyAction.Init(user, roomTitle, roomUrl);

        await studioNotifyServiceHelper.SendNoticeToAsync(isLegacyAgent ? saasAgentInviteExistingUserNotifyAction : saasRoomInviteExistingUserNotifyAction, roomUniqId, [user], [EMailSenderName]);
    }

    // asked before the invitation link is built: refused for a repeat, which builds no link and spends no invitation;
    // the caller completes the answer once the letter is sent and disposes it, which releases it after a failure
    public async Task<NotifyAcceptance> TryAcceptDocSpaceInviteAsync(string email, EmployeeType inviteType)
    {
        var action = serviceProvider.GetService<SaasDocSpaceInviteNotifyAction>();

        return await studioNotifyServiceHelper.TryAcceptAsync(action, null, AddressRecipient(email), EMailSenderName, inviteType.ToStringFast(), tenantManager.GetCurrentTenant().Alias);
    }

    public async Task SendDocSpaceInviteAsync(string email, string confirmationUrl, EmployeeType inviteType, string culture = "", bool limitation = false, NotifyAcceptance acceptance = null)
    {
        var saasDocSpaceInviteNotifyAction = serviceProvider.GetService<SaasDocSpaceInviteNotifyAction>();
        saasDocSpaceInviteNotifyAction.Init(confirmationUrl, inviteType, culture);

        await studioNotifyServiceHelper.SendNoticeToAsync(saasDocSpaceInviteNotifyAction, await studioNotifyHelper.RecipientFromEmailAsync(email, false), [EMailSenderName]);

        // the letter has left: what fails from here on must not take its acceptance back
        acceptance?.Complete();

        if (limitation)
        {
            await userInvitationLimitHelper.ReduceLimit();
        }
    }

    public async Task SendDocSpaceRegistration(string email, string confirmationUrl, string culture = "", bool limitation = false)
    {
        var saasDocSpaceRegistrationNotifyAction = serviceProvider.GetService<SaasDocSpaceRegistrationNotifyAction>();
        saasDocSpaceRegistrationNotifyAction.Init(confirmationUrl, culture);

        await studioNotifyServiceHelper.SendNoticeToAsync(saasDocSpaceRegistrationNotifyAction, await studioNotifyHelper.RecipientFromEmailAsync(email, false), [EMailSenderName]);

        if (limitation)
        {
            await userInvitationLimitHelper.ReduceLimit();
        }
    }

    #endregion

    public async Task SendMsgMobilePhoneChangeAsync(UserInfo userInfo)
    {
        var phoneChangeNotifyAction = serviceProvider.GetService<PhoneChangeNotifyAction>();
        await phoneChangeNotifyAction.Init(userInfo);

        await studioNotifyServiceHelper.SendNoticeToAsync(phoneChangeNotifyAction, await studioNotifyHelper.RecipientFromEmailAsync(userInfo.Email, false), [EMailSenderName]);
    }

    public async Task SendMsgTfaResetAsync(UserInfo userInfo)
    {
        var tfaChangeNotifyAction = serviceProvider.GetService<TfaChangeNotifyAction>();
        tfaChangeNotifyAction.Init(userInfo);

        await studioNotifyServiceHelper.SendNoticeToAsync(tfaChangeNotifyAction, await studioNotifyHelper.RecipientFromEmailAsync(userInfo.Email, false), [EMailSenderName]);
    }

    public async ValueTask UserHasJoinAsync()
    {
        var userHasJoinNotifyAction = serviceProvider.GetService<UserHasJoinNotifyAction>();

        await studioNotifyServiceHelper.SendNoticeAsync(userHasJoinNotifyAction);
    }

    public async Task SendJoinMsgAsync(string email, EmployeeType emplType, string culture, bool limitation = false)
    {
        var joinUsersNotifyAction = serviceProvider.GetService<JoinUsersNotifyAction>();
        await joinUsersNotifyAction.Init(email, emplType, culture);

        await studioNotifyServiceHelper.SendNoticeToAsync(joinUsersNotifyAction, await studioNotifyHelper.RecipientFromEmailAsync(email, false), [EMailSenderName]);

        if (limitation)
        {
            await userInvitationLimitHelper.ReduceLimit();
        }
    }

    public async Task UserInfoAddedAfterInviteAsync(UserInfo newUserInfo)
    {
        if (!userManager.UserExists(newUserInfo))
        {
            return;
        }

        INotifyAction notifyAction;

        if (tenantExtra.Enterprise)
        {
            var enterpriseUserWelcomeV1NotifyAction = serviceProvider.GetService<EnterpriseUserWelcomeV1NotifyAction>();
            enterpriseUserWelcomeV1NotifyAction.Init(newUserInfo);

            var enterpriseWhitelabelUserWelcomeCustomModeV1NotifyAction = serviceProvider.GetService<EnterpriseWhitelabelUserWelcomeCustomModeV1NotifyAction>();
            enterpriseWhitelabelUserWelcomeCustomModeV1NotifyAction.Init(newUserInfo);

            var enterpriseWhitelabelUserWelcomeV1NotifyAction = serviceProvider.GetService<EnterpriseWhitelabelUserWelcomeV1NotifyAction>();
            enterpriseWhitelabelUserWelcomeV1NotifyAction.Init(newUserInfo);

            var defaultRebranding = await MailWhiteLabelSettings.IsDefaultAsync(settingsManager);
            notifyAction = defaultRebranding
                               ? enterpriseUserWelcomeV1NotifyAction
                                   : coreBaseSettings.CustomMode
                                     ? enterpriseWhitelabelUserWelcomeCustomModeV1NotifyAction
                                     : enterpriseWhitelabelUserWelcomeV1NotifyAction;
        }
        else if (tenantExtra.Opensource)
        {
            var opensourceUserWelcomeV1NotifyAction = serviceProvider.GetService<OpensourceUserWelcomeV1NotifyAction>();
            opensourceUserWelcomeV1NotifyAction.Init(newUserInfo);

            notifyAction = opensourceUserWelcomeV1NotifyAction;
        }
        else
        {
            var saasUserWelcomeV1NotifyAction = serviceProvider.GetService<SaasUserWelcomeV1NotifyAction>();
            saasUserWelcomeV1NotifyAction.Init(newUserInfo);

            notifyAction = saasUserWelcomeV1NotifyAction;
        }

        await studioNotifyServiceHelper.SendNoticeToAsync(notifyAction, await studioNotifyHelper.RecipientFromEmailAsync(newUserInfo.Email, false), [EMailSenderName]);
    }

    public async Task GuestInfoAddedAfterInviteAsync(UserInfo newUserInfo)
    {
        if (!userManager.UserExists(newUserInfo))
        {
            return;
        }

        INotifyAction notifyAction;

        if (tenantExtra.Enterprise)
        {
            var enterpriseGuestWelcomeV1NotifyAction = serviceProvider.GetService<EnterpriseGuestWelcomeV1NotifyAction>();
            enterpriseGuestWelcomeV1NotifyAction.Init(newUserInfo);

            var enterpriseWhitelabelGuestWelcomeV1NotifyAction = serviceProvider.GetService<EnterpriseWhitelabelGuestWelcomeV1NotifyAction>();
            enterpriseWhitelabelGuestWelcomeV1NotifyAction.Init(newUserInfo);

            var defaultRebranding = await MailWhiteLabelSettings.IsDefaultAsync(settingsManager);
            notifyAction = defaultRebranding ? enterpriseGuestWelcomeV1NotifyAction : enterpriseWhitelabelGuestWelcomeV1NotifyAction;
        }
        else if (tenantExtra.Opensource)
        {
            var opensourceGuestWelcomeV1NotifyAction = serviceProvider.GetService<OpensourceGuestWelcomeV1NotifyAction>();
            opensourceGuestWelcomeV1NotifyAction.Init(newUserInfo);

            notifyAction = opensourceGuestWelcomeV1NotifyAction;
        }
        else
        {
            var saasGuestWelcomeV1NotifyAction = serviceProvider.GetService<SaasGuestWelcomeV1NotifyAction>();
            saasGuestWelcomeV1NotifyAction.Init(newUserInfo);

            notifyAction = saasGuestWelcomeV1NotifyAction;
        }

        await studioNotifyServiceHelper.SendNoticeToAsync(notifyAction, await studioNotifyHelper.RecipientFromEmailAsync(newUserInfo.Email, false), [EMailSenderName]);
    }

    public async Task UserInfoActivationAsync(UserInfo newUserInfo)
    {
        if (newUserInfo.IsActive)
        {
            throw new ArgumentException("User is already activated!");
        }

        INotifyAction notifyAction;

        if (tenantExtra.Enterprise)
        {
            var enterpriseUserActivationV1NotifyAction = serviceProvider.GetService<EnterpriseUserActivationV1NotifyAction>();
            await enterpriseUserActivationV1NotifyAction.Init(newUserInfo);

            var enterpriseWhitelabelUserActivationV1NotifyAction = serviceProvider.GetService<EnterpriseWhitelabelUserActivationV1NotifyAction>();
            await enterpriseWhitelabelUserActivationV1NotifyAction.Init(newUserInfo);

            var defaultRebranding = await MailWhiteLabelSettings.IsDefaultAsync(settingsManager);
            notifyAction = defaultRebranding ? enterpriseUserActivationV1NotifyAction : enterpriseWhitelabelUserActivationV1NotifyAction;
        }
        else if (tenantExtra.Opensource)
        {
            var opensourceUserActivationV1NotifyAction = serviceProvider.GetService<OpensourceUserActivationV1NotifyAction>();
            await opensourceUserActivationV1NotifyAction.Init(newUserInfo);
            notifyAction = opensourceUserActivationV1NotifyAction;
        }
        else
        {
            var saasUserActivationV1NotifyAction = serviceProvider.GetService<SaasUserActivationV1NotifyAction>();
            await saasUserActivationV1NotifyAction.Init(newUserInfo);
            notifyAction = saasUserActivationV1NotifyAction;
        }

        await studioNotifyServiceHelper.SendNoticeToAsync(notifyAction, await studioNotifyHelper.RecipientFromEmailAsync(newUserInfo.Email, false), [EMailSenderName]);
    }

    public async Task GuestInfoActivationAsync(UserInfo newUserInfo)
    {
        if (newUserInfo.IsActive)
        {
            throw new ArgumentException("User is already activated!");
        }

        INotifyAction notifyAction;

        if (tenantExtra.Enterprise)
        {
            var enterpriseGuestActivationV10NotifyAction = serviceProvider.GetService<EnterpriseGuestActivationV10NotifyAction>();
            await enterpriseGuestActivationV10NotifyAction.Init(newUserInfo);

            var enterpriseWhitelabelGuestActivationV10NotifyAction = serviceProvider.GetService<EnterpriseWhitelabelGuestActivationV10NotifyAction>();
            await enterpriseWhitelabelGuestActivationV10NotifyAction.Init(newUserInfo);

            var defaultRebranding = await MailWhiteLabelSettings.IsDefaultAsync(settingsManager);
            notifyAction = defaultRebranding ? enterpriseGuestActivationV10NotifyAction : enterpriseWhitelabelGuestActivationV10NotifyAction;
        }
        else if (tenantExtra.Opensource)
        {
            var opensourceGuestActivationV11NotifyAction = serviceProvider.GetService<OpensourceGuestActivationV11NotifyAction>();
            await opensourceGuestActivationV11NotifyAction.Init(newUserInfo);
            notifyAction = opensourceGuestActivationV11NotifyAction;
        }
        else
        {
            var saasGuestActivationV115NotifyAction = serviceProvider.GetService<SaasGuestActivationV115NotifyAction>();
            await saasGuestActivationV115NotifyAction.Init(newUserInfo);
            notifyAction = saasGuestActivationV115NotifyAction;
        }

        await studioNotifyServiceHelper.SendNoticeToAsync(notifyAction, await studioNotifyHelper.RecipientFromEmailAsync(newUserInfo.Email, false), [EMailSenderName]);
    }

    // false when the same letter already went out within the repeat period: no link is built and nothing is sent
    public async Task<bool> SendMsgProfileDeletionAsync(UserInfo user)
    {
        var profileDeleteNotifyAction = serviceProvider.GetService<ProfileDeleteNotifyAction>();

        // the link is bound to this account, so a profile recreated with the same address is a new letter
        var objectId = user.Id.ToString();
        await using var acceptance = await studioNotifyServiceHelper.TryAcceptAsync(profileDeleteNotifyAction, objectId, AddressRecipient(user.Email), EMailSenderName, user.Email);
        if (!acceptance.Accepted)
        {
            return false;
        }

        await profileDeleteNotifyAction.Init(user);

        await studioNotifyServiceHelper.SendNoticeToAsync(profileDeleteNotifyAction, objectId, await studioNotifyHelper.RecipientFromEmailAsync(user.Email, false), [EMailSenderName]);
        acceptance.Complete();

        return true;
    }

    public async Task SendMsgProfileHasDeletedItselfAsync(UserInfo user)
    {
        var recipients = await userManager.GetUsersByGroupAsync(ASC.Core.Users.Constants.GroupAdmin.ID);

        foreach (var recipient in recipients)
        {
            var culture = GetCulture(recipient);

            var profileHasDeletedItselfNotifyAction = serviceProvider.GetService<ProfileHasDeletedItselfNotifyAction>();
            await profileHasDeletedItselfNotifyAction.Init(user, culture.Name);

            await studioNotifyServiceHelper.SendNoticeToAsync(profileHasDeletedItselfNotifyAction, [recipient], [EMailSenderName]);
        }
    }

    public async Task SendMsgReassignsCompletedAsync(Guid recipientId, UserInfo fromUser, UserInfo toUser)
    {
        var reassignsCompletedNotifyAction = serviceProvider.GetService<ReassignsCompletedNotifyAction>();
        await reassignsCompletedNotifyAction.Init(recipientId, fromUser, toUser);

        await studioNotifyServiceHelper.SendNoticeToAsync(reassignsCompletedNotifyAction, [await studioNotifyHelper.ToRecipientAsync(recipientId)], [EMailSenderName]);
    }

    public async Task SendMsgReassignsFailedAsync(Guid recipientId, UserInfo fromUser, UserInfo toUser, string message)
    {
        var reassignsFailedNotifyAction = serviceProvider.GetService<ReassignsFailedNotifyAction>();
        await reassignsFailedNotifyAction.Init(recipientId, fromUser, toUser, message);

        await studioNotifyServiceHelper.SendNoticeToAsync(reassignsFailedNotifyAction, [await studioNotifyHelper.ToRecipientAsync(recipientId)], [EMailSenderName]);
    }

    public async Task SendMsgRemoveUserDataCompletedAsync(Guid recipientId, UserInfo user, string fromUserName, long docsSpace, long crmSpace, long mailSpace, long talkSpace)
    {
        var removeUserDataCompletedNotifyAction = serviceProvider.GetService<RemoveUserDataCompletedNotifyAction>();
        await removeUserDataCompletedNotifyAction.Init(recipientId, user, fromUserName, docsSpace, crmSpace, mailSpace, talkSpace);

        var removeUserDataCompletedCustomModeNotifyAction = serviceProvider.GetService<RemoveUserDataCompletedCustomModeNotifyAction>();
        await removeUserDataCompletedCustomModeNotifyAction.Init(recipientId, user, fromUserName, docsSpace, crmSpace, mailSpace, talkSpace);

        await studioNotifyServiceHelper.SendNoticeToAsync(
            coreBaseSettings.CustomMode ? removeUserDataCompletedCustomModeNotifyAction : removeUserDataCompletedNotifyAction,
            [await studioNotifyHelper.ToRecipientAsync(recipientId)],
            [EMailSenderName]);
    }

    public async Task SendMsgRemoveUserDataFailedAsync(Guid recipientId, UserInfo user, string fromUserName, string message)
    {
        var removeUserDataFailedNotifyAction = serviceProvider.GetService<RemoveUserDataFailedNotifyAction>();
        await removeUserDataFailedNotifyAction.Init(recipientId, user, fromUserName, message);

        await studioNotifyServiceHelper.SendNoticeToAsync(removeUserDataFailedNotifyAction, [await studioNotifyHelper.ToRecipientAsync(recipientId)], [EMailSenderName]);
    }

    public async Task SendAdminWelcomeAsync(UserInfo newUserInfo)
    {
        if (!userManager.UserExists(newUserInfo))
        {
            return;
        }

        if (!newUserInfo.IsActive)
        {
            throw new ArgumentException("User is not activated yet!");
        }

        if (!tenantExtra.Saas)
        {
            return;
        }

        var saasAdminWelcomeV1NotifyAction = serviceProvider.GetService<SaasAdminWelcomeV1NotifyAction>();
        saasAdminWelcomeV1NotifyAction.Init(newUserInfo);

        await studioNotifyServiceHelper.SendNoticeToAsync(saasAdminWelcomeV1NotifyAction, await studioNotifyHelper.RecipientFromEmailAsync(newUserInfo.Email, false), [EMailSenderName]);
    }

    public async Task SendMsgUserTypeChangedAsync(UserInfo u, EmployeeType type, string userType)
    {
        try
        {
            var userTypeChangedNotifyAction = serviceProvider.GetService<UserTypeChangedNotifyAction>();
            userTypeChangedNotifyAction.Init(u, type, userType);

            await studioNotifyServiceHelper.SendNoticeToAsync(userTypeChangedNotifyAction, [u], [EMailSenderName]);
        }
        catch (Exception error)
        {
            _log.ErrorSendCongratulations(error);
        }
    }

    // accessLevel is the role as the server names it, not its localized text: it tells repeated letters apart
    public async Task SendMsgUserRoleChangedAsync(UserInfo u, string roomUniqId, string roomTitle, string roomUrl, string accessLevel, string userRole, bool isLegacyAgent = false)
    {
        try
        {
            var userAgentRoleChangedNotifyAction = serviceProvider.GetService<UserLegacyAgentRoleChangedNotifyAction>();
            userAgentRoleChangedNotifyAction.Init(u, roomTitle, roomUrl, accessLevel, userRole);

            var userRoleChangedNotifyAction = serviceProvider.GetService<UserRoleChangedNotifyAction>();
            userRoleChangedNotifyAction.Init(u, roomTitle, roomUrl, accessLevel, userRole);

            await studioNotifyServiceHelper.SendNoticeToAsync(isLegacyAgent ? userAgentRoleChangedNotifyAction : userRoleChangedNotifyAction, roomUniqId, [u], [EMailSenderName]);
        }
        catch (Exception error)
        {
            _log.ErrorSendCongratulations(error);
        }
    }

    #region Portal Deactivation & Deletion

    // asked before the links are built: refused for a repeat, which builds no links and records nothing; the caller
    // completes the answer once the letter is sent and disposes it, which releases it after a failure
    public async Task<NotifyAcceptance> TryAcceptPortalDeactivationAsync(Tenant t)
    {
        var owner = await userManager.GetUsersAsync(t.OwnerId);
        var action = serviceProvider.GetService<PortalDeactivateNotifyAction>();

        return await studioNotifyServiceHelper.TryAcceptAsync(action, null, owner, EMailSenderName, owner.Email);
    }

    // asked before the link is built: refused for a repeat, which builds no link; the caller completes the answer once
    // the letter is sent and disposes it, which releases it after a failure
    public async Task<NotifyAcceptance> TryAcceptPortalDeletionAsync(Tenant t, bool checkActivation = true)
    {
        var owner = await userManager.GetUsersAsync(t.OwnerId);
        var action = serviceProvider.GetService<PortalDeleteNotifyAction>();

        return await studioNotifyServiceHelper.TryAcceptAsync(action, null, checkActivation ? owner : AddressRecipient(owner.Email), EMailSenderName, owner.Email);
    }

    public async Task SendMsgPortalDeactivationAsync(Tenant t, string deactivateUrl, string activateUrl)
    {
        var u = await userManager.GetUsersAsync(t.OwnerId);

        var portalDeactivateNotifyAction = serviceProvider.GetService<PortalDeactivateNotifyAction>();
        portalDeactivateNotifyAction.Init(u, deactivateUrl, activateUrl);

        await studioNotifyServiceHelper.SendNoticeToAsync(portalDeactivateNotifyAction, [u], [EMailSenderName]);
    }

    public async Task SendMsgPortalDeletionAsync(Tenant t, string url, bool showAutoRenewText, bool checkActivation = true)
    {
        var u = await userManager.GetUsersAsync(t.OwnerId);

        var recipient = checkActivation ? [u] : await studioNotifyHelper.RecipientFromEmailAsync(u.Email, false);

        var portalDeleteNotifyAction = serviceProvider.GetService<PortalDeleteNotifyAction>();
        portalDeleteNotifyAction.Init(u, url, showAutoRenewText);

        await studioNotifyServiceHelper.SendNoticeToAsync(portalDeleteNotifyAction, recipient, [EMailSenderName]);
    }

    public async Task SendMsgPortalDeletionSuccessAsync(UserInfo owner, string url)
    {
        var portalDeleteSuccessV1NotifyAction = serviceProvider.GetService<PortalDeleteSuccessV1NotifyAction>();
        portalDeleteSuccessV1NotifyAction.Init(owner, url);

        await studioNotifyServiceHelper.SendNoticeToAsync(portalDeleteSuccessV1NotifyAction, [owner], [EMailSenderName]);
    }

    /// <summary>
    /// Tells support that the retention policy has blocked a portal that has paid or still has money on its
    /// wallet, so a manager can step in before the deletion date. Nothing is
    /// sent when the installation has no support address.
    /// </summary>
    public async Task SendMsgPortalBlockedToSupportAsync(string tenantDomain, UserInfo owner, PortalRetentionCategory category, DateTime deleteOn)
    {
        var email = commonLinkUtility.GetSupportEmail();
        if (string.IsNullOrEmpty(email))
        {
            return;
        }

        var action = serviceProvider.GetService<PortalRetentionBlockedToSupportNotifyAction>();
        action.Init(owner, tenantDomain, category, deleteOn);

        await studioNotifyServiceHelper.SendNoticeToAsync(action, await studioNotifyHelper.RecipientFromEmailAsync(email, false), [EMailSenderName]);
    }

    public async Task SendMsgPaidPortalDeletedToSupportAsync(string tenantDomain, UserInfo owner, CustomerInfo customerInfo)
    {
        var email = commonLinkUtility.GetSupportEmail();
        if (string.IsNullOrEmpty(email))
        {
            return;
        }

        var portalDeletedToSupportNotifyAction = serviceProvider.GetService<PortalDeletedToSupportNotifyAction>();
        portalDeletedToSupportNotifyAction.Init(owner, tenantDomain, customerInfo);

        await studioNotifyServiceHelper.SendNoticeToAsync(portalDeletedToSupportNotifyAction, await studioNotifyHelper.RecipientFromEmailAsync(email, false), [EMailSenderName]);
    }

    #endregion

    public async Task SendMsgConfirmChangeOwnerAsync(UserInfo owner, UserInfo newOwner, string confirmOwnerUpdateUrl)
    {
        var confirmOwnerChangeNotifyAction = serviceProvider.GetService<ConfirmOwnerChangeNotifyAction>();
        confirmOwnerChangeNotifyAction.Init(owner, newOwner, confirmOwnerUpdateUrl);

        await studioNotifyServiceHelper.SendNoticeToAsync(confirmOwnerChangeNotifyAction, [owner], [EMailSenderName]);
    }

    public async Task SendCongratulationsAsync(UserInfo u)
    {
        try
        {
            INotifyAction notifyAction;
            DateTime? auditPasswordChangeEventDate = null;

            if (tenantExtra.Enterprise)
            {
                var enterpriseAdminActivationV1NotifyAction = serviceProvider.GetService<EnterpriseAdminActivationV1NotifyAction>();
                await enterpriseAdminActivationV1NotifyAction.Init(u);

                var enterpriseWhitelabelAdminActivationV1NotifyAction = serviceProvider.GetService<EnterpriseWhitelabelAdminActivationV1NotifyAction>();
                await enterpriseWhitelabelAdminActivationV1NotifyAction.Init(u);

                var defaultRebranding = await MailWhiteLabelSettings.IsDefaultAsync(settingsManager);
                notifyAction = defaultRebranding ? enterpriseAdminActivationV1NotifyAction : enterpriseWhitelabelAdminActivationV1NotifyAction;
            }
            else if (tenantExtra.Opensource)
            {
                var opensourceAdminActivationV1NotifyAction = serviceProvider.GetService<OpensourceAdminActivationV1NotifyAction>();
                await opensourceAdminActivationV1NotifyAction.Init(u);
                notifyAction = opensourceAdminActivationV1NotifyAction;
            }
            else
            {
                if (u.ActivationStatus == EmployeeActivationStatus.Activated)
                {
                    var now = DateTime.UtcNow;
                    auditPasswordChangeEventDate = new DateTime(
                        now.Year,
                        now.Month,
                        now.Day,
                        now.Hour,
                        now.Minute,
                        now.Second,
                        0,
                        DateTimeKind.Utc);
                }

                var saasAdminActivationV1NotifyAction = serviceProvider.GetService<SaasAdminActivationV1NotifyAction>();
                await saasAdminActivationV1NotifyAction.Init(u, auditPasswordChangeEventDate);
                notifyAction = saasAdminActivationV1NotifyAction;
            }

            if (u.ActivationStatus != EmployeeActivationStatus.Activated)
            {
                await settingsManager.SaveAsync(new FirstEmailConfirmSettings { IsFirst = true });
            }

            var recipient = await studioNotifyHelper.RecipientFromEmailAsync(u.Email, false);
            await studioNotifyServiceHelper.SendNoticeToAsync(notifyAction, recipient, [EMailSenderName]);

            if (auditPasswordChangeEventDate.HasValue)
            {
                var displayUserName = u.DisplayUserName(false, displayUserSettingsHelper);
                messageService.Send(MessageAction.UserSentPasswordChangeInstructions, MessageTarget.Create(u.Id),
                    auditPasswordChangeEventDate, displayUserName);
            }
        }
        catch (Exception error)
        {
            _log.ErrorSendCongratulations(error);
        }
    }

    #region Migration Portal

    public async Task PortalRenameNotifyAsync(Tenant tenant, string oldVirtualRootPath, string oldAlias)
    {
        var users = (await userManager.GetUsersAsync())
                .Where(u => u.ActivationStatus.HasFlag(EmployeeActivationStatus.Activated));

        try
        {
            tenantManager.SetCurrentTenant(tenant);

            foreach (var u in users)
            {
                var culture = string.IsNullOrEmpty(u.CultureName) ? tenant.GetCulture() : u.GetCulture();
                CultureInfo.CurrentCulture = culture;
                CultureInfo.CurrentUICulture = culture;

                var portalRenameNotifyAction = serviceProvider.GetService<PortalRenameNotifyAction>();
                portalRenameNotifyAction.Init(u, oldVirtualRootPath);

                await studioNotifyServiceHelper.SendNoticeToAsync(
                    portalRenameNotifyAction,
                    [await studioNotifyHelper.ToRecipientAsync(u.Id)],
                    [EMailSenderName],
                    commonLinkUtility.GetFullAbsolutePath("").Replace(oldAlias, tenant.Alias));
            }
        }
        catch (Exception ex)
        {
            _log.ErrorPortalRenameNotify(ex);
        }
    }

    #endregion

    #region Helpers



    private async Task<string> GenerateActivationConfirmUrlAsync(UserInfo user)
    {
        var confirmUrl = commonLinkUtility.GetConfirmationEmailUrl(user.Email, ConfirmType.Activation, user.Id, user.Id);

        return await urlShortener.GetShortenLinkAsync(confirmUrl + $"&firstname={HttpUtility.UrlEncode(user.FirstName)}&lastname={HttpUtility.UrlEncode(user.LastName)}");
    }


    public async Task SendRegDataAsync(UserInfo u)
    {
        try
        {
            if (!tenantExtra.Saas || !coreBaseSettings.CustomMode)
            {
                return;
            }

            var salesEmail = externalResourceSettingsHelper.Common.GetDefaultRegionalFullEntry("paymentemail");

            if (string.IsNullOrEmpty(salesEmail))
            {
                return;
            }

            var recipient = new DirectRecipient(salesEmail, null, [salesEmail], false);

            var saasCustomModeRegDataNotifyAction = serviceProvider.GetService<SaasCustomModeRegDataNotifyAction>();
            saasCustomModeRegDataNotifyAction.Init(u);

            await studioNotifyServiceHelper.SendNoticeToAsync(saasCustomModeRegDataNotifyAction, [recipient], [EMailSenderName]);
        }
        catch (Exception error)
        {
            _log.ErrorSendRegData(error);
        }
    }

    #endregion

    #region Storage encryption

    public async Task SendStorageEncryptionStartAsync(string serverRootPath)
    {
        var storageEncryptionStartNotifyAction = serviceProvider.GetService<StorageEncryptionStartNotifyAction>();

        var users = (await userManager.GetUsersAsync()).Where(u => u.ActivationStatus.HasFlag(EmployeeActivationStatus.Activated));

        foreach (var u in users)
        {
            storageEncryptionStartNotifyAction.Init(u, serverRootPath);

            await studioNotifyServiceHelper.SendNoticeToAsync(storageEncryptionStartNotifyAction, [await studioNotifyHelper.ToRecipientAsync(u.Id)], [EMailSenderName]);
        }
    }

    public async Task SendStorageEncryptionSuccessAsync(string serverRootPath)
    {
        var storageEncryptionSuccessNotifyAction = serviceProvider.GetService<StorageEncryptionSuccessNotifyAction>();

        var users = (await userManager.GetUsersAsync()).Where(u => u.ActivationStatus.HasFlag(EmployeeActivationStatus.Activated));

        foreach (var u in users)
        {
            storageEncryptionSuccessNotifyAction.Init(u, serverRootPath);

            await studioNotifyServiceHelper.SendNoticeToAsync(storageEncryptionSuccessNotifyAction, [await studioNotifyHelper.ToRecipientAsync(u.Id)], [EMailSenderName]);
        }
    }

    public async Task SendStorageEncryptionErrorAsync(string serverRootPath)
    {
        var storageEncryptionErrorNotifyAction = serviceProvider.GetService<StorageEncryptionErrorNotifyAction>();

        var users = await userManager.GetUsersByGroupAsync(ASC.Core.Users.Constants.GroupAdmin.ID);

        foreach (var u in users)
        {
            storageEncryptionErrorNotifyAction.Init(u, serverRootPath);

            await studioNotifyServiceHelper.SendNoticeToAsync(
                storageEncryptionErrorNotifyAction,
                [await studioNotifyHelper.ToRecipientAsync(u.Id)],
                [EMailSenderName]);
        }
    }

    public async Task SendStorageDecryptionStartAsync(string serverRootPath)
    {
        var storageDecryptionStartNotifyAction = serviceProvider.GetService<StorageDecryptionStartNotifyAction>();

        var users = (await userManager.GetUsersAsync()).Where(u => u.ActivationStatus.HasFlag(EmployeeActivationStatus.Activated));

        foreach (var u in users)
        {
            storageDecryptionStartNotifyAction.Init(u, serverRootPath);

            await studioNotifyServiceHelper.SendNoticeToAsync(
                storageDecryptionStartNotifyAction,
                [await studioNotifyHelper.ToRecipientAsync(u.Id)],
                [EMailSenderName]);
        }
    }

    public async Task SendStorageDecryptionSuccessAsync(string serverRootPath)
    {
        var storageDecryptionSuccessNotifyAction = serviceProvider.GetService<StorageDecryptionSuccessNotifyAction>();

        var users = (await userManager.GetUsersAsync()).Where(u => u.ActivationStatus.HasFlag(EmployeeActivationStatus.Activated));

        foreach (var u in users)
        {
            storageDecryptionSuccessNotifyAction.Init(u, serverRootPath);

            await studioNotifyServiceHelper.SendNoticeToAsync(
                storageDecryptionSuccessNotifyAction,
                [await studioNotifyHelper.ToRecipientAsync(u.Id)],
                [EMailSenderName]);
        }
    }

    public async Task SendStorageDecryptionErrorAsync(string serverRootPath)
    {
        var storageDecryptionErrorNotifyAction = serviceProvider.GetService<StorageDecryptionErrorNotifyAction>();

        var users = await userManager.GetUsersByGroupAsync(ASC.Core.Users.Constants.GroupAdmin.ID);

        foreach (var u in users)
        {
            storageDecryptionErrorNotifyAction.Init(u, serverRootPath);
            await studioNotifyServiceHelper.SendNoticeToAsync(
                storageDecryptionErrorNotifyAction,
                [await studioNotifyHelper.ToRecipientAsync(u.Id)],
                [EMailSenderName]);
        }
    }

    #endregion


    #region Zoom

    public async Task SendZoomWelcomeAsync(UserInfo u, string portalUrl = null)
    {
        try
        {
            var zoomWelcomeNotifyAction = serviceProvider.GetService<ZoomWelcomeNotifyAction>();
            zoomWelcomeNotifyAction.Init(u);

            await studioNotifyServiceHelper.SendNoticeToAsync(
                zoomWelcomeNotifyAction,
                await studioNotifyHelper.RecipientFromEmailAsync(u.Email, false),
                [EMailSenderName],
                portalUrl ?? commonLinkUtility.GetFullAbsolutePath(""));
        }
        catch (Exception error)
        {
            _log.ErrorSendCongratulations(error);
        }
    }

    #endregion


    #region Wallet

    public async Task SendTopUpWalletErrorAsync(UserInfo payer, UserInfo owner)
    {
        var users = new[] { payer, owner }
            .Where(user => user != null && !string.IsNullOrEmpty(user.Email))
            .DistinctBy(user => user.Email);

        var topUpWalletErrorNotifyAction = serviceProvider.GetService<TopUpWalletErrorNotifyAction>();

        foreach (var user in users)
        {
            topUpWalletErrorNotifyAction.Init(user);

            var recipient = new DirectRecipient(user.Id.ToString(), null, [user.Email], false);
            await studioNotifyServiceHelper.SendNoticeToAsync(topUpWalletErrorNotifyAction, [recipient], [EMailSenderName, TelegramSenderName]);
        }
    }

    public async Task SendWalletAutoTopUpUnavailableAsync(UserInfo payer, UserInfo owner)
    {
        var users = new[] { payer, owner }
            .Where(user => user != null && !string.IsNullOrEmpty(user.Email))
            .DistinctBy(user => user.Email);

        var walletAutoTopUpUnavailableNotifyAction = serviceProvider.GetService<WalletAutoTopUpUnavailableNotifyAction>();

        foreach (var user in users)
        {
            walletAutoTopUpUnavailableNotifyAction.Init(user);

            var recipient = new DirectRecipient(user.Id.ToString(), null, [user.Email], false);
            await studioNotifyServiceHelper.SendNoticeToAsync(walletAutoTopUpUnavailableNotifyAction, [recipient], [EMailSenderName, TelegramSenderName]);
        }
    }

    public async Task SendLowWalletBalanceAsync(UserInfo payer, UserInfo owner)
    {
        var users = new[] { payer, owner }
            .Where(user => user != null && !string.IsNullOrEmpty(user.Email))
            .DistinctBy(user => user.Email);

        var lowWalletBalanceNotifyAction = serviceProvider.GetService<LowWalletBalanceNotifyAction>();

        foreach (var user in users)
        {
            lowWalletBalanceNotifyAction.Init(user);

            var recipient = new DirectRecipient(user.Id.ToString(), null, [user.Email], false);
            await studioNotifyServiceHelper.SendNoticeToAsync(lowWalletBalanceNotifyAction, [recipient], [EMailSenderName, TelegramSenderName]);
        }
    }

    public async Task SendRenewSubscriptionErrorAsync(UserInfo payer, UserInfo owner, string serviceName, int quantity)
    {
        var users = new[] { payer, owner }
            .Where(user => user != null && !string.IsNullOrEmpty(user.Email))
            .DistinctBy(user => user.Email);

        var renewSubscriptionErrorNotifyAction = serviceProvider.GetService<RenewSubscriptionErrorNotifyAction>();

        foreach (var user in users)
        {
            renewSubscriptionErrorNotifyAction.Init(user, serviceName, quantity);

            var recipient = new DirectRecipient(user.Id.ToString(), null, [user.Email], false);
            await studioNotifyServiceHelper.SendNoticeToAsync(renewSubscriptionErrorNotifyAction, [recipient], [EMailSenderName, TelegramSenderName]);
        }
    }

    #endregion



    #region API Keys

    public async Task SendApiKeyExpiredAsync(UserInfo userInfo, string keyName)
    {
        var apiKeyExpiredNotifyAction = serviceProvider.GetService<ApiKeyExpiredNotifyAction>();
        apiKeyExpiredNotifyAction.Init(userInfo, keyName);

        await studioNotifyServiceHelper.SendNoticeToAsync(apiKeyExpiredNotifyAction, [userInfo], [EMailSenderName]);
    }

    #endregion

    private CultureInfo GetCulture(UserInfo user)
    {
        CultureInfo culture = null;

        if (user != null && !string.IsNullOrEmpty(user.CultureName))
        {
            culture = user.GetCulture();
        }

        return culture ?? tenantManager.GetCurrentTenant(false)?.GetCulture() ?? CultureInfo.CurrentUICulture;
    }

    // the recipient RecipientFromEmailAsync makes of an address, built without counting a letter against the spam
    // limit of a free portal: asking whether a letter is a repeat sends nothing
    private static DirectRecipient AddressRecipient(string email)
    {
        var address = StudioNotifyHelper.RecipientAddress(email);

        return new DirectRecipient(address, null, [address], false);
    }
}
