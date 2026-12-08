import { useCallback, useEffect, useState } from "react";
import { decideExamRequest, getExamScoringRules, listExamRequests } from "../api/admissionStepsApi.js";
import { ApiError } from "../api/apiClient.js";
import { useToast } from "../context/ToastContext.jsx";
import { formatDateTime } from "../utils/format.js";
import AppLayout from "../components/layout/AppLayout.jsx";
import DataTable, { PersonCell, RowAction } from "../components/ui/DataTable.jsx";
import Modal, { DetailList } from "../components/ui/Modal.jsx";
import StatusBadge from "../components/ui/StatusBadge.jsx";
import "./StaffPaymentsPage.css";

const TYPE_LABEL = { Retake: "Retake", Appeal: "Appeal" };

/** One request: what the applicant says, and the Admin's decision while it is still pending. */
function RequestModal({ request, rules, onClose, onDecided }) {
  const { showToast } = useToast();
  const [note, setNote] = useState("");
  const [score, setScore] = useState("");
  const [isSaving, setIsSaving] = useState(false);
  const [errorMessage, setErrorMessage] = useState(null);

  const pending = request.status === "Pending";
  const isAppeal = request.requestType === "Appeal";

  async function decide(approve) {
    if (!approve && !note.trim()) {
      setErrorMessage("Write a note saying why. The applicant sees it.");
      return;
    }
    if (approve && isAppeal && score === "") {
      setErrorMessage("Enter the score after checking it again.");
      return;
    }
    setIsSaving(true);
    setErrorMessage(null);
    try {
      await decideExamRequest(request.requestId, { approve, note: note.trim(), correctedScore: approve && isAppeal ? score : null });
      showToast(`${TYPE_LABEL[request.requestType]} ${approve ? "approved" : "rejected"}. ${request.applicantName} has been notified.`);
      await onDecided();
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
      title={isAppeal ? "Appeal" : "Retake request"}
      subtitle={`${request.applicantName} · ${request.courseAppliedFor}`}
      footer={
        pending ? (
          <>
            <button type="button" className="btn btn-secondary" onClick={onClose} disabled={isSaving}>
              Cancel
            </button>
            <button type="button" className="btn btn-secondary" onClick={() => decide(false)} disabled={isSaving}>
              Reject
            </button>
            <button type="button" className="btn btn-primary" onClick={() => decide(true)} disabled={isSaving}>
              {isSaving ? "Saving..." : "Approve"}
            </button>
          </>
        ) : (
          <button type="button" className="btn btn-secondary" onClick={onClose}>
            Close
          </button>
        )
      }
    >
      {errorMessage && (
        <p className="form-error" role="alert">
          {errorMessage}
        </p>
      )}
      <DetailList
        items={[
          { label: "Exam attempt", value: request.attempt },
          { label: "Result", value: request.result },
          { label: "Raw score", value: rules && request.score != null ? `${request.score} / ${rules.totalItems}` : request.score },
          { label: "Sent", value: formatDateTime(request.createdAt) },
          { label: "Applicant's reason", value: request.reason, wide: true },
          ...(pending
            ? []
            : [
                { label: "Decision", value: request.status },
                { label: "Decided", value: request.decidedAt ? formatDateTime(request.decidedAt) : null },
                { label: "Note", value: request.decisionNote, wide: true },
              ]),
        ]}
      />
      {pending && (
        <>
          <p className="form-note">
            {isAppeal
              ? "To approve, enter the score after checking the answer sheet again. If it now passes, the applicant moves on to the interview. An appeal cannot make the result worse."
              : "Approving reopens the application so the applicant can book a new exam date."}
          </p>
          {isAppeal && (
            <div className="form-row">
              <label htmlFor="appeal-score">
                Checked score{rules ? ` (out of ${rules.totalItems}, passing ${rules.passingScore})` : ""}
              </label>
              <input id="appeal-score" type="number" min="0" max={rules?.totalItems} step="0.01" inputMode="decimal" value={score} onChange={(e) => setScore(e.target.value)} />
            </div>
          )}
          <div className="form-row">
            <label htmlFor="decision-note">Note to the applicant (required to reject)</label>
            <textarea id="decision-note" rows={3} maxLength={500} value={note} onChange={(e) => setNote(e.target.value)} />
          </div>
        </>
      )}
    </Modal>
  );
}

export default function AdminExamRequestsPage() {
  const [rows, setRows] = useState([]);
  const [rules, setRules] = useState(null);
  const [filter, setFilter] = useState("Pending");
  const [isLoading, setIsLoading] = useState(true);
  const [errorMessage, setErrorMessage] = useState(null);
  const [active, setActive] = useState(null);

  const load = useCallback(async () => {
    setIsLoading(true);
    try {
      const [requests, scoring] = await Promise.all([listExamRequests(), getExamScoringRules()]);
      setRows(requests);
      setRules(scoring);
      setErrorMessage(null);
    } catch (error) {
      setErrorMessage(error instanceof ApiError ? error.message : "Failed to load the requests.");
    } finally {
      setIsLoading(false);
    }
  }, []);

  useEffect(() => {
    load();
  }, [load]);

  const count = (status) => rows.filter((row) => row.status === status).length;

  const columns = [
    {
      key: "applicant",
      header: "Applicant",
      accessor: (row) => row.applicantName,
      sortable: true,
      render: (row) => <PersonCell name={row.applicantName} detail={row.applicantEmail} />,
    },
    { key: "type", header: "Request", accessor: (row) => TYPE_LABEL[row.requestType], sortable: true },
    {
      key: "result",
      header: "Exam result",
      accessor: (row) => row.result,
      sortable: true,
      render: (row) => `${row.result}${row.score != null ? ` · ${row.score}` : ""} (attempt ${row.attempt})`,
    },
    {
      key: "sent",
      header: "Sent",
      accessor: (row) => row.createdAt,
      sortable: true,
      searchable: false,
      render: (row) => formatDateTime(row.createdAt),
    },
    {
      key: "status",
      header: "Status",
      accessor: (row) => row.status,
      sortable: true,
      render: (row) => <StatusBadge status={row.status} label={row.status} />,
    },
    {
      key: "action",
      header: "Action",
      searchable: false,
      render: (row) => (
        <RowAction
          label={row.status === "Pending" ? "Decide" : "View"}
          icon={row.status === "Pending" ? "pencil" : "eye"}
          onClick={() => setActive(row)}
          ariaLabel={`Open ${row.applicantName}'s request`}
        />
      ),
    },
  ];

  return (
    <AppLayout>
      <DataTable
        title="Retake & Appeal Requests"
        subtitle="Applicants may send one request about a released entrance exam result, within 7 days. A retake request is for a failed applicant; an appeal asks for the score to be checked again."
        columns={columns}
        rows={rows.filter((row) => !filter || row.status === filter)}
        getRowKey={(row) => row.requestId}
        isLoading={isLoading}
        errorMessage={errorMessage}
        emptyMessage={filter === "Pending" ? "No requests are waiting for a decision." : "No requests match this filter."}
        searchPlaceholder="Search by applicant"
        filters={[
          {
            key: "status",
            label: "All requests",
            value: filter,
            onChange: setFilter,
            options: [
              { value: "Pending", label: "Pending" },
              { value: "Approved", label: "Approved" },
              { value: "Rejected", label: "Rejected" },
            ],
          },
        ]}
        summary={[
          { label: "Pending", value: count("Pending"), tone: "amber", onClick: () => setFilter("Pending"), active: filter === "Pending" },
          { label: "Approved", value: count("Approved"), tone: "green", onClick: () => setFilter("Approved"), active: filter === "Approved" },
          { label: "Rejected", value: count("Rejected"), tone: "red", onClick: () => setFilter("Rejected"), active: filter === "Rejected" },
        ]}
      />

      {active && <RequestModal request={active} rules={rules} onClose={() => setActive(null)} onDecided={load} />}
    </AppLayout>
  );
}
