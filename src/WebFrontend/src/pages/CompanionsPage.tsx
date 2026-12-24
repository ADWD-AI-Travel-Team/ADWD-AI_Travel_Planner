import { useCallback, useEffect, useState, type FormEvent } from 'react'
import { Link } from 'react-router-dom'
import {
  discoverCompanions,
  expressInterest,
  getCompanionMatches,
  getDiscoverySetting,
  sendGroupInvitation,
  updateDiscoverySetting,
  withdrawInterest,
  type CompanionCard,
  type CompanionMatch,
} from '../apis/companions'
import { getApiErrorMessage } from '../apis/errors'
import { getGroups, type GroupSummary } from '../apis/groups'
import {
  blockMember,
  createReport,
  getBlockedMembers,
  unblockMember,
  type BlockedMember,
  type ReportReason,
} from '../apis/safety'
import { PlacesHeader } from '../components/PlacesHeader'
import './places.css'
import './feed.css'
import './companions.css'

type Tab = 'discover' | 'matches' | 'blocked'

const REPORT_REASONS: Array<{ value: ReportReason; label: string }> = [
  { value: 'harassment', label: 'Harassment' },
  { value: 'spam', label: 'Spam or scam' },
  { value: 'impersonation', label: 'Impersonation' },
  { value: 'inappropriate-content', label: 'Inappropriate content' },
  { value: 'safety-concern', label: 'Safety concern' },
  { value: 'other', label: 'Other' },
]

function initials(name: string): string {
  const parts = name.trim().split(/\s+/).filter(Boolean)
  if (parts.length === 0) return 'M'
  if (parts.length === 1) return parts[0][0].toUpperCase()
  return `${parts[0][0]}${parts[parts.length - 1][0]}`.toUpperCase()
}

export function CompanionsPage() {
  const [tab, setTab] = useState<Tab>('discover')
  const [optedIn, setOptedIn] = useState<boolean>(false)
  const [settingLoading, setSettingLoading] = useState(true)
  const [toggling, setToggling] = useState(false)

  const [candidates, setCandidates] = useState<CompanionCard[]>([])
  const [matches, setMatches] = useState<CompanionMatch[]>([])
  const [blocked, setBlocked] = useState<BlockedMember[]>([])
  const [groups, setGroups] = useState<GroupSummary[]>([])
  const [selectedGroupByMatch, setSelectedGroupByMatch] = useState<Record<string, string>>({})

  const [loadingList, setLoadingList] = useState(false)
  const [busyId, setBusyId] = useState<string | null>(null)
  const [error, setError] = useState('')
  const [notice, setNotice] = useState('')

  const [reportTarget, setReportTarget] = useState<{ memberId: string; displayName: string } | null>(null)
  const [reportReason, setReportReason] = useState<ReportReason>('harassment')
  const [reportDetails, setReportDetails] = useState('')
  const [reporting, setReporting] = useState(false)

  const loadDiscover = useCallback(async () => {
    setLoadingList(true)
    setError('')
    try {
      const items = await discoverCompanions(20)
      setCandidates(items)
    } catch (cause: unknown) {
      setError(getApiErrorMessage(cause, 'Companion suggestions are temporarily unavailable.'))
    } finally {
      setLoadingList(false)
    }
  }, [])

  const loadMatches = useCallback(async () => {
    setLoadingList(true)
    setError('')
    try {
      const [matchItems, groupList] = await Promise.all([
        getCompanionMatches(),
        getGroups().catch(() => ({ items: [] as GroupSummary[], activeGroupId: null })),
      ])
      setMatches(matchItems)
      setGroups(groupList.items)
    } catch (cause: unknown) {
      setError(getApiErrorMessage(cause, 'Could not load your mutual matches.'))
    } finally {
      setLoadingList(false)
    }
  }, [])

  const loadBlocked = useCallback(async () => {
    setLoadingList(true)
    setError('')
    try {
      setBlocked(await getBlockedMembers())
    } catch (cause: unknown) {
      setError(getApiErrorMessage(cause, 'Could not load your blocked members list.'))
    } finally {
      setLoadingList(false)
    }
  }, [])

  useEffect(() => {
    document.title = 'Companions — AI Travel Planner'
    let active = true
    getDiscoverySetting()
      .then((value) => {
        if (!active) return
        setOptedIn(value)
        if (value) void loadDiscover()
      })
      .catch((cause: unknown) => {
        if (active) setError(getApiErrorMessage(cause, 'Could not load discovery preferences.'))
      })
      .finally(() => {
        if (active) setSettingLoading(false)
      })
    return () => { active = false }
  }, [loadDiscover])

  async function toggleOptIn() {
    if (toggling) return
    setToggling(true)
    setError('')
    setNotice('')
    try {
      const next = await updateDiscoverySetting(!optedIn)
      setOptedIn(next)
      if (next) {
        setNotice('Discovery enabled. Other opted-in travelers can now see your limited card.')
        await loadDiscover()
      } else {
        setCandidates([])
        setMatches([])
        setNotice('Discovery disabled. You are hidden from companion suggestions.')
      }
    } catch (cause: unknown) {
      setError(getApiErrorMessage(cause, 'Could not update your discovery setting.'))
    } finally {
      setToggling(false)
    }
  }

  function switchTab(next: Tab) {
    setTab(next)
    setNotice('')
    if (next === 'discover' && optedIn) void loadDiscover()
    if (next === 'matches' && optedIn) void loadMatches()
    if (next === 'blocked') void loadBlocked()
  }

  async function handleInterest(card: CompanionCard) {
    setBusyId(card.memberId)
    setError('')
    setNotice('')
    try {
      if (card.interestStatus === 'none') {
        const result = await expressInterest(card.memberId)
        setCandidates((cur) =>
          cur.map((item) =>
            item.memberId === card.memberId ? { ...item, interestStatus: result.status } : item,
          ),
        )
        setNotice(
          result.status === 'matched'
            ? `You matched with ${card.displayName}! Open the Matches tab to invite them to a travel group.`
            : `Interest sent to ${card.displayName}. You will match if they also express interest.`,
        )
      } else {
        await withdrawInterest(card.memberId)
        setCandidates((cur) =>
          cur.map((item) =>
            item.memberId === card.memberId ? { ...item, interestStatus: 'none' } : item,
          ),
        )
        setNotice(`Withdrew interest in ${card.displayName}.`)
      }
    } catch (cause: unknown) {
      setError(getApiErrorMessage(cause, 'Could not update interest.'))
    } finally {
      setBusyId(null)
    }
  }

  async function handleBlock(memberId: string, displayName: string) {
    setBusyId(memberId)
    setError('')
    setNotice('')
    try {
      await blockMember(memberId)
      setCandidates((cur) => cur.filter((item) => item.memberId !== memberId))
      setMatches((cur) => cur.filter((item) => item.memberId !== memberId))
      setNotice(`Blocked ${displayName}. You will no longer see each other's cards, moments, or comments.`)
    } catch (cause: unknown) {
      setError(getApiErrorMessage(cause, 'Could not block this member.'))
    } finally {
      setBusyId(null)
    }
  }

  async function handleUnblock(memberId: string, displayName: string) {
    setBusyId(memberId)
    setError('')
    setNotice('')
    try {
      await unblockMember(memberId)
      setBlocked((cur) => cur.filter((item) => item.memberId !== memberId))
      setNotice(`Unblocked ${displayName}.`)
    } catch (cause: unknown) {
      setError(getApiErrorMessage(cause, 'Could not unblock this member.'))
    } finally {
      setBusyId(null)
    }
  }

  async function handleSendInvite(match: CompanionMatch) {
    const groupId = selectedGroupByMatch[match.memberId] || groups[0]?.groupId
    if (!groupId) {
      setError('Create a travel group first before inviting a companion.')
      return
    }
    setBusyId(match.memberId)
    setError('')
    setNotice('')
    try {
      const invite = await sendGroupInvitation(match.memberId, groupId)
      setMatches((cur) =>
        cur.map((item) =>
          item.memberId === match.memberId
            ? { ...item, groupInvitations: [invite, ...item.groupInvitations] }
            : item,
        ),
      )
      setNotice(`Sent a travel-group invitation for “${invite.groupName}” to ${match.displayName}.`)
    } catch (cause: unknown) {
      setError(getApiErrorMessage(cause, 'Could not send group invitation.'))
    } finally {
      setBusyId(null)
    }
  }

  async function submitReport(event: FormEvent<HTMLFormElement>) {
    event.preventDefault()
    if (!reportTarget || reporting) return
    setReporting(true)
    setError('')
    setNotice('')
    try {
      await createReport({
        targetType: 'member',
        targetId: reportTarget.memberId,
        reason: reportReason,
        details: reportDetails,
      })
      setNotice('Your report was sent for administrator review. It does not block this member automatically.')
      setReportTarget(null)
      setReportDetails('')
    } catch (cause: unknown) {
      setError(getApiErrorMessage(cause, 'Could not submit report.'))
    } finally {
      setReporting(false)
    }
  }

  return (
    <div className="comp-shell">
      <PlacesHeader />

      <main className="comp-main">
        <section className="comp-hero" aria-labelledby="companions-title">
          <div className="comp-hero-inner">
            <div className="comp-hero-copy">
              <p className="comp-eyebrow">
                <span className="material-symbols-outlined" aria-hidden="true">diversity_3</span>
                Privacy-first discovery
              </p>
              <h1 id="companions-title">Travel companions</h1>
              <p>
                Discover only members who explicitly opted in, scored by shared travel interests.
                Match mutually to invite each other into an existing travel group.
              </p>
            </div>

            <div className="comp-toggle-card">
              <div className="comp-toggle-copy">
                <strong>{optedIn ? 'Discovery is ON' : 'Discovery is OFF'}</strong>
                <span>
                  {settingLoading
                    ? 'Checking preference…'
                    : optedIn
                      ? 'Visible to other opted-in members'
                      : 'Hidden from all companion searches'}
                </span>
              </div>
              <button
                type="button"
                role="switch"
                aria-checked={optedIn}
                aria-label="Toggle companion discovery"
                className={`comp-switch${optedIn ? ' is-on' : ''}`}
                disabled={settingLoading || toggling}
                onClick={() => void toggleOptIn()}
              >
                <span className="comp-switch-thumb" />
              </button>
            </div>
          </div>
        </section>

        <div className="comp-content">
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

          {notice && (
            <div className="feed-alert feed-alert-success" role="status">
              <div className="feed-alert-content">
                <span className="material-symbols-outlined" aria-hidden="true">check_circle</span>
                <span>{notice}</span>
              </div>
              <button type="button" className="feed-alert-dismiss" onClick={() => setNotice('')}>
                Dismiss
              </button>
            </div>
          )}

          <div className="comp-tabs">
            <div className="comp-tab-group" role="tablist" aria-label="Companion views">
              <button
                type="button"
                role="tab"
                aria-selected={tab === 'discover'}
                className={`comp-tab${tab === 'discover' ? ' is-active' : ''}`}
                onClick={() => switchTab('discover')}
              >
                <span className="material-symbols-outlined" aria-hidden="true">explore</span>
                Discover
              </button>
              <button
                type="button"
                role="tab"
                aria-selected={tab === 'matches'}
                className={`comp-tab${tab === 'matches' ? ' is-active' : ''}`}
                onClick={() => switchTab('matches')}
              >
                <span className="material-symbols-outlined" aria-hidden="true">handshake</span>
                Matches &amp; invites
              </button>
              <button
                type="button"
                role="tab"
                aria-selected={tab === 'blocked'}
                className={`comp-tab${tab === 'blocked' ? ' is-active' : ''}`}
                onClick={() => switchTab('blocked')}
              >
                <span className="material-symbols-outlined" aria-hidden="true">block</span>
                Blocked
              </button>
            </div>

            {tab !== 'blocked' && optedIn && (
              <button
                type="button"
                className="comp-btn"
                disabled={loadingList}
                onClick={() => void (tab === 'discover' ? loadDiscover() : loadMatches())}
              >
                <span className="material-symbols-outlined" aria-hidden="true">refresh</span>
                Refresh
              </button>
            )}
          </div>

          {tab === 'discover' && (
            !optedIn ? (
              <section className="comp-empty">
                <h2>Opt in to discover companions</h2>
                <p>
                  Companion discovery defaults to off. Toggle <strong>Discovery</strong> on above
                  to view other opted-in members and their AI interest match scores.
                </p>
              </section>
            ) : loadingList ? (
              <p>Scoring opted-in companions…</p>
            ) : candidates.length === 0 ? (
              <section className="comp-empty">
                <h2>No opted-in companions yet</h2>
                <p>Check back soon or update your travel interests in your profile to improve future match scores.</p>
                <Link className="comp-btn" to="/profile">Edit interests</Link>
              </section>
            ) : (
              <div className="comp-grid">
                {candidates.map((card) => (
                  <article key={card.memberId} className="comp-card">
                    <div className="comp-card-head">
                      <div className="comp-card-identity">
                        <span className="comp-avatar" aria-hidden="true">{initials(card.displayName)}</span>
                        <div>
                          <h3>{card.displayName}</h3>
                          <small>Opted-in traveler</small>
                        </div>
                      </div>
                      <div className="comp-score-pill" title="Advisory interest overlap score">
                        <strong>{card.matchScore}</strong>
                        <span>Match</span>
                      </div>
                    </div>

                    <div className="comp-chips">
                      {card.interests.length === 0 ? (
                        <span className="comp-chip">No interests listed</span>
                      ) : (
                        card.interests.map((interest) => (
                          <span key={interest} className="comp-chip">{interest}</span>
                        ))
                      )}
                    </div>

                    <div className="comp-card-actions">
                      <button
                        type="button"
                        className={`comp-btn${card.interestStatus === 'matched' ? ' comp-btn-matched' : card.interestStatus === 'none' ? ' comp-btn-primary' : ''}`}
                        disabled={busyId === card.memberId}
                        onClick={() => void handleInterest(card)}
                      >
                        {card.interestStatus === 'matched'
                          ? 'Matched'
                          : card.interestStatus === 'pending'
                            ? 'Interest sent'
                            : 'Interested'}
                      </button>
                      <div className="comp-safety-actions">
                        <button
                          type="button"
                          className="comp-btn comp-btn-subtle"
                          onClick={() => {
                            setReportTarget({ memberId: card.memberId, displayName: card.displayName })
                            setReportReason('harassment')
                            setReportDetails('')
                          }}
                        >
                          Report
                        </button>
                        <button
                          type="button"
                          className="comp-btn comp-btn-subtle comp-btn-danger"
                          disabled={busyId === card.memberId}
                          onClick={() => void handleBlock(card.memberId, card.displayName)}
                        >
                          Block
                        </button>
                      </div>
                    </div>
                  </article>
                ))}
              </div>
            )
          )}

          {tab === 'matches' && (
            !optedIn ? (
              <section className="comp-empty">
                <h2>Opt in to view matches</h2>
                <p>Matches are only visible while companion discovery is turned on.</p>
              </section>
            ) : loadingList ? (
              <p>Loading your mutual matches…</p>
            ) : matches.length === 0 ? (
              <section className="comp-empty">
                <h2>No mutual matches yet</h2>
                <p>
                  Express interest in someone on the <strong>Discover</strong> tab. Once both of you
                  opt in to match, you can invite each other to an existing travel group.
                </p>
              </section>
            ) : (
              <div className="comp-grid">
                {matches.map((match) => (
                  <article key={match.memberId} className="comp-card">
                    <div className="comp-card-head">
                      <div className="comp-card-identity">
                        <span className="comp-avatar" aria-hidden="true">{initials(match.displayName)}</span>
                        <div>
                          <h3>{match.displayName}</h3>
                          <small>Matched {new Date(match.matchedAt).toLocaleDateString()}</small>
                        </div>
                      </div>
                      <span className="comp-btn comp-btn-matched" style={{ cursor: 'default' }}>
                        Matched
                      </span>
                    </div>

                    <div className="comp-chips">
                      {match.interests.map((interest) => (
                        <span key={interest} className="comp-chip">{interest}</span>
                      ))}
                    </div>

                    <div className="comp-invite-box">
                      <strong style={{ fontSize: 13 }}>Invite to a travel group</strong>
                      {groups.length === 0 ? (
                        <Link className="comp-btn" to="/groups">Create a group first</Link>
                      ) : (
                        <div className="comp-invite-row">
                          <select
                            aria-label="Choose a travel group"
                            value={selectedGroupByMatch[match.memberId] || groups[0].groupId}
                            onChange={(event) =>
                              setSelectedGroupByMatch((cur) => ({
                                ...cur,
                                [match.memberId]: event.target.value,
                              }))
                            }
                          >
                            {groups.map((group) => (
                              <option key={group.groupId} value={group.groupId}>
                                {group.name}
                              </option>
                            ))}
                          </select>
                          <button
                            type="button"
                            className="comp-btn comp-btn-primary"
                            disabled={busyId === match.memberId}
                            onClick={() => void handleSendInvite(match)}
                          >
                            Invite
                          </button>
                        </div>
                      )}

                      {match.groupInvitations.map((invite) => (
                        <div key={invite.inviteId} className="comp-invite-item">
                          <span>
                            <strong>{invite.groupName}</strong> ·{' '}
                            {invite.sentByMe ? 'Sent by you' : 'Invited you'}
                          </span>
                          <a href={invite.invitationUrl} target="_blank" rel="noreferrer">
                            Open invite
                          </a>
                        </div>
                      ))}
                    </div>

                    <div className="comp-card-actions">
                      <button
                        type="button"
                        className="comp-btn comp-btn-subtle"
                        onClick={() => {
                          setReportTarget({ memberId: match.memberId, displayName: match.displayName })
                          setReportReason('harassment')
                          setReportDetails('')
                        }}
                      >
                        Report
                      </button>
                      <button
                        type="button"
                        className="comp-btn comp-btn-subtle comp-btn-danger"
                        disabled={busyId === match.memberId}
                        onClick={() => void handleBlock(match.memberId, match.displayName)}
                      >
                        Block
                      </button>
                    </div>
                  </article>
                ))}
              </div>
            )
          )}

          {tab === 'blocked' && (
            loadingList ? (
              <p>Loading blocked members…</p>
            ) : blocked.length === 0 ? (
              <section className="comp-empty">
                <h2>No blocked members</h2>
                <p>Members you block are hidden in both directions across companions, moments, and comments.</p>
              </section>
            ) : (
              <div className="comp-grid">
                {blocked.map((item) => (
                  <article key={item.memberId} className="comp-card">
                    <div className="comp-card-head">
                      <div className="comp-card-identity">
                        <span className="comp-avatar" aria-hidden="true">{initials(item.displayName)}</span>
                        <div>
                          <h3>{item.displayName}</h3>
                          <small>Blocked {new Date(item.blockedAt).toLocaleDateString()}</small>
                        </div>
                      </div>
                      <button
                        type="button"
                        className="comp-btn"
                        disabled={busyId === item.memberId}
                        onClick={() => void handleUnblock(item.memberId, item.displayName)}
                      >
                        Unblock
                      </button>
                    </div>
                  </article>
                ))}
              </div>
            )
          )}
        </div>
      </main>

      {reportTarget && (
        <div
          className="comp-modal-backdrop"
          onMouseDown={(event) => {
            if (event.target === event.currentTarget && !reporting) setReportTarget(null)
          }}
        >
          <form className="comp-modal" role="dialog" aria-modal="true" onSubmit={(event) => void submitReport(event)}>
            <h2>Report {reportTarget.displayName}</h2>
            <p>
              Reports are confidential and sent to administrators for review. Submitting a report
              does not block this member automatically.
            </p>
            <select
              aria-label="Report reason"
              value={reportReason}
              onChange={(event) => setReportReason(event.target.value as ReportReason)}
            >
              {REPORT_REASONS.map((option) => (
                <option key={option.value} value={option.value}>{option.label}</option>
              ))}
            </select>
            <textarea
              rows={3}
              maxLength={500}
              placeholder="Optional context for administrators (max 500 characters)…"
              value={reportDetails}
              onChange={(event) => setReportDetails(event.target.value)}
            />
            <div className="comp-modal-actions">
              <button type="button" className="comp-btn" disabled={reporting} onClick={() => setReportTarget(null)}>
                Cancel
              </button>
              <button type="submit" className="comp-btn comp-btn-primary" disabled={reporting}>
                {reporting ? 'Submitting…' : 'Submit report'}
              </button>
            </div>
          </form>
        </div>
      )}
    </div>
  )
}
