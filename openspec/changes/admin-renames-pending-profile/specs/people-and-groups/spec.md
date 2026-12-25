# Spec Delta

## ADDED Requirements

### Requirement: Names of another account that is not activated yet

`updateMember` for another account whose activation status is Pending SHALL apply `firstName` and `lastName` that differ from the stored ones when the caller may edit that account, validated as for one's own names. A name equal to the stored one SHALL be no change. With any other activation status the names of another account SHALL be ignored. An LDAP or SSO account SHALL keep its names.

#### Scenario: Admin corrects the names of an invited account

- **WHEN** a DocSpace admin sends new letters-only `firstName` and `lastName` for a User whose invitation is not accepted yet
- **THEN** the answer is 200 with both names and `displayName` built from them, and reading the profile returns them

#### Scenario: Invalid names for an invited account

- **WHEN** a DocSpace admin sends `firstName` `12345` for a User whose invitation is not accepted yet
- **THEN** the answer is 400 "Incorrect firstname or lastname" and the stored names stay

#### Scenario: Account the person registered themselves

- **WHEN** a DocSpace admin sends new names for a User who registered through the portal's invitation link with names of their own
- **THEN** the answer is 200 and holds the old names

#### Scenario: Whole profile sent back with disable

- **WHEN** the Owner disables a User whose invitation is not accepted yet and sends the empty `firstName` and `lastName` the account has
- **THEN** the answer is 200, the account is `Terminated` and its names stay empty

#### Scenario: Email changed by an administrator

- **WHEN** a DocSpace admin changes the email of a User whose profile was created with a password, with `sendEmailChangeInstructions`, and then sends new names for the User
- **THEN** the answer is 200 and holds the old names, because the activation status is `NotActivated`

#### Scenario: Rights stay as they are

- **WHEN** a Room admin sends new names for a User whose invitation is not accepted yet
- **THEN** the answer is 403, as for any other change of that account

### Requirement: Enabling an account whose invitation was not accepted

When `updateUserStatus` with `Active` enables a disabled account that was invited by e-mail and never accepted the invitation, the account SHALL get the `Pending` status again, whether or not an administrator gave it names, while the audit trail holds the record of the invitation. An account that has a password and names SHALL become `Active`.

#### Scenario: Invited account with names from an administrator

- **WHEN** the Owner invites a User by e-mail, gives the account names, disables it and enables it again
- **THEN** the answer holds the account with `status` Pending

#### Scenario: Profile created with a password

- **WHEN** the Owner resends the invitation to a User whose profile was created with a password, disables the account and enables it again
- **THEN** the answer holds the account with `status` Active

## MODIFIED Requirements

### Requirement: Disabling and re-enabling accounts

`updateUserStatus` SHALL set the given status on the listed accounts and return them with their type flags unchanged, except as "Enabling an account whose invitation was not accepted" states. The permissions are in `user-type-permissions`.

#### Scenario: Owner disables one account of each type

- **WHEN** the Owner sends a Guest, a User, a Room admin and a DocSpace admin with status Terminated
- **THEN** the answer lists the four with `status` Terminated and each keeps its type flag
