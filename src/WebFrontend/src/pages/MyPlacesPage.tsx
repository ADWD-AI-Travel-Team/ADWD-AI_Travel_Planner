import { useEffect, useState } from 'react'
import { Link } from 'react-router-dom'
import { SignOutButton } from '../components/SignOutButton'

type PlacesViewState = 'normal' | 'loading' | 'empty' | 'persistence-error' | 'expired-session'
type CollectionTab = 'want' | 'visited'

type WantToGoPlace = {
  id: string
  name: string
  englishName: string | null
  category: string
  district: string
  savedDate: string
}

type VisitedPlace = {
  id: string
  marker: number
  name: string
  englishName: string | null
  category: string
  district: string
  coordinates: string
  firstCheckIn: string
  latestCheckIn: string
  rating: number | null
}

const VIEW_STATES: { value: PlacesViewState; label: string }[] = [
  { value: 'normal', label: 'Normal (sample collections)' },
  { value: 'loading', label: 'Loading skeletons' },
  { value: 'empty', label: 'Empty collections' },
  { value: 'persistence-error', label: 'Persistence error (retains input)' },
  { value: 'expired-session', label: 'Expired session' },
]

const SAMPLE_WANT_TO_GO: WantToGoPlace[] = [
  {
    id: 'p-001',
    name: 'Dinh Độc Lập',
    englishName: 'Independence Palace',
    category: 'Historic Landmark',
    district: 'District 1',
    savedDate: '2026-12-04',
  },
  {
    id: 'p-003',
    name: 'Chợ Bến Thành',
    englishName: 'Ben Thanh Market',
    category: 'Market',
    district: 'District 1',
    savedDate: '2026-12-03',
  },
  {
    id: 'p-011',
    name: 'Cà Phê Vợt Ba Lù',
    englishName: 'Ba Lu Traditional Filter Coffee',
    category: 'Cafe',
    district: 'District 5',
    savedDate: '2026-12-01',
  },
]

const SAMPLE_VISITED: VisitedPlace[] = [
  {
    id: 'p-002',
    marker: 1,
    name: 'Bảo tàng Chứng tích Chiến tranh',
    englishName: 'War Remnants Museum',
    category: 'Museum',
    district: 'District 3',
    coordinates: '10.7795, 106.6921',
    firstCheckIn: '2026-11-18 09:15 (UTC+7)',
    latestCheckIn: '2026-12-02 14:40 (UTC+7)',
    rating: 5,
  },
  {
    id: 'p-004',
    marker: 2,
    name: 'Phở Hòa Pasteur',
    englishName: null,
    category: 'Local Dining',
    district: 'District 3',
    coordinates: '10.7867, 106.6889',
    firstCheckIn: '2026-11-29 08:10 (UTC+7)',
    latestCheckIn: '2026-11-29 08:10 (UTC+7)',
    rating: 4,
  },
  {
    id: 'p-009',
    marker: 3,
    name: 'Chùa Ngọc Hoàng',
    englishName: 'Jade Emperor Pagoda',
    category: 'Temple & Pagoda',
    district: 'District 1',
    coordinates: '10.7920, 106.6982',
    firstCheckIn: '2026-12-05 16:05 (UTC+7)',
    latestCheckIn: '2026-12-05 16:05 (UTC+7)',
    rating: null,
  },
]

const NEXT_WANT_TO_GO: WantToGoPlace = {
  id: 'p-005',
  name: 'Bưu điện Trung tâm Sài Gòn',
  englishName: 'Saigon Central Post Office',
  category: 'Historic Landmark',
  district: 'District 1',
  savedDate: '2026-11-28',
}

const PERSISTENCE_ERROR_MESSAGE =
  'A temporary service error occurred. Your unsaved rating or selection has been retained.'

export function MyPlacesPage() {
  const [viewState, setViewState] = useState<PlacesViewState>('normal')
  const [activeTab, setActiveTab] = useState<CollectionTab>('want')
  const [wantPlaces, setWantPlaces] = useState<WantToGoPlace[]>(SAMPLE_WANT_TO_GO)
  const [visitedPlaces, setVisitedPlaces] = useState<VisitedPlace[]>(() => SAMPLE_VISITED.map((place) => ({ ...place })))
  const [wantHasMore, setWantHasMore] = useState(true)
  const [editingRatingId, setEditingRatingId] = useState<string | null>(null)
  const [draftRating, setDraftRating] = useState(0)
  const [showError, setShowError] = useState(false)
  const [errorMessage, setErrorMessage] = useState(PERSISTENCE_ERROR_MESSAGE)

  const isExpired = viewState === 'expired-session'
  const isLoading = viewState === 'loading'

  useEffect(() => {
    const previousTitle = document.title
    document.title = 'My places — AI Travel Planner'
    return () => {
      document.title = previousTitle
    }
  }, [])

  function applyViewState(nextState: PlacesViewState) {
    setViewState(nextState)
    setShowError(nextState === 'persistence-error')
    setErrorMessage(PERSISTENCE_ERROR_MESSAGE)
    setEditingRatingId(nextState === 'persistence-error' && activeTab === 'visited' ? SAMPLE_VISITED[0].id : null)
    setDraftRating(nextState === 'persistence-error' && activeTab === 'visited' ? 4 : 0)
    setWantHasMore(nextState !== 'empty')

    if (nextState === 'empty') {
      setWantPlaces([])
      setVisitedPlaces([])
    } else {
      setWantPlaces([...SAMPLE_WANT_TO_GO])
      setVisitedPlaces(SAMPLE_VISITED.map((place) => ({ ...place })))
    }
  }

  function selectTab(tab: CollectionTab) {
    setActiveTab(tab)
    if (tab === 'visited' && viewState === 'persistence-error' && visitedPlaces.length > 0) {
      setEditingRatingId(visitedPlaces[0].id)
      setDraftRating(4)
    }
  }

  function removeWantPlace(placeId: string) {
    if (viewState === 'persistence-error') {
      setShowError(true)
      return
    }
    setWantPlaces((places) => places.filter((place) => place.id !== placeId))
  }

  function loadMoreWantPlaces() {
    setWantPlaces((places) => places.some((place) => place.id === NEXT_WANT_TO_GO.id)
      ? places
      : [...places, NEXT_WANT_TO_GO])
    setWantHasMore(false)
  }

  function beginRatingEdit(place: VisitedPlace) {
    setEditingRatingId(place.id)
    setDraftRating(place.rating ?? 5)
  }

  function saveRating(placeId: string) {
    if (viewState === 'persistence-error') {
      setErrorMessage('A temporary service error occurred. Your unsaved rating has been retained.')
      setShowError(true)
      return
    }

    if (draftRating < 1 || draftRating > 5) return
    setVisitedPlaces((places) => places.map((place) => (
      place.id === placeId ? { ...place, rating: draftRating } : place
    )))
    setEditingRatingId(null)
  }

  function cancelRatingEdit() {
    setEditingRatingId(null)
    setDraftRating(0)
  }

  function retryPersistence() {
    applyViewState('normal')
  }

  return (
    <div className="profile-shell">
      <header className="profile-header">
        <div className="profile-header-inner">
          <div className="profile-header-top">
            <Link className="profile-brand" to="/my-places" aria-label="AI Travel Planner My places">
              <span className="profile-brand-mark" aria-hidden="true">✦</span>
              <span className="profile-brand-name">AI Travel Planner</span>
            </Link>
            <div className="profile-header-tools">
              <span className="profile-locale">VND · HCMC (UTC+7)</span>
              <SignOutButton />
              <label className="profile-variant">
                <span>State:</span>
                <select
                  value={viewState}
                  onChange={(event) => {
                    const selected = VIEW_STATES.find((state) => state.value === event.target.value)
                    if (selected) applyViewState(selected.value)
                  }}
                  aria-label="My places prototype state"
                >
                  {VIEW_STATES.map((state) => (
                    <option key={state.value} value={state.value}>{state.label}</option>
                  ))}
                </select>
              </label>
            </div>
          </div>
          <nav className="profile-navigation" aria-label="Signed-in navigation">
            <span className="profile-nav-placeholder" title="Places browsing is not included in this prototype">Places</span>
            <Link className="profile-nav-item" to="/profile">Profile</Link>
            <Link className="profile-nav-item profile-nav-item-active" to="/my-places" aria-current="page">My places</Link>
          </nav>
        </div>
      </header>

      <main className="places-workspace">
        <header className="places-page-heading">
          <h1>My places</h1>
          <p>
            Your personal saved wishlist and visited check-ins in Ho Chi Minh City. Saving or checking in does not create or publish an itinerary plan.
          </p>
        </header>

        {isExpired ? (
          <section className="profile-expired" role="alert" aria-labelledby="places-expired-title">
            <div className="profile-expired-copy">
              <span className="profile-expired-icon" aria-hidden="true">!</span>
              <div>
                <h2 id="places-expired-title">Session expired</h2>
                <p>
                  Sign in again to view your saved places, check-ins, and personal ratings. Public Places browsing remains available.
                </p>
              </div>
            </div>
            <div className="profile-actions">
              <Link className="profile-button profile-button-primary" to="/sign-in">Sign in</Link>
              <Link className="profile-button profile-button-secondary" to="/sign-in">Browse public Places</Link>
            </div>
          </section>
        ) : (
          <div className="places-collections">
            {showError && (
              <div className="places-error-banner" role="alert">
                <div>
                  <strong>Could not update collection</strong>
                  <p>{errorMessage}</p>
                </div>
                <button className="profile-button profile-button-primary" type="button" onClick={retryPersistence}>
                  Retry
                </button>
              </div>
            )}

            <div className="places-tabs-row">
              <div className="places-tabs" role="tablist" aria-label="My places collections">
                <button
                  id="tab-want-to-go"
                  className={`places-tab${activeTab === 'want' ? ' places-tab-active' : ''}`}
                  role="tab"
                  type="button"
                  aria-selected={activeTab === 'want'}
                  aria-controls="panel-want-to-go"
                  onClick={() => selectTab('want')}
                >
                  Want to go (<span className="tabular-nums">{wantPlaces.length}</span>)
                </button>
                <button
                  id="tab-visited"
                  className={`places-tab${activeTab === 'visited' ? ' places-tab-active' : ''}`}
                  role="tab"
                  type="button"
                  aria-selected={activeTab === 'visited'}
                  aria-controls="panel-visited"
                  onClick={() => selectTab('visited')}
                >
                  Visited (<span className="tabular-nums">{visitedPlaces.length}</span>)
                </button>
              </div>
              <span className="places-cursor-hint">Cursor batch: default 20 · max 50</span>
            </div>

            {activeTab === 'want' ? (
              <section id="panel-want-to-go" className="places-tab-panel" role="tabpanel" aria-labelledby="tab-want-to-go">
                {isLoading ? (
                  <SkeletonGrid />
                ) : wantPlaces.length === 0 ? (
                  <EmptyCollection
                    title="No saved places yet"
                    description="Save places you want to visit while browsing the public catalog."
                  />
                ) : (
                  <>
                    <div className="places-card-grid">
                      {wantPlaces.map((place) => (
                        <article className="place-card" key={place.id}>
                          <div>
                            <h2>{place.name}</h2>
                            {place.englishName && <p className="place-card-subtitle">{place.englishName}</p>}
                            <p className="place-card-meta">{place.category} · {place.district}</p>
                            <p className="place-card-date">Saved on {place.savedDate}</p>
                          </div>
                          <footer className="place-card-footer">
                            <UnavailableAction label="View details" />
                            <button
                              className="profile-button profile-button-secondary"
                              type="button"
                              onClick={() => removeWantPlace(place.id)}
                            >
                              Remove
                            </button>
                          </footer>
                        </article>
                      ))}
                    </div>
                    <div className="places-list-footer">
                      <span>Showing {wantPlaces.length} saved places (cursor batch size 20)</span>
                      {wantHasMore ? (
                        <button className="profile-button profile-button-secondary" type="button" onClick={loadMoreWantPlaces}>
                          Load more
                        </button>
                      ) : (
                        <span>End of saved list</span>
                      )}
                    </div>
                  </>
                )}
              </section>
            ) : (
              <section id="panel-visited" className="places-tab-panel" role="tabpanel" aria-labelledby="tab-visited">
                {isLoading ? (
                  <SkeletonGrid />
                ) : visitedPlaces.length === 0 ? (
                  <EmptyCollection
                    title="No visited places yet"
                    description="Check in on any public place detail page to record your visit and unlock a 1–5 star personal rating."
                  />
                ) : (
                  <div className="visited-layout">
                    <div className="visited-column">
                      {visitedPlaces.map((place) => (
                        <VisitedPlaceCard
                          key={place.id}
                          place={place}
                          isEditing={editingRatingId === place.id}
                          draftRating={draftRating}
                          onEdit={() => beginRatingEdit(place)}
                          onChooseRating={setDraftRating}
                          onSave={() => saveRating(place.id)}
                          onCancel={cancelRatingEdit}
                        />
                      ))}
                      <div className="places-list-footer">
                        <span>Showing {visitedPlaces.length} visited places (cursor batch size 20)</span>
                        <span>End of visited list</span>
                      </div>
                    </div>
                    <VisitedMapPlaceholder places={visitedPlaces} />
                  </div>
                )}
              </section>
            )}
          </div>
        )}
      </main>
    </div>
  )
}

function UnavailableAction({ label }: { label: string }) {
  return (
    <button
      className="profile-button profile-button-primary"
      type="button"
      disabled
      title="Place details are not included in this prototype"
    >
      {label}
    </button>
  )
}

function EmptyCollection({ title, description }: { title: string; description: string }) {
  return (
    <div className="places-empty">
      <span className="places-empty-icon" aria-hidden="true">○</span>
      <h2>{title}</h2>
      <p>{description}</p>
      <UnavailableAction label="Browse public Places" />
    </div>
  )
}

function SkeletonGrid() {
  return (
    <div className="places-card-grid" aria-label="Loading places" aria-busy="true">
      {[0, 1, 2].map((skeleton) => (
        <div className="place-card place-skeleton" key={skeleton}>
          <span />
          <span />
          <span />
          <span />
        </div>
      ))}
    </div>
  )
}

type VisitedPlaceCardProps = {
  place: VisitedPlace
  isEditing: boolean
  draftRating: number
  onEdit: () => void
  onChooseRating: (rating: number) => void
  onSave: () => void
  onCancel: () => void
}

function VisitedPlaceCard({
  place,
  isEditing,
  draftRating,
  onEdit,
  onChooseRating,
  onSave,
  onCancel,
}: VisitedPlaceCardProps) {
  return (
    <article className="visited-card">
      <div className="visited-card-heading">
        <div className="visited-place-title">
          <span className="visited-marker" aria-hidden="true">{place.marker}</span>
          <div>
            <h2>{place.name}</h2>
            {place.englishName && <p className="place-card-subtitle">{place.englishName}</p>}
            <p className="place-card-meta">{place.category} · {place.district}</p>
          </div>
        </div>
        <PlaceRating rating={place.rating} />
      </div>

      <dl className="visited-dates">
        <div>
          <dt>First check-in</dt>
          <dd>{place.firstCheckIn}</dd>
        </div>
        <div>
          <dt>Latest check-in</dt>
          <dd>{place.latestCheckIn}</dd>
        </div>
      </dl>

      {isEditing && (
        <div className="rating-editor">
          <p>Select personal rating (1–5 stars, no text review):</p>
          <div className="rating-options" role="group" aria-label="Choose 1 to 5 stars">
            {[1, 2, 3, 4, 5].map((rating) => (
              <button
                className={`rating-option${draftRating >= rating ? ' rating-option-selected' : ''}`}
                type="button"
                key={rating}
                aria-label={`${rating} ${rating === 1 ? 'star' : 'stars'}`}
                aria-pressed={draftRating === rating}
                onClick={() => onChooseRating(rating)}
              >
                {rating}
              </button>
            ))}
          </div>
          <div className="profile-actions">
            <button className="profile-button profile-button-primary" type="button" onClick={onSave}>Save rating</button>
            <button className="profile-button profile-button-secondary" type="button" onClick={onCancel}>Cancel</button>
          </div>
        </div>
      )}

      <footer className="place-card-footer">
        <UnavailableAction label="View details" />
        <button className="profile-button profile-button-secondary" type="button" onClick={onEdit}>
          {place.rating === null ? 'Rate' : 'Edit rating'}
        </button>
      </footer>
    </article>
  )
}

function PlaceRating({ rating }: { rating: number | null }) {
  if (rating === null) {
    return <span className="place-rating-unrated">Not rated yet</span>
  }

  return (
    <span className="place-rating" aria-label={`Rated ${rating} out of 5 stars`}>
      <span aria-hidden="true">{'★'.repeat(rating)}{'☆'.repeat(5 - rating)}</span>
      <span>{rating}/5</span>
    </span>
  )
}

function VisitedMapPlaceholder({ places }: { places: VisitedPlace[] }) {
  return (
    <aside className="visited-map" aria-label="Visited places map placeholder">
      <div className="visited-map-heading">
        <h2>Visited places map</h2>
        <span>Placeholder</span>
      </div>
      <div className="visited-map-placeholder">
        <span className="places-empty-icon" aria-hidden="true">⌖</span>
        <strong>Map adapter placeholder</strong>
        <p>
          Live tiles are not loaded in this prototype. When connected to OpenStreetMap, © OpenStreetMap contributors attribution will be displayed here. No GPS tracking or route generation.
        </p>
      </div>
      <div className="visited-map-markers">
        <h3>Matching place markers</h3>
        {places.map((place) => (
          <div className="visited-map-marker" key={place.id}>
            <span className="visited-marker" aria-hidden="true">{place.marker}</span>
            <span className="visited-map-name">{place.name}</span>
            <span className="visited-map-coordinates">{place.coordinates}</span>
          </div>
        ))}
      </div>
    </aside>
  )
}
