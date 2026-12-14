import { useEffect, useState } from "react";
import { getScholarshipLevels, getScholarshipSlots, setScholarshipLevelLimit } from "../api/evaluatorScholarshipSlotsApi.js";
import { useSession } from "../context/SessionContext.jsx";
import { useToast } from "../context/ToastContext.jsx";
import { ApiError } from "../api/apiClient.js";
import AppLayout from "../components/layout/AppLayout.jsx";
import Card from "../components/ui/Card.jsx";
import StatusBadge from "../components/ui/StatusBadge.jsx";
import "./ScholarshipSlotsPage.css";
import Skeleton from "../components/ui/Skeleton.jsx";

/** Places per level. Only the Admin can set a limit; leaving it empty means the level has none. */
function LevelSlots({ onChanged }) {
  const { session } = useSession();
  const { showToast } = useToast();
  const [levels, setLevels] = useState([]);
  const [drafts, setDrafts] = useState({});
  const [errorMessage, setErrorMessage] = useState(null);
  const [saving, setSaving] = useState(null);
  const canEdit = session.role === "Admin";

  useEffect(() => {
    let cancelled = false;
    getScholarshipLevels()
      .then((data) => !cancelled && setLevels(data))
      .catch((error) => !cancelled && setErrorMessage(error instanceof ApiError ? error.message : "Failed to load the level limits."));
    return () => {
      cancelled = true;
    };
  }, []);

  async function save(level) {
    const draft = drafts[level];
    setSaving(level);
    setErrorMessage(null);
    try {
      setLevels(await setScholarshipLevelLimit(level, draft === "" ? null : Number(draft)));
      setDrafts((current) => ({ ...current, [level]: undefined }));
      showToast(`Limit saved for ${level}.`);
      await onChanged();
    } catch (error) {
      setErrorMessage(error instanceof ApiError ? error.message : "Failed to save the limit.");
    } finally {
      setSaving(null);
    }
  }

  return (
    <Card>
      <h2>Places per level</h2>
      <p className="scholarship-slots-subtitle">
        An applicant is waitlisted when their scholarship is full, or their level has reached its limit. The longest wait moves up first.
      </p>
      {errorMessage && (
        <p className="form-error" role="alert">
          {errorMessage}
        </p>
      )}
      <div className="scholarship-slots-scroll">
        <table className="scholarship-slots-table stack-table">
          <thead>
            <tr>
              <th>Level</th>
              <th>Applicants</th>
              <th>Taken</th>
              <th>Waiting</th>
              <th>Limit</th>
            </tr>
          </thead>
          <tbody>
            {levels.map((row) => (
              <tr key={row.level}>
                <td>{row.level}</td>
                <td data-label="Applicants">{row.applicants}</td>
                <td data-label="Taken">{row.taken}</td>
                <td data-label="Waiting">{row.waiting}</td>
                <td data-label="Limit">
                  {canEdit ? (
                    <span className="scholarship-level-limit">
                      <input
                        type="number"
                        min="0"
                        placeholder="No limit"
                        aria-label={`Limit for ${row.level}`}
                        value={drafts[row.level] ?? row.totalSlots ?? ""}
                        onChange={(e) => setDrafts((current) => ({ ...current, [row.level]: e.target.value }))}
                      />
                      <button type="button" className="btn btn-secondary btn-sm" disabled={drafts[row.level] === undefined || saving === row.level} onClick={() => save(row.level)}>
                        Save
                      </button>
                    </span>
                  ) : (
                    row.totalSlots ?? "No limit"
                  )}
                </td>
              </tr>
            ))}
          </tbody>
          <tfoot>
            <tr>
              <th scope="row">Total</th>
              <th data-label="Applicants">{levels.reduce((sum, row) => sum + row.applicants, 0)}</th>
              <th data-label="Taken">{levels.reduce((sum, row) => sum + row.taken, 0)}</th>
              <th data-label="Waiting">{levels.reduce((sum, row) => sum + row.waiting, 0)}</th>
              <th />
            </tr>
          </tfoot>
        </table>
      </div>
    </Card>
  );
}

export default function ScholarshipSlotsPage() {
  const [slots, setSlots] = useState([]);
  const [isLoading, setIsLoading] = useState(true);
  const [errorMessage, setErrorMessage] = useState(null);

  useEffect(() => {
    let cancelled = false;

    getScholarshipSlots()
      .then((data) => {
        if (!cancelled) setSlots(data);
      })
      .catch((error) => {
        if (!cancelled) {
          setErrorMessage(error instanceof ApiError ? error.message : "Failed to load scholarship slots.");
        }
      })
      .finally(() => {
        if (!cancelled) setIsLoading(false);
      });

    return () => {
      cancelled = true;
    };
  }, []);

  return (
    <AppLayout title="Scholarship Slots">
      <Card>
        <p className="scholarship-slots-subtitle">Available, occupied and waiting places per scholarship.</p>

        {errorMessage && (
          <p className="form-error" role="alert">
            {errorMessage}
          </p>
        )}

        {isLoading ? (
          <Skeleton variant="table" />
        ) : (
          <table className="scholarship-slots-table stack-table">
            <thead>
              <tr>
                <th>Scholarship</th>
                <th>Type</th>
                <th>Status</th>
                <th>Occupied</th>
                <th>Available</th>
                <th>Total</th>
                <th>Waiting</th>
              </tr>
            </thead>
            <tbody>
              {slots.map((scholarship) => (
                <tr key={scholarship.scholarshipId}>
                  <td>{scholarship.name}</td>
                  <td data-label="Type">{scholarship.scholarshipType}</td>
                  <td data-label="Status">
                    <StatusBadge status={scholarship.isActive ? "Active" : "Inactive"} />
                  </td>
                  <td data-label="Occupied">{scholarship.occupiedSlots}</td>
                  <td data-label="Available">{scholarship.remainingSlots}</td>
                  <td data-label="Total">{scholarship.totalSlots}</td>
                  <td data-label="Waiting">{scholarship.waiting}</td>
                </tr>
              ))}
            </tbody>
          </table>
        )}
      </Card>

      <LevelSlots onChanged={async () => setSlots(await getScholarshipSlots())} />
    </AppLayout>
  );
}
