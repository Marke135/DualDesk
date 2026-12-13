# DualDesk control protocol (proposal)

**Status:** an initial JSON Schema and validation tests cover host status,
workspace lifecycle/status, a certificate-pinned RDP endpoint, device
revocation, and errors. They are not integrated with a network listener.
Pairing, discovery, authentication, and client/server integration remain
unimplemented.

Schema: `shared/protocol/schema/control-message.v1.schema.json`.
Run its shape tests with `cd shared/protocol && npm ci && npm test`.

## Separate control and data planes

- **DualDesk control plane:** planned local-network JSON protocol for
  server/VM status, workspace lifecycle, and device management. It must be
  authenticated and encrypted and must not expose secrets through discovery.
- **Interactive session:** Windows RDP over TLS with Network Level
  Authentication. FreeRDP on Android is the selected native client engine.
  Windows credentials are separate from device pairing.
- **RDP data:** RDP carries graphics, audio, dynamic display, keyboard, mouse,
  and RDPEI touch events. Codec and hardware-decode behavior are negotiated by
  RDP and must be measured, not inferred from the JSON control schema.

The server must not expose RDP or its control plane to the public Internet.
Remote access requires a separate security and transport design.

## Message envelope

Control messages use UTF-8 JSON with a versioned envelope:

```json
{
  "version": 1,
  "type": "workspace.start",
  "requestId": "123e4567-e89b-42d3-a456-426614174000",
  "payload": {}
}
```

`version` is the protocol major version. `type` is a documented message name.
`requestId` correlates request and response messages. Unknown versions or
malformed payloads fail explicitly; they must not be interpreted as a success.

## Implemented schema families (not yet transported)

- `server.status`
- `workspace.start`, `workspace.stop`, `workspace.state`
- `device.revoke`
- `error`

Workspace state may include `rdpEndpoint` with a SHA-256 certificate
fingerprint. The fingerprint is public identity data, not a credential. Never
include Windows passwords or pairing secrets in messages, URLs, or QR codes.
Every response/error must identify the request where one exists. Errors
include a stable code and user-safe explanation; secrets and raw stack traces
are not sent to clients.

## RDP input semantics

- The input mode is a client-side session setting; it is not part of the JSON
  host control protocol. Mouse events use the RDP mouse input path.
- Touchscreen Mode must use FreeRDP's RDPEI client API to send touch-contact
  frames. It must not fall back to mouse events and claim touch support.
- A mode switch cancels active contacts, keys, and buttons before switching.
- The RDP client maps coordinates to the negotiated remote desktop size.
- The server-side RDP implementation injects validated touch frames into the
  remote user session; DualDesk does not inject input into the host desktop.

Maximum contacts and the exact Android-to-RDPEI mapping must be selected with
tests against the guest Windows shell and real applications.

## Versioning and security

- Bump the major version for incompatible envelope or control changes.
- Add fields compatibly and define behavior for absent fields before shipping.
- Pairing tokens are random, one-use/short-lived, and bound to the approved
  device. Store only protected credentials on the host.
- Device revocation terminates active sessions and invalidates credentials.
- Do not log pairing tokens, private keys, or raw user text.
- Implement bounded message sizes, rate limits, and input validation.
