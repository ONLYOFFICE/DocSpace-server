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
public class StudioWhatsNewNotify(TenantManager tenantManager,
    ITariffService tariffService,
    TenantUtil tenantUtil,
    StudioNotifyHelper studioNotifyHelper,
    UserManager userManager,
    SecurityContext securityContext,
    CoreSettings coreSettings,
    IConfiguration configuration,
    WorkContext workContext,
    ILoggerFactory loggerFactory,
    AuditEventsRepository auditEventsRepository,
    WebItemManager webItemManager,
    DisplayUserSettingsHelper displayUserSettingsHelper,
    IServiceProvider serviceProvider)
{
    private readonly ILogger _log = loggerFactory.CreateLogger("ASC.Notify");

    public static readonly List<MessageAction?> DailyActions =
    [
        MessageAction.FileCreated,
        MessageAction.FileUpdatedRevisionComment,
        MessageAction.RoomCreated,
        MessageAction.AgentCreated,
        MessageAction.SkillSetCreated,
        MessageAction.KnowledgeBaseCreated,
        MessageAction.RoomRemoveUser,
        MessageAction.RoomRenamed,
        MessageAction.AgentRenamed,
        MessageAction.SkillSetRenamed,
        MessageAction.KnowledgeBaseRenamed,
        MessageAction.RoomArchived,
        MessageAction.UserCreated,
        MessageAction.UserUpdated
    ];

    public static readonly List<MessageAction?> RoomsActivityActions =
    [
        MessageAction.FileUploaded,
        MessageAction.UserFileUpdated,
        MessageAction.RoomCreateUser,
        MessageAction.RoomUpdateAccessForUser,
        MessageAction.UsersUpdatedType,
        MessageAction.FormStartedToFill,
        MessageAction.FormPartiallyFilled,
        MessageAction.FormCompletelyFilled,
        MessageAction.FormStopped
    ];

    public async Task SendMsgWhatsNewAsync(DateTime scheduleDate, WhatsNewType whatsNewType)
    {
        var products = webItemManager.GetItemsAll<IProduct>();

        if (products.Count == 0)
        {
            _log.InformationNoProducts();
            return;
        }

        _log.InformationStartSendWhatsNew();

        var tenants = await GetChangedTenantsAsync(scheduleDate, whatsNewType);

        foreach (var tenantId in tenants)
        {
            await SendMsgWhatsNewAsync(tenantId, scheduleDate, whatsNewType, products);
        }
    }

    private async Task<IEnumerable<int>> GetChangedTenantsAsync(DateTime date, WhatsNewType whatsNewType)
    {
        return whatsNewType switch
        {
            WhatsNewType.DailyFeed => await auditEventsRepository.GetTenantsAsync(date.Date.AddDays(-1), date.Date.AddSeconds(-1)),
            WhatsNewType.RoomsActivity => await auditEventsRepository.GetTenantsAsync(date.AddHours(-1), date.AddSeconds(-1)),
            _ => []
        };
    }

    private async Task SendMsgWhatsNewAsync(int tenantId, DateTime scheduleDate, WhatsNewType whatsNewType, List<IProduct> products)
    {
        try
        {
            var tenant = await tenantManager.GetTenantAsync(tenantId);
            if (tenant is not { Status: TenantStatus.Active } || !TimeToSendWhatsNew(tenantUtil.DateTimeFromUtc(tenant.TimeZone, scheduleDate), whatsNewType))
            {
                return;
            }

            tenantManager.SetCurrentTenant(tenant);

            if (TariffState.NotPaid <= (await tariffService.GetTariffAsync(tenantId)).State)
            {
                return;
            }

            var client = workContext.RegisterClient(serviceProvider, studioNotifyHelper.NotifySource);

            _log.InformationStartSendWhatsNewIn(tenant.GetTenantDomain(coreSettings), tenantId);
            var portalData = new WhatsNewPortalData();

            foreach (var user in await userManager.GetUsersAsync(EmployeeStatus.Active))
            {
                _log.Debug($"SendMsgWhatsNew start checking subscription: {user.Email}");//temp

                if (!await CheckSubscriptionAsync(user, whatsNewType))
                {
                    continue;
                }

                _log.Debug($"SendMsgWhatsNew checking subscription complete: {user.Email}");//temp

                await securityContext.AuthenticateMeWithoutCookieAsync(tenant.Id, user.Id);

                var culture = string.IsNullOrEmpty(user.CultureName) ? tenant.GetCulture() : user.GetCulture();

                CultureInfo.CurrentCulture = culture;
                CultureInfo.CurrentUICulture = culture;

                var auditEvents = new List<ActivityInfo>();

                foreach (var p in products)
                {
                    auditEvents.AddRange(await p.GetAuditEventsAsync(scheduleDate, user.Id, tenant, whatsNewType, culture, portalData));
                }

                _log.Debug($"SendMsgWhatsNew auditEvents count : {auditEvents.Count}");//temp

                var userActivities = new HashSet<string>();

                foreach (var e in auditEvents)
                {
                    if (TryGetUserActivityText(e, out var activityText))
                    {
                        userActivities.Add(activityText);
                    }
                }

                _log.Debug($"SendMsgWhatsNew userActivities count : {userActivities.Count}");//temp

                var roomsActivityNotifyAction = serviceProvider.GetService<RoomsActivityNotifyAction>();
                roomsActivityNotifyAction.Init(scheduleDate, whatsNewType, userActivities);

                var sendWhatsNewNotifyAction = serviceProvider.GetService<SendWhatsNewNotifyAction>();
                sendWhatsNewNotifyAction.Init(scheduleDate, whatsNewType, userActivities);

                INotifyAction action = whatsNewType == WhatsNewType.RoomsActivity ? roomsActivityNotifyAction : sendWhatsNewNotifyAction;

                if (userActivities.Count != 0)
                {
                    _log.InformationSendWhatsNewTo(user.Email);
                    await client.SendNoticeAsync(action, null, user);
                }
            }
        }
        catch (Exception error)
        {
            _log.ErrorSendMsgWhatsNew(error);
        }
    }

    internal bool TryGetUserActivityText(ActivityInfo activityInfo, out string userActivityText)
    {
        userActivityText = null;
        var action = activityInfo.Action;

        var user = userManager.GetUsers(activityInfo.UserId);

        var date = activityInfo.Date.ConvertNumerals("t");
        var userName = user.DisplayUserName(displayUserSettingsHelper);
        var userRole = activityInfo.UserRole;
        var fileUrl = activityInfo.FileUrl;
        var fileTitle = HtmlUtil.GetText(activityInfo.FileTitle, 512);
        var roomsUrl = activityInfo.RoomUri;
        var roomsTitle = activityInfo.RoomTitle;
        var oldRoomTitle = activityInfo.RoomOldTitle;

        var targetUserNames = "";
        var targetUserEmail = "";

        if (action == MessageAction.UsersUpdatedType)
        {
            var targetUsers = activityInfo.TargetUsers.Select(userManager.GetUsers);
            var rawTargetUserNames = targetUsers.Select(r => r.DisplayUserName(displayUserSettingsHelper));
            targetUserNames = string.Join(",", rawTargetUserNames);
        }
        else if (activityInfo.TargetUsers != null)
        {
            var targetUser = userManager.GetUsers(activityInfo.TargetUsers.FirstOrDefault());
            targetUserEmail = targetUser.Email;
            targetUserNames = targetUser.DisplayUserName(displayUserSettingsHelper);
        }


        if (action == MessageAction.FileCreated)
        {
            var pattern = activityInfo.IsSharedForMe
                ? WebstudioNotifyPatternResource.ActionFileCreatedInSharedForMe
                : WebstudioNotifyPatternResource.ActionFileCreated;

            userActivityText = string.Format(pattern, userName, fileUrl, fileTitle, roomsUrl, roomsTitle, date);
        }
        else if (action == MessageAction.FileUpdatedRevisionComment)
        {
            var pattern = activityInfo.IsSharedForMe
                ? WebstudioNotifyPatternResource.ActionNewCommentInSharedForMe
                : WebstudioNotifyPatternResource.ActionNewComment;

            userActivityText = string.Format(pattern, userName, fileUrl, fileTitle, roomsUrl, roomsTitle, date);
        }
        else if (action == MessageAction.RoomCreated)
        {
            userActivityText = string.Format(WebstudioNotifyPatternResource.ActionRoomCreated,
                userName, roomsUrl, roomsTitle, date);
        }
        else if (action == MessageAction.AgentCreated)
        {
            userActivityText = string.Format(WebstudioNotifyPatternResource.ActionAgentCreated,
                userName, roomsUrl, roomsTitle, date);
        }
        else if (action == MessageAction.SkillSetCreated)
        {
            userActivityText = string.Format(WebstudioNotifyPatternResource.ActionSkillSetCreated,
                userName, roomsUrl, roomsTitle, date);
        }
        else if (action == MessageAction.KnowledgeBaseCreated)
        {
            userActivityText = string.Format(WebstudioNotifyPatternResource.ActionKnowledgeBaseCreated,
                userName, roomsUrl, roomsTitle, date);
        }
        else if (action == MessageAction.RoomRenamed)
        {
            userActivityText = string.Format(WebstudioNotifyPatternResource.ActionRoomRenamed,
                userName, oldRoomTitle, roomsUrl, roomsTitle, date);
        }
        else if (action == MessageAction.AgentRenamed)
        {
            userActivityText = string.Format(WebstudioNotifyPatternResource.ActionAgentRenamed,
                userName, oldRoomTitle, roomsUrl, roomsTitle, date);
        }
        else if (action == MessageAction.SkillSetRenamed)
        {
            userActivityText = string.Format(WebstudioNotifyPatternResource.ActionSkillSetRenamed,
                userName, oldRoomTitle, roomsUrl, roomsTitle, date);
        }
        else if (action == MessageAction.KnowledgeBaseRenamed)
        {
            userActivityText = string.Format(WebstudioNotifyPatternResource.ActionKnowledgeBaseRenamed,
                userName, oldRoomTitle, roomsUrl, roomsTitle, date);
        }
        else if (action == MessageAction.RoomArchived)
        {
            userActivityText = string.Format(WebstudioNotifyPatternResource.ActionRoomArchived,
                userName, roomsUrl, roomsTitle, date);
        }
        else if (action == MessageAction.UserCreated)
        {
            userActivityText = string.Format(WebstudioNotifyPatternResource.ActionUserCreated,
                targetUserNames, targetUserEmail, date);
        }
        else if (action == MessageAction.UserUpdated)
        {
            userActivityText = string.Format(WebstudioNotifyPatternResource.ActionUserUpdated,
                targetUserNames, targetUserEmail, date);
        }
        else if (action == MessageAction.FileUploaded)
        {
            var pattern = activityInfo.IsSharedForMe
                ? WebstudioNotifyPatternResource.ActionFileUploadedInSharedForMe
                : activityInfo.IsAgent && activityInfo.IsKnowledge
                    ? WebstudioNotifyPatternResource.ActionFileUploadedToAgentKnowledge
                    : WebstudioNotifyPatternResource.ActionFileUploaded;

            userActivityText = string.Format(pattern, userName, fileUrl, fileTitle, roomsUrl, roomsTitle, date);
        }
        else if (action == MessageAction.UserFileUpdated)
        {
            var pattern = activityInfo.IsSharedForMe
                ? WebstudioNotifyPatternResource.ActionFileEditedInSharedForMe
                : WebstudioNotifyPatternResource.ActionFileEdited;

            userActivityText = string.Format(pattern, userName, fileUrl, fileTitle, roomsUrl, roomsTitle);
        }
        else if (action == MessageAction.RoomCreateUser)
        {
            var pattern = activityInfo.IsAgent
                ? WebstudioNotifyPatternResource.ActionUserAddedToAgent
                : WebstudioNotifyPatternResource.ActionUserAddedToRoom;

            userActivityText = string.Format(pattern, targetUserNames, roomsUrl, roomsTitle);
        }
        else if (action == MessageAction.RoomRemoveUser)
        {
            var pattern = activityInfo.IsAgent
                ? WebstudioNotifyPatternResource.ActionUserRemovedFromAgent
                : WebstudioNotifyPatternResource.ActionUserRemovedFromRoom;

            userActivityText = string.Format(pattern, targetUserNames, roomsUrl, roomsTitle, date);
        }
        else if (action == MessageAction.RoomUpdateAccessForUser)
        {
            var pattern = activityInfo.IsAgent
                ? WebstudioNotifyPatternResource.ActionAgentUpdateAccessForUser
                : WebstudioNotifyPatternResource.ActionRoomUpdateAccessForUser;

            userActivityText = string.Format(pattern, targetUserNames, userRole, roomsUrl, roomsTitle);
        }
        else if (action == MessageAction.RoomDeleted)
        {
            userActivityText = string.Format(WebstudioNotifyPatternResource.ActionRoomRemoved,
                userName, oldRoomTitle);
        }
        else if (action == MessageAction.AgentDeleted)
        {
            userActivityText = string.Format(WebstudioNotifyPatternResource.ActionAgentRemoved,
                userName, oldRoomTitle);
        }
        else if (action == MessageAction.UsersUpdatedType)
        {
            userActivityText = string.Format(WebstudioNotifyPatternResource.ActionUsersUpdatedType,
                userName, targetUserNames, userRole);
        }
        else
        {
            return false;
        }

        return true;
    }

    private async Task<bool> CheckSubscriptionAsync(UserInfo user, WhatsNewType whatsNewType)
    {
        if (whatsNewType == WhatsNewType.DailyFeed &&
            await studioNotifyHelper.IsSubscribedToNotifyAsync(user, serviceProvider.GetService<SendWhatsNewNotifyAction>()))
        {
            return true;
        }

        if (whatsNewType == WhatsNewType.RoomsActivity &&
            await studioNotifyHelper.IsSubscribedToNotifyAsync(user, serviceProvider.GetService<RoomsActivityNotifyAction>()))
        {
            return true;
        }

        return false;
    }

    private bool TimeToSendWhatsNew(DateTime currentTime, WhatsNewType type)
    {
        if (type == WhatsNewType.RoomsActivity)
        {
            return true;
        }

        var hourToSend = 7;
        if (!string.IsNullOrEmpty(configuration["web:whatsnew-time"]) && int.TryParse(configuration["web:whatsnew-time"], out var hour))
        {
            hourToSend = hour;
        }
        return currentTime.Hour == hourToSend;
    }
}

public class ActivityInfo
{
    public Guid UserId { get; init; }
    public MessageAction Action { get; init; }
    public DateTime Date { get; init; }
    public string FileTitle { get; set; }
    public string FileUrl { get; set; }
    public string RoomUri { get; set; }
    public string RoomTitle { get; set; }
    public string RoomOldTitle { get; set; }
    public List<Guid> TargetUsers { get; set; }
    public string UserRole { get; set; }
    public bool IsAgent { get; set; }
    public bool IsKnowledge { get; set; }
    public bool IsSharedForMe { get; set; }
}

public enum WhatsNewType
{
    DailyFeed = 0,
    RoomsActivity = 1
}
