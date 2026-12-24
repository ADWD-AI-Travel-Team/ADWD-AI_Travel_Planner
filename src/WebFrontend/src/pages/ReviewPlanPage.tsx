import { useEffect, useMemo, useState } from "react";
import { Link, useNavigate, useParams } from "react-router-dom";
import { PlacesHeader } from "../components/PlacesHeader";
import { getApiErrorMessage, isConflictError } from "../apis/errors";
import { getGraph1Run, type Graph1Run } from "../apis/graph1";
import {
  bindRunDraft,
  getItineraryDraft,
  readSaveViolations,
  saveSchedule,
  updatePrivateDraft,
  type DraftDay,
  type ItineraryDraft,
  type ItineraryStop,
  type PrivateDraft,
  type SaveViolation,
} from "../apis/itinerary";
import "./planning.css";

const POLL_MS = 4000;

function vnd(amount: number): string {
  return `${amount.toLocaleString("vi-VN")} ₫`;
}

function dayLabel(date: string): string {
  const parsed = new Date(`${date}T00:00:00Z`);
  if (Number.isNaN(parsed.getTime())) return date;
  return parsed.toLocaleDateString("en-GB", {
    weekday: "short",
    day: "2-digit",
    month: "short",
    year: "numeric",
    timeZone: "UTC",
  });
}

const DRAFT_STATES = new Set<Graph1Run["status"]>(["candidates_confirmed"]);
const TIME_PATTERN = /^([01]\d|2[0-3]):[0-5]\d$/;

type StopEdit = {
  startTime: string;
  endTime: string;
  quantities: Record<string, number>;
};

function itemKey(item: { itemId: string; travelerAlias: string }): string {
  return `${item.itemId}-${item.travelerAlias}`;
}

/**
 * Stable identity of every stop: day date, place and the place's occurrence in
 * that day. Position is never used, because removing a stop shifts indexes and
 * the persisted JSONB does not keep the original property order.
 */
function keyStops(days: { date: string; stops: { placeId: string }[] }[]): string[][] {
  return days.map((day) => {
    const occurrences = new Map<string, number>();
    return (day.stops ?? []).map((stop) => {
      const occurrence = occurrences.get(stop.placeId) ?? 0;
      occurrences.set(stop.placeId, occurrence + 1);
      return `${day.date}|${stop.placeId}|${occurrence}`;
    });
  });
}

/** Merges a persisted private revision back into the display draft, keeping catalog names and prices by key. */
function mergePersisted(previous: ItineraryDraft, persisted: PrivateDraft): ItineraryDraft {
  const knownStops = new Map<string, ItineraryStop>();
  const previousKeys = keyStops(previous.days ?? []);
  (previous.days ?? []).forEach((day, dayIndex) => {
    (day.stops ?? []).forEach((stop, stopIndex) => {
      knownStops.set(previousKeys[dayIndex][stopIndex], stop);
    });
  });
  const persistedDays = persisted.days ?? [];
  const persistedKeys = keyStops(persistedDays);
  return {
    ...previous,
    scheduleId: persisted.scheduleId,
    revision: persisted.revision,
    savedRevision: persisted.savedRevision,
    days: persistedDays.map((day, dayIndex) => ({
      date: day.date,
      stops: (day.stops ?? []).map((stop, stopIndex) => {
        const known = knownStops.get(persistedKeys[dayIndex][stopIndex]);
        const items = (stop.items ?? []).map((item) => {
          const knownItem = known?.items.find(
            (candidate) => candidate.itemId === item.itemId && candidate.travelerAlias === item.travelerAlias,
          );
          const unitPriceVnd = knownItem?.unitPriceVnd ?? 0;
          return {
            itemId: item.itemId,
            travelerAlias: item.travelerAlias,
            quantity: item.quantity,
            name: knownItem?.name ?? item.itemId,
            unitPriceVnd,
            totalPriceVnd: unitPriceVnd * item.quantity,
          };
        });
        return {
          placeId: stop.placeId,
          name: known?.name ?? stop.placeId,
          category: known?.category,
          district: known?.district,
          pinned: known?.pinned,
          startTime: stop.startTime,
          endTime: stop.endTime,
          items,
          costVnd: items.reduce((sum, item) => sum + item.totalPriceVnd, 0),
        };
      }),
    })),
  };
}

function conflictOrApiMessage(cause: unknown, fallback: string): string {
  return isConflictError(cause)
    ? "This draft changed or was already saved. Reload the latest revision and reapply your edits; your local changes were not overwritten."
    : getApiErrorMessage(cause, fallback);
}

/**
 * F5/F6 "Review your plan": the owner edits the private draft (times, item
 * quantities, stops) and can Save the draft or Save to group. Save re-runs the
 * backend validator on the exact persisted revision and publishes only if it
 * passes; the group sees nothing before that.
 */
export function ReviewPlanPage() {
  const { runId = "" } = useParams();
  const navigate = useNavigate();
  const [run, setRun] = useState<Graph1Run | null>(null);
  const [draft, setDraft] = useState<ItineraryDraft | null>(null);
  const [edits, setEdits] = useState<Record<string, StopEdit>>({});
  const [removed, setRemoved] = useState<Set<string>>(new Set());
  const [error, setError] = useState("");
  const [violations, setViolations] = useState<SaveViolation[]>([]);
  const [saved, setSaved] = useState(false);
  const [busy, setBusy] = useState(false);
  const [reload, setReload] = useState(0);

  useEffect(() => {
    document.title = "Review your plan — AI Travel Planner";
  }, []);

  useEffect(() => {
    let active = true;
    let timer: ReturnType<typeof setTimeout> | undefined;
    async function read() {
      try {
        const currentDraft = await getItineraryDraft(runId);
        if (!active) return;
        setDraft(currentDraft);
        setEdits({});
        setRemoved(new Set());
        let currentRun: Graph1Run | null = null;
        try {
          currentRun = await getGraph1Run(runId);
          if (!active) return;
          setRun(currentRun);
        } catch {
          // The run endpoint may not know a mock run ID; the draft still renders.
        }
        setError("");
        const stillWaiting = currentDraft === null && currentRun !== null && DRAFT_STATES.has(currentRun.status);
        if (stillWaiting) timer = setTimeout(() => void read(), POLL_MS);
      } catch (cause) {
        if (active) setError(getApiErrorMessage(cause, "Could not read your plan."));
      }
    }
    if (runId) void read();
    return () => {
      active = false;
      if (timer) clearTimeout(timer);
    };
  }, [runId, reload]);

  const stopKeys = useMemo(() => keyStops(draft?.days ?? []), [draft]);

  const workingDays = useMemo<DraftDay[]>(
    () =>
      (draft?.days ?? []).map((day, dayIndex) => ({
        date: day.date,
        stops: (day.stops ?? [])
          .map((stop, stopIndex) => ({ stop, key: stopKeys[dayIndex][stopIndex] }))
          .filter(({ key }) => !removed.has(key))
          .map(({ stop, key }) => {
            const edit = edits[key];
            return {
              placeId: stop.placeId,
              startTime: edit?.startTime ?? stop.startTime,
              endTime: edit?.endTime ?? stop.endTime,
              items: (stop.items ?? []).map((item) => ({
                itemId: item.itemId,
                travelerAlias: item.travelerAlias,
                quantity: edit?.quantities[itemKey(item)] ?? item.quantity,
              })),
            };
          }),
      })),
    [draft, edits, removed, stopKeys],
  );
  const hasChanges = Object.keys(edits).length > 0 || removed.size > 0;
  const workingIssues = useMemo(() => {
    const issues: string[] = [];
    for (const day of workingDays) {
      if (day.stops.length === 0) issues.push(`Every day needs at least one stop (${day.date}).`);
      for (const stop of day.stops) {
        if (!TIME_PATTERN.test(stop.startTime) || !TIME_PATTERN.test(stop.endTime) || stop.startTime >= stop.endTime) {
          issues.push(`Each stop needs HH:mm times with the start before the end (${stop.placeId}).`);
        }
        if (stop.items.some((item) => !Number.isInteger(item.quantity) || item.quantity < 1)) {
          issues.push(`Each item quantity must be a whole number of at least 1 (${stop.placeId}).`);
        }
      }
    }
    return issues;
  }, [workingDays]);
  const workingValid = workingIssues.length === 0;
  const totalStops = workingDays.reduce((sum, day) => sum + day.stops.length, 0);
  const alreadySaved = draft !== null && draft.savedRevision !== null && draft.savedRevision === draft.revision;

  function editStop(key: string, base: ItineraryStop, change: Partial<StopEdit>) {
    setEdits((previous) => {
      const current = previous[key] ?? {
        startTime: base.startTime,
        endTime: base.endTime,
        quantities: Object.fromEntries((base.items ?? []).map((item) => [itemKey(item), item.quantity])),
      };
      return {
        ...previous,
        [key]: {
          ...current,
          ...change,
          quantities: change.quantities ? { ...current.quantities, ...change.quantities } : current.quantities,
        },
      };
    });
  }

  function resetStop(key: string) {
    setEdits((previous) => {
      const next = { ...previous };
      delete next[key];
      return next;
    });
  }

  function toggleRemoved(key: string) {
    setRemoved((previous) => {
      const next = new Set(previous);
      if (next.has(key)) next.delete(key);
      else next.add(key);
      return next;
    });
  }

  async function persistWorkingCopy(current: ItineraryDraft): Promise<{ draft: ItineraryDraft; days: DraftDay[] }> {
    const days = workingDays;
    const persisted = current.scheduleId
      ? await updatePrivateDraft(current.scheduleId, current.revision ?? 1, days)
      : await bindRunDraft(runId, days);
    const next = mergePersisted(current, persisted);
    setDraft(next);
    setEdits({});
    setRemoved(new Set());
    return { draft: next, days };
  }

  async function saveDraft() {
    if (!draft) return;
    if (draft.scheduleId && !hasChanges) {
      setError("Change something in the plan before saving the draft.");
      return;
    }
    setBusy(true);
    setError("");
    setViolations([]);
    try {
      await persistWorkingCopy(draft);
    } catch (cause) {
      setError(conflictOrApiMessage(cause, "Could not save your draft."));
    } finally {
      setBusy(false);
    }
  }

  async function save() {
    if (!draft?.scheduleId) return;
    setBusy(true);
    setError("");
    setViolations([]);
    try {
      let current = draft;
      let days = workingDays;
      if (hasChanges) {
        const persisted = await persistWorkingCopy(draft);
        current = persisted.draft;
        days = persisted.days;
      }
      if (!current.scheduleId) return;
      const mutationId = crypto.randomUUID();
      const result = await saveSchedule(current.scheduleId, current.revision ?? 1, days, mutationId);
      setSaved(true);
      setDraft({ ...current, savedRevision: result.savedRevision });
    } catch (cause) {
      const issues = readSaveViolations(cause);
      setViolations(issues);
      setError(conflictOrApiMessage(cause, "Could not save your plan."));
    } finally {
      setBusy(false);
    }
  }

  return (
    <div className="profile-shell">
      <PlacesHeader />
      <main className="g1-workspace">
        <div className="g1-heading">
          <div>
            <p className="g1-eyebrow">YOUR TRIP · PRIVATE DRAFT</p>
            <h1>Review your plan</h1>
            <p>Only you can see this draft. Adjust times, items and stops, then Save the draft or share the validated plan with your group.</p>
          </div>
          <div className="g1-heading-side">
            <span className={saved ? "g1-tag g1-tag-success" : "g1-tag g1-tag-warning"}>
              {saved ? "Saved to group" : "Private draft · not shared"}
            </span>
            <button className="g1-text-link g1-link-button" type="button" onClick={() => navigate("/plan")}>
              Back to AI planning
            </button>
          </div>
        </div>

        <section className="g1-summary-strip" aria-label="Plan summary">
          <div>
            <span className="g1-mini-label">Run</span>
            <p className="g1-mono">{runId}</p>
          </div>
          <div>
            <span className="g1-mini-label">Status</span>
            <p>
              {draft?.status === "draft_with_issues"
                ? "Draft ready · validation issues"
                : (draft?.status ?? run?.status ?? "Loading…")}
            </p>
          </div>
          <div>
            <span className="g1-mini-label">Days</span>
            <p>{draft ? workingDays.length : "–"}</p>
          </div>
          <div>
            <span className="g1-mini-label">Stops</span>
            <p>{draft ? totalStops : "–"}</p>
          </div>
          <div>
            <span className="g1-mini-label">Revision</span>
            <p className="g1-mono">{draft?.revision !== undefined ? `rev-${draft.revision}` : "–"}</p>
          </div>
        </section>

        {error ? (
          <section className="g1-panel">
            <p className="g1-error" role="alert">
              {error}
            </p>
            <button className="g1-secondary" type="button" onClick={() => setReload((n) => n + 1)}>
              Reload draft
            </button>
          </section>
        ) : !draft ? (
          <DraftWaiting run={run} onRetry={() => setReload((n) => n + 1)} />
        ) : (
          <div className="g1-review-layout">
            <section className="g1-panel g1-itinerary-panel">
              <div className="g1-panel-heading">
                <div>
                  <h2>Itinerary</h2>
                  <p className="g1-muted">Edit a stop's times or item quantities, or remove a stop. Your changes stay private until you save the draft.</p>
                </div>
                {draft.validation &&
                  (draft.validation.valid ? (
                    <span className="g1-tag g1-tag-success">Agent validation passed</span>
                  ) : (
                    <span className="g1-tag g1-tag-error">Agent validation issues</span>
                  ))}
              </div>

              {draft.days.map((day, dayIndex) => (
                <DaySection
                  key={day.date}
                  day={day}
                  keys={stopKeys[dayIndex]}
                  index={dayIndex}
                  edits={edits}
                  removed={removed}
                  disabled={busy || saved || alreadySaved}
                  onEdit={editStop}
                  onReset={resetStop}
                  onToggleRemoved={toggleRemoved}
                />
              ))}
              {draft.days.length === 0 && <p className="g1-muted">The draft has no scheduled days yet.</p>}
            </section>

            <aside className="g1-sidebar">
              <section className="g1-panel">
                <div className="g1-panel-heading">
                  <h2>Spending &amp; budget</h2>
                  <span className="g1-mini-label">Server-computed</span>
                </div>
                <div className="g1-spend-row">
                  <span>Group total</span>
                  <strong className="g1-mono">{draft.totals ? vnd(draft.totals.groupTotalVnd) : "–"}</strong>
                </div>
                <div className="g1-spend-row">
                  <span>Group budget</span>
                  <span className="g1-mono">
                    {draft.totals?.groupBudgetVnd !== undefined ? vnd(draft.totals.groupBudgetVnd) : "–"}
                  </span>
                </div>
                <div className="g1-spend-row">
                  <span>Lowest cap</span>
                  <span className="g1-mono">
                    {draft.totals?.lowestCapVnd !== undefined ? vnd(draft.totals.lowestCapVnd) : "–"}
                  </span>
                </div>
                {draft.totals?.members?.map((member) => (
                  <div className="g1-spend-row" key={member.travelerAlias}>
                    <span>{member.travelerAlias}</span>
                    <span className="g1-mono">{vnd(member.totalVnd)}</span>
                  </div>
                ))}
                <p className="g1-help">Costs come from catalog prices. The planner never estimates prices.</p>
              </section>

              <section className="g1-panel">
                <div className="g1-panel-heading">
                  <h2>Private draft</h2>
                </div>
                <p className="g1-help">
                  Save draft stores your edits as a private revision. No one else in the group can read it until you
                  save the plan.
                </p>
                {workingIssues.length > 0 && (
                  <ul className="g1-issue-list" role="alert">
                    {workingIssues.slice(0, 6).map((issue) => (
                      <li key={issue}>
                        <p>{issue}</p>
                      </li>
                    ))}
                  </ul>
                )}
                <button
                  className="g1-secondary"
                  type="button"
                  disabled={busy || (Boolean(draft.scheduleId) && !hasChanges) || !workingValid || saved || alreadySaved}
                  onClick={() => void saveDraft()}
                >
                  {busy ? "Working…" : draft.scheduleId ? "Save draft edits" : "Save draft"}
                </button>
                {draft.scheduleId && (
                  <p className="g1-help g1-mono">
                    {draft.scheduleId} · rev-{draft.revision}
                  </p>
                )}
              </section>

              <section className="g1-panel">
                <div className="g1-panel-heading">
                  <h2>Save to group</h2>
                </div>
                <p className="g1-help">
                  Save re-checks every rule on the backend: places and items, opening hours, travel gaps, caps and
                  total, and outdoor rain. If a rule fails, the plan stays private and lists what to fix.
                </p>
                {violations.length > 0 && (
                  <ul className="g1-issue-list">
                    {violations.map((issue, index) => (
                      <li key={`${issue.rule}-${index}`}>
                        <span className="g1-tag g1-tag-error">
                          {issue.rule} · {issue.code}
                        </span>
                        {issue.path && <p className="g1-mini-label">{issue.path}</p>}
                        <p>{issue.message}</p>
                      </li>
                    ))}
                  </ul>
                )}
                {alreadySaved || saved ? (
                  <p className="g1-success" role="status">
                    This plan is saved for your group.
                  </p>
                ) : (
                  <button
                    className="g1-primary"
                    type="button"
                    disabled={busy || !workingValid || !draft.scheduleId}
                    onClick={() => void save()}
                  >
                    {busy ? "Saving…" : hasChanges ? "Save edits & share plan" : "Save to group"}
                  </button>
                )}
                {!draft.scheduleId && <p className="g1-help">Save the draft first to create the private schedule.</p>}
              </section>

              <section className="g1-panel">
                <div className="g1-panel-heading">
                  <h2>Visibility</h2>
                </div>
                <p className="g1-help">
                  Other members see this plan only after a successful Save. Before that, direct group requests return
                  nothing.
                </p>
                <Link className="g1-secondary" to={`/plan/${encodeURIComponent(runId)}`}>
                  Back to candidate review
                </Link>
              </section>
            </aside>
          </div>
        )}
      </main>
    </div>
  );
}

function DraftWaiting({ run, onRetry }: { run: Graph1Run | null; onRetry: () => void }) {
  const failed = run?.status === "failed";
  return (
    <section className="g1-panel g1-state" role={failed ? "alert" : "status"}>
      {!failed && <span className="g1-spinner" aria-hidden="true" />}
      <h2>{failed ? "Your plan could not be generated" : "Your itinerary is being built"}</h2>
      <p>
        {failed
          ? `The planner stopped with: ${run?.error?.code ?? "unknown failure"}. Go back and adjust your candidate selection.`
          : "The planner is arranging your confirmed places into days. This page refreshes automatically when the draft arrives."}
      </p>
      <div className="g1-actions">
        <button className="g1-secondary" type="button" onClick={onRetry}>
          Check again
        </button>
        <Link className="g1-primary" to="/plan">
          Back to AI planning
        </Link>
      </div>
    </section>
  );
}

function DaySection({
  day,
  keys,
  index,
  edits,
  removed,
  disabled,
  onEdit,
  onReset,
  onToggleRemoved,
}: {
  day: ItineraryDraft["days"][number];
  keys: string[];
  index: number;
  edits: Record<string, StopEdit>;
  removed: Set<string>;
  disabled: boolean;
  onEdit: (key: string, base: ItineraryStop, change: Partial<StopEdit>) => void;
  onReset: (key: string) => void;
  onToggleRemoved: (key: string) => void;
}) {
  const stops = day.stops ?? [];
  const keptCount = stops.filter((_, stopIndex) => !removed.has(keys[stopIndex])).length;
  const dayCost = stops.reduce((sum, stop, stopIndex) => {
    if (removed.has(keys[stopIndex])) return sum;
    const edit = edits[keys[stopIndex]];
    return (
      sum +
      (stop.items ?? []).reduce(
        (itemSum, item) => itemSum + item.unitPriceVnd * (edit?.quantities[itemKey(item)] ?? item.quantity),
        0,
      )
    );
  }, 0);
  return (
    <div className="g1-day">
      <div className="g1-day-heading">
        <h3>
          Day {index + 1} · {dayLabel(day.date)}
        </h3>
        <span className="g1-mono g1-mini-label">
          {keptCount} stops · {vnd(dayCost)}
        </span>
      </div>
      {stops.length === 0 ? (
        <p className="g1-muted">No stops scheduled on this day.</p>
      ) : (
        <ol className="g1-stop-list">
          {stops.map((stop, stopIndex) => {
            const key = keys[stopIndex];
            return (
              <StopItem
                key={key}
                stop={stop}
                edit={edits[key]}
                removed={removed.has(key)}
                disabled={disabled}
                canRemove={keptCount > 1 || removed.has(key)}
                onEdit={(change) => onEdit(key, stop, change)}
                onReset={() => onReset(key)}
                onToggleRemoved={() => onToggleRemoved(key)}
              />
            );
          })}
        </ol>
      )}
    </div>
  );
}

function StopItem({
  stop,
  edit,
  removed,
  disabled,
  canRemove,
  onEdit,
  onReset,
  onToggleRemoved,
}: {
  stop: ItineraryStop;
  edit?: StopEdit;
  removed: boolean;
  disabled: boolean;
  canRemove: boolean;
  onEdit: (change: Partial<StopEdit>) => void;
  onReset: () => void;
  onToggleRemoved: () => void;
}) {
  const start = edit?.startTime ?? stop.startTime;
  const end = edit?.endTime ?? stop.endTime;
  const edited = edit !== undefined;
  const stopCost = (stop.items ?? []).reduce((sum, item) => sum + item.totalPriceVnd, 0);
  return (
    <li className={removed ? "g1-stop g1-stop-removed" : "g1-stop"}>
      <div className="g1-stop-time g1-mono">
        {disabled || removed ? (
          <span>
            {start} – {end}
          </span>
        ) : (
          <span className="g1-time-edit">
            <input
              aria-label={`Start time at ${stop.name}`}
              value={start}
              maxLength={5}
              onChange={(event) => onEdit({ startTime: event.target.value })}
            />
            –
            <input
              aria-label={`End time at ${stop.name}`}
              value={end}
              maxLength={5}
              onChange={(event) => onEdit({ endTime: event.target.value })}
            />
          </span>
        )}
      </div>
      <div className="g1-stop-body">
        <div className="g1-stop-title">
          <h4>{stop.name}</h4>
          {stop.pinned && <span className="g1-tag g1-tag-pin">Pinned</span>}
          {removed && <span className="g1-tag g1-tag-error">Will be removed</span>}
        </div>
        {(stop.category || stop.district) && (
          <p className="g1-meta">{[stop.category, stop.district].filter(Boolean).join(" · ")}</p>
        )}
        {(stop.items ?? []).map((item) => (
          <div className="g1-item-row" key={itemKey(item)}>
            <span className="g1-meta">
              {item.name} · {item.travelerAlias} · {vnd(item.unitPriceVnd)}
            </span>
            {disabled || removed ? (
              <span className="g1-mono">× {item.quantity}</span>
            ) : (
              <label className="g1-quantity">
                <span className="g1-mini-label">Qty</span>
                <input
                  aria-label={`Quantity of ${item.name} for ${item.travelerAlias}`}
                  type="number"
                  min={1}
                  step={1}
                  value={item.quantity}
                  onChange={(event) => onEdit({ quantities: { [itemKey(item)]: Number(event.target.value) } })}
                />
              </label>
            )}
          </div>
        ))}
      </div>
      <div className="g1-stop-side">
        <span className="g1-stop-cost g1-mono">{stopCost === 0 ? "Free" : vnd(stopCost)}</span>
        {!disabled && (
          <div className="g1-stop-actions">
            {edited && (
              <button type="button" className="g1-text-link g1-link-button" onClick={onReset}>
                Reset
              </button>
            )}
            <button
              type="button"
              className="g1-text-link g1-link-button"
              disabled={!canRemove}
              onClick={onToggleRemoved}
            >
              {removed ? "Keep stop" : "Remove stop"}
            </button>
          </div>
        )}
      </div>
    </li>
  );
}
