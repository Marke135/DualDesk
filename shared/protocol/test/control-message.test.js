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

test("accepts workspace lifecycle requests", () => {
  assert.equal(validate(envelope("workspace.start", {})), true);
  assert.equal(validate(envelope("workspace.stop", {})), true);
});

test("accepts a running workspace with a pinned RDP endpoint", () => {
  assert.equal(
    validate(envelope("workspace.state", {
      state: "running",
      rdpEndpoint: {
        host: "192.168.1.20",
        port: 3389,
        certificateSha256: "a".repeat(64),
      },
    })),
    true,
  );
});

test("accepts a discovered guest endpoint when its RDP certificate is not available", () => {
  assert.equal(
    validate(envelope("workspace.state", {
      state: "running",
      rdpEndpoint: { host: "192.168.1.40", port: 3389 },
    })),
    true,
  );
});

test("accepts server status and device revocation messages", () => {
  assert.equal(validate(envelope("server.query", {})), true);
  assert.equal(
    validate(envelope("server.status", { state: "running", version: "0.1.0" })),
    true,
  );
  assert.equal(
    validate(envelope("device.revoke", { deviceId: "123e4567-e89b-42d3-a456-426614174000" })),
    true,
  );
});

test("accepts device pairing and workspace status messages", () => {
  assert.equal(validate(envelope("workspace.status", {})), true);
  assert.equal(
    validate(envelope("device.pair", { code: "004281", deviceName: "Galaxy S24 Ultra" })),
    true,
  );
  assert.equal(
    validate(envelope("device.paired", {
      deviceId: "123e4567-e89b-42d3-a456-426614174000",
      accessToken: "a".repeat(43),
    })),
    true,
  );
});

test("rejects malformed or out-of-range control payloads", () => {
  assert.equal(validate(envelope("workspace.state", { state: "ready" })), false);
  assert.equal(
    validate(envelope("workspace.state", {
      state: "running",
      rdpEndpoint: {
        host: "192.168.1.20",
        port: 70000,
        certificateSha256: "not-a-fingerprint",
      },
    })),
    false,
  );
  assert.equal(validate(envelope("device.revoke", { deviceId: "not-a-uuid" })), false);
  assert.equal(validate(envelope("device.pair", { code: "4281", deviceName: "phone" })), false);
  assert.equal(
    validate(envelope("device.paired", {
      deviceId: "123e4567-e89b-42d3-a456-426614174000",
      accessToken: "short",
    })),
    false,
  );
  assert.equal(validate(envelope("unknown.command", {})), false);
});

test("rejects incompatible versions and unexpected fields", () => {
  assert.equal(validate({ ...envelope("workspace.stop", {}), version: 2 }), false);
  assert.equal(validate({ ...envelope("workspace.start", {}), ignored: true }), false);
});
