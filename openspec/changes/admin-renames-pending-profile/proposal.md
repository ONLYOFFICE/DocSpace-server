# Proposal

## Why

A service that creates portal profiles through the API (an invitation, or a profile created with a password) cannot correct a name it got wrong: `updateMember` for another account applies only `disable` and `isUser` and answers 200 while it ignores the names. Today the only way out is to delete the profile and create it again, which is possible only while the profile holds no files. A profile stays pending until the person confirms their email, also when they already sign in with a password. Until then the administrator may correct the names; a pending person who renamed themselves can be renamed again by the administrator, which is accepted for the profiles such a service manages.

## What Changes

- `updateMember` (`PUT api/2.0/people/{userId}`) on another account whose activation status is Pending applies `firstName` and `lastName`, validated as for one's own profile (400 "Incorrect firstname or lastname" for an invalid pair). The other fields stay ignored for another account, as today.
- The rights do not change: the caller must already be allowed to edit that account under the existing rules (a DocSpace admin; only the Owner edits a DocSpace admin; nobody else edits the Owner). An LDAP or SSO account keeps its names, as on its own profile.
- An account that is not Pending (activated, or registered by the person through the portal's invitation link) keeps today's behaviour: the names of another account are ignored. A sent name equal to the stored one is no change, so a client that sends the whole profile is not refused for the empty names of an invitation.
- A changed name goes through the same `changed` path as `disable`: `user.updated`, the user socket update and the `UserUpdated` audit record (the webhook: `WebhookUserPayloadTests.cs::UserUpdated_PendingAccountRenamedByTheOwner_IsPublished`; the audit record: `UpdateMemberTests.cs::UpdateMember_PendingAccountRenamed_RecordsAUserUpdatedEvent`; the socket update is CODE-ONLY, `UserController.cs::UpdateMember`).

## Capabilities

### New Capabilities

None.

### Modified Capabilities

- `people-and-groups` (found by `updateMember`, `PUT api/2.0/people/{userId}`): a new requirement "Names of another account that is not activated yet". "Editing a profile" and "Nobody else edits the Owner" keep their text; the remarks of `updateMember` that say every other field is ignored for another account change.
- `webhooks-and-api-keys`: "Which actions emit which events, and to whom", whose scenario "Conditions of the file, room and account events" says `updateMember` raises `user.updated` for another account only for `disable` or a type change by `isUser`; the names of a Pending account join that list.

## Breaks current behaviour

- **`updateMember` for another account** (the remarks of the operation, and the `updateMember` condition of webhooks-and-api-keys "Which actions emit which events, and to whom"): a DocSpace admin or the Owner who sends `firstName`/`lastName` for another account in the Pending status sees them stored and returned, where today the old names come back. An invalid pair for such an account answers 400 where today it answers 200 and ignores it. Who is affected:
  - the web client (`../client`): it sends names for another account only from the profile it shows (`TargetUserStore.updateProfile`), with the names the profile already has, so nothing changes for it; the activation page calls the endpoint for the person's own account;
  - the published SDKs and the OpenAPI document: no field or status code is added (400 is declared already); the remarks and the `[RaisesWebhook]` condition of `updateMember` change, so the documents are re-emitted;
  - webhooks: `user.updated` is now raised also when the names of another, pending account change; the payload is unchanged;
  - socket events: the existing user update event is sent in that case too;
  - backup and restore, the portal migration, stored data: none; the names are the existing columns.

## Deviations

None of `openspec/deviations.md` is touched.

## Impact

- `products/ASC.People/Server/Api/UserController.cs::UpdateMember` and its remarks, `[RaisesWebhook]` and `[SwaggerResponse(400)]` texts.
- `products/ASC.People/Tests`: integration tests of the new rule and of the cases that keep today's behaviour.
- `openspec/specs/people-and-groups/spec.md` and `verification.md` through the delta.
