import TwoStepSettings from "../components/ui/TwoStepSettings.jsx";
import { useEffect, useState } from "react";
import {
  changeMyAcademicHeadPassword,
  getMyAcademicHeadProfile,
  updateMyAcademicHeadProfile,
} from "../api/academicHeadSettingsApi.js";
import { ApiError } from "../api/apiClient.js";
import AppLayout from "../components/layout/AppLayout.jsx";
import Card from "../components/ui/Card.jsx";
import SettingsSearch from "../components/ui/SettingsSearch.jsx";
import { ACADEMIC_HEAD_DEPARTMENT_ENTRY, STAFF_ACCOUNT_ENTRIES } from "../config/settingsSearchEntries.js";
import "./AcademicHeadSettingsPage.css";
import Skeleton from "../components/ui/Skeleton.jsx";
import PasswordChecklist from "../components/ui/PasswordChecklist.jsx";
import { checkPassword } from "../utils/passwordStrength.js";
import { useSession } from "../context/SessionContext.jsx";

const initialPasswordForm = { currentPassword: "", newPassword: "", confirmNewPassword: "" };

function toForm(profile) {
  return {
    firstName: profile.firstName,
    lastName: profile.lastName,
    email: profile.email,
    // The address on file: changing the email asks for the current password (see handleSubmit).
    savedEmail: profile.email,
  };
}

export default function AcademicHeadSettingsPage() {
  const { session } = useSession();
  const [form, setForm] = useState({ firstName: "", lastName: "", email: "", savedEmail: "" });
  const [emailPassword, setEmailPassword] = useState("");
  // Shown once the server has sent a code to the new address.
  const [emailCode, setEmailCode] = useState("");
  const [codeAsked, setCodeAsked] = useState(false);
  const [department, setDepartment] = useState(null);
  const [isLoading, setIsLoading] = useState(true);
  const [isSubmitting, setIsSubmitting] = useState(false);
  const [errorMessage, setErrorMessage] = useState(null);
  const [savedMessage, setSavedMessage] = useState(null);

  const [passwordForm, setPasswordForm] = useState(initialPasswordForm);
  const [isChangingPassword, setIsChangingPassword] = useState(false);
  const [passwordError, setPasswordError] = useState(null);
  const [passwordSaved, setPasswordSaved] = useState(null);

  useEffect(() => {
    let cancelled = false;

    getMyAcademicHeadProfile()
      .then((profile) => {
        if (!cancelled) {
          setForm(toForm(profile));
          setDepartment(profile.department ?? null);
        }
      })
      .catch((error) => {
        if (!cancelled) {
          setErrorMessage(error instanceof ApiError ? error.message : "Failed to load profile.");
        }
      })
      .finally(() => {
        if (!cancelled) setIsLoading(false);
      });

    return () => {
      cancelled = true;
    };
  }, []);

  function handleChange(event) {
    const { name, value } = event.target;
    setForm((prev) => ({ ...prev, [name]: value }));
  }

  const emailChanged = form.email.trim().toLowerCase() !== form.savedEmail.trim().toLowerCase();

  async function handleSubmit(event) {
    event.preventDefault();
    setErrorMessage(null);
    setSavedMessage(null);
    setIsSubmitting(true);

    try {
      const saved = await updateMyAcademicHeadProfile({
        firstName: form.firstName.trim(),
        lastName: form.lastName.trim(),
        email: form.email.trim(),
        currentPassword: emailChanged ? emailPassword : undefined,
        emailCode: emailChanged && emailCode.trim() ? emailCode.trim() : undefined,
      });
      setEmailPassword("");
      setEmailCode("");
      setCodeAsked(false);
      setForm(toForm(saved));
      setSavedMessage("Profile saved.");
    } catch (error) {
      if (error instanceof ApiError && error.status === 428) setCodeAsked(true);
      setErrorMessage(error instanceof ApiError ? error.message : "Something went wrong. Please try again.");
    } finally {
      setIsSubmitting(false);
    }
  }

  function handlePasswordChange(event) {
    const { name, value } = event.target;
    setPasswordForm((prev) => ({ ...prev, [name]: value }));
  }

  async function handlePasswordSubmit(event) {
    event.preventDefault();
    setPasswordError(null);
    setPasswordSaved(null);

    if (passwordForm.newPassword !== passwordForm.confirmNewPassword) {
      setPasswordError("New passwords do not match.");
      return;
    }
    const strength = checkPassword(passwordForm.newPassword, { email: session?.email });
    if (strength.problem) {
      setPasswordError(strength.problem);
      return;
    }

    setIsChangingPassword(true);
    try {
      await changeMyAcademicHeadPassword({
        currentPassword: passwordForm.currentPassword,
        newPassword: passwordForm.newPassword,
      });
      setPasswordForm(initialPasswordForm);
      setPasswordSaved("Password changed.");
    } catch (error) {
      setPasswordError(error instanceof ApiError ? error.message : "Something went wrong. Please try again.");
    } finally {
      setIsChangingPassword(false);
    }
  }

  if (isLoading) {
    return (
      <AppLayout title="Settings">
        <Card><Skeleton variant="form" /></Card>
      </AppLayout>
    );
  }

  return (
    <AppLayout title="Settings">
        <SettingsSearch entries={[...STAFF_ACCOUNT_ENTRIES, ACADEMIC_HEAD_DEPARTMENT_ENTRY]} />

        <Card id="settings-profile" className="ah-settings-card">
          <h2>Profile</h2>
          <p className="ah-settings-subtitle">You can update your name and email at any time.</p>
          <p id="settings-department" className="ah-settings-department">
            Assigned department: <strong>{department ?? "Not assigned yet"}</strong>
            <span>Only an Admin-Registrar can change this, in Manage Accounts.</span>
          </p>

          {savedMessage && (
            <p className="form-success" role="status">
              {savedMessage}
            </p>
          )}
          {errorMessage && (
            <p className="form-error" role="alert">
              {errorMessage}
            </p>
          )}

          <form onSubmit={handleSubmit} noValidate>
            <div className="form-row-group">
              <div className="form-row">
                <label htmlFor="firstName">First name</label>
                <input placeholder="e.g. Juan"
                  id="firstName"
                  name="firstName"
                  type="text"
                  required
                  value={form.firstName}
                  onChange={handleChange}
                />
              </div>
              <div className="form-row">
                <label htmlFor="lastName">Last name</label>
                <input placeholder="e.g. Dela Cruz"
                  id="lastName"
                  name="lastName"
                  type="text"
                  required
                  value={form.lastName}
                  onChange={handleChange}
                />
              </div>
            </div>

            <div className="form-row">
              <label htmlFor="email">Email</label>
              <input placeholder="Enter your email address" id="email" name="email" type="email" required value={form.email} onChange={handleChange} />
            </div>

            {emailChanged && codeAsked && (
              <div className="form-row">
                <label htmlFor="emailCode">Code sent to your new email</label>
                <input id="emailCode" inputMode="numeric" autoComplete="one-time-code" maxLength={6} value={emailCode} onChange={(e) => setEmailCode(e.target.value.replace(/\D/g, ""))} />
              </div>
            )}
            {emailChanged && (
              <div className="form-row">
                <label htmlFor="emailCurrentPassword">Current password (needed to change your email)</label>
                <input
                  placeholder="Enter your current password"
                  id="emailCurrentPassword"
                  name="emailCurrentPassword"
                  type="password"
                  autoComplete="current-password"
                  required
                  value={emailPassword}
                  onChange={(event) => setEmailPassword(event.target.value)}
                />
              </div>
            )}

            <button type="submit" disabled={isSubmitting} aria-busy={isSubmitting}>
              {isSubmitting ? "Saving..." : "Save Profile"}
            </button>
          </form>
        </Card>

        <Card id="settings-password" className="ah-settings-card">
          <h2>Change Password</h2>
          <p className="ah-settings-subtitle">Enter your current password and choose a new one.</p>

          {passwordSaved && (
            <p className="form-success" role="status">
              {passwordSaved}
            </p>
          )}
          {passwordError && (
            <p className="form-error" role="alert">
              {passwordError}
            </p>
          )}

          <form onSubmit={handlePasswordSubmit} noValidate>
            <div className="form-row">
              <label htmlFor="currentPassword">Current password</label>
              <input placeholder="Enter your current password"
                id="currentPassword"
                name="currentPassword"
                type="password"
                autoComplete="current-password"
                required
                value={passwordForm.currentPassword}
                onChange={handlePasswordChange}
              />
            </div>

            <div className="form-row">
              <label htmlFor="newPassword">New password</label>
              <input placeholder="At least 8 characters"
                id="newPassword"
                name="newPassword"
                type="password"
                autoComplete="new-password"
                minLength={8}
                required
                value={passwordForm.newPassword}
                onChange={handlePasswordChange}
                aria-describedby="new-password-rules"
              />
              <PasswordChecklist id="new-password-rules" password={passwordForm.newPassword} person={{ email: session?.email }} />
            </div>

            <div className="form-row">
              <label htmlFor="confirmNewPassword">Confirm new password</label>
              <input placeholder="Re-enter your new password"
                id="confirmNewPassword"
                name="confirmNewPassword"
                type="password"
                autoComplete="new-password"
                minLength={8}
                required
                value={passwordForm.confirmNewPassword}
                onChange={handlePasswordChange}
              />
            </div>

            <button type="submit" disabled={isChangingPassword} aria-busy={isChangingPassword}>
              {isChangingPassword ? "Changing password..." : "Change Password"}
            </button>
          </form>
        </Card>
      <TwoStepSettings />
    </AppLayout>
  );
}
