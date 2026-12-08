// Renders components to HTML through Vite (which understands JSX and CSS imports), without a browser.
import assert from "node:assert/strict";
import { after, before, test } from "node:test";
import { fileURLToPath } from "node:url";
import { createElement } from "react";
import { renderToStaticMarkup } from "react-dom/server";
import { createServer } from "vite";

let vite;

before(async () => {
  vite = await createServer({
    root: fileURLToPath(new URL("..", import.meta.url)),
    server: { middlewareMode: true, hmr: false },
    appType: "custom",
    logLevel: "error",
  });
});

after(() => vite?.close());

const load = async (path) => (await vite.ssrLoadModule(path)).default;

test("benefit table lists a level's types and marks the one that fits", async () => {
  const Table = await load("/src/components/ScholarshipBenefitTable.jsx");
  const tiers = [
    { tierId: 1, level: "Grade 7", name: "Gold", benefit: "100% off tuition fee", tuitionPercent: 100, minAverage: 97 },
    { tierId: 2, level: "Grade 11", name: "Hidden", benefit: "x", tuitionPercent: 1, minAverage: 90 },
  ];
  const html = renderToStaticMarkup(createElement(Table, { tiers, level: "Grade 7", fitId: 1 }));
  assert.match(html, /Gold/);
  assert.match(html, /Your grades fit this/);
  assert.doesNotMatch(html, /Hidden/);
});

test("signature field offers to sign, then shows what was signed", async () => {
  const Field = await load("/src/components/ui/SignatureField.jsx");
  const empty = renderToStaticMarkup(createElement(Field, { id: "s", label: "Student's signature", value: "", onChange() {} }));
  assert.match(empty, /Sign here/);
  const signed = renderToStaticMarkup(createElement(Field, { id: "s", label: "Student's signature", value: "data:image/png;base64,AA==", onChange() {} }));
  assert.match(signed, /<img/);
  assert.match(signed, /Sign again/);
});
