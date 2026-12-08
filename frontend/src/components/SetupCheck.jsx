import { useEffect, useState } from "react";
import { API_BASE_URL } from "../api/apiClient.js";
import Card from "./ui/Card.jsx";

/** Lists host settings that are missing. Shows nothing until the answer arrives. */
export default function SetupCheck() {
  const [problems, setProblems] = useState(null);

  useEffect(() => {
    let cancelled = false;
    fetch(`${API_BASE_URL}/api/admin/setup-check`, { credentials: "include" })
      .then((response) => (response.ok ? response.json() : null))
      .then((data) => !cancelled && Array.isArray(data) && setProblems(data))
      .catch(() => {});
    return () => {
      cancelled = true;
    };
  }, []);

  if (!problems) return null;

  return (
    <Card>
      <h2>Setup check</h2>
      {problems.length === 0 ? (
        <p className="form-note">All required host settings are in place.</p>
      ) : (
        <ul role="alert">
          {problems.map((problem) => (
            <li key={problem}>{problem}</li>
          ))}
        </ul>
      )}
    </Card>
  );
}
