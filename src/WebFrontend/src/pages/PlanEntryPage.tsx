import { useEffect, useState } from 'react'
import { Link, useNavigate } from 'react-router-dom'
import { PlacesHeader } from '../components/PlacesHeader'
import { getGroups, setActiveGroup, newIdempotencyKey, type GroupSummary } from '../apis/groups'
import { getPlannerList, type PlannerListItem } from '../apis/itinerary'
import { getApiErrorMessage } from '../apis/errors'
import './manual-planning.css'

type Mode = 'agent' | 'manual'

/**
 * Entry screen of "Plan a trip": choose the mode (Agent or Manual), then the
 * group. Manual also lists the group's saved plans and the caller's own drafts
 * so an existing one can be reopened instead of creating a new plan.
 */
export function PlanEntryPage() {
  const navigate = useNavigate()
  const [mode, setMode] = useState<Mode>('manual')
  const [groups, setGroups] = useState<GroupSummary[]>([])
  const [groupsLoading, setGroupsLoading] = useState(true)
  const [groupsError, setGroupsError] = useState('')
  const [planList, setPlanList] = useState<PlannerListItem[]>([])
  const [listLoading, setListLoading] = useState(true)
  const [listError, setListError] = useState('')
  const [retry, setRetry] = useState(0)
  const [groupPending, setGroupPending] = useState(false)
  const [groupError, setGroupError] = useState('')

  const activeGroup = groups.find((item) => item.isActive) ?? null
  const visiblePlans = planList.filter((item) => activeGroup === null || item.groupId === activeGroup.groupId)

  async function chooseGroup(groupId: string) {
    if (!groupId || groupId === activeGroup?.groupId) return
    setGroupPending(true)
    setGroupError('')
    try {
      await setActiveGroup(groupId, newIdempotencyKey())
      setGroups((current) => current.map((item) => ({ ...item, isActive: item.groupId === groupId })))
    } catch (cause: unknown) {
      setGroupError(getApiErrorMessage(cause, 'Could not select this group.'))
    } finally {
      setGroupPending(false)
    }
  }

  useEffect(() => {
    document.title = 'Plan a trip — AI Travel Planner'
  }, [])

  useEffect(() => {
    let active = true
    getGroups().then((result) => {
      if (!active) return
      setGroups(result.items)
      setGroupsError('')
    }).catch((cause: unknown) => {
      if (active) setGroupsError(getApiErrorMessage(cause, 'Could not load your groups.'))
    }).finally(() => {
      if (active) setGroupsLoading(false)
    })
    return () => { active = false }
  }, [retry])

  useEffect(() => {
    let active = true
    getPlannerList().then((result) => {
      if (!active) return
      setPlanList(result.items)
      setListError('')
    }).catch((cause: unknown) => {
      if (active) setListError(getApiErrorMessage(cause, 'Could not load your plans.'))
    }).finally(() => {
      if (active) setListLoading(false)
    })
    return () => { active = false }
  }, [retry])

  return (
    <div className="f7-shell">
      <PlacesHeader />
      <main className="f7-workspace">
        <div className="f7-heading">
          <div className="f7-heading-copy">
            <h1>Plan a trip</h1>
            <p>Pick how you want to build the plan, then pick the group it belongs to.</p>
          </div>
        </div>

        <section className="f7-setup-card" aria-label="Choose a planning mode">
          <div className="f7-setup-heading">
            <h2>1. Choose a mode</h2>
          </div>
          <div className="f7-mode-grid" role="radiogroup" aria-label="Planning mode">
            <button
              type="button"
              role="radio"
              aria-checked={mode === 'manual'}
              className={mode === 'manual' ? 'f7-mode-card f7-mode-card-active' : 'f7-mode-card'}
              onClick={() => setMode('manual')}
            >
              <strong>Manual</strong>
              <span>Build the itinerary yourself: choose dates, add places, set times and quantities.</span>
            </button>
            <button
              type="button"
              role="radio"
              aria-checked={mode === 'agent'}
              className={mode === 'agent' ? 'f7-mode-card f7-mode-card-active' : 'f7-mode-card'}
              onClick={() => setMode('agent')}
            >
              <strong>Agent</strong>
              <span>Let the AI planner propose the itinerary from your confirmed places.</span>
            </button>
          </div>

          <div className="f7-setup-heading">
            <h2>2. Choose a group</h2>
            <p>Members and budget caps come from the group; every member takes part.</p>
          </div>
          {groupsLoading
            ? <p className="f7-help">Loading groups…</p>
            : groupsError
              ? <p className="f7-inline-error" role="alert">{groupsError} <button className="f7-text-link" type="button" onClick={() => setRetry((n) => n + 1)}>Retry</button></p>
              : groups.length === 0
                ? <p className="f7-help">You have no groups yet. <Link className="f7-text-link" to="/groups">Create a group</Link> first.</p>
                : (
                  <div className="f7-group-options">
                    {groups.map((group) => (
                      <button
                        key={group.groupId}
                        type="button"
                        disabled={groupPending}
                        aria-pressed={group.groupId === activeGroup?.groupId}
                        className={group.groupId === activeGroup?.groupId ? 'f7-group-option f7-group-option-active' : 'f7-group-option'}
                        onClick={() => void chooseGroup(group.groupId)}
                      >
                        <div>
                          <strong>{group.name}</strong>
                          <p>{group.memberCount} {group.memberCount === 1 ? 'member' : 'members'} · {group.budgetReady ? 'Budgets ready' : 'Budgets incomplete'}</p>
                        </div>
                        <span className={group.budgetReady ? 'f7-badge f7-badge-success' : 'f7-badge f7-badge-warning'}>
                          {group.groupId === activeGroup?.groupId
                            ? (groupPending ? 'Saving…' : 'Selected')
                            : group.budgetReady ? 'Ready' : 'Needs budget setup'}
                        </span>
                      </button>
                    ))}
                  </div>
                )}
          {groupError && <p className="f7-inline-error" role="alert">{groupError}</p>}
          {activeGroup && !activeGroup.budgetReady && (
            <p className="f7-help">
              Planning can only start when the group total and every member cap are configured.{' '}
              <Link className="f7-text-link" to={`/groups/${activeGroup.groupId}`}>Configure budgets</Link>
            </p>
          )}

          {mode === 'agent' ? (
            <div className="f7-form-actions">
              <button
                className="f7-button f7-button-primary"
                type="button"
                disabled={!activeGroup?.budgetReady || groupsLoading || !!groupsError}
                onClick={() => navigate('/plan/agent')}
              >
                Continue with the agent →
              </button>
            </div>
          ) : (
            <>
              <div className="f7-setup-heading">
                <h2>3. Open an existing plan or start a new one</h2>
              </div>
              {listLoading
                ? <p className="f7-help">Loading plans…</p>
                : listError
                  ? <p className="f7-inline-error" role="alert">{listError} <button className="f7-text-link" type="button" onClick={() => setRetry((n) => n + 1)}>Retry</button></p>
                  : visiblePlans.length === 0
                    ? <p className="f7-help">No saved plans or drafts for this group yet.</p>
                    : <ul className="f7-plan-list">
                        {visiblePlans.map((item) => (
                          <li key={item.scheduleId} className="f7-plan-row">
                            <div>
                              <strong>{item.groupName}</strong>
                              <p>
                                {item.dates.length} {item.dates.length === 1 ? 'day' : 'days'} · {item.stopCount} stops · rev-{item.revision}
                              </p>
                            </div>
                            <div className="f7-plan-row-side">
                              <span className={item.isSaved ? 'f7-badge f7-badge-success' : 'f7-badge f7-badge-warning'}>
                                {item.isSaved ? 'Saved to group' : 'Private draft'}
                              </span>
                              <Link className="f7-button f7-button-secondary f7-button-small" to={`/plan/manual/${item.scheduleId}`}>
                                {item.isOwner && !item.isSaved ? 'Continue editing' : 'Open'}
                              </Link>
                            </div>
                          </li>
                        ))}
                      </ul>}
              <div className="f7-form-actions">
                <button
                  className="f7-button f7-button-primary"
                  type="button"
                  disabled={!activeGroup?.budgetReady}
                  onClick={() => navigate('/plan/manual')}
                >
                  Start a new manual plan →
                </button>
              </div>
            </>
          )}
        </section>
      </main>
    </div>
  )
}
