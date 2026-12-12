import Icon from "./Icon.jsx";
import "./PasswordInput.css";

/**
 * A password box with a show/hide button. The form keeps `shown`, so it can reveal the password itself (for example
 * after suggesting one). Pass `className=""` where the page styles its own inputs. Other props go to the input.
 */
export default function PasswordInput({ shown, onToggle, className = "ui-input", ...inputProps }) {
  return (
    <div className="ui-password">
      <input {...inputProps} type={shown ? "text" : "password"} className={className || undefined} />
      <button type="button" className="ui-password-toggle" onClick={onToggle} aria-label={shown ? "Hide password" : "Show password"}>
        <Icon name={shown ? "eye-off" : "eye"} size={18} />
      </button>
    </div>
  );
}
