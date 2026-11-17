import { API_BASE_URL, ApiError, resolveErrorMessage } from "./apiClient.js";

export const STAFF_ROLES = ["Evaluator", "SupportStaff", "Accounting", "AcademicHead", "Admin"];
export const ALL_ROLES = ["Applicant", ...STAFF_ROLES];

// The department an Academic Head is assigned to - scopes every applicant
// they can see (see AcademicHeadScopeService). Lives in config/ because the
// applicant's admission form picks from the same list.
export { DEPARTMENT_OPTIONS } from "../config/departments.js";

export async function provisionStaff({ firstName, lastName, email, password, role, department }) {
  const response = await fetch(`${API_BASE_URL}/api/admin/staff`, {
    method: "POST",
    headers: { "Content-Type": "application/json" },
    // Required so the browser sends the HttpOnly auth cookie for the
    // server-side Admin role check.
    credentials: "include",
    body: JSON.stringify({ firstName, lastName, email, password, role, department: department || null }),
  });

  const data = await response.json().catch(() => null);

  if (!response.ok) {
    const message = resolveErrorMessage(response, data, "Failed to create staff account. Please try again.");
    throw new ApiError(message, response.status);
  }

  return data;
}

export async function listUsers() {
  const response = await fetch(`${API_BASE_URL}/api/admin/users`, {
    method: "GET",
    credentials: "include",
  });

  if (!response.ok) {
    throw new ApiError(resolveErrorMessage(response, null, "Failed to load accounts."), response.status);
  }

  return response.json();
}

export async function updateUser(userId, { firstName, lastName, email, role, department }) {
  const response = await fetch(`${API_BASE_URL}/api/admin/users/${userId}`, {
    method: "PUT",
    headers: { "Content-Type": "application/json" },
    credentials: "include",
    body: JSON.stringify({ firstName, lastName, email, role, department: department || null }),
  });

  const data = await response.json().catch(() => null);

  if (!response.ok) {
    const message = resolveErrorMessage(response, data, "Failed to update account. Please try again.");
    throw new ApiError(message, response.status);
  }

  return data;
}

/** Admin with full controls only: permanently deletes an account and its records. */
export async function deleteUser(userId) {
  const response = await fetch(`${API_BASE_URL}/api/admin/users/${userId}`, {
    method: "DELETE",
    credentials: "include",
  });

  if (!response.ok) {
    const data = await response.json().catch(() => null);
    throw new ApiError(resolveErrorMessage(response, data, "Failed to delete the account. Please try again."), response.status);
  }
}

export async function setUserActiveStatus(userId, isActive) {
  const response = await fetch(`${API_BASE_URL}/api/admin/users/${userId}/status`, {
    method: "PATCH",
    headers: { "Content-Type": "application/json" },
    credentials: "include",
    body: JSON.stringify({ isActive }),
  });

  const data = await response.json().catch(() => null);

  if (!response.ok) {
    const message = resolveErrorMessage(response, data, "Failed to update account status. Please try again.");
    throw new ApiError(message, response.status);
  }

  return data;
}

/** Super Admin only: grants or revokes Super Admin on an Admin account. */
export async function setUserSuperAdmin(userId, isSuperAdmin) {
  const response = await fetch(`${API_BASE_URL}/api/admin/users/${userId}/super-admin`, {
    method: "PATCH",
    headers: { "Content-Type": "application/json" },
    credentials: "include",
    body: JSON.stringify({ isSuperAdmin }),
  });

  const data = await response.json().catch(() => null);

  if (!response.ok) {
    throw new ApiError(resolveErrorMessage(response, data, "Failed to change full Admin controls."), response.status);
  }

  return data;
}
