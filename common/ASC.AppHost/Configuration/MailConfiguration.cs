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

namespace ASC.AppHost.Configuration;

/// <summary>
/// ONLYOFFICE Mail (MAIL=true) next to the portals of a development stack: mail, a calendar and contacts, on the mail
/// servers of the local stand of the `onlyoffice-mail` repository (rust/deploy/local): mailcow's Dovecot, Postfix and
/// SOGo images with a minimal configuration, a stand-in for mailcow's API and Dex as the identity provider. Mail has no
/// published image yet, so it is built from a checkout of the repository: MAIL_PATH, or the folder `onlyoffice-mail`
/// next to the stack's; MAIL_IMAGE names a ready image instead of the build. The stand's files are mounted from the
/// checkout, and the images, the commands and the settings of its services are read from its compose.yml
/// (<see cref="MailStand"/>), so a stack follows the checkout it is started with. The AppHost decides only what a
/// stack next to the stand needs to differ in: the names, the ports and the addresses.
/// Without MAIL_PORTALS mail is a site of its own, http://localhost:8093, with the people of the stand, who sign in at
/// its identity provider. With MAIL_PORTALS=true it is the portals' own mail: under /mail/ of every portal host, opened
/// by the portal's session, with a mail domain for a portal and a mailbox for a person made on their first use, and
/// "Mail" and "Calendar" in the portals' sidebar from the plugin `mail` of `docspace-plugins`. That is the change
/// `portal-mailboxes` of `onlyoffice-mail`: a checkout without it stops the start with a message.
/// For a computer of one's own only: the passwords are the stand's fixed ones.
/// </summary>
public class MailConfiguration(IDistributedApplicationBuilder builder, string basePath)
{
    /// <summary>The mail site: neither the stand's own (8090), which may run next to the stack, nor the router's (8092).</summary>
    public const int MailPort = 8093;

    /// <summary>The identity provider of the stand's people; the stand's own is on 5557.</summary>
    public const int SsoPort = 5558;

    /// <summary>
    /// The name of the identity provider, the same for a browser and for the mail server: a browser takes a name under
    /// `localhost` for this computer, where the provider's port is published, and the mail server finds the provider's
    /// container by it in the stack's network. The stand gets the same by running the two in one network namespace.
    /// </summary>
    private const string SsoHost = "mail-sso.localhost";

    /// <summary>The name the portals' router knows mail by (buildtools/install/docker/config/mail/router).</summary>
    private const string MailAlias = "mail-server";

    /// <summary>The port mail listens on for the router, which that file names.</summary>
    private const int RouterPort = 8080;

    /// <summary>The path of mail on a portal's host, which the router cuts off.</summary>
    private const string PortalPath = "/mail/";

    /// <summary>The domain the portals' mail domains are under without MAIL_PORTAL_DOMAIN: `<alias>.mail.localhost`.</summary>
    private const string DefaultPortalDomain = "mail.localhost";

    /// <summary>The setting a server of `onlyoffice-mail` has when it can be the portals' mail.</summary>
    private const string PortalSetting = "MAIL_PORTAL_API_URL";

    private const string MailContainer = "onlyoffice-mail";
    private const string CertificatesContainer = "onlyoffice-mail-certificates";
    private const string DovecotContainer = "onlyoffice-mail-dovecot";
    private const string PostfixContainer = "onlyoffice-mail-postfix";
    private const string CalendarsDatabaseContainer = "onlyoffice-mail-sogo-db";
    private const string MemcachedContainer = "onlyoffice-mail-memcached";
    private const string SogoContainer = "onlyoffice-mail-sogo";
    private const string PagesContainer = "onlyoffice-mail-pages";
    private const string MailcowContainer = "onlyoffice-mail-mailcow";
    private const string SsoContainer = "onlyoffice-mail-sso";

    private const string CertificatesVolume = "onlyoffice-mail-certificates";
    private const string MailboxesVolume = "onlyoffice-mail-mailboxes";
    private const string CalendarsVolume = "onlyoffice-mail-calendars";
    private const string SogoPasswordVolume = "onlyoffice-mail-sogo-sso";

    /// <summary>
    /// What the stand says of its own site and of the workspace its browser tests stand in for. Mail is not shown in
    /// a frame of a portal, so nothing is said of a workspace here.
    /// </summary>
    private static readonly string[] _standOnly = ["MAIL_WORKSPACE_URL", "MAIL_MEET_URL", "MAIL_FRAME_ANCESTORS"];

    /// <summary>
    /// The people of the stand who administer its mail. In portals the administrators of a portal do, and an address
    /// named here would administer the whole server for whichever portal takes its domain.
    /// </summary>
    private static readonly string[] _standPeople = ["MAIL_ADMINISTRATORS", "MAIL_DOMAIN_ADMINISTRATORS"];

    /// <summary>
    /// The setting of the stand's SOGo (mail/sogo.sh) that closes calendars to everybody who was not given access by
    /// name. "Everybody" of SOGo is the people of all portals, so the server gives portals no mail while it is open.
    /// </summary>
    private const string CalendarsClosedSetting = "SOGO_CALENDARS_CLOSED";

    private static readonly string _publicUrl = $"http://localhost:{MailPort.ToString(CultureInfo.InvariantCulture)}";

    private static readonly string _issuer = $"http://{SsoHost}:{SsoPort.ToString(CultureInfo.InvariantCulture)}/dex";

    /// <summary>Where the generated configuration of the identity provider is written; mounted read-only into its container.</summary>
    private string GeneratedDir => Directory.CreateDirectory(Path.Combine(basePath, "Data", "apphost", "mail")).FullName;

    /// <summary>
    /// The checkout of `onlyoffice-mail`: MAIL_PATH (a relative one is taken from <paramref name="from"/>), or the folder
    /// of that name next to the stack's. Stops the start when it has no local stand: the branch `main` of the repository
    /// is mailcow as released.
    /// </summary>
    public static string Checkout(IConfiguration configuration, string basePath, string from)
    {
        var path = MeetChatConfiguration.ConfiguredPath(configuration, "MAIL_PATH", from)
            ?? Path.GetFullPath(Path.Combine(basePath, "..", "onlyoffice-mail"));

        foreach (var file in (string[])[Path.Combine("rust", "Dockerfile"), StandFile("compose.yml"), StandFile("dex.yaml")])
        {
            if (!File.Exists(Path.Combine(path, file)))
            {
                throw new InvalidOperationException(
                    $"mail: there is no {file} in {path}. Clone onlyoffice-mail there and switch it to the branch develop, or set MAIL_PATH to its checkout.");
            }
        }

        return path;
    }

    /// <summary>
    /// Stops the start when the server of the checkout cannot be the portals' mail yet: it would not start without the
    /// settings of its identity provider, and the portals would have a page that opens nothing.
    /// </summary>
    public static void RequirePortals(string checkout)
    {
        var config = Path.Combine(checkout, "rust", "server", "src", "config.rs");

        if (!File.Exists(config) || !File.ReadAllText(config).Contains(PortalSetting, StringComparison.Ordinal))
        {
            throw new InvalidOperationException(
                $"mail: MAIL_PORTALS is on, but the server of {checkout} does not know {PortalSetting}: it has no mail for portals yet "
                + "(the change portal-mailboxes of onlyoffice-mail). Switch the checkout to a branch that has it, or start without MAIL_PORTALS "
                + "for mail on a site of its own.");
        }
    }

    /// <summary>
    /// The settings of the mail server: the stand's own, without what it says of its own site, and with this stack's
    /// addresses. For the portals' mail there is no identity provider and no site: the portals' API, the id the
    /// installation of portals has, the domain their mail domains are under and the path on their hosts instead.
    /// </summary>
    public static IReadOnlyDictionary<string, string> Settings(IReadOnlyDictionary<string, string> stand, bool portals, string portalDomain)
    {
        var settings = stand
            .Where(setting => !_standOnly.Contains(setting.Key))
            .Where(setting => !portals || !(setting.Key.StartsWith("MAIL_OIDC_", StringComparison.Ordinal) || setting.Key == "MAIL_PUBLIC_URL"))
            .Where(setting => !portals || !_standPeople.Contains(setting.Key))
            .ToDictionary(setting => setting.Key, setting => setting.Value, StringComparer.Ordinal);

        if (portals)
        {
            settings["MAIL_LISTEN"] = $"0.0.0.0:{RouterPort.ToString(CultureInfo.InvariantCulture)}";
            settings[PortalSetting] = MeetChatConfiguration.DocSpaceApi;
            settings["MAIL_PORTAL_DEPLOYMENT_ID"] = MeetChatConfiguration.DeploymentId;
            settings["MAIL_PORTAL_DOMAIN"] = portalDomain;
            settings["MAIL_WEB_BASE_PATH"] = PortalPath;
        }
        else
        {
            settings["MAIL_LISTEN"] = $"0.0.0.0:{MailPort.ToString(CultureInfo.InvariantCulture)}";
            settings["MAIL_PUBLIC_URL"] = _publicUrl;
            settings["MAIL_OIDC_ISSUER_URL"] = _issuer;
        }

        return settings;
    }

    /// <summary>
    /// The settings of the stand's SOGo. For the portals' mail its calendars are closed: the stand leaves them open,
    /// as mailcow releases them, and says by which setting they close.
    /// </summary>
    public static IReadOnlyDictionary<string, string> Calendars(IReadOnlyDictionary<string, string> stand, bool portals)
    {
        if (!portals)
        {
            return stand;
        }

        if (!stand.ContainsKey(CalendarsClosedSetting))
        {
            throw new InvalidOperationException(
                $"mail: MAIL_PORTALS is on, but the service sogo of the stand does not know {CalendarsClosedSetting} any more: "
                + "its calendars would be open to the people of all portals, and the server gives portals no mail then.");
        }

        return new Dictionary<string, string>(stand, StringComparer.Ordinal) { [CalendarsClosedSetting] = "true" };
    }

    /// <summary>
    /// Publishes the portals' router on the loopback of IPv6 as well. Mail asks a portal to tell it who came and who
    /// left, at the portal's own address; on this stack that is `localhost`, which the portal's services resolve to
    /// ::1 first, and they send to the first address only. The router is published for IPv4.
    /// </summary>
    public static void PublishForPortals(IResourceBuilder<ContainerResource> router) =>
        router.WithContainerRuntimeArgs("-p", PortalsPort(HostPorts.Of(Constants.AppHostPort), Constants.RestyPort));

    /// <summary>The router's port on the loopback of IPv6, as Docker is told to publish it.</summary>
    public static string PortalsPort(int host, int router) =>
        $"[::1]:{host.ToString(CultureInfo.InvariantCulture)}:{router.ToString(CultureInfo.InvariantCulture)}";

    /// <summary>A file of the stand, from the root of the checkout.</summary>
    private static string StandFile(params string[] name) => Path.Combine([Path.Combine("rust", "deploy", "local"), .. name]);

    /// <summary>
    /// Mail and its stand. The first build compiles the server and the web client and takes some minutes; the mailboxes,
    /// the calendars and the stand's certificate are kept between runs. <paramref name="portals"/>: the portals' own
    /// mail, behind their router, in place of a site of its own with the stand's identity provider.
    /// </summary>
    public MailConfiguration AddMail(bool portals)
    {
        var checkout = Checkout(builder.Configuration, basePath, builder.AppHostDirectory);

        if (portals)
        {
            RequirePortals(checkout);
            MeetChatConfiguration.RequireRoutes(basePath, "mail");
        }

        var compose = Path.Combine(checkout, StandFile("compose.yml"));
        var services = MailStand.Read(File.ReadLines(compose));

        MailStand.Service Of(string service) =>
            services.TryGetValue(service, out var found) && (found.Image is not null || service == "mail")
                ? found
                : throw new InvalidOperationException($"mail: {compose} has no service {service} with an image. Is the checkout on the branch develop?");

        string Local(params string[] name) => Path.Combine(checkout, StandFile(name));
        string Mailcow(params string[] name) => Path.Combine([checkout, "data", "conf", .. name]);

        // The settings of the stand's own mail site, with the addresses of this stack in place of the stand's.
        var settings = Of("mail").Environment;

        string Setting(string key) => settings.TryGetValue(key, out var value)
            ? value
            : throw new InvalidOperationException($"mail: the service mail of {compose} does not set {key} any more.");

        var certificates = Stand(CertificatesContainer, Of("certificates"))
            .WithBindMount(Local("mail"), "/mail", isReadOnly: true)
            .WithVolume(CertificatesVolume, "/certs");

        var dovecot = Stand(DovecotContainer, Of("dovecot"))
            .WaitForCompletion(certificates)
            .WithContainerNetworkAlias("dovecot")
            .WithBindMount(Local("mail"), "/mail", isReadOnly: true)
            .WithVolume(CertificatesVolume, "/certs", isReadOnly: true)
            .WithVolume(MailboxesVolume, "/var/vmail")
            .WithBindMount(Mailcow("dovecot", "auth"), "/mailcow-auth", isReadOnly: true);

        var postfix = Stand(PostfixContainer, Of("postfix"))
            .WaitFor(dovecot)
            .WithContainerNetworkAlias("postfix")
            .WithBindMount(Local("mail"), "/mail", isReadOnly: true)
            .WithVolume(CertificatesVolume, "/certs", isReadOnly: true);

        var database = Stand(CalendarsDatabaseContainer, Of("db"))
            .WithContainerNetworkAlias("db")
            .WithBindMount(Local("mail", "sogo.sql"), "/docker-entrypoint-initdb.d/sogo.sql", isReadOnly: true)
            .WithVolume(CalendarsVolume, "/var/lib/mysql");

        var memcached = Stand(MemcachedContainer, Of("memcached"))
            .WithContainerNetworkAlias("memcached");

        // The stand starts SOGo when its database is healthy, and SOGo does not wait for it by itself. The database
        // opens its port only when it is made, so SOGo's own start waits for the port here. Python is in SOGo's image:
        // two services of the stand run it from there.
        const string DatabaseIsThere = "until python3 -c \"import socket; socket.create_connection(('db', 3306), 2)\" 2> /dev/null; do sleep 1; done";

        var calendars = Of("sogo");
        var sogo = Stand(SogoContainer, calendars with { Environment = Calendars(calendars.Environment, portals) }, DatabaseIsThere)
            .WaitFor(database)
            .WaitFor(memcached)
            .WithContainerNetworkAlias("sogo")
            .WithBindMount(Local("mail"), "/mail", isReadOnly: true)
            .WithBindMount(Mailcow("sogo"), "/mailcow-sogo", isReadOnly: true)
            .WithVolume(SogoPasswordVolume, "/sogo-sso");

        // a calendar "on the internet" of the stand
        var pages = Stand(PagesContainer, Of("pages"))
            .WithContainerNetworkAlias("pages")
            .WithBindMount(Local("pages"), "/pages", isReadOnly: true);

        // In place of mailcow's API: mailboxes in memory, which nobody can open. For the people of portals it writes
        // them into SOGo's table as well, and a mailbox made before the database is there would be lost to SOGo for
        // good. The stand's mail server starts after the database; here the API does not answer before it, and the
        // mail server asks again.
        var mailcow = Stand(MailcowContainer, Of("mailcow"), DatabaseIsThere)
            .WaitFor(database)
            .WithContainerNetworkAlias("mailcow")
            .WithBindMount(Local("mailcow"), "/mailcow", isReadOnly: true);

        var mail = Mail(checkout)
            .WaitFor(dovecot)
            .WaitFor(postfix)
            .WaitFor(sogo)
            .WaitFor(pages)
            .WaitFor(mailcow)
            .WithVolume(CertificatesVolume, "/certs", isReadOnly: true)
            .WithVolume(SogoPasswordVolume, "/sogo-sso", isReadOnly: true);

        var portalDomain = builder.Configuration["MAIL_PORTAL_DOMAIN"] is { Length: > 0 } domain ? domain : DefaultPortalDomain;

        foreach (var (key, value) in Settings(settings, portals, portalDomain))
        {
            mail.WithEnvironment(key, value);
        }

        if (portals)
        {
            // no port of its own: the portals' router is the only way in, and it names the portal a request is for
            mail.WithContainerNetworkAlias(MailAlias);

            Console.WriteLine($"mail: under {PortalPath} of every portal, opened by the portal's session; a portal's mail domain is <alias>.{portalDomain}");

            return this;
        }

        var ssoConfig = Path.Combine(GeneratedDir, "dex.yaml");
        File.WriteAllText(ssoConfig,
            "# Written by the DocSpace AppHost (MailConfiguration) from the stand's dex.yaml: the addresses are this stack's.\n"
            + MailStand.SsoConfig(File.ReadAllText(Local("dex.yaml")), Setting("MAIL_OIDC_ISSUER_URL"), Setting("MAIL_PUBLIC_URL"), _issuer, _publicUrl));

        var sso = Stand(SsoContainer, Of("dex"))
            .WithContainerNetworkAlias(SsoHost)
            .WithBindMount(ssoConfig, "/etc/dex/config.yaml", isReadOnly: true)
            // the same port inside and outside: the provider's address is one for the browser and for the mail server
            .WithHttpEndpoint(SsoPort, SsoPort, isProxied: false)
            .WithUrlForEndpoint("http", url => url.DisplayLocation = UrlDisplayLocation.DetailsOnly);

        mail
            .WaitFor(sso)
            .WithHttpEndpoint(MailPort, MailPort, isProxied: false);

        Console.WriteLine($"mail: {_publicUrl}, the people are the stand's ({Local("dex.yaml")}): alice@example.com with the password \"password\"");

        return this;
    }

    /// <summary>
    /// The mail server with its web client: MAIL_IMAGE, or the image built from the checkout (rust/Dockerfile).
    /// </summary>
    private IResourceBuilder<ContainerResource> Mail(string checkout)
    {
        if (builder.Configuration["MAIL_IMAGE"] is { Length: > 0 } image)
        {
            Console.WriteLine($"mail: image {image} (MAIL_IMAGE), the stand from {checkout}");
            return MeetChatConfiguration.AddImage(builder, MailContainer, image);
        }

        Console.WriteLine($"mail: built from the sources at {checkout} (some minutes the first time)");
        return builder.AddDockerfile(MailContainer, Path.Combine(checkout, "rust"));
    }

    /// <summary>
    /// A container of a service of the stand, with its image, its command and its settings. <paramref name="before"/>
    /// is a shell command to run in the container before the service's own.
    /// </summary>
    private IResourceBuilder<ContainerResource> Stand(string name, MailStand.Service service, string? before = null)
    {
        var container = MeetChatConfiguration.AddImage(builder, name, service.Image!);
        string[] command = [.. service.Entrypoint, .. service.Command];

        if (before is not null)
        {
            // "$@" is the service's own command
            container.WithEntrypoint("/bin/sh").WithArgs(["-c", $"{before}; exec \"$@\"", "sh", .. command]);
        }
        else if (service.Entrypoint.Count > 0)
        {
            container.WithEntrypoint(service.Entrypoint[0]).WithArgs(command[1..]);
        }
        else if (command.Length > 0)
        {
            container.WithArgs(command);
        }

        foreach (var (key, value) in service.Environment)
        {
            container.WithEnvironment(key, value);
        }

        return container;
    }
}
