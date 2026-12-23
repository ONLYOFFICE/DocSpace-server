# portal-lifecycle Specification

## Purpose

Defines the portal (tenant) as an object of the server, from birth to removal: how a portal is
registered through the system API (`apisystem`: `register`, `validateportalname`, `remove`,
`status`, `get`), what name it may carry, the first-run wizard a server installation finishes with
`completeWizard`, the information endpoints under `portal` (`getPortalInformation`, `getPortalPath`,
`getUserById`), the rename (`PUT portal/portalrename`), the owner change (`sendOwnerChangeInstructions`,
`updatePortalOwner`), the owner-driven suspension and deletion (`sendSuspendInstructions`,
`suspendPortal`, `continuePortal`, `sendDeleteInstructions`, `deletePortal`,
`DELETE portal/deleteportalimmediately`), the status values a portal can be in and what a portal in
each of them answers, the confirmation links these flows run on, and the retention policy of a hosted
installation that blocks an idle or unpaid portal, lets the owner unblock it (`PUT portal/unblock`) and
removes it at the end of its retention. Sign-in itself, billing, quotas (`getPortalUsedSpace`,
`getPortalUsersCount`, `getPortalQuota` are in `quotas`), invitation links (`invitations`), backup
(`backup-and-restore`) and the texts of the letters (`notifications`) are other capabilities and are
referenced only.

Sources: the integration tests of `web/ASC.Web.Api.Tests` (`04_Portal/Settings`, `04_Portal/Users`,
`02_Settings/Owner`) and the TypeScript suite they were ported from, the shared test harness that
registers one portal per test through the system API, the retention suite of
`common/Tests/ASC.Notify.Tests` (`Periodic/Retention`), the OpenAPI contracts
`sdk/docspace-api-spec/docspace-backend.yaml` (operations named by `operationId`) and the system API
document, the product code of the portal, owner, wizard and system-API controllers, the registration
and removal services and the retention job, and the release notes (v1.1, v3.0, v3.1, v3.1.1, v3.7; v4.1 has
none, and the release changed nothing in this capability beyond the regenerated contract).
Where the notes or the OpenAPI documents and the server disagree this specification follows the
server; the evidence per scenario, the differences and the suspected defects are in `verification.md`
next to this file.

## Requirements

### Requirement: Registering a portal through the system API

`register` SHALL create a portal with its owner, the only member and a DocSpace admin, and answer 200 with
`reference` (the owner's sign-in link) and `tenant` (`tenantId`, `portalName`, `domain`, `status` "Active",
`ownerId`, `language`, time zone). 400 names the failing rule in `error` (`portalNameExist`, or
`registerNewTenantError` for a refused value); 500 "registerNewTenantError" means a failure while saving the
portal or after it, which keeps a portal already saved.

#### Scenario: Fields of the registration body

- **WHEN** `register` receives `portalName`, `firstName`, `lastName`, `email`, `password` or `passwordHash`, `language`, `timeZoneName`, optional `region`/`awsRegion`, `spam`, `calls` and `skipWelcome`
- **THEN** the portal and its owner are created from exactly those fields

#### Scenario: Test harness registers a portal

- **WHEN** the system API receives `register` with a free `portalName`, owner name, e-mail, password, `language` "en-US", `timeZoneName` "UTC" and `skipWelcome` true
- **THEN** the answer is 200 with `tenant.tenantId` above zero, `tenant.ownerId` and `tenant.status` "Active", and the owner signs in to the new portal with that e-mail and password

#### Scenario: Weak password

- **WHEN** `password` is given and does not meet the installation's password policy
- **THEN** the answer is 400 with `error` "passPolicyError"

#### Scenario: Owner name missing

- **WHEN** `firstName` and `lastName` are both empty
- **THEN** the answer is 400 with `error` "error" and the message "name is required"

#### Scenario: Taken name or no e-mail

- **WHEN** `portalName` is the name of an existing portal, or `email` is missing
- **THEN** the answer is 400 with `error` "portalNameExist" and the message "Portal already exists", or with `error` "emailEmpty", and no portal is created

### Requirement: Portal name on a hosted and on a server installation

On a server installation the requested `portalName` SHALL be used, and an empty one replaced by a
generated name. On a hosted installation the requested name SHALL be ignored and a name of the form
`<prefix>-<6 random lower-case letters or digits>` generated, retried up to 100 times while taken;
`registerbyemail` and `registerbyoauth` always generate the name. When the generated name cannot be
made unique the answer SHALL be 400 "portalNameNotAvailable".

#### Scenario: Hosted registration with a chosen name

- **WHEN** a hosted installation receives `register` with `portalName` "my-company"
- **THEN** the portal is created under a generated name and `tenant.portalName` is not "my-company"

#### Scenario: Server registration with a chosen name

- **WHEN** a server installation receives `register` with `portalName` "my-company" and the name is free
- **THEN** `tenant.portalName` is "my-company" and `tenant.domain` starts with it

### Requirement: Rules a portal name has to pass

`validateportalname` and every registration SHALL trim and lower-case the name and refuse a name that
breaks one of the naming rules with 400 and the rule's code in `error`. A free name answers 200
"portalNameReadyToRegister". The one exception is `register` of the system API on a server installation, which
does not apply the naming rules and registers the name as given; a taken name is still refused with
"portalNameExist".

#### Scenario: Rule codes

- **WHEN** the name is empty
- **THEN** `error` is "portalNameEmpty"
- **AND** a name shorter than 6 or longer than 63 characters gets "tooShortError"
- **AND** a name that is not lower-case letters, digits and hyphens starting and ending with a letter or digit, or that looks like punycode, gets "portalNameIncorrect"
- **AND** a name already used by a portal, a mapped domain or a reserved address gets "portalNameExist" with `variants`, the taken names sharing the stem; a deleted portal, renamed to `<name>_deleted` (`<name>_auto_deleted` when it was deleted automatically, a number appended while the name is taken) until it is purged, is never among them

#### Scenario: Name already taken

- **WHEN** `validateportalname` is called with the alias of an existing portal
- **THEN** the answer is 400 with `error` "portalNameExist", the message "Portal already exists" and `variants` listing the taken names

#### Scenario: Name too short

- **WHEN** `validateportalname` is called with "abc"
- **THEN** the answer is 400 with `error` "tooShortError"

#### Scenario: Name with an underscore or a capital letter

- **WHEN** `validateportalname` is called with "My_Portal"
- **THEN** the lower-cased "my_portal" is refused with 400 "portalNameIncorrect"

### Requirement: Abuse protection of registration

Registrations and portal sign-ins from one network address SHALL be counted in a sliding window; above
the installation's limit the answer is 400 "tooMuchAttempts" (sign-in: 403 without a CAPTCHA answer,
401 with a wrong one). On an installation that requires a CAPTCHA, `register` and `provision` SHALL
refuse a missing or wrong `recaptchaResponse` with 400 "recaptchaInvalid" unless a known `appKey` is
sent. An owner address matching the installation's test-address pattern SHALL bypass both.

#### Scenario: Test suite registers hundreds of portals

- **WHEN** the integration tests register one portal per test with the owner address the installation lists as a test address
- **THEN** no registration is refused for too many attempts and no CAPTCHA is demanded

### Requirement: Trial tariff, cache and welcome of a new portal

Right after creation the server SHALL set the portal's Content Security Policy, on a hosted
installation record the portal's domain and region in the hosting cache and its billing key, apply
the installation's trial tariff when one is configured, and, when a password was supplied, hand the
owner the welcome mail through the portal. A portal registered without a password SHALL start with
the wizard pending.

#### Scenario: Welcome mail of a registration with a password

- **WHEN** `register` is called with a password and `skipWelcome` false
- **THEN** the owner receives the welcome mail through the portal and `reference` carries `first=true`
- **AND** with `skipWelcome` true the mail address is returned as `referenceWelcome` instead of being sent

#### Scenario: Registration without a password on a server installation

- **WHEN** a server installation registers a portal with neither `password` nor `passwordHash`
- **THEN** the portal is created with the wizard not completed and the owner has to finish it before working

### Requirement: First-run wizard of a server installation

While the wizard is not completed `getPortalSettings` SHALL hand an anonymous caller a `wizardToken`,
a confirmation link of type `Wizard` for the owner. `completeWizard` SHALL be reached with that link
only, require the portal-settings right (403), set the owner's password and e-mail and the portal
language and time zone, mark the wizard completed, sign the owner in and answer the settings with
`completed` true.

#### Scenario: Body of the wizard call

- **WHEN** `completeWizard` receives `email`, `passwordHash`, `lng`, `timeZone`, `amiId` and `subscribeFromSite`
- **THEN** the owner's password and e-mail are set, and a changed address becomes unconfirmed
- **AND** the portal language and time zone are taken from `lng` and `timeZone`
- **AND** on an Enterprise installation the licence is accepted

#### Scenario: Enterprise installation without a licence file

- **WHEN** `completeWizard` is called on an Enterprise installation without a licence file whose editing service runs an active trial, and the earlier of its end and the installation's own trial end is today or later
- **THEN** the answer is 200 with `completed` true, the licence is accepted and the trial of `branding-and-licensing` "Following the editing service's trial" is in force

#### Scenario: Enterprise installation without a licence file, editing service silent

- **WHEN** `completeWizard` is called on such an installation, the editing service does not answer, the installation's own trial is in force and has not ended, and the editing service last reported an active trial whose end, applied, would leave the installation's trial in force today, or never answered
- **THEN** the answer is 200 with `completed` true, the licence is accepted and the installation keeps its own trial with its current end

#### Scenario: Enterprise installation without a licence file, file still required

- **WHEN** `completeWizard` is called on such an installation in any other case
- **THEN** the call fails as before and the wizard stays open

#### Scenario: Wizard completed

- **WHEN** the owner opens the wizard link and calls `completeWizard` with a valid `email`, a `passwordHash`, `lng` "de-DE" and `timeZone` "Europe/Berlin"
- **THEN** the answer is 200 with `completed` true, `getPortalInformation` reports `language` "de-DE" and the owner is signed in

#### Scenario: Wizard already completed

- **WHEN** `completeWizard` is called on a portal whose wizard is completed
- **THEN** the answer is 409 "Wizard passed." and nothing changes

#### Scenario: Empty password or malformed e-mail

- **WHEN** `completeWizard` is called with `passwordHash` set to an empty string
- **THEN** the answer is 400 "The password is empty." and the wizard stays open
- **AND** a body whose `email` is malformed or missing, or that has no `passwordHash` at all, is refused with 400

### Requirement: Portal information

`getPortalInformation` SHALL answer 200 to every signed-in member and 401 to an anonymous caller. The
owner and a DocSpace admin get the whole record; a Room admin, a User or a Guest get an object in
which only `tenantId` is filled. The call SHALL keep answering while the portal's payment has lapsed.

#### Scenario: Fields of the whole record

- **WHEN** the owner or a DocSpace admin calls `getPortalInformation`
- **THEN** the answer carries `tenantId`, `tenantAlias`, `name`, `ownerId`, `language`, `timeZone`, `industry`, `status`, `statusChangeDate`, `creationDateTime`, `lastModified`, `version`, `mappedDomain` and the trusted domains
- **AND** on a hosted installation with the hosting cache on it also carries `region`

#### Scenario: Owner or DocSpace admin reads the portal

- **WHEN** the owner or a DocSpace admin calls `getPortalInformation`
- **THEN** the answer is 200 with `tenantId` above zero, a non-empty `ownerId`, `language` and `timeZone`, and `creationDateTime` and `lastModified` set

#### Scenario: Lower types get the id only

- **WHEN** a Room admin, a User or a Guest calls `getPortalInformation`
- **THEN** the answer is 200 with `tenantId` above zero, `calls` false, an empty `ownerId` and default `creationDateTime` and `lastModified`

#### Scenario: Anonymous caller

- **WHEN** nobody is signed in and `getPortalInformation` is called
- **THEN** the answer is 401

### Requirement: Portal path

`getPortalPath` SHALL answer, to every signed-in member, 200 with the absolute address of the portal
followed by the optional `virtualPath`; without `virtualPath` the portal's own address. Anonymous: 401.

#### Scenario: Owner asks for a section address

- **WHEN** the owner calls `getPortalPath` with `virtualPath` "/rooms"
- **THEN** the answer is 200 with an `http(s)://<portal>/rooms` string

#### Scenario: Every member may read it

- **WHEN** a DocSpace admin, a Room admin, a User or a Guest calls `getPortalPath` without a path
- **THEN** the answer is 200 with an `http(s)://` address; an anonymous caller gets 401

### Requirement: Looking up a portal account

`getUserById` (`portal/users/{userId}`) SHALL return the account in the internal user format to a
caller allowed to view that account, answer 403 "Access denied" to a User or a Guest for any id but
their own and to a Room admin for a guest they have no relation with, and 404 "User not found" for a
system account. The counts `getPortalUsersCount` and `getPortalUsedSpace` need the portal-settings
right (403 "Access denied", anonymous 401) and are specified in `quotas`.

#### Scenario: Counts need the settings right

- **WHEN** a Room admin, a User or a Guest calls `getPortalUsersCount`
- **THEN** the answer is 403 "Access denied", while the owner and a DocSpace admin get the number of active accounts

### Requirement: Renaming a portal

`PUT portal/portalrename` with `alias` SHALL require the portal-settings right (403), a server
installation or a tariff with customization (else 402), and a non-empty `alias` without whitespace
(400). The trimmed, lower-cased name SHALL pass the portal-name rules (400 with the rule's message);
then the alias changes, every other active member is signed out and the caller's session ends.

#### Scenario: What follows a rename

- **WHEN** the alias has changed
- **THEN** the audit event "Portal renamed" is written and the Content Security Policy and the hosting cache follow the new domain
- **AND** renaming the portal to the name it already has returns an empty string and changes nothing

#### Scenario: Owner renames the portal

- **WHEN** the owner calls `PUT portal/portalrename` with `alias` "New-Name" and the name is free
- **THEN** the answer is 200, `getPortalInformation` on the new address reports `tenantAlias` "new-name" and every other member has been signed out

#### Scenario: Name taken

- **WHEN** the owner renames the portal to the alias of another portal
- **THEN** the answer is 400 and the alias is unchanged

#### Scenario: Hosted portal without customization

- **WHEN** the owner of a hosted portal on a tariff without customization calls `PUT portal/portalrename`
- **THEN** the answer is 402 "Your pricing plan does not support this option"

### Requirement: Status values of a portal

A portal SHALL be in exactly one status: Active, Suspended, Remove pending, Transfering, Restoring,
Migrating, Encryption or Blocked; `getPortalInformation` SHALL report it as `status` and the moment it
last changed as `statusChangeDate`, and `getPortalSettings` as `tenantStatus`. A portal that is not
Active SHALL refuse every request but a short list of operations allowed in that status, with 404 or
403 depending on the status.

#### Scenario: What each status lets through

- **WHEN** a portal is Suspended or Remove pending
- **THEN** every request answers 404 but the ones marked as allowed while suspended: `continuePortal` and the colour theme
- **AND** a Blocked portal answers 404 to everything but the ones allowed while blocked: `unblockPortal` and the colour theme
- **AND** a Transfering, Restoring or Encryption portal answers 403 to everything but the progress, settings, theme, logo, build and `@self` paths
- **AND** there a signed-in user's live-update connection opens, and a share visitor's does not

#### Scenario: Blocked portal answers almost nothing

- **WHEN** a portal is Blocked and a client calls `getSupportedCultures` and `getPortalColorTheme`
- **THEN** the cultures answer 404 and the colour theme 200

#### Scenario: Suspended portal

- **WHEN** a portal is Suspended and a member calls `getPortalInformation`
- **THEN** the answer is 404 until `continuePortal` is called with the owner's link

### Requirement: Confirmation links of the lifecycle flows

The lifecycle operations that change a portal SHALL be authorized by a confirmation link mailed to
the portal owner rather than by a session. The link's `type`, `key`, `uid` and `encemail` travel in
the `confirm` header, the link is valid for the installation's e-mail-link period (7 days by default)
and signs its holder in as the owner for that call; a missing or wrong link SHALL answer 401, an
ordinary sign-in token 403.

#### Scenario: One link type per operation

- **WHEN** a lifecycle operation is called with a confirmation link
- **THEN** `suspendPortal` accepts a PortalSuspend link, `continuePortal` PortalContinue, `deletePortal` PortalRemove, `updatePortalOwner` PortalOwnerChange, `unblockPortal` PortalUnblock and `completeWizard` Wizard, and no other type

#### Scenario: Ordinary token instead of the link

- **WHEN** the owner, signed in normally, calls `updatePortalOwner`, `unblockPortal` or `suspendPortal` without a confirmation link
- **THEN** the answer is 403, and 401 when nobody is signed in

#### Scenario: Link of another kind

- **WHEN** a PortalContinue link is sent to `suspendPortal`
- **THEN** the answer is 401

### Requirement: Asking for the portal to be suspended

`sendSuspendInstructions` SHALL require the portal-settings right and the caller to be the portal
owner: a DocSpace admin, a Room admin, a User or a Guest get 403 "Access denied", anonymous 401. It
SHALL mail the owner the deactivation letter with the PortalSuspend and PortalContinue links, change
nothing else and answer 200 without a body. On a server installation the last space with full access
cannot be suspended (400).

#### Scenario: Owner asks

- **WHEN** the owner calls `sendSuspendInstructions`
- **THEN** the answer is 200 and the portal stays Active

#### Scenario: Audit, lapsed payment and rate limit of the request

- **WHEN** the owner's request has been accepted
- **THEN** the audit event "Owner sent portal deactivation instructions" is written
- **AND** the call keeps working while the portal's payment has lapsed
- **AND** it is limited to 5 calls per 15 minutes, the sixth answering 429

#### Scenario: DocSpace admin asks

- **WHEN** a DocSpace admin calls `sendSuspendInstructions`
- **THEN** the answer is 403 "Access denied"

#### Scenario: Other members and anonymous

- **WHEN** a Room admin, a User or a Guest calls `sendSuspendInstructions`, or nobody is signed in
- **THEN** the answer is 403 "Access denied", 401 for the anonymous caller

### Requirement: Suspending and continuing a portal

`suspendPortal` with the PortalSuspend link SHALL check again that the link's account is the owner
(403 "Access denied") and that it is not the last full-access space of a server installation (400),
then set the status to Suspended with the current `statusChangeDate`; content, rooms and accounts
stay. `continuePortal` with the PortalContinue link SHALL set the status back to Active and answer
200; an already active portal is left active. Both answer without a body.

#### Scenario: Side effects of suspending and continuing

- **WHEN** the portal is suspended
- **THEN** the audit event "Portal deactivated" is written and the portal's base domain is refreshed
- **AND** when it is continued the Content Security Policy is re-applied

#### Scenario: Owner suspends and brings the portal back

- **WHEN** the owner opens the suspend link, then the continue link from the same letter
- **THEN** after the first call `getPortalInformation` answers 404 and after the second it answers 200 with `status` Active and the content unchanged

#### Scenario: Repeating the suspend link

- **WHEN** the suspend link is used again within its validity, after the portal was continued
- **THEN** the portal is Suspended again with a new `statusChangeDate`
- **AND** while the portal is still suspended the same call answers 404, since `suspendPortal` is not allowed on a suspended portal

### Requirement: Asking for the portal to be deleted

`sendDeleteInstructions` SHALL require the portal-settings right and the owner: a DocSpace admin, a
Room admin, a User or a Guest get 403 "Access denied", anonymous 401; the last full-access space of a
server installation 400. It SHALL mail the owner the deletion letter with the PortalRemove link,
change nothing, write no audit event and answer 200 without a body.

#### Scenario: Owner asks

- **WHEN** the owner calls `sendDeleteInstructions`
- **THEN** the answer is 200 and the portal stays Active

#### Scenario: Auto-renew note, lapsed payment and rate limit of the request

- **WHEN** a hosted portal has payments and is not on trial
- **THEN** the deletion letter carries the auto-renew note
- **AND** the call keeps working while the portal's payment has lapsed
- **AND** it is limited to 5 calls per 15 minutes

#### Scenario: DocSpace admin asks

- **WHEN** a DocSpace admin, a Room admin, a User or a Guest calls `sendDeleteInstructions`
- **THEN** the answer is 403 "Access denied"; an anonymous caller gets 401

### Requirement: Deleting a portal

`deletePortal` with the PortalRemove link SHALL check the owner (403) and the last-space rule (400),
rename the alias to `<alias>_deleted` (a number appended while taken), set the status Remove pending
and queue the purge: the portal's files in the storage (an uploaded import backup: data-import, "Uploads
left behind"), the database row and the search index. It
SHALL answer 200 with the address of the "registration cancelled" feedback page. Nothing can undo it.

#### Scenario: What else the deletion does

- **WHEN** the portal is set to Remove pending
- **THEN** its OAuth clients are removed and its domain is dropped from the hosting cache and the CSP cache
- **AND** the owner is mailed "has been deleted" and, for a paying hosted portal, so is the support address
- **AND** the audit event "Portal deleted" is written

#### Scenario: OAuth service does not answer

- **WHEN** the OAuth service does not answer while `deletePortal` deletes the portal's OAuth apps
- **THEN** the answer is 502 and the portal is not deleted

#### Scenario: Owner confirms the deletion

- **WHEN** the owner opens the PortalRemove link
- **THEN** the answer is 200 with the feedback address, the portal stops being served under its old address at once and its name is free to register again, and shortly afterwards the portal's files, database rows and search entries are gone

#### Scenario: Letter failure does not stop the removal

- **WHEN** the deletion letters cannot be sent
- **THEN** the portal is still set to Remove pending and the purge still starts

### Requirement: Immediate deletion for test portals

`DELETE portal/deleteportalimmediately` SHALL let a signed-in owner delete the portal without a link
when the owner's e-mail matches the installation's test-address pattern, doing what `deletePortal`
does and answering 200 with the feedback address. Any other owner SHALL get 403 "Access denied", a
non-owner 403, anonymous 401. The operation is not in the published API document.

#### Scenario: Test owner removes the portal

- **WHEN** the signed-in owner of a portal registered with a test address calls `DELETE portal/deleteportalimmediately`
- **THEN** the answer is 200 and the portal is Remove pending

#### Scenario: Ordinary owner

- **WHEN** an owner whose address is not a test address calls it
- **THEN** the answer is 403 "Access denied" and nothing changes

### Requirement: Removing and switching a portal through the system API

On a server installation `remove` (by `portalName` or `tenantId`) SHALL delete a portal whose wizard
is not completed at once and otherwise mail the owner the PortalRemove link, answering 200 with the
`tenant` and `removed` (true only for the immediate case). `status` SHALL set Active for `status`
Active and Suspended for anything else. `get` SHALL list Active portals. On a hosted installation all
three answer 403 "Method for server edition only.".

#### Scenario: Refusals of remove and statistics of get

- **WHEN** `remove` names the last full-access space of a server installation
- **THEN** the answer is 400 "The last full access space cannot be deleted."
- **AND** a missing or unknown name answers 400
- **AND** `get` with `statistics` true adds the owner, the usage and the wizard state of every portal

#### Scenario: Portal that never finished the wizard

- **WHEN** `remove` names a server-installation portal whose wizard is not completed
- **THEN** the answer is 200 with `removed` true and the portal is gone without a letter

#### Scenario: Working portal

- **WHEN** `remove` names a portal whose wizard is completed
- **THEN** the answer is 200 with `removed` false, the owner receives the deletion letter and the portal stays Active

#### Scenario: Hosted installation

- **WHEN** a hosted installation receives `remove`, `status` or `get`
- **THEN** the answer is 403 "Method for server edition only."

### Requirement: Asking for the owner to be changed

`sendOwnerChangeInstructions` with `ownerId` SHALL require the portal-settings right (Room admin,
User, Guest 403; anonymous 401) and refuse a guest as the new owner with 403 and an owner whose own
e-mail is not confirmed with 400. Only the owner naming an active, existing member starts the
transfer and gets 200 with `status` 1. A DocSpace admin, or an inactive or unknown member, get 200
with `status` 0 and the localized refusal.

#### Scenario: Owner starts the transfer

- **WHEN** the owner calls `sendOwnerChangeInstructions` naming an active User
- **THEN** the PortalOwnerChange letter goes to the owner's address and "Owner sent change owner instructions" is written
- **AND** the answer is 200 with `status` 1 and a `message` carrying that address in a `mailto:` anchor

#### Scenario: Room admin, User or Guest

- **WHEN** a Room admin, a User or a Guest calls `sendOwnerChangeInstructions` naming a User
- **THEN** the answer is 403

#### Scenario: Anonymous

- **WHEN** nobody is signed in and `sendOwnerChangeInstructions` is called
- **THEN** the answer is 401

#### Scenario: DocSpace admin who is not the owner

- **WHEN** a DocSpace admin calls `sendOwnerChangeInstructions` naming an active User
- **THEN** the answer is 200 with `status` 0 and "Access denied" as `message`, and no letter is sent

### Requirement: Confirming the owner change

`updatePortalOwner` with `ownerId` SHALL be reached with a valid PortalOwnerChange link only (403 with an
ordinary token, 401 without one); a link whose address is no longer the owner's, or whose new-owner account
is gone or terminated, is not valid (401, which is what a replayed link gets). The named member SHALL exist,
be active and not a guest, and `encemail` SHALL be the owner's (404 for an unknown `ownerId`, 403 otherwise). Then
`ownerId` changes and the answer is 200 without a body.

#### Scenario: Promotion, audit and the previous owner

- **WHEN** the named member is not a DocSpace admin
- **THEN** the member is promoted to DocSpace admin first, and 402 is answered when no paid seat is left
- **AND** once `ownerId` has changed the audit event "Owner updated" is written
- **AND** the previous owner keeps the account as a DocSpace admin

#### Scenario: New owner refused

- **WHEN** `ownerId` names no account, or names a guest or a disabled member
- **THEN** the answer is 404 for the unknown id and 403 otherwise, and `ownerId` of the portal does not change

#### Scenario: Room admin, User or Guest with a token

- **WHEN** a Room admin, a User or a Guest calls `updatePortalOwner`
- **THEN** the answer is 403

#### Scenario: Anonymous

- **WHEN** nobody is signed in and `updatePortalOwner` is called
- **THEN** the answer is 401

#### Scenario: Owner confirms

- **WHEN** the owner opens the link and `updatePortalOwner` names the active User the letter was issued for
- **THEN** the answer is 200, `getPortalInformation` reports that user as `ownerId`, their type is DocSpace admin and the previous owner is a DocSpace admin

### Requirement: Blocking an idle or unpaid portal on a hosted installation

A daily job SHALL block a free portal with no sign-in or audit activity for 60 days, a portal whose
paid tariff lapsed 90 days after the due date, and either one with money left in its wallet after
365 days; a portal with a paid tariff or a paid add-on, and one on a reserved domain, SHALL be left
alone. Blocking sets the status Blocked, writes "Portal blocked" and mails the owner (and support for
a paying category); the warning letters are in `notifications`.

#### Scenario: Where the count starts

- **WHEN** the job computes the age of a portal
- **THEN** it counts from the last activity, the due date, the last status change or the start of the policy, whichever is later

#### Scenario: Free portal idle for two months

- **WHEN** a free portal has had no activity for 60 days and the job runs
- **THEN** the portal is Blocked, the owner receives the blocked letter and the portal answers 404 to ordinary requests

#### Scenario: Paying portal

- **WHEN** a portal on a paid tariff has had no activity for a year
- **THEN** nothing happens to it

#### Scenario: Activity restarts the count

- **WHEN** a member signs in to a warned free portal
- **THEN** the count starts again from that day and the earlier warning no longer leads to a block

### Requirement: Unblocking a portal with the owner's link

`unblockPortal` (`PUT portal/unblock`) SHALL be reached with the PortalUnblock link from the blocked
letter, which is issued to the owner only and tied to the day of the block. On a Blocked portal it
SHALL set the status Active, reset the retention record, re-apply the Content Security Policy, write
"Portal unblocked" and answer 200 without a body. A link for another block, a link on a portal that is
not blocked, and a missing link SHALL answer 401; an ordinary sign-in token 403.

#### Scenario: Owner unblocks the portal

- **WHEN** the owner opens the unblock link of the current block
- **THEN** the answer is 200, the portal is Active and answers as before, and the same link used again answers 401

#### Scenario: Link of an earlier block

- **WHEN** an unblock link mailed for an earlier block is used while the portal is blocked again
- **THEN** the answer is 401 and the portal stays Blocked

#### Scenario: Not blocked

- **WHEN** an unblock link is used on an Active portal, or `unblockPortal` is called with the owner's ordinary token
- **THEN** the answers are 401 and 403

### Requirement: Removing a blocked portal at the end of its retention

A Blocked portal nobody unblocks SHALL be removed by the daily job 30 days after the block (free) or
90 days (lapsed tariff or wallet balance), the owner having been reminded a week (and, for the 90-day
cases, a month) before; a late reminder moves the removal back so the week is kept. A portal
unblocked after the job read it SHALL NOT be removed, and the retention of a block SHALL NOT change
when the wallet empties.

#### Scenario: What the removal does

- **WHEN** the retention of a Blocked portal has run out
- **THEN** the job does what `deletePortal` does, with the alias `<alias>_auto_deleted`
- **AND** the owner receives the "deleted" letter and, for a lapsed tariff, the support address receives the support letter

#### Scenario: Free portal nobody unblocks

- **WHEN** a free portal has been Blocked for 30 days
- **THEN** the portal becomes Remove pending, its purge starts and the owner receives the deleted letter

#### Scenario: Unblocked meanwhile

- **WHEN** the owner unblocks the portal after the job read it as Blocked on its removal day
- **THEN** the removal is skipped and the portal stays Active
