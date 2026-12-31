import { useEffect, useState } from 'react'
import { Link } from 'react-router-dom'
import { PlacesHeader } from '../components/PlacesHeader'
import { getPlannerList, discardPrivateDraft, type PlannerListItem } from '../apis/itinerary'
import { getGroupSavedPlans } from '../apis/groups'
import { getApiErrorMessage } from '../apis/errors'
import './manual-planning.css'

/**
 * Lists the caller's saved group schedules and private drafts separately
 * from the new-trip creation flow in PlanEntryPage.
 */
export function MyPlansPage() {
  const [items, setItems] = useState<PlannerListItem[]>([])
  const [pinnedIds, setPinnedIds] = useState<Set<string>>(new Set())
  const [actionError, setActionError] = useState('')
  const [busyDraftId, setBusyDraftId] = useState<string | null>(null)
  const [loading, setLoading] = useState(true)
  const [error, setError] = useState('')
  const [retry, setRetry] = useState(0)

  useEffect(() => {
    document.title = 'My plans — AI Travel Planner'
  }, [])

  useEffect(() => {
    let active = true
    getPlannerList()
      .then(async (result) => {
        if (!active) return
        setItems(result.items)
        setError('')
        const groupIds = [...new Set(result.items.filter((item) => item.isSaved).map((item) => item.groupId))]
        const pinned = await Promise.all(groupIds.map((groupId) =>
          getGroupSavedPlans(groupId)
            .then((plans) => plans.pinnedScheduleId)
            .catch(() => null),
        ))
        if (active) setPinnedIds(new Set(pinned.filter((id): id is string => id !== null)))
      })
      .catch((cause: unknown) => {
        if (active) setError(getApiErrorMessage(cause, 'Could not load your plans.'))
      })
      .finally(() => {
        if (active) setLoading(false)
      })
    return () => { active = false }
  }, [retry])

  async function discardDraft(scheduleId: string) {
    setBusyDraftId(scheduleId)
    setActionError('')
    try {
      await discardPrivateDraft(scheduleId)
      setItems((current) => current.filter((item) => item.scheduleId !== scheduleId))
    } catch (cause) {
      setActionError(getApiErrorMessage(cause, 'Could not discard this draft.'))
    } finally {
      setBusyDraftId(null)
    }
  }

  const savedPlans = items.filter((item) => item.isSaved)
  const privateDrafts = items.filter((item) => !item.isSaved)

  return (
    <div className="f7-shell">
      <PlacesHeader />

      <section className="catalog-hero" aria-labelledby="my-plans-hero-title">
        <div className="catalog-hero-inner">
          <p className="catalog-hero-eyebrow">Ho Chi Minh City · Itineraries</p>
          <h1 id="my-plans-hero-title">My plans</h1>
          <p>
            Open saved group schedules, collaborate on working copies without overwriting each
            other, or continue your private drafts.
          </p>
        </div>
      </section>
      <main className="f7-workspace">
        <div className="f7-heading">
          <div className="f7-heading-actions">
            <Link className="f7-button f7-button-primary f7-button-small" to="/plan">
              Plan a new trip
            </Link>
          </div>
        </div>

        {actionError && <p className="f7-inline-error" role="alert">{actionError}</p>}
        {loading ? (
          <p className="f7-help">Loading plans…</p>
        ) : error ? (
          <p className="f7-inline-error" role="alert">
            {error}{' '}
            <button className="f7-text-link" type="button" onClick={() => setRetry((n) => n + 1)}>
              Retry
            </button>
          </p>
        ) : (
          <>
            <section className="f7-setup-card" aria-label="Saved group plans">
              <div className="f7-setup-heading">
                <h2>Saved group plans</h2>
                <p>Published schedules visible to every member of the group.</p>
              </div>
              {savedPlans.length === 0 ? (
                <p className="f7-help">No saved group plans yet.</p>
              ) : (
                <ul className="f7-plan-list">
                  {savedPlans.map((item) => (
                    <li key={item.scheduleId} className="f7-plan-row">
                      <div>
                        <strong>{item.groupName}</strong>
                        <p>
                          {item.dates.length} {item.dates.length === 1 ? 'day' : 'days'} · {item.stopCount} stops · saved rev-{item.savedRevision ?? item.revision}
                        </p>
                      </div>
                      <div className="f7-plan-row-side">
                        <span className="f7-badge f7-badge-success">Saved to group</span>
                        {pinnedIds.has(item.scheduleId) && (
                          <span className="f7-badge f7-badge-success">★ Pinned for group</span>
                        )}
                        {item.hasUnsavedChanges && (
                          <span className="f7-badge f7-badge-warning">Unsaved working changes</span>
                        )}
                        <Link
                          className="f7-button f7-button-secondary f7-button-small"
                          to={`/plan/shared/${item.scheduleId}`}
                        >
                          Open
                        </Link>
                      </div>
                    </li>
                  ))}
                </ul>
              )}
            </section>

            <section className="f7-setup-card" aria-label="My private drafts">
              <div className="f7-setup-heading">
                <h2>My private drafts</h2>
                <p>Only visible to you until you save them to the group.</p>
              </div>
              {privateDrafts.length === 0 ? (
                <p className="f7-help">No private drafts yet.</p>
              ) : (
                <ul className="f7-plan-list">
                  {privateDrafts.map((item) => (
                    <li key={item.scheduleId} className="f7-plan-row">
                      <div>
                        <strong>{item.groupName}</strong>
                        <p>
                          {item.dates.length} {item.dates.length === 1 ? 'day' : 'days'} · {item.stopCount} stops · rev-{item.revision}
                        </p>
                      </div>
                      <div className="f7-plan-row-side">
                        <span className="f7-badge f7-badge-warning">Private draft</span>
                        <Link
                          className="f7-button f7-button-secondary f7-button-small"
                          to={`/plan/manual/${item.scheduleId}`}
                        >
                          Continue editing
                        </Link>
                        <button
                          className="f7-button f7-button-danger f7-button-small"
                          type="button"
                          disabled={busyDraftId === item.scheduleId}
                          onClick={() => void discardDraft(item.scheduleId)}
                        >
                          {busyDraftId === item.scheduleId ? 'Discarding…' : 'Discard draft'}
                        </button>
                      </div>
                    </li>
                  ))}
                </ul>
              )}
            </section>
          </>
        )}
      </main>
    </div>
  )
}
