import apiClient from './apiClient'

export type PromotionStatus = 'pending' | 'approved' | 'rejected'

export type Promotion = {
  promotionId: string
  kind: string
  title: string
  text: string
  placeId: string | null
  status: PromotionStatus
  submittedAt: string
  withdrawnAt: string | null
}

export type CreatePromotionRequest = {
  title: string
  text: string
  placeId?: string | null
}

export async function getMyPromotions(status?: PromotionStatus, limit = 50): Promise<Promotion[]> {
  const { data } = await apiClient.get<{ items: Promotion[]; nextCursor: string | null }>(
    '/business/promotions',
    { params: { status: status ?? undefined, limit } },
  )
  return data.items
}

export async function getPromotion(promotionId: string): Promise<Promotion> {
  const { data } = await apiClient.get<Promotion>(
    `/business/promotions/${encodeURIComponent(promotionId)}`,
  )
  return data
}

export async function createPromotion(request: CreatePromotionRequest): Promise<Promotion> {
  const { data } = await apiClient.post<Promotion>('/business/promotions', {
    title: request.title,
    text: request.text,
    placeId: request.placeId || null,
  })
  return data
}

export async function withdrawPromotion(promotionId: string): Promise<void> {
  await apiClient.delete(`/business/promotions/${encodeURIComponent(promotionId)}`)
}
