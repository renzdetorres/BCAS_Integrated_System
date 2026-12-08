import { useCallback, useEffect, useState } from "react";
import {
  correctExamResult,
  getExamScoreHistory,
  getExamScoringRules,
  listExamResultQueue,
  recordExamResult,
  recordExamResultsBulk,
  releaseExamResult,
} from "../api/admissionStepsApi.js";
import { ApiError } from "../api/apiClient.js";
import { useSession } from "../context/SessionContext.jsx";
import { SCHOLARSHIP_EXAM, decide, stateOf } from "../utils/examScoring.js";
import { useToast } from "../context/ToastContext.jsx";
import { formatCalendarDate, formatDateTime, formatTime } from "../utils/format.js";
import AppLayout from "../components/layout/AppLayout.jsx";
import DataTable, { PersonCell, RowAction } from "../components/ui/DataTable.jsx";
import Modal, { DetailList } from "../components/ui/Modal.jsx";
import StatusBadge from "../components/ui/StatusBadge.jsx";
import "./StaffPaymentsPage.css";
import "./ExamResultsPage.css";

const ENTRANCE = "Entrance Exam";
const SCHOLARSHIP = SCHOLARSHIP_EXAM;
const isScholarship = (row) => row.examType === SCHOLARSHIP;

const RESULT_TONE = { Passed: "Approved", Failed: "Rejected", Retake: "Pending" };

// What happens once Support Staff release the result.
const CONSEQUENCE = {
  Passed: "Once released, the applicant moves on to the interview.",
  Failed: "Once released, the application is closed: the applicant has used every retake.",
  Retake: "Once released, the applicant goes back to choose a new exam schedule and their current booking is removed.",
};

// The scholarship exam has no retakes: a pass qualifies the applicant for the interview and essay, a fail closes it.
const SCHOLARSHIP_CONSEQUENCE = {
  Passed: "Once released, the applicant is qualified for the scholarship interview and essay.",
  Failed: "Once released, the scholarship is closed and the applicant is pointed to regular admission.",
};

const consequenceOf = (row, result) => (isScholarship(row) ? SCHOLARSHIP_CONSEQUENCE : CONSEQUENCE)[result];

/** Which exam a row is for, as a small tag. */
function ExamTypeChip({ row }) {
  return isScholarship(row) ? (
    <span className="exam-type-chip exam-type-scholarship">Scholarship</span>
  ) : (
    <span className="exam-type-chip exam-type-entrance">Entrance</span>
  );
}

function RecordModal({ row, rules, onClose, onSaved }) {
  const { showToast } = useToast();
  // Correcting a score that was recorded but not released yet starts from what is there.
  const [score, setScore] = useState(row.score == null ? "" : String(row.score));
  const [remarks, setRemarks] = useState(row.remarks ?? "");
  // Encoding a score tells the applicant in the same step, unless it is held back to be checked first.
  const [releaseNow, setReleaseNow] = useState(true);
  const [isSaving, setIsSaving] = useState(false);
  const [errorMessage, setErrorMessage] = useState(null);

  const attemptNumber = row.attempts + 1;
  const entered = score === "" ? null : Number(score);
  const valid = entered !== null && Number.isFinite(entered) && entered >= 0 && entered <= rules.totalItems;
  const scholarship = isScholarship(row);
  const outcome = valid ? decide(entered, attemptNumber, rules, scholarship) : null;

  async function handleSave() {
    if (!valid) {
      setErrorMessage(`Enter a raw score from 0 to ${rules.totalItems}.`);
      return;
    }
    setIsSaving(true);
    setErrorMessage(null);
    try {
      const saved = await recordExamResult(row.applicationId, { score, remarks: remarks.trim(), releaseNow }, row.examType);
      showToast(
        releaseNow
          ? `Score saved and released to ${row.applicantName}: ${saved.result}.`
          : `Score saved (${saved.result}). It is held until you release it to the applicant.`
      );
      await onSaved(releaseNow ? saved.result : "Recorded");
      onClose();
    } catch (error) {
      setErrorMessage(error instanceof ApiError ? error.message : "Something went wrong. Please try again.");
    } finally {
      setIsSaving(false);
    }
  }

  return (
    <Modal
      open
      onClose={onClose}
      busy={isSaving}
      title={row.result ? "Correct recorded score" : "Record exam result"}
      subtitle={`${row.applicantName} · ${row.courseAppliedFor} · ${isScholarship(row) ? "Scholarship exam" : "Entrance exam"}`}
      footer={
        <>
          <button type="button" className="btn btn-secondary" onClick={onClose} disabled={isSaving}>
            Cancel
          </button>
          <button type="button" className="btn btn-primary" onClick={handleSave} disabled={isSaving || !valid}>
            {isSaving ? "Saving..." : releaseNow ? "Save and release" : "Save for review"}
          </button>
        </>
      }
    >
      {errorMessage && (
        <p className="form-error" role="alert">
          {errorMessage}
        </p>
      )}
      <div className="form-grid">
        <div className="form-row">
          <label htmlFor="score">Raw score (out of {rules.totalItems})</label>
          <input
            id="score"
            type="number"
            min="0"
            max={rules.totalItems}
            step="0.01"
            inputMode="decimal"
            value={score}
            onChange={(e) => setScore(e.target.value)}
            data-autofocus
          />
        </div>
      </div>
      <p className="form-note" role="status">
        {outcome
          ? `${outcome}${outcome === "Retake" ? ` (retake ${attemptNumber} of ${rules.maxRetakes})` : ""}. ${consequenceOf(row, outcome)}`
          : scholarship
            ? `Passing score is ${rules.passingScore}. Below it the applicant fails the scholarship exam; there are no retakes.`
            : `Passing score is ${rules.passingScore}. Below it the applicant retakes, up to ${rules.maxRetakes} time${rules.maxRetakes === 1 ? "" : "s"}, then fails.`}
      </p>
      <div className="form-row">
        <label htmlFor="remarks">Remarks (optional, the applicant can see these)</label>
        <textarea id="remarks" rows={3} maxLength={500} value={remarks} onChange={(e) => setRemarks(e.target.value)} />
      </div>
      <label className="form-check">
        <input type="checkbox" checked={releaseNow} onChange={(e) => setReleaseNow(e.target.checked)} />
        Release to the applicant right away
      </label>
      {!releaseNow && <p className="form-note">The score is held, and you can still edit it, until you release it.</p>}
    </Modal>
  );
}

const CHANGE_LABEL = {
  Recorded: "Score recorded",
  Corrected: "Score edited before release",
  Released: "Released to the applicant",
  CorrectedAfterRelease: "Corrected after release",
};

/** Who recorded, edited, released or corrected this applicant's score, newest first. */
function ScoreHistory({ row, refreshKey }) {
  const [changes, setChanges] = useState(null);
  const [failed, setFailed] = useState(false);

  useEffect(() => {
    let cancelled = false;
    setChanges(null);
    setFailed(false);
    getExamScoreHistory(row.applicationId, row.examType)
      .then((data) => !cancelled && setChanges(data))
      .catch(() => !cancelled && setFailed(true));
    return () => {
      cancelled = true;
    };
  }, [row.applicationId, row.examType, refreshKey]);

  if (failed) return <p className="form-note">The score history could not be loaded.</p>;
  if (!changes) return <p className="form-note">Loading the score history...</p>;
  if (changes.length === 0) return <p className="form-note">No history was kept for this score (it was recorded before history existed).</p>;

  return (
    <ol className="score-history">
      {changes.map((change, index) => (
        <li key={index}>
          <strong>{CHANGE_LABEL[change.action] ?? change.action}</strong>
          {change.newScore != null && change.action !== "Released" ? (
            <span>
              {" "}
              {change.oldScore != null && change.oldScore !== change.newScore ? `${change.oldScore} to ${change.newScore}` : change.newScore}
              {change.newResult ? ` (${change.newResult})` : ""}
            </span>
          ) : null}
          <span className="ui-cell-muted">
            {" "}
            by {change.changedBy}, {formatDateTime(change.changedAt)}
          </span>
          {change.reason ? <div className="ui-cell-muted">Reason: {change.reason}</div> : null}
        </li>
      ))}
    </ol>
  );
}

/** Fixes a typing mistake in a score that was already released. The result must stay the same. */
function CorrectModal({ row, rules, onClose, onCorrected }) {
  const { showToast } = useToast();
  const [score, setScore] = useState(row.score == null ? "" : String(row.score));
  const [reason, setReason] = useState("");
  const [isSaving, setIsSaving] = useState(false);
  const [errorMessage, setErrorMessage] = useState(null);

  const entered = score === "" ? null : Number(score);
  const valid = entered !== null && Number.isFinite(entered) && entered >= 0 && entered <= rules.totalItems && reason.trim().length >= 5;
  const outcome = entered !== null && Number.isFinite(entered) ? decide(entered, row.attempts, rules, isScholarship(row)) : null;
  const changesResult = outcome !== null && outcome !== row.result;

  async function handleSave() {
    setIsSaving(true);
    setErrorMessage(null);
    try {
      await correctExamResult(row.applicationId, { score, reason: reason.trim() }, row.examType);
      showToast(`Score corrected. ${row.applicantName} has been notified.`);
      await onCorrected();
      onClose();
    } catch (error) {
      setErrorMessage(error instanceof ApiError ? error.message : "Something went wrong. Please try again.");
    } finally {
      setIsSaving(false);
    }
  }

  return (
    <Modal
      open
      onClose={onClose}
      busy={isSaving}
      title="Correct a released score"
      subtitle={`${row.applicantName} · ${row.courseAppliedFor} · ${isScholarship(row) ? "Scholarship exam" : "Entrance exam"}`}
      footer={
        <>
          <button type="button" className="btn btn-secondary" onClick={onClose} disabled={isSaving}>
            Cancel
          </button>
          <button type="button" className="btn btn-primary" onClick={handleSave} disabled={isSaving || !valid || changesResult}>
            {isSaving ? "Saving..." : "Correct score"}
          </button>
        </>
      }
    >
      {errorMessage && (
        <p className="form-error" role="alert">
          {errorMessage}
        </p>
      )}
      <p className="form-note">
        Released score: <strong>{row.score}</strong> ({row.result}). The applicant has already seen it and their application has moved on, so a
        correction must keep the result {row.result}. The applicant is notified of the change.
      </p>
      <div className="form-grid">
        <div className="form-row">
          <label htmlFor="correct-score">Corrected raw score (out of {rules.totalItems})</label>
          <input
            id="correct-score"
            type="number"
            min="0"
            max={rules.totalItems}
            step="0.01"
            inputMode="decimal"
            value={score}
            onChange={(e) => setScore(e.target.value)}
            data-autofocus
          />
        </div>
      </div>
      {changesResult && (
        <p className="form-error" role="alert">
          A score of {entered} would be {outcome}, not {row.result}. Only a correction that keeps the same result can be made here.
        </p>
      )}
      <div className="form-row">
        <label htmlFor="correct-reason">Reason for the correction (kept in the score history)</label>
        <textarea id="correct-reason" rows={3} maxLength={500} value={reason} onChange={(e) => setReason(e.target.value)} />
      </div>
    </Modal>
  );
}

/**
 * Bulk entry: one score box for every applicant still waiting for a score, or paste "email, score" lines (from a
 * spreadsheet) to fill the boxes. Each row is saved on its own, and the rows that could not be saved say why.
 */
function BulkModal({ rows, rules, onClose, onSaved }) {
  const { showToast } = useToast();
  const waiting = rows.filter((row) => stateOf(row) === "Awaiting");
  const [scores, setScores] = useState({});
  const [pasted, setPasted] = useState("");
  const [releaseNow, setReleaseNow] = useState(true);
  const [isSaving, setIsSaving] = useState(false);
  const [errorMessage, setErrorMessage] = useState(null);
  const [failures, setFailures] = useState({});

  const keyOf = (row) => `${row.examType}:${row.applicationId}`;
  const valid = (value) => value !== undefined && value !== "" && Number.isFinite(Number(value)) && Number(value) >= 0 && Number(value) <= rules.totalItems;
  const filled = waiting.filter((row) => scores[keyOf(row)] !== undefined && scores[keyOf(row)] !== "");
  const invalid = filled.filter((row) => !valid(scores[keyOf(row)]));

  function applyPasted() {
    const next = { ...scores };
    let matched = 0;
    for (const line of pasted.split(/\r?\n/)) {
      const parts = line.split(/[,\t;]/).map((part) => part.trim());
      if (parts.length < 2) continue;
      const email = parts[0].toLowerCase();
      const score = parts[parts.length - 1];
      const row = waiting.find((r) => r.applicantEmail.toLowerCase() === email);
      if (row && score !== "") {
        next[keyOf(row)] = score;
        matched += 1;
      }
    }
    setScores(next);
    setPasted("");
    showToast(matched ? `${matched} score${matched === 1 ? "" : "s"} filled in. Check them, then save.` : "No pasted line matched an applicant who is waiting for a score.");
  }

  async function handleSave() {
    setIsSaving(true);
    setErrorMessage(null);
    setFailures({});
    try {
      const outcomes = await recordExamResultsBulk(
        filled.map((row) => ({ applicationId: row.applicationId, examType: row.examType, score: scores[keyOf(row)] })),
        releaseNow
      );
      const failed = {};
      outcomes.forEach((outcome, index) => {
        if (!outcome.saved) failed[keyOf(filled[index])] = outcome.error;
      });
      const savedCount = outcomes.length - Object.keys(failed).length;
      if (savedCount) showToast(`${savedCount} score${savedCount === 1 ? "" : "s"} saved${releaseNow ? " and released" : ""}.`);
      await onSaved();
      if (Object.keys(failed).length === 0) {
        onClose();
      } else {
        setFailures(failed);
        // Keep only the rows that failed so they can be fixed and sent again.
        setScores((current) => Object.fromEntries(Object.entries(current).filter(([key]) => failed[key])));
        setErrorMessage(`${Object.keys(failed).length} row${Object.keys(failed).length === 1 ? "" : "s"} could not be saved. The reason is shown on each row.`);
      }
    } catch (error) {
      setErrorMessage(error instanceof ApiError ? error.message : "Something went wrong. Please try again.");
    } finally {
      setIsSaving(false);
    }
  }

  return (
    <Modal
      open
      onClose={onClose}
      busy={isSaving}
      title="Bulk score entry"
      subtitle={`${waiting.length} applicant${waiting.length === 1 ? "" : "s"} waiting for a score · passing score ${rules.passingScore} of ${rules.totalItems}`}
      footer={
        <>
          <button type="button" className="btn btn-secondary" onClick={onClose} disabled={isSaving}>
            Cancel
          </button>
          <button type="button" className="btn btn-primary" onClick={handleSave} disabled={isSaving || filled.length === 0 || invalid.length > 0}>
            {isSaving ? "Saving..." : `${releaseNow ? "Save and release" : "Save for review"} (${filled.length})`}
          </button>
        </>
      }
    >
      {errorMessage && (
        <p className="form-error" role="alert">
          {errorMessage}
        </p>
      )}
      {waiting.length === 0 ? (
        <p className="form-note">Nobody is waiting for a score right now.</p>
      ) : (
        <>
          <div className="form-row">
            <label htmlFor="bulk-paste">Paste scores from a spreadsheet (one "email, score" per line)</label>
            <textarea id="bulk-paste" rows={3} value={pasted} onChange={(e) => setPasted(e.target.value)} placeholder="juan@example.com, 82" />
            <button type="button" className="btn btn-secondary" onClick={applyPasted} disabled={!pasted.trim()}>
              Fill in the boxes
            </button>
          </div>
          <table className="bulk-score-table">
            <thead>
              <tr>
                <th scope="col">Applicant</th>
                <th scope="col">Exam</th>
                <th scope="col">Score (0 to {rules.totalItems})</th>
              </tr>
            </thead>
            <tbody>
              {waiting.map((row) => {
                const key = keyOf(row);
                const value = scores[key] ?? "";
                const bad = value !== "" && !valid(value);
                return (
                  <tr key={key}>
                    <td>
                      <PersonCell name={row.applicantName} detail={row.applicantEmail} />
                      {failures[key] ? <div className="form-error">{failures[key]}</div> : null}
                    </td>
                    <td>
                      <ExamTypeChip row={row} />
                    </td>
                    <td>
                      <input
                        type="number"
                        min="0"
                        max={rules.totalItems}
                        step="0.01"
                        inputMode="decimal"
                        value={value}
                        aria-label={`Score for ${row.applicantName}`}
                        aria-invalid={bad}
                        onChange={(e) => setScores({ ...scores, [key]: e.target.value })}
                      />
                      {value !== "" && !bad ? (
                        <span className="ui-cell-muted"> {decide(Number(value), row.attempts + 1, rules, isScholarship(row))}</span>
                      ) : null}
                    </td>
                  </tr>
                );
              })}
            </tbody>
          </table>
          <label className="form-check">
            <input type="checkbox" checked={releaseNow} onChange={(e) => setReleaseNow(e.target.checked)} />
            Release to the applicants right away
          </label>
        </>
      )}
    </Modal>
  );
}

function ReleaseModal({ row, rules, onClose, onReleased }) {
  const { showToast } = useToast();
  const [isSaving, setIsSaving] = useState(false);
  const [errorMessage, setErrorMessage] = useState(null);

  async function handleRelease() {
    setIsSaving(true);
    setErrorMessage(null);
    try {
      const released = await releaseExamResult(row.applicationId, row.examType);
      showToast(`Result released to ${row.applicantName}: ${released.result}.`);
      await onReleased(released.result);
      onClose();
    } catch (error) {
      setErrorMessage(error instanceof ApiError ? error.message : "Something went wrong. Please try again.");
    } finally {
      setIsSaving(false);
    }
  }

  return (
    <Modal
      open
      onClose={onClose}
      busy={isSaving}
      title="Release exam result"
      subtitle={`${row.applicantName} · ${row.courseAppliedFor} · ${isScholarship(row) ? "Scholarship exam" : "Entrance exam"}`}
      footer={
        <>
          <button type="button" className="btn btn-secondary" onClick={onClose} disabled={isSaving}>
            Cancel
          </button>
          <button type="button" className="btn btn-primary" onClick={handleRelease} disabled={isSaving}>
            {isSaving ? "Releasing..." : "Release to applicant"}
          </button>
        </>
      }
    >
      {errorMessage && (
        <p className="form-error" role="alert">
          {errorMessage}
        </p>
      )}
      <DetailList
        items={[
          { label: "Raw score", value: rules ? `${row.score} / ${rules.totalItems}` : row.score },
          { label: "Result", value: row.result },
          { label: "Recorded", value: row.recordedAt ? formatDateTime(row.recordedAt) : null },
          ...(!isScholarship(row) && row.result === "Passed"
            ? [
                {
                  label: "Interview",
                  value: row.interviewDate
                    ? `${formatCalendarDate(row.interviewDate)} at ${formatTime(row.interviewTime)}, ${row.interviewLocation}`
                    : "Not scheduled yet",
                  wide: true,
                },
              ]
            : []),
          { label: "Remarks", value: row.remarks, wide: true },
        ]}
      />
      <p className="form-note" role="status">
        {consequenceOf(row, row.result)} The applicant is notified by email and can then see the result.
        {!isScholarship(row) && row.result === "Passed"
          ? row.interviewDate
            ? " The interview schedule goes out together with the result."
            : " The Academic Head has not set the interview schedule yet, so the applicant will receive it in a separate message."
          : ""}
      </p>
    </Modal>
  );
}

function DetailModal({ row, onClose, onCorrect }) {
  return (
    <Modal
      open
      onClose={onClose}
      title="Exam result"
      subtitle={`${row.applicantName} · ${row.applicantEmail}`}
      footer={
        <>
          {onCorrect ? (
            <button type="button" className="btn btn-secondary" onClick={onCorrect}>
              Correct score
            </button>
          ) : null}
          <button type="button" className="btn btn-secondary" onClick={onClose}>
            Close
          </button>
        </>
      }
    >
      <DetailList
        items={[
          { label: "Exam", value: isScholarship(row) ? "Scholarship exam" : "Entrance exam" },
          { label: "Result", value: row.result },
          { label: "Raw score", value: row.score },
          ...(isScholarship(row) ? [] : [{ label: "Attempts", value: row.attempts }]),
          { label: "Exam date", value: row.examDate ? formatCalendarDate(row.examDate) : null },
          { label: "Recorded", value: row.recordedAt ? formatDateTime(row.recordedAt) : null },
          { label: "Released to applicant", value: row.releasedAt ? formatDateTime(row.releasedAt) : "Not yet released" },
          { label: "Remarks", value: row.remarks, wide: true },
        ]}
      />
      <h3 className="score-history-title">Score history</h3>
      <ScoreHistory row={row} />
    </Modal>
  );
}

export default function ExamResultsPage() {
  const { session } = useSession();
  // Support Staff (and the Admin) encode a score and release it; the Evaluator can only view the results.
  const canRecord = ["Admin", "SupportStaff"].includes(session.role);
  const canRelease = canRecord;
  const [rows, setRows] = useState([]);
  const [rules, setRules] = useState(null);
  const [appliedFilter, setAppliedFilter] = useState("");
  const [examFilter, setExamFilter] = useState("");
  const [filter, setFilter] = useState("Awaiting");
  const [isLoading, setIsLoading] = useState(true);
  const [errorMessage, setErrorMessage] = useState(null);
  const [active, setActive] = useState(null);

  // The applicant just moved to another list (recorded, or released as Passed/Failed/Retake), so show it.
  const loadAndShow = async (result) => {
    await load();
    if (result) setFilter(result);
  };

  const load = useCallback(async () => {
    setIsLoading(true);
    try {
      const [queue, scoring] = await Promise.all([listExamResultQueue(), getExamScoringRules()]);
      setRows(queue);
      setRules(scoring);
      setErrorMessage(null);
    } catch (error) {
      setErrorMessage(error instanceof ApiError ? error.message : "Failed to load exam results.");
    } finally {
      setIsLoading(false);
    }
  }, []);

  useEffect(() => {
    load();
  }, [load]);

  // The list holds both exams; the exam filter narrows what the counts and the table are about.
  const scoped = rows.filter((row) => !examFilter || row.examType === examFilter);
  const shown = scoped.filter((row) => (!filter || stateOf(row) === filter) && (!appliedFilter || row.courseAppliedFor === appliedFilter));
  const appliedOptions = [...new Set(scoped.map((row) => row.courseAppliedFor).filter(Boolean))].sort().map((value) => ({ value, label: value }));
  const count = (state) => scoped.filter((row) => stateOf(row) === state).length;

  const columns = [
    {
      key: "applicant",
      header: "Applicant",
      accessor: (row) => row.applicantName,
      sortable: true,
      render: (row) => <PersonCell name={row.applicantName} detail={row.applicantEmail} />,
    },
    {
      key: "exam",
      header: "Exam",
      accessor: (row) => row.examType,
      sortable: true,
      searchable: false,
      render: (row) => <ExamTypeChip row={row} />,
    },
    {
      key: "level",
      header: "Applied for",
      accessor: (row) => `${row.department ?? ""} ${row.courseAppliedFor}`,
      render: (row) => <PersonCell name={row.courseAppliedFor} detail={[row.department, row.yearLevel].filter(Boolean).join(" · ")} />,
    },
    {
      key: "examDate",
      header: "Exam date",
      accessor: (row) => row.examDate ?? "",
      sortable: true,
      render: (row) => (row.examDate ? formatCalendarDate(row.examDate) : <span className="ui-cell-muted">-</span>),
    },
    {
      key: "score",
      header: "Raw score",
      accessor: (row) => row.score ?? -1,
      sortable: true,
      searchable: false,
      render: (row) =>
        row.score == null ? <span className="ui-cell-muted">-</span> : rules ? `${row.score} / ${rules.totalItems}` : row.score,
    },
    {
      key: "state",
      header: "Result",
      accessor: (row) => stateOf(row),
      sortable: true,
      render: (row) => {
        const state = stateOf(row);
        if (state === "Awaiting") return <StatusBadge status="Pending" label="Awaiting score" />;
        if (state === "Recorded") return <StatusBadge status={RESULT_TONE[row.result]} label={`${row.result} · not released`} />;
        return <StatusBadge status={RESULT_TONE[row.result]} label={row.result} />;
      },
    },
    {
      key: "action",
      header: "Action",
      searchable: false,
      render: (row) => {
        const state = stateOf(row);
        if (state === "Awaiting") {
          return canRecord && rules ? (
            <RowAction label="Record result" icon="pencil" onClick={() => setActive({ mode: "record", row })} ariaLabel={`Record ${row.applicantName}'s exam score`} />
          ) : (
            <span className="ui-cell-muted">Waiting for Support Staff</span>
          );
        }
        if (state === "Recorded") {
          return (
            <span className="ui-datatable-actions">
              {canRelease && rules ? (
                <RowAction label="Release result" icon="send" onClick={() => setActive({ mode: "release", row })} ariaLabel={`Release ${row.applicantName}'s exam result`} />
              ) : null}
              {canRecord && rules ? (
                <RowAction label="Edit score" icon="pencil" onClick={() => setActive({ mode: "record", row })} ariaLabel={`Correct ${row.applicantName}'s recorded score`} />
              ) : null}
              {!canRelease && !canRecord ? <span className="ui-cell-muted">Waiting for release</span> : null}
            </span>
          );
        }
        return <RowAction label="View" icon="eye" onClick={() => setActive({ mode: "view", row })} ariaLabel={`View ${row.applicantName}'s result`} />;
      },
    },
  ];

  return (
    <AppLayout>
      <DataTable
        title="Exam Results"
        subtitle={
          canRecord
            ? "Enter each applicant's raw score, one at a time or in bulk, and the result follows. Saving releases it to the applicant unless you hold it for review. An entrance exam pass moves them to the interview, a retake sends them back to choose a new schedule, and a scholarship exam pass qualifies them for the interview and essay."
            : "Who has taken the entrance or scholarship exam, and how it went. Support Staff encode the scores; this page is view-only for your role."
        }
        actions={
          canRecord && rules ? (
            <button type="button" className="btn btn-secondary" onClick={() => setActive({ mode: "bulk" })}>
              Bulk score entry
            </button>
          ) : null
        }
        columns={columns}
        rows={shown}
        getRowKey={(row) => row.applicationId}
        isLoading={isLoading}
        errorMessage={errorMessage}
        emptyMessage={
          filter === "Awaiting"
            ? "No applicants are waiting for a score."
            : filter === "Recorded"
              ? "No recorded scores are waiting to be released."
              : "No applicants match this filter."
        }
        searchPlaceholder="Search by applicant, course or scholarship"
        filters={[
          {
            key: "result",
            label: "All results",
            value: filter,
            onChange: setFilter,
            options: [
              { value: "Awaiting", label: "Awaiting score" },
              { value: "Recorded", label: "Ready to release" },
              { value: "Passed", label: "Passed" },
              { value: "Retake", label: "Retake" },
              { value: "Failed", label: "Failed" },
            ],
          },
          {
            key: "exam",
            label: "All exams",
            value: examFilter,
            onChange: setExamFilter,
            options: [
              { value: ENTRANCE, label: "Entrance exam" },
              { value: SCHOLARSHIP, label: "Scholarship exam" },
            ],
          },
          { key: "appliedFor", label: "All applied for", value: appliedFilter, onChange: setAppliedFilter, options: appliedOptions },
        ]}
        summary={[
          { label: "Awaiting score", value: count("Awaiting"), tone: "amber", onClick: () => setFilter("Awaiting"), active: filter === "Awaiting" },
          { label: "Ready to release", value: count("Recorded"), tone: "amber", onClick: () => setFilter("Recorded"), active: filter === "Recorded" },
          { label: "Passed", value: count("Passed"), tone: "green", onClick: () => setFilter("Passed"), active: filter === "Passed" },
          { label: "Failed", value: count("Failed"), tone: "red", onClick: () => setFilter("Failed"), active: filter === "Failed" },
          { label: "Retake", value: count("Retake"), tone: "amber", onClick: () => setFilter("Retake"), active: filter === "Retake" },
        ]}
        summaryNote="Select a count to filter the list."
      />

      {active?.mode === "record" && rules && <RecordModal row={active.row} rules={rules} onClose={() => setActive(null)} onSaved={loadAndShow} />}
      {active?.mode === "release" && rules && <ReleaseModal row={active.row} rules={rules} onClose={() => setActive(null)} onReleased={loadAndShow} />}
      {active?.mode === "bulk" && rules && <BulkModal rows={rows} rules={rules} onClose={() => setActive(null)} onSaved={load} />}
      {active?.mode === "correct" && rules && (
        <CorrectModal row={active.row} rules={rules} onClose={() => setActive(null)} onCorrected={load} />
      )}
      {active?.mode === "view" && (
        <DetailModal
          row={active.row}
          onClose={() => setActive(null)}
          onCorrect={canRecord && rules && active.row.releasedAt ? () => setActive({ mode: "correct", row: active.row }) : null}
        />
      )}
    </AppLayout>
  );
}
