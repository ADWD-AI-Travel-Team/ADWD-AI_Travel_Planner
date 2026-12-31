import { useCallback, useEffect, useRef, useState, type FormEvent } from 'react'
import { Link, useParams } from 'react-router-dom'
import axios from 'axios'
import {
  createOrRotateInvitation,
  getActiveGroup,
  getGroup,
  getGroupSavedPlans,
  newIdempotencyKey,
  pinGroupPlan,
  revokeInvitation,
  setActiveGroup,
  updateGroupTotal,
  updateOwnCap,
  type GroupDetail,
  type GroupSavedPlans,
} from '../apis/groups'
import { getApiErrorMessage } from '../apis/errors'
import { GroupsHeader } from '../components/GroupsHeader'

function formatVnd(value: number | null) {
  return value === null ? 'Not configured' : `${value.toLocaleString('vi-VN')} ₫`
}

function errorCode(error: unknown) {
  return axios.isAxiosError<{ code?: string }>(error)
    ? error.response?.data?.code
    : undefined
}

export function GroupDetailPage() {
  const { groupId } = useParams()
  const [group, setGroup] = useState<GroupDetail | null>(null)
  const [activeGroupId, setActiveGroupId] = useState<string | null>(null)
  const [draftTotal, setDraftTotal] = useState('')
  const [draftCap, setDraftCap] = useState('')
  const [isLoading, setIsLoading] = useState(true)
  const [savedPlans, setSavedPlans] = useState<GroupSavedPlans | null>(null)
  const [isPinning, setIsPinning] = useState<string | null>(null)
  const [isSavingTotal, setIsSavingTotal] = useState(false)
  const [isSavingCap, setIsSavingCap] = useState(false)
  const [isChangingInvitation, setIsChangingInvitation] = useState(false)
  const [isSettingActive, setIsSettingActive] = useState(false)
  const [pageError, setPageError] = useState('')
  const [banner, setBanner] = useState<{ type: 'success' | 'warning' | 'error'; text: string } | null>(null)
  const [invitationUrl, setInvitationUrl] = useState('')
  const [invitationExpiresAt, setInvitationExpiresAt] = useState('')
  const [copyError, setCopyError] = useState('')
  const totalMutation = useRef<{ fingerprint: string; key: string } | null>(null)
  const capMutation = useRef<{ fingerprint: string; key: string } | null>(null)
  const invitationMutation = useRef<{ operation: 'create' | 'revoke'; key: string } | null>(null)
  const activeMutation = useRef<string | null>(null)

  const loadSavedPlans = useCallback(async (targetGroupId: string) => {
    try {
      setSavedPlans(await getGroupSavedPlans(targetGroupId))
    } catch {
      setSavedPlans(null)
    }
  }, [])

  const loadGroup = useCallback(async (resetDrafts: boolean) => {
    if (!groupId) return
    try {
      const [currentGroup, currentActiveGroupId] = await Promise.all([
        getGroup(groupId),
        getActiveGroup(),
      ])
      setGroup(currentGroup)
      setActiveGroupId(currentActiveGroupId)
      if (resetDrafts) {
        setDraftTotal(currentGroup.totalBudgetVnd?.toString() ?? '')
        setDraftCap(currentGroup.currentMemberCapVnd?.toString() ?? '')
      }
      await loadSavedPlans(groupId)
    } catch (requestError) {
      setPageError(getApiErrorMessage(requestError, 'Could not load this group.'))
    } finally {
      setIsLoading(false)
    }
  }, [groupId, loadSavedPlans])

  useEffect(() => {
    document.title = 'Group details — AI Travel Planner'
    if (!groupId) return
    let active = true
    Promise.all([getGroup(groupId), getActiveGroup(), getGroupSavedPlans(groupId)])
      .then(([currentGroup, currentActiveGroupId, currentPlans]) => {
        if (!active) return
        setGroup(currentGroup)
        setActiveGroupId(currentActiveGroupId)
        setSavedPlans(currentPlans)
        setDraftTotal(currentGroup.totalBudgetVnd?.toString() ?? '')
        setDraftCap(currentGroup.currentMemberCapVnd?.toString() ?? '')
      })
      .catch((requestError: unknown) => {
        if (active) setPageError(getApiErrorMessage(requestError, 'Could not load this group.'))
      })
      .finally(() => {
        if (active) setIsLoading(false)
      })

    return () => { active = false }
  }, [groupId])

  async function saveTotal(event: FormEvent<HTMLFormElement>) {
    event.preventDefault()
    if (!group || !groupId) return
    const value = Number(draftTotal)
    if (!draftTotal.trim() || !Number.isSafeInteger(value) || value < 0 || value > 1_000_000_000) {
      setBanner({ type: 'error', text: 'Enter a whole VND group total from 0 to 1,000,000,000.' })
      return
    }

    const fingerprint = JSON.stringify([value, group.revision])
    if (totalMutation.current?.fingerprint !== fingerprint) {
      totalMutation.current = { fingerprint, key: newIdempotencyKey() }
    }

    setIsSavingTotal(true)
    setBanner(null)
    try {
      const updated = await updateGroupTotal(groupId, value, group.revision, totalMutation.current.key)
      totalMutation.current = null
      setGroup(updated)
      setDraftTotal(updated.totalBudgetVnd?.toString() ?? '')
      setBanner({ type: 'success', text: 'Group total budget saved.' })
    } catch (requestError) {
      if (errorCode(requestError) === 'stale-revision') {
        setBanner({ type: 'warning', text: 'The group changed while you were editing. The latest values have been reloaded; review and save again.' })
        await loadGroup(false)
      } else {
        setBanner({ type: 'error', text: getApiErrorMessage(requestError, 'Could not save the group total. Your input is preserved.') })
      }
    } finally {
      setIsSavingTotal(false)
    }
  }

  async function saveCap(event: FormEvent<HTMLFormElement>) {
    event.preventDefault()
    if (!group || !groupId) return
    const value = draftCap.trim() === '' ? null : Number(draftCap)
    if (value !== null && (!Number.isSafeInteger(value) || value < 0 || value > 1_000_000_000)) {
      setBanner({ type: 'error', text: 'Enter a whole VND cap from 0 to 1,000,000,000, or leave it blank.' })
      return
    }

    const fingerprint = JSON.stringify([value, group.revision])
    if (capMutation.current?.fingerprint !== fingerprint) {
      capMutation.current = { fingerprint, key: newIdempotencyKey() }
    }

    setIsSavingCap(true)
    setBanner(null)
    try {
      const updated = await updateOwnCap(groupId, value, group.revision, capMutation.current.key)
      capMutation.current = null
      setGroup(updated)
      setDraftCap(updated.currentMemberCapVnd?.toString() ?? '')
      setBanner({ type: 'success', text: 'Your personal cap was saved.' })
    } catch (requestError) {
      if (errorCode(requestError) === 'stale-revision') {
        setBanner({ type: 'warning', text: 'The group changed while you were editing. The latest values have been reloaded; review and save again.' })
        await loadGroup(false)
      } else {
        setBanner({ type: 'error', text: getApiErrorMessage(requestError, 'Could not save your cap. Your input is preserved.') })
      }
    } finally {
      setIsSavingCap(false)
    }
  }

  async function changeInvitation(operation: 'create' | 'revoke') {
    if (!groupId) return
    if (invitationMutation.current?.operation !== operation) {
      invitationMutation.current = { operation, key: newIdempotencyKey() }
    }

    setIsChangingInvitation(true)
    setBanner(null)
    try {
      if (operation === 'create') {
        const invitation = await createOrRotateInvitation(groupId, invitationMutation.current.key)
        setInvitationUrl(invitation.invitationUrl)
        setInvitationExpiresAt(invitation.expiresAt)
        setCopyError('')
        setBanner({ type: 'success', text: 'Invitation link created. Replacing it invalidates the previous link.' })
      } else {
        await revokeInvitation(groupId, invitationMutation.current.key)
        setInvitationUrl('')
        setInvitationExpiresAt('')
        setBanner({ type: 'success', text: 'The current invitation was revoked.' })
      }
      invitationMutation.current = null
    } catch (requestError) {
      setBanner({ type: 'error', text: getApiErrorMessage(requestError, 'Could not update the invitation. Retry the same action.') })
    } finally {
      setIsChangingInvitation(false)
    }
  }

  async function copyInvitation() {
    setCopyError('')
    try {
      await navigator.clipboard.writeText(invitationUrl)
    } catch {
      setCopyError('Clipboard access is unavailable. Select and copy the invitation link manually.')
    }
  }

  async function makeActive() {
    if (!groupId) return
    activeMutation.current ??= newIdempotencyKey()
    setIsSettingActive(true)
    setBanner(null)
    try {
      setActiveGroupId(await setActiveGroup(groupId, activeMutation.current))
      activeMutation.current = null
      setBanner({ type: 'success', text: 'Active group updated.' })
    } catch (requestError) {
      setBanner({ type: 'error', text: getApiErrorMessage(requestError, 'Could not update the active group. Retry the same selection.') })
    } finally {
      setIsSettingActive(false)
    }
  }

  async function pinPlan(scheduleId: string | null) {
    if (!groupId || !savedPlans) return
    setIsPinning(scheduleId ?? '__unpin__')
    setBanner(null)
    try {
      await pinGroupPlan(groupId, scheduleId, savedPlans.groupRevision)
      await loadGroup(false)
      setBanner({
        type: 'success',
        text: scheduleId
          ? 'This plan is now pinned for the group. Every member can open and edit its working copy.'
          : 'No plan is pinned for the group.',
      })
    } catch (requestError) {
      if (errorCode(requestError) === 'stale-revision') {
        setBanner({ type: 'warning', text: 'The group changed while you were choosing a plan. Reloading the latest plans.' })
        await loadGroup(false)
      } else {
        setBanner({ type: 'error', text: getApiErrorMessage(requestError, 'Could not update the pinned plan.') })
      }
    } finally {
      setIsPinning(null)
    }
  }

  const isCreator = group?.role === 'creator'
  const unconfiguredCount = group?.members.filter((member) => member.capVnd === null).length ?? 0

  return (
    <div className="profile-shell">
      <GroupsHeader />
      <main className="places-workspace f3-workspace">
        <Link className="f3-back-link" to="/groups">← Back to My groups</Link>
        {isLoading ? (
          <div className="f3-detail-grid" aria-label="Loading group details" aria-busy="true">
            <div className="f3-card f3-skeleton"><span /><span /><span /><span /></div>
            <div className="f3-card f3-skeleton"><span /><span /><span /></div>
          </div>
        ) : pageError || !group ? (
          <div className="f3-banner f3-banner-error" role="alert">
            {pageError || 'This group is unavailable.'}
            <button type="button" className="f3-text-button" onClick={() => {
              setPageError('')
              setIsLoading(true)
              void loadGroup(true)
            }}>Retry</button>
          </div>
        ) : (
          <>
            <header className="f3-page-heading f3-detail-heading">
              <div>
                <h1>{group.name}</h1>
                <p>Group budgets are reusable. Changing the active group does not retarget an existing planning session.</p>
              </div>
              <div className="f3-heading-actions">
                <span className={`f3-pill ${isCreator ? '' : 'f3-pill-ready'}`}>Your role: {group.role}</span>
                {activeGroupId === group.groupId
                  ? <span className="f3-pill f3-pill-active">★ Active group</span>
                  : <button className="f3-button f3-button-secondary" type="button" disabled={isSettingActive} onClick={() => void makeActive()}>
                    {isSettingActive ? 'Saving…' : 'Set as active'}
                  </button>}
              </div>
            </header>

            {banner && <div className={`f3-banner f3-banner-${banner.type}`} role={banner.type === 'success' ? 'status' : 'alert'}>{banner.text}</div>}

            <div className="f3-detail-grid">
              <div className="f3-detail-main">
                <section className="f3-card f3-panel">
                  <div className="f3-panel-heading">
                    <h2>Trip budget &amp; cap rules</h2>
                    <span className={`f3-pill ${group.budgetReady ? 'f3-pill-ready' : 'f3-pill-pending'}`}>
                      {group.budgetReady ? '✓ Budgets ready' : `Incomplete (${unconfiguredCount} cap${unconfiguredCount === 1 ? '' : 's'} unset)`}
                    </span>
                  </div>
                  <div className="f3-metrics">
                    <div><span>Group total budget</span><strong>{formatVnd(group.totalBudgetVnd)}</strong><small>Independent of the sum of caps</small></div>
                    <div><span>Lowest member cap</span><strong>{formatVnd(group.lowestMemberCapVnd)}</strong><small>0 ₫ is a configured value</small></div>
                    <div><span>Configuration status</span><strong>{group.members.length - unconfiguredCount} of {group.members.length} set</strong><small>{group.budgetReady ? 'Ready for group planning' : 'Waiting on unset caps'}</small></div>
                  </div>
                  <div className="f3-rule-note">
                    <strong>How group totals and member caps work</strong>
                    <p>The group total is separate from individual caps.</p>
                  </div>
                  <div className="f3-edit-section">
                    <div className="f3-panel-heading">
                      <h3>Edit group total budget</h3>
                      <span>{isCreator ? 'Creator permission' : 'Read-only · creator only'}</span>
                    </div>
                    {isCreator ? (
                      <form className="f3-inline-form" onSubmit={(event) => void saveTotal(event)}>
                        <label>Total group budget (VND)
                          <input min={0} max={1_000_000_000} step={1} type="number" value={draftTotal} onChange={(event) => setDraftTotal(event.target.value)} />
                        </label>
                        <button className="f3-button f3-button-primary" type="submit" disabled={isSavingTotal}>{isSavingTotal ? 'Saving…' : 'Save group total'}</button>
                      </form>
                    ) : <p className="f3-muted">Only the group creator can edit the group total.</p>}
                  </div>
                </section>

                <section className="f3-card f3-panel">
                  <div className="f3-panel-heading">
                    <div><h2>Members &amp; personal caps</h2><p>Each member can edit only their own cap.</p></div>
                    <span className="f3-pill">{group.memberCount} members</span>
                  </div>
                  <div className="f3-table-wrap">
                    <table className="f3-members-table">
                      <thead><tr><th>Member</th><th>Role</th><th>Personal cap</th><th>Access</th></tr></thead>
                      <tbody>{group.members.map((member, index) => (
                        <tr key={`${member.role}-${index}`}>
                          <td>{member.displayName}{member.isCurrentMember ? ' (You)' : ''}</td>
                          <td>{member.role}</td>
                          <td>{member.capVnd === null ? <span className="f3-pill f3-pill-pending">Not configured</span> : formatVnd(member.capVnd)}</td>
                          <td>{member.isCurrentMember ? 'Editable (yours)' : 'Read-only'}</td>
                        </tr>
                      ))}</tbody>
                    </table>
                  </div>
                  <form className="f3-own-cap-form" onSubmit={(event) => void saveCap(event)}>
                    <label htmlFor="f3-own-cap">Your personal cap (VND)</label>
                    <p>Leave blank to show “Not configured”; zero is a valid cap.</p>
                    <div className="f3-inline-form">
                      <input id="f3-own-cap" min={0} max={1_000_000_000} step={1} type="number" value={draftCap} onChange={(event) => setDraftCap(event.target.value)} placeholder="Not configured" />
                      <button className="f3-button f3-button-primary" type="submit" disabled={isSavingCap}>{isSavingCap ? 'Saving…' : 'Save my cap'}</button>
                      <button className="f3-button f3-button-secondary" type="button" onClick={() => setDraftCap('')}>Clear</button>
                    </div>
                  </form>
                </section>

                <section className="f3-card f3-panel" aria-label="Saved group plans">
                  <div className="f3-panel-heading">
                    <div>
                      <h2>Saved plans</h2>
                      <p>Published plans visible to every member. Pin one plan so the group knows which schedule to open and edit.</p>
                    </div>
                    <span className={`f3-pill ${savedPlans?.pinnedScheduleId ? 'f3-pill-ready' : 'f3-pill-pending'}`}>
                      {savedPlans?.pinnedScheduleId ? '★ Plan pinned' : 'No pinned plan'}
                    </span>
                  </div>
                  {!savedPlans || savedPlans.items.length === 0 ? (
                    <p className="f3-muted">No saved plans yet. Finish a private draft with “Save to group” to publish one.</p>
                  ) : (
                    <>
                      <div>
                        {savedPlans.items.map((plan) => (
                          <div key={plan.scheduleId} className="f3-copy-row" style={{ marginBottom: '0.75rem' }}>
                            <div>
                              <strong>{plan.ownerAlias}</strong>
                              {' · '}
                              <span>{plan.dayCount} {plan.dayCount === 1 ? 'day' : 'days'} · {plan.stopCount} stops · saved rev-{plan.savedRevision}</span>
                              {plan.isPinned && <span className="f3-pill f3-pill-ready"> ★ Pinned</span>}
                              {plan.hasUnsavedWorkingChanges && <span className="f3-pill f3-pill-pending"> Unsaved working changes</span>}
                            </div>
                            <div className="f3-invite-actions">
                              <Link className="f3-button f3-button-secondary" to={`/plan/shared/${plan.scheduleId}`}>Open &amp; edit</Link>
                              {plan.isPinned ? (
                                <button className="f3-button f3-button-secondary" type="button"
                                  disabled={isPinning !== null}
                                  onClick={() => void pinPlan(null)}>
                                  {isPinning === '__unpin__' ? 'Unpinning…' : 'Unpin'}
                                </button>
                              ) : (
                                <button className="f3-button f3-button-primary" type="button"
                                  disabled={isPinning !== null}
                                  onClick={() => void pinPlan(plan.scheduleId)}>
                                  {isPinning === plan.scheduleId ? 'Pinning…' : 'Pin this plan'}
                                </button>
                              )}
                            </div>
                          </div>
                        ))}
                      </div>
                      <p className="f3-muted">Any current member can pin or unpin a saved plan. Only the plan owner can publish working-copy edits to the group.</p>
                    </>
                  )}
                </section>
              </div>

              <aside className="f3-card f3-panel f3-invitation-panel">
                <div className="f3-panel-heading">
                  <h2>Group invitation</h2>
                  <span>{isCreator ? 'Creator controls' : 'Creator only'}</span>
                </div>
                {!isCreator ? (
                  <p className="f3-muted">Only the group creator can create, replace or revoke invitation links.</p>
                ) : (
                  <>
                    {invitationUrl ? (
                      <>
                        <div className="f3-pill f3-pill-pending">Link expires {new Date(invitationExpiresAt).toLocaleString()}</div>
                        <label className="f3-link-label" htmlFor="f3-invite-link">Invitation link</label>
                        <div className="f3-copy-row">
                          <input id="f3-invite-link" readOnly value={invitationUrl} onFocus={(event) => event.currentTarget.select()} />
                          <button className="f3-button f3-button-primary" type="button" onClick={() => void copyInvitation()}>Copy link</button>
                        </div>
                        {copyError && <p className="f3-error-copy" role="alert">{copyError}</p>}
                        <p className="f3-muted">Opening an invitation does not join automatically.</p>
                        <a className="f3-button f3-button-secondary f3-full-button" href={invitationUrl}>Preview invitation</a>
                        <div className="f3-invite-actions">
                          <button className="f3-button f3-button-secondary" type="button" disabled={isChangingInvitation} onClick={() => void changeInvitation('create')}>Replace link</button>
                          <button className="f3-button f3-button-danger" type="button" disabled={isChangingInvitation} onClick={() => void changeInvitation('revoke')}>Revoke</button>
                        </div>
                      </>
                    ) : (
                      <>
                        <p className="f3-muted">Create a secure, seven-day invitation link.</p>
                        <button className="f3-button f3-button-primary" type="button" disabled={isChangingInvitation || group.memberCount >= 8} onClick={() => void changeInvitation('create')}>
                          {isChangingInvitation ? 'Creating…' : 'Create invitation link'}
                        </button>
                        {group.memberCount >= 8 && <p className="f3-banner f3-banner-warning">This group is full.</p>}
                      </>
                    )}
                  </>
                )}
              </aside>
            </div>
          </>
        )}
      </main>
    </div>
  )
}
