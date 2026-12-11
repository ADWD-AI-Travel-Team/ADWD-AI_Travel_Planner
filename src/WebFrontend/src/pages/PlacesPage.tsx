import { useEffect, useState, type FormEvent } from 'react'
import { Link, useLocation, useSearchParams } from 'react-router-dom'
import {
  getPlaceFilters,
  getPlaces,
  PlaceApiError,
  type PlaceFilters,
  type PlacesPage as PlacesPageData,
} from '../apis/places'
import { PlacesHeader } from '../components/PlacesHeader'
import './places.css'

const PAGE_SIZE = 10
const PRICE_LEVEL_LABELS: Record<number, string> = {
  1: '< 50,000 VND',
  2: '50,000–150,000 VND',
  3: '150,000–400,000 VND',
  4: '> 400,000 VND',
}

type PlaceFiltersDraft = {
  category: string
  district: string
  priceLevel: string
  visitDate: string
  startTime: string
  endTime: string
  planningEligible: boolean
}

type CatalogFailure = {
  title: string
  message: string
  errors: Record<string, string[]>
}

type ActiveFilter = {
  key: string
  label: string
}

const EMPTY_FILTERS: PlaceFiltersDraft = {
  category: '',
  district: '',
  priceLevel: '',
  visitDate: '',
  startTime: '',
  endTime: '',
  planningEligible: false,
}

export function PlacesPage() {
  const [searchParams, setSearchParams] = useSearchParams()
  const location = useLocation()
  const search = searchParams.toString()
  const appliedFilters = readFilters(new URLSearchParams(search))

  const [draftState, setDraftState] = useState(() => ({
    search,
    filters: readFilters(new URLSearchParams(search)),
  }))
  const draftFilters = draftState.search === search ? draftState.filters : appliedFilters
  const [filtersState, setFiltersState] = useState<{
    attempt: number
    data: PlaceFilters | null
    error: boolean
  } | null>(null)
  const [filtersRetry, setFiltersRetry] = useState(0)
  const [placesState, setPlacesState] = useState<{
    requestKey: string
    data: PlacesPageData | null
    error: CatalogFailure | null
  } | null>(null)
  const [retry, setRetry] = useState(0)
  const [windowError, setWindowError] = useState<string | null>(null)
  const [mobileFiltersExpanded, setMobileFiltersExpanded] = useState(false)

  const currentFiltersState = filtersState?.attempt === filtersRetry ? filtersState : null
  const filters = currentFiltersState?.data ?? null
  const filtersError = currentFiltersState?.error ?? false
  const requestKey = JSON.stringify([search, retry])
  const currentPlacesState = placesState?.requestKey === requestKey ? placesState : null
  const places = currentPlacesState?.data ?? null
  const failure = currentPlacesState?.error ?? null
  const loading = currentPlacesState === null
  const activeFilters = getActiveFilters(appliedFilters, filters)
  const hasEmptyCatalog = filters !== null
    && filters.categories.length === 0
    && filters.districts.length === 0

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
    const query = new URLSearchParams(search)
    if (!query.has('pageSize')) query.set('pageSize', String(PAGE_SIZE))
    getPlaces(query, controller.signal)
      .then((data) => setPlacesState({ requestKey, data, error: null }))
      .catch((cause: unknown) => {
        if (!isAbortError(cause)) {
          setPlacesState({ requestKey, data: null, error: toCatalogFailure(cause) })
        }
      })
    return () => controller.abort()
  }, [requestKey, search])

  function updateDraft<K extends keyof PlaceFiltersDraft>(
    key: K,
    value: PlaceFiltersDraft[K],
  ) {
    setDraftState({
      search,
      filters: { ...draftFilters, [key]: value },
    })
  }

  function applyFilters(event: FormEvent<HTMLFormElement>) {
    event.preventDefault()
    const hasAnyWindowValue = Boolean(
      draftFilters.visitDate || draftFilters.startTime || draftFilters.endTime,
    )
    if (hasAnyWindowValue
      && (!draftFilters.visitDate || !draftFilters.startTime || !draftFilters.endTime)) {
      setWindowError('Enter a visit date, start time, and end time to filter by opening hours.')
      return
    }
    if (draftFilters.startTime && draftFilters.endTime
      && draftFilters.endTime <= draftFilters.startTime) {
      setWindowError('End time must be later than start time.')
      return
    }

    const next = new URLSearchParams()
    next.set('page', '1')
    next.set('pageSize', String(PAGE_SIZE))
    if (draftFilters.category) next.set('category', draftFilters.category)
    if (draftFilters.district) next.set('district', draftFilters.district)
    if (draftFilters.priceLevel) next.set('priceLevel', draftFilters.priceLevel)
    if (draftFilters.planningEligible) next.set('planningEligible', 'true')
    if (hasAnyWindowValue) {
      next.set('visitStart', `${draftFilters.visitDate}T${draftFilters.startTime}+07:00`)
      next.set('visitEnd', `${draftFilters.visitDate}T${draftFilters.endTime}+07:00`)
    }

    setWindowError(null)
    setMobileFiltersExpanded(false)
    setSearchParams(next)
    setRetry((current) => current + 1)
  }

  function clearFilters() {
    setWindowError(null)
    setMobileFiltersExpanded(false)
    setDraftState({ search: '', filters: EMPTY_FILTERS })
    setSearchParams(new URLSearchParams())
    setRetry((current) => current + 1)
  }

  function changePage(nextPage: number) {
    const next = new URLSearchParams(search)
    next.set('page', String(nextPage))
    if (!next.has('pageSize')) next.set('pageSize', String(PAGE_SIZE))
    setSearchParams(next)
  }

  const resultCount = loading
    ? 'Loading places…'
    : failure
      ? 'Unable to load places'
      : places?.totalItems === 0
        ? hasEmptyCatalog ? '0 places' : '0 matching places'
        : places && places.items.length > 0
          ? `Showing ${(places.page - 1) * places.pageSize + 1}–${(places.page - 1) * places.pageSize + places.items.length} of ${places.totalItems} places`
          : `${places?.totalItems ?? 0} matching places`

  return (
    <div className="places-app-shell">
      <PlacesHeader />

      <main className="catalog-main">
        <section className="catalog-hero" aria-labelledby="catalog-page-title">
          <div className="catalog-hero-inner">
            <p className="catalog-hero-eyebrow">Ho Chi Minh City · Public catalog</p>
            <h1 id="catalog-page-title">Explore places in Ho Chi Minh City</h1>
            <p>
              Browse public landmarks, markets, museums, and dining spots. Venues with
              incomplete hours or pricing remain browsable and are clearly marked.
            </p>
          </div>
        </section>

        <div className="catalog-content">
          <div className="places-page-heading">
            <h1>Search &amp; filter places</h1>
            <p>Filter the public catalog by category, district, price level and availability window.</p>
          </div>
          <div className="mobile-filter-toggle-wrap">
            <button
              className="mobile-filter-toggle"
              type="button"
              aria-expanded={mobileFiltersExpanded}
              aria-controls="catalog-filter-panel"
              onClick={() => setMobileFiltersExpanded((expanded) => !expanded)}
            >
              <span className="mobile-filter-toggle-label">
                <span className="material-symbols-outlined" aria-hidden="true">tune</span>
                Filter places
                {activeFilters.length > 0 && (
                  <span className="mobile-filter-count">{activeFilters.length}</span>
                )}
              </span>
              <span className="material-symbols-outlined" aria-hidden="true">
                {mobileFiltersExpanded ? 'expand_less' : 'expand_more'}
              </span>
            </button>
          </div>

          <aside
            id="catalog-filter-panel"
            className={`catalog-filter-panel${mobileFiltersExpanded ? ' is-open' : ''}`}
            aria-label="Place filters"
          >
            <form className="catalog-filter-form" onSubmit={applyFilters}>
              <div className="catalog-filter-row">
                <label className="catalog-filter-field">
                  <span>Category</span>
                  <select
                    value={draftFilters.category}
                    onChange={(event) => updateDraft('category', event.target.value)}
                  >
                    <option value="">All categories</option>
                    {filters?.categories.map((option) => (
                      <option key={option.value} value={option.value}>{option.label}</option>
                    ))}
                  </select>
                </label>

                <label className="catalog-filter-field">
                  <span>District</span>
                  <select
                    value={draftFilters.district}
                    onChange={(event) => updateDraft('district', event.target.value)}
                  >
                    <option value="">All districts</option>
                    {filters?.districts.map((option) => (
                      <option key={option.value} value={option.value}>{option.label}</option>
                    ))}
                  </select>
                </label>

                <label className="catalog-filter-field">
                  <span>Price level</span>
                  <select
                    value={draftFilters.priceLevel}
                    onChange={(event) => updateDraft('priceLevel', event.target.value)}
                  >
                    <option value="">All price levels</option>
                    {filters?.priceLevels.map((option) => (
                      <option key={option.value} value={option.value}>{option.label}</option>
                    ))}
                  </select>
                </label>

                <div className="catalog-filter-field visit-window-field">
                  <span>Visit date &amp; time (HCMC)</span>
                  <div className="visit-window-inputs">
                    <input
                      aria-label="Visit date"
                      type="date"
                      value={draftFilters.visitDate}
                      onChange={(event) => updateDraft('visitDate', event.target.value)}
                    />
                    <input
                      aria-label="Start time"
                      type="time"
                      value={draftFilters.startTime}
                      onChange={(event) => updateDraft('startTime', event.target.value)}
                    />
                    <span aria-hidden="true">–</span>
                    <input
                      aria-label="End time"
                      type="time"
                      value={draftFilters.endTime}
                      onChange={(event) => updateDraft('endTime', event.target.value)}
                    />
                  </div>
                </div>

                <button className="apply-filter-button" type="submit">
                  <span className="material-symbols-outlined" aria-hidden="true">search</span>
                  Apply filters
                </button>
              </div>

              <div className="catalog-filter-secondary">
                <label className="planning-ready-filter">
                  <input
                    type="checkbox"
                    checked={draftFilters.planningEligible}
                    onChange={(event) => updateDraft('planningEligible', event.target.checked)}
                  />
                  <span>Planning-ready places only</span>
                  <small>Hide places missing required hours, admission, or menu data</small>
                </label>
                <button className="clear-filters-button" type="button" onClick={clearFilters}>
                  Clear filters
                </button>
              </div>

              {windowError && (
                <p className="filter-validation-error" role="alert">
                  <span className="material-symbols-outlined" aria-hidden="true">error</span>
                  {windowError}
                </p>
              )}
            </form>
          </aside>

          {filtersError && (
            <div className="catalog-inline-error" role="alert">
              <p>Filter options could not be loaded.</p>
              <button type="button" onClick={() => setFiltersRetry((current) => current + 1)}>
                Retry
              </button>
            </div>
          )}

          <div className="catalog-results-column">
            <div className="catalog-summary-bar">
              <div>
                <p className="catalog-result-count">{resultCount}</p>
                <p className="catalog-result-description">
                  {activeFilters.length > 0
                    ? `${activeFilters.length} active filter${activeFilters.length === 1 ? '' : 's'} · Sorted by place ID`
                    : 'No filters applied · Sorted by place ID'}
                </p>
              </div>
              {activeFilters.length > 0 && (
                <div className="active-filter-chips" aria-label="Active filters">
                  {activeFilters.map((filter) => (
                    <span className="active-filter-chip" key={filter.key}>{filter.label}</span>
                  ))}
                </div>
              )}
            </div>

            {failure ? (
              <section className="catalog-state-card catalog-error-state" role="alert">
                <span className="material-symbols-outlined catalog-state-icon" aria-hidden="true">
                  {failure.title === 'Catalog service unavailable' ? 'cloud_off' : 'error'}
                </span>
                <h2>{failure.title}</h2>
                <p>{failure.message}</p>
                {Object.keys(failure.errors).length > 0 && (
                  <ul className="catalog-validation-errors">
                    {Object.entries(failure.errors).map(([field, messages]) => (
                      <li key={field}><strong>{field}:</strong> {messages.join(' ')}</li>
                    ))}
                  </ul>
                )}
                <button
                  className="state-primary-button"
                  type="button"
                  onClick={() => setRetry((current) => current + 1)}
                >
                  <span className="material-symbols-outlined" aria-hidden="true">refresh</span>
                  Retry
                </button>
              </section>
            ) : loading ? (
              <div className="catalog-place-list" aria-label="Loading places" aria-busy="true">
                {[1, 2, 3, 4].map((item) => (
                  <div className="catalog-place-skeleton" key={item} />
                ))}
              </div>
            ) : places && places.totalItems === 0 ? (
              <section className="catalog-state-card">
                <span className="material-symbols-outlined catalog-state-icon" aria-hidden="true">
                  {hasEmptyCatalog ? 'inventory_2' : 'filter_alt_off'}
                </span>
                <h2>{hasEmptyCatalog ? 'Catalog is currently empty' : 'No matching places found'}</h2>
                <p>
                  {hasEmptyCatalog
                    ? 'The public place catalog is available, but no places have been published yet.'
                    : 'No places match all selected filters. Try broadening your category, district, or visit time window.'}
                </p>
                {!hasEmptyCatalog && (
                  <button className="state-primary-button" type="button" onClick={clearFilters}>
                    Clear filters
                  </button>
                )}
              </section>
            ) : places && places.items.length === 0 ? (
              <section className="catalog-state-card">
                <span className="material-symbols-outlined catalog-state-icon" aria-hidden="true">find_in_page</span>
                <h2>No places on this page</h2>
                <p>There are matching places, but this page is outside the available results.</p>
                <button className="state-primary-button" type="button" onClick={() => changePage(1)}>
                  Go to page 1
                </button>
              </section>
            ) : places ? (
              <div className="catalog-place-list">
                {places.items.map((place) => (
                  <article className="catalog-place-card" key={place.id}>
                    {place.thumbnail ? (
                      <img
                        className="catalog-place-photo"
                        src={place.thumbnail.url}
                        alt={place.thumbnail.altText}
                      />
                    ) : (
                      <div className="catalog-photo-placeholder">
                        <span className="material-symbols-outlined" aria-hidden="true">photo_camera</span>
                        <span>No venue photo supplied</span>
                      </div>
                    )}

                    <div className="catalog-place-content">
                      <div className="catalog-place-copy">
                        <div className="catalog-place-title-row">
                          <h2>{place.name}</h2>
                          <PlanningBadge eligible={place.planningEligibility.eligible} />
                        </div>
                        {place.nameEn && <p className="catalog-place-english-name">{place.nameEn}</p>}
                        <p className="catalog-place-category">
                          {place.categoryLabel} · {place.district}
                        </p>
                        <p className="catalog-place-description">{place.description}</p>
                        {!place.planningEligibility.eligible && (
                          <p className="catalog-ineligibility-note">
                            {place.planningEligibility.reasons.map(humanizeReason).join(' · ')}
                          </p>
                        )}
                      </div>

                      <div className="catalog-place-action">
                        <div className="catalog-place-prices">
                          {place.priceLevel !== null && (
                            <span className="catalog-price-level">
                              <span aria-hidden="true">{'$'.repeat(place.priceLevel)}</span>
                              <span>{PRICE_LEVEL_LABELS[place.priceLevel] ?? `Level ${place.priceLevel}`}</span>
                            </span>
                          )}
                          <span className="catalog-admission-price">
                            {formatAdmissionPrice(place.ticketPriceVnd)}
                          </span>
                        </div>
                        <Link
                          className="catalog-detail-button"
                          to={`/places/${encodeURIComponent(place.id)}`}
                          state={{ returnTo: `${location.pathname}${location.search}` }}
                        >
                          View details
                          <span className="material-symbols-outlined" aria-hidden="true">chevron_right</span>
                        </Link>
                      </div>
                    </div>
                  </article>
                ))}
              </div>
            ) : null}

            {places && places.totalPages > 1 && (
              <nav className="catalog-pagination" aria-label="Catalog pagination">
                <span className="catalog-pagination-meta">
                  Page {places.page} of {places.totalPages} ({places.totalItems} total)
                </span>
                <div className="catalog-pagination-actions">
                  <button
                    type="button"
                    disabled={places.page <= 1 || loading}
                    onClick={() => changePage(places.page - 1)}
                  >
                    <span className="material-symbols-outlined" aria-hidden="true">chevron_left</span>
                    Previous
                  </button>
                  <button
                    type="button"
                    disabled={places.page >= places.totalPages || loading}
                    onClick={() => changePage(places.page + 1)}
                  >
                    Next
                    <span className="material-symbols-outlined" aria-hidden="true">chevron_right</span>
                  </button>
                </div>
              </nav>
            )}
          </div>
        </div>
      </main>
    </div>
  )
}

function PlanningBadge({ eligible }: { eligible: boolean }) {
  return (
    <span className={`planning-badge${eligible ? ' is-ready' : ' is-incomplete'}`} role="status">
      <span className="material-symbols-outlined" aria-hidden="true">
        {eligible ? 'check_circle' : 'info'}
      </span>
      {eligible ? 'Ready for planning' : 'Browsable, not ready'}
    </span>
  )
}

function readFilters(params: URLSearchParams): PlaceFiltersDraft {
  const start = parseHcmcDateTime(params.get('visitStart'))
  const end = parseHcmcDateTime(params.get('visitEnd'))
  return {
    category: params.get('category') ?? '',
    district: params.get('district') ?? '',
    priceLevel: params.get('priceLevel') ?? '',
    visitDate: start.date || end.date,
    startTime: start.time,
    endTime: end.time,
    planningEligible: params.get('planningEligible') === 'true',
  }
}

function parseHcmcDateTime(value: string | null) {
  const match = value?.match(/^(\d{4}-\d{2}-\d{2})T(\d{2}:\d{2})\+07:00$/)
  return match ? { date: match[1], time: match[2] } : { date: '', time: '' }
}

function getActiveFilters(filters: PlaceFiltersDraft, options: PlaceFilters | null): ActiveFilter[] {
  const active: ActiveFilter[] = []
  if (filters.category) {
    const label = options?.categories.find((option) => option.value === filters.category)?.label
    active.push({ key: 'category', label: `Category: ${label ?? filters.category}` })
  }
  if (filters.district) active.push({ key: 'district', label: `District: ${filters.district}` })
  if (filters.priceLevel) {
    const level = Number(filters.priceLevel)
    const label = options?.priceLevels.find((option) => option.value === level)?.label
    active.push({ key: 'priceLevel', label: `Price: ${label ?? `Level ${filters.priceLevel}`}` })
  }
  if (filters.visitDate && filters.startTime && filters.endTime) {
    active.push({
      key: 'visitWindow',
      label: `Open ${filters.visitDate} ${filters.startTime}–${filters.endTime}`,
    })
  }
  if (filters.planningEligible) {
    active.push({ key: 'planningEligible', label: 'Planning-ready only' })
  }
  return active
}

function toCatalogFailure(error: unknown): CatalogFailure {
  if (error instanceof PlaceApiError) {
    const isUnavailable = error.status === 503
    return {
      title: isUnavailable
        ? 'Catalog service unavailable'
        : error.status === 400
          ? 'Unable to apply filters'
          : 'Something went wrong',
      message: isUnavailable
        ? 'The place catalog could not be reached right now. Your applied filters have been preserved.'
        : error.message,
      errors: error.errors,
    }
  }

  return {
    title: 'Something went wrong',
    message: 'An unexpected error prevented the catalog from loading. Please try again.',
    errors: {},
  }
}

function humanizeReason(reason: string) {
  const labels: Record<string, string> = {
    'missing-opening-hours': 'Weekly opening hours are missing',
    'invalid-opening-hours': 'Opening hours could not be verified',
    'missing-ticket-price': 'Admission price is unavailable',
    'invalid-ticket-price': 'Admission price is invalid',
    'missing-required-data': 'Required venue details are missing',
    'missing-menu': 'Menu/ticket pricing unavailable',
    'invalid-menu': 'Menu/ticket pricing could not be verified',
    'planning-restricted': 'Restricted from automated planning',
  }
  return labels[reason] ?? reason
}

function formatAdmissionPrice(price: number | null) {
  if (price === null) return 'Admission unavailable'
  if (price === 0) return 'Free entry'
  return `Admission: ${price.toLocaleString('vi-VN')} ₫`
}

function isAbortError(error: unknown) {
  return error instanceof DOMException && error.name === 'AbortError'
}
