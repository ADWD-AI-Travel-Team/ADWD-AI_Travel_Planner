import axios from 'axios'
import { useCallback, useEffect, useMemo, useRef, useState, type FormEvent } from 'react'
import { Link } from 'react-router-dom'
import { getApiErrorMessage } from '../apis/errors'
import { loadAllPlaces, type PlaceSummary } from '../apis/places'
import {
  createPromotion,
  getMyPromotions,
  withdrawPromotion,
  type Promotion,
} from '../apis/promotions'
import { PlacesHeader } from '../components/PlacesHeader'
import './places.css'
import './feed.css'
import './promotions.css'

const MAX_TITLE_LENGTH = 120
const MAX_TEXT_LENGTH = 2000

type FilterKey = 'all' | 'pending' | 'approved' | 'rejected' | 'withdrawn'

function effectiveStatus(promo: Promotion): Exclude<FilterKey, 'all'> {
  return promo.withdrawnAt ? 'withdrawn' : promo.status
}

function getStatusLabel(status: Exclude<FilterKey, 'all'>): string {
  switch (status) {
    case 'pending': return 'Pending review'
    case 'approved': return 'Approved'
    case 'rejected': return 'Rejected'
    case 'withdrawn': return 'Withdrawn'
  }
}

export function PromotionsPage() {
  const [items, setItems] = useState<Promotion[]>([])
  const [loading, setLoading] = useState(true)
  const [refreshing, setRefreshing] = useState(false)
  const [forbidden, setForbidden] = useState(false)
  const [loadError, setLoadError] = useState('')
  const [filter, setFilter] = useState<FilterKey>('all')

  const [places, setPlaces] = useState<PlaceSummary[]>([])
  const [placesLoading, setPlacesLoading] = useState(true)
  const [placesError, setPlacesError] = useState(false)

  const [title, setTitle] = useState('')
  const [text, setText] = useState('')
  const [selectedPlaceId, setSelectedPlaceId] = useState('')
  const [pickerOpen, setPickerOpen] = useState(false)
  const [placeQuery, setPlaceQuery] = useState('')
  const [saving, setSaving] = useState(false)
  const [submitError, setSubmitError] = useState('')
  const [submitSuccess, setSubmitSuccess] = useState('')

  const [confirmWithdrawId, setConfirmWithdrawId] = useState<string | null>(null)
  const [withdrawingId, setWithdrawingId] = useState<string | null>(null)

  const pickerRef = useRef<HTMLDivElement>(null)
  const searchInputRef = useRef<HTMLInputElement>(null)

  const placesById = useMemo(() => {
    const map = new Map<string, PlaceSummary>()
    for (const place of places) {
      map.set(place.id, place)
    }
    return map
  }, [places])

  const selectedPlace = selectedPlaceId ? placesById.get(selectedPlaceId) ?? null : null

  const filteredPlaces = useMemo(() => {
    const normalized = placeQuery.trim().toLowerCase()
    if (!normalized) return places
    return places.filter((place) => {
      const haystack = [
        place.name,
        place.nameEn ?? '',
        place.categoryLabel,
        place.district,
        place.address,
      ].join(' ').toLowerCase()
      return haystack.includes(normalized)
    })
  }, [places, placeQuery])

  const counts = useMemo(() => {
    const result = { pending: 0, approved: 0, rejected: 0, withdrawn: 0 }
    for (const promo of items) {
      result[effectiveStatus(promo)] += 1
    }
    return result
  }, [items])

  const visibleItems = useMemo(() => {
    if (filter === 'all') return items
    return items.filter((promo) => effectiveStatus(promo) === filter)
  }, [items, filter])

  const refreshPromotions = useCallback(async () => {
    setRefreshing(true)
    setLoadError('')
    try {
      const list = await getMyPromotions()
      setItems(list)
      setForbidden(false)
    } catch (error: unknown) {
      if (axios.isAxiosError(error) && error.response?.status === 403) {
        setForbidden(true)
      } else {
        setLoadError(getApiErrorMessage(error, 'Could not load your promotions right now.'))
      }
    } finally {
      setRefreshing(false)
      setLoading(false)
    }
  }, [])

  const retryPlaces = useCallback(async () => {
    setPlacesLoading(true)
    setPlacesError(false)
    try {
      const catalog = await loadAllPlaces()
      setPlaces(catalog)
    } catch {
      setPlacesError(true)
    } finally {
      setPlacesLoading(false)
    }
  }, [])

  useEffect(() => {
    document.title = 'Business promotions — AI Travel Planner'
    let active = true
    getMyPromotions()
      .then((list) => {
        if (!active) return
        setItems(list)
        setForbidden(false)
        setLoadError('')
      })
      .catch((error: unknown) => {
        if (!active) return
        if (axios.isAxiosError(error) && error.response?.status === 403) {
          setForbidden(true)
        } else {
          setLoadError(getApiErrorMessage(error, 'Could not load your promotions right now.'))
        }
      })
      .finally(() => {
        if (active) setLoading(false)
      })
    return () => {
      active = false
    }
  }, [])

  useEffect(() => {
    const controller = new AbortController()
    loadAllPlaces(controller.signal)
      .then((catalog) => {
        if (!controller.signal.aborted) {
          setPlaces(catalog)
          setPlacesError(false)
        }
      })
      .catch((error: unknown) => {
        if (!controller.signal.aborted && !(error instanceof DOMException && error.name === 'AbortError')) {
          setPlacesError(true)
        }
      })
      .finally(() => {
        if (!controller.signal.aborted) {
          setPlacesLoading(false)
        }
      })
    return () => controller.abort()
  }, [])

  useEffect(() => {
    if (!pickerOpen) return

    searchInputRef.current?.focus()

    function handleMouseDown(event: MouseEvent) {
      if (pickerRef.current && !pickerRef.current.contains(event.target as Node)) {
        setPickerOpen(false)
      }
    }

    function handleKeyDown(event: KeyboardEvent) {
      if (event.key === 'Escape') {
        setPickerOpen(false)
      }
    }

    document.addEventListener('mousedown', handleMouseDown)
    document.addEventListener('keydown', handleKeyDown)
    return () => {
      document.removeEventListener('mousedown', handleMouseDown)
      document.removeEventListener('keydown', handleKeyDown)
    }
  }, [pickerOpen])

  async function handleSubmit(event: FormEvent<HTMLFormElement>) {
    event.preventDefault()
    const trimmedTitle = title.trim()
    const trimmedText = text.trim()
    if (saving || !trimmedTitle || !trimmedText) return

    setSaving(true)
    setSubmitError('')
    setSubmitSuccess('')
    try {
      const created = await createPromotion({
        title: trimmedTitle,
        text: trimmedText,
        placeId: selectedPlaceId || null,
      })
      setItems((current) => [created, ...current])
      setTitle('')
      setText('')
      setSelectedPlaceId('')
      setPlaceQuery('')
      setPickerOpen(false)
      setFilter('all')
      setSubmitSuccess('Promotion submitted and queued for administrator review.')
    } catch (error: unknown) {
      setSubmitError(getApiErrorMessage(error, 'Could not submit your promotion. Please try again.'))
    } finally {
      setSaving(false)
    }
  }

  async function handleWithdraw(promotionId: string) {
    if (withdrawingId) return
    setWithdrawingId(promotionId)
    setLoadError('')
    try {
      await withdrawPromotion(promotionId)
      const nowIso = new Date().toISOString()
      setItems((current) =>
        current.map((item) =>
          item.promotionId === promotionId
            ? { ...item, withdrawnAt: item.withdrawnAt ?? nowIso }
            : item,
        ),
      )
      setConfirmWithdrawId(null)
    } catch (error: unknown) {
      setLoadError(getApiErrorMessage(error, 'Could not withdraw this promotion.'))
    } finally {
      setWithdrawingId(null)
    }
  }

  return (
    <div className="feed-page-shell">
      <PlacesHeader />

      <main className="feed-main">
        <section className="feed-hero" aria-labelledby="promotions-page-title">
          <div className="feed-hero-inner">
            <div className="feed-hero-copy">
              <p className="feed-hero-eyebrow">
                <span className="material-symbols-outlined" aria-hidden="true">campaign</span>
                Business portal · Moderation queue
              </p>
              <h1 id="promotions-page-title">Promotions</h1>
              <p>
                Submit promotional posts for your business venues. Every submission is reviewed by
                an administrator before appearing with a Promotional badge in Travel moments.
              </p>
            </div>
            {!forbidden && (
              <div className="feed-hero-stats" aria-label="Promotion summary">
                <div className="feed-hero-stat">
                  <strong>{loading ? '—' : counts.pending}</strong>
                  <span>Pending</span>
                </div>
                <div className="feed-hero-stat">
                  <strong>{loading ? '—' : counts.approved}</strong>
                  <span>Approved</span>
                </div>
                <div className="feed-hero-stat">
                  <strong>{loading ? '—' : items.length}</strong>
                  <span>Total</span>
                </div>
              </div>
            )}
          </div>
        </section>

        {forbidden ? (
          <div className="feed-workspace" style={{ display: 'block' }}>
            <section className="promo-access-card" role="alert">
              <span className="feed-empty-icon" aria-hidden="true">
                <span className="material-symbols-outlined">storefront</span>
              </span>
              <h2>Business account required</h2>
              <p>
                Submitting and managing promotional posts is reserved for verified accounts with the{' '}
                <strong>business</strong> role. You can still browse approved promotions inside
                Travel moments.
              </p>
              <div className="feed-empty-actions">
                <Link className="feed-secondary-link" to="/feed">
                  <span className="material-symbols-outlined" aria-hidden="true">auto_awesome</span>
                  Go to Travel moments
                </Link>
                <Link className="feed-secondary-link" to="/places">
                  <span className="material-symbols-outlined" aria-hidden="true">explore</span>
                  Explore places
                </Link>
              </div>
            </section>
          </div>
        ) : (
          <div className="feed-workspace">
            <div className="feed-primary-column">
              <section className="feed-composer-card" aria-labelledby="promo-composer-title">
                <div className="feed-composer-heading">
                  <span className="feed-composer-icon" aria-hidden="true">
                    <span className="material-symbols-outlined">campaign</span>
                  </span>
                  <div>
                    <h2 id="promo-composer-title">Submit a promotion</h2>
                    <p>Submissions are immutable once sent and enter the admin review queue.</p>
                  </div>
                </div>

                <form className="feed-composer-form" onSubmit={(event) => void handleSubmit(event)}>
                  <div className="feed-field">
                    <div className="feed-label-row">
                      <label className="feed-field-label" htmlFor="promo-title">
                        Promotion title
                      </label>
                      <span className={`feed-char-count${MAX_TITLE_LENGTH - title.length <= 20 ? ' is-near-limit' : ''}`}>
                        {title.length} / {MAX_TITLE_LENGTH}
                      </span>
                    </div>
                    <input
                      id="promo-title"
                      type="text"
                      className="promo-title-input"
                      value={title}
                      onChange={(event) => {
                        setTitle(event.target.value)
                        if (submitSuccess) setSubmitSuccess('')
                      }}
                      maxLength={MAX_TITLE_LENGTH}
                      required
                      placeholder="e.g., Weekend tasting menu in District 1"
                    />
                  </div>

                  <div className="feed-field">
                    <div className="feed-label-row">
                      <label className="feed-field-label" htmlFor="promo-text">
                        Promotion message
                      </label>
                      <span className={`feed-char-count${MAX_TEXT_LENGTH - text.length <= 150 ? ' is-near-limit' : ''}`}>
                        {text.length} / {MAX_TEXT_LENGTH}
                      </span>
                    </div>
                    <textarea
                      id="promo-text"
                      className="feed-textarea"
                      value={text}
                      onChange={(event) => {
                        setText(event.target.value)
                        if (submitSuccess) setSubmitSuccess('')
                      }}
                      maxLength={MAX_TEXT_LENGTH}
                      rows={4}
                      required
                      placeholder="Share details about your event, seasonal offer, or new experience…"
                    />
                  </div>

                  <div className="feed-field" ref={pickerRef}>
                    <label className="feed-field-label" htmlFor="promo-place-trigger">
                      Link a place
                      <span className="feed-field-optional">(optional)</span>
                    </label>

                    {selectedPlace ? (
                      <div className="feed-selected-place">
                        {selectedPlace.thumbnail ? (
                          <img
                            className="feed-picker-thumb"
                            src={selectedPlace.thumbnail.url}
                            alt={selectedPlace.thumbnail.altText}
                          />
                        ) : (
                          <span className="feed-picker-thumb-fallback" aria-hidden="true">
                            <span className="material-symbols-outlined">location_on</span>
                          </span>
                        )}
                        <div className="feed-selected-place-copy">
                          <strong>{selectedPlace.name}</strong>
                          <span>{selectedPlace.categoryLabel} · {selectedPlace.district}</span>
                        </div>
                        <div className="feed-selected-place-actions">
                          <button
                            id="promo-place-trigger"
                            type="button"
                            className="feed-place-action-btn"
                            title="Change place"
                            aria-label="Change linked place"
                            aria-expanded={pickerOpen}
                            aria-haspopup="listbox"
                            onClick={() => setPickerOpen((open) => !open)}
                          >
                            <span className="material-symbols-outlined" aria-hidden="true">swap_horiz</span>
                          </button>
                          <button
                            type="button"
                            className="feed-place-action-btn"
                            title="Remove place"
                            aria-label="Remove linked place"
                            onClick={() => {
                              setSelectedPlaceId('')
                              setPickerOpen(false)
                            }}
                          >
                            <span className="material-symbols-outlined" aria-hidden="true">close</span>
                          </button>
                        </div>
                      </div>
                    ) : null}

                    <div className="feed-place-picker">
                      {!selectedPlace && (
                        <button
                          id="promo-place-trigger"
                          type="button"
                          className={`feed-picker-trigger${pickerOpen ? ' is-open' : ''}`}
                          aria-expanded={pickerOpen}
                          aria-haspopup="listbox"
                          onClick={() => setPickerOpen((open) => !open)}
                        >
                          <span className="feed-picker-trigger-label">
                            <span className="material-symbols-outlined" aria-hidden="true">add_location_alt</span>
                            <span>
                              {placesLoading
                                ? 'Loading places from catalog…'
                                : 'Choose a published place to link'}
                            </span>
                          </span>
                          <span className="material-symbols-outlined" aria-hidden="true">
                            {pickerOpen ? 'expand_less' : 'expand_more'}
                          </span>
                        </button>
                      )}

                      {pickerOpen && (
                        <div className="feed-picker-dropdown" role="dialog" aria-label="Choose a place">
                          <div className="feed-picker-search-wrap">
                            <span className="material-symbols-outlined" aria-hidden="true">search</span>
                            <input
                              ref={searchInputRef}
                              type="text"
                              className="feed-picker-search"
                              value={placeQuery}
                              onChange={(event) => setPlaceQuery(event.target.value)}
                              placeholder="Search by name, category, or district…"
                              aria-label="Search places"
                            />
                            {placeQuery && (
                              <button
                                type="button"
                                className="feed-picker-search-clear"
                                aria-label="Clear search"
                                onClick={() => setPlaceQuery('')}
                              >
                                <span className="material-symbols-outlined" aria-hidden="true">close</span>
                              </button>
                            )}
                          </div>

                          <div className="feed-picker-list" role="listbox" aria-label="Available places">
                            {placesLoading ? (
                              <div className="feed-picker-status">Loading places…</div>
                            ) : placesError ? (
                              <div className="feed-picker-status">
                                <span>Could not load places right now.</span>
                                <button
                                  type="button"
                                  className="feed-picker-retry"
                                  onClick={() => void retryPlaces()}
                                >
                                  Retry
                                </button>
                              </div>
                            ) : filteredPlaces.length === 0 ? (
                              <div className="feed-picker-status">
                                {places.length === 0
                                  ? 'No published places available yet.'
                                  : `No places match “${placeQuery.trim()}”.`}
                              </div>
                            ) : (
                              filteredPlaces.map((place) => {
                                const isSelected = place.id === selectedPlaceId
                                return (
                                  <button
                                    key={place.id}
                                    type="button"
                                    role="option"
                                    aria-selected={isSelected}
                                    className={`feed-picker-option${isSelected ? ' is-selected' : ''}`}
                                    onClick={() => {
                                      setSelectedPlaceId(place.id)
                                      setPickerOpen(false)
                                      setPlaceQuery('')
                                    }}
                                  >
                                    {place.thumbnail ? (
                                      <img className="feed-picker-thumb" src={place.thumbnail.url} alt="" />
                                    ) : (
                                      <span className="feed-picker-thumb-fallback" aria-hidden="true">
                                        <span className="material-symbols-outlined">location_on</span>
                                      </span>
                                    )}
                                    <span className="feed-picker-option-copy">
                                      <span className="feed-picker-option-name">{place.name}</span>
                                      <span className="feed-picker-option-meta">
                                        {place.categoryLabel} · {place.district}
                                      </span>
                                    </span>
                                    {isSelected && (
                                      <span className="material-symbols-outlined feed-picker-check" aria-hidden="true">
                                        check_circle
                                      </span>
                                    )}
                                  </button>
                                )
                              })
                            )}
                          </div>
                        </div>
                      )}
                    </div>
                  </div>

                  {submitError && (
                    <div className="feed-alert feed-alert-error" role="alert">
                      <div className="feed-alert-content">
                        <span className="material-symbols-outlined" aria-hidden="true">error</span>
                        <span>{submitError}</span>
                      </div>
                      <button
                        type="button"
                        className="feed-alert-dismiss"
                        onClick={() => setSubmitError('')}
                      >
                        Dismiss
                      </button>
                    </div>
                  )}

                  {submitSuccess && (
                    <div className="feed-alert feed-alert-success" role="status">
                      <div className="feed-alert-content">
                        <span className="material-symbols-outlined" aria-hidden="true">check_circle</span>
                        <span>{submitSuccess}</span>
                      </div>
                      <button
                        type="button"
                        className="feed-alert-dismiss"
                        onClick={() => setSubmitSuccess('')}
                      >
                        Dismiss
                      </button>
                    </div>
                  )}

                  <div className="feed-composer-footer">
                    <span className="feed-composer-hint">
                      <span className="material-symbols-outlined" aria-hidden="true">verified_user</span>
                      Hidden from members until approved
                    </span>
                    <button
                      className="feed-submit-button"
                      type="submit"
                      disabled={saving || !title.trim() || !text.trim()}
                    >
                      <span className="material-symbols-outlined" aria-hidden="true">
                        {saving ? 'hourglass_top' : 'send'}
                      </span>
                      {saving ? 'Submitting…' : 'Submit for review'}
                    </button>
                  </div>
                </form>
              </section>

              <section aria-label="Submitted promotions">
                <div className="feed-section-header">
                  <div className="feed-section-title-group">
                    <h2>Your submissions</h2>
                    {!loading && !loadError && (
                      <span className="feed-count-badge">{visibleItems.length}</span>
                    )}
                  </div>
                  <button
                    type="button"
                    className="feed-refresh-button"
                    disabled={loading || refreshing}
                    onClick={() => void refreshPromotions()}
                  >
                    <span className="material-symbols-outlined" aria-hidden="true">refresh</span>
                    {refreshing ? 'Refreshing…' : 'Refresh'}
                  </button>
                </div>

                <div className="promo-filter-bar" role="group" aria-label="Filter promotions by status">
                  {(['all', 'pending', 'approved', 'rejected', 'withdrawn'] as FilterKey[]).map((key) => (
                    <button
                      key={key}
                      type="button"
                      className={`promo-filter-chip${filter === key ? ' is-active' : ''}`}
                      onClick={() => setFilter(key)}
                    >
                      {key}
                    </button>
                  ))}
                </div>

                {loadError && (
                  <div className="feed-alert feed-alert-error" role="alert" style={{ marginTop: 14 }}>
                    <div className="feed-alert-content">
                      <span className="material-symbols-outlined" aria-hidden="true">cloud_off</span>
                      <span>{loadError}</span>
                    </div>
                    <button
                      type="button"
                      className="feed-alert-dismiss"
                      onClick={() => void refreshPromotions()}
                    >
                      Retry
                    </button>
                  </div>
                )}

                <div className="feed-list" style={{ marginTop: 14 }}>
                  {loading ? (
                    [1, 2].map((item) => (
                      <div className="feed-skeleton-card" key={item} aria-hidden="true">
                        <div className="feed-skeleton-line is-short" />
                        <div className="feed-skeleton-line is-full" />
                        <div className="feed-skeleton-line is-medium" />
                      </div>
                    ))
                  ) : loadError && items.length === 0 ? null : visibleItems.length === 0 ? (
                    <div className="feed-empty-state">
                      <span className="feed-empty-icon" aria-hidden="true">
                        <span className="material-symbols-outlined">campaign</span>
                      </span>
                      <h3>No {filter === 'all' ? '' : `${filter} `}promotions</h3>
                      <p>
                        {filter === 'all'
                          ? 'Submit your first promotion above to reach travelers after administrator approval.'
                          : 'Try switching to another status filter to see your other submissions.'}
                      </p>
                    </div>
                  ) : (
                    visibleItems.map((promo) => {
                      const status = effectiveStatus(promo)
                      const linkedPlace = promo.placeId ? placesById.get(promo.placeId) ?? null : null
                      const isConfirming = confirmWithdrawId === promo.promotionId
                      const isWithdrawing = withdrawingId === promo.promotionId

                      return (
                        <article
                          key={promo.promotionId}
                          className={`feed-post-card${status === 'withdrawn' ? ' promo-card-withdrawn' : ''}`}
                        >
                          <header className="feed-post-header">
                            <div className="feed-post-meta">
                              <div className="feed-post-author-row">
                                <span className={`promo-status-badge is-${status}`}>
                                  {getStatusLabel(status)}
                                </span>
                                <time className="feed-post-time" dateTime={promo.submittedAt}>
                                  Submitted {new Date(promo.submittedAt).toLocaleString()}
                                </time>
                              </div>
                            </div>
                          </header>

                          <h3 className="feed-post-title">{promo.title}</h3>
                          <p className="feed-post-text">{promo.text}</p>

                          {promo.placeId && (
                            <Link
                              className="feed-linked-place"
                              to={`/places/${encodeURIComponent(promo.placeId)}`}
                            >
                              {linkedPlace?.thumbnail ? (
                                <img
                                  className="feed-linked-place-thumb"
                                  src={linkedPlace.thumbnail.url}
                                  alt={linkedPlace.thumbnail.altText}
                                />
                              ) : (
                                <span className="feed-linked-place-thumb-fallback" aria-hidden="true">
                                  <span className="material-symbols-outlined">location_on</span>
                                </span>
                              )}
                              <span className="feed-linked-place-copy">
                                <span className="feed-linked-place-kicker">Linked place</span>
                                <span className="feed-linked-place-name">
                                  {linkedPlace ? linkedPlace.name : `Place ${promo.placeId}`}
                                </span>
                                <span className="feed-linked-place-meta">
                                  {linkedPlace
                                    ? `${linkedPlace.categoryLabel} · ${linkedPlace.district}`
                                    : 'View place details in the catalog'}
                                </span>
                              </span>
                              <span className="material-symbols-outlined feed-linked-place-arrow" aria-hidden="true">
                                chevron_right
                              </span>
                            </Link>
                          )}

                          <footer className="promo-card-footer">
                            <span className="promo-meta-note">
                              {promo.withdrawnAt
                                ? `Withdrawn ${new Date(promo.withdrawnAt).toLocaleString()}`
                                : status === 'approved'
                                  ? 'Visible in Travel moments'
                                  : status === 'pending'
                                    ? 'Awaiting administrator review'
                                    : 'Not visible to members'}
                            </span>

                            {!promo.withdrawnAt && (
                              isConfirming ? (
                                <div className="promo-confirm-row">
                                  <button
                                    type="button"
                                    className="promo-confirm-btn"
                                    disabled={isWithdrawing}
                                    onClick={() => void handleWithdraw(promo.promotionId)}
                                  >
                                    {isWithdrawing ? 'Withdrawing…' : 'Confirm withdraw'}
                                  </button>
                                  <button
                                    type="button"
                                    className="promo-cancel-btn"
                                    disabled={isWithdrawing}
                                    onClick={() => setConfirmWithdrawId(null)}
                                  >
                                    Cancel
                                  </button>
                                </div>
                              ) : (
                                <button
                                  type="button"
                                  className="promo-withdraw-btn"
                                  onClick={() => setConfirmWithdrawId(promo.promotionId)}
                                >
                                  <span className="material-symbols-outlined" aria-hidden="true">delete_outline</span>
                                  Withdraw
                                </button>
                              )
                            )}
                          </footer>
                        </article>
                      )
                    })
                  )}
                </div>
              </section>
            </div>

            <aside className="feed-sidebar" aria-label="Promotion guidelines">
              <section className="feed-side-card">
                <h2>Status breakdown</h2>
                <div className="promo-status-summary">
                  <div className="promo-stat-tile">
                    <strong>{loading ? '—' : counts.pending}</strong>
                    <span>Pending</span>
                  </div>
                  <div className="promo-stat-tile">
                    <strong>{loading ? '—' : counts.approved}</strong>
                    <span>Approved</span>
                  </div>
                  <div className="promo-stat-tile">
                    <strong>{loading ? '—' : counts.rejected}</strong>
                    <span>Rejected</span>
                  </div>
                  <div className="promo-stat-tile">
                    <strong>{loading ? '—' : counts.withdrawn}</strong>
                    <span>Withdrawn</span>
                  </div>
                </div>
              </section>

              <section className="feed-side-card">
                <h2>Submission rules</h2>
                <ul className="feed-tips-list">
                  <li>
                    <span className="material-symbols-outlined" aria-hidden="true">hourglass_top</span>
                    <span>Maximum of <strong>5 pending</strong> promotions at a time.</span>
                  </li>
                  <li>
                    <span className="material-symbols-outlined" aria-hidden="true">today</span>
                    <span>Up to <strong>5 submissions</strong> per rolling 24 hours.</span>
                  </li>
                  <li>
                    <span className="material-symbols-outlined" aria-hidden="true">lock</span>
                    <span>Content is immutable; withdraw and resubmit to make changes.</span>
                  </li>
                  <li>
                    <span className="material-symbols-outlined" aria-hidden="true">smart_toy</span>
                    <span>Promotions never influence AI trip-planning results.</span>
                  </li>
                </ul>
              </section>
            </aside>
          </div>
        )}
      </main>
    </div>
  )
}
