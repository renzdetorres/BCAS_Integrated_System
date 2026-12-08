// What the QR code on an exam permit holds, written and read in one place.

const PREFIX = "BCAS-PERMIT";

export const permitQrText = (permitNumber, code) => `${PREFIX}|${permitNumber}|${code}`;

/** The permit number and code from scanned text (or text typed by a handheld scanner); null if it is something else. */
export function parsePermitQr(text) {
  const parts = String(text ?? "").trim().split("|");
  return parts.length === 3 && parts[0] === PREFIX && parts[1] && parts[2] ? { permitNumber: parts[1], code: parts[2] } : null;
}
