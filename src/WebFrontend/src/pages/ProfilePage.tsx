import { useEffect, useRef, useState, type FormEvent } from 'react'
import { Link } from 'react-router-dom'
import { SignOutButton } from '../components/SignOutButton'
import { useAuth } from '../contexts/useAuth'

const MAX_INTERESTS = 20
const DEFAULT_INTERESTS = [
  'Specialty coffee',
  'Modernist architecture',
  'Street food',
  'Quiet pagodas',
]
const TWENTY_SAMPLE_INTERESTS = Array.from(
  { length: MAX_INTERESTS },
  (_, index) => `Sample interest ${index + 1}`,
)

const PROFILE_VARIANTS = [
  { value: 'existing', label: 'Existing saved interests' },
  { value: 'first-visit', label: 'First visit (no interests)' },
  { value: 'unsaved', label: 'Unsaved changes' },
  { value: 'invalid-duplicate', label: 'Duplicate / invalid feedback' },
  { value: 'max-reached', label: 'Maximum count reached (20/20)' },
  { value: 'saving', label: 'Saving' },
  { value: 'save-success', label: 'Save success' },
  { value: 'save-failure', label: 'Save failure (retains edits)' },
  { value: 'expired-session', label: 'Expired session' },
] as const

type ProfileVariant = typeof PROFILE_VARIANTS[number]['value']
type NoticeTone = 'info' | 'success' | 'warning' | 'error'

type Notice = {
  tone: NoticeTone
  icon: string
  title: string
  body: string
}

const UNSAVED_NOTICE: Notice = {
  tone: 'info',
  icon: 'i',
  title: 'Unsaved changes',
  body: 'Click Save interests to replace your saved list, or Cancel changes to restore.',
}

const MAX_NOTICE: Notice = {
  tone: 'warning',
  icon: '!',
  title: 'Maximum of 20 interests reached',
  body: 'Remove an existing interest before adding another.',
}

const SAVE_SUCCESS_NOTICE: Notice = {
  tone: 'success',
  icon: '✓',
  title: 'Interests saved (prototype)',
  body: 'Your saved interest list has been replaced in this prototype.',
}

export function ProfilePage() {
  const { user } = useAuth()
  const [variant, setVariant] = useState<ProfileVariant>('existing')
  const [savedInterests, setSavedInterests] = useState(DEFAULT_INTERESTS)
  const [draftInterests, setDraftInterests] = useState(DEFAULT_INTERESTS)
  const [interestInput, setInterestInput] = useState('')
  const [inputError, setInputError] = useState('')
  const [notice, setNotice] = useState<Notice | null>(null)
  const [isSaving, setIsSaving] = useState(false)
  const saveTimer = useRef<number | null>(null)

  const isExpired = variant === 'expired-session'
  const isDirty = savedInterests.length !== draftInterests.length
    || savedInterests.some((interest, index) => interest !== draftInterests[index])
  const isAtMax = draftInterests.length >= MAX_INTERESTS

  useEffect(() => {
    const previousTitle = document.title
    document.title = 'My profile — AI Travel Planner'
    return () => {
      document.title = previousTitle
    }
  }, [])

  useEffect(() => () => {
    if (saveTimer.current !== null) {
      window.clearTimeout(saveTimer.current)
    }
  }, [])

  const visibleNotice = isAtMax && !isSaving
    ? MAX_NOTICE
    : isSaving
      ? null
      : notice?.title === UNSAVED_NOTICE.title && !isDirty
        ? null
        : notice ?? (isDirty ? UNSAVED_NOTICE : null)

  function applyVariant(nextVariant: ProfileVariant) {
    if (saveTimer.current !== null) {
      window.clearTimeout(saveTimer.current)
      saveTimer.current = null
    }

    setVariant(nextVariant)
    setInterestInput('')
    setInputError('')
    setNotice(null)
    setIsSaving(false)

    switch (nextVariant) {
      case 'existing':
        setSavedInterests([...DEFAULT_INTERESTS])
        setDraftInterests([...DEFAULT_INTERESTS])
        break
      case 'first-visit':
        setSavedInterests([])
        setDraftInterests([])
        break
      case 'unsaved':
        setSavedInterests([...DEFAULT_INTERESTS])
        setDraftInterests([...DEFAULT_INTERESTS, 'Night markets'])
        setNotice(UNSAVED_NOTICE)
        break
      case 'invalid-duplicate':
        setSavedInterests([...DEFAULT_INTERESTS])
        setDraftInterests([...DEFAULT_INTERESTS])
        setInterestInput('  specialty COFFEE  ')
        setInputError('"specialty COFFEE" is already in your list (duplicates are rejected ignoring spaces and case).')
        break
      case 'max-reached':
        setSavedInterests([...TWENTY_SAMPLE_INTERESTS])
        setDraftInterests([...TWENTY_SAMPLE_INTERESTS])
        break
      case 'saving':
        setSavedInterests([...DEFAULT_INTERESTS])
        setDraftInterests([...DEFAULT_INTERESTS, 'Riverfront walks'])
        setIsSaving(true)
        break
      case 'save-success': {
        const interests = [...DEFAULT_INTERESTS, 'Riverfront walks']
        setSavedInterests(interests)
        setDraftInterests(interests)
        setNotice(SAVE_SUCCESS_NOTICE)
        break
      }
      case 'save-failure':
        setSavedInterests([...DEFAULT_INTERESTS])
        setDraftInterests([...DEFAULT_INTERESTS, 'Bookstores in District 1'])
        setNotice({
          tone: 'error',
          icon: '×',
          title: 'Could not save interests',
          body: 'Save failed due to a temporary service issue. Your unsaved edits have been retained.',
        })
        break
      case 'expired-session':
        setSavedInterests([...DEFAULT_INTERESTS])
        setDraftInterests([...DEFAULT_INTERESTS])
        break
    }
  }

  function handleAddInterest(event: FormEvent<HTMLFormElement>) {
    event.preventDefault()
    if (isSaving) return

    setInputError('')
    setNotice(null)

    if (draftInterests.length >= MAX_INTERESTS) {
      setInputError('Maximum of 20 interests reached.')
      return
    }

    const trimmedInterest = interestInput.trim()
    if (trimmedInterest.length < 1 || trimmedInterest.length > 64) {
      setInputError('Enter between 1 and 64 characters after trimming spaces.')
      return
    }

    const normalizedInterest = trimmedInterest.toLowerCase()
    if (draftInterests.some((interest) => interest.trim().toLowerCase() === normalizedInterest)) {
      setInputError(`"${trimmedInterest}" is already in your list (duplicates are rejected ignoring spaces and case).`)
      return
    }

    setDraftInterests((interests) => [...interests, trimmedInterest])
    setInterestInput('')
    setNotice(UNSAVED_NOTICE)
  }

  function removeInterest(index: number) {
    if (isSaving) return
    setDraftInterests((interests) => interests.filter((_, itemIndex) => itemIndex !== index))
    setInputError('')
    setNotice(UNSAVED_NOTICE)
  }

  function clearInterests() {
    if (isSaving) return
    setDraftInterests([])
    setInputError('')
    setNotice(UNSAVED_NOTICE)
  }

  function cancelChanges() {
    if (isSaving) return
    setDraftInterests([...savedInterests])
    setInputError('')
    setNotice(null)
  }

  function saveInterests() {
    if (isSaving || !isDirty) return

    const interestsToSave = [...draftInterests]
    setInputError('')
    setNotice(null)
    setIsSaving(true)
    saveTimer.current = window.setTimeout(() => {
      saveTimer.current = null
      setIsSaving(false)
      setSavedInterests(interestsToSave)
      setNotice(SAVE_SUCCESS_NOTICE)
    }, 500)
  }

  return (
    <div className="profile-shell">
      <header className="profile-header">
        <div className="profile-header-inner">
          <div className="profile-header-top">
            <Link className="profile-brand" to="/profile" aria-label="AI Travel Planner profile">
              <span className="profile-brand-mark" aria-hidden="true">✦</span>
              <span className="profile-brand-name">AI Travel Planner</span>
            </Link>
            <div className="profile-header-tools">
              <span className="profile-locale">VND · HCMC (UTC+7)</span>
              <SignOutButton />
              <label className="profile-variant">
                <span>State:</span>
                <select
                  value={variant}
                  onChange={(event) => {
                    const selected = PROFILE_VARIANTS.find((option) => option.value === event.target.value)
                    if (selected) applyVariant(selected.value)
                  }}
                  aria-label="Profile prototype state"
                >
                  {PROFILE_VARIANTS.map((option) => (
                    <option key={option.value} value={option.value}>{option.label}</option>
                  ))}
                </select>
              </label>
            </div>
          </div>
          <nav className="profile-navigation" aria-label="Signed-in navigation">
            <span className="profile-nav-placeholder" title="Places browsing is not included in this prototype">Places</span>
            <Link className="profile-nav-item profile-nav-item-active" to="/profile" aria-current="page">Profile</Link>
            <Link className="profile-nav-item" to="/my-places">My places</Link>
          </nav>
        </div>
      </header>

      <main className="profile-workspace">
        <div className="profile-content">
          <header className="profile-page-heading">
            <h1>My profile</h1>
            <p>
              View your display name and manage your personal travel interests. Sample data only — changes in this prototype are not persisted to a backend.
            </p>
          </header>

          {isExpired ? (
            <section className="profile-expired" role="alert" aria-labelledby="expired-title">
              <div className="profile-expired-copy">
                <span className="profile-expired-icon" aria-hidden="true">!</span>
                <div>
                  <h2 id="expired-title">Session expired</h2>
                  <p>
                    Your session has expired. Sign in again to view or update your profile interests. Public Places browsing remains available.
                  </p>
                </div>
              </div>
              <div className="profile-actions">
                <Link className="profile-button profile-button-primary" to="/sign-in">Sign in</Link>
                <Link className="profile-button profile-button-secondary" to="/sign-in">Browse public Places</Link>
              </div>
            </section>
          ) : (
            <div className="profile-panels">
              <section className="profile-panel profile-identity" aria-labelledby="identity-heading">
                <div className="profile-panel-heading">
                  <h2 id="identity-heading">Member identity</h2>
                  <span className="profile-readonly">Read-only</span>
                </div>
                <div className="profile-identity-value">
                  <div>
                    <span className="profile-field-label">Display name</span>
                    <p>{user?.displayName ?? 'Traveler'}</p>
                  </div>
                </div>
              </section>

              <section className="profile-panel profile-interests" aria-labelledby="interests-heading">
                <div className="profile-interests-heading">
                  <div>
                    <h2 id="interests-heading">Personal interests</h2>
                    <p>
                      Add free-text interests (1–64 characters each, up to 20) to describe what you enjoy exploring. Saving replaces your entire saved list. Interests do not grant permissions or override venue planning rules.
                    </p>
                  </div>
                  <output className="profile-counter" aria-live="polite">
                    {draftInterests.length} / {MAX_INTERESTS}
                  </output>
                </div>

                {visibleNotice && (
                  <div className={`profile-notice profile-notice-${visibleNotice.tone}`} role="status">
                    <span className="profile-notice-icon" aria-hidden="true">{visibleNotice.icon}</span>
                    <div>
                      <strong>{visibleNotice.title}</strong>
                      <p>{visibleNotice.body}</p>
                    </div>
                  </div>
                )}

                <form className="profile-add-form" onSubmit={handleAddInterest} noValidate>
                  <label htmlFor="profile-interest-input">Add an interest</label>
                  <div className="profile-add-controls">
                    <input
                      id="profile-interest-input"
                      type="text"
                      maxLength={80}
                      autoComplete="off"
                      value={interestInput}
                      onChange={(event) => setInterestInput(event.target.value)}
                      aria-invalid={Boolean(inputError)}
                      aria-describedby={inputError ? 'profile-interest-error' : undefined}
                      placeholder="Type any interest, e.g. French colonial architecture"
                      disabled={isSaving || isAtMax}
                    />
                    <button className="profile-button profile-button-primary" type="submit" disabled={isSaving || isAtMax}>
                      <span aria-hidden="true">+</span> Add
                    </button>
                  </div>
                  {inputError && <p id="profile-interest-error" className="profile-input-error" role="alert">{inputError}</p>}
                </form>

                <div className="profile-chip-section">
                  <div className="profile-chip-heading">
                    <span>Selected interests (ordered)</span>
                    {draftInterests.length > 0 && (
                      <button type="button" className="profile-remove-all" onClick={clearInterests} disabled={isSaving}>
                        Remove all
                      </button>
                    )}
                  </div>
                  <div className="profile-chips" aria-live="polite">
                    {draftInterests.length === 0 ? (
                      <p className="profile-empty">
                        No interests selected yet. Add a free-text interest above, or save an empty list.
                      </p>
                    ) : (
                      draftInterests.map((interest, index) => (
                        <span className="profile-chip" key={`${interest}-${index}`}>
                          <span>{interest}</span>
                          <button
                            type="button"
                            aria-label={`Remove ${interest}`}
                            onClick={() => removeInterest(index)}
                            disabled={isSaving}
                          >
                            ×
                          </button>
                        </span>
                      ))
                    )}
                  </div>
                </div>

                <footer className="profile-save-footer">
                  <p>
                    {isDirty
                      ? 'You have unsaved changes. Saving replaces your entire interest list.'
                      : 'All changes are saved in this prototype view.'}
                  </p>
                  <div className="profile-actions">
                    <button
                      className="profile-button profile-button-secondary"
                      type="button"
                      onClick={cancelChanges}
                      disabled={isSaving || !isDirty}
                    >
                      Cancel changes
                    </button>
                    <button
                      className="profile-button profile-button-primary"
                      type="button"
                      onClick={saveInterests}
                      disabled={isSaving || !isDirty}
                    >
                      {isSaving && <span className="profile-spinner" aria-hidden="true" />}
                      {isSaving ? 'Saving interests...' : 'Save interests'}
                    </button>
                  </div>
                </footer>
              </section>
            </div>
          )}
        </div>
      </main>
    </div>
  )
}
