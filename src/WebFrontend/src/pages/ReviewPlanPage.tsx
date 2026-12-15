import { useEffect, useState } from 'react'
import { Link, useNavigate, useParams } from 'react-router-dom'
import { PlacesHeader } from '../components/PlacesHeader'
import { getApiErrorMessage } from '../apis/errors'
import { getGraph1Run, type Graph1Run } from '../apis/graph1'
import { getItineraryDraft, type ItineraryDay, type ItineraryDraft, type ItineraryStop } from '../apis/itinerary'
import './planning.css'

const POLL_MS = 4000

function vnd(amount: number): string {
  return `${amount.toLocaleString('vi-VN')} ₫`
}

function dayLabel(date: string): string {
  const parsed = new Date(`${date}T00:00:00Z`)
  if (Number.isNaN(parsed.getTime())) return date
  return parsed.toLocaleDateString('en-GB', { weekday: 'short', day: '2-digit', month: 'short', year: 'numeric', timeZone: 'UTC' })
}

const DRAFT_STATES = new Set<Graph1Run['status']>(['candidates_confirmed'])

/**
 * F5 "Review your plan": shows the private itinerary draft Core received from
 * Graph 2. Read-only day-by-day view with spending summary and validation
 * status; editing and saving stay on the server side.
 */
export function ReviewPlanPage() {
  const { runId = '' } = useParams()
  const navigate = useNavigate()
  const [run, setRun] = useState<Graph1Run | null>(null)
  const [draft, setDraft] = useState<ItineraryDraft | null>(null)
  const [error, setError] = useState('')
  const [reload, setReload] = useState(0)

  useEffect(() => {
    document.title = 'Review your plan — AI Travel Planner'
  }, [])

  useEffect(() => {
    let active = true
    let timer: ReturnType<typeof setTimeout> | undefined
    async function read() {
      try {
        const currentDraft = await getItineraryDraft(runId)
        if (!active) return
        setDraft(currentDraft)
        let currentRun: Graph1Run | null = null
        try {
          currentRun = await getGraph1Run(runId)
          if (!active) return
          setRun(currentRun)
        } catch {
          // The run endpoint may not know a mock run ID; the draft still renders.
        }
        setError('')
        const stillWaiting = currentDraft === null && currentRun !== null && DRAFT_STATES.has(currentRun.status)
        if (stillWaiting) timer = setTimeout(() => void read(), POLL_MS)
      } catch (cause) {
        if (active) setError(getApiErrorMessage(cause, 'Could not read your plan.'))
      }
    }
    if (runId) void read()
    return () => { active = false; if (timer) clearTimeout(timer) }
  }, [runId, reload])

  const totalStops = draft?.days.reduce((sum, day) => sum + day.stops.length, 0) ?? 0

  return (
    <div className="profile-shell">
      <PlacesHeader />
      <main className="g1-workspace">
        <div className="g1-heading">
          <div>
            <p className="g1-eyebrow">YOUR TRIP · PRIVATE DRAFT</p>
            <h1>Review your plan</h1>
            <p>Day-by-day itinerary produced by the planner from your confirmed places. Only you can see this draft.</p>
          </div>
          <div className="g1-heading-side">
            <span className="g1-tag g1-tag-warning">Private draft · not shared</span>
            <button className="g1-text-link g1-link-button" type="button" onClick={() => navigate('/plan')}>Back to AI planning</button>
          </div>
        </div>

        <section className="g1-summary-strip" aria-label="Plan summary">
          <div><span className="g1-mini-label">Run</span><p className="g1-mono">{runId}</p></div>
          <div><span className="g1-mini-label">Status</span><p>{draft?.status === 'draft_with_issues' ? 'Draft ready · validation issues' : draft?.status ?? run?.status ?? 'Loading…'}</p></div>
          <div><span className="g1-mini-label">Days</span><p>{draft?.days.length ?? '–'}</p></div>
          <div><span className="g1-mini-label">Stops</span><p>{draft ? totalStops : '–'}</p></div>
          <div><span className="g1-mini-label">Revision</span><p className="g1-mono">{draft?.revision ? `rev-${draft.revision}` : '–'}</p></div>
        </section>

        {error
          ? <section className="g1-panel"><p className="g1-error" role="alert">{error}</p><button className="g1-secondary" type="button" onClick={() => setReload((n) => n + 1)}>Retry</button></section>
          : !draft
            ? <DraftWaiting run={run} onRetry={() => setReload((n) => n + 1)} />
            : (
              <div className="g1-review-layout">
                <section className="g1-panel g1-itinerary-panel">
                  <div className="g1-panel-heading">
                    <div>
                      <h2>Itinerary</h2>
                      <p className="g1-muted">Generated itinerary from your confirmed places.</p>
                    </div>
                    {draft.validation && (
                      draft.validation.valid
                        ? <span className="g1-tag g1-tag-success">Validation passed</span>
                        : <span className="g1-tag g1-tag-error">Validation issues</span>
                    )}
                  </div>

                  {draft.days.map((day, index) => (
                    <DaySection key={day.date} day={day} index={index} />
                  ))}
                  {draft.days.length === 0 && <p className="g1-muted">The draft has no scheduled days yet.</p>}
                </section>

                <aside className="g1-sidebar">
                  <section className="g1-panel">
                    <div className="g1-panel-heading"><h2>Spending &amp; budget</h2><span className="g1-mini-label">Server-computed</span></div>
                    <div className="g1-spend-row"><span>Group total</span><strong className="g1-mono">{draft.totals ? vnd(draft.totals.groupTotalVnd) : '–'}</strong></div>
                    <div className="g1-spend-row"><span>Group budget</span><span className="g1-mono">{draft.totals?.groupBudgetVnd !== undefined ? vnd(draft.totals.groupBudgetVnd) : '–'}</span></div>
                    <div className="g1-spend-row"><span>Lowest cap</span><span className="g1-mono">{draft.totals?.lowestCapVnd !== undefined ? vnd(draft.totals.lowestCapVnd) : '–'}</span></div>
                    {draft.totals?.members.map((member) => (
                      <div className="g1-spend-row" key={member.travelerAlias}><span>{member.travelerAlias}</span><span className="g1-mono">{vnd(member.totalVnd)}</span></div>
                    ))}
                    <p className="g1-help">Costs come from catalog prices. The planner never estimates prices.</p>
                  </section>

                  <section className="g1-panel">
                    <div className="g1-panel-heading"><h2>Validation</h2></div>
                    {!draft.validation
                      ? <p className="g1-muted">Validation results are not available for this draft yet.</p>
                      : draft.validation.valid
                        ? <ul className="g1-check-list">
                            {['Catalog place & item association', 'Opening-hour coverage', 'Travel time gaps', 'Budget caps & group total', 'Outdoor rain coverage'].map((label) => (
                              <li key={label}><span className="material-symbols-outlined" aria-hidden="true">check_circle</span>{label}</li>
                            ))}
                          </ul>
                        : <ul className="g1-issue-list">
                            {(draft.validation.issues ?? []).map((issue, index) => (
                              <li key={`${issue.rule}-${index}`}>
                                <span className="g1-tag g1-tag-error">{issue.rule} · {issue.title}</span>
                                {issue.place && <p className="g1-mini-label">{issue.place}</p>}
                                <p>{issue.message}</p>
                              </li>
                            ))}
                          </ul>}
                  </section>

                  <section className="g1-panel">
                    <div className="g1-panel-heading"><h2>Read-only draft</h2></div>
                    <p className="g1-help">This page displays the generated itinerary. Editing and saving are not available here.</p>
                    <Link className="g1-secondary" to={`/plan/${encodeURIComponent(runId)}`}>Back to candidate review</Link>
                  </section>
                </aside>
              </div>
            )}
      </main>
    </div>
  )
}

function DraftWaiting({ run, onRetry }: { run: Graph1Run | null; onRetry: () => void }) {
  const failed = run?.status === 'failed'
  return (
    <section className="g1-panel g1-state" role={failed ? 'alert' : 'status'}>
      {!failed && <span className="g1-spinner" aria-hidden="true" />}
      <h2>{failed ? 'Your plan could not be generated' : 'Your itinerary is being built'}</h2>
      <p>
        {failed
          ? `Graph 2 stopped with: ${run?.error?.code ?? 'unknown failure'}. Go back and adjust your candidate selection.`
          : 'The planner is arranging your confirmed places into days. This page refreshes automatically when the draft arrives.'}
      </p>
      <div className="g1-actions">
        <button className="g1-secondary" type="button" onClick={onRetry}>Check again</button>
        <Link className="g1-primary" to="/plan">Back to AI planning</Link>
      </div>
    </section>
  )
}

function DaySection({ day, index }: { day: ItineraryDay; index: number }) {
  const dayCost = day.stops.reduce((sum, stop) => sum + stop.costVnd, 0)
  return (
    <div className="g1-day">
      <div className="g1-day-heading">
        <h3>Day {index + 1} · {dayLabel(day.date)}</h3>
        <span className="g1-mono g1-mini-label">{day.stops.length} stops · {vnd(dayCost)}</span>
      </div>
      {day.stops.length === 0
        ? <p className="g1-muted">No stops scheduled on this day.</p>
        : <ol className="g1-stop-list">
            {day.stops.map((stop, stopIndex) => <StopItem key={`${stop.placeId}-${stopIndex}`} stop={stop} />)}
          </ol>}
    </div>
  )
}

function StopItem({ stop }: { stop: ItineraryStop }) {
  return (
    <li className="g1-stop">
      <div className="g1-stop-time g1-mono">{stop.startTime} – {stop.endTime}</div>
      <div className="g1-stop-body">
        <div className="g1-stop-title">
          <h4>{stop.name}</h4>
          {stop.pinned && <span className="g1-tag g1-tag-pin">Pinned</span>}
        </div>
        {(stop.category || stop.district) && <p className="g1-meta">{[stop.category, stop.district].filter(Boolean).join(' · ')}</p>}
        {stop.items.map((item) => (
          <p className="g1-meta" key={`${item.itemId}-${item.travelerAlias}`}>
            {item.name} × {item.quantity} · {item.travelerAlias} · {vnd(item.totalPriceVnd)}
          </p>
        ))}
      </div>
      <span className="g1-stop-cost g1-mono">{stop.costVnd === 0 ? 'Free' : vnd(stop.costVnd)}</span>
    </li>
  )
}
