import { useEffect, useState } from 'react'
import { Link, useNavigate } from 'react-router-dom'
import { PlacesHeader } from '../components/PlacesHeader'
import { getGroups, setActiveGroup, newIdempotencyKey, type GroupSummary } from '../apis/groups'
import { getApiErrorMessage } from '../apis/errors'
import './manual-planning.css'

type Mode = 'agent' | 'manual'

/**
 * Entry screen of "Plan a trip": focused strictly on starting a new plan
 * (choose mode, then choose group). Existing saved schedules and private drafts
 * live on /plans (MyPlansPage).
 */
export function PlanEntryPage() {
  const navigate = useNavigate()
  const [mode, setMode] = useState<Mode>('manual')
  const [groups, setGroups] = useState<GroupSummary[]>([])
  const [groupsLoading, setGroupsLoading] = useState(true)
  const [groupsError, setGroupsError] = useState('')
  const [retry, setRetry] = useState(0)
  const [groupPending, setGroupPending] = useState(false)
  const [groupError, setGroupError] = useState('')

  const activeGroup = groups.find((item) => item.isActive) ?? null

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

  return (
    <div className="f7-shell">
      <PlacesHeader />

      <section className="catalog-hero" aria-labelledby="plan-entry-hero-title">
        <div className="catalog-hero-inner">
          <p className="catalog-hero-eyebrow">Ho Chi Minh City · Trip planning</p>
          <h1 id="plan-entry-hero-title">Plan a trip</h1>
          <p>
            Start a new itinerary manually or with the AI agent using verified places, opening
            hours, travel times, and group budget caps.
          </p>
        </div>
      </section>
      <main className="f7-workspace">
        <div className="f7-heading">
          <div className="f7-heading-copy">
            <h1>Plan a trip</h1>
            <p>Pick how you want to build a new plan, then pick the group it belongs to.</p>
          </div>
          <div className="f7-heading-actions">
            <Link className="f7-button f7-button-secondary f7-button-small" to="/plans">
              View My plans
            </Link>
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

          <div className="f7-form-actions">
            {mode === 'agent' ? (
              <button
                className="f7-button f7-button-primary"
                type="button"
                disabled={!activeGroup?.budgetReady || groupsLoading || !!groupsError}
                onClick={() => navigate('/plan/agent')}
              >
                Continue with the agent →
              </button>
            ) : (
              <button
                className="f7-button f7-button-primary"
                type="button"
                disabled={!activeGroup?.budgetReady}
                onClick={() => navigate('/plan/manual')}
              >
                Start a new manual plan →
              </button>
            )}
          </div>
        </section>
      </main>
    </div>
  )
}
