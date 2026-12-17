---
name: lime-engineering
description: Implement, debug and verify software changes using repository evidence, reproduction steps, focused tests and integration checks.
---

# Engineering and testing

Inspect the relevant implementation, callers and tests. Identify the cause or missing behavior and define a check that would fail before the fix. Follow the project's patterns. Verify the changed path and one important edge case. Report concrete results and remaining risks. Keep changes within scope and preserve the user's work.

## Establish evidence

Trace an input from its entry point through state, persistence and the visible result. Locate the first place expected and actual behavior diverge. Check installed dependency versions and local documentation before relying on a remembered API. For intermittent problems record ordering and cancellation, then simulate a delayed response, a switch of context or a restart.

## Finish a complete change

Make the smallest coherent change that fixes the underlying issue. Cover existing data, errors and rollback where relevant. Use temporary data for destructive scenarios. Prefer a narrow regression test followed by the affected integration checks. When a command fails, inspect the first meaningful failure and change the approach. Repeating the same failing command supplies no new evidence.

Compare the final diff with the original request. Check that the program builds, starts and reaches the changed behavior when the environment permits. Distinguish checks run from checks proposed, and disclose blocked verification.
