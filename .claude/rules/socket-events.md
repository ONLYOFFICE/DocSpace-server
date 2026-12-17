---
paths:
  - "products/**/*.cs"
  - "web/**/*.cs"
  - "common/ASC.Core.Common/**/*.cs"
  - "common/ASC.Api.Core/**/*.cs"
  - "common/ASC.MessagingSystem/**/*.cs"
  - "common/ASC.Data.Reassigns/**/*.cs"
  - "common/ASC.Data.Backup.Core/**/*.cs"
  - "common/ASC.Migration/**/*.cs"
  - "common/ASC.AI.Integration/**/*.cs"
  - "common/ASC.Webhooks.Core/**/*.cs"
  - "common/services/**/*.cs"
  - "common/ASC.Socket.Server/**/*.cs"
---

# Real-time notifications: no client may be left with stale data

DocSpace pushes changes to open clients through the Socket.IO hub that ASC.Web.Studio serves
(`common/ASC.Socket.Server`, hosted by `web/ASC.Web.Studio/Socket`; the monolith includes it).
When a change creates, updates, deletes, moves, copies, renames, shares or un-shares data, changes
tags (recent, favorites, "new" marks), finishes a long operation, or changes quota or a setting —
ask **which data a client could be showing goes stale**, and send the event. Past omissions of
exactly this kind: tags, sharing, recent/favorites, vectorization start/end, a form becoming ready,
external sharing / apps / AI / wallet settings, metadata values.

## Checklist

- Each change the API exposes that can leave client data stale sends its event in that change (Server goes first)
- A new event is a method on the matching notifier, never a message published to the hub by hand (Existing notifiers)
- Recipients of a delete are captured before `files_security` rows go; other objects go to readers (Semantics)
- The payload holds ids, title and parent only: no content, access rights or personal data (Semantics)
- The event is sent after the commit, awaited (no `_ =`), and its failure cannot fail the operation (Semantics)
- Bulk work notifies top-level entries only, batches recipients by 1000 and carries the tenant (Semantics)
- The C# call ships with its hub entry in `common/ASC.Socket.Server/DocSpaceEvents.cs` (Both server halves)
- The PR names the event and room to subscribe to; no event is renamed or removed alone (Contract with the frontend)

## The server goes first, the client catches up

The question is what the API exposes, not what today's UI shows. A change readable through the API
gets its event **in the same change that adds it** — even when no screen shows that data yet, and
even when the frontend has not started on the feature. The frontend catches up with the server and
subscribes to an event that is already there; the server does not wait for it.

"No screen consumes it yet" is therefore never a reason to skip an event. Neither is "the frontend
has not designed the room yet": when no existing room fits, define one now (see Semantics). Without
the event, the screen built later starts out stale and someone has to remember to come back.

## Send through the existing notifiers

All derive from `SocketServiceClient` (`common/ASC.Core.Common/Notify/Signalr/`) and call its
`MakeRequest`:

| Notifier | What it covers |
|---|---|
| `SocketManager` (`products/ASC.Files/Core/Utils/`) | files, folders, rooms, forms, marks, recent/favorites/shared, access rights, backup/restore progress |
| `MetadataEntryNotifier` | metadata changes on entries (wraps `SocketManager`, batched) |
| `QuotaSocketManager` | quota, tariff, wallet, sessions, AI and external-sharing settings |
| `UserSocketManager` | users, groups, guests, user type |
| `AppsSocketManager`, `HistorySocketManager`, `AiSocketManager` | apps toggle, entry history, AI form analysis |
| `WebhookSocketManager` (`common/ASC.Webhooks.Core/`) | webhooks added, updated, deleted, and their delivery log |
| `PluginSocketManager` | events of server plugins (`plugin-event`) |

A new kind of event is a new method on the matching notifier. Never send to the hub another way: the
notifier queues the event, and `SocketService` delivers it to the hub of its own process, if it has one,
and publishes it through `SocketCluster` (`ICacheNotify`) for the hubs of the other processes.

## Semantics

- **Recipients**: let `SocketManager` resolve them (`WhoCanRead` — users who can read the entry,
  shared users through the Shared-with-me room), or pass a list resolved once per parent folder for
  bulk work. For a **delete**, capture recipients before the `files_security` rows go
  (`GetDeleteRecipientsAsync` or the `action` callback) — afterwards nobody "can read" it.
- **An object that is not a file or a folder** (a portal-level entity with its own visibility rule)
  has no `{tenant}-DIR-{id}` room to use. Send it to the users who may read it under the API's own
  access rule — the same rule the read endpoint enforces — and never to a portal-wide room when the
  object is visible to some members only.
- **Payload is a nudge to re-read**: ids, title, parent. Joining a socket room is not
  access-checked, so never put content, access rights or personal data into the payload.
- **After the commit**, never inside the transaction: an event for a change that is rolled back
  leaves phantom changes on every client.
- **Await the call.** It only enqueues — the background `SocketService` hands the event to the hubs — so
  awaiting costs nothing. No `_ =` fire-and-forget, no `Task.WhenAll` over a scoped notifier (it
  resolves recipients through the scoped `DbContext`).
- **Best effort**: a socket failure must not fail the operation, and no retries are added around it.
  Recipient resolution runs inline and can throw — keep it outside paths whose failure would roll
  back the business change.
- **Bulk and background operations**: notify only for the top-level entries of an operation, batch
  recipients by 1000, and make sure the scope carries the tenant (or pass `tenantId`).

## A new event lands in both server halves at once

A new event is done only when **both** halves are in the same change:

1. **The notifier** — the method on the matching notifier, called after the commit.
2. **The hub** — the entry for that method in `common/ASC.Socket.Server/DocSpaceEvents.cs`: the room,
   the event name and the payload it emits. Every process that serves the hub (Web.Studio, the
   monolith) handles each event, its own in process and those of the other services from the channel.

A notifier call without its hub entry reaches no client: each process that serves the hub drops the
event with a warning in its log. Never ship one half alone. Follow a neighbouring entry: the same body shape (`room`, `userIds`, `data`),
the same payload style. Cover the entry with a case in
`common/Tests/ASC.Core.Common.Tests/SocketEventsTableTests.cs`: the room and the payload it emits (a method
without a case fails `Every_method_of_the_hub_has_a_row`).

The Node service `common/ASC.Socket.IO` was removed; `DocSpaceEvents.cs` is the only hub.

What a client may send is in `common/ASC.Socket.Server/DocSpaceHub.cs`: `subscribe` and `unsubscribe` (rooms of its
own portal), `subscribeInSpaces` and `unsubscribeInSpaces` (full room names, for the management pages of a server
installation), `refresh-folder`, `restore-backup` and `storage-encryption` (relayed to the other clients of the room);
`ping` is answered to a backend client only.

## A check of the caller guards the API and the socket at once

- A socket opens on a request that goes through the same pipeline as an API call, and its caller passes the global filters of the API (`GlobalFilterRunner` runs the authorization and resource filters of `MvcOptions.Filters`). Add a new check as a middleware or as a global filter in `BaseStartup`, never as a copy in `SocketHandshakeAuthenticator`.
- An exemption a filter reads from the attributes of an action goes onto `SocketHandshakeAuthenticator.UserAction` or `VisitorAction`, the handshake as the filters see it.
- The checks run when the socket opens, not on each event. The pipeline has returned by the time the session runs (`UseSocketIoSessions`), so a middleware cannot count on wrapping it.

## Contract with the frontend

Event and room names are a contract with the client (`SocketEvents` in
`../client/libs/ui-kit/utils/socket/index.ts`). File and folder methods (`create-file`,
`update-folder`, ...) reach the client as `s:modify-folder` with a `cmd`; rooms are
`{tenant}-DIR-{id}` / `{tenant}-FILE-{id}`.

The client entry is **not** a precondition for the server change: it is added when the frontend
picks the feature up. Because the client builds on what the server already sends, choose the event
name, the room and the payload as if they were final — once published, they are hard to change.
Say in the change description which event and room the frontend has to subscribe to. Never rename
or remove an existing event without the frontend change.
