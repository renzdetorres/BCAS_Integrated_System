import { useCallback, useEffect, useMemo, useState } from "react";
import { listExamPermits, releaseExamPermit, verifyExamPermit } from "../api/adminExamPermitsApi.js";
import QrScanner from "../components/QrScanner.jsx";
import { parsePermitQr } from "../utils/permitQr.js";
import { ApiError } from "../api/apiClient.js";
import { useToast } from "../context/ToastContext.jsx";
import AppLayout from "../components/layout/AppLayout.jsx";
import DataTable, { PersonCell, RowAction } from "../components/ui/DataTable.jsx";
import ExamSlip from "../components/ExamSlip.jsx";
import Modal from "../components/ui/Modal.jsx";
import StatusBadge from "../components/ui/StatusBadge.jsx";
import { useProtectedImage } from "../hooks/useProtectedImage.js";
import { formatCalendarDate, formatDateTime, formatTime } from "../utils/format.js";
import "./AdminExamPermitsPage.css";

function examLabel(permit) {
  return `${formatCalendarDate(permit.examDate)} at ${formatTime(permit.examTime)}`;
}

function PermitModal({ permit, isReleasing, onRelease, onClose }) {
  const [invoiceNumber, setInvoiceNumber] = useState("");
  // The entrance exam is paid for and invoiced, so releasing its permit needs the SI number: Accounting records it when they
  // verify the payment, and only a permit without one asks for it here. The scholarship exam is free: there is nothing to
  // invoice, and staff only have to release the permit.
  const alreadyInvoiced = Boolean(permit.invoiceNumber);
  const needsInvoice = permit.examType !== "Scholarship Exam" && !alreadyInvoiced;
  const canRelease = !permit.isReleased && permit.documentsVerified && (!needsInvoice || invoiceNumber.trim().length > 0);
  return (
    <Modal
      open
      onClose={onClose}
      busy={isReleasing}
      size="lg"
      title="Exam permit"
      subtitle={`${permit.applicantName} · ${permit.applicantEmail}`}
      footer={
        <>
          <button type="button" className="btn btn-secondary" onClick={onClose} disabled={isReleasing}>
            Close
          </button>
          {!permit.isReleased ? (
            <button type="button" className="btn btn-primary" onClick={() => onRelease(permit, needsInvoice ? invoiceNumber.trim() : "")} disabled={!canRelease || isReleasing}>
              {isReleasing ? "Releasing..." : "Generate & release permit"}
            </button>
          ) : null}
        </>
      }
    >
      <ExamSlip permit={permit} released={permit.isReleased} photoPath={`/api/admin/exam-permits/${permit.userId}/photo`} />
      <dl className="permit-status">
        <div>
          <dt>Permit</dt>
          <dd>
            {permit.isReleased ? `Released ${formatDateTime(permit.releasedAt)}` : <StatusBadge status="Pending" label="Not released" />}
          </dd>
        </div>
        <div>
          <dt>Required documents</dt>
          <dd>
            <StatusBadge
              status={permit.documentsVerified ? "Verified" : "Pending"}
              label={permit.documentsVerified ? "All verified" : "Not all verified"}
            />
          </dd>
        </div>
      </dl>
      {!permit.isReleased && permit.documentsVerified && !needsInvoice ? (
        <p className="permit-free-note" role="status">
          {alreadyInvoiced
            ? `The SI number (${permit.invoiceNumber}) was recorded when the payment was verified, so there is nothing to type. Release the permit to send it to the applicant.`
            : "The scholarship exam is free, so no SI number is needed. Release the permit to send it to the applicant."}
        </p>
      ) : null}
      {!permit.isReleased && permit.documentsVerified && needsInvoice ? (
        <div className="form-row permit-invoice">
          <label htmlFor="invoiceNumber">
            Invoice (SI) number
            <span className="required-mark" title="Required" aria-label="required">
              {" "}
              *
            </span>
          </label>
          <input
            id="invoiceNumber"
            value={invoiceNumber}
            maxLength={50}
            placeholder="From the cashier's receipt"
            required
            aria-required="true"
            aria-describedby="invoiceNumber-help"
            onChange={(event) => setInvoiceNumber(event.target.value)}
          />
          <p className="form-hint" id="invoiceNumber-help">
            {invoiceNumber.trim() ? "Ready to release." : "Enter the SI number to enable Generate & release permit."}
          </p>
        </div>
      ) : null}
      {!permit.isReleased && !permit.documentsVerified ? (
        <p className="permit-blocked">
          The permit can be released once Support Staff have verified every required document for this applicant.
        </p>
      ) : null}
    </Modal>
  );
}

/** Checks a permit at the exam room door: its number and the code printed on it. */
function VerifyModal({ onClose }) {
  const [permitNumber, setPermitNumber] = useState("");
  const [code, setCode] = useState("");
  const [result, setResult] = useState(null);
  const [isChecking, setIsChecking] = useState(false);
  const [errorMessage, setErrorMessage] = useState(null);
  const photo = useProtectedImage(result?.authentic ? `/api/admin/exam-permits/${result.userId}/photo` : null);

  const [scanning, setScanning] = useState(false);

  // From the camera, or typed into the first box by a handheld scanner.
  function applyScan(text) {
    const read = parsePermitQr(text);
    setScanning(false);
    if (!read) {
      setResult(null);
      setErrorMessage("That is not a BCAS exam permit QR code.");
      return;
    }
    setPermitNumber(read.permitNumber);
    setCode(read.code);
    check(read.permitNumber, read.code);
  }

  function handleCheck(event) {
    event.preventDefault();
    if (parsePermitQr(permitNumber)) {
      applyScan(permitNumber);
      return;
    }
    if (!permitNumber.trim() || !code.trim()) {
      setErrorMessage("Enter the permit number and the verification code printed on it.");
      return;
    }
    check(permitNumber.trim(), code.trim());
  }

  async function check(number, verificationCode) {
    setIsChecking(true);
    setErrorMessage(null);
    setResult(null);
    try {
      setResult(await verifyExamPermit(number, verificationCode));
    } catch (error) {
      setErrorMessage(error instanceof ApiError ? error.message : "Something went wrong. Please try again.");
    } finally {
      setIsChecking(false);
    }
  }

  return (
    <Modal
      open
      onClose={onClose}
      busy={isChecking}
      title="Verify a permit"
      subtitle="At the exam room: check that the permit is genuine before admitting the applicant."
      footer={
        <>
          <button type="button" className="btn btn-secondary" onClick={onClose}>
            Close
          </button>
          <button type="submit" form="verify-permit-form" className="btn btn-primary" disabled={isChecking}>
            {isChecking ? "Checking..." : "Check permit"}
          </button>
        </>
      }
    >
      <button type="button" className="btn btn-secondary" onClick={() => setScanning((open) => !open)} aria-expanded={scanning}>
        {scanning ? "Close scanner" : "Scan QR code"}
      </button>
      {scanning && <QrScanner onRead={applyScan} />}
      <form id="verify-permit-form" onSubmit={handleCheck} noValidate>
        <div className="form-grid">
          <div className="form-row">
            <label htmlFor="verifyNumber">Permit no.</label>
            <input id="verifyNumber" value={permitNumber} onChange={(e) => setPermitNumber(e.target.value)} placeholder="e.g. EP-000018" autoComplete="off" data-autofocus />
          </div>
          <div className="form-row">
            <label htmlFor="verifyCode">Verification code</label>
            <input id="verifyCode" value={code} onChange={(e) => setCode(e.target.value)} placeholder="e.g. 7KQ2-M9XA" autoComplete="off" />
          </div>
        </div>
      </form>
      {errorMessage ? (
        <p className="form-error" role="alert">
          {errorMessage}
        </p>
      ) : null}
      {result ? (
        result.authentic ? (
          <div className="permit-verified" role="status">
            <figure className="permit-verified-photo">
              {photo.state === "ready" ? <img src={photo.url} alt={`Photo of ${result.applicantName}`} /> : <figcaption>{photo.state === "loading" ? "Loading photo" : "No photo on file"}</figcaption>}
            </figure>
            <div>
              <StatusBadge status="Verified" label="Genuine permit" />
              <p className="permit-verified-name">{result.applicantName}</p>
              <p className="permit-verified-detail">
                {result.examType} · {formatCalendarDate(result.examDate)} at {formatTime(result.examTime)}
                {result.levelApplying ? ` · ${result.levelApplying}` : ""}
              </p>
              <p className="permit-verified-detail">Control no. {result.controlNumber}</p>
              <p className="form-hint">Compare the photo and the name with the person in front of you.</p>
            </div>
          </div>
        ) : (
          <p className="permit-not-verified" role="alert">
            <StatusBadge status="Rejected" label="Not verified" /> {result.message}
          </p>
        )
      ) : null}
    </Modal>
  );
}

export default function AdminExamPermitsPage() {
  const { showToast } = useToast();
  const [permits, setPermits] = useState([]);
  const [isLoading, setIsLoading] = useState(true);
  const [loadError, setLoadError] = useState(null);
  const [releasingUserId, setReleasingUserId] = useState(null);
  const [viewing, setViewing] = useState(null);
  const [verifying, setVerifying] = useState(false);
  const [statusFilter, setStatusFilter] = useState("");
  const [documentsFilter, setDocumentsFilter] = useState("");

  const loadPermits = useCallback(async () => {
    setIsLoading(true);
    try {
      const data = await listExamPermits();
      setPermits(data);
      setLoadError(null);
    } catch (error) {
      setLoadError(error instanceof ApiError ? error.message : "Failed to load exam permits.");
    } finally {
      setIsLoading(false);
    }
  }, []);

  useEffect(() => {
    loadPermits();
  }, [loadPermits]);

  async function handleRelease(permit, invoiceNumber) {
    setReleasingUserId(permit.userId);
    try {
      const updated = await releaseExamPermit(permit.userId, invoiceNumber);
      setPermits((prev) => prev.map((p) => (p.userId === updated.userId ? updated : p)));
      setViewing(updated);
      showToast(`Permit ${updated.permitNumber} released to ${updated.applicantName}.`);
    } catch (error) {
      showToast(error instanceof ApiError ? error.message : "Failed to release the exam permit.", "error");
    } finally {
      setReleasingUserId(null);
    }
  }

  const rows = useMemo(
    () =>
      permits.filter(
        (p) =>
          (!statusFilter || (statusFilter === "released" ? p.isReleased : !p.isReleased)) &&
          (!documentsFilter || (documentsFilter === "verified" ? p.documentsVerified : !p.documentsVerified)),
      ),
    [permits, statusFilter, documentsFilter],
  );

  const pendingCount = permits.filter((p) => !p.isReleased).length;
  const readyCount = permits.filter((p) => !p.isReleased && p.documentsVerified).length;
  const releasedCount = permits.length - pendingCount;

  const columns = [
    {
      key: "applicant",
      header: "Applicant",
      accessor: (row) => `${row.applicantName} ${row.applicantEmail}`,
      sortable: true,
      render: (row) => <PersonCell name={row.applicantName} detail={row.applicantEmail} />,
    },
    {
      key: "exam",
      header: "Exam",
      accessor: (row) => `${row.examDate}T${row.examTime}`,
      sortable: true,
      render: (row) => examLabel(row),
    },
    {
      key: "documents",
      header: "Documents",
      accessor: (row) => (row.documentsVerified ? "Verified" : "Pending"),
      sortable: true,
      render: (row) => (
        <StatusBadge
          status={row.documentsVerified ? "Verified" : "Pending"}
          label={row.documentsVerified ? "Verified" : "Pending"}
        />
      ),
    },
    {
      key: "permitStatus",
      header: "Status",
      accessor: (row) => (row.isReleased ? `Released ${row.permitNumber}` : "Not released"),
      sortable: true,
      render: (row) =>
        row.isReleased ? (
          <PersonCell
            name={<StatusBadge status="Approved" label="Released" />}
            detail={
              <>
                <span className="permit-number">{row.permitNumber}</span> · {formatDateTime(row.releasedAt)}
              </>
            }
          />
        ) : (
          <StatusBadge status="Pending" label="Not released" />
        ),
    },
    {
      key: "permitCount",
      header: "Permits issued",
      accessor: (row) => row.permitsIssued,
      sortable: true,
      searchable: false,
      render: (row) => row.permitsIssued,
    },
    {
      key: "action",
      header: "Permit",
      align: "center",
      searchable: false,
      render: (row) => (
        <RowAction
          label={!row.isReleased && row.documentsVerified ? "Review & release" : "View permit"}
          icon="ticket"
          onClick={() => setViewing(row)}
          ariaLabel={`Open ${row.applicantName}'s exam permit`}
        />
      ),
    },
  ];

  return (
    <AppLayout>
      <DataTable
        title="Exam Permits"
        subtitle="Generate and release entrance exam permits. A permit can only be released once all of the applicant's required documents are verified."
        summary={[
          { label: "Awaiting release", value: pendingCount.toLocaleString(), tone: "amber" },
          { label: "Ready to release", value: readyCount.toLocaleString(), tone: "green" },
          { label: "Released", value: releasedCount.toLocaleString() },
        ]}
        summaryNote="Ready to release means every required document is verified."
        actions={
          <button type="button" className="btn btn-secondary" onClick={() => setVerifying(true)}>
            Verify a permit
          </button>
        }
        columns={columns}
        rows={rows}
        getRowKey={(row) => row.userId}
        isLoading={isLoading}
        errorMessage={loadError}
        emptyMessage={permits.length === 0 ? "No applicant has picked an exam schedule yet." : "No permits match these filters."}
        searchPlaceholder="Search by applicant, email or permit number"
        filters={[
          {
            key: "status",
            label: "Any release status",
            value: statusFilter,
            onChange: setStatusFilter,
            options: [
              { value: "pending", label: "Awaiting release" },
              { value: "released", label: "Released" },
            ],
          },
          {
            key: "documents",
            label: "Any document status",
            value: documentsFilter,
            onChange: setDocumentsFilter,
            options: [
              { value: "verified", label: "Documents verified" },
              { value: "pending", label: "Documents pending" },
            ],
          },
        ]}
      />

      {verifying ? <VerifyModal onClose={() => setVerifying(false)} /> : null}
      {viewing ? (
        <PermitModal
          permit={viewing}
          isReleasing={releasingUserId === viewing.userId}
          onRelease={handleRelease}
          onClose={() => setViewing(null)}
        />
      ) : null}
    </AppLayout>
  );
}
