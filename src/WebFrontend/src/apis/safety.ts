import apiClient from './apiClient'

export type ReportTargetType = 'member' | 'post' | 'comment'

export type ReportReason =
  | 'harassment'
  | 'spam'
  | 'impersonation'
  | 'inappropriate-content'
  | 'safety-concern'
  | 'other'

export type BlockedMember = {
  memberId: string
  displayName: string
  blockedAt: string
}

export type CreateReportRequest = {
  targetType: ReportTargetType
  targetId: string
  reason: ReportReason
  details?: string | null
}

export type ReportCreated = {
  reportId: string
  status: string
}

export async function getBlockedMembers(): Promise<BlockedMember[]> {
  const { data } = await apiClient.get<{ items: BlockedMember[] }>('/me/blocks')
  return data.items
}

export async function blockMember(memberId: string): Promise<void> {
  await apiClient.put(`/me/blocks/${encodeURIComponent(memberId)}`)
}

export async function unblockMember(memberId: string): Promise<void> {
  await apiClient.delete(`/me/blocks/${encodeURIComponent(memberId)}`)
}

export async function createReport(request: CreateReportRequest): Promise<ReportCreated> {
  const { data } = await apiClient.post<ReportCreated>('/me/reports', {
    targetType: request.targetType,
    targetId: request.targetId,
    reason: request.reason,
    details: request.details?.trim() || null,
  })
  return data
}
