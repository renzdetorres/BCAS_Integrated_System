import { API_BASE_URL, ApiError, resolveErrorMessage } from "./apiClient.js";

export async function listExamPermits() {
  const response = await fetch(`${API_BASE_URL}/api/admin/exam-permits`, {
    method: "GET",
    credentials: "include",
  });

  if (!response.ok) {
    throw new ApiError(resolveErrorMessage(response, null, "Failed to load exam permits."), response.status);
  }

  return response.json();
}

/** Checks a permit's number and verification code at the exam room door. */
export async function verifyExamPermit(permitNumber, code) {
  const query = new URLSearchParams({ permitNumber, code: code ?? "" });
  const response = await fetch(`${API_BASE_URL}/api/admin/exam-permits/verify?${query}`, {
    method: "GET",
    credentials: "include",
  });

  const data = await response.json().catch(() => null);

  if (!response.ok) {
    throw new ApiError(resolveErrorMessage(response, data, "Could not check the permit."), response.status);
  }

  return data;
}

export async function releaseExamPermit(userId, invoiceNumber) {
  const response = await fetch(`${API_BASE_URL}/api/admin/exam-permits/${userId}/release`, {
    method: "POST",
    headers: { "Content-Type": "application/json" },
    credentials: "include",
    body: JSON.stringify({ invoiceNumber }),
  });

  const data = await response.json().catch(() => null);

  if (!response.ok) {
    const message = resolveErrorMessage(response, data, "Failed to release the exam permit. Please try again.");
    throw new ApiError(message, response.status);
  }

  return data;
}
