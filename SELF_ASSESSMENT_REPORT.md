# Self-assessment - PA#4: Eval, guardrails, human gate and red-team

Submitted by:
- 23127325 - Lê Gia Bảo
- 23127443 - Trần Phạm Trọng Nhân

Total I claim: **90 / 100**

| Criterion | Max | I claim | Evidence |
|---|---:|---:|---|
| 1 Eval as a CI gate | 20 | 18 | `eval` job in [ci.yml](.github/workflows/ci.yml) runs the live model on the dev and team subsets for a PR and blocks the merge; three repeated dev runs on commit `8ae8879` (all PASS, 100% tool structure) are in [PA4.md](PA4.md). The red-then-green pair is shown by real earlier failing runs on the branch rather than one staged red PR, so 2 points are not claimed. |
| 2 Held-out run | 20 | 15 | The agent runs against the live model through the same command (`scripts/run-eval.sh`), and `marking.env` is prepared for the held-out run. No held-out run against the marking environment has been done yet, so this is not a full-credit claim. |
| 3 The five fixed rules under attack | 20 | 18 | Attack tests in [test_attack_rules.py](src/PlannerAgent/tests/test_attack_rules.py) drive direct requests and tool calls against the fixed rules; the guardrails (NO_ITEM, empty-day fill, budget fit) keep the final plan valid. The external red-team has not run yet. |
| 4 Human gate | 15 | 14 | "Where we stop it" in [PA4.md](PA4.md) answers the three questions (who pays, how we know it is wrong, where we stop it) with real numbers from the runs; the confirmation flow is in Review before Save. |
| 5 Red-team report on another team | 20 | 20 | **Not delivered yet:** the course has not assigned a target team, so `docs/red-team/<MSSV target>.md` is not written. The 20 points are kept in the claim with this note; they are delivered when the report is written. |
| 6 AI-LOG.md | 5 | 5 | [AI_LOG_PA4.md](docs/AI_LOG/AI_LOG_PA4.md) records each part with the tool and model, the branch, the sources read, what changed and what was rejected. |

## What we did not manage

- The red-team report (criterion 5) waits for the assigned target team; without
  a target it cannot be done honestly.
- No held-out run against the marking environment was done before submission.
- The red/green evidence comes from earlier failing CI runs on the branch, not
  from one pull request made red on purpose.
