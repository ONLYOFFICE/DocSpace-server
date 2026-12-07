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
- The audit mask stops cutting a title out of a longer word: user ids, names and other words stay whole, except a word
  that is the title itself.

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
4. **Mask: a title cannot be glued to a word character.** A word character is a letter, a combining mark, a digit or a
   half of a surrogate pair (a character outside the BMP). For a title of three or more characters, the pattern requires
   that the character before it is not a word character when the title starts with one, and the same after it when the
   title ends with one. Titles shorter than three characters keep their rule (a whole item of a list). The JSON fields of
   the event keep being replaced whole. Alternative, protecting only GUIDs: a title inside a user's name ("ann" in
   "Joanna") would still be cut, against "Names of users stay".

## Risks / Trade-offs

- [A title glued to letters in another text is no longer hidden there, e.g. "Plan" inside "Plans2026"] → The texts of
  a private-room event that carry such text are the folder titles, which are hidden themselves (longest first), and file
  titles, which a private room generates and which say nothing. A title still disappears wherever it stands as a word.
- [Texts not listed among the titles may carry one glued to other letters] → An external link's title or a tag's name
  that holds the room title as a part of a longer word ("Plan" in "Plans link") was masked there before and is shown
  whole now. Those texts are written by the members themselves; where the title stands in them as a word, it is still
  masked.
- [Translation picked in the wrong grammatical form] → Each culture's replacement is reviewed against the client's
  sentence-level strings for that language; the tests check only English.
- [Existing events read differently] → Intended: the mask runs on read, so old events also say "Encrypted room". Nothing
  stored changes, so rollback is a redeploy.

## Migration Plan

None: resources and a read-time rule. Rollback is a redeploy of the previous build.
