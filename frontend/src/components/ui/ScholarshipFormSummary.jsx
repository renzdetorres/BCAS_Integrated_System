import { useEffect, useState } from "react";
import { getBenefitTiers } from "../../api/scholarshipApi.js";
import { DEPARTMENT_FOR_LEVEL } from "../../config/scholarshipForm.js";
import { bestTier, formatPoint } from "../../utils/scholarshipBenefits.js";
import { formatDateTime } from "../../utils/format.js";
import "./ScholarshipFormSummary.css";

function consentLabel(value) {
  if (value === true) return "Yes";
  if (value === false) return "No";
  return "—";
}

function describeFit(tiers, form, gradeAverage) {
  if (tiers.length === 0 || gradeAverage == null) return null;
  // College types also need the lowest subject grade, which older applications were not asked for.
  if (form.lowestGrade == null && tiers.some((t) => t.level === form.levelApplied && t.lowestGradeAllowed != null)) {
    return "Cannot tell: the lowest subject grade was not recorded";
  }
  const tier = bestTier(tiers, form.levelApplied, gradeAverage, form.lowestGrade);
  return tier ? `${tier.name}: ${tier.benefit}` : "No scholarship type";
}

/**
 * The answers an applicant gave on the scholarship application form, for staff
 * views. Applications filed before the form existed have no answers.
 */
export default function ScholarshipFormSummary({ form, gradeAverage = null }) {
  const [tiers, setTiers] = useState([]);

  useEffect(() => {
    let cancelled = false;
    getBenefitTiers()
      .then((data) => !cancelled && setTiers(data))
      .catch(() => {});
    return () => {
      cancelled = true;
    };
  }, []);

  if (!form || !form.levelApplied) {
    return <p className="sfs-empty">No application form answers were recorded for this application.</p>;
  }

  const rows = [
    ["Applicant", form.applicantFullName],
    ["Level applied", `${form.levelApplied} (${DEPARTMENT_FOR_LEVEL[form.levelApplied] ?? "—"})`],
    ["School last attended", form.schoolLastAttended],
    ["General average", gradeAverage != null ? `${gradeAverage}%` : null],
    ...(form.gradePeriod ? [["Average is from", form.gradePeriod]] : []),
    ...(form.lowestGrade != null ? [["Lowest subject grade", formatPoint(form.lowestGrade)]] : []),
    ["Grades fit", describeFit(tiers, form, gradeAverage)],
    ["Guardian relationship", form.guardianRole],
    ["Parent / guardian", form.guardianName],
    ["Contact number", form.guardianContact],
    ["Email", form.guardianEmail],
    ["Agreed to consent terms", consentLabel(form.consentTerms)],
    ["Consent to participation", consentLabel(form.consentParticipation)],
    ["Certified information / data privacy", consentLabel(form.consentCertification)],
    ["Consent recorded", form.consentedAt ? formatDateTime(form.consentedAt) : "—"],
  ];

  return (
    <dl className="sfs-list">
      {rows.map(([label, value]) => (
        <div key={label}>
          <dt>{label}</dt>
          <dd>{value || "—"}</dd>
        </div>
      ))}
    </dl>
  );
}
