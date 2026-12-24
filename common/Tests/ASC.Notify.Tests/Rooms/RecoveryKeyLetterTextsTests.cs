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

namespace ASC.Notify.Tests.Rooms;

/// <summary>What the letters about the recovery key have in common: the name of who made the change, printed encoded, and the sentences several of them hold.</summary>
internal static class RecoveryKeyLetter
{
    public const string AdministratorName = "Recovery <Admin>";

    public const string WhatItOpens = "can return access to files prepared for recovery";

    public const string WhoOpensFiles = "Whoever holds the 24 words of this key can open those files";

    public const string CopiesKeepTheData = "Copies of the database made before that still contain the recovery data";

    public static readonly DateTime DeletesOn = new(2030, 3, 5, 14, 7, 0, DateTimeKind.Utc);
}

/// <summary>The text of <c>RoomOwnerReplacedByOrganization</c>.</summary>
public class RoomOwnerReplacedByOrganizationLetterTests : LetterTestBase<RoomOwnerReplacedByOrganizationNotifyAction>
{
    protected override Task InitAsync(RoomOwnerReplacedByOrganizationNotifyAction action, LetterScope scope)
    {
        action.Init(scope.PortalUrl.TrimEnd('/') + "/rooms/shared/4242", "New <Owner>", RecoveryKeyLetter.AdministratorName);

        return Task.CompletedTask;
    }

    protected override void AssertContent(RenderedLetter letter, LetterScope scope)
    {
        letter.Body.Should().Contain("Recovery &lt;Admin&gt;").And.NotContain(RecoveryKeyLetter.AdministratorName)
            .And.Contain("New &lt;Owner&gt;").And.Contain("/rooms/shared/4242");
    }

    protected override void AssertDefaultCultureText(RenderedLetter letter, LetterScope scope)
    {
        letter.Subject.Should().Be($"{LetterEnvironment.LogoText} notification. Your room has a new owner");
        letter.Body.Should().Contain("Your room has a new owner").And.Contain("a recovery administrator of your organization");
    }
}

/// <summary>The text of <c>RecoveryKeyCreated</c>.</summary>
public class RecoveryKeyCreatedLetterTests : LetterTestBase<RecoveryKeyCreatedNotifyAction>
{
    protected override Task InitAsync(RecoveryKeyCreatedNotifyAction action, LetterScope scope)
    {
        action.Init(RecoveryKeyLetter.AdministratorName);

        return Task.CompletedTask;
    }

    protected override void AssertContent(RenderedLetter letter, LetterScope scope)
    {
        letter.Body.Should().Contain("Recovery &lt;Admin&gt;").And.NotContain(RecoveryKeyLetter.AdministratorName);
    }

    protected override void AssertDefaultCultureText(RenderedLetter letter, LetterScope scope)
    {
        letter.Subject.Should().Be($"{LetterEnvironment.LogoText} notification. A recovery key was created");
        letter.Body.Should().Contain("A recovery key was created").And.Contain("a recovery administrator of your organization")
            .And.Contain(RecoveryKeyLetter.WhatItOpens).And.Contain(RecoveryKeyLetter.WhoOpensFiles);
    }
}

/// <summary>The text of <c>RecoveryKeyReplaced</c>.</summary>
public class RecoveryKeyReplacedLetterTests : LetterTestBase<RecoveryKeyReplacedNotifyAction>
{
    protected override Task InitAsync(RecoveryKeyReplacedNotifyAction action, LetterScope scope)
    {
        action.Init(RecoveryKeyLetter.AdministratorName);

        return Task.CompletedTask;
    }

    protected override void AssertContent(RenderedLetter letter, LetterScope scope)
    {
        letter.Body.Should().Contain("Recovery &lt;Admin&gt;").And.NotContain(RecoveryKeyLetter.AdministratorName);
    }

    protected override void AssertDefaultCultureText(RenderedLetter letter, LetterScope scope)
    {
        letter.Subject.Should().Be($"{LetterEnvironment.LogoText} notification. The recovery key was replaced");
        letter.Body.Should().Contain("The recovery key was replaced").And.Contain("a recovery administrator of your organization")
            .And.Contain("until the portal owner deletes it");
    }
}

/// <summary>The text of <c>RecoveryKeyAdminsChanged</c>.</summary>
public class RecoveryKeyAdminsChangedLetterTests : LetterTestBase<RecoveryKeyAdminsChangedNotifyAction>
{
    protected override Task InitAsync(RecoveryKeyAdminsChangedNotifyAction action, LetterScope scope)
    {
        action.Init(RecoveryKeyLetter.AdministratorName);

        return Task.CompletedTask;
    }

    protected override void AssertContent(RenderedLetter letter, LetterScope scope)
    {
        letter.Body.Should().Contain("Recovery &lt;Admin&gt;").And.NotContain(RecoveryKeyLetter.AdministratorName);
    }

    protected override void AssertDefaultCultureText(RenderedLetter letter, LetterScope scope)
    {
        letter.Subject.Should().Be($"{LetterEnvironment.LogoText} notification. The list of recovery administrators was changed");
        letter.Body.Should().Contain("The list of recovery administrators was changed").And.Contain("a recovery administrator of your organization");
    }
}

/// <summary>The text of <c>RecoveryKeyWrapsDeleted</c>.</summary>
public class RecoveryKeyWrapsDeletedLetterTests : LetterTestBase<RecoveryKeyWrapsDeletedNotifyAction>
{
    protected override Task InitAsync(RecoveryKeyWrapsDeletedNotifyAction action, LetterScope scope)
    {
        action.Init(scope.PortalUrl.TrimEnd('/') + "/rooms/shared/4242", RecoveryKeyLetter.AdministratorName);

        return Task.CompletedTask;
    }

    protected override void AssertContent(RenderedLetter letter, LetterScope scope)
    {
        letter.Body.Should().Contain("Recovery &lt;Admin&gt;").And.NotContain(RecoveryKeyLetter.AdministratorName)
            .And.Contain("/rooms/shared/4242");
    }

    protected override void AssertDefaultCultureText(RenderedLetter letter, LetterScope scope)
    {
        letter.Subject.Should().Be($"{LetterEnvironment.LogoText} notification. Recovery data of a room was deleted");
        letter.Body.Should().Contain("Recovery data of a room was deleted").And.Contain("a recovery administrator of your organization");
    }
}

/// <summary>The text of <c>RecoveryKeyDisabled</c>.</summary>
public class RecoveryKeyDisabledLetterTests : LetterTestBase<RecoveryKeyDisabledNotifyAction>
{
    protected override Task InitAsync(RecoveryKeyDisabledNotifyAction action, LetterScope scope)
    {
        action.Init(scope.Recipient, RecoveryKeyLetter.AdministratorName, RecoveryKeyLetter.DeletesOn);

        return Task.CompletedTask;
    }

    protected override void AssertContent(RenderedLetter letter, LetterScope scope)
    {
        letter.Body.Should().Contain("Recovery &lt;Admin&gt;").And.NotContain(RecoveryKeyLetter.AdministratorName);
    }

    protected override void AssertDefaultCultureText(RenderedLetter letter, LetterScope scope)
    {
        letter.Subject.Should().Be($"{LetterEnvironment.LogoText} notification. The recovery key was disabled");
        letter.Body.Should().Contain("The recovery key was disabled").And.Contain("2030").And.Contain("the portal owner can enable the key again")
            .And.Contain(RecoveryKeyLetter.CopiesKeepTheData);
    }
}

/// <summary>The text of <c>RecoveryKeyExists</c> for a key in use.</summary>
public class RecoveryKeyExistsLetterTests : LetterTestBase<RecoveryKeyExistsNotifyAction>
{
    protected override Task InitAsync(RecoveryKeyExistsNotifyAction action, LetterScope scope)
    {
        action.Init(scope.Recipient, null);

        return Task.CompletedTask;
    }

    protected override void AssertDefaultCultureText(RenderedLetter letter, LetterScope scope)
    {
        letter.Subject.Should().Be($"{LetterEnvironment.LogoText} notification. Your portal has a recovery key");
        letter.Body.Should().Contain(RecoveryKeyLetter.WhatItOpens).And.Contain(RecoveryKeyLetter.WhoOpensFiles)
            .And.Contain("The portal does not store the words").And.NotContain("The key is disabled");
    }
}

/// <summary>The text of <c>RecoveryKeyExists</c> for a disabled key.</summary>
public class RecoveryKeyExistsDisabledLetterTests : LetterTestBase<RecoveryKeyExistsNotifyAction>
{
    protected override string PreviewName(RecoveryKeyExistsNotifyAction action) => $"{action.ID}_Disabled";

    protected override Task InitAsync(RecoveryKeyExistsNotifyAction action, LetterScope scope)
    {
        action.Init(scope.Recipient, RecoveryKeyLetter.DeletesOn);

        return Task.CompletedTask;
    }

    protected override void AssertDefaultCultureText(RenderedLetter letter, LetterScope scope)
    {
        letter.Body.Should().Contain(RecoveryKeyLetter.WhoOpensFiles).And.Contain("The key is disabled, so access cannot be returned now").And.Contain("2030")
            .And.Contain(RecoveryKeyLetter.CopiesKeepTheData);
    }
}

/// <summary>The text of <c>RecoveryKeyDeletionNear</c>.</summary>
public class RecoveryKeyDeletionNearLetterTests : LetterTestBase<RecoveryKeyDeletionNearNotifyAction>
{
    protected override Task InitAsync(RecoveryKeyDeletionNearNotifyAction action, LetterScope scope)
    {
        action.Init(scope.Recipient, RecoveryKeyLetter.DeletesOn);

        return Task.CompletedTask;
    }

    protected override void AssertDefaultCultureText(RenderedLetter letter, LetterScope scope)
    {
        letter.Subject.Should().Be($"{LetterEnvironment.LogoText} notification. The recovery key will be deleted soon");
        letter.Body.Should().Contain("The recovery key will be deleted soon").And.Contain("2030").And.Contain("enable it before that")
            .And.Contain(RecoveryKeyLetter.CopiesKeepTheData);
    }
}
