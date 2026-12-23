---
paths:
  - "**/*.cs"
---

# Fixing review findings: the class, the other paths, a test

A review finding names one place. Fixing that place alone leaves the same defect in its siblings,
to be found by the next review, and a fix that is checked only against the finding can break the
paths around it. Before a fix is handed back:

1. **Fix the class.** Name the pattern the finding is an instance of and find every other instance
   in the branch — `findReferences` on the member, the same call shape in sibling services (Files /
   People / Web.Api / Web.Studio), the same config/DTO/handler family. Fix them all, or say in the
   commit message which ones were left and why. For a filter that decides what a caller may see, the
   class is both tables of `visibility-filters.md` - every source of the result and every output
   channel, per caller and entry kind - filled again for the whole method, not the cited branch: on
   bug 79163 each round fixed one branch and the next review found its sibling.
2. **Walk the other paths of the changed code.** Create vs update (a field left out on update),
   the lookup the old behaviour served, rows and backup archives written before the change, the
   other database in the code (the PostgreSQL branch of a model builder or of raw SQL), the success
   path and the opposite failure. If the fix adds a retry, requeue or fallback, show where it ends.
3. **Prove it with a test** that fails without the fix — for every behavioural finding. Write it
   before the fix and see it fail once, `.claude/scripts/prove-red.sh --before`, with the result line
   in the commit message. The fix is taken away again only in the cases `tests.md` lists ("A test has to
   be able to fail"): code older than its test, a test changed after its red run, a blocker, an access
   or visibility decision, a reviewer's doubt. A finding that cannot be tested or proven here
   (environment, timing, cost) says so in the commit message — after the decision behind it has been
   moved where a unit test reaches it (`failure-paths.md` §11).
4. **Close the class where it can be enumerated.** When the finding's `guard` names a test that
   walks every instance (every property of the webhook DTOs is filled by some fixture, every
   out-of-controller publish is listed in the contract, every backed-up column is declared), add
   that test instead of — or beside — the one for the cited place. A class closed by a guard does
   not come back in the next review; a class fixed by hand does, from the next new instance.
5. **Fix a review in one batch.** Take all findings of one review (one sha) in one round and only
   then ask for the next review. The batch goes test first as a whole: the tests of all its behavioural
   findings, one red run per test project, all the fixes, one green run per test project (`tests.md`,
   "When to run what"). Fixing between review runs moves the sha under the review, and
   each run then finds the bugs of the previous round's fixes mixed with what it missed before.
6. **Check your own work; a review round ends at its fixes.** This item is the one schedule of
   self-reviews, hand-over checks and re-checks, for every branch, whatever files it changes;
   `CLAUDE.md` (Git Workflow) and `review-branch` (§0, §7, §8) point here. Ten reviews of seven
   branches after the rules of 2026-11-17 found 3 blockers in 133 findings; the rounds came from
   remarks, and a fix batch brought about 7 new findings to its next check (four checks: 7, 7, 7, 7;
   one: 14), many of them texts the batch had made untrue. So the author checks every batch cheaply,
   and a review round no longer starts another one for remarks.
   - **The batch check — every fix batch, run, not offered.** Minutes, no reviewer agents, after
     every batch: the hand-over check's, a self-review's and each review round's.
     1. `scan.py --worktree --gate --base <commit before the batch>` (`HEAD` while the batch is not
        committed): exit 0, and each hint line of the scan answered — fixed, or "not a defect: why" in
        the commit message or the block. A citation the batch corrected is also read at its target
        (point 12).
     2. Its "Texts the diff writes or reaches" section and the claims the batch wrote: point 9 —
        each number and absolute word pinned by a test or marked CODE-ONLY, each statement of a
        library's behaviour by its characterization test, then each text re-read against the code
        (`claims.md` §3, §6) — remarks, comments,
        spec deltas, `verification.md` rows, the PR description.
     3. The checklists the scan prints for the applicable rules, and the class matrices over the batch
        diff: each mark, lock, fallback, catch, loop, state that ends and multi-step operation the
        batch adds walked through `failure-paths.md`. A rule's checklist is to have an item for each
        of its sections that asks something of a change; a section without one is read whole until
        its item is written.
     4. The test of each behavioural fix was seen red: "RED before the fix" from the start of the batch,
        naming that test; in the cases of point 3 `prove-red.sh` with the final code ("RED as expected"),
        for a blocker or an access decision also when the first line is there; or the commit says "not
        proven" and why. A value a
        caller depends on has its mutations (`--each --mutate`, one step on each side). The reported case
        and the nearest case that must keep working are both exercised. This step checks that the
        results are there; it runs again only what is missing or what a later edit of the batch made
        stale.
   - **Before the first hand-over:** offer the hand-over check (`review-branch` §0 "Hand-over"). The
     light one is the default: the whole first review once, the fixes in one batch, the batch check,
     the gate, the Hand-over block (in the PR description and the body of the last commit,
     `review-branch` §8). The full one adds a second independent pass and the estimate of
     what is still unfound; offer it for a branch of more than ~1 500 added product lines or one with a
     multi-step operation (`failure-paths.md` §10), or when the user asks. One pass finds about 55–60%
     of what is there (two passes on one branch: 22 and 20 findings, 12 in common). Each pass of the
     check runs in a fresh worker without the author's conversation (`review-branch` §0 "Review without
     memory"), and the block records how; a pass that could not run in one is named there as pending,
     and the branch is handed over with that line.
   - **A review round ends at its fixes.** Keep the reviewer's Markdown report and the reviewed sha.
     Fix every finding of the review in one batch; under each ID of that report record the change and
     its evidence, or the reason for another disposition (points 7 and 11). Run the batch check, write
     the Hand-over block for the new tree, put the returned commit (or the checked tree of local fixes)
     in the report, and hand the branch back. The reviewer's next look is the re-check of that batch
     (`review-branch` §7, with `--since-review <reviewed sha>`). When a review or re-check reports no
     blocker and no rule violation (a re-check once its fresh reviewer has run, `review-branch` §7 point
     3), the review ends there: its remarks and questions are fixed with the
     batch check, or written under Known limitations (point 11), and no further review round runs for
     them. A check that could not run or a product decision the author cannot take is handed back as
     an open item that names who can close it, not left out. After that point the branch is not sent
     back for review because of its remarks: a fix that does not change what product code does gets the
     batch check only, and a fix of a text deletes or narrows the wrong sentence instead of writing a
     new explanation. A remark fix that changes the behaviour of product code or adds a new kind of state
     goes to the §7 re-check of its diff like any other code (`review-branch` §7 "First decide whether
     there is a round at all", point 11).
   - **After a batch that fixed a blocker** — a review round's, a self-review's or a hand-over check's —
     offer the §7 re-check with its fresh reviewer (`review-branch` §7). What it finds is fixed in one
     more batch with the batch check; one more §7 only when it found a blocker again. When the code a
     review round's batch affects cannot be bounded (a cross-cutting refactoring, a helper every path
     calls), offer the hand-over check again instead: §7 reads the batch diff, and such a batch reaches
     code the diff does not show. The batch of a hand-over check or a self-review keeps its §7, whose
     fresh reviewer then reads that code whole. Decided on 2026-11-27 against a §7 re-check before every return of the branch: the
     batch check runs after every batch, and a reviewer pass is added where a blocker or an unbounded
     change makes the diff a poor guide.
   - **A new kind of state in a batch** — a cache, a lock, a fallback, a new class, an OpenSpec change, a
     refactoring that moves or rewrites code: the batch check runs as always and reads that code whole,
     since a diff shows it only in part. After a review round's batch, also offer the light hand-over
     check again; the batch of a hand-over check or a self-review gets no new offer of the hand-over
     check, so one check never starts the next (the §7 re-check after a blocker, above, still applies).
   - **The base first:** when the scan reports that the base changed rules or review tooling that apply
     to the branch (`review-branch` §1), bring the base in before the check — with uncommitted work,
     commit or stash it first, or ask whoever commits the branch to merge — and check the branch
     against what changed, not again in full: lens A with each changed rule; each lens, matrix or step
     whose section the base's skill changed or added, over the whole branch; §3 S for changed spec
     rules; the scan re-run; the batch check of the merge's own conflict resolutions
     (`git show --remerge-diff <merge>`); then the gate and a new block.
   - **Every commit is in a check.** A commit made after the last check (a refactoring after the last
     re-check, a small fix after the hand-over check) needs at least the batch check before the branch
     goes to review. Seen in review: a branch was handed over with a re-check three commits back, one
     of them a 1 300-line refactoring; four of the next review's 13 items were in those commits.

7. **Reject a finding only with the same evidence a fix needs.** Read the code for every caller, entry
   kind and path the finding names, not for the one you know best. An argument that covers part of the
   finding is not a rejection: on 79163 a correct finding about rooms was first rejected with a reason
   that held only for personal files. When unsure, say which part is right and fix that part.
8. **A suggested fix is a hint, not the fix.** The review's "how to fix" names one way, written
   without walking the other paths. Derive the fix from the class (point 1) and walk
   `failure-paths.md` — its §10 table when the code is a multi-step operation — before writing it.
   The code is yours whether it follows the suggestion or not. Seen in review: "keep the claim" closed
   one cell of a wallet renewal and opened a path where another instance pays a second time; "write
   the known answer instead of removing it" polished a cache whose instance was the real defect
   (`caching.md`, "Which instance"). Later reviews counted three more next-round findings that came
   from following the previous round's suggested fix, one of them the only blocker a fix round made.
9. **Re-read the texts the round reaches and the ones it wrote** (`claims.md` §3, §6), as step 2 of
   the batch check (point 6), after the code and before the branch goes back or to a §7 re-check:
   - run `scan.py` and take its "Claims with numbers" lines of the round's commits (or of the
     uncommitted batch, `--worktree`) as the list; add each absolute word and each sentence about a
     library's behaviour the round wrote in a remark, a comment, a spec text, a `verification.md` row
     or the commit message;
   - per line: the test that pins it, with its one-step mutation when a caller depends on the value,
     or CODE-ONLY in `verification.md`
     (`claims.md` §6); for a library's behaviour, its characterization test (`dependency-behaviour.md`),
     which CODE-ONLY does not replace; a line with none is rewritten or proven before the branch goes
     back;
   - then the texts of earlier rounds the round's behaviour reaches: remarks, comments, spec deltas,
     task lists, the PR description and the claims of earlier commit messages.
   Seen in review: in one branch, about 17 of some 45 findings over some ten rounds (a hand-over check
   and about nine re-checks) were texts the previous round had written, most of them numbers and
   statements about a cache or a circuit breaker.
10. **A miss of the hand-over check is a gap in the tooling.** When a review lists findings under
    "Missed by the hand-over check" (`review-branch` §4), fixing the code closes the branch, not the
    gap. The review offers the user the tooling change it names (a rule section, a matrix row, a scan
    check) as a change of its own to `.claude/`; when you fix the branch, check that the offer was
    taken up or declined, and make it once more if it was lost. A miss the review marks "within the
    estimate" (a full check) or "one pass" (a light check, whose one pass finds about 55–60%) needs no
    change, unless the review names a rule, matrix row or scan check that would have caught the class.
11. **What is not fixed is a decision, written down.** A remark or a question you decide not to fix
    goes into the PR description's "Known limitations", with the decision, the reason and who
    decided; the entry states the effect as it is (`claims.md`). The reviewer does not raise it again
    without an argument it does not answer (`review-branch` §4). A blocker or a rule violation never
    goes there: it is fixed. Nor does a disclosure of behaviour that defeats the fix's purpose ("may
    keep it longer" about the state the fix bounds): that is fixed too (`failure-paths.md` §9).
12. **Citations follow the code, never an offset.** A row the round touches is rewritten to the name
    form, `File.cs::Method` (`claims.md` §4). A line citation the round's fix moves, in a row it keeps,
    is written again from the code: find each cited member or block in the new file and take its
    lines, by script or by the editor's symbol search, never by adding an offset to the old numbers.
    Each citation the round corrected is then read at its target. Then run `scan.py`: its
    "verification.md citations" check (part of `--gate`) reports a range that starts on a blank line, a
    lone brace or inside a statement, or ends on a blank line, an opening brace, inside a statement or
    on the comment of the next member after code; a backticked name that is not in the cited lines; a
    row that cites the old path of a file the branch moved; and a cited block that moved under a
    citation the branch did not write. Seen in review: in one branch the citations were wrong or off by
    one in six rounds; run on that branch's history, the check flags five of those rounds.

A fix that adds state — a mark, an "accepted" flag, a lock, a retry, a fallback — is new code and
goes through `failure-paths.md` like any other: in past rounds most new findings were in exactly
that code. The same rule covers writing new code of the kinds that are easy to get wrong: side
effects after the primary action, external calls, background loops, queues, retries and leases.

## Checklist

- The class is fixed, not the cited line; an enumerable class is closed by a guard test (§1, §4)
- The other paths are walked: create and update, the old lookup, old rows and archives, the other DB (§2)
- Each behavioural fix has a test seen red before it, or proven with `prove-red.sh` in the listed cases, or its commit says why not (§3)
- All findings of one review are fixed in one batch, with one red and one green run per test project, and the batch check ran on it (§5, §6)
- The batch check: scan gate exit 0, hints answered, texts re-read, checklists walked, red results present (§6)
- Each ID of the reviewer's report has its change and evidence, or the reason for another disposition (§6)
- A rejected finding has the evidence a fix needs, for every caller and entry kind it names (§7)
- A suggested fix was derived from its class and walked through `failure-paths.md` before it was taken (§8)
- Each number and absolute word the round wrote has its test (with a mutation when a caller depends on the value) or CODE-ONLY; a library's behaviour, its characterization test (§9)
- A remark or question not fixed is under Known limitations, with the decision, the reason and who decided (§11)
- A row the round touches cites by name; a moved line citation is taken again from the code and read at its target; the citation check is clean (§12)
