import { useEffect, useRef, useState } from "react";
import Modal from "./Modal.jsx";
import "./SignatureField.css";

const WIDTH = 600;
const HEIGHT = 200;

/** The pop-up drawing area: sign with a finger, pen or mouse. */
function SignaturePad({ title, onClose, onSave }) {
  const canvasRef = useRef(null);
  const drawing = useRef(false);
  const [hasInk, setHasInk] = useState(false);

  useEffect(() => {
    const context = canvasRef.current.getContext("2d");
    context.lineWidth = 3;
    context.lineCap = "round";
    context.lineJoin = "round";
    context.strokeStyle = "#111827";
  }, []);

  // The canvas is shown smaller on a phone, so pointer positions are scaled back to its own size.
  function point(event) {
    const box = canvasRef.current.getBoundingClientRect();
    return [((event.clientX - box.left) * WIDTH) / box.width, ((event.clientY - box.top) * HEIGHT) / box.height];
  }

  function start(event) {
    event.preventDefault();
    canvasRef.current.setPointerCapture(event.pointerId);
    drawing.current = true;
    const context = canvasRef.current.getContext("2d");
    const [x, y] = point(event);
    context.beginPath();
    context.moveTo(x, y);
  }

  function move(event) {
    if (!drawing.current) return;
    const context = canvasRef.current.getContext("2d");
    context.lineTo(...point(event));
    context.stroke();
    setHasInk(true);
  }

  const stop = () => {
    drawing.current = false;
  };

  function clear() {
    canvasRef.current.getContext("2d").clearRect(0, 0, WIDTH, HEIGHT);
    setHasInk(false);
  }

  return (
    <Modal
      open
      onClose={onClose}
      title={title}
      subtitle="Sign inside the box with your finger or mouse."
      footer={
        <>
          <button type="button" className="btn btn-secondary" onClick={onClose}>
            Cancel
          </button>
          <button type="button" className="btn btn-secondary" onClick={clear} disabled={!hasInk}>
            Clear
          </button>
          <button type="button" className="btn btn-primary" disabled={!hasInk} onClick={() => onSave(canvasRef.current.toDataURL("image/png"))}>
            Use this signature
          </button>
        </>
      }
    >
      <canvas
        ref={canvasRef}
        width={WIDTH}
        height={HEIGHT}
        className="signature-canvas"
        role="img"
        aria-label="Signature drawing area"
        onPointerDown={start}
        onPointerMove={move}
        onPointerUp={stop}
        onPointerCancel={stop}
      />
    </Modal>
  );
}

/** A "Sign here" button that opens the pad, and a preview of what was signed. */
export default function SignatureField({ id, label, value, onChange }) {
  const [open, setOpen] = useState(false);

  return (
    <div className="signature-field">
      {value ? <img src={value} alt={`${label} (signed)`} className="signature-preview" /> : null}
      <button type="button" id={id} className="btn btn-secondary btn-sm" onClick={() => setOpen(true)}>
        {value ? "Sign again" : `Sign here`}
        <span className="signature-field-for"> ({label})</span>
      </button>
      {open && (
        <SignaturePad
          title={label}
          onClose={() => setOpen(false)}
          onSave={(image) => {
            onChange(image);
            setOpen(false);
          }}
        />
      )}
    </div>
  );
}
