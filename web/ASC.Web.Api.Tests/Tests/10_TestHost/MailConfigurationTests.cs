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

namespace ASC.Web.Api.Tests.Tests._10_TestHost;

/// <summary>
/// How the AppHost finds the checkout of `onlyoffice-mail` and reads its local stand (MailConfiguration, MailStand).
/// Lives here only because no unit-test project references the AppHost.
/// </summary>
[Trait("Category", "TestHost")]
public sealed class MailConfigurationTests : IDisposable
{
    private const string Compose =
        """
        # A stand on a laptop.
        name: onlyoffice-mail-local

        services:
          dovecot:
            image: ghcr.io/mailcow/dovecot:2.3.21.1-5
            entrypoint: ["/bin/sh", "/mail/dovecot.sh"]
            volumes:
              - ./mail:/mail:ro
            # For the integration tests.
            ports:
              - "127.0.0.1:1993:993"

          db:
            image: mariadb:10.11
            environment:
              MARIADB_RANDOM_ROOT_PASSWORD: "1"
              MARIADB_USER: sogo
            healthcheck:
              test: ["CMD", "healthcheck.sh", "--connect"]
              interval: 2s

          dex:
            image: ghcr.io/dexidp/dex:v2.41.1
            command: ["dex", "serve", "/etc/dex/config.yaml"]

          mail:
            build: ../..
            image: onlyoffice-mail:dev
            network_mode: service:dex
            environment:
              MAIL_LISTEN: 0.0.0.0:8090
              MAIL_PUBLIC_URL: http://localhost:8090 # the site
              MAIL_DEVICES: "true"
              # Nothing answers there.
              MAIL_FRAME_ANCESTORS: "'self' http://localhost:8099"
              MAIL_NAME: 'the stand''s'
            volumes:
              - certificates:/certs:ro
            depends_on:
              - dovecot

        volumes:
          certificates:
        """;

    private const string Dex =
        """
        issuer: http://localhost:5557/dex
        web:
          http: 0.0.0.0:5557
        staticClients:
          - id: onlyoffice-mail
            redirectURIs:
              - http://localhost:8090/v1/auth/oidc/callback
        staticPasswords:
          - email: alice@example.com
        """;

    private readonly DirectoryInfo _root = Directory.CreateTempSubdirectory("asc-mail-configuration-");

    public void Dispose()
    {
        _root.Delete(recursive: true);
    }

    [Fact]
    public void Read_TakesTheImagesTheCommandsAndTheSettingsOfTheServices()
    {
        // Act
        var services = ASC.AppHost.Configuration.MailStand.Read(Compose.Split('\n'));

        // Assert
        services.Keys.Should().BeEquivalentTo("dovecot", "db", "dex", "mail");

        services["dovecot"].Image.Should().Be("ghcr.io/mailcow/dovecot:2.3.21.1-5");
        services["dovecot"].Entrypoint.Should().Equal("/bin/sh", "/mail/dovecot.sh");
        services["dovecot"].Command.Should().BeEmpty();
        services["dovecot"].Environment.Should().BeEmpty();

        // the list of the health check is not the service's command
        services["db"].Command.Should().BeEmpty();
        services["db"].Environment.Should().Equal(new Dictionary<string, string>
        {
            ["MARIADB_RANDOM_ROOT_PASSWORD"] = "1",
            ["MARIADB_USER"] = "sogo"
        });

        services["dex"].Entrypoint.Should().BeEmpty();
        services["dex"].Command.Should().Equal("dex", "serve", "/etc/dex/config.yaml");

        services["mail"].Image.Should().Be("onlyoffice-mail:dev");
        services["mail"].Environment.Should().Equal(new Dictionary<string, string>
        {
            ["MAIL_LISTEN"] = "0.0.0.0:8090",
            ["MAIL_PUBLIC_URL"] = "http://localhost:8090",
            ["MAIL_DEVICES"] = "true",
            ["MAIL_FRAME_ANCESTORS"] = "'self' http://localhost:8099",
            ["MAIL_NAME"] = "the stand's"
        });
    }

    [Theory]
    [InlineData("    entrypoint: /bin/sh /mail/dovecot.sh", "*entrypoint of dovecot*")]
    [InlineData("    command: ['dex', 'serve']", "*command of dovecot*")]
    [InlineData("    environment: { MAIL_LISTEN: 0.0.0.0:8090 }", "*environment of dovecot*")]
    [InlineData("    environment:\n      - MAIL_LISTEN=0.0.0.0:8090", "*environment of dovecot*")]
    public void Read_StopsOnAFormItDoesNotKnow(string lines, string message)
    {
        // Act
        var read = () => ASC.AppHost.Configuration.MailStand.Read($"services:\n  dovecot:\n{lines}".Split('\n'));

        // Assert
        read.Should().Throw<InvalidOperationException>().WithMessage(message);
    }

    [Fact]
    public void SsoConfig_MovesTheProviderAndTheSiteAndKeepsThePeople()
    {
        // Act
        var config = ASC.AppHost.Configuration.MailStand.SsoConfig(Dex, "http://localhost:5557/dex", "http://localhost:8090",
            "http://mail-sso.localhost:5558/dex", "http://localhost:8093");

        // Assert
        config.Should().Be(
            """
            issuer: http://mail-sso.localhost:5558/dex
            web:
              http: 0.0.0.0:5558
            staticClients:
              - id: onlyoffice-mail
                redirectURIs:
                  - http://localhost:8093/v1/auth/oidc/callback
            staticPasswords:
              - email: alice@example.com
            """);
    }

    [Theory]
    [InlineData("issuer: http://localhost:5557/dex", "issuer: https://sso.example.com")]
    [InlineData("http: 0.0.0.0:5557", "http: 127.0.0.1:5557")]
    [InlineData("http://localhost:8090/v1", "https://mail.example.com/v1")]
    public void SsoConfig_StopsWhenTheFileNamesOtherAddresses(string stand, string other)
    {
        // Act
        var config = () => ASC.AppHost.Configuration.MailStand.SsoConfig(Dex.Replace(stand, other), "http://localhost:5557/dex",
            "http://localhost:8090", "http://mail-sso.localhost:5558/dex", "http://localhost:8093");

        // Assert
        config.Should().Throw<InvalidOperationException>().WithMessage("*dex.yaml*");
    }

    [Fact]
    public void Checkout_IsTheNamedFolderOrTheOneNextToTheStack()
    {
        // Arrange
        var stack = Directory.CreateDirectory(Path.Combine(_root.FullName, "DocSpace")).FullName;
        var host = Directory.CreateDirectory(Path.Combine(stack, "server", "common", "ASC.AppHost")).FullName;
        var next = MakeCheckout(Path.Combine(_root.FullName, "onlyoffice-mail"));
        var named = MakeCheckout(Path.Combine(stack, "server", "mail"));

        // Act & Assert
        ASC.AppHost.Configuration.MailConfiguration.Checkout(Settings(null), stack, host).Should().Be(next);
        ASC.AppHost.Configuration.MailConfiguration.Checkout(Settings(""), stack, host).Should().Be(next);
        // a relative one is taken from the AppHost's folder
        ASC.AppHost.Configuration.MailConfiguration.Checkout(Settings(Path.Combine("..", "..", "mail")), stack, host).Should().Be(named);
    }

    [Theory]
    [InlineData("Dockerfile")]
    [InlineData("compose.yml")]
    [InlineData("dex.yaml")]
    public void Checkout_StopsWithoutTheStand(string missing)
    {
        // Arrange: the branch main of the repository is mailcow as released, with no stand
        var checkout = MakeCheckout(Path.Combine(_root.FullName, "onlyoffice-mail"));
        File.Delete(Directory.GetFiles(checkout, missing, SearchOption.AllDirectories).Single());

        // Act
        var find = () => ASC.AppHost.Configuration.MailConfiguration.Checkout(Settings(checkout), _root.FullName, _root.FullName);

        // Assert
        find.Should().Throw<InvalidOperationException>().WithMessage($"*{missing}*{checkout}*MAIL_PATH*");
    }

    [Fact]
    public void Settings_OfASiteOfItsOwn_KeepTheStandsWithThisStacksAddresses()
    {
        // Arrange
        var stand = ASC.AppHost.Configuration.MailStand.Read(Compose.Split('\n'))["mail"].Environment;

        // Act
        var settings = ASC.AppHost.Configuration.MailConfiguration.Settings(stand, portals: false, "mail.localhost");

        // Assert
        settings.Should().Equal(new Dictionary<string, string>
        {
            ["MAIL_LISTEN"] = "0.0.0.0:8093",
            ["MAIL_PUBLIC_URL"] = "http://localhost:8093",
            ["MAIL_OIDC_ISSUER_URL"] = "http://mail-sso.localhost:5558/dex",
            ["MAIL_DEVICES"] = "true",
            ["MAIL_NAME"] = "the stand's"
        });
    }

    [Fact]
    public void Settings_OfThePortalsMail_NameThePortalsAndNoIdentityProvider()
    {
        // Arrange
        var stand = new Dictionary<string, string>
        {
            ["MAIL_LISTEN"] = "0.0.0.0:8090",
            ["MAIL_PUBLIC_URL"] = "http://localhost:8090",
            ["MAIL_OIDC_ISSUER_URL"] = "http://localhost:5557/dex",
            ["MAIL_OIDC_CLIENT_ID"] = "onlyoffice-mail",
            ["MAIL_OIDC_CLIENT_SECRET"] = "local-oidc-client-secret",
            ["MAIL_WORKSPACE_URL"] = "http://localhost:8099",
            ["MAIL_ADMIN_API_KEY"] = "local-api-key",
            ["MAIL_ADMINISTRATORS"] = "alice@example.com",
            ["MAIL_DOMAIN_ADMINISTRATORS"] = "carol@example.com=example.org"
        };

        // Act
        var settings = ASC.AppHost.Configuration.MailConfiguration.Settings(stand, portals: true, "mail.example.com");

        // Assert
        settings.Should().Equal(new Dictionary<string, string>
        {
            ["MAIL_LISTEN"] = "0.0.0.0:8080",
            ["MAIL_ADMIN_API_KEY"] = "local-api-key",
            ["MAIL_PORTAL_API_URL"] = ASC.AppHost.Configuration.MeetChatConfiguration.DocSpaceApi,
            ["MAIL_PORTAL_DEPLOYMENT_ID"] = ASC.AppHost.Configuration.MeetChatConfiguration.DeploymentId,
            ["MAIL_PORTAL_DOMAIN"] = "mail.example.com",
            ["MAIL_WEB_BASE_PATH"] = "/mail/"
        });
    }

    [Fact]
    public void Calendars_OfThePortalsMail_AreClosed()
    {
        // Arrange
        var stand = new Dictionary<string, string> { ["SOGO_CALENDARS_CLOSED"] = "false", ["TZ"] = "UTC" };

        // Act
        var own = ASC.AppHost.Configuration.MailConfiguration.Calendars(stand, portals: false);
        var portals = ASC.AppHost.Configuration.MailConfiguration.Calendars(stand, portals: true);

        // Assert
        own.Should().Equal(stand);
        portals.Should().Equal(new Dictionary<string, string> { ["SOGO_CALENDARS_CLOSED"] = "true", ["TZ"] = "UTC" });
        stand["SOGO_CALENDARS_CLOSED"].Should().Be("false");
    }

    [Fact]
    public void Calendars_OfAStandThatCannotCloseThem_StopThePortalsMail()
    {
        // Arrange
        var stand = new Dictionary<string, string> { ["TZ"] = "UTC" };

        // Act
        var own = () => ASC.AppHost.Configuration.MailConfiguration.Calendars(stand, portals: false);
        var portals = () => ASC.AppHost.Configuration.MailConfiguration.Calendars(stand, portals: true);

        // Assert
        own.Should().NotThrow();
        portals.Should().Throw<InvalidOperationException>().WithMessage("*MAIL_PORTALS*SOGO_CALENDARS_CLOSED*");
    }

    [Fact]
    public void PortalsPort_IsTheRoutersOnTheLoopbackOfIpv6()
    {
        // Act
        var port = ASC.AppHost.Configuration.MailConfiguration.PortalsPort(8092, 8092);
        var ofATestRun = ASC.AppHost.Configuration.MailConfiguration.PortalsPort(20117, 8092);

        // Assert: what `docker run -p` takes
        port.Should().Be("[::1]:8092:8092");
        ofATestRun.Should().Be("[::1]:20117:8092");
    }

    [Theory]
    [InlineData("pub struct Config { }", true)]
    [InlineData(null, true)]
    [InlineData("portal: optional(\"MAIL_PORTAL_API_URL\"),", false)]
    public void RequirePortals_StopsUntilTheServerKnowsThePortals(string? config, bool stops)
    {
        // Arrange
        var checkout = MakeCheckout(Path.Combine(_root.FullName, "onlyoffice-mail"));

        if (config is not null)
        {
            var source = Directory.CreateDirectory(Path.Combine(checkout, "rust", "server", "src")).FullName;
            File.WriteAllText(Path.Combine(source, "config.rs"), config);
        }

        // Act
        var require = () => ASC.AppHost.Configuration.MailConfiguration.RequirePortals(checkout);

        // Assert
        if (stops)
        {
            require.Should().Throw<InvalidOperationException>().WithMessage($"*MAIL_PORTALS*{checkout}*portal-mailboxes*");
        }
        else
        {
            require.Should().NotThrow();
        }
    }

    private static string MakeCheckout(string path)
    {
        var stand = Directory.CreateDirectory(Path.Combine(path, "rust", "deploy", "local")).FullName;
        File.WriteAllText(Path.Combine(path, "rust", "Dockerfile"), "");
        File.WriteAllText(Path.Combine(stand, "compose.yml"), Compose);
        File.WriteAllText(Path.Combine(stand, "dex.yaml"), Dex);

        return path;
    }

    private static IConfiguration Settings(string? path) =>
        new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?> { ["MAIL_PATH"] = path }).Build();
}
