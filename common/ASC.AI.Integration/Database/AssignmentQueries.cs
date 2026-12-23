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

namespace ASC.AI.Integration.Database;

public partial class AiIntegrationContext
{
    [PreCompileQuery]
    public Task<DbAssignment?> GetAssignmentAsync(int tenantId, ActionType actionType)
    {
        return AssignmentQueriesContainer.GetAssignmentAsync(this, tenantId, actionType);
    }

    [PreCompileQuery]
    public Task<DbAssignment?> GetAssignmentByEntryAsync(int tenantId, ActionType actionType, int entryId)
    {
        return AssignmentQueriesContainer.GetAssignmentByEntryAsync(this, tenantId, actionType, entryId);
    }

    [PreCompileQuery]
    public IAsyncEnumerable<DbAssignment> GetAllAssignmentsAsync(int tenantId)
    {
        return AssignmentQueriesContainer.GetAllAssignmentsAsync(this, tenantId);
    }

    [PreCompileQuery]
    public IAsyncEnumerable<DbAssignment> GetAllAssignmentsByEntryAsync(int tenantId, int entryId)
    {
        return AssignmentQueriesContainer.GetAllAssignmentsByEntryAsync(this, tenantId, entryId);
    }

    [PreCompileQuery]
    public IAsyncEnumerable<DbAssignment> GetAllAssignmentsByScopesAsync(int tenantId, int? firstEntryId, int? secondEntryId)
    {
        return AssignmentQueriesContainer.GetAllAssignmentsByScopesAsync(this, tenantId, firstEntryId, secondEntryId);
    }

    [PreCompileQuery]
    public IAsyncEnumerable<EntryAssignedProfile> GetEntryAssignedProfilesAsync(int tenantId, ActionType actionType, IEnumerable<int> entryIds)
    {
        return AssignmentQueriesContainer.GetEntryAssignedProfilesAsync(this, tenantId, actionType, entryIds);
    }

    [PreCompileQuery]
    public IAsyncEnumerable<DbAssignment> GetAssignmentsByTypesAsync(int tenantId, IEnumerable<ActionType> actionTypes)
    {
        return AssignmentQueriesContainer.GetAssignmentsByTypesAsync(this, tenantId, actionTypes);
    }

    [PreCompileQuery]
    public IAsyncEnumerable<DbAssignment> GetAssignmentsByTypesAndEntryAsync(int tenantId, int entryId, IEnumerable<ActionType> actionTypes)
    {
        return AssignmentQueriesContainer.GetAssignmentsByTypesAndEntryAsync(this, tenantId, entryId, actionTypes);
    }

    [PreCompileQuery]
    public Task<int> UpdateAssignmentProfileAsync(int tenantId, ActionType actionType, Guid profileId)
    {
        return AssignmentQueriesContainer.UpdateAssignmentProfileAsync(this, tenantId, actionType, profileId);
    }

    [PreCompileQuery]
    public Task<int> UpdateAssignmentProfileByEntryAsync(int tenantId, ActionType actionType, int entryId, Guid profileId)
    {
        return AssignmentQueriesContainer.UpdateAssignmentProfileByEntryAsync(this, tenantId, actionType, entryId, profileId);
    }

    [PreCompileQuery]
    public Task<int> DeleteAssignmentAsync(int tenantId, ActionType actionType)
    {
        return AssignmentQueriesContainer.DeleteAssignmentAsync(this, tenantId, actionType);
    }

    [PreCompileQuery]
    public Task<int> DeleteAssignmentByEntryAsync(int tenantId, ActionType actionType, int entryId)
    {
        return AssignmentQueriesContainer.DeleteAssignmentByEntryAsync(this, tenantId, actionType, entryId);
    }

    [PreCompileQuery]
    public Task<int> DeleteAssignmentsByTypesAsync(int tenantId, IEnumerable<ActionType> actionTypes)
    {
        return AssignmentQueriesContainer.DeleteAssignmentsByTypesAsync(this, tenantId, actionTypes);
    }

    [PreCompileQuery]
    public Task<int> DeleteAssignmentsByTypesAndEntryAsync(int tenantId, int entryId, IEnumerable<ActionType> actionTypes)
    {
        return AssignmentQueriesContainer.DeleteAssignmentsByTypesAndEntryAsync(this, tenantId, entryId, actionTypes);
    }

    [PreCompileQuery]
    public Task<int> DeleteAssignmentsByProfileAsync(int tenantId, Guid profileId)
    {
        return AssignmentQueriesContainer.DeleteAssignmentsByProfileAsync(this, tenantId, profileId);
    }
}

public class EntryAssignedProfile
{
    public int EntryId { get; init; }
    public Guid ProfileId { get; init; }
    public string? ProfileName { get; init; }
}

static file class AssignmentQueriesContainer
{
    public static readonly Func<AiIntegrationContext, int, ActionType, IEnumerable<int>, IAsyncEnumerable<EntryAssignedProfile>> GetEntryAssignedProfilesAsync =
        EF.CompileAsyncQuery(
            (AiIntegrationContext ctx, int tenantId, ActionType actionType, IEnumerable<int> entryIds) =>
                ctx.Assignments
                    .Where(x => x.TenantId == tenantId &&
                                x.ActionType == actionType &&
                                x.EntryId != null &&
                                entryIds.Contains(x.EntryId.Value) &&
                                x.ProfileId != Guid.Empty)
                    .LeftJoin(ctx.Profiles,
                        x => new { x.TenantId, Id = x.ProfileId },
                        p => new { p.TenantId, p.Id },
                        (x, p) => new EntryAssignedProfile
                        {
                            EntryId = x.EntryId!.Value,
                            ProfileId = x.ProfileId,
                            ProfileName = p == null ? null : p.Name
                        }));

    public static readonly Func<AiIntegrationContext, int, ActionType, Task<DbAssignment?>> GetAssignmentAsync =
        EF.CompileAsyncQuery(
            (AiIntegrationContext ctx, int tenantId, ActionType actionType) =>
                ctx.Assignments.FirstOrDefault(x => x.TenantId == tenantId && x.ActionType == actionType && x.EntryId == null));

    public static readonly Func<AiIntegrationContext, int, ActionType, int, Task<DbAssignment?>> GetAssignmentByEntryAsync =
        EF.CompileAsyncQuery(
            (AiIntegrationContext ctx, int tenantId, ActionType actionType, int entryId) =>
                ctx.Assignments.FirstOrDefault(x => x.TenantId == tenantId && x.ActionType == actionType && x.EntryId == entryId));

    // Returns every assignment in the scope, including the global Default slot
    // (ActionType.Default == 0). Default is a valid persisted value, so it is included by design.
    public static readonly Func<AiIntegrationContext, int, IAsyncEnumerable<DbAssignment>> GetAllAssignmentsAsync =
        EF.CompileAsyncQuery(
            (AiIntegrationContext ctx, int tenantId) =>
                ctx.Assignments
                    .Where(x => x.TenantId == tenantId && x.EntryId == null)
                    .OrderBy(x => x.ActionType)
                    .AsQueryable());

    public static readonly Func<AiIntegrationContext, int, int, IAsyncEnumerable<DbAssignment>> GetAllAssignmentsByEntryAsync =
        EF.CompileAsyncQuery(
            (AiIntegrationContext ctx, int tenantId, int entryId) =>
                ctx.Assignments
                    .Where(x => x.TenantId == tenantId && x.EntryId == entryId)
                    .OrderBy(x => x.ActionType)
                    .AsQueryable());

    public static readonly Func<AiIntegrationContext, int, int?, int?, IAsyncEnumerable<DbAssignment>> GetAllAssignmentsByScopesAsync =
        EF.CompileAsyncQuery(
            (AiIntegrationContext ctx, int tenantId, int? firstEntryId, int? secondEntryId) =>
                ctx.Assignments
                    .Where(x => x.TenantId == tenantId && (x.EntryId == null || x.EntryId == firstEntryId || x.EntryId == secondEntryId))
                    .OrderBy(x => x.ActionType)
                    .AsQueryable());

    public static readonly Func<AiIntegrationContext, int, IEnumerable<ActionType>, IAsyncEnumerable<DbAssignment>> GetAssignmentsByTypesAsync =
        EF.CompileAsyncQuery(
            (AiIntegrationContext ctx, int tenantId, IEnumerable<ActionType> actionTypes) =>
                ctx.Assignments
                    .Where(x => x.TenantId == tenantId && x.EntryId == null && actionTypes.Contains(x.ActionType)));

    public static readonly Func<AiIntegrationContext, int, int, IEnumerable<ActionType>, IAsyncEnumerable<DbAssignment>> GetAssignmentsByTypesAndEntryAsync =
        EF.CompileAsyncQuery(
            (AiIntegrationContext ctx, int tenantId, int entryId, IEnumerable<ActionType> actionTypes) =>
                ctx.Assignments
                    .Where(x => x.TenantId == tenantId && x.EntryId == entryId && actionTypes.Contains(x.ActionType)));

    public static readonly Func<AiIntegrationContext, int, ActionType, Guid, Task<int>> UpdateAssignmentProfileAsync =
        (AiIntegrationContext ctx, int tenantId, ActionType actionType, Guid profileId) =>
            ctx.Assignments
                .Where(x => x.TenantId == tenantId && x.ActionType == actionType && x.EntryId == null)
                .ExecuteUpdateAsync(x => x.SetProperty(y => y.ProfileId, profileId));

    public static readonly Func<AiIntegrationContext, int, ActionType, int, Guid, Task<int>> UpdateAssignmentProfileByEntryAsync =
        (AiIntegrationContext ctx, int tenantId, ActionType actionType, int entryId, Guid profileId) =>
            ctx.Assignments
                .Where(x => x.TenantId == tenantId && x.ActionType == actionType && x.EntryId == entryId)
                .ExecuteUpdateAsync(x => x.SetProperty(y => y.ProfileId, profileId));

    public static readonly Func<AiIntegrationContext, int, ActionType, Task<int>> DeleteAssignmentAsync =
        EF.CompileAsyncQuery(
            (AiIntegrationContext ctx, int tenantId, ActionType actionType) =>
                ctx.Assignments
                    .Where(x => x.TenantId == tenantId && x.ActionType == actionType && x.EntryId == null)
                    .ExecuteDelete());

    public static readonly Func<AiIntegrationContext, int, ActionType, int, Task<int>> DeleteAssignmentByEntryAsync =
        EF.CompileAsyncQuery(
            (AiIntegrationContext ctx, int tenantId, ActionType actionType, int entryId) =>
                ctx.Assignments
                    .Where(x => x.TenantId == tenantId && x.ActionType == actionType && x.EntryId == entryId)
                    .ExecuteDelete());

    public static readonly Func<AiIntegrationContext, int, IEnumerable<ActionType>, Task<int>> DeleteAssignmentsByTypesAsync =
        EF.CompileAsyncQuery(
            (AiIntegrationContext ctx, int tenantId, IEnumerable<ActionType> actionTypes) =>
                ctx.Assignments
                    .Where(x => x.TenantId == tenantId && x.EntryId == null && actionTypes.Contains(x.ActionType))
                    .ExecuteDelete());

    public static readonly Func<AiIntegrationContext, int, int, IEnumerable<ActionType>, Task<int>> DeleteAssignmentsByTypesAndEntryAsync =
        EF.CompileAsyncQuery(
            (AiIntegrationContext ctx, int tenantId, int entryId, IEnumerable<ActionType> actionTypes) =>
                ctx.Assignments
                    .Where(x => x.TenantId == tenantId && x.EntryId == entryId && actionTypes.Contains(x.ActionType))
                    .ExecuteDelete());

    public static readonly Func<AiIntegrationContext, int, Guid, Task<int>> DeleteAssignmentsByProfileAsync =
        EF.CompileAsyncQuery(
            (AiIntegrationContext ctx, int tenantId, Guid profileId) =>
                ctx.Assignments
                    .Where(x => x.TenantId == tenantId && x.ProfileId == profileId)
                    .ExecuteDelete());
}
