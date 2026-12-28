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
namespace ASC.Files.Tests.Tests._08_Privacy.RecoveryKey;

/// <summary>
/// The owner's password of <c>POST</c> and <c>PUT privacyroom/recoveryKey</c>: checked after the owner and the key,
/// a wrong one answered 403, wrong attempts counted and blocked with the limits of the sign-in of the test portal.
/// Each theory runs for the creation (<c>false</c>) and the replacement (<c>true</c>).
/// </summary>
[Trait("Category", "Permissions")]
[Trait("Feature", "PrivacyRoom")]
public class RecoveryKeyPasswordTests(AspireAppFixture fixture) : RecoveryKeyTestBase(fixture)
{
    private const int PasswordRefused = 5187;
    private const string RefusedType = "ASC.Files.Core.Helpers.RecoveryKeyPasswordRefusedException";
    private const string BlockedType = "ASC.Files.Core.Helpers.RecoveryKeyPasswordBlockedException";

    private static string WrongPassword => Initializer.GetClientPassword("not the owner's password");

    private string RightPassword => Initializer.GetClientPassword(Owner.Password);

    [Fact]
    public async Task ARightPassword_CreatesTheKey()
    {
        await _filesClient.Authenticate(Owner);
        var publicKey = NewPublicKey();

        var (status, response) = await CreateRecoveryKey(new { publicKey, passwordHash = RightPassword });

        status.Should().Be(201, response.ToString());
        (await RecoveryKeyInSettings())!.Value.GetProperty("publicKey").GetString().Should().Be(publicKey);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task AWrongPassword_Is403_AndChangesNothing(bool replace)
    {
        var former = await Arrange(replace);

        var (status, _) = await Send(replace, new { publicKey = NewPublicKey(), passwordHash = WrongPassword });

        status.Should().Be(403);
        (await CurrentKeyId()).Should().Be(former);
        // The SDK throws on 401, so this read fails if the wrong password ended the owner's session.
        await _foldersApi.GetMyFolderAsync(cancellationToken: TestContext.Current.CancellationToken);
    }

    public static TheoryData<bool, string> NoPassword => new()
    {
        { false, "absent" }, { false, "empty" }, { false, "null" },
        { true, "absent" }, { true, "empty" }, { true, "null" }
    };

    [Theory]
    [MemberData(nameof(NoPassword))]
    public async Task AMissingOrEmptyPassword_Is400_AndChangesNothing(bool replace, string passwordHash)
    {
        var former = await Arrange(replace);
        var value = passwordHash switch { "absent" => "", "empty" => ",\"passwordHash\":\"\"", _ => ",\"passwordHash\":null" };

        var id = replace ? $"\"id\":\"{former}\"," : "";
        var (status, _) = await Send(replace, $$"""{{{id}}"publicKey":"{{NewPublicKey()}}"{{value}}}""");

        status.Should().Be(400);
        (await CurrentKeyId()).Should().Be(former);
    }

    /// <summary>The same public key changes nothing, but only after the password: a wrong one is still 403.</summary>
    [Fact]
    public async Task TheCurrentPublicKey_WithAWrongPassword_Is403_AndWithTheRightOneTheSameId()
    {
        var created = await CreateRecoveryKeyAsOwner();
        var publicKey = created.GetProperty("publicKey").GetString();

        (await ReplaceRecoveryKey(new { publicKey, passwordHash = WrongPassword })).Status.Should().Be(403);
        var (status, response) = await ReplaceRecoveryKey(new { publicKey, passwordHash = RightPassword });

        status.Should().Be(200);
        response.GetProperty("id").GetGuid().Should().Be(created.GetProperty("id").GetGuid());
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task TooManyWrongPasswords_BlockTheRightOne_AndChangeNothing(bool replace)
    {
        var former = await Arrange(replace);
        var attempts = await AttemptCount();
        for (var i = 0; i < attempts; i++)
        {
            (await Send(replace, new { publicKey = NewPublicKey(), passwordHash = WrongPassword })).Status.Should().Be(403);
        }

        var (status, _) = await Send(replace, new { publicKey = NewPublicKey(), passwordHash = RightPassword });

        status.Should().Be(403);
        (await CurrentKeyId()).Should().Be(former);
    }

    /// <summary>The limits of these routes are never weaker than the default of the sign-in: 5 attempts in 60 seconds, and a block of 60.</summary>
    [Fact]
    public async Task ASignInThatToleratesMore_DoesNotLoosenTheLimits()
    {
        var created = (await CreateRecoveryKeyAsOwner()).GetProperty("id").GetGuid();
        await SetSignInLimits(attemptCount: 100, seconds: 1);
        for (var i = 0; i < 5; i++)
        {
            ErrorType((await ReplaceWithError(WrongPassword)).Answer).Should().Be(RefusedType);
        }

        // Each wait is longer than the check period and the block of the sign-in.
        await Task.Delay(TimeSpan.FromSeconds(2), TestContext.Current.CancellationToken);
        ErrorType((await ReplaceWithError(RightPassword)).Answer).Should().Be(BlockedType);
        await Task.Delay(TimeSpan.FromSeconds(2), TestContext.Current.CancellationToken);
        ErrorType((await ReplaceWithError(RightPassword)).Answer).Should().Be(BlockedType);

        (await CurrentKeyId()).Should().Be(created);
    }

    [Fact]
    public async Task ASignInThatToleratesLess_TightensTheLimits()
    {
        await CreateRecoveryKeyAsOwner();
        await SetSignInLimits(attemptCount: 2, seconds: 60);
        for (var i = 0; i < 2; i++)
        {
            ErrorType((await ReplaceWithError(WrongPassword)).Answer).Should().Be(RefusedType);
        }

        ErrorType((await ReplaceWithError(RightPassword)).Answer).Should().Be(BlockedType);
    }

    /// <summary>
    /// The attempts are counted per caller, whatever address they come from. The services trust <c>X-Forwarded-For</c>
    /// from the loopback the test client comes from, so the header is the address of the call. Another caller at the last
    /// of these addresses is not blocked, and the sign-in of the blocked caller works.
    /// </summary>
    [Fact]
    public async Task WrongPasswordsFromSeveralAddresses_BlockTheCaller_AndNobodyElse()
    {
        await CreateRecoveryKeyAsOwner();
        var admin = await InviteContact(EmployeeType.DocSpaceAdmin);
        await _filesClient.Authenticate(Owner);
        (await SetAdmins(admin.Id)).Status.Should().Be(200);
        var attempts = await AttemptCount();
        await _filesClient.Authenticate(admin);
        try
        {
            for (var i = 0; i < attempts; i++)
            {
                SetAddress($"198.51.100.{i + 10}");
                ErrorType((await ReplaceWithError(WrongPassword)).Answer).Should().Be(RefusedType);
            }

            SetAddress("203.0.113.99");
            var (status, blocked) = await ReplaceWithError(Initializer.GetClientPassword(admin.Password));
            status.Should().Be(403);
            ErrorType(blocked).Should().Be(BlockedType);
            for (var i = 0; i < 10; i++)
            {
                ErrorType((await ReplaceWithError(WrongPassword)).Answer).Should().Be(BlockedType);
            }

            await _filesClient.Authenticate(Owner);
            (await ReplaceWithError(RightPassword)).Status.Should().Be(200);
        }
        finally
        {
            _filesClient.DefaultRequestHeaders.Remove("X-Forwarded-For");
        }

        await _webApiClient.Authenticate(null);
        (await _authenticationApi.AuthenticateMeAsync(new AuthRequestDto(userName: admin.Email, password: admin.Password), TestContext.Current.CancellationToken))
            .Response.Token.Should().NotBeNullOrEmpty();
        (await AuditRows(PasswordRefused)).Should().HaveCount(attempts).And.OnlyContain(row => row.UserId == admin.Id);
    }

    [Fact]
    public async Task AWrongPassword_IsOneEventOfTheCaller_AndARefusalBeforeItIsNone()
    {
        await CreateRecoveryKeyAsOwner();
        var outsider = await InviteContact(EmployeeType.DocSpaceAdmin);
        await _filesClient.Authenticate(outsider);
        (await SendAdmins(JsonSerializer.Serialize(new { userIds = Array.Empty<Guid>(), passwordHash = WrongPassword }))).Status.Should().Be(403);
        await _filesClient.Authenticate(Owner);
        (await SendAdmins(JsonSerializer.Serialize(new { userIds = Array.Empty<Guid>() }))).Status.Should().Be(400);
        (await AuditRows(PasswordRefused)).Should().BeEmpty();

        (await SendAdmins(JsonSerializer.Serialize(new { userIds = Array.Empty<Guid>(), passwordHash = WrongPassword }))).Status.Should().Be(403);

        (await AuditRows(PasswordRefused)).Should().ContainSingle().Which.UserId.Should().Be(Owner.Id);
    }

    /// <summary>
    /// A call refused for its key, for a missing password, or for the missing id of a replacement does not reach the
    /// password and is not counted: after them, one wrong attempt less than the limit still leaves room for the right
    /// password.
    /// </summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task RefusalsBeforeThePassword_AreNotCounted(bool replace)
    {
        await Arrange(replace);
        (await Send(replace, new { publicKey = NewPublicKey(31), passwordHash = WrongPassword })).Status.Should().Be(400);
        (await Send(replace, new { publicKey = NewPublicKey(), passwordHash = "" })).Status.Should().Be(400);
        if (replace)
        {
            (await ReplaceRecoveryKey(new { id = Guid.Empty, publicKey = NewPublicKey(), passwordHash = WrongPassword })).Status.Should().Be(400);
        }

        var attempts = await AttemptCount();
        for (var i = 0; i < attempts - 1; i++)
        {
            (await Send(replace, new { publicKey = NewPublicKey(), passwordHash = WrongPassword })).Status.Should().Be(403);
        }

        var (status, response) = await Send(replace, new { publicKey = NewPublicKey(), passwordHash = RightPassword });

        status.Should().Be(replace ? 200 : 201, response.ToString());
    }

    [Fact]
    public async Task TheDeletionOfFormerWraps_NeedsTheOwnersPassword()
    {
        var (former, _) = await SceneWithAnOpenChange();

        (await DeleteFormerWraps(new { id = former.KeyId, passwordHash = "" })).Status.Should().Be(400);
        (await DeleteFormerWraps($$"""{"id":"{{former.KeyId}}"}""")).Status.Should().Be(400);
        var (status, answer) = await DeleteFormerWraps(new { id = former.KeyId, passwordHash = WrongPassword });
        status.Should().Be(403);
        ErrorType(answer).Should().Be(RefusedType);
        (await RowsUnder(former.KeyId)).Should().Be(1);

        (await DeleteFormerWraps(new { id = former.KeyId, passwordHash = RightPassword })).Status.Should().Be(204);
        (await RowsUnder(former.KeyId)).Should().Be(0);
    }

    /// <summary>Signs the owner in; for a replacement creates the key first. Returns the id of the key before the call.</summary>
    private async Task<Guid?> Arrange(bool replace)
    {
        if (replace)
        {
            return (await CreateRecoveryKeyAsOwner()).GetProperty("id").GetGuid();
        }

        await _filesClient.Authenticate(Owner);

        return null;
    }

    private Task<(int Status, JsonElement Response)> Send(bool replace, object body) => replace ? ReplaceRecoveryKey(body) : CreateRecoveryKey(body);

    /// <summary>A replacement by the current caller with this password hash: the status and the whole answer.</summary>
    private Task<(int Status, JsonElement Answer)> ReplaceWithError(string passwordHash) =>
        ReplaceRecoveryKey(new { publicKey = NewPublicKey(), passwordHash });

    /// <summary>Sets the limits of the sign-in of the portal, the period and the block to the same time, as the owner.</summary>
    private async Task SetSignInLimits(int attemptCount, int seconds)
    {
        await _webApiClient.Authenticate(Owner);
        await _loginSettingsApi.UpdateLoginSettingsAsync(new LoginSettingsRequestDto(attemptCount: attemptCount, blockTime: seconds, checkPeriod: seconds), TestContext.Current.CancellationToken);
    }

    private void SetAddress(string address)
    {
        _filesClient.DefaultRequestHeaders.Remove("X-Forwarded-For");
        _filesClient.DefaultRequestHeaders.Add("X-Forwarded-For", address);
    }

    private async Task<Guid?> CurrentKeyId() => (await RecoveryKeyInSettings())?.GetProperty("id").GetGuid();
}
