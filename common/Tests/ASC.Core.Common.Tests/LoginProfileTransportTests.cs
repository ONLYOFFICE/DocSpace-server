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

namespace ASC.Core.Common.Tests;

/// <summary>
/// The value a sign-in through an external account carries between its requests (<see cref="LoginProfileTransport"/>):
/// the portal it was written on is a part of its own, so nothing in the profile decides where the profile ends, and
/// a value of another portal, or of none, is refused where the current portal is asked for.
/// </summary>
public class LoginProfileTransportTests
{
    private const string Fields = "Id→external-id·APr→google·E→user@example.com7.other.test·D→Agent 007·LN→Seven7";

    [Theory]
    [InlineData(7)]
    [InlineData(17)]
    [InlineData(1)]
    [InlineData(-1)]
    public async Task Profile_WrittenOnAPortal_IsReadThereWithEveryFieldAsWritten(int tenantId)
    {
        // Arrange
        var transport = CreateTransport();

        // Act
        var read = await transport.FromTransportAsync(await transport.ToStringAsync(new LoginProfile(Fields), tenantId), tenantId);

        // Assert
        read.ToString().Should().Be(Fields);
        read.EMail.Should().Be("user@example.com7.other.test");
    }

    [Theory]
    [InlineData(17, 7)]
    [InlineData(7, 17)]
    [InlineData(71, 7)]
    [InlineData(7, 71)]
    [InlineData(null, 7)]
    [InlineData(-7, 7)]
    public async Task Profile_WrittenOnAnotherPortalOrOnNone_IsRefused(int? writtenOn, int readOn)
    {
        // Arrange
        var transport = CreateTransport();
        var carried = await transport.ToStringAsync(new LoginProfile(Fields), writtenOn);

        // Act
        var act = () => transport.FromTransportAsync(carried, readOn);

        // Assert
        await act.Should().ThrowAsync<ArgumentException>();
    }

    [Theory]
    [InlineData(7)]
    [InlineData(null)]
    public async Task Profile_WrittenOnAnyPortal_IsReadAsWrittenByTheServicesOfEveryPortal(int? writtenOn)
    {
        // Arrange
        var transport = CreateTransport();

        // Act
        var read = await transport.FromPureTransport(await transport.ToStringAsync(new LoginProfile(Fields), writtenOn));

        // Assert
        read.ToString().Should().Be(Fields);
    }

    [Fact]
    public async Task ErrorText_WithTheSeparatorsOfTheProfile_IsCarriedAsTheErrorOnly()
    {
        // Arrange
        var transport = CreateTransport();
        var profile = new LoginProfile(new InvalidOperationException("·E→other@example.com·APr→google·Id→1"));

        // Act
        var read = await transport.FromTransportAsync(await transport.ToStringAsync(profile, 7), 7);

        // Assert
        read.AuthorizationError.Should().Be(" E other@example.com APr google Id 1");
        (read.EMail, read.Provider, read.Id).Should().Be((string.Empty, string.Empty, string.Empty));
    }

    [Theory]
    [InlineData("7|")]
    [InlineData("7|no field in this text")]
    public async Task Text_WithoutAField_IsRefusedByBothReaders(string text)
    {
        // Arrange
        var transport = CreateTransport();
        var carried = await CarryAsync(text);

        // Act
        var onThePortal = () => transport.FromTransportAsync(carried, 7);
        var onAnyPortal = () => transport.FromPureTransport(carried);

        // Assert
        await onThePortal.Should().ThrowAsync<ArgumentException>().WithMessage("*not a profile written by the sign-in*");
        await onAnyPortal.Should().ThrowAsync<ArgumentException>().WithMessage("*not a profile written by the sign-in*");
    }

    [Fact]
    public async Task Profile_WrittenThroughThePublicPair_NamesTheCurrentPortalOrNone()
    {
        // Arrange: the pair the product calls, each side with the portal that is current for it.
        var onSeven = CreateTransport(7);
        var onEight = CreateTransport(8);
        var onNone = CreateTransport(null);

        // Act
        var ofSeven = await onSeven.ToString(new LoginProfile(Fields));
        var ofNone = await onNone.ToString(new LoginProfile(Fields));
        var sevenOnEight = () => onEight.FromTransport(ofSeven);
        var noneOnSeven = () => onSeven.FromTransport(ofNone);

        // Assert
        (await onSeven.FromTransport(ofSeven)).ToString().Should().Be(Fields);
        await sevenOnEight.Should().ThrowAsync<ArgumentException>().WithMessage("*not written by the sign-in of this portal*");
        await noneOnSeven.Should().ThrowAsync<ArgumentException>().WithMessage("*not written by the sign-in of this portal*");
        (await onSeven.FromPureTransport(ofNone)).ToString().Should().Be(Fields);
    }

    [Theory]
    [InlineData("7|Id→1", 7, "Id→1")]
    [InlineData("|Id→1", null, "Id→1")]
    [InlineData("-1|Id→1", -1, "Id→1")]
    [InlineData("7|a|b", 7, "a|b")]
    [InlineData("7|", 7, "")]
    public void Split_TextOfTheTransport_GivesThePortalAndTheProfile(string text, int? tenantId, string profile)
    {
        // Act
        var split = LoginProfileTransport.Split(text);

        // Assert
        split.Should().Be((tenantId, profile));
        LoginProfileTransport.Compose(profile, tenantId).Should().Be(text);
    }

    [Theory]
    [InlineData("Id→1·APr→google")]
    [InlineData("Id→1·APr→google7")]
    [InlineData("Id→1|7")]
    [InlineData("7x|Id→1")]
    [InlineData(" 7|Id→1")]
    [InlineData("")]
    public void Split_TextWithoutThePortalPart_IsRefused(string text)
    {
        // Act
        var act = () => LoginProfileTransport.Split(text);

        // Assert
        act.Should().Throw<ArgumentException>();
    }

    // No portal is asked for by the internal pair, which takes it as an argument.
    private static LoginProfileTransport CreateTransport()
    {
        return new LoginProfileTransport(CreateCrypto(), null!);
    }

    // The public pair asks the TenantManager for the current portal and for nothing else.
    private static LoginProfileTransport CreateTransport(int? currentPortal)
    {
        var tenantManager = new TenantManager(null!, null!, null!, null!, null!, null!, null!);
        if (currentPortal is { } id)
        {
            tenantManager.SetCurrentTenant(new Tenant(id, "portal" + id.ToString(CultureInfo.InvariantCulture)));
        }

        return new LoginProfileTransport(CreateCrypto(), tenantManager);
    }

    private static InstanceCrypto CreateCrypto()
    {
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?> { ["core:machinekey"] = "test-machine-key" }).Build();

        return new InstanceCrypto(new MachinePseudoKeys(configuration));
    }

    // A text as the transport carries it, whatever it holds: encrypted for the purpose and Base64url-encoded.
    private static async Task<string> CarryAsync(string text)
    {
        var encrypted = await CreateCrypto().EncryptAsync(Encoding.UTF8.GetBytes(text), InstanceCryptoPurpose.LoginProfile);

        return Convert.ToBase64String(encrypted).Replace('+', '-').Replace('/', '_').TrimEnd('=');
    }
}
