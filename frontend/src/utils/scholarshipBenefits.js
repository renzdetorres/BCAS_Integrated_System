// The one place that decides which scholarship type a set of grades fits.

export const BENEFIT_LEVELS = ["Grade 7", "Grade 11", "First Year College"];
export const COLLEGE_LEVEL = "First Year College";

const isNumber = (value) => value !== null && value !== undefined && value !== "" && Number.isFinite(Number(value));

/** The types of one level, the best (highest average) first. */
export function tiersForLevel(tiers, level) {
  return tiers.filter((tier) => tier.level === level).sort((a, b) => b.minAverage - a.minAverage);
}

/**
 * The best type whose requirements the grades meet, or null. The average is in percent (higher is better); the lowest
 * subject grade is on the college 1.00 scale (lower is better) and only matters for types that set a limit.
 */
export function bestTier(tiers, level, average, lowestGrade) {
  if (!isNumber(average)) return null;
  return (
    tiersForLevel(tiers, level).find(
      (tier) =>
        Number(average) >= tier.minAverage &&
        (tier.lowestGradeAllowed == null || (isNumber(lowestGrade) && Number(lowestGrade) <= tier.lowestGradeAllowed))
    ) ?? null
  );
}

export const formatPoint = (value) => (value == null ? "" : Number(value).toFixed(2));
