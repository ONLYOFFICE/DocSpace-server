# Design

## Context

`updateMember` splits on whose account it is: on one's own account it applies the names and the other profile fields, on another account only `disable` and `isUser`. Who may call it for another account is decided before that split and stays as it is (`people-and-groups`, "Nobody else edits the Owner"; the role checks of the operation). The names are validated by the same check on one's own account ("Editing a profile").

## Goals / Non-Goals

**Goals:**
- Apply `firstName` and `lastName` to another account while its activation status is Pending, with the validation of one's own names.

**Non-Goals:**
- No other field of another account (location, comment, contacts, groups, avatar) becomes editable.
- No change of who may edit whom.
- No change for accounts that are not Pending, LDAP and SSO accounts.

## Decisions

- **Pending as the condition.** An invited account and a profile created through the API are Pending, and their names usually come from the administrator who invited the person or the service that created the profile. A Pending person who signs in may already have renamed themselves; the administrator can then rename them again, which the services that manage such profiles need. With any other status an administrator still cannot change the names: an account the person registered through the invitation link has names of the person's own, whatever its status. Alternative: any account an administrator may edit; rejected, it would let an administrator rename people who chose their names. Alternative: `NotActivated` too, which a profile gets when an administrator changes its email; rejected, an account the person registered themselves has that status as well.
- **Ignore, not refuse, for accounts that are not Pending.** The call keeps answering 200 and ignoring the names of such an account. Alternative: 400 when names are sent; rejected, the web client sends the whole profile, names included, when it changes another account.
- **An invitation nobody accepted is recognised without its names.** `updateUserStatus` restored `Pending` only for an account with empty names. An account with the Pending activation status and no password is such an invitation too; a profile created through the API always has a password, given or generated, so it stays `Active`, also after an administrator resent it the invitation.
- **Validation before anything is stored.** Invalid names answer 400 before the status, the type or the names are saved, as on one's own account.

## Risks / Trade-offs

- [An administrator renames an invited person to a misleading name before they activate] → the invited person sets their own names on the activation page, which already sends them; the audit records `UserUpdated` with the caller.
- [Every profile an admin creates through the API stays Pending, also one created through `POST api/2.0/people/active` and one that has signed in with a password; a person who registers through the portal's invitation link is not Pending] → found by the tests: `InviteContact` of the suites is such a profile, so the test for an account the admin may not rename registers through the invitation link.
- [The web client sends the names the profile already has when it changes another account, which for an invitation are empty] → a sent name equal to the stored one is no change and is not validated, so disabling an invited account does not answer 400.
- [A profile created through the API stays Pending after its first sign-in with a password] → the rule then applies for as long as the profile is Pending; that is what a service that manages such profiles needs, and it is written in the requirement as the activation status, not as "before the first sign-in".
