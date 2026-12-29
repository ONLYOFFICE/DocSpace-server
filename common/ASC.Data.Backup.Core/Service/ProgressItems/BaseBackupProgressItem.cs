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

namespace ASC.Data.Backup.Services;

public abstract class BaseBackupProgressItem : DistributedTaskProgress
{
    protected readonly IServiceScopeFactory _serviceScopeProvider;

    public BaseBackupProgressItem()
    {

    }

    protected BaseBackupProgressItem(IServiceScopeFactory serviceScopeFactory)
    {
        _serviceScopeProvider = serviceScopeFactory;
    }

    public int NewTenantId { get; set; }
    public bool Dump { get; set; }
    public int TenantId { get; set; }
    public string Link { get; set; }
    public string Warning { get; set; }
    public DateTime CreatedOn { get; set; }

    public BackupProgressItemType BackupProgressItemType { get; set; }

    protected void Init()
    {
        TenantId = 0;
        NewTenantId = 0;
        Link = "";
        CreatedOn = DateTime.UtcNow;
    }

    public BackupProgress ToBackupProgress()
    {
        var progress = new BackupProgress
        {
            IsCompleted = IsCompleted,
            Progress = (int)Percentage,
            Error = Exception != null ? Exception.Message : "",
            TenantId = TenantId,
            BackupProgressEnum = BackupProgressItemType.Convert(),
            Status = Status,
            TaskId = Id
        };
        if (BackupProgressItemType is BackupProgressItemType.Backup or BackupProgressItemType.Transfer && Link != null)
        {
            progress.Link = Link;
        }
        if (BackupProgressItemType is BackupProgressItemType.Backup && !string.IsNullOrEmpty(Warning))
        {
            progress.Warning = Warning;
        }

        return progress;
    }
}