# Design

## Context

The audit trail hides a private room's titles on read: each stored event lists the titles it has to hide, and the converter
of `ASC.AuditTrail` replaces them with one neutral title before the event is shown or put into a report
(`private-rooms` "Titles in the audit trail"; `history-and-audit` "What the audit trail records" sends titles there).
The letters do the same with their own resource (`private-rooms` "Titles in letters"). The neutral title and the other texts
that name the room type are resource strings with translations in 29 cultures. See proposal.md for why they change.

## Goals / Non-Goals

**Goals:**

- One term, "Encrypted room", in the server texts users read that name the room type (the audit trail, letters and
  pushes, error messages of Files), in English and in each server culture that translates the text, worded as the web
  client words it in that language.
- The audit mask keeps hiding a title wherever it stands, also glued to other characters, except inside the user ids,
  user names, emails and group names of an event.

**Non-Goals:**

- Renaming API names, enum members, resource keys or settings (`private`, `PrivateRooms`, `PrivacyRoom*`).
- The legacy desktop `Privacy` folder title.
- API documentation texts and log messages, which name the API's `private` feature.
- The cultures the client has and the server lacks (`lo-LA`, `si`).

## Decisions

1. **Change the resource values, not the keys.** Keys stay (`PrivateRoomTitle`, `PrivacyRoomKey*`,
   `ErrorMessage_PrivateRoom*`), so no code that reads them changes; the `.Designer.cs` doc comments that quote the English
   value are updated by hand, because the build does not regenerate them. Alternative, renaming the keys: churn in code and
   in every culture file for no visible gain.
2. **Translations come from the client.** For each culture the term is taken from `../client/public/locales/<culture>/Common.json`
   (`NewPrivateRoom`, `CreatePrivateRoom`, `EditPrivateRoom`, `Private`, `EncryptionKeys`), so the server and the client use
   the same word. In a sentence the existing server translation is kept and only its word for the room type is replaced by
   the client's, in the case and number the sentence needs. Alternative, leaving cultures to translators: the audit trail
   and the letters would keep "private" in 29 languages after the English fix.
3. **Key events name the key, not the room.** "Encryption key {0} created / updated / deleted": the key belongs to the
   user, and "Encrypted room encryption key" repeats itself. The client calls them "Encryption keys".
4. **No word boundary in the mask.** A first version required that a title of three or more characters was not glued to a word
   character (a letter, a combining mark, a digit or a half of a surrogate pair), to keep user ids and names whole. Texts
   the event does not list among its titles, such as an external link's name, then showed the room title where an emoji
   outside the BMP touched it, and in Chinese or Japanese text, which has no spaces between words. It was reverted: a
   mask that hides too much spoils a user id, one that hides too little shows the title. A fix for the ids and names has
   to know which parts of an event hold them (deviations PR12).
5. **The mask knows the user parts by the action (bug 85837).** A map from the action to the parts its writers fill with
   a user id, a user name, an email or a group name; those parts are left whole, every other part still loses the title.
   It is read when the event is shown, so it changes no stored event and holds for the events already on record. An
   action goes in only when its writers never leave a part before the title null: a null part is not stored, and the
   title would move into its place. Alternative, a mark written with the event: the writers that pass a user id also
   write invitation-link events, whose first part is the link title.

## Risks / Trade-offs

- [An action whose user part is not in the map] → A title of three or more characters is still cut out of that part.
  The form filling events (`FormStartedToFill`, `FormStopped` and the others) are left out: the filler's name can be
  null, and the form title would then move into its place.
- [Translation picked in the wrong grammatical form] → Each culture's replacement is reviewed against the client's
  sentence-level strings for that language; the tests check only English.
- [Existing events read differently] → Intended: the mask runs on read, so old events also say "Encrypted room". Nothing
  stored changes, so rollback is a redeploy.

## Migration Plan

None: resources and a read-time rule. Rollback is a redeploy of the previous build.
