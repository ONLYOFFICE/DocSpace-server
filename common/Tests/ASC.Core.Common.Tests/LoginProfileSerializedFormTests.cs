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
/// the form reads back as the fields that were set and no others. The value carried between the requests has its
/// own tests, <see cref="LoginProfileTransportTests"/>.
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

    /// <summary>The fields a value is set into: every property of the class with a setter, the id aside.</summary>
    private static readonly PropertyInfo[] _valueFields = typeof(LoginProfile)
        .GetProperties(BindingFlags.Public | BindingFlags.Instance)
        .Where(p => p.PropertyType == typeof(string) && p.SetMethod != null && p.Name is not (nameof(LoginProfile.Id) or nameof(LoginProfile.LinkId)))
        .ToArray();

    [Fact]
    public void EveryField_ValueWithTheSeparatorsOfTheForm_ReadsBackAsThatFieldAndNoOther()
    {
        _valueFields.Should().HaveCount(17);

        foreach (var field in _valueFields)
        {
            // Arrange
            var profile = new LoginProfile();
            field.SetValue(profile, "a·E→other@example.com·Id→1");

            // Act
            var read = new LoginProfile(profile.ToString());

            // Assert
            field.GetValue(read).Should().Be("a E other@example.com Id 1", field.Name);
            _valueFields.Where(p => p != field).Select(p => (string)p.GetValue(read)!).Should().OnlyContain(v => v.Length == 0, field.Name);
            read.Id.Should().BeEmpty(field.Name);
        }
    }

    [Fact]
    public void EveryField_ValueWithoutTheSeparators_ReadsBackAsItWasSet()
    {
        foreach (var field in _valueFields)
        {
            // Arrange
            var profile = new LoginProfile();
            field.SetValue(profile, "Jean-Luc O'Neil <1>");

            // Act
            var read = new LoginProfile(profile.ToString());

            // Assert
            field.GetValue(read).Should().Be("Jean-Luc O'Neil <1>", field.Name);
        }
    }

    [Theory]
    [InlineData("a·b")]
    [InlineData("a→b")]
    public void Id_WithASeparatorOfTheForm_IsRefused(string id)
    {
        // Act
        var act = () => new LoginProfile { Id = id, Provider = "google" };

        // Assert
        act.Should().Throw<ArgumentException>();
    }

    [Theory]
    [InlineData("Id→1·APr→google·FN→Gal·la", "FN", "Gal la")]
    [InlineData("Id→1·APr→google·D→a→b", "D", "a b")]
    [InlineData("Id→1·APr→google·E→first@example.com·D→n·E→second@example.com", "E", "first@example.com")]
    [InlineData("Id→1·APr→google·E→first@example.com·D→n·E→second@example.com", "D", "n E second@example.com")]
    [InlineData("·Id→1·APr→google·D→n", "D", "n")]
    [InlineData("Id→1·APr→google·FN→Gal·la→x", "FN", "Gal")]
    public void TextWrittenWithASeparatorInAValue_IsReadWithItsOtherFieldsInPlace(string stored, string key, string expected)
    {
        // Act
        var read = new LoginProfile(stored, "link");

        // Assert
        var fields = read.ToString().Split('·').ToDictionary(p => p.Split('→')[0], p => p.Split('→')[1]);
        fields[key].Should().Be(expected);
        read.Id.Should().Be("1");
        read.Provider.Should().Be("google");
        read.LinkId.Should().Be("link");
    }

    [Theory]
    [InlineData("Id→a·b·APr→google")]
    [InlineData("Id→a→b·APr→google")]
    public void StoredId_WithASeparatorOfTheForm_ReadsWithASpaceInItsPlace(string stored)
    {
        // Act
        var read = new LoginProfile(stored, "link");

        // Assert: the reader does not refuse as the setter does, and HashId follows the text that was read.
        read.Id.Should().Be("a b");
        read.Provider.Should().Be("google");
        read.HashId.Should().Be(new LoginProfile("Id→a b·APr→google").HashId);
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
