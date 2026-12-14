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
/// Which editing service the commands of a portal go to, the license command among them: the one the deployment
/// configures, or one at an address the portal sets. A license file is put on the license path before it is
/// validated only for the deployment's service, which is taken to read that path (bug 86020). Only where the address
/// comes from is decided on: an address the portal sets counts as another service even when it names the same one.
/// </summary>
/// <remarks>
/// The addresses are taken in the order the command address is built from: the command address, the internal one,
/// the public one; the first one set, by the portal or by the deployment, is used.
/// </remarks>
public sealed class DocServiceCommandAddressTests
{
    [Theory]
    [Trait("Bug", "86020")]
    // Reset to the default: no address of the portal
    [InlineData(false, false, false, false, false, true, true)]
    // A third-party service connected with its public and internal addresses
    [InlineData(false, false, true, true, true, true, false)]
    // Only the internal address set by the portal
    [InlineData(false, false, true, true, false, true, false)]
    // Only the command address set by the portal
    [InlineData(true, false, false, true, false, true, false)]
    // Only the public address set by the portal, while the deployment sets the internal one: commands still go there
    [InlineData(false, false, false, true, true, true, true)]
    // Only the public address set by the portal, and the deployment sets no internal one: commands follow it
    [InlineData(false, false, false, false, true, true, false)]
    // Nothing set anywhere
    [InlineData(false, false, false, false, false, false, true)]
    public void IsDeploymentCommandService_AddressesSet_DecidesByTheFirstAddressSet(
        bool commandByPortal, bool commandByDeployment,
        bool internalByPortal, bool internalByDeployment,
        bool publicByPortal, bool publicByDeployment,
        bool expected)
    {
        var chain = new[]
        {
            (commandByPortal, commandByDeployment),
            (internalByPortal, internalByDeployment),
            (publicByPortal, publicByDeployment)
        };

        FilesLinkUtility.IsDeploymentCommandService(chain).Should().Be(expected);
    }
}
