import apiClient from './apiClient'

export type MemberProfile = {
  displayName: string
  interests: string[]
}

export type PagedList<T> = {
  items: T[]
  pageNumber: number
  pageSize: number
  totalCount: number
  totalPages: number
  hasNextPage: boolean
  hasPreviousPage: boolean
}

export type WantToGoEntry = {
  placeId: string
  name: string
  district: string
  category: string
  savedAt: string
}

export type VisitedPlaceReview = {
  rating: number
  updatedAt: string
}

export type VisitedPlace = {
  placeId: string
  name: string
  district: string
  category: string
  latitude: number
  longitude: number
  firstCheckedInAt: string
  lastCheckedInAt: string
  review?: VisitedPlaceReview | null
}

export async function getMemberProfile(): Promise<MemberProfile> {
  const { data } = await apiClient.get<MemberProfile>('/me/profile')
  return data
}

export async function replaceMemberInterests(interests: string[]): Promise<MemberProfile> {
  const { data } = await apiClient.put<MemberProfile>('/me/profile/interests', { interests })
  return data
}

export async function getWantToGo(page: number, pageSize: number): Promise<PagedList<WantToGoEntry>> {
  const { data } = await apiClient.get<PagedList<WantToGoEntry>>('/me/want-to-go', {
    params: { page, pageSize },
  })
  return data
}

export async function addWantToGo(placeId: string): Promise<WantToGoEntry> {
  const { data } = await apiClient.post<WantToGoEntry>('/me/want-to-go', { placeId })
  return data
}

export async function removeWantToGo(placeId: string): Promise<void> {
  await apiClient.delete(`/me/want-to-go/${encodeURIComponent(placeId)}`)
}

export async function getVisitedPlaces(page: number, pageSize: number): Promise<PagedList<VisitedPlace>> {
  const { data } = await apiClient.get<PagedList<VisitedPlace>>('/place/visited-places', {
    params: { page, pageSize },
  })
  return data
}

export async function savePlaceReview(placeId: string, rating: number): Promise<VisitedPlaceReview> {
  const { data } = await apiClient.put<VisitedPlaceReview & { placeId: string }>(
    `/place/reviews/${encodeURIComponent(placeId)}`,
    { rating },
  )
  return { rating: data.rating, updatedAt: data.updatedAt }
}
