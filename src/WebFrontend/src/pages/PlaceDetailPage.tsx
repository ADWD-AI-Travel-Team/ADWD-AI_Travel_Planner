import { useEffect, useState } from 'react'
import { Link, useParams } from 'react-router-dom'
import { getPlaceDetail, PlaceApiError, type PlaceDetail } from '../apis/places'
import './places.css'

export function PlaceDetailPage() {
  const { placeId = '' } = useParams()
  const [result, setResult] = useState<{
    key: string
    place: PlaceDetail | null
    error: string | null
  } | null>(null)
  const [retry, setRetry] = useState(0)
  const requestKey = JSON.stringify([placeId, retry])
  const currentResult = result?.key === requestKey ? result : null
  const place = currentResult?.place ?? null
  const error = currentResult?.error ?? null

  useEffect(() => {
    const controller = new AbortController()
    getPlaceDetail(placeId, controller.signal)
      .then((place) => setResult({ key: requestKey, place, error: null }))
      .catch((cause: unknown) => {
        if (cause instanceof DOMException && cause.name === 'AbortError') return
        const error = cause instanceof PlaceApiError && cause.status === 404
          ? 'This place is not available in the public catalog.'
          : cause instanceof PlaceApiError && cause.status === 503
            ? 'The place catalog is temporarily unavailable.'
            : 'Place details could not be loaded. Please try again.'
        setResult({ key: requestKey, place: null, error })
      })
    return () => controller.abort()
  }, [placeId, requestKey])

  return (
    <div className="public-places-shell">
      <header className="public-places-header">
        <Link className="public-places-brand" to="/places">
          <span className="public-places-brand-mark" aria-hidden="true">✦</span>
          <span>AI Travel Planner</span>
        </Link>
        <nav aria-label="Main navigation">
          <Link to="/places">Places</Link>
          <Link to="/sign-in">Sign in</Link>
        </nav>
      </header>

      <main className="public-places-main place-detail-main">
        <Link className="place-back-link" to="/places">← Back to Places</Link>
        {error ? (
          <div className="places-alert place-detail-alert" role="alert">
            <span>{error}</span>
            {error.includes('try again') && (
              <button type="button" onClick={() => setRetry((current) => current + 1)}>Retry</button>
            )}
          </div>
        ) : !place ? (
          <div className="place-detail-loading" aria-busy="true">Loading place details…</div>
        ) : (
          <article className="place-detail-card">
            <div className="place-detail-heading">
              <div>
                <p className="places-eyebrow">{place.categoryLabel} · {place.district}</p>
                <h1>{place.name}</h1>
                {place.nameEn && <p className="public-place-name-en">{place.nameEn}</p>}
              </div>
              <span className={`eligibility-pill${place.planningEligibility.eligible ? ' is-eligible' : ''}`}>
                {place.planningEligibility.eligible ? 'Planning ready' : 'Browse only'}
              </span>
            </div>

            <p className="place-detail-description">{place.description}</p>
            <dl className="place-facts">
              <div><dt>Address</dt><dd>{place.address}</dd></div>
              <div><dt>Ticket estimate</dt><dd>{formatPrice(place.ticketPriceVnd)}</dd></div>
              <div><dt>Price level</dt><dd>{place.priceLevel ?? 'Not available'}</dd></div>
              <div><dt>Typical duration</dt><dd>{place.typicalDurationMin ? `${place.typicalDurationMin} min` : 'Not available'}</dd></div>
              <div>
                <dt>Coordinates</dt>
                <dd>{place.coordinates.latitude}, {place.coordinates.longitude} ({place.coordinates.precision})</dd>
              </div>
            </dl>

            {!place.planningEligibility.eligible && (
              <section className="place-detail-section">
                <h2>Planning data</h2>
                <p className="place-detail-reasons">
                  This place is still available to browse. Planning requirements not met:
                  {' '}{place.planningEligibility.reasons.join(', ')}.
                </p>
              </section>
            )}

            <section className="place-detail-section">
              <h2>Opening hours <span>Ho Chi Minh City local time</span></h2>
              {place.openingHours ? (
                <dl className="opening-hours-list">
                  {Object.entries(place.openingHours).map(([day, periods]) => (
                    <div key={day}>
                      <dt>{dayLabel(day)}</dt>
                      <dd>{periods.length
                        ? periods.map((period) => `${period.opensAt}–${period.closesAt}`).join(', ')
                        : 'Closed'}
                      </dd>
                    </div>
                  ))}
                </dl>
              ) : (
                <p>Opening hours are not available.</p>
              )}
              {place.openingHoursNote && <p className="place-detail-note">{place.openingHoursNote}</p>}
            </section>

            <section className="place-detail-section">
              <h2>Menu and tickets</h2>
              {place.menuItems.length ? (
                <ul className="place-menu-list">
                  {place.menuItems.map((item) => (
                    <li key={item.id}>
                      <div><strong>{item.name}</strong><span>{item.kind}</span></div>
                      <b>{item.priceVnd.toLocaleString('vi-VN')} VND</b>
                    </li>
                  ))}
                </ul>
              ) : (
                <p>Menu and ticket information is not available.</p>
              )}
            </section>

            <section className="place-detail-section">
              <h2>Photos</h2>
              {place.photos.length ? (
                <div className="place-photo-grid">
                  {place.photos.map((photo) => (
                    <figure key={`${photo.url}-${photo.displayOrder}`}>
                      <img src={photo.url} alt={photo.altText} />
                      <figcaption>{photo.attribution} · {photo.license}</figcaption>
                    </figure>
                  ))}
                </div>
              ) : (
                <p>No licensed photos are available for this place yet.</p>
              )}
            </section>

            {place.interests.length > 0 && (
              <section className="place-detail-section">
                <h2>Interests</h2>
                <ul className="place-interest-list">
                  {place.interests.map((interest) => <li key={interest}>{interest}</li>)}
                </ul>
              </section>
            )}

            <section className="place-detail-section">
              <h2>Sources</h2>
              {place.sources.length ? (
                <ul className="place-sources-list">
                  {place.sources.map((source) => (
                    <li key={source.url}>
                      <a href={source.url} target="_blank" rel="noreferrer noopener">{source.url}</a>
                      <span>{source.covers.join(', ')}</span>
                    </li>
                  ))}
                </ul>
              ) : (
                <p>Source links are not available.</p>
              )}
            </section>
          </article>
        )}
      </main>
    </div>
  )
}

function formatPrice(price: number | null) {
  return price === null ? 'Not available' : `${price.toLocaleString('vi-VN')} VND`
}

function dayLabel(day: string) {
  return ({ mon: 'Monday', tue: 'Tuesday', wed: 'Wednesday', thu: 'Thursday', fri: 'Friday', sat: 'Saturday', sun: 'Sunday' } as Record<string, string>)[day] ?? day
}
