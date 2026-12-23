# Spec Delta: files-settings

## ADDED Requirements

### Requirement: Links of an item of a private room

On an item of a private room, `setFileExternalLink`, `setFolderPrimaryExternalLink`, `createFilePrimaryExternalLink` and
`createFolderPrimaryExternalLink` SHALL follow the `private-rooms` requirements of its links instead of the requirements
on setting and reading external links above. The room owner and room managers set and revoke them.

#### Scenario: Primary link of a file of a private room

- **WHEN** the room owner calls `createFilePrimaryExternalLink` on an encrypted file of a private room with the key
  material of the link
- **THEN** the answer is 200 with a primary link of Read access, and the file has that one link

#### Scenario: Revocation by a content creator

- **WHEN** a content creator of a private room revokes a link of a file there with `setFileExternalLink`
- **THEN** the answer is 403 and the link stays, while the room owner's revocation of the same link removes it

## MODIFIED Requirements

### Requirement: Setting an external link of a file

`setFileExternalLink` SHALL create the link when `linkId` is unused or empty, including with exactly the given id,
rewrite it when `linkId` exists, and revoke it when `access` is None. It requires the right to share the file. An
`expirationDate` in the past SHALL leave the stored date of the link unchanged: a new link gets none, and an expired link
stays expired.

#### Scenario: Created

- **WHEN** a file's owner of any non-guest role sends `access` Read with `title`, `denyDownload`, `internal`, a future `expirationDate` or a `password`
- **THEN** the answer reflects those values

#### Scenario: Expired link sent back with its date

- **WHEN** the owner sends an expired link back with the past `expirationDate` it reads
- **THEN** the answer is 200, and the link keeps that date and stays expired

#### Scenario: Access not available for links

- **WHEN** `access` is ReadWrite
- **THEN** the answer is 403

#### Scenario: Refused callers

- **WHEN** an anonymous caller, a user or DocSpace administrator without access to a private file, or any caller with an unknown file asks
- **THEN** the answer is 401, 403 or 404 respectively

### Requirement: Setting an external link of a folder or room

`setFolderPrimaryExternalLink` SHALL create, rewrite or revoke a link as `linkId` and `access` say, keeping the id when
it rewrites. An `expirationDate` in the past SHALL leave the stored date of the link unchanged: a link without a date
keeps none, and an expired link stays expired. Revoking SHALL answer 200 with no `response`.

#### Scenario: Fields updated

- **WHEN** a room manager updates `access`, `title`, `password`, `denyDownload`, `internal` or `expirationDate` of a link
- **THEN** the answer and later reads show the new values with the same link id

#### Scenario: Past expiration

- **WHEN** `expirationDate` lies in the past for a link without an expiration date
- **THEN** the link has no expiration date and `isExpired` is false

#### Scenario: Expired link sent back with its date

- **WHEN** a room manager sends an expired link back with the past `expirationDate` it reads
- **THEN** the link keeps that date and stays expired

#### Scenario: Refused requests

- **WHEN** `access` is ReadWrite, or the caller has content-creator or read access or is a guest or a room administrator outside the room
- **THEN** the answer is 403; an anonymous caller gets 401 and an unknown folder 404
