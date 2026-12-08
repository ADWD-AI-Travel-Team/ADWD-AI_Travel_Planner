import { useState } from 'react'
import { useNavigate } from 'react-router-dom'
import { getApiErrorMessage } from '../apis/errors'
import { useAuth } from '../contexts/useAuth'

export function SignOutButton() {
  const { signOut } = useAuth()
  const navigate = useNavigate()
  const [error, setError] = useState('')
  const [isSigningOut, setIsSigningOut] = useState(false)

  async function handleSignOut() {
    setIsSigningOut(true)
    setError('')
    try {
      await signOut()
      navigate('/sign-in', { replace: true })
    } catch (signOutError) {
      setError(getApiErrorMessage(signOutError, 'Could not sign out. Please try again.'))
    } finally {
      setIsSigningOut(false)
    }
  }

  return (
    <>
      <button
        className="profile-signout"
        type="button"
        onClick={() => void handleSignOut()}
        disabled={isSigningOut}
      >
        {isSigningOut ? 'Signing out…' : 'Sign out'}
      </button>
      {error && <span role="alert">{error}</span>}
    </>
  )
}
