import { API_BASE_URL, ApiError, resolveErrorMessage } from "./apiClient.js";

export async function getScholarshipSlots() {
  const response = await fetch(`${API_BASE_URL}/api/evaluator/scholarship-slots`, {
    method: "GET",
    credentials: "include",
  });

  if (!response.ok) {
    throw new ApiError(resolveErrorMessage(response, null, "Failed to load scholarship slots."), response.status);
  }

  return response.json();
}

export async function getScholarshipLevels() {
  const response = await fetch(`${API_BASE_URL}/api/evaluator/scholarship-slots/levels`, { method: "GET", credentials: "include" });
  const data = await response.json().catch(() => null);
  if (!response.ok) throw new ApiError(resolveErrorMessage(response, data, "Failed to load the level limits."), response.status);
  return data;
}

/** Admin only. totalSlots null removes the limit. */
export async function setScholarshipLevelLimit(level, totalSlots) {
  const response = await fetch(`${API_BASE_URL}/api/evaluator/scholarship-slots/levels`, {
    method: "PUT",
    credentials: "include",
    headers: { "Content-Type": "application/json" },
    body: JSON.stringify({ level, totalSlots }),
  });
  const data = await response.json().catch(() => null);
  if (!response.ok) throw new ApiError(resolveErrorMessage(response, data, "Failed to save the limit."), response.status);
  return data;
}
