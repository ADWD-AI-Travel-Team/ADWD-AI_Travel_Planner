import { useCallback, useEffect, useRef, useState } from 'react';
import { Link, useParams } from 'react-router-dom';
import axios from 'axios';
import { PlacesHeader } from '../components/PlacesHeader';
import { getApiErrorMessage } from '../apis/errors';
import { newIdempotencyKey } from '../apis/groups';
import { getPlaceDetail, loadAllPlaces, type PlaceSummary } from '../apis/places';
import {
  getWorkingCopy,
  putWorkingCopy,
  readSaveViolations,
  saveSchedule,
  type DraftDay,
  type DraftStop,
  type WorkingCopy,
} from '../apis/itinerary';
import './manual-planning.css';

type SyncState = 'loading' | 'ok' | 'stale' | 'conflict';
type Banner = { kind: 'success' | 'warning' | 'error'; title: string; message: string };

type ConflictProblem = {
  code?: string;
  currentRevision?: number;
  savedRevision?: number | null;
  days?: DraftDay[];
  removedPinnedPlaceIds?: string[];
  pinRemovalAcknowledged?: boolean;
  updatedAt?: string;
};

/** F8 shared working-copy editor for a saved group schedule. */
export function SharedScheduleEditor() {
  const { scheduleId } = useParams<{ scheduleId: string }>();
  const [copy, setCopy] = useState<WorkingCopy | null>(null);
  const [days, setDays] = useState<DraftDay[]>([]);
  const [dirty, setDirty] = useState(false);
  const [syncState, setSyncState] = useState<SyncState>('loading');
  const [latest, setLatest] = useState<WorkingCopy | null>(null);
  const [banner, setBanner] = useState<Banner | null>(null);
  const [busy, setBusy] = useState(false);
  const [activeDay, setActiveDay] = useState(0);
  const [viewTab, setViewTab] = useState<'saved' | 'working'>('saved');
  const [places, setPlaces] = useState<PlaceSummary[]>([]);
  const [newPlaceId, setNewPlaceId] = useState('');
  const copyRef = useRef<WorkingCopy | null>(null);
  const dirtyRef = useRef(false);

  useEffect(() => { copyRef.current = copy }, [copy]);
  useEffect(() => { dirtyRef.current = dirty }, [dirty]);

  const adopt = useCallback((next: WorkingCopy) => {
    copyRef.current = next;
    setCopy(next);
    setDays(next.days);
    setDirty(false);
    dirtyRef.current = false;
    setLatest(null);
    setSyncState('ok');
    setActiveDay(0);
  }, []);

  useEffect(() => {
    document.title = 'Shared working copy — AI Travel Planner';
  }, []);

  useEffect(() => {
    if (!scheduleId) return;
    let active = true;
    let inFlight = false;
    const poll = async () => {
      if (!active || inFlight) return;
      inFlight = true;
      try {
        const next = await getWorkingCopy(scheduleId);
        if (!active) return;
        const previous = copyRef.current;
        if (previous && next.currentRevision === previous.currentRevision) {
          setSyncState('ok');
          return;
        }
        if (dirtyRef.current) {
          setLatest(next);
          setSyncState('conflict');
          setBanner({
            kind: 'warning',
            title: 'Newer working revision available',
            message: `rev-${next.currentRevision} arrived while you were editing. Your local edits are preserved; review and reapply them explicitly.`,
          });
          return;
        }
        adopt(next);
      } catch {
        if (active) setSyncState('stale');
      } finally {
        inFlight = false;
      }
    };
    void poll();
    const timer = window.setInterval(() => void poll(), 5000);
    return () => { active = false; window.clearInterval(timer); };
  }, [scheduleId, adopt]);

  useEffect(() => {
    let active = true;
    loadAllPlaces().then((items) => {
      if (active) setPlaces(items);
    }).catch(() => undefined);
    return () => { active = false };
  }, []);

  function editDays(transform: (current: DraftDay[]) => DraftDay[]) {
    setDays((current) => transform(current));
    setDirty(true);
    dirtyRef.current = true;
    setBanner(null);
  }

  function updateStop(dayIndex: number, stopIndex: number, transform: (stop: DraftStop) => DraftStop) {
    editDays((current) => current.map((day, d) => d !== dayIndex ? day : {
      ...day,
      stops: day.stops.map((stop, s) => s !== stopIndex ? stop : transform(stop)),
    }));
  }

  async function addStop() {
    if (!newPlaceId || !copy) return;
    setBusy(true);
    try {
      const detail = await getPlaceDetail(newPlaceId);
      const firstItem = detail.menuItems[0];
      if (!firstItem) {
        setBanner({
          kind: 'error', title: 'No catalog item',
          message: 'Choose a place with at least one catalog item.',
        });
        return;
      }
      const travelerAlias = copy.days.flatMap((day) => day.stops)
        .flatMap((stop) => stop.items)[0]?.travelerAlias ?? 'traveler-1';
      editDays((current) => current.map((day, index) => index !== activeDay ? day : {
        ...day,
        stops: [...day.stops, {
          placeId: newPlaceId,
          startTime: '09:00',
          endTime: '10:00',
          items: [{ itemId: firstItem.id, travelerAlias, quantity: 1 }],
        }],
      }));
      setNewPlaceId('');
    } catch (cause: unknown) {
      setBanner({
        kind: 'error', title: 'Could not load place items',
        message: getApiErrorMessage(cause, 'Try another place.'),
      });
    } finally {
      setBusy(false);
    }
  }

  async function applyUpdate() {
    if (!copy || !scheduleId) return;
    setBusy(true);
    try {
      const result = await putWorkingCopy(scheduleId, copy.currentRevision, days, {
        removedPinnedPlaceIds: copy.removedPinnedPlaceIds,
        pinRemovalAcknowledged: copy.pinRemovalAcknowledged,
      });
      adopt({
        ...copy,
        currentRevision: result.revision,
        savedRevision: result.savedRevision,
        hasUnsavedChanges: result.hasUnsavedChanges,
        days: result.days,
        removedPinnedPlaceIds: result.removedPinnedPlaceIds,
        pinRemovalAcknowledged: result.pinRemovalAcknowledged,
        updatedAt: new Date().toISOString(),
      });
      setBanner({
        kind: 'success', title: 'Working copy updated',
        message: `Applied as rev-${result.revision}. Group members still see the last saved version until the owner publishes.`,
      });
    } catch (cause: unknown) {
      const problem = axios.isAxiosError(cause)
        ? (cause.response?.data as ConflictProblem | undefined)
        : undefined;
      if (axios.isAxiosError(cause) && cause.response?.status === 409
        && problem?.code === 'working-copy-conflict' && problem.days) {
        setLatest({
          scheduleId,
          creationMode: copy.creationMode,
          groupId: copy.groupId,
          currentRevision: problem.currentRevision ?? copy.currentRevision + 1,
          savedRevision: problem.savedRevision ?? copy.savedRevision,
          isOwner: copy.isOwner,
          hasUnsavedChanges: (problem.savedRevision ?? copy.savedRevision) !== problem.currentRevision,
          days: problem.days,
          removedPinnedPlaceIds: problem.removedPinnedPlaceIds ?? [],
          pinRemovalAcknowledged: problem.pinRemovalAcknowledged ?? false,
          updatedAt: problem.updatedAt ?? new Date().toISOString(),
        });
        setSyncState('conflict');
        setBanner({
          kind: 'warning',
          title: 'Revision conflict',
          message: `rev-${problem.currentRevision} was committed first. Your edits are kept: reload the latest copy or explicitly reapply your edits on top of it.`,
        });
      } else {
        setSyncState('stale');
        setBanner({
          kind: 'error', title: 'Update rejected',
          message: getApiErrorMessage(cause, 'The working copy could not be updated.'),
        });
      }
    } finally {
      setBusy(false);
    }
  }

  async function publish() {
    if (!copy || !scheduleId || !copy.isOwner) return;
    setBusy(true);
    try {
      await saveSchedule(scheduleId, copy.currentRevision, copy.days, newIdempotencyKey());
      adopt(await getWorkingCopy(scheduleId));
      setBanner({
        kind: 'success', title: 'Published to group',
        message: `rev-${copy.currentRevision} passed validation and is now the group-visible saved version.`,
      });
    } catch (cause: unknown) {
      const violations = readSaveViolations(cause);
      setBanner({
        kind: 'error', title: 'Publication rejected',
        message: violations.length > 0
          ? violations.map((item) => `${item.rule}: ${item.message}`).join('; ')
          : getApiErrorMessage(cause, 'The last saved version remains visible.'),
      });
    } finally {
      setBusy(false);
    }
  }

  if (!copy) {
    return (
      <div className="f7-shell">
        <PlacesHeader />
        <main className="f7-workspace">
          <p className="f7-help">Loading the shared working copy…</p>
          <Link className="f7-button f7-button-secondary" to="/plan">Back to Plan a trip</Link>
        </main>
      </div>
    );
  }

  const syncLabel = syncState === 'ok'
    ? 'Synchronized'
    : syncState === 'stale'
      ? 'Offline / stale — refresh before editing'
      : syncState === 'conflict'
        ? 'Newer revision available — local edits preserved'
        : 'Loading';

  return (
    <div className="f7-shell">
      <PlacesHeader />
      <main className="f7-workspace">
        <div className="f7-heading">
          <div className="f7-heading-copy">
            <h1>{viewTab === 'saved' ? 'Saved group schedule' : 'Shared working copy'}</h1>
            <p>
              rev-{copy.currentRevision} · saved rev-{copy.savedRevision ?? 'none'} · {syncLabel}
            </p>
          </div>
          <div className="f7-heading-actions">
            <span className={copy.hasUnsavedChanges ? 'f7-badge f7-badge-warning' : 'f7-badge f7-badge-success'}>
              {copy.hasUnsavedChanges ? 'Unsaved working changes' : 'Same as saved'}
            </span>
            <Link className="f7-button f7-button-secondary f7-button-small" to="/plan">Plan a trip</Link>
          </div>
        </div>

        <div className="f7-editor-toolbar" role="tablist" aria-label="Schedule view">
          <div className="f7-day-tabs">
            <button
              type="button"
              role="tab"
              aria-selected={viewTab === 'saved'}
              className={viewTab === 'saved' ? 'f7-day-tab f7-day-tab-active' : 'f7-day-tab'}
              onClick={() => setViewTab('saved')}
            >
              Saved schedule (Read-only)
            </button>
            <button
              type="button"
              role="tab"
              aria-selected={viewTab === 'working'}
              className={viewTab === 'working' ? 'f7-day-tab f7-day-tab-active' : 'f7-day-tab'}
              onClick={() => setViewTab('working')}
            >
              Working copy (Edit together)
              {dirty && <span className="f7-tab-dot" />}
            </button>
          </div>
        </div>

        {banner && (
          <div className={`f7-banner f7-banner-${banner.kind}`} role="alert">
            <span className="material-symbols-outlined">
              {banner.kind === 'success' ? 'check_circle' : 'warning'}
            </span>
            <div className="f7-banner-copy">
              <strong>{banner.title}</strong>
              <span>{banner.message}</span>
            </div>
            {syncState === 'conflict' && latest && (
              <div className="f7-edit-actions">
                <button className="f7-button f7-button-secondary f7-button-tiny" type="button"
                  disabled={busy} onClick={() => adopt(latest)}>
                  Reload latest
                </button>
                <button className="f7-button f7-button-primary f7-button-tiny" type="button"
                  disabled={busy} onClick={() => {
                    copyRef.current = latest;
                    setCopy(latest);
                    setDirty(true);
                    dirtyRef.current = true;
                    setLatest(null);
                    setSyncState('ok');
                    setBanner({
                      kind: 'warning', title: 'Reapply ready',
                      message: `Your local edits are staged on rev-${latest.currentRevision}. Review them, then apply the update.`,
                    });
                  }}>
                  Reapply my edits
                </button>
              </div>
            )}
          </div>
        )}

        {viewTab === 'saved' ? (
          <section className="f7-itinerary" aria-label="Saved group schedule">
            {copy.hasUnsavedChanges && (
              <div className="f7-banner f7-banner-warning" role="status">
                <span className="material-symbols-outlined">info</span>
                <div className="f7-banner-copy">
                  <strong>Working copy has unsaved edits</strong>
                  <span>
                    Published version is rev-{copy.savedRevision ?? 'none'}, while the current working copy is rev-{copy.currentRevision}. Open the Working copy tab to review or publish changes.
                  </span>
                </div>
              </div>
            )}
            <div className="f7-editor-toolbar">
              <div className="f7-day-tabs">
                {copy.days.map((day, index) => (
                  <button
                    key={day.date}
                    type="button"
                    className={index === activeDay ? 'f7-day-tab f7-day-tab-active' : 'f7-day-tab'}
                    onClick={() => setActiveDay(index)}
                  >
                    {day.date}
                  </button>
                ))}
              </div>
              <div className="f7-edit-actions">
                <button
                  className="f7-button f7-button-primary f7-button-small"
                  type="button"
                  onClick={() => setViewTab('working')}
                >
                  Edit together
                </button>
              </div>
            </div>
            {copy.days[activeDay]?.stops.map((stop, stopIndex) => (
              <article key={`${stop.placeId}-${stopIndex}`} className="f7-stop">
                <div className="f7-stop-header">
                  <div className="f7-stop-title">
                    <h3>{places.find((place) => place.id === stop.placeId)?.name ?? stop.placeId}</h3>
                    <span className="f7-caption">{stop.placeId} · {stop.startTime}–{stop.endTime}</span>
                  </div>
                </div>
                <div className="f7-quantities">
                  {stop.items.map((item, itemIndex) => (
                    <div key={`${item.itemId}-${item.travelerAlias}-${itemIndex}`} className="f7-quantity-grid">
                      <span>{item.travelerAlias} · {item.itemId} × {item.quantity}</span>
                    </div>
                  ))}
                </div>
              </article>
            ))}
          </section>
        ) : (
        <>
        <div className="f7-editor-toolbar">
          <div className="f7-day-tabs">
            {days.map((day, index) => (
              <button key={day.date} type="button"
                className={index === activeDay ? 'f7-day-tab f7-day-tab-active' : 'f7-day-tab'}
                onClick={() => setActiveDay(index)}>
                {day.date}
                {dirty && <span className="f7-tab-dot" />}
              </button>
            ))}
          </div>
          <div className="f7-edit-actions">
            <button className="f7-button f7-button-secondary f7-button-small" type="button"
              disabled={busy || !dirty || syncState !== 'ok'} onClick={() => void applyUpdate()}>
              Apply update
            </button>
            {copy.isOwner && (
              <button className="f7-button f7-button-primary f7-button-small" type="button"
                disabled={busy || dirty || copy.currentRevision === copy.savedRevision}
                onClick={() => void publish()}>
                Save to group
              </button>
            )}
            {!copy.isOwner && <span className="f7-caption">Only the schedule owner can publish.</span>}
          </div>
        </div>

        {days[activeDay] && (
          <section className="f7-itinerary">
            {days[activeDay].stops.map((stop, stopIndex) => (
              <article key={`${stop.placeId}-${stopIndex}`} className="f7-stop">
                <div className="f7-stop-header">
                  <div className="f7-stop-title">
                    <h3>{places.find((place) => place.id === stop.placeId)?.name ?? stop.placeId}</h3>
                    <span className="f7-caption">{stop.placeId}</span>
                  </div>
                  <button className="f7-button f7-button-danger f7-button-tiny" type="button"
                    onClick={() => editDays((current) => current.map((day, d) => d !== activeDay ? day : {
                      ...day,
                      stops: day.stops.filter((_, s) => s !== stopIndex),
                    }))}>
                    Remove stop
                  </button>
                </div>
                <div className="f7-stop-fields">
                  <label>Start
                    <input type="time" value={stop.startTime}
                      onChange={(event) => updateStop(activeDay, stopIndex, (item) => ({ ...item, startTime: event.target.value }))} />
                  </label>
                  <label>End
                    <input type="time" value={stop.endTime}
                      onChange={(event) => updateStop(activeDay, stopIndex, (item) => ({ ...item, endTime: event.target.value }))} />
                  </label>
                </div>
                <div className="f7-quantities">
                  {stop.items.map((item, itemIndex) => (
                    <div key={`${item.itemId}-${item.travelerAlias}-${itemIndex}`} className="f7-quantity-grid">
                      <label>
                        {item.travelerAlias} · {item.itemId}
                        <input type="number" min={1} max={99} value={item.quantity}
                          onChange={(event) => updateStop(activeDay, stopIndex, (stopValue) => ({
                            ...stopValue,
                            items: stopValue.items.map((entry, i) => i !== itemIndex ? entry : {
                              ...entry, quantity: Number(event.target.value),
                            }),
                          }))} />
                      </label>
                      <button className="f7-button f7-button-danger f7-button-tiny" type="button"
                        disabled={stop.items.length === 1}
                        onClick={() => updateStop(activeDay, stopIndex, (stopValue) => ({
                          ...stopValue,
                          items: stopValue.items.filter((_, i) => i !== itemIndex),
                        }))}>
                        Remove item
                      </button>
                    </div>
                  ))}
                </div>
              </article>
            ))}
            <div className="f7-inline-field">
              <select value={newPlaceId} onChange={(event) => setNewPlaceId(event.target.value)}>
                <option value="">Add a stop from the catalog…</option>
                {places.map((place) => (
                  <option key={place.id} value={place.id}>{place.name}</option>
                ))}
              </select>
              <button className="f7-button f7-button-secondary f7-button-small" type="button"
                disabled={!newPlaceId || busy} onClick={() => void addStop()}>
                Add stop
              </button>
            </div>
          </section>
        )}
        </>
        )}
      </main>
    </div>
  );
}
