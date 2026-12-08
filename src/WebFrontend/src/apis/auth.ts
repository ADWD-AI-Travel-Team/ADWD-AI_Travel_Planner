import axios from 'axios'
import apiClient from './apiClient'

export type SignInRequest = {
  email: string
  password: string
}

export type SignUpRequest = SignInRequest & {
  displayName: string
}

export type AuthUser = {
  accountId?: string
  displayName: string
  email?: string
  interests?: string[]
}

type AuthSessionResponse = {
  accountId: string
  displayName: string
  email: string
}

type ProfileResponse = {
  displayName: string
  interests: string[]
}

type ApiProblem = {
  title?: string
  detail?: string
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
  const { data } = await apiClient.get<ProfileResponse>('/me/profile')
  return data
}

export function getAuthErrorMessage(error: unknown, fallback: string): string {
  if (axios.isAxiosError<ApiProblem>(error)) {
    return error.response?.data?.detail
      ?? error.response?.data?.title
      ?? fallback
  }

  return error instanceof Error ? error.message : fallback
}
