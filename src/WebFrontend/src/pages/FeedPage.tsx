import { useCallback, useEffect, useMemo, useRef, useState, type FormEvent } from 'react'
import { Link, useSearchParams } from 'react-router-dom'
import { getApiErrorMessage } from '../apis/errors'
import { createMoment, getMomentFeed, type Moment } from '../apis/moments'
import { loadAllPlaces, type PlaceSummary } from '../apis/places'
import { PlacesHeader } from '../components/PlacesHeader'
import { PostComments } from '../components/PostComments'
import './places.css'
import './feed.css'

const MAX_MOMENT_LENGTH = 2000

function formatRelativeTime(iso: string): string {
  const date = new Date(iso)
  const diffSeconds = Math.round((Date.now() - date.getTime()) / 1000)

  if (Number.isNaN(date.getTime())) return iso
  if (diffSeconds < 45) return 'Just now'
  if (diffSeconds < 3600) {
    const minutes = Math.max(1, Math.floor(diffSeconds / 60))
    return `${minutes}m ago`
  }
  if (diffSeconds < 86400) {
    const hours = Math.floor(diffSeconds / 3600)
    return `${hours}h ago`
  }
  if (diffSeconds < 604800) {
    const days = Math.floor(diffSeconds / 86400)
    return `${days}d ago`
  }
  return date.toLocaleDateString(undefined, {
    month: 'short',
    day: 'numeric',
    year: 'numeric',
  })
}

export function FeedPage() {
  const [searchParams] = useSearchParams()
  const initialPlaceId = searchParams.get('placeId') ?? ''

  const [items, setItems] = useState<Moment[]>([])
  const [loading, setLoading] = useState(true)
  const [refreshing, setRefreshing] = useState(false)
  const [feedError, setFeedError] = useState('')

  const [places, setPlaces] = useState<PlaceSummary[]>([])
  const [placesLoading, setPlacesLoading] = useState(true)
  const [placesError, setPlacesError] = useState(false)

  const [text, setText] = useState('')
  const [selectedPlaceId, setSelectedPlaceId] = useState(initialPlaceId)
  const [pickerOpen, setPickerOpen] = useState(false)
  const [placeQuery, setPlaceQuery] = useState('')
  const [saving, setSaving] = useState(false)
  const [submitError, setSubmitError] = useState('')
  const [submitSuccess, setSubmitSuccess] = useState('')

  const textareaRef = useRef<HTMLTextAreaElement>(null)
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

  const suggestedPlaces = useMemo(() => {
    const withPhotos = places.filter((place) => place.thumbnail !== null)
    return (withPhotos.length >= 4 ? withPhotos : places).slice(0, 4)
  }, [places])

  const loadFeed = useCallback(async (isRefresh = false) => {
    if (isRefresh) {
      setRefreshing(true)
    } else {
      setLoading(true)
    }
    setFeedError('')

    try {
      const feed = await getMomentFeed()
      setItems(feed)
    } catch (error: unknown) {
      setFeedError(getApiErrorMessage(error, 'Could not load travel moments right now.'))
    } finally {
      setLoading(false)
      setRefreshing(false)
    }
  }, [])

  const fetchPlaces = useCallback(async () => {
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
    document.title = 'Moments — AI Travel Planner'
    let active = true
    getMomentFeed()
      .then((feed) => {
        if (!active) return
        setItems(feed)
        setFeedError('')
      })
      .catch((error: unknown) => {
        if (!active) return
        setFeedError(getApiErrorMessage(error, 'Could not load travel moments right now.'))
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

  function selectPlace(placeId: string) {
    setSelectedPlaceId(placeId)
    setPickerOpen(false)
    setPlaceQuery('')
    setSubmitError('')
  }

  function pickSuggestedPlace(place: PlaceSummary) {
    setSelectedPlaceId(place.id)
    setSubmitError('')
    setSubmitSuccess('')
    textareaRef.current?.scrollIntoView({ behavior: 'smooth', block: 'center' })
    textareaRef.current?.focus()
  }

  async function handleSubmit(event: FormEvent<HTMLFormElement>) {
    event.preventDefault()
    const trimmed = text.trim()
    if (saving || !trimmed) return

    setSaving(true)
    setSubmitError('')
    setSubmitSuccess('')
    try {
      const post = await createMoment(trimmed, selectedPlaceId || undefined)
      setItems((current) => [post, ...current])
      setText('')
      setSelectedPlaceId('')
      setPlaceQuery('')
      setPickerOpen(false)
      setSubmitSuccess('Your travel moment has been shared.')
    } catch (error: unknown) {
      setSubmitError(getApiErrorMessage(error, 'Could not publish your moment. Please try again.'))
    } finally {
      setSaving(false)
    }
  }

  const remaining = MAX_MOMENT_LENGTH - text.length
  const nearLimit = remaining <= 150
  const linkedMomentsCount = items.filter((item) => item.placeId !== null).length

  return (
    <div className="feed-page-shell">
      <PlacesHeader />

      <main className="feed-main">
        <section className="feed-hero" aria-labelledby="feed-page-title">
          <div className="feed-hero-inner">
            <div className="feed-hero-copy">
              <p className="feed-hero-eyebrow">
                <span className="material-symbols-outlined" aria-hidden="true">auto_awesome</span>
                Ho Chi Minh City · Community
              </p>
              <h1 id="feed-page-title">Travel moments</h1>
              <p>
                Share hidden cafés, street food finds, and memorable stops from around the city.
                Tag any published place directly from the catalog so other travelers can explore it.
              </p>
            </div>
            <div className="feed-hero-stats" aria-label="Feed summary">
              <div className="feed-hero-stat">
                <strong>{loading ? '—' : items.length}</strong>
                <span>Moments</span>
              </div>
              <div className="feed-hero-stat">
                <strong>{loading ? '—' : linkedMomentsCount}</strong>
                <span>Place tags</span>
              </div>
              <div className="feed-hero-stat">
                <strong>{placesLoading ? '—' : places.length}</strong>
                <span>Places</span>
              </div>
            </div>
          </div>
        </section>

        <div className="feed-workspace">
          <div className="feed-primary-column">
            <section className="feed-composer-card" aria-labelledby="composer-title">
              <div className="feed-composer-heading">
                <span className="feed-composer-icon" aria-hidden="true">
                  <span className="material-symbols-outlined">edit_note</span>
                </span>
                <div>
                  <h2 id="composer-title">Share a moment</h2>
                  <p>Post a quick discovery, tip, or favorite spot from your trip.</p>
                </div>
              </div>

              <form className="feed-composer-form" onSubmit={(event) => void handleSubmit(event)}>
                <div className="feed-field">
                  <div className="feed-label-row">
                    <label className="feed-field-label" htmlFor="moment-text">
                      What did you discover?
                    </label>
                    <span className={`feed-char-count${nearLimit ? ' is-near-limit' : ''}`}>
                      {text.length} / {MAX_MOMENT_LENGTH}
                    </span>
                  </div>
                  <textarea
                    ref={textareaRef}
                    id="moment-text"
                    className="feed-textarea"
                    value={text}
                    onChange={(event) => {
                      setText(event.target.value)
                      if (submitSuccess) setSubmitSuccess('')
                    }}
                    maxLength={MAX_MOMENT_LENGTH}
                    rows={4}
                    required
                    placeholder="Found a quiet café after the rain, tried the best bánh mì in District 1, or caught sunset by the river…"
                  />
                </div>

                <div className="feed-field" ref={pickerRef}>
                  <label className="feed-field-label" htmlFor="moment-place-trigger">
                    Tag a place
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
                          id="moment-place-trigger"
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
                  ) : selectedPlaceId && !placesLoading ? (
                    <div className="feed-selected-place">
                      <span className="feed-picker-thumb-fallback" aria-hidden="true">
                        <span className="material-symbols-outlined">location_on</span>
                      </span>
                      <div className="feed-selected-place-copy">
                        <strong>Selected place ({selectedPlaceId})</strong>
                        <span>Catalog details unavailable</span>
                      </div>
                      <div className="feed-selected-place-actions">
                        <button
                          id="moment-place-trigger"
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
                    {!selectedPlace && !selectedPlaceId && (
                      <button
                        id="moment-place-trigger"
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
                              : 'Choose a place to link'}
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
                                onClick={() => void fetchPlaces()}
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
                                  onClick={() => selectPlace(place.id)}
                                >
                                  {place.thumbnail ? (
                                    <img
                                      className="feed-picker-thumb"
                                      src={place.thumbnail.url}
                                      alt=""
                                    />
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
                    <span className="material-symbols-outlined" aria-hidden="true">public</span>
                    Visible to signed-in travelers
                  </span>
                  <button
                    className="feed-submit-button"
                    type="submit"
                    disabled={saving || !text.trim()}
                  >
                    <span className="material-symbols-outlined" aria-hidden="true">
                      {saving ? 'hourglass_top' : 'send'}
                    </span>
                    {saving ? 'Posting…' : 'Share moment'}
                  </button>
                </div>
              </form>
            </section>

            <section aria-label="Recent moments">
              <div className="feed-section-header">
                <div className="feed-section-title-group">
                  <h2>Recent moments</h2>
                  {!loading && !feedError && (
                    <span className="feed-count-badge">{items.length}</span>
                  )}
                </div>
                <button
                  type="button"
                  className="feed-refresh-button"
                  disabled={loading || refreshing}
                  onClick={() => void loadFeed(true)}
                >
                  <span className="material-symbols-outlined" aria-hidden="true">refresh</span>
                  {refreshing ? 'Refreshing…' : 'Refresh'}
                </button>
              </div>

              {feedError && (
                <div className="feed-alert feed-alert-error" role="alert" style={{ marginTop: 14 }}>
                  <div className="feed-alert-content">
                    <span className="material-symbols-outlined" aria-hidden="true">cloud_off</span>
                    <span>{feedError}</span>
                  </div>
                  <button
                    type="button"
                    className="feed-alert-dismiss"
                    onClick={() => void loadFeed(true)}
                  >
                    Retry
                  </button>
                </div>
              )}

              <div className="feed-list" style={{ marginTop: 14 }}>
                {loading ? (
                  [1, 2, 3].map((item) => (
                    <div className="feed-skeleton-card" key={item} aria-hidden="true">
                      <div className="feed-skeleton-line is-short" />
                      <div className="feed-skeleton-line is-full" />
                      <div className="feed-skeleton-line is-medium" />
                    </div>
                  ))
                ) : feedError && items.length === 0 ? null : items.length === 0 ? (
                  <div className="feed-empty-state">
                    <span className="feed-empty-icon" aria-hidden="true">
                      <span className="material-symbols-outlined">photo_library</span>
                    </span>
                    <h3>No moments yet</h3>
                    <p>
                      Be the first to share a favorite café, hidden gem, or helpful travel tip
                      from Ho Chi Minh City.
                    </p>
                    <div className="feed-empty-actions">
                      <button
                        type="button"
                        className="feed-secondary-link"
                        onClick={() => textareaRef.current?.focus()}
                      >
                        <span className="material-symbols-outlined" aria-hidden="true">edit</span>
                        Write the first moment
                      </button>
                      <Link className="feed-secondary-link" to="/places">
                        <span className="material-symbols-outlined" aria-hidden="true">explore</span>
                        Explore places
                      </Link>
                    </div>
                  </div>
                ) : (
                  items.map((item) => {
                    const isPromo = Boolean(item.isPromotional || item.kind === 'promotion')
                    const linkedPlace = item.placeId ? placesById.get(item.placeId) ?? null : null
                    const createdLabel = formatRelativeTime(item.createdAt)
                    const exactDate = new Date(item.createdAt).toLocaleString()

                    return (
                      <article
                        key={item.postId}
                        className={`feed-post-card${isPromo ? ' is-promotional' : ''}`}
                      >
                        <header className="feed-post-header">
                          <div className="feed-post-author">
                            <span
                              className={`feed-post-avatar${isPromo ? ' is-promotional' : ''}`}
                              aria-hidden="true"
                            >
                              <span className="material-symbols-outlined">
                                {isPromo ? 'campaign' : 'travel_explore'}
                              </span>
                            </span>
                            <div className="feed-post-meta">
                              <div className="feed-post-author-row">
                                <span className="feed-post-author-name">
                                  {isPromo ? 'Featured partner' : 'Traveler moment'}
                                </span>
                                {isPromo && <span className="feed-promo-badge">Promotional</span>}
                              </div>
                              <time
                                className="feed-post-time"
                                dateTime={item.createdAt}
                                title={exactDate}
                              >
                                {createdLabel}
                              </time>
                            </div>
                          </div>
                        </header>

                        {item.title && <h3 className="feed-post-title">{item.title}</h3>}
                        <p className="feed-post-text">{item.text}</p>

                        {item.placeId && (
                          <Link
                            className="feed-linked-place"
                            to={`/places/${encodeURIComponent(item.placeId)}`}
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
                              <span className="feed-linked-place-kicker">Tagged place</span>
                              <span className="feed-linked-place-name">
                                {linkedPlace ? linkedPlace.name : `Place ${item.placeId}`}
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

                        <PostComments
                          postId={item.postId}
                          commentCount={item.commentCount ?? 0}
                          formatRelativeTime={formatRelativeTime}
                          onCountChange={(nextCount) => {
                            setItems((current) =>
                              current.map((entry) =>
                                entry.postId === item.postId
                                  ? { ...entry, commentCount: nextCount }
                                  : entry,
                              ),
                            )
                          }}
                        />
                      </article>
                    )
                  })
                )}
              </div>
            </section>
          </div>

          <aside className="feed-sidebar" aria-label="Discover places to tag">
            <section className="feed-side-card">
              <div className="feed-side-card-header">
                <h2>Quick tag a place</h2>
                <Link className="feed-side-card-link" to="/places">Browse all</Link>
              </div>
              <p className="feed-side-desc">
                Tap a popular catalog spot below to attach it to your moment.
              </p>

              {placesLoading ? (
                <div className="feed-quick-places" aria-hidden="true">
                  {[1, 2, 3].map((idx) => (
                    <div className="feed-skeleton-line is-full" key={idx} style={{ height: 48 }} />
                  ))}
                </div>
              ) : suggestedPlaces.length === 0 ? (
                <p className="feed-side-desc">
                  {placesError
                    ? 'Could not load suggested places.'
                    : 'No published places available yet.'}
                </p>
              ) : (
                <div className="feed-quick-places">
                  {suggestedPlaces.map((place) => {
                    const isSelected = place.id === selectedPlaceId
                    return (
                      <button
                        key={place.id}
                        type="button"
                        className={`feed-quick-place-btn${isSelected ? ' is-selected' : ''}`}
                        onClick={() => pickSuggestedPlace(place)}
                      >
                        {place.thumbnail ? (
                          <img
                            className="feed-picker-thumb"
                            src={place.thumbnail.url}
                            alt=""
                          />
                        ) : (
                          <span className="feed-picker-thumb-fallback" aria-hidden="true">
                            <span className="material-symbols-outlined">location_on</span>
                          </span>
                        )}
                        <span className="feed-quick-place-info">
                          <strong>{place.name}</strong>
                          <span>{place.categoryLabel} · {place.district}</span>
                        </span>
                        <span className="material-symbols-outlined feed-quick-place-tag" aria-hidden="true">
                          {isSelected ? 'check_circle' : 'add_circle'}
                        </span>
                      </button>
                    )
                  })}
                </div>
              )}
            </section>

            <section className="feed-side-card">
              <h2>Tips for great moments</h2>
              <ul className="feed-tips-list">
                <li>
                  <span className="material-symbols-outlined" aria-hidden="true">schedule</span>
                  <span>Mention the best time of day to visit or avoid crowds.</span>
                </li>
                <li>
                  <span className="material-symbols-outlined" aria-hidden="true">restaurant</span>
                  <span>Share a standout dish, drink, or view worth stopping for.</span>
                </li>
                <li>
                  <span className="material-symbols-outlined" aria-hidden="true">pin_drop</span>
                  <span>Tag a place so others can jump straight to hours and pricing.</span>
                </li>
              </ul>
            </section>

            <section className="feed-side-card">
              <h2>For businesses</h2>
              <p className="feed-side-desc">
                Share a moderated event or seasonal offer with travelers in the feed.
              </p>
              <Link className="feed-secondary-link" to="/promotions">
                <span className="material-symbols-outlined" aria-hidden="true">campaign</span>
                Manage promotions
              </Link>
            </section>
          </aside>
        </div>
      </main>
    </div>
  )
}
