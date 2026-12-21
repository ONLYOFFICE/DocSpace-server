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

namespace ASC.AnyDoc.Tests;

public sealed class LibraryTests
{
    public static TheoryData<AnyDocErrorCode, int> Codes => new()
    {
        { AnyDocErrorCode.Ok, 0 },
        { AnyDocErrorCode.Unsupported, 1 },
        { AnyDocErrorCode.NeedsOcr, 2 },
        { AnyDocErrorCode.Malformed, 3 },
        { AnyDocErrorCode.Encrypted, 4 },
        { AnyDocErrorCode.ResourceLimit, 5 },
        { AnyDocErrorCode.MissingPart, 6 },
        { AnyDocErrorCode.Io, 7 },
        { AnyDocErrorCode.MemoryLimit, 100 },
        { AnyDocErrorCode.Timeout, 101 },
        { AnyDocErrorCode.Cancelled, 102 },
        { AnyDocErrorCode.Internal, 103 },
        { AnyDocErrorCode.InvalidArgument, 104 },
        { AnyDocErrorCode.ModuleLoad, 105 },
    };

    [Theory]
    [MemberData(nameof(Codes))]
    public void ErrorCode_MirrorsTheAbiStatus(AnyDocErrorCode code, int status)
    {
        ((int)code).Should().Be(status);
    }

    [Fact]
    public void ErrorCode_HasOneMemberPerAbiStatus()
    {
        Enum.GetValues<AnyDocErrorCode>().Should().HaveCount(Codes.Count);
    }

    [Fact]
    public void AbiVersion_OfThePackagedLibrary_IsTheOneTheBindingExpects()
    {
        NativeMethods.AbiVersion().Should().Be(AnyDocLibrary.AbiVersion);
    }

    [Fact]
    public void CheckAbiVersion_AnotherVersion_ThrowsNamingBothVersions()
    {
        var check = () => AnyDocLibrary.CheckAbiVersion(AnyDocLibrary.AbiVersion + 1);

        check.Should().Throw<InvalidOperationException>()
            .WithMessage($"*ABI version {AnyDocLibrary.AbiVersion}*implements version {AnyDocLibrary.AbiVersion + 1}*");
    }

    [Fact]
    public void CheckAbiVersion_SameVersion_Passes()
    {
        var check = () => AnyDocLibrary.CheckAbiVersion(AnyDocLibrary.AbiVersion);

        check.Should().NotThrow();
    }

    [Fact]
    public void CheckInit_ModuleLoad_ThrowsModuleLoadWithTheMessage()
    {
        var check = () => AnyDocLibrary.CheckInit((int)AnyDocErrorCode.ModuleLoad, "the CPU lacks SSE4.1");

        check.Should().Throw<AnyDocException>()
            .Where(exception => exception.Code == AnyDocErrorCode.ModuleLoad && exception.Message.Contains("the CPU lacks SSE4.1"));
    }

    [Fact]
    public void Lazy_ExecutionAndPublication_RethrowsTheFirstFailureWithoutRunningTheFactoryAgain()
    {
        var calls = 0;
        var initialization = new Lazy<bool>(() =>
        {
            calls++;

            throw new InvalidOperationException($"failure {calls}");
        }, LazyThreadSafetyMode.ExecutionAndPublication);

        var first = () => initialization.Value;
        var second = () => initialization.Value;

        var thrown = first.Should().Throw<InvalidOperationException>().Which;
        second.Should().Throw<InvalidOperationException>().Which.Should().BeSameAs(thrown);
        thrown.Message.Should().Be("failure 1");
        calls.Should().Be(1);
        initialization.IsValueCreated.Should().BeFalse();
    }

    [Fact]
    public void Init_OnThisMachine_Succeeds()
    {
        var status = NativeMethods.Init(out var message, out var messageLength);

        status.Should().Be((int)AnyDocErrorCode.Ok, NativeMethods.ReadUtf8(message, messageLength));
    }
}
