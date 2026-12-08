import { createContext } from 'react'
import type { AuthUser, SignInRequest, SignUpRequest } from '../apis/auth'

export type AuthStatus = 'loading' | 'authenticated' | 'unauthenticated' | 'error'

export type AuthContextValue = {
  status: AuthStatus
  user: AuthUser | null
  error: string | null
  refreshSession: () => Promise<void>
  signIn: (request: SignInRequest) => Promise<void>
  signUp: (request: SignUpRequest) => Promise<void>
  signOut: () => Promise<void>
}

export const AuthContext = createContext<AuthContextValue | null>(null)
