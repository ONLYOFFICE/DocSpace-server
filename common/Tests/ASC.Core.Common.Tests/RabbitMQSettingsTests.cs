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
/// The name the broker's certificate has to carry. RabbitMQ.Client refuses a certificate issued for another one, so an
/// installation that reaches its broker by an address the certificate does not name needs SslServerName to apply.
/// </summary>
public class RabbitMQSettingsTests
{
    [Theory]
    [InlineData(false, null)]
    [InlineData(true, null)]
    [InlineData(true, "client.pfx")]
    public void GetConnectionFactory_AmqpsUriWithServerName_ExpectsThatName(bool enableSsl, string? certPath)
    {
        var settings = new RabbitMQSettings { Uri = "amqps://user:password@10.0.0.5:5671/", EnableSsl = enableSsl, SslCertPath = certPath, SslServerName = "broker.internal" };

        var ssl = settings.GetConnectionFactory().Ssl;

        ssl.Enabled.Should().BeTrue();
        ssl.ServerName.Should().Be("broker.internal");
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void GetConnectionFactory_AmqpsUriWithoutServerName_ExpectsTheHostOfTheUri(bool enableSsl)
    {
        var settings = new RabbitMQSettings { Uri = "amqps://user:password@broker.internal:5671/", EnableSsl = enableSsl };

        settings.GetConnectionFactory().Ssl.ServerName.Should().Be("broker.internal");
    }

    [Theory]
    [InlineData(null, "broker.internal")]
    [InlineData("", "broker.internal")]
    [InlineData("other.internal", "other.internal")]
    public void GetConnectionFactory_HostNameWithSsl_ExpectsServerNameOrHost(string? serverName, string expected)
    {
        var settings = new RabbitMQSettings { HostName = "broker.internal", EnableSsl = true, SslServerName = serverName };

        var ssl = settings.GetConnectionFactory().Ssl;

        ssl.Enabled.Should().BeTrue();
        ssl.ServerName.Should().Be(expected);
    }

    // The behaviour of RabbitMQ.Client the settings rely on: 7.2 accepted a certificate of any host for an amqps Uri.
    [Fact]
    public void GetConnectionFactory_AmqpsUri_AcceptsNoPolicyError()
    {
        var settings = new RabbitMQSettings { Uri = "amqps://user:password@broker.internal:5671/" };

        settings.GetConnectionFactory().Ssl.AcceptablePolicyErrors.Should().Be(SslPolicyErrors.None);
    }

    [Fact]
    public void GetConnectionFactory_PlainAmqp_DoesNotEnableSsl()
    {
        var settings = new RabbitMQSettings { HostName = "localhost", SslServerName = "broker.internal" };

        settings.GetConnectionFactory().Ssl.Enabled.Should().BeFalse();
    }
}
