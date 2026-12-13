import assert from "node:assert/strict";
import { readFile } from "node:fs/promises";
import test from "node:test";
import Ajv2020 from "ajv/dist/2020.js";
import addFormats from "ajv-formats";

const schema = JSON.parse(
  await readFile(new URL("../schema/control-message.v1.schema.json", import.meta.url), "utf8"),
);
const ajv = new Ajv2020({ allErrors: true, strict: true });
addFormats(ajv);
const validate = ajv.compile(schema);

const envelope = (type, payload) => ({
  version: 1,
  type,
  requestId: "123e4567-e89b-42d3-a456-426614174000",
  payload,
});

test("accepts independent mode switch and touch contact messages", () => {
  assert.equal(validate(envelope("input.mode", { mode: "touch" })), true);
  assert.equal(
    validate(envelope("input.touch", {
      contactId: 2,
      phase: "down",
      x: 0.25,
      y: 0.75,
    })),
    true,
  );
});

test("accepts mouse, key, and session messages as distinct event types", () => {
  assert.equal(validate(envelope("input.mode", { mode: "mouse" })), true);
  assert.equal(
    validate(envelope("input.mouse", { event: "move", dx: -0.5, dy: 0.25 })),
    true,
  );
  assert.equal(
    validate(envelope("input.mouse", {
      event: "button",
      button: "left",
      action: "down",
    })),
    true,
  );
  assert.equal(
    validate(envelope("input.mouse", {
      event: "wheel",
      horizontal: 0,
      vertical: -120,
    })),
    true,
  );
  assert.equal(validate(envelope("input.key", { key: "KeyA", action: "down" })), true);
  assert.equal(validate(envelope("session.start", { profile: "balanced" })), true);
  assert.equal(validate(envelope("session.stop", {})), true);
});

test("accepts supported stream configuration shape without claiming hardware support", () => {
  assert.equal(
    validate(envelope("stream.configure", {
      codec: "h264",
      fps: 60,
      bitrateKbps: 12000,
    })),
    true,
  );
  assert.equal(validate(envelope("display.configure", { width: 1920, height: 1080 })), true);
});

test("rejects malformed, out-of-range, and unknown input", () => {
  assert.equal(validate(envelope("input.mode", { mode: "cursor" })), false);
  assert.equal(
    validate(envelope("input.touch", {
      contactId: 10,
      phase: "down",
      x: 0.5,
      y: 0.5,
    })),
    false,
  );
  assert.equal(validate(envelope("input.mouse", { event: "click" })), false);
  assert.equal(validate(envelope("unknown.command", {})), false);
});

test("rejects incompatible protocol versions and unexpected fields", () => {
  assert.equal(validate({ ...envelope("session.stop", {}), version: 2 }), false);
  assert.equal(
    validate({ ...envelope("session.stop", {}), ignored: "unexpected" }),
    false,
  );
});
