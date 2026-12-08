import { API_BASE_URL, ApiError, resolveErrorMessage } from "./apiClient.js";

async function read(response, fallback) {
  const data = await response.json().catch(() => null);
  if (!response.ok) {
    throw new ApiError(resolveErrorMessage(response, data, fallback), response.status);
  }
  return data;
}

const json = (method, body) => ({
  method,
  headers: { "Content-Type": "application/json" },
  credentials: "include",
  body: JSON.stringify(body),
});

const get = { method: "GET", credentials: "include" };

// ---- Applicant ----------------------------------------------------------

export async function getMyExamResult() {
  return read(await fetch(`${API_BASE_URL}/api/exam-result`, get), "Failed to load your exam result.");
}

export async function getMyInterview() {
  return read(await fetch(`${API_BASE_URL}/api/interview`, get), "Failed to load your interview.");
}

// ---- Staff: exam results ------------------------------------------------

export const EXAM_RESULTS = ["Passed", "Failed", "Retake"];

export async function listExamResultQueue() {
  return read(await fetch(`${API_BASE_URL}/api/staff/exam-results`, get), "Failed to load exam results.");
}

export async function getExamScoringRules() {
  return read(await fetch(`${API_BASE_URL}/api/staff/exam-results/rules`, get), "Failed to load the scoring rules.");
}

// A row of the list belongs to either the entrance exam or the scholarship exam, and its id is that exam's own
// application, so the type travels with every action.
const examTypeQuery = (examType) => (examType ? `?examType=${encodeURIComponent(examType)}` : "");

/** Support Staff release a recorded result to the applicant, which moves their application on. */
export async function releaseExamResult(applicationId, examType) {
  return read(
    await fetch(`${API_BASE_URL}/api/staff/exam-results/${applicationId}/release${examTypeQuery(examType)}`, json("POST", {})),
    "Failed to release the result."
  );
}

/**
 * Sends the raw score; the server works out Passed, Retake or Failed from it. With releaseNow the applicant is told in
 * the same step; without it the score waits (editable) until it is released.
 */
export async function recordExamResult(applicationId, { score, remarks, releaseNow = false }, examType) {
  return read(
    await fetch(
      `${API_BASE_URL}/api/staff/exam-results/${applicationId}${examTypeQuery(examType)}`,
      json("POST", { score: Number(score), remarks: remarks || null, releaseNow })
    ),
    "Failed to record the result."
  );
}

/**
 * Encodes many scores at once. Each entry is { applicationId, examType, score }. Resolves with one outcome per entry,
 * { applicationId, saved, error, item }, so one wrong row does not stop the rest.
 */
export async function recordExamResultsBulk(entries, releaseNow) {
  return read(
    await fetch(
      `${API_BASE_URL}/api/staff/exam-results/bulk?releaseNow=${releaseNow ? "true" : "false"}`,
      json("POST", { entries: entries.map((e) => ({ applicationId: e.applicationId, examType: e.examType, score: Number(e.score), remarks: e.remarks || null })) })
    ),
    "Failed to save the scores."
  );
}

/** Corrects a score after release. The reason is kept in the score history. */
export async function correctExamResult(applicationId, { score, reason }, examType) {
  return read(
    await fetch(
      `${API_BASE_URL}/api/staff/exam-results/${applicationId}/correct${examTypeQuery(examType)}`,
      json("POST", { score: Number(score), reason })
    ),
    "Failed to correct the score."
  );
}

/** Everything that happened to one applicant's score, newest first. */
export async function getExamScoreHistory(applicationId, examType) {
  return read(
    await fetch(`${API_BASE_URL}/api/staff/exam-results/${applicationId}/history${examTypeQuery(examType)}`, get),
    "Failed to load the score history."
  );
}

// ---- Staff: interviews --------------------------------------------------

export async function listInterviewQueue() {
  return read(await fetch(`${API_BASE_URL}/api/staff/interviews`, get), "Failed to load interviews.");
}

export async function scheduleInterview(applicationId, { interviewDate, interviewTime, location, instructions }) {
  return read(
    await fetch(
      `${API_BASE_URL}/api/staff/interviews/${applicationId}`,
      json("PUT", { interviewDate, interviewTime, location, instructions: instructions || null })
    ),
    "Failed to schedule the interview."
  );
}

export async function evaluateInterview(applicationId, { evaluation, notes }) {
  return read(
    await fetch(
      `${API_BASE_URL}/api/staff/interviews/${applicationId}/evaluate`,
      json("POST", { evaluation, notes: notes || null })
    ),
    "Failed to record the interview result."
  );
}

// ---- Retake and appeal requests -----------------------------------------

export async function getMyExamRequests() {
  return read(await fetch(`${API_BASE_URL}/api/exam-requests`, get), "Failed to load your requests.");
}

export async function submitExamRequest({ requestType, reason }) {
  return read(await fetch(`${API_BASE_URL}/api/exam-requests`, json("POST", { requestType, reason })), "Failed to send your request.");
}

export async function listExamRequests() {
  return read(await fetch(`${API_BASE_URL}/api/staff/exam-requests`, get), "Failed to load the requests.");
}

export async function decideExamRequest(requestId, { approve, note, correctedScore }) {
  return read(
    await fetch(
      `${API_BASE_URL}/api/staff/exam-requests/${requestId}/decision`,
      json("POST", { approve, note: note || null, correctedScore: correctedScore === "" || correctedScore == null ? null : Number(correctedScore) })
    ),
    "Failed to save the decision."
  );
}
