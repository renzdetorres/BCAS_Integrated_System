import { API_BASE_URL, ApiError, resolveErrorMessage } from "./apiClient.js";
import { markSessionStart } from "../utils/sessionClock.js";

export async function getMySupportStaffProfile() {
  const response = await fetch(`${API_BASE_URL}/api/support-staff/settings`, {
    method: "GET",
    credentials: "include",
  });

  const data = await response.json().catch(() => null);

  if (!response.ok) {
    const message = resolveErrorMessage(response, data, "Failed to load your profile.");
    throw new ApiError(message, response.status);
  }

  return data;
}

export async function updateMySupportStaffProfile({ firstName, lastName, email, currentPassword, emailCode }) {
  const response = await fetch(`${API_BASE_URL}/api/support-staff/settings/profile`, {
    method: "PUT",
    headers: { "Content-Type": "application/json" },
    credentials: "include",
    body: JSON.stringify({ firstName, lastName, email, currentPassword, emailCode }),
  });

  const data = await response.json().catch(() => null);

  if (!response.ok) {
    const message = resolveErrorMessage(response, data, "Failed to save profile. Please try again.");
    throw new ApiError(message, response.status);
  }

  return data;
}

export async function changeMySupportStaffPassword({ currentPassword, newPassword }) {
  const response = await fetch(`${API_BASE_URL}/api/support-staff/settings/password`, {
    method: "PUT",
    headers: { "Content-Type": "application/json" },
    credentials: "include",
    body: JSON.stringify({ currentPassword, newPassword }),
  });

  if (response.status === 204) {
    markSessionStart();
    return;
  }

  const data = await response.json().catch(() => null);
  const message = resolveErrorMessage(response, data, "Failed to change password. Please try again.");
  throw new ApiError(message, response.status);
}
