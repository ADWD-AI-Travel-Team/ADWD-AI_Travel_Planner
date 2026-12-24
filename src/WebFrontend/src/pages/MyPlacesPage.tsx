import { useEffect, useState } from 'react'
import { Link } from 'react-router-dom'
import { SignOutButton } from '../components/SignOutButton'
import { useVisitedPlaces } from '../hooks/useVisitedPlaces'
import { useWantToGo } from '../hooks/useWantToGo'

type CollectionTab = 'want' | 'visited'

type WantToGoCard = {
  id: string
  name: string
  category: string
  district: string
  savedDate: string
}

type VisitedPlaceCardData = {
  id: string
  marker: number
  name: string
  category: string
  district: string
  coordinates: string
  firstCheckIn: string
  latestCheckIn: string
  rating: number | null
}

function formatDate(value: string) {
  return new Date(value).toLocaleDateString()
}

function formatDateTime(value: string) {
  return new Date(value).toLocaleString()
}

export function MyPlacesPage() {
  const wantToGo = useWantToGo()
  const visited = useVisitedPlaces()
  const [activeTab, setActiveTab] = useState<CollectionTab>('want')
  const [editingRatingId, setEditingRatingId] = useState<string | null>(null)
  const [draftRating, setDraftRating] = useState(0)

  const wantPlaces: WantToGoCard[] = wantToGo.page.items.map((place) => ({
    id: place.placeId,
    name: place.name,
    category: place.category,
    district: place.district,
    savedDate: formatDate(place.savedAt),
  }))
  const visitedPlaces: VisitedPlaceCardData[] = visited.page.items.map((place, index) => ({
    id: place.placeId,
    marker: index + 1,
    name: place.name,
    category: place.category,
    district: place.district,
    coordinates: `${place.latitude.toFixed(4)}, ${place.longitude.toFixed(4)}`,
    firstCheckIn: formatDateTime(place.firstCheckedInAt),
    latestCheckIn: formatDateTime(place.lastCheckedInAt),
    rating: place.review?.rating ?? null,
  }))

  const isLoading = activeTab === 'want' ? wantToGo.isLoading : visited.isLoading
  const error = activeTab === 'want' ? wantToGo.error : visited.error
  const pageError = activeTab === 'want' ? wantToGo.refresh : visited.refresh
  const totalCount = activeTab === 'want' ? wantToGo.page.totalCount : visited.page.totalCount
  const hasNextPage = activeTab === 'want' ? wantToGo.page.hasNextPage : visited.page.hasNextPage
  const isLoadingMore = activeTab === 'want' ? wantToGo.isLoadingMore : visited.isLoadingMore

  useEffect(() => {
    const previousTitle = document.title
    document.title = 'My places — AI Travel Planner'
    return () => {
      document.title = previousTitle
    }
  }, [])

  async function saveRating(placeId: string) {
    if (draftRating < 1 || draftRating > 5) return
    if (await visited.saveReview(placeId, draftRating)) {
      setEditingRatingId(null)
      setDraftRating(0)
    }
  }

  function cancelRatingEdit() {
    setEditingRatingId(null)
    setDraftRating(0)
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
            </div>
          </div>
          <nav className="profile-navigation" aria-label="Signed-in navigation">
            <Link className="profile-nav-item" to="/places">Places</Link>
            <Link className="profile-nav-item" to="/profile">Profile</Link>
            <Link className="profile-nav-item profile-nav-item-active" to="/my-places" aria-current="page">My places</Link>
            <Link className="profile-nav-item" to="/feed">Moments</Link>
            <Link className="profile-nav-item" to="/companions">Companions</Link>
            <Link className="profile-nav-item" to="/promotions">Promotions</Link>
            <Link className="profile-nav-item" to="/groups">Groups</Link>
            <Link className="profile-nav-item" to="/plan">Plan a trip</Link>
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

        <div className="places-collections">
          {error && (
            <div className="places-error-banner" role="alert">
              <div>
                <strong>Could not load or update this collection</strong>
                <p>{error}</p>
              </div>
              <button
                className="profile-button profile-button-primary"
                type="button"
                onClick={() => void pageError()}
                disabled={isLoading}
              >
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
                onClick={() => setActiveTab('want')}
              >
                Want to go (<span className="tabular-nums">{wantToGo.page.totalCount}</span>)
              </button>
              <button
                id="tab-visited"
                className={`places-tab${activeTab === 'visited' ? ' places-tab-active' : ''}`}
                role="tab"
                type="button"
                aria-selected={activeTab === 'visited'}
                aria-controls="panel-visited"
                onClick={() => setActiveTab('visited')}
              >
                Visited (<span className="tabular-nums">{visited.page.totalCount}</span>)
              </button>
            </div>
            <span className="places-cursor-hint">Page size: 20 · maximum 50</span>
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
                          <p className="place-card-meta">{place.category} · {place.district}</p>
                          <p className="place-card-date">Saved on {place.savedDate}</p>
                        </div>
                        <footer className="place-card-footer">
                          <UnavailableAction label="View details" />
                          <button
                            className="profile-button profile-button-secondary"
                            type="button"
                            onClick={() => void wantToGo.remove(place.id)}
                            disabled={wantToGo.pendingPlaceId === place.id}
                          >
                            {wantToGo.pendingPlaceId === place.id ? 'Removing…' : 'Remove'}
                          </button>
                        </footer>
                      </article>
                    ))}
                  </div>
                  <div className="places-list-footer">
                    <span>Showing {wantPlaces.length} of {totalCount} saved places</span>
                    {hasNextPage ? (
                      <button
                        className="profile-button profile-button-secondary"
                        type="button"
                        onClick={() => void wantToGo.loadMore()}
                        disabled={isLoadingMore}
                      >
                        {isLoadingMore ? 'Loading…' : 'Load more'}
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
                  description="Check in on a public place to record your visit and add a personal rating."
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
                        isSaving={visited.pendingReviewPlaceId === place.id}
                        onEdit={() => {
                          setEditingRatingId(place.id)
                          setDraftRating(place.rating ?? 5)
                        }}
                        onChooseRating={setDraftRating}
                        onSave={() => void saveRating(place.id)}
                        onCancel={cancelRatingEdit}
                      />
                    ))}
                    <div className="places-list-footer">
                      <span>Showing {visitedPlaces.length} of {totalCount} visited places</span>
                      {hasNextPage ? (
                        <button
                          className="profile-button profile-button-secondary"
                          type="button"
                          onClick={() => void visited.loadMore()}
                          disabled={isLoadingMore}
                        >
                          {isLoadingMore ? 'Loading…' : 'Load more'}
                        </button>
                      ) : (
                        <span>End of visited list</span>
                      )}
                    </div>
                  </div>
                  <VisitedMapPlaceholder places={visitedPlaces} />
                </div>
              )}
            </section>
          )}
        </div>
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
  place: VisitedPlaceCardData
  isEditing: boolean
  draftRating: number
  isSaving: boolean
  onEdit: () => void
  onChooseRating: (rating: number) => void
  onSave: () => void
  onCancel: () => void
}

function VisitedPlaceCard({
  place,
  isEditing,
  draftRating,
  isSaving,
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
                disabled={isSaving}
              >
                {rating}
              </button>
            ))}
          </div>
          <div className="profile-actions">
            <button className="profile-button profile-button-primary" type="button" onClick={onSave} disabled={isSaving}>
              {isSaving ? 'Saving…' : 'Save rating'}
            </button>
            <button className="profile-button profile-button-secondary" type="button" onClick={onCancel} disabled={isSaving}>
              Cancel
            </button>
          </div>
        </div>
      )}

      <footer className="place-card-footer">
        <UnavailableAction label="View details" />
        <button className="profile-button profile-button-secondary" type="button" onClick={onEdit} disabled={isSaving}>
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

function VisitedMapPlaceholder({ places }: { places: VisitedPlaceCardData[] }) {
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
