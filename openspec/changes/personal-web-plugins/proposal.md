# Proposal

## Why

Only a portal owner or DocSpace admin can install a web plugin, and every plugin runs for the whole portal. A
member who wants a plugin for their own work, or a plugin an AI chat generated for them, has to ask an
administrator to install it for everyone. Personal plugins let a member install a plugin that runs for them
alone, while the administrator keeps control of what runs for the portal.

## What Changes

- New `personal` query flag on `addWebPluginFromFile`, `getWebPlugins`, `getWebPlugin`, `updateWebPlugin` and
  `deleteWebPlugin`. With it, a member who is not a guest installs, lists, reads, switches and deletes plugins
  of their own, without the portal-settings right. The plugin runs for that member only, and its state and
  settings are kept in the member's own settings row.
- For a personal upload, the plugin switches, the personal switch, the guest rule and the developer tools rule
  below are checked before the `system` flag and before the form is read: `personal=true&system=true` answers a
  guest, and a member the developer tools rule refuses, 403, and any other member 400.
- Personal plugins follow the installation's `plugins:personal` (on unless set) and the caller's role alone, and
  `getPortalSettings` reports that switch as `plugins.personal`. A portal has no setting of its own for them, so
  every portal of an installation that keeps them on offers them to its members other than guests.
- While the portal limits developer tools to administrators (`limitedAccessForUsers` of
  `setTenantDevToolsAccessSettings`), a personal upload, a re-upload included, answers 403 "Access denied" to a
  caller who is neither the owner nor a DocSpace admin, as `createApiKey` does. The personal plugins installed
  before are still listed and loaded for their owner, who can switch them off and delete them, but not switch
  them on again or change their settings.
- An administrator lists the personal plugins of all members (`getMembersWebPlugins`,
  `GET api/2.0/settings/personalwebplugins/plugins`), each with its member and without the member's settings,
  and switches one off or deletes it (`setMemberWebPlugin`, `deleteMemberWebPlugin`).
- A member holds at most 10 personal plugins by default.
- A name belongs to the higher level. A personal upload that takes the `name` or `pluginName` of a portal or
  installation-wide plugin is refused with 400, a re-upload of a held personal name included. A portal upload is
  never blocked by personal copies. They are kept but no longer listed for their owner (shadowed), and they come
  back when the portal plugin is deleted.
- **BREAKING** `getWebPlugins` without `personal` returns everything available to the caller: the
  installation-wide plugins, then the portal plugins, then the caller's personal plugins that are not
  shadowed. Each entry carries `personal`, which `WebPluginDto` now declares required, so the regenerated
  schema and SDKs make it non-optional.
- Personal files go to a storage module of their own, `personalwebplugins`, under `<userId>/<name>/`, private on
  a cloud storage; buildtools declares it in `storage.json`. The files are served to their owner only.
- The server owns three manifest fields: a portal or personal upload stores the manifest without its `enabled`,
  `settings` and `cssUrl`, and a read of the storage drops them from a manifest stored earlier. An
  installation-wide plugin (`system=true`) keeps them, so its manifest stays the default state of the other
  portals.
- A personal plugin's `cspDomains` are checked at upload: every entry has to be ASCII and a host with an optional
  http, https, ws or wss scheme, port and path, an optional `*.` wildcard below a name of two labels or more, and
  no space, `;` or quote, and the value at most 15360 characters (the member's header size limit binds first for
  distinct addresses); otherwise the upload answers 400 "The cspDomains value lists an invalid address or is too long".
- The domains a personal plugin declares in `cspDomains` never reach the portal Content Security Policy. A
  signed-in member whose request carries the `asc_personal_csp` cookie gets them in the `header` that
  `getCspSettings` returns, outside `frame-ancestors`, unless the header would pass its size limit; if reading
  them fails, the portal header is served. A personal upload, or a personal update with `enabled` true, that
  adds domains over the size limit of the member's header answers 403 "CSP header size exceeds maximum allowed
  size of N bytes." before its change is saved (bug 85956), so it changes nothing and leaves the cookie as it was, unless reading the domains before or after it failed or a concurrent policy change overtakes the check; a call that adds no domain, a personal
  deletion or switch-off, the plugin list and `getCspSettings` fall back to the portal header without an error. The cookie, `1`, is set and cleared by `getWebPlugins` without
  `personal` and by the personal uploads, updates and deletions, and every response that clears the session
  cookie, `logout` among them, deletes it too. The member's header is cached for the proxy for a day under a key
  the proxy derives itself from the session cookie and the portal's generation of member headers; a personal
  upload, update or deletion that changes the caller's domains, a portal plugin upload or deletion, an
  administrator's call on a member's plugin with domains and a save of the portal policy
  start a new generation on every host of the portal, and after any other change the
  member's next plugin list writes the header again.
- `WebPluginDto` carries `cspDomains`, an empty string for a plugin that declares none.
- A refusal of an upload because an installed plugin holds the `name` or `pluginName`, or because of the plugin
  limit, answers 400 with its reason alone, without the "Wrong plugin archive. " a fault of the archive keeps.
- The cached plugin manifests of a portal now expire after an hour, so plugin files replaced in storage show up
  within an hour even without `refreshWebPlugin`.
- A personal upload, switch or deletion, and an administrator's switch or deletion of a member's plugin, send
  the socket event `s:change-personal-web-plugin` with `webPluginName` and `enabled` to the member's private room,
  and `s:change-members-web-plugin` with the member's `userId` as well to the room `members-webplugins`, which only
  the portal owner and DocSpace admins can join; the web client follows both.
- A restore or a transfer moves a member's personal plugin folder to the member's new user id, keeping the files
  private.
- New audit events: "Personal web plugin of a user updated" and "deleted".
- `refreshWebPlugin` gets a request model of its own and does not take `personal`.

## Capabilities

### New Capabilities

None.

### Modified Capabilities

- `plugins`: found by `addWebPluginFromFile`, `getWebPlugins`, `getWebPlugin`, `updateWebPlugin`,
  `deleteWebPlugin`, `refreshWebPlugin`, `getPortalSettings` (`plugins`), `setTenantDevToolsAccessSettings`
  (`limitedAccessForUsers`) and the new `getMembersWebPlugins`, `setMemberWebPlugin` and
  `deleteMemberWebPlugin`. `logout` and the other responses
  that clear the session cookie now also delete the `asc_personal_csp` cookie; no requirement governs `logout`,
  so the cookie requirement of `plugins` states it. The 403 texts of the delta quote what the API sends,
  "Access denied", where the main spec quotes the exception text. Requirements modified:
  - "Installation-wide plugin switches" (`plugins.personal`; the main spec names `GET api/2.0/settings`
    `getSettings`, which is the operationId of `GET api/2.0/apps/{id}/settings`, so the delta uses the published
    `getPortalSettings`);
  - "Listing the plugins of a portal" (personal plugins in the list, `personal`);
  - "Reading one plugin by name" (`personal`);
  - "Uploading a plugin package" (personal upload without the settings right, manifest fields the server owns);
  - "Plugin name and uniqueness" (a refusal because of a taken name answers without the archive prefix);
  - "Re-uploading a plugin under the same name" (personal settings, a name a portal plugin took);
  - "Portal plugin count limit" (the caller's personal plugins come on top of the 100);
  - "Installation-wide plugins" (`system=true` with `personal=true`; the sentence that such a plugin has an
    empty `createBy` and a zero `createOn` is dropped: a `system=true` upload already stored its uploader and
    upload time on the base, and the script address now depends on them);
  - "Switching a plugin on or off and storing its settings" (personal state);
  - "Stored state of a plugin" (the member's settings row, manifest values the server drops);
  - "Content Security Policy domains of a plugin" (personal domains stay out of the portal policy);
  - "Deleting a plugin" (personal deletion);
  - "Refreshing a plugin replaced in storage" (files show up within an hour without the call);
  - "Plugin files served to the browser" (the `hash` of the script address from the upload time and the
    version);
  - "Clients are told when a plugin changes" (the personal events);
  - "Audit trail of plugin changes" (personal changes write the same events; the new events);
  - "Plugins in backup and restore" (personal folders follow their owner's new id, private).

  Requirements added: "Switch for personal plugins", "Personal plugins while developer tools are limited",
  "Personal plugins of members for an administrator", "Personal plugins", "A plugin name belongs to the higher
  level", "Personal plugin count limit", "Personal plugin files served to their owner", "Links of a plugin
  manifest", "Content Security Policy domains of a personal plugin", "Size limit of a member's policy header",
  "Cookie of the personal Content Security Policy", "Policy header cached for a member".
- `portal-settings`: found by `getCspSettings`. Requirement modified: "Reading the Content Security Policy"
  (no 304 for a request with `asc_personal_csp` from a caller who has personal domains); requirement added: "Personal domains in the policy
  header". `configureCsp` now also starts a new generation of member headers; "Configuring the Content Security
  Policy" and "Content Security Policy follows the domain" still hold as written.
- `webhooks-and-api-keys`: reached by `setTenantDevToolsAccessSettings`, whose `limitedAccessForUsers` now also
  refuses personal uploads, switch-ons and settings changes to members other than the owner and DocSpace admins.
  Its "Developer Tools access rule" names webhooks and API keys; its scenario of an own API key under the limit
  came with the fix of `updateApiKey`, outside this change; the `plugins` delta states the rule for
  personal plugins; no delta.
- `portal-lifecycle`: reached by `deletePortal` and `PUT portal/portalrename`, which now also start a new
  generation of member headers under the old domain. Its requirements still hold as written; no delta.
- `backup-and-restore`: the portal archive now also holds the `personalwebplugins` module. "Contents of a portal
  archive" still holds as written, its web plugins now including the personal ones; no delta.

## Breaks current behaviour

"Before the branch" below means `release/v4.1.0`, where the five operations had no `personal` parameter, so a
`personal=true` in the query was ignored.

- **Plugin configuration** (`plugins` section and `csp:default:maxSize`):
  - a negative `maxCount`, `maxSize` or `assetMaxCount` is raised to its minimum with a warning, where it gave the
    default before; `0` still gives the default, now with a warning;
  - a positive `maxSize` below 1024 bytes gives 1024 with a warning, where it was taken as set;
  - new upper bounds, where any positive value was taken before: `maxCount` 1000, `personalMaxCount` (new) 100,
    `maxSize` 100 MB, `assetMaxCount` 100; a larger value gives the bound and a warning;
  - a package keeps at most `assetMaxCount` assets, where it kept one more before;
  - `enabled`, `upload`, `delete` and `personal` also read `1`, `yes` and `on` as true, and `0`, `no` and `off` as
    false; another value gives the default and a warning, where it failed the reading of the section before;
  - `extension` and the elements of `assetExtensions` are read as a lowercase extension with a leading dot
    (`zip` gives `.zip`, with a warning), and compared with the file's extension in any letter case, where
    `.ZIP` in the configuration never matched before; a value that is no extension gives the default with a
    warning, and such an element is skipped with a warning;
  - `assetExtensions` missing, a single value or an empty list gives `.jpg .jpeg .png .svg`, where it allowed every
    extension before;
  - `csp:default:maxSize` is bounded to 1024..65536 bytes, `0` gives the default 15360 with a warning, where `0`
    refused every header and any value was taken before; an installation that set more than 65536 gets 65536,
    and `configureCsp`, uploads with domains and `getCspSettings` on a cache miss may then answer 403 where
    they passed;
  - personal plugins are unavailable, with a warning at startup, while the storage configuration has no module for
    them, and an administrator's list of members' plugins is then empty.

  Affected: installations that set such values; the shipped buildtools configuration sets positive values within
  the bounds, that same list and the module. Stored data: none.

- **Installation-wide plugin switches** (`getPortalSettings`): new `plugins.personal` field, true unless the
  installation switched personal plugins off or keeps no storage for them. Every existing portal of such an
  installation offers personal plugins to its members other than guests once it runs this version, without an
  administrator's decision. An administrator cannot switch them off for one portal: limiting developer tools to
  administrators stops other members' uploads, and `setMemberWebPlugin` and `deleteMemberWebPlugin` act on a
  member's plugin. No existing field changes. Affected: the SDKs and the OpenAPI document get the field on
  `PluginsDto` and three new operations under `api/2.0/settings/personalwebplugins/plugins`; the web client
  (`../client`, branch `feature/personal-plugins`) reads the field and calls the operations; the audit trail
  gets two new events. Backup and restore, stored data: none.
- **Listing the plugins of a portal** (`getWebPlugins`). A member with personal plugins gets them after the
  portal plugins, with `personal` true. The list can now hold more than 100 entries: the portal plugins plus
  the member's own. The answer can set or delete the `asc_personal_csp` cookie. Affected:
  - the web client (`../client`) loads exactly this list and shows the portal plugins in the admin settings
    through `portalPluginList`; its branch `feature/personal-plugins` handles `personal`;
  - SDKs and the OpenAPI document: new `personal` and `cspDomains` fields on `WebPluginDto`, required in the schema, so the
    SDKs will type them non-optional, and a new `personal` query parameter;
  - webhooks, socket events, backup and restore, portal migration, stored data: none for portal plugins.

  For a member without personal plugins the entries only gain `personal` false, and a request that carries a
  left-over `asc_personal_csp` cookie gets it deleted.
- **Reading one plugin by name** (`getWebPlugin`). It no longer searches "the same set `getWebPlugins`
  returns": without `personal` it searches the portal and installation-wide plugins only, so a personal entry
  of the list answers 404 unless `personal=true` is sent. Affected: scripts and SDK users that read an entry of
  the list by its name; the web client does not call `getWebPlugin`. SDKs and the OpenAPI document: a new
  `personal` query parameter.
- **Uploading a plugin package** (`addWebPluginFromFile`). With `personal=true`, a member who is not a guest
  installs a plugin for themselves; before the branch an administrator's call with it installed a portal
  plugin, and anyone else's was refused with 403 "Access denied". An uploaded manifest's `enabled`, `settings`
  and `cssUrl` are no longer kept, for portal uploads too, though still for `system=true`: a manifest `cssUrl`
  without a shipped `plugin.css` no longer shows in `cssUrl` (for `enabled` and `settings` see "Stored state of
  a plugin"). A personal upload that adds domains over the size limit of the member's policy header answers 403
  "CSP header size exceeds maximum allowed size of N bytes." with nothing installed and the cookie left as it
  was, unless reading the member's domains before or after it failed or a concurrent policy change overtakes the check. The answer of a personal upload can set or delete the `asc_personal_csp` cookie.
  While the portal limits developer tools to administrators, a personal upload by a caller who is neither the
  owner nor a DocSpace admin answers 403 "Access denied", and so does such a caller's switch-on or settings change
  of a personal plugin; portal uploads are unchanged. Affected: the
  web client, which uploads personal plugins from the profile's Plugins tab and can read the limit from
  `limitedAccessDevToolsForUsers` of `getPortalSettings`; plugin packages whose manifest
  carries a `cssUrl`; the SDKs and the OpenAPI document (the new query parameter). A manifest stored before no
  longer applies these fields either (see "Stored state of a plugin").
- **Links of a plugin manifest** (`addWebPluginFromFile`, `getWebPlugins`, `getWebPlugin`). On every level, a
  manifest `homePage` that is not an absolute http or https address and an `image` that is not a plain relative path
  inside the package (no query, fragment, colon, `%` escape, control character or empty, `.` or `..` segment) are dropped, on upload and on every read of a stored manifest, where they were served as
  declared before. Affected: plugins whose manifest gives `image` as an outside address or such a path, or `homePage` in another
  form: they are served without that field. Stored data: none; a manifest stored before keeps the value in
  storage, and every read drops it.
- **Plugin name and uniqueness** (`addWebPluginFromFile`). A refusal because an installed plugin holds the
  `name` or `pluginName`, or because of the plugin limit, answers 400 with its reason alone, such as "Plugin
  already exist"; before the branch the reason came after "Wrong plugin archive. ", which a fault of the archive
  or its manifest keeps, and the error's `type` is no longer `System.ArgumentException`. Affected: API clients
  and scripts that match the whole text or the type of these errors; the web client shows the text as it comes. SDKs, webhooks, socket events, backup and stored data: none.
- **Failed upload** (`addWebPluginFromFile`, every level). A failure once the upload started to store the
  package answers 500 "The upload of the web plugin failed after it started to store the package, so the plugin may or may not be installed", where it answered 400 "Wrong plugin archive. …", which told the caller
  that nothing was installed. Affected: API clients and scripts that read a 400 of this call as "nothing
  changed"; the AI chat's `install_plugin`, which now says the plugin may have been installed; the OpenAPI
  document (a 500 response). SDKs, webhooks, socket events, backup and stored data: none.
- **Re-uploading a plugin under the same name** (`addWebPluginFromFile`). A personal re-upload keeps the
  settings stored in the member's row and answers 400 once a portal or installation-wide plugin has the
  `name` or `pluginName`. A portal re-upload changes only as every upload does (see "Uploading a plugin
  package"). Affected: members re-uploading a shadowed personal plugin, in the web client among others.
- **Portal plugin count limit**: the 100 still caps the portal and installation-wide plugins; the list may hold
  more because the caller's personal plugins come on top. An upload of a new name at the limit now answers 400
  "The number of plugins exceeds the limit" (see P9 below), without the "Wrong plugin archive. " the requirement
  put before it (see "Plugin name and uniqueness").
  Affected: callers of `getWebPlugins` that assumed at most 100 entries.
- **Installation-wide plugins** (`addWebPluginFromFile` with `system=true`). With `personal=true` as well the
  call now answers 400 "Changes to system plugins are prohibited", and a guest 403; before the branch an
  administrator's call installed the plugin installation-wide on a self-hosted installation and got 403 on a
  hosted one, and anyone else's got 403 "Access denied". Affected: a caller sending both flags; the web client
  never does.
- **Switching a plugin on or off and storing its settings** (`updateWebPlugin`). With `personal=true`, a member
  switches their own plugin and stores its settings in their own row; before the branch an administrator's call
  with it changed the portal plugin of that name, and anyone else's got 403 "Access denied". A personal call with
  `enabled` true that adds domains over the size limit of the member's policy header answers 403 "CSP header size
  exceeds maximum allowed size of N bytes." with the plugin left off, unless reading the member's domains before or after it failed or a concurrent policy change overtakes the check; a call that adds no domain and a personal
  switch-off answer 200. The
  answer of a personal call can set or delete the cookie. Calls without `personal=true` answer as before. Affected: the web client (profile tab), the SDKs and
  the OpenAPI document (the new query parameter).
- **Stored state of a plugin**. A personal plugin's state lives in its owner's settings row. A portal or
  personal plugin no longer takes the manifest's `enabled` and `settings`, neither on upload nor when a stored
  manifest is read, so a plugin switched off without settings reads as off (P1 below); an installation-wide
  plugin keeps them. Affected: portal plugins with no state row whose stored manifest declares
  `"enabled": true` or `settings`, which now read as off with no settings until an administrator switches them
  on. Backup and restore: the member's row is restored with the member.
- **Content Security Policy domains of a plugin**. A personal plugin's domains never reach the portal's domains;
  before the branch an administrator's `personal=true` upload installed a portal plugin whose domains did. A
  personal upload whose `cspDomains` fails the new checks answers 400, and a personal plugin's domains stay out
  of `frame-ancestors`. Portal plugins are unchanged. Affected: the authors of packages whose `cspDomains` hold
  a bare scheme, a wildcard over a top-level domain, a keyword, a non-ASCII name or a space, `;` or quote, which
  can no longer be installed as personal plugins.
- **Deleting a plugin** (`deleteWebPlugin`). With `personal=true` a member deletes their own plugin, without the
  delete switch; before the branch an administrator's call with it deleted the portal plugin of that name, and
  anyone else's got 403 "Access denied". Calls without `personal=true` answer as before. Affected: the web
  client (profile tab), the SDKs and the OpenAPI document (the new query parameter).
- **Refreshing a plugin replaced in storage** (`refreshWebPlugin`). Before, the cached manifests never expired;
  now plugin files replaced in storage show up within an hour without the call, and no socket event announces
  such a change. The call itself is unchanged and takes no `personal`. Affected: deployments that replace
  plugin files in storage.
- **Clients are told when a plugin changes**. A personal upload, switch or deletion sends
  `s:change-personal-web-plugin` with `webPluginName` and `enabled` to the owner's private room, and the
  portal's clients get no event for it; before the branch an administrator's `personal=true` call sent the
  portal event for the portal plugin it changed. An administrator's switch or deletion of a member's plugin sends
  the same event to the member. Each of them also sends `s:change-members-web-plugin` to the room
  `members-webplugins` of the owner and DocSpace admins.
  Affected: socket events (two new ones); the web client follows them.
- **Audit trail of plugin changes**. A personal upload, update or deletion writes "Webplugin uploaded",
  "Webplugin updated" or "Webplugin deleted" in the portal's audit trail, with no mark that the plugin is
  personal. An administrator's action on a member's plugin writes the two new events.
  Affected: administrators who read the audit trail (`history-and-audit`); webhooks: none.
- **Plugins in backup and restore**. The portal backup now also carries the `personalwebplugins` storage module.
  A restore moves `<oldUserId>/` to the user's new id through the user mapping and skips the files of a user it
  does not restore, except a dump restore, which keeps them as they are; a transfer of the portal to another
  region does the same, and both save the files with the module's private ACL. A restore on an installation
  whose `storage.json` does not declare `personalwebplugins` now skips the personal files with a warning, where
  it failed; any other missing module, and a transfer, still fail. Affected: backup and restore and the portal migration; every installation declares the module in
  `storage.json`; existing stored data: none.
- **Reading the Content Security Policy** (`getCspSettings`). A request with the `asc_personal_csp` cookie
  from a signed-in member with enabled, unshadowed personal plugins that declare domains gets a longer `header`
  and never 304; when the longer header would pass the size limit, it gets the portal header, still without 304
  (requirement "Personal domains in the policy header"), and caches that header for the caller's session. Every
  other caller sees no change. The proxy (buildtools `feature/personal-plugins`) reads such a member's header
  from the cache under the key it derives from the session cookie, and asks the API only when it is missing.
  Affected: the proxy; the SDKs and the OpenAPI document: none (no field changes).
- **Plugin files served to the browser** (`url` and `cssUrl` of every plugin operation). The `hash` query of
  an uploaded plugin is now its upload time and its `version`, where it was its `version`; a manifest without an
  upload time keeps the `version` alone. A re-upload of the same version now gets a new address, where it kept the old one
  and browsers ran the script they had cached. Affected: the web client, which built asset addresses from
  `version` and showed a warning about the cache (both changed with this branch); the OpenAPI document (the
  description of `url`); existing stored data: each installed plugin gets a new address once, so browsers
  load its files again; backup and restore keep the upload time, so the address survives a restore.

### Deviations

- **S6** (developer tools limited to administrators): kept, and extended to personal plugins: while the portal
  limits developer tools, a personal upload, switch-on or settings change by a caller who is neither the owner
  nor a DocSpace admin answers 403.

- **P9** (count limit answers "Plugin not found"): fixed. The limit check now looks the new name up in the
  list it already holds instead of calling the lookup that throws.
- **P1** (manifest `enabled` wins over a missing state row): fixed for portal and personal plugins, also for
  manifests an earlier upload stored: neither an upload nor a read takes their `enabled` and `settings`. An
  installation-wide manifest, shipped or uploaded with `system=true`, still carries them, and a shipped
  manifest's `createBy` and `createOn` are still trusted.
- **P2** (state saved before the CSP save, then 403): fixed (bug 85956), for portal and personal plugins. An
  upload, or an update with `enabled` true, whose domains would pass the size limit of the header answers 403
  before its change is saved. Only a portal upload or switch-on that another change of the policy overtakes
  between the check and the save still answers 403 with its change kept.
- **P4** (every failure after the size checks becomes 400 "Wrong plugin archive. …"): narrowed. A refusal
  because an installed plugin holds the `name` or `pluginName`, because of the plugin limit or, for a personal
  upload, because of its `cspDomains` now answers 400 with its reason alone; a fault of the archive or its
  manifest and a storage failure are still wrapped, so P4 stays open for the storage failures. A failure once
  the upload started to store the package answers 500, saying the plugin may or may not be installed; P4 stays
  open for the failures of the archive steps before it (the reads of the installed plugins for the name check,
  the temporary folder).
- **P3, P6** (shadowed portal plugin, de-duplicated count): kept for portal plugins. The personal count limit
  counts the member's own plugins only.
- **P8** (required fields the server leaves out): kept. `personal` and `cspDomains` (an empty string when the
  manifest declares none) are always sent, so marking them required adds nothing to it.
