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

namespace ASC.Notify.Tests.Rooms;

/// <summary>
/// The daily feed digest names a skill set (an Instructions room) and a knowledge base (a Knowledge room) as such and
/// links them to the AI rooms section, not to Rooms. The events are read from the audit trail the way
/// <c>ProductEntryPoint.GetAuditEventsAsync</c> reads them; a created event is listed for a DocSpace admin only. A created
/// event is written by <see cref="FilesMessageService"/>, with a <see cref="MessageInitiator"/>: the overload the product
/// calls writes nothing without an HTTP request, which this stack has not. A renamed event is inserted: this stack runs no
/// Web.Studio, the only subscriber that stores an action the repository does not save at once, and the description of a
/// rename is read end to end by <c>AiChatAuditTests</c> of the Files suite.
/// </summary>
public class AiRoomsDigestTests
{
    [Theory]
    [InlineData(MessageAction.SkillSetCreated, FolderType.InstructionsRoom, "created a new skill set", "ai-rooms/{0}/filter?folder={0}")]
    [InlineData(MessageAction.KnowledgeBaseCreated, FolderType.KnowledgeRoom, "created a new knowledge base", "ai-rooms/{0}/filter?folder={0}")]
    [InlineData(MessageAction.RoomCreated, FolderType.CustomRoom, "created a new room", "rooms/shared/{0}/filter?withSubfolders=false&folder={0}&")]
    public async Task CreatedEvent_IsListedWithItsTextAndTheLinkOfItsSection(MessageAction action, FolderType roomType, string verb, string link)
    {
        using var scope = await OpenScopeAsync();

        var actor = await CreateMemberAsync(scope);
        var globalFolder = scope.Services.GetRequiredService<GlobalFolderHelper>();
        var parentId = roomType == FolderType.CustomRoom ? await globalFolder.GetFolderVirtualRooms() : await globalFolder.GetFolderAiHubAsync();
        var room = NewFolder(scope, roomType, parentId, actor.Id);
        var roomId = room.Id;
        var title = room.Title;

        await AuthenticateAsync(scope, actor.Id);
        await scope.Services.GetRequiredService<FilesMessageService>().SendAsync(action, room, MessageInitiator.System, room.Title);
        await AuthenticateAsync(scope, scope.Tenant.OwnerId);

        var scheduleDate = (await WaitForAuditEventsAsync(scope, [roomId])).Single().Date.AddDays(1);

        var activities = await scope.Services.GetRequiredService<FilesProductEntryPoint>()
            .GetAuditEventsAsync(scheduleDate, scope.Tenant.OwnerId, scope.Tenant, WhatsNewType.DailyFeed, scope.Culture, new WhatsNewPortalData());

        var activity = activities.Should().ContainSingle(a => a.RoomTitle == title).Subject;
        activity.RoomUri.Should().Contain("/" + string.Format(link, roomId));

        scope.Services.GetRequiredService<StudioWhatsNewNotify>().TryGetUserActivityText(activity, out var text).Should().BeTrue();
        text.Should().Be($"<b>{DisplayName(scope, actor)}</b> {verb}: <a href=\"{activity.RoomUri}\" style=\"color:#FF6F3D;\">{title}</a> - <b>{activity.Date.ConvertNumerals("t")}</b>");

        var member = await CreateMemberAsync(scope);
        (await DigestOfAsync(scope, member, scheduleDate)).Should().NotContain(a => a.RoomTitle == title);
    }

    /// <summary>
    /// The created event of an AI project deleted before the digest was built is left out, for a DocSpace admin too,
    /// while that of a deleted ordinary room is listed: the digest takes the type of the room from the stored description
    /// once the room itself is gone. Both actions are tracked by the history; that the type is stored for an action the
    /// history does not track is <see cref="UntrackedActionOfARoom_StoresTheTypeOfTheRoom"/>.
    /// </summary>
    [Fact]
    public async Task CreatedEventOfDeletedAiProject_IsLeftOut()
    {
        using var scope = await OpenScopeAsync();

        var actor = await CreateMemberAsync(scope);
        var globalFolder = scope.Services.GetRequiredService<GlobalFolderHelper>();
        var room = NewFolder(scope, FolderType.CustomRoom, await globalFolder.GetFolderVirtualRooms(), actor.Id);
        var project = NewFolder(scope, FolderType.AiProjectRoom, await globalFolder.GetFolderAiHubAsync(), actor.Id);

        await AuthenticateAsync(scope, actor.Id);

        var filesMessageService = scope.Services.GetRequiredService<FilesMessageService>();
        await filesMessageService.SendAsync(MessageAction.RoomCreated, room, MessageInitiator.System, room.Title);
        await filesMessageService.SendAsync(MessageAction.AgentCreated, project, MessageInitiator.System, project.Title);

        await AuthenticateAsync(scope, scope.Tenant.OwnerId);

        var dates = await WaitForAuditEventsAsync(scope, [room.Id, project.Id]);
        dates.Should().HaveCount(2);
        dates.Select(d => d.Date).Distinct().Should().ContainSingle();

        var activities = await scope.Services.GetRequiredService<FilesProductEntryPoint>()
            .GetAuditEventsAsync(dates[0].Date.AddDays(1), scope.Tenant.OwnerId, scope.Tenant, WhatsNewType.DailyFeed, scope.Culture, new WhatsNewPortalData());

        activities.Should().ContainSingle(a => a.RoomTitle == room.Title);
        activities.Should().NotContain(a => a.RoomTitle == project.Title);
    }

    /// <summary>
    /// A rename of a skill set or a knowledge base reaches a manager of the room with its text and the link to the AI
    /// rooms section, and neither a member who may only read the room nor a member outside it. The room and its members
    /// are stored, and each digest is read as the recipient, all of them in one mailing, as <see cref="StudioWhatsNewNotify"/> reads it.
    /// </summary>
    [Theory]
    [InlineData(MessageAction.SkillSetRenamed, FolderType.InstructionsRoom, "renamed the skill set")]
    [InlineData(MessageAction.KnowledgeBaseRenamed, FolderType.KnowledgeRoom, "renamed the knowledge base")]
    public async Task RenamedEvent_ReachesAManagerOfTheRoom_NotAReaderOrAnOutsider(MessageAction action, FolderType roomType, string verb)
    {
        using var scope = await OpenScopeAsync();

        var actor = await CreateMemberAsync(scope);
        var manager = await CreateMemberAsync(scope);
        var reader = await CreateMemberAsync(scope);
        var outsider = await CreateMemberAsync(scope);

        var globalFolder = scope.Services.GetRequiredService<GlobalFolderHelper>();
        var room = NewFolder(scope, roomType, await globalFolder.GetFolderAiHubAsync(), actor.Id);
        room.Id = 0;
        room.Id = await scope.Services.GetRequiredService<IDaoFactory>().GetFolderDao<int>().SaveFolderAsync(room);

        await ShareAsync(scope, room, actor.Id, manager.Id, FileShare.RoomManager);
        await ShareAsync(scope, room, actor.Id, reader.Id, FileShare.Read);

        var oldTitle = room.Title;
        var newTitle = $"Renamed {room.Id}";
        var scheduleDate = DateTime.UtcNow.Date.AddDays(Random.Shared.Next(400, 4000));

        await AddAuditEventAsync(scope, actor.Id, action, scheduleDate.AddDays(-1).AddHours(12), room.Id, newTitle, roomType, oldTitle);

        // one mailing: what the first recipient reads is shared with the ones after
        var portalData = new WhatsNewPortalData();
        var outsiderActivities = await DigestOfAsync(scope, outsider, scheduleDate, portalData);
        var actorActivities = await DigestOfAsync(scope, actor, scheduleDate, portalData);
        var readerActivities = await DigestOfAsync(scope, reader, scheduleDate, portalData);
        var managerActivities = await DigestOfAsync(scope, manager, scheduleDate, portalData);

        var activity = managerActivities.Should().ContainSingle(a => a.RoomTitle == newTitle).Subject;
        activity.RoomUri.Should().Contain($"/ai-rooms/{room.Id}/filter?folder={room.Id}");

        scope.Services.GetRequiredService<StudioWhatsNewNotify>().TryGetUserActivityText(activity, out var text).Should().BeTrue();
        text.Should().Be($"<b>{DisplayName(scope, actor)}</b> {verb}: <b>{oldTitle}</b> > <a href=\"{activity.RoomUri}\" style=\"color:#FF6F3D;\">{newTitle}</a> - <b>{activity.Date.ConvertNumerals("t")}</b>");

        readerActivities.Should().NotContain(a => a.RoomTitle == newTitle);
        outsiderActivities.Should().NotContain(a => a.RoomTitle == newTitle);
        actorActivities.Should().NotContain(a => a.RoomTitle == newTitle, "the digest lists what others did");
    }

    /// <summary>
    /// <see cref="FilesMessageService"/> stores the type of a room with every action on it, also one the history does
    /// not track, such as joining a room by its invitation link, so the digest knows the type once the room is gone.
    /// </summary>
    [Fact]
    public async Task UntrackedActionOfARoom_StoresTheTypeOfTheRoom()
    {
        using var scope = await OpenScopeAsync();

        var actor = await CreateMemberAsync(scope);
        var room = NewFolder(scope, FolderType.CustomRoom, await scope.Services.GetRequiredService<GlobalFolderHelper>().GetFolderVirtualRooms(), actor.Id);

        await AuthenticateAsync(scope, actor.Id);
        await scope.Services.GetRequiredService<FilesMessageService>().SendAsync(MessageAction.RoomInviteLinkUsed, room, MessageInitiator.System, room.Title);
        await AuthenticateAsync(scope, scope.Tenant.OwnerId);

        var stored = await WaitForDescriptionAsync(scope, room.Id);

        stored.Should().NotBeNull("the action was written");
        stored!.Type.Should().Be((int)FolderType.CustomRoom);
    }

    private static async Task AuthenticateAsync(LetterScope scope, Guid userId)
    {
        await scope.Services.GetRequiredService<SecurityContext>().AuthenticateMeWithoutCookieAsync(scope.Tenant.Id, userId);
    }

    /// <summary>The description stored with the audit event of the target, once it is there or the deadline has passed.</summary>
    private static async Task<EventDescription<int>?> WaitForDescriptionAsync(LetterScope scope, int target)
    {
        var key = target.ToString(CultureInfo.InvariantCulture);
        var deadline = DateTime.UtcNow.AddSeconds(30);

        while (true)
        {
            await using var context = await scope.Services.GetRequiredService<IDbContextFactory<MessagesContext>>().CreateDbContextAsync(TestContext.Current.CancellationToken);

            var raw = await context.AuditEvents
                .Where(e => e.TenantId == scope.Tenant.Id && e.Target == key)
                .Select(e => e.DescriptionRaw)
                .FirstOrDefaultAsync(TestContext.Current.CancellationToken);

            if (raw != null)
            {
                return JsonSerializer.Deserialize<EventDescription<int>>(JsonSerializer.Deserialize<string[]>(raw)![^1]);
            }

            if (DateTime.UtcNow >= deadline)
            {
                return null;
            }

            await Task.Delay(200, TestContext.Current.CancellationToken);
        }
    }

    private static async Task<List<ActivityInfo>> DigestOfAsync(LetterScope scope, UserInfo recipient, DateTime scheduleDate, WhatsNewPortalData? portalData = null)
    {
        await scope.Services.GetRequiredService<SecurityContext>().AuthenticateMeWithoutCookieAsync(scope.Tenant.Id, recipient.Id);

        var activities = await scope.Services.GetRequiredService<FilesProductEntryPoint>()
            .GetAuditEventsAsync(scheduleDate, recipient.Id, scope.Tenant, WhatsNewType.DailyFeed, scope.Culture, portalData ?? new WhatsNewPortalData());

        return activities.ToList();
    }

    private static async Task ShareAsync(LetterScope scope, Folder<int> room, Guid owner, Guid subject, FileShare share)
    {
        await scope.Services.GetRequiredService<IDaoFactory>().GetSecurityDao<int>().SetShareAsync(new ASC.Files.Core.Security.FileShareRecord<int>
        {
            TenantId = scope.Tenant.Id,
            EntryId = room.Id,
            EntryType = FileEntryType.Folder,
            SubjectType = ASC.Files.Core.Security.SubjectType.User,
            Subject = subject,
            Owner = owner,
            Share = share
        });
    }

    private static async Task AddAuditEventAsync(LetterScope scope, Guid userId, MessageAction action, DateTime date, int roomId, string title, FolderType roomType, string? oldTitle = null)
    {
        var description = JsonSerializer.Serialize(new EventDescription<int> { RoomId = roomId, RoomTitle = title, RoomOldTitle = oldTitle, Type = (int)roomType });

        await using var context = await scope.Services.GetRequiredService<IDbContextFactory<MessagesContext>>().CreateDbContextAsync(TestContext.Current.CancellationToken);

        context.AuditEvents.Add(new DbAuditEvent
        {
            TenantId = scope.Tenant.Id,
            UserId = userId,
            Date = date,
            Action = (int)action,
            Target = roomId.ToString(CultureInfo.InvariantCulture),
            DescriptionRaw = JsonSerializer.Serialize(new[] { title, description })
        });

        await context.SaveChangesAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>A room that is not stored, as one deleted after its created event was written.</summary>
    private static Folder<int> NewFolder(LetterScope scope, FolderType type, int parentId, Guid createBy)
    {
        var id = NewId();

        var folder = scope.Services.GetRequiredService<Folder<int>>();
        folder.Id = id;
        folder.ParentId = parentId;
        folder.FolderType = type;
        folder.Title = $"Digest {id}";
        folder.CreateBy = createBy;

        return folder;
    }

    /// <summary>The dates of the audit events of the targets, once each of them has one or the deadline has passed.</summary>
    private static async Task<List<DateTime>> WaitForAuditEventsAsync(LetterScope scope, int[] targets)
    {
        var keys = targets.Select(t => t.ToString(CultureInfo.InvariantCulture)).ToList();
        var deadline = DateTime.UtcNow.AddSeconds(30);

        while (true)
        {
            await using var context = await scope.Services.GetRequiredService<IDbContextFactory<MessagesContext>>().CreateDbContextAsync(TestContext.Current.CancellationToken);

            var dates = await context.AuditEvents
                .Where(e => e.TenantId == scope.Tenant.Id && keys.Contains(e.Target))
                .Select(e => e.Date)
                .ToListAsync(TestContext.Current.CancellationToken);

            if (dates.Count >= targets.Length || DateTime.UtcNow >= deadline)
            {
                return dates;
            }

            await Task.Delay(200, TestContext.Current.CancellationToken);
        }
    }

    private static async Task<LetterScope> OpenScopeAsync()
    {
        var stack = await LetterStackFixture.CurrentAsync();

        return await LetterScope.OpenAsync(stack, CultureInfo.GetCultureInfo(LetterCultures.DefaultCultureName));
    }

    private static string DisplayName(LetterScope scope, UserInfo user)
    {
        return user.DisplayUserName(scope.Services.GetRequiredService<DisplayUserSettingsHelper>());
    }

    private static async Task<UserInfo> CreateMemberAsync(LetterScope scope)
    {
        var tag = Guid.NewGuid().ToString("N")[..12];

        var user = new UserInfo
        {
            FirstName = "Digest",
            LastName = $"Member{tag}",
            UserName = $"digest.member.{tag}",
            Email = $"digest.member.{tag}@letters.test",
            Status = EmployeeStatus.Active,
            ActivationStatus = EmployeeActivationStatus.Activated
        };

        return await scope.Services.GetRequiredService<UserManager>().SaveUserInfo(user, EmployeeType.RoomAdmin, paidUserQuotaCheck: false);
    }

    private static int NewId()
    {
        return Random.Shared.Next(1_000_000_000, int.MaxValue);
    }
}
