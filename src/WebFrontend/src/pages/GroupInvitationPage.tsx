import { useEffect, useMemo, useRef, useState } from 'react'
import { Link, useLocation, useNavigate } from 'react-router-dom'
import axios from 'axios'
import {
  acceptInvitation,
  newIdempotencyKey,
  previewInvitation,
  type GroupDetail,
  type InvitationPreview,
} from '../apis/groups'
import { getApiErrorMessage } from '../apis/errors'
import { GroupsHeader } from '../components/GroupsHeader'
import { useAuth } from '../contexts/useAuth'

type PreviewState = 'loading' | 'ready' | 'unavailable' | 'error'

function problemCode(error: unknown) {
  return axios.isAxiosError<{ code?: string }>(error)
    ? error.response?.data?.code
    : undefined
}

export function GroupInvitationPage() {
  const location = useLocation()
  const navigate = useNavigate()
  const { status: authStatus } = useAuth()
  const token = useMemo(
    () => new URLSearchParams(location.hash.slice(1)).get('token'),
    [location.hash],
  )
  const [previewState, setPreviewState] = useState<PreviewState>('loading')
  const [preview, setPreview] = useState<InvitationPreview | null>(null)
  const [previewToken, setPreviewToken] = useState<string | null>(null)
  const [error, setError] = useState('')
  const [isJoining, setIsJoining] = useState(false)
  const [joinedGroup, setJoinedGroup] = useState<GroupDetail | null>(null)
  const [joinedToken, setJoinedToken] = useState<string | null>(null)
  const [wasAlreadyMember, setWasAlreadyMember] = useState(false)
  const acceptMutation = useRef<{ token: string; key: string } | null>(null)

  useEffect(() => {
    document.title = 'Group invitation — AI Travel Planner'
  }, [])

  useEffect(() => {
    if (location.hash) {
      window.history.replaceState(
        window.history.state,
        '',
        `${location.pathname}${location.search}`,
      )
    }
  }, [location.hash, location.pathname, location.search])

  useEffect(() => {
    let active = true
    if (!token) return () => { active = false }

    previewInvitation(token)
      .then((result) => {
        if (!active) return
        setPreview(result)
        setPreviewToken(token)
        setError('')
        setPreviewState('ready')
      })
      .catch((requestError: unknown) => {
        if (!active) return
        const code = problemCode(requestError)
        setPreviewToken(token)
        if (code === 'invitation-unavailable' || code === 'invalid-token-format') {
          setPreviewState('unavailable')
          setError('This invitation link is unavailable. Ask the group creator for a new link.')
        } else {
          setPreviewState('error')
          setError(getApiErrorMessage(requestError, 'Could not load this invitation. Try again.'))
        }
      })

    return () => { active = false }
  }, [token])

  async function joinGroup() {
    if (!token) return
    if (authStatus !== 'authenticated') {
      navigate('/sign-in', {
        state: {
          from: {
            pathname: location.pathname,
            search: location.search,
            hash: `#token=${encodeURIComponent(token)}`,
          },
        },
      })
      return
    }

    if (acceptMutation.current?.token !== token) {
      acceptMutation.current = { token, key: newIdempotencyKey() }
    }
    setIsJoining(true)
    setError('')
    try {
      const result = await acceptInvitation(token, acceptMutation.current.key)
      setJoinedGroup(result.detail)
      setJoinedToken(token)
      setWasAlreadyMember(result.status === 200)
      acceptMutation.current = null
    } catch (requestError) {
      setError(getApiErrorMessage(requestError, 'Could not join this group. Retry the same action.'))
    } finally {
      setIsJoining(false)
    }
  }

  const hasCurrentPreview = token !== null && previewToken === token
  const currentPreviewState = !token
    ? 'unavailable'
    : hasCurrentPreview ? previewState : 'loading'
  const currentPreview = hasCurrentPreview ? preview : null
  const currentError = !token
    ? 'This invitation link is unavailable. Ask the group creator for a new link.'
    : hasCurrentPreview ? error : ''
  const currentJoinedGroup = joinedToken === token ? joinedGroup : null
  const unavailable = currentPreviewState === 'unavailable'

  return (
    <div className="profile-shell">
      <GroupsHeader />
      <main className="f3-invitation-workspace">
        {currentPreviewState === 'loading' ? (
          <section className="f3-invitation-card" aria-busy="true" aria-live="polite">
            <h1>Loading invitation…</h1>
          </section>
        ) : currentJoinedGroup ? (
          <section className="f3-invitation-card">
            <div className="f3-invitation-icon f3-icon-success"><span className="material-symbols-outlined" aria-hidden="true">check_circle</span></div>
            <div>
              <h1>{wasAlreadyMember ? 'You are already a member' : `You joined ${currentJoinedGroup.name}`}</h1>
              <p>{wasAlreadyMember
                ? 'Your existing membership and budget settings were kept unchanged.'
                : 'You can now review the group and configure only your own cap.'}</p>
            </div>
            <div className="f3-invitation-actions">
              <Link className="f3-button f3-button-primary" to={`/groups/${encodeURIComponent(currentJoinedGroup.groupId)}`}>Open group details</Link>
              <Link className="f3-button f3-button-secondary" to="/groups">Back to My groups</Link>
            </div>
          </section>
        ) : unavailable ? (
          <section className="f3-invitation-card" role="alert">
            <div className="f3-invitation-icon f3-icon-error"><span className="material-symbols-outlined" aria-hidden="true">link_off</span></div>
            <div>
              <h1>Invitation unavailable</h1>
              <p>{currentError}</p>
            </div>
            <div className="f3-invitation-actions">
              <Link className="f3-button f3-button-primary" to="/groups">Go to My groups</Link>
              <Link className="f3-button f3-button-secondary" to="/places">Browse places</Link>
            </div>
          </section>
        ) : (
          <section className="f3-invitation-card">
            <h1>Join group invitation</h1>
            <p>Opening an invitation does not join automatically. Review the group information and explicitly choose Join group if you want to proceed.</p>
            {currentError && <div className="f3-banner f3-banner-error" role="alert">{currentError}</div>}
            {currentPreviewState === 'error' && <button className="f3-button f3-button-secondary" type="button" onClick={() => {
              setPreviewToken(null)
              setPreviewState('loading')
              if (token) void previewInvitation(token).then((result) => {
                setPreview(result)
                setPreviewToken(token)
                setPreviewState('ready')
                setError('')
              }).catch((requestError: unknown) => {
                const code = problemCode(requestError)
                setPreviewToken(token)
                setPreviewState(code === 'invitation-unavailable' || code === 'invalid-token-format' ? 'unavailable' : 'error')
                setError(code === 'invitation-unavailable' || code === 'invalid-token-format'
                  ? 'This invitation link is unavailable. Ask the group creator for a new link.'
                  : getApiErrorMessage(requestError, 'Could not load this invitation. Try again.'))
              })
            }}>Retry preview</button>}
            {currentPreview && (
              <>
                <span className={`f3-pill ${currentPreview.joinAvailable ? 'f3-pill-ready' : 'f3-pill-pending'}`}>
                  {currentPreview.joinAvailable ? 'Invitation available' : 'Group is full'}
                </span>
                <div className="f3-invite-preview">
                  <div className="f3-panel-heading">
                    <h2>{currentPreview.groupName}</h2>
                    <span>{currentPreview.memberCount} of {currentPreview.maxMembers} members</span>
                  </div>
                  <dl className="f3-invite-facts">
                    <div><dt>Members</dt><dd>{currentPreview.memberCount}</dd></div>
                    <div><dt>Link expires</dt><dd>{new Date(currentPreview.expiresAt).toLocaleString()}</dd></div>
                  </dl>
                </div>
                <p className="f3-muted">The preview does not show member names or private budget information.</p>
                {!currentPreview.joinAvailable && <div className="f3-banner f3-banner-warning" role="status">This group is full.</div>}
                <div className="f3-invitation-actions">
                  <Link className="f3-button f3-button-secondary" to="/places">Cancel</Link>
                  <button
                    className="f3-button f3-button-primary"
                    type="button"
                    disabled={isJoining || !currentPreview.joinAvailable || authStatus === 'loading'}
                    onClick={() => void joinGroup()}
                  >
                    {isJoining ? 'Joining…' : authStatus === 'authenticated' ? 'Join group' : 'Sign in to join'}
                  </button>
                </div>
              </>
            )}
          </section>
        )}
      </main>
    </div>
  )
}
