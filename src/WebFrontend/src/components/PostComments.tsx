import { useState, type FormEvent } from 'react'
import { getApiErrorMessage } from '../apis/errors'
import {
  createPostComment,
  deleteComment,
  getPostComments,
  type CommentItem,
} from '../apis/moments'

const MAX_COMMENT_LENGTH = 1000

type PostCommentsProps = {
  postId: string
  commentCount: number
  onCountChange: (nextCount: number) => void
  formatRelativeTime: (iso: string) => string
}

function getInitials(name: string): string {
  const parts = name.trim().split(/\s+/).filter(Boolean)
  if (parts.length === 0) return 'M'
  if (parts.length === 1) return parts[0].slice(0, 1).toUpperCase()
  return `${parts[0][0]}${parts[parts.length - 1][0]}`.toUpperCase()
}

export function PostComments({
  postId,
  commentCount,
  onCountChange,
  formatRelativeTime,
}: PostCommentsProps) {
  const [open, setOpen] = useState(false)
  const [loaded, setLoaded] = useState(false)
  const [loading, setLoading] = useState(false)
  const [loadingMore, setLoadingMore] = useState(false)
  const [comments, setComments] = useState<CommentItem[]>([])
  const [nextCursor, setNextCursor] = useState<string | null>(null)
  const [error, setError] = useState('')

  const [draft, setDraft] = useState('')
  const [submitting, setSubmitting] = useState(false)
  const [confirmDeleteId, setConfirmDeleteId] = useState<string | null>(null)
  const [deletingId, setDeletingId] = useState<string | null>(null)

  async function loadPage(cursor?: string | null) {
    const isMore = Boolean(cursor)
    if (isMore) setLoadingMore(true)
    else setLoading(true)
    setError('')

    try {
      const page = await getPostComments(postId, cursor)
      setComments((current) => (isMore ? [...current, ...page.items] : page.items))
      setNextCursor(page.nextCursor)
      setLoaded(true)
      if (!isMore && !page.nextCursor) {
        onCountChange(page.items.length)
      }
    } catch (cause: unknown) {
      setError(getApiErrorMessage(cause, 'Could not load comments right now.'))
    } finally {
      setLoading(false)
      setLoadingMore(false)
    }
  }

  function toggleOpen() {
    const nextOpen = !open
    setOpen(nextOpen)
    if (nextOpen && !loaded && !loading) {
      void loadPage(null)
    }
  }

  async function handleSubmit(event: FormEvent<HTMLFormElement>) {
    event.preventDefault()
    const trimmed = draft.trim()
    if (submitting || !trimmed) return

    setSubmitting(true)
    setError('')
    try {
      const created = await createPostComment(postId, trimmed)
      setComments((current) => [...current, created])
      setDraft('')
      onCountChange(commentCount + 1)
    } catch (cause: unknown) {
      setError(getApiErrorMessage(cause, 'Could not add your comment.'))
    } finally {
      setSubmitting(false)
    }
  }

  async function handleDelete(commentId: string) {
    if (deletingId) return
    setDeletingId(commentId)
    setError('')
    try {
      await deleteComment(commentId)
      setComments((current) => current.filter((item) => item.commentId !== commentId))
      setConfirmDeleteId(null)
      onCountChange(Math.max(0, commentCount - 1))
    } catch (cause: unknown) {
      setError(getApiErrorMessage(cause, 'Could not delete this comment.'))
    } finally {
      setDeletingId(null)
    }
  }

  return (
    <div className="feed-comments-block">
      <div className="feed-post-actions">
        <button
          type="button"
          className={`feed-comment-toggle${open ? ' is-open' : ''}`}
          aria-expanded={open}
          onClick={toggleOpen}
        >
          <span className="material-symbols-outlined" aria-hidden="true">chat_bubble_outline</span>
          <span>
            {commentCount === 0
              ? 'Comment'
              : commentCount === 1
                ? '1 comment'
                : `${commentCount} comments`}
          </span>
        </button>
      </div>

      {open && (
        <div className="feed-comments-panel">
          {error && (
            <div className="feed-alert feed-alert-error" role="alert">
              <div className="feed-alert-content">
                <span className="material-symbols-outlined" aria-hidden="true">error</span>
                <span>{error}</span>
              </div>
              <button type="button" className="feed-alert-dismiss" onClick={() => setError('')}>
                Dismiss
              </button>
            </div>
          )}

          {loading ? (
            <p className="feed-comments-status">Loading comments…</p>
          ) : comments.length === 0 ? (
            <p className="feed-comments-status">No comments yet. Start the conversation.</p>
          ) : (
            <ul className="feed-comment-list" aria-label="Comments">
              {comments.map((comment) => {
                const isConfirming = confirmDeleteId === comment.commentId
                const isDeleting = deletingId === comment.commentId

                return (
                  <li key={comment.commentId} className="feed-comment-item">
                    <span className="feed-comment-avatar" aria-hidden="true">
                      {getInitials(comment.authorDisplayName)}
                    </span>
                    <div className="feed-comment-body">
                      <div className="feed-comment-meta">
                        <strong>{comment.authorDisplayName}</strong>
                        <time
                          dateTime={comment.createdAt}
                          title={new Date(comment.createdAt).toLocaleString()}
                        >
                          {formatRelativeTime(comment.createdAt)}
                        </time>
                      </div>
                      <p className="feed-comment-text">{comment.text}</p>
                      {comment.canDelete && (
                        <div className="feed-comment-controls">
                          {isConfirming ? (
                            <>
                              <button
                                type="button"
                                className="feed-comment-confirm"
                                disabled={isDeleting}
                                onClick={() => void handleDelete(comment.commentId)}
                              >
                                {isDeleting ? 'Deleting…' : 'Confirm delete'}
                              </button>
                              <button
                                type="button"
                                className="feed-comment-action"
                                disabled={isDeleting}
                                onClick={() => setConfirmDeleteId(null)}
                              >
                                Cancel
                              </button>
                            </>
                          ) : (
                            <button
                              type="button"
                              className="feed-comment-action"
                              onClick={() => setConfirmDeleteId(comment.commentId)}
                            >
                              Delete
                            </button>
                          )}
                        </div>
                      )}
                    </div>
                  </li>
                )
              })}
            </ul>
          )}

          {nextCursor && (
            <button
              type="button"
              className="feed-comments-more"
              disabled={loadingMore}
              onClick={() => void loadPage(nextCursor)}
            >
              {loadingMore ? 'Loading more…' : 'Load more comments'}
            </button>
          )}

          <form className="feed-comment-form" onSubmit={(event) => void handleSubmit(event)}>
            <textarea
              className="feed-comment-input"
              value={draft}
              onChange={(event) => setDraft(event.target.value)}
              maxLength={MAX_COMMENT_LENGTH}
              rows={2}
              placeholder="Write a comment…"
              aria-label="Write a comment"
              required
            />
            <div className="feed-comment-form-footer">
              <span className={`feed-char-count${MAX_COMMENT_LENGTH - draft.length <= 100 ? ' is-near-limit' : ''}`}>
                {draft.length} / {MAX_COMMENT_LENGTH}
              </span>
              <button
                type="submit"
                className="feed-comment-submit"
                disabled={submitting || !draft.trim()}
              >
                {submitting ? 'Posting…' : 'Post comment'}
              </button>
            </div>
          </form>
        </div>
      )}
    </div>
  )
}
