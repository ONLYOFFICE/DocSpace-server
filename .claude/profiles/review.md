# Review profile — server

The server half of `/docspace:review`.

## Default

`review-deep`. A review in this repository is the multi-agent one: `/docspace:review` hands over
to `/docspace:review-deep` (its profile is `.claude/profiles/review-deep.md`), unless the user asks
for a quick, one-reviewer review in so many words.

## Checks

For a quick review: the `## Checklist` of each rule the scan lists as applicable, and the gate of
`python .claude/scripts/review/scan.py --gate`.

## Commands

```bash
python .claude/scripts/review/scan.py [--base <ref>] [--worktree]
dotnet build <csproj> --no-dependencies -p:EnforceCodeStyleInBuild=true
```
