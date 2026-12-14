// Run with: npm test (Node's own test runner, so no extra packages).
import assert from "node:assert/strict";
import { test } from "node:test";
import { decide, stateOf } from "../src/utils/examScoring.js";
import { parsePermitQr, permitQrText } from "../src/utils/permitQr.js";
import { bestTier } from "../src/utils/scholarshipBenefits.js";
import { cleanPhoneInput, isValidPhone } from "../src/utils/phone.js";
import { checkPassword, generatePassword, isGuessable, passwordStrength } from "../src/utils/passwordStrength.js";

const rules = { passingScore: 75, maxRetakes: 2, totalItems: 100 };

test("entrance exam: pass, two retakes, then failed", () => {
  assert.equal(decide(75, 1, rules, false), "Passed");
  assert.equal(decide(74, 1, rules, false), "Retake");
  assert.equal(decide(74, 2, rules, false), "Retake");
  assert.equal(decide(74, 3, rules, false), "Failed");
});

test("scholarship exam has no retakes", () => {
  assert.equal(decide(74, 1, rules, true), "Failed");
});

test("a score is hidden state until it is released", () => {
  assert.equal(stateOf({ applicationStatus: "ExamDone" }), "Awaiting");
  assert.equal(stateOf({ applicationStatus: "ExamDone", result: "Passed" }), "Recorded");
  assert.equal(stateOf({ applicationStatus: "Registration", result: "Passed", releasedAt: "2026-12-01" }), "Passed");
});

test("permit QR text round-trips and rejects other codes", () => {
  assert.deepEqual(parsePermitQr(permitQrText("EP-000018", "7KQ2-M9XA")), { permitNumber: "EP-000018", code: "7KQ2-M9XA" });
  assert.equal(parsePermitQr("https://example.com"), null);
  assert.equal(parsePermitQr("BCAS-PERMIT|EP-000018|"), null);
});

test("benefit table: the best type whose average and lowest grade are met", () => {
  const tiers = [
    { tierId: 1, level: "First Year College", name: "Diamond", minAverage: 95, lowestGradeAllowed: 1.75 },
    { tierId: 2, level: "First Year College", name: "Gold", minAverage: 94, lowestGradeAllowed: 2.0 },
    { tierId: 3, level: "Grade 7", name: "Bronze", minAverage: 95, lowestGradeAllowed: null },
  ];
  assert.equal(bestTier(tiers, "First Year College", 96, 1.5).name, "Diamond");
  assert.equal(bestTier(tiers, "First Year College", 96, 2.0).name, "Gold");
  assert.equal(bestTier(tiers, "First Year College", 96, 2.5), null);
  assert.equal(bestTier(tiers, "First Year College", 96, ""), null);
  assert.equal(bestTier(tiers, "Grade 7", 95, null).name, "Bronze");
});

test("phone numbers are Philippine mobiles", () => {
  assert.equal(cleanPhoneInput("09171234567"), "+639171234567");
  assert.equal(isValidPhone("+639171234567"), true);
  assert.equal(isValidPhone("+631234567890"), false);
});

test("weak passwords are refused", () => {
  assert.equal(isGuessable("password123"), true);
  assert.ok(checkPassword("tulip-River-88"));
  assert.equal(isGuessable("tulip-River-88"), false);
});

test("applicants need letters and a number, staff also need both letter cases", () => {
  assert.equal(checkPassword("tulipriver88").ok, true);
  assert.equal(checkPassword("tulipriver88", { staff: true }).ok, false);
  assert.equal(checkPassword("TulipRiver88", { staff: true }).ok, true);
  assert.equal(checkPassword("password123").ok, false);
  assert.equal(checkPassword(generatePassword({ staff: true }), { staff: true }).ok, true);
});

test("the strength bar says weak, good or strong", () => {
  assert.equal(passwordStrength("").level, 0);
  assert.equal(passwordStrength("abc").level, 1);
  assert.equal(passwordStrength("password123").label, "Weak: too easy to guess");
  assert.equal(passwordStrength("tulipriver8").level, 2);
  assert.equal(passwordStrength("Tulip-River-88").level, 3);
});

test("the strength bar fills up as the password gets better", () => {
  const percent = (password) => passwordStrength(password).percent;
  assert.equal(percent(""), 0);
  const typing = ["t", "tuli", "tulipri", "tulipriv", "tulipriver8", "Tulipriver8", "Tulip-River-88"].map(percent);
  typing.slice(1).forEach((value, i) => assert.ok(value >= typing[i], `${typing}`));
  assert.ok(percent("t") > 0 && percent("t") < percent("tulipri"), "it moves while the password is still too short");
  assert.ok(percent("tulipriv") < 60, "a refused password never looks nearly done");
  assert.equal(percent("Tulip-River-88"), 100);
});
