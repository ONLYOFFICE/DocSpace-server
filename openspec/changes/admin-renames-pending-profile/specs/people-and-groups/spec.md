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

#### Scenario: Rights stay as they are

- **WHEN** a Room admin sends new names for a User whose invitation is not accepted yet
- **THEN** the answer is 403, as for any other change of that account
