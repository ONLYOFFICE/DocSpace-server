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

/// <summary>
/// The letter to the owner of a private room about a member a recovery administrator added
/// (<c>RoomUserAddedByOrganization</c>, a letter of the Files module): it names the user and the administrator and links
/// the room under the words "Encrypted room" of the pattern; the action takes no room, so no title reaches it.
/// </summary>
public class RoomUserAddedByOrganizationLetterTests : LetterTestBase<RoomUserAddedByOrganizationNotifyAction>
{
    private const string UserName = "Added <Member>";
    private const string AdministratorName = "Recovery <Admin>";

    protected override Task InitAsync(RoomUserAddedByOrganizationNotifyAction action, LetterScope scope)
    {
        action.Init(scope.PortalUrl.TrimEnd('/') + "/rooms/shared/4242", UserName, AdministratorName);

        return Task.CompletedTask;
    }

    protected override void AssertContent(RenderedLetter letter, LetterScope scope)
    {
        letter.Body.Should().Contain("Added &lt;Member&gt;").And.NotContain(UserName)
            .And.Contain("Recovery &lt;Admin&gt;").And.NotContain(AdministratorName)
            .And.Contain("/rooms/shared/4242");
    }

    protected override void AssertDefaultCultureText(RenderedLetter letter, LetterScope scope)
    {
        letter.Subject.Should().Be($"{LetterEnvironment.LogoText} notification. A member was added to your room");
        letter.Body.Should().Contain("A member was added to your room")
            .And.Contain("a recovery administrator of your organization")
            .And.Contain("Encrypted room");
    }
}
