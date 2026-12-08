import { API_BASE_URL, ApiError, extractErrorMessage } from "./apiClient.js";

export { ApiError } from "./apiClient.js";

export async function registerApplicant({ firstName, lastName, email, password }) {
  const response = await fetch(`${API_BASE_URL}/api/auth/register`, {
    method: "POST",
    headers: { "Content-Type": "application/json" },
    body: JSON.stringify({ firstName, lastName, email, password }),
  });

  const data = await response.json().catch(() => null);

  if (!response.ok) {
    const message = extractErrorMessage(data) ?? "Registration failed. Please try again.";
    throw new ApiError(message, response.status);
  }

  return data;
}

export async function loginUser({ email, password }) {
  let response;
  try {
    response = await fetch(`${API_BASE_URL}/api/auth/login`, {
      method: "POST",
      headers: { "Content-Type": "application/json" },
      // Required so the browser stores/sends the HttpOnly auth cookie the API sets.
      credentials: "include",
      body: JSON.stringify({ email, password }),
    });
  } catch {
    // fetch only rejects when no response arrived at all: the API isn't
    // running, isn't at this address, or the browser blocked the call.
    throw new ApiError(
      `Can't reach the server at ${API_BASE_URL}. Check that the API is running, then try again.`,
      0
    );
  }

  const data = await response.json().catch(() => null);

  if (!response.ok) {
    // A 5xx has no message of its own to show: say it's the server, not the
    // credentials, and where to look.
    const fallback =
      response.status >= 500
        ? `The server hit an error (HTTP ${response.status}). Your email and password were not the problem - check the API console for the cause.`
        : "Login failed. Please try again.";
    const message = extractErrorMessage(data) ?? fallback;
    throw new ApiError(message, response.status);
  }

  return data;
}

/**
 * Always resolves - the API returns 204 whether or not the email matches an
 * account, so the UI can show the same "check your email" message either
 * way (no way to tell from here whether a real account got the email).
 */
export async function forgotPassword(email) {
  const response = await fetch(`${API_BASE_URL}/api/auth/forgot-password`, {
    method: "POST",
    headers: { "Content-Type": "application/json" },
    body: JSON.stringify({ email }),
  });

  if (!response.ok) {
    throw new ApiError("Something went wrong. Please try again.", response.status);
  }
}

export async function resetPassword({ token, newPassword }) {
  const response = await fetch(`${API_BASE_URL}/api/auth/reset-password`, {
    method: "POST",
    headers: { "Content-Type": "application/json" },
    body: JSON.stringify({ token, newPassword }),
  });

  if (!response.ok) {
    const data = await response.json().catch(() => null);
    const message = extractErrorMessage(data) ?? "Failed to reset your password. Please try again.";
    throw new ApiError(message, response.status);
  }
}

/** The second sign-in step: the emailed code. Resolves with the signed-in user. */
export async function verifySignInCode(challengeId, code, rememberDevice = false) {
  const response = await fetch(`${API_BASE_URL}/api/auth/login/verify`, {
    method: "POST",
    headers: { "Content-Type": "application/json" },
    credentials: "include",
    body: JSON.stringify({ challengeId, code, rememberDevice }),
  });
  const data = await response.json().catch(() => null);
  if (!response.ok) throw new ApiError(extractErrorMessage(data) ?? "The code was not accepted.", response.status);
  return data;
}

async function twoStepRequest(method, body) {
  const response = await fetch(`${API_BASE_URL}/api/auth/two-step`, {
    method,
    credentials: "include",
    headers: body ? { "Content-Type": "application/json" } : undefined,
    body: body ? JSON.stringify(body) : undefined,
  });
  const data = await response.json().catch(() => null);
  if (!response.ok) throw new ApiError(extractErrorMessage(data) ?? "Two-step sign-in could not be changed.", response.status);
  return data;
}

export const getTwoStep = () => twoStepRequest("GET");
export const setTwoStep = (enabled, currentPassword) => twoStepRequest("PUT", { enabled, currentPassword });

export async function logoutUser() {
  const response = await fetch(`${API_BASE_URL}/api/auth/logout`, {
    method: "POST",
    // Required so the browser sends the HttpOnly auth cookie for the API to clear.
    credentials: "include",
  });

  if (!response.ok) {
    throw new ApiError("Logout failed. Please try again.", response.status);
  }
}

/**
 * Checks the current session against the auth cookie.
 * Returns the signed-in user's profile, or null when unauthenticated.
 */
export async function getSession() {
  const response = await fetch(`${API_BASE_URL}/api/auth/me`, {
    method: "GET",
    credentials: "include",
  });

  if (response.status === 401) {
    return null;
  }

  if (!response.ok) {
    throw new ApiError("Failed to check session.", response.status);
  }

  return response.json();
}
