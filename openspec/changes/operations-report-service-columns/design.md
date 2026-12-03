# Design

## Context

See proposal.md - Why. The file is built by `OperationsReportBuilder`: a list of header columns, and per
movement a list of values in the same order. The two lists are written apart, so a column left out of one and
not the other shifts every value after it. The design relies on `billing`, "Wallet movements, usage and
reports": the report takes the filters of `getCustomerOperations`, `serviceName` among them, and a name not
sold is refused with 404 before the job is queued.

## Goals / Non-Goals

**Goals:**

- One decision, taken once per report, read by the header and by every row.
- A unit test of the columns: the billing stack, the one with the payment stubs, runs no document builder, so no
  test asserts the file itself.

**Non-Goals:**

- The service usage and monthly usage reports: they have no credit columns.
- `getCustomerOperations`: its `credit` field stays on every movement.
- Hiding columns by what the rows hold (a column of zeros in a whole-wallet report stays).

## Decisions

- **The columns follow the request, not the data.** The credit columns are left out when `serviceName` has at
  least one name, whatever the rows hold. Alternative: build the rows first and drop a column whose sum is 0 -
  rejected: the rows are streamed to the script in pages after the header is written, and a file whose columns
  depend on the period is harder to read by a script.
- **Any name counts, also several.** `ai-tools` with `ai-tools-byok`, or two different services, are all a
  report of services. The existing AI columns keep their own condition (one service after the BYOK names are
  folded).
- **Header and row from one layout.** A `ReportLayout` (the credit flag, the AI flag, the token columns) gives
  both the header list and the values of a row, with no I/O. The builder creates it once per report, so the
  header and the rows cannot get different flags, and `common/Tests/ASC.Core.Common.Tests`, which references
  `ASC.Files.Core`, asserts for each combination of flags that a row has as many values as the header has
  columns and that the credit headers are present or absent (`failure-paths.md` §11). How the request becomes
  the flags of the layout is read in `BuildCoreAsync` only: it needs the tenant's quotas.
- **Existing data.** Nothing is stored about the columns; a file built before the change keeps them. The
  requirement under "Breaks current behaviour" stays true for a report without `serviceName`, and the delta
  adds the scenario for a filtered one.

## Risks / Trade-offs

- [A credit that carries a service (`AiCredit`, `Refund`, if the accounting service names a service on them)
  shows in a filtered file as a row with no amount] → accepted by the user; the whole-wallet report shows it
  in full. If such movements appear, the decision is revisited.
- [The in-flight change `wallet-bonus` repeats the old scenario in its delta and would write it back when
  archived] → a task brings that delta in line in the same change.
- [The `xlsx` itself is not asserted by a test] → the unit test covers the header and the rows of a layout; the
  script takes both as they are. The commit names the file and the path from the request to the layout as
  "not proven" by a test; both were checked by hand on a stand (tasks.md, Workflow follow-up).
