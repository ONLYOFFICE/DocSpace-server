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
- The audit mask keeps hiding a title wherever it stands, also glued to other characters.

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
4. **Mask unchanged.** A first version required that a title of three or more characters was not glued to a word
   character (a letter, a combining mark, a digit or a half of a surrogate pair), to keep user ids and names whole. Texts
   the event does not list among its titles, such as an external link's name, then showed the room title where an emoji
   outside the BMP touched it, and in Chinese or Japanese text, which has no spaces between words. It was reverted: a
   mask that hides too much spoils a user id, one that hides too little shows the title. A fix for the ids and names has
   to know which parts of an event hold them (deviations PR12).

## Risks / Trade-offs

- [A title of three or more characters is still cut out of a user id or a name that holds it] → Known defect, kept
  in `openspec/deviations.md` (PR12) for a fix of its own.
- [Translation picked in the wrong grammatical form] → Each culture's replacement is reviewed against the client's
  sentence-level strings for that language; the tests check only English.
- [Existing events read differently] → Intended: the mask runs on read, so old events also say "Encrypted room". Nothing
  stored changes, so rollback is a redeploy.

## Migration Plan

None: resources and a read-time rule. Rollback is a redeploy of the previous build.
