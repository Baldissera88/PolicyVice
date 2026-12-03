# Privacy policy

PolicyVice reads policy on the device it runs on. It sends nothing to the author, has no telemetry and no tracking.

It only connects to these places, and each can be turned off:

| What | Where | When | Turn it off |
|---|---|---|---|
| Update check | `api.github.com` and `github.com` | A few seconds after start and every 6 hours while open. Only the request for the latest release is sent, nothing about you or the device. | **Settings > Updates > Check for updates**, or the policy `DisableUpdateCheck` |
| Download of an update | `github.com` | Only when you press **Install** | **Settings > Updates**, or the policy `DisableUpdateInstall` |
| Intune names, profiles and device details | `login.microsoftonline.com` and `graph.microsoft.com` | Only after you press **Sign in** with your own work account. Read-only. | Do not sign in, or the policy `DisableSignIn` |
| Intune device list and device details | `graph.microsoft.com` | Only after you sign in and open the Devices tab. Read-only. | Do not sign in, or the policy `DisableSignIn` |
| Another PC | The PC you name, on your own network or VPN | Only when you press **Connect** in Connect to a PC. Read-only. | Do not connect |
| Report a problem, Suggest a feature, Tell the author | Your web browser opens `github.com` | Only when you press one of them. You see the text before you send it, and names, IDs and links are removed from it. | Do not press them |

Microsoft's and GitHub's own privacy statements apply to those connections: [Microsoft Privacy Statement](https://www.microsoft.com/privacy/privacystatement) and [GitHub General Privacy Statement](https://docs.github.com/site-policy/privacy-policies/github-general-privacy-statement).

Reading another PC sends nothing to the author, to Microsoft or to GitHub: PolicyVice talks only to that PC. What it reads stays in the window, and is saved only if you take a snapshot or export. A password you type for another account is kept in memory for that connection and never saved. The list of Intune devices read from Graph is saved on this PC, in `IntuneDevices-<tenant>.json`, and is removed by Forget.

What PolicyVice saves on the PC (settings, names from Intune, the list of Intune devices, the history of reads and, if you choose Stay signed in, the encrypted sign-in) stays on the PC. The list is in the README under [What is saved where](README.md#what-is-saved-where), and **Settings > Data and privacy** removes it.
