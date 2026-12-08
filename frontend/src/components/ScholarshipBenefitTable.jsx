import { COLLEGE_LEVEL, formatPoint, tiersForLevel } from "../utils/scholarshipBenefits.js";
import "./ScholarshipBenefitTable.css";

/** The scholarship types of one level. The row the applicant's grades fit is marked. */
export default function ScholarshipBenefitTable({ tiers, level, fitId = null, actions = null }) {
  const rows = tiersForLevel(tiers, level);
  const college = level === COLLEGE_LEVEL;

  if (rows.length === 0) return <p className="form-note">No scholarship types are listed for this level yet.</p>;

  return (
    <div className="benefit-table-wrap">
      <table className="benefit-table">
        <thead>
          <tr>
            <th scope="col">Scholarship type</th>
            <th scope="col">Benefit</th>
            <th scope="col">Tuition</th>
            <th scope="col">General average</th>
            {college && <th scope="col">Lowest grade allowed</th>}
            {actions && <th scope="col">Action</th>}
          </tr>
        </thead>
        <tbody>
          {rows.map((tier) => (
            <tr key={tier.tierId} aria-current={tier.tierId === fitId ? "true" : undefined}>
              <td>
                <strong>{tier.name}</strong>
                {tier.tierId === fitId && <span className="benefit-fit-tag">Your grades fit this</span>}
                {tier.conditions && <div className="form-note">{tier.conditions}</div>}
              </td>
              <td>{tier.benefit}</td>
              <td>{tier.tuitionPercent}%</td>
              <td>
                At least {tier.minAverage}%{college && tier.gradePoint != null ? ` (${formatPoint(tier.gradePoint)})` : ""}
              </td>
              {college && <td>{tier.lowestGradeAllowed == null ? "No limit" : formatPoint(tier.lowestGradeAllowed)}</td>}
              {actions && <td>{actions(tier)}</td>}
            </tr>
          ))}
        </tbody>
      </table>
    </div>
  );
}
