# Privacy policy

PolicyVice reads policy on the device it runs on. By default it sends nothing to the author. From version 3.0.0 it can send anonymous usage data, but only after you turn that on, and you can see the exact message first. It has no advertising and no tracking of people.

It only connects to these places, and each can be turned off:

| What | Where | When | Turn it off |
|---|---|---|---|
| Update check | `api.github.com` and `github.com` | Every time PolicyVice opens, right after the window is shown, and every 6 hours while open. Only the request for the latest release is sent, nothing about you or the device. | **Settings > Updates > Check for updates**, or the policy `DisableUpdateCheck` |
| Download of an update | `github.com`, which hands the file over from GitHub's own storage (`*.githubusercontent.com`) | Only when you press **Install** | **Settings > Updates**, or the policy `DisableUpdateInstall` |
| Download of LogVice or TrackVice | `api.github.com` and `github.com` (and GitHub's own storage, `*.githubusercontent.com`) | Only when you press **Get** for that tool. Nothing about you or the device is sent. | Do not press it, or the policy `DisableUpdateCheck` |
| Intune names, profiles and device details | `login.microsoftonline.com` and `graph.microsoft.com` | Only after you press **Sign in** with your own work account. Read-only. | Do not sign in, or the policy `DisableSignIn` |
| Intune device list and device details | `graph.microsoft.com` | Only after you sign in and open the Devices tab. Read-only. | Do not sign in, or the policy `DisableSignIn` |
| Another PC | The PC you name, on your own network or VPN | Only when you press **Connect** in Connect to a PC. Read-only. | Do not connect |
| Usage data | Azure Application Insights in the EU (`northeurope-2.in.applicationinsights.azure.com`) | Once a day, only if you turned it on. See below. | **Settings > Data and privacy > Share usage data**, or the policy `DisableUsageData` |
| Report a problem, Suggest a feature, Tell the author | Your web browser opens `github.com` | Only when you press one of them. You see the text before you send it, and names, IDs and links are removed from it. | Do not press them |

Microsoft's and GitHub's own privacy statements apply to those connections: [Microsoft Privacy Statement](https://www.microsoft.com/privacy/privacystatement) and [GitHub General Privacy Statement](https://docs.github.com/site-policy/privacy-policies/github-general-privacy-statement).

## Anonymous usage data

**Why.** PolicyVice is made by one person. Anonymous usage data shows how many people use it, on which versions and Windows builds, and which features matter most, so new versions go where they help.

**What is sent.** Once a day: the PolicyVice version, the Windows build and version, the .NET release, the theme, the language of the window, whether PolicyVice was installed with the MSI or runs as an exe, which features you used and how often, and the type of a crash with the names of PolicyVice's own functions. **Never** the name of a PC, user, tenant or device, a policy name or value, an address, a serial number, a path or a line of a log. A message can only hold names from a fixed list, and every value is cut down to letters, digits and a few signs before it is sent. It is sent only from the PolicyVice window on your PC. The command line, including `/snapshot`, sends nothing.

**Where it goes.** To the author's Azure Application Insights in the EU, over HTTPS. Every message asks the service not to store the IP address. Data is kept for 90 days.

**How you control it.**

- It is **off until you turn it on.** PolicyVice asks once, in a window of its own. Closing the window is the same as **No thanks**.
- You can change the answer at any time in **Settings > Data and privacy > Share usage data**.
- **Settings > Data and privacy > What is sent** shows the next message exactly as it is sent, with the install ID and a button to copy it.
- The install ID is a random number made when you turn usage data on. It is not made from anything on the PC, and it is deleted when you turn usage data off. Turning it on again makes a new one.
- An administrator can turn it off for everyone with the policy `DisableUsageData` = 1 (DWORD) under `HKLM\SOFTWARE\Policies\PolicyVice`. PolicyVice then does not ask, hides the setting, counts nothing and sends nothing. No policy turns it on.
- Nothing is sent from screenshot runs or the demo, and nothing is counted or sent as SYSTEM, in Windows PE, during Windows setup or the Enrollment Status Page, or in a task sequence.

## Everything else stays on the PC

Reading another PC sends nothing to the author, to Microsoft or to GitHub: PolicyVice talks only to that PC. What it reads stays in the window, and is saved only if you take a snapshot or export. A password you type for another account is kept in memory for that connection and never saved. The list of Intune devices read from Graph is saved on this PC, in `IntuneDevices-<tenant>.json`, and is removed by Forget.

**Collect diagnostics** makes a zip on this PC and sends it nowhere. The zip is not masked: it has device names, user names, policy values and logs as they are, so look at it before you give it to anyone. PolicyVice deletes its working folder when you close the window.

What PolicyVice saves on the PC (settings, names from Intune, the list of Intune devices, the history of reads and, if you choose Stay signed in, the encrypted sign-in) stays on the PC. The list is in the README under [What is saved where](README.md#what-is-saved-where), and **Settings > Data and privacy** removes it.
