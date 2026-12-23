import apiClient from './apiClient'

export type InterestStatus = 'none' | 'pending' | 'matched'

export type CompanionCard = {
  memberId: string
  displayName: string
  interests: string[]
  matchScore: number
  interestStatus: InterestStatus
}

export type CompanionGroupInvite = {
  inviteId: string
  groupId: string
  groupName: string
  invitationUrl: string
  expiresAt: string
  createdAt: string
  sentByMe: boolean
}

export type CompanionMatch = {
  memberId: string
  displayName: string
  interests: string[]
  matchedAt: string
  groupInvitations: CompanionGroupInvite[]
}

export async function getDiscoverySetting(): Promise<boolean> {
  const { data } = await apiClient.get<{ optedIn: boolean }>('/me/companion-discovery')
  return data.optedIn
}

export async function updateDiscoverySetting(optedIn: boolean): Promise<boolean> {
  const { data } = await apiClient.put<{ optedIn: boolean }>('/me/companion-discovery', { optedIn })
  return data.optedIn
}

export async function discoverCompanions(limit = 20): Promise<CompanionCard[]> {
  const { data } = await apiClient.get<{ items: CompanionCard[]; nextCursor: string | null }>(
    '/me/companions',
    { params: { limit } },
  )
  return data.items
}

export async function expressInterest(memberId: string): Promise<{ memberId: string; status: InterestStatus }> {
  const { data } = await apiClient.post<{ memberId: string; status: InterestStatus }>(
    `/me/companions/${encodeURIComponent(memberId)}/interest`,
  )
  return data
}

export async function withdrawInterest(memberId: string): Promise<void> {
  await apiClient.delete(`/me/companions/${encodeURIComponent(memberId)}/interest`)
}

export async function getCompanionMatches(): Promise<CompanionMatch[]> {
  const { data } = await apiClient.get<{ items: CompanionMatch[] }>('/me/companions/matches')
  return data.items
}

export async function sendGroupInvitation(
  memberId: string,
  groupId: string,
  idempotencyKey = crypto.randomUUID(),
): Promise<CompanionGroupInvite> {
  const { data } = await apiClient.post<CompanionGroupInvite>(
    `/me/companions/${encodeURIComponent(memberId)}/group-invitations`,
    { groupId },
    { headers: { 'Idempotency-Key': idempotencyKey } },
  )
  return data
}
