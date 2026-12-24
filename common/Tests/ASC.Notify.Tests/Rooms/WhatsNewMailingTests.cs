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
/// A mailing of the digest gives every recipient of a portal, and every product, the same
/// <see cref="WhatsNewPortalData"/>, so the events of the portal are read once; the next mailing gets a new one.
/// </summary>
public class WhatsNewMailingTests
{
    [Fact]
    public async Task SendMsgWhatsNew_TheRecipientsOfAPortal_ShareWhatIsReadForThem()
    {
        var stack = await LetterStackFixture.CurrentAsync();
        using var scope = await LetterScope.OpenAsync(stack, CultureInfo.GetCultureInfo(LetterCultures.DefaultCultureName));

        // an hour no other test has events in; the calls are read for this portal only all the same
        var scheduleDate = new DateTime(2003, 5, 6, 10, 30, 0, DateTimeKind.Utc);
        await AddEventAsync(scope, scheduleDate.AddMinutes(-10));
        var member = await CreateMemberAsync(scope);

        var first = new RecordingProduct(scope.Tenant.Id);
        var second = new RecordingProduct(scope.Tenant.Id);
        var products = new WebItemManager(
            new ServiceCollection().AddSingleton<IWebItem>(first).AddSingleton<IWebItem>(second).BuildServiceProvider(),
            new ConfigurationBuilder().Build(),
            scope.Services.GetRequiredService<ILoggerFactory>());
        var mailing = ActivatorUtilities.CreateInstance<StudioWhatsNewNotify>(scope.Services, products);

        await mailing.SendMsgWhatsNewAsync(scheduleDate, WhatsNewType.RoomsActivity);

        var recipients = first.Calls.Select(c => c.UserId).ToList();
        recipients.Should().Contain([scope.Tenant.OwnerId, member.Id]).And.OnlyHaveUniqueItems();
        second.Calls.Select(c => c.UserId).Should().Equal(recipients);

        var shared = first.Calls[0].PortalData;
        first.Calls.Concat(second.Calls).Should().OnlyContain(c => ReferenceEquals(c.PortalData, shared));

        first.Calls.Clear();
        await mailing.SendMsgWhatsNewAsync(scheduleDate, WhatsNewType.RoomsActivity);

        first.Calls.Should().NotBeEmpty().And.OnlyContain(c => !ReferenceEquals(c.PortalData, shared));
    }

    private static async Task AddEventAsync(LetterScope scope, DateTime date)
    {
        await using var context = await scope.Services.GetRequiredService<IDbContextFactory<MessagesContext>>().CreateDbContextAsync(TestContext.Current.CancellationToken);

        context.AuditEvents.Add(new DbAuditEvent
        {
            TenantId = scope.Tenant.Id,
            UserId = scope.Tenant.OwnerId,
            Date = date,
            Action = (int)MessageAction.FileUploaded,
            Target = "1"
        });

        await context.SaveChangesAsync(TestContext.Current.CancellationToken);
    }

    private static async Task<UserInfo> CreateMemberAsync(LetterScope scope)
    {
        var tag = Guid.NewGuid().ToString("N")[..12];

        var user = new UserInfo
        {
            FirstName = "Mailing",
            LastName = $"Member{tag}",
            UserName = $"mailing.member.{tag}",
            Email = $"mailing.member.{tag}@letters.test",
            Status = EmployeeStatus.Active,
            ActivationStatus = EmployeeActivationStatus.Activated
        };

        return await scope.Services.GetRequiredService<UserManager>().SaveUserInfo(user, EmployeeType.RoomAdmin, paidUserQuotaCheck: false);
    }

    /// <summary>A product with nothing to report: no letter goes out, only what it is asked with for the portal is kept.</summary>
    private sealed class RecordingProduct(int tenantId) : Product
    {
        public List<(Guid UserId, WhatsNewPortalData PortalData)> Calls { get; } = [];

        public override Guid ProductID { get; } = Guid.NewGuid();
        public override string Name => "recording";
        public override string Description => "";
        public override string StartURL => "";
        public override string HelpURL => "";
        public override string ProductClassName => "recording";
        public override bool Visible => true;
        public override ProductContext Context { get; } = new();
        public override string ApiURL => "";

        public override void Init()
        {
        }

        public override Task<IEnumerable<ActivityInfo>> GetAuditEventsAsync(DateTime scheduleDate, Guid userId, Tenant tenant, WhatsNewType whatsNewType, CultureInfo cultureInfo, WhatsNewPortalData portalData)
        {
            if (tenant.Id == tenantId)
            {
                Calls.Add((userId, portalData));
            }

            return Task.FromResult<IEnumerable<ActivityInfo>>([]);
        }
    }
}
