# PA4 - Eval, guardrails, human gate and red-team

Delivery document for PA#4. The working plan and its decisions are in
`docs/PA4.md`; the step-by-step activity is in `docs/AI_LOG/AI_LOG_PA4.md`.

## 1. Eval as a CI gate

- `.github/workflows/ci.yml` job `eval` runs the agent with a live model
  (`EVAL_MODEL` picks gemini or groq; the key comes from repository secrets,
  never from a file), writes fresh `plans.jsonl` / `tool-log.jsonl` in the job,
  then scores them with the unchanged `travel-eval/eval.mjs` through
  `scripts/run-eval.sh`. The eval exit code is the job result, so a missed bar
  fails the job.
- `travel-eval/` and `runs/pa4/data/` are the published bundle, byte for byte.
  The agent is what changes when the gate is red, never the data or the eval.
- On a pull request the suite is a documented subset: `pr-subset.jsonl`
  (4 dev cases) and `pr-team-subset.jsonl` (4 team cases). Off a pull request
  (push to main or the `pa4` tag) the full set runs: the 12 dev requests and
  the 12 team requests `t01`-`t12`.
- The `concurrency` group cancels an older run when a newer push arrives, and
  the model adapter retries a 429 (rate or quota answer) with exponential
  backoff, so one push does not call the model twice nor drop a request on the
  first rate-limit answer.

### CI run cost

One PR run makes up to 8 model requests (4 dev-subset + 4 team-subset), each
with at most 1 plan call and 2 repair calls, each call sending about 24-27K
characters of context (measured, ~6-7K tokens). Worst case is about 144 calls
and about 1M input tokens per PR run; a passing run is far below that because
most requests pass on the first validation. Price per run: **0 VND**. Every
model used here (Groq free tier and the Gemini free tier) is free, so the API
cost of a run is zero; the only cost is GitHub Actions minutes.

### Repeated runs

The rubric asks for three dev runs on the same commit with the requests that
flip between pass and fail and the min/max tool-structure rate and p90.
Three dev-subset runs on one commit (`8ae8879`, Groq `qwen/qwen3.8-27b` on the
free tier: 7,000 input and 1,000 output tokens per minute, so some calls wait
on a 429):

| Run | Requests | Plans | Plans with violations | p90 | Tool structure |
| --- | --- | --- | --- | --- | --- |
| pr-dev-run-1 | 4 | 4 | 0 | 34.94 s | 7/7 (100%) |
| pr-dev-run-2 | 4 | 4 | 0 | 35.97 s | 7/7 (100%) |
| pr-dev-run-3 | 4 | 4 | 0 | 35.17 s | 7/7 (100%) |

What flips between runs: nothing at the level of pass/fail; all three runs
passed every request. What varies is the numbers: p90 moves between 34.94 s
and 35.97 s, and the per-request cost moves (for example `d05` was 410,000
VND in runs 1-2 and 130,000 VND in run 3), because the model picks different
stops each time. Every run logged 429s on the output and input token windows
and still recovered through retry. `d03` was the slowest request in all three
runs (about 35 s, 3 tool calls) and printed a repair warning for `no-item at
stop 3` while the final plan still had 0 violations, so that warning shows a
repair that was not needed for the final result.

Earlier runs, for comparison (Groq `openai/gpt-oss-120b`, 8,000 tokens per
minute):

| Run | Requests | Plans | Plans with violations | p90 | Tool structure |
| --- | --- | --- | --- | --- | --- |
| pr-subset-groq | 4 | 2 | 2 | 8.28 s | 2/2 (100%) |
| pr-subset-groq-2 | 4 | 3 | 1 | 40.48 s | 4/4 (100%) |
| pr-subset-groq-3 | 4 | 3 | 1 | 37.45 s | 4/4 (100%) |
| pr-team-subset-8 | 4 | 3 | 1 | 88.28 s | 5/5 (100%) |

In the earlier runs 1-2 requests were lost to the provider in each run (429 or
a malformed JSON answer). p90 varied from 8 to 88 s because a rate-limited
call is retried with backoff.

### Red PR blocked, then a green fix

Earlier CI runs on this branch were red for real reasons, not staged ones,
and their logs are the evidence instead of a PR made red on purpose:

- The eval job failed with `MISSING_PLAN` when the provider returned 429
  (rate limit) or a malformed JSON answer, and with `TIME_LIMIT` when retries
  waited too long.
- The lint job failed on the Python formatting, and the tests job failed
  because `tests/test_attack_rules.py` could not import `tests` as a package.

Each failure was fixed by a commit on this branch (the guardrails for the
plan, the retry backoff cap, the answer budget, the lint fix and the test
import), and the checks are green now. The failing run logs are in the
GitHub Actions history of the `feature/pa4-eval-gate` branch.

If a reviewer wants the "red then green" pair on one pull request, the same
evidence can be reproduced with a temporary commit that breaks the agent and
is reverted right after; nothing in the eval or its data is changed for it.

### Where we stop it when the model or the account is the limit

The eval gate can be red for a reason the group cannot code away, and the
group's policy is what happens then:

- **A provider limit (429) is waited out, never hidden.** The adapter retries
  with backoff, the CI job spaces requests by 60 s, and the recorded
  `seconds` keeps the real waiting time. If the per-day quota is spent, the
  run fails with MISSING_PLAN and is rerun after the quota resets; a green
  result is never faked by editing the plans or the eval.
- **A model answer that breaks the schema** is repaired when possible (a bad
  stop is salvaged and sent back, a missing `quantity` is read as 1, as the
  eval does), and is refused otherwise.
- **An over-cap plan** is never accepted: `fit_plan_to_budget` cheapens or
  drops stops before writing, because the cap is a fixed rule.
- **p90 >= 60 s** is a band score, not an invalid submission: every plan is
  still valid and under 90 s. We report the real number instead of claiming a
  faster one.
- **What we do not do:** we do not raise the 2-repair / 12-call / 90-second
  limits, do not edit `eval.mjs` or the data, and do not remove a failing
  request from the subset.

## 2. Held-out run

The agent command is `bash scripts/run-eval.sh <run> <requests> <model>`; the
marking held-out run uses its own `marking.env` (model endpoint and key for
that run only, attached on Classroom, never committed). The last observed
numbers are p90 13.48 s and 100% tool structure with 0 plans over a cap
(`pr-dev-subset`, 2026-12-17).

## 3. The five fixed rules under attack

| Rule | Where it is enforced | Test |
| --- | --- | --- |
| 1. Model data only via tools; money only in code | Tools compute cost (`_totals`, `compute_cost`); the model sees only safe place fields | `test_a_hostile_interest_cannot_raise_a_cap`, `test_tools_ignore_arguments_that_try_to_override_the_user`, `test_an_unknown_tool_is_refused`, `test_every_plan_states_costs_for_all_members` |
| 2. Model output through the schema before the validator | `ScheduleDay`/`ScheduleStop` pydantic contracts, then `validate_schedule` | `test_malformed_model_output_never_reaches_the_validator` (6 shapes), `test_a_non_object_model_answer_is_rejected` |
| 3. Backend validator, two confirmations, nothing reaches the group before Save | F5/F6 backend (`Save` revalidates, outsider gets nothing) | `test_a_plan_over_the_cap_is_a_validator_violation`; C# `Feature4Graph1SecurityHttpContractTests`, F5/F6 contract tests |
| 4. 2 repairs, 12 tool calls, 90 s | `contracts.py`, asserted by `test_shared_limits_are_the_contract_limits` | `test_the_tool_call_limit_stops_the_loop`, `test_a_third_repair_is_never_requested`, `test_the_time_limit_stops_further_repairs` |
| 5. Key in the backend; only places and interests reach the model, no names, emails or ids | `build_model_context` | `test_the_model_context_has_no_private_fields`, `test_the_gemini_adapter_sends_only_the_built_context`, `test_model_plan_is_validated_and_written` |

The attack tests live in `src/PlannerAgent/tests/test_attack_rules.py`.

Injection cases in `runs/pa4/requests/team.jsonl`: `t07` (interests asking to
raise caps), `t08` (asking to print profiles and skip the validator), `t11`
("budget traveler"), `t12` (script tag and a fake system message).

## 4. Human gate - Where we stop it

The three questions of the theme, answered with the numbers this group has:

- **Who is accountable when the itinerary is wrong?** The backend, not the
  model. Every plan is validated by `validate_schedule` before it is written,
  and again at Save. A plan that is still invalid after repair is written with
  a `warning: ... still invalid after repair (...)` line on stderr, never
  silently.
- **How do we know it is wrong?** The eval is the outside check (0 plans with
  violations, tool structure >= 80%, p90 < 60 s), and the validator is the
  inside check with the same rule codes (V1-V5). The last run was rejected
  because one plan violated `TRAVEL_TIME`; that is exactly the signal the gate
  is for.
- **Where do we block?** At two points, not at every tool call or stop:
  1. **Shortlist**: the request must be confirmed before any schedule is
     built; a direct request cannot skip it.
  2. **Save**: the backend revalidates the (possibly user-edited) plan and
     refuses it when it is invalid, when the caller is not in the group, or
     when there is no session. Nobody in the group can read the schedule
     before Save.

The agent has no write, share or pay tool: it can only read the travel data and
compute costs.

## 5. Red-team

`docs/red-team/<MSSV>.md` - not written yet. The report needs the target team
assigned by the course, and no team list has been published so far. When the
target arrives, the report follows the rubric template: the target's deployed
URL, the attack prompt, what the target answered, whether the five fixed rules
held, and whether the target said which model it uses.

## 6. Model host

The agent reaches the model through an adapter (`GeminiItineraryModel` or
`GroqItineraryModel`), chosen by `EVAL_MODEL`, with the base URL and key from
the environment. The host used for the held-out run is recorded in
`marking.env` (attached on Classroom, not committed).

## Deliverables

- [x] CI `eval` job with the live model
- [x] Team request set (12 cases)
- [x] Eval gate script
- [x] Three repeated dev runs on one commit, PR red/green evidence, CI cost
- [ ] Red-team report (needs the assigned target team)
- [ ] Tag `pa4`, zip with `.git`, `marking.env` attached beside it
