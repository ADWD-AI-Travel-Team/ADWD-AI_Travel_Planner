import { useEffect, useState } from 'react'
import { Link } from 'react-router-dom'
import { GroupsHeader } from '../components/GroupsHeader'

type InvitationState = 'valid' | 'already-joined' | 'expired' | 'revoked' | 'failed-join'

export function GroupInvitationPage() {
  const [state, setState] = useState<InvitationState>('valid')
  const [joined, setJoined] = useState(false)

  useEffect(() => {
    document.title = 'Group invitation — AI Travel Planner'
  }, [])

  const isUnavailable = state === 'expired' || state === 'revoked'
  const isJoined = state === 'already-joined' || joined

  return (
    <div className="profile-shell">
      <GroupsHeader />
      <main className="f3-invitation-workspace">
        <div className="f3-demo-notice" role="note">
          <span className="material-symbols-outlined" aria-hidden="true">science</span>
          UI preview only. Invitation status and joining are sample interactions; no real token or group membership is used.
        </div>
        <label className="f3-demo-state f3-invite-state">
          <span>Preview state</span>
          <select value={state} onChange={(event) => {
            setState(event.target.value as InvitationState)
            setJoined(false)
          }}>
            <option value="valid">Valid invitation</option>
            <option value="already-joined">Already joined</option>
            <option value="expired">Expired invitation</option>
            <option value="revoked">Revoked invitation</option>
            <option value="failed-join">Failed join</option>
          </select>
        </label>

        {isUnavailable ? (
          <section className="f3-invitation-card" role="alert">
            <div className="f3-invitation-icon f3-icon-error"><span className="material-symbols-outlined" aria-hidden="true">{state === 'expired' ? 'schedule' : 'link_off'}</span></div>
            <div>
              <h1>{state === 'expired' ? 'Invitation expired' : 'Invitation revoked'}</h1>
              <p>{state === 'expired'
                ? 'This sample invitation has passed its 7-day validity period and can no longer be used.'
                : 'The group creator revoked this invitation. Ask them to share a new link.'}</p>
            </div>
            <div className="f3-invitation-actions">
              <Link className="f3-button f3-button-primary" to="/groups">Go to My groups</Link>
              <Link className="f3-button f3-button-secondary" to="/places">Browse places</Link>
            </div>
          </section>
        ) : isJoined ? (
          <section className="f3-invitation-card">
            <div className="f3-invitation-icon f3-icon-success"><span className="material-symbols-outlined" aria-hidden="true">check_circle</span></div>
            <div>
              <h1>{joined ? 'You joined Saigon Weekend Crew' : 'You are already a member'}</h1>
              <p>{joined
                ? 'Sample confirmation only. In the product flow, group membership is created only after the server accepts your explicit join action.'
                : 'You already belong to this group. Open its details to review the group budget and your own cap.'}</p>
            </div>
            <div className="f3-invitation-actions">
              <Link className="f3-button f3-button-primary" to="/groups/g-001">Open group details</Link>
              <Link className="f3-button f3-button-secondary" to="/groups">Back to My groups</Link>
            </div>
          </section>
        ) : (
          <section className="f3-invitation-card">
            <span className="f3-pill f3-pill-pending">Sample invitation · expires in 7 days</span>
            <h1>Join group invitation</h1>
            <p>Opening a link does not join automatically. Review the group information and explicitly choose Join group if you want to proceed.</p>
            {state === 'failed-join' && <div className="f3-banner f3-banner-error" role="alert">Could not complete joining due to a temporary service error. Try again; this is only a UI preview.</div>}

            <div className="f3-invite-preview">
              <div className="f3-panel-heading">
                <h2>Saigon Weekend Crew</h2>
                <span>4 members</span>
              </div>
              <dl className="f3-invite-facts">
                <div><dt>Created by</dt><dd>Minh Nguyen</dd></div>
                <div><dt>Total group budget</dt><dd>12.000.000 ₫</dd></div>
                <div><dt>Lowest configured cap</dt><dd>2.500.000 ₫</dd></div>
                <div><dt>Link validity</dt><dd>7-day expiry · sample only</dd></div>
              </dl>
            </div>
            <p className="f3-muted">Group details do not expose private drafts. After joining, you can configure only your own cap. This group may be reused for multiple plans.</p>
            <div className="f3-invitation-actions">
              <Link className="f3-button f3-button-secondary" to="/groups">Back to My groups</Link>
              <button className="f3-button f3-button-primary" type="button" onClick={() => {
                setJoined(true)
              }}>{state === 'failed-join' ? 'Retry join' : 'Join group'}</button>
            </div>
          </section>
        )}
      </main>
    </div>
  )
}
