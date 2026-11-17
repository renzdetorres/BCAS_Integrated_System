import { useEffect, useMemo, useState } from "react";
import { listExamPermits } from "../api/adminExamPermitsApi.js";
import { ApiError } from "../api/apiClient.js";
import AppLayout from "../components/layout/AppLayout.jsx";
import BcasSeal from "../components/ui/BcasSeal.jsx";
import Icon from "../components/ui/Icon.jsx";
import Skeleton from "../components/ui/Skeleton.jsx";
import { downloadBlob } from "../utils/simplePdf.js";
import { formatCalendarDate, formatTime } from "../utils/format.js";
import "./ExamRosterPage.css";

const SCHOOL_NAME = "Batangas College of Arts and Sciences, Inc.";

/** A cell of a CSV file: quoted when it holds a comma, a quote or a line break. */
function csvCell(value) {
  const text = String(value ?? "");
  return /[",\n]/.test(text) ? `"${text.replace(/"/g, '""')}"` : text;
}

const todayIso = () => new Date().toISOString().slice(0, 10);

/**
 * The exam roster: who is expected to sit the exam on a given day, with the control number, grade level and exam date,
 * on the school's letterhead and with a signature column. The people at the exam room check each permit against it,
 * and it is filed afterwards as the record of who attended. Only released permits are on it.
 */
export default function ExamRosterPage() {
  const [permits, setPermits] = useState([]);
  const [isLoading, setIsLoading] = useState(true);
  const [errorMessage, setErrorMessage] = useState(null);
  const [date, setDate] = useState("");
  const [examType, setExamType] = useState("");

  useEffect(() => {
    let cancelled = false;
    listExamPermits()
      .then((data) => {
        if (!cancelled) setPermits(data.filter((permit) => permit.isReleased));
      })
      .catch((error) => {
        if (!cancelled) setErrorMessage(error instanceof ApiError ? error.message : "Failed to load the exam permits.");
      })
      .finally(() => {
        if (!cancelled) setIsLoading(false);
      });
    return () => {
      cancelled = true;
    };
  }, []);

  const dates = useMemo(() => [...new Set(permits.map((permit) => permit.examDate))].sort(), [permits]);

  // Open on the next exam day (or the latest one when they are all past), so the roster for this week is one click away.
  useEffect(() => {
    if (date || dates.length === 0) return;
    setDate(dates.find((value) => value >= todayIso()) ?? dates[dates.length - 1]);
  }, [dates, date]);

  const rows = useMemo(
    () =>
      permits
        .filter((permit) => permit.examDate === date && (!examType || permit.examType === examType))
        .sort((a, b) => String(a.examTime).localeCompare(String(b.examTime)) || a.applicantName.localeCompare(b.applicantName)),
    [permits, date, examType],
  );

  const times = [...new Set(rows.map((row) => formatTime(row.examTime)))].join(", ");
  const types = [...new Set(rows.map((row) => row.examType))].join(" and ");

  function downloadCsv() {
    const header = ["No.", "Control no.", "Permit no.", "Applicant", "Grade level", "Program", "Exam", "Exam date", "Exam time"];
    const lines = rows.map((row, index) =>
      [index + 1, row.controlNumber, row.permitNumber, row.applicantName, row.levelApplying, row.program, row.examType, row.examDate, formatTime(row.examTime)]
        .map(csvCell)
        .join(","),
    );
    const blob = new Blob([`﻿${[header.join(","), ...lines].join("\r\n")}`], { type: "text/csv;charset=utf-8" });
    downloadBlob(blob, `BCAS-exam-roster-${date}.csv`);
  }

  return (
    <AppLayout>
      <div className="roster-toolbar no-print">
        <div className="roster-filters">
          <div className="form-row">
            <label htmlFor="rosterDate">Exam date</label>
            <select id="rosterDate" value={date} onChange={(event) => setDate(event.target.value)} disabled={dates.length === 0}>
              {dates.length === 0 ? <option value="">No released permits yet</option> : null}
              {dates.map((value) => (
                <option key={value} value={value}>
                  {formatCalendarDate(value)}
                </option>
              ))}
            </select>
          </div>
          <div className="form-row">
            <label htmlFor="rosterType">Exam</label>
            <select id="rosterType" value={examType} onChange={(event) => setExamType(event.target.value)}>
              <option value="">Entrance and scholarship</option>
              <option value="Entrance Exam">Entrance exam</option>
              <option value="Scholarship Exam">Scholarship exam</option>
            </select>
          </div>
        </div>
        <div className="roster-actions">
          <button type="button" className="btn btn-secondary" onClick={downloadCsv} disabled={rows.length === 0}>
            <Icon name="download" size={16} />
            Download CSV
          </button>
          <button type="button" className="btn btn-primary" onClick={() => window.print()} disabled={rows.length === 0}>
            <Icon name="printer" size={16} />
            Print roster
          </button>
        </div>
      </div>

      {isLoading && <Skeleton className="no-print" />}
      {errorMessage && (
        <p className="form-error no-print" role="alert">
          {errorMessage}
        </p>
      )}

      {!isLoading && !errorMessage && (
        <article className="roster-sheet" aria-label="Exam roster">
          <header className="roster-letterhead">
            <BcasSeal size={64} />
            <div>
              <p className="roster-school">{SCHOOL_NAME}</p>
              <p className="roster-office">Scholarship &amp; Admissions Office</p>
            </div>
          </header>

          <h2 className="roster-title">Exam Roster</h2>
          <dl className="roster-meta">
            <div>
              <dt>Exam date</dt>
              <dd>{date ? formatCalendarDate(date) : "-"}</dd>
            </div>
            <div>
              <dt>Time</dt>
              <dd>{times || "-"}</dd>
            </div>
            <div>
              <dt>Exam</dt>
              <dd>{types || "-"}</dd>
            </div>
            <div>
              <dt>Applicants</dt>
              <dd>{rows.length}</dd>
            </div>
          </dl>

          {rows.length === 0 ? (
            <p className="roster-empty">No released permits for this day yet.</p>
          ) : (
            <div className="roster-table-wrap">
              <table className="roster-table">
                <thead>
                  <tr>
                    <th>No.</th>
                    <th>Control no.</th>
                    <th>Permit no.</th>
                    <th>Applicant</th>
                    <th>Grade level</th>
                    <th>Time</th>
                    <th>Signature</th>
                  </tr>
                </thead>
                <tbody>
                  {rows.map((row, index) => (
                    <tr key={row.userId}>
                      <td>{index + 1}</td>
                      <td>{row.controlNumber}</td>
                      <td>{row.permitNumber}</td>
                      <td className="roster-name">
                        {row.applicantName}
                        {types.includes("and") ? <span className="roster-exam">{row.examType}</span> : null}
                      </td>
                      <td>{[row.levelApplying, row.program].filter(Boolean).join(" · ") || "-"}</td>
                      <td>{formatTime(row.examTime)}</td>
                      <td className="roster-signature" />
                    </tr>
                  ))}
                </tbody>
              </table>
            </div>
          )}

          <footer className="roster-sign">
            <div>
              <span className="roster-sign-line" />
              <p>Prepared by</p>
            </div>
            <div>
              <span className="roster-sign-line" />
              <p>Checked by (proctor)</p>
            </div>
            <div>
              <span className="roster-sign-line" />
              <p>Date</p>
            </div>
          </footer>
        </article>
      )}
    </AppLayout>
  );
}
