import { useEffect, useState } from 'react'
import { Link, useLocation, useParams } from 'react-router-dom'
import { getPlaceDetail, PlaceApiError, type PlaceDetail, type PlacePhoto } from '../apis/places'
import { addWantToGo } from '../apis/member'
import { getApiErrorMessage } from '../apis/errors'
import { useAuth } from '../contexts/useAuth'
import { PlacesHeader } from '../components/PlacesHeader'
import './places.css'

const WEEKDAYS = [
  ['mon', 'Monday'],
  ['tue', 'Tuesday'],
  ['wed', 'Wednesday'],
  ['thu', 'Thursday'],
  ['fri', 'Friday'],
  ['sat', 'Saturday'],
  ['sun', 'Sunday'],
] as const

type DetailFailure = {
  title: string
  message: string
}

export function PlaceDetailPage() {
  const { placeId = '' } = useParams()
  const location = useLocation()
  const returnTo = isPlacesReturnPath(location.state)
    ? location.state.returnTo
    : '/places'
  const [result, setResult] = useState<{
    key: string
    place: PlaceDetail | null
    error: DetailFailure | null
  } | null>(null)
  const [retry, setRetry] = useState(0)
  const { status: authStatus } = useAuth()
  const [wishlistState, setWishlistState] = useState<{
    placeId: string
    status: 'idle' | 'saving' | 'saved' | 'error'
    message: string
  }>({ placeId: '', status: 'idle', message: '' })
  const requestKey = JSON.stringify([placeId, retry])
  const currentResult = result?.key === requestKey ? result : null
  const place = currentResult?.place ?? null
  const error = currentResult?.error ?? null

  useEffect(() => {
    const controller = new AbortController()
    getPlaceDetail(placeId, controller.signal)
      .then((data) => setResult({ key: requestKey, place: data, error: null }))
      .catch((cause: unknown) => {
        if (isAbortError(cause)) return
        setResult({ key: requestKey, place: null, error: toDetailFailure(cause) })
      })
    return () => controller.abort()
  }, [placeId, requestKey])

  return (
    <div className="places-app-shell">
      <PlacesHeader isDetail />

      <main className="place-detail-main">
        <Link className="place-back-link" to={returnTo}>
          <span className="material-symbols-outlined" aria-hidden="true">arrow_back</span>
          Back to Places
        </Link>

        {error ? (
          <section className="detail-state-card" role="alert">
            <span className="material-symbols-outlined detail-state-icon" aria-hidden="true">
              {error.title === 'Place not found' ? 'location_off' : 'cloud_off'}
            </span>
            <h1>{error.title}</h1>
            <p>{error.message}</p>
            {error.title !== 'Place not found' && (
              <button
                className="state-primary-button"
                type="button"
                onClick={() => setRetry((current) => current + 1)}
              >
                <span className="material-symbols-outlined" aria-hidden="true">refresh</span>
                Retry
              </button>
            )}
          </section>
        ) : !place ? (
          <div className="detail-loading" aria-busy="true">
            <span className="material-symbols-outlined" aria-hidden="true">progress_activity</span>
            Loading place details…
          </div>
        ) : (
          <article className="place-detail">
            <div className="place-detail-sheet">
            <section className="detail-hero" aria-labelledby="detail-place-title">
              <PhotoGallery photos={place.photos} placeName={place.name} />
              <div className="detail-hero-shade" />
              <div className="detail-hero-content">
                <p className="detail-eyebrow">{place.categoryLabel} <span>·</span> {place.district}</p>
                <h1 id="detail-place-title">{place.name}</h1>
                {place.nameEn && <p className="detail-english-name">{place.nameEn}</p>}
                <p className="detail-hero-address">
                  <span className="material-symbols-outlined" aria-hidden="true">location_on</span>
                  {place.address}
                </p>
              </div>
              <span className={`planning-badge detail-hero-badge${place.planningEligibility.eligible ? ' is-ready' : ' is-incomplete'}`}>
                <span className="material-symbols-outlined" aria-hidden="true">
                  {place.planningEligibility.eligible ? 'check_circle' : 'info'}
                </span>
                {place.planningEligibility.eligible ? 'Ready for planning' : 'Browsable, not ready'}
              </span>
            </section>

            <div className="detail-layout">
              <div className="detail-main-column">
                <section className="detail-panel detail-overview">
                  <div className="detail-section-heading">
                    <span className="material-symbols-outlined" aria-hidden="true">info</span>
                    <h2>Overview</h2>
                  </div>
                  <p className="detail-description">{place.description}</p>
                  <div className="detail-quick-facts" style={{ marginBottom: '12px' }}>
                    {authStatus === 'authenticated' ? (
                      <button
                        className="state-primary-button"
                        type="button"
                        disabled={wishlistState.placeId === place.id && (wishlistState.status === 'saving' || wishlistState.status === 'saved')}
                        onClick={() => {
                          setWishlistState({ placeId: place.id, status: 'saving', message: '' })
                          void addWantToGo(place.id)
                            .then(() => setWishlistState({ placeId: place.id, status: 'saved', message: 'Saved to My places (Want to go).' }))
                            .catch((cause: unknown) => setWishlistState({ placeId: place.id, status: 'error', message: getApiErrorMessage(cause, 'Could not save this place.') }))
                        }}
                      >
                        <span className="material-symbols-outlined" aria-hidden="true">
                          {wishlistState.placeId === place.id && wishlistState.status === 'saved' ? 'bookmark_added' : 'bookmark_add'}
                        </span>
                        {wishlistState.placeId === place.id && wishlistState.status === 'saving'
                          ? 'Saving…'
                          : wishlistState.placeId === place.id && wishlistState.status === 'saved'
                            ? 'Saved to My places'
                            : 'Save to My places'}
                      </button>
                    ) : (
                      <Link className="state-primary-button" to="/sign-in" state={{ from: location }}>
                        <span className="material-symbols-outlined" aria-hidden="true">bookmark_add</span>
                        Sign in to save place
                      </Link>
                    )}
                    {wishlistState.placeId === place.id && wishlistState.message && (
                      <span
                        role={wishlistState.status === 'error' ? 'alert' : 'status'}
                        style={{ alignSelf: 'center', fontSize: '0.9rem' }}
                      >
                        {wishlistState.message}{' '}
                        {wishlistState.status === 'saved' && (
                          <Link to="/my-places">View My places</Link>
                        )}
                      </span>
                    )}
                  </div>
                  <div className="detail-quick-facts">
                    <QuickFact icon="category" label="Category" value={place.categoryLabel} />
                    <QuickFact icon="schedule" label="Typical visit" value={formatDuration(place.typicalDurationMin)} />
                    <QuickFact icon="payments" label="Price level" value={formatPriceLevel(place.priceLevel)} />
                    <QuickFact icon="explore" label="Setting" value={formatSetting(place.indoorOutdoor)} />
                  </div>
                  {!place.planningEligibility.eligible && (
                    <div className="detail-planning-note">
                      <span className="material-symbols-outlined" aria-hidden="true">info</span>
                      <div>
                        <strong>This place is still available to browse.</strong>
                        <p>Some planning details are unavailable: {place.planningEligibility.reasons.map(humanizeReason).join(', ')}.</p>
                      </div>
                    </div>
                  )}
                </section>

                <section className="detail-panel">
                  <div className="detail-section-heading">
                    <span className="material-symbols-outlined" aria-hidden="true">schedule</span>
                    <div>
                      <h2>Opening hours</h2>
                      <p>Ho Chi Minh City local time (UTC+7)</p>
                    </div>
                  </div>
                  {place.openingHours ? (
                    <>
                      <dl className="detail-hours-list">
                        {getHoursRows(place.openingHours).map(([day, periods]) => (
                          <div key={day}>
                            <dt>{dayLabel(day)}</dt>
                            <dd>{periods === null
                              ? 'Not provided'
                              : periods.length
                                ? periods.map((period) => `${period.opensAt}–${period.closesAt}`).join(', ')
                                : 'Closed'}
                            </dd>
                          </div>
                        ))}
                      </dl>
                      {place.openingHoursNote && (
                        <p className="detail-note">
                          <span className="material-symbols-outlined" aria-hidden="true">info</span>
                          {place.openingHoursNote}
                        </p>
                      )}
                    </>
                  ) : (
                    <div className="detail-unavailable">
                      <span className="material-symbols-outlined" aria-hidden="true">event_busy</span>
                      Opening hours are not available.
                    </div>
                  )}
                </section>

                <section className="detail-panel">
                  <div className="detail-section-heading">
                    <span className="material-symbols-outlined" aria-hidden="true">restaurant_menu</span>
                    <div>
                      <h2>Menu &amp; tickets</h2>
                      <p>Prices are shown in Vietnamese dong (VND)</p>
                    </div>
                  </div>
                  {place.menuItems.length > 0 ? (
                    <div className="detail-menu-table-wrap">
                      <table className="detail-menu-table">
                        <thead>
                          <tr><th scope="col">Item</th><th scope="col">Type</th><th scope="col">Price</th></tr>
                        </thead>
                        <tbody>
                          {place.menuItems.map((item) => (
                            <tr key={item.id}>
                              <td>{item.name}</td>
                              <td><span className="detail-menu-kind">{item.kind}</span></td>
                              <td>{formatVnd(item.priceVnd)}</td>
                            </tr>
                          ))}
                        </tbody>
                      </table>
                    </div>
                  ) : (
                    <div className="detail-unavailable">
                      <span className="material-symbols-outlined" aria-hidden="true">receipt_long</span>
                      Menu and ticket prices are not available.
                    </div>
                  )}
                </section>

                {place.photos.length > 1 && (
                  <section className="detail-panel detail-gallery-panel">
                    <div className="detail-section-heading">
                      <span className="material-symbols-outlined" aria-hidden="true">photo_library</span>
                      <div>
                        <h2>Photos</h2>
                        <p>Licensed images with source attribution</p>
                      </div>
                    </div>
                    <div className="detail-photo-grid">
                      {place.photos.map((photo) => (
                        <figure key={`${photo.url}-${photo.displayOrder}`}>
                          <img src={photo.url} alt={photo.altText} loading="lazy" />
                          <figcaption>{photo.attribution} · {photo.license}</figcaption>
                        </figure>
                      ))}
                    </div>
                  </section>
                )}
              </div>

              <aside className="detail-sidebar" aria-label="Place information">
                <section className="detail-summary-panel">
                  <h2>At a glance</h2>
                  <SummaryRow icon="confirmation_number" label="Admission">
                    {formatAdmissionPrice(place.ticketPriceVnd)}
                  </SummaryRow>
                  <SummaryRow icon="payments" label="Price level">
                    {formatPriceLevel(place.priceLevel)}
                  </SummaryRow>
                  <SummaryRow icon="schedule" label="Typical duration">
                    {formatDuration(place.typicalDurationMin)}
                  </SummaryRow>
                  <SummaryRow icon="location_city" label="District">{place.district}</SummaryRow>
                </section>

                <section className="detail-summary-panel detail-location-panel">
                  <div className="detail-section-heading">
                    <span className="material-symbols-outlined" aria-hidden="true">location_on</span>
                    <h2>Location</h2>
                  </div>
                  <p className="detail-address">{place.address}</p>
                  <p className="detail-coordinates">
                    {place.coordinates.latitude}, {place.coordinates.longitude}
                    <span>{place.coordinates.precision === 'poi' ? 'Point location' : 'Street-level location'}</span>
                  </p>
                  <a
                    className="detail-map-link"
                    href={`https://www.google.com/maps?q=${place.coordinates.latitude},${place.coordinates.longitude}`}
                    target="_blank"
                    rel="noreferrer noopener"
                  >
                    View on map
                    <span className="material-symbols-outlined" aria-hidden="true">open_in_new</span>
                  </a>
                </section>

                {place.interests.length > 0 && (
                  <section className="detail-summary-panel">
                    <div className="detail-section-heading">
                      <span className="material-symbols-outlined" aria-hidden="true">interests</span>
                      <h2>Interests</h2>
                    </div>
                    <div className="detail-interest-list">
                      {place.interests.map((interest) => <span key={interest}>{interest}</span>)}
                    </div>
                  </section>
                )}

                <section className="detail-summary-panel">
                  <div className="detail-section-heading">
                    <span className="material-symbols-outlined" aria-hidden="true">verified</span>
                    <h2>Sources</h2>
                  </div>
                  {place.sources.length > 0 ? (
                    <ul className="detail-source-list">
                      {place.sources.map((source) => (
                        <li key={source.url}>
                          <a href={source.url} target="_blank" rel="noreferrer noopener">
                            {formatSourceHost(source.url)}
                            <span className="material-symbols-outlined" aria-hidden="true">open_in_new</span>
                          </a>
                          <span>{source.covers.join(', ')}</span>
                        </li>
                      ))}
                    </ul>
                  ) : (
                    <p className="detail-muted">Source links are not available.</p>
                  )}
                </section>
              </aside>
            </div>
            </div>
          </article>
        )}
      </main>
    </div>
  )
}

function PhotoGallery({ photos, placeName }: { photos: PlacePhoto[]; placeName: string }) {
  const leadPhoto = photos[0]
  if (!leadPhoto) {
    return (
      <div className="detail-hero-placeholder">
        <span className="material-symbols-outlined" aria-hidden="true">photo_camera</span>
        <span>No licensed venue photo supplied</span>
      </div>
    )
  }

  return (
    <div className="detail-hero-photo">
      <img src={leadPhoto.url} alt={leadPhoto.altText || placeName} />
      {leadPhoto.attribution && (
        <span className="detail-photo-attribution">
          Photo: {leadPhoto.attribution} · {leadPhoto.license}
        </span>
      )}
    </div>
  )
}

function QuickFact({ icon, label, value }: { icon: string; label: string; value: string }) {
  return (
    <div className="detail-quick-fact">
      <span className="material-symbols-outlined" aria-hidden="true">{icon}</span>
      <div><span>{label}</span><strong>{value}</strong></div>
    </div>
  )
}

function SummaryRow({ icon, label, children }: { icon: string; label: string; children: string }) {
  return (
    <div className="detail-summary-row">
      <span className="material-symbols-outlined" aria-hidden="true">{icon}</span>
      <div><span>{label}</span><strong>{children}</strong></div>
    </div>
  )
}

function getHoursRows(hours: NonNullable<PlaceDetail['openingHours']>) {
  const knownDays = WEEKDAYS.map(([key]) => key)
  const additionalDays = Object.keys(hours).filter((day) => !knownDays.includes(day as typeof knownDays[number]))
  return [...WEEKDAYS.map(([key]) => key), ...additionalDays]
    .map((day) => [day, Object.prototype.hasOwnProperty.call(hours, day) ? hours[day] : null] as const)
}

function isPlacesReturnPath(value: unknown): value is { returnTo: string } {
  if (typeof value !== 'object' || value === null || !('returnTo' in value)) return false
  return typeof value.returnTo === 'string' && /^\/places(?:\?|$)/.test(value.returnTo)
}

function isAbortError(error: unknown) {
  return error instanceof DOMException && error.name === 'AbortError'
}

function toDetailFailure(error: unknown): DetailFailure {
  if (error instanceof PlaceApiError && error.status === 404) {
    return {
      title: 'Place not found',
      message: 'This place is not available in the public catalog.',
    }
  }
  if (error instanceof PlaceApiError && error.status === 503) {
    return {
      title: 'Catalog service unavailable',
      message: 'Place details could not be reached right now. Please try again in a moment.',
    }
  }
  return {
    title: 'Unable to load place details',
    message: error instanceof Error
      ? error.message
      : 'An unexpected error prevented this place from loading. Please try again.',
  }
}

function formatPriceLevel(level: number | null) {
  if (level === null) return 'Unavailable'
  return `${'$'.repeat(level)} · ${({ 1: 'Budget', 2: 'Moderate', 3: 'Upscale', 4: 'Premium' } as Record<number, string>)[level] ?? `Level ${level}`}`
}

function formatDuration(minutes: number | null) {
  if (minutes === null) return 'Not available'
  if (minutes < 60) return `${minutes} min`
  const hours = Math.floor(minutes / 60)
  const remainder = minutes % 60
  return remainder ? `${hours} hr ${remainder} min` : `${hours} hr`
}

function formatSetting(setting: string | null) {
  if (setting === null) return 'Not specified'
  return setting.replace(/-/g, ' ').replace(/\b\w/g, (letter) => letter.toUpperCase())
}

function formatAdmissionPrice(price: number | null) {
  if (price === null) return 'Not available'
  return price === 0 ? 'Free entry' : formatVnd(price)
}

function formatVnd(price: number) {
  return `${price.toLocaleString('vi-VN')} VND`
}

function formatSourceHost(url: string) {
  try {
    return new URL(url).hostname.replace(/^www\./, '')
  } catch {
    return url
  }
}

function humanizeReason(reason: string) {
  const labels: Record<string, string> = {
    'missing-opening-hours': 'weekly opening hours are missing',
    'invalid-opening-hours': 'opening hours could not be verified',
    'missing-ticket-price': 'admission price is unavailable',
    'invalid-ticket-price': 'admission price is invalid',
    'missing-required-data': 'required venue details are missing',
    'missing-menu': 'menu/ticket pricing is unavailable',
    'invalid-menu': 'menu/ticket pricing could not be verified',
    'planning-restricted': 'automated planning is restricted',
  }
  return labels[reason] ?? reason
}

function dayLabel(day: string) {
  return WEEKDAYS.find(([key]) => key === day)?.[1] ?? day
}
