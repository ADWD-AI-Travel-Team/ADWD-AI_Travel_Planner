import { useCallback, useEffect, useRef, useState, type FormEvent } from 'react'
import { Link } from 'react-router-dom'
import {
  createGroup,
  getGroups,
  newIdempotencyKey,
  setActiveGroup,
  type GroupList,
} from '../apis/groups'
import { getApiErrorMessage } from '../apis/errors'
import { GroupsHeader } from '../components/GroupsHeader'

function formatVnd(value: number | null) {
  return value === null ? 'Not configured' : `${value.toLocaleString('vi-VN')} ₫`
}

export function GroupsPage() {
  const [groupList, setGroupList] = useState<GroupList | null>(null)
  const [isLoading, setIsLoading] = useState(true)
  const [loadError, setLoadError] = useState('')
  const [isCreateOpen, setIsCreateOpen] = useState(false)
  const [isCreating, setIsCreating] = useState(false)
  const [groupName, setGroupName] = useState('')
  const [groupBudget, setGroupBudget] = useState('')
  const [dialogError, setDialogError] = useState('')
  const [notice, setNotice] = useState<{ type: 'success' | 'error'; text: string } | null>(null)
  const [activeGroupPending, setActiveGroupPending] = useState<string | null>(null)
  const createMutation = useRef<{ fingerprint: string; key: string } | null>(null)
  const activeMutations = useRef(new Map<string, { fingerprint: string; key: string }>())

  useEffect(() => {
    document.title = 'My groups — AI Travel Planner'
  }, [])

  const loadGroups = useCallback(async (showLoading = true) => {
    if (showLoading) setIsLoading(true)
    try {
      setGroupList(await getGroups())
      setLoadError('')
    } catch (requestError) {
      setLoadError(getApiErrorMessage(requestError, 'Could not load your groups.'))
    } finally {
      setIsLoading(false)
    }
  }, [])

  useEffect(() => {
    let active = true
    getGroups()
      .then((result) => {
        if (!active) return
        setGroupList(result)
        setLoadError('')
      })
      .catch((requestError: unknown) => {
        if (active) setLoadError(getApiErrorMessage(requestError, 'Could not load your groups.'))
      })
      .finally(() => {
        if (active) setIsLoading(false)
      })

    return () => { active = false }
  }, [])

  async function submitCreateGroup(event: FormEvent<HTMLFormElement>) {
    event.preventDefault()
    const trimmedName = groupName.trim()
    const budget = Number(groupBudget)
    if ([...trimmedName].length < 1 || [...trimmedName].length > 80) {
      setDialogError('Enter a group name between 1 and 80 characters.')
      return
    }
    if (!groupBudget.trim() || !Number.isSafeInteger(budget) || budget < 0 || budget > 1_000_000_000) {
      setDialogError('Enter a whole VND budget from 0 to 1,000,000,000.')
      return
    }

    const fingerprint = JSON.stringify([trimmedName, budget])
    if (createMutation.current?.fingerprint !== fingerprint) {
      createMutation.current = { fingerprint, key: newIdempotencyKey() }
    }

    setIsCreating(true)
    setDialogError('')
    try {
      await createGroup(
        { name: trimmedName, totalBudgetVnd: budget },
        createMutation.current.key,
      )
      createMutation.current = null
      setGroupName('')
      setGroupBudget('')
      setIsCreateOpen(false)
      setNotice({ type: 'success', text: `“${trimmedName}” was created. Set your own cap in group details.` })
      await loadGroups()
    } catch (requestError) {
      setDialogError(getApiErrorMessage(requestError, 'Could not create the group. Your entries are preserved; retry safely.'))
    } finally {
      setIsCreating(false)
    }
  }

  async function changeActiveGroup(groupId: string | null) {
    const mutationId = groupId ?? 'none'
    const fingerprint = JSON.stringify(groupId)
    let pending = activeMutations.current.get(mutationId)
    if (!pending || pending.fingerprint !== fingerprint) {
      pending = { fingerprint, key: newIdempotencyKey() }
      activeMutations.current.set(mutationId, pending)
    }

    setActiveGroupPending(mutationId)
    setNotice(null)
    try {
      await setActiveGroup(groupId, pending.key)
      activeMutations.current.delete(mutationId)
      setNotice({
        type: 'success',
        text: groupId
          ? 'Active group updated. Existing planning sessions remain bound to their original context.'
          : 'Active group cleared for this session.',
      })
      await loadGroups()
    } catch (requestError) {
      setNotice({
        type: 'error',
        text: getApiErrorMessage(requestError, 'Could not update the active group. Retry the same selection.'),
      })
    } finally {
      setActiveGroupPending(null)
    }
  }

  const groups = groupList?.items ?? []
  const activeGroup = groups.find((group) => group.isActive)

  return (
    <div className="profile-shell">
      <GroupsHeader />

      <section className="catalog-hero" aria-labelledby="groups-hero-title">
        <div className="catalog-hero-inner">
          <p className="catalog-hero-eyebrow">Ho Chi Minh City · Travel groups</p>
          <h1 id="groups-hero-title">Groups</h1>
          <p>
            Create a group, invite friends with a link, set a shared group budget, and let each
            member manage their own spending cap.
          </p>
        </div>
      </section>
      <main className="places-workspace f3-workspace">
        <header className="f3-page-heading">
          <div>
            <h1>My groups</h1>
            <p>Manage your travel groups, invitations and shared budgets. You can reuse a group across multiple plans.</p>
          </div>
          <div className="f3-heading-actions">
            <button className="f3-button f3-button-primary" type="button" onClick={() => {
              setDialogError('')
              setIsCreateOpen(true)
            }}>
              <span className="material-symbols-outlined" aria-hidden="true">add</span>
              Create group
            </button>
          </div>
        </header>

        <section className="f3-active-banner" aria-label="Active group status">
          <span className="material-symbols-outlined" aria-hidden="true">info</span>
          <div>
            <strong>Active group: {activeGroup?.name ?? 'None selected'}</strong>
            <p>Changing the active group does not change a planning session that has already started.</p>
          </div>
          <span className="f3-pill f3-pill-active">Active group</span>
          {activeGroup && (
            <button
              className="f3-button f3-button-secondary"
              type="button"
              disabled={activeGroupPending !== null}
              onClick={() => void changeActiveGroup(null)}
            >
              {activeGroupPending === 'none' ? 'Clearing…' : 'Clear selection'}
            </button>
          )}
        </section>

        {notice && <div className={`f3-banner f3-banner-${notice.type}`} role={notice.type === 'success' ? 'status' : 'alert'}>{notice.text}</div>}
        {loadError && (
          <div className="f3-banner f3-banner-error" role="alert">
            {loadError}
            <button type="button" className="f3-text-button" onClick={() => void loadGroups()}>Retry</button>
          </div>
        )}

        {isLoading ? (
          <section className="f3-group-grid" aria-label="Loading groups" aria-busy="true">
            {[1, 2, 3].map((item) => <div className="f3-card f3-skeleton" key={item}><span /><span /><span /><span /></div>)}
          </section>
        ) : !loadError && groups.length === 0 ? (
          <section className="f3-empty-state">
            <span className="material-symbols-outlined" aria-hidden="true">group_add</span>
            <h2>No groups yet</h2>
            <p>Create a group for planning with friends, or open an invitation from another member. A one-member group also works for solo plans.</p>
            <button className="f3-button f3-button-primary" type="button" onClick={() => setIsCreateOpen(true)}>Create your first group</button>
          </section>
        ) : (
          <section className="f3-group-grid" aria-label="Your travel groups">
            {groups.map((group) => (
              <article className={`f3-card f3-group-card${group.isActive ? ' f3-group-card-active' : ''}`} key={group.groupId}>
                <div className="f3-card-content">
                  <div className="f3-card-title-row">
                    <h2>{group.name}</h2>
                    <span className="f3-pill">{group.role}</span>
                  </div>
                  <div className="f3-pill-row">
                    {group.isActive && <span className="f3-pill f3-pill-active"><span aria-hidden="true">★</span> Active group</span>}
                    <span className={`f3-pill ${group.budgetReady ? 'f3-pill-ready' : 'f3-pill-pending'}`}>
                      {group.budgetReady ? '✓ Budgets ready' : 'Incomplete budgets'}
                    </span>
                  </div>
                  <dl className="f3-card-facts">
                    <div><dt>Members</dt><dd>{group.memberCount} {group.memberCount === 1 ? 'member' : 'members'}</dd></div>
                    <div><dt>Total group budget</dt><dd>{formatVnd(group.totalBudgetVnd)}</dd></div>
                  </dl>
                  <p className="f3-card-hint">This group can be used for more than one plan.</p>
                </div>
                <footer className="f3-card-actions">
                  <Link className="f3-button f3-button-primary" to={`/groups/${encodeURIComponent(group.groupId)}`}>Open details <span aria-hidden="true">›</span></Link>
                  {group.isActive
                    ? <span className="f3-selected-label">Selected</span>
                    : <button
                      className="f3-button f3-button-secondary"
                      type="button"
                      disabled={activeGroupPending !== null}
                      onClick={() => void changeActiveGroup(group.groupId)}
                    >
                      {activeGroupPending === group.groupId ? 'Saving…' : 'Select active group'}
                    </button>}
                </footer>
              </article>
            ))}
          </section>
        )}
      </main>

      {isCreateOpen && (
        <div className="f3-modal-backdrop" onMouseDown={(event) => {
          if (event.target === event.currentTarget && !isCreating) setIsCreateOpen(false)
        }}>
          <section className="f3-modal" role="dialog" aria-modal="true" aria-labelledby="create-group-title">
            <div className="f3-modal-heading">
              <div>
                <h2 id="create-group-title">Create group</h2>
                <p>Set the group name and total budget. You can invite members or keep this as a one-member group.</p>
              </div>
              <button className="f3-icon-button" type="button" aria-label="Close dialog" disabled={isCreating} onClick={() => setIsCreateOpen(false)}>×</button>
            </div>
            {dialogError && <div className="f3-banner f3-banner-error" role="alert">{dialogError}</div>}
            <form className="f3-form" onSubmit={(event) => void submitCreateGroup(event)}>
              <label>
                Group name
                <input autoFocus maxLength={80} value={groupName} onChange={(event) => setGroupName(event.target.value)} placeholder="e.g., Saigon Weekend Crew" />
                <small>1–80 characters. Visible to group members.</small>
              </label>
              <label>
                Total group budget (VND)
                <input min={0} max={1_000_000_000} step={1} type="number" value={groupBudget} onChange={(event) => setGroupBudget(event.target.value)} placeholder="e.g., 12000000" />
                <small>Enter zero or a positive amount. Your own member cap is configured in group details.</small>
              </label>
              <div className="f3-modal-actions">
                <button className="f3-button f3-button-secondary" type="button" disabled={isCreating} onClick={() => setIsCreateOpen(false)}>Cancel</button>
                <button className="f3-button f3-button-primary" type="submit" disabled={isCreating}>{isCreating ? 'Creating…' : 'Create group'}</button>
              </div>
            </form>
          </section>
        </div>
      )}
    </div>
  )
}
