# Privacy policy

PolicyVice reads policy on the device it runs on. It sends nothing to the author, has no telemetry and no tracking.

It only connects to these places, and each can be turned off:

| What | Where | When | Turn it off |
|---|---|---|---|
| Update check | `api.github.com` and `github.com` | A few seconds after start and every 6 hours while open. Only the request for the latest release is sent, nothing about you or the device. | **Settings > Updates > Check for updates**, or the policy `DisableUpdateCheck` |
| Download of an update | `github.com` | Only when you press **Install** | **Settings > Updates**, or the policy `DisableUpdateInstall` |
| Intune names, profiles and device details | `login.microsoftonline.com` and `graph.microsoft.com` | Only after you press **Sign in** with your own work account. Read-only. | Do not sign in, or the policy `DisableSignIn` |
| Report a problem, Suggest a feature, Tell the author | Your web browser opens `github.com` | Only when you press one of them. You see the text before you send it, and names, IDs and links are removed from it. | Do not press them |

Microsoft's and GitHub's own privacy statements apply to those connections: [Microsoft Privacy Statement](https://www.microsoft.com/privacy/privacystatement) and [GitHub General Privacy Statement](https://docs.github.com/site-policy/privacy-policies/github-general-privacy-statement).

What PolicyVice saves on the PC (settings, names from Intune, the history of reads and, if you choose Stay signed in, the encrypted sign-in) stays on the PC. The list is in the README under [What is saved where](README.md#what-is-saved-where), and **Settings > Data and privacy** removes it.
