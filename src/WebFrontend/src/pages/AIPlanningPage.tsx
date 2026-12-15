import { useEffect, useRef, useState, type FormEvent } from 'react'
import { Link, useNavigate, useParams } from 'react-router-dom'
import axios from 'axios'
import { PlacesHeader } from '../components/PlacesHeader'
import { getApiErrorMessage } from '../apis/errors'
import {
  getGroups,
  newIdempotencyKey,
  setActiveGroup,
  type GroupSummary,
} from '../apis/groups'
import { getPlaces, type PlaceSummary, type PlacesPage } from '../apis/places'
import {
  confirmGraph1Run,
  createGraph1Run,
  getGraph1RunHistory,
  getGraph1Run,
  runFailureExplanation,
  type Graph1Request,
  type Graph1RunHistoryItem,
  type Graph1Run,
  type Selection,
} from '../apis/graph1'
import './planning.css'

const STEPS = [
  'Trip setup',
  'Finding places',
  'Candidate proposal',
  'Owner confirmation',
  'Building itinerary',
  'Draft ready',
]

function tripDates(start: string, end: string): string[] {
  if (!start || !end) return []
  const first = new Date(`${start}T00:00:00Z`)
  const last = new Date(`${end}T00:00:00Z`)
  const count = (last.getTime() - first.getTime()) / 86_400_000 + 1
  if (!Number.isInteger(count) || count < 1 || count > 7) return []
  return Array.from({ length: count }, (_, index) =>
    new Date(first.getTime() + index * 86_400_000).toISOString().slice(0, 10))
}

function vnd(amount: number): string {
  return `${amount.toLocaleString('vi-VN')} ₫`
}

function budget(amount: number | null): string {
  return amount === null ? 'Not configured' : vnd(amount)
}

export function AIPlanningPage() {
  const navigate = useNavigate()
  const { runId } = useParams()
  const [groups, setGroups] = useState<GroupSummary[]>([])
  const [groupsLoading, setGroupsLoading] = useState(true)
  const [groupsError, setGroupsError] = useState('')
  const [groupPending, setGroupPending] = useState(false)
  const [catalog, setCatalog] = useState<PlacesPage | null>(null)
  const [catalogPage, setCatalogPage] = useState(1)
  const [catalogError, setCatalogError] = useState('')
  const [catalogLoading, setCatalogLoading] = useState(true)
  const [place, setPlace] = useState<PlaceSummary | null>(null)
  const [startDate, setStartDate] = useState('')
  const [endDate, setEndDate] = useState('')
  const [startTime, setStartTime] = useState('09:00')
  const [endTime, setEndTime] = useState('21:00')
  const [submitting, setSubmitting] = useState(false)
  const [error, setError] = useState('')
  const [retryCatalog, setRetryCatalog] = useState(0)
  const [retryGroup, setRetryGroup] = useState(0)
  const [history, setHistory] = useState<Graph1RunHistoryItem[]>([])
  const [historyLoading, setHistoryLoading] = useState(true)
  const [historyError, setHistoryError] = useState('')
  const [retryHistory, setRetryHistory] = useState(0)
  const pending = useRef<{ fingerprint: string; key: string } | null>(null)

  const activeGroup = groups.find((item) => item.isActive) ?? null

  useEffect(() => {
    document.title = 'AI planning — AI Travel Planner'
    let active = true
    getGroups().then((result) => {
      if (active) {
        setGroups(result.items)
        setGroupsError('')
      }
    }).catch((cause: unknown) => {
      if (active) setGroupsError(getApiErrorMessage(cause, 'Could not load your groups.'))
    }).finally(() => {
      if (active) setGroupsLoading(false)
    })
    return () => { active = false }
  }, [retryGroup])

  useEffect(() => {
    let active = true
    getGraph1RunHistory().then((items) => {
      if (active) {
        setHistory(items)
        setHistoryError('')
      }
    }).catch((cause: unknown) => {
      if (active) setHistoryError(getApiErrorMessage(cause, 'Could not load recent planning runs.'))
    }).finally(() => {
      if (active) setHistoryLoading(false)
    })
    return () => { active = false }
  }, [retryHistory])

  useEffect(() => {
    const controller = new AbortController()
    getPlaces(new URLSearchParams({ page: String(catalogPage), pageSize: '50' }), controller.signal)
      .then((result) => {
        setCatalog(result)
        setCatalogError('')
      })
      .catch((cause: unknown) => {
        if (!controller.signal.aborted) setCatalogError(getApiErrorMessage(cause, 'Could not load places.'))
      })
      .finally(() => {
        if (!controller.signal.aborted) setCatalogLoading(false)
      })
    return () => controller.abort()
  }, [catalogPage, retryCatalog])

  async function chooseGroup(groupId: string) {
    if (!groupId || groupId === activeGroup?.groupId) return
    setGroupPending(true)
    setError('')
    try {
      await setActiveGroup(groupId, newIdempotencyKey())
      setGroups((current) => current.map((item) => ({ ...item, isActive: item.groupId === groupId })))
    } catch (cause) {
      setError(getApiErrorMessage(cause, 'Could not select this group.'))
    } finally {
      setGroupPending(false)
    }
  }

  async function submit(event: FormEvent<HTMLFormElement>) {
    event.preventDefault()
    const dates = tripDates(startDate, endDate)
    if (!activeGroup || !activeGroup.budgetReady || !place || dates.length === 0 || !startTime || !endTime || endTime <= startTime) {
      setError('Choose a group with ready budgets, a starting place, 1–7 consecutive days and a valid time window.')
      return
    }
    const request: Graph1Request = { dates, dailyWindow: { startTime, endTime }, startingPlaceId: place.id }
    const fingerprint = JSON.stringify([activeGroup.groupId, request])
    if (pending.current && pending.current.fingerprint !== fingerprint) {
      setError('The previous request may still be running. Restore its details and retry before starting a different request.')
      return
    }
    pending.current ??= { fingerprint, key: newIdempotencyKey() }
    setSubmitting(true)
    setError('')
    try {
      const run = await createGraph1Run(request, pending.current.key)
      if (!run.runId) throw new Error('The server did not return a run ID. Retry the same request.')
      navigate(`/plan/${encodeURIComponent(run.runId)}`)
    } catch (cause) {
      const code = axios.isAxiosError<{ code?: string }>(cause) ? cause.response?.data?.code : undefined
      const rejectedBeforeCreation = code !== undefined && [
        'invalid-json', 'invalid-agent-request', 'starting-place-not-found',
        'budget-not-configured', 'group-membership-required', 'unauthenticated',
        'security-validation-failed',
      ].includes(code)
      if (rejectedBeforeCreation) pending.current = null
      setError(`${getApiErrorMessage(cause, 'Could not start candidate discovery.')}${rejectedBeforeCreation ? '' : ' Retry the same request to avoid creating a duplicate.'}`)
    } finally {
      setSubmitting(false)
    }
  }

  return (
    <div className="profile-shell">
      <PlacesHeader />
      <main className="g1-workspace">
        <div className="g1-heading">
          <div>
            <p className="g1-eyebrow">AI TRAVEL PLANNER · HO CHI MINH CITY</p>
            <h1>AI planning</h1>
            <p>Pick the group this plan belongs to, set your travel window, then review the candidate places right here before anything is built.</p>
          </div>
          <div className="g1-heading-side">
            <span className="g1-step-pill">{runId ? 'Plan session in progress' : 'New plan session'}</span>
            {runId && <Link className="g1-text-link" to="/plan">Start a new plan</Link>}
          </div>
        </div>

        <section className="g1-stepper-panel" aria-label="Workflow stages">
          <ol className="g1-stepper">
            {STEPS.map((label, index) => (
              <li key={label} className={index === 0 ? 'g1-step-item g1-step-item-active' : 'g1-step-item'}>
                <span className="g1-step-index" aria-hidden="true">{index + 1}</span>
                <span>{label}</span>
              </li>
            ))}
          </ol>
        </section>

        <div className="g1-layout">
          <form className="g1-panel g1-setup-panel" onSubmit={(event) => void submit(event)}>
            <div className="g1-panel-heading">
              <h2>Trip setup</h2>
              <span className="g1-tag g1-tag-warning">Structured input</span>
            </div>

            <div className="g1-field-block">
              <div className="g1-label-row">
                <label htmlFor="session-group">Select group for this plan</label>
                <Link className="g1-text-link" to="/groups">Manage groups</Link>
              </div>
              {groupsLoading
                ? <p className="g1-muted">Loading groups…</p>
                : groupsError
                  ? <p className="g1-error" role="alert">{groupsError} <button type="button" onClick={() => { setGroupsLoading(true); setGroupsError(''); setRetryGroup((n) => n + 1) }}>Retry</button></p>
                  : groups.length === 0
                    ? <p className="g1-muted">You have no groups yet. <Link className="g1-text-link" to="/groups">Create a group</Link> first.</p>
                    : <select
                        id="session-group"
                        value={activeGroup?.groupId ?? ''}
                        disabled={groupPending}
                        onChange={(event) => void chooseGroup(event.target.value)}
                      >
                        <option value="" disabled>Choose a group</option>
                        {groups.map((group) => (
                          <option value={group.groupId} key={group.groupId}>
                            {group.name} · {group.memberCount} {group.memberCount === 1 ? 'member' : 'members'} · {group.budgetReady ? 'Ready' : 'Incomplete budgets'}
                          </option>
                        ))}
                      </select>}
              <p className="g1-help">Every plan session is tied to one group. The server always uses your active group, so selecting it here updates your active group.</p>
            </div>

            {activeGroup && (
              <div className={activeGroup.budgetReady ? 'g1-context-card' : 'g1-context-card g1-context-card-blocked'}>
                <div className="g1-label-row">
                  <span className="g1-mini-label">Session group (read-only)</span>
                  <span className={activeGroup.budgetReady ? 'g1-tag g1-tag-success' : 'g1-tag g1-tag-error'}>
                    {activeGroup.budgetReady ? 'Budgets ready' : 'Budgets incomplete'}
                  </span>
                </div>
                <strong>{activeGroup.name}</strong>
                <div className="g1-context-grid">
                  <div><span className="g1-mini-label">Group total</span><p>{budget(activeGroup.totalBudgetVnd)}</p></div>
                  <div><span className="g1-mini-label">Your cap</span><p>{budget(activeGroup.currentMemberCapVnd)}</p></div>
                </div>
                {!activeGroup.budgetReady && <p className="g1-help">Planning can only start when the group total and every member cap are configured. <Link className="g1-text-link" to={`/groups/${activeGroup.groupId}`}>Configure budgets</Link></p>}
              </div>
            )}

            <div className="g1-fields">
              <label>First day<input type="date" required value={startDate} onChange={(event) => setStartDate(event.target.value)} /></label>
              <label>Last day<input type="date" required min={startDate || undefined} value={endDate} onChange={(event) => setEndDate(event.target.value)} /></label>
              <label>Daily start<input type="time" required value={startTime} onChange={(event) => setStartTime(event.target.value)} /></label>
              <label>Daily end<input type="time" required value={endTime} onChange={(event) => setEndTime(event.target.value)} /></label>
            </div>

            <label className="g1-place-label">Starting place
              <select required disabled={catalogLoading || !!catalogError} value={place?.id ?? ''} onChange={(event) => {
                const selected = catalog?.items.find((item) => item.id === event.target.value)
                if (selected) setPlace(selected)
              }}>
                <option value="">Choose a place from the catalog</option>
                {place && !catalog?.items.some((item) => item.id === place.id) && <option value={place.id}>{place.name} · {place.district}</option>}
                {catalog?.items.map((item) => <option value={item.id} key={item.id}>{item.name} · {item.district}</option>)}
              </select>
            </label>
            <div className="g1-pagination">
              <span>{catalogLoading ? 'Loading places…' : `Catalog page ${catalog?.page ?? catalogPage} of ${catalog?.totalPages ?? '–'}`}</span>
              <div>
                <button type="button" disabled={catalogLoading || catalogPage <= 1} onClick={() => { setCatalogLoading(true); setCatalogPage((page) => page - 1) }}>Previous</button>
                <button type="button" disabled={catalogLoading || !catalog || catalogPage >= catalog.totalPages} onClick={() => { setCatalogLoading(true); setCatalogPage((page) => page + 1) }}>Next</button>
              </div>
            </div>
            {catalogError && <p className="g1-error" role="alert">{catalogError} <button type="button" onClick={() => { setCatalogLoading(true); setRetryCatalog((n) => n + 1) }}>Retry</button></p>}

            {error && <p className="g1-error" role="alert">{error}</p>}

            <button className="g1-primary g1-submit" disabled={submitting || groupsLoading || !!groupsError || !activeGroup?.budgetReady || catalogLoading || !!catalogError} type="submit">
              {submitting ? 'Starting discovery…' : 'Find places'} <span aria-hidden="true">→</span>
            </button>
            <p className="g1-help">No itinerary is generated before you confirm candidate places. Costs always come from catalog data, never model estimates.</p>
          </form>

          <section className="g1-run-column" aria-live="polite">
            {runId
              ? <RunPanel runId={runId} />
              : (
                <div className="g1-panel g1-empty-panel">
                  <span className="g1-icon material-symbols-outlined" aria-hidden="true">fact_check</span>
                  <h2>Candidate review starts here</h2>
                  <p>After you start planning, the 8–12 eligible places appear in this column with each traveler's score and the day framework. You retain places, pin must-visits and confirm them here — no separate page.</p>
                </div>
              )}
          </section>
        </div>

        <RunHistory
          items={history}
          loading={historyLoading}
          error={historyError}
          onRetry={() => { setHistoryLoading(true); setRetryHistory((n) => n + 1) }}
        />
      </main>
    </div>
  )
}

function RunHistory({
  items,
  loading,
  error,
  onRetry,
}: {
  items: Graph1RunHistoryItem[]
  loading: boolean
  error: string
  onRetry: () => void
}) {
  return (
    <section className="g1-panel g1-run-history" aria-labelledby="run-history-heading">
      <div className="g1-panel-heading">
        <div>
          <h2 id="run-history-heading">Recent planning runs</h2>
          <p className="g1-muted">Your last {items.length === 100 ? '100' : items.length} saved runs. Select one to reopen its details.</p>
        </div>
        <button className="g1-secondary" type="button" onClick={onRetry} disabled={loading}>Refresh list</button>
      </div>
      {loading
        ? <p className="g1-muted">Loading planning history…</p>
        : error
          ? <p className="g1-error" role="alert">{error}</p>
          : items.length === 0
            ? <p className="g1-muted">No planning runs yet. Runs will remain here after you refresh or sign in again.</p>
            : <ul className="g1-history-list">
                {items.map((item) => (
                  <li key={item.runId}>
                    <Link className="g1-history-row" to={`/plan/${encodeURIComponent(item.runId)}`}>
                      <div className="g1-history-main">
                        <strong>{item.groupName}</strong>
                        <span>{item.dates.length > 0 ? `${item.dates[0]}${item.dates.length > 1 ? ` – ${item.dates[item.dates.length - 1]}` : ''}` : 'Dates unavailable'}</span>
                        <small className="g1-mono">{item.runId}</small>
                      </div>
                      <div className="g1-history-state">
                        <span className={`g1-tag ${item.status === 'failed' ? 'g1-tag-error' : item.status === 'candidates_confirmed' ? 'g1-tag-success' : 'g1-tag-warning'}`}>
                          {runStatusLabel(item.status)}
                        </span>
                        {item.status === 'failed' && item.failureCode && (
                          <small className="g1-history-failure">{item.failureCode}</small>
                        )}
                        <time dateTime={item.startedAt}>{new Date(item.startedAt).toLocaleString()}</time>
                      </div>
                      <span className="g1-history-open" aria-hidden="true">Open →</span>
                    </Link>
                  </li>
                ))}
              </ul>}
    </section>
  )
}

function runStatusLabel(status: Graph1Run['status']): string {
  switch (status) {
    case 'collecting_candidates': return 'Finding places'
    case 'awaiting_candidate_confirmation': return 'Needs confirmation'
    case 'candidates_confirmed': return 'Places confirmed'
    case 'failed': return 'Failed'
  }
}

function RunPanel({ runId }: { runId: string }) {
  const [run, setRun] = useState<Graph1Run | null>(null)
  const [error, setError] = useState('')
  const [reload, setReload] = useState(0)

  useEffect(() => {
    let active = true
    let timer: ReturnType<typeof setTimeout> | undefined
    async function read() {
      try {
        const result = await getGraph1Run(runId)
        if (!active) return
        setRun(result)
        setError('')
        if (result.status === 'collecting_candidates') timer = setTimeout(() => void read(), 3000)
      } catch (cause) {
        if (active) setError(getApiErrorMessage(cause, 'Could not read the planning run.'))
      }
    }
    void read()
    return () => { active = false; if (timer) clearTimeout(timer) }
  }, [runId, reload])

  if (error) {
    return (
      <div className="g1-panel">
        <p className="g1-error" role="alert">{error}</p>
        <button className="g1-secondary" type="button" onClick={() => setReload((n) => n + 1)}>Retry</button>
      </div>
    )
  }
  if (!run || run.status === 'collecting_candidates') {
    return (
      <div className="g1-panel g1-state" role="status">
        <span className="g1-spinner" aria-hidden="true" />
        <h2>Finding places for your group</h2>
        <p>This can take a little while. Keep this page open; the candidates will appear here automatically.</p>
      </div>
    )
  }
  if (run.status === 'failed') {
    const code = run.error?.code
    return (
      <div className="g1-panel g1-state" role="alert">
        <h2>Candidate discovery did not complete</h2>
        <p>{runFailureExplanation(code)}</p>
        {code && <p className="g1-muted g1-mono">{code}</p>}
        <Link className="g1-primary" to="/plan">Start a new request</Link>
      </div>
    )
  }
  if (!run.candidates || run.candidates.length === 0) {
    return (
      <div className="g1-panel" role="alert">
        <p className="g1-error">The server returned a run without candidate details. <button type="button" onClick={() => setReload((n) => n + 1)}>Retry</button></p>
      </div>
    )
  }
  return <CandidateReview key={run.runId} run={run} onRefresh={() => setReload((n) => n + 1)} />
}

function CandidateReview({ run, onRefresh }: { run: Graph1Run; onRefresh: () => void }) {
  const candidates = run.candidates ?? []
  const confirmed = run.status === 'candidates_confirmed'
  const [selected, setSelected] = useState(() => new Set(run.confirmation?.selectedPlaceIds ?? candidates.map((item) => item.placeId)))
  const [pinned, setPinned] = useState(() => new Set(run.confirmation?.pinnedPlaceIds ?? []))
  const [saving, setSaving] = useState(false)
  const [error, setError] = useState('')
  const displayedSelected = confirmed && run.confirmation ? new Set(run.confirmation.selectedPlaceIds) : selected
  const displayedPinned = confirmed && run.confirmation ? new Set(run.confirmation.pinnedPlaceIds) : pinned

  function toggleSelected(id: string) {
    setSelected((previous) => {
      const next = new Set(previous)
      if (next.has(id)) next.delete(id)
      else next.add(id)
      return next
    })
    setPinned((previous) => { const next = new Set(previous); next.delete(id); return next })
  }

  function togglePinned(id: string) {
    setPinned((previous) => {
      const next = new Set(previous)
      if (next.has(id)) next.delete(id)
      else next.add(id)
      return next
    })
  }

  async function confirm() {
    const selection: Selection = { selectedPlaceIds: [...selected], pinnedPlaceIds: [...pinned] }
    setSaving(true)
    setError('')
    try {
      await confirmGraph1Run(run.runId, selection)
      onRefresh()
    } catch (cause) {
      setError(`${getApiErrorMessage(cause, 'Could not confirm your selection.')} Refresh the run to check whether it was saved before retrying.`)
    } finally {
      setSaving(false)
    }
  }

  return (
    <section className="g1-panel">
      <div className="g1-review-heading">
        <div>
          <div className="g1-tag-row">
            <span className={confirmed ? 'g1-tag g1-tag-success' : 'g1-tag g1-tag-warning'}>
              {confirmed ? 'Places confirmed' : 'Waiting for owner confirmation'}
            </span>
            <span className="g1-mini-label">Shared candidate-review gate</span>
          </div>
          <h2>Candidate proposal <span className="g1-count">{candidates.length} eligible places</span></h2>
          <p>{confirmed ? 'Your selection has been saved. Graph 2 is building the private itinerary now.' : 'Keep at least one place. Pin the places your group considers must-visits. No itinerary is generated until you confirm.'}</p>
        </div>
        <div className="g1-actions">
          <span className="g1-selection-count">{displayedSelected.size} retained · {displayedPinned.size} pinned</span>
          {!confirmed && <button className="g1-primary" type="button" disabled={selected.size === 0 || saving} onClick={() => void confirm()}>{saving ? 'Saving…' : `Confirm ${selected.size} places & build itinerary`}</button>}
        </div>
      </div>
      {confirmed && (
        <div className="g1-success" role="status">
          Your place selection is saved. <Link className="g1-text-link" to={`/plan/${encodeURIComponent(run.runId)}/review`}>Open Review your plan →</Link>
        </div>
      )}
      {error && <div className="g1-error" role="alert">{error} <button type="button" onClick={onRefresh}>Refresh run</button></div>}
      <div className="g1-candidate-grid">
        {candidates.map((candidate) => {
          const retained = displayedSelected.has(candidate.placeId)
          const isPinned = displayedPinned.has(candidate.placeId)
          const slots = run.dayFramework?.flatMap((day) => (['morning', 'afternoon', 'evening'] as const)
            .filter((slot) => day[slot].includes(candidate.placeId))
            .map((slot) => `${day.date} · ${slot}`)) ?? []
          return (
            <article className={`g1-candidate${retained ? ' g1-candidate-retained' : ''}`} key={candidate.placeId}>
              <div className="g1-card-controls">
                <div>
                  <button type="button" className={retained ? 'g1-retained' : 'g1-toggle'} aria-pressed={retained} disabled={confirmed || saving} onClick={() => toggleSelected(candidate.placeId)}>{retained ? 'Retained' : 'Removed'}</button>
                  <button type="button" className={isPinned ? 'g1-pinned' : 'g1-toggle'} aria-pressed={isPinned} disabled={!retained || confirmed || saving} onClick={() => togglePinned(candidate.placeId)}>{isPinned ? 'Pinned' : 'Pin'}</button>
                </div>
              </div>
              <div>
                <h3>{candidate.name}</h3>
                <p className="g1-meta">{candidate.category} · {candidate.district}</p>
                <p className="g1-meta">{candidate.address}</p>
              </div>
              <ul className="g1-scores">
                {candidate.scores.map((score) => (
                  <li key={score.travelerAlias}><strong>{score.travelerAlias} · {score.score}/10</strong><span>{score.reason}</span></li>
                ))}
              </ul>
              <div className="g1-card-footer">
                <span>{slots.length ? slots.join(', ') : 'Not assigned to a day'}</span>
                <details>
                  <summary>Menu &amp; prices ({candidate.menuItems.length})</summary>
                  <ul>{candidate.menuItems.map((item) => <li key={item.itemId}>{item.name} · {vnd(item.priceVnd)}</li>)}</ul>
                </details>
              </div>
            </article>
          )
        })}
      </div>
      <p className="g1-help">Day suggestions are a broad framework, not a confirmed schedule. Prices are catalog information, not a trip total.</p>
    </section>
  )
}
