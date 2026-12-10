## ADDED Requirements

### Requirement: The portal address of a folder of a private room is under the encrypted rooms section

Wherever the server writes the portal address of a private room or of a folder inside one, it SHALL write
`encrypted-rooms/<id>/filter?folder=<id>`: in the letters of a share and of a mention, in
`editorConfig.customization.goback.url` of `openEditFile`, in the links of audit events and in the redirects of the
file handler. Addresses of other rooms keep their form.

#### Scenario: Letter of a share of a folder of a private room

- **WHEN** a folder of a private room, or the room itself, is shared with a user and the letter is sent
- **THEN** the link of the letter is `encrypted-rooms/<id>/filter?folder=<id>` on the portal, with the id of that folder or room in both places

#### Scenario: Back link of the editor

- **WHEN** a member opens an encrypted file of a private room with `openEditFile` and the answer carries a back link to the folder
- **THEN** `editorConfig.customization.goback.url` is `encrypted-rooms/<id>/filter?folder=<id>` on the portal

#### Scenario: A room that is not private

- **WHEN** the server writes the address of a folder of an ordinary room
- **THEN** the address is `rooms/shared/<id>/filter?folder=<id>`, as before

## MODIFIED Requirements

### Requirement: A link of a private item opens the visitor's page

`shareLink` of a link of a private item SHALL be the address of the visitor's page, `share/encrypted?key=<key>` for a room
or a file and `share/encrypted?key=<key>&folder=<id>` for a folder, whatever the file type; the address of an ordinary
link, its download address and the editor page MUST NOT be used for it. Ordinary links keep their addresses.

#### Scenario: Link of a document

- **WHEN** a manager sets a link with key material on an encrypted docx
- **THEN** `shareLink` is `share/encrypted?key=<key>`, and the short address redirects there, not to the editor

#### Scenario: Link of a folder

- **WHEN** a manager sets a link with key material on a folder of a private room
- **THEN** `shareLink` is `share/encrypted?key=<key>&folder=<id>` with the folder's id

#### Scenario: Ordinary link

- **WHEN** a link is set on an item outside private rooms
- **THEN** its `shareLink` is the address it had before this change

### Requirement: The page of a link visitor admits no third-party script

The page that opens a link of a private item SHALL be served with a Content-Security-Policy whose script and connect sources
are only the portal, its storage and its Document Server. The domains of the CSP settings, plugins, support chat and tag
manager MUST NOT be in it. Every other page SHALL keep the portal's policy. `GET security/csp`
SHALL return that value as `privateLinkHeader` beside `header`, and the proxy SHALL serve the page with it.

#### Scenario: Portal with extra domains

- **WHEN** the portal's CSP settings list a domain and `GET security/csp` is read
- **THEN** `privateLinkHeader` does not list the domain, while `header`, the policy of every other page, lists it

#### Scenario: The page itself

- **WHEN** the portal's CSP settings list a domain and a visitor loads `share/encrypted` through the proxy
- **THEN** the page's policy does not list the domain, while another page of the portal lists it

#### Scenario: The former address of the page

- **WHEN** the portal's CSP settings list a domain and, in version 4.1, a visitor loads `share/private` through the proxy
- **THEN** the page's policy does not list the domain, as on `share/encrypted`

### Requirement: The portal switches external links of private rooms

A portal setting, on by default, SHALL allow external links of private items; only the portal owner and DocSpace admins
SHALL change it (`PUT files/settings/external/encrypted`), and `getFilesSettings` SHALL report it as `privateRoomLinks`. While it is off, setting such a link MUST answer 403 and an existing
one MUST be served as an invalid link; nothing is deleted.

#### Scenario: Setting off

- **WHEN** the setting is off and a room manager sets a link on a private item
- **THEN** the answer is 403

#### Scenario: Changed by somebody else

- **WHEN** a room manager who is not a DocSpace admin changes the setting
- **THEN** the answer is 403

#### Scenario: Setting on again

- **WHEN** the setting is turned on again
- **THEN** the links stored before are served as they were
