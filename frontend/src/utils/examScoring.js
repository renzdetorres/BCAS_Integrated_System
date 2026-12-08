// The browser's copy of the server's ExamScoring rule, used to show a result before the score is saved.

export const SCHOLARSHIP_EXAM = "Scholarship Exam";

/** The scholarship exam has no retakes; the entrance exam allows rules.maxRetakes after the first attempt. */
export function decide(score, attemptNumber, rules, scholarship) {
  if (score >= rules.passingScore) return "Passed";
  if (scholarship) return "Failed";
  return attemptNumber - 1 < rules.maxRetakes ? "Retake" : "Failed";
}

/**
 * Awaiting: took the exam, no score yet. Recorded: a score is saved but not released to the applicant.
 * Otherwise the released result: Passed, Failed or Retake.
 */
export function stateOf(row) {
  if (row.result && !row.releasedAt && row.applicationStatus === "ExamDone") return "Recorded";
  if (row.applicationStatus === "ExamDone" && !row.result) return "Awaiting";
  return row.result;
}
