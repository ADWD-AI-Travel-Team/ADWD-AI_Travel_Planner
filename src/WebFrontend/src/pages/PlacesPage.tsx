import { useEffect, useMemo, useState, type FormEvent } from 'react'
import { Link } from 'react-router-dom'
import { getPlaceFilters, getPlaces, PlaceApiError, type PlaceFilters, type PlacesPage as PlacesPageData } from '../apis/places'
import './places.css'

const PAGE_SIZE = 10

export function PlacesPage() {
  const [filtersState, setFiltersState] = useState<{
    attempt: number
    data: PlaceFilters | null
    error: boolean
  } | null>(null)
  const [filtersRetry, setFiltersRetry] = useState(0)
  const [category, setCategory] = useState('')
  const [district, setDistrict] = useState('')
  const [priceLevel, setPriceLevel] = useState('')
  const [planningEligible, setPlanningEligible] = useState(false)
  const [visitStart, setVisitStart] = useState('')
  const [visitEnd, setVisitEnd] = useState('')
  const [visitWindow, setVisitWindow] = useState({ start: '', end: '' })
  const [page, setPage] = useState(1)
  const [placesState, setPlacesState] = useState<{
    query: string
    retry: number
    data: PlacesPageData | null
    error: string | null
  } | null>(null)
  const [retry, setRetry] = useState(0)
  const [windowError, setWindowError] = useState<string | null>(null)
  const currentFiltersState = filtersState?.attempt === filtersRetry ? filtersState : null
  const filters = currentFiltersState?.data ?? null
  const filtersError = currentFiltersState?.error ?? false

  const query = useMemo(() => {
    const params = new URLSearchParams()
    params.set('page', String(page))
    params.set('pageSize', String(PAGE_SIZE))
    if (category) params.set('category', category)
    if (district) params.set('district', district)
    if (priceLevel) params.set('priceLevel', priceLevel)
    if (planningEligible) params.set('planningEligible', 'true')
    if (visitWindow.start && visitWindow.end) {
      params.set('visitStart', `${visitWindow.start}+07:00`)
      params.set('visitEnd', `${visitWindow.end}+07:00`)
    }
    return params.toString()
  }, [category, district, page, planningEligible, priceLevel, visitWindow])

  const currentPlacesState = placesState?.query === query && placesState.retry === retry
    ? placesState
    : null
  const places = currentPlacesState?.data ?? null
  const error = currentPlacesState?.error ?? null
  const loading = currentPlacesState === null

  useEffect(() => {
    const controller = new AbortController()
    getPlaceFilters(controller.signal)
      .then((data) => setFiltersState({ attempt: filtersRetry, data, error: false }))
      .catch((cause: unknown) => {
        if (!isAbortError(cause)) {
          setFiltersState({ attempt: filtersRetry, data: null, error: true })
        }
      })
    return () => controller.abort()
  }, [filtersRetry])

  useEffect(() => {
    const controller = new AbortController()
    getPlaces(new URLSearchParams(query), controller.signal)
      .then((data) => setPlacesState({ query, retry, data, error: null }))
      .catch((cause: unknown) => {
        if (!isAbortError(cause)) {
          setPlacesState({ query, retry, data: null, error: getRequestError(cause) })
        }
      })
    return () => controller.abort()
  }, [query, retry])

  function applyFilter<T>(setter: (value: T) => void, value: T) {
    setter(value)
    setPage(1)
  }

  function handleSubmit(event: FormEvent<HTMLFormElement>) {
    event.preventDefault()
    if (Boolean(visitStart) !== Boolean(visitEnd)) {
      setWindowError('Enter both the start and end of the availability window.')
      return
    }
    if (visitStart && visitEnd && visitEnd <= visitStart) {
      setWindowError('The end of the availability window must be after its start.')
      return
    }

    setWindowError(null)
    setPage(1)
    setVisitWindow({ start: visitStart, end: visitEnd })
    setRetry((current) => current + 1)
  }

  return (
    <div className="public-places-shell">
      <header className="public-places-header">
        <Link className="public-places-brand" to="/places">
          <span className="public-places-brand-mark" aria-hidden="true">✦</span>
          <span>AI Travel Planner</span>
        </Link>
        <nav aria-label="Main navigation">
          <Link className="public-nav-active" to="/places" aria-current="page">Places</Link>
          <Link to="/sign-in">Sign in</Link>
        </nav>
      </header>

      <main className="public-places-main">
        <section className="places-hero">
          <p className="places-eyebrow">Explore Ho Chi Minh City</p>
          <h1>Find a place for your next stop</h1>
          <p>Browse public places, compare practical details, and check whether a place overlaps your visit window.</p>
        </section>

        {filtersError && (
          <div className="places-alert" role="alert">
            <span>Filter options could not be loaded.</span>
            <button type="button" onClick={() => setFiltersRetry((current) => current + 1)}>Retry</button>
          </div>
        )}

        <form className="places-filter-panel" onSubmit={handleSubmit}>
          <label>
            Category
            <select value={category} onChange={(event) => applyFilter(setCategory, event.target.value)}>
              <option value="">All categories</option>
              {filters?.categories.map((option) => (
                <option key={option.value} value={option.value}>{option.label}</option>
              ))}
            </select>
          </label>
          <label>
            District
            <select value={district} onChange={(event) => applyFilter(setDistrict, event.target.value)}>
              <option value="">All districts</option>
              {filters?.districts.map((option) => (
                <option key={option.value} value={option.value}>{option.label}</option>
              ))}
            </select>
          </label>
          <label>
            Price level
            <select value={priceLevel} onChange={(event) => applyFilter(setPriceLevel, event.target.value)}>
              <option value="">Any price level</option>
              {filters?.priceLevels.map((option) => (
                <option key={option.value} value={option.value}>{option.label}</option>
              ))}
            </select>
          </label>
          <label className="places-window-field">
            Visit window start
            <input
              type="datetime-local"
              value={visitStart}
              onChange={(event) => applyFilter(setVisitStart, event.target.value)}
            />
          </label>
          <label className="places-window-field">
            Visit window end
            <input
              type="datetime-local"
              value={visitEnd}
              onChange={(event) => applyFilter(setVisitEnd, event.target.value)}
            />
          </label>
          <label className="places-eligibility-filter">
            <input
              type="checkbox"
              checked={planningEligible}
              onChange={(event) => applyFilter(setPlanningEligible, event.target.checked)}
            />
            Planning eligible only
          </label>
          <button className="places-apply-button" type="submit">Apply filters</button>
          <p className="places-filter-note">Times use Ho Chi Minh City local time (UTC+7).</p>
          {windowError && <p className="places-inline-error" role="alert">{windowError}</p>}
        </form>

        <section className="places-results" aria-labelledby="places-results-title">
          <div className="places-results-heading">
            <div>
              <h2 id="places-results-title">Public places</h2>
              {!loading && places && <p>{places.totalItems} matching places</p>}
            </div>
            {places && places.totalPages > 0 && (
              <span>Page {places.page} of {places.totalPages}</span>
            )}
          </div>

          {error ? (
            <div className="places-alert" role="alert">
              <span>{error}</span>
              <button type="button" onClick={() => setRetry((current) => current + 1)}>Retry</button>
            </div>
          ) : loading ? (
            <div className="public-place-grid" aria-label="Loading places" aria-busy="true">
              {[1, 2, 3].map((item) => <div className="public-place-skeleton" key={item} />)}
            </div>
          ) : places?.items.length ? (
            <div className="public-place-grid">
              {places.items.map((place) => (
                <article className="public-place-card" key={place.id}>
                  {place.thumbnail ? (
                    <img className="public-place-image" src={place.thumbnail.url} alt={place.thumbnail.altText} />
                  ) : (
                    <div className="public-place-image-placeholder" aria-label="No licensed photo available">
                      <span aria-hidden="true">⌖</span>
                      <small>Photo unavailable</small>
                    </div>
                  )}
                  <div className="public-place-card-body">
                    <div className="public-place-card-title">
                      <div>
                        <p className="public-place-category">{place.categoryLabel}</p>
                        <h3>{place.name}</h3>
                        {place.nameEn && <p className="public-place-name-en">{place.nameEn}</p>}
                      </div>
                      <span className={`eligibility-pill${place.planningEligibility.eligible ? ' is-eligible' : ''}`}>
                        {place.planningEligibility.eligible ? 'Planning ready' : 'Browse only'}
                      </span>
                    </div>
                    <p className="public-place-meta">{place.district} · {formatPrice(place.ticketPriceVnd)}</p>
                    <p className="public-place-description">{place.description}</p>
                    {!place.planningEligibility.eligible && (
                      <p className="public-place-reasons">
                        Missing planning data: {place.planningEligibility.reasons.join(', ')}
                      </p>
                    )}
                    <Link className="public-place-detail-link" to={`/places/${encodeURIComponent(place.id)}`}>
                      View details <span aria-hidden="true">→</span>
                    </Link>
                  </div>
                </article>
              ))}
            </div>
          ) : (
            <div className="places-empty-state">
              <span aria-hidden="true">⌖</span>
              <h3>No places match these filters</h3>
              <p>Try a different category, district, price level, or visit window.</p>
            </div>
          )}

          {places && places.totalPages > 1 && (
            <nav className="places-pagination" aria-label="Places pages">
              <button type="button" disabled={page <= 1 || loading} onClick={() => setPage((current) => current - 1)}>
                Previous
              </button>
              <span>Page {page} of {places.totalPages}</span>
              <button
                type="button"
                disabled={page >= places.totalPages || loading}
                onClick={() => setPage((current) => current + 1)}
              >
                Next
              </button>
            </nav>
          )}
        </section>
      </main>
    </div>
  )
}

function formatPrice(price: number | null) {
  return price === null ? 'Ticket price unavailable' : `Ticket estimate ${price.toLocaleString('vi-VN')} VND`
}

function isAbortError(error: unknown) {
  return error instanceof DOMException && error.name === 'AbortError'
}

function getRequestError(error: unknown) {
  if (error instanceof PlaceApiError) {
    return error.status === 503
      ? 'The place catalog is temporarily unavailable. Please try again.'
      : error.message
  }

  return 'Places could not be loaded. Check your connection and try again.'
}
