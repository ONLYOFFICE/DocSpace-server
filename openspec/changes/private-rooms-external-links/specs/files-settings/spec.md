# Spec Delta: files-settings

## ADDED Requirements

### Requirement: Links of an item of a private room

On an item of a private room, `setFileExternalLink`, `setFolderPrimaryExternalLink`, `createFilePrimaryExternalLink` and
`createFolderPrimaryExternalLink` SHALL follow the `private-rooms` requirements of its links instead of the requirements
on setting and reading external links above. The room owner and room managers set and revoke them. A primary-link read
never creates a link there.

#### Scenario: Primary link of a private room

- **WHEN** the owner asks for the primary external link of a private room
- **THEN** the answer is 403 and the room has no link, while an ordinary room gets its primary link from the same call
