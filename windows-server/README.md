# Windows Server

The host core contains a Hyper-V VM lifecycle manager and an initial
provisioning operation. It can define a Generation 2 Windows VM from a
user-supplied ISO, attach it to an existing Hyper-V virtual switch, configure
CPU/dynamic memory/a virtual disk, and set Secure Boot. This is a core API,
not yet a user-facing Windows application.

The intended implementation has two separate responsibilities:

- A host-side controller for VM lifecycle and configuration.
- A Windows desktop UI and provisioning flow for the guest RDP endpoint.

Provisioning does not install Windows, configure a Windows account, enable
guest RDP, open firewall ports, or pair a client. The user must provide
appropriately licensed installation media and an existing virtual switch.
After installing the guest, RDP must be configured and secured inside that
guest before a client can connect. RDP handles the guest's display, audio,
and interactive input in the initial architecture. The server must never
capture the host user's desktop or route client input to it.

Windows API behavior and Hyper-V integration require Windows host tests; the
provisioning unit tests verify generated commands with a fake runner and do not
prove that a VM can be created on the target laptop. No server GUI or installer
is available.

Run the host-core unit tests with:

```sh
dotnet test tests/DualDesk.Host.Core.Tests/DualDesk.Host.Core.Tests.csproj
```

The unit tests use a fake command runner. They do not prove that Hyper-V is
installed, that a VM exists, or that its lifecycle commands work on a Windows
host. The concrete PowerShell runner is Windows-only.
