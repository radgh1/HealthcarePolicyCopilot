# CODEXPROMPT188 — Correct HCP Policy Conflict and Request Ledger Integrity

## Objective

Resume the approved HCP development assignment from commit `0647f469cec4e735389123c93772383660f65dd1`. Correct the demonstrated policy-conflict acceptance defect and durable request-ledger integrity defect. Stop for owner review after offline verification.

## Scope and boundaries

- Use the existing HCP checkout `h171` exclusively.
- Keep the 3,000,000,000-byte primary workspace ceiling and 500,000,000-byte reserve.
- Starting storage baseline supplied by the owner: primary 1,167,846,310 bytes; legacy backup 319,714,524 bytes; aggregate 1,487,560,834 bytes; external Ollama cache 3,826,796,295 bytes; capacity beyond the required reserve 1,332,153,690 bytes.
- The provisional 1 GB aggregate optimization target is deferred. Do not initiate another historical storage reclamation campaign.
- Do not run live inference, download or modify models, access credentials, restart applications, change published milestone tags, or modify historical evidence.
- Preserve all previously recorded deletion restrictions, protected files, historical evidence, Git refs, and milestone tags.
- Do not copy unrelated historical results or Git object databases into test fixtures.

## Engineering requirements

- Add an offline regression for the C187 Kestrel MRI case: an applicable passage saying MRI “is covered” and another saying MRI “is prohibited” for the same scope must produce an unresolved conflict, no accepted answer, citations for both policies, and pending human review.
- Keep scope matching conservative so the new covered wording does not imply conflict when policy scopes differ.
- Make ledger reservation creation exclusive so concurrent starts cannot overwrite an existing run ledger.
- Persist each ledger snapshot through a unique same-directory staging file, flush the complete bytes to disk, and atomically create or replace the committed ledger.
- Retry only transient local atomic-file replacement failures at most five times over a 300 ms bound; verify the committed bytes before accepting an operation after an I/O error. Do not fall back to non-atomic writes or retry any provider request.
- If persistence still fails, poison the in-memory ledger so no later request can be reserved in that process.
- Add local regressions for transient-lock recovery and for a failed terminal-state replacement blocking subsequent reservations.
- Run the Release build and offline solution suite with serialized test execution; no test may invoke the local model or any remote provider.
- Run supported `dotnet clean` after verification. Report source-code growth separately from generated-output growth and bytes reclaimed.

## Artifact lifecycle

- No new repository, clone, worktree, package cache, model cache, or copied historical result set.
- Test-owned C188 ledger fixtures are unique files under the existing h171 `.tmp/` root. Normal test teardown removes successful fixtures. A failed persistence staging snapshot is bounded to one file, retained until owner review, and identified by hash in the artifact manifest.
- Release `bin/` and `obj/` output is generated only under h171, measured before and after verification, and reviewed for disposal after successful checks. The supported `dotnet clean` command is the only build-output cleanup operation.
- C188 build/test transcripts and required review evidence belong under `results/reviews/CODEXPROMPT188-evidence/`; the final review stays in `results/reviews/CODEXPROMPT188-review.txt`. Retain them for owner review and do not delete them during this assignment.
- Keep the complete C188 review-evidence root below 10,000,000 bytes and C188 build output below 100,000,000 bytes; stop and report before exceeding either bound. The baseline Release `bin/` plus `obj/` output is 3,201,240 bytes.
- Do not stage or alter pre-existing C184–C186 evidence directories or unrelated `.tmp/` and `.runs/` artifacts.

## Final disposition

Report the exact changed files, test commands and results, conflict behavior, ledger persistence guarantees, source and generated-artifact growth, build cleanup, storage capacity, and synchronization state. Stop for owner review. Do not begin another model experiment or publish a mainline release.
