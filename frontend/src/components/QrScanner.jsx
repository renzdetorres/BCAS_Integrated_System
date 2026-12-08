import { useEffect, useRef, useState } from "react";
import "./QrScanner.css";

/**
 * Reads a QR code with the camera, or from a photo when there is no camera. Calls onRead with the text once.
 * The reading library is only downloaded when the scanner is opened.
 */
export default function QrScanner({ onRead }) {
  const videoRef = useRef(null);
  const [message, setMessage] = useState("Starting the camera...");
  const onReadRef = useRef(onRead);
  onReadRef.current = onRead;

  useEffect(() => {
    let stream = null;
    let timer = null;
    let stopped = false;
    const canvas = document.createElement("canvas");

    async function start() {
      const { default: jsQR } = await import("jsqr");
      if (!navigator.mediaDevices?.getUserMedia) throw new Error("no camera");
      stream = await navigator.mediaDevices.getUserMedia({ video: { facingMode: "environment" } });
      if (stopped) {
        stream.getTracks().forEach((track) => track.stop());
        return;
      }
      const video = videoRef.current;
      video.srcObject = stream;
      await video.play();
      setMessage("Hold the QR code on the permit in front of the camera.");
      timer = setInterval(() => {
        if (!video.videoWidth) return;
        canvas.width = video.videoWidth;
        canvas.height = video.videoHeight;
        const context = canvas.getContext("2d", { willReadFrequently: true });
        context.drawImage(video, 0, 0);
        const found = jsQR(context.getImageData(0, 0, canvas.width, canvas.height).data, canvas.width, canvas.height);
        if (found?.data) {
          clearInterval(timer);
          onReadRef.current(found.data);
        }
      }, 250);
    }

    start().catch(() => !stopped && setMessage("The camera could not be used. Take a photo of the QR code and choose it below."));

    return () => {
      stopped = true;
      clearInterval(timer);
      stream?.getTracks().forEach((track) => track.stop());
    };
  }, []);

  async function readPhoto(event) {
    const file = event.target.files?.[0];
    if (!file) return;
    try {
      const [{ default: jsQR }, bitmap] = await Promise.all([import("jsqr"), createImageBitmap(file)]);
      // Phone photos are large; a smaller copy reads faster and just as well.
      const scale = Math.min(1, 1200 / Math.max(bitmap.width, bitmap.height));
      const canvas = document.createElement("canvas");
      canvas.width = Math.round(bitmap.width * scale);
      canvas.height = Math.round(bitmap.height * scale);
      const context = canvas.getContext("2d");
      context.drawImage(bitmap, 0, 0, canvas.width, canvas.height);
      const found = jsQR(context.getImageData(0, 0, canvas.width, canvas.height).data, canvas.width, canvas.height);
      if (found?.data) onReadRef.current(found.data);
      else setMessage("No QR code was found in that photo. Try a closer, sharper one.");
    } catch {
      setMessage("That file could not be read as a photo.");
    }
  }

  return (
    <div className="qr-scanner">
      <video ref={videoRef} muted playsInline />
      <p className="form-note" role="status">
        {message}
      </p>
      <label className="form-note">
        Or choose a photo: <input type="file" accept="image/*" onChange={readPhoto} />
      </label>
    </div>
  );
}
