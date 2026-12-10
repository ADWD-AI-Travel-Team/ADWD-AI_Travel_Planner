import { useEffect, useState, type FormEvent } from 'react'
import { Link } from 'react-router-dom'
import { GroupsHeader } from '../components/GroupsHeader'

type Group = {
  id: string
  name: string
  role: 'Creator' | 'Member'
  memberCount: number
  totalBudgetVnd: number | null
  configuredCount: number
  ready: boolean
}

const initialGroups: Group[] = [
  { id: 'g-001', name: 'Saigon Weekend Crew', role: 'Creator', memberCount: 4, totalBudgetVnd: 12000000, configuredCount: 4, ready: true },
  { id: 'g-002', name: 'Chợ Lớn Heritage Walk', role: 'Member', memberCount: 3, totalBudgetVnd: 4500000, configuredCount: 2, ready: false },
  { id: 'g-003', name: 'District 1 Coffee & Museums', role: 'Creator', memberCount: 2, totalBudgetVnd: 3200000, configuredCount: 2, ready: true },
]

type DemoState = 'normal' | 'empty' | 'incomplete' | 'loading' | 'failed-save' | 'stale-conflict'

function formatVnd(value: number | null) {
  return value === null ? 'Not configured' : `${value.toLocaleString('vi-VN')} ₫`
}

export function GroupsPage() {
  const [groups, setGroups] = useState(initialGroups)
  const [activeGroupId, setActiveGroupId] = useState('g-001')
  const [demoState, setDemoState] = useState<DemoState>('normal')
  const [isCreateOpen, setIsCreateOpen] = useState(false)
  const [groupName, setGroupName] = useState('')
  const [groupBudget, setGroupBudget] = useState('')
  const [dialogError, setDialogError] = useState('')
  const [notice, setNotice] = useState('')

  useEffect(() => {
    document.title = 'My groups — AI Travel Planner'
  }, [])

  function createGroup(event: FormEvent<HTMLFormElement>) {
    event.preventDefault()
    const trimmedName = groupName.trim()
    const budget = Number(groupBudget)
    if (!trimmedName || trimmedName.length > 80) {
      setDialogError('Enter a group name between 1 and 80 characters.')
      return
    }
    if (groupBudget.trim() === '' || !Number.isSafeInteger(budget) || budget < 0) {
      setDialogError('Enter a valid non-negative budget in VND.')
      return
    }
    if (demoState === 'failed-save') {
      setDialogError('The sample service could not create the group. Your entries are preserved; retry when ready.')
      return
    }

    const newGroup: Group = {
      id: `g-${Date.now()}`,
      name: trimmedName,
      role: 'Creator',
      memberCount: 1,
      totalBudgetVnd: budget,
      configuredCount: 0,
      ready: false,
    }
    setGroups((current) => [newGroup, ...current])
    setGroupName('')
    setGroupBudget('')
    setDialogError('')
    setIsCreateOpen(false)
    setNotice(`“${trimmedName}” was added in this UI preview. Set your own cap in group details.`)
  }

  const activeGroup = groups.find((group) => group.id === activeGroupId)
  const shownGroups = demoState === 'empty'
    ? []
    : demoState === 'incomplete'
      ? groups.map((group) => group.id === 'g-001' ? { ...group, configuredCount: 2, ready: false } : group)
      : groups

  return (
    <div className="profile-shell">
      <GroupsHeader />
      <main className="places-workspace f3-workspace">
        <div className="f3-demo-notice" role="note">
          <span className="material-symbols-outlined" aria-hidden="true">science</span>
          UI preview with sample data. Group changes are local to this page and are not saved to the backend.
        </div>

        <header className="f3-page-heading">
          <div>
            <h1>My groups</h1>
            <p>Manage your travel groups, invitations and shared budgets. You can reuse a group across multiple plans.</p>
          </div>
          <div className="f3-heading-actions">
            <label className="f3-demo-state">
              <span>Preview state</span>
              <select value={demoState} onChange={(event) => {
                setDemoState(event.target.value as DemoState)
                setNotice('')
              }}>
                <option value="normal">Normal</option>
                <option value="empty">Empty groups</option>
                <option value="incomplete">Incomplete budget</option>
                <option value="loading">Loading</option>
                <option value="failed-save">Failed create</option>
                <option value="stale-conflict">Stale conflict</option>
              </select>
            </label>
            <Link className="f3-button f3-button-secondary" to="/group-invitations/sample-invite-token">
              <span className="material-symbols-outlined" aria-hidden="true">mail</span>
              Preview invitation
            </Link>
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
            <p>Changing the active group will not change a planning session that has already started. Group screens do not reveal private drafts.</p>
          </div>
          <span className="f3-pill f3-pill-active">Active group</span>
        </section>

        {notice && <div className="f3-banner f3-banner-success" role="status">{notice}</div>}
        {demoState === 'stale-conflict' && (
          <div className="f3-banner f3-banner-warning" role="alert">
            Another member changed a group budget while you were viewing it. Reload the latest group state before saving.
            <button type="button" className="f3-text-button" onClick={() => setDemoState('normal')}>Reload sample state</button>
          </div>
        )}
        {demoState === 'incomplete' && <div className="f3-banner f3-banner-warning" role="status">One or more members have not configured a cap. Budget readiness is shown on each group card.</div>}

        {demoState === 'loading' ? (
          <section className="f3-group-grid" aria-label="Loading groups" aria-busy="true">
            {[1, 2, 3].map((item) => <div className="f3-card f3-skeleton" key={item}><span /><span /><span /><span /></div>)}
          </section>
        ) : shownGroups.length === 0 ? (
          <section className="f3-empty-state">
            <span className="material-symbols-outlined" aria-hidden="true">group_add</span>
            <h2>No groups yet</h2>
            <p>Create a group for planning with friends, or open an invitation from another member. A one-member group also works for solo plans.</p>
            <button className="f3-button f3-button-primary" type="button" onClick={() => setIsCreateOpen(true)}>Create your first group</button>
          </section>
        ) : (
          <section className="f3-group-grid" aria-label="Your travel groups">
            {shownGroups.map((group) => {
              const isActive = group.id === activeGroupId
              return (
                <article className={`f3-card f3-group-card${isActive ? ' f3-group-card-active' : ''}`} key={group.id}>
                  <div className="f3-card-content">
                    <div className="f3-card-title-row">
                      <h2>{group.name}</h2>
                      <span className="f3-pill">{group.role}</span>
                    </div>
                    <div className="f3-pill-row">
                      {isActive && <span className="f3-pill f3-pill-active"><span aria-hidden="true">★</span> Active group</span>}
                      <span className={`f3-pill ${group.ready ? 'f3-pill-ready' : 'f3-pill-pending'}`}>
                        {group.ready ? '✓ Budgets ready' : `Incomplete budgets (${group.configuredCount}/${group.memberCount})`}
                      </span>
                    </div>
                    <dl className="f3-card-facts">
                      <div><dt>Members</dt><dd>{group.memberCount} {group.memberCount === 1 ? 'member' : 'members'}</dd></div>
                      <div><dt>Total group budget</dt><dd>{formatVnd(group.totalBudgetVnd)}</dd></div>
                    </dl>
                    <p className="f3-card-hint">This group can be used for more than one plan.</p>
                  </div>
                  <footer className="f3-card-actions">
                    <Link className="f3-button f3-button-primary" to={`/groups/${encodeURIComponent(group.id)}`}>Open details <span aria-hidden="true">›</span></Link>
                    {isActive
                      ? <span className="f3-selected-label">Selected</span>
                      : <button className="f3-button f3-button-secondary" type="button" onClick={() => {
                        setActiveGroupId(group.id)
                        setNotice(`Active group is now “${group.name}”. Existing planning sessions remain bound to their original group.`)
                      }}>Select active group</button>}
                  </footer>
                </article>
              )
            })}
          </section>
        )}
      </main>

      {isCreateOpen && (
        <div className="f3-modal-backdrop" onMouseDown={(event) => {
          if (event.target === event.currentTarget) setIsCreateOpen(false)
        }}>
          <section className="f3-modal" role="dialog" aria-modal="true" aria-labelledby="create-group-title">
            <div className="f3-modal-heading">
              <div>
                <h2 id="create-group-title">Create group</h2>
                <p>Set the group name and total budget. You can invite members or keep this as a one-member group.</p>
              </div>
              <button className="f3-icon-button" type="button" aria-label="Close dialog" onClick={() => setIsCreateOpen(false)}>×</button>
            </div>
            {dialogError && <div className="f3-banner f3-banner-error" role="alert">{dialogError}</div>}
            <form className="f3-form" onSubmit={createGroup}>
              <label>
                Group name
                <input autoFocus maxLength={80} value={groupName} onChange={(event) => setGroupName(event.target.value)} placeholder="e.g., Saigon Weekend Crew" />
                <small>1–80 characters. Visible to group members.</small>
              </label>
              <label>
                Total group budget (VND)
                <input min={0} step={10000} type="number" value={groupBudget} onChange={(event) => setGroupBudget(event.target.value)} placeholder="e.g., 12000000" />
                <small>Enter zero or a positive amount. Your own member cap is configured in group details.</small>
              </label>
              <div className="f3-modal-actions">
                <button className="f3-button f3-button-secondary" type="button" onClick={() => setIsCreateOpen(false)}>Cancel</button>
                <button className="f3-button f3-button-primary" type="submit">Create group</button>
              </div>
            </form>
          </section>
        </div>
      )}
    </div>
  )
}
