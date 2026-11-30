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
/// links them to the AI rooms section, not to Rooms. The created events are read from the audit trail the way
/// <c>ProductEntryPoint.GetAuditEventsAsync</c> reads them; a rename is listed only for a member of a stored room, so
/// its line is built from an activity directly.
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
        var roomId = NewId();
        var title = $"Digest {roomId}";
        var scheduleDate = DateTime.UtcNow.Date.AddDays(Random.Shared.Next(400, 4000));

        await AddAuditEventAsync(scope, actor.Id, action, scheduleDate.AddDays(-1).AddHours(12), roomId, title, roomType);

        var activities = await scope.Services.GetRequiredService<FilesProductEntryPoint>()
            .GetAuditEventsAsync(scheduleDate, scope.Tenant.OwnerId, scope.Tenant, WhatsNewType.DailyFeed, scope.Culture);

        var activity = activities.Should().ContainSingle(a => a.RoomTitle == title).Subject;
        activity.RoomUri.Should().Contain("/" + string.Format(link, roomId));

        scope.Services.GetRequiredService<StudioWhatsNewNotify>().TryGetUserActivityText(activity, out var text).Should().BeTrue();
        text.Should().StartWith($"<b>{DisplayName(scope, actor)}</b> {verb}: <a href=\"{activity.RoomUri}\" style=\"color:#FF6F3D;\">{title}</a> - <b>");
    }

    [Theory]
    [InlineData(MessageAction.SkillSetRenamed, "renamed the skill set")]
    [InlineData(MessageAction.KnowledgeBaseRenamed, "renamed the knowledge base")]
    public async Task RenamedActivity_NamesTheKindOfTheRoom(MessageAction action, string verb)
    {
        using var scope = await OpenScopeAsync();

        var actor = await CreateMemberAsync(scope);
        var activity = new ActivityInfo
        {
            UserId = actor.Id,
            Action = action,
            Date = DateTime.UtcNow,
            RoomUri = "https://portal.test/ai-rooms/1/filter?folder=1",
            RoomTitle = "New title",
            RoomOldTitle = "Old title"
        };

        scope.Services.GetRequiredService<StudioWhatsNewNotify>().TryGetUserActivityText(activity, out var text).Should().BeTrue();
        text.Should().StartWith($"<b>{DisplayName(scope, actor)}</b> {verb}: <b>Old title</b> > <a href=\"{activity.RoomUri}\" style=\"color:#FF6F3D;\">New title</a> - <b>");
    }

    private static async Task AddAuditEventAsync(LetterScope scope, Guid userId, MessageAction action, DateTime date, int roomId, string title, FolderType roomType)
    {
        var description = JsonSerializer.Serialize(new EventDescription<int> { RoomId = roomId, RoomTitle = title, Type = (int)roomType });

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
