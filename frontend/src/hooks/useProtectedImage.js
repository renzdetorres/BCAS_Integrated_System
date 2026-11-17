import { useEffect, useState } from "react";
import { API_BASE_URL } from "../api/apiClient.js";

/**
 * Loads an image that sits behind the sign-in (a permit holder's ID picture) with the session cookie and hands back a local
 * URL for an <img>. state is "loading", "ready" or "missing" (nothing on file, or it could not be loaded).
 */
export function useProtectedImage(path) {
  const [result, setResult] = useState({ url: null, state: path ? "loading" : "missing" });

  useEffect(() => {
    if (!path) {
      setResult({ url: null, state: "missing" });
      return undefined;
    }

    let cancelled = false;
    let objectUrl = null;
    setResult({ url: null, state: "loading" });

    fetch(`${API_BASE_URL}${path}`, { credentials: "include" })
      .then((response) => (response.ok ? response.blob() : Promise.reject(new Error("no image"))))
      .then((blob) => {
        if (cancelled) return;
        objectUrl = URL.createObjectURL(blob);
        setResult({ url: objectUrl, state: "ready" });
      })
      .catch(() => {
        if (!cancelled) setResult({ url: null, state: "missing" });
      });

    return () => {
      cancelled = true;
      if (objectUrl) URL.revokeObjectURL(objectUrl);
    };
  }, [path]);

  return result;
}
