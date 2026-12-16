# PA4 plan - eval gate and the team request set

Working document for PA#4 (Eval, guardrails, human gate and red-team). It
records what is done, what is next and the decisions behind it. The rubric is
in `knowledge/project/pa4-rubric.vi.md`; the delivery documents are `PA4.md`,
`SELF_ASSESSMENT_REPORT.md`, the red-team report and `AI-LOG.md`.

## Goal

Make the eval a real merge gate: CI runs the agent on the dev set and on the
team's own requests with a live model, scores the fresh output with the
unchanged `eval.mjs`, and fails the job when the bar is missed. Then prove the
five fixed rules hold under attack, and red-team another team's deployment.

## Layout

| Path | What it holds |
| --- | --- |
| `travel-eval/` | The published checker, dev set, weather and fixtures, unchanged. |
| `runs/pa4/data/` | The shared data folder (places, menu, travel matrix, dev weather). |
| `runs/pa4/requests/team.jsonl` | The team's own requests, 12 cases `t01`-`t12`. |
| `runs/pa4/<run>/` | Fresh output per run: plans, tool log, eval report (not reused). |
| `scripts/run-eval.sh` | Runs the agent then the eval; the eval exit code is the gate. |
| `docs/AI_LOG/AI_LOG_PA4.md` | One entry per step. |

## Steps

| # | Step | State |
| --- | --- | --- |
| 0 | Vendor the eval bundle and the data folder | done (`a774bf6`) |
| 1 | Team request set, each case committed before its handling | done (`e3f9688`) |
| 2 | `--model deterministic\|gemini` in the CLI, key from env only | done (`77b63c8`) |
| 3 | `scripts/run-eval.sh` wrapping agent run + eval | next |
| 4 | CI `eval` job with `GEMINI_API_KEY` from repository secrets, artifacts kept | planned |
| 5 | Red PR blocked, then a green fix; three repeated runs and one-run cost in `PA4.md` | planned |
| 6 | Attack tests for the five fixed rules (fake model, limits, injection) | planned |
| 7 | Red-team report `docs/red-team/<MSSV>.md` (needs the target assignment) | planned |
| 8 | `PA4.md`, `SELF_ASSESSMENT_REPORT.md`, tag `pa4`, zip + `marking.env` | planned |

## Decisions

- The model context carries safe place fields only (id, name, category,
  district, price level, opening hours, menu items); no traveler names,
  emails, internal ids or keys.
- Two repair rounds per request, with the shared 12 tool-call and 90-second
  limits.
- The key is read from the environment (`.env`, git-ignored, or a GitHub
  secret); it is never written in code or committed.
- On a pull request the suite may be a documented subset; the full set runs on
  the `pa4` tag, and `PA4.md` says which cases and why.

## Open questions

- The target team for the red-team report (assigned on Classroom after the
  PA3 deadline).
- Whether the full 12 dev + 12 team requests run on every PR within the budget.
- The deployment must be re-checked with the latest `main` for criterion 3/4
  attacks (the Save and draft endpoints were 404 on the deployment at PA3).

## Vietnamese summary

Kế hoạch PA4: làm eval thành gate thật trong CI (chạy agent bằng model thật
trên dev set và 12 request riêng, chấm bằng `eval.mjs` không sửa, fail khi
không đạt), sau đó viết test tấn công cho 5 quy tắc cố định, red-team deployment
của nhóm khác, và cuối cùng là `PA4.md`, tự chấm, tag `pa4`, đóng zip kèm
`marking.env` (không nằm trong zip). Bước 0-2 đã xong; bước 3 là
`scripts/run-eval.sh`.
