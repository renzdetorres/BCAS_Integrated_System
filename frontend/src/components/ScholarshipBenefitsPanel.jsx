import { useEffect, useState } from "react";
import { ApiError } from "../api/apiClient.js";
import { deleteBenefitTier, getBenefitTiers, saveBenefitTier } from "../api/scholarshipApi.js";
import { useToast } from "../context/ToastContext.jsx";
import { BENEFIT_LEVELS, COLLEGE_LEVEL } from "../utils/scholarshipBenefits.js";
import ScholarshipBenefitTable from "./ScholarshipBenefitTable.jsx";
import Card from "./ui/Card.jsx";
import ConfirmDialog from "./ui/ConfirmDialog.jsx";
import Modal from "./ui/Modal.jsx";

const blank = (level) => ({ level, name: "", benefit: "", tuitionPercent: "", minAverage: "", gradePoint: "", lowestGradeAllowed: "", conditions: "" });
const numberOrNull = (value) => (value === "" || value == null ? null : Number(value));
const messageOf = (error, fallback) => (error instanceof ApiError ? error.message : fallback);

function TierModal({ tier, onClose, onSaved }) {
  const [form, setForm] = useState(() => Object.fromEntries(Object.entries(tier).map(([key, value]) => [key, value ?? ""])));
  const [isSaving, setIsSaving] = useState(false);
  const [errorMessage, setErrorMessage] = useState(null);
  const college = form.level === COLLEGE_LEVEL;

  const set = (key) => (event) => setForm((current) => ({ ...current, [key]: event.target.value }));

  async function handleSubmit(event) {
    event.preventDefault();
    setIsSaving(true);
    setErrorMessage(null);
    try {
      const table = await saveBenefitTier(tier.tierId, {
        level: form.level,
        name: form.name.trim(),
        benefit: form.benefit.trim(),
        tuitionPercent: numberOrNull(form.tuitionPercent),
        minAverage: numberOrNull(form.minAverage),
        gradePoint: college ? numberOrNull(form.gradePoint) : null,
        lowestGradeAllowed: college ? numberOrNull(form.lowestGradeAllowed) : null,
        conditions: form.conditions.trim() || null,
      });
      onSaved(table);
    } catch (error) {
      setErrorMessage(messageOf(error, "Failed to save the scholarship type."));
      setIsSaving(false);
    }
  }

  const input = (key, label, props) => (
    <div className="form-row">
      <label htmlFor={`tier-${key}`}>{label}</label>
      <input id={`tier-${key}`} value={form[key]} onChange={set(key)} {...props} />
    </div>
  );

  return (
    <Modal
      open
      onClose={onClose}
      busy={isSaving}
      title={tier.tierId ? "Edit scholarship type" : "Add scholarship type"}
      subtitle={form.level}
      footer={
        <>
          <button type="button" className="btn btn-secondary" onClick={onClose} disabled={isSaving}>
            Cancel
          </button>
          <button type="submit" form="tier-form" className="btn btn-primary" disabled={isSaving}>
            {isSaving ? "Saving..." : "Save"}
          </button>
        </>
      }
    >
      <form id="tier-form" onSubmit={handleSubmit}>
        {errorMessage && (
          <p className="form-error" role="alert">
            {errorMessage}
          </p>
        )}
        {input("name", "Scholarship type", { required: true, maxLength: 100 })}
        {input("benefit", "Benefit (what the scholar gets)", { required: true, maxLength: 300 })}
        <div className="form-grid">
          {input("tuitionPercent", "Tuition discount (%)", { type: "number", min: 0, max: 100, step: 1, required: true })}
          {input("minAverage", "Lowest general average (%)", { type: "number", min: 0, max: 100, step: 0.01, required: true })}
          {college && input("gradePoint", "Same average on the 1.00 scale (optional)", { type: "number", min: 1, max: 5, step: 0.01 })}
          {college && input("lowestGradeAllowed", "Lowest subject grade allowed (optional)", { type: "number", min: 1, max: 5, step: 0.01 })}
        </div>
        {input("conditions", "Other conditions (optional)", { maxLength: 500 })}
      </form>
    </Modal>
  );
}

/** The Admin's benefit table: pick a level, then add, change or remove its scholarship types. */
export default function ScholarshipBenefitsPanel() {
  const { showToast } = useToast();
  const [tiers, setTiers] = useState([]);
  const [level, setLevel] = useState(BENEFIT_LEVELS[0]);
  const [editing, setEditing] = useState(null);
  const [removing, setRemoving] = useState(null);
  const [isRemoving, setIsRemoving] = useState(false);
  const [errorMessage, setErrorMessage] = useState(null);

  useEffect(() => {
    let cancelled = false;
    getBenefitTiers()
      .then((data) => !cancelled && setTiers(data))
      .catch((error) => !cancelled && setErrorMessage(messageOf(error, "Failed to load the benefit table.")));
    return () => {
      cancelled = true;
    };
  }, []);

  async function remove() {
    setIsRemoving(true);
    setErrorMessage(null);
    try {
      setTiers(await deleteBenefitTier(removing.tierId));
      showToast(`${removing.name} removed from ${removing.level}.`);
    } catch (error) {
      setErrorMessage(messageOf(error, "Failed to remove the scholarship type."));
    } finally {
      setIsRemoving(false);
      setRemoving(null);
    }
  }

  return (
    <Card>
      <h2>Benefit table</h2>
      <p className="form-note">
        The scholarship types of each level and the grades they need. Applicants see this table on the application form, and an applicant's grades
        are matched to the highest type they meet. Ranking still decides who is granted.
      </p>
      {errorMessage && (
        <p className="form-error" role="alert">
          {errorMessage}
        </p>
      )}
      <div className="benefit-level-tabs" role="group" aria-label="Level">
        {BENEFIT_LEVELS.map((name) => (
          <button key={name} type="button" className={`btn ${name === level ? "btn-primary" : "btn-secondary"}`} aria-pressed={name === level} onClick={() => setLevel(name)}>
            {name}
          </button>
        ))}
      </div>
      <ScholarshipBenefitTable
        tiers={tiers}
        level={level}
        actions={(tier) => (
          <div className="benefit-level-tabs">
            <button type="button" className="btn btn-secondary btn-sm" onClick={() => setEditing(tier)} aria-label={`Edit ${tier.name}`}>
              Edit
            </button>
            <button type="button" className="btn btn-secondary btn-sm" onClick={() => setRemoving(tier)} aria-label={`Remove ${tier.name}`}>
              Remove
            </button>
          </div>
        )}
      />
      <p>
        <button type="button" className="btn btn-secondary" onClick={() => setEditing(blank(level))}>
          Add type to {level}
        </button>
      </p>

      {editing && (
        <TierModal
          tier={editing}
          onClose={() => setEditing(null)}
          onSaved={(table) => {
            setTiers(table);
            setEditing(null);
            showToast("Benefit table saved.");
          }}
        />
      )}
      <ConfirmDialog
        open={Boolean(removing)}
        title="Remove this scholarship type?"
        message={removing ? `"${removing.name}" will be removed from ${removing.level}. Applications already filed are not changed.` : ""}
        confirmLabel="Remove"
        isSubmitting={isRemoving}
        onConfirm={remove}
        onCancel={() => setRemoving(null)}
      />
    </Card>
  );
}
