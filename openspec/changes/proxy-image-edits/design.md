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

- The provider gets the form as the plugin built it.
- An edit is kept alive and attributed like the other rounds of the passthrough.

**Non-Goals:**

- Checking the fields of the form: it is the provider's to judge.
- Keeping a raw form alive when it is not streamed. Whether it asks for a stream is a field inside the form, which is not
  read; the `Accept` header says it instead.

## Decisions

1. **A JSON envelope next to the raw form.** The envelope holds the base64 of the whole form and its `Content-Type`, so
   the chat service needs no knowledge of the fields. Alternative - rebuild the form from JSON fields: rejected, every
   new field of a provider would need a change here.
2. **`stream` is repeated in the envelope.** The kind of keep-alive has to be known before the provider answers.
3. **The limit is on the decoded form.** The gateway proxy runs on the default request limit of its server
   (30,000,000 bytes); 28 MiB keeps an edit under it with room for the added field.
4. **MVC does not read the form in the gateway proxy.** The actions have route parameters, and MVC builds the value
   providers of a form before it calls such an action, which reads the body to its end. A resource filter on the
   controller removes those providers. Alternative - buffer the body and rewind it: rejected, it would hold up to 28 MiB
   per call, and the form would still be parsed for nothing.
5. **A comment only after a blank line.** An image stream names its event on a line of its own ahead of `data:`; a
   comment between the two ends the event without data, and the OpenAI SDK fails on it.

## Risks / Trade-offs

- [The gateway does not read `metadata` from a form, or refuses it] -> not shown by this repository; open in the tasks.
- [An envelope of 100 MiB is parsed and decoded synchronously, and blocks the process meanwhile] -> accepted for now; the
  28 MiB of the ONLYOFFICE provider bound the usual case.
- [The search for a `metadata` field looks at all bytes of the form, so a file named `metadata` hides the entry] -> the
  edit is made without it; stated in the requirement.
