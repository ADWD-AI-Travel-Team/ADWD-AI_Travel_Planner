import axios from 'axios'
import { useCallback, useEffect, useState, type ReactNode } from 'react'
import { getApiErrorMessage } from '../apis/errors'
import {
  getCurrentUser,
  signIn as signInRequest,
  signOut as signOutRequest,
  signUp as signUpRequest,
  type AuthUser,
  type SignInRequest,
  type SignUpRequest,
} from '../apis/auth'
import { AuthContext, type AuthStatus } from './auth-context'

export function AuthProvider({ children }: { children: ReactNode }) {
  const [status, setStatus] = useState<AuthStatus>('loading')
  const [user, setUser] = useState<AuthUser | null>(null)
  const [error, setError] = useState<string | null>(null)

  const applySessionError = useCallback((requestError: unknown) => {
    if (axios.isAxiosError(requestError) && requestError.response?.status === 401) {
      setUser(null)
      setStatus('unauthenticated')
      return
    }

    setUser(null)
    setError(getApiErrorMessage(requestError, 'Could not verify your session.'))
    setStatus('error')
  }, [])

  const loadSession = useCallback(async () => {
    try {
      const currentUser = await getCurrentUser()
      setUser(currentUser)
      setStatus('authenticated')
    } catch (requestError) {
      applySessionError(requestError)
    }
  }, [applySessionError])

  const refreshSession = useCallback(async () => {
    setStatus('loading')
    setError(null)
    await loadSession()
  }, [loadSession])

  useEffect(() => {
    let active = true
    getCurrentUser()
      .then((currentUser) => {
        if (!active) return
        setUser(currentUser)
        setStatus('authenticated')
      })
      .catch((requestError: unknown) => {
        if (active) applySessionError(requestError)
      })

    return () => {
      active = false
    }
  }, [applySessionError])

  const signIn = useCallback(async (request: SignInRequest) => {
    const authenticatedUser = await signInRequest(request)
    setUser(authenticatedUser)
    setError(null)
    setStatus('authenticated')
  }, [])

  const signUp = useCallback(async (request: SignUpRequest) => {
    const newUser = await signUpRequest(request)
    setUser(newUser)
    setError(null)
    setStatus('authenticated')
  }, [])

  const signOut = useCallback(async () => {
    await signOutRequest()
    setUser(null)
    setError(null)
    setStatus('unauthenticated')
  }, [])

  return (
    <AuthContext.Provider value={{ status, user, error, refreshSession, signIn, signUp, signOut }}>
      {children}
    </AuthContext.Provider>
  )
}
