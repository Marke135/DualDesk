# Windows Server

The host core currently contains an unverified Hyper-V VM lifecycle manager.
There is no user-facing Windows application, guest agent, installer, display
capture, audio, or streaming implementation yet.

The intended implementation has two separate responsibilities:

- A host-side controller for VM lifecycle and configuration.
- A guest-side agent, running inside the VM's interactive session, for capture,
  audio, streaming, and input.

The guest agent must never capture or inject input into the host user's
desktop. Windows API behavior and Hyper-V integration require Windows hardware
tests; no server binary or installer is available.

Run the host-core unit tests with:

```sh
dotnet test tests/DualDesk.Host.Core.Tests/DualDesk.Host.Core.Tests.csproj
```

The unit tests use a fake command runner. They do not prove that Hyper-V is
installed, that a VM exists, or that its lifecycle commands work on a Windows
host. The concrete PowerShell runner is Windows-only.
