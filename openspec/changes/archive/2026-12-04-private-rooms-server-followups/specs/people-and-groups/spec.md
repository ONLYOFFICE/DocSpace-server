# Spec Delta: people-and-groups

## MODIFIED Requirements

Current text, quoted from `openspec/specs/people-and-groups/spec.md` at `f26adf1849`:

> ### Requirement: Starting a data removal
>
> `startRemove` SHALL queue the erasure of a disabled user's data and return the running job. The rooms of that user SHALL pass to the Owner. The Owner, the caller, an account that is not disabled or an unknown ID SHALL answer 400; a non-administrator SHALL get 403.
>
> #### Scenario: Room owner removed
>
> - **WHEN** the data of a disabled DocSpace admin or Room admin who owns a room is removed
> - **THEN** the job runs to completion and the room's `ownedBy` is the Owner

### Requirement: Starting a data removal

`startRemove` SHALL queue the erasure of a disabled user's data and return the running job. The rooms of that user SHALL
pass to the Owner, except a private room, which follows the `private-rooms` requirement "A deleted user's private room goes
to someone holding a key". The Owner, the caller, an account that is not disabled or an unknown ID SHALL answer 400; a
non-administrator SHALL get 403.

#### Scenario: Room owner removed

- **WHEN** the data of a disabled DocSpace admin or Room admin who owns a room is removed
- **THEN** the job runs to completion and the room's `ownedBy` is the Owner
