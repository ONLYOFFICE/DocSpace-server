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
/// The serialized form of <see cref="LoginProfile"/> (<c>ToString</c>, read back by the constructor): the server
/// writes it into the value a sign-in through an external account carries between its requests and into the stored
/// link of an account. A value of a field comes from outside (a name the provider gives, the text of an error), and
/// the form reads back as the fields that were set and no others.
/// </summary>
public class LoginProfileSerializedFormTests
{
    public static TheoryData<string> ErrorsWithSeparators => new()
    {
        "·E→other@example.com·APr→google·Id→1",
        "Canceled at provider·E→other@example.com·APr→google·Id→1",
        "access_denied·E→other@example.com",
        "E→other@example.com",
        "·",
        "→"
    };

    [Theory]
    [MemberData(nameof(ErrorsWithSeparators))]
    public void ErrorText_WithTheSeparatorsOfTheForm_ReadsBackAsTheErrorAndNoOtherField(string error)
    {
        // Arrange
        var profile = new LoginProfile(new InvalidOperationException(error));

        // Act
        var read = new LoginProfile(profile.ToString());

        // Assert
        read.AuthorizationError.Should().Be(error.Replace('·', ' ').Replace('→', ' '));
        read.AuthorizationError.Should().NotBe("Canceled at provider");
        read.EMail.Should().BeEmpty();
        read.Provider.Should().BeEmpty();
        read.Id.Should().BeEmpty();
        read.ToString().Should().Be(profile.ToString());
    }

    [Fact]
    public async Task ErrorText_WithTheSeparatorsOfTheForm_CarriedBetweenRequests_ReadsBackAsTheErrorOnly()
    {
        // Arrange
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?> { ["core:machinekey"] = "test-machine-key" }).Build();
        var transport = new LoginProfileTransport(new InstanceCrypto(new MachinePseudoKeys(configuration)), null!);
        var profile = new LoginProfile(new InvalidOperationException("·E→other@example.com·APr→google·Id→1"));

        // Act
        var read = await transport.FromPureTransport(await transport.ToString(profile, true));

        // Assert
        read.AuthorizationError.Should().Be(" E other@example.com APr google Id 1");
        read.EMail.Should().BeEmpty();
        read.Provider.Should().BeEmpty();
        read.Id.Should().BeEmpty();
    }

    [Fact]
    public void FieldOfTheProvider_WithTheSeparatorsOfTheForm_ReadsBackAsThatFieldAndNoOther()
    {
        // Arrange: the profile of a provider whose user chose such a name; it has no e-mail address
        var profile = new LoginProfile
        {
            Id = "external-id",
            Provider = "google",
            DisplayName = "Alex·E→other@example.com",
            FirstName = "Jean·Luc"
        };

        // Act
        var read = new LoginProfile(profile.ToString());

        // Assert
        read.Id.Should().Be("external-id");
        read.Provider.Should().Be("google");
        read.DisplayName.Should().Be("Alex E other@example.com");
        read.FirstName.Should().Be("Jean Luc");
        read.EMail.Should().BeEmpty();
        read.HashId.Should().Be(profile.HashId);
    }

    [Fact]
    public void Profile_WithoutSeparatorsInItsValues_ReadsBackAsItWasWritten()
    {
        // Arrange
        const string serialized = "Id→external-id·APr→google·E→user@example.com·D→Jean-Luc Picard";

        // Act
        var read = new LoginProfile(serialized);

        // Assert
        read.Id.Should().Be("external-id");
        read.Provider.Should().Be("google");
        read.EMail.Should().Be("user@example.com");
        read.ToString().Should().Be(serialized);
    }
}
