import { useEffect, useState } from "react";
import { getTwoStep, setTwoStep } from "../../api/authApi.js";
import { ApiError } from "../../api/apiClient.js";
import { useToast } from "../../context/ToastContext.jsx";
import Card from "./Card.jsx";

/** Turn the emailed sign-in code on or off for your own account. */
export default function TwoStepSettings() {
  const { showToast } = useToast();
  const [enabled, setEnabled] = useState(null);
  const [required, setRequired] = useState(false);
  const [password, setPassword] = useState("");
  const [isSaving, setIsSaving] = useState(false);
  const [errorMessage, setErrorMessage] = useState(null);

  useEffect(() => {
    let cancelled = false;
    getTwoStep()
      .then((data) => {
        if (cancelled) return;
        setEnabled(data.enabled);
        setRequired(data.required);
      })
      .catch(() => {});
    return () => {
      cancelled = true;
    };
  }, []);

  if (enabled === null) return null;

  if (required) {
    return (
      <Card>
        <h2>Two-step sign-in</h2>
        <p className="form-note">Required for applicant accounts: after your password, you enter a code sent to your email, unless you chose to remember the device. Changing your password forgets all remembered devices.</p>
      </Card>
    );
  }

  async function handleSubmit(event) {
    event.preventDefault();
    setIsSaving(true);
    setErrorMessage(null);
    try {
      const data = await setTwoStep(!enabled, password);
      setEnabled(data.enabled);
      setPassword("");
      showToast(data.enabled ? "Two-step sign-in is on." : "Two-step sign-in is off.");
    } catch (error) {
      setErrorMessage(error instanceof ApiError ? error.message : "Something went wrong. Please try again.");
    } finally {
      setIsSaving(false);
    }
  }

  return (
    <Card>
      <h2>Two-step sign-in</h2>
      <p className="form-note">
        {enabled
          ? "On: after your password, you enter a code sent to your email."
          : "Off: your password is enough. Turn it on to also require a code sent to your email."}
      </p>
      <form onSubmit={handleSubmit}>
        <div className="form-row">
          <label htmlFor="two-step-password">Current password</label>
          <input id="two-step-password" type="password" autoComplete="current-password" required value={password} onChange={(e) => setPassword(e.target.value)} />
        </div>
        {errorMessage && (
          <p className="form-error" role="alert">
            {errorMessage}
          </p>
        )}
        <button type="submit" className="btn btn-secondary" disabled={isSaving || !password}>
          {isSaving ? "Saving..." : enabled ? "Turn off" : "Turn on"}
        </button>
      </form>
    </Card>
  );
}
