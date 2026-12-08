import { useEffect, useState } from "react";
import { Link } from "react-router-dom";
import { getMyExamRequests, getMyExamResult, submitExamRequest } from "../api/admissionStepsApi.js";
import { ApiError } from "../api/apiClient.js";
import { formatCalendarDate, formatDateTime } from "../utils/format.js";
import AppLayout from "../components/layout/AppLayout.jsx";
import Card from "../components/ui/Card.jsx";
import Notice from "../components/ui/Notice.jsx";
import StatusBadge from "../components/ui/StatusBadge.jsx";
import "./ResultPages.css";
import Skeleton from "../components/ui/Skeleton.jsx";

const TONE = { Passed: "success", Failed: "danger", Retake: "warning", Waiting: "info" };
const HEADLINE = {
  Waiting: "Your result isn't out yet",
  Passed: "You passed the entrance exam",
  Failed: "You did not pass the entrance exam",
  Retake: "You need to retake the entrance exam",
};

const REQUEST_LABEL = { Retake: "Retake request", Appeal: "Appeal" };

/**
 * Ask for another attempt (Failed) or a second look at the score (Failed or Retake), and see the answers. Nothing is
 * shown when there is nothing to ask for and nothing was asked before.
 */
function ExamRequests() {
  const [data, setData] = useState(null);
  const [type, setType] = useState(null);
  const [reason, setReason] = useState("");
  const [isSending, setIsSending] = useState(false);
  const [errorMessage, setErrorMessage] = useState(null);

  useEffect(() => {
    let cancelled = false;
    getMyExamRequests()
      .then((response) => !cancelled && setData(response))
      // The result above still shows if this part can't load.
      .catch(() => {});
    return () => {
      cancelled = true;
    };
  }, []);

  if (!data || (!data.canRequestRetake && !data.canAppeal && data.requests.length === 0)) return null;

  async function handleSubmit(event) {
    event.preventDefault();
    setIsSending(true);
    setErrorMessage(null);
    try {
      setData(await submitExamRequest({ requestType: type, reason: reason.trim() }));
      setType(null);
      setReason("");
    } catch (error) {
      setErrorMessage(error instanceof ApiError ? error.message : "Failed to send your request.");
    } finally {
      setIsSending(false);
    }
  }

  return (
    <Card>
      <h2 className="result-heading">Retake and appeal</h2>

      {(data.canRequestRetake || data.canAppeal) && !type && (
        <>
          <p className="form-note">
            You can send one request about this result until {formatDateTime(data.deadline)}.
          </p>
          <div className="result-request-buttons">
            {data.canRequestRetake && (
              <button type="button" className="btn btn-primary" onClick={() => setType("Retake")}>
                Request retake
              </button>
            )}
            {data.canAppeal && (
              <button type="button" className="btn btn-secondary" onClick={() => setType("Appeal")}>
                File appeal
              </button>
            )}
          </div>
        </>
      )}

      {type && (
        <form onSubmit={handleSubmit}>
          <div className="form-row">
            <label htmlFor="request-reason">
              {type === "Retake" ? "Why should you get another attempt?" : "Why do you think the result should be checked?"}
            </label>
            <textarea id="request-reason" rows={4} minLength={10} maxLength={1000} required value={reason} onChange={(e) => setReason(e.target.value)} />
          </div>
          {errorMessage && (
            <p className="form-error" role="alert">
              {errorMessage}
            </p>
          )}
          <div className="result-request-buttons">
            <button type="submit" className="btn btn-primary" disabled={isSending || reason.trim().length < 10}>
              {isSending ? "Sending..." : type === "Retake" ? "Send retake request" : "Send appeal"}
            </button>
            <button type="button" className="btn btn-secondary" onClick={() => setType(null)} disabled={isSending}>
              Cancel
            </button>
          </div>
        </form>
      )}

      {data.requests.length > 0 && (
        <ul className="result-requests">
          {data.requests.map((request) => (
            <li key={request.requestId}>
              <div>
                <strong>{REQUEST_LABEL[request.requestType]}</strong>{" "}
                <StatusBadge status={request.status} label={request.status === "Pending" ? "Waiting for an answer" : request.status} />
              </div>
              <span className="ui-cell-muted">Sent {formatDateTime(request.createdAt)}</span>
              <p>{request.reason}</p>
              {request.decisionNote && <p className="ui-cell-muted">School's note: {request.decisionNote}</p>}
            </li>
          ))}
        </ul>
      )}
    </Card>
  );
}

export default function ExamResultPage() {
  const [result, setResult] = useState(null);
  const [isLoading, setIsLoading] = useState(true);
  const [errorMessage, setErrorMessage] = useState(null);

  useEffect(() => {
    let cancelled = false;
    getMyExamResult()
      .then((data) => {
        if (!cancelled) setResult(data);
      })
      .catch((error) => {
        if (!cancelled) setErrorMessage(error instanceof ApiError ? error.message : "Failed to load your exam result.");
      })
      .finally(() => {
        if (!cancelled) setIsLoading(false);
      });
    return () => {
      cancelled = true;
    };
  }, []);

  return (
    <AppLayout title="Exam Result">
      {isLoading && (
        <Card>
          <Skeleton />
        </Card>
      )}

      {errorMessage && (
        <Card>
          <p className="form-error" role="alert">
            {errorMessage} <Link to="/applications">Apply now</Link>.
          </p>
        </Card>
      )}

      {result && (
        <Card>
          <Notice tone={TONE[result.status]} title={HEADLINE[result.status]}>
            {result.nextStep}
          </Notice>

          {result.nextStepPath && (
            <p className="result-cta">
              <Link className="btn btn-primary" to={result.nextStepPath}>
                {result.status === "Passed" ? "See interview details" : "Continue"}
              </Link>
            </p>
          )}

          {result.status !== "Waiting" && (
            <dl className="result-facts">
              <div>
                <dt>Result</dt>
                <dd>
                  <StatusBadge status={result.status === "Retake" ? "Pending" : result.status === "Passed" ? "Approved" : "Rejected"} label={result.status} />
                </dd>
              </div>
              {result.score != null && (
                <div>
                  <dt>Score</dt>
                  <dd>{result.score}</dd>
                </div>
              )}
              <div>
                <dt>Released</dt>
                <dd>{formatDateTime(result.releasedAt)}</dd>
              </div>
              {result.remarks && (
                <div className="result-facts-wide">
                  <dt>Remarks</dt>
                  <dd>{result.remarks}</dd>
                </div>
              )}
            </dl>
          )}

          {result.history.length > 1 && (
            <>
              <h2 className="result-heading">Your attempts</h2>
              <ul className="result-history">
                {result.history.map((attempt) => (
                  <li key={attempt.attempt}>
                    <span>Attempt {attempt.attempt}</span>
                    <span>{attempt.examDate ? formatCalendarDate(attempt.examDate) : formatDateTime(attempt.recordedAt)}</span>
                    <strong>{attempt.result}</strong>
                  </li>
                ))}
              </ul>
            </>
          )}
        </Card>
      )}

      {result && <ExamRequests />}
    </AppLayout>
  );
}
