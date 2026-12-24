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

using System.Diagnostics;
using System.IO.Compression;
using System.Net.NetworkInformation;
using System.Text.Json.Nodes;

namespace ASC.AppHost.Configuration;

/// <summary>
/// Meetings (MEET=true) and the team chat (CHAT=true) next to the portals of a development stack: ONLYOFFICE Meet (its
/// one image and its portal gate) and ONLYOFFICE Chat. Both run the published images the Docker installation uses
/// (buildtools/install/docker/.env), so no other repository is needed; MEET_PATH and CHAT_PATH build them from a
/// checkout of `onlyoffice-meet` and `onlyoffice-chat` instead. One service of each serves every portal of the stack, a portal's meetings and
/// chat are its own, and a portal registers itself in both on its first use. The router sends the services' routes
/// on every portal host to them, and the sidebar pages are the system plugins `meet` and `chat` of the
/// `docspace-plugins` repository, unpacked from their built archives or built from GitHub. For a computer of one's own only: the
/// passwords are fixed.
/// </summary>
public class MeetChatConfiguration(IDistributedApplicationBuilder builder, string basePath)
{
    /// <summary>The meeting host: the DocSpace development certificate covers localhost, so the frame needs no warning.</summary>
    public const int MeetHttpsPort = 9543;

    /// <summary>The media port of the meetings: neither the meeting stand's (10100) nor another stack's (10000).</summary>
    public const int MeetMediaPort = 10200;

    /// <summary>The branch of docspace-plugins with the plugins `meet` and `chat`, until they are in its develop.</summary>
    private const string DefaultPluginsRef = "feature/meet-chat";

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
    private const string DeploymentId = "d0c5ace0-0000-4000-8000-00000000d0c5";

    /// <summary>The DocSpace API the services read a person's session from, through the router.</summary>
    private static readonly string DocSpaceApi = $"http://{Constants.OpenRestyContainer}:{Constants.RestyPort}";

    private static readonly string MeetingUrl = $"https://localhost:{MeetHttpsPort}";

    // The names the services have in the Docker installation (meet.yml), so that its files (config/meet) serve here too.
    private const string MeetAlias = "meet-web";
    private const string GateAlias = "meet-gate";
    private const string TracksAlias = "meet-tracks";

    private const string RecordingsVolume = "onlyoffice-meet-recordings";
    private const string TracksVolume = "onlyoffice-meet-tracks";
    private const string TranscriptsVolume = "onlyoffice-meet-transcripts";
    private const string ModelsVolume = "onlyoffice-meet-models";

    private const string RecorderPassword = "devonlymeetrecorder";
    private const string TranscriberToken = "devonlymeettranscribertoken0123456789";

    private IResourceBuilder<ContainerResource>? _keys;

    /// <summary>The settings of the Docker installation, shared with this stack.</summary>
    private string DockerDir => Path.Combine(basePath, "buildtools", "install", "docker");

    /// <summary>A file of the Docker installation's meetings (buildtools/install/docker/config/meet).</summary>
    private string MeetFile(params string[] path) => Path.Combine([DockerDir, "config", "meet", .. path]);

    /// <summary>Where the generated configuration of the services is written; mounted read-only into their containers.</summary>
    private string GeneratedDir => Directory.CreateDirectory(Path.Combine(basePath, "Data", "apphost", "meet-chat")).FullName;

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

        if (builder.Configuration[pathKey] is { Length: > 0 } path)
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
    /// session key (Ed25519), each readable only by the user its service runs as.
    /// </summary>
    private IResourceBuilder<ContainerResource> Keys()
    {
        return _keys ??= builder.AddContainer(KeysContainer, "alpine", "3.22")
            .WithVolume("onlyoffice-meet-chat-keys", "/keys")
            .WithVolume(RecordingsVolume, "/recordings")
            .WithVolume(TracksVolume, "/tracks")
            .WithVolume(TranscriptsVolume, "/transcripts")
            .WithEntrypoint("/bin/sh")
            .WithArgs("-c",
                "set -e; apk add --no-cache openssl >/dev/null; mkdir -p /keys/meet /keys/chat; " +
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
        var containerfile = Path.Combine("resources", "web-image", "Containerfile");
        var image = ServiceImage("meet", "MEET_IMAGE", "MEET_PATH", containerfile);
        var recording = builder.Configuration.GetValue("MEET_RECORDING", true);
        var transcripts = builder.Configuration.GetValue("MEET_TRANSCRIPTS", true);

        var password = builder.AddParameter("onlyoffice-meet-postgres-password", "dev-only-meet-postgres", secret: true);
        // kept between runs, as the portals are: a portal keeps its tenant and its meetings
        var postgres = builder.AddPostgres(GatePostgresContainer, password: password)
            .WithDataVolume("onlyoffice-meet-postgres-data")
            .WithEnvironment("POSTGRES_DB", "gate");
        var owner = $"postgresql://postgres:dev-only-meet-postgres@{GatePostgresContainer}:5432/gate";

        // the gate builds the image (or takes the ready one), the meeting container then runs the same one
        var gate = Image(GateContainer, image, () => builder.AddDockerfile(GateContainer, builder.Configuration["MEET_PATH"]!, containerfile)
                .WithImage(MeetContainer).WithImageTag("dev"))
            .WaitFor(postgres)
            .WaitForCompletion(Keys())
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
            .WithEnvironment("MEET_GATE_DOCSPACE_API_BASE_URL", DocSpaceApi)
            .WithEnvironment("MEET_GATE_DOCSPACE_DEPLOYMENT_ID", DeploymentId)
            .WithEnvironment("MEET_GATE_SIGNING_KEY_ID", "dev-login-1")
            .WithEnvironment("MEET_GATE_SIGNING_KEY_FILE", "/keys/meet/login.key")
            .WithEnvironment("MEET_GATE_PUBLIC_KEYS", "dev-login-1=/keys/meet/login.pub")
            .WithEnvironment("MEET_GATE_SYSTEM_KEY_ID", "dev-system-1")
            .WithEnvironment("MEET_GATE_SYSTEM_KEY_FILE", "/keys/meet/system.key")
            .WithEnvironment("MEET_GATE_SYSTEM_PUBLIC_KEYS", "dev-system-1=/keys/meet/system.pub")
            .WithEnvironment("MEET_GATE_TOKEN_ISSUER", "meet-gate")
            .WithEnvironment("MEET_GATE_TOKEN_AUDIENCE", "meet")
            .WithEnvironment("MEET_GATE_MEETING_URL", MeetingUrl)
            // the portals are http://<alias>.docspace.localhost:8092 on a development stack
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
                config.tokenAuthUrl = '{{MeetingUrl}}/gate/v1/authorize?room={room}&state={state}'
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

        // The portal's meetings page has a header of its own, with the meeting's name: no watermark in the corner, whose
        // link would leave the portal for the product's site.
        var interfaceConfig = Path.Combine(GeneratedDir, "custom-interface_config.js");
        File.WriteAllText(interfaceConfig,
            """
            /* global interfaceConfig */
            // Written by the DocSpace AppHost (MeetChatConfiguration).
            interfaceConfig.SHOW_JITSI_WATERMARK = false;

            """);

        var meetConf = Path.Combine(GeneratedDir, "custom-meet.conf");
        File.WriteAllText(meetConf,
            $"""
            # Written by the DocSpace AppHost (MeetChatConfiguration): the gate's routes on the meeting host.
            location = /gate/v1/authorize {"{"}
                proxy_pass http://{GateContainer}:8100;
                proxy_set_header Host $http_host;
            {"}"}
            location = /gate/v1/token {"{"}
                proxy_pass http://{GateContainer}:8100;
                proxy_set_header Host $http_host;
            {"}"}
            # the portal a meeting page in a portal's frame may talk to
            location = /gate/v1/embedder {"{"}
                proxy_pass http://{GateContainer}:8100;
                proxy_set_header Host $http_host;
            {"}"}
            # a portal's meetings on its own host (/meet/): the gate names the tenant of the host the router forwarded
            location = /_meet/host-tenant {"{"}
                internal;
                proxy_pass http://{GateContainer}:8100/gate/v1/host-tenant;
                proxy_pass_request_body off;
                proxy_set_header Content-Length "";
            {"}"}
            include /defaults/meet-portal-path.conf;

            """);

        var certDir = DevCertificateGenerator.EnsureCertificate(basePath);
        var gateKeys = $"http://{GateContainer}:8101/gate/v1";

        var meet = Image(MeetContainer, image ?? $"{MeetContainer}:dev", null)
            // its image is the gate's, and the web server's routes name the gate: it resolves them at its start
            .WaitFor(gate)
            .WithContainerNetworkAlias(MeetAlias)
            .WithEnvironment("TZ", "UTC")
            .WithEnvironment("MEET_SERVICE", transcripts ? "all,transcriber" : "all")
            .WithEnvironment("PUBLIC_URL", MeetingUrl)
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
            // people says lobby_bypass and goes straight in. A guest cannot start a meeting: they wait for its host.
            .WithEnvironment("ENABLE_GUESTS", "1")
            // moderator_succession: a meeting whose last moderator is gone for 10 seconds gets the portal's person
            // who has been in it longest as its moderator, never a guest
            // cws_tracks: each participant's own sound is sent to the tracks service while a recorder is in the meeting
            .WithEnvironment("XMPP_MUC_MODULES", "token_affiliation,token_lobby_autostart,token_lobby_bypass,moderator_succession"
                + (recording && transcripts ? ",cws_tracks" : ""))
            // the guests and the recorder have no token: the room check of a portal's tokens leaves their hosts alone
            .WithEnvironment("XMPP_MUC_CONFIGURATION", "token_verification_allowlist = { \"guest.meet.jitsi\"; \"hidden.meet.jitsi\" }")
            .WithEnvironment("GLOBAL_CONFIG", $"prosody_password_public_key_repo_url = \"{gateKeys}/system-keys\"")
            .WithBindMount(config, "/config/custom-config.js", isReadOnly: true)
            .WithBindMount(interfaceConfig, "/config/custom-interface_config.js", isReadOnly: true)
            .WithBindMount(meetConf, "/config/nginx/custom-meet.conf", isReadOnly: true)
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
            AddRecorder(meet, transcripts);
        }

        return this;
    }

    /// <summary>
    /// Recording on the server, as in meet-recorder.yml and meet-tracks.yml of the Docker installation: a browser that
    /// joins the meeting and writes an .mp4, which the gate saves into the meeting's room, and, for the names in a
    /// transcript, each participant's own sound. One meeting is recorded at a time.
    /// </summary>
    private void AddRecorder(IResourceBuilder<ContainerResource> meet, bool transcripts)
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
            .WaitForCompletion(Keys())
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
        var image = ServiceImage("chat", "CHAT_IMAGE", "CHAT_PATH", Path.Combine("rust", "Dockerfile"));

        var password = builder.AddParameter("onlyoffice-chat-postgres-password", "dev-only-chat-postgres", secret: true);
        // kept between runs, as the portals are: a portal keeps its tenant, its members and their messages
        var postgres = builder.AddPostgres(ChatPostgresContainer, password: password)
            .WithDataVolume("onlyoffice-chat-postgres-data")
            .WithEnvironment("POSTGRES_DB", "chat");

        // the migration builds the image (or takes the ready one), the chat then runs the same one
        var migrate = Image(ChatMigrateContainer, image, () => builder.AddDockerfile(ChatMigrateContainer, Path.Combine(builder.Configuration["CHAT_PATH"]!, "rust"))
                .WithImage(ChatContainer).WithImageTag("dev"))
            .WaitFor(postgres)
            .WithArgs("migrate")
            .WithEnvironment("CHAT_MIGRATE_DATABASE_URL", $"postgresql://postgres:dev-only-chat-postgres@{ChatPostgresContainer}:5432/chat")
            .WithEnvironment("CHAT_APP_DATABASE_PASSWORD", "dev-only-chat-app")
            .WithEnvironment("CHAT_ADMIN_DATABASE_PASSWORD", "dev-only-chat-admin");

        Image(ChatContainer, image ?? $"{ChatContainer}:dev", null)
            .WaitForCompletion(migrate)
            .WaitForCompletion(Keys())
            .WithVolume("onlyoffice-meet-chat-keys", "/keys", isReadOnly: true)
            .WithEnvironment("CHAT_LISTEN", "0.0.0.0:8080")
            .WithEnvironment("CHAT_DATABASE_URL", $"postgresql://chat_app:dev-only-chat-app@{ChatPostgresContainer}:5432/chat")
            .WithEnvironment("CHAT_SESSION_ISSUER", "docspace-dev-chat")
            .WithEnvironment("CHAT_SESSION_AUDIENCE", "onlyoffice-chat")
            .WithEnvironment("CHAT_SESSION_PUBLIC_KEY_FILE", "/keys/chat/session.pub")
            .WithEnvironment("CHAT_SESSION_PRIVATE_KEY_FILE", "/keys/chat/session.key")
            .WithEnvironment("CHAT_DOCSPACE_API_BASE_URL", DocSpaceApi)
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
            .WithEnvironment("CHAT_FILES_DIR", "/var/lib/onlyoffice-chat/files");

        return this;
    }

    /// <summary>
    /// The routes of the services on every portal host, as a file the router's server block includes
    /// (includes/services/server-*.conf in buildtools/config/nginx/onlyoffice.conf). The services are reached by their
    /// container names through the router's resolver, so the router starts whether they are up yet or not; the
    /// server block's own headers already carry the portal's host and scheme (X-Forwarded-Host, X-Forwarded-Proto)
    /// and the WebSocket upgrade.
    /// </summary>
    public void Route(IResourceBuilder<ContainerResource> openResty, bool meet, bool chat)
    {
        var routes = new StringBuilder("# Written by the DocSpace AppHost (MeetChatConfiguration).\n");

        if (meet)
        {
            // the Docker installation's own routes: the services have the same names here
            routes.Append(File.ReadAllText(MeetFile("router", "server-meet.conf"))).Append('\n');
        }

        if (chat)
        {
            routes.Append(
                $$"""
                # the team chat: its web client, API and socket under /chat/
                location = /chat {
                    # relative: a scheme or a port in front of the router stays the browser's
                    absolute_redirect off;
                    return 301 /chat/;
                }
                location ^~ /chat/ {
                    set $chat_service http://{{ChatContainer}}:8080;
                    rewrite ^/chat(/.*)$ $1 break;
                    # an attachment up to the chat's own limit (CHAT_MAX_FILE_BYTES, 50 MiB)
                    client_max_body_size 50m;
                    proxy_pass $chat_service;
                    proxy_read_timeout 1h;
                }

                """);
        }

        if (meet)
        {
            // The portal's pages may let a frame of their own host use the camera: the meeting under /meet/, framed by
            // the plugin's page (the router's Permissions-Policy, map $permissions_policy in onlyoffice.conf).
            var policy = Path.Combine(GeneratedDir, "permissions-policy-meet.map");
            File.WriteAllText(policy,
                "# Written by the DocSpace AppHost (MeetChatConfiguration): the meeting under /meet/ needs the camera.\n"
                + "~. \"autoplay=(), geolocation=(), camera=(self), interest-cohort=()\";\n");
            openResty.WithBindMount(policy, "/etc/nginx/includes/services/permissions-policy-meet.map", isReadOnly: true);

            // The meeting's own server says how long its files keep: its bundles carry the build's version (?v=) and
            // are kept for a year, everything else under /meet/ is revalidated. The router's year-long caching of .js
            // and .css would keep unversioned files after an update (map $cache_control in onlyoffice.conf; an empty
            // value adds no header).
            var cache = Path.Combine(GeneratedDir, "cache-control-meet.map");
            File.WriteAllText(cache,
                "# Written by the DocSpace AppHost (MeetChatConfiguration): the meeting's server decides for its bundles.\n"
                + "~^/meet/[^?]*\\?(.*&)?v= \"\";\n"
                + "~^/meet/ \"no-cache, no-transform\";\n");
            openResty.WithBindMount(cache, "/etc/nginx/includes/services/cache-control-meet.map", isReadOnly: true);
        }

        var file = Path.Combine(GeneratedDir, "server-meet-chat.conf");
        File.WriteAllText(file, routes.ToString());
        openResty.WithBindMount(file, "/etc/nginx/includes/services/server-meet-chat.conf", isReadOnly: true);
    }

    /// <summary>
    /// The sidebar pages: the plugins `meet` and `chat` of the docspace-plugins repository, unpacked into the system
    /// plugins of the stack and switched on there, before the services start: they keep the list of plugins they read.
    /// The archive a checkout has built (`yarn install && yarn build` in the plugin's folder; PLUGINS_PATH, or the
    /// folder next to the stack's) goes first; without one the plugin is built in Docker from GitHub, at PLUGINS_REF.
    /// </summary>
    public void InstallPlugins(params string[] names)
    {
        var plugins = builder.Configuration["PLUGINS_PATH"] ?? Path.GetFullPath(Path.Combine(basePath, "..", "docspace-plugins"));
        var target = Path.Combine(basePath, "Data", "Studio", "webplugins");

        foreach (var name in names)
        {
            var archive = Path.Combine(plugins, name, "dist", "plugin.zip");

            if (File.Exists(archive))
            {
                Console.WriteLine($"{name}: plugin {archive}");
            }
            else if (BuildPlugin(name) is { } built)
            {
                archive = built;
            }
            else
            {
                Console.Error.WriteLine(
                    $"{name}: THE PLUGIN IS NOT INSTALLED, see the docker build above. Restart, or build it in {Path.Combine(plugins, name)} (yarn install && yarn build)");
                continue;
            }

            var folder = Path.Combine(target, name);

            if (Directory.Exists(folder))
            {
                Directory.Delete(folder, recursive: true);
            }

            ZipFile.ExtractToDirectory(archive, folder);

            var manifestPath = Path.Combine(folder, "config.json");
            var manifest = JsonNode.Parse(File.ReadAllText(manifestPath))!.AsObject();
            manifest["enabled"] = true;
            File.WriteAllText(manifestPath, manifest.ToJsonString(new System.Text.Json.JsonSerializerOptions { WriteIndented = true }));
        }
    }

    /// <summary>The archive of a plugin built in Docker from GitHub, or null when the build failed.</summary>
    private string? BuildPlugin(string name)
    {
        var reference = builder.Configuration["PLUGINS_REF"] is { Length: > 0 } set ? set : DefaultPluginsRef;
        var output = Path.Combine(GeneratedDir, "plugins", name);
        var archive = Path.Combine(output, "plugin.zip");

        // an archive of an earlier run must not pass for this one's
        Directory.CreateDirectory(output);
        File.Delete(archive);
        Console.WriteLine($"{name}: building the plugin from GitHub, docspace-plugins {reference} (about a minute the first time)");

        var start = new ProcessStartInfo("docker") { UseShellExecute = false };

        foreach (var argument in (string[])["buildx", "build", "--build-arg", $"PLUGINS_REF={reference}", "--build-arg", $"PLUGIN={name}",
            "--output", $"type=local,dest={output}", Path.Combine(builder.AppHostDirectory, "Dockerfiles", "plugins")])
        {
            start.ArgumentList.Add(argument);
        }

        try
        {
            using var process = Process.Start(start)!;
            process.WaitForExit();

            return process.ExitCode == 0 && File.Exists(archive) ? archive : null;
        }
        catch (System.ComponentModel.Win32Exception e)
        {
            Console.Error.WriteLine($"{name}: docker did not start: {e.Message}");
            return null;
        }
    }
}
