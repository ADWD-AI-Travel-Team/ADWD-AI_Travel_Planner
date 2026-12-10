import { useEffect, useState, type FormEvent } from 'react'
import { Link, useParams } from 'react-router-dom'
import { GroupsHeader } from '../components/GroupsHeader'

type Member = { id: string; name: string; role: string; capVnd: number | null; isCurrentUser?: boolean }
type DetailState = 'creator' | 'member' | 'incomplete' | 'loading' | 'failed-save' | 'stale-conflict'

const initialMembers: Member[] = [
  { id: 'm-1', name: 'Minh Nguyen (You)', role: 'Creator', capVnd: 3000000, isCurrentUser: true },
  { id: 'm-2', name: 'Linh Tran', role: 'Member', capVnd: 2500000 },
  { id: 'm-3', name: 'An Pham', role: 'Member', capVnd: 4000000 },
  { id: 'm-4', name: 'Khoa Le', role: 'Member', capVnd: 0 },
]

function formatVnd(value: number | null) {
  return value === null ? 'Not configured' : `${value.toLocaleString('vi-VN')} ₫`
}

export function GroupDetailPage() {
  const { groupId } = useParams()
  const [state, setState] = useState<DetailState>(groupId === 'g-002' ? 'member' : 'creator')
  const [members, setMembers] = useState(initialMembers)
  const [groupTotal, setGroupTotal] = useState(12000000)
  const [draftTotal, setDraftTotal] = useState('12000000')
  const [draftCap, setDraftCap] = useState(groupId === 'g-002' ? '2500000' : '3000000')
  const [banner, setBanner] = useState<{ type: 'success' | 'warning' | 'error'; text: string } | null>(null)
  const [inviteStatus, setInviteStatus] = useState<'active' | 'revoked' | 'none'>('active')
  const [copied, setCopied] = useState(false)
  const [copyError, setCopyError] = useState('')
  const isCreator = state !== 'member'
  const groupName = groupId === 'g-002' ? 'Chợ Lớn Heritage Walk' : groupId === 'g-003' ? 'District 1 Coffee & Museums' : 'Saigon Weekend Crew'

  useEffect(() => {
    document.title = `${groupName} — AI Travel Planner`
  }, [groupName])

  const currentUserId = state === 'member' ? 'm-2' : 'm-1'
  const displayedMembers = members.map((member, index) => {
    const userMember = member.id === currentUserId
    const displayedMember = {
      ...member,
      name: userMember ? `${member.name.replace(' (You)', '')} (You)` : member.name.replace(' (You)', ''),
      isCurrentUser: userMember,
    }
    return state === 'incomplete' && (index === 0 || index === 2)
      ? { ...displayedMember, capVnd: null }
      : displayedMember
  })
  const unconfiguredCount = displayedMembers.filter((member) => member.capVnd === null).length
  const configuredCaps = displayedMembers.flatMap((member) => member.capVnd === null ? [] : [member.capVnd])
  const lowestCap = configuredCaps.length === 0 ? null : Math.min(...configuredCaps)

  function saveTotal(event: FormEvent<HTMLFormElement>) {
    event.preventDefault()
    const value = Number(draftTotal)
    if (!draftTotal.trim() || !Number.isSafeInteger(value) || value < 0) {
      setBanner({ type: 'error', text: 'Enter a valid non-negative VND group total.' })
      return
    }
    if (state === 'failed-save' || state === 'stale-conflict') {
      setBanner({
        type: state === 'failed-save' ? 'error' : 'warning',
        text: state === 'failed-save'
          ? 'The sample service could not save the group total. Your input is preserved.'
          : 'Another update occurred before this save. Reload the latest state before retrying.',
      })
      return
    }
    setGroupTotal(value)
    setBanner({ type: 'success', text: `Group total preview updated to ${formatVnd(value)}.` })
  }

  function saveCap(event: FormEvent<HTMLFormElement>) {
    event.preventDefault()
    if (state === 'failed-save' || state === 'stale-conflict') {
      setBanner({
        type: state === 'failed-save' ? 'error' : 'warning',
        text: state === 'failed-save'
          ? 'The sample service could not save your cap. Your input is preserved.'
          : 'The group changed while you were editing. Reload the latest state before retrying.',
      })
      return
    }
    if (draftCap.trim() === '') {
      setMembers((current) => current.map((member) => member.id === currentUserId ? { ...member, capVnd: null } : member))
      setBanner({ type: 'success', text: 'Your cap is now shown as not configured in this preview.' })
      return
    }
    const value = Number(draftCap)
    if (!Number.isSafeInteger(value) || value < 0) {
      setBanner({ type: 'error', text: 'Enter zero or a positive VND amount, or leave the field blank.' })
      return
    }
    setMembers((current) => current.map((member) => member.id === currentUserId ? { ...member, capVnd: value } : member))
    setBanner({ type: 'success', text: `Your cap preview is now ${formatVnd(value)}.` })
  }

  async function copyInvitation() {
    setCopyError('')
    try {
      await navigator.clipboard.writeText(`${window.location.origin}/group-invitations/sample-swc-token`)
      setCopied(true)
    } catch {
      setCopyError('Clipboard access is unavailable. Select and copy the sample link manually.')
    }
  }

  return (
    <div className="profile-shell">
      <GroupsHeader />
      <main className="places-workspace f3-workspace">
        <div className="f3-demo-notice" role="note">
          <span className="material-symbols-outlined" aria-hidden="true">science</span>
          UI preview with sample members and budgets. Changes are temporary and do not call an F3 API.
        </div>
        <Link className="f3-back-link" to="/groups">← Back to My groups</Link>
        <header className="f3-page-heading f3-detail-heading">
          <div>
            <h1>{groupName}</h1>
            <p>Group actions never reveal private drafts. Changing the active group does not retarget an existing planning session.</p>
          </div>
          <div className="f3-heading-actions">
            <span className={`f3-pill ${isCreator ? '' : 'f3-pill-ready'}`}>Your role: {isCreator ? 'Creator' : 'Member'}</span>
            <span className="f3-pill f3-pill-active">★ Active group</span>
            <label className="f3-demo-state">
              <span>Preview state</span>
              <select value={state} onChange={(event) => {
                const nextState = event.target.value as DetailState
                setState(nextState)
                if (nextState === 'member') setDraftCap(String(members.find((member) => member.id === 'm-2')?.capVnd ?? ''))
                if (nextState === 'creator') setDraftCap(String(members.find((member) => member.id === 'm-1')?.capVnd ?? ''))
                setBanner(null)
              }}>
                <option value="creator">Creator view</option>
                <option value="member">Member view</option>
                <option value="incomplete">Incomplete budget</option>
                <option value="loading">Loading</option>
                <option value="failed-save">Failed save</option>
                <option value="stale-conflict">Stale conflict</option>
              </select>
            </label>
          </div>
        </header>

        {banner && <div className={`f3-banner f3-banner-${banner.type}`} role={banner.type === 'success' ? 'status' : 'alert'}>{banner.text}</div>}
        {state === 'incomplete' && <div className="f3-banner f3-banner-warning" role="status">Some members have not configured their cap. Planning with this group is not ready in this sample state.</div>}

        {state === 'loading' ? (
          <div className="f3-detail-grid" aria-label="Loading group details" aria-busy="true">
            <div className="f3-card f3-skeleton"><span /><span /><span /><span /></div>
            <div className="f3-card f3-skeleton"><span /><span /><span /></div>
          </div>
        ) : (
          <div className="f3-detail-grid">
            <div className="f3-detail-main">
              <section className="f3-card f3-panel">
                <div className="f3-panel-heading">
                  <h2>Trip budget &amp; cap rules</h2>
                  <span className={`f3-pill ${unconfiguredCount === 0 ? 'f3-pill-ready' : 'f3-pill-pending'}`}>
                    {unconfiguredCount === 0 ? '✓ All member caps configured' : `Incomplete (${unconfiguredCount} not configured)`}
                  </span>
                </div>
                <div className="f3-metrics">
                  <div><span>Group total budget</span><strong>{formatVnd(groupTotal)}</strong><small>Independent of the sum of caps</small></div>
                  <div><span>Lowest configured cap</span><strong>{formatVnd(lowestCap)}</strong><small>0 ₫ is a configured value</small></div>
                  <div><span>Configuration status</span><strong>{displayedMembers.length - unconfiguredCount} of {displayedMembers.length} set</strong><small>{unconfiguredCount === 0 ? 'Ready for group planning' : 'Waiting on unset caps'}</small></div>
                </div>
                <div className="f3-rule-note">
                  <strong>How group totals and member caps work</strong>
                  <p>The group total is separate from individual caps. Plans using this group must satisfy the configured budget rules for the current group.</p>
                </div>
                <div className="f3-edit-section">
                  <div className="f3-panel-heading">
                    <h3>Edit group total budget</h3>
                    <span>{isCreator ? 'Creator permission' : 'Read-only · creator only'}</span>
                  </div>
                  {isCreator ? (
                    <form className="f3-inline-form" onSubmit={saveTotal}>
                      <label>Total group budget (VND)
                        <input min={0} step={10000} type="number" value={draftTotal} onChange={(event) => setDraftTotal(event.target.value)} />
                      </label>
                      <button className="f3-button f3-button-primary" type="submit">Save group total</button>
                    </form>
                  ) : <p className="f3-muted">Only the group creator can edit the group total. You may still change your own cap below.</p>}
                </div>
              </section>

              <section className="f3-card f3-panel">
                <div className="f3-panel-heading">
                  <div><h2>Members &amp; personal caps</h2><p>Each member can edit only their own cap. Other members' caps are read-only.</p></div>
                  <span className="f3-pill">{displayedMembers.length} members</span>
                </div>
                <div className="f3-table-wrap">
                  <table className="f3-members-table">
                    <thead><tr><th>Member</th><th>Role</th><th>Personal cap</th><th>Access</th></tr></thead>
                    <tbody>{displayedMembers.map((member) => (
                      <tr key={member.id}>
                        <td>{member.name}</td>
                        <td>{member.role}</td>
                        <td>{member.capVnd === null ? <span className="f3-pill f3-pill-pending">Not configured</span> : formatVnd(member.capVnd)}</td>
                        <td>{member.isCurrentUser ? 'Editable (yours)' : 'Read-only'}</td>
                      </tr>
                    ))}</tbody>
                  </table>
                </div>
                <form className="f3-own-cap-form" onSubmit={saveCap}>
                  <label htmlFor="f3-own-cap">Your personal cap (VND)</label>
                  <p>Leave blank to show “Not configured”; zero is a valid cap.</p>
                  <div className="f3-inline-form">
                    <input id="f3-own-cap" min={0} step={10000} type="number" value={draftCap} onChange={(event) => setDraftCap(event.target.value)} placeholder="Not configured" />
                    <button className="f3-button f3-button-primary" type="submit">Save my cap</button>
                    <button className="f3-button f3-button-secondary" type="button" onClick={() => setDraftCap('')}>Clear</button>
                  </div>
                </form>
              </section>
            </div>

            <aside className="f3-card f3-panel f3-invitation-panel">
              <div className="f3-panel-heading">
                <h2>Group invitation</h2>
                <span>{isCreator ? 'Creator controls' : 'Creator only'}</span>
              </div>
              {!isCreator ? (
                <p className="f3-muted">Only the group creator can create, replace or revoke invitation links.</p>
              ) : inviteStatus === 'revoked' ? (
                <>
                  <div className="f3-banner f3-banner-error">The sample invitation link was revoked.</div>
                  <button className="f3-button f3-button-primary" type="button" onClick={() => setInviteStatus('active')}>Create new invitation link</button>
                </>
              ) : inviteStatus === 'none' ? (
                <button className="f3-button f3-button-primary" type="button" onClick={() => setInviteStatus('active')}>Create invitation link</button>
              ) : (
                <>
                  <div className="f3-pill f3-pill-pending">Sample link · expires in 7 days</div>
                  <label className="f3-link-label" htmlFor="f3-invite-link">Sample invitation link (not a real token)</label>
                  <div className="f3-copy-row">
                    <input id="f3-invite-link" readOnly value={`${window.location.origin}/group-invitations/sample-swc-token`} onFocus={(event) => event.currentTarget.select()} />
                    <button className="f3-button f3-button-primary" type="button" onClick={() => void copyInvitation()}>{copied ? 'Copied' : 'Copy link'}</button>
                  </div>
                  {copyError && <p className="f3-error-copy" role="alert">{copyError}</p>}
                  <p className="f3-muted">Opening an invitation does not join automatically. The invited member must explicitly choose Join group.</p>
                  <Link className="f3-button f3-button-secondary f3-full-button" to="/group-invitations/sample-invite-token">Preview invitation acceptance</Link>
                  <div className="f3-invite-actions">
                    <button className="f3-button f3-button-secondary" type="button" onClick={() => {
                      setCopied(false)
                      setInviteStatus('active')
                      setBanner({ type: 'success', text: 'A new sample invitation link is ready. The previous sample link would no longer work.' })
                    }}>Replace link</button>
                    <button className="f3-button f3-button-danger" type="button" onClick={() => setInviteStatus('revoked')}>Revoke</button>
                  </div>
                </>
              )}
            </aside>
          </div>
        )}
      </main>
    </div>
  )
}
