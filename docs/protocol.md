# Control and media protocol (proposal)

**Status:** an initial JSON Schema and validation tests cover session start/stop,
display/stream settings, and input messages. Pairing, discovery, status,
response correlation, authentication, and client/server integration remain
unimplemented. This is not yet a stable compatibility promise.

Schema: `shared/protocol/schema/control-message.v1.schema.json`.
Run its shape tests with `cd shared/protocol && npm ci && npm test`.

## Transports

- **Discovery:** optional local-network discovery; it must reveal no pairing
  secret and must be disableable.
- **Pairing/signaling:** local connection with explicit user approval,
  short-lived pairing code, and authenticated encrypted transport.
- **Media:** WebRTC audio/video with encrypted SRTP; H.264 is the initial
  interoperability target. Codec negotiation must use actual endpoint
  capabilities.
- **Control/input:** ordered WebRTC data channel for session control and
  reliable key/button/contact lifecycle messages. High-rate pointer movement
  may use an unordered, time-bounded channel after loss/recovery behavior is
  specified and tested.

The server must not expose public Internet access. NAT traversal, relays, and
remote access require a separate security design and are out of initial scope.

## Message envelope

Control messages use UTF-8 JSON with a versioned envelope:

```json
{
  "version": 1,
  "type": "session.start",
  "requestId": "123e4567-e89b-42d3-a456-426614174000",
  "payload": {}
}
```

`version` is the protocol major version. `type` is a documented message name.
`requestId` correlates request and response messages. Unknown versions or
malformed payloads fail explicitly; they must not be interpreted as a success.

## Initial message families

- `pair.request`, `pair.approve`, `pair.reject`, `pair.result`
- `server.status`, `device.revoke`
- `session.start`, `session.stop`, `session.state`
- `display.capabilities`, `display.configure`
- `stream.capabilities`, `stream.configure`, `stream.stats`
- `input.mode`, `input.mouse`, `input.key`, `input.touch`, `input.cancel`
- `audio.capabilities`, `audio.configure`
- `error`

Every response/error must identify the request where one exists. Errors include
a stable code and user-safe explanation; secrets and raw stack traces are not
sent to clients.

## Input payload constraints

- `input.mode` accepts only `mouse` or `touch`.
- Mouse movement uses relative pixel deltas; button transitions and wheel
  deltas are explicit events. Touch coordinates are normalized to the guest
  display viewport. Event ordering is supplied by the reliable channel.
- Key commands use key codes and explicit down/up transitions; key state is
  cleared when the session ends or the connection is lost.
- Touch commands use contact IDs, normalized coordinates in `[0, 1]`, and
  `down`/`move`/`up`/`cancel` phases. The server validates active contact
  lifecycles and maximum contact count before injection.
- A mode switch first cancels all active contacts, keys, and buttons.
- The guest agent maps coordinates using the negotiated display mode and
  reports a recoverable error for unsupported input modes.

The final maximum contacts, key-code mapping, and reliability policy must be
selected with tests, not guessed from a prototype.

## Versioning and security

- Bump the major version for incompatible envelope, pairing, or input changes.
- Add fields compatibly and define behavior for absent fields before shipping.
- Pairing tokens are random, one-use/short-lived, and bound to the approved
  device. Store only protected credentials on the host.
- Device revocation terminates active sessions and invalidates credentials.
- Do not log pairing tokens, private keys, or raw user text.
- Implement bounded message sizes, rate limits, and input validation.
