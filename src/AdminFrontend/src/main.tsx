import { useCallback, useEffect, useMemo, useState, type FormEvent } from 'react'
import { createRoot } from 'react-dom/client'
import './style.css'

type PromotionStatus = 'pending' | 'approved' | 'rejected'
type QueueFilter = PromotionStatus | 'all'
type SortOption = 'oldest' | 'newest' | 'title'
type DetailTab = 'review' | 'preview'

type Promotion = {
  promotionId: string
  title: string
  text: string
  placeId: string | null
  status: PromotionStatus
  submittedAt: string
  withdrawnAt: string | null
}

type PlaceSummary = {
  id: string
  name: string
  categoryLabel: string
  district: string
  address: string
  thumbnail: { url: string; altText: string } | null
}

type ProblemBody = {
  title?: string
  detail?: string
}

const REJECTION_TEMPLATES = [
  'Needs clearer offer details',
  'Unrelated to the linked place',
  'Contains misleading claims',
  'Violates community guidelines',
]

const CHECKLIST_ITEMS = [
  { id: 'place', label: 'Linked place matches the promotion content' },
  { id: 'clarity', label: 'Title and offer details are accurate and clear' },
  { id: 'policy', label: 'No spam, misleading pricing, or unsafe claims' },
]

function effectiveStatus(item: Promotion): PromotionStatus | 'withdrawn' {
  return item.withdrawnAt ? 'withdrawn' : item.status
}

function formatRelativeTime(iso: string): string {
  const date = new Date(iso)
  const diffSeconds = Math.round((Date.now() - date.getTime()) / 1000)
  if (Number.isNaN(date.getTime())) return iso
  if (diffSeconds < 60) return 'Just now'
  if (diffSeconds < 3600) return `${Math.max(1, Math.floor(diffSeconds / 60))}m ago`
  if (diffSeconds < 86400) return `${Math.floor(diffSeconds / 3600)}h ago`
  if (diffSeconds < 604800) return `${Math.floor(diffSeconds / 86400)}d ago`
  return date.toLocaleDateString(undefined, { month: 'short', day: 'numeric', year: 'numeric' })
}

async function readProblemMessage(response: Response): Promise<string | null> {
  try {
    const body = (await response.json()) as ProblemBody
    return body.detail ?? body.title ?? null
  } catch {
    return null
  }
}

async function request<T>(path: string, method = 'GET', body?: unknown): Promise<T> {
  const headers: Record<string, string> = {}
  if (method !== 'GET') {
    const tokenResponse = await fetch('/api/auth/csrf', { credentials: 'include' })
    if (!tokenResponse.ok) {
      throw new Error('Unable to validate your session. Please try again.')
    }
    const { requestToken } = (await tokenResponse.json()) as { requestToken: string }
    headers['X-CSRF-TOKEN'] = requestToken
    headers['Content-Type'] = 'application/json'
  }

  const response = await fetch(`/api${path}`, {
    method,
    headers,
    credentials: 'include',
    body: body === undefined ? undefined : JSON.stringify(body),
  })

  if (!response.ok) {
    const detail = await readProblemMessage(response)
    if (response.status === 401) {
      throw new Error(detail ?? 'Invalid email or password, or your session has expired.')
    }
    if (response.status === 403) {
      throw new Error(detail ?? 'Administrator access is required, or your security token has expired.')
    }
    if (response.status === 409) {
      throw new Error(detail ?? 'This promotion was already reviewed. Refresh the queue.')
    }
    throw new Error(detail ?? 'The request could not be completed. Please refresh and try again.')
  }

  return (response.status === 204 || method === 'POST' ? null : await response.json()) as T
}

async function loadPlaceCatalog(): Promise<Map<string, PlaceSummary>> {
  const map = new Map<string, PlaceSummary>()
  try {
    const firstRes = await fetch('/api/places?page=1&pageSize=50', {
      headers: { Accept: 'application/json' },
    })
    if (!firstRes.ok) return map
    const first = (await firstRes.json()) as { items: PlaceSummary[]; totalPages: number }
    for (const place of first.items) map.set(place.id, place)
    const maxPages = Math.min(first.totalPages, 10)
    for (let page = 2; page <= maxPages; page += 1) {
      const res = await fetch(`/api/places?page=${page}&pageSize=50`, {
        headers: { Accept: 'application/json' },
      })
      if (!res.ok) break
      const data = (await res.json()) as { items: PlaceSummary[] }
      for (const place of data.items) map.set(place.id, place)
    }
  } catch {
    // Non-blocking enrichment: UI falls back gracefully to Place IDs.
  }
  return map
}

/* Crisp inline icons */
function Icon({ name, size = 17 }: { name: string; size?: number }) {
  const props = {
    width: size,
    height: size,
    viewBox: '0 0 24 24',
    fill: 'none',
    stroke: 'currentColor',
    strokeWidth: 2,
    strokeLinecap: 'round' as const,
    strokeLinejoin: 'round' as const,
    'aria-hidden': true,
  }
  switch (name) {
    case 'brand':
      return (
        <svg {...props}>
          <path d="M12 2L4 7v6c0 5 3.4 8.7 8 10 4.6-1.3 8-5 8-10V7l-8-5z" />
          <path d="M9 12l2 2 4-4" />
        </svg>
      )
    case 'inbox':
      return (
        <svg {...props}>
          <polyline points="22 12 16 12 14 15 10 15 8 12 2 12" />
          <path d="M5.45 5.11L2 12v6a2 2 0 0 0 2 2h16a2 2 0 0 0 2-2v-6l-3.45-6.89A2 2 0 0 0 16.76 4H7.24a2 2 0 0 0-1.79 1.11z" />
        </svg>
      )
    case 'clock':
      return (
        <svg {...props}>
          <circle cx="12" cy="12" r="10" />
          <polyline points="12 6 12 12 16 14" />
        </svg>
      )
    case 'check':
      return (
        <svg {...props}>
          <path d="M22 11.08V12a10 10 0 1 1-5.93-9.14" />
          <polyline points="22 4 12 14.01 9 11.01" />
        </svg>
      )
    case 'x-circle':
      return (
        <svg {...props}>
          <circle cx="12" cy="12" r="10" />
          <line x1="15" y1="9" x2="9" y2="15" />
          <line x1="9" y1="9" x2="15" y2="15" />
        </svg>
      )
    case 'archive':
      return (
        <svg {...props}>
          <rect x="2" y="4" width="20" height="5" rx="2" />
          <path d="M4 9v9a2 2 0 0 0 2 2h12a2 2 0 0 0 2-2V9" />
          <path d="M10 13h4" />
        </svg>
      )
    case 'search':
      return (
        <svg {...props}>
          <circle cx="11" cy="11" r="8" />
          <line x1="21" y1="21" x2="16.65" y2="16.65" />
        </svg>
      )
    case 'refresh':
      return (
        <svg {...props}>
          <polyline points="23 4 23 10 17 10" />
          <path d="M20.49 15a9 9 0 1 1-2.12-9.36L23 10" />
        </svg>
      )
    case 'pin':
      return (
        <svg {...props}>
          <path d="M21 10c0 7-9 13-9 13s-9-6-9-13a9 9 0 0 1 18 0z" />
          <circle cx="12" cy="10" r="3" />
        </svg>
      )
    case 'copy':
      return (
        <svg {...props}>
          <rect x="9" y="9" width="13" height="13" rx="2" />
          <path d="M5 15H4a2 2 0 0 1-2-2V4a2 2 0 0 1 2-2h9a2 2 0 0 1 2 2v1" />
        </svg>
      )
    case 'logout':
      return (
        <svg {...props}>
          <path d="M9 21H5a2 2 0 0 1-2-2V5a2 2 0 0 1 2-2h4" />
          <polyline points="16 17 21 12 16 7" />
          <line x1="21" y1="12" x2="9" y2="12" />
        </svg>
      )
    case 'eye':
      return (
        <svg {...props}>
          <path d="M1 12s4-8 11-8 11 8 11 8-4 8-11 8-11-8-11-8z" />
          <circle cx="12" cy="12" r="3" />
        </svg>
      )
    case 'shield':
      return (
        <svg {...props}>
          <path d="M12 22s8-4 8-10V5l-8-3-8 3v7c0 6 8 10 8 10z" />
        </svg>
      )
    case 'megaphone':
      return (
        <svg {...props}>
          <path d="M3 11l18-5v12L3 13v-2z" />
          <path d="M11.6 16.8a3 3 0 1 1-5.8-1.6" />
        </svg>
      )
    case 'layers':
      return (
        <svg {...props}>
          <polygon points="12 2 2 7 12 12 22 7 12 2" />
          <polyline points="2 17 12 22 22 17" />
          <polyline points="2 12 12 17 22 12" />
        </svg>
      )
    default:
      return (
        <svg {...props}>
          <line x1="18" y1="6" x2="6" y2="18" />
          <line x1="6" y1="6" x2="18" y2="18" />
        </svg>
      )
  }
}

function App() {
  const [signedIn, setSignedIn] = useState(false)
  const [allItems, setAllItems] = useState<Promotion[]>([])
  const [places, setPlaces] = useState<Map<string, PlaceSummary>>(new Map())

  const [filter, setFilter] = useState<QueueFilter>('pending')
  const [search, setSearch] = useState('')
  const [sort, setSort] = useState<SortOption>('oldest')
  const [selectedId, setSelectedId] = useState<string | null>(null)
  const [detailTab, setDetailTab] = useState<DetailTab>('review')

  const [reason, setReason] = useState('')
  const [checks, setChecks] = useState<Record<string, boolean>>({})
  const [copiedId, setCopiedId] = useState<string | null>(null)

  const [email, setEmail] = useState('')
  const [password, setPassword] = useState('')
  const [loadingQueue, setLoadingQueue] = useState(false)
  const [busy, setBusy] = useState(false)
  const [error, setError] = useState('')
  const [notice, setNotice] = useState('')

  const loadAllQueues = useCallback(async () => {
    setLoadingQueue(true)
    try {
      const [pending, approved, rejected, placeMap] = await Promise.all([
        request<{ items: Promotion[] }>('/admin/promotions?status=pending&limit=50'),
        request<{ items: Promotion[] }>('/admin/promotions?status=approved&limit=50'),
        request<{ items: Promotion[] }>('/admin/promotions?status=rejected&limit=50'),
        loadPlaceCatalog(),
      ])
      const merged = [...pending.items, ...approved.items, ...rejected.items]
      setAllItems(merged)
      setPlaces(placeMap)
      setSignedIn(true)
    } finally {
      setLoadingQueue(false)
    }
  }, [])

  const counts = useMemo(() => {
    const result = { pending: 0, approved: 0, rejected: 0, withdrawn: 0, all: 0 }
    for (const item of allItems) {
      result.all += 1
      if (item.withdrawnAt) result.withdrawn += 1
      result[item.status] += 1
    }
    return result
  }, [allItems])

  const visibleItems = useMemo(() => {
    const normalized = search.trim().toLowerCase()
    const filtered = allItems.filter((item) => {
      if (filter !== 'all' && item.status !== filter) return false
      if (!normalized) return true
      const place = item.placeId ? places.get(item.placeId) : undefined
      const haystack = [
        item.title,
        item.text,
        item.promotionId,
        item.placeId ?? '',
        place?.name ?? '',
        place?.district ?? '',
        place?.categoryLabel ?? '',
      ]
        .join(' ')
        .toLowerCase()
      return haystack.includes(normalized)
    })

    return [...filtered].sort((a, b) => {
      if (sort === 'title') return a.title.localeCompare(b.title)
      const delta = new Date(a.submittedAt).getTime() - new Date(b.submittedAt).getTime()
      return sort === 'oldest' ? delta : -delta
    })
  }, [allItems, filter, search, sort, places])

  const selected = useMemo(() => {
    if (!selectedId) return visibleItems[0] ?? null
    return visibleItems.find((item) => item.promotionId === selectedId) ?? visibleItems[0] ?? null
  }, [visibleItems, selectedId])

  const selectedPlace = selected?.placeId ? places.get(selected.placeId) ?? null : null
  const completedChecks = CHECKLIST_ITEMS.filter((item) => checks[item.id]).length

  useEffect(() => {
    if (!signedIn || visibleItems.length === 0) return

    function handleKeyDown(event: KeyboardEvent) {
      const target = event.target as HTMLElement | null
      const isTyping = target && ['INPUT', 'TEXTAREA', 'SELECT'].includes(target.tagName)
      if (isTyping) return

      if (event.key === 'j' || event.key === 'ArrowDown' || event.key === 'k' || event.key === 'ArrowUp') {
        event.preventDefault()
        const currentIndex = visibleItems.findIndex((item) => item.promotionId === selected?.promotionId)
        const step = event.key === 'j' || event.key === 'ArrowDown' ? 1 : -1
        const nextIndex = Math.max(0, Math.min(visibleItems.length - 1, currentIndex + step))
        const next = visibleItems[nextIndex]
        if (next) {
          setSelectedId(next.promotionId)
          setReason('')
          setChecks({})
        }
      }
    }

    window.addEventListener('keydown', handleKeyDown)
    return () => window.removeEventListener('keydown', handleKeyDown)
  }, [signedIn, visibleItems, selected])

  async function run(action: () => Promise<void>) {
    setBusy(true)
    setError('')
    setNotice('')
    try {
      await action()
    } catch (e) {
      setError(e instanceof Error ? e.message : 'Unexpected error.')
    } finally {
      setBusy(false)
    }
  }

  async function handleSignIn(event: FormEvent<HTMLFormElement>) {
    event.preventDefault()
    await run(async () => {
      await request('/auth/sessions', 'POST', { email, password })
      setPassword('')
      await loadAllQueues()
    })
  }

  async function handleSignOut() {
    await run(async () => {
      await request('/auth/session', 'DELETE')
      setSignedIn(false)
      setAllItems([])
      setSelectedId(null)
      setReason('')
      setChecks({})
    })
  }

  async function decide(decision: 'approved' | 'rejected') {
    if (!selected) return
    await request(`/admin/promotions/${selected.promotionId}/decision`, 'PUT', {
      decision,
      reason: decision === 'rejected' ? reason.trim() : null,
    })
    setReason('')
    setChecks({})
    await loadAllQueues()
    setNotice(`“${selected.title}” was ${decision}.`)
  }

  async function copyPromotionId(id: string) {
    try {
      await navigator.clipboard.writeText(id)
      setCopiedId(id)
      window.setTimeout(() => setCopiedId((cur) => (cur === id ? null : cur)), 1800)
    } catch {
      // Clipboard unavailable in restricted contexts.
    }
  }

  function selectQueueFilter(next: QueueFilter) {
    setFilter(next)
    setSelectedId(null)
    setReason('')
    setChecks({})
    setDetailTab('review')
  }

  if (!signedIn) {
    return (
      <div className="login-shell">
        <div className="login-card">
          <div className="login-brand-panel">
            <div className="login-brand-top">
              <span className="brand-mark">
                <Icon name="brand" size={22} />
              </span>
              <div className="brand-copy">
                <strong>Travel Planner</strong>
                <span>Admin Console</span>
              </div>
            </div>

            <div className="login-hero">
              <h1>Moderation built for traveler trust.</h1>
              <p>
                Review business promotion submissions before they appear in the public community
                feed, verify linked places, and keep an auditable decision history.
              </p>
            </div>

            <ul className="login-highlights">
              <li>
                <span className="login-highlight-icon"><Icon name="shield" size={14} /></span>
                <span>Pending, rejected, and withdrawn promotions stay hidden from members.</span>
              </li>
              <li>
                <span className="login-highlight-icon"><Icon name="eye" size={14} /></span>
                <span>Preview how every promotion renders inside Travel moments before approving.</span>
              </li>
              <li>
                <span className="login-highlight-icon"><Icon name="layers" size={14} /></span>
                <span>Approved promotions never influence AI trip-planning results.</span>
              </li>
            </ul>
          </div>

          <div className="login-form-panel">
            <span className="eyebrow">Administrator Access</span>
            <h2>Sign in to moderation</h2>
            <p className="login-subtitle">Use your administrator account to manage the review queue.</p>

            {error && (
              <div role="alert" className="banner banner-error">
                <span className="banner-copy">{error}</span>
                <button type="button" className="banner-close" onClick={() => setError('')}>
                  Dismiss
                </button>
              </div>
            )}

            <form onSubmit={(event) => void handleSignIn(event)}>
              <div className="form-field">
                <label htmlFor="admin-email">Email address</label>
                <input
                  id="admin-email"
                  type="email"
                  required
                  autoComplete="username"
                  placeholder="admin@example.com"
                  value={email}
                  onChange={(event) => setEmail(event.target.value)}
                />
              </div>

              <div className="form-field">
                <label htmlFor="admin-password">Password</label>
                <input
                  id="admin-password"
                  type="password"
                  required
                  autoComplete="current-password"
                  placeholder="Enter your password"
                  value={password}
                  onChange={(event) => setPassword(event.target.value)}
                />
              </div>

              <button className="btn btn-primary login-submit" type="submit" disabled={busy}>
                {busy ? 'Signing in…' : 'Sign in'}
              </button>
            </form>
          </div>
        </div>
      </div>
    )
  }

  return (
    <div className="app-shell">
      <aside className="sidebar">
        <a className="sidebar-brand" href="/">
          <span className="brand-mark">
            <Icon name="brand" size={20} />
          </span>
          <div className="brand-copy">
            <strong>Travel Planner</strong>
            <span>Moderation Console</span>
          </div>
        </a>

        <div>
          <p className="sidebar-section-label">Workspace</p>
          <nav className="sidebar-nav" aria-label="Admin workspace">
            <button
              type="button"
              className="sidebar-nav-btn is-active"
              aria-current="page"
              onClick={() => selectQueueFilter('pending')}
            >
              <span className="sidebar-nav-left">
                <Icon name="megaphone" size={16} />
                <span>Promotional Posts</span>
              </span>
              <span
                className={`nav-count${counts.pending > 0 ? ' is-amber' : ''}`}
                title={`${counts.pending} pending review`}
              >
                {counts.pending > 0 ? counts.pending : counts.all}
              </span>
            </button>
          </nav>
        </div>

        <div className="sidebar-policy">
          <strong>Moderation Policy</strong>
          <p>
            Every decision is recorded once in the audit log. Approved posts appear with a
            Promotional badge in Travel moments and are excluded from AI itineraries.
          </p>
        </div>

        <div className="sidebar-footer">
          <span className="status-pill-live">
            <span className="live-dot" aria-hidden="true" />
            API connected · Live
          </span>
          <button type="button" className="sidebar-signout" disabled={busy} onClick={() => void handleSignOut()}>
            <Icon name="logout" size={16} />
            Sign out
          </button>
        </div>
      </aside>

      <main className="main">
        <header className="page-header">
          <div>
            <span className="eyebrow">Community / Moderation</span>
            <h1>Promotion reviews</h1>
            <p>Inspect, verify linked places, and moderate business submissions before publication.</p>
          </div>
          <div className="header-actions">
            <span className="shortcut-hint" title="Use J/K or arrow keys to move through queue">
              Navigate <span className="kbd">J</span> <span className="kbd">K</span>
            </span>
            <button
              type="button"
              className="btn mobile-signout"
              disabled={busy}
              onClick={() => void handleSignOut()}
            >
              <Icon name="logout" size={15} />
              Sign out
            </button>
          </div>
        </header>

        {error && (
          <div role="alert" className="banner banner-error">
            <span className="banner-copy">{error}</span>
            <button type="button" className="banner-close" onClick={() => setError('')}>
              Dismiss
            </button>
          </div>
        )}
        {notice && (
          <div role="status" className="banner banner-success">
            <span className="banner-copy">
              <Icon name="check" size={16} />
              <span>{notice}</span>
            </span>
            <button type="button" className="banner-close" onClick={() => setNotice('')}>
              Dismiss
            </button>
          </div>
        )}

        <section className="kpi-grid" aria-label="Moderation summary">
          <button
            type="button"
            className={`kpi-card${filter === 'pending' ? ' is-active' : ''}`}
            onClick={() => selectQueueFilter('pending')}
          >
            <div className="kpi-top">
              <span className="kpi-label">Pending review</span>
              <span className="kpi-icon is-amber"><Icon name="clock" size={16} /></span>
            </div>
            <strong className="kpi-value">{counts.pending}</strong>
            <span className="kpi-sub">Awaiting moderator decision</span>
          </button>

          <button
            type="button"
            className={`kpi-card${filter === 'approved' ? ' is-active' : ''}`}
            onClick={() => selectQueueFilter('approved')}
          >
            <div className="kpi-top">
              <span className="kpi-label">Approved live</span>
              <span className="kpi-icon is-emerald"><Icon name="check" size={16} /></span>
            </div>
            <strong className="kpi-value">{counts.approved}</strong>
            <span className="kpi-sub">Eligible for Travel moments</span>
          </button>

          <button
            type="button"
            className={`kpi-card${filter === 'rejected' ? ' is-active' : ''}`}
            onClick={() => selectQueueFilter('rejected')}
          >
            <div className="kpi-top">
              <span className="kpi-label">Rejected</span>
              <span className="kpi-icon is-rose"><Icon name="x-circle" size={16} /></span>
            </div>
            <strong className="kpi-value">{counts.rejected}</strong>
            <span className="kpi-sub">Blocked with recorded reason</span>
          </button>

          <button
            type="button"
            className={`kpi-card${filter === 'all' ? ' is-active' : ''}`}
            onClick={() => selectQueueFilter('all')}
          >
            <div className="kpi-top">
              <span className="kpi-label">Withdrawn</span>
              <span className="kpi-icon is-slate"><Icon name="archive" size={16} /></span>
            </div>
            <strong className="kpi-value">{counts.withdrawn}</strong>
            <span className="kpi-sub">Removed by submitting business</span>
          </button>
        </section>

        <div className="toolbar">
          <div className="segmented" role="group" aria-label="Filter by status">
            {(['pending', 'approved', 'rejected', 'all'] as QueueFilter[]).map((key) => (
              <button
                key={key}
                type="button"
                className={`seg-btn${filter === key ? ' is-active' : ''}`}
                disabled={busy}
                onClick={() => selectQueueFilter(key)}
              >
                <span>{key}</span>
                <span className="seg-count">{counts[key]}</span>
              </button>
            ))}
          </div>

          <div className="toolbar-controls">
            <div className="search-box">
              <span className="search-icon">
                <Icon name="search" size={15} />
              </span>
              <input
                type="text"
                placeholder="Search title, text, or place…"
                aria-label="Search submissions"
                value={search}
                onChange={(event) => setSearch(event.target.value)}
              />
              {search && (
                <button
                  type="button"
                  className="search-clear"
                  aria-label="Clear search"
                  onClick={() => setSearch('')}
                >
                  <Icon name="close" size={12} />
                </button>
              )}
            </div>

            <select
              className="sort-select"
              aria-label="Sort submissions"
              value={sort}
              onChange={(event) => setSort(event.target.value as SortOption)}
            >
              <option value="oldest">Oldest first (FIFO)</option>
              <option value="newest">Newest first</option>
              <option value="title">Title (A–Z)</option>
            </select>

            <button
              type="button"
              className="btn"
              disabled={busy || loadingQueue}
              onClick={() => void run(() => loadAllQueues())}
            >
              <span className={loadingQueue ? 'spin' : ''} style={{ display: 'inline-flex' }}>
                <Icon name="refresh" size={15} />
              </span>
              {loadingQueue ? 'Refreshing…' : 'Refresh'}
            </button>
          </div>
        </div>

        <div className="workspace-grid">
          <section className="panel queue-panel" aria-label="Submission queue">
            <div className="panel-header">
              <h2>Submissions</h2>
              <span className="panel-meta">
                {visibleItems.length} shown{search ? ' (filtered)' : ''}
              </span>
            </div>

            <div className="queue-list">
              {loadingQueue && allItems.length === 0 ? (
                [1, 2, 3].map((i) => (
                  <div className="skeleton-card" key={i} aria-hidden="true">
                    <div className="skeleton-line w-35" />
                    <div className="skeleton-line w-70" />
                    <div className="skeleton-line w-100" />
                  </div>
                ))
              ) : visibleItems.length === 0 ? (
                <div className="empty-state">
                  <span className="empty-icon"><Icon name="check" size={24} /></span>
                  <h3>{search ? 'No matching submissions' : 'Queue is clear'}</h3>
                  <p>
                    {search
                      ? `No promotions match “${search.trim()}”. Try clearing your search.`
                      : `No ${filter === 'all' ? '' : `${filter} `}promotions to display right now.`}
                  </p>
                </div>
              ) : (
                visibleItems.map((item) => {
                  const badge = effectiveStatus(item)
                  const place = item.placeId ? places.get(item.placeId) : null
                  const isSelected = selected?.promotionId === item.promotionId
                  return (
                    <button
                      key={item.promotionId}
                      type="button"
                      className={`queue-card stripe-${badge}${isSelected ? ' is-selected' : ''}`}
                      disabled={busy}
                      onClick={() => {
                        setSelectedId(item.promotionId)
                        setReason('')
                        setChecks({})
                      }}
                    >
                      <div className="queue-card-top">
                        <span className={`status-badge is-${badge}`}>{badge}</span>
                        <span className="queue-time" title={new Date(item.submittedAt).toLocaleString()}>
                          {formatRelativeTime(item.submittedAt)}
                        </span>
                      </div>
                      <h3>{item.title}</h3>
                      <p className="queue-excerpt">{item.text}</p>
                      {item.placeId && (
                        <div className="queue-place-chip">
                          {place?.thumbnail ? (
                            <img src={place.thumbnail.url} alt="" />
                          ) : (
                            <span className="queue-place-icon"><Icon name="pin" size={13} /></span>
                          )}
                          <span>
                            {place ? `${place.name} · ${place.district}` : `Place ${item.placeId}`}
                          </span>
                        </div>
                      )}
                    </button>
                  )
                })
              )}
            </div>
          </section>

          <section className="panel detail-panel" aria-label="Promotion preview and review">
            {!selected ? (
              <div className="empty-state" style={{ minHeight: 420 }}>
                <span className="empty-icon"><Icon name="inbox" size={24} /></span>
                <h3>Select a submission</h3>
                <p>Pick any promotion on the left to inspect its details, preview its feed card, and record your decision.</p>
              </div>
            ) : (
              <>
                <div className="detail-topbar">
                  <div className="detail-topbar-left">
                    <span className={`status-badge is-${effectiveStatus(selected)}`}>
                      {effectiveStatus(selected)}
                    </span>
                    <button
                      type="button"
                      className="id-chip"
                      title="Copy promotion ID"
                      onClick={() => void copyPromotionId(selected.promotionId)}
                    >
                      <Icon name="copy" size={12} />
                      {copiedId === selected.promotionId
                        ? 'Copied ID!'
                        : `${selected.promotionId.slice(0, 8)}…${selected.promotionId.slice(-4)}`}
                    </button>
                  </div>

                  <div className="view-tabs" role="tablist" aria-label="Inspector view">
                    <button
                      type="button"
                      role="tab"
                      aria-selected={detailTab === 'review'}
                      className={`view-tab${detailTab === 'review' ? ' is-active' : ''}`}
                      onClick={() => setDetailTab('review')}
                    >
                      Review details
                    </button>
                    <button
                      type="button"
                      role="tab"
                      aria-selected={detailTab === 'preview'}
                      className={`view-tab${detailTab === 'preview' ? ' is-active' : ''}`}
                      onClick={() => setDetailTab('preview')}
                    >
                      Feed preview
                    </button>
                  </div>
                </div>

                <div className="detail-body">
                  {detailTab === 'preview' ? (
                    <div className="feed-mockup-wrap">
                      <span className="feed-mockup-label">
                        <Icon name="eye" size={13} />
                        Live preview in Travel moments
                      </span>
                      <article className="feed-mockup-card">
                        <div className="feed-mockup-head">
                          <span className="feed-mockup-avatar">
                            <Icon name="megaphone" size={18} />
                          </span>
                          <div className="feed-mockup-author">
                            <div className="feed-mockup-author-row">
                              <strong>Featured partner</strong>
                              <span className="feed-promo-pill">Promotional</span>
                            </div>
                            <span className="feed-mockup-time">
                              {formatRelativeTime(selected.submittedAt)}
                            </span>
                          </div>
                        </div>
                        <h3>{selected.title}</h3>
                        <p>{selected.text}</p>
                        {selected.placeId && (
                          <div className="place-card" style={{ background: '#f8fafd' }}>
                            {selectedPlace?.thumbnail ? (
                              <img
                                className="place-card-thumb"
                                src={selectedPlace.thumbnail.url}
                                alt={selectedPlace.thumbnail.altText}
                              />
                            ) : (
                              <span className="place-card-fallback">
                                <Icon name="pin" size={22} />
                              </span>
                            )}
                            <div className="place-card-copy">
                              <span className="place-card-kicker">Tagged place</span>
                              <strong>
                                {selectedPlace ? selectedPlace.name : `Place ${selected.placeId}`}
                              </strong>
                              <span>
                                {selectedPlace
                                  ? `${selectedPlace.categoryLabel} · ${selectedPlace.district}`
                                  : 'Catalog details unavailable'}
                              </span>
                            </div>
                          </div>
                        )}
                      </article>
                    </div>
                  ) : (
                    <>
                      <h2 className="detail-title">{selected.title}</h2>
                      <div className="detail-content-box">{selected.text}</div>

                      <div className="meta-grid">
                        <div className="meta-item">
                          <span>Submitted</span>
                          <strong>{new Date(selected.submittedAt).toLocaleString()}</strong>
                        </div>
                        <div className="meta-item">
                          <span>Message length</span>
                          <strong>{selected.text.length} / 2,000 chars</strong>
                        </div>
                        <div className="meta-item">
                          <span>Status</span>
                          <strong style={{ textTransform: 'capitalize' }}>
                            {effectiveStatus(selected)}
                          </strong>
                        </div>
                      </div>

                      {selected.placeId ? (
                        <div className="place-card">
                          {selectedPlace?.thumbnail ? (
                            <img
                              className="place-card-thumb"
                              src={selectedPlace.thumbnail.url}
                              alt={selectedPlace.thumbnail.altText}
                            />
                          ) : (
                            <span className="place-card-fallback">
                              <Icon name="pin" size={24} />
                            </span>
                          )}
                          <div className="place-card-copy">
                            <span className="place-card-kicker">Linked venue · {selected.placeId}</span>
                            <strong>
                              {selectedPlace ? selectedPlace.name : `Place ${selected.placeId}`}
                            </strong>
                            <span>
                              {selectedPlace
                                ? `${selectedPlace.categoryLabel} · ${selectedPlace.district} · ${selectedPlace.address}`
                                : 'Catalog details could not be loaded'}
                            </span>
                          </div>
                        </div>
                      ) : (
                        <div className="reviewed-banner">
                          <Icon name="pin" size={16} />
                          <span>No place linked to this submission.</span>
                        </div>
                      )}
                    </>
                  )}

                  {selected.status === 'pending' && !selected.withdrawnAt ? (
                    <>
                      <div className="checklist-card">
                        <div className="checklist-header">
                          <strong>Moderator checklist</strong>
                          <span>
                            {completedChecks} / {CHECKLIST_ITEMS.length} checked
                          </span>
                        </div>
                        <div className="checklist-items">
                          {CHECKLIST_ITEMS.map((item) => (
                            <label key={item.id} className="check-row">
                              <input
                                type="checkbox"
                                checked={Boolean(checks[item.id])}
                                onChange={(event) =>
                                  setChecks((cur) => ({ ...cur, [item.id]: event.target.checked }))
                                }
                              />
                              <span>{item.label}</span>
                            </label>
                          ))}
                        </div>
                      </div>

                      <div className="decision-box">
                        <div className="decision-label-row">
                          <label htmlFor="rejection-reason">Rejection reason</label>
                          <span className="char-count">{reason.length} / 500</span>
                        </div>

                        <div className="template-chips" aria-label="Quick rejection templates">
                          {REJECTION_TEMPLATES.map((template) => (
                            <button
                              key={template}
                              type="button"
                              className="template-chip"
                              onClick={() => setReason(template)}
                            >
                              + {template}
                            </button>
                          ))}
                        </div>

                        <textarea
                          id="rejection-reason"
                          maxLength={500}
                          value={reason}
                          onChange={(event) => setReason(event.target.value)}
                          placeholder="Explain what needs to change (required when rejecting)."
                        />

                        <div className="decision-actions">
                          <div className="decision-btn-group">
                            <button
                              type="button"
                              className="btn btn-primary"
                              disabled={busy}
                              onClick={() => void run(() => decide('approved'))}
                            >
                              <Icon name="check" size={16} />
                              Approve promotion
                            </button>
                            <button
                              type="button"
                              className="btn btn-danger"
                              disabled={busy || !reason.trim()}
                              onClick={() => void run(() => decide('rejected'))}
                            >
                              <Icon name="x-circle" size={16} />
                              Reject
                            </button>
                          </div>
                          <span className="decision-note">Decisions are audited once and immutable.</span>
                        </div>
                      </div>
                    </>
                  ) : (
                    <div className="reviewed-banner">
                      <Icon name={selected.withdrawnAt ? 'archive' : selected.status === 'approved' ? 'check' : 'x-circle'} size={17} />
                      <span>
                        {selected.withdrawnAt
                          ? `Withdrawn by the business on ${new Date(selected.withdrawnAt).toLocaleString()}.`
                          : selected.status === 'approved'
                            ? 'Approved and eligible to appear in Travel moments.'
                            : 'This submission was rejected and is hidden from members.'}
                      </span>
                    </div>
                  )}
                </div>
              </>
            )}
          </section>
        </div>
      </main>
    </div>
  )
}

createRoot(document.getElementById('root')!).render(<App />)
