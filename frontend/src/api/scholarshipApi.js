import { API_BASE_URL, ApiError, resolveErrorMessage } from "./apiClient.js";

export async function getAvailableScholarships() {
  const response = await fetch(`${API_BASE_URL}/api/scholarships`, {
    method: "GET",
    credentials: "include",
  });

  if (!response.ok) {
    throw new ApiError(resolveErrorMessage(response, null, "Failed to load scholarships."), response.status);
  }

  return response.json();
}

export async function getMyScholarshipApplications() {
  const response = await fetch(`${API_BASE_URL}/api/scholarship-applications`, {
    method: "GET",
    credentials: "include",
  });

  if (!response.ok) {
    throw new ApiError(resolveErrorMessage(response, null, "Failed to load applications."), response.status);
  }

  return response.json();
}

export async function submitScholarshipApplication(payload) {
  const response = await fetch(`${API_BASE_URL}/api/scholarship-applications`, {
    method: "POST",
    headers: { "Content-Type": "application/json" },
    credentials: "include",
    body: JSON.stringify(payload),
  });

  const data = await response.json().catch(() => null);

  if (!response.ok) {
    const message = resolveErrorMessage(response, data, "Failed to submit application. Please try again.");
    throw new ApiError(message, response.status);
  }

  return data;
}

// ---- Benefit table (scholarship types under each level) ------------------

async function benefitRequest(path, method, body, fallback) {
  const response = await fetch(`${API_BASE_URL}${path}`, {
    method,
    credentials: "include",
    headers: body ? { "Content-Type": "application/json" } : undefined,
    body: body ? JSON.stringify(body) : undefined,
  });
  const data = await response.json().catch(() => null);
  if (!response.ok) throw new ApiError(resolveErrorMessage(response, data, fallback), response.status);
  return data;
}

export const getBenefitTiers = () => benefitRequest("/api/scholarship-benefits", "GET", null, "Failed to load the benefit table.");

/** Adds a type (tierId null) or changes one. Resolves with the whole table, as does delete. */
export const saveBenefitTier = (tierId, tier) =>
  benefitRequest(`/api/admin/scholarship-benefits${tierId ? `/${tierId}` : ""}`, tierId ? "PUT" : "POST", tier, "Failed to save the scholarship type.");

export const deleteBenefitTier = (tierId) =>
  benefitRequest(`/api/admin/scholarship-benefits/${tierId}`, "DELETE", null, "Failed to remove the scholarship type.");
