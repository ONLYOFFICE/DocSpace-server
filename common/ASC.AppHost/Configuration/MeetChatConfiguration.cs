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
/// Meetings (MEET=true) and the team chat (CHAT=true) next to the portals of a development stack: ONLYOFFICE Meet (its
/// one image and its portal gate) and ONLYOFFICE Chat. Both run the published images the Docker installation uses
/// (buildtools/install/docker/.env), so no other repository is needed; MEET_PATH and CHAT_PATH build them from a
/// checkout of `onlyoffice-meet` and `onlyoffice-chat` instead. One service of each serves every portal of the stack, a
/// portal's meetings and chat are its own, and a portal registers itself in both on its first use. The router sends the
/// services' routes on every portal host to them, from the files of the Docker installation
/// (buildtools/install/docker/config), and the sidebar pages are the system plugins `meet` and `chat` of the
/// `docspace-plugins` repository, unpacked from their built archives or built from GitHub. A relative path in a setting
/// is taken from the AppHost's folder. For a computer of one's own only: the passwords are fixed.
/// </summary>
public class MeetChatConfiguration(IDistributedApplicationBuilder builder, string basePath)
{
    /// <summary>The meeting host: the DocSpace development certificate covers localhost, so the frame needs no warning.</summary>
    public const int MeetHttpsPort = 9543;

    /// <summary>The media port of the meetings: neither the meeting stand's (10100) nor another stack's (10000).</summary>
    public const int MeetMediaPort = 10200;

    /// <summary>
    /// Where the plugins `meet` and `chat` are built from without PLUGINS_REF, the first that has them: develop of
    /// docspace-plugins, or the branch of the plugins for SDK 3.1.0 until it is merged there. A build that fails for another reason does not
    /// go on to the next one (<see cref="MeetChatPlugins.BuildFirst"/>).
    /// </summary>
    private static readonly string[] _defaultPluginsRefs = ["develop", "feature/plugins-sdk-3.1.0"];

    /// <summary>How long a build of a plugin may hold the start; the first one takes about a minute.</summary>
    private static readonly TimeSpan _pluginBuildLimit = TimeSpan.FromMinutes(10);

    /// <summary>
    /// The services a portal has a page of, by the names of their plugins and of their folders in
    /// buildtools/install/docker/config: the meetings, the team chat, and mail when it is the portals' own
    /// (<see cref="MailConfiguration"/>, MAIL_PORTALS).
    /// </summary>
    private static readonly string[] _services = ["meet", "chat", "mail"];

    private const string MeetContainer = "onlyoffice-meet";
    private const string GateContainer = "onlyoffice-meet-gate";
    private const string GatePostgresContainer = "onlyoffice-meet-postgres";
    private const string RecorderContainer = "onlyoffice-meet-recorder";
    private const string TracksContainer = "onlyoffice-meet-tracks";
    private const string ChatContainer = "onlyoffice-chat";
    private const string ChatMigrateContainer = "onlyoffice-chat-migrate";
    private const string ChatPostgresContainer = "onlyoffice-chat-postgres";
    private const string KeysContainer = "onlyoffice-meet-chat-keys";

    /// <summary>The id the services know this stack's DocSpace by: a portal is this id and its tenant id.</summary>
    public const string DeploymentId = "d0c5ace0-0000-4000-8000-00000000d0c5";

    /// <summary>The DocSpace API the services read a person's session from, through the router.</summary>
    public static readonly string DocSpaceApi = $"http://{Constants.OpenRestyContainer}:{Constants.RestyPort}";

    private static readonly string _docSpaceApi = DocSpaceApi;

    private static readonly string _meetingUrl = $"https://localhost:{MeetHttpsPort}";

    // The names the services have in the Docker installation (meet.yml, chat.yml), so that its files (config/meet,
    // config/chat) serve here too.
    private const string MeetAlias = "meet-web";
    private const string GateAlias = "meet-gate";
    private const string TracksAlias = "meet-tracks";
    private const string ChatAlias = "chat-server";

    private const string RecordingsVolume = "onlyoffice-meet-recordings";
    private const string TracksVolume = "onlyoffice-meet-tracks";
    private const string TranscriptsVolume = "onlyoffice-meet-transcripts";
    private const string ModelsVolume = "onlyoffice-meet-models";

    private const string RecorderPassword = "devonlymeetrecorder";
    private const string TranscriberToken = "devonlymeettranscribertoken0123456789";

    private IResourceBuilder<ContainerResource>? _keys;

    private static string WebPlugins(string basePath) => Path.Combine(basePath, "Data", "Studio", "webplugins");

    /// <summary>Where the plugins are built and unpacked, on the disk of <see cref="WebPlugins"/>.</summary>
    private static string PluginsWork(string basePath) => Path.Combine(basePath, "Data", "apphost", "meet-chat", "plugins");

    /// <summary>The settings of the Docker installation, shared with this stack.</summary>
    private string DockerDir => Path.Combine(basePath, "buildtools", "install", "docker");

    /// <summary>
    /// A file of the Docker installation's meetings (buildtools/install/docker/config/meet). Stops the start when the
    /// buildtools checkout has none: Docker would mount an empty folder in its place, or refuse to start the container.
    /// </summary>
    private string MeetFile(string name)
    {
        var file = Path.Combine(DockerDir, "config", "meet", name);

        return File.Exists(file)
            ? file
            : throw new InvalidOperationException($"meet: there is no {file}. Switch buildtools to a branch that has it.");
    }

    /// <summary>Where the generated configuration of the services is written; mounted read-only into their containers.</summary>
    private string GeneratedDir => Directory.CreateDirectory(Path.Combine(basePath, "Data", "apphost", "meet-chat")).FullName;

    /// <summary>The folder a setting names, absolute, or null when the setting is missing or empty.</summary>
    private string? ConfiguredPath(string key) => ConfiguredPath(builder.Configuration, key, builder.AppHostDirectory);

    /// <summary>The folder a setting names, a relative one taken from <paramref name="from"/>, or null when it is missing or empty.</summary>
    public static string? ConfiguredPath(IConfiguration configuration, string key, string from) =>
        configuration[key] is { Length: > 0 } path ? Path.GetFullPath(path, from) : null;

    /// <summary>
    /// A switch with the values of <see cref="Constants.IsOn"/>; one that says neither on nor off gives
    /// <paramref name="byDefault"/>, with a warning.
    /// </summary>
    public static bool Switch(IConfiguration configuration, string key, bool byDefault)
    {
        if (Constants.IsOn(configuration, key))
        {
            return true;
        }

        switch (configuration[key]?.Trim().ToLowerInvariant())
        {
            case null or "":
                return byDefault;
            case "false" or "0" or "no" or "off":
                return false;
            default:
                Console.Error.WriteLine($"{key}: \"{configuration[key]}\" is neither true nor false, taken as {(byDefault ? "true" : "false")}");
                return byDefault;
        }
    }

    /// <summary>
    /// Whether a service (MEET, CHAT) runs. Never in a test run: its databases are on named volumes and its ports are
    /// fixed, so it would share them with a development stack next to it.
    /// </summary>
    public static bool Runs(IConfiguration configuration, string key, bool isIntegrationTest)
    {
        var on = Switch(configuration, key, byDefault: false);

        if (on && isIntegrationTest)
        {
            Console.WriteLine($"{key}: is on, but a test run does not start it");
        }

        return on && !isIntegrationTest;
    }

    /// <summary>The router's files of a service: its routes (server-*.conf) and what it adds to the router's maps.</summary>
    private static string[] RouterFiles(string basePath, string service)
    {
        var folder = Path.Combine(basePath, "buildtools", "install", "docker", "config", service, "router");

        return Directory.Exists(folder) ? [.. Directory.GetFiles(folder, "*.conf"), .. Directory.GetFiles(folder, "*.map")] : [];
    }

    /// <summary>
    /// Stops the start when the buildtools checkout is on a branch without the service: its containers would run with no
    /// route to them.
    /// </summary>
    public static void RequireRoutes(string basePath, string service)
    {
        var conf = Path.Combine(basePath, "buildtools", "config", "nginx", "onlyoffice.conf");

        if (RouterFiles(basePath, service).Length == 0
            || !File.Exists(conf)
            || !File.ReadLines(conf).Any(line => line.TrimStart().StartsWith("include /etc/nginx/includes/services/server-", StringComparison.Ordinal)))
        {
            throw new InvalidOperationException(
                $"{service}: the buildtools checkout has no routes for it (install/docker/config/{service}/router and the include of "
                + $"includes/services in config/nginx/onlyoffice.conf). Switch {Path.Combine(basePath, "buildtools")} to a branch that has them.");
        }
    }

    /// <summary>
    /// The image of a service, or null when it is built from the checkout <paramref name="pathKey"/> names:
    /// <paramref name="imageKey"/> first, then the checkout, then the tag buildtools/install/docker/.env pins.
    /// </summary>
    private string? ServiceImage(string service, string imageKey, string pathKey, string dockerfile)
    {
        if (builder.Configuration[imageKey] is { Length: > 0 } image)
        {
            Console.WriteLine($"{service}: image {image} ({imageKey})");
            return image;
        }

        if (ConfiguredPath(pathKey) is { } path)
        {
            if (!File.Exists(Path.Combine(path, dockerfile)))
            {
                throw new InvalidOperationException($"{service}: {pathKey} is {path}, but there is no {dockerfile} in it.");
            }

            Console.WriteLine($"{service}: built from the sources at {path} ({pathKey})");
            return null;
        }

        return PinnedImage(service, imageKey, $"{imageKey} or {pathKey}");
    }

    /// <summary>The image <paramref name="imageKey"/> names, or else the one buildtools/install/docker/.env pins.</summary>
    private string PinnedImage(string service, string imageKey, string settings)
    {
        if (builder.Configuration[imageKey] is { Length: > 0 } image)
        {
            return image;
        }

        var env = Path.Combine(DockerDir, ".env");
        var prefix = $"{imageKey}_NAME=";
        var pinned = File.Exists(env)
            ? File.ReadLines(env).Select(line => line.Trim()).FirstOrDefault(line => line.StartsWith(prefix, StringComparison.Ordinal))?[prefix.Length..]
            : null;

        if (string.IsNullOrEmpty(pinned))
        {
            throw new InvalidOperationException(
                $"{service}: no {prefix} in {env}. Switch buildtools to a branch that has it, or set {settings}.");
        }

        Console.WriteLine($"{service}: image {pinned} ({env})");
        return pinned;
    }

    /// <summary>
    /// The services' signing keys, made once into a volume: the gate's meeting and system keys (RSA) and the chat's
    /// session key (Ed25519), each readable only by the user its service runs as. Made by the openssl of the PostgreSQL
    /// image the service runs next to, so nothing is downloaded at the start.
    /// </summary>
    private IResourceBuilder<ContainerResource> Keys(IResourceBuilder<PostgresServerResource> postgres)
    {
        if (_keys is not null)
        {
            return _keys;
        }

        var image = postgres.Resource.Annotations.OfType<ContainerImageAnnotation>().Last();

        return _keys = builder.AddContainer(KeysContainer, image.Image, image.Tag ?? "latest")
            .WithImageRegistry(image.Registry)
            .WithVolume("onlyoffice-meet-chat-keys", "/keys")
            .WithVolume(RecordingsVolume, "/recordings")
            .WithVolume(TracksVolume, "/tracks")
            .WithVolume(TranscriptsVolume, "/transcripts")
            .WithEntrypoint("/bin/sh")
            .WithArgs("-c",
                "set -e; mkdir -p /keys/meet /keys/chat; " +
                "for k in login system; do [ -f /keys/meet/$k.key ] || openssl genpkey -algorithm RSA -pkeyopt rsa_keygen_bits:2048 -out /keys/meet/$k.key; " +
                "openssl pkey -in /keys/meet/$k.key -pubout -out /keys/meet/$k.pub; done; " +
                "[ -f /keys/chat/session.key ] || openssl genpkey -algorithm ED25519 -out /keys/chat/session.key; " +
                "openssl pkey -in /keys/chat/session.key -pubout -out /keys/chat/session.pub; " +
                // the gate's key for the names of rooms' meetings, and the token both the gate and the chat know for
                // the chat's control plane (the gate invites a room's people through the chat's bot)
                "[ -f /keys/meet/room-names.key ] || openssl rand -hex 32 | tr -d '\\n' > /keys/meet/room-names.key; " +
                "mkdir -p /keys/shared; [ -f /keys/shared/chat-admin.token ] || openssl rand -hex 32 | tr -d '\\n' > /keys/shared/chat-admin.token; " +
                "chown -R 1000:1000 /keys/meet; chown -R 65532:65532 /keys/chat; chmod 600 /keys/meet/*.key /keys/chat/*.key; " +
                "chmod 644 /keys/shared/chat-admin.token; " +
                $"printf '%s' {TranscriberToken} > /keys/shared/transcriber.token; " +
                "chown 1000:1000 /keys/shared/transcriber.token; chmod 600 /keys/shared/transcriber.token; " +
                // the recorder writes there and the gate deletes what it saved, both as 1000
                "chown 1000:1000 /recordings /tracks /transcripts");
    }

    /// <summary>
    /// The meeting service: one container of the Meet image runs the interface, the signalling server, the focus and
    /// the bridge (MEET_SERVICE=all), a second one the portal gate with its PostgreSQL. The published image is the
    /// default; MEET_IMAGE names another one (compose.yml of the repository builds meetings-web:local), MEET_PATH a
    /// checkout to build, which compiles the whole interface and the Rust services and takes a while the first time.
    /// Meetings are recorded on the server and saved into their rooms (MEET_RECORDING=false: into a file on the
    /// person's computer instead), and videos are transcribed in the meeting container (MEET_TRANSCRIPTS=false: not at
    /// all); the first transcript fetches the speech models, 2.5 GB, into a volume, and each needs 3 GB of free memory.
    /// </summary>
    public MeetChatConfiguration AddMeet(bool chat)
    {
        RequireRoutes(basePath, "meet");

        var containerfile = Path.Combine("resources", "web-image", "Containerfile");
        var image = ServiceImage("meet", "MEET_IMAGE", "MEET_PATH", containerfile);
        var recording = Switch(builder.Configuration, "MEET_RECORDING", byDefault: true);
        var transcripts = Switch(builder.Configuration, "MEET_TRANSCRIPTS", byDefault: true);

        var password = builder.AddParameter("onlyoffice-meet-postgres-password", "dev-only-meet-postgres", secret: true);
        // kept between runs, as the portals are: a portal keeps its tenant and its meetings
        var postgres = builder.AddPostgres(GatePostgresContainer, password: password)
            .WithDataVolume("onlyoffice-meet-postgres-data")
            .WithEnvironment("POSTGRES_DB", "gate");
        var owner = $"postgresql://postgres:dev-only-meet-postgres@{GatePostgresContainer}:5432/gate";

        var keys = Keys(postgres);

        // the gate builds the image (or takes the ready one), the meeting container then runs the same one
        var gate = Image(GateContainer, image, () => builder.AddDockerfile(GateContainer, ConfiguredPath("MEET_PATH")!, containerfile)
                .WithImage(MeetContainer).WithImageTag("dev"))
            .WaitFor(postgres)
            .WaitForCompletion(keys)
            .WithContainerNetworkAlias(GateAlias)
            .WithVolume("onlyoffice-meet-chat-keys", "/keys", isReadOnly: true)
            .WithVolume(RecordingsVolume, "/recordings")
            .WithVolume(TranscriptsVolume, "/transcripts")
            // the finished recordings, saved into the portal with the session of the person who started them
            .WithEnvironment("MEET_GATE_RECORDINGS_DIR", "/recordings")
            .WithEnvironment("MEET_SERVICE", "gate")
            .WithEnvironment("MEET_GATE_MIGRATE_DATABASE_URL", owner)
            .WithEnvironment("MEET_GATE_APP_PASSWORD", "dev-only-gate-app")
            .WithEnvironment("MEET_GATE_ADMIN_PASSWORD", "dev-only-gate-admin")
            .WithEnvironment("MEET_GATE_DATABASE_URL", $"postgresql://gate_app:dev-only-gate-app@{GatePostgresContainer}:5432/gate")
            // the control role: a portal of this stack registers itself on its first use
            .WithEnvironment("MEET_GATE_ADMIN_DATABASE_URL", $"postgresql://gate_admin:dev-only-gate-admin@{GatePostgresContainer}:5432/gate")
            .WithEnvironment("MEET_GATE_AUTO_PROVISION", "true")
            .WithEnvironment("MEET_GATE_DOCSPACE_API_BASE_URL", _docSpaceApi)
            .WithEnvironment("MEET_GATE_DOCSPACE_DEPLOYMENT_ID", DeploymentId)
            .WithEnvironment("MEET_GATE_SIGNING_KEY_ID", "dev-login-1")
            .WithEnvironment("MEET_GATE_SIGNING_KEY_FILE", "/keys/meet/login.key")
            .WithEnvironment("MEET_GATE_PUBLIC_KEYS", "dev-login-1=/keys/meet/login.pub")
            .WithEnvironment("MEET_GATE_SYSTEM_KEY_ID", "dev-system-1")
            .WithEnvironment("MEET_GATE_SYSTEM_KEY_FILE", "/keys/meet/system.key")
            .WithEnvironment("MEET_GATE_SYSTEM_PUBLIC_KEYS", "dev-system-1=/keys/meet/system.pub")
            .WithEnvironment("MEET_GATE_TOKEN_ISSUER", "meet-gate")
            .WithEnvironment("MEET_GATE_TOKEN_AUDIENCE", "meet")
            .WithEnvironment("MEET_GATE_MEETING_URL", _meetingUrl)
            // the portals are http://<alias>.docspace.localhost:8092 on a development stack; the gate knows one scheme,
            // so it sends a person who came through the router's HTTPS port to the http address too
            .WithEnvironment("MEET_GATE_PORTAL_SCHEME", "http")
            .WithEnvironment("MEET_GATE_SIGNAL_API_URL", $"http://{MeetContainer}:5280")
            .WithEnvironment("MEET_GATE_MUC_DOMAIN", "muc.meet.jitsi")
            // a room's and a file's own meeting, from the plugin meet; the invitations go through the chat's bot
            .WithEnvironment("MEET_GATE_ROOM_MEETINGS", "true")
            // a portal's meetings on its own host, /meet/<room>, as the chat is under /chat/
            .WithEnvironment("MEET_GATE_PORTAL_PATH", "true")
            // a room's meeting may let guests start it before the host: the meeting service below lets guests in
            .WithEnvironment("MEET_GATE_GUEST_START", "true")
            .WithEnvironment("MEET_GATE_ROOM_NAME_KEY_FILE", "/keys/meet/room-names.key");

        if (transcripts)
        {
            gate
                .WithEnvironment("MEET_GATE_TRANSCRIPTS_DIR", "/transcripts")
                .WithEnvironment("MEET_GATE_TRANSCRIBER_TOKEN_FILE", "/keys/shared/transcriber.token");
        }

        // the invitations go through the chat's bot: only when there is a chat
        if (chat)
        {
            gate
                .WithEnvironment("MEET_GATE_CHAT_ADMIN_URL", $"http://{ChatContainer}:8081")
                .WithEnvironment("MEET_GATE_CHAT_ADMIN_TOKEN_FILE", "/keys/shared/chat-admin.token")
                .WithEnvironment("MEET_GATE_CHAT_BOT_ID", "5f1e7d2a-6c3b-4e8a-9d0f-1b2c3d4e5f60")
                .WithEnvironment("MEET_GATE_CHAT_BOT_USERNAME", "meetings")
                .WithEnvironment("MEET_GATE_CHAT_BOT_NAME", "Meetings");
        }

        // The meeting host's part of the gate: the redirect to a portal's host and the token exchange of the sign-in
        // page (the gate's README, "A deployment that runs the gate").
        var config = Path.Combine(GeneratedDir, "custom-config.js");
        File.WriteAllText(config,
            $$"""
            /* global config */
            // Written by the DocSpace AppHost (MeetChatConfiguration): sign-in with the portal's session through the portal gate.
            if (location.host === 'localhost:{{MeetHttpsPort}}') {
                config.tokenAuthUrl = '{{_meetingUrl}}/gate/v1/authorize?room={room}&state={state}'
                    + '&code_challenge_method=S256&code_challenge={code_challenge}';
                config.tokenAuthInline = true;
                config.sso = {
                    tokenService: 'localhost:{{MeetHttpsPort}}/gate/v1',
                    clientId: 'meet'
                };
            }

            """
            // a portal's meetings under /meet/ on its own host, and the recorder's page: the Docker installation's own
            + File.ReadAllText(MeetFile("custom-config.js")));

        var certDir = DevCertificateGenerator.EnsureCertificate(basePath);
        var gateKeys = $"http://{GateContainer}:8101/gate/v1";

        var meet = Image(MeetContainer, image ?? $"{MeetContainer}:dev", null)
            // its image is the gate's, and the web server's routes name the gate: it resolves them at its start
            .WaitFor(gate)
            .WithContainerNetworkAlias(MeetAlias)
            .WithEnvironment("TZ", "UTC")
            .WithEnvironment("MEET_SERVICE", transcripts ? "all,transcriber" : "all")
            .WithEnvironment("PUBLIC_URL", _meetingUrl)
            .WithEnvironment("JVB_PORT", MeetMediaPort.ToString(CultureInfo.InvariantCulture))
            // the addresses the browser sends media to: this computer, by its loopback address and by its address in the
            // local network, since Firefox never offers media to a loopback address
            .WithEnvironment("JVB_ADVERTISE_IPS", MediaAddresses())
            .WithEnvironment("ENABLE_AUTH", "1")
            .WithEnvironment("AUTH_TYPE", "jwt")
            .WithEnvironment("JWT_APP_ID", "meet-gate")
            .WithEnvironment("JWT_ACCEPTED_ISSUERS", "meet-gate")
            .WithEnvironment("JWT_ACCEPTED_AUDIENCES", "meet")
            .WithEnvironment("JWT_ASAP_KEYSERVER", $"{gateKeys}/keys")
            // a token of one portal is refused in another's room: the tenant is the token's sub
            .WithEnvironment("JWT_ENABLE_DOMAIN_VERIFICATION", "true")
            .WithEnvironment("JICOFO_ENABLE_AUTH", "1")
            .WithEnvironment("PROSODY_RESERVATION_ENABLED", "true")
            .WithEnvironment("PROSODY_RESERVATION_REST_BASE_URL", $"{gateKeys}/reservations")
            .WithEnvironment("XMPP_CONFIGURATION", "reservations_enable_max_occupants = true,reservations_skip_breakout_rooms = true")
            // loads muc_max_occupants, which applies a portal's maximum; the ceiling for a portal without one
            .WithEnvironment("MAX_PARTICIPANTS", "500")
            .WithEnvironment("GLOBAL_MODULES", "muc_end_meeting")
            // a room's meeting card: who is in it (the gate asks /room); a room's admin joins as its moderator
            // with recording, cws_identity names the person who started one, whose portal session saves it
            .WithEnvironment("XMPP_MODULES", recording ? "muc_size,persistent_lobby,cws_identity" : "muc_size,persistent_lobby")
            // Guests: without a session of the portal a person joins under the name they give, and waits in the
            // meeting's lobby, which every meeting opens, until a moderator lets them in; a token of the portal's
            // people says lobby_bypass and goes straight in. A guest waits for the host to start the meeting, unless
            // it is a room's meeting that lets guests start it (MEET_GATE_GUEST_START).
            .WithEnvironment("ENABLE_GUESTS", "1")
            // moderator_succession: a meeting whose last moderator is gone (for the module's own delay) gets the portal's
            // person who has been in it longest as its moderator, never a guest
            // cws_tracks: each participant's own sound is sent to the tracks service while a recorder is in the meeting
            .WithEnvironment("XMPP_MUC_MODULES", "token_affiliation,token_lobby_autostart,token_lobby_bypass,moderator_succession"
                + (recording && transcripts ? ",cws_tracks" : ""))
            // the guests and the recorder have no token: the room check of a portal's tokens leaves their hosts alone
            .WithEnvironment("XMPP_MUC_CONFIGURATION", "token_verification_allowlist = { \"guest.meet.jitsi\"; \"hidden.meet.jitsi\" }")
            .WithEnvironment("GLOBAL_CONFIG", $"prosody_password_public_key_repo_url = \"{gateKeys}/system-keys\"")
            .WithBindMount(config, "/config/custom-config.js", isReadOnly: true)
            .WithBindMount(MeetFile("custom-interface_config.js"), "/config/custom-interface_config.js", isReadOnly: true)
            // the gate's routes on the meeting host, and the tenant of a portal's meetings
            .WithBindMount(MeetFile("custom-meet.conf"), "/config/nginx/custom-meet.conf", isReadOnly: true)
            .WithBindMount(Path.Combine(certDir, DevCertificateGenerator.CrtFileName), "/config/keys/cert.crt", isReadOnly: true)
            .WithBindMount(Path.Combine(certDir, DevCertificateGenerator.KeyFileName), "/config/keys/cert.key", isReadOnly: true)
            .WithContainerRuntimeArgs(
                "-p", $"127.0.0.1:{MeetHttpsPort}:8443",
                // on every interface: the address in the local network has to reach the bridge too
                "-p", $"{MeetMediaPort}:{MeetMediaPort}/udp");

        if (transcripts)
        {
            meet
                .WithVolume(ModelsVolume, "/models")
                .WithEnvironment("MEET_TRANSCRIBER_TOKEN", TranscriberToken);
        }

        if (recording)
        {
            AddRecorder(meet, keys, transcripts);
        }

        return this;
    }

    /// <summary>
    /// Recording on the server, as in meet-recorder.yml and meet-tracks.yml of the Docker installation: a browser that
    /// joins the meeting and writes an .mp4, which the gate saves into the meeting's room, and, for the names in a
    /// transcript, each participant's own sound. One meeting is recorded at a time.
    /// </summary>
    private void AddRecorder(IResourceBuilder<ContainerResource> meet, IResourceBuilder<ContainerResource> keys, bool transcripts)
    {
        meet
            .WithEnvironment("ENABLE_RECORDING", "true")
            // the recording into a file on the person's computer is then off
            .WithEnvironment("DISABLE_LOCAL_RECORDING", "true")
            .WithEnvironment("JIBRI_XMPP_PASSWORD", RecorderPassword)
            .WithEnvironment("JIBRI_RECORDER_PASSWORD", RecorderPassword)
            // it would empty the name cws_identity gives
            .WithEnvironment("PROSODY_ENABLE_RECORDING_METADATA", "0");

        var page = $"http://{MeetAlias}:8000";
        var recorder = Image(RecorderContainer, PinnedImage("meet recorder", "MEET_RECORDER_IMAGE", "MEET_RECORDER_IMAGE"), null)
            .WaitFor(meet)
            // its browser needs 2 GB of shared memory, the recorder does not start with less
            .WithContainerRuntimeArgs("--shm-size", "2gb")
            .WithEnvironment("TZ", "UTC")
            .WithEnvironment("DISPLAY", ":0")
            .WithEnvironment("ENABLE_RECORDING", "1")
            .WithEnvironment("XMPP_SERVER", MeetAlias)
            .WithEnvironment("JIBRI_XMPP_PASSWORD", RecorderPassword)
            .WithEnvironment("JIBRI_RECORDER_PASSWORD", RecorderPassword)
            // it opens the meetings inside the stack's network, at an address its browser takes for a secure one
            .WithEnvironment("PUBLIC_URL", page)
            .WithEnvironment("CHROMIUM_FLAGS", "--use-fake-ui-for-media-stream,--start-maximized,--kiosk,--enabled,"
                + $"--autoplay-policy=no-user-gesture-required,--unsafely-treat-insecure-origin-as-secure={page}")
            .WithEnvironment("JIBRI_RECORDING_DIR", "/recordings")
            .WithEnvironment("JIBRI_FINALIZE_RECORDING_SCRIPT_PATH", "/finalize.sh")
            .WithVolume(RecordingsVolume, "/recordings")
            .WithVolume(TracksVolume, "/tracks")
            .WithBindMount(MeetFile("recorder-finalize.sh"), "/finalize.sh", isReadOnly: true)
            .WithBindMount(MeetFile("recorder-tracks.py"), "/recorder-tracks.py", isReadOnly: true);

        if (!transcripts)
        {
            return;
        }

        recorder.WithEnvironment("MEET_TRANSCRIPTS", "true");
        // where the bridge sends each participant's sound
        meet.WithBindMount(MeetFile("custom-jicofo.conf"), "/config/custom-jicofo.conf", isReadOnly: true);

        Image(TracksContainer, PinnedImage("meet tracks", "MEET_TRACKS_IMAGE", "MEET_TRACKS_IMAGE"), null)
            .WaitForCompletion(keys)
            .WithContainerNetworkAlias(TracksAlias)
            .WithContainerRuntimeArgs("--memory", "512m")
            .WithEnvironment("TZ", "UTC")
            .WithEnvironment("JMR_DIRECTORY", "/tracks")
            .WithEnvironment("JMR_FORMAT", "mka")
            .WithEnvironment("JMR_FINALIZE_SCRIPT", "/tracks-done.sh")
            .WithEnvironment("JAVA_TOOL_OPTIONS", "-XX:MaxRAMPercentage=50")
            .WithVolume(TracksVolume, "/tracks")
            .WithBindMount(MeetFile("tracks-done.sh"), "/tracks-done.sh", isReadOnly: true);
    }

    /// <summary>
    /// The addresses the meeting's bridge offers for media: the loopback address, which Chrome and Safari use, and
    /// the computer's IPv4 address in its local network (the first interface that is up and has a gateway), which
    /// Firefox uses: it never sends media to a loopback address. The local one is read at the AppHost's start, so a
    /// change of network needs a restart.
    /// </summary>
    private static string MediaAddresses()
    {
        var local = NetworkInterface.GetAllNetworkInterfaces()
            .Where(n => n.OperationalStatus == OperationalStatus.Up
                && n.NetworkInterfaceType is NetworkInterfaceType.Ethernet or NetworkInterfaceType.Wireless80211)
            .Select(n => n.GetIPProperties())
            .Where(p => p.GatewayAddresses.Any(g => g.Address.AddressFamily == AddressFamily.InterNetwork))
            .SelectMany(p => p.UnicastAddresses)
            .Select(a => a.Address)
            .FirstOrDefault(a => a.AddressFamily == AddressFamily.InterNetwork && !IPAddress.IsLoopback(a));

        return local is null ? "127.0.0.1" : $"127.0.0.1,{local}";
    }

    /// <summary>A container of a named image (name:tag), or of the one <paramref name="build"/> makes.</summary>
    private IResourceBuilder<ContainerResource> Image(string name, string? image, Func<IResourceBuilder<ContainerResource>>? build)
    {
        if (image is null)
        {
            return build!();
        }

        return AddImage(builder, name, image);
    }

    /// <summary>A container of a named image: name:tag, name@sha256:digest or a name alone.</summary>
    public static IResourceBuilder<ContainerResource> AddImage(IDistributedApplicationBuilder builder, string name, string image)
    {
        if (image.Split("@sha256:") is [var repository, var digest])
        {
            return builder.AddContainer(name, repository).WithImageSHA256(digest);
        }

        var colon = image.LastIndexOf(':');
        return colon > 0 && !image[colon..].Contains('/')
            ? builder.AddContainer(name, image[..colon], image[(colon + 1)..])
            : builder.AddContainer(name, image);
    }

    /// <summary>
    /// The team chat: the Chat image (its server and web client) under /chat/ of every portal host, with its
    /// PostgreSQL; the schema is applied by a run of the same image. The published image is the
    /// default; CHAT_IMAGE names another one (`docker build -t onlyoffice-chat rust`), CHAT_PATH a checkout of the
    /// repository to build.
    /// </summary>
    public MeetChatConfiguration AddChat()
    {
        RequireRoutes(basePath, "chat");

        var image = ServiceImage("chat", "CHAT_IMAGE", "CHAT_PATH", Path.Combine("rust", "Dockerfile"));

        var password = builder.AddParameter("onlyoffice-chat-postgres-password", "dev-only-chat-postgres", secret: true);
        // kept between runs, as the portals are: a portal keeps its tenant, its members and their messages
        var postgres = builder.AddPostgres(ChatPostgresContainer, password: password)
            .WithDataVolume("onlyoffice-chat-postgres-data")
            .WithEnvironment("POSTGRES_DB", "chat");

        // the migration builds the image (or takes the ready one), the chat then runs the same one
        var migrate = Image(ChatMigrateContainer, image, () => builder.AddDockerfile(ChatMigrateContainer, Path.Combine(ConfiguredPath("CHAT_PATH")!, "rust"))
                .WithImage(ChatContainer).WithImageTag("dev"))
            .WaitFor(postgres)
            .WithArgs("migrate")
            .WithEnvironment("CHAT_MIGRATE_DATABASE_URL", $"postgresql://postgres:dev-only-chat-postgres@{ChatPostgresContainer}:5432/chat")
            .WithEnvironment("CHAT_APP_DATABASE_PASSWORD", "dev-only-chat-app")
            .WithEnvironment("CHAT_ADMIN_DATABASE_PASSWORD", "dev-only-chat-admin");

        Image(ChatContainer, image ?? $"{ChatContainer}:dev", null)
            .WaitForCompletion(migrate)
            .WaitForCompletion(Keys(postgres))
            .WithContainerNetworkAlias(ChatAlias)
            .WithVolume("onlyoffice-meet-chat-keys", "/keys", isReadOnly: true)
            .WithEnvironment("CHAT_LISTEN", "0.0.0.0:8080")
            .WithEnvironment("CHAT_DATABASE_URL", $"postgresql://chat_app:dev-only-chat-app@{ChatPostgresContainer}:5432/chat")
            .WithEnvironment("CHAT_SESSION_ISSUER", "docspace-dev-chat")
            .WithEnvironment("CHAT_SESSION_AUDIENCE", "onlyoffice-chat")
            .WithEnvironment("CHAT_SESSION_PUBLIC_KEY_FILE", "/keys/chat/session.pub")
            .WithEnvironment("CHAT_SESSION_PRIVATE_KEY_FILE", "/keys/chat/session.key")
            .WithEnvironment("CHAT_DOCSPACE_API_BASE_URL", _docSpaceApi)
            .WithEnvironment("CHAT_DOCSPACE_DEPLOYMENT_ID", DeploymentId)
            .WithEnvironment("CHAT_DOCSPACE_AUTO_PROVISION_MEMBERS", "true")
            // the control role: a portal of this stack gets a chat of its own on its first use
            .WithEnvironment("CHAT_DOCSPACE_AUTO_PROVISION_PORTALS", "true")
            .WithEnvironment("CHAT_ADMIN_DATABASE_URL", $"postgresql://chat_admin:dev-only-chat-admin@{ChatPostgresContainer}:5432/chat")
            // every portal host of the stack opens the socket
            .WithEnvironment("CHAT_WS_ALLOWED_ORIGINS", "*")
            .WithEnvironment("CHAT_WEB_BASE_PATH", "/chat/")
            // the control plane, private to the stack's network: the gate sends meeting invitations through it
            .WithEnvironment("CHAT_ADMIN_LISTEN", "0.0.0.0:8081")
            .WithEnvironment("CHAT_ADMIN_TOKEN_FILE", "/keys/shared/chat-admin.token")
            // attachments: uploaded from the device or saved from the portal's files, kept between runs
            .WithVolume("onlyoffice-chat-files", "/var/lib/onlyoffice-chat/files")
            .WithEnvironment("CHAT_FILES_DIR", "/var/lib/onlyoffice-chat/files")
            // as in chat.yml: the router's file of the chat (server-chat.conf) takes a body of the same size
            .WithEnvironment("CHAT_MAX_FILE_BYTES", "52428800");

        return this;
    }

    /// <summary>
    /// The routes of the services on every portal host, the Docker installation's own files: the services have the same
    /// names here. The router includes them (includes/services/ in buildtools/config/nginx/onlyoffice.conf) and reaches
    /// the services through its resolver, so it starts whether they are up yet or not.
    /// </summary>
    public void Route(IResourceBuilder<ContainerResource> openResty, IReadOnlyCollection<string> services)
    {
        foreach (var file in Enabled(services).SelectMany(service => RouterFiles(basePath, service)))
        {
            openResty.WithBindMount(file, $"/etc/nginx/includes/services/{Path.GetFileName(file)}", isReadOnly: true);
        }
    }

    /// <summary>The services that run, of those the portals have pages of; a name that is not one of them stops the start.</summary>
    private static IEnumerable<string> Enabled(IReadOnlyCollection<string> services) =>
        services.Except(_services).FirstOrDefault() is { } unknown
            ? throw new ArgumentException($"{unknown} is not a service of the portals", nameof(services))
            : _services.Where(services.Contains);

    /// <summary>
    /// Removes the plugins an earlier start has installed for a service that is off now, or, for mail, is a site of its
    /// own now: their pages would lead nowhere.
    /// </summary>
    public static void RemovePlugins(string basePath, IReadOnlyCollection<string> services)
    {
        foreach (var name in _services.Except(Enabled(services)))
        {
            try
            {
                if (MeetChatPlugins.Remove(WebPlugins(basePath), PluginsWork(basePath), name))
                {
                    Console.WriteLine($"{name}: has no page in the portals now, its plugin is removed");
                }
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                Console.Error.WriteLine($"{name}: has no page in the portals now, but its plugin was not removed: {e.Message}");
            }
        }
    }

    /// <summary>
    /// The sidebar pages: the plugins `meet`, `chat` and `mail` of the docspace-plugins repository, unpacked into the system
    /// plugins of the stack and switched on there, before the services start: they keep the list of plugins they read.
    /// The archive a checkout has built (`yarn install && yarn build` in the plugin's folder; PLUGINS_PATH, or the
    /// folder next to the stack's) goes first; without one the plugin is built in Docker from GitHub, at PLUGINS_REF.
    /// A file, an archive or a build that fails does not stop the start, and the plugin's copy of an earlier start stays.
    /// So does a plugin of the same name that the AppHost has not installed.
    /// </summary>
    public void InstallPlugins(IReadOnlyCollection<string> services)
    {
        var plugins = ConfiguredPath("PLUGINS_PATH") ?? Path.GetFullPath(Path.Combine(basePath, "..", "docspace-plugins"));
        var target = WebPlugins(basePath);

        foreach (var name in Enabled(services))
        {
            string? error;

            try
            {
                error = InstallPlugin(plugins, target, name);
            }
            // a file of the last build that is in use, a folder that cannot be written
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                error = e.Message;
            }

            if (error is not null)
            {
                var state = Directory.Exists(Path.Combine(target, name))
                    ? "the plugin is not updated, the copy installed earlier stays"
                    : "THE PLUGIN IS NOT INSTALLED";
                Console.Error.WriteLine(
                    $"{name}: {state} ({error}). Restart, or build it in {Path.Combine(plugins, name)} (yarn install && yarn build)");
            }
        }
    }

    /// <summary>Installs one plugin and says where it came from. Returns null, or why it was not installed.</summary>
    private string? InstallPlugin(string plugins, string target, string name)
    {
        var work = PluginsWork(basePath);

        // before the build: an interrupted start is put right even when there is nothing to install now
        MeetChatPlugins.Recover(target, work, name);

        if (MeetChatPlugins.IsForeign(target, name))
        {
            Console.Error.WriteLine(
                $"{name}: {Path.Combine(target, name)} was not installed by the AppHost and stays as it is. Delete it to get the plugin from the AppHost");
            return null;
        }

        var archive = Path.Combine(plugins, name, "dist", "plugin.zip");
        var source = archive;

        if (!File.Exists(archive))
        {
            archive = Path.Combine(work, name, "plugin.zip");
            var references = builder.Configuration["PLUGINS_REF"] is { Length: > 0 } set ? [set] : _defaultPluginsRefs;
            var (outcome, reference) = MeetChatPlugins.BuildFirst(references, candidate => BuildPlugin(name, candidate, Path.Combine(work, name)));
            source = $"docspace-plugins {reference} on GitHub";

            if (outcome != MeetChatPlugins.BuildOutcome.Built)
            {
                return outcome == MeetChatPlugins.BuildOutcome.NoPlugin ? $"there is no such plugin in {source}" : $"the build from {source} failed";
            }
        }

        if (MeetChatPlugins.Install(archive, target, work, name) is { } error)
        {
            return $"{source}: {error}";
        }

        Console.WriteLine($"{name}: plugin from {source}");
        return null;
    }

    /// <summary>Builds a plugin in Docker from GitHub into plugin.zip of <paramref name="output"/>.</summary>
    private MeetChatPlugins.BuildOutcome BuildPlugin(string name, string reference, string output)
    {
        var archive = Path.Combine(output, "plugin.zip");
        // the Dockerfile writes it instead of the archive when the ref has no such plugin
        var noPlugin = Path.Combine(output, "no-plugin");

        // the result of an earlier run must not pass for this one's
        Directory.CreateDirectory(output);
        File.Delete(archive);
        File.Delete(noPlugin);
        Console.WriteLine($"{name}: building the plugin from GitHub, docspace-plugins {reference} (about a minute the first time)");

        var start = new ProcessStartInfo("docker") { UseShellExecute = false };

        foreach (var argument in (string[])["buildx", "build", "--build-arg", $"PLUGINS_REF={reference}", "--build-arg", $"PLUGIN={name}",
            "--output", $"type=local,dest={output}", Path.Combine(builder.AppHostDirectory, "Dockerfiles", "plugins")])
        {
            start.ArgumentList.Add(argument);
        }

        try
        {
            var exitCode = MeetChatPlugins.Run(start, _pluginBuildLimit);

            if (exitCode is null)
            {
                Console.Error.WriteLine($"{name}: the build did not end in {_pluginBuildLimit.TotalMinutes} minutes and was stopped");
            }

            return exitCode != 0 ? MeetChatPlugins.BuildOutcome.Failed
                : File.Exists(archive) ? MeetChatPlugins.BuildOutcome.Built
                : File.Exists(noPlugin) ? MeetChatPlugins.BuildOutcome.NoPlugin
                : MeetChatPlugins.BuildOutcome.Failed;
        }
        // AggregateException: a process of the build that could not be stopped
        catch (Exception e) when (e is System.ComponentModel.Win32Exception or AggregateException)
        {
            Console.Error.WriteLine($"{name}: docker did not start or did not stop: {e.Message}");
            return MeetChatPlugins.BuildOutcome.Failed;
        }
    }
}
