import axios from 'axios'
import apiClient from './apiClient'

export type ItineraryItem = {
  itemId: string
  name: string
  travelerAlias: string
  quantity: number
  unitPriceVnd: number
  totalPriceVnd: number
}

export type ItineraryStop = {
  placeId: string
  name: string
  category?: string
  district?: string
  startTime: string
  endTime: string
  items: ItineraryItem[]
  costVnd: number
  pinned?: boolean
}

export type ItineraryDay = {
  date: string
  stops: ItineraryStop[]
}

export type ItineraryDraft = {
  runId: string
  revision?: number
  status: 'draft_ready' | 'draft_with_issues'
  days: ItineraryDay[]
  totals?: {
    groupTotalVnd: number
    groupBudgetVnd?: number
    lowestCapVnd?: number
    members: { travelerAlias: string; totalVnd: number }[]
  }
  validation?: {
    valid: boolean
    issues?: { rule?: string; title: string; place?: string; message: string }[]
  }
}

/** Reads the private Graph 2 draft through the authenticated WebApi. */
export async function getItineraryDraft(runId: string): Promise<ItineraryDraft | null> {
  try {
    const { data } = await apiClient.get<ItineraryDraft>(
      `/agent/runs/${encodeURIComponent(runId)}/itinerary-draft`,
    )
    return data
  } catch (error) {
    if (axios.isAxiosError(error) && error.response?.status === 404) return null
    throw error
  }
}
