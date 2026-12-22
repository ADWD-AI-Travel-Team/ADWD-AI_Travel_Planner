import { useEffect, useMemo, useState, type FormEvent } from 'react'
import { PlacesHeader } from '../components/PlacesHeader'
import './manual-planning.css'

type F7State =
  | 'editor-normal'
  | 'setup'
  | 'incomplete-draft'
  | 'conflict-highlight'
  | 'missing-caps'
  | 'empty-picker'
  | 'loading'
  | 'failed-update'
  | 'stale-revision'
  | 'unavailable-cost'
  | 'final-save-success'

type CatalogItem = { id: string; label: string; priceVnd: number | null }
type CatalogPlace = {
  id: string
  name: string
  category: string
  district: string
  priceLevel: string
  items: CatalogItem[]
}
type Member = { id: string; name: string; capVnd: number | null }
type Stop = {
  uid: string
  placeId: string
  day: number
  start: string
  end: string
  selectedItemId: string
  quantities: Record<string, number>
}
type Banner = {
  kind: 'success' | 'warning' | 'error'
  title: string
  message: string
}

const STATE_OPTIONS: { value: F7State; label: string }[] = [
  { value: 'editor-normal', label: 'Manual editor (private draft)' },
  { value: 'setup', label: 'Setup form (create private draft)' },
  { value: 'incomplete-draft', label: 'Incomplete draft (blockers)' },
  { value: 'conflict-highlight', label: 'Time / order / travel conflict' },
  { value: 'missing-caps', label: 'Group with missing caps' },
  { value: 'empty-picker', label: 'Empty F1 place picker' },
  { value: 'loading', label: 'Loading skeletons' },
  { value: 'failed-update', label: 'Failed Update draft (preserves edits)' },
  { value: 'stale-revision', label: 'Stale-revision conflict' },
  { value: 'unavailable-cost', label: 'Unavailable cost summary' },
  { value: 'final-save-success', label: 'Final Save success (F6 validated)' },
]

const PLACES: CatalogPlace[] = [
  {
    id: 'p-001', name: 'Dinh Độc Lập', category: 'Historic Landmark', district: 'District 1', priceLevel: '$$',
    items: [
      { id: 'i-1', label: 'General Admission (Main Building)', priceVnd: 40000 },
      { id: 'i-2', label: 'Palace + Exhibition Hall Combo', priceVnd: 65000 },
    ],
  },
  {
    id: 'p-005', name: 'Bưu điện Trung tâm Sài Gòn', category: 'Historic Landmark', district: 'District 1', priceLevel: '$',
    items: [{ id: 'i-3', label: 'Free-entry hall visit (1 item)', priceVnd: 0 }],
  },
  {
    id: 'p-004', name: 'Phở Hòa Pasteur', category: 'Local Dining', district: 'District 3', priceLevel: '$$',
    items: [
      { id: 'i-4', label: 'Phở Tái Nạm (Regular bowl)', priceVnd: 95000 },
      { id: 'i-5', label: 'Iced Lotus Tea (Trà Đá)', priceVnd: 10000 },
    ],
  },
  {
    id: 'p-003', name: 'Chợ Bến Thành', category: 'Market', district: 'District 1', priceLevel: '$',
    items: [{ id: 'i-6', label: 'Free-entry market walk (1 item)', priceVnd: 0 }],
  },
  {
    id: 'p-002', name: 'Bảo tàng Chứng tích Chiến tranh', category: 'Museum', district: 'District 3', priceLevel: '$$',
    items: [{ id: 'i-7', label: 'Standard Museum Ticket', priceVnd: 40000 }],
  },
  {
    id: 'p-011', name: 'Cà Phê Vợt Ba Lù', category: 'Cafe', district: 'District 5', priceLevel: '$',
    items: [{ id: 'i-8', label: 'Traditional filter coffee (price unavailable)', priceVnd: null }],
  },
]

const MEMBERS: Member[] = [
  { id: 'm-1', name: 'Minh', capVnd: 3000000 },
  { id: 'm-2', name: 'Linh', capVnd: 2500000 },
  { id: 'm-3', name: 'An', capVnd: 4000000 },
  { id: 'm-4', name: 'Khoa', capVnd: 2500000 },
]

const GROUPS = [
  { id: 'g-001', name: 'Saigon Weekend Crew', memberCount: 4, totalVnd: 12000000 },
  { id: 'g-solo', name: 'Solo Saigon Escape', memberCount: 1, totalVnd: 1500000 },
]

const INITIAL_STOPS: Stop[] = [
  {
    uid: 's-1', placeId: 'p-001', day: 1, start: '08:30', end: '10:00', selectedItemId: 'i-1',
    quantities: { 'm-1': 1, 'm-2': 1, 'm-3': 1, 'm-4': 1 },
  },
  {
    uid: 's-2', placeId: 'p-005', day: 1, start: '10:15', end: '11:15', selectedItemId: 'i-3',
    quantities: { 'm-1': 1, 'm-2': 1, 'm-3': 1, 'm-4': 1 },
  },
  {
    uid: 's-3', placeId: 'p-004', day: 1, start: '11:45', end: '13:00', selectedItemId: 'i-4',
    quantities: { 'm-1': 1, 'm-2': 1, 'm-3': 0, 'm-4': 1 },
  },
  {
    uid: 's-4', placeId: 'p-002', day: 2, start: '09:00', end: '11:00', selectedItemId: 'i-7',
    quantities: { 'm-1': 1, 'm-2': 1, 'm-3': 1, 'm-4': 1 },
  },
]

const CATEGORIES = ['Historic Landmark', 'Museum', 'Market', 'Local Dining', 'Cafe']
const DISTRICTS = ['District 1', 'District 3', 'District 5']
const PRICE_LEVELS = ['$', '$$']

function vnd(amount: number | null): string {
  if (amount === null) return 'Price unavailable'
  if (amount === 0) return 'Free entry (0 ₫)'
  return `${amount.toLocaleString('vi-VN')} ₫`
}

function tripDates(start: string, days: number): string[] {
  if (!start) return []
  const first = new Date(`${start}T00:00:00Z`)
  if (Number.isNaN(first.getTime())) return []
  return Array.from({ length: days }, (_, index) =>
    new Date(first.getTime() + index * 86_400_000).toISOString().slice(0, 10))
}

function dayLabel(date: string, index: number): string {
  const parsed = new Date(`${date}T00:00:00Z`)
  if (Number.isNaN(parsed.getTime())) return `Day ${index}`
  return parsed.toLocaleDateString('en-GB', { day: '2-digit', month: 'short', timeZone: 'UTC' })
}

export function ManualPlanningPage() {
  const [currentState, setCurrentState] = useState<F7State>('editor-normal')
  const [selectedGroupId, setSelectedGroupId] = useState('g-001')
  const [dates, setDates] = useState(() => tripDates('2026-12-12', 2))
  const [activeDay, setActiveDay] = useState(1)
  const [stops, setStops] = useState<Stop[]>(INITIAL_STOPS)
  const [hasUnsavedEdits, setHasUnsavedEdits] = useState(false)
  const [isPublished, setIsPublished] = useState(false)
  const [filterCategory, setFilterCategory] = useState('')
  const [filterDistrict, setFilterDistrict] = useState('')
  const [filterPrice, setFilterPrice] = useState('')
  const [startDate, setStartDate] = useState('2026-12-12')
  const [dayCount, setDayCount] = useState(2)
  const [startTime, setStartTime] = useState('08:30')
  const [endTime, setEndTime] = useState('20:30')
  const [startingPlace, setStartingPlace] = useState('p-001')
  const [banner, setBanner] = useState<Banner | null>(null)

  useEffect(() => {
    document.title = 'Plan manually — AI Travel Planner'
  }, [])

  const selectedGroup = GROUPS.find((group) => group.id === selectedGroupId) ?? GROUPS[0]
  const isSolo = selectedGroupId === 'g-solo'
  const activeMembers = useMemo(
    () => (isSolo ? MEMBERS.slice(0, 1) : MEMBERS).map((member) =>
      currentState === 'missing-caps' && member.id === 'm-4'
        ? { ...member, capVnd: null }
        : member),
    [isSolo, currentState],
  )

  const filteredPlaces = useMemo(() => {
    if (currentState === 'empty-picker') return []
    return PLACES.filter((place) =>
      (!filterCategory || place.category === filterCategory)
      && (!filterDistrict || place.district === filterDistrict)
      && (!filterPrice || place.priceLevel === filterPrice))
  }, [currentState, filterCategory, filterDistrict, filterPrice])

  const dayStops = stops.filter((stop) => stop.day === activeDay)
  const memberTotals: Record<string, number> = {}
  activeMembers.forEach((member) => { memberTotals[member.id] = 0 })
  let hasUnavailablePrice = false
  stops.forEach((stop) => {
    const place = PLACES.find((candidate) => candidate.id === stop.placeId)
    const item = place?.items.find((candidate) => candidate.id === stop.selectedItemId)
    if (!item || item.priceVnd === null) {
      hasUnavailablePrice = true
      return
    }
    activeMembers.forEach((member) => {
      memberTotals[member.id] += (stop.quantities[member.id] ?? 0) * item.priceVnd!
    })
  })
  const groupTotal = Object.values(memberTotals).reduce((sum, amount) => sum + amount, 0)

  const blockers: string[] = []
  dates.forEach((date, index) => {
    if (!stops.some((stop) => stop.day === index + 1)) {
      blockers.push(`Day ${index + 1} (${dayLabel(date, index + 1)}) has no scheduled stops (empty day).`)
    }
  })
  if (currentState === 'incomplete-draft') {
    if (stops.some((stop) => !stop.start || !stop.end)) {
      blockers.push('One or more stops are missing start/end times.')
    }
    if (stops.some((stop) => !stop.selectedItemId)) {
      blockers.push('One or more stops have no selected catalog item.')
    }
  }
  if (currentState === 'missing-caps') {
    blockers.push('Group member Khoa has no configured personal cap (cannot pass final budget validation).')
  }
  if (hasUnavailablePrice) {
    blockers.push('A selected item has an unavailable price (missing price is unavailable, not 0 ₫).')
  }
  const isComplete = blockers.length === 0
  const canSaveFinal = isComplete && !hasUnsavedEdits && !isPublished && currentState !== 'unavailable-cost' && currentState !== 'conflict-highlight'

  function showBanner(next: Banner | null) {
    setBanner(next)
  }

  function switchState(next: F7State) {
    setCurrentState(next)
    setHasUnsavedEdits(['failed-update', 'stale-revision', 'conflict-highlight'].includes(next))
    setIsPublished(next === 'final-save-success')
    if (next === 'failed-update') {
      showBanner({ kind: 'error', title: 'Private draft update failed', message: 'Unable to save your private draft. Local edits remain intact.' })
    } else if (next === 'stale-revision') {
      showBanner({ kind: 'warning', title: 'Stale-revision conflict', message: 'Another revision was saved. Reload the latest one and review; local edits are preserved.' })
    } else if (next === 'final-save-success') {
      showBanner({ kind: 'success', title: 'Saved to group', message: 'F6 validation passed. Schedule SCH-2026-MAN-01 saved.' })
    } else if (next === 'conflict-highlight') {
      showBanner({ kind: 'warning', title: 'Schedule conflict', message: 'Adjust times manually — the editor never reschedules a stop automatically.' })
    } else {
      setBanner(null)
    }
  }

  function addPlace(place: CatalogPlace) {
    setStops((current) => [...current, {
      uid: `s-${Date.now()}`,
      placeId: place.id,
      day: activeDay,
      start: '15:30',
      end: '16:30',
      selectedItemId: place.items[0]?.id ?? '',
      quantities: Object.fromEntries(activeMembers.map((member) => [member.id, member.id === 'm-1' ? 1 : 0])),
    }])
    setHasUnsavedEdits(true)
    setIsPublished(false)
    showBanner(null)
  }

  function updateStop(uid: string, patch: Partial<Stop>) {
    setStops((current) => current.map((stop) => stop.uid === uid ? { ...stop, ...patch } : stop))
    setHasUnsavedEdits(true)
    showBanner(null)
  }

  function updateQuantity(uid: string, memberId: string, value: string) {
    const quantity = Math.max(0, Math.min(10, Number(value) || 0))
    setStops((current) => current.map((stop) => stop.uid === uid
      ? { ...stop, quantities: { ...stop.quantities, [memberId]: quantity } }
      : stop))
    setHasUnsavedEdits(true)
  }

  function moveStop(uid: string, direction: -1 | 1) {
    const visibleIds = dayStops.map((stop) => stop.uid)
    const index = visibleIds.indexOf(uid)
    const target = visibleIds[index + direction]
    if (!target) return
    setStops((current) => {
      const next = [...current]
      const firstIndex = next.findIndex((stop) => stop.uid === uid)
      const secondIndex = next.findIndex((stop) => stop.uid === target)
      ;[next[firstIndex], next[secondIndex]] = [next[secondIndex], next[firstIndex]]
      return next
    })
    setHasUnsavedEdits(true)
  }

  function moveToOtherDay(uid: string) {
    setStops((current) => current.map((stop) => stop.uid === uid
      ? { ...stop, day: stop.day === 1 ? 2 : 1 }
      : stop))
    setHasUnsavedEdits(true)
  }

  function removeStop(uid: string) {
    setStops((current) => current.filter((stop) => stop.uid !== uid))
    setHasUnsavedEdits(true)
  }

  function submitSetup(event: FormEvent<HTMLFormElement>) {
    event.preventDefault()
    const nextDates = tripDates(startDate, dayCount)
    if (nextDates.length === 0 || endTime <= startTime) {
      showBanner({ kind: 'error', title: 'Invalid trip setup', message: 'Choose a start date and a daily window whose end time is after its start time.' })
      return
    }
    setDates(nextDates)
    setStops([])
    setActiveDay(1)
    setHasUnsavedEdits(false)
    setIsPublished(false)
    setCurrentState('editor-normal')
    showBanner({ kind: 'success', title: 'Private draft created', message: 'You can now add eligible F1 places and assign explicit member quantities.' })
  }

  function updateDraft() {
    if (currentState === 'failed-update') {
      showBanner({ kind: 'error', title: 'Private draft update failed', message: 'Unable to save your private draft. Local edits remain intact.' })
      return
    }
    if (currentState === 'stale-revision') {
      showBanner({ kind: 'warning', title: 'Stale-revision conflict', message: 'Reload the latest revision before updating. Your local edits are preserved.' })
      return
    }
    setHasUnsavedEdits(false)
    showBanner({ kind: 'success', title: 'Private draft updated', message: 'Your manual edits are persisted privately. Only group members see content after a validated Save.' })
  }

  function saveToGroup() {
    if (!canSaveFinal) return
    setIsPublished(true)
    setCurrentState('final-save-success')
    showBanner({ kind: 'success', title: 'Saved to group', message: 'F6 validation passed. Schedule SCH-2026-MAN-01 saved.' })
  }

  return (
    <div className="f7-shell">
      <PlacesHeader />
      <main className="f7-workspace" id="plan-manually">
        <div className="f7-heading">
          <div className="f7-heading-copy">
            <div className="f7-title-row">
              <h1>Plan manually</h1>
              <span className={isPublished ? 'f7-badge f7-badge-success' : 'f7-badge f7-badge-warning'}>
                <span className="material-symbols-outlined" aria-hidden="true">
                  {isPublished ? 'group' : 'visibility_off'}
                </span>
                {isPublished ? 'Saved to group · Shared' : 'Private draft — only you can see this'}
              </span>
            </div>
            <p>
              Build an itinerary directly from eligible F1 catalog places with explicit per-member
              item quantities. This is a UI prototype: no model calls, automatic rescheduling or
              pre-save collaboration.
            </p>
          </div>
          <div className="f7-heading-actions">
            <label className="f7-inline-field" htmlFor="f7-group-select">
              <span>Group:</span>
              <select
                id="f7-group-select"
                value={selectedGroupId}
                onChange={(event) => setSelectedGroupId(event.target.value)}
              >
                {GROUPS.map((group) => (
                  <option key={group.id} value={group.id}>
                    {group.name} · {group.memberCount} {group.memberCount === 1 ? 'member' : 'members'}
                  </option>
                ))}
              </select>
            </label>
            <button
              className="f7-button f7-button-secondary"
              type="button"
              onClick={() => switchState(currentState === 'setup' ? 'editor-normal' : 'setup')}
            >
              Trip setup
            </button>
            <label className="f7-inline-field" htmlFor="f7-state-select">
              <span>State:</span>
              <select
                id="f7-state-select"
                value={currentState}
                onChange={(event) => switchState(event.target.value as F7State)}
              >
                {STATE_OPTIONS.map((option) => (
                  <option key={option.value} value={option.value}>{option.label}</option>
                ))}
              </select>
            </label>
          </div>
        </div>

        {banner && (
          <div className={`f7-banner f7-banner-${banner.kind}`} role="alert">
            <div className="f7-banner-copy">
              <span className="material-symbols-outlined" aria-hidden="true">
                {banner.kind === 'error' ? 'error' : banner.kind === 'warning' ? 'warning' : 'check_circle'}
              </span>
              <div>
                <strong>{banner.title}</strong>
                <p>{banner.message}</p>
              </div>
            </div>
            <button className="f7-button f7-button-secondary" type="button" onClick={() => setBanner(null)}>
              Dismiss
            </button>
          </div>
        )}

        {currentState === 'loading' ? (
          <div className="f7-editor-grid" aria-busy="true" aria-label="Loading manual editor">
            <div className="f7-skeleton" />
            <div className="f7-skeleton" />
            <div className="f7-skeleton" />
          </div>
        ) : currentState === 'setup' ? (
          <section className="f7-setup-card">
            <div className="f7-setup-heading">
              <h2>Manual trip setup</h2>
              <p>
                Select a group you belong to, trip dates, a daily window and a starting place to
                create a blank private draft. No model call or candidate proposal is triggered.
              </p>
            </div>
            <form className="f7-setup-form" onSubmit={(event) => void submitSetup(event)}>
              <div className="f7-field-grid">
                <label>
                  <span>Start date</span>
                  <input type="date" value={startDate} onChange={(event) => setStartDate(event.target.value)} />
                </label>
                <label>
                  <span>Consecutive days (1–7)</span>
                  <select value={dayCount} onChange={(event) => setDayCount(Number(event.target.value))}>
                    {[1, 2, 3, 4, 5, 6, 7].map((count) => <option key={count} value={count}>{count} {count === 1 ? 'day' : 'days'}</option>)}
                  </select>
                </label>
                <label>
                  <span>Daily start time</span>
                  <input type="time" value={startTime} onChange={(event) => setStartTime(event.target.value)} />
                </label>
                <label>
                  <span>Daily end time</span>
                  <input type="time" value={endTime} onChange={(event) => setEndTime(event.target.value)} />
                </label>
              </div>
              <label className="f7-full-field">
                <span>Starting place</span>
                <select value={startingPlace} onChange={(event) => setStartingPlace(event.target.value)}>
                  {PLACES.slice(0, 3).map((place) => (
                    <option key={place.id} value={place.id}>{place.name} · {place.district}</option>
                  ))}
                </select>
              </label>
              <div className="f7-group-summary">
                <span>Selected group</span>
                <strong>{selectedGroup.name} · {selectedGroup.memberCount} {selectedGroup.memberCount === 1 ? 'member' : 'members'} · {vnd(selectedGroup.totalVnd)}</strong>
              </div>
              <div className="f7-form-actions">
                <button className="f7-button f7-button-primary" type="submit">Create private draft</button>
              </div>
            </form>
          </section>
        ) : (
          <div className="f7-editor-grid">
            <aside className="f7-panel f7-picker" aria-label="Eligible F1 place picker">
              <div className="f7-panel-heading">
                <h2>F1 place picker</h2>
                <span className="f7-caption">Same catalog rules</span>
              </div>
              <div className="f7-filter-stack">
                <select aria-label="Filter by category" value={filterCategory} onChange={(event) => setFilterCategory(event.target.value)}>
                  <option value="">All categories</option>
                  {CATEGORIES.map((category) => <option key={category} value={category}>{category}</option>)}
                </select>
                <div className="f7-filter-pair">
                  <select aria-label="Filter by district" value={filterDistrict} onChange={(event) => setFilterDistrict(event.target.value)}>
                    <option value="">All districts</option>
                    {DISTRICTS.map((district) => <option key={district} value={district}>{district}</option>)}
                  </select>
                  <select aria-label="Filter by price level" value={filterPrice} onChange={(event) => setFilterPrice(event.target.value)}>
                    <option value="">All prices</option>
                    {PRICE_LEVELS.map((level) => <option key={level} value={level}>{level} price</option>)}
                  </select>
                </div>
              </div>
              <div className="f7-place-list">
                {filteredPlaces.length === 0 ? (
                  <div className="f7-empty-state">
                    <strong>No eligible places match</strong>
                    <p>Clear category, district or price filters to view F1 places.</p>
                  </div>
                ) : filteredPlaces.map((place) => (
                  <article className="f7-place-card" key={place.id}>
                    <div>
                      <h3>{place.name}</h3>
                      <p>{place.category} · {place.district}</p>
                    </div>
                    <div className="f7-place-card-actions">
                      <span className="f7-price">{vnd(place.items[0]?.priceVnd ?? null)}</span>
                      <button className="f7-text-link" type="button">Details</button>
                      <button className="f7-button f7-button-primary f7-button-small" type="button" onClick={() => addPlace(place)}>
                        Add to Day {activeDay}
                      </button>
                    </div>
                  </article>
                ))}
              </div>
            </aside>

            <section className="f7-panel f7-itinerary" aria-label="Day itinerary editor">
              <div className="f7-editor-toolbar">
                <div className="f7-day-tabs" role="tablist" aria-label="Trip days">
                  {dates.map((date, index) => (
                    <button
                      key={date}
                      type="button"
                      role="tab"
                      aria-selected={activeDay === index + 1}
                      className={activeDay === index + 1 ? 'f7-day-tab f7-day-tab-active' : 'f7-day-tab'}
                      onClick={() => setActiveDay(index + 1)}
                    >
                      Day {index + 1} ({stops.filter((stop) => stop.day === index + 1).length})
                    </button>
                  ))}
                </div>
                <div className="f7-edit-actions">
                  <span className={hasUnsavedEdits ? 'f7-badge f7-badge-warning' : 'f7-badge f7-badge-success'}>
                    {hasUnsavedEdits ? 'Local unsaved edits' : 'Privately persisted'}
                  </span>
                  <button
                    className="f7-button f7-button-primary f7-button-small"
                    type="button"
                    disabled={!hasUnsavedEdits}
                    onClick={updateDraft}
                  >
                    Update draft
                  </button>
                </div>
              </div>

              {dayStops.length === 0 ? (
                <div className="f7-empty-state f7-empty-day">
                  <strong>Day {activeDay} is currently empty</strong>
                  <p>Private drafts may contain empty days, but final Save requires complete content.</p>
                </div>
              ) : dayStops.map((stop, index) => {
                const place = PLACES.find((candidate) => candidate.id === stop.placeId) ?? PLACES[0]
                const hasConflict = currentState === 'conflict-highlight' && index === 1
                const missingTimes = currentState === 'incomplete-draft' && index === 0
                const missingItem = currentState === 'incomplete-draft' && index === 1
                return (
                  <article key={stop.uid} className={hasConflict ? 'f7-stop f7-stop-conflict' : 'f7-stop'}>
                    <div className="f7-stop-header">
                      <div>
                        <h3>{place.name}</h3>
                        <button className="f7-text-link" type="button">View place details</button>
                      </div>
                      <div className="f7-stop-controls">
                        <button className="f7-button f7-button-secondary f7-button-tiny" type="button" disabled={index === 0} onClick={() => moveStop(stop.uid, -1)}>Up</button>
                        <button className="f7-button f7-button-secondary f7-button-tiny" type="button" disabled={index === dayStops.length - 1} onClick={() => moveStop(stop.uid, 1)}>Down</button>
                        <button className="f7-button f7-button-secondary f7-button-tiny" type="button" onClick={() => moveToOtherDay(stop.uid)}>To Day {stop.day === 1 ? 2 : 1}</button>
                        <button className="f7-button f7-button-danger f7-button-tiny" type="button" onClick={() => removeStop(stop.uid)}>Remove</button>
                      </div>
                    </div>
                    {hasConflict && (
                      <p className="f7-inline-error" role="alert">
                        Time / order / travel conflict: preserved times (10:15–11:15) overlap or leave insufficient
                        travel gap after moving. Adjust times manually — no auto-rescheduling.
                      </p>
                    )}
                    <div className="f7-stop-fields">
                      <label>
                        <span>Start time</span>
                        <input type="time" value={missingTimes ? '' : stop.start} onChange={(event) => updateStop(stop.uid, { start: event.target.value })} />
                      </label>
                      <label>
                        <span>End time</span>
                        <input type="time" value={missingTimes ? '' : stop.end} onChange={(event) => updateStop(stop.uid, { end: event.target.value })} />
                      </label>
                      <label>
                        <span>Catalog item / ticket</span>
                        <select value={missingItem ? '' : stop.selectedItemId} onChange={(event) => updateStop(stop.uid, { selectedItemId: event.target.value })}>
                          {missingItem && <option value="">Select an item...</option>}
                          {place.items.map((item) => (
                            <option key={item.id} value={item.id}>{item.label} · {vnd(item.priceVnd)}</option>
                          ))}
                        </select>
                      </label>
                    </div>
                    <div className="f7-quantities">
                      <span className="f7-caption">Explicit quantities per member (no automatic allocation)</span>
                      <div className="f7-quantity-grid">
                        {activeMembers.map((member) => (
                          <label key={member.id}>
                            <span>{member.name}</span>
                            <input
                              type="number"
                              min="0"
                              max="10"
                              value={stop.quantities[member.id] ?? 0}
                              onChange={(event) => updateQuantity(stop.uid, member.id, event.target.value)}
                            />
                          </label>
                        ))}
                      </div>
                    </div>
                  </article>
                )
              })}
            </section>

            <aside className="f7-summary" aria-label="Spending and validation summary">
              <section className="f7-panel">
                <div className="f7-panel-heading">
                  <h2>Spending &amp; caps</h2>
                  <span className="f7-caption">Sample backend model</span>
                </div>
                {currentState === 'unavailable-cost' ? (
                  <p className="f7-inline-error" role="alert">
                    Cost summary unavailable. Missing prices are never treated as 0 ₫. Retry or check catalog items.
                  </p>
                ) : (
                  <>
                    <div className="f7-summary-row f7-summary-row-strong">
                      <span>Group total</span>
                      <strong>{vnd(groupTotal)} / {vnd(selectedGroup.totalVnd)}</strong>
                    </div>
                    <div className="f7-member-totals">
                      {activeMembers.map((member) => (
                        <div key={member.id}>
                          <span>{member.name}{isSolo ? ' (You · Solo group)' : ''}</span>
                          <span className={member.capVnd === null ? 'f7-unavailable' : ''}>
                            {vnd(memberTotals[member.id])} / {member.capVnd === null ? 'Not configured' : vnd(member.capVnd)}
                          </span>
                        </div>
                      ))}
                    </div>
                  </>
                )}
              </section>

              <section className="f7-panel">
                <div className="f7-panel-heading">
                  <h2>Completeness &amp; F6 Save</h2>
                  <span className={isComplete ? 'f7-badge f7-badge-success' : 'f7-badge f7-badge-warning'}>
                    {isComplete ? 'Complete' : 'Incomplete'}
                  </span>
                </div>
                {blockers.length > 0 ? (
                  <ul className="f7-blockers">
                    {blockers.map((blocker) => <li key={blocker}>{blocker}</li>)}
                  </ul>
                ) : (
                  <p className="f7-help">All days, times, catalog items and F6 rules pass. Save private updates with Update draft before final Save.</p>
                )}
                <button
                  className="f7-button f7-button-primary f7-button-wide"
                  type="button"
                  disabled={!canSaveFinal}
                  onClick={saveToGroup}
                >
                  Save to group
                </button>
              </section>
            </aside>
          </div>
        )}
        <p className="f7-prototype-note">
          Prototype data only. The F7 contract is in <code>docs/contract/feature-7/</code>; this page
          does not create a draft or call the backend yet.
        </p>
      </main>
    </div>
  )
}
