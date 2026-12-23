import { useEffect, useState, type FormEvent } from 'react'
import { Link } from 'react-router-dom'
import { SignOutButton } from '../components/SignOutButton'
import { useAuth } from '../contexts/useAuth'
import { useProfile } from '../hooks/useProfile'

const MAX_INTERESTS = 20

type Notice = {
  tone: 'info' | 'success' | 'warning'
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
  title: 'Interests saved',
  body: 'Your personal interests have been updated.',
}

export function ProfilePage() {
  const { user } = useAuth()
  const {
    profile,
    draftInterests,
    setDraftInterests,
    isLoading,
    isSaving,
    error,
    refresh,
    saveInterests,
  } = useProfile()
  const [interestInput, setInterestInput] = useState('')
  const [inputError, setInputError] = useState('')
  const [notice, setNotice] = useState<Notice | null>(null)

  const isDirty = profile !== null
    && (profile.interests.length !== draftInterests.length
      || profile.interests.some((interest, index) => interest !== draftInterests[index]))
  const isAtMax = draftInterests.length >= MAX_INTERESTS
  const visibleNotice = isAtMax
    ? MAX_NOTICE
    : isDirty
      ? UNSAVED_NOTICE
      : notice

  useEffect(() => {
    const previousTitle = document.title
    document.title = 'My profile — AI Travel Planner'
    return () => {
      document.title = previousTitle
    }
  }, [])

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
  }

  function removeInterest(index: number) {
    if (isSaving) return
    setDraftInterests((interests) => interests.filter((_, itemIndex) => itemIndex !== index))
    setInputError('')
    setNotice(null)
  }

  function clearInterests() {
    if (isSaving) return
    setDraftInterests([])
    setInputError('')
    setNotice(null)
  }

  function cancelChanges() {
    if (isSaving || !profile) return
    setDraftInterests(profile.interests)
    setInputError('')
    setNotice(null)
  }

  async function handleSaveInterests() {
    if (isSaving || !isDirty) return
    setInputError('')
    setNotice(null)
    if (await saveInterests()) {
      setNotice(SAVE_SUCCESS_NOTICE)
    }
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
            </div>
          </div>
          <nav className="profile-navigation" aria-label="Signed-in navigation">
            <Link className="profile-nav-item" to="/places">Places</Link>
            <Link className="profile-nav-item profile-nav-item-active" to="/profile" aria-current="page">Profile</Link>
            <Link className="profile-nav-item" to="/my-places">My places</Link>
            <Link className="profile-nav-item" to="/feed">Moments</Link>
            <Link className="profile-nav-item" to="/companions">Companions</Link>
            <Link className="profile-nav-item" to="/promotions">Promotions</Link>
            <Link className="profile-nav-item" to="/groups">Groups</Link>
            <Link className="profile-nav-item" to="/plan">Plan a trip</Link>
          </nav>
        </div>
      </header>

      <main className="profile-workspace">
        <div className="profile-content">
          <header className="profile-page-heading">
            <h1>My profile</h1>
            <p>View your display name and manage your saved personal travel interests.</p>
          </header>

          {error && (
            <div className="profile-notice profile-notice-error" role="alert">
              <span className="profile-notice-icon" aria-hidden="true">×</span>
              <div>
                <strong>Could not load or update your profile</strong>
                <p>{error}</p>
              </div>
              <button
                className="profile-button profile-button-secondary"
                type="button"
                onClick={() => void (profile && isDirty ? saveInterests() : refresh())}
                disabled={isLoading || isSaving}
              >
                Retry
              </button>
            </div>
          )}

          {isLoading ? (
            <p aria-live="polite" aria-busy="true">Loading your profile…</p>
          ) : profile ? (
            <div className="profile-panels">
              <section className="profile-panel profile-identity" aria-labelledby="identity-heading">
                <div className="profile-panel-heading">
                  <h2 id="identity-heading">Member identity</h2>
                  <span className="profile-readonly">Read-only</span>
                </div>
                <div className="profile-identity-value">
                  <div>
                    <span className="profile-field-label">Display name</span>
                    <p>{profile.displayName || user?.displayName || 'Traveler'}</p>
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
                      : 'All changes are saved.'}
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
                      onClick={() => void handleSaveInterests()}
                      disabled={isSaving || !isDirty}
                    >
                      {isSaving && <span className="profile-spinner" aria-hidden="true" />}
                      {isSaving ? 'Saving interests...' : 'Save interests'}
                    </button>
                  </div>
                </footer>
              </section>
            </div>
          ) : null}
        </div>
      </main>
    </div>
  )
}
