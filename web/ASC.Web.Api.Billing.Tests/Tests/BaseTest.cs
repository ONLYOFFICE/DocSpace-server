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


namespace ASC.Web.Api.Billing.Tests.Tests;

/// <summary>
/// The base of every payment test: a portal of its own, its owner signed in, and what the payment services say about
/// that portal (<see cref="Payments"/>), which nothing else of the run shares.
/// </summary>
public class BaseTest(AspireAppFixture fixture) : IAsyncLifetime
{
    private PortalClients _clients = null!;

    protected User Owner => _clients.Owner;

    protected int TenantId => _clients.TenantId;

    /// <summary>
    /// The domain of this test's portal as the server names it (<c>Tenant.GetTenantDomain</c>). The stack sets no base
    /// domain (<c>core:base-domain</c> is empty on a SaaS stack), so the domain is the portal alias alone.
    /// </summary>
    protected string PortalDomain => _clients.PortalName;

    /// <summary>What billing, accounting and docscloud say about this test's portal.</summary>
    protected PortalPayments Payments { get; private set; } = null!;

    protected HttpClient _webApiClient = null!;
    protected HttpClient _peopleClient = null!;
    protected HttpClient _filesClient = null!;

    protected PaymentApi _paymentApi = null!;
    protected PortalQuotaApi _portalQuotaApi = null!;
    protected DocsCloudApi _docsCloudApi = null!;
    protected CommonSettingsApi _commonSettingsApi = null!;
    protected ProfilesApi _profilesApi = null!;
    protected DocSpace.API.SDK.Api.People.QuotaApi _peopleQuotaApi = null!;
    protected DocSpace.API.SDK.Api.Settings.QuotaApi _settingsQuotaApi = null!;
    protected UserStatusApi _userStatusApi = null!;
    protected UserDataApi _userDataApi = null!;
    protected AuditTrailDataApi _auditTrailDataApi = null!;
    protected CSPApi _cspApi = null!;
    protected RoomsApi _roomsApi = null!;
    protected FilesOperationsApi _filesOperationsApi = null!;
    protected PrivacyRoomApi _privacyRoomApi = null!;

    /// <summary>The payment services of the whole run, for what belongs to no single portal.</summary>
    protected PaymentServiceStub PaymentServices => fixture.Payments;

    /// <summary>The Aspire host of the run.</summary>
    protected AspireAppFixture Fixture => fixture;

    /// <summary>The requests the payment services got about this test's portal, in the order they arrived.</summary>
    protected IReadOnlyList<PaymentServiceCall> PaymentCalls => fixture.Payments.CallsFor(TenantId);

    /// <summary>A promo code in the form billing hands them out.</summary>
    protected const string PromoCode = "K7QX-M42P-9TRB";

    /// <summary>The roles below a DocSpace administrator, refused by the operations for administrators.</summary>
    protected static EmployeeType[] NonAdministrators => [EmployeeType.RoomAdmin, EmployeeType.User, EmployeeType.Guest];

    /// <summary>
    /// <see cref="NonAdministrators"/> for a theory of one role, so every class that checks an administrator guard
    /// sends every role below it, the guest included.
    /// </summary>
    public static TheoryData<EmployeeType> NonAdministratorRoles => [.. NonAdministrators];

    /// <summary>
    /// The first value of <paramref name="key"/> in the body of a billing request, a multimap of string lists
    /// (<c>{"Amount":["100"],"Currency":["USD"]}</c>), or null when the body has no such key.
    /// </summary>
    protected static string? BillingValue(PaymentServiceCall call, string key)
    {
        using var body = JsonDocument.Parse(call.Body!);

        return body.RootElement.TryGetProperty(key, out var values) && values.GetArrayLength() > 0
            ? values[0].GetString()
            : null;
    }

    public async ValueTask InitializeAsync()
    {
        _clients = await fixture.CreatePortalAsync(TestContext.Current.CancellationToken);

        Payments = fixture.Payments.For(_clients.TenantId);

        _webApiClient = _clients.WebApiHttpClient;
        _peopleClient = _clients.PeopleHttpClient;
        _filesClient = _clients.FilesHttpClient;

        _paymentApi = _clients.PaymentApi;
        _portalQuotaApi = _clients.PortalQuotaApi;
        _docsCloudApi = _clients.DocsCloudApi;
        _commonSettingsApi = _clients.CommonSettingsApi;
        _profilesApi = _clients.ProfilesApi;
        _userStatusApi = _clients.UserStatusApi;
        _userDataApi = _clients.UserDataApi;
        _peopleQuotaApi = _clients.PeopleQuotaApi;
        _settingsQuotaApi = _clients.SettingsQuotaApi;
        _auditTrailDataApi = _clients.AuditTrailDataApi;
        _cspApi = _clients.CspApi;
        _roomsApi = _clients.RoomsApi;
        _filesOperationsApi = _clients.FilesOperationsApi;
        _privacyRoomApi = _clients.PrivacyRoomApi;

        await _webApiClient.Authenticate(Owner);
    }

    public ValueTask DisposeAsync()
    {
        _clients.Dispose();

        return ValueTask.CompletedTask;
    }

    /// <summary>
    /// The audit events of the portal carrying <paramref name="action"/> (and, when given, naming <paramref name="targetId"/>
    /// among their targets), read as the owner and polled until one shows up or 30 s pass: the trail is written after the
    /// request has returned. The last list read is returned, so an assertion shows what the trail held. The <c>action</c>
    /// filter is loose, so the list is filtered again here.
    /// </summary>
    protected async Task<List<AuditEventDto>> PollAuditAsync(MessageAction action, Guid? targetId = null)
    {
        await _webApiClient.Authenticate(Owner);

        var deadline = DateTime.UtcNow.AddSeconds(30);

        while (true)
        {
            var events = ((await _auditTrailDataApi.GetAuditEventsByFilterAsync(action: action, count: 100, cancellationToken: TestContext.Current.CancellationToken)).Response ?? [])
                .Where(e => e.ActionId == action
                    && (targetId == null || (e.Target ?? []).Any(t => t.Contains(targetId.Value.ToString(), StringComparison.OrdinalIgnoreCase))))
                .ToList();

            if (events.Count > 0 || DateTime.UtcNow >= deadline)
            {
                return events;
            }

            await Task.Delay(1000, TestContext.Current.CancellationToken);
        }
    }

    /// <summary>
    /// Adds a member of <paramref name="employeeType"/> to the portal, as its owner, and returns it signed out. A guest
    /// cannot be invited as a member, so it is created active with a known password instead.
    /// </summary>
    protected async Task<User> InviteMember(EmployeeType employeeType)
    {
        if (employeeType == EmployeeType.Guest)
        {
            return await InviteGuest();
        }

        await _peopleClient.Authenticate(Owner);

        var fakeMember = Initializer.FakerMember.Generate();

        var member = await _profilesApi.AddMemberAsync(new MemberRequestDto
        {
            CultureName = "en-US",
            Spam = false,
            Email = fakeMember.Email,
            Password = fakeMember.Password,
            FirstName = fakeMember.FirstName,
            LastName = fakeMember.LastName,
            Type = employeeType
        }, TestContext.Current.CancellationToken);

        return new User(fakeMember.Email, fakeMember.Password) { Id = member.Response.Id };
    }

    // POST /api/2.0/people/active is not in the SDK; it is the one way to a guest with a known password.
    private async Task<User> InviteGuest()
    {
        await _peopleClient.Authenticate(Owner);

        var fakeGuest = Initializer.FakerMember.Generate();

        var payload = JsonSerializer.Serialize(new
        {
            firstName = fakeGuest.FirstName,
            lastName = fakeGuest.LastName,
            email = fakeGuest.Email,
            password = fakeGuest.Password,
            type = nameof(EmployeeType.Guest),
            cultureName = "en-US",
            spam = false
        });

        using var content = new StringContent(payload, Encoding.UTF8, "application/json");
        using var response = await _peopleClient.PostAsync("api/2.0/people/active", content, TestContext.Current.CancellationToken);

        var body = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);

        if (!response.IsSuccessStatusCode)
        {
            throw new HttpRequestException($"Unable to create a guest ({(int)response.StatusCode}): {body}");
        }

        using var json = JsonDocument.Parse(body);

        return new User(fakeGuest.Email, fakeGuest.Password) { Id = json.RootElement.GetProperty("response").GetProperty("id").GetGuid() };
    }

    /// <summary>
    /// The <c>response</c> of a Web.Api call as raw JSON, for what the SDK model cannot show: the SDK reads an
    /// <c>ApiDateTime</c> as a date, so the offset it was sent with is lost.
    /// </summary>
    protected async Task<JsonElement> RawResponseAsync(HttpMethod method, string path, string? body = null)
    {
        using var request = new HttpRequestMessage(method, path);

        if (body != null)
        {
            request.Content = new StringContent(body, Encoding.UTF8, "application/json");
        }

        using var response = await _webApiClient.SendAsync(request, TestContext.Current.CancellationToken);
        var text = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);

        response.IsSuccessStatusCode.Should().BeTrue(text);

        using var json = JsonDocument.Parse(text);

        return json.RootElement.GetProperty("response").Clone();
    }

    /// <summary>
    /// <c>GET payment/deposit/open</c> over raw HTTP: the SDK package the suite pins was generated before the operation
    /// existed. Returns the <c>status</c> of the answer as sent; a failure is thrown as the <see cref="ApiException"/> the
    /// SDK would throw, with the status code and the body. Move to the SDK once it is regenerated.
    /// </summary>
    protected async Task<string> GetOpenDepositStatusAsync(CancellationToken cancellationToken)
    {
        return (await GetOpenDepositAsync(cancellationToken)).GetProperty("status").GetString()!;
    }

    /// <summary>
    /// The whole <c>response</c> of <c>GET payment/deposit/open</c> as raw JSON, so a test can read the <c>deposits</c>
    /// list and the offset each <c>created</c> carries, which the SDK model would lose. Shares the carve-out and the
    /// failure handling of <see cref="GetOpenDepositStatusAsync"/>.
    /// </summary>
    protected async Task<JsonElement> GetOpenDepositAsync(CancellationToken cancellationToken)
    {
        using var response = await _webApiClient.GetAsync("api/2.0/portal/payment/deposit/open", cancellationToken);
        var text = await response.Content.ReadAsStringAsync(cancellationToken);

        if (!response.IsSuccessStatusCode)
        {
            throw new ApiException((int)response.StatusCode, $"GET payment/deposit/open failed with {(int)response.StatusCode}", text);
        }

        using var json = JsonDocument.Parse(text);

        return json.RootElement.GetProperty("response").Clone();
    }

    /// <summary>
    /// Asserts that a time of an answer carries an offset, <c>Z</c> or <c>+hh:mm</c>, and names <paramref name="utc"/>:
    /// a time without one is read in the zone of whoever reads it.
    /// </summary>
    protected static void ShouldCarryAnOffset(JsonElement value, DateTime utc)
    {
        var text = value.GetString()!;

        text.Should().MatchRegex(@"(Z|[+-]\d{2}:\d{2})$");
        DateTimeOffset.Parse(text, CultureInfo.InvariantCulture).UtcDateTime.Should().Be(utc);
    }
}
