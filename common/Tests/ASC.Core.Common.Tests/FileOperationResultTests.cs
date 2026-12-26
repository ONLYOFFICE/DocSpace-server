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

using ASC.Web.Files.Services.WCFService.FileOperations;

namespace ASC.Core.Common.Tests;

/// <summary>
/// The entries an operation reports are collected apart and joined when the result is read.
/// </summary>
[Trait("Category", "Files")]
[Trait("Feature", "Operations")]
public class FileOperationResultTests
{
    private sealed class TestOperation : FileOperation
    {
        public override FileOperationType FileOperationType { get; set; } = FileOperationType.Delete;

        public void Add(string entry)
        {
            AddToResult(entry);
        }

        protected override Task DoJob(AsyncServiceScope serviceScope)
        {
            return Task.CompletedTask;
        }
    }

    [Fact]
    public void Result_EntriesAddedBetweenReads_KeepTheirOrder()
    {
        var operation = new TestOperation { Result = "folder_1:" };

        operation.Add("file_2");
        operation.Add("file_3");
        operation.Result.Should().Be("folder_1:file_2:file_3:");

        operation.Add("file_4");
        operation.Result.Should().Be("folder_1:file_2:file_3:file_4:");
        operation.Result.Should().Be("folder_1:file_2:file_3:file_4:");
    }

    [Fact]
    public void Result_Assigned_DropsTheEntriesAddedBefore()
    {
        var operation = new TestOperation();
        operation.Add("file_1");

        operation.Result = "file_2:";

        operation.Result.Should().Be("file_2:");
    }

    [Fact]
    public void Result_NothingAdded_StaysAsAssigned()
    {
        new TestOperation().Result.Should().BeNull();
        new TestOperation { Result = "" }.Result.Should().BeEmpty();
    }
}
