import Icon from "./Icon.jsx";
import { checkPassword, passwordStrength } from "../../utils/passwordStrength.js";
import "./PasswordChecklist.css";

/**
 * How strong a new password is (a bar) and what it needs (a list), updating as the person types. The server also refuses common or simple
 * passwords; that is told in the message on submit, not as a line here.
 * `person` is { email, firstName, lastName, staff } where the form has them: a password built from the person's own
 * details is refused, and `staff` asks for the staff rule.
 */
export default function PasswordChecklist({ id, password, person }) {
  const { rules } = checkPassword(password, person);
  const started = password.length > 0;
  const { level, label, percent } = passwordStrength(password, person);

  return (
    <>
    <div className="password-strength" data-level={level}>
      <span className="password-strength-track" aria-hidden="true">
        <i style={{ transform: `translateX(${percent - 100}%)` }} />
      </span>
      <span className="password-strength-label" role="status">
        {label ? `Password strength: ${label}` : ""}
      </span>
    </div>
    <ul id={id} className="password-rules" aria-label="Password requirements">
      {rules.map((rule) => {
        const state = !started ? "" : rule.met ? " is-met" : " is-unmet";
        return (
          <li key={rule.id} className={`password-rule${state}`}>
            <span className="password-rule-mark" aria-hidden="true">
              {started && rule.met ? <Icon name="check" size={12} /> : null}
            </span>
            <span>
              {rule.label}
              {started ? <span className="visually-hidden">{rule.met ? ", done" : ", not done yet"}</span> : null}
            </span>
          </li>
        );
      })}
    </ul>
    </>
  );
}
