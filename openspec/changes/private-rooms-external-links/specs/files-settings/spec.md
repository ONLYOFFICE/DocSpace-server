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
