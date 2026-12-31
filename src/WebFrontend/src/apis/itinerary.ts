import axios from "axios";
import apiClient from "./apiClient";

export type ItineraryItem = {
  itemId: string;
  name: string;
  travelerAlias: string;
  quantity: number;
  unitPriceVnd: number;
  totalPriceVnd: number;
};

export type ItineraryStop = {
  placeId: string;
  name: string;
  category?: string;
  district?: string;
  startTime: string;
  endTime: string;
  items: ItineraryItem[];
  costVnd: number;
  pinned?: boolean;
};

export type ItineraryDay = {
  date: string;
  stops: ItineraryStop[];
};

export type ItineraryDraft = {
  runId: string;
  revision?: number;
  scheduleId?: string;
  savedRevision?: number | null;
  status: "draft_ready" | "draft_with_issues";
  days: ItineraryDay[];
  totals?: {
    groupTotalVnd: number;
    groupBudgetVnd?: number;
    lowestCapVnd?: number;
    members: { travelerAlias: string; totalVnd: number }[];
  };
  validation?: {
    valid: boolean;
    issues?: { rule?: string; title: string; place?: string; message: string }[];
  };
};

/** Reads the private Graph 2 draft through the authenticated WebApi. */
export async function getItineraryDraft(runId: string): Promise<ItineraryDraft | null> {
  try {
    const { data } = await apiClient.get<ItineraryDraft>(`/agent/runs/${encodeURIComponent(runId)}/itinerary-draft`);
    return data;
  } catch (error) {
    if (axios.isAxiosError(error) && error.response?.status === 404) return null;
    throw error;
  }
}

export type DraftStop = {
  placeId: string;
  startTime: string;
  endTime: string;
  items: { itemId: string; travelerAlias: string; quantity: number }[];
};

export type DraftDay = { date: string; stops: DraftStop[] };

export type PrivateDraft = {
  scheduleId: string;
  revision: number;
  savedRevision: number | null;
  days: DraftDay[];
  removedPinnedPlaceIds: string[];
};

export type SaveViolation = {
  rule: string;
  code: string;
  path?: string | null;
  message: string;
};

export type SaveResult = {
  scheduleId: string;
  revision: number;
  savedRevision: number;
  groupTotalVnd: number;
  members: { travelerAlias: string; totalVnd: number }[];
  savedAt: string;
};

export type ManualDraft = {
  scheduleId: string;
  creationMode: "manual";
  runId: null;
  revision: number;
  savedRevision: number | null;
  days: DraftDay[];
  removedPinnedPlaceIds: string[];
};

export type ManualDraftRequest = {
  groupId: string;
  dates: string[];
  hours: { from: string; to: string };
  startingPoint?: string;
};

export type PlannerListItem = {
  scheduleId: string;
  creationMode: "manual" | "agent";
  groupId: string;
  groupName: string;
  revision: number;
  savedRevision: number | null;
  isSaved: boolean;
  isOwner: boolean;
  hasUnsavedChanges: boolean;
  openedAt: string;
  dates: string[];
  dayCount: number;
  stopCount: number;
};

export type PlannerList = {
  items: PlannerListItem[];
  activeGroupId: string | null;
};

export type ScheduleContextMember = {
  travelerAlias: string;
  accountId: string;
  displayName: string;
  capVnd: number | null;
  isCurrentMember: boolean;
};

export type ScheduleContext = {
  scheduleId: string;
  creationMode: "manual" | "agent";
  groupId: string;
  groupName: string;
  groupTotalVnd: number | null;
  dates: string[];
  hours: { from: string; to: string };
  startingPointId: string;
  members: ScheduleContextMember[];
};

/** Lists the group's saved plans and the caller's own drafts (F7 GET /planner). */
export async function getPlannerList(): Promise<PlannerList> {
  const { data } = await apiClient.get<PlannerList>("/planner");
  return data;
}

/** Reads the planning context of a draft: dates, hours, group and members (F7 GET /schedules/{id}/context). */
export async function getScheduleContext(scheduleId: string): Promise<ScheduleContext> {
  const { data } = await apiClient.get<ScheduleContext>(`/schedules/${encodeURIComponent(scheduleId)}/context`);
  return data;
}

/** Creates an owner-only empty draft for manual planning (F7 POST /schedules/manual-drafts). */
export async function createManualDraft(request: ManualDraftRequest): Promise<ManualDraft> {
  const { data } = await apiClient.post<ManualDraft>("/schedules/manual-drafts", request);
  return data;
}

/** Binds the run's first private revision from the owner's reviewed days. */
export async function bindRunDraft(runId: string, days: DraftDay[]): Promise<PrivateDraft> {
  const { data } = await apiClient.post<PrivateDraft>(`/agent/runs/${encodeURIComponent(runId)}/draft`, { days });
  return data;
}

/** Reads the owner's private draft (F5 GET /schedules/{id}/draft). */
export async function getPrivateDraft(scheduleId: string): Promise<PrivateDraft | null> {
  try {
    const { data } = await apiClient.get<PrivateDraft>(`/schedules/${encodeURIComponent(scheduleId)}/draft`);
    return data;
  } catch (error) {
    if (axios.isAxiosError(error) && error.response?.status === 404) return null;
    throw error;
  }
}

/** Persists the owner's edits as a new private revision (F5 PUT /schedules/{id}/draft). */
export async function updatePrivateDraft(
  scheduleId: string,
  revision: number,
  days: DraftDay[],
): Promise<PrivateDraft> {
  const { data } = await apiClient.put<PrivateDraft>(`/schedules/${encodeURIComponent(scheduleId)}/draft`, {
    revision,
    days,
  });
  return data;
}

/** Discards the owner's never-saved private draft (soft archive). */
export async function discardPrivateDraft(scheduleId: string): Promise<void> {
  await apiClient.delete(`/schedules/${encodeURIComponent(scheduleId)}/draft`);
}

/** Validates and publishes the exact revision (F6 POST /schedules/{id}/save). */
export async function saveSchedule(
  scheduleId: string,
  revision: number,
  days: DraftDay[],
  mutationId: string,
): Promise<SaveResult> {
  const { data } = await apiClient.post<SaveResult>(
    `/schedules/${encodeURIComponent(scheduleId)}/save`,
    { revision, days, removedPinnedPlaceIds: [] },
    { headers: { "Idempotency-Key": mutationId } },
  );
  return data;
}

export function readSaveViolations(error: unknown): SaveViolation[] {
  if (!axios.isAxiosError(error)) return [];
  const violations = (error.response?.data as { violations?: SaveViolation[] } | undefined)?.violations;
  return Array.isArray(violations) ? violations : [];
}

export type WorkingCopy = {
  scheduleId: string;
  creationMode: "manual" | "agent";
  groupId: string;
  currentRevision: number;
  savedRevision: number | null;
  isOwner: boolean;
  hasUnsavedChanges: boolean;
  days: DraftDay[];
  removedPinnedPlaceIds: string[];
  pinRemovalAcknowledged: boolean;
  updatedAt: string;
};

export type WorkingCopyUpdateResult = {
  scheduleId: string;
  revision: number;
  savedRevision: number | null;
  hasUnsavedChanges: boolean;
  days: DraftDay[];
  removedPinnedPlaceIds: string[];
  pinRemovalAcknowledged: boolean;
  retryReplay: boolean;
};

/** Reads the shared working copy of a saved group schedule (F8 GET /working-copy). */
export async function getWorkingCopy(scheduleId: string): Promise<WorkingCopy> {
  const { data } = await apiClient.get<WorkingCopy>(
    `/schedules/${encodeURIComponent(scheduleId)}/working-copy`,
  );
  return data;
}

/** Replaces the full working copy at an expected revision (F8 PUT /working-copy). */
export async function putWorkingCopy(
  scheduleId: string,
  expectedRevision: number,
  days: DraftDay[],
  options: {
    removedPinnedPlaceIds?: string[];
    pinRemovalAcknowledged?: boolean;
    mutationId?: string;
  } = {},
): Promise<WorkingCopyUpdateResult> {
  const { data } = await apiClient.put<WorkingCopyUpdateResult>(
    `/schedules/${encodeURIComponent(scheduleId)}/working-copy`,
    {
      expectedRevision,
      days,
      removedPinnedPlaceIds: options.removedPinnedPlaceIds ?? [],
      pinRemovalAcknowledged: options.pinRemovalAcknowledged ?? false,
    },
    { headers: { "Idempotency-Key": options.mutationId ?? crypto.randomUUID() } },
  );
  return data;
}
