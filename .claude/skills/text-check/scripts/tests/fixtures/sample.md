---
name: sample
description: A front matter value the judge must never see.
---

# Room quotas

Every room has a storage quota. The owner sets it in the [room settings](https://example.com/rooms#quota "Quota")
and the service checks it on each upload, e.g. when a file of 25 MB arrives.

<!-- an HTML comment the judge must never see -->

## How the check works

1. The upload calls `POST api/2.0/files/{folderId}/upload` with the file.
2. The service compares the size with the quota of the room.
3. A file over the quota is refused with **403**.

- Paths such as `.claude/rules/caching.md` and C:\Logs\files.log stay as they are.
- A placeholder like {0} or {{name}} or <name> or $DOCSPACE_HOME is never prose.
- The client MUST NOT retry the call.

```bash
curl -X POST https://example.com/api/2.0/files
```

| Code | Meaning |
|------|---------|
| 403 | The quota is exceeded. |
| 404 | The room does not exist. |

> A quoted note
> that spans two lines.

See also [the guide][guide].

[guide]: https://example.com/guide

    indented code the judge must never see

## Limits

The quota is 50% of the tariff by default.
