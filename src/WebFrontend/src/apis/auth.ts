import apiClient from './apiClient'
import { getMemberProfile } from './member'

export type SignInRequest = {
  email: string
  password: string
}

export type AuthUser = {
  accountId?: string
  displayName: string
  email?: string
  interests?: string[]
}

export type SignUpRequest = SignInRequest & {
  displayName: string
}

type AuthSessionResponse = {
  accountId: string
  displayName: string
  email: string
}

export async function signIn(request: SignInRequest): Promise<AuthUser> {
  await apiClient.post('/auth/sessions', request)
  return getCurrentUser()
}

export async function signUp(request: SignUpRequest): Promise<AuthUser> {
  const { data } = await apiClient.post<AuthSessionResponse>('/auth/accounts', request)
  return data
}

export async function signOut(): Promise<void> {
  await apiClient.delete('/auth/session')
}

export async function getCurrentUser(): Promise<AuthUser> {
  return getMemberProfile()
}
