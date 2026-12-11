# Design

## Context

See proposal.md for the why. The design builds on these requirements:
- `plugins` "Installation-wide plugins": the installation-wide plugin already wins its name over a portal plugin.
- `plugins` "Stored state of a plugin": one state row per name, encrypted `settings`.
- `plugins` "Plugin name and uniqueness": `name` is the storage folder; `pluginName` is the global JavaScript
  object the client registers.
- `plugins` "Plugin files served to the browser": files are served from the `webplugins` storage module.
- `plugins` "Plugins in backup and restore": a portal backup carries the `webplugins` module.
- `portal-settings` "Configuring the Content Security Policy": `configureCsp` stores the portal domains and
  caches the header the proxy serves.
- `portal-settings` "Domains of the Content Security Policy": the address check that personal `cspDomains`
  narrow further.
- `portal-settings` "Reading the Content Security Policy": `getCspSettings`, which the proxy asks when it has no
  cached header.
- `webhooks-and-api-keys` "Developer Tools access rule": `limitedAccessForUsers`, which refuses `createApiKey` and
  `updateApiKey` to members other than the owner and DocSpace admins.

The web client loads exactly what `getWebPlugins` returns and keys every plugin by `name` and `pluginName`,
so one page must never see two plugins with the same `name` or `pluginName`.

## Goals / Non-Goals

**Goals:**
- A third level below installation-wide and portal plugins, with the same rule that already holds between the
  two: a name belongs to the higher level.
- A personal plugin cannot change the portal state, the portal Content Security Policy or the socket events of
  the portal. Its changes do write the portal's audit events, as a portal plugin's do.
- The administrators of a portal see what its members installed and can switch a member's plugin off or delete
  it; limiting developer tools to administrators stops the uploads, switch-ons and settings changes of the other
  members.
- No schema change, no migration.

**Non-Goals:**
- A "promote to portal" action, or a download of a member's plugin code by an administrator.
- Cleaning up the plugins of a deleted user, charging them to the user's quota.
- Switching between a personal copy and a portal plugin without a page reload.

## Decisions

### One switch: the installation's

The installation key `plugins:personal` (on unless set, off while the storage configuration has no module for
personal plugins) decides whether personal plugins exist, together with the caller's role: a guest never has
them. `getPortalSettings` reports the key as `plugins.personal`. A portal has no setting of its own; the portal
switch of earlier builds of this branch was dropped from the product. Off hides the personal plugins
of all members at once: they are neither listed nor loaded, their domains leave the member headers, and the
calls with `personal=true` answer 403. Files and states stay, so the services started with the key on again
bring them back.

There is no state "blocked by the administrator" for one plugin: a member would get round it by uploading the
plugin under another name. The administrator's levers are the developer tools limit below, a member's plugin
switched off or deleted, and the member's account itself.

### Developer tools limit personal plugins

While `limitedAccessForUsers` (`setTenantDevToolsAccessSettings`) is on, a personal upload, a re-upload
included, answers 403 to a caller who is neither the owner nor a DocSpace admin, the way `createApiKey` refuses
a new key: a personal plugin runs the member's own code in the portal pages. As with API keys, what exists
stays: the member's personal plugins are still listed and loaded, and the member can switch them off, keeping
the settings, and delete them, but cannot switch one on again or change its settings. An API key goes further:
under the limit the member can list and delete it but not change it at all, not even switch it off. So the limit takes away no plugin a member relies on,
though a plugin that saves its own settings cannot save them while the limit lasts; an administrator who wants one gone uses
`setMemberWebPlugin` or `deleteMemberWebPlugin`. The check is part of the personal upload demand, which the
controller runs before it reads the form and the manager runs again, so no upload path skips it. Portal uploads
need the portal-settings right anyway. `plugins.personal` does not reflect the limit; a client reads it from
`limitedAccessDevToolsForUsers` of `getPortalSettings`.

### Storage: a module of its own

Personal files go to the storage module `personalwebplugins`, under `<userId>/<name>/`, with the manifest as
`config.json`. The module is declared in `storage.json` with a private ACL, so a cloud storage keeps the files
private, and a restore or a transfer, which saves with the module's default ACL, keeps them private as well.
The portal scan of `webplugins` no longer passes personal files at all. The storage handler of the module
serves a path only to the signed-in user whose id is its first segment.

Alternatives: a `.personal` folder inside `webplugins` (the first builds of this branch: the module ACL of
`webplugins` is public-read, so a restore to a cloud storage made the files public, and the handler had to tell
personal paths apart by name); the user's documents (mixes code with documents); browser storage (bound to one
device).

### State: the member's own settings row

The state of personal plugins is the same settings object as the portal's, saved for the user. The `settings`
encryption, the row removal for "off and empty", and the settings a re-upload keeps behave the same way. An
administrator's switch-off writes the member's row and keeps the member's settings.

### Manifest fields the server owns

A portal or personal upload stores the manifest with the server's `createBy` and `createOn` and without
`enabled`, `settings` and `cssUrl`, and every read of the storage drops them again for a portal or personal
plugin, so a manifest stored by an earlier upload applies none of them either: the state lives in the settings
rows, and `cssUrl` is derived on every read from a shipped `plugin.css`. An installation-wide plugin keeps the
three fields, so its manifest stays the default state of the other portals (P1 stays open for it).

Every level, the installation-wide one included, keeps `homePage` only as an absolute http or https address and
`image` only as a plain relative path inside the package (no query, fragment, colon, `%` escape, control character or
empty, `.` or `..` segment), on upload and on every read: a member's manifest now reaches
an administrator's list, and a client renders both fields as a link and an image source. The read is the same
`PrepareStoredPlugin` for every list, so a manifest stored before the rule is covered too.

### Order of the checks

For a personal upload the controller checks the plugin switches, the personal switch, the guest rule and the
developer tools limit before it reads the form, and the manager repeats them before it looks at `system`. A
guest, or a member the developer tools limit refuses, who sends `personal=true&system=true` gets 403; any other
member gets 400 "Changes to system plugins are prohibited".

### Shadowing is computed at read time

`getWebPlugins` builds installation-wide → portal → personal and drops a personal plugin whose `name` or
`pluginName` is already in the list. Nothing is stored for the shadow, so deleting the portal plugin brings
the personal copy back with its own state. A portal upload never looks at personal copies, so a member cannot
block an administrator.

Alternatives:
- Personal wins: an administrator could not impose a version or switch a plugin off.
- Block the portal upload: members would block the administrator.
- Delete the personal copies on a portal upload: settings are lost, and the copy may be another plugin with
  the same name.

### The personal plugins of members for an administrator

`getMembersWebPlugins` finds the members holding personal plugins by listing the `config.json` files of the
`personalwebplugins` module and taking the member from the first segment of each path (object storage has no
folders to list). The members found stay in the memory cache for an hour, under a key of the portal, and every
personal upload and delete drops that entry together with the member's manifest cache, so a listing of the
storage is not repeated on every call. A restore writes the storage without this reset, so the members it brings
reach the list when the entry expires. A read that is listing the storage while a member's first upload runs
stores the members from before it until the entry expires, since the reset does not stop a fill in progress; the
per-member manifest cache had the same window. Another server drops its entry when the backplane delivers the
reset. Each member's plugins come from the per-member manifest cache; the list is ordered by `name`, then by the
member's id, cut to the page of `startIndex` and `count`, and only the settings rows
of the members on the page are read; `total` counts the plugins of all the members. Each entry carries the member whose folder holds it as
`createBy`, whatever the manifest says, so a restore that gives the member a new id or a deleted member keeps an
address `setMemberWebPlugin` and `deleteMemberWebPlugin` accept. It carries the member's `enabled`, and never the
member's `settings`, which may hold the member's own keys. `setMemberWebPlugin` writes the member's settings row, keeping
the member's settings; `deleteMemberWebPlugin` deletes the folder and the state. Both send
`s:change-personal-web-plugin` to the member's private room and write an audit event with the member as the
target. The list includes the plugins of deleted members, so an administrator can remove them. An administrator
manages every member's plugins, the owner's and other DocSpace admins' included: switching off or deleting a
plugin is the lever against a harmful one, and the audit trail records who did it. The member's clients get that
event, and the clients of the owner and DocSpace admins that joined the room `members-webplugins` get
`s:change-members-web-plugin` with the member's id, so an open list of members' plugins follows every change.

### Personal domains: checked as hosts, kept out of frame-ancestors

Every entry of a personal `cspDomains`, trimmed, has to be an http, https, ws or wss host, with an optional
`*.` wildcard below a name of two labels or more, besides passing the address check of `configureCsp`; the
whole value is at most 15360 characters. A bare scheme (`https:`), a lone `*`, a wildcard over a top-level
domain and a keyword are refused with 400, since each would open the member's pages to any site. The domains go
into every directive the member's header sets, `default-src` and `frame-ancestors` excepted: a plugin that shows
another site in a frame does not need that site to frame the portal.

### Personal CSP: a header per session, under a key the proxy derives itself

The portal CSP header is cached per host (`csp:{host}`) and read by the proxy for everyone, so the personal
domains cannot go there. A member's header (portal domains plus their personal ones) is cached for a day under
`csp:{host}:personal:{generation}:{hash}`, where `hash` is the SHA-256 of the session cookie `asc_auth_key` of
the request, as the proxy receives it once percent-decoded. The proxy computes the same key itself from the
session cookie of the page request, so a cookie set from a neighbouring site can point a browser at no header but
its own session's.

- `asc_personal_csp` is only a hint that the session has personal domains: `1`, HttpOnly, `SameSite=Lax`, a year,
  `Secure` over HTTPS. `getWebPlugins` without `personal`, and the personal POST, PUT and DELETE, set it while the
  member has enabled, unshadowed personal domains whose header stays within `csp:default:maxSize`, and delete it
  otherwise. A page request without it keeps the portal path, so a member without personal domains never costs
  the proxy more than before.
- The calls that set the hint write the session's header when it changed. When the request carries no session
  cookie (a script signed in with a token), nothing is cached; when it also carries an `Authorization` header,
  the session cookie may not be what signed it in, so nothing is cached either.
- On a miss the proxy asks `getCspSettings`, which adds the caller's personal domains to `header`, skips 304, and
  caches the header it answers for the session, so the next page of that session needs no API call.
- The generation, a random value per host key at `csp:{host}:personal`, replaces dropping entries one by one. A
  change that can alter a member header starts a new one on every host of the portal (its domains, its alias, the
  request host, and the hosts a member header was written under in the last day, at most 64, the oldest evicted
  with a warning about once an hour per portal): a personal upload, switch or deletion that changes the domains of the caller's header, a
  portal plugin upload, deletion or refresh that reloaded it (it can shadow a personal one), an administrator's
  switch or deletion of a member's plugin with domains, and a save of the portal policy, which every member header
  repeats. A personal change that moves no domain starts none, so it costs the other members nothing.
  A personal call that cannot read the caller's domains before or after its change counts them as changed and
  starts one.
  The headers under the old generation are no longer found and expire within a day. A re-cache of a missing
  portal header writes the same domains and starts none.
- When the header would pass `csp:default:maxSize`, the calls that set the hint cache nothing, and
  `getCspSettings` answers and caches the portal header for the session. A personal POST, and a personal PUT with
  `enabled` true, that add domains then answer 403 "CSP header size exceeds maximum allowed size of N bytes."
  before the change is saved, as the portal path does (bug 85956), so the plugin is neither installed nor switched
  on, and leave the hint as it was. When the domains
  before the call could not be read, nothing counts as added: the call refuses nothing and sets or deletes the
  hint by the domains after it. When those after it could not be read, the call starts a new generation, refuses
  nothing and leaves the hint. A header that another change pushed over the limit after the check is not refused
  once the change is saved: the call answers 200 and the caller's pages get the portal header. The refusal is
  recognised by its own exception type. A call that adds no domain, a personal DELETE, a PUT with `enabled` false
  and the plugin list log a warning with the exception, about once an hour per member and condition (two calls at
  the same moment, or a cache that cannot hold the mark, log it again),
  delete the hint and answer as usual.
- Every response that clears the session cookie also deletes the hint. The session's header stays until it
  expires, but no request can reach it without that session cookie.

Alternatives: an HMAC of the tenant and user id as the cookie and the key (the first builds of this branch: a
cookie set from a neighbouring site could carry another member's token, it outlived the session on a shared
computer, and it was computable from the installation key); FusionCache tags to drop a member's entries (a tag is
expired lazily by the cache that reads it, while the proxy reads Redis directly and would still find the
entries); an index of the tenant's tokens (a read-modify-write that loses tokens under concurrent writes).

### Socket events

The portal event `s:change-web-plugin` goes to the whole portal and names the plugin, so a personal change cannot
use it. A personal upload, switch or deletion, and an administrator's switch or deletion of a member's plugin,
send `s:change-personal-web-plugin` with `webPluginName` and `enabled` to the private room
`{tenantId}-private-{userId}` of the member, which only the member's sockets join; the web client re-reads the
member's own list on it and loads or unloads the plugin in every open tab. A failure to send is logged and does
not fail the call.

### Restore of the personal folders

A portal backup carries the `personalwebplugins` module and the members' settings rows, which the restore moves
to the members' new ids. `ModuleProvider` returns `PersonalWebPluginsModuleSpecifics` for that module; on a
restore and on a transfer to another region it moves `<oldUserId>/` to the user's new id through the user
mapping, and skips a file of a user who is not restored, except in a dump restore, which keeps the ids. The
`createBy` inside a restored manifest keeps the old user id, as the `config.json` of a portal plugin already
does, but the API reports the member whose folder holds a personal plugin, so the restored plugin is listed
and addressed under the member's new id.

### Configuration

The `plugins` section is read once, through the repository's configuration helpers, with a default and bounds
for every value and a warning for one that cannot be read or lies out of bounds; `0` gives the default with a
warning. The extension and the list of asset extensions are read element by element as lowercase extensions with
a leading dot. `csp:default:maxSize` is read the same way, once, `0` included. Personal plugins count as off for
the installation while the storage configuration has no module for them, so they cannot reach a storage that
fails every call. `getPortalSettings` fills `plugins` from these settings through a mapper.

### A failed upload

`AddWebPluginAsync` answers by the step that failed; the controller's last steps run after it returns.

| Step | It throws | The process stops after it | Another upload of the same name meanwhile |
|---|---|---|---|
| Read of the installed plugins, before the archive is opened | its own status, not wrapped; nothing changed | nothing changed | personal: 409 from the member's lock; portal: no lock |
| Archive: open, size and ratio checks, extract to a temporary folder, the name and limit checks | 400 with a refusal's reason, otherwise 400 "Wrong plugin archive. …"; the storage unchanged | a temporary folder is left | as above |
| The Content Security Policy header with the plugin's domains, checked against its size limit (bug 85956) | 403 over the limit; nothing changed. A failure of the check: for a portal plugin its own status, not wrapped, nothing changed; for a personal one it is logged and the upload goes on | a temporary folder is left | as above |
| Store: the old folder deleted, the new files copied | 500; the storage holds the old, the new, a partial or no plugin | the same, and the cached list keeps the old manifest for up to 1 h | portal: the two copies can mix their files |
| Cache reset, the script and style addresses read | 500; the new files stored, the state as before | the cached list may keep the old manifest for up to 1 h | as above |
| State saved: enabled, the settings kept | 500; the new files stored, the earlier state kept, none for a new plugin | as above | as above |
| Controller: audit, then the Content Security Policy | a portal policy that another change pushed over its header limit since the check answers 403 with the plugin installed and on; a member's header falls back to the portal header with 200 | no audit record, the policy without the plugin's domains | as above |

A failed re-upload of an enabled plugin leaves its old state serving the new or partial files, with no audit
record, no policy change and no socket event. Repeating the upload repairs that, so the 500 says the call can be
repeated.

## Risks / Trade-offs

- [The `pluginName` of a personal plugin can collide with a portal plugin added later] → the personal copy is
  shadowed, never loaded twice.
- [Personal files count in the portal's storage quota, with no quota of their own, and stay after the user is
  deleted] → the administrator's list shows the plugins of deleted members, which the administrator can delete;
  the per-member limit bounds their number and the package size limit each one; a per-member quota and automatic
  cleanup are follow-ups.
- [Parallel uploads of one member, or an administrator's switch and the member's own save at the same moment]
  → every call that changes a member's personal plugins, the administrator's included, runs under one
  distributed lock per portal and member, so the count check and the copy, and each load and save of the
  member's settings row, cannot interleave on one server. Across servers the lock orders the calls, but the
  list and the settings row they read come from a per-server cache that another server clears through the
  backplane, so a call taken right after another's can still read the state from before it. The switch-off of
  a plugin whose settings cannot be decrypted, made on a read, takes the member's lock too.
- [A browser that sends `asc_personal_csp` with a session cookie the cache holds no header for costs the proxy
  one `getCspSettings` call per page] → the call caches the header for a valid session; a revoked one keeps
  costing until the browser signs in again.
- [A personal change that moves domains starts a new generation for the whole portal, so each member with
  personal domains costs the proxy one `getCspSettings` call on the next page] → such changes are rare, a change
  that moves no domain starts none, and the call caches the header again.
- [`asc_personal_csp` is `SameSite=Lax`: a frame on another site (an SDK frame) never sends it and runs without
  the personal CSP] → follow-up for frames.
- [Another device, or a browser without the hint, gets no personal CSP until a page loaded after its first
  plugin list] → that list sets the hint.
- [A member whose personal header would pass the size limit gets 403 from a personal upload or switch-on that
  adds domains, and the portal policy on their pages] → the header size limit (15 KB by default) binds long before the 15360-character
  cap of one plugin for distinct addresses, so the cap guards the stored manifest and the limit the header;
  follow-up.
- [A cached member header outlives a change outside the calls that start a new generation: a member made a guest,
  an installation-wide plugin uploaded or deleted on another portal, a refresh or the hourly expiry of the cached
  manifests that changes shadowing] → the member's next plugin list
  writes the header again, and a header expires after a day.
- [A call with `asc_personal_csp`, no personal domains and an unchanged `If-Modified-Since` gets 304 before
  anything is cached; a personal call whose new generation, or whose read of the domains after its change, fails leaves the
  cookie as it was] → the next plugin
  list or the day-long expiry brings the header and the cookie in line.
- [A request with an `Authorization` header, such as Basic credentials in front of the proxy, carries a session
  cookie that may not be what signed it in] → the server caches nothing for it, so with the hint the proxy asks
  `getCspSettings` on every page; supported, at the cost of one API call per page.
- [The session cookie is `SameSite=Strict` by default, so a page opened from another site gets the portal policy
  until the next page] → the plugin list of that page writes the header for the next one; follow-up.
- [A request carrying `asc_auth_key` twice] → the proxy skips the cached member header and asks `getCspSettings`,
  which answers for the session it authenticated and caches nothing, so a cookie set for a parent domain cannot
  pick another session's header.
- [`plugins:delete` off] → an administrator still deletes a member's plugin: the flag guards the portal's own
  plugins, and removing a member's plugin is the lever against a harmful one.
- [A member made a guest keeps their personal plugins in the tabs already open] → no event reaches the member's
  private room; their next page loads without the plugins; follow-up.
- [An administrator's delete during the member's upload of the same plugin can leave files without a manifest or
  the state of a deleted plugin, and no call removes a folder without a readable `config.json`] → the per-member
  lock serializes the two calls; a folder without a readable `config.json` is still removed by no call.
- [A re-upload removes the old folder before it writes the new files, so a storage failure midway leaves a partial
  plugin] → the cache is reset and the failure logged, and the plugin is uploaded again; follow-up.
- [A `*.` wildcard is checked by its number of labels, not against the public suffix list, which the solution does
  not carry, so `*.co.uk` passes] → it reaches its owner's pages only, where the plugin already runs its own
  code; follow-up.
- [The warning about a missing storage module is written even where plugins or personal plugins are switched off,
  and a member whose header stays over the limit adds a warning about once an hour] → log noise only;
  follow-up.
- [A member installs a malicious plugin from someone else] → it runs with that member's rights only; an
  administrator can limit developer tools to administrators to stop new uploads, and sees and can remove every
  member's plugin.
- [No portal switch: an administrator cannot hide the personal plugins already installed on one portal at once]
  → `setMemberWebPlugin` and `deleteMemberWebPlugin` act on each plugin, the installation key on every portal;
  a portal switch is a follow-up if one is asked for again.

## Migration Plan

No data migration. Existing portal plugins, states and CSP domains are untouched; personal plugins are on for
the members other than guests of every portal of an installation that keeps `plugins:personal` on, as soon as
it runs this version. A manifest stored by an earlier portal upload no longer
applies its `enabled`, `settings` and `cssUrl`, so a portal plugin that had no state row and a manifest saying
`"enabled": true` reads as off until an administrator switches it on.

The installation declares the `personalwebplugins` module in `storage.json` (buildtools `feature/personal-plugins`;
other deployments add the same entry). Personal plugins written by earlier builds of this branch under
`webplugins/.personal` are no longer listed; development stands remove those folders.

Rollback: not planned. An earlier version does not know the module and lists no personal plugin; see the pull
request for what a rollback leaves behind.

## Open Questions

None.
