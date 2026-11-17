import { API_BASE_URL, ApiError, resolveErrorMessage } from "./apiClient.js";

function buildQuery(params) {
  if (!params) return "";
  const usp = new URLSearchParams();
  Object.entries(params).forEach(([key, value]) => {
    if (value !== undefined && value !== null && value !== "") usp.set(key, value);
  });
  const query = usp.toString();
  return query ? `?${query}` : "";
}

async function getJson(path, params) {
  const response = await fetch(`${API_BASE_URL}${path}${buildQuery(params)}`, {
    method: "GET",
    credentials: "include",
  });

  if (!response.ok) {
    throw new ApiError(resolveErrorMessage(response, null, "Failed to load this report."), response.status);
  }

  return response.json();
}

async function downloadFile(path, params, fallbackFileName) {
  const response = await fetch(`${API_BASE_URL}${path}${buildQuery(params)}`, {
    method: "GET",
    credentials: "include",
  });

  if (!response.ok) {
    throw new ApiError(resolveErrorMessage(response, null, "Failed to export this report."), response.status);
  }

  const blob = await response.blob();
  const url = URL.createObjectURL(blob);
  const link = document.createElement("a");
  link.href = url;
  link.download = fallbackFileName;
  document.body.appendChild(link);
  link.click();
  link.remove();
  URL.revokeObjectURL(url);
}

export const getEnrollmentSummary = (academicYear) =>
  getJson("/api/admin/reports/admission/enrollment-summary", academicYear ? { academicYear } : undefined);
export const exportEnrollmentSummary = () =>
  downloadFile("/api/admin/reports/admission/enrollment-summary/export", null, "enrollment-summary.xlsx");

/** The applicants who are ready for enrollment, laid out for importing into OASIS. */
export const exportForOasis = (academicYear) =>
  downloadFile("/api/admin/reports/admission/oasis-export", academicYear ? { academicYear } : null, "applicants-for-oasis.xlsx");

export const getSectionFiles = () => getJson("/api/admin/reports/admission/section-files");
export const exportSectionFiles = () =>
  downloadFile("/api/admin/reports/admission/section-files/export", null, "file-per-section.xlsx");

export const getScholarshipApplicantList = (filters) => getJson("/api/admin/reports/scholarship/applicant-list", filters);

export const getScholarshipQualificationList = (filters) => getJson("/api/admin/reports/scholarship/qualification", filters);

export const getScholarshipResultList = (filters) => getJson("/api/admin/reports/scholarship/results", filters);

export const getScholarshipSlotReport = () => getJson("/api/admin/reports/scholarship/slots");

export const getApplicationTrend = (filters) => getJson("/api/admin/reports/trend/applications", filters);

export const getApplicationFunnel = (filters) => getJson("/api/admin/reports/trend/funnel", filters);

export async function getScholarshipContract(applicationId) {
  const response = await fetch(`${API_BASE_URL}/api/admin/reports/scholarship/${applicationId}/contract`, {
    method: "GET",
    credentials: "include",
  });

  const data = await response.json().catch(() => null);

  if (!response.ok) {
    const message = resolveErrorMessage(response, data, "Failed to load this scholarship contract.");
    throw new ApiError(message, response.status);
  }

  return data;
}

export const getApplicantStatusReport = (filters) => getJson("/api/admin/reports/admission/applicant-status", filters);
