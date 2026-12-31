import apiClient from './apiClient'

export type GroupSummary = {
  groupId: string
  name: string
  role: 'creator' | 'member'
  totalBudgetVnd: number | null
  currentMemberCapVnd: number | null
  revision: number
  memberCount: number
  budgetReady: boolean
  isActive: boolean
}

export type GroupMember = {
  displayName: string
  role: 'creator' | 'member'
  capVnd: number | null
  isCurrentMember: boolean
}

export type GroupDetail = Omit<GroupSummary, 'isActive'> & {
  createdAt: string
  lowestMemberCapVnd: number | null
  members: GroupMember[]
}

export type GroupList = {
  items: GroupSummary[]
  activeGroupId: string | null
}

export type InvitationPreview = {
  groupName: string
  memberCount: number
  maxMembers: number
  expiresAt: string
  joinAvailable: boolean
}

export type InvitationCreated = {
  invitationId: string
  invitationUrl: string
  expiresAt: string
}

export function newIdempotencyKey(): string {
  return crypto.randomUUID()
}

export async function getGroups(): Promise<GroupList> {
  const { data } = await apiClient.get<GroupList>('/groups')
  return data
}

export async function getGroup(groupId: string): Promise<GroupDetail> {
  const { data } = await apiClient.get<GroupDetail>(
    `/groups/${encodeURIComponent(groupId)}`,
  )
  return data
}

export type GroupSavedPlan = {
  scheduleId: string
  ownerAccountId: string
  ownerAlias: string
  groupName: string
  creationMode: string
  dates: string[]
  dayCount: number
  stopCount: number
  savedRevision: number
  savedAt: string | null
  hasUnsavedWorkingChanges: boolean
  isPinned: boolean
}

export type GroupSavedPlans = {
  groupId: string
  groupRevision: number
  pinnedScheduleId: string | null
  items: GroupSavedPlan[]
}

export type GroupPinnedPlan = {
  groupId: string
  groupRevision: number
  pinnedScheduleId: string | null
  alreadyPinned?: boolean
}

export async function getGroupSavedPlans(groupId: string): Promise<GroupSavedPlans> {
  const { data } = await apiClient.get<GroupSavedPlans>(
    `/groups/${encodeURIComponent(groupId)}/saved-plans`,
  )
  return data
}

export async function pinGroupPlan(
  groupId: string,
  scheduleId: string | null,
  expectedGroupRevision: number,
): Promise<GroupPinnedPlan> {
  const { data } = await apiClient.put<GroupPinnedPlan>(
    `/groups/${encodeURIComponent(groupId)}/pinned-plan`,
    { scheduleId, expectedGroupRevision },
  )
  return data
}

export async function createGroup(
  request: { name: string; totalBudgetVnd: number },
  idempotencyKey: string,
): Promise<GroupDetail> {
  const { data } = await apiClient.post<GroupDetail>('/groups', request, {
    headers: { 'Idempotency-Key': idempotencyKey },
  })
  return data
}

export async function getActiveGroup(): Promise<string | null> {
  const { data } = await apiClient.get<{ groupId: string | null }>('/me/active-group')
  return data.groupId
}

export async function setActiveGroup(
  groupId: string | null,
  idempotencyKey: string,
): Promise<string | null> {
  const { data } = await apiClient.put<{ groupId: string | null }>(
    '/me/active-group',
    { groupId },
    { headers: { 'Idempotency-Key': idempotencyKey } },
  )
  return data.groupId
}

export async function updateGroupTotal(
  groupId: string,
  totalBudgetVnd: number,
  expectedRevision: number,
  idempotencyKey: string,
): Promise<GroupDetail> {
  const { data } = await apiClient.put<GroupDetail>(
    `/groups/${encodeURIComponent(groupId)}/budget`,
    { totalBudgetVnd, expectedRevision },
    { headers: { 'Idempotency-Key': idempotencyKey } },
  )
  return data
}

export async function updateOwnCap(
  groupId: string,
  capVnd: number | null,
  expectedRevision: number,
  idempotencyKey: string,
): Promise<GroupDetail> {
  const { data } = await apiClient.put<GroupDetail>(
    `/groups/${encodeURIComponent(groupId)}/members/me/cap`,
    { capVnd, expectedRevision },
    { headers: { 'Idempotency-Key': idempotencyKey } },
  )
  return data
}

export async function createOrRotateInvitation(
  groupId: string,
  idempotencyKey: string,
): Promise<InvitationCreated> {
  const { data } = await apiClient.post<InvitationCreated>(
    `/groups/${encodeURIComponent(groupId)}/invitations`,
    {},
    { headers: { 'Idempotency-Key': idempotencyKey } },
  )
  return data
}

export async function revokeInvitation(
  groupId: string,
  idempotencyKey: string,
): Promise<void> {
  await apiClient.delete(
    `/groups/${encodeURIComponent(groupId)}/invitations/current`,
    { headers: { 'Idempotency-Key': idempotencyKey } },
  )
}

export async function previewInvitation(token: string): Promise<InvitationPreview> {
  const { data } = await apiClient.post<InvitationPreview>(
    '/group-invitations/preview',
    { token },
    { skipCsrf: true },
  )
  return data
}

export async function acceptInvitation(
  token: string,
  idempotencyKey: string,
): Promise<{ detail: GroupDetail; status: number }> {
  const response = await apiClient.post<GroupDetail>(
    '/group-invitations/accept',
    { token },
    { headers: { 'Idempotency-Key': idempotencyKey } },
  )
  return { detail: response.data, status: response.status }
}
