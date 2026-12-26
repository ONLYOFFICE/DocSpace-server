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

using ASC.Web.Files.Utils;

namespace ASC.Core.Common.Tests;

/// <summary>
/// The check of a PDF for a form reads the start of the content only and leaves the stream ready to be saved: read whole,
/// a PDF of 95 MB took about 830 MB of memory for one save.
/// </summary>
public class FileCheckerFormHeaderTests
{
    private const string Signature = "ONLYOFFICEFORM";

    private static readonly byte[] _form = Encoding.Latin1.GetBytes("%PDF-1.7\n%\u00CD\u00CA\u00D2\u00A9\r1 0 obj\n<<\n/Type /" + Signature + " /M 12 34 /Length 10\n>>\nstream\r\n");

    [Fact]
    public async Task Check_FormSignatureAtTheStart_IsAForm()
    {
        using var stream = new CountingStream([.. _form, .. new byte[1024 * 1024]]);

        (await Checker().CheckExtendedPDFstream(stream)).Should().BeTrue();
    }

    [Fact]
    public async Task Check_PlainPdf_IsNotAForm()
    {
        using var stream = new CountingStream([.. Encoding.Latin1.GetBytes("%PDF-1.7\n"), .. new byte[1024 * 1024]]);

        (await Checker().CheckExtendedPDFstream(stream)).Should().BeFalse();
    }

    [Theory]
    [InlineData(0x02, true)]
    [InlineData(0x01, false)]
    public async Task Check_EncryptedFile_IsReadFromItsFlag(byte flags, bool expected)
    {
        using var stream = new CountingStream([.. "DSE3"u8, 1, 0, flags, .. new byte[1000]]);

        (await Checker().CheckExtendedPDFstream(stream)).Should().Be(expected);
    }

    [Fact]
    public async Task Check_LargeFile_ReadsTheHeaderAndLeavesTheStreamToBeSaved()
    {
        using var stream = new CountingStream([.. _form, .. new byte[1024 * 1024]]);

        await Checker().CheckExtendedPDFstream(stream);

        stream.BytesRead.Should().Be(FileChecker.FormHeaderLength);
        stream.Position.Should().Be(0);
        stream.CanRead.Should().BeTrue();
    }

    [Fact]
    public async Task Check_ShortFile_IsReadToItsEnd()
    {
        using var stream = new CountingStream("%PDF"u8.ToArray());

        (await Checker().CheckExtendedPDFstream(stream)).Should().BeFalse();
        stream.Position.Should().Be(0);
    }

    private static FileChecker Checker()
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { ["files:oform:signature"] = Signature })
            .Build();

        return new FileChecker(null!, configuration, null!, null!);
    }

    private sealed class CountingStream(byte[] content) : MemoryStream(content)
    {
        public long BytesRead { get; private set; }

        public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
        {
            var read = await base.ReadAsync(buffer, cancellationToken);
            BytesRead += read;

            return read;
        }

        public override Task CopyToAsync(Stream destination, int bufferSize, CancellationToken cancellationToken)
        {
            BytesRead += Length - Position;

            return base.CopyToAsync(destination, bufferSize, cancellationToken);
        }
    }
}
