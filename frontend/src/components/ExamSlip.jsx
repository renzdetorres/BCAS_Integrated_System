import { useEffect, useState } from "react";
import { formatCalendarDate, formatPeso, formatTime } from "../utils/format.js";
import { permitQrText } from "../utils/permitQr.js";
import { useProtectedImage } from "../hooks/useProtectedImage.js";
import "./ExamSlip.css";

/**
 * The exam slip as a form: school header, then every field the registrar
 * prints on the paper slip. Used by the applicant's permit page and by the
 * admin's "View permit" dialog so both show the same document. The permit
 * number is a small reference in the header, not the headline.
 *
 * `released` false renders it as a preview: fee and invoice number are
 * filled in when the registrar releases the permit.
 *
 * `photoPath` is where the holder's 2x2 ID picture is served from. It is printed on the slip so whoever checks it at the
 * exam room can compare it with the person in front of them, and a verification code lets staff confirm the slip is genuine.
 */
export default function ExamSlip({ permit, released = true, photoPath = null }) {
  const photo = useProtectedImage(photoPath);
  const [qr, setQr] = useState(null);

  useEffect(() => {
    let cancelled = false;
    setQr(null);
    if (!permit.verificationCode) return undefined;
    // Downloaded only when there is a code to draw.
    import("qrcode")
      .then(({ default: QRCode }) => QRCode.toDataURL(permitQrText(permit.permitNumber, permit.verificationCode), { margin: 1, width: 240 }))
      .then((url) => !cancelled && setQr(url))
      .catch(() => {});
    return () => {
      cancelled = true;
    };
  }, [permit.permitNumber, permit.verificationCode]);
  // The scholarship exam has no fee, so its slip says so and has no invoice number.
  const isFree = permit.examType === "Scholarship Exam";
  const level = [permit.levelApplying, permit.program].filter(Boolean).join(" · ");
  const fields = [
    ["Type of exam", permit.examType],
    ["Name", permit.applicantName],
    ["Application no.", permit.applicationNumber],
    ["Control no.", permit.controlNumber],
    ["School last attended", permit.schoolLastAttended],
    ["Level applying for", level],
    ["Date", formatCalendarDate(permit.examDate)],
    ["Time", formatTime(permit.examTime)],
    ["Exam fee", isFree ? "Free" : permit.examFee ? formatPeso(permit.examFee) : released ? "" : "Set at release"],
    ...(isFree ? [] : [["Invoice (SI) no.", permit.invoiceNumber || (released ? "" : "Entered at release")]]),
    ["Verification code", permit.verificationCode || (released ? "" : "Printed at release")],
  ];

  return (
    <article className="exam-slip" aria-label="Exam slip">
      <header className="exam-slip-header">
        <div>
          <p className="exam-slip-school">Batangas College of Arts and Sciences, Inc.</p>
          <h3 className="exam-slip-title">Exam Slip</h3>
        </div>
        <div className="exam-slip-id">
          <p className="exam-slip-ref">
            <span>Permit no.</span>
            {permit.permitNumber}
          </p>
          {photoPath ? (
            <figure className="exam-slip-photo">
              {photo.state === "ready" ? (
                <img src={photo.url} alt={`Photo of ${permit.applicantName}`} />
              ) : (
                <figcaption>{photo.state === "loading" ? "Loading photo" : "No photo on file"}</figcaption>
              )}
            </figure>
          ) : null}
        </div>
      </header>
      <dl className="exam-slip-fields">
        {fields.map(([label, value]) => (
          <div key={label}>
            <dt>{label}</dt>
            <dd>{value || "—"}</dd>
          </div>
        ))}
      </dl>
      {qr && (
        <figure className="exam-slip-qr">
          <img src={qr} alt="QR code for staff to check this permit" width="120" height="120" />
          <figcaption>Staff scan this to check the permit</figcaption>
        </figure>
      )}
    </article>
  );
}
