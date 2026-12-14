# DualDesk control protocol (proposal)

**Status:** the versioned schema covers server/workspace state, workspace
lifecycle, device pairing/revocation, RDP endpoint metadata, and errors. The
Windows application now provides an HTTPS LAN control listener;
Android pairs by scanning a QR configuration and entering the one-time code
shown on the server. Pairing has no secret in the QR.

Schema: `shared/protocol/schema/control-message.v1.schema.json`.
Run its shape tests with `cd shared/protocol && npm ci && npm test`.

## Separate control and data planes

- **DualDesk control plane:** local-network HTTPS JSON protocol for server/VM
  status, workspace lifecycle, and device pairing/revocation. It uses a pinned
  TLS certificate and bearer tokens issued after one-time-code pairing; the
  QR carries no secret. Windows stores the certificate and token table using
  current-user DPAPI encryption.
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

## Message families

- `server.status`
- `server.query`
- `workspace.status`, `workspace.start`, `workspace.stop`, `workspace.state`
- `device.pair`, `device.paired`
- `device.revoke`
- `error`

Running workspace state may include the guest `rdpEndpoint` host and port,
discovered from Hyper-V guest integration data. An optional SHA-256 RDP
certificate fingerprint can be carried when available; the current server
does not discover that fingerprint. Android uses a discovered endpoint to
populate the connection form, but still requires the user to start the RDP
session and enter guest credentials. A Default Switch/NAT guest address may
not be reachable from the phone; an external Hyper-V switch is needed for
direct LAN connectivity. The fingerprint is public identity data, not a credential. Never
include Windows passwords or pairing secrets in messages, URLs, or QR codes.
The QR contains only `dualdesk://pair?host=...&port=...&fingerprint=...&version=1`.
It pins the HTTPS server certificate; it does not contain a pairing code,
access token, or Windows credential. The user enters the short-lived
one-time code displayed by the Windows app. On success, the server returns a
random device token over pinned TLS. Android stores that token encrypted with
an Android Keystore AES key. Windows persists the TLS private key and paired
tokens in a DPAPI-protected file for the current Windows user, allowing
pairings to survive app restarts. If that file is deleted or becomes
unreadable, devices must pair again.

The host listener is local-network control only, protected by HTTPS certificate
pinning, a one-use pairing code (five-minute lifetime, five failed attempts),
and bearer tokens for paired-device commands.
The installer limits its Windows Firewall rule to the local subnet. It is not
an Internet-access design.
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
- Pairing codes are short-lived and one-use; access tokens are random and
  bound to an approved device. Host tokens and the TLS private key are
  protected using Windows current-user DPAPI.
- Device revocation terminates active sessions and invalidates credentials.
- Do not log pairing tokens, private keys, or raw user text.
- Implement bounded message sizes, rate limits, and input validation.
