import apiClient from './apiClient'

export type Moment = {
  postId: string
  kind?: string
  title?: string | null
  text: string
  placeId: string | null
  createdAt: string
  isPromotional?: boolean
}

export async function getMomentFeed() {
  const { data } = await apiClient.get<{ items: Moment[] }>('/feed')
  return data.items
}

export async function createMoment(text: string, placeId?: string) {
  const { data } = await apiClient.post<Moment>('/me/moments', {
    text,
    placeId: placeId || null,
  })
  return data
}
