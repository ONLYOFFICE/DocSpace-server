# Spec Delta

## MODIFIED Requirements

### Requirement: Retention warnings before the block

A free portal with an empty wallet SHALL be warned on day 30 of its count and blocked on day
60; a lapsed one warned on days 30 and 60, blocked on day 90; one with money on its wallet
warned on day 30, monthly from month 6 to 11, blocked after a year. The owner, and the payer of
a lapsed portal, get the "misses you" letter or, with money left, the "still have funds" letter by
e-mail, naming the block and deletion days in the portal's time zone.

#### Scenario: Free portal idle for a month

- **WHEN** nobody signed in or did anything on a free portal with an empty wallet for 30 days
- **THEN** the owner gets "Your <brand> space misses you (action needed by <date>)" with the sign-in button, and nothing on day 29

#### Scenario: Grace period covers the first warning

- **WHEN** a lapsed tariff's grace period lasts 30 days
- **THEN** the first warning goes out on day 31, the first unpaid day, and the second on day 60 as before

#### Scenario: Money left on the wallet

- **WHEN** a free or lapsed portal still has money on its wallet
- **THEN** it gets "You still have funds in your <brand> space (action needed by <date>)" on day 30 and once a month from month 6 to month 11, with the wallet and renewal links

#### Scenario: Missed days

- **WHEN** the job did not run for several days, or a run failed on the portal
- **THEN** the next run sends the latest warning of the days missed, at most a week back, and never a warning it already sent

#### Scenario: Block reached without a warning

- **WHEN** the count reaches the block day and no warning of this count was ever sent
- **THEN** the portal is warned first and blocked 30 days after the warning, never on an unannounced day

#### Scenario: Portal west of UTC

- **WHEN** the portal's time zone is west of UTC
- **THEN** the letter names the local day on which the UTC block day begins, one day earlier, never a day the portal is already blocked on

#### Scenario: Money left in the AI wallet only

- **WHEN** the wallet of an idle portal is empty, its AI wallet holds money, and the accounting service keeps AI money apart
- **THEN** the portal counts as one with money on its wallet, here and when it is blocked and deleted; an AI quota and a bonus do not count

#### Scenario: AI wallet cannot be read

- **WHEN** the wallet is empty and the request for the AI balance fails or is not answered in time
- **THEN** the portal gets no warning, block or deletion in that run, and the next run covers the day again
