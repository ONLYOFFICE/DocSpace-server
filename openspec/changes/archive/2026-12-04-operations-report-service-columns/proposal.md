# Proposal

## Why

The operations report file always has the "Credit" and "Credit (bonuses)" columns. In a report filtered by
`serviceName` they hold only zeros: a top-up and a bonus credit carry no service, so the filter leaves them out.
Read on a stand on 2026-12-03: of 14 movements the 3 credits had no `service`, and `serviceName=ai-tools-byok`
with `credit=true&debit=false` answered none. Two columns of zeros and a zero total say nothing to the reader.

## What Changes

- `createCustomerOperationsReport` with at least one name in `serviceName` builds a file without the "Credit"
  and "Credit (bonuses)" columns. "Debit", "Debit (bonuses)" and every other column stay.
- A report without `serviceName` (the whole wallet) keeps all four columns, as today.
- The remarks of `createCustomerOperationsReport` say which columns a filtered report has.

## Capabilities

### New Capabilities

None.

### Modified Capabilities

- `billing`: the scenario "Bonus columns in the report files" of "Bonus part of wallet movements and usage"
  (found by `createCustomerOperationsReport`, route `POST api/2.0/portal/payment/customer/operationsreport`).

## Breaks current behaviour

- **`billing`, "Bonus part of wallet movements and usage", scenario "Bonus columns in the report files".** Today
  the operations file has "Credit (bonuses)" whatever the filter. After the change a file built with
  `serviceName` has neither "Credit" nor "Credit (bonuses)". Who is affected:
  - a person or a script that reads the `xlsx` by column position: in a filtered file the columns after
    "Service unit" move left by two; a reader by header name is not affected unless it asks for "Credit";
  - a movement that is a credit and carries a service (the accounting service has the kinds `AiCredit` and
    `Refund`; whether it gives them a service is not known from this repository, and none was on the stand):
    its row stays in a filtered file, with its amount in no column. Accepted by the user on 2026-12-03.
  - the web client: not affected, it starts the report and opens the file, and reads no column;
  - the published SDKs and the OpenAPI document: the request and the response do not change; the remarks of
    one operation do, so the documents are regenerated with the next documentation run;
  - webhooks, socket events, backup and restore, the portal migration, stored data: not affected, the file
    is built on request and nothing about its columns is stored. Files built earlier keep their columns.

`openspec/deviations.md`: no row is touched.

## Impact

- `products/ASC.Files/Core/Services/DocumentBuilderService/OperationsReportBuilder.cs`: the header row and the
  data rows.
- `web/ASC.Web.Api/Api/PaymentsController.cs`: the remarks of `CreateCustomerOperationsReport`.
- `openspec/specs/billing/spec.md` and `verification.md`; the delta of the in-flight change `wallet-bonus`,
  which repeats the same scenario.
- `common/Tests/ASC.Core.Common.Tests`: a unit test of the columns.
