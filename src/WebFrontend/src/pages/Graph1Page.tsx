import { useEffect, useRef, useState, type FormEvent } from 'react'
import { Link, useNavigate, useParams } from 'react-router-dom'
import axios from 'axios'
import { PlacesHeader } from '../components/PlacesHeader'
import { getApiErrorMessage } from '../apis/errors'
import { getGroups, newIdempotencyKey, type GroupSummary } from '../apis/groups'
import { getPlaces, type PlaceSummary, type PlacesPage } from '../apis/places'
import {
  confirmGraph1Run,
  createGraph1Run,
  getGraph1Run,
  type Graph1Request,
  type Graph1Run,
  type Selection,
} from '../apis/graph1'
import './graph1.css'

function tripDates(start: string, end: string): string[] {
  if (!start || !end) return []
  const first = new Date(`${start}T00:00:00Z`)
  const last = new Date(`${end}T00:00:00Z`)
  const count = (last.getTime() - first.getTime()) / 86_400_000 + 1
  if (!Number.isInteger(count) || count < 1 || count > 7) return []
  return Array.from({ length: count }, (_, index) =>
    new Date(first.getTime() + index * 86_400_000).toISOString().slice(0, 10))
}

export function Graph1SetupPage() {
  const navigate = useNavigate()
  const [group, setGroup] = useState<GroupSummary | null>(null)
  const [groupLoading, setGroupLoading] = useState(true)
  const [groupError, setGroupError] = useState('')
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
  const pending = useRef<{ fingerprint: string; key: string } | null>(null)

  useEffect(() => {
    document.title = 'Plan a trip — AI Travel Planner'
    let active = true
    getGroups().then((result) => {
      if (active) setGroup(result.items.find((item) => item.isActive) ?? null)
    }).catch((cause: unknown) => {
      if (active) setGroupError(getApiErrorMessage(cause, 'Could not load your active group.'))
    }).finally(() => {
      if (active) setGroupLoading(false)
    })
    return () => { active = false }
  }, [retryGroup])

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

  async function submit(event: FormEvent<HTMLFormElement>) {
    event.preventDefault()
    const dates = tripDates(startDate, endDate)
    if (!group || !group.budgetReady || !place || dates.length === 0 || !startTime || !endTime || endTime <= startTime) {
      setError('Choose an active group with ready budgets, a starting place, 1–7 consecutive days and a valid time window.')
      return
    }
    const request: Graph1Request = { dates, dailyWindow: { startTime, endTime }, startingPlaceId: place.id }
    const fingerprint = JSON.stringify([group.groupId, request])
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
          <div><p className="g1-eyebrow">AI TRAVEL PLANNER · HO CHI MINH CITY</p><h1>Plan your trip</h1>
            <p>Set your travel window and let the planner suggest places for your group.</p></div>
          <span className="g1-step">1 / 2 · Trip setup</span>
        </div>
        <div className="g1-layout">
          <form className="g1-panel" onSubmit={(event) => void submit(event)}>
            <div className="g1-section-heading"><span className="g1-icon material-symbols-outlined" aria-hidden="true">calendar_month</span>
              <div><h2>Trip details</h2><p>Choose up to seven consecutive days.</p></div></div>
            <div className="g1-fields">
              <label>First day<input type="date" required value={startDate} onChange={(event) => setStartDate(event.target.value)} /></label>
              <label>Last day<input type="date" required min={startDate || undefined} value={endDate} onChange={(event) => setEndDate(event.target.value)} /></label>
              <label>Daily start<input type="time" required value={startTime} onChange={(event) => setStartTime(event.target.value)} /></label>
              <label>Daily end<input type="time" required value={endTime} onChange={(event) => setEndTime(event.target.value)} /></label>
            </div>
            <div className="g1-divider" />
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
              <div><button type="button" disabled={catalogLoading || catalogPage <= 1} onClick={() => { setCatalogLoading(true); setCatalogPage((page) => page - 1) }}>Previous</button>
                <button type="button" disabled={catalogLoading || !catalog || catalogPage >= catalog.totalPages} onClick={() => { setCatalogLoading(true); setCatalogPage((page) => page + 1) }}>Next</button></div>
            </div>
            {catalogError && <p className="g1-error" role="alert">{catalogError} <button type="button" onClick={() => { setCatalogLoading(true); setRetryCatalog((n) => n + 1) }}>Retry</button></p>}
            <p className="g1-help">The server verifies that this place can be used as a starting point.</p>
            {error && <p className="g1-error" role="alert">{error}</p>}
            <button className="g1-primary g1-submit" disabled={submitting || groupLoading || !!groupError || !group?.budgetReady || catalogLoading || !!catalogError} type="submit">
              {submitting ? 'Starting discovery…' : 'Find places'} <span aria-hidden="true">→</span>
            </button>
          </form>
          <aside className="g1-sidebar">
            <section className="g1-panel">
              <div className="g1-section-heading"><span className="g1-icon material-symbols-outlined" aria-hidden="true">group</span>
                <div><h2>Your travel group</h2><p>The active group is used for this run.</p></div></div>
              {groupLoading ? <p>Loading group…</p> : groupError ? <p className="g1-error" role="alert">{groupError} <button type="button" onClick={() => { setGroupLoading(true); setGroupError(''); setRetryGroup((n) => n + 1) }}>Retry</button></p>
                : group ? <><strong>{group.name}</strong><p>{group.memberCount} {group.memberCount === 1 ? 'member' : 'members'} · {group.budgetReady ? 'Budgets ready' : 'Budgets incomplete'}</p></>
                  : <p>No active group selected.</p>}
              <Link className="g1-text-link" to={group ? `/groups/${group.groupId}` : '/groups'}>Manage groups →</Link>
            </section>
            <section className="g1-note"><strong>How it works</strong><p>We suggest places based on your group’s interests. Review each suggestion, select your favorites and optionally pin must-visits.</p></section>
          </aside>
        </div>
      </main>
    </div>
  )
}

export function Graph1RunPage() {
  const { runId = '' } = useParams()
  const [run, setRun] = useState<Graph1Run | null>(null)
  const [error, setError] = useState('')
  const [reload, setReload] = useState(0)

  useEffect(() => {
    document.title = 'Review places — AI Travel Planner'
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

  return (
    <div className="profile-shell">
      <PlacesHeader />
      <main className="g1-workspace">
        <div className="g1-heading"><div><p className="g1-eyebrow">YOUR TRIP · CANDIDATE DISCOVERY</p><h1>Review your places</h1>
          <p>Choose the places you want to keep for your group.</p></div><span className="g1-step">2 / 2 · Confirm places</span></div>
        {error ? <section className="g1-panel"><p className="g1-error" role="alert">{error}</p><button className="g1-secondary" type="button" onClick={() => setReload((n) => n + 1)}>Retry</button></section>
          : !run || run.status === 'collecting_candidates' ? <section className="g1-panel g1-state" aria-live="polite">
            <span className="g1-spinner" aria-hidden="true" /><h2>Finding places for your group</h2><p>This can take a little while. Keep this page open or return using this URL.</p></section>
            : run.status === 'failed' ? <section className="g1-panel g1-state" role="alert"><h2>Candidate discovery did not complete</h2>
              <p>Error: {run.error?.code ?? 'Unknown failure'}</p><Link className="g1-primary" to="/plan">Start a new request</Link></section>
              : run.candidates && run.candidates.length > 0 && (run.status !== 'candidates_confirmed' || run.confirmation)
                ? <CandidateReview key={run.runId} run={run} onRefresh={() => setReload((n) => n + 1)} />
                : <section className="g1-panel g1-error" role="alert">The server returned a run without candidate details. Please retry.
                  <button type="button" onClick={() => setReload((n) => n + 1)}>Retry</button></section>}
      </main>
    </div>
  )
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
        <div><h2>{confirmed ? 'Places confirmed' : 'Confirm places'} <span className="g1-count">{candidates.length} candidates</span></h2>
          <p>{confirmed ? 'Your selection has been saved. A private itinerary is not yet available.' : 'Keep at least one place. Pin the places your group considers must-visits.'}</p></div>
        <div className="g1-actions"><span className="g1-selection-count">{displayedSelected.size} retained · {displayedPinned.size} pinned</span>
          {!confirmed && <button className="g1-primary" type="button" disabled={selected.size === 0 || saving} onClick={() => void confirm()}>{saving ? 'Saving…' : `Confirm places (${selected.size})`}</button>}</div>
      </div>
      {confirmed && <div className="g1-success" role="status">Your place selection is saved. Graph 2 itinerary generation is not available yet.</div>}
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
                <div><button type="button" className={retained ? 'g1-retained' : 'g1-toggle'} aria-pressed={retained} disabled={confirmed || saving} onClick={() => toggleSelected(candidate.placeId)}>{retained ? 'Retained' : 'Removed'}</button>
                  <button type="button" className={isPinned ? 'g1-pinned' : 'g1-toggle'} aria-pressed={isPinned} disabled={!retained || confirmed || saving} onClick={() => togglePinned(candidate.placeId)}>{isPinned ? 'Pinned' : 'Pin'}</button></div>
              </div>
              <div><h3>{candidate.name}</h3><p className="g1-meta">{candidate.category} · {candidate.district}</p><p className="g1-meta">{candidate.address}</p></div>
              <ul className="g1-scores">{candidate.scores.map((score) => <li key={score.travelerAlias}><strong>{score.travelerAlias} · {score.score}/10</strong><span>{score.reason}</span></li>)}</ul>
              <div className="g1-card-footer"><span>{slots.length ? slots.join(', ') : 'Not assigned to a day'}</span>
                <details><summary>Menu &amp; prices ({candidate.menuItems.length})</summary><ul>{candidate.menuItems.map((item) => <li key={item.itemId}>{item.name} · {item.priceVnd.toLocaleString('vi-VN')} ₫</li>)}</ul></details></div>
            </article>
          )
        })}
      </div>
      <p className="g1-help">Day suggestions are a broad framework, not a confirmed schedule. Prices are catalog information, not a trip total.</p>
    </section>
  )
}
