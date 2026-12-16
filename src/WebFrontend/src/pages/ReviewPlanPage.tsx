import { useEffect, useMemo, useState } from "react";
import { Link, useNavigate, useParams } from "react-router-dom";
import { PlacesHeader } from "../components/PlacesHeader";
import { getApiErrorMessage } from "../apis/errors";
import { getGraph1Run, type Graph1Run } from "../apis/graph1";
import {
  getItineraryDraft,
  readSaveViolations,
  saveSchedule,
  updatePrivateDraft,
  type DraftDay,
  type ItineraryDraft,
  type ItineraryStop,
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

/**
 * F5/F6 "Review your plan": the owner edits the private draft (times) and
 * presses Save. Save re-runs the backend validator on the exact persisted
 * revision and publishes only if it passes; the group sees nothing before that.
 */
export function ReviewPlanPage() {
  const { runId = "" } = useParams();
  const navigate = useNavigate();
  const [run, setRun] = useState<Graph1Run | null>(null);
  const [draft, setDraft] = useState<ItineraryDraft | null>(null);
  const [edits, setEdits] = useState<Record<string, { startTime: string; endTime: string }>>({});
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

  const totalStops = draft?.days.reduce((sum, day) => sum + day.stops.length, 0) ?? 0;
  const editedDays = useMemo<DraftDay[]>(
    () =>
      (draft?.days ?? []).map((day) => ({
        date: day.date,
        stops: day.stops.map((stop, index) => {
          const key = `${day.date}-${index}`;
          const edit = edits[key];
          return {
            placeId: stop.placeId,
            startTime: edit?.startTime ?? stop.startTime,
            endTime: edit?.endTime ?? stop.endTime,
            items: stop.items.map((item) => ({
              itemId: item.itemId,
              travelerAlias: item.travelerAlias,
              quantity: item.quantity,
            })),
          };
        }),
      })),
    [draft, edits],
  );
  const hasEdits = Object.keys(edits).length > 0;
  const timesValid = Object.values(edits).every(
    (edit) => TIME_PATTERN.test(edit.startTime) && TIME_PATTERN.test(edit.endTime) && edit.startTime < edit.endTime,
  );
  const alreadySaved = draft !== null && draft.savedRevision !== null && draft.savedRevision === draft.revision;

  function editStop(
    key: string,
    field: "startTime" | "endTime",
    value: string,
    base: { startTime: string; endTime: string },
  ) {
    setEdits((previous) => ({
      ...previous,
      [key]: {
        startTime: previous[key]?.startTime ?? base.startTime,
        endTime: previous[key]?.endTime ?? base.endTime,
        [field]: value,
      },
    }));
  }

  function resetStop(key: string) {
    setEdits((previous) => {
      const next = { ...previous };
      delete next[key];
      return next;
    });
  }

  async function persistEdits(): Promise<ItineraryDraft | null> {
    if (!draft?.scheduleId || draft.revision === undefined) {
      setError("This plan has no persisted revision yet.");
      return null;
    }
    const updated = await updatePrivateDraft(draft.scheduleId, draft.revision, editedDays);
    const next: ItineraryDraft = {
      ...draft,
      revision: updated.revision,
      days: draft.days.map((day) => ({
        ...day,
        stops: day.stops.map((stop, stopIndex) => {
          const edit = edits[`${day.date}-${stopIndex}`];
          return edit ? { ...stop, startTime: edit.startTime, endTime: edit.endTime } : stop;
        }),
      })),
    };
    setDraft(next);
    setEdits({});
    return next;
  }

  async function save() {
    if (!draft?.scheduleId) return;
    setBusy(true);
    setError("");
    setViolations([]);
    try {
      let current = draft;
      if (hasEdits) {
        const updated = await persistEdits();
        if (!updated) return;
        current = updated;
      }
      const mutationId = crypto.randomUUID();
      const result = await saveSchedule(current.scheduleId!, current.revision!, editedDays, mutationId);
      setSaved(true);
      setDraft({ ...current, savedRevision: result.savedRevision });
    } catch (cause) {
      const issues = readSaveViolations(cause);
      setViolations(issues);
      setError(getApiErrorMessage(cause, "Could not save your plan."));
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
            <p>Only you can see this draft. Adjust the times, then Save to share the validated plan with your group.</p>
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
            <p>{draft?.days.length ?? "–"}</p>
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
                  <p className="g1-muted">Edit a stop's start or end time; your changes stay private until Save.</p>
                </div>
                {draft.validation &&
                  (draft.validation.valid ? (
                    <span className="g1-tag g1-tag-success">Agent validation passed</span>
                  ) : (
                    <span className="g1-tag g1-tag-error">Agent validation issues</span>
                  ))}
              </div>

              {draft.days.map((day, index) => (
                <DaySection
                  key={day.date}
                  day={day}
                  index={index}
                  edits={edits}
                  disabled={busy || saved || alreadySaved}
                  onEdit={editStop}
                  onReset={resetStop}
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
                {draft.totals?.members.map((member) => (
                  <div className="g1-spend-row" key={member.travelerAlias}>
                    <span>{member.travelerAlias}</span>
                    <span className="g1-mono">{vnd(member.totalVnd)}</span>
                  </div>
                ))}
                <p className="g1-help">Costs come from catalog prices. The planner never estimates prices.</p>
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
                {!timesValid && (
                  <p className="g1-error" role="alert">
                    Each edited stop needs valid HH:mm times with the start before the end.
                  </p>
                )}
                {alreadySaved || saved ? (
                  <p className="g1-success" role="status">
                    This plan is saved for your group.
                  </p>
                ) : (
                  <button
                    className="g1-primary"
                    type="button"
                    disabled={busy || !timesValid || !draft.scheduleId}
                    onClick={() => void save()}
                  >
                    {busy ? "Saving…" : hasEdits ? "Save edits & share plan" : "Save to group"}
                  </button>
                )}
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
  index,
  edits,
  disabled,
  onEdit,
  onReset,
}: {
  day: ItineraryDraft["days"][number];
  index: number;
  edits: Record<string, { startTime: string; endTime: string }>;
  disabled: boolean;
  onEdit: (
    key: string,
    field: "startTime" | "endTime",
    value: string,
    base: { startTime: string; endTime: string },
  ) => void;
  onReset: (key: string) => void;
}) {
  const dayCost = day.stops.reduce((sum, stop) => sum + stop.costVnd, 0);
  return (
    <div className="g1-day">
      <div className="g1-day-heading">
        <h3>
          Day {index + 1} · {dayLabel(day.date)}
        </h3>
        <span className="g1-mono g1-mini-label">
          {day.stops.length} stops · {vnd(dayCost)}
        </span>
      </div>
      {day.stops.length === 0 ? (
        <p className="g1-muted">No stops scheduled on this day.</p>
      ) : (
        <ol className="g1-stop-list">
          {day.stops.map((stop, stopIndex) => {
            const key = `${day.date}-${stopIndex}`;
            const edit = edits[key];
            return (
              <StopItem
                key={`${stop.placeId}-${stopIndex}`}
                stop={stop}
                edit={edit}
                disabled={disabled}
                onEdit={(field, value) =>
                  onEdit(key, field, value, { startTime: stop.startTime, endTime: stop.endTime })
                }
                onReset={() => onReset(key)}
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
  disabled,
  onEdit,
  onReset,
}: {
  stop: ItineraryStop;
  edit?: { startTime: string; endTime: string };
  disabled: boolean;
  onEdit: (field: "startTime" | "endTime", value: string) => void;
  onReset: () => void;
}) {
  const start = edit?.startTime ?? stop.startTime;
  const end = edit?.endTime ?? stop.endTime;
  return (
    <li className="g1-stop">
      <div className="g1-stop-time g1-mono">
        {disabled ? (
          <span>
            {start} – {end}
          </span>
        ) : (
          <span className="g1-time-edit">
            <input
              aria-label={`Start time at ${stop.name}`}
              value={start}
              maxLength={5}
              onChange={(event) => onEdit("startTime", event.target.value)}
            />
            –
            <input
              aria-label={`End time at ${stop.name}`}
              value={end}
              maxLength={5}
              onChange={(event) => onEdit("endTime", event.target.value)}
            />
            {edit && (
              <button type="button" className="g1-text-link g1-link-button" onClick={onReset}>
                Reset
              </button>
            )}
          </span>
        )}
      </div>
      <div className="g1-stop-body">
        <div className="g1-stop-title">
          <h4>{stop.name}</h4>
          {stop.pinned && <span className="g1-tag g1-tag-pin">Pinned</span>}
        </div>
        {(stop.category || stop.district) && (
          <p className="g1-meta">{[stop.category, stop.district].filter(Boolean).join(" · ")}</p>
        )}
        {stop.items.map((item) => (
          <p className="g1-meta" key={`${item.itemId}-${item.travelerAlias}`}>
            {item.name} × {item.quantity} · {item.travelerAlias} · {vnd(item.totalPriceVnd)}
          </p>
        ))}
      </div>
      <span className="g1-stop-cost g1-mono">{stop.costVnd === 0 ? "Free" : vnd(stop.costVnd)}</span>
    </li>
  );
}
