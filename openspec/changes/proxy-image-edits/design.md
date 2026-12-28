# Design

## Context

- The passthrough reads the body itself: no body parser of the chat service runs under `/api/2.0/ai/openai/`.
- A profile of a third-party provider is called by the chat service directly. A profile of the ONLYOFFICE provider goes
  through the gateway proxy of the AI service, which attaches the key of the gateway.
- The bridge of the document editor carries a string body, so the bytes of a form cannot pass it as they are.

Existing behaviour the design relies on:

- `ai-agents` / "OpenAI-compatible passthrough": who may call, 400 and 404 for the profile, 502 for a provider that
  fails. An edit goes through the same handler, so these hold for it.
- `ai-agents` / "The AI Tools wallet service gates inference only": the gateway proxy paths answer 403 while the
  service is unpaid; the key is asked for after the path check for `images/edits` as for the others.

## Goals / Non-Goals

**Goals:**

- The provider gets the form as the plugin built it. A Google profile is the exception (decision 8).
- An edit is kept alive and attributed like the other rounds of the passthrough.

**Non-Goals:**

- Checking the fields of the form: it is the provider's to judge. Only `stream` and the presence of `metadata` are read,
  except for a Google profile.

## Decisions

1. **A JSON envelope next to the raw form.** The envelope holds the base64 of the whole form and its `Content-Type`, so
   the chat service needs no knowledge of the fields. Alternative - rebuild the form from JSON fields: rejected, every
   new field of a provider would need a change here.
2. **`stream` is repeated in the envelope.** The kind of keep-alive has to be known before the provider answers. The
   provider sees the form alone, so a `stream` field of the form that is `true` counts as well: an envelope without the
   flag would otherwise end a streamed edit in an error after 20 seconds.
3. **The limit is on the decoded form.** The gateway proxy runs on the default request limit of its server
   (30,000,000 bytes); 28 MiB keeps an edit under it with room for the added field.
4. **MVC does not read the form in the gateway proxy.** The actions have route parameters, and MVC builds the value
   providers of a form before it calls such an action, which reads the body to its end. A resource filter on the
   controller removes those providers. Alternative - buffer the body and rewind it: rejected, it would hold up to 28 MiB
   per call, and the form would still be parsed for nothing.
5. **A comment only after a blank line.** An image stream names its event on a line of its own ahead of `data:`; a
   comment between the two ends the event without data, and the OpenAI SDK fails on it.

6. **A finished picture is not an error.** A provider that ignores `stream` answers with plain JSON. The pictures are sent
   as `image_edit.completed` events, the ones the client of the editor reads, whether or not the keep-alive has started.
   An image that comes as a `url` has no such event, so an answer of only those is an error event.
   Alternative - the error event of chat completions: rejected, a paid picture is lost.
7. **A form has at most 100 parts.** The form is scanned in one go for `stream` and `metadata`, which holds the process,
   and each part adds to it. Alternative - a parser that yields: rejected, more code for forms no client sends.
8. **The images of a Google profile are translated.** Google has no `images/*` under the base URL of the profile. The
   picture is asked for through the chat library, as the chat asks for it, and answered in the OpenAI shape. What Google
   cannot do is refused, not dropped: with a `mask` or an `n` above 1 left out, a whole new picture would pass for the one
   that was asked for. An Imagen model is refused too: its method is served to Google's enterprise platform
   only, not to an API key. The other fields (`size`, `quality`, `style`, `response_format`) are not used: the chat
   library passes no size on to a Gemini model. Alternative - translate in the plugin: rejected, the plugin holds no Google key.
9. **The gateway proxy makes up no content type.** The chat service reads an answer without one by its text; the
   `application/octet-stream` the proxy put in its place turned a paid streamed picture into an error.

## Risks / Trade-offs

- [The gateway does not read `metadata` from a form, or refuses it] -> not shown by this repository; open in the tasks.
- [An envelope may be over a hundred megabytes, and parsing it blocked the process] -> the base64 is cut out of the bytes,
  only the other fields are parsed, and the form is decoded a megabyte at a time into the buffer the envelope came in,
  with a turn of the event loop in between. The upload itself is still held in memory, and copied when its chunks
  are joined, when `metadata` is added and when the form is sent.
- [An edit for Google is read and encoded in one go, and the form, its pictures and their base64 are held together] ->
  accepted: it grows with the form, which has its limit.
- [The scan of a form whose boundary is a few characters long is slow on a body made for it, whatever the number of
  parts] -> it grows with the body, which has its limit; the caller has to upload that body for each scan.
- [A form that is not streamed answers 200 after 20 seconds, so a later refusal of the provider loses its status] -> the
  same trade as for image generations: without it a proxy in front of the portal drops the request.
