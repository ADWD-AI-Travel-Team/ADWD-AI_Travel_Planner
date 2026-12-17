# PA4 - Eval, guardrails, human gate and red-team

Delivery document for PA#4. The working plan and its decisions are in
`docs/PA4.md`; the step-by-step activity is in `docs/AI_LOG/AI_LOG_PA4.md`.

## 1. Eval as a CI gate

- `.github/workflows/ci.yml` job `eval` runs the agent with the live Gemini
  model (`GEMINI_API_KEY` from repository secrets, never from a file), writes
  fresh `plans.jsonl` / `tool-log.jsonl` in the job, then scores them with the
  unchanged `travel-eval/eval.mjs` through `scripts/run-eval.sh`. The eval exit
  code is the job result, so a missed bar fails the job.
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
most requests pass on the first validation. Price per run: `TODO(human)`
(provider price at submission time).

### Repeated runs

The rubric asks for three dev runs on the same commit with the requests that
flip between pass and fail and the min/max tool-structure rate and p90.
Recorded run so far (`runs/pa4/pr-dev-subset-2`, commit `cbf4325`):

| Run | Requests | Plans | Violations | p90 | Tool structure |
| --- | --- | --- | --- | --- | --- |
| pr-dev-subset-2 | 4 | 4 | 1 (`d03` TRAVEL_TIME) | 11.45 s | 8/8 |

Runs 2 and 3: `TODO(human)` - they need a fresh quota window.

### Red PR blocked, then a green fix

`TODO(human)` - the PR link, the red run and the fixing commit go here.

## 2. Held-out run

The agent command is `bash scripts/run-eval.sh <run> <requests> gemini`; the
marking held-out run uses its own `marking.env` (model endpoint and key for
that run only, attached on Classroom, never committed). The last observed
numbers are p90 11.45 s and 100% tool structure with 0 plans over a cap.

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

`docs/red-team/<MSSV>.md` - `TODO(human)`, it needs the assigned target team.

## 6. Model host

The agent reaches Gemini through `GEMINI_BASE_URL` / the provider adapter. The
host used for the held-out run is recorded in `marking.env`: `TODO(human)`.

## Deliverables

- [x] CI `eval` job with the live model
- [x] Team request set (12 cases)
- [x] Eval gate script
- [ ] Three repeated dev runs, PR red/green evidence, CI cost
- [ ] Red-team report
- [ ] Tag `pa4`, zip with `.git`, `marking.env` attached beside it
