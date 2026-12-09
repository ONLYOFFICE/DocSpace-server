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

namespace ASC.Web.Studio.Core.Notify;

[Scope]
public sealed class PortalDeactivateNotifyAction(StudioNotifyHelper studioNotifyHelper, DisplayUserSettingsHelper displayUserSettingsHelper, TenantManager tenantManager) : NotifyAction(tenantManager)
{
    public override string ID => "portal_deactivate";

    // a caller can repeat POST portal/suspend at will
    public override bool SuppressRepeats => true;

    // the links are valid only while the owner still has the address they were made for, so a request after an
    // email change is a new letter; the address goes in as stored, since the check compares it the way the database
    // does, which tells case apart on PostgreSQL
    public override string[] DeduplicationTags => [CommonTags.LinkAddress];

    public override List<Pattern> Patterns
    {
        get =>
        [
            new EmailPattern(() => WebstudioNotifyPatternResource.subject_portal_deactivate, () => WebstudioNotifyPatternResource.pattern_portal_deactivate),
            new TelegramPattern(() => WebstudioNotifyPatternResource.pattern_portal_deactivate_tg)
        ];
    }

    public void Init(UserInfo user, string deactivateUrl, string activateUrl)
    {
        var culture = GetCulture(user);
        var orangeButtonText = WebstudioNotifyPatternResource.ResourceManager.GetString("ButtonDeactivatePortal", culture);
        var bestRegardsTxt = WebstudioNotifyPatternResource.ResourceManager.GetString("BestRegardsText", culture);

        Tags =
        [
            new TagValue(CommonTags.LinkAddress, user.Email),
            new TagValue(CommonTags.ActivateUrl, activateUrl),
            TagValues.OrangeButton(orangeButtonText, deactivateUrl),
            TagValues.TrulyYours(studioNotifyHelper, bestRegardsTxt),
            new TagValue(CommonTags.OwnerName, user.DisplayUserName(displayUserSettingsHelper))
        ];
    }
}

[Scope]
public sealed class PortalDeleteNotifyAction(StudioNotifyHelper studioNotifyHelper, DisplayUserSettingsHelper displayUserSettingsHelper, TenantManager tenantManager) : NotifyAction(tenantManager)
{
    public override string ID => "portal_delete";

    // a caller can repeat POST portal/delete at will
    public override bool SuppressRepeats => true;

    // the link is valid only while the owner still has the address it was made for, so a request after an email
    // change is a new letter; the address goes in as stored, since the check compares it the way the database does,
    // which tells case apart on PostgreSQL
    public override string[] DeduplicationTags => [CommonTags.LinkAddress];

    public override List<Pattern> Patterns
    {
        get =>
        [
            new EmailPattern(() => WebstudioNotifyPatternResource.subject_portal_delete, () => WebstudioNotifyPatternResource.pattern_portal_delete),
            new TelegramPattern(() => WebstudioNotifyPatternResource.pattern_portal_delete_tg)
        ];
    }

    public void Init(UserInfo user, string url, bool showAutoRenewText)
    {
        var culture = GetCulture(user);
        var orangeButtonText = WebstudioNotifyPatternResource.ResourceManager.GetString("ButtonDeactivatePortal", culture);
        var bestRegardsTxt = WebstudioNotifyPatternResource.ResourceManager.GetString("BestRegardsText", culture);

        Tags =
        [
            new TagValue(CommonTags.LinkAddress, user.Email),
            TagValues.OrangeButton(orangeButtonText, url),
            TagValues.TrulyYours(studioNotifyHelper, bestRegardsTxt),
            new TagValue(CommonTags.AutoRenew, showAutoRenewText.ToString()),
            new TagValue(CommonTags.OwnerName, user.DisplayUserName(displayUserSettingsHelper))
        ];
    }
}

[Scope]
public sealed class PortalDeleteSuccessV1NotifyAction(StudioNotifyHelper studioNotifyHelper, DisplayUserSettingsHelper displayUserSettingsHelper, ExternalResourceSettingsHelper externalResourceSettingsHelper, TenantManager tenantManager) : NotifyAction(tenantManager)
{
    public override string ID => "portal_delete_success_v1";

    public override List<Pattern> Patterns
    {
        get =>
        [
            new EmailPattern(() => WebstudioNotifyPatternResource.subject_portal_delete_success_v1, () => WebstudioNotifyPatternResource.pattern_portal_delete_success_v1)
        ];
    }

    public void Init(UserInfo user, string url)
    {
        var culture = GetCulture(user);
        var orangeButtonText = WebstudioNotifyPatternResource.ResourceManager.GetString("ButtonLeaveFeedback", culture);
        var txtTrulyYours = WebstudioNotifyPatternResource.ResourceManager.GetString("TrulyYoursText", culture);

        Tags =
        [
            TagValues.OrangeButton(orangeButtonText, url),
            TagValues.TrulyYours(studioNotifyHelper, txtTrulyYours, true),
            new TagValue("URL1", externalResourceSettingsHelper.Common.GetRegionalFullEntry("legalterms", culture)),
            new TagValue(CommonTags.TopGif, studioNotifyHelper.GetNotificationImageUrl("docspace_deactivated.gif")),
            new TagValue(CommonTags.OwnerName, user.DisplayUserName(displayUserSettingsHelper))
        ];
    }
}

[Scope]
public sealed class PortalDeletedToSupportNotifyAction(DisplayUserSettingsHelper displayUserSettingsHelper, TenantManager tenantManager) : NotifyAction(tenantManager)
{
    public override string ID => "portal_deleted_to_support";

    public override List<Pattern> Patterns
    {
        get =>
        [
            new EmailPattern(() => WebstudioNotifyPatternResource.subject_portal_deleted_to_support, () => WebstudioNotifyPatternResource.pattern_portal_deleted_to_support)
        ];
    }

    public void Init(UserInfo user, string tenantDomain, CustomerInfo customerInfo)
    {
        Tags =
        [
            new TagValue(CommonTags.PortalUrl, tenantDomain),
            new TagValue(CommonTags.UserEmail, user.Email),
            new TagValue(CommonTags.UserName, user.DisplayUserName(displayUserSettingsHelper)),
            new TagValue(CommonTags.OwnerName, customerInfo?.Email),
            new TagValue(CommonTags.Footer, null),
            TagValues.WithoutUnsubscribe()
        ];
    }
}

[Scope]
public sealed class ProfileDeleteNotifyAction(CommonLinkUtility commonLinkUtility, AuthContext authContext, IUrlShortener urlShortener, StudioNotifyHelper studioNotifyHelper, TenantManager tenantManager) : NotifyAction(tenantManager)
{
    public override string ID => "profile_delete";

    // a caller can repeat PUT people/self/delete at will
    public override bool SuppressRepeats => true;

    // the link is valid only while the account still has the address it was made for, so a request after an email
    // change is a new letter; the address goes in as stored, since the check compares it exactly
    public override string[] DeduplicationTags => [CommonTags.LinkAddress];

    public override List<Pattern> Patterns
    {
        get =>
        [
            new EmailPattern(() => WebstudioNotifyPatternResource.subject_profile_delete, () => WebstudioNotifyPatternResource.pattern_profile_delete)
        ];
    }

    public async Task Init(UserInfo user)
    {
        var confirmationUrl = commonLinkUtility.GetConfirmationEmailUrl(user.Email, ConfirmType.ProfileRemove, authContext.CurrentAccount.ID, authContext.CurrentAccount.ID);
        var culture = GetCulture(user);
        var orangeButtonText = WebstudioNotifyPatternResource.ResourceManager.GetString("ButtonRemoveProfile", culture);
        var txtTrulyYours = WebstudioNotifyPatternResource.ResourceManager.GetString("TrulyYoursText", culture);

        Tags =
        [
            new TagValue(CommonTags.LinkAddress, user.Email),
            TagValues.OrangeButton(orangeButtonText, await urlShortener.GetShortenLinkAsync(confirmationUrl)),
            TagValues.TrulyYours(studioNotifyHelper, txtTrulyYours),
            new TagValue(CommonTags.Culture, user.GetCulture().Name)
        ];
    }
}

[Scope]
public sealed class ProfileHasDeletedItselfNotifyAction(DisplayUserSettingsHelper displayUserSettingsHelper, CommonLinkUtility commonLinkUtility, TenantManager tenantManager) : NotifyAction(tenantManager)
{
    public override string ID => "profile_has_deleted_itself";

    public override List<Pattern> Patterns
    {
        get =>
        [
            new EmailPattern(() => WebstudioNotifyPatternResource.subject_profile_has_deleted_itself, () => WebstudioNotifyPatternResource.pattern_profile_has_deleted_itself)
        ];
    }

    public async Task Init(UserInfo user, string culture)
    {
        var userName = user.DisplayUserName(displayUserSettingsHelper);
        var userLink = await GetUserProfileLinkAsync(user.Id);

        Tags =
        [
            new TagValue(CommonTags.FromUserName, userName),
            new TagValue(CommonTags.FromUserLink, userLink),
            new TagValue(CommonTags.Culture, culture)
        ];
    }

    private async Task<string> GetUserProfileLinkAsync(Guid userId)
    {
        return commonLinkUtility.GetFullAbsolutePath(await commonLinkUtility.GetUserProfileAsync(userId));
    }
}

[Scope]
public sealed class ReassignsCompletedNotifyAction(DisplayUserSettingsHelper displayUserSettingsHelper, CommonLinkUtility commonLinkUtility, TenantManager tenantManager) : NotifyAction(tenantManager)
{
    public override string ID => "reassigns_completed";

    public override List<Pattern> Patterns
    {
        get =>
        [
            new EmailPattern(() => WebstudioNotifyPatternResource.subject_reassigns_completed, () => WebstudioNotifyPatternResource.pattern_reassigns_completed)
        ];
    }

    public async Task Init(Guid recipientId, UserInfo fromUser, UserInfo toUser)
    {
        Tags =
        [
            new TagValue(CommonTags.UserName, await displayUserSettingsHelper.GetFullUserNameAsync(recipientId)),
            new TagValue(CommonTags.FromUserName, fromUser.DisplayUserName(displayUserSettingsHelper)),
            new TagValue(CommonTags.FromUserLink, await GetUserProfileLinkAsync(fromUser.Id)),
            new TagValue(CommonTags.ToUserName, toUser.DisplayUserName(displayUserSettingsHelper)),
            new TagValue(CommonTags.ToUserLink, await GetUserProfileLinkAsync(toUser.Id))
        ];
    }

    private async Task<string> GetUserProfileLinkAsync(Guid userId)
    {
        return commonLinkUtility.GetFullAbsolutePath(await commonLinkUtility.GetUserProfileAsync(userId));
    }
}

[Scope]
public sealed class ReassignsFailedNotifyAction(DisplayUserSettingsHelper displayUserSettingsHelper, CommonLinkUtility commonLinkUtility, TenantManager tenantManager) : NotifyAction(tenantManager)
{
    public override string ID => "reassigns_failed";

    public override List<Pattern> Patterns
    {
        get =>
        [
            new EmailPattern(() => WebstudioNotifyPatternResource.subject_reassigns_failed, () => WebstudioNotifyPatternResource.pattern_reassigns_failed)
        ];
    }

    public async Task Init(Guid recipientId, UserInfo fromUser, UserInfo toUser, string message)
    {
        Tags =
        [
            new TagValue(CommonTags.UserName, await displayUserSettingsHelper.GetFullUserNameAsync(recipientId)),
            new TagValue(CommonTags.FromUserName, fromUser.DisplayUserName(displayUserSettingsHelper)),
            new TagValue(CommonTags.FromUserLink, await GetUserProfileLinkAsync(fromUser.Id)),
            new TagValue(CommonTags.ToUserName, toUser.DisplayUserName(displayUserSettingsHelper)),
            new TagValue(CommonTags.ToUserLink, await GetUserProfileLinkAsync(toUser.Id)),
            new TagValue(CommonTags.Message, message.HtmlEncode())
        ];
    }

    private async Task<string> GetUserProfileLinkAsync(Guid userId)
    {
        return commonLinkUtility.GetFullAbsolutePath(await commonLinkUtility.GetUserProfileAsync(userId));
    }
}

[Scope]
public sealed class RemoveUserDataCompletedNotifyAction(DisplayUserSettingsHelper displayUserSettingsHelper, CommonLinkUtility commonLinkUtility, TenantManager tenantManager) : NotifyAction(tenantManager)
{
    public override string ID => "remove_user_data_completed";

    public override List<Pattern> Patterns
    {
        get =>
        [
            new EmailPattern(() => WebstudioNotifyPatternResource.subject_remove_user_data_completed, () => WebstudioNotifyPatternResource.pattern_remove_user_data_completed)
        ];
    }

    public async Task Init(Guid recipientId, UserInfo user, string fromUserName, long docsSpace, long crmSpace, long mailSpace, long talkSpace)
    {
        Tags =
        [
            new TagValue(CommonTags.UserName, await displayUserSettingsHelper.GetFullUserNameAsync(recipientId)),
            new TagValue(CommonTags.FromUserName, fromUserName.HtmlEncode()),
            new TagValue(CommonTags.FromUserLink, await GetUserProfileLinkAsync(user.Id)),
            new TagValue("DocsSpace", FileSizeComment.FilesSizeToString(docsSpace)),
            new TagValue("CrmSpace", FileSizeComment.FilesSizeToString(crmSpace)),
            new TagValue("MailSpace", FileSizeComment.FilesSizeToString(mailSpace)),
            new TagValue("TalkSpace", FileSizeComment.FilesSizeToString(talkSpace))
        ];
    }

    private async Task<string> GetUserProfileLinkAsync(Guid userId)
    {
        return commonLinkUtility.GetFullAbsolutePath(await commonLinkUtility.GetUserProfileAsync(userId));
    }
}

[Scope]
public sealed class RemoveUserDataCompletedCustomModeNotifyAction(DisplayUserSettingsHelper displayUserSettingsHelper, CommonLinkUtility commonLinkUtility, TenantManager tenantManager) : NotifyAction(tenantManager)
{
    public override string ID => "remove_user_data_completed_custom_mode";

    public override List<Pattern> Patterns
    {
        get =>
        [
            new EmailPattern(() => CustomModeResource.subject_remove_user_data_completed_custom_mode, () => CustomModeResource.pattern_remove_user_data_completed_custom_mode)
        ];
    }

    public async Task Init(Guid recipientId, UserInfo user, string fromUserName, long docsSpace, long crmSpace, long mailSpace, long talkSpace)
    {
        Tags =
        [
            new TagValue(CommonTags.UserName, await displayUserSettingsHelper.GetFullUserNameAsync(recipientId)),
            new TagValue(CommonTags.FromUserName, fromUserName.HtmlEncode()),
            new TagValue(CommonTags.FromUserLink, await GetUserProfileLinkAsync(user.Id)),
            new TagValue("DocsSpace", FileSizeComment.FilesSizeToString(docsSpace)),
            new TagValue("CrmSpace", FileSizeComment.FilesSizeToString(crmSpace)),
            new TagValue("MailSpace", FileSizeComment.FilesSizeToString(mailSpace)),
            new TagValue("TalkSpace", FileSizeComment.FilesSizeToString(talkSpace))
        ];
    }

    private async Task<string> GetUserProfileLinkAsync(Guid userId)
    {
        return commonLinkUtility.GetFullAbsolutePath(await commonLinkUtility.GetUserProfileAsync(userId));
    }
}

[Scope]
public sealed class RemoveUserDataFailedNotifyAction(DisplayUserSettingsHelper displayUserSettingsHelper, CommonLinkUtility commonLinkUtility, TenantManager tenantManager) : NotifyAction(tenantManager)
{
    public override string ID => "remove_user_data_failed";

    public override List<Pattern> Patterns
    {
        get =>
        [
            new EmailPattern(() => WebstudioNotifyPatternResource.subject_remove_user_data_failed, () => WebstudioNotifyPatternResource.pattern_remove_user_data_failed)
        ];
    }

    public async Task Init(Guid recipientId, UserInfo user, string fromUserName, string message)
    {
        Tags =
        [
            new TagValue(CommonTags.UserName, await displayUserSettingsHelper.GetFullUserNameAsync(recipientId)),
            new TagValue(CommonTags.FromUserName, fromUserName.HtmlEncode()),
            new TagValue(CommonTags.FromUserLink, await GetUserProfileLinkAsync(user.Id)),
            new TagValue(CommonTags.Message, message.HtmlEncode())
        ];
    }

    private async Task<string> GetUserProfileLinkAsync(Guid userId)
    {
        return commonLinkUtility.GetFullAbsolutePath(await commonLinkUtility.GetUserProfileAsync(userId));
    }
}

[Scope]
public sealed class ConfirmOwnerChangeNotifyAction(DisplayUserSettingsHelper displayUserSettingsHelper, TenantManager tenantManager) : NotifyAction(tenantManager)
{
    public override string ID => "owner_confirm_change";

    public override List<Pattern> Patterns
    {
        get =>
        [
            new EmailPattern(() => WebstudioNotifyPatternResource.subject_confirm_owner_change, () => WebstudioNotifyPatternResource.pattern_confirm_owner_change)
        ];
    }

    public void Init(UserInfo owner, UserInfo newOwner, string confirmOwnerUpdateUrl)
    {
        var orangeButtonText = WebstudioNotifyPatternResource.ResourceManager.GetString("ButtonConfirmPortalOwnerUpdate", owner.GetCulture());

        Tags =
        [
            TagValues.OrangeButton(orangeButtonText, confirmOwnerUpdateUrl),
            new TagValue(CommonTags.UserName, newOwner.DisplayUserName(displayUserSettingsHelper)),
            new TagValue(CommonTags.OwnerName, owner.DisplayUserName(displayUserSettingsHelper))
        ];
    }
}

[Scope]
public sealed class ActivateEmailNotifyAction(DisplayUserSettingsHelper displayUserSettingsHelper, CommonLinkUtility commonLinkUtility, IUrlShortener urlShortener, TenantManager tenantManager) : NotifyAction(tenantManager)
{
    public override string ID => "activate_email";

    // a caller can repeat PUT people/invite at will
    public override bool SuppressRepeats => true;

    public override List<Pattern> Patterns
    {
        get =>
        [
            new EmailPattern(() => WebstudioNotifyPatternResource.subject_activate_email, () => WebstudioNotifyPatternResource.pattern_activate_email)
        ];
    }

    public async Task Init(UserInfo user, string email)
    {
        var confirmationUrl = commonLinkUtility.GetConfirmationEmailUrl(email, ConfirmType.EmailActivation, null, user.Id);
        var shortLink = await urlShortener.GetShortenLinkAsync(confirmationUrl);

        var orangeButtonText = WebstudioNotifyPatternResource.ResourceManager.GetString("ButtonActivateEmail", GetCulture(user));

        Tags =
        [
            new TagValue(CommonTags.InviteLink, shortLink),
            new TagValue(CommonTags.Culture, user.GetCulture().Name),
            TagValues.OrangeButton(orangeButtonText, shortLink),
            new TagValue(CommonTags.UserDisplayName, (user.DisplayUserName(displayUserSettingsHelper) ?? string.Empty).Trim())
        ];
    }
}

[Scope]
public sealed class EmailChangeV115NotifyAction(CommonLinkUtility commonLinkUtility, IUrlShortener urlShortener, TenantManager tenantManager) : NotifyAction(tenantManager)
{
    public override string ID => "change_email_v115";

    public override List<Pattern> Patterns
    {
        get =>
        [
            new EmailPattern(() => WebstudioNotifyPatternResource.subject_change_email_v115, () => WebstudioNotifyPatternResource.pattern_change_email_v115)
        ];
    }

    public async Task Init(UserInfo user, string email, DateTime auditEventDate)
    {
        var postfix = auditEventDate.ToString("s", CultureInfo.InvariantCulture);

        var confirmationUrl = commonLinkUtility.GetConfirmationEmailUrl(email, ConfirmType.EmailChange, postfix, user.Id);

        var orangeButtonText = WebstudioNotifyPatternResource.ResourceManager.GetString("ButtonChangeEmail", GetCulture(user));

        Tags =
        [
            TagValues.OrangeButton(orangeButtonText, await urlShortener.GetShortenLinkAsync(confirmationUrl)),
            new TagValue(CommonTags.Culture, user.GetCulture().Name)
        ];
    }
}

[Scope]
public sealed class UserMessageToAdminNotifyAction(TenantManager tenantManager) : NotifyAction(tenantManager)
{
    public override string ID => "for_admin_notify";

    public override List<Pattern> Patterns
    {
        get =>
        [
            new EmailPattern(() => WebstudioNotifyPatternResource.subject_for_admin_notify, () => WebstudioNotifyPatternResource.pattern_for_admin_notify),
            new TelegramPattern(() => WebstudioNotifyPatternResource.pattern_for_admin_notify_tg)
        ];
    }

    public void Init(string email, string message, string culture)
    {
        List<ITagValue> tags =
        [
            new TagValue(CommonTags.Body, message.HtmlEncode()),
            new TagValue(CommonTags.UserEmail, email.HtmlEncode())
        ];

        if (!string.IsNullOrEmpty(culture))
        {
            tags.Add(new TagValue(CommonTags.Culture, culture));
        }

        Tags = tags;
    }
}

[Scope]
public sealed class UserMessageToSalesNotifyAction(TenantManager tenantManager) : NotifyAction(tenantManager)
{
    public override string ID => "for_sales_notify";

    public override List<Pattern> Patterns
    {
        get =>
        [
            new EmailPattern(() => WebstudioNotifyPatternResource.subject_for_sales_notify, () => WebstudioNotifyPatternResource.pattern_for_sales_notify)
        ];
    }

    public void Init(string email, string userName, string message)
    {
        Tags = [

            new TagValue(CommonTags.Body, message.HtmlEncode()),
            new TagValue(CommonTags.UserEmail, email.HtmlEncode()),
            new TagValue(CommonTags.UserName, userName.HtmlEncode())
        ];
    }
}

[Scope]
public sealed class PasswordChangeV115NotifyAction(CommonLinkUtility commonLinkUtility, TenantManager tenantManager, IUrlShortener urlShortener) : NotifyAction(tenantManager)
{
    public override string ID => "change_password_v115";

    public override List<Pattern> Patterns
    {
        get =>
        [
            new EmailPattern(() => WebstudioNotifyPatternResource.subject_change_password_v115, () => WebstudioNotifyPatternResource.pattern_change_password_v115)
        ];
    }

    public async Task Init(UserInfo userInfo, DateTime auditEventDate)
    {
        var hash = auditEventDate.ToString("s", CultureInfo.InvariantCulture);

        var confirmationUrl = commonLinkUtility.GetConfirmationEmailUrl(userInfo.Email, ConfirmType.PasswordChange, hash, userInfo.Id);

        var orangeButtonText = WebstudioNotifyPatternResource.ResourceManager.GetString("ButtonChangePassword", GetCulture(userInfo));

        Tags =
        [
            TagValues.OrangeButton(orangeButtonText, await urlShortener.GetShortenLinkAsync(confirmationUrl))
        ];
    }
}

[Scope]
public sealed class PasswordChangedNotifyAction(CommonLinkUtility commonLinkUtility, StudioNotifyHelper studioNotifyHelper, TenantManager tenantManager) : NotifyAction(tenantManager)
{
    public override string ID => "password_changed";

    public override List<Pattern> Patterns
    {
        get =>
        [
            new EmailPattern(() => WebstudioNotifyPatternResource.subject_password_changed, () => WebstudioNotifyPatternResource.pattern_password_changed)
        ];
    }

    public void Init(UserInfo userInfo, AuditEvent auditEvent)
    {
        var cultureInfo = GetCulture(userInfo);

        var orangeButtonText = WebstudioNotifyPatternResource.ResourceManager.GetString("ButtonOpenDocSpace", cultureInfo);
        var confirmationUrl = commonLinkUtility.GetFullAbsolutePath(commonLinkUtility.GetConfirmationUrlRelative(userInfo.TenantId, userInfo.Email, ConfirmType.Auth, null, userInfo.Id));
        var txtTrulyYours = WebstudioNotifyPatternResource.ResourceManager.GetString("TrulyYoursText", cultureInfo);

        var location = string.Empty;
        if (!string.IsNullOrEmpty(auditEvent.Country) || !string.IsNullOrEmpty(auditEvent.City))
        {
            location = auditEvent.Country + ", " + auditEvent.City;
        }

        Tags =
        [
            new TagValue(CommonTags.UserName, userInfo.FirstName.HtmlEncode()),
            new TagValue(CommonTags.UserEmail, userInfo.Email),
            new TagValue(CommonTags.Date, auditEvent.Date.ToShortDateString() + " " + auditEvent.Date.ToShortTimeString()),
            new TagValue(CommonTags.Device, auditEvent.Platform.HtmlEncode()),
            new TagValue(CommonTags.Location, location.HtmlEncode()),
            new TagValue(CommonTags.Browser, auditEvent.Browser.HtmlEncode()),
            new TagValue(CommonTags.IP, auditEvent.IP.HtmlEncode()),
            TagValues.OrangeButton(orangeButtonText, confirmationUrl),
            TagValues.TrulyYours(studioNotifyHelper, txtTrulyYours),
            new TagValue(CommonTags.Culture, cultureInfo.Name)
        ];
    }
}

[Scope]
public sealed class SuspiciousLoginNotifyAction(CommonLinkUtility commonLinkUtility, StudioNotifyHelper studioNotifyHelper, TenantManager tenantManager) : NotifyAction(tenantManager)
{
    public override string ID => "suspicious_login";

    public override List<Pattern> Patterns
    {
        get =>
        [
            new EmailPattern(() => WebstudioNotifyPatternResource.subject_suspicious_login, () => WebstudioNotifyPatternResource.pattern_suspicious_login),
            new TelegramPattern(() => WebstudioNotifyPatternResource.pattern_suspicious_login)
        ];
    }

    public void Init(UserInfo userInfo, BaseEvent loginEvent)
    {
        var cultureInfo = GetCulture(userInfo);

        var orangeButtonText = WebstudioNotifyPatternResource.ResourceManager.GetString("ButtonChangePassword", cultureInfo);
        var hash = loginEvent.Date.ToString("s", CultureInfo.InvariantCulture);
        var confirmationUrl = commonLinkUtility.GetConfirmationEmailUrl(userInfo.Email, ConfirmType.PasswordChange, hash, userInfo.Id);
        var txtTrulyYours = WebstudioNotifyPatternResource.ResourceManager.GetString("TrulyYoursText", cultureInfo);

        var location = string.Empty;
        if (!string.IsNullOrEmpty(loginEvent.Country) || !string.IsNullOrEmpty(loginEvent.City))
        {
            location = string.Join(", ", new[] { loginEvent.Country, loginEvent.City }.Where(s => !string.IsNullOrEmpty(s)));
        }

        Tags =
        [
            new TagValue(CommonTags.UserName, userInfo.FirstName.HtmlEncode()),
            new TagValue(CommonTags.UserEmail, userInfo.Email),
            new TagValue(CommonTags.Date, loginEvent.Date.ToShortDateString() + " " + loginEvent.Date.ToShortTimeString()),
            new TagValue(CommonTags.Device, loginEvent.Platform.HtmlEncode()),
            new TagValue(CommonTags.Location, location.HtmlEncode()),
            new TagValue(CommonTags.Browser, loginEvent.Browser.HtmlEncode()),
            new TagValue(CommonTags.IP, loginEvent.IP.HtmlEncode()),
            TagValues.OrangeButton(orangeButtonText, confirmationUrl),
            TagValues.TrulyYours(studioNotifyHelper, txtTrulyYours),
            new TagValue(CommonTags.Culture, cultureInfo.Name)
        ];
    }
}

[Scope]
public sealed class PasswordSetNotifyAction(CommonLinkUtility commonLinkUtility, TenantManager tenantManager, IUrlShortener urlShortener) : NotifyAction(tenantManager)
{
    public override string ID => "set_password";

    public override List<Pattern> Patterns
    {
        get =>
        [
            new EmailPattern(() => WebstudioNotifyPatternResource.subject_set_password, () => WebstudioNotifyPatternResource.pattern_set_password)
        ];
    }

    public async Task Init(UserInfo userInfo, DateTime auditEventDate)
    {
        var hash = auditEventDate.ToString("s", CultureInfo.InvariantCulture);

        var confirmationUrl = commonLinkUtility.GetConfirmationEmailUrl(userInfo.Email, ConfirmType.PasswordChange, hash, userInfo.Id);

        var orangeButtonText = WebstudioNotifyPatternResource.ResourceManager.GetString("ButtonSetPassword", GetCulture(userInfo));

        Tags =
        [
            TagValues.OrangeButton(orangeButtonText, await urlShortener.GetShortenLinkAsync(confirmationUrl))
        ];
    }
}

[Scope]
public sealed class PhoneChangeNotifyAction(CommonLinkUtility commonLinkUtility, IUrlShortener urlShortener, TenantManager tenantManager) : NotifyAction(tenantManager)
{
    public override string ID => "change_phone";

    public override List<Pattern> Patterns
    {
        get =>
        [
            new EmailPattern(() => WebstudioNotifyPatternResource.subject_change_phone, () => WebstudioNotifyPatternResource.pattern_change_phone)
        ];
    }

    public async Task Init(UserInfo userInfo)
    {
        var confirmationUrl = commonLinkUtility.GetConfirmationEmailUrl(userInfo.Email.ToLower(), ConfirmType.PhoneActivation);

        var orangeButtonText = WebstudioNotifyPatternResource.ResourceManager.GetString("ButtonChangePhone", GetCulture(userInfo));

        Tags =
        [
            TagValues.OrangeButton(orangeButtonText, await urlShortener.GetShortenLinkAsync(confirmationUrl))
        ];
    }
}

[Scope]
public sealed class TfaChangeNotifyAction(CommonLinkUtility commonLinkUtility, TenantManager tenantManager) : NotifyAction(tenantManager)
{
    public override string ID => "change_tfa";

    public override List<Pattern> Patterns
    {
        get =>
        [
            new EmailPattern(() => WebstudioNotifyPatternResource.subject_change_tfa, () => WebstudioNotifyPatternResource.pattern_change_tfa)
        ];
    }

    public void Init(UserInfo userInfo)
    {
        var confirmationUrl = commonLinkUtility.GetFullAbsolutePath(string.Empty);

        var orangeButtonText = WebstudioNotifyPatternResource.ResourceManager.GetString("ButtonChangeTfa", GetCulture(userInfo));

        Tags =
        [
            TagValues.OrangeButton(orangeButtonText, confirmationUrl)
        ];
    }
}

[Scope]
public sealed class UserHasJoinNotifyAction(TenantManager tenantManager) : NotifyAction(tenantManager)
{
    public override string ID => "user_has_join";

    public override List<Pattern> Patterns
    {
        get =>
        [
            new EmailPattern(() => WebstudioNotifyPatternResource.subject_user_has_join, () => WebstudioNotifyPatternResource.pattern_user_has_join),
            new TelegramPattern(() => WebstudioNotifyPatternResource.pattern_user_has_join_tg)
        ];
    }
}

[Scope]
public sealed class JoinUsersNotifyAction(CommonLinkUtility commonLinkUtility, IUrlShortener urlShortener, TenantManager tenantManager) : NotifyAction(tenantManager)
{
    public override string ID => "join";

    public override List<Pattern> Patterns
    {
        get =>
        [
            new EmailPattern(() => WebstudioNotifyPatternResource.subject_join, () => WebstudioNotifyPatternResource.pattern_join)
        ];
    }

    public async Task Init(string email, EmployeeType emplType, string culture)
    {
        var inviteUrl = commonLinkUtility.GetConfirmationEmailUrl(email, ConfirmType.EmpInvite, (int)emplType + "trust") + $"&emplType={(int)emplType}";
        var shortLink = await urlShortener.GetShortenLinkAsync(inviteUrl);

        var orangeButtonText = WebstudioNotifyPatternResource.ButtonJoin;

        List<ITagValue> tags =
        [
            new TagValue(CommonTags.InviteLink, shortLink),
            TagValues.OrangeButton(orangeButtonText, shortLink)
        ];

        if (!string.IsNullOrEmpty(culture))
        {
            tags.Add(new TagValue(CommonTags.Culture, culture));
        }

        Tags = tags;
    }
}

[Scope]
public sealed class MigrationPortalStartNotifyAction(TenantManager tenantManager) : NotifyAction(tenantManager)
{
    public override string ID => "migration_start";

    public override List<Pattern> Patterns
    {
        get =>
        [
            new EmailPattern(() => WebstudioNotifyPatternResource.subject_migration_start, () => WebstudioNotifyPatternResource.pattern_migration_start)
        ];
    }

    public void Init(string region)
    {
        Tags =
        [
            new TagValue(CommonTags.RegionName, TransferResourceHelper.GetRegionDescription(region)),
            new TagValue(CommonTags.PortalUrl, string.Empty)
        ];
    }
}

[Scope]
public sealed class MigrationPortalErrorNotifyAction(CommonLinkUtility commonLinkUtility, TenantManager tenantManager) : NotifyAction(tenantManager)
{
    public override string ID => "migration_error";

    public override List<Pattern> Patterns
    {
        get =>
        [
            new EmailPattern(() => WebstudioNotifyPatternResource.subject_migration_error, () => WebstudioNotifyPatternResource.pattern_migration_error)
        ];
    }

    public void Init(string region, string url)
    {
        var args = new List<ITagValue>
        {
            new TagValue(CommonTags.RegionName, TransferResourceHelper.GetRegionDescription(region)),
            new TagValue(CommonTags.PortalUrl, url)
        };

        if (!string.IsNullOrEmpty(url))
        {
            args.Add(new TagValue(CommonTags.VirtualRootPath, url));
            args.Add(new TagValue(CommonTags.ProfileUrl, url + commonLinkUtility.GetMyStaff()));
        }

        Tags = args;
    }
}

[Scope]
public sealed class MigrationPortalServerFailureNotifyAction(CommonLinkUtility commonLinkUtility, TenantManager tenantManager) : NotifyAction(tenantManager)
{
    public override string ID => "migration_server_failure";

    public override List<Pattern> Patterns
    {
        get =>
        [
            new EmailPattern(() => WebstudioNotifyPatternResource.subject_migration_error, () => WebstudioNotifyPatternResource.pattern_migration_server_failure)
        ];
    }

    public void Init(string region, string url)
    {
        var args = new List<ITagValue>
        {
            new TagValue(CommonTags.RegionName, TransferResourceHelper.GetRegionDescription(region)),
            new TagValue(CommonTags.PortalUrl, url)
        };

        if (!string.IsNullOrEmpty(url))
        {
            args.Add(new TagValue(CommonTags.VirtualRootPath, url));
            args.Add(new TagValue(CommonTags.ProfileUrl, url + commonLinkUtility.GetMyStaff()));
        }

        Tags = args;
    }
}

[Scope]
public sealed class PortalRenameNotifyAction(DisplayUserSettingsHelper displayUserSettingsHelper, TenantManager tenantManager) : NotifyAction(tenantManager)
{
    public override string ID => "portal_rename";

    public override List<Pattern> Patterns
    {
        get =>
        [
            new EmailPattern(() => WebstudioNotifyPatternResource.subject_portal_rename, () => WebstudioNotifyPatternResource.pattern_portal_rename)
        ];
    }

    public void Init(UserInfo u, string oldVirtualRootPath)
    {
        Tags = [
            new TagValue(CommonTags.PortalUrl, oldVirtualRootPath),
            new TagValue(CommonTags.UserDisplayName, u.DisplayUserName(displayUserSettingsHelper))
        ];
    }
}

[Scope]
public sealed class SaasGuestActivationV115NotifyAction(StudioNotifyHelper studioNotifyHelper, TenantManager tenantManager, CommonLinkUtility commonLinkUtility, IUrlShortener urlShortener) : NotifyAction(tenantManager)
{
    public override string ID => "saas_guest_activation_v115";

    public override List<Pattern> Patterns
    {
        get =>
        [
            new EmailPattern(() => WebstudioNotifyPatternResource.subject_user_activation_v1, () => WebstudioNotifyPatternResource.pattern_user_activation_v1)
        ];
    }

    public async Task Init(UserInfo newUserInfo)
    {
        var confirmationUrl = await GenerateActivationConfirmUrlAsync(newUserInfo);
        var culture = GetCulture(newUserInfo);
        var orangeButtonText = WebstudioNotifyPatternResource.ResourceManager.GetString("ButtonAccept", culture);
        var txtTrulyYours = WebstudioNotifyPatternResource.ResourceManager.GetString("TrulyYoursText", culture);

        Tags =
        [
            TagValues.OrangeButton(orangeButtonText, confirmationUrl),
            TagValues.TrulyYours(studioNotifyHelper, txtTrulyYours),
            new TagValue(CommonTags.TopGif, studioNotifyHelper.GetNotificationImageUrl("join_docspace.gif")),
            new TagValue(CommonTags.Footer, "social")
        ];
    }

    private async Task<string> GenerateActivationConfirmUrlAsync(UserInfo user)
    {
        var confirmUrl = commonLinkUtility.GetConfirmationEmailUrl(user.Email, ConfirmType.Activation, user.Id, user.Id);

        return await urlShortener.GetShortenLinkAsync(confirmUrl + $"&firstname={HttpUtility.UrlEncode(user.FirstName)}&lastname={HttpUtility.UrlEncode(user.LastName)}");
    }
}

[Scope]
public sealed class EnterpriseGuestActivationV10NotifyAction(StudioNotifyHelper studioNotifyHelper, TenantManager tenantManager, CommonLinkUtility commonLinkUtility, IUrlShortener urlShortener) : NotifyAction(tenantManager)
{
    public override string ID => "enterprise_guest_activation_v10";

    public override List<Pattern> Patterns
    {
        get =>
        [
            new EmailPattern(() => WebstudioNotifyPatternResource.subject_user_activation_v1, () => WebstudioNotifyPatternResource.pattern_user_activation_v1)
        ];
    }

    public async Task Init(UserInfo newUserInfo)
    {
        var confirmationUrl = await GenerateActivationConfirmUrlAsync(newUserInfo);
        var culture = GetCulture(newUserInfo);
        var orangeButtonText = WebstudioNotifyPatternResource.ResourceManager.GetString("ButtonAccept", culture);
        var txtTrulyYours = WebstudioNotifyPatternResource.ResourceManager.GetString("TrulyYoursText", culture);

        Tags =
        [
            TagValues.OrangeButton(orangeButtonText, confirmationUrl),
            TagValues.TrulyYours(studioNotifyHelper, txtTrulyYours),
            new TagValue(CommonTags.TopGif, studioNotifyHelper.GetNotificationImageUrl("join_docspace.gif")),
            new TagValue(CommonTags.Footer, null)
        ];
    }

    private async Task<string> GenerateActivationConfirmUrlAsync(UserInfo user)
    {
        var confirmUrl = commonLinkUtility.GetConfirmationEmailUrl(user.Email, ConfirmType.Activation, user.Id, user.Id);

        return await urlShortener.GetShortenLinkAsync(confirmUrl + $"&firstname={HttpUtility.UrlEncode(user.FirstName)}&lastname={HttpUtility.UrlEncode(user.LastName)}");
    }
}

[Scope]
public sealed class EnterpriseWhitelabelGuestActivationV10NotifyAction(StudioNotifyHelper studioNotifyHelper, TenantManager tenantManager, CommonLinkUtility commonLinkUtility, IUrlShortener urlShortener) : NotifyAction(tenantManager)
{
    public override string ID => "enterprise_whitelabel_guest_activation_v10";

    public override List<Pattern> Patterns
    {
        get =>
        [
            new EmailPattern(() => WebstudioNotifyPatternResource.subject_user_activation_v1, () => WebstudioNotifyPatternResource.pattern_user_activation_v1)
        ];
    }

    public async Task Init(UserInfo newUserInfo)
    {
        var confirmationUrl = await GenerateActivationConfirmUrlAsync(newUserInfo);
        var culture = GetCulture(newUserInfo);
        var orangeButtonText = WebstudioNotifyPatternResource.ResourceManager.GetString("ButtonAccept", culture);
        var txtTrulyYours = WebstudioNotifyPatternResource.ResourceManager.GetString("TrulyYoursText", culture);

        Tags =
        [
            TagValues.OrangeButton(orangeButtonText, confirmationUrl),
            TagValues.TrulyYours(studioNotifyHelper, txtTrulyYours),
            new TagValue(CommonTags.TopGif, studioNotifyHelper.GetNotificationImageUrl("join_docspace.gif")),
            new TagValue(CommonTags.Footer, null)
        ];
    }

    private async Task<string> GenerateActivationConfirmUrlAsync(UserInfo user)
    {
        var confirmUrl = commonLinkUtility.GetConfirmationEmailUrl(user.Email, ConfirmType.Activation, user.Id, user.Id);

        return await urlShortener.GetShortenLinkAsync(confirmUrl + $"&firstname={HttpUtility.UrlEncode(user.FirstName)}&lastname={HttpUtility.UrlEncode(user.LastName)}");
    }
}

[Scope]
public sealed class OpensourceGuestActivationV11NotifyAction(StudioNotifyHelper studioNotifyHelper, TenantManager tenantManager, CommonLinkUtility commonLinkUtility, IUrlShortener urlShortener) : NotifyAction(tenantManager)
{
    public override string ID => "opensource_guest_activation_v11";

    public override List<Pattern> Patterns
    {
        get =>
        [
            new EmailPattern(() => WebstudioNotifyPatternResource.subject_user_activation_v1, () => WebstudioNotifyPatternResource.pattern_user_activation_v1)
        ];
    }

    public async Task Init(UserInfo newUserInfo)
    {
        var confirmationUrl = await GenerateActivationConfirmUrlAsync(newUserInfo);
        var culture = GetCulture(newUserInfo);
        var orangeButtonText = WebstudioNotifyPatternResource.ResourceManager.GetString("ButtonAccept", culture);
        var txtTrulyYours = WebstudioNotifyPatternResource.ResourceManager.GetString("TrulyYoursText", culture);

        Tags =
        [
            TagValues.OrangeButton(orangeButtonText, confirmationUrl),
            TagValues.TrulyYours(studioNotifyHelper, txtTrulyYours),
            new TagValue(CommonTags.TopGif, studioNotifyHelper.GetNotificationImageUrl("join_docspace.gif")),
            new TagValue(CommonTags.Footer, "opensource")
        ];
    }

    private async Task<string> GenerateActivationConfirmUrlAsync(UserInfo user)
    {
        var confirmUrl = commonLinkUtility.GetConfirmationEmailUrl(user.Email, ConfirmType.Activation, user.Id, user.Id);

        return await urlShortener.GetShortenLinkAsync(confirmUrl + $"&firstname={HttpUtility.UrlEncode(user.FirstName)}&lastname={HttpUtility.UrlEncode(user.LastName)}");
    }
}

[Scope]
public sealed class SaasGuestWelcomeV1NotifyAction(StudioNotifyHelper studioNotifyHelper, CommonLinkUtility commonLinkUtility, TenantManager tenantManager) : NotifyAction(tenantManager)
{
    public override string ID => "saas_guest_welcome_v1";

    public override List<Pattern> Patterns
    {
        get =>
        [
            new EmailPattern(() => WebstudioNotifyPatternResource.subject_user_welcome_v1, () => WebstudioNotifyPatternResource.pattern_user_welcome_v1)
        ];
    }

    public void Init(UserInfo newUserInfo)
    {
        var culture = GetCulture(newUserInfo);
        var orangeButtonText = WebstudioNotifyPatternResource.ResourceManager.GetString("ButtonGetStarted", culture);
        var txtTrulyYours = WebstudioNotifyPatternResource.ResourceManager.GetString("TrulyYoursText", culture);

        Tags =
        [
            new TagValue(CommonTags.UserName, newUserInfo.FirstName.HtmlEncode()),
            TagValues.OrangeButton(orangeButtonText, commonLinkUtility.GetFullAbsolutePath("~").TrimEnd('/')),
            TagValues.TrulyYours(studioNotifyHelper, txtTrulyYours),
            new TagValue(CommonTags.TopGif, studioNotifyHelper.GetNotificationImageUrl("welcome.gif")),
            new TagValue(CommonTags.Footer, "social")
        ];
    }
}

[Scope]
public sealed class EnterpriseGuestWelcomeV1NotifyAction(StudioNotifyHelper studioNotifyHelper, CommonLinkUtility commonLinkUtility, TenantManager tenantManager) : NotifyAction(tenantManager)
{
    public override string ID => "enterprise_guest_welcome_v1";

    public override List<Pattern> Patterns
    {
        get =>
        [
            new EmailPattern(() => WebstudioNotifyPatternResource.subject_user_welcome_v1, () => WebstudioNotifyPatternResource.pattern_user_welcome_v1)
        ];
    }

    public void Init(UserInfo newUserInfo)
    {
        var culture = GetCulture(newUserInfo);
        var orangeButtonText = WebstudioNotifyPatternResource.ResourceManager.GetString("ButtonGetStarted", culture);
        var txtTrulyYours = WebstudioNotifyPatternResource.ResourceManager.GetString("TrulyYoursText", culture);

        Tags =
        [
            new TagValue(CommonTags.UserName, newUserInfo.FirstName.HtmlEncode()),
            TagValues.OrangeButton(orangeButtonText, commonLinkUtility.GetFullAbsolutePath("~").TrimEnd('/')),
            TagValues.TrulyYours(studioNotifyHelper, txtTrulyYours),
            new TagValue(CommonTags.TopGif, studioNotifyHelper.GetNotificationImageUrl("welcome.gif")),
            new TagValue(CommonTags.Footer, null)
        ];
    }
}

[Scope]
public sealed class EnterpriseWhitelabelGuestWelcomeV1NotifyAction(StudioNotifyHelper studioNotifyHelper, CommonLinkUtility commonLinkUtility, TenantManager tenantManager) : NotifyAction(tenantManager)
{
    public override string ID => "enterprise_whitelabel_guest_welcome_v1";

    public override List<Pattern> Patterns
    {
        get =>
        [
            new EmailPattern(() => WebstudioNotifyPatternResource.subject_user_welcome_v1, () => WebstudioNotifyPatternResource.pattern_user_welcome_v1)
        ];
    }

    public void Init(UserInfo newUserInfo)
    {
        var culture = GetCulture(newUserInfo);
        var orangeButtonText = WebstudioNotifyPatternResource.ResourceManager.GetString("ButtonGetStarted", culture);
        var txtTrulyYours = WebstudioNotifyPatternResource.ResourceManager.GetString("TrulyYoursText", culture);

        Tags =
        [
            new TagValue(CommonTags.UserName, newUserInfo.FirstName.HtmlEncode()),
            TagValues.OrangeButton(orangeButtonText, commonLinkUtility.GetFullAbsolutePath("~").TrimEnd('/')),
            TagValues.TrulyYours(studioNotifyHelper, txtTrulyYours),
            new TagValue(CommonTags.TopGif, studioNotifyHelper.GetNotificationImageUrl("welcome.gif")),
            new TagValue(CommonTags.Footer, null)
        ];
    }
}

[Scope]
public sealed class OpensourceGuestWelcomeV1NotifyAction(StudioNotifyHelper studioNotifyHelper, CommonLinkUtility commonLinkUtility, TenantManager tenantManager) : NotifyAction(tenantManager)
{
    public override string ID => "opensource_guest_welcome_v1";

    public override List<Pattern> Patterns
    {
        get =>
        [
            new EmailPattern(() => WebstudioNotifyPatternResource.subject_user_welcome_v1, () => WebstudioNotifyPatternResource.pattern_user_welcome_v1)
        ];
    }

    public void Init(UserInfo newUserInfo)
    {
        var culture = GetCulture(newUserInfo);
        var orangeButtonText = WebstudioNotifyPatternResource.ResourceManager.GetString("ButtonGetStarted", culture);
        var txtTrulyYours = WebstudioNotifyPatternResource.ResourceManager.GetString("TrulyYoursText", culture);

        Tags =
        [
            new TagValue(CommonTags.UserName, newUserInfo.FirstName.HtmlEncode()),
            TagValues.OrangeButton(orangeButtonText, commonLinkUtility.GetFullAbsolutePath("~").TrimEnd('/')),
            TagValues.TrulyYours(studioNotifyHelper, txtTrulyYours),
            new TagValue(CommonTags.TopGif, studioNotifyHelper.GetNotificationImageUrl("welcome.gif")),
            new TagValue(CommonTags.Footer, "opensource")
        ];
    }
}

[Scope]
public sealed class SaasCustomModeRegDataNotifyAction(TenantManager tenantManager) : NotifyAction(tenantManager)
{
    public override string ID => "saas_custom_mode_reg_data";

    public override List<Pattern> Patterns
    {
        get =>
        [
            new EmailPattern(() => CustomModeResource.subject_saas_custom_mode_reg_data, () => CustomModeResource.pattern_saas_custom_mode_reg_data)
        ];
    }

    public void Init(UserInfo u)
    {
        Tags = [
            new TagValue(CommonTags.UserName, u.FirstName.HtmlEncode()),
            new TagValue(CommonTags.UserLastName, u.LastName.HtmlEncode()),
            new TagValue(CommonTags.UserEmail, u.Email.HtmlEncode()),
            new TagValue(CommonTags.Phone, u.MobilePhone != null ? u.MobilePhone.HtmlEncode() : "-"),
            new TagValue(CommonTags.Date, u.CreateDate.ToShortDateString() + " " + u.CreateDate.ToShortTimeString()),
            new TagValue(CommonTags.Footer, null),
            TagValues.WithoutUnsubscribe()
        ];
    }
}

[Scope]
public sealed class StorageEncryptionStartNotifyAction(TenantManager tenantManager) : NotifyAction(tenantManager)
{
    public override string ID => "storage_encryption_start";

    public override List<Pattern> Patterns
    {
        get =>
        [
            new EmailPattern(() => WebstudioNotifyPatternResource.subject_storage_encryption_start, () => WebstudioNotifyPatternResource.pattern_storage_encryption_start)
        ];
    }

    public void Init(UserInfo u, string serverRootPath)
    {
        Tags = [
            new TagValue(CommonTags.UserName, u.FirstName.HtmlEncode()),
            new TagValue(CommonTags.PortalUrl, serverRootPath)
        ];
    }
}

[Scope]
public sealed class StorageEncryptionSuccessNotifyAction(TenantManager tenantManager) : NotifyAction(tenantManager)
{
    public override string ID => "storage_encryption_success";

    public override List<Pattern> Patterns
    {
        get =>
        [
            new EmailPattern(() => WebstudioNotifyPatternResource.subject_storage_encryption_success, () => WebstudioNotifyPatternResource.pattern_storage_encryption_success)
        ];
    }

    public void Init(UserInfo u, string serverRootPath)
    {
        Tags = [
            new TagValue(CommonTags.UserName, u.FirstName.HtmlEncode()),
            new TagValue(CommonTags.PortalUrl, serverRootPath)
        ];
    }
}

[Scope]
public sealed class StorageEncryptionErrorNotifyAction(TenantManager tenantManager) : NotifyAction(tenantManager)
{
    public override string ID => "storage_encryption_error";

    public override List<Pattern> Patterns
    {
        get =>
        [
            new EmailPattern(() => WebstudioNotifyPatternResource.subject_storage_encryption_error, () => WebstudioNotifyPatternResource.pattern_storage_encryption_error)
        ];
    }

    public void Init(UserInfo u, string serverRootPath)
    {
        Tags = [
            new TagValue(CommonTags.UserName, u.FirstName.HtmlEncode()),
            new TagValue(CommonTags.PortalUrl, serverRootPath)
        ];
    }
}

[Scope]
public sealed class StorageDecryptionStartNotifyAction(TenantManager tenantManager) : NotifyAction(tenantManager)
{
    public override string ID => "storage_decryption_start";

    public override List<Pattern> Patterns
    {
        get =>
        [
            new EmailPattern(() => WebstudioNotifyPatternResource.subject_storage_decryption_start, () => WebstudioNotifyPatternResource.pattern_storage_decryption_start)
        ];
    }

    public void Init(UserInfo u, string serverRootPath)
    {
        Tags = [
            new TagValue(CommonTags.UserName, u.FirstName.HtmlEncode()),
            new TagValue(CommonTags.PortalUrl, serverRootPath)
        ];
    }
}

[Scope]
public sealed class StorageDecryptionSuccessNotifyAction(TenantManager tenantManager) : NotifyAction(tenantManager)
{
    public override string ID => "storage_decryption_success";

    public override List<Pattern> Patterns
    {
        get =>
        [
            new EmailPattern(() => WebstudioNotifyPatternResource.subject_storage_decryption_success, () => WebstudioNotifyPatternResource.pattern_storage_decryption_success)
        ];
    }

    public void Init(UserInfo u, string serverRootPath)
    {
        Tags = [
            new TagValue(CommonTags.UserName, u.FirstName.HtmlEncode()),
            new TagValue(CommonTags.PortalUrl, serverRootPath)
        ];
    }
}

[Scope]
public sealed class StorageDecryptionErrorNotifyAction(TenantManager tenantManager) : NotifyAction(tenantManager)
{
    public override string ID => "storage_decryption_error";

    public override List<Pattern> Patterns
    {
        get =>
        [
            new EmailPattern(() => WebstudioNotifyPatternResource.subject_storage_decryption_error, () => WebstudioNotifyPatternResource.pattern_storage_decryption_error)
        ];
    }

    public void Init(UserInfo u, string serverRootPath)
    {
        Tags = [
            new TagValue(CommonTags.UserName, u.FirstName.HtmlEncode()),
            new TagValue(CommonTags.PortalUrl, serverRootPath)
        ];
    }
}

[Scope]
public sealed class SaasRoomInviteNotifyAction(StudioNotifyHelper studioNotifyHelper, TenantManager tenantManager) : NotifyAction(tenantManager)
{
    public override string ID => "saas_room_invite";

    // a caller can repeat PUT files/rooms/{id}/share and POST files/rooms/{id}/resend at will
    public override bool SuppressRepeats => true;

    // the link carries the account type the invitee joins with and is signed with the portal's alias, so a re-invite
    // with another type, or after the portal was renamed, is a new letter
    public override string[] DeduplicationTags => [CommonTags.InviteType, CommonTags.PortalAlias];

    public override List<Pattern> Patterns
    {
        get =>
        [
            new EmailPattern(() => WebstudioNotifyPatternResource.subject_saas_room_invite, () => WebstudioNotifyPatternResource.pattern_saas_room_invite)
        ];
    }

    public void Init(string culture, string roomTitle, string confirmationUrl, EmployeeType inviteType)
    {
        var cultureInfo = string.IsNullOrEmpty(culture) ? GetCulture(null) : new CultureInfo(culture);

        var orangeButtonText = WebstudioNotifyPatternResource.ResourceManager.GetString("ButtonAccept", cultureInfo);
        var txtTrulyYours = WebstudioNotifyPatternResource.ResourceManager.GetString("TrulyYoursText", cultureInfo);

        Tags = [
            new TagValue(CommonTags.Message, (roomTitle ?? WebstudioNotifyPatternResource.ResourceManager.GetString("PrivateRoomTitle", cultureInfo)).HtmlEncode()),
            new TagValue(CommonTags.InviteLink, confirmationUrl),
            new TagValue(CommonTags.InviteType, inviteType.ToStringFast()),
            new TagValue(CommonTags.PortalAlias, GetTenantAlias()),
            TagValues.OrangeButton(orangeButtonText, confirmationUrl),
            TagValues.TrulyYours(studioNotifyHelper, txtTrulyYours),
            new TagValue(CommonTags.Culture, cultureInfo.Name)
        ];
    }
}

[Scope]
public sealed class SaasLegacyAgentInviteNotifyAction(StudioNotifyHelper studioNotifyHelper, TenantManager tenantManager) : NotifyAction(tenantManager)
{
    public override string ID => "saas_agent_invite";

    // a caller can repeat PUT files/rooms/{id}/share and POST files/rooms/{id}/resend at will
    public override bool SuppressRepeats => true;

    // the link carries the account type the invitee joins with and is signed with the portal's alias, so a re-invite
    // with another type, or after the portal was renamed, is a new letter
    public override string[] DeduplicationTags => [CommonTags.InviteType, CommonTags.PortalAlias];

    public override List<Pattern> Patterns
    {
        get =>
        [
            new EmailPattern(() => WebstudioNotifyPatternResource.subject_saas_agent_invite, () => WebstudioNotifyPatternResource.pattern_saas_agent_invite)
        ];
    }

    public void Init(string culture, string roomTitle, string confirmationUrl, EmployeeType inviteType)
    {
        var cultureInfo = string.IsNullOrEmpty(culture) ? GetCulture(null) : new CultureInfo(culture);

        var orangeButtonText = WebstudioNotifyPatternResource.ResourceManager.GetString("ButtonAccept", cultureInfo);
        var txtTrulyYours = WebstudioNotifyPatternResource.ResourceManager.GetString("TrulyYoursText", cultureInfo);

        Tags = [
            new TagValue(CommonTags.Message, (roomTitle ?? WebstudioNotifyPatternResource.ResourceManager.GetString("PrivateRoomTitle", cultureInfo)).HtmlEncode()),
            new TagValue(CommonTags.InviteLink, confirmationUrl),
            new TagValue(CommonTags.InviteType, inviteType.ToStringFast()),
            new TagValue(CommonTags.PortalAlias, GetTenantAlias()),
            TagValues.OrangeButton(orangeButtonText, confirmationUrl),
            TagValues.TrulyYours(studioNotifyHelper, txtTrulyYours),
            new TagValue(CommonTags.Culture, cultureInfo.Name)
        ];
    }
}

[Scope]
public sealed class SaasRoomInviteExistingUserNotifyAction(StudioNotifyHelper studioNotifyHelper, TenantManager tenantManager) : NotifyAction(tenantManager)
{
    public override string ID => "saas_room_invite_existing_user";

    // a caller can repeat PUT files/rooms/{id}/share at will
    public override bool SuppressRepeats => true;

    // the room's address tells two rooms apart even in a letter that carries no room id: one sent by a node of the
    // previous version during an update, or queued before it; it is built from the room id, so a rename keeps it
    public override string[] DeduplicationTags => [CommonTags.InviteLink];

    public override List<Pattern> Patterns
    {
        get =>
        [
            new EmailPattern(() => WebstudioNotifyPatternResource.subject_saas_room_invite_existing_user, () => WebstudioNotifyPatternResource.pattern_saas_room_invite_existing_user)
        ];
    }

    public void Init(UserInfo user, string roomTitle, string roomUrl)
    {
        var cultureInfo = GetCulture(user);
        var orangeButtonText = WebstudioNotifyPatternResource.ResourceManager.GetString("ButtonJoinRoom", cultureInfo);
        var txtTrulyYours = WebstudioNotifyPatternResource.ResourceManager.GetString("TrulyYoursText", cultureInfo);

        Tags = [
            new TagValue(CommonTags.Message, (roomTitle ?? WebstudioNotifyPatternResource.ResourceManager.GetString("PrivateRoomTitle", cultureInfo)).HtmlEncode()),
            new TagValue(CommonTags.InviteLink, roomUrl),
            TagValues.OrangeButton(orangeButtonText, roomUrl),
            TagValues.TrulyYours(studioNotifyHelper, txtTrulyYours),
            new TagValue(CommonTags.Culture, cultureInfo.Name)
        ];
    }
}

[Scope]
public sealed class SaasLegacyAgentInviteExistingUserNotifyAction(StudioNotifyHelper studioNotifyHelper, TenantManager tenantManager) : NotifyAction(tenantManager)
{
    public override string ID => "saas_agent_invite_existing_user";

    // a caller can repeat PUT files/rooms/{id}/share at will
    public override bool SuppressRepeats => true;

    // the room's address tells two rooms apart even in a letter that carries no room id: one sent by a node of the
    // previous version during an update, or queued before it; it is built from the room id, so a rename keeps it
    public override string[] DeduplicationTags => [CommonTags.InviteLink];

    public override List<Pattern> Patterns
    {
        get =>
        [
            new EmailPattern(() => WebstudioNotifyPatternResource.subject_saas_agent_invite_existing_user, () => WebstudioNotifyPatternResource.pattern_saas_agent_invite_existing_user)
        ];
    }

    public void Init(UserInfo user, string roomTitle, string roomUrl)
    {
        var cultureInfo = GetCulture(user);
        var orangeButtonText = WebstudioNotifyPatternResource.ResourceManager.GetString("ButtonJoinAgent", cultureInfo);
        var txtTrulyYours = WebstudioNotifyPatternResource.ResourceManager.GetString("TrulyYoursText", cultureInfo);

        Tags = [
            new TagValue(CommonTags.Message, (roomTitle ?? WebstudioNotifyPatternResource.ResourceManager.GetString("PrivateRoomTitle", cultureInfo)).HtmlEncode()),
            new TagValue(CommonTags.InviteLink, roomUrl),
            TagValues.OrangeButton(orangeButtonText, roomUrl),
            TagValues.TrulyYours(studioNotifyHelper, txtTrulyYours),
            new TagValue(CommonTags.Culture, cultureInfo.Name)
        ];
    }
}

[Scope]
public sealed class SaasDocSpaceInviteNotifyAction(StudioNotifyHelper studioNotifyHelper, TenantManager tenantManager) : NotifyAction(tenantManager)
{
    public override string ID => "saas_docspace_invite";

    // a caller can repeat PUT people/invite at will
    public override bool SuppressRepeats => true;

    // the link carries the account type the invitee joins with and is signed with the portal's alias, so a re-invite
    // with another type, or after the portal was renamed, is a new letter
    public override string[] DeduplicationTags => [CommonTags.InviteType, CommonTags.PortalAlias];

    public override List<Pattern> Patterns
    {
        get =>
        [
            new EmailPattern(() => WebstudioNotifyPatternResource.subject_saas_docspace_invite, () => WebstudioNotifyPatternResource.pattern_saas_docspace_invite)
        ];
    }

    public void Init(string confirmationUrl, EmployeeType inviteType, string culture = "")
    {
        var cultureInfo = string.IsNullOrEmpty(culture) ? GetCulture(null) : new CultureInfo(culture);

        var orangeButtonText = WebstudioNotifyPatternResource.ResourceManager.GetString("ButtonAccept", cultureInfo);
        var txtTrulyYours = WebstudioNotifyPatternResource.ResourceManager.GetString("TrulyYoursText", cultureInfo);

        Tags = [

            new TagValue(CommonTags.InviteLink, confirmationUrl),
            new TagValue(CommonTags.InviteType, inviteType.ToStringFast()),
            new TagValue(CommonTags.PortalAlias, GetTenantAlias()),
            TagValues.OrangeButton(orangeButtonText, confirmationUrl),
            TagValues.TrulyYours(studioNotifyHelper, txtTrulyYours, true),
            new TagValue(CommonTags.TopGif, studioNotifyHelper.GetNotificationImageUrl("join_docspace.gif")),
            new TagValue(CommonTags.Culture, cultureInfo.Name)
        ];
    }
}

[Scope]
public sealed class SaasDocSpaceRegistrationNotifyAction(StudioNotifyHelper studioNotifyHelper, TenantManager tenantManager) : NotifyAction(tenantManager)
{
    public override string ID => "saas_docspace_registration";

    public override List<Pattern> Patterns
    {
        get =>
        [
            new EmailPattern(() => WebstudioNotifyPatternResource.subject_saas_docspace_registration, () => WebstudioNotifyPatternResource.pattern_saas_docspace_registration)
        ];
    }

    public void Init(string confirmationUrl, string culture = "")
    {
        var cultureInfo = string.IsNullOrEmpty(culture) ? GetCulture(null) : new CultureInfo(culture);

        var orangeButtonText = WebstudioNotifyPatternResource.ResourceManager.GetString("ButtonRegister", cultureInfo);
        var txtTrulyYours = WebstudioNotifyPatternResource.ResourceManager.GetString("TrulyYoursText", cultureInfo);

        Tags = [
            new TagValue(CommonTags.InviteLink, confirmationUrl),
            TagValues.OrangeButton(orangeButtonText, confirmationUrl),
            TagValues.TrulyYours(studioNotifyHelper, txtTrulyYours),
            new TagValue(CommonTags.Culture, cultureInfo.Name)
        ];
    }
}

[Scope]
public sealed class SaasAdminActivationV1NotifyAction(StudioNotifyHelper studioNotifyHelper, CommonLinkUtility commonLinkUtility, IUrlShortener urlShortener, TenantManager tenantManager) : NotifyAction(tenantManager)
{
    public override string ID => "saas_admin_activation_v1";

    public override List<Pattern> Patterns
    {
        get =>
        [
            new EmailPattern(() => WebstudioNotifyPatternResource.subject_saas_admin_activation_v1, () => WebstudioNotifyPatternResource.pattern_saas_admin_activation_v1)
        ];
    }

    public async Task Init(UserInfo u, DateTime? auditPasswordChangeEventDate)
    {
        var culture = GetCulture(u);

        ITagValue orangeButton = new TagValue("OrangeButton", "");
        ITagValue orangeButtonPwd = new TagValue("OrangeButtonPwd", "");

        if (u.ActivationStatus != EmployeeActivationStatus.Activated)
        {
            var confirmationUrl = commonLinkUtility.GetConfirmationEmailUrl(u.Email, ConfirmType.EmailActivation, null, u.Id);
            var orangeButtonText = WebstudioNotifyPatternResource.ResourceManager.GetString("ButtonConfirm", culture);
            orangeButton = TagValues.OrangeButton(orangeButtonText, await urlShortener.GetShortenLinkAsync(confirmationUrl));
        }
        else if (auditPasswordChangeEventDate.HasValue)
        {
            var hash = auditPasswordChangeEventDate.Value.ToString("s", CultureInfo.InvariantCulture);

            var confirmationUrl = commonLinkUtility.GetConfirmationEmailUrl(u.Email, ConfirmType.PasswordChange, hash, u.Id);
            var orangeButtonText = WebstudioNotifyPatternResource.ResourceManager.GetString("ButtonChangePassword", culture);
            orangeButtonPwd = TagValues.OrangeButton(orangeButtonText, await urlShortener.GetShortenLinkAsync(confirmationUrl), "OrangeButtonPwd");
        }

        var txtTrulyYours = WebstudioNotifyPatternResource.ResourceManager.GetString("TrulyYoursText", culture);

        Tags = [
            new TagValue(CommonTags.UserEmail, u.Email),
            new TagValue(CommonTags.UserName, u.FirstName.HtmlEncode()),
            orangeButton,
            orangeButtonPwd,
            TagValues.TrulyYours(studioNotifyHelper, txtTrulyYours, true),
            new TagValue(CommonTags.TopGif, studioNotifyHelper.GetNotificationImageUrl("welcome.gif")),
            new TagValue(CommonTags.Footer, "common"),
            new TagValue(CommonTags.Culture, culture.Name)
        ];
    }
}

[Scope]
public sealed class EnterpriseAdminActivationV1NotifyAction(StudioNotifyHelper studioNotifyHelper, CommonLinkUtility commonLinkUtility, IUrlShortener urlShortener, TenantManager tenantManager) : NotifyAction(tenantManager)
{
    public override string ID => "enterprise_admin_activation_v1";

    public override List<Pattern> Patterns
    {
        get =>
        [
            new EmailPattern(() => WebstudioNotifyPatternResource.subject_admin_activation_v1, () => WebstudioNotifyPatternResource.pattern_admin_activation_v1)
        ];
    }

    public async Task Init(UserInfo u)
    {
        var culture = GetCulture(u);

        ITagValue orangeButton = new TagValue("OrangeButton", "");

        if (u.ActivationStatus != EmployeeActivationStatus.Activated)
        {
            var confirmationUrl = commonLinkUtility.GetConfirmationEmailUrl(u.Email, ConfirmType.EmailActivation, null, u.Id);
            var orangeButtonText = WebstudioNotifyPatternResource.ResourceManager.GetString("ButtonConfirm", culture);
            orangeButton = TagValues.OrangeButton(orangeButtonText, await urlShortener.GetShortenLinkAsync(confirmationUrl));
        }

        var txtTrulyYours = WebstudioNotifyPatternResource.ResourceManager.GetString("TrulyYoursText", culture);

        Tags =
        [
            new TagValue(CommonTags.UserEmail, u.Email),
            new TagValue(CommonTags.UserName, u.FirstName.HtmlEncode()),
            orangeButton,
            TagValues.TrulyYours(studioNotifyHelper, txtTrulyYours, true),
            new TagValue(CommonTags.TopGif, studioNotifyHelper.GetNotificationImageUrl("welcome.gif")),
            new TagValue(CommonTags.Footer, null),
            new TagValue(CommonTags.Culture, culture.Name)
        ];
    }
}

[Scope]
public sealed class EnterpriseWhitelabelAdminActivationV1NotifyAction(StudioNotifyHelper studioNotifyHelper, CommonLinkUtility commonLinkUtility, IUrlShortener urlShortener, TenantManager tenantManager) : NotifyAction(tenantManager)
{
    public override string ID => "enterprise_whitelabel_admin_activation_v1";

    public override List<Pattern> Patterns
    {
        get =>
        [
            new EmailPattern(() => WebstudioNotifyPatternResource.subject_admin_activation_v1, () => WebstudioNotifyPatternResource.pattern_admin_activation_v1)
        ];
    }

    public async Task Init(UserInfo u)
    {
        var culture = GetCulture(u);

        ITagValue orangeButton = new TagValue("OrangeButton", "");

        if (u.ActivationStatus != EmployeeActivationStatus.Activated)
        {
            var confirmationUrl = commonLinkUtility.GetConfirmationEmailUrl(u.Email, ConfirmType.EmailActivation, null, u.Id);
            var orangeButtonText = WebstudioNotifyPatternResource.ResourceManager.GetString("ButtonConfirm", culture);
            orangeButton = TagValues.OrangeButton(orangeButtonText, await urlShortener.GetShortenLinkAsync(confirmationUrl));
        }

        var txtTrulyYours = WebstudioNotifyPatternResource.ResourceManager.GetString("TrulyYoursText", culture);

        Tags =
        [
            new TagValue(CommonTags.UserEmail, u.Email),
            new TagValue(CommonTags.UserName, u.FirstName.HtmlEncode()),
            orangeButton,
            TagValues.TrulyYours(studioNotifyHelper, txtTrulyYours, true),
            new TagValue(CommonTags.TopGif, studioNotifyHelper.GetNotificationImageUrl("welcome.gif")),
            new TagValue(CommonTags.Footer, null),
            new TagValue(CommonTags.Culture, culture.Name)
        ];
    }
}

[Scope]
public sealed class OpensourceAdminActivationV1NotifyAction(StudioNotifyHelper studioNotifyHelper, CommonLinkUtility commonLinkUtility, IUrlShortener urlShortener, TenantManager tenantManager) : NotifyAction(tenantManager)
{
    public override string ID => "opensource_admin_activation_v1";

    public override List<Pattern> Patterns
    {
        get =>
        [
            new EmailPattern(() => WebstudioNotifyPatternResource.subject_admin_activation_v1, () => WebstudioNotifyPatternResource.pattern_admin_activation_v1)
        ];
    }

    public async Task Init(UserInfo u)
    {
        var culture = GetCulture(u);

        ITagValue orangeButton = new TagValue("OrangeButton", "");

        if (u.ActivationStatus != EmployeeActivationStatus.Activated)
        {
            var confirmationUrl = commonLinkUtility.GetConfirmationEmailUrl(u.Email, ConfirmType.EmailActivation, null, u.Id);
            var orangeButtonText = WebstudioNotifyPatternResource.ResourceManager.GetString("ButtonConfirm", culture);
            orangeButton = TagValues.OrangeButton(orangeButtonText, await urlShortener.GetShortenLinkAsync(confirmationUrl));
        }

        var txtTrulyYours = WebstudioNotifyPatternResource.ResourceManager.GetString("TrulyYoursText", culture);

        Tags =
        [
            new TagValue(CommonTags.UserEmail, u.Email),
            new TagValue(CommonTags.UserName, u.FirstName.HtmlEncode()),
            orangeButton,
            TagValues.TrulyYours(studioNotifyHelper, txtTrulyYours, true),
            new TagValue(CommonTags.TopGif, studioNotifyHelper.GetNotificationImageUrl("welcome.gif")),
            new TagValue(CommonTags.Footer, "opensource"),
            new TagValue(CommonTags.Culture, culture.Name)
        ];
    }
}

[Scope]
public sealed class SaasAdminWelcomeV1NotifyAction(CommonLinkUtility commonLinkUtility, StudioNotifyHelper studioNotifyHelper, TenantManager tenantManager) : NotifyAction(tenantManager)
{
    public override string ID => "saas_admin_welcome_v1";

    public override List<Pattern> Patterns
    {
        get =>
        [
            new EmailPattern(() => WebstudioNotifyPatternResource.subject_saas_admin_welcome_v1, () => WebstudioNotifyPatternResource.pattern_saas_admin_welcome_v1)
        ];
    }

    public void Init(UserInfo newUserInfo)
    {
        var culture = GetCulture(newUserInfo);
        var orangeButtonText = WebstudioNotifyPatternResource.ResourceManager.GetString("ButtonUpgrade", culture);

        Tags = [
            new TagValue(CommonTags.Footer, "common"),
            new TagValue(CommonTags.UserName, newUserInfo.FirstName.HtmlEncode()),
            new TagValue(CommonTags.PricingPage, commonLinkUtility.GetFullAbsolutePath("~/billing/overview")),
            TagValues.OrangeButton(orangeButtonText, commonLinkUtility.GetFullAbsolutePath("~/billing/overview")),
            TagValues.TrulyYours(studioNotifyHelper, WebstudioNotifyPatternResource.ResourceManager.GetString("TrulyYoursText", GetCulture(newUserInfo)), true),
            new TagValue(CommonTags.TopGif, studioNotifyHelper.GetNotificationImageUrl("discover_business_subscription.gif"))
        ];
    }
}




/// <summary>
/// The letters of the portal retention policy. None of them is on a schedule of its own:
/// <see cref="PortalRetentionJob"/> decides the day and the letter, and hands over the category and
/// the decision through <see cref="Init"/>, which is where the dates the letter discloses come from.
/// </summary>
public abstract class PortalRetentionNotifyAction(
    UserManager userManager,
    StudioNotifyHelper studioNotifyHelper,
    ITariffService tariffService,
    CommonLinkUtility commonLinkUtility,
    TenantUtil tenantUtil,
    PeriodicNotifyAction periodicNotifyAction,
    TenantManager tenantManager)
    : BasePeriodicNotifyAction(userManager, studioNotifyHelper, tariffService, periodicNotifyAction, tenantManager)
{
    protected CommonLinkUtility CommonLinkUtility => commonLinkUtility;

    protected PortalRetentionCategory Category { get; private set; }

    protected PortalRetentionDecision Decision { get; private set; }

    /// <summary>
    /// The portal's address as it was before the removal renamed it, for the letter that names a portal
    /// already gone; null for every other letter.
    /// </summary>
    protected string PortalDomain { get; private set; }

    public void Init(PortalRetentionCategory category, PortalRetentionDecision decision, string portalDomain = null)
    {
        Category = category;
        Decision = decision;
        PortalDomain = portalDomain;
    }

    /// <summary>Never by itself: the retention job sends these letters when its schedule says so.</summary>
    public override Task<bool> ShouldSendAsync(PeriodicLetterContext context)
    {
        return Task.FromResult(false);
    }

    protected override bool ToOwner => true;

    /// <summary>Whoever paid for the portal hears about it too.</summary>
    protected override bool ToPayer => FormerPaying;

    /// <summary>
    /// The block and the deletion are announced whatever the recipient's notification settings say, and the
    /// settings page is out of reach anyway once the portal is blocked or gone.
    /// </summary>
    protected sealed override bool OffersUnsubscribe => false;

    /// <summary>
    /// Whether the portal's paid tariff lapsed. Such a portal is counted from the end of its subscription,
    /// not from its last activity, and comes back unpaid, so its letters speak of the subscription.
    /// </summary>
    protected bool FormerPaying => Category is PortalRetentionCategory.FormerPaying or PortalRetentionCategory.FormerPayingWithBalance;

    /// <summary>
    /// Whether the owner may unblock the portal from the letter. A portal that has paid, or still has
    /// money on its wallet, may; a free one is unblocked through support.
    /// </summary>
    protected bool CanUnblock => Category != PortalRetentionCategory.Free;

    /// <summary>A switch the letter's text branches on, in the form its <c>#if</c> compares with.</summary>
    protected static TagValue Flag(string tag, bool value)
    {
        return new TagValue(tag, value ? "True" : "False");
    }

    /// <summary>A day the letter discloses, written out in the recipient's culture.</summary>
    protected static TagValue Date(string tag, DateTime date, CultureInfo culture)
    {
        return new TagValue(tag, date.ConvertNumerals("D", culture));
    }

    /// <summary>
    /// The day of the block or the deletion, written out in the recipient's culture and in the portal's
    /// time zone. See <see cref="PortalDay"/>.
    /// </summary>
    protected TagValue Deadline(string tag, DateTime utcDay, PeriodicLetterContext context, CultureInfo culture)
    {
        return new TagValue(tag, PortalDay(utcDay, context).ConvertNumerals("D", culture));
    }

    /// <summary>The same day as <see cref="Deadline"/>, as month and day only.</summary>
    protected TagValue ShortDeadline(string tag, DateTime utcDay, PeriodicLetterContext context, CultureInfo culture)
    {
        return new TagValue(tag, PortalDay(utcDay, context).ConvertNumerals("M", culture));
    }

    /// <summary>
    /// The policy counts in UTC days and acts on the first run of that day, so a deadline is the local day
    /// on which that UTC day begins. West of UTC that is the day before: the letter then names a day that
    /// ends before the job can act, never one it acts on before the reader's day is over.
    /// </summary>
    private DateTime PortalDay(DateTime utcDay, PeriodicLetterContext context)
    {
        return tenantUtil.DateTimeFromUtc(context.Tenant.TimeZone, DateTime.SpecifyKind(utcDay.Date, DateTimeKind.Utc)).Date;
    }
}

/// <summary>
/// A warning before the block. Each names the day of the block and of the deletion; what differs is what
/// the reader is asked to do, which is the letter's own part.
/// </summary>
public abstract class PortalRetentionWarningNotifyAction(
    UserManager userManager,
    StudioNotifyHelper studioNotifyHelper,
    ITariffService tariffService,
    CommonLinkUtility commonLinkUtility,
    TenantUtil tenantUtil,
    PeriodicNotifyAction periodicNotifyAction,
    TenantManager tenantManager)
    : PortalRetentionNotifyAction(userManager, studioNotifyHelper, tariffService, commonLinkUtility, tenantUtil, periodicNotifyAction, tenantManager)
{
    protected sealed override Task AddTagsAsync(PeriodicLetterContext context, UserInfo user, CultureInfo culture, List<ITagValue> tags)
    {
        tags.Add(Deadline("BlockDate", Decision.BlockOn, context, culture));
        tags.Add(ShortDeadline("BlockDateShort", Decision.BlockOn, context, culture));
        tags.Add(Deadline("DeleteDate", Decision.DeleteOn, context, culture));

        AddWarningTags(context, culture, tags);

        return Task.CompletedTask;
    }

    /// <summary>What the reader is asked to do, and anything else only this warning says.</summary>
    protected abstract void AddWarningTags(PeriodicLetterContext context, CultureInfo culture, List<ITagValue> tags);
}

/// <summary>A free portal nobody has used for a month: when it is blocked, and when it is deleted.</summary>
[Scope]
public sealed class SaasOwnerRetentionInactivityWarningNotifyAction(
    UserManager userManager,
    StudioNotifyHelper studioNotifyHelper,
    ITariffService tariffService,
    CommonLinkUtility commonLinkUtility,
    TenantUtil tenantUtil,
    PeriodicNotifyAction periodicNotifyAction,
    TenantManager tenantManager)
    : PortalRetentionWarningNotifyAction(userManager, studioNotifyHelper, tariffService, commonLinkUtility, tenantUtil, periodicNotifyAction, tenantManager)
{
    public override string ID => "saas_owner_retention_inactivity_warning";

    public override List<Pattern> Patterns
    {
        get =>
        [
            new EmailPattern(() => WebstudioNotifyPatternResource.subject_saas_owner_retention_inactivity_warning, () => WebstudioNotifyPatternResource.pattern_saas_owner_retention_inactivity_warning)
        ];
    }

    protected override void AddWarningTags(PeriodicLetterContext context, CultureInfo culture, List<ITagValue> tags)
    {
        tags.Add(TagValues.OrangeButton(Resource("ButtonKeepPortal", culture), CommonLinkUtility.GetFullAbsolutePath("~")));
    }
}

/// <summary>A portal whose paid tariff lapsed and was not renewed: when it is blocked, and when it is deleted.</summary>
[Scope]
public sealed class SaasOwnerRetentionUnpaidWarningNotifyAction(
    UserManager userManager,
    StudioNotifyHelper studioNotifyHelper,
    ITariffService tariffService,
    CommonLinkUtility commonLinkUtility,
    TenantUtil tenantUtil,
    PeriodicNotifyAction periodicNotifyAction,
    TenantManager tenantManager)
    : PortalRetentionWarningNotifyAction(userManager, studioNotifyHelper, tariffService, commonLinkUtility, tenantUtil, periodicNotifyAction, tenantManager)
{
    public override string ID => "saas_owner_retention_unpaid_warning";

    public override List<Pattern> Patterns
    {
        get =>
        [
            new EmailPattern(() => WebstudioNotifyPatternResource.subject_saas_owner_retention_unpaid_warning, () => WebstudioNotifyPatternResource.pattern_saas_owner_retention_unpaid_warning)
        ];
    }

    protected override void AddWarningTags(PeriodicLetterContext context, CultureInfo culture, List<ITagValue> tags)
    {
        tags.Add(Date("DueDate", context.DueDate, culture));
        tags.Add(TagValues.OrangeButton(Resource("ButtonRenewNow", culture), CommonLinkUtility.GetFullAbsolutePath("~/billing/overview")));
    }
}

/// <summary>
/// An unused portal that still has money on its wallet: the money goes with the portal, and the letter
/// says by when. A free portal is told to sign in, which starts its count again. A portal whose paid
/// tariff lapsed is counted from the due date, so signing in changes nothing for it, and it is told to
/// renew instead.
/// </summary>
[Scope]
public sealed class SaasOwnerRetentionWalletWarningNotifyAction(
    UserManager userManager,
    StudioNotifyHelper studioNotifyHelper,
    ITariffService tariffService,
    CommonLinkUtility commonLinkUtility,
    TenantUtil tenantUtil,
    PeriodicNotifyAction periodicNotifyAction,
    TenantManager tenantManager)
    : PortalRetentionWarningNotifyAction(userManager, studioNotifyHelper, tariffService, commonLinkUtility, tenantUtil, periodicNotifyAction, tenantManager)
{
    public override string ID => "saas_owner_retention_wallet_warning";

    public override List<Pattern> Patterns
    {
        get =>
        [
            new EmailPattern(() => WebstudioNotifyPatternResource.subject_saas_owner_retention_wallet_warning, () => WebstudioNotifyPatternResource.pattern_saas_owner_retention_wallet_warning)
        ];
    }

    protected override void AddWarningTags(PeriodicLetterContext context, CultureInfo culture, List<ITagValue> tags)
    {
        tags.Add(Flag("Unpaid", FormerPaying));
        tags.Add(new TagValue("URL1", CommonLinkUtility.GetFullAbsolutePath("~/billing/wallet")));

        if (FormerPaying)
        {
            tags.Add(Date("DueDate", context.DueDate, culture));
            tags.Add(TagValues.OrangeButton(Resource("ButtonRenewNow", culture), CommonLinkUtility.GetFullAbsolutePath("~/billing/overview")));
        }
        else
        {
            tags.Add(TagValues.OrangeButton(Resource("ButtonKeepSpaceAndFunds", culture), CommonLinkUtility.GetFullAbsolutePath("~")));
        }
    }
}

/// <summary>
/// A letter about a blocked portal: the block itself and the reminders before the deletion. Each names
/// the day of the deletion and the way back - the unblocking link for the owner of a portal that has
/// paid or still has money on its wallet, support for everyone else.
/// </summary>
public abstract class PortalRetentionBlockedLetterNotifyAction(
    UserManager userManager,
    StudioNotifyHelper studioNotifyHelper,
    ITariffService tariffService,
    CommonLinkUtility commonLinkUtility,
    SettingsManager settingsManager,
    TenantUtil tenantUtil,
    PeriodicNotifyAction periodicNotifyAction,
    TenantManager tenantManager)
    : PortalRetentionNotifyAction(userManager, studioNotifyHelper, tariffService, commonLinkUtility, tenantUtil, periodicNotifyAction, tenantManager)
{
    protected override async Task AddTagsAsync(PeriodicLetterContext context, UserInfo user, CultureInfo culture, List<ITagValue> tags)
    {
        tags.Add(Deadline("DeleteDate", Decision.DeleteOn, context, culture));
        tags.Add(ShortDeadline("DeleteDateShort", Decision.DeleteOn, context, culture));
        tags.Add(Flag("Unpaid", FormerPaying));

        await AddWayBackTagsAsync(context, user, culture, tags);
    }

    /// <summary>
    /// The unblocking button, or the button that sends the reader to support instead. Only the owner of a
    /// portal that may be unblocked from the letter gets the link: it signs its holder in as the owner, so
    /// it never goes to anyone else - the payer of a lapsed portal is sent to support like the owner of a
    /// free one. The link is tied to this block and stops working with the next one.
    /// </summary>
    private async Task AddWayBackTagsAsync(PeriodicLetterContext context, UserInfo user, CultureInfo culture, List<ITagValue> tags)
    {
        var canUnblock = CanUnblock && user.Id == context.Tenant.OwnerId;

        tags.Add(Flag("CanUnblock", canUnblock));

        if (canUnblock)
        {
            tags.Add(TagValues.OrangeButton(Resource("ButtonUnblockPortal", culture),
                CommonLinkUtility.GetConfirmationEmailUrl(user.Email, ConfirmType.PortalUnblock, CommonLinkUtility.GetPortalUnblockKeyPostfix(context.Tenant))));

            return;
        }

        // An installation with support links switched off gets no button rather than one that leads nowhere.
        var supportLink = await CommonLinkUtility.GetSupportLinkAsync(settingsManager);

        tags.Add(string.IsNullOrEmpty(supportLink)
            ? new TagValue("OrangeButton", string.Empty)
            : TagValues.OrangeButton(Resource("ButtonContactSupport", culture), supportLink));
    }
}

/// <summary>
/// The portal has just been blocked. The owner of a portal that has paid, or still has money on its
/// wallet, gets the link that unblocks it; the owner of a free one is sent to support.
/// </summary>
[Scope]
public sealed class SaasOwnerRetentionBlockedNotifyAction(
    UserManager userManager,
    StudioNotifyHelper studioNotifyHelper,
    ITariffService tariffService,
    CommonLinkUtility commonLinkUtility,
    SettingsManager settingsManager,
    TenantUtil tenantUtil,
    PeriodicNotifyAction periodicNotifyAction,
    TenantManager tenantManager)
    : PortalRetentionBlockedLetterNotifyAction(userManager, studioNotifyHelper, tariffService, commonLinkUtility, settingsManager, tenantUtil, periodicNotifyAction, tenantManager)
{
    public override string ID => "saas_owner_retention_blocked";

    public override List<Pattern> Patterns
    {
        get =>
        [
            new EmailPattern(() => WebstudioNotifyPatternResource.subject_saas_owner_retention_blocked, () => WebstudioNotifyPatternResource.pattern_saas_owner_retention_blocked)
        ];
    }
}

/// <summary>
/// A blocked portal is about to be deleted. The two reminders share their text, which says whether this
/// is the last one; each has a subject of its own.
/// </summary>
/// <remarks>
/// Two actions rather than one with a subject chosen from its state: the engine reads an action's
/// patterns when it processes the queued letter, by which time the same instance may already be
/// preparing the letter of another portal.
/// </remarks>
public abstract class PortalRetentionDeletionReminderNotifyAction(
    UserManager userManager,
    StudioNotifyHelper studioNotifyHelper,
    ITariffService tariffService,
    CommonLinkUtility commonLinkUtility,
    SettingsManager settingsManager,
    TenantUtil tenantUtil,
    PeriodicNotifyAction periodicNotifyAction,
    TenantManager tenantManager)
    : PortalRetentionBlockedLetterNotifyAction(userManager, studioNotifyHelper, tariffService, commonLinkUtility, settingsManager, tenantUtil, periodicNotifyAction, tenantManager)
{
    /// <summary>Whether this is the last reminder before the deletion rather than the earlier one.</summary>
    protected abstract bool Final { get; }

    protected sealed override async Task AddTagsAsync(PeriodicLetterContext context, UserInfo user, CultureInfo culture, List<ITagValue> tags)
    {
        await base.AddTagsAsync(context, user, culture, tags);

        tags.Add(Flag("FinalNotice", Final));
    }
}

/// <summary>The earlier reminder, a month before the deletion; another one follows it.</summary>
[Scope]
public sealed class SaasOwnerRetentionDeletionReminderNotifyAction(
    UserManager userManager,
    StudioNotifyHelper studioNotifyHelper,
    ITariffService tariffService,
    CommonLinkUtility commonLinkUtility,
    SettingsManager settingsManager,
    TenantUtil tenantUtil,
    PeriodicNotifyAction periodicNotifyAction,
    TenantManager tenantManager)
    : PortalRetentionDeletionReminderNotifyAction(userManager, studioNotifyHelper, tariffService, commonLinkUtility, settingsManager, tenantUtil, periodicNotifyAction, tenantManager)
{
    public override string ID => "saas_owner_retention_deletion_reminder";

    public override List<Pattern> Patterns
    {
        get =>
        [
            new EmailPattern(() => WebstudioNotifyPatternResource.subject_saas_owner_retention_deletion_reminder, () => WebstudioNotifyPatternResource.pattern_saas_owner_retention_deletion_reminder)
        ];
    }

    protected override bool Final => false;
}

/// <summary>The last reminder, a week before the deletion: the last chance to keep the portal.</summary>
[Scope]
public sealed class SaasOwnerRetentionFinalReminderNotifyAction(
    UserManager userManager,
    StudioNotifyHelper studioNotifyHelper,
    ITariffService tariffService,
    CommonLinkUtility commonLinkUtility,
    SettingsManager settingsManager,
    TenantUtil tenantUtil,
    PeriodicNotifyAction periodicNotifyAction,
    TenantManager tenantManager)
    : PortalRetentionDeletionReminderNotifyAction(userManager, studioNotifyHelper, tariffService, commonLinkUtility, settingsManager, tenantUtil, periodicNotifyAction, tenantManager)
{
    public override string ID => "saas_owner_retention_final_reminder";

    public override List<Pattern> Patterns
    {
        get =>
        [
            new EmailPattern(() => WebstudioNotifyPatternResource.subject_saas_owner_retention_final_reminder, () => WebstudioNotifyPatternResource.pattern_saas_owner_retention_deletion_reminder)
        ];
    }

    protected override bool Final => true;
}

/// <summary>The portal has been deleted by the retention policy.</summary>
[Scope]
public sealed class SaasOwnerRetentionDeletedNotifyAction(
    UserManager userManager,
    StudioNotifyHelper studioNotifyHelper,
    ITariffService tariffService,
    ExternalResourceSettingsHelper externalResources,
    CommonLinkUtility commonLinkUtility,
    TenantUtil tenantUtil,
    PeriodicNotifyAction periodicNotifyAction,
    TenantManager tenantManager)
    : PortalRetentionNotifyAction(userManager, studioNotifyHelper, tariffService, commonLinkUtility, tenantUtil, periodicNotifyAction, tenantManager)
{
    public override string ID => "saas_owner_retention_deleted";

    public override List<Pattern> Patterns
    {
        get =>
        [
            new EmailPattern(() => WebstudioNotifyPatternResource.subject_saas_owner_retention_deleted, () => WebstudioNotifyPatternResource.pattern_saas_owner_retention_deleted)
        ];
    }

    protected override Task AddTagsAsync(PeriodicLetterContext context, UserInfo user, CultureInfo culture, List<ITagValue> tags)
    {
        // The portal is gone, so it is named by the address it had, not linked to.
        tags.Add(new TagValue("PortalName", PortalDomain ?? new Uri(CommonLinkUtility.GetFullAbsolutePath("~")).Host));
        tags.Add(Flag("Unpaid", FormerPaying));
        tags.Add(TagValues.OrangeButton(Resource("ButtonShareFeedback", culture), externalResources.Site.GetRegionalFullEntry("registrationcanceled", culture)));
        tags.Add(new TagValue("URL1", externalResources.Common.GetRegionalFullEntry("legalterms", culture)));
        tags.Add(new TagValue("URL2", externalResources.Site.GetRegionalDomain(culture)));
        tags.Add(new TagValue(CommonTags.TopGif, NotifyHelper.GetNotificationImageUrl("docspace_deleted.gif")));

        return Task.CompletedTask;
    }
}

/// <summary>
/// Tells support that the retention policy has blocked a portal that has paid or still has money on its
/// wallet, so a manager can step in before it is deleted. It carries no unblocking link: that link signs
/// its holder in as the owner, so it only ever goes to the owner.
/// </summary>
[Scope]
public sealed class PortalRetentionBlockedToSupportNotifyAction(
    DisplayUserSettingsHelper displayUserSettingsHelper,
    TenantManager tenantManager) : NotifyAction(tenantManager)
{
    public override string ID => "portal_retention_blocked_to_support";

    public override List<Pattern> Patterns
    {
        get =>
        [
            new EmailPattern(() => WebstudioNotifyPatternResource.subject_portal_retention_blocked_to_support, () => WebstudioNotifyPatternResource.pattern_portal_retention_blocked_to_support)
        ];
    }

    public void Init(UserInfo owner, string tenantDomain, PortalRetentionCategory category, DateTime deleteOn)
    {
        Tags =
        [
            new TagValue(CommonTags.PortalUrl, tenantDomain),
            new TagValue(CommonTags.UserEmail, owner.Email),
            new TagValue(CommonTags.UserName, owner.DisplayUserName(displayUserSettingsHelper)),
            new TagValue("Category", category.ToString()),
            new TagValue("DeleteDate", deleteOn.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)),
            new TagValue(CommonTags.Footer, null),
            TagValues.WithoutUnsubscribe()
        ];
    }
}


[Scope]
public sealed class SaasUserWelcomeV1NotifyAction(StudioNotifyHelper studioNotifyHelper, CommonLinkUtility commonLinkUtility, TenantManager tenantManager) : NotifyAction(tenantManager)
{
    public override string ID => "saas_user_welcome_v1";

    public override List<Pattern> Patterns
    {
        get =>
        [
            new EmailPattern(() => WebstudioNotifyPatternResource.subject_user_welcome_v1, () => WebstudioNotifyPatternResource.pattern_user_welcome_v1)
        ];
    }

    public void Init(UserInfo newUserInfo)
    {
        var culture = GetCulture(newUserInfo);
        var orangeButtonText = WebstudioNotifyPatternResource.ResourceManager.GetString("ButtonGetStarted", culture);
        var txtTrulyYours = WebstudioNotifyPatternResource.ResourceManager.GetString("TrulyYoursText", culture);

        Tags =
        [
            new TagValue(CommonTags.UserName, newUserInfo.FirstName.HtmlEncode()),
            TagValues.OrangeButton(orangeButtonText, commonLinkUtility.GetFullAbsolutePath("~").TrimEnd('/')),
            TagValues.TrulyYours(studioNotifyHelper, txtTrulyYours),
            new TagValue(CommonTags.TopGif, studioNotifyHelper.GetNotificationImageUrl("welcome.gif")),
            new TagValue(CommonTags.Footer, "social")
        ];
    }
}

[Scope]
public sealed class EnterpriseUserWelcomeV1NotifyAction(StudioNotifyHelper studioNotifyHelper, CommonLinkUtility commonLinkUtility, TenantManager tenantManager) : NotifyAction(tenantManager)
{
    public override string ID => "enterprise_user_welcome_v1";

    public override List<Pattern> Patterns
    {
        get =>
        [
            new EmailPattern(() => WebstudioNotifyPatternResource.subject_user_welcome_v1, () => WebstudioNotifyPatternResource.pattern_user_welcome_v1)
        ];
    }

    public void Init(UserInfo newUserInfo)
    {
        var culture = GetCulture(newUserInfo);
        var orangeButtonText = WebstudioNotifyPatternResource.ResourceManager.GetString("ButtonGetStarted", culture);
        var txtTrulyYours = WebstudioNotifyPatternResource.ResourceManager.GetString("TrulyYoursText", culture);

        Tags =
        [
            new TagValue(CommonTags.UserName, newUserInfo.FirstName.HtmlEncode()),
            TagValues.OrangeButton(orangeButtonText, commonLinkUtility.GetFullAbsolutePath("~").TrimEnd('/')),
            TagValues.TrulyYours(studioNotifyHelper, txtTrulyYours),
            new TagValue(CommonTags.TopGif, studioNotifyHelper.GetNotificationImageUrl("welcome.gif")),
            new TagValue(CommonTags.Footer, null)
        ];
    }
}

[Scope]
public sealed class EnterpriseWhitelabelUserWelcomeV1NotifyAction(StudioNotifyHelper studioNotifyHelper, CommonLinkUtility commonLinkUtility, TenantManager tenantManager) : NotifyAction(tenantManager)
{
    public override string ID => "enterprise_whitelabel_user_welcome_v1";

    public override List<Pattern> Patterns
    {
        get =>
        [
            new EmailPattern(() => WebstudioNotifyPatternResource.subject_user_welcome_v1, () => WebstudioNotifyPatternResource.pattern_user_welcome_v1)
        ];
    }

    public void Init(UserInfo newUserInfo)
    {
        var culture = GetCulture(newUserInfo);
        var orangeButtonText = WebstudioNotifyPatternResource.ResourceManager.GetString("ButtonGetStarted", culture);
        var txtTrulyYours = WebstudioNotifyPatternResource.ResourceManager.GetString("TrulyYoursText", culture);

        Tags =
        [
            new TagValue(CommonTags.UserName, newUserInfo.FirstName.HtmlEncode()),
            TagValues.OrangeButton(orangeButtonText, commonLinkUtility.GetFullAbsolutePath("~").TrimEnd('/')),
            TagValues.TrulyYours(studioNotifyHelper, txtTrulyYours),
            new TagValue(CommonTags.TopGif, studioNotifyHelper.GetNotificationImageUrl("welcome.gif")),
            new TagValue(CommonTags.Footer, null)
        ];
    }
}

[Scope]
public sealed class EnterpriseWhitelabelUserWelcomeCustomModeV1NotifyAction(StudioNotifyHelper studioNotifyHelper, CommonLinkUtility commonLinkUtility, TenantManager tenantManager) : NotifyAction(tenantManager)
{
    public override string ID => "enterprise_whitelabel_user_welcome_custom_mode_v1";

    public override List<Pattern> Patterns
    {
        get =>
        [
            new EmailPattern(() => WebstudioNotifyPatternResource.subject_user_welcome_v1, () => WebstudioNotifyPatternResource.pattern_user_welcome_v1)
        ];
    }

    public void Init(UserInfo newUserInfo)
    {
        var culture = GetCulture(newUserInfo);
        var orangeButtonText = WebstudioNotifyPatternResource.ResourceManager.GetString("ButtonGetStarted", culture);
        var txtTrulyYours = WebstudioNotifyPatternResource.ResourceManager.GetString("TrulyYoursText", culture);

        Tags =
        [
            new TagValue(CommonTags.UserName, newUserInfo.FirstName.HtmlEncode()),
            TagValues.OrangeButton(orangeButtonText, commonLinkUtility.GetFullAbsolutePath("~").TrimEnd('/')),
            TagValues.TrulyYours(studioNotifyHelper, txtTrulyYours),
            new TagValue(CommonTags.TopGif, studioNotifyHelper.GetNotificationImageUrl("welcome.gif")),
            new TagValue(CommonTags.Footer, null)
        ];
    }
}

[Scope]
public sealed class OpensourceUserWelcomeV1NotifyAction(StudioNotifyHelper studioNotifyHelper, CommonLinkUtility commonLinkUtility, TenantManager tenantManager) : NotifyAction(tenantManager)
{
    public override string ID => "opensource_user_welcome_v1";

    public override List<Pattern> Patterns
    {
        get =>
        [
            new EmailPattern(() => WebstudioNotifyPatternResource.subject_user_welcome_v1, () => WebstudioNotifyPatternResource.pattern_user_welcome_v1)
        ];
    }

    public void Init(UserInfo newUserInfo)
    {
        var culture = GetCulture(newUserInfo);
        var orangeButtonText = WebstudioNotifyPatternResource.ResourceManager.GetString("ButtonGetStarted", culture);
        var txtTrulyYours = WebstudioNotifyPatternResource.ResourceManager.GetString("TrulyYoursText", culture);

        Tags =
        [
            new TagValue(CommonTags.UserName, newUserInfo.FirstName.HtmlEncode()),
            TagValues.OrangeButton(orangeButtonText, commonLinkUtility.GetFullAbsolutePath("~").TrimEnd('/')),
            TagValues.TrulyYours(studioNotifyHelper, txtTrulyYours),
            new TagValue(CommonTags.TopGif, studioNotifyHelper.GetNotificationImageUrl("welcome.gif")),
            new TagValue(CommonTags.Footer, "opensource")
        ];
    }
}

[Scope]
public sealed class SaasUserActivationV1NotifyAction(StudioNotifyHelper studioNotifyHelper, IUrlShortener urlShortener, CommonLinkUtility commonLinkUtility, TenantManager tenantManager) : NotifyAction(tenantManager)
{
    public override string ID => "saas_user_activation_v1";

    public override List<Pattern> Patterns
    {
        get =>
        [
            new EmailPattern(() => WebstudioNotifyPatternResource.subject_user_activation_v1, () => WebstudioNotifyPatternResource.pattern_user_activation_v1)
        ];
    }

    public async Task Init(UserInfo newUserInfo)
    {
        var confirmationUrl = await GenerateActivationConfirmUrlAsync(newUserInfo);
        var culture = GetCulture(newUserInfo);
        var orangeButtonText = WebstudioNotifyPatternResource.ResourceManager.GetString("ButtonAccept", culture);
        var txtTrulyYours = WebstudioNotifyPatternResource.ResourceManager.GetString("TrulyYoursText", culture);

        Tags =
        [
            TagValues.OrangeButton(orangeButtonText, confirmationUrl),
            TagValues.TrulyYours(studioNotifyHelper, txtTrulyYours),
            new TagValue(CommonTags.TopGif, studioNotifyHelper.GetNotificationImageUrl("join_docspace.gif")),
            new TagValue(CommonTags.Footer, "social")
        ];
    }

    private async Task<string> GenerateActivationConfirmUrlAsync(UserInfo user)
    {
        var confirmUrl = commonLinkUtility.GetConfirmationEmailUrl(user.Email, ConfirmType.Activation, user.Id, user.Id);

        return await urlShortener.GetShortenLinkAsync(confirmUrl + $"&firstname={HttpUtility.UrlEncode(user.FirstName)}&lastname={HttpUtility.UrlEncode(user.LastName)}");
    }
}

[Scope]
public sealed class EnterpriseUserActivationV1NotifyAction(StudioNotifyHelper studioNotifyHelper, IUrlShortener urlShortener, CommonLinkUtility commonLinkUtility, TenantManager tenantManager) : NotifyAction(tenantManager)
{
    public override string ID => "enterprise_user_activation_v1";

    public override List<Pattern> Patterns
    {
        get =>
        [
            new EmailPattern(() => WebstudioNotifyPatternResource.subject_user_activation_v1, () => WebstudioNotifyPatternResource.pattern_user_activation_v1)
        ];
    }

    public async Task Init(UserInfo newUserInfo)
    {
        var confirmationUrl = await GenerateActivationConfirmUrlAsync(newUserInfo);
        var culture = GetCulture(newUserInfo);
        var orangeButtonText = WebstudioNotifyPatternResource.ResourceManager.GetString("ButtonAccept", culture);
        var txtTrulyYours = WebstudioNotifyPatternResource.ResourceManager.GetString("TrulyYoursText", culture);

        Tags =
        [
            TagValues.OrangeButton(orangeButtonText, confirmationUrl),
            TagValues.TrulyYours(studioNotifyHelper, txtTrulyYours),
            new TagValue(CommonTags.TopGif, studioNotifyHelper.GetNotificationImageUrl("join_docspace.gif")),
            new TagValue(CommonTags.Footer, null)
        ];
    }

    private async Task<string> GenerateActivationConfirmUrlAsync(UserInfo user)
    {
        var confirmUrl = commonLinkUtility.GetConfirmationEmailUrl(user.Email, ConfirmType.Activation, user.Id, user.Id);

        return await urlShortener.GetShortenLinkAsync(confirmUrl + $"&firstname={HttpUtility.UrlEncode(user.FirstName)}&lastname={HttpUtility.UrlEncode(user.LastName)}");
    }
}

[Scope]
public sealed class EnterpriseWhitelabelUserActivationV1NotifyAction(StudioNotifyHelper studioNotifyHelper, IUrlShortener urlShortener, CommonLinkUtility commonLinkUtility, TenantManager tenantManager) : NotifyAction(tenantManager)
{
    public override string ID => "enterprise_whitelabel_user_activation_v1";

    public override List<Pattern> Patterns
    {
        get =>
        [
            new EmailPattern(() => WebstudioNotifyPatternResource.subject_user_activation_v1, () => WebstudioNotifyPatternResource.pattern_user_activation_v1)
        ];
    }

    public async Task Init(UserInfo newUserInfo)
    {
        var confirmationUrl = await GenerateActivationConfirmUrlAsync(newUserInfo);
        var culture = GetCulture(newUserInfo);
        var orangeButtonText = WebstudioNotifyPatternResource.ResourceManager.GetString("ButtonAccept", culture);
        var txtTrulyYours = WebstudioNotifyPatternResource.ResourceManager.GetString("TrulyYoursText", culture);

        Tags =
        [
            TagValues.OrangeButton(orangeButtonText, confirmationUrl),
            TagValues.TrulyYours(studioNotifyHelper, txtTrulyYours),
            new TagValue(CommonTags.TopGif, studioNotifyHelper.GetNotificationImageUrl("join_docspace.gif")),
            new TagValue(CommonTags.Footer, null)
        ];
    }

    private async Task<string> GenerateActivationConfirmUrlAsync(UserInfo user)
    {
        var confirmUrl = commonLinkUtility.GetConfirmationEmailUrl(user.Email, ConfirmType.Activation, user.Id, user.Id);

        return await urlShortener.GetShortenLinkAsync(confirmUrl + $"&firstname={HttpUtility.UrlEncode(user.FirstName)}&lastname={HttpUtility.UrlEncode(user.LastName)}");
    }
}

[Scope]
public sealed class OpensourceUserActivationV1NotifyAction(StudioNotifyHelper studioNotifyHelper, IUrlShortener urlShortener, CommonLinkUtility commonLinkUtility, TenantManager tenantManager) : NotifyAction(tenantManager)
{
    public override string ID => "opensource_user_activation_v1";

    public override List<Pattern> Patterns
    {
        get =>
        [
            new EmailPattern(() => WebstudioNotifyPatternResource.subject_user_activation_v1, () => WebstudioNotifyPatternResource.pattern_user_activation_v1)
        ];
    }

    public async Task Init(UserInfo newUserInfo)
    {
        var confirmationUrl = await GenerateActivationConfirmUrlAsync(newUserInfo);
        var culture = GetCulture(newUserInfo);
        var orangeButtonText = WebstudioNotifyPatternResource.ResourceManager.GetString("ButtonAccept", culture);
        var txtTrulyYours = WebstudioNotifyPatternResource.ResourceManager.GetString("TrulyYoursText", culture);

        Tags =
        [
            TagValues.OrangeButton(orangeButtonText, confirmationUrl),
            TagValues.TrulyYours(studioNotifyHelper, txtTrulyYours),
            new TagValue(CommonTags.TopGif, studioNotifyHelper.GetNotificationImageUrl("join_docspace.gif")),
            new TagValue(CommonTags.Footer, "opensource")
        ];
    }

    private async Task<string> GenerateActivationConfirmUrlAsync(UserInfo user)
    {
        var confirmUrl = commonLinkUtility.GetConfirmationEmailUrl(user.Email, ConfirmType.Activation, user.Id, user.Id);

        return await urlShortener.GetShortenLinkAsync(confirmUrl + $"&firstname={HttpUtility.UrlEncode(user.FirstName)}&lastname={HttpUtility.UrlEncode(user.LastName)}");
    }
}

/// <summary>
/// A letter the daily tariff job may send. Each subclass answers three questions about itself — when it
/// goes out, to whom, and what it says — and the base owns everything those answers have in common.
///
/// Before this, all three lived in one <c>else if</c> chain in <c>StudioPeriodicNotify</c> that filled
/// forty shared locals and poured them into a thirty-eight parameter <c>Init</c>, so every letter
/// carried the union of every tag any letter might want.
/// </summary>
public abstract class BasePeriodicNotifyAction(
    UserManager userManager,
    StudioNotifyHelper studioNotifyHelper,
    ITariffService tariffService,
    PeriodicNotifyAction periodicNotifyAction,
    TenantManager manager) : NotifyAction(manager)
{
    /// <summary>
    /// The image helper, for the letters that carry a top picture or app icons. Exposed because it is
    /// the tenant that decides where notification images live.
    /// </summary>
    protected StudioNotifyHelper NotifyHelper { get; } = studioNotifyHelper;

    /// <summary>Billing, for the letters that quote how long the grace period lasts.</summary>
    protected ITariffService TariffService { get; } = tariffService;

    /// <summary>Is today this letter's day for this portal?</summary>
    /// <remarks>
    /// Letters judge themselves independently, so a predicate must carry every condition its old branch
    /// inherited from the <c>if</c> it was nested in — the tariff state, the free quota, the trial.
    /// </remarks>
    public abstract Task<bool> ShouldSendAsync(PeriodicLetterContext context);

    protected virtual bool ToAdmins => false;

    protected virtual bool ToUsers => false;

    protected virtual bool ToGuests => false;

    /// <summary>Whether the portal owner is added to the recipients, on top of the groups above.</summary>
    protected virtual bool ToOwner => false;

    /// <summary>Whether whoever pays the bills is added, when billing knows of someone.</summary>
    protected virtual bool ToPayer => false;

    /// <summary>
    /// Whether the recipient's "Tips and Tricks" subscription is honoured. Payment notices go out
    /// whatever the recipient has switched off, which is why this is false by default.
    /// </summary>
    protected virtual bool RequiresSubscription => false;

    /// <summary>
    /// Whether the footer offers the link to the recipient's notification settings. A letter no setting
    /// there can stop leaves it out, rather than offer a way out that does nothing.
    /// </summary>
    protected virtual bool OffersUnsubscribe => true;

    /// <summary>
    /// The tags this letter needs on top of <see cref="BuildCommonTagsAsync"/> — its buttons, links and
    /// images. Only the tags its own pattern references: an unused tag is dead weight, and a missing one
    /// leaves a raw <c>$URL1</c> in front of the reader.
    /// </summary>
    protected abstract Task AddTagsAsync(PeriodicLetterContext context, UserInfo user, CultureInfo culture, List<ITagValue> tags);

    /// <summary>
    /// Delivers the letter to everyone who should get it. Shared by every periodic letter: the recipient
    /// groups, the owner and payer, the subscription filter, the recipient's culture, and the tags.
    /// </summary>
    public async Task SendAsync(PeriodicLetterContext context, INotifyClient client, string senderName)
    {
        foreach (var user in await GetRecipientsAsync(context))
        {
            if (RequiresSubscription && !await NotifyHelper.IsSubscribedToNotifyAsync(user, periodicNotifyAction))
            {
                continue;
            }

            // Carried on the letter as the Culture tag rather than set on the thread. Nothing here
            // renders: SendNoticeToAsync queues the request, and NotifyEngine re-establishes the culture
            // from NotifyRequest.GetCulture - which reads that very tag - before it resolves the pattern.
            // The tags below take their culture as an argument, and so does everything they call.
            var culture = string.IsNullOrEmpty(user.CultureName) ? context.Tenant.GetCulture() : user.GetCulture();

            Tags = await BuildTagsAsync(context, user, culture);

            await client.SendNoticeToAsync(this, user, senderName);
        }
    }

    /// <summary>
    /// Everything this letter substitutes for one recipient: the tags every periodic letter carries plus
    /// the ones the subclass adds. Public because it is also the only honest way to ask a letter what it
    /// would say without sending it - a letter test renders exactly these tags instead of restating them.
    /// </summary>
    public async Task<List<ITagValue>> BuildTagsAsync(PeriodicLetterContext context, UserInfo user, CultureInfo culture)
    {
        var tags = await BuildCommonTagsAsync(context, user, culture);

        if (!OffersUnsubscribe)
        {
            tags.Add(TagValues.WithoutUnsubscribe());
        }

        await AddTagsAsync(context, user, culture, tags);

        return tags;
    }

    /// <summary>
    /// Who gets this letter: the groups the subclass asked for, plus the owner and the payer when it
    /// wants them. Both extras are appended without duplicates - the owner is usually an admin already.
    /// </summary>
    private async Task<IEnumerable<UserInfo>> GetRecipientsAsync(PeriodicLetterContext context)
    {
        var users = await NotifyHelper.GetRecipientsAsync(ToAdmins, ToUsers, ToGuests);

        if (ToOwner)
        {
            users = users.Append(await userManager.GetUsersAsync(context.Tenant.OwnerId)).DistinctBy(u => u.Id);
        }

        if (ToPayer)
        {
            var customerInfo = await TariffService.GetCustomerInfoAsync(context.Tenant.Id);
            var payer = await userManager.GetUserByEmailAsync(customerInfo?.Email);

            if (payer.Id != ASC.Core.Users.Constants.LostUser.Id && users.All(u => u.Id != payer.Id))
            {
                users = users.Concat([payer]);
            }
        }

        return users;
    }

    /// <summary>
    /// What every periodic letter carries: the culture, who it greets, the signature and the footer
    /// flavour. The last two are read by the styler rather than by the pattern text, which is why every
    /// letter needs them whether or not it mentions them.
    /// </summary>
    protected virtual async Task<List<ITagValue>> BuildCommonTagsAsync(PeriodicLetterContext context, UserInfo user, CultureInfo culture)
    {
        return
        [
            new TagValue(CommonTags.Culture, culture.Name),
            new TagValue(CommonTags.UserName, user.FirstName.HtmlEncode()),
            TagValues.TrulyYours(NotifyHelper, Resource("TrulyYoursText", culture), TrulyYoursAsTableRow),
            new TagValue(CommonTags.Footer, await userManager.IsDocSpaceAdminAsync(user) ? "common" : "social")
        ];
    }

    /// <summary>
    /// Whether the signature is a table row of its own. True for the HTML letters, false for the plain
    /// textile ones, where it follows the last paragraph.
    /// </summary>
    protected virtual bool TrulyYoursAsTableRow => false;

    /// <summary>A caption or a line of text from the letter resources, in the recipient's culture.</summary>
    protected static string Resource(string key, CultureInfo culture)
    {
        return WebstudioNotifyPatternResource.ResourceManager.GetString(key, culture);
    }
}

/// <summary>Four days after registration: the paid add-ons.</summary>
[Scope]
public sealed class SaasAdminAddonsV1NotifyAction(
    UserManager userManager,
    StudioNotifyHelper studioNotifyHelper,
    ITariffService tariffService,
    CommonLinkUtility commonLinkUtility,
    PeriodicNotifyAction periodicNotifyAction,
    TenantManager tenantManager)
    : BasePeriodicNotifyAction(userManager, studioNotifyHelper, tariffService, periodicNotifyAction, tenantManager)
{
    public override string ID => "saas_admin_addons_v1";

    public override List<Pattern> Patterns
    {
        get =>
        [
            new EmailPattern(() => WebstudioNotifyPatternResource.subject_saas_admin_addons_v1, () => WebstudioNotifyPatternResource.pattern_saas_admin_addons_v1)
        ];
    }

    protected override bool ToAdmins => true;
    protected override bool ToOwner => true;
    protected override bool RequiresSubscription => true;
    protected override bool TrulyYoursAsTableRow => true;

    public override Task<bool> ShouldSendAsync(PeriodicLetterContext context)
    {
        return Task.FromResult(context.CreatedDate.AddDays(4) == context.NowDate);
    }

    protected override Task AddTagsAsync(PeriodicLetterContext context, UserInfo user, CultureInfo culture, List<ITagValue> tags)
    {
        tags.Add(TagValues.OrangeButton(Resource("ButtonGetStarted", culture), commonLinkUtility.GetFullAbsolutePath("~/billing/overview")));
        tags.Add(new TagValue("URL1", commonLinkUtility.GetFullAbsolutePath("~/billing/overview")));
        tags.Add(new TagValue("URL2", commonLinkUtility.GetFullAbsolutePath("~/billing/wallet")));

        return Task.CompletedTask;
    }
}

/// <summary>Seven days after registration: the AI agents.</summary>
[Scope]
public sealed class SaasAdminAiAgentsV1NotifyAction(
    UserManager userManager,
    StudioNotifyHelper studioNotifyHelper,
    ITariffService tariffService,
    CommonLinkUtility commonLinkUtility,
    PeriodicNotifyAction periodicNotifyAction,
    TenantManager tenantManager)
    : BasePeriodicNotifyAction(userManager, studioNotifyHelper, tariffService, periodicNotifyAction, tenantManager)
{
    public override string ID => "saas_admin_ai_agents_v1";

    public override List<Pattern> Patterns
    {
        get =>
        [
            new EmailPattern(() => WebstudioNotifyPatternResource.subject_saas_admin_ai_agents_v1, () => WebstudioNotifyPatternResource.pattern_saas_admin_ai_agents_v1)
        ];
    }

    protected override bool ToAdmins => true;
    protected override bool ToOwner => true;
    protected override bool RequiresSubscription => true;
    protected override bool TrulyYoursAsTableRow => true;

    public override Task<bool> ShouldSendAsync(PeriodicLetterContext context)
    {
        return Task.FromResult(context.CreatedDate.AddDays(7) == context.NowDate);
    }

    protected override Task AddTagsAsync(PeriodicLetterContext context, UserInfo user, CultureInfo culture, List<ITagValue> tags)
    {
        tags.Add(TagValues.OrangeButton(Resource("ButtonActivateAiFeatures", culture), commonLinkUtility.GetFullAbsolutePath("~/portal-settings/ai-settings/ai-models")));

        return Task.CompletedTask;
    }
}

/// <summary>Three days after registration: settings worth configuring.</summary>
[Scope]
public sealed class SaasAdminConfigureV1NotifyAction(
    UserManager userManager,
    StudioNotifyHelper studioNotifyHelper,
    ITariffService tariffService,
    CommonLinkUtility commonLinkUtility,
    ExternalResourceSettingsHelper externalResources,
    PeriodicNotifyAction periodicNotifyAction,
    TenantManager tenantManager)
    : BasePeriodicNotifyAction(userManager, studioNotifyHelper, tariffService, periodicNotifyAction, tenantManager)
{
    public override string ID => "saas_admin_configure_v1";

    public override List<Pattern> Patterns
    {
        get =>
        [
            new EmailPattern(() => WebstudioNotifyPatternResource.subject_saas_admin_configure_v1, () => WebstudioNotifyPatternResource.pattern_saas_admin_configure_v1)
        ];
    }

    protected override bool ToAdmins => true;
    protected override bool ToOwner => true;
    protected override bool RequiresSubscription => true;
    protected override bool TrulyYoursAsTableRow => true;

    public override Task<bool> ShouldSendAsync(PeriodicLetterContext context)
    {
        return Task.FromResult(context.CreatedDate.AddDays(3) == context.NowDate);
    }

    protected override Task AddTagsAsync(PeriodicLetterContext context, UserInfo user, CultureInfo culture, List<ITagValue> tags)
    {
        tags.Add(TagValues.OrangeButton(Resource("ButtonConfigureRightNow", culture), commonLinkUtility.GetFullAbsolutePath("~/portal-settings")));
        tags.Add(new TagValue(CommonTags.TopGif, NotifyHelper.GetNotificationImageUrl("configure_docspace.gif")));
        tags.Add(new TagValue("URL1", externalResources.Helpcenter.GetRegionalDomain(culture)));
        tags.Add(new TagValue("URL2", commonLinkUtility.GetFullAbsolutePath("~/billing/tariff-plan")));

        return Task.CompletedTask;
    }
}

/// <summary>Ten days after registration: the developer tools.</summary>
[Scope]
public sealed class SaasAdminDeveloperToolsV1NotifyAction(
    UserManager userManager,
    StudioNotifyHelper studioNotifyHelper,
    ITariffService tariffService,
    CommonLinkUtility commonLinkUtility,
    ExternalResourceSettingsHelper externalResources,
    PeriodicNotifyAction periodicNotifyAction,
    TenantManager tenantManager)
    : BasePeriodicNotifyAction(userManager, studioNotifyHelper, tariffService, periodicNotifyAction, tenantManager)
{
    public override string ID => "saas_admin_developer_tools_v1";

    public override List<Pattern> Patterns
    {
        get =>
        [
            new EmailPattern(() => WebstudioNotifyPatternResource.subject_saas_admin_developer_tools_v1, () => WebstudioNotifyPatternResource.pattern_saas_admin_developer_tools_v1)
        ];
    }

    protected override bool ToAdmins => true;
    protected override bool ToOwner => true;
    protected override bool RequiresSubscription => true;
    protected override bool TrulyYoursAsTableRow => true;

    public override Task<bool> ShouldSendAsync(PeriodicLetterContext context)
    {
        return Task.FromResult(context.CreatedDate.AddDays(10) == context.NowDate);
    }

    protected override Task AddTagsAsync(PeriodicLetterContext context, UserInfo user, CultureInfo culture, List<ITagValue> tags)
    {
        tags.Add(TagValues.OrangeButton(Resource("ButtonGetStarted", culture), commonLinkUtility.GetFullAbsolutePath("~/developer-tools/overview")));
        tags.Add(new TagValue("URL1", externalResources.Site.GetRegionalFullEntry("allconnectors", culture)));
        tags.Add(new TagValue("URL2", externalResources.Api.GetRegionalDomain(culture)));

        return Task.CompletedTask;
    }
}

/// <summary>Two days after registration: four apps worth knowing about.</summary>
[Scope]
public sealed class SaasAdminHandyAppsV1NotifyAction(
    UserManager userManager,
    StudioNotifyHelper studioNotifyHelper,
    ITariffService tariffService,
    CommonLinkUtility commonLinkUtility,
    PeriodicNotifyAction periodicNotifyAction,
    TenantManager tenantManager)
    : BasePeriodicNotifyAction(userManager, studioNotifyHelper, tariffService, periodicNotifyAction, tenantManager)
{
    public override string ID => "saas_admin_handy_apps_v1";

    public override List<Pattern> Patterns
    {
        get =>
        [
            new EmailPattern(() => WebstudioNotifyPatternResource.subject_saas_admin_handy_apps_v1, () => WebstudioNotifyPatternResource.pattern_saas_admin_handy_apps_v1)
        ];
    }

    protected override bool ToAdmins => true;
    protected override bool ToOwner => true;
    protected override bool RequiresSubscription => true;
    protected override bool TrulyYoursAsTableRow => true;

    public override Task<bool> ShouldSendAsync(PeriodicLetterContext context)
    {
        return Task.FromResult(context.CreatedDate.AddDays(2) == context.NowDate);
    }

    protected override Task AddTagsAsync(PeriodicLetterContext context, UserInfo user, CultureInfo culture, List<ITagValue> tags)
    {
        tags.Add(TagValues.OrangeButton(Resource("ButtonGoToDocSpace", culture), commonLinkUtility.GetFullAbsolutePath("~").TrimEnd('/')));

        return Task.CompletedTask;
    }
}

/// <summary>Fourteen days after registration: the desktop and mobile apps. Goes to everyone who works
/// in the portal, not just its administrators.</summary>
[Scope]
public sealed class SaasAdminUserAppsTipsV1NotifyAction(
    UserManager userManager,
    StudioNotifyHelper studioNotifyHelper,
    ITariffService tariffService,
    ExternalResourceSettingsHelper externalResources,
    PeriodicNotifyAction periodicNotifyAction,
    TenantManager tenantManager)
    : BasePeriodicNotifyAction(userManager, studioNotifyHelper, tariffService, periodicNotifyAction, tenantManager)
{
    public override string ID => "saas_admin_user_apps_tips_v1";

    public override List<Pattern> Patterns
    {
        get =>
        [
            new EmailPattern(() => WebstudioNotifyPatternResource.subject_saas_admin_user_apps_tips_v1, () => WebstudioNotifyPatternResource.pattern_saas_admin_user_apps_tips_v1)
        ];
    }

    protected override bool ToAdmins => true;
    protected override bool ToUsers => true;
    protected override bool RequiresSubscription => true;
    protected override bool TrulyYoursAsTableRow => true;

    public override Task<bool> ShouldSendAsync(PeriodicLetterContext context)
    {
        return Task.FromResult(context.CreatedDate.AddDays(14) == context.NowDate);
    }

    protected override Task AddTagsAsync(PeriodicLetterContext context, UserInfo user, CultureInfo culture, List<ITagValue> tags)
    {
        tags.Add(new TagValue(CommonTags.TopGif, NotifyHelper.GetNotificationImageUrl("free_apps.gif")));
        tags.Add(new TagValue("IMG1", NotifyHelper.GetNotificationImageUrl("windows.png")));
        tags.Add(new TagValue("IMG2", NotifyHelper.GetNotificationImageUrl("apple.png")));
        tags.Add(new TagValue("IMG3", NotifyHelper.GetNotificationImageUrl("linux.png")));
        tags.Add(new TagValue("IMG4", NotifyHelper.GetNotificationImageUrl("android.png")));
        tags.Add(new TagValue("URL1", externalResources.Site.GetRegionalFullEntry("downloaddesktop", culture)));
        tags.Add(new TagValue("URL2", externalResources.Site.GetRegionalFullEntry("downloadmobile", culture)));

        return Task.CompletedTask;
    }
}

/// <summary>Fourteen days into an Enterprise trial: the desktop and mobile apps. Only on a portal that
/// still carries our branding — a white-labelled one must not advertise our apps.</summary>
[Scope]
public sealed class EnterpriseAdminUserAppsTipsV1NotifyAction(
    UserManager userManager,
    StudioNotifyHelper studioNotifyHelper,
    ITariffService tariffService,
    ExternalResourceSettingsHelper externalResources,
    PeriodicNotifyAction periodicNotifyAction,
    TenantManager tenantManager)
    : BasePeriodicNotifyAction(userManager, studioNotifyHelper, tariffService, periodicNotifyAction, tenantManager)
{
    public override string ID => "enterprise_admin_user_apps_tips_v1";

    public override List<Pattern> Patterns
    {
        get =>
        [
            new EmailPattern(() => WebstudioNotifyPatternResource.subject_enterprise_admin_user_apps_tips_v1, () => WebstudioNotifyPatternResource.pattern_enterprise_admin_user_apps_tips_v1)
        ];
    }

    protected override bool ToAdmins => true;
    protected override bool ToUsers => true;
    protected override bool RequiresSubscription => true;
    protected override bool TrulyYoursAsTableRow => true;

    public override Task<bool> ShouldSendAsync(PeriodicLetterContext context)
    {
        return Task.FromResult(context.Quota.Trial && context.DefaultRebranding
            && context.CreatedDate.AddDays(14) == context.NowDate);
    }

    protected override Task AddTagsAsync(PeriodicLetterContext context, UserInfo user, CultureInfo culture, List<ITagValue> tags)
    {
        tags.Add(new TagValue(CommonTags.TopGif, NotifyHelper.GetNotificationImageUrl("free_apps.gif")));
        tags.Add(new TagValue("IMG1", NotifyHelper.GetNotificationImageUrl("windows.png")));
        tags.Add(new TagValue("IMG2", NotifyHelper.GetNotificationImageUrl("apple.png")));
        tags.Add(new TagValue("IMG3", NotifyHelper.GetNotificationImageUrl("linux.png")));
        tags.Add(new TagValue("IMG4", NotifyHelper.GetNotificationImageUrl("android.png")));
        tags.Add(new TagValue("URL1", externalResources.Site.GetRegionalFullEntry("downloaddesktop", culture)));
        tags.Add(new TagValue("URL2", externalResources.Site.GetRegionalFullEntry("downloadmobile", culture)));

        return Task.CompletedTask;
    }
}

[Scope]
public sealed class RoomsActivityNotifyAction(TenantManager tenantManager) : NotifyAction(tenantManager)
{
    public override string ID => "rooms_activity";

    public override List<Pattern> Patterns
    {
        get =>
        [
            new EmailPattern(() => WebstudioNotifyPatternResource.subject_rooms_activity, () => WebstudioNotifyPatternResource.pattern_rooms_activity),
            new TelegramPattern(() => WebstudioNotifyPatternResource.pattern_rooms_activity)
        ];
    }

    public void Init(DateTime scheduleDate, WhatsNewType whatsNewType, HashSet<string> userActivities)
    {
        Tags = [
                new TagValue(CommonTags.Activities, userActivities),
                new TagValue(CommonTags.Date, DateToString(scheduleDate, whatsNewType)),
                new TagValue(CommonTags.Priority, 1)
        ];
    }

    private static string DateToString(DateTime d, WhatsNewType type)
    {
        d = type == WhatsNewType.DailyFeed ? d.AddDays(-1) : d.AddHours(-1);

        return d.ConvertNumerals("M");
    }
}

[Scope]
public sealed class SendWhatsNewNotifyAction(TenantManager tenantManager) : NotifyAction(tenantManager)
{
    public override string ID => "send_whats_new";

    public override List<Pattern> Patterns
    {
        get =>
        [
            new EmailPattern(() => WebstudioNotifyPatternResource.subject_send_whats_new, () => WebstudioNotifyPatternResource.pattern_send_whats_new),
            new TelegramPattern(() => WebstudioNotifyPatternResource.pattern_send_whats_new)
        ];
    }

    public void Init(DateTime scheduleDate, WhatsNewType whatsNewType, HashSet<string> userActivities)
    {
        Tags = [
            new TagValue(CommonTags.Activities, userActivities),
            new TagValue(CommonTags.Date, DateToString(scheduleDate, whatsNewType)),
            new TagValue(CommonTags.Priority, 1)
        ];
    }

    private static string DateToString(DateTime d, WhatsNewType type)
    {
        d = type == WhatsNewType.DailyFeed ? d.AddDays(-1) : d.AddHours(-1);

        return d.ConvertNumerals("M");
    }
}

/// <summary>Three days before the paid period ends.</summary>
[Scope]
public sealed class SaasOwnerPaymentWarningGracePeriodBeforeActivationNotifyAction(
    UserManager userManager,
    StudioNotifyHelper studioNotifyHelper,
    ITariffService tariffService,
    CommonLinkUtility commonLinkUtility,
    PeriodicNotifyAction periodicNotifyAction,
    TenantManager tenantManager)
    : BasePeriodicNotifyAction(userManager, studioNotifyHelper, tariffService, periodicNotifyAction, tenantManager)
{
    public override string ID => "saas_owner_payment_warning_grace_period_before_activation";

    public override List<Pattern> Patterns
    {
        get =>
        [
            new EmailPattern(() => WebstudioNotifyPatternResource.subject_saas_owner_payment_warning_grace_period_before_activation, () => WebstudioNotifyPatternResource.pattern_saas_owner_payment_warning_grace_period_before_activation)
        ];
    }

    protected override bool ToOwner => true;
    protected override bool ToPayer => true;

    public override Task<bool> ShouldSendAsync(PeriodicLetterContext context)
    {
        return Task.FromResult(!context.Quota.Free && context.Tariff.State >= TariffState.Paid
            && context.DueDateIsNotMax && context.DueDate.AddDays(-3) == context.NowDate);
    }

    protected override Task AddTagsAsync(PeriodicLetterContext context, UserInfo user, CultureInfo culture, List<ITagValue> tags)
    {
        tags.Add(new TagValue("URL1", commonLinkUtility.GetFullAbsolutePath("~/billing/payment-method")));

        return Task.CompletedTask;
    }
}

/// <summary>The day after the paid period ended and the grace period began.</summary>
[Scope]
public sealed class SaasOwnerPaymentWarningGracePeriodActivationNotifyAction(
    UserManager userManager,
    StudioNotifyHelper studioNotifyHelper,
    ITariffService tariffService,
    CommonLinkUtility commonLinkUtility,
    PeriodicNotifyAction periodicNotifyAction,
    TenantManager tenantManager)
    : BasePeriodicNotifyAction(userManager, studioNotifyHelper, tariffService, periodicNotifyAction, tenantManager)
{
    public override string ID => "saas_owner_payment_warning_grace_period_activation";

    public override List<Pattern> Patterns
    {
        get =>
        [
            new EmailPattern(() => WebstudioNotifyPatternResource.subject_saas_owner_payment_warning_grace_period_activation, () => WebstudioNotifyPatternResource.pattern_saas_owner_payment_warning_grace_period_activation)
        ];
    }

    protected override bool ToOwner => true;
    protected override bool ToPayer => true;

    public override Task<bool> ShouldSendAsync(PeriodicLetterContext context)
    {
        return Task.FromResult(!context.Quota.Free && context.Tariff.State >= TariffState.Paid
            && context.DueDateIsNotMax && context.DueDate.AddDays(1) == context.NowDate
            && context.DelayDueDateIsNotMax);
    }

    protected override Task AddTagsAsync(PeriodicLetterContext context, UserInfo user, CultureInfo culture, List<ITagValue> tags)
    {
        tags.Add(TagValues.OrangeButton(Resource("ButtonVisitBillingSection", culture), commonLinkUtility.GetFullAbsolutePath("~/billing/overview")));

        tags.Add(new TagValue(CommonTags.PaymentDelay, TariffService.GetPaymentDelay()));

        return Task.CompletedTask;
    }
}

/// <summary>The last day of the grace period.</summary>
[Scope]
public sealed class SaasOwnerPaymentWarningGracePeriodLastDayNotifyAction(
    UserManager userManager,
    StudioNotifyHelper studioNotifyHelper,
    ITariffService tariffService,
    CommonLinkUtility commonLinkUtility,
    PeriodicNotifyAction periodicNotifyAction,
    TenantManager tenantManager)
    : BasePeriodicNotifyAction(userManager, studioNotifyHelper, tariffService, periodicNotifyAction, tenantManager)
{
    public override string ID => "saas_owner_payment_warning_grace_period_last_day";

    public override List<Pattern> Patterns
    {
        get =>
        [
            new EmailPattern(() => WebstudioNotifyPatternResource.subject_saas_owner_payment_warning_grace_period_last_day, () => WebstudioNotifyPatternResource.pattern_saas_owner_payment_warning_grace_period_last_day)
        ];
    }

    protected override bool ToOwner => true;
    protected override bool ToPayer => true;

    public override Task<bool> ShouldSendAsync(PeriodicLetterContext context)
    {
        return Task.FromResult(!context.Quota.Free && context.Tariff.State == TariffState.Delay
            && context.DelayDueDateIsNotMax && context.DelayDueDate.AddDays(-1) == context.NowDate);
    }

    protected override Task AddTagsAsync(PeriodicLetterContext context, UserInfo user, CultureInfo culture, List<ITagValue> tags)
    {
        tags.Add(TagValues.OrangeButton(Resource("ButtonVisitBillingSection", culture), commonLinkUtility.GetFullAbsolutePath("~/billing/overview")));

        tags.Add(new TagValue(CommonTags.PaymentDelay, TariffService.GetPaymentDelay()));

        return Task.CompletedTask;
    }
}

/// <summary>The day the grace period runs out.</summary>
[Scope]
public sealed class SaasOwnerPaymentWarningGracePeriodExpiredNotifyAction(
    UserManager userManager,
    StudioNotifyHelper studioNotifyHelper,
    ITariffService tariffService,
    CommonLinkUtility commonLinkUtility,
    PeriodicNotifyAction periodicNotifyAction,
    TenantManager tenantManager)
    : BasePeriodicNotifyAction(userManager, studioNotifyHelper, tariffService, periodicNotifyAction, tenantManager)
{
    public override string ID => "saas_owner_payment_warning_grace_period_expired";

    public override List<Pattern> Patterns
    {
        get =>
        [
            new EmailPattern(() => WebstudioNotifyPatternResource.subject_saas_owner_payment_warning_grace_period_expired, () => WebstudioNotifyPatternResource.pattern_saas_owner_payment_warning_grace_period_expired)
        ];
    }

    protected override bool ToOwner => true;
    protected override bool ToPayer => true;

    public override Task<bool> ShouldSendAsync(PeriodicLetterContext context)
    {
        return Task.FromResult(!context.Quota.Free && context.Tariff.State == TariffState.Delay
            && context.DelayDueDateIsNotMax && context.DelayDueDate == context.NowDate);
    }

    protected override Task AddTagsAsync(PeriodicLetterContext context, UserInfo user, CultureInfo culture, List<ITagValue> tags)
    {
        tags.Add(TagValues.OrangeButton(Resource("ButtonVisitBillingSection", culture), commonLinkUtility.GetFullAbsolutePath("~/billing/overview")));

        tags.Add(new TagValue(CommonTags.PaymentDelay, TariffService.GetPaymentDelay()));

        return Task.CompletedTask;
    }
}

[Scope]
public sealed class ZoomWelcomeNotifyAction(StudioNotifyHelper studioNotifyHelper, TenantManager tenantManager) : NotifyAction(tenantManager)
{
    public override string ID => "zoom_welcome";

    public override List<Pattern> Patterns
    {
        get =>
        [
            new EmailPattern(() => WebstudioNotifyPatternResource.subject_zoom_welcome, () => WebstudioNotifyPatternResource.pattern_zoom_welcome)
        ];
    }

    public void Init(UserInfo u)
    {
        var culture = GetCulture(u);
        var txtTrulyYours = WebstudioNotifyPatternResource.ResourceManager.GetString("TrulyYoursText", culture);

        Tags =
        [
            new TagValue(CommonTags.Culture, culture.Name),
            new TagValue(CommonTags.UserName, u.FirstName.HtmlEncode()),
            new TagValue(CommonTags.TopGif, studioNotifyHelper.GetNotificationImageUrl("welcome.gif")),
            TagValues.TrulyYours(studioNotifyHelper, txtTrulyYours)
        ];
    }
}


/// <summary>A week before an Enterprise licence expires.</summary>
[Scope]
public sealed class EnterpriseAdminPaymentWarningGracePeriodBeforeActivationNotifyAction(
    UserManager userManager,
    StudioNotifyHelper studioNotifyHelper,
    ITariffService tariffService,
    ExternalResourceSettingsHelper externalResources,
    PeriodicNotifyAction periodicNotifyAction,
    TenantManager tenantManager)
    : BasePeriodicNotifyAction(userManager, studioNotifyHelper, tariffService, periodicNotifyAction, tenantManager)
{
    public override string ID => "enterprise_admin_payment_warning_grace_period_before_activation";

    public override List<Pattern> Patterns
    {
        get =>
        [
            new EmailPattern(() => WebstudioNotifyPatternResource.subject_enterprise_admin_payment_warning_grace_period_before_activation, () => WebstudioNotifyPatternResource.pattern_enterprise_admin_payment_warning_grace_period_before_activation)
        ];
    }

    protected override bool ToAdmins => true;

    public override Task<bool> ShouldSendAsync(PeriodicLetterContext context)
    {
        return Task.FromResult(context.Tariff.State == TariffState.Paid && context.DueDate.AddDays(-7) == context.NowDate
            && !context.Quota.Lifetime && !context.Quota.Customization);
    }

    protected override Task AddTagsAsync(PeriodicLetterContext context, UserInfo user, CultureInfo culture, List<ITagValue> tags)
    {
        tags.Add(TagValues.OrangeButton(Resource("ButtonPurchaseNow", culture),
            externalResources.Site.GetRegionalFullEntry("docspaceprices", culture)
            + "?utm_source=billing&utm_medium=email&utm_campaign=ee_docspace_expire_7_days"));

        return Task.CompletedTask;
    }
}

/// <summary>The day an Enterprise licence expires and the grace period begins.</summary>
[Scope]
public sealed class EnterpriseAdminPaymentWarningGracePeriodActivationNotifyAction(
    UserManager userManager,
    StudioNotifyHelper studioNotifyHelper,
    ITariffService tariffService,
    ExternalResourceSettingsHelper externalResources,
    PeriodicNotifyAction periodicNotifyAction,
    TenantManager tenantManager)
    : BasePeriodicNotifyAction(userManager, studioNotifyHelper, tariffService, periodicNotifyAction, tenantManager)
{
    public override string ID => "enterprise_admin_payment_warning_grace_period_activation";

    public override List<Pattern> Patterns
    {
        get =>
        [
            new EmailPattern(() => WebstudioNotifyPatternResource.subject_enterprise_admin_payment_warning_grace_period_activation, () => WebstudioNotifyPatternResource.pattern_enterprise_admin_payment_warning_grace_period_activation)
        ];
    }

    protected override bool ToAdmins => true;

    public override Task<bool> ShouldSendAsync(PeriodicLetterContext context)
    {
        return Task.FromResult(context.Tariff.State == TariffState.Paid && context.DueDate == context.NowDate
            && !context.Quota.Lifetime && !context.Quota.Customization);
    }

    protected override Task AddTagsAsync(PeriodicLetterContext context, UserInfo user, CultureInfo culture, List<ITagValue> tags)
    {
        tags.Add(TagValues.OrangeButton(Resource("ButtonPurchaseNow", culture),
            externalResources.Site.GetRegionalFullEntry("docspaceprices", culture)
            + "?utm_source=billing&utm_medium=email&utm_campaign=ee_docspace_grace_period"));

        tags.Add(new TagValue(CommonTags.PaymentDelay, TariffService.GetPaymentDelay()));

        return Task.CompletedTask;
    }
}

/// <summary>A week before the grace period of an Enterprise licence runs out.</summary>
[Scope]
public sealed class EnterpriseAdminPaymentWarningGracePeriodBeforeExpirationNotifyAction(
    UserManager userManager,
    StudioNotifyHelper studioNotifyHelper,
    ITariffService tariffService,
    ExternalResourceSettingsHelper externalResources,
    PeriodicNotifyAction periodicNotifyAction,
    TenantManager tenantManager)
    : BasePeriodicNotifyAction(userManager, studioNotifyHelper, tariffService, periodicNotifyAction, tenantManager)
{
    public override string ID => "enterprise_admin_payment_warning_grace_period_before_expiration";

    public override List<Pattern> Patterns
    {
        get =>
        [
            new EmailPattern(() => WebstudioNotifyPatternResource.subject_enterprise_admin_payment_warning_grace_period_before_expiration, () => WebstudioNotifyPatternResource.pattern_enterprise_admin_payment_warning_grace_period_before_expiration)
        ];
    }

    protected override bool ToAdmins => true;

    public override Task<bool> ShouldSendAsync(PeriodicLetterContext context)
    {
        return Task.FromResult(context.Tariff.State == TariffState.Delay && context.DelayDueDate.AddDays(-7) == context.NowDate
            && !context.Quota.Customization);
    }

    protected override Task AddTagsAsync(PeriodicLetterContext context, UserInfo user, CultureInfo culture, List<ITagValue> tags)
    {
        tags.Add(TagValues.OrangeButton(Resource("ButtonPurchaseNow", culture),
            externalResources.Site.GetRegionalFullEntry("docspaceprices", culture)
            + "?utm_source=billing&utm_medium=email&utm_campaign=ee_docspace_grace_period_expire_soon"));

        return Task.CompletedTask;
    }
}

/// <summary>The day the grace period of an Enterprise licence runs out.</summary>
[Scope]
public sealed class EnterpriseAdminPaymentWarningGracePeriodExpirationNotifyAction(
    UserManager userManager,
    StudioNotifyHelper studioNotifyHelper,
    ITariffService tariffService,
    ExternalResourceSettingsHelper externalResources,
    PeriodicNotifyAction periodicNotifyAction,
    TenantManager tenantManager)
    : BasePeriodicNotifyAction(userManager, studioNotifyHelper, tariffService, periodicNotifyAction, tenantManager)
{
    public override string ID => "enterprise_admin_payment_warning_grace_period_expiration";

    public override List<Pattern> Patterns
    {
        get =>
        [
            new EmailPattern(() => WebstudioNotifyPatternResource.subject_enterprise_admin_payment_warning_grace_period_expiration, () => WebstudioNotifyPatternResource.pattern_enterprise_admin_payment_warning_grace_period_expiration)
        ];
    }

    protected override bool ToAdmins => true;

    public override Task<bool> ShouldSendAsync(PeriodicLetterContext context)
    {
        return Task.FromResult(context.Tariff.State == TariffState.Delay && context.DelayDueDate == context.NowDate
            && !context.Quota.Customization);
    }

    protected override Task AddTagsAsync(PeriodicLetterContext context, UserInfo user, CultureInfo culture, List<ITagValue> tags)
    {
        tags.Add(TagValues.OrangeButton(Resource("ButtonPurchaseNow", culture),
            externalResources.Site.GetRegionalFullEntry("docspaceprices", culture)
            + "?utm_source=billing&utm_medium=email&utm_campaign=ee_docspace_no_available"));

        return Task.CompletedTask;
    }
}

/// <summary>A week before a lifetime licence stops being supported.</summary>
[Scope]
public sealed class EnterpriseAdminPaymentWarningLifetimeBeforeExpirationNotifyAction(
    UserManager userManager,
    StudioNotifyHelper studioNotifyHelper,
    ITariffService tariffService,
    ExternalResourceSettingsHelper externalResources,
    PeriodicNotifyAction periodicNotifyAction,
    TenantManager tenantManager)
    : BasePeriodicNotifyAction(userManager, studioNotifyHelper, tariffService, periodicNotifyAction, tenantManager)
{
    public override string ID => "enterprise_admin_payment_warning_lifetime_before_expiration";

    public override List<Pattern> Patterns
    {
        get =>
        [
            new EmailPattern(() => WebstudioNotifyPatternResource.subject_enterprise_admin_payment_warning_lifetime_before_expiration, () => WebstudioNotifyPatternResource.pattern_enterprise_admin_payment_warning_lifetime_before_expiration)
        ];
    }

    protected override bool ToAdmins => true;

    public override Task<bool> ShouldSendAsync(PeriodicLetterContext context)
    {
        return Task.FromResult(context.Tariff.State == TariffState.Paid && context.DueDate.AddDays(-7) == context.NowDate
            && context.Quota.Lifetime);
    }

    protected override Task AddTagsAsync(PeriodicLetterContext context, UserInfo user, CultureInfo culture, List<ITagValue> tags)
    {
        tags.Add(TagValues.OrangeButton(Resource("ButtonPurchaseNow", culture),
            externalResources.Site.GetRegionalFullEntry("docspaceprices", culture)
            + "?utm_source=billing&utm_medium=email&utm_campaign=ee_docspace_expire_7_days"));

        return Task.CompletedTask;
    }
}

/// <summary>The day support for a lifetime licence ends.</summary>
[Scope]
public sealed class EnterpriseAdminPaymentWarningLifetimeExpirationNotifyAction(
    UserManager userManager,
    StudioNotifyHelper studioNotifyHelper,
    ITariffService tariffService,
    ExternalResourceSettingsHelper externalResources,
    PeriodicNotifyAction periodicNotifyAction,
    TenantManager tenantManager)
    : BasePeriodicNotifyAction(userManager, studioNotifyHelper, tariffService, periodicNotifyAction, tenantManager)
{
    public override string ID => "enterprise_admin_payment_warning_lifetime_expiration";

    public override List<Pattern> Patterns
    {
        get =>
        [
            new EmailPattern(() => WebstudioNotifyPatternResource.subject_enterprise_admin_payment_warning_lifetime_expiration, () => WebstudioNotifyPatternResource.pattern_enterprise_admin_payment_warning_lifetime_expiration)
        ];
    }

    protected override bool ToAdmins => true;

    public override Task<bool> ShouldSendAsync(PeriodicLetterContext context)
    {
        return Task.FromResult(context.Tariff.State == TariffState.Paid && context.DueDate == context.NowDate
            && context.Quota.Lifetime);
    }

    protected override Task AddTagsAsync(PeriodicLetterContext context, UserInfo user, CultureInfo culture, List<ITagValue> tags)
    {
        tags.Add(TagValues.OrangeButton(Resource("ButtonPurchaseNow", culture),
            externalResources.Site.GetRegionalFullEntry("docspaceprices", culture)
            + "?utm_source=billing&utm_medium=email&utm_campaign=ee_docspace_grace_period"));

        return Task.CompletedTask;
    }
}

/// <summary>A week before a Developer licence expires.</summary>
[Scope]
public sealed class DeveloperAdminPaymentWarningGracePeriodBeforeActivationNotifyAction(
    UserManager userManager,
    StudioNotifyHelper studioNotifyHelper,
    ITariffService tariffService,
    ExternalResourceSettingsHelper externalResources,
    PeriodicNotifyAction periodicNotifyAction,
    TenantManager tenantManager)
    : BasePeriodicNotifyAction(userManager, studioNotifyHelper, tariffService, periodicNotifyAction, tenantManager)
{
    public override string ID => "developer_admin_payment_warning_grace_period_before_activation";

    public override List<Pattern> Patterns
    {
        get =>
        [
            new EmailPattern(() => WebstudioNotifyPatternResource.subject_developer_admin_payment_warning_grace_period_before_activation, () => WebstudioNotifyPatternResource.pattern_developer_admin_payment_warning_grace_period_before_activation)
        ];
    }

    protected override bool ToAdmins => true;

    public override Task<bool> ShouldSendAsync(PeriodicLetterContext context)
    {
        return Task.FromResult(context.Tariff.State == TariffState.Paid && context.DueDate.AddDays(-7) == context.NowDate
            && !context.Quota.Lifetime && context.Quota.Customization);
    }

    protected override Task AddTagsAsync(PeriodicLetterContext context, UserInfo user, CultureInfo culture, List<ITagValue> tags)
    {
        tags.Add(TagValues.OrangeButton(Resource("ButtonPurchaseNow", culture),
            externalResources.Site.GetRegionalFullEntry("docspaceprices", culture)
            + "?utm_source=billing&utm_medium=email&utm_campaign=ee_docspace_expire_7_days"));

        return Task.CompletedTask;
    }
}

/// <summary>The day a Developer licence expires and the grace period begins.</summary>
[Scope]
public sealed class DeveloperAdminPaymentWarningGracePeriodActivationNotifyAction(
    UserManager userManager,
    StudioNotifyHelper studioNotifyHelper,
    ITariffService tariffService,
    ExternalResourceSettingsHelper externalResources,
    PeriodicNotifyAction periodicNotifyAction,
    TenantManager tenantManager)
    : BasePeriodicNotifyAction(userManager, studioNotifyHelper, tariffService, periodicNotifyAction, tenantManager)
{
    public override string ID => "developer_admin_payment_warning_grace_period_activation";

    public override List<Pattern> Patterns
    {
        get =>
        [
            new EmailPattern(() => WebstudioNotifyPatternResource.subject_developer_admin_payment_warning_grace_period_activation, () => WebstudioNotifyPatternResource.pattern_developer_admin_payment_warning_grace_period_activation)
        ];
    }

    protected override bool ToAdmins => true;

    public override Task<bool> ShouldSendAsync(PeriodicLetterContext context)
    {
        return Task.FromResult(context.Tariff.State == TariffState.Paid && context.DueDate == context.NowDate
            && !context.Quota.Lifetime && context.Quota.Customization);
    }

    protected override Task AddTagsAsync(PeriodicLetterContext context, UserInfo user, CultureInfo culture, List<ITagValue> tags)
    {
        tags.Add(TagValues.OrangeButton(Resource("ButtonPurchaseNow", culture),
            externalResources.Site.GetRegionalFullEntry("docspaceprices", culture)
            + "?utm_source=billing&utm_medium=email&utm_campaign=ee_docspace_grace_period"));

        tags.Add(new TagValue(CommonTags.PaymentDelay, TariffService.GetPaymentDelay()));

        return Task.CompletedTask;
    }
}

/// <summary>A week before the grace period of a Developer licence runs out.</summary>
[Scope]
public sealed class DeveloperAdminPaymentWarningGracePeriodBeforeExpirationNotifyAction(
    UserManager userManager,
    StudioNotifyHelper studioNotifyHelper,
    ITariffService tariffService,
    ExternalResourceSettingsHelper externalResources,
    PeriodicNotifyAction periodicNotifyAction,
    TenantManager tenantManager)
    : BasePeriodicNotifyAction(userManager, studioNotifyHelper, tariffService, periodicNotifyAction, tenantManager)
{
    public override string ID => "developer_admin_payment_warning_grace_period_before_expiration";

    public override List<Pattern> Patterns
    {
        get =>
        [
            new EmailPattern(() => WebstudioNotifyPatternResource.subject_developer_admin_payment_warning_grace_period_before_expiration, () => WebstudioNotifyPatternResource.pattern_developer_admin_payment_warning_grace_period_before_expiration)
        ];
    }

    protected override bool ToAdmins => true;

    public override Task<bool> ShouldSendAsync(PeriodicLetterContext context)
    {
        return Task.FromResult(context.Tariff.State == TariffState.Delay && context.DelayDueDate.AddDays(-7) == context.NowDate
            && context.Quota.Customization);
    }

    protected override Task AddTagsAsync(PeriodicLetterContext context, UserInfo user, CultureInfo culture, List<ITagValue> tags)
    {
        tags.Add(TagValues.OrangeButton(Resource("ButtonPurchaseNow", culture),
            externalResources.Site.GetRegionalFullEntry("docspaceprices", culture)
            + "?utm_source=billing&utm_medium=email&utm_campaign=ee_docspace_grace_period_expire_soon"));

        return Task.CompletedTask;
    }
}

/// <summary>The day the grace period of a Developer licence runs out.</summary>
[Scope]
public sealed class DeveloperAdminPaymentWarningGracePeriodExpirationNotifyAction(
    UserManager userManager,
    StudioNotifyHelper studioNotifyHelper,
    ITariffService tariffService,
    ExternalResourceSettingsHelper externalResources,
    PeriodicNotifyAction periodicNotifyAction,
    TenantManager tenantManager)
    : BasePeriodicNotifyAction(userManager, studioNotifyHelper, tariffService, periodicNotifyAction, tenantManager)
{
    public override string ID => "developer_admin_payment_warning_grace_period_expiration";

    public override List<Pattern> Patterns
    {
        get =>
        [
            new EmailPattern(() => WebstudioNotifyPatternResource.subject_developer_admin_payment_warning_grace_period_expiration, () => WebstudioNotifyPatternResource.pattern_developer_admin_payment_warning_grace_period_expiration)
        ];
    }

    protected override bool ToAdmins => true;

    public override Task<bool> ShouldSendAsync(PeriodicLetterContext context)
    {
        return Task.FromResult(context.Tariff.State == TariffState.Delay && context.DelayDueDate == context.NowDate
            && context.Quota.Customization);
    }

    protected override Task AddTagsAsync(PeriodicLetterContext context, UserInfo user, CultureInfo culture, List<ITagValue> tags)
    {
        tags.Add(TagValues.OrangeButton(Resource("ButtonPurchaseNow", culture),
            externalResources.Site.GetRegionalFullEntry("docspaceprices", culture)
            + "?utm_source=billing&utm_medium=email&utm_campaign=ee_docspace_no_available"));

        return Task.CompletedTask;
    }
}

[Scope]
public sealed class UserTypeChangedNotifyAction(StudioNotifyHelper studioNotifyHelper, ExternalResourceSettingsHelper externalResourceSettingsHelper, TenantManager tenantManager) : NotifyAction(tenantManager)
{
    public override string ID => "user_type_changed";

    // a caller can repeat PUT people/type/{type} at will
    public override bool SuppressRepeats => true;

    public override string[] DeduplicationTags => [CommonTags.NewUserType];

    public override List<Pattern> Patterns
    {
        get =>
        [
            new EmailPattern(() => WebstudioNotifyPatternResource.subject_user_type_changed, () => WebstudioNotifyPatternResource.pattern_user_type_changed)
        ];
    }

    public void Init(UserInfo u, EmployeeType type, string userType)
    {
        var culture = GetCulture(u);
        var txtTrulyYours = WebstudioNotifyPatternResource.ResourceManager.GetString("TrulyYoursText", culture);

        Tags =
        [
            new TagValue(CommonTags.NewUserType, type.ToStringFast()),
            new TagValue("UserType", userType),
            new TagValue("HelpCenterUrl", externalResourceSettingsHelper.Helpcenter.GetRegionalFullEntry("accessrights", culture)),
            new TagValue(CommonTags.Culture, culture.Name),
            TagValues.TrulyYours(studioNotifyHelper, txtTrulyYours)
        ];
    }
}

[Scope]
public sealed class UserRoleChangedNotifyAction(ExternalResourceSettingsHelper externalResourceSettingsHelper, StudioNotifyHelper studioNotifyHelper, TenantManager tenantManager) : NotifyAction(tenantManager)
{
    public override string ID => "user_role_changed";

    // a caller can repeat PUT files/rooms/{id}/share at will
    public override bool SuppressRepeats => true;

    public override string[] DeduplicationTags => [CommonTags.AccessLevel];

    public override List<Pattern> Patterns
    {
        get =>
        [
            new EmailPattern(() => WebstudioNotifyPatternResource.subject_user_role_changed, () => WebstudioNotifyPatternResource.pattern_user_role_changed)
        ];
    }

    public void Init(UserInfo user, string roomTitle, string roomUrl, string accessLevel, string userRole)
    {
        var culture = GetCulture(user);
        var txtTrulyYours = WebstudioNotifyPatternResource.ResourceManager.GetString("TrulyYoursText", culture);

        Tags =
        [
            new TagValue("RoomTitle", (roomTitle ?? WebstudioNotifyPatternResource.ResourceManager.GetString("PrivateRoomTitle", culture)).HtmlEncode()),
            new TagValue("RoomUrl", roomUrl),
            new TagValue(CommonTags.AccessLevel, accessLevel),
            new TagValue("UserRole", userRole),
            new TagValue("HelpCenterUrl", externalResourceSettingsHelper.Helpcenter.GetRegionalFullEntry("accessrights", culture)),
            new TagValue(CommonTags.Culture, culture.Name),
            TagValues.TrulyYours(studioNotifyHelper, txtTrulyYours)
        ];
    }
}

[Scope]
public sealed class UserLegacyAgentRoleChangedNotifyAction(ExternalResourceSettingsHelper externalResourceSettingsHelper, StudioNotifyHelper studioNotifyHelper, TenantManager tenantManager) : NotifyAction(tenantManager)
{
    public override string ID => "user_agent_role_changed";

    // a caller can repeat PUT files/rooms/{id}/share at will
    public override bool SuppressRepeats => true;

    public override string[] DeduplicationTags => [CommonTags.AccessLevel];

    public override List<Pattern> Patterns
    {
        get =>
        [
            new EmailPattern(() => WebstudioNotifyPatternResource.subject_user_agent_role_changed, () => WebstudioNotifyPatternResource.pattern_user_agent_role_changed)
        ];
    }

    public void Init(UserInfo user, string roomTitle, string roomUrl, string accessLevel, string userRole)
    {
        var culture = GetCulture(user);
        var txtTrulyYours = WebstudioNotifyPatternResource.ResourceManager.GetString("TrulyYoursText", culture);

        Tags =
        [
            new TagValue("RoomTitle", (roomTitle ?? WebstudioNotifyPatternResource.ResourceManager.GetString("PrivateRoomTitle", culture)).HtmlEncode()),
            new TagValue("RoomUrl", roomUrl),
            new TagValue(CommonTags.AccessLevel, accessLevel),
            new TagValue("UserRole", userRole),
            new TagValue("HelpCenterUrl", externalResourceSettingsHelper.Helpcenter.GetRegionalFullEntry("accessrights", culture)),
            new TagValue(CommonTags.Culture, culture.Name),
            TagValues.TrulyYours(studioNotifyHelper, txtTrulyYours)
        ];
    }
}

[Scope]
public sealed class TopUpWalletErrorNotifyAction(CommonLinkUtility commonLinkUtility, StudioNotifyHelper studioNotifyHelper, TenantManager tenantManager) : NotifyAction(tenantManager)
{
    public override string ID => "top_up_wallet_error";

    public override List<Pattern> Patterns
    {
        get =>
        [
            new EmailPattern(() => WebstudioNotifyPatternResource.subject_top_up_wallet_error, () => WebstudioNotifyPatternResource.pattern_top_up_wallet_error),
            new TelegramPattern(() => WebstudioNotifyPatternResource.pattern_top_up_wallet_error)
        ];
    }

    public void Init(UserInfo user)
    {
        var culture = GetCulture(user);
        var orangeButtonText = WebstudioNotifyPatternResource.ResourceManager.GetString("ButtonGoToWalletSettings", GetCulture(user));
        var txtTrulyYours = WebstudioNotifyPatternResource.ResourceManager.GetString("TrulyYoursText", culture);

        Tags =
        [
            new TagValue(CommonTags.UserName, user.FirstName.HtmlEncode()),
            new TagValue(CommonTags.Culture, culture.Name),
            TagValues.OrangeButton(orangeButtonText, commonLinkUtility.GetFullAbsolutePath("~/billing/wallet")),
            TagValues.TrulyYours(studioNotifyHelper, txtTrulyYours)
        ];
    }
}

[Scope]
public sealed class WalletAutoTopUpUnavailableNotifyAction(CommonLinkUtility commonLinkUtility, StudioNotifyHelper studioNotifyHelper, TenantManager tenantManager) : NotifyAction(tenantManager)
{
    public override string ID => "wallet_auto_top_up_unavailable";

    public override List<Pattern> Patterns
    {
        get =>
        [
            new EmailPattern(() => WebstudioNotifyPatternResource.subject_wallet_auto_top_up_unavailable, () => WebstudioNotifyPatternResource.pattern_wallet_auto_top_up_unavailable),
            new TelegramPattern(() => WebstudioNotifyPatternResource.pattern_wallet_auto_top_up_unavailable)
        ];
    }

    public void Init(UserInfo user)
    {
        var culture = GetCulture(user);
        var orangeButtonText = WebstudioNotifyPatternResource.ResourceManager.GetString("ButtonGoToWalletSettings", culture);
        var txtTrulyYours = WebstudioNotifyPatternResource.ResourceManager.GetString("TrulyYoursText", culture);

        Tags =
        [
            new TagValue(CommonTags.UserName, user.FirstName.HtmlEncode()),
            new TagValue(CommonTags.Culture, culture.Name),
            TagValues.OrangeButton(orangeButtonText, commonLinkUtility.GetFullAbsolutePath("~/billing/wallet")),
            TagValues.TrulyYours(studioNotifyHelper, txtTrulyYours)
        ];
    }
}

[Scope]
public sealed class LowWalletBalanceNotifyAction(CommonLinkUtility commonLinkUtility, StudioNotifyHelper studioNotifyHelper, TenantManager tenantManager) : NotifyAction(tenantManager)
{
    public override string ID => "low_wallet_balance";

    public override List<Pattern> Patterns
    {
        get =>
        [
            new EmailPattern(() => WebstudioNotifyPatternResource.subject_low_wallet_balance, () => WebstudioNotifyPatternResource.pattern_low_wallet_balance),
            new TelegramPattern(() => WebstudioNotifyPatternResource.pattern_low_wallet_balance)
        ];
    }

    public void Init(UserInfo user)
    {
        var culture = GetCulture(user);
        var orangeButtonText = WebstudioNotifyPatternResource.ResourceManager.GetString("ButtonGoToWalletSettings", culture);
        var txtTrulyYours = WebstudioNotifyPatternResource.ResourceManager.GetString("TrulyYoursText", culture);

        Tags =
        [
            new TagValue(CommonTags.UserName, user.FirstName.HtmlEncode()),
            new TagValue(CommonTags.Culture, culture.Name),
            TagValues.OrangeButton(orangeButtonText, commonLinkUtility.GetFullAbsolutePath("~/billing/wallet")),
            TagValues.TrulyYours(studioNotifyHelper, txtTrulyYours)
        ];
    }
}

[Scope]
public sealed class UpcomingSubscriptionPaymentNotifyAction(StudioNotifyHelper studioNotifyHelper, TenantManager tenantManager) : NotifyAction(tenantManager)
{
    public override string ID => "upcoming_subscription_payment";

    public override List<Pattern> Patterns
    {
        get =>
        [
            new EmailPattern(() => WebstudioNotifyPatternResource.subject_upcoming_subscription_payment, () => WebstudioNotifyPatternResource.pattern_upcoming_subscription_payment)
        ];
    }

    // subscriptionName gives the subscriptions the upcoming payment covers, joined with a comma and
    // localized for the recipient - e.g. "Additional disk storage, Docs Connect". It lands in the
    // subject as well, so it must stay plain text.
    public void Init(UserInfo user, Func<CultureInfo, string> subscriptionName)
    {
        var culture = GetCulture(user);
        var txtTrulyYours = WebstudioNotifyPatternResource.ResourceManager.GetString("TrulyYoursText", culture);

        Tags =
        [
            new TagValue(CommonTags.UserName, user.FirstName.HtmlEncode()),
            new TagValue(CommonTags.Culture, culture.Name),
            new TagValue("SubscriptionName", subscriptionName(culture)),
            TagValues.TrulyYours(studioNotifyHelper, txtTrulyYours)
        ];
    }
}

[Scope]
public sealed class RenewSubscriptionErrorNotifyAction(CommonLinkUtility commonLinkUtility, StudioNotifyHelper studioNotifyHelper, TenantManager tenantManager) : NotifyAction(tenantManager)
{
    public override string ID => "renew_subscription_error";

    public override List<Pattern> Patterns
    {
        get =>
        [
            new EmailPattern(() => WebstudioNotifyPatternResource.subject_renew_subscription_error, () => WebstudioNotifyPatternResource.pattern_renew_subscription_error),
            new TelegramPattern(() => WebstudioNotifyPatternResource.pattern_renew_subscription_error)
        ];
    }

    // serviceName is the billing service of the subscription (TenantQuota.ServiceName); the letter names it the
    // way the customer operations report does - "Business plan", "Admins" - in the recipient's culture. The unit
    // is a label in front of the number ("Admins: 2"), as the report's column headers read, so it needs no
    // agreement with the number in any language.
    public void Init(UserInfo user, string serviceName, int quantity)
    {
        var culture = GetCulture(user);
        var orangeButtonText = WebstudioNotifyPatternResource.ResourceManager.GetString("ButtonVisitBillingSection", culture);
        var txtTrulyYours = WebstudioNotifyPatternResource.ResourceManager.GetString("TrulyYoursText", culture);

        var (normalizedServiceName, title, unit) = WalletServiceDescriptionManager.GetServiceTitleAndUom(serviceName, null, culture);

        Tags =
        [
            new TagValue(CommonTags.UserName, user.FirstName.HtmlEncode()),
            new TagValue(CommonTags.Culture, culture.Name),
            new TagValue("ServiceName", title ?? normalizedServiceName),
            new TagValue("ServiceUnit", unit ?? string.Empty),
            new TagValue("ServiceQuantity", $"{quantity}"),
            TagValues.OrangeButton(orangeButtonText, commonLinkUtility.GetFullAbsolutePath("~/billing/overview")),
            TagValues.TrulyYours(studioNotifyHelper, txtTrulyYours)
        ];
    }
}

[Scope]
public sealed class ApiKeyExpiredNotifyAction(StudioNotifyHelper studioNotifyHelper, TenantManager tenantManager) : NotifyAction(tenantManager)
{
    public override string ID => "api_key_expired";

    public override List<Pattern> Patterns
    {
        get =>
        [
            new EmailPattern(() => WebstudioNotifyPatternResource.subject_api_key_expired, () => WebstudioNotifyPatternResource.pattern_api_key_expired)
        ];
    }

    public void Init(UserInfo user, string keyName)
    {
        var culture = GetCulture(user);

        var txtTrulyYours = WebstudioNotifyPatternResource.ResourceManager.GetString("TrulyYoursText", culture);

        Tags =
        [
            new TagValue(CommonTags.UserName, user.FirstName.HtmlEncode()),
            new TagValue(CommonTags.Message, keyName.HtmlEncode()),
            new TagValue(CommonTags.Culture, culture.Name),
            TagValues.TrulyYours(studioNotifyHelper, txtTrulyYours)
        ];
    }
}

[Scope]
public sealed class AdminNotifyAction(TenantManager tenantManager) : NotifyAction(tenantManager)
{
    public override string ID => "admin_notify";

    public override List<Pattern> Patterns
    {
        get =>
        [
            //new EmailPattern("admin_notify", () => WebstudioNotifyPatternResource.subject_admin_notify, () => WebstudioNotifyPatternResource.pattern_admin_notify)
        ];
    }
}

[Scope]
public sealed class SelfProfileUpdatedNotifyAction(TenantManager tenantManager) : NotifyAction(tenantManager)
{
    public override string ID => "self_profile_updated";

    public override List<Pattern> Patterns =>
    [
        new EmailPattern(() => WebstudioNotifyPatternResource.subject_self_profile_updated, () => WebstudioNotifyPatternResource.pattern_self_profile_updated),
        new TelegramPattern(() => WebstudioNotifyPatternResource.pattern_self_profile_updated_tg)
    ];
}

[Scope]
public sealed class PeriodicNotifyAction(TenantManager tenantManager) : NotifyAction(tenantManager)
{
    public override string ID => "periodic_notify";

    public override List<Pattern> Patterns
    {
        get =>
        [
            //new EmailPattern("periodic_notify", () => WebstudioNotifyPatternResource.subject_periodic_notify, () => WebstudioNotifyPatternResource.pattern_periodic_notify)
        ];
    }
}
