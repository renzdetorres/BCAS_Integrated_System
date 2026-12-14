import { useEffect, useState } from "react";
import { API_BASE_URL, ApiError, resolveErrorMessage } from "../api/apiClient.js";
import { useToast } from "../context/ToastContext.jsx";
import { formatDateTime } from "../utils/format.js";
import Card from "./ui/Card.jsx";
import "./ReportExtras.css";

async function call(path, method = "GET", body = null) {
  const response = await fetch(`${API_BASE_URL}/api/admin/reports${path}`, {
    method,
    credentials: "include",
    headers: body ? { "Content-Type": "application/json" } : undefined,
    body: body ? JSON.stringify(body) : undefined,
  });
  const data = await response.json().catch(() => null);
  if (!response.ok) throw new ApiError(resolveErrorMessage(response, data, "The report could not be loaded."), response.status);
  return data;
}

const COLUMNS = [
  ["admissionApplications", "Applications"],
  ["passedExam", "Passed exam"],
  ["approved", "Approved"],
  ["scholarshipApplicants", "Scholarship applicants"],
  ["scholarshipGrantees", "Grantees"],
];

/** Compares school years side by side, sends that summary on a schedule, and prints the page (Save as PDF). */
export default function ReportExtras() {
  const { showToast } = useToast();
  const [years, setYears] = useState(null);
  const [schedule, setSchedule] = useState(null);
  const [errorMessage, setErrorMessage] = useState(null);

  useEffect(() => {
    let cancelled = false;
    Promise.all([call("/yearly"), call("/schedule")])
      .then(([rows, current]) => {
        if (cancelled) return;
        setYears(rows);
        setSchedule(current);
      })
      .catch((error) => !cancelled && setErrorMessage(error instanceof ApiError ? error.message : "The report could not be loaded."));
    return () => {
      cancelled = true;
    };
  }, []);

  async function changeSchedule(frequency) {
    setErrorMessage(null);
    try {
      setSchedule(await call("/schedule", "PUT", { frequency }));
      showToast(frequency === "Off" ? "The emailed summary is off." : `The summary will be emailed to Admins ${frequency.toLowerCase()}.`);
    } catch (error) {
      setErrorMessage(error instanceof ApiError ? error.message : "The schedule could not be saved.");
    }
  }

  // The change from the year before, shown beside a figure.
  const change = (index, key) => {
    const previous = years[index + 1];
    if (!previous) return null;
    const difference = years[index][key] - previous[key];
    return difference === 0 ? null : <span className="report-change">{difference > 0 ? `+${difference}` : difference}</span>;
  };

  return (
    <Card>
      <div className="report-extras-head">
        <h2>Year by year</h2>
        <button type="button" className="btn btn-secondary report-print" onClick={() => window.print()}>
          Print / Save as PDF
        </button>
      </div>
      {errorMessage && (
        <p className="form-error" role="alert">
          {errorMessage}
        </p>
      )}
      {years && years.length === 0 && <p className="form-note">There are no applications yet.</p>}
      {years && years.length > 0 && (
        <div className="report-years-wrap">
          <table className="report-years stack-table">
            <thead>
              <tr>
                <th scope="col">School year</th>
                {COLUMNS.map(([key, label]) => (
                  <th scope="col" key={key}>
                    {label}
                  </th>
                ))}
              </tr>
            </thead>
            <tbody>
              {years.map((row, index) => (
                <tr key={row.schoolYear}>
                  <th scope="row">{row.schoolYear}</th>
                  {COLUMNS.map(([key, label]) => (
                    <td key={key} data-label={label}>
                      {row[key]} {change(index, key)}
                    </td>
                  ))}
                </tr>
              ))}
            </tbody>
          </table>
        </div>
      )}
      {schedule && (
        <div className="form-row report-schedule">
          <label htmlFor="report-frequency">Email this summary to Admins</label>
          <select id="report-frequency" value={schedule.frequency} onChange={(e) => changeSchedule(e.target.value)}>
            <option value="Off">Off</option>
            <option value="Weekly">Weekly</option>
            <option value="Monthly">Monthly</option>
          </select>
          {schedule.lastSentAt && <span className="form-note">Last sent {formatDateTime(schedule.lastSentAt)}</span>}
        </div>
      )}
    </Card>
  );
}
