# PA2 to F1 Places migration review

Status: draft · Owner: Nhan

This is a migration decision record, not a multi-endpoint contract. Individual
F1 operations are [list](endpoints/f1-get-places.md),
[filters](endpoints/f1-get-place-filters.md) and
[detail](endpoints/f1-get-place-detail.md).

The existing [PA2 contract](get-places.md), implementation and tests remain the
baseline until implementation work explicitly adopts the reviewed F1 revision.
These new drafts do not claim that baseline already changed. Preserve the pa2 tag
and history; no test assertions/validator rules are weakened to obtain green.

| PA2 behavior | Proposed F1 replacement | Reason |
| --- | --- | --- |
| Integer place IDs | Source string IDs such as p001 | Shared identity across dataset/features |
| cafe/food/attraction enum | Published dataset category codes | Preserve 12 supplied categories |
| q1/q3 | Legacy source district labels | Preserve 20 supplied labels |
| Eligible-only list | Public browsing plus planningEligible filter/reasons | Incomplete public data is visible but never plannable |
| Four query keys | Add priceLevel/openFrom/openUntil/planningEligible | Required F1 filter surface |
| Small response | Cards/detail/filter options/datasetVersion | Support UI and shared consumers |
| 400/500 application types | Add nondisclosing detail 404 and temporary catalog 503 | Distinguish unavailable identity/storage |
| New version plus at least 90 days notice for breaking changes | Explicitly reviewed exception for internal PA2-to-F1 transition on existing routes | User permits changing the earlier exercise API; do not invent deployed legacy clients |

Retain public access, explicit validation, pagination defaults/bounds, stable
ordering, RFC 9457, no-store, read-only retries and fixed safe 500 detail.
The earlier contract is not wholly wrong because the checkpoint has passed.

Implementation sequence: review/adopt contract revision and migration exception,
then update tests to that behavior, then implementation in traceable changes.
UI/current clients must migrate deliberately; no completed migration is claimed.

After this transition, optional response fields with unchanged meaning can be
compatible if ignored by clients. Changing required/type/nullability, meaning,
permissions, eligibility, sort/error semantics or removing fields is breaking.
Strict unknown-query rejection means not every additive request/enum change is
safe for old consumers. Before retiring a used interface, define replacement
route/version, actual notice/deprecation/removal dates and migration guidance;
do not emit fictional Sunset/Deprecation promises or silently override the policy.
