import { useEffect, useState } from "react";
import PasswordChecklist from "./PasswordChecklist.jsx";
import PasswordInput from "./PasswordInput.jsx";
import PasswordSuggest from "./PasswordSuggest.jsx";

/**
 * The three boxes of a "Change Password" form (current, new, confirm), each with show/hide, plus "Suggest a strong
 * password" and the rule checklist. The page owns the values and the submit button.
 *
 * `form` is { currentPassword, newPassword, confirmNewPassword }; `setForm` is its state setter. Staff and Admin
 * settings pass `staff` for their stricter rule.
 */
export default function PasswordFields({ form, setForm, email, staff = false }) {
  const [shown, setShown] = useState({});
  const person = { email, staff };
  const isEmpty = !form.currentPassword && !form.newPassword && !form.confirmNewPassword;

  // A saved form is cleared by the page: hide the boxes again so the next password is not typed in the open.
  useEffect(() => {
    if (isEmpty) setShown({});
  }, [isEmpty]);

  const boxProps = (name) => ({
    id: name,
    name,
    className: "",
    required: true,
    value: form[name],
    onChange: (event) => setForm((prev) => ({ ...prev, [name]: event.target.value })),
    shown: Boolean(shown[name]),
    onToggle: () => setShown((prev) => ({ ...prev, [name]: !prev[name] })),
  });

  return (
    <>
      <div className="form-row">
        <label htmlFor="currentPassword">Current password</label>
        <PasswordInput {...boxProps("currentPassword")} placeholder="Current password" autoComplete="current-password" />
      </div>

      <div className="form-row">
        <label htmlFor="newPassword">New password</label>
        <PasswordInput
          {...boxProps("newPassword")}
          placeholder="8 or more"
          autoComplete="new-password"
          minLength={8}
          aria-describedby="new-password-rules"
        />
        <PasswordSuggest
          inputId="newPassword"
          person={person}
          password={form.newPassword}
          onSuggest={(suggestion) => {
            setForm((prev) => ({ ...prev, newPassword: suggestion, confirmNewPassword: suggestion }));
            setShown((prev) => ({ ...prev, newPassword: true, confirmNewPassword: true }));
          }}
        />
        <PasswordChecklist id="new-password-rules" password={form.newPassword} person={person} />
      </div>

      <div className="form-row">
        <label htmlFor="confirmNewPassword">Confirm new password</label>
        <PasswordInput {...boxProps("confirmNewPassword")} placeholder="Type it again" autoComplete="new-password" minLength={8} />
      </div>
    </>
  );
}
