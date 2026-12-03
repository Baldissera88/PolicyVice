# Connect over the network: what each part needs

Notes behind `src/Remote*.cs` and the network changes in `src/Sources.cs`. PolicyVice reads another Windows PC with the rights of the person who runs it. It only reads. The one exception is the optional button that starts the Remote Registry service, which puts the service back when PolicyVice disconnects.

Each statement is marked:

- **Verified (Microsoft)**: read on learn.microsoft.com while writing this file (links at the end).
- **Reported**: found in search results or community pages, not confirmed on a Microsoft page.
- **Unverified**: an assumption PolicyVice makes. Test it on real PCs (list at the end).

## What is read, and how

| Part | Path | Needs on the other PC |
|---|---|---|
| Registry (main) | WMI class `StdRegProv` in `\\<pc>\root\default`, over DCOM | WMI firewall rule, administrator rights. No Remote Registry service. |
| Registry (faster) | `RegistryKey.OpenRemoteBaseKey` (Remote Registry service) | Service running, file sharing (port 445), administrator rights |
| Group Policy | WMI `\\<pc>\root\RSOP\Computer` and `\\<pc>\root\RSOP\User\<SID>` | WMI firewall rule, administrator rights |
| MDM events | `EventLogSession(<pc>)` for the DeviceManagement Admin channel | "Remote Event Log Management" firewall rules |
| Device facts | WMI `Win32_ComputerSystem`, `Win32_OperatingSystem`, `Win32_BIOS`, and the registry | WMI |
| Intune app and script names | files under `\\<pc>\C$\ProgramData\Microsoft\IntuneManagementExtension\Logs` | File sharing (port 445), administrator rights (the `C$` share) |

## StdRegProv (registry over WMI)

- **Verified (Microsoft).** `StdRegProv` is in namespace `root\default`. Methods used: `EnumKey`, `EnumValues`, `GetStringValue`, `GetDWORDValue`, `GetMultiStringValue`, `GetBinaryValue`, `GetQWORDValue`, `GetExpandedStringValue`.
- **Verified (Microsoft).** `hDefKey` values: HKLM 2147483650 (0x80000002), HKU 2147483651 (0x80000003), HKCU 2147483649, HKCR 2147483648, HKCC 2147483653. PolicyVice reads HKLM and HKU.
- **Verified (Microsoft).** `EnumValues` returns `sNames` and `Types`. Types: REG_SZ 1, REG_EXPAND_SZ 2, REG_BINARY 3, REG_DWORD 4, REG_MULTI_SZ 7, REG_QWORD 11. `sNames` is null when there is nothing to list. The `Types` array says which `Get...` method to call, which is how PolicyVice picks it.
- **Verified (Microsoft).** The registry provider "is hosted in LocalService": obtaining HKCU of a remote PC "is not possible". PolicyVice therefore reads HKCU of the signed-in user as `HKU\<SID>`. Only loaded profiles are in HKU, so a user who is not signed in has no user data.
- **Verified (Microsoft).** Return value 0 is success. Any other value is a Windows error number (WinError.h). The page does not list codes for "key not found" or "access denied".
- **Reported.** PolicyVice treats 2 (file not found) and 3 (path not found) as "not there", 5 as access denied, and counts every other code and names the first one in a note. Test on a real PC.
- **Verified (Microsoft).** 64-bit: the provider that answers has the bitness of the caller. A caller can pass the context value `__ProviderArchitecture` (32 or 64). `__RequiredArchitecture` forces it and fails with 0x80041013 when that provider is missing. PolicyVice sets `__ProviderArchitecture=64` and not the "required" flag, so a 32-bit Windows still answers. This matches `RegistryView.Registry64` in `LiveRegistry`.
- **Unverified.** `GetQWORDValue` returns its number as text in .NET (CIM uint64 is a string in WMI). PolicyVice converts with `Convert.ToUInt64`, which accepts both.
- **Unverified.** `GetStringValue` on a REG_EXPAND_SZ value returns the text without expanding it. If it fails, PolicyVice falls back to `GetExpandedStringValue`, which then has the variables of the other PC filled in (shown unexpanded locally).
- **Unverified.** A read of a value with the wrong method returns a non-zero code (not an exception). PolicyVice avoids this by calling `EnumValues` first and using the type.

### Speed

One WMI method call is one network round trip. Reading each value alone would be too slow for a PC with thousands of policy values. PolicyVice does this:

- `EnumKey` and `EnumValues` once per key, cached.
- When the caller asks for the value names of a key, or reads a third value of it, every other value of that key is read in one go on up to 6 parallel WMI connections (`IStdRegProv.GetValues`).
- Nothing is read twice.

For a synthetic device with 60 policy areas of 40 settings each (4800 values), the Collector asks 14 `EnumKey`, 67 `EnumValues` and 60 batches that carry 4800 value reads, and no single reads. With 6 connections that is about 800 value reads in a row per connection. At 2 to 10 ms per call on a LAN that is 2 to 10 seconds. This is an estimate from call counts; the real time is **unmeasured** and depends on the network. Over VPN each call costs more, and the 6-minute limit (`RemoteOptions.TotalTimeout`) stops a read that takes too long.

## Group Policy results (RSoP)

- **Verified (Microsoft).** `RSOP_RegistryPolicySetting` has `registryKey`, `valueName`, `value` (bytes), `valueType`, `precedence`, `GPOID`, `deleted`. Namespaces listed: `Root\RSOP\Computer` and `Root\RSOP\User`.
- **Reported.** The user namespace for one user is `root\RSOP\User\<SID with - replaced by _>`. The local reader already uses it; the remote reader is the same code with `\\<pc>` in front. The data exists when Group Policy has processed for that user on that PC.
- The classes and the query are unchanged from the local read. Only the `ManagementScope` gets the PC name and the credentials (`LiveRsop(machine, connectionOptions)`).
- **Unverified.** Remote RSoP needs only the WMI firewall rule and administrator rights. A Microsoft blog, "Firewall ports for GPO remote update and RSOP reports" (mempson), covers this; it could not be fetched here. Check it on a real PC.
- A PC where Group Policy never ran has no `root\RSOP` namespace. The note says so with the PC name.

## Event log (EventLogSession)

- **Verified (Microsoft).** `EventLogSession(server)` connects to the Event Log service on that computer with the credentials of the caller. `EventLogSession(server, domain, user, SecureString password, SessionAuthentication)` uses other credentials. `EventLogQuery.Session` selects the session.
- **Verified (Microsoft).** The remote computer must enable the **"Remote Event Log Management"** Windows Firewall exception. Otherwise the first use of the session fails with `RPC_S_SERVER_UNAVAILABLE`. The remote computer must run Windows Vista or later.
- **Verified (Microsoft).** "This function does not validate the credentials; the credentials are validated the first time you try to use the session handle." A wrong account gives `ERROR_ACCESS_DENIED` then, not at connect. Creating the session does not connect.
- **Reported.** The predefined rule is an inbound rule for `svchost.exe` on the RPC dynamic ports (a Microsoft Q&A answer), and the same rule group in Group Policy is "Remote Event Log Management" (a Barracuda guide). It has RPC and named pipe parts.
- **Unverified.** The account must be an administrator or a member of "Event Log Readers" on that PC to read the Admin channel.
- **Unverified.** `EventRecord.FormatDescription()` on a remote record loads message text from the other PC through the session. If it is empty, PolicyVice's existing fallback builds the text from the event data, and `ParseEvent` reads the data too.
- No time limit exists on these calls, so `GuardedEvents` runs the read on a background thread with a limit (90 seconds).

## Remote Registry service (the faster path)

- **Verified (Microsoft).** `RegistryKey.OpenRemoteBaseKey(hive, machine, RegistryView)`: "both the server and client machines must be running the remote registry service, and have remote administration enabled". Exceptions: `IOException` when the machine is not found, `SecurityException` and `UnauthorizedAccessException` for missing rights. With `Registry64` on a 32-bit Windows the 32-bit view is returned.
- **Verified (Microsoft).** The policy "Network access: Remotely accessible registry paths" says remote access to the registry needs the Remote Registry service.
- **Reported.** The service is disabled by default on Windows 10 and 11 (several how-to pages). When it is disabled or stopped, the open fails with "network path not found" (`0x80070035`), the same text as a blocked port 445, so the sentence names both causes.
- **Reported.** OpenRemoteBaseKey has no parameter for credentials (the Microsoft page lists none). PolicyVice opens `\\<pc>\IPC$` with them first (`WNetAddConnection2`), which Windows then uses for the registry pipe and the `C$` share. This is **Unverified** on a real PC. Windows allows one set of credentials per server, so a session that already exists with other credentials gives error 1219; the sentence tells the user to run `net use \\<pc>\IPC$ /delete`.
- PolicyVice never starts it by itself. Auto mode uses it only when the PC already reports it as Running (state read through `Win32_Service`), or when WMI is blocked and port 445 answers.

### Start Remote Registry and put it back

- **Verified (Microsoft).** `Win32_Service.StartService`, `StopService` and `ChangeStartMode(StartMode)` return 0 on success, 2 for "the user did not have the necessary access", 10 for "already running", 14 for "disabled", 7 for "did not respond in time", and so on. Allowed start modes: Boot, System, Automatic, Manual, Disabled.
- **Verified (Microsoft).** The property `StartMode` reports `Auto`, but `ChangeStartMode` wants `Automatic`; `RemoteRegistryStarter.ModeFor` converts.
- The starter reads the state first. A Disabled service is set to Manual, then started. `Restore()` stops it, then puts the old start type back. A service that was already running is left alone, and nothing is restored.
- It writes one line (`pc|StartMode|started|changedMode`) to a state file while the service is changed, so the next start of PolicyVice can put it back after a crash (`RestorePending`). The UI chooses the file (for example in `%LOCALAPPDATA%\PolicyVice`).
- **Unverified.** On some builds the service has a trigger start. `ChangeStartMode` does not remove triggers, so restoring the start type should leave it as it was.

## Facts and users

- **Verified (Microsoft).** `Win32_Process.GetOwnerSid` returns the SID of a process owner (0 is success, 2 access denied). Used on `explorer.exe` as a second way to find the signed-in user.
- **Unverified.** `Win32_ComputerSystem.UserName` is the console user as `DOMAIN\name` (`AzureAD\Name` for an Entra-only user). PolicyVice matches it with `HKU\<SID>\Volatile Environment` `USERDOMAIN` and `USERNAME`. The registry values are what the local session shows in `set`; check them for an Entra-only user on a real PC.
- Domain users have SIDs `S-1-5-21-...`; Entra ID users `S-1-12-1-...`. Keys ending in `_Classes`, `.DEFAULT` and the service accounts (`S-1-5-18/19/20`) are not users.
- Join state comes from `Win32_ComputerSystem` (`PartOfDomain`, `Domain`) and the registry (`CloudDomainJoin\JoinInfo`, `TenantInfo`), not from the `netapi32` calls, which only describe this PC. The Entra device ID (certificate subject) and tenant name are not read remotely; the local join APIs give them.

## Permissions

- **Verified (Microsoft).** On a domain, connect with a domain account that is in the **local Administrators group of the remote PC**; then UAC token filtering does not affect it. A local, non-domain account in the Administrators group is filtered to a standard user over the network (workgroup case).
- **Verified (Microsoft).** For a local account you must grant DCOM remote launch and activation rights, WMI Remote Enable, and access to the object; the last resort is `LocalAccountTokenFilterPolicy = 1` (not recommended). PolicyVice does not change these, and says "use an account that is an administrator on that PC".
- **Verified (Microsoft).** `ConnectionOptions` carries user, password and impersonation. PolicyVice uses `Username` and `SecurePassword`, impersonation Impersonate, authentication Default. Nothing is saved.
- Error 0x80070005 and WMI 0x80041003 are mapped to "access denied"; 0x800706BA to "RPC server unavailable"; 0x8007052E, 0x80090322 and 0x800704C3 to sign-in problems. The first two are **Reported** as the usual causes (missing Remote Enable or DCOM rights, blocked firewall path); the table in `RemoteErrors.FromHResult` is PolicyVice's own mapping.

## Firewall rules

On the other PC, inbound, from your network (domain or VPN profile). Names are those on Windows 10 and 11.

| Part | Rule (display name) | Ports |
|---|---|---|
| WMI, RSoP, device facts, service control | Windows Management Instrumentation (WMI-In), and the DCOM entry point | TCP 135, then dynamic RPC ports (49152 to 65535 by default) for `winmgmt` |
| Events | Remote Event Log Management (RPC), (NP-In), (RPC-EPMAP) (rule names Reported) | TCP 135, dynamic RPC ports, named pipe on 445 |
| Remote Registry | File and Printer Sharing (SMB-In) | TCP 445 |
| Intune log names | File and Printer Sharing (SMB-In) | TCP 445 |

- **Verified (Microsoft).** WMI needs an exception on the target: rule group "windows management instrumentation (wmi)", or DCOM on TCP 135 for `svchost` service `rpcss` plus `winmgmt` on any port. Unsecapp is only for async callbacks, which PolicyVice does not use.
- **Verified (Microsoft).** "Remote Event Log Management" is the name of the exception for event log access.
- **Reported.** The port lists for the event log rule (RPC and named pipe) and for the SMB rule are from community pages. Check with `Get-NetFirewallRule -DisplayGroup "Remote Event Log Management"` on a real PC.
- The network check before the read tries TCP 135 and 445 and says which one answers. If 135 is closed and 445 open, the sentence says that only Remote Registry can work. Ping is only used to tell "firewall" from "PC is off".

## Not covered

- Reading a PC that is not reachable on the domain or VPN (no cloud relay).
- Another PC's **HKCU for users who are not signed in**: their profile is not loaded, so there is nothing to read.
- Changing anything on the PC, except the optional Remote Registry start.

## Things that could only be tested on Windows

1. `StdRegProv` through the real class: parameter names (`hDefKey`, `sSubKeyName`, `sValueName`, `sValue`, `uValue`), `Types` as `sint32[]`, the return codes for missing and denied keys, `GetQWORDValue` as text, REG_EXPAND_SZ.
2. `__ProviderArchitecture` in `InvokeMethodOptions`.
3. Parallel connections: that 6 connections to one PC are accepted and faster than one.
4. A read of a real device: time, and the number of calls (`ProgressRegSource.Calls`).
5. `WNetAddConnection2` to `IPC$` with another account, then `OpenRemoteBaseKey`.
6. Remote RSoP namespaces (computer and user) and the `FormatDescription` text from a remote event log.
7. Start and restore of the Remote Registry service on a PC where it is Disabled, and on one with a trigger start.
8. The text of each error on a PC with the firewall closed, with a wrong password, with an IP address, and with a local admin account.

## Links

- [Obtaining registry data (StdRegProv)](https://learn.microsoft.com/en-us/windows/win32/wmisdk/obtaining-registry-data)
- [EnumValues method of StdRegProv](https://learn.microsoft.com/en-us/previous-versions/windows/desktop/regprov/enumvalues-method-in-class-stdregprov)
- [GetStringValue method of StdRegProv](https://learn.microsoft.com/zh-cn/previous-versions/windows/desktop/regprov/getstringvalue-method-in-class-stdregprov)
- [Requesting WMI data on a 64-bit platform](https://learn.microsoft.com/en-us/windows/win32/wmisdk/requesting-wmi-data-on-a-64-bit-platform)
- [Connecting to WMI remotely starting with Vista](https://learn.microsoft.com/en-us/windows/win32/wmisdk/connecting-to-wmi-remotely-starting-with-vista)
- [User Account Control and WMI](https://learn.microsoft.com/en-us/windows/win32/wmisdk/user-account-control-and-wmi)
- [RSOP_RegistryPolicySetting class](https://learn.microsoft.com/en-us/previous-versions/windows/desktop/policy/rsop-registrypolicysetting)
- [EvtOpenSession function](https://learn.microsoft.com/en-us/windows/win32/api/winevt/nf-winevt-evtopensession)
- [Accessing remote computers (Windows Event Log)](https://learn.microsoft.com/en-ie/Windows/Win32/wes/accessing-remote-computers)
- [EventLogSession class](https://learn.microsoft.com/dotnet/api/System.Diagnostics.Eventing.Reader.EventLogSession)
- [RegistryKey.OpenRemoteBaseKey](https://learn.microsoft.com/dotnet/api/microsoft.win32.registrykey.openremotebasekey)
- [Network access: Remotely accessible registry paths and subpaths](https://learn.microsoft.com/en-us/windows/security/threat-protection/security-policy-settings/network-access-remotely-accessible-registry-paths-and-subpaths)
- [StartService method of Win32_Service](https://learn.microsoft.com/en-us/Windows/win32/cimwin32prov/startservice-method-in-class-win32-service)
- [ChangeStartMode method of Win32_BaseService](https://learn.microsoft.com/en-ca/Windows/Win32/cimwin32prov/changestartmode-method-in-class-win32-baseservice)
- [GetOwnerSid method of Win32_Process](https://learn.microsoft.com/sv-se/windows/win32/cimwin32prov/getownersid-method-in-class-win32-process)
- [Windows Firewall, IPSec, and Remote PowerShell (Q&A, rule uses RPC dynamic ports)](https://learn.microsoft.com/en-us/answers/questions/364482/windows-firewall-ipsec-and-remote-powershell)
- [Enabling Remote Event Log Management on clients (Barracuda guide)](https://documentation.campus.barracuda.com/wiki/spaces/BRMM20252/pages/8880777)
- [Firewall ports for GPO remote update and RSOP reports (not read)](https://docs.microsoft.com/en-us/archive/blogs/mempson/firewall-ports-for-gpo-remote-update-and-rsop-reports)
