import axios from 'axios'
import apiClient from './apiClient'

export type Graph1Request = {
  dates: string[]
  dailyWindow: { startTime: string; endTime: string }
  startingPlaceId: string
}

export type Candidate = {
  placeId: string
  name: string
  category: string
  district: string
  address: string
  scores: { travelerAlias: string; score: number; reason: string }[]
  menuItems: { itemId: string; name: string; kind: string; priceVnd: number }[]
}

export type Selection = { selectedPlaceIds: string[]; pinnedPlaceIds: string[] }

export type Graph1Run = {
  runId: string
  status: 'collecting_candidates' | 'awaiting_candidate_confirmation' | 'candidates_confirmed' | 'failed'
  candidates?: Candidate[]
  dayFramework?: { date: string; morning: string[]; afternoon: string[]; evening: string[] }[]
  confirmation?: Selection
  error?: { code: string }
}

export type Graph1RunHistoryItem = {
  runId: string
  status: Graph1Run['status']
  startedAt: string
  failureCode?: string | null
  groupName: string
  dates: string[]
}

export async function getGraph1RunHistory(): Promise<Graph1RunHistoryItem[]> {
  const { data } = await apiClient.get<{ items: Graph1RunHistoryItem[]; count: number }>('/agent/runs')
  return data.items
}

/**
 * What a failure code means for the user. The codes come from the backend's
 * run failure codes (Graph1RunsController maps them to HTTP statuses).
 */
export function runFailureExplanation(code: string | null | undefined): string {
  switch (code) {
    case 'provider-unavailable':
      return 'The AI model is temporarily unavailable. Retry in a few minutes.'
    case 'candidate-dispatch-timeout':
      return 'The planner worker did not start in time. Retry the request.'
    case 'candidate-time-limit':
      return 'Candidate discovery took too long. Try fewer days or a smaller group.'
    case 'candidate-tool-limit':
      return 'The agent used its tool-call limit before proposing places.'
    case 'candidate-repair-limit':
      return 'The agent could not repair its proposal within the allowed rounds.'
    case 'candidate-catalog-changed':
      return 'The place catalog changed while planning. Start a new request.'
    case 'insufficient-candidates':
      return 'Too few places matched your group and dates. Widen the dates or interests.'
    case 'model-input-too-large':
      return 'The request was too large for the model.'
    case 'worker-interrupted':
      return 'The planner worker stopped before finishing. Retry the request.'
    case 'synthetic-fixture-required':
      return 'This environment is missing planning data.'
    default:
      return code ? `The run failed (${code}).` : 'The run failed for an unknown reason.'
  }
}

export async function createGraph1Run(request: Graph1Request, key: string): Promise<Graph1Run> {
  try {
    const { data } = await apiClient.post<Graph1Run>('/agent/runs', request, {
      headers: { 'Idempotency-Key': key },
    })
    return data
  } catch (error) {
    if (axios.isAxiosError<{ code?: string; runId?: string }>(error)
      && error.response?.status === 409
      && error.response.data.code === 'run-in-progress'
      && error.response.data.runId) {
      return getGraph1Run(error.response.data.runId)
    }
    throw error
  }
}

export async function getGraph1Run(runId: string): Promise<Graph1Run> {
  const { data } = await apiClient.get<Graph1Run>(`/agent/runs/${encodeURIComponent(runId)}`)
  return data
}

export async function confirmGraph1Run(runId: string, selection: Selection): Promise<void> {
  await apiClient.post(`/agent/runs/${encodeURIComponent(runId)}/candidate-confirmations`, selection)
}
