import axios from 'axios'
import apiClient from './apiClient'

export type ItineraryStop = {
  placeId: string
  name: string
  category?: string
  district?: string
  startTime: string
  endTime: string
  itemName?: string
  costVnd: number
  pinned?: boolean
}

export type ItineraryDay = {
  date: string
  stops: ItineraryStop[]
}

export type ItineraryDraft = {
  runId: string
  revision: number
  status: 'draft' | 'validated' | 'saved'
  days: ItineraryDay[]
  totals?: {
    perPersonVnd: number
    groupTotalVnd: number
    groupBudgetVnd?: number
    lowestCapVnd?: number
  }
  validation?: {
    valid: boolean
    issues?: { rule: string; title: string; place?: string; message: string }[]
  }
  createdAt?: string
}

/**
 * Temporary fixture for the “Review your plan” page while the
 * `GET /agent/runs/{runId}/itinerary-draft` endpoint is not implemented.
 * Shapes match what Graph 2 is expected to hand off to Core.
 * Delete this together with `USE_MOCK_DRAFT` once the endpoint exists.
 */
const MOCK_DRAFT: ItineraryDraft = {
  runId: 'mock-run',
  revision: 3,
  status: 'draft',
  createdAt: '2026-12-15T02:05:00Z',
  days: [
    {
      date: '2026-12-16',
      stops: [
        { placeId: 'p-001', name: 'Dinh Độc Lập', category: 'Historic Landmark', district: 'District 1', startTime: '08:30', endTime: '10:00', itemName: 'General Admission (Main Building)', costVnd: 40000, pinned: true },
        { placeId: 'p-005', name: 'Bưu điện Trung tâm Sài Gòn', category: 'Historic Landmark', district: 'District 1', startTime: '10:15', endTime: '11:15', itemName: 'Self-guided hall visit', costVnd: 0 },
        { placeId: 'p-004', name: 'Phở Hòa Pasteur', category: 'Local Dining', district: 'District 3', startTime: '11:45', endTime: '13:00', itemName: 'Phở Tái Nạm (Regular bowl)', costVnd: 95000, pinned: true },
        { placeId: 'p-003', name: 'Chợ Bến Thành', category: 'Market', district: 'District 1', startTime: '13:30', endTime: '15:30', itemName: 'Market walk & craft stalls', costVnd: 0 },
      ],
    },
    {
      date: '2026-12-17',
      stops: [
        { placeId: 'p-002', name: 'Bảo tàng Chứng tích Chiến tranh', category: 'Museum', district: 'District 3', startTime: '08:30', endTime: '10:30', itemName: 'Standard Museum Ticket', costVnd: 40000 },
        { placeId: 'p-010', name: 'Bảo tàng Mỹ thuật TP.HCM', category: 'Museum', district: 'District 1', startTime: '13:30', endTime: '15:30', itemName: 'Exhibition Admission', costVnd: 30000 },
        { placeId: 'p-006', name: 'Phố đi bộ Nguyễn Huệ', category: 'Public Space', district: 'District 1', startTime: '17:30', endTime: '19:30', itemName: 'Evening promenade', costVnd: 0 },
      ],
    },
  ],
  totals: { perPersonVnd: 205000, groupTotalVnd: 820000, groupBudgetVnd: 12000000, lowestCapVnd: 2500000 },
  validation: {
    valid: false,
    issues: [
      { rule: 'V2', title: 'Full opening-hour coverage', place: 'Day 1 · Dinh Độc Lập', message: 'The visit window crosses the midday closure (11:30–13:00).' },
      { rule: 'V3', title: 'Travel time gap', place: 'Day 1 · Bưu điện → Phở Hòa Pasteur', message: 'The 5-minute gap is below the travel buffer between District 1 and District 3.' },
    ],
  },
}

/**
 * Flip to false when the draft endpoint is available.
 * While true, the review page renders MOCK_DRAFT so the layout can be checked.
 */
const USE_MOCK_DRAFT = true

/**
 * Reads the private itinerary draft that Graph 2 produced for a run.
 * Returns null while the draft is not available yet (the backend has not
 * stored it), so the review page can keep polling without surfacing an error.
 */
export async function getItineraryDraft(runId: string): Promise<ItineraryDraft | null> {
  if (USE_MOCK_DRAFT) return { ...MOCK_DRAFT, runId }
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
