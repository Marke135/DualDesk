# Windows Server

No Windows application code exists here yet.

The intended implementation has two separate responsibilities:

- A host-side controller for VM lifecycle and configuration.
- A guest-side agent, running inside the VM's interactive session, for capture,
  audio, streaming, and input.

The guest agent must never capture or inject input into the host user's
desktop. Windows API behavior and Hyper-V integration require Windows hardware
tests; no server binary or installer is available.
