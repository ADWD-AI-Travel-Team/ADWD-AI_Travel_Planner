import { useEffect, useMemo, useState, type DragEvent, type FormEvent } from "react";
import axios from "axios";
import { Link, useNavigate, useParams } from "react-router-dom";
import { PlacesHeader } from "../components/PlacesHeader";
import {
  createManualDraft,
  getPrivateDraft,
  getScheduleContext,
  saveSchedule,
  readSaveViolations,
  updatePrivateDraft,
  type DraftDay,
  type DraftStop,
  type ManualDraft,
  type PrivateDraft,
  type SaveResult,
  type SaveViolation,
  type ScheduleContext,
} from "../apis/itinerary";
import { getPlaceDetail, getPlaces, type PlaceDetail, type PlaceSummary, type PlacesPage } from "../apis/places";
import { getApiErrorMessage, isConflictError } from "../apis/errors";
import { getGroup, getGroups, type GroupDetail, type GroupSummary } from "../apis/groups";
import "./manual-planning.css";

type Banner = {
  kind: "success" | "warning" | "error";
  title: string;
  message: string;
  details?: string[];
};

type Stop = {
  uid: string;
  placeId: string;
  placeName: string;
  dayIndex: number;
  start: string;
  end: string;
  items: { itemId: string; label: string; priceVnd: number | null; quantities: Record<string, number> }[];
};

type Member = ScheduleContext["members"][number];

const TIME_PATTERN = /^([01]\d|2[0-3]):[0-5]\d$/;

function tripDates(start: string, days: number): string[] {
  if (!start) return [];
  const first = new Date(`${start}T00:00:00Z`);
  if (Number.isNaN(first.getTime())) return [];
  return Array.from({ length: days }, (_, index) =>
    new Date(first.getTime() + index * 86_400_000).toISOString().slice(0, 10),
  );
}

function dayLabel(date: string, index: number): string {
  const parsed = new Date(`${date}T00:00:00Z`);
  if (Number.isNaN(parsed.getTime())) return `Day ${index}`;
  return parsed.toLocaleDateString("en-GB", { day: "2-digit", month: "short", timeZone: "UTC" });
}

function vnd(amount: number | null | undefined): string {
  if (amount === null || amount === undefined) return "Price unavailable";
  if (amount === 0) return "Free (0 ₫)";
  return `${amount.toLocaleString("vi-VN")} ₫`;
}

/** Message plus HTTP status and problem code, so the real cause is visible in the banner. */
function describeError(cause: unknown, fallback: string): string {
  const message = getApiErrorMessage(cause, fallback);
  if (!axios.isAxiosError(cause)) return message;
  const status = cause.response?.status;
  const code = (cause.response?.data as { code?: string } | undefined)?.code;
  const parts = [status ? `HTTP ${status}` : null, code ?? null].filter(Boolean);
  return parts.length > 0 ? `${message} (${parts.join(" · ")})` : message;
}

function toStops(days: DraftDay[]): Stop[] {
  return days.flatMap((day, dayIndex) =>
    day.stops.map((stop, stopIndex) => ({
      uid: `${dayIndex}-${stopIndex}-${stop.placeId}`,
      placeId: stop.placeId,
      placeName: stop.placeId,
      dayIndex,
      start: stop.startTime,
      end: stop.endTime,
      items: (stop.items ?? []).map((item) => ({
        itemId: item.itemId,
        label: item.itemId,
        priceVnd: null,
        quantities: { [item.travelerAlias]: item.quantity },
      })),
    })),
  );
}

function toDays(stops: Stop[], dates: string[]): DraftDay[] {
  return dates
    .map((date, index) => ({ date, index }))
    .filter(({ index }) => stops.some((stop) => stop.dayIndex === index))
    .map<DraftDay>(({ date, index }) => ({
      date,
      stops: stops
        .filter((stop) => stop.dayIndex === index)
        .map<DraftStop>((stop) => ({
          placeId: stop.placeId,
          startTime: stop.start,
          endTime: stop.end,
          items: Object.entries(stop.items[0]?.quantities ?? {}).flatMap(([travelerAlias, quantity]) =>
            stop.items.map((item) => ({ itemId: item.itemId, travelerAlias, quantity })),
          ),
        })),
    }));
}

/**
 * F7 manual editor, wired to the real backend: the setup (dates first) creates
 * a private draft, places come from the F1 catalog, members and caps come from
 * the group, and Update/Save go through the existing draft and Save endpoints.
 */
export function ManualPlanningPage() {
  const { scheduleId: routeScheduleId } = useParams();
  const navigate = useNavigate();
  const [scheduleId, setScheduleId] = useState(routeScheduleId ?? "");
  const [context, setContext] = useState<ScheduleContext | null>(null);
  const [draft, setDraft] = useState<PrivateDraft | null>(null);
  const [stops, setStops] = useState<Stop[]>([]);
  const [dates, setDates] = useState<string[]>([]);
  const [activeDay, setActiveDay] = useState(0);
  const [catalog, setCatalog] = useState<PlacesPage | null>(null);
  const [placeCache, setPlaceCache] = useState<Record<string, PlaceDetail>>({});
  const [filterCategory, setFilterCategory] = useState("");
  const [filterDistrict, setFilterDistrict] = useState("");
  const [placeQuery, setPlaceQuery] = useState("");
  const [showAllPlaces, setShowAllPlaces] = useState(false);
  const [banner, setBanner] = useState<Banner | null>(null);
  const [busy, setBusy] = useState(false);
  const [loading, setLoading] = useState(Boolean(routeScheduleId));
  const [saved, setSaved] = useState(false);
  const [draggingUid, setDraggingUid] = useState<string | null>(null);
  const [draggingPlaceId, setDraggingPlaceId] = useState<string | null>(null);
  const [dropTargetUid, setDropTargetUid] = useState<string | null>(null);
  const [dropDay, setDropDay] = useState<number | null>(null);

  const [groupId, setGroupId] = useState("");
  const [groups, setGroups] = useState<GroupSummary[]>([]);
  const [groupMembers, setGroupMembers] = useState<GroupDetail["members"]>([]);
  const [startDate, setStartDate] = useState(() => new Date().toISOString().slice(0, 10));
  const [dayCount, setDayCount] = useState(2);
  const [startTime, setStartTime] = useState("08:30");
  const [endTime, setEndTime] = useState("20:30");
  const [startingPlace, setStartingPlace] = useState("");

  const needsSetup = !scheduleId;

  useEffect(() => {
    document.title = "Plan manually — AI Travel Planner";
  }, []);

  useEffect(() => {
    if (banner?.kind !== "success") return;
    const timer = window.setTimeout(() => setBanner(null), 3500);
    return () => window.clearTimeout(timer);
  }, [banner]);

  useEffect(() => {
    const controller = new AbortController();
    getPlaces(new URLSearchParams({ page: "1", pageSize: "50" }), controller.signal)
      .then(setCatalog)
      .catch(() => setCatalog(null));
    return () => controller.abort();
  }, []);

  // Hydrate names and authoritative prices for stops loaded from an existing draft.
  useEffect(() => {
    const missingIds = Array.from(new Set(stops.map((stop) => stop.placeId)))
      .filter((id) => !placeCache[id]);
    if (missingIds.length === 0) return;
    let active = true;
    Promise.all(missingIds.map((id) => getPlaceDetail(id).catch(() => null)))
      .then((details) => {
        if (!active) return;
        const loaded = details.filter((detail): detail is PlaceDetail => detail !== null);
        if (loaded.length === 0) return;
        const byId = new Map(loaded.map((detail) => [detail.id, detail]));
        setPlaceCache((current) => ({ ...current, ...Object.fromEntries(byId) }));
        setStops((current) => current.map((stop) => {
          const detail = byId.get(stop.placeId);
          if (!detail) return stop;
          return {
            ...stop,
            placeName: stop.placeName === stop.placeId ? detail.name : stop.placeName,
            items: stop.items.map((item) => {
              const catalogItem = detail.menuItems.find((candidate) => candidate.id === item.itemId);
              return catalogItem
                ? { ...item, label: catalogItem.name, priceVnd: catalogItem.priceVnd }
                : item;
            }),
          };
        }));
      });
    return () => { active = false };
  }, [stops, placeCache]);

  useEffect(() => {
    if (!needsSetup) return;
    let active = true;
    getGroups()
      .then((result) => {
        if (!active) return;
        setGroups(result.items);
        const selected = result.items.find((group) => group.isActive) ?? result.items[0];
        if (selected) setGroupId(selected.groupId);
      })
      .catch(() => {
        if (active) setGroups([]);
      });
    return () => {
      active = false;
    };
  }, [needsSetup]);

  useEffect(() => {
    if (!needsSetup || !groupId) return;
    let active = true;
    getGroup(groupId)
      .then((detail) => {
        if (active) setGroupMembers(detail.members);
      })
      .catch(() => {
        if (active) setGroupMembers([]);
      });
    return () => {
      active = false;
    };
  }, [needsSetup, groupId]);

  useEffect(() => {
    if (!scheduleId) return;
    let active = true;
    getScheduleContext(scheduleId)
      .then((ctx) => {
        if (!active) return;
        setContext(ctx);
        setDates(ctx.dates);
      })
      .catch((cause: unknown) => {
        if (active)
          setBanner({
            kind: "warning",
            title: "Could not load the group context",
            message: `${describeError(cause, "Group members and caps are unavailable.")} Member quantities stay empty until this loads; reload the page to retry.`,
          });
      });
    getPrivateDraft(scheduleId)
      .then((current) => {
        if (!active) return;
        setDraft(current);
        if (current) {
          if (current.days.length > 0) setDates(current.days.map((day) => day.date));
          setStops(toStops(current.days));
          setActiveDay(0);
          if (current.savedRevision !== null && current.savedRevision === current.revision) setSaved(true);
        }
      })
      .catch((cause: unknown) => {
        if (active)
          setBanner({
            kind: "error",
            title: "Could not open the draft",
            message: describeError(cause, "Reload the page or start a new plan."),
          });
      })
      .finally(() => {
        if (active) setLoading(false);
      });
    return () => {
      active = false;
    };
  }, [scheduleId]);

  const members: Member[] = context?.members ?? [];
  const addedPlaceIds = useMemo(() => new Set(stops.map((stop) => stop.placeId)), [stops]);
  const filteredPlaces = useMemo(() => {
    const items = catalog?.items ?? [];
    const query = placeQuery.trim().toLowerCase();
    return items.filter(
      (place) =>
        !addedPlaceIds.has(place.id) &&
        (!query || place.name.toLowerCase().includes(query)) &&
        (!filterCategory || place.category === filterCategory) &&
        (!filterDistrict || place.district === filterDistrict),
    );
  }, [catalog, filterCategory, filterDistrict, placeQuery, addedPlaceIds]);
  const visiblePlaces = showAllPlaces ? filteredPlaces : filteredPlaces.slice(0, 20);
  const categories = useMemo(
    () => Array.from(new Set((catalog?.items ?? []).map((place) => place.category))).sort(),
    [catalog],
  );
  const districts = useMemo(
    () => Array.from(new Set((catalog?.items ?? []).map((place) => place.district))).sort(),
    [catalog],
  );

  const dayStops = stops.filter((stop) => stop.dayIndex === activeDay);
  const dayTotals: Record<number, number> = {};
  const stopCosts: Record<string, number | null> = {};
  stops.forEach((stop) => {
    let cost = 0;
    let unavailable = false;
    stop.items.forEach((item) => {
      if (item.priceVnd === null) {
        unavailable = true;
        return;
      }
      Object.values(item.quantities).forEach((quantity) => {
        cost += quantity * item.priceVnd!;
        dayTotals[stop.dayIndex] = (dayTotals[stop.dayIndex] ?? 0) + quantity * item.priceVnd!;
      });
    });
    stopCosts[stop.uid] = unavailable ? null : cost;
  });
  const stopIssues: Record<string, string[]> = {};
  stops.forEach((stop) => {
    const issues: string[] = [];
    if (!TIME_PATTERN.test(stop.start) || !TIME_PATTERN.test(stop.end) || stop.start >= stop.end) {
      issues.push("Start must be before end (HH:mm).");
    }
    if (context?.hours && (stop.start < context.hours.from || stop.end > context.hours.to)) {
      issues.push(`Outside the daily window ${context.hours.from}–${context.hours.to}.`);
    }
    if (issues.length > 0) stopIssues[stop.uid] = issues;
  });
  dates.forEach((_, index) => {
    const day = stops.filter((stop) => stop.dayIndex === index);
    for (let i = 1; i < day.length; i += 1) {
      if (day[i].start < day[i - 1].end) {
        (stopIssues[day[i].uid] ??= []).push("Overlaps or is out of order with the previous stop.");
      }
    }
  });
  const memberTotals: Record<string, number> = {};
  members.forEach((member) => {
    memberTotals[member.travelerAlias] = 0;
  });
  let hasUnavailablePrice = false;
  stops.forEach((stop) => {
    stop.items.forEach((item) => {
      if (item.priceVnd === null) {
        hasUnavailablePrice = true;
        return;
      }
      Object.entries(item.quantities).forEach(([alias, quantity]) => {
        if (memberTotals[alias] !== undefined) memberTotals[alias] += quantity * item.priceVnd!;
      });
    });
  });
  const groupTotal = Object.values(memberTotals).reduce((sum, amount) => sum + amount, 0);
  const groupCap = context?.groupTotalVnd ?? null;

  const blockers: string[] = [];
  dates.forEach((date, index) => {
    if (!stops.some((stop) => stop.dayIndex === index)) {
      blockers.push(`Day ${index + 1} (${dayLabel(date, index + 1)}) has no scheduled stops.`);
    }
  });
  if (stops.some((stop) => !TIME_PATTERN.test(stop.start) || !TIME_PATTERN.test(stop.end) || stop.start >= stop.end)) {
    blockers.push("Every stop needs HH:mm times with the start before the end.");
  }
  if (stops.some((stop) => stop.items.length === 0)) {
    blockers.push("Every stop needs at least one catalog item.");
  }
  if (stops.some((stop) =>
    !Object.values(stop.items[0]?.quantities ?? {}).some((quantity) => quantity > 0))) {
    blockers.push("Every stop needs a quantity of at least 1 for one member.");
  }
  if (members.some((member) => member.capVnd === null)) {
    blockers.push("A member of the group has no configured cap; Save will be rejected.");
  }
  if (hasUnavailablePrice) {
    blockers.push("A selected item has an unavailable price (it is not treated as 0 ₫).");
  }
  if (groupCap !== null && groupTotal > groupCap) {
    blockers.push(`Planned total ${vnd(groupTotal)} exceeds the group total ${vnd(groupCap)}.`);
  }
  const canSaveFinal = blockers.length === 0 && !saved;

  async function loadPlaceDetail(placeId: string): Promise<PlaceDetail | null> {
    if (placeCache[placeId]) return placeCache[placeId];
    try {
      const detail = await getPlaceDetail(placeId);
      setPlaceCache((current) => ({ ...current, [placeId]: detail }));
      return detail;
    } catch {
      setBanner({
        kind: "error",
        title: "Could not load place",
        message: "The place details are unavailable; try again.",
      });
      return null;
    }
  }

  function showBanner(next: Banner | null) {
    setBanner(next);
  }

  async function addPlace(place: PlaceSummary, dayIndex = activeDay) {
    if (needsSetup || dates.length === 0) {
      showBanner({
        kind: "warning",
        title: "Trip days are not loaded",
        message: "Reload the page to load the days of this draft before adding places.",
      });
      return;
    }
    if (members.length === 0) {
      showBanner({
        kind: "warning",
        title: "Group members not loaded",
        message: "Reload the page so the group members and caps load before adding places.",
      });
      return;
    }
    if (stops.some((stop) => stop.placeId === place.id)) {
      showBanner({
        kind: "warning",
        title: "Place already added",
        message: "Remove its stop from the itinerary before adding this place again.",
      });
      return;
    }
    const detail = await loadPlaceDetail(place.id);
    if (!detail || detail.menuItems.length === 0) {
      showBanner({
        kind: "warning",
        title: "No catalog items",
        message: "This place has no selectable item, so it cannot be added.",
      });
      return;
    }
    const first = detail.menuItems[0];
    setStops((current) => [
      ...current,
      {
        uid: `s-${Date.now()}`,
        placeId: place.id,
        placeName: place.name,
        dayIndex,
        start: "09:00",
        end: "10:00",
        items: [
          {
            itemId: first.id,
            label: first.name,
            priceVnd: first.priceVnd,
            quantities: Object.fromEntries(members.map((member) => [member.travelerAlias, 0])),
          },
        ],
      },
    ]);
    setSaved(false);
    showBanner(null);
  }

  function updateStop(uid: string, patch: Partial<Stop>) {
    setStops((current) => current.map((stop) => (stop.uid === uid ? { ...stop, ...patch } : stop)));
    setSaved(false);
  }

  function updateQuantity(uid: string, itemId: string, alias: string, value: string) {
    const quantity = Math.max(0, Math.min(10, Number(value) || 0));
    setStops((current) =>
      current.map((stop) =>
        stop.uid === uid
          ? {
              ...stop,
              items: stop.items.map((item) =>
                item.itemId === itemId ? { ...item, quantities: { ...item.quantities, [alias]: quantity } } : item,
              ),
            }
          : stop,
      ),
    );
    setSaved(false);
  }

  function moveStop(uid: string, direction: -1 | 1) {
    const visibleIds = dayStops.map((stop) => stop.uid);
    const index = visibleIds.indexOf(uid);
    const target = visibleIds[index + direction];
    if (!target) return;
    setStops((current) => {
      const next = [...current];
      const firstIndex = next.findIndex((stop) => stop.uid === uid);
      const secondIndex = next.findIndex((stop) => stop.uid === target);
      [next[firstIndex], next[secondIndex]] = [next[secondIndex], next[firstIndex]];
      return next;
    });
    setSaved(false);
  }

  function clearDrag() {
    setDraggingUid(null);
    setDraggingPlaceId(null);
    setDropTargetUid(null);
    setDropDay(null);
  }

  function draggedUid(event: DragEvent): string | null {
    return draggingUid || event.dataTransfer.getData("text/plain") || null;
  }

  function droppedPlace(event: DragEvent): PlaceSummary | null {
    const id = draggingPlaceId || event.dataTransfer.getData("application/x-f7-place-id");
    return id ? (catalog?.items.find((place) => place.id === id) ?? null) : null;
  }

  /** Reorder stops without touching their times or items; F6 save validates the resulting order. */
  function dropStopOn(uid: string, targetUid: string) {
    if (uid === targetUid) return;
    setStops((current) => {
      const source = current.find((stop) => stop.uid === uid);
      const target = current.find((stop) => stop.uid === targetUid);
      if (!source || !target) return current;
      const next = current.filter((stop) => stop.uid !== uid);
      const targetIndex = next.findIndex((stop) => stop.uid === targetUid);
      next.splice(targetIndex, 0, { ...source, dayIndex: target.dayIndex });
      return next;
    });
    setSaved(false);
  }

  /** Move a stop to another day without rescheduling it. */
  function dropStopOnDay(uid: string, dayIndex: number) {
    setStops((current) => {
      const source = current.find((stop) => stop.uid === uid);
      if (!source || source.dayIndex === dayIndex) return current;
      return [...current.filter((stop) => stop.uid !== uid), { ...source, dayIndex }];
    });
    setSaved(false);
  }

  function removeStop(uid: string) {
    setStops((current) => current.filter((stop) => stop.uid !== uid));
    setSaved(false);
  }

  async function submitSetup(event: FormEvent<HTMLFormElement>) {
    event.preventDefault();
    const nextDates = tripDates(startDate, dayCount);
    if (!groupId || nextDates.length === 0 || endTime <= startTime) {
      showBanner({
        kind: "error",
        title: "Invalid trip setup",
        message: "Choose a group, a start date and a daily window whose end is after its start.",
      });
      return;
    }
    setBusy(true);
    try {
      const created: ManualDraft = await createManualDraft({
        groupId,
        dates: nextDates,
        hours: { from: startTime, to: endTime },
        startingPoint: startingPlace || undefined,
      });
      const selectedGroup = groups.find((group) => group.groupId === groupId);
      setContext({
        scheduleId: created.scheduleId,
        creationMode: "manual",
        groupId,
        groupName: selectedGroup?.name ?? "",
        groupTotalVnd: selectedGroup?.totalBudgetVnd ?? null,
        dates: nextDates,
        hours: { from: startTime, to: endTime },
        startingPointId: startingPlace,
        members: [],
      });
      setDraft(created);
      setDates(nextDates);
      setStops([]);
      setActiveDay(0);
      setSaved(false);
      setScheduleId(created.scheduleId);
      showBanner({
        kind: "success",
        title: "Private draft created",
        message: "Add places to each day, then update the draft.",
      });
      navigate(`/plan/manual/${created.scheduleId}`, { replace: true });
      getScheduleContext(created.scheduleId)
        .then(setContext)
        .catch((cause: unknown) => {
          showBanner({
            kind: "warning",
            title: "Members not loaded",
            message: describeError(cause, "Reload the page to load the group members and caps."),
          });
        });
    } catch (cause) {
      showBanner({
        kind: "error",
        title: "Could not create the draft",
        message: getApiErrorMessage(cause, "Check the group budget and try again."),
      });
    } finally {
      setBusy(false);
    }
  }

  async function updateDraft() {
    if (!draft) return;
    setBusy(true);
    try {
      const next = await updatePrivateDraft(draft.scheduleId, draft.revision, toDays(stops, dates));
      setDraft(next);
      showBanner({
        kind: "success",
        title: "Private draft updated",
        message: `Saved as rev-${next.revision}. Only you can see it until Save.`,
      });
    } catch (cause) {
      if (isConflictError(cause)) {
        showBanner({
          kind: "warning",
          title: "Revision conflict",
          message:
            "The draft changed elsewhere. Reload the latest revision and reapply your edits; your local edits are kept.",
        });
      } else {
        showBanner({
          kind: "error",
          title: "Update failed",
          message: getApiErrorMessage(cause, "Your local edits are kept; try again."),
        });
      }
    } finally {
      setBusy(false);
    }
  }

  async function reloadDraft() {
    if (!scheduleId) return;
    try {
      const current = await getPrivateDraft(scheduleId);
      setDraft(current);
      if (current) {
        setStops(toStops(current.days));
        showBanner({
          kind: "success",
          title: "Latest revision loaded",
          message: `Now editing rev-${current.revision}.`,
        });
      }
    } catch (cause) {
      showBanner({ kind: "error", title: "Reload failed", message: getApiErrorMessage(cause, "Try again shortly.") });
    }
  }

  async function saveToGroup() {
    if (!draft || !canSaveFinal) return;
    setBusy(true);
    try {
      const result: SaveResult = await saveSchedule(
        draft.scheduleId,
        draft.revision,
        toDays(stops, dates),
        crypto.randomUUID(),
      );
      setSaved(true);
      showBanner({
        kind: "success",
        title: "Saved to group",
        message: `Validated. Group total ${vnd(result.groupTotalVnd)}.`,
      });
    } catch (cause) {
      const issues: SaveViolation[] = readSaveViolations(cause);
      showBanner({
        kind: "error",
        title: "Save rejected",
        message: getApiErrorMessage(cause, "The plan was not published; fix the blockers and retry."),
        details: issues.map((issue) => `[${issue.rule}] ${issue.message}`),
      });
    } finally {
      setBusy(false);
    }
  }

  if (loading) {
    return (
      <div className="f7-shell">
        <PlacesHeader />
        <main className="f7-workspace">
          <p className="f7-help">Loading your draft…</p>
        </main>
      </div>
    );
  }

  return (
    <div className="f7-shell">
      <PlacesHeader />
      <main className="f7-workspace" id="plan-manually">
        <div className="f7-heading">
          <div className="f7-heading-copy">
            <div className="f7-title-row">
              <h1>Plan manually</h1>
              <span className={saved ? "f7-badge f7-badge-success" : "f7-badge f7-badge-warning"}>
                <span className="material-symbols-outlined" aria-hidden="true">
                  {saved ? "group" : "visibility_off"}
                </span>
                {saved ? "Saved to group · Shared" : "Private draft — only you can see this"}
              </span>
            </div>
            <p>
              {needsSetup
                ? "Create a private draft first: choose the group, the days and the daily window. Places are added afterwards."
                : "Add places to each day, set times and per-member quantities, then update the draft or save it to the group."}
            </p>
          </div>
          <div className="f7-heading-actions">
            <Link className="f7-button f7-button-secondary" to="/plan">
              ← Back to plans
            </Link>
          </div>
        </div>

        {banner && (
          <div className={`f7-banner f7-banner-${banner.kind}`} role="alert">
            <span className="material-symbols-outlined" aria-hidden="true">
              {banner.kind === "error" ? "error" : banner.kind === "warning" ? "warning" : "check_circle"}
            </span>
            <div className="f7-banner-copy">
              <strong>{banner.title}</strong>
              <span>{banner.message}</span>
              {banner.details && banner.details.length > 0 && (
                <ul className="f7-banner-details">
                  {banner.details.map((detail, index) => (
                    <li key={`${index}-${detail}`}>{detail}</li>
                  ))}
                </ul>
              )}
            </div>
            <button
              className="f7-button f7-button-secondary f7-button-tiny"
              type="button"
              onClick={() => setBanner(null)}
            >
              Dismiss
            </button>
          </div>
        )}

        {needsSetup ? (
          <section className="f7-setup-card">
            <div className="f7-setup-heading">
              <h2>Manual trip setup</h2>
              <p>Choose the days before adding places. No model call or candidate proposal is triggered.</p>
            </div>
            <form className="f7-setup-form" onSubmit={(event) => void submitSetup(event)}>
              <label className="f7-full-field">
                <span>Group</span>
                <select value={groupId} onChange={(event) => setGroupId(event.target.value)}>
                  {groups.length === 0 && <option value="">No group available</option>}
                  {groups.map((group) => (
                    <option key={group.groupId} value={group.groupId}>
                      {group.name} · {group.memberCount} {group.memberCount === 1 ? "member" : "members"} ·{" "}
                      {group.budgetReady ? "Budgets ready" : "Budgets incomplete"}
                    </option>
                  ))}
                </select>
                {groups.find((group) => group.groupId === groupId)?.budgetReady === false && (
                  <small className="f7-help">
                    This group needs its total and every member cap configured before planning.
                  </small>
                )}
              </label>
              {groupMembers.length > 0 && (
                <div className="f7-group-summary">
                  <span>Group members (everyone takes part)</span>
                  <div className="f7-member-chips">
                    {groupMembers.map((member) => (
                      <span key={member.displayName} className={member.capVnd === null ? "f7-chip f7-chip-warning" : "f7-chip"}>
                        {member.displayName}
                        {member.isCurrentMember ? " (you)" : ""}
                        {" · "}
                        {member.capVnd === null ? "No cap" : vnd(member.capVnd)}
                      </span>
                    ))}
                  </div>
                </div>
              )}
              <div className="f7-field-grid">
                <label>
                  <span>Start date</span>
                  <input type="date" value={startDate} onChange={(event) => setStartDate(event.target.value)} />
                </label>
                <label>
                  <span>Consecutive days (1–7)</span>
                  <select value={dayCount} onChange={(event) => setDayCount(Number(event.target.value))}>
                    {[1, 2, 3, 4, 5, 6, 7].map((count) => (
                      <option key={count} value={count}>
                        {count} {count === 1 ? "day" : "days"}
                      </option>
                    ))}
                  </select>
                </label>
                <label>
                  <span>Daily start time</span>
                  <input type="time" value={startTime} onChange={(event) => setStartTime(event.target.value)} />
                </label>
                <label>
                  <span>Daily end time</span>
                  <input type="time" value={endTime} onChange={(event) => setEndTime(event.target.value)} />
                </label>
              </div>
              <label className="f7-full-field">
                <span>Starting place (optional)</span>
                <select value={startingPlace} onChange={(event) => setStartingPlace(event.target.value)}>
                  <option value="">No starting place</option>
                  {(catalog?.items ?? []).map((place) => (
                    <option key={place.id} value={place.id}>
                      {place.name} · {place.district}
                    </option>
                  ))}
                </select>
              </label>
              <div className="f7-form-actions">
                <button className="f7-button f7-button-primary" type="submit" disabled={busy}>
                  {busy ? "Creating…" : "Create private draft"}
                </button>
              </div>
            </form>
          </section>
        ) : (
          <div className="f7-editor-layout">
            <aside className="f7-summary f7-summary-strip" aria-label="Spending and validation summary">
              <section className="f7-panel">
                <div className="f7-panel-heading">
                  <h2>Spending &amp; caps</h2>
                  <span className="f7-caption">{context?.groupName ?? ""}</span>
                </div>
                <div className="f7-summary-row f7-summary-row-strong">
                  <span>Planned total</span>
                  <strong>{vnd(groupTotal)} / {vnd(groupCap)}</strong>
                </div>
                <div className="f7-member-totals">
                  {members.map((member) => (
                    <div key={member.travelerAlias}>
                      <span>{member.displayName}{member.isCurrentMember ? " (You)" : ""}</span>
                      <span className={member.capVnd === null ? "f7-unavailable" : ""}>
                        {vnd(memberTotals[member.travelerAlias] ?? 0)} /{" "}
                        {member.capVnd === null ? "Not configured" : vnd(member.capVnd)}
                      </span>
                    </div>
                  ))}
                </div>
              </section>
              <section className="f7-panel">
                <div className="f7-panel-heading">
                  <h2>Completeness</h2>
                  <span className={blockers.length === 0 ? "f7-badge f7-badge-success" : "f7-badge f7-badge-warning"}>
                    {blockers.length === 0 ? "Complete" : `${blockers.length} blocker${blockers.length === 1 ? "" : "s"}`}
                  </span>
                </div>
                {blockers.length > 0 ? (
                  <ul className="f7-blockers">
                    {blockers.map((blocker) => <li key={blocker}>{blocker}</li>)}
                  </ul>
                ) : (
                  <p className="f7-help">All local checks pass. Update the draft, then save it to the group.</p>
                )}
              </section>
            </aside>
            <div className="f7-editor-grid">
            <aside className="f7-panel f7-picker" aria-label="F1 place picker">
              <div className="f7-panel-heading">
                <h2>Places</h2>
                <span className="f7-caption">
                  {catalog ? `${filteredPlaces.length} available · ${addedPlaceIds.size} added` : "Catalog unavailable"}
                </span>
              </div>
              <div className="f7-filter-stack">
                <input
                  type="search"
                  aria-label="Search places by name"
                  placeholder="Search places…"
                  value={placeQuery}
                  onChange={(event) => {
                    setPlaceQuery(event.target.value);
                    setShowAllPlaces(false);
                  }}
                />
                <div className="f7-filter-row">
                  <select
                  aria-label="Filter by category"
                  value={filterCategory}
                  onChange={(event) => setFilterCategory(event.target.value)}
                >
                  <option value="">All categories</option>
                  {categories.map((category) => (
                    <option key={category} value={category}>
                      {category}
                    </option>
                  ))}
                </select>
                <select
                  aria-label="Filter by district"
                  value={filterDistrict}
                  onChange={(event) => setFilterDistrict(event.target.value)}
                >
                  <option value="">All districts</option>
                  {districts.map((district) => (
                    <option key={district} value={district}>
                      {district}
                    </option>
                  ))}
                </select>
                </div>
              </div>
              <div className="f7-place-list">
                {filteredPlaces.length === 0 ? (
                  <div className="f7-empty-state">
                    <strong>No eligible places left to add</strong>
                    <p>Clear the search or filters, or remove a stop to add its place again.</p>
                  </div>
                ) : (
                  <>
                    {visiblePlaces.map((place) => (
                      <article
                        className="f7-place-card"
                        key={place.id}
                        draggable
                        title="Drag onto a day tab or the itinerary to add this place"
                        onDragStart={(event) => {
                          setDraggingPlaceId(place.id);
                          event.dataTransfer.effectAllowed = "copy";
                          event.dataTransfer.setData("application/x-f7-place-id", String(place.id));
                        }}
                        onDragEnd={clearDrag}
                      >
                        <div className="f7-place-title">
                          <span className="f7-drag-handle" aria-hidden="true">⋮⋮</span>
                          <div>
                            <h3>{place.name}</h3>
                            <p>
                              {place.category} · {place.district} · {vnd(place.ticketPriceVnd)}
                            </p>
                          </div>
                        </div>
                        <button
                          className="f7-button f7-button-primary f7-button-tiny"
                          type="button"
                          aria-label={`Add ${place.name} to Day ${activeDay + 1}`}
                          title={`Add to Day ${activeDay + 1}`}
                          onClick={() => void addPlace(place)}
                        >
                          +
                        </button>
                      </article>
                    ))}
                    {!showAllPlaces && filteredPlaces.length > visiblePlaces.length && (
                      <button
                        className="f7-button f7-button-secondary f7-button-small f7-button-wide"
                        type="button"
                        onClick={() => setShowAllPlaces(true)}
                      >
                        Show {filteredPlaces.length - visiblePlaces.length} more places
                      </button>
                    )}
                  </>
                )}
              </div>
            </aside>

            <section
              className={draggingPlaceId && dropDay === activeDay ? "f7-panel f7-itinerary f7-itinerary-drop" : "f7-panel f7-itinerary"}
              aria-label="Day itinerary editor"
              onDragEnter={(event) => {
                if (!draggingPlaceId) return;
                event.preventDefault();
                setDropDay(activeDay);
              }}
              onDragOver={(event) => {
                if (!draggingPlaceId) return;
                event.preventDefault();
                event.dataTransfer.dropEffect = "copy";
                setDropDay(activeDay);
              }}
              onDrop={(event) => {
                if (!draggingPlaceId) return;
                event.preventDefault();
                const place = droppedPlace(event);
                if (place) void addPlace(place, activeDay);
                clearDrag();
              }}
            >
              <div className="f7-editor-toolbar">
                <div className="f7-day-tabs" role="tablist" aria-label="Trip days">
                  {dates.map((date, index) => (
                    <button
                      key={date}
                      type="button"
                      role="tab"
                      aria-selected={activeDay === index}
                      className={[
                        "f7-day-tab",
                        activeDay === index ? "f7-day-tab-active" : "",
                        dropDay === index && (draggingUid || draggingPlaceId) ? "f7-day-tab-drop" : "",
                      ].filter(Boolean).join(" ")}
                      onClick={() => setActiveDay(index)}
                      onDragOver={(event) => {
                        if (!draggingUid && !draggingPlaceId) return;
                        event.preventDefault();
                        event.dataTransfer.dropEffect = draggingPlaceId ? "copy" : "move";
                        setDropDay(index);
                        setDropTargetUid(null);
                      }}
                      onDragEnter={(event) => {
                        if (!draggingUid && !draggingPlaceId) return;
                        event.preventDefault();
                        setDropDay(index);
                        setDropTargetUid(null);
                      }}
                      onDragLeave={(event) => {
                        if (!event.currentTarget.contains(event.relatedTarget as Node | null)) setDropDay(null);
                      }}
                      onDrop={(event) => {
                        event.preventDefault();
                        event.stopPropagation();
                        const place = droppedPlace(event);
                        if (place) void addPlace(place, index);
                        else {
                          const uid = draggedUid(event);
                          if (uid) dropStopOnDay(uid, index);
                        }
                        clearDrag();
                      }}
                    >
                      Day {index + 1} · {dayLabel(date, index + 1)}
                      <small className="f7-tab-meta">
                        {stops.filter((stop) => stop.dayIndex === index).length} stops · {vnd(dayTotals[index] ?? 0)}
                      </small>
                      {(dates[index] && !stops.some((stop) => stop.dayIndex === index) ||
                        stops.some((stop) => stop.dayIndex === index && (stopIssues[stop.uid]?.length ?? 0) > 0)) && (
                        <span className="f7-tab-dot" title="Needs attention" aria-label="Needs attention" />
                      )}
                    </button>
                  ))}
                </div>
                <span className="f7-caption f7-drag-hint">Drag places onto a day, or drag ⋮⋮ to reorder / move days; times stay unchanged.</span>
              </div>

              {dayStops.length === 0 ? (
                <div className="f7-empty-state f7-empty-day">
                  <strong>Day {activeDay + 1} is currently empty</strong>
                  <p>Private drafts may contain empty days, but final Save requires complete content.</p>
                </div>
              ) : (
                dayStops.map((stop, index) => (
                  <article
                    key={stop.uid}
                    className={[
                      "f7-stop",
                      (stopIssues[stop.uid]?.length ?? 0) > 0 ? "f7-stop-conflict" : "",
                      dropTargetUid === stop.uid ? "f7-stop-drop-target" : "",
                    ].filter(Boolean).join(" ")}
                    onDragOver={(event) => {
                      if (!draggingUid || draggingUid === stop.uid) return;
                      event.preventDefault();
                      event.dataTransfer.dropEffect = "move";
                      setDropTargetUid(stop.uid);
                      setDropDay(null);
                    }}
                    onDragLeave={(event) => {
                      if (!event.currentTarget.contains(event.relatedTarget as Node | null)) setDropTargetUid(null);
                    }}
                    onDrop={(event) => {
                      event.preventDefault();
                      event.stopPropagation();
                      const place = droppedPlace(event);
                      if (place) void addPlace(place, stop.dayIndex);
                      else {
                        const uid = draggedUid(event);
                        if (uid) dropStopOn(uid, stop.uid);
                      }
                      clearDrag();
                    }}
                  >
                    <div
                      className="f7-stop-header"
                      draggable
                      title="Drag to reorder or drop on another day (times stay unchanged)"
                      onDragStart={(event) => {
                        setDraggingUid(stop.uid);
                        event.dataTransfer.effectAllowed = "move";
                        event.dataTransfer.setData("text/plain", stop.uid);
                      }}
                      onDragEnd={clearDrag}
                    >
                      <div className="f7-stop-title">
                        <span className="f7-drag-handle" aria-hidden="true">⋮⋮</span>
                        <div>
                          <h3>{stop.placeName}</h3>
                          <span className="f7-caption">
                            {stop.start}–{stop.end} · {vnd(stopCosts[stop.uid])}
                          </span>
                        </div>
                      </div>
                      <div className="f7-stop-controls">
                        <button
                          className="f7-button f7-button-secondary f7-button-tiny"
                          type="button"
                          disabled={index === 0}
                          onClick={() => moveStop(stop.uid, -1)}
                        >
                          Up
                        </button>
                        <button
                          className="f7-button f7-button-secondary f7-button-tiny"
                          type="button"
                          disabled={index === dayStops.length - 1}
                          onClick={() => moveStop(stop.uid, 1)}
                        >
                          Down
                        </button>
                        <button
                          className="f7-button f7-button-danger f7-button-tiny"
                          type="button"
                          onClick={() => removeStop(stop.uid)}
                        >
                          Remove
                        </button>
                      </div>
                    </div>
                    {stopIssues[stop.uid]?.map((issue) => (
                      <p className="f7-stop-issue" key={issue}>{issue}</p>
                    ))}
                    <div className="f7-stop-fields">
                      <label>
                        <span>Start time</span>
                        <input
                          type="time"
                          value={stop.start}
                          onChange={(event) => updateStop(stop.uid, { start: event.target.value })}
                        />
                      </label>
                      <label>
                        <span>End time</span>
                        <input
                          type="time"
                          value={stop.end}
                          onChange={(event) => updateStop(stop.uid, { end: event.target.value })}
                        />
                      </label>
                      <label>
                        <span>Catalog item</span>
                        <select
                          value={stop.items[0]?.itemId ?? ""}
                          onChange={(event) => {
                            const item = placeCache[stop.placeId]?.menuItems.find(
                              (candidate) => candidate.id === event.target.value,
                            );
                            updateStop(stop.uid, {
                              items: [
                                {
                                  itemId: event.target.value,
                                  label: item?.name ?? event.target.value,
                                  priceVnd: item?.priceVnd ?? null,
                                  quantities: stop.items[0]?.quantities ?? {},
                                },
                              ],
                            });
                          }}
                        >
                          {(placeCache[stop.placeId]?.menuItems ?? []).map((item) => (
                            <option key={item.id} value={item.id}>
                              {item.name} · {vnd(item.priceVnd)}
                            </option>
                          ))}
                        </select>
                      </label>
                    </div>
                    <div className="f7-quantities">
                      <span className="f7-caption">Quantity per member</span>
                      <div className="f7-quantity-grid">
                        {(members.length > 0 ? members : []).map((member) => (
                          <label key={member.travelerAlias}>
                            <span>{member.displayName}</span>
                            <input
                              type="number"
                              min="0"
                              max="10"
                              value={stop.items[0]?.quantities[member.travelerAlias] ?? 0}
                              onChange={(event) =>
                                updateQuantity(
                                  stop.uid,
                                  stop.items[0]?.itemId ?? "",
                                  member.travelerAlias,
                                  event.target.value,
                                )
                              }
                            />
                          </label>
                        ))}
                      </div>
                    </div>
                  </article>
                ))
              )}
            </section>
            </div>
            <div className="f7-sticky-actions">
              <span className="f7-badge f7-badge-warning">{draft ? `Private · rev-${draft.revision}` : "Unsaved"}</span>
              <span className="f7-caption">{saved ? "Saved to group" : "Unsaved changes stay private until Save"}</span>
              <div className="f7-sticky-buttons">
                <button
                  className="f7-button f7-button-secondary f7-button-small"
                  type="button"
                  disabled={busy || !draft}
                  onClick={() => void reloadDraft()}
                >
                  Reload latest
                </button>
                <button
                  className="f7-button f7-button-secondary f7-button-small"
                  type="button"
                  disabled={busy || !draft || saved}
                  onClick={() => void updateDraft()}
                >
                  Update draft
                </button>
                <button
                  className="f7-button f7-button-primary f7-button-small"
                  type="button"
                  disabled={!canSaveFinal || busy}
                  onClick={() => void saveToGroup()}
                >
                  {saved ? "Saved to group" : "Save to group"}
                </button>
              </div>
            </div>
          </div>
        )}
      </main>
    </div>
  );
}
