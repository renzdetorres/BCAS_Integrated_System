import { useEffect, useState } from "react";
import { Link } from "react-router-dom";
import { API_BASE_URL } from "../api/apiClient.js";
import "./RoleHighlights.css";

/** The counts that need this person's attention. The dashboard works without it, so a failure shows nothing. */
export default function RoleHighlights() {
  const [items, setItems] = useState([]);

  useEffect(() => {
    let cancelled = false;
    fetch(`${API_BASE_URL}/api/staff/highlights`, { credentials: "include" })
      .then((response) => (response.ok ? response.json() : []))
      .then((data) => !cancelled && setItems(Array.isArray(data) ? data : []))
      .catch(() => {});
    return () => {
      cancelled = true;
    };
  }, []);

  if (items.length === 0) return null;

  return (
    <section className="role-highlights" aria-label="Needs attention">
      <h2>Needs attention</h2>
      <ul>
        {items.map((item) => (
          <li key={item.label}>
            <Link to={item.link}>
              <strong>{item.value}</strong>
              <span>{item.label}</span>
            </Link>
          </li>
        ))}
      </ul>
    </section>
  );
}
