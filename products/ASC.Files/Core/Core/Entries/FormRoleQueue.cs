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

namespace ASC.Files.Core.Core.Entries;

/// <summary>
/// The order in which the roles of a virtual data room form fill it. The editor's submission and the fill through the
/// document builder both decide the turn here.
/// </summary>
public static class FormRoleQueue
{
    /// <summary>
    /// The lock under which a submission reads the turn of a form and marks the role, whoever submits it.
    /// </summary>
    public static string GetSubmissionLockKey<T>(T formId) => formId + "_vdrsubmit";

    /// <summary>
    /// Whose turn it is and what the submission of the caller's role leads to. A form without roles is filled by no
    /// role, and its submission changes no role. Otherwise the step is the lowest sequence with a role not submitted,
    /// and the caller's role is their role not submitted with the lowest sequence, which has to be of that step. Once
    /// every other user of that role at that step has submitted, the turn passes to the next sequence, or the form is
    /// completed when no sequence follows.
    /// </summary>
    public static FormRoleTurn Decide(IReadOnlyCollection<FormRole> roles, Guid userId, DateTime? fillingStopped)
    {
        if (roles is not { Count: > 0 })
        {
            return FormRoleTurn.NoRoles;
        }

        if (fillingStopped is { } stopped && stopped != DateTime.MinValue)
        {
            return new FormRoleTurn(RoleTurnRefusal.Stopped, null, FormRoleTurn.NoNext, []);
        }

        var pending = roles.Where(r => !r.Submitted).ToList();
        if (pending.Count == 0)
        {
            return new FormRoleTurn(RoleTurnRefusal.Completed, null, FormRoleTurn.NoNext, []);
        }

        var step = pending.Min(r => r.Sequence);
        var myRole = pending.Where(r => r.UserId == userId).MinBy(r => r.Sequence);
        if (myRole == null || myRole.Sequence != step)
        {
            return new FormRoleTurn(RoleTurnRefusal.NotYourTurn, null, FormRoleTurn.NoNext, []);
        }

        var othersSubmitted = roles
            .Where(r => r.Sequence == myRole.Sequence && r.RoleName == myRole.RoleName && r.UserId != userId)
            .All(r => r.Submitted);

        if (!othersSubmitted)
        {
            return new FormRoleTurn(RoleTurnRefusal.None, myRole, FormRoleTurn.NoNext, []);
        }

        var later = roles.Where(r => r.Sequence > myRole.Sequence).ToList();
        if (later.Count == 0)
        {
            return new FormRoleTurn(RoleTurnRefusal.None, myRole, FormRoleTurn.Complete, []);
        }

        var next = later.Min(r => r.Sequence);

        return new FormRoleTurn(RoleTurnRefusal.None, myRole, next, later.Where(r => r.Sequence == next).Select(r => r.UserId).Distinct().ToList());
    }
}

/// <summary>
/// A submission whose caller holds the submission lock of the form (<see cref="FormRoleQueue.GetSubmissionLockKey"/>)
/// and built the form for one turn: the role, whether the submission fills it and whether it completes the form. A turn
/// decided under the lock that differs from it refuses the submission.
/// </summary>
public sealed record FormSubmissionClaim(string RoleName, bool RoleFilled, bool Completes)
{
    public bool Matches(FormRoleTurn turn)
    {
        return turn.Refusal == RoleTurnRefusal.None
            && string.Equals(turn.RoleName, RoleName, StringComparison.Ordinal)
            && turn.RoleFilled == RoleFilled
            && turn.Completes == Completes;
    }
}

/// <summary>
/// Why a caller cannot fill a form of a virtual data room now, or <see cref="None"/>.
/// </summary>
public enum RoleTurnRefusal
{
    None,
    Stopped,
    Completed,
    NotYourTurn
}

/// <summary>
/// The turn of a virtual data room form for one user: the role of theirs that fills it, null without roles or on a
/// refusal, and what its submission leads to: the sequence whose users fill next, <see cref="Complete"/> when it
/// completes the form, or <see cref="NoNext"/> while other users of the same role have not submitted.
/// </summary>
public sealed record FormRoleTurn(RoleTurnRefusal Refusal, FormRole Role, int NextSequence, IReadOnlyList<Guid> NextUserIds)
{
    public const int NoNext = -1;
    public const int Complete = 0;

    public static readonly FormRoleTurn NoRoles = new(RoleTurnRefusal.None, null, NoNext, []);

    public string RoleName => Role?.RoleName;

    public bool Completes => Role != null && NextSequence == Complete;

    /// <summary>
    /// Whether the submission fills the caller's role: every other user of that role at that step has submitted. A role
    /// shared with a user who has not submitted yet stays open for them.
    /// </summary>
    public bool RoleFilled => Role != null && NextSequence != NoNext;
}
