import apiClient from './apiClient'

export type Moment = {
  postId: string
  kind?: string
  title?: string | null
  text: string
  placeId: string | null
  createdAt: string
  isPromotional?: boolean
  commentCount?: number
}

export type CommentItem = {
  commentId: string
  authorDisplayName: string
  text: string
  createdAt: string
  canDelete?: boolean
}

export type CommentPage = {
  items: CommentItem[]
  nextCursor: string | null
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

export async function getPostComments(postId: string, cursor?: string | null, limit = 20) {
  const { data } = await apiClient.get<CommentPage>(
    `/posts/${encodeURIComponent(postId)}/comments`,
    { params: { cursor: cursor ?? undefined, limit } },
  )
  return data
}

export async function createPostComment(postId: string, text: string) {
  const { data } = await apiClient.post<CommentItem>(
    `/posts/${encodeURIComponent(postId)}/comments`,
    { text },
  )
  return data
}

export async function deleteComment(commentId: string) {
  await apiClient.delete(`/comments/${encodeURIComponent(commentId)}`)
}
