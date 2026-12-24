export type PlanningEligibility = {
  eligible: boolean
  reasons: string[]
}

export type PlacePhoto = {
  url: string
  altText: string
  sourceUrl: string
  license: string
  attribution: string
  displayOrder: number
}

export type PlaceSummary = {
  id: string
  name: string
  nameEn: string | null
  category: string
  categoryLabel: string
  district: string
  address: string
  description: string
  priceLevel: number | null
  ticketPriceVnd: number | null
  indoorOutdoor: string | null
  typicalDurationMin: number | null
  thumbnail: PlacePhoto | null
  planningEligibility: PlanningEligibility
}

export type PlacesPage = {
  items: PlaceSummary[]
  page: number
  pageSize: number
  totalItems: number
  totalPages: number
}

export type FilterOption = {
  value: string
  label: string
}

export type PlaceFilters = {
  categories: FilterOption[]
  districts: FilterOption[]
  priceLevels: { value: number; label: string }[]
}

export type PlaceDetail = PlaceSummary & {
  coordinates: { latitude: number; longitude: number; precision: 'poi' | 'street' }
  openingHours: Record<string, { opensAt: string; closesAt: string }[]> | null
  openingHoursNote: string | null
  menuItems: { id: string; name: string; kind: string; priceVnd: number }[]
  photos: PlacePhoto[]
  interests: string[]
  sources: { url: string; covers: string[] }[]
}

export class PlaceApiError extends Error {
  readonly status: number
  readonly errors: Record<string, string[]>

  constructor(
    message: string,
    status: number,
    errors: Record<string, string[]> = {},
  ) {
    super(message)
    this.name = 'PlaceApiError'
    this.status = status
    this.errors = errors
  }
}

const apiBaseUrl = (import.meta.env.VITE_API_BASE_URL ?? '/api').replace(/\/$/, '')

async function getJson<T>(path: string, signal?: AbortSignal): Promise<T> {
  const response = await fetch(`${apiBaseUrl}${path}`, {
    headers: { Accept: 'application/json' },
    cache: 'no-store',
    signal,
  })
  const text = await response.text()
  let body: unknown

  try {
    body = JSON.parse(text)
  } catch {
    throw new Error('The server returned an invalid response.')
  }

  if (!response.ok) {
    const problem = isProblemDetails(body) ? body : null
    throw new PlaceApiError(
      problem?.detail ?? `The Places request failed with status ${response.status}.`,
      response.status,
      problem?.errors ?? {},
    )
  }

  return body as T
}

function isProblemDetails(
  value: unknown,
): value is { detail?: string; errors?: Record<string, string[]> } {
  return typeof value === 'object' && value !== null
}

export function getPlaceFilters(signal?: AbortSignal) {
  return getJson<PlaceFilters>('/places/filters', signal)
}

export function getPlaces(query: URLSearchParams, signal?: AbortSignal) {
  const search = query.size > 0 ? `?${query.toString()}` : ''
  return getJson<PlacesPage>(`/places${search}`, signal)
}

export function getPlaceDetail(placeId: string, signal?: AbortSignal) {
  return getJson<PlaceDetail>(`/places/${encodeURIComponent(placeId)}`, signal)
}

const CATALOG_PAGE_SIZE = 50
const MAX_CATALOG_PAGES = 10

export async function loadAllPlaces(signal?: AbortSignal): Promise<PlaceSummary[]> {
  const firstParams = new URLSearchParams({
    page: '1',
    pageSize: String(CATALOG_PAGE_SIZE),
  })
  const firstPage = await getPlaces(firstParams, signal)
  const collected = [...firstPage.items]
  const totalPages = Math.min(firstPage.totalPages, MAX_CATALOG_PAGES)

  for (let page = 2; page <= totalPages; page += 1) {
    const params = new URLSearchParams({
      page: String(page),
      pageSize: String(CATALOG_PAGE_SIZE),
    })
    const nextPage = await getPlaces(params, signal)
    collected.push(...nextPage.items)
  }

  return collected
}
