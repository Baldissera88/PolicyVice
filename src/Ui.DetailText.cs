namespace PolicyVice
{
    using System;
    using System.Collections.Generic;
    using System.Diagnostics;
    using System.Drawing;
    using System.Globalization;
    using System.IO;
    using System.Text;
    using System.Windows.Forms;

    // What the details pane says for a setting, an app or script, an event, a change and a profile: what happened, the likely
    // reason and what to do, then the facts and the evidence.
    public sealed partial class MainForm
    {
        // ---------- shared ----------

        static int FindingTone(string kind)
        {
            return kind == FindingKinds.Conflict || kind == FindingKinds.Error ? 2 : 1;
        }

        static int StateTone(int state)
        {
            if (state == ProfileStates.Succeeded) return 3;
            if (state == ProfileStates.Error) return 2;
            if (state == ProfileStates.Conflict) return 1;
            return 4;
        }

        // The likely reason and the next step for the finding that matters most on a setting.
        static void WhyAndWhat(PolicySetting p, bool mdmWins, out string why, out string what)
        {
            why = what = null;
            if (p.Has(FindingKinds.Error))
            {
                why = "Windows could not apply the value Intune sent. Usual causes: a value the device does not accept, a setting for a newer Windows build, or a component that is missing.";
                what = "Read the MDM event for this setting, fix the value in the Intune profile, then press Sync.";
            }
            else if (p.Has(FindingKinds.Conflict))
            {
                why = mdmWins
                    ? "MDM and Group Policy both set this. MDMWinsOverGP is on, so the MDM value wins on this device."
                    : "MDM and Group Policy both set this. MDMWinsOverGP is off, so the Group Policy value wins on this device.";
                what = "Set it in one place only. Remove it from the Group Policy object or from the Intune profile.";
            }
            else if (p.Has(FindingKinds.SetTwice))
            {
                why = "More than one Intune profile sets this, and Intune does not say which one wins.";
                what = "Keep one profile for this setting, or make the values the same.";
            }
            else if (p.Has(FindingKinds.Orphan))
            {
                why = "A profile that set it was removed or changed, or an enrollment was removed. Windows keeps the last value.";
                what = "If nothing should set it any more, it can stay. If you still want it, assign the profile again. Check the Enrollments tab for one that was removed.";
            }
            else if (p.Has(FindingKinds.Unmanaged))
            {
                why = "No Group Policy and no MDM setting claims this value. Often an app or an installer wrote it, or an old policy left it behind.";
                what = "Read the Source line. If it says which program wrote it, leave it. If it is left over from an old policy, remove the value.";
            }
        }

        static string Join(params string[] parts)
        {
            StringBuilder b = new StringBuilder();
            foreach (string s in parts)
            {
                if (string.IsNullOrEmpty(s)) continue;
                if (b.Length > 0) b.Append(" · ");
                b.Append(s);
            }
            return b.ToString();
        }

        string ProviderLabel(string id)
        {
            if (string.IsNullOrEmpty(id)) return null;
            string n = Names.ProviderLabel(snap, id);
            return n + "\n" + id;
        }

        // ---------- a setting ----------

        void ShowSetting(PolicySetting p)
        {
            UpdateCrumb();
            DetailView r = settingDetail;
            r.Reset();
            if (p == null)
            {
                r.Empty("Select a setting to see where it comes from, what is wrong with it and what to do.");
                r.Done();
                return;
            }
            Finding first = p.Findings.Count > 0 ? p.Findings[0] : null;
            foreach (Finding f in p.Findings) if (FindingTone(f.Kind) == 2) { first = f; break; }
            string pill = first != null ? first.Kind : p.Source;
            int tone = first != null ? FindingTone(first.Kind) : p.Source == Sources.Intune ? 5 : 4;
            r.Title(p.DisplayName, pill, tone, Join(p.AreaName, p.Scope, p.Layer));
            if (p.Findings.Count > 0)
            {
                StringBuilder said = new StringBuilder();
                foreach (Finding f in p.Findings)
                {
                    if (said.Length > 0) said.Append(' ');
                    said.Append(f.Message);
                }
                r.Story("What happened", said.ToString(), tone);
                string why, what;
                WhyAndWhat(p, snap != null && snap.MdmWinsOverGp, out why, out what);
                r.Story("Likely why", why, 0);
                r.Story("What to do", what, 5);
            }
            else
            {
                string set = "Set by " + p.Source + (string.IsNullOrEmpty(p.SourceDetail) ? "" : " (" + p.SourceDetail + ")") + " to " + (string.IsNullOrEmpty(p.DisplayValue) ? "an empty value" : p.DisplayValue) + ". Nothing is wrong with it.";
                r.Story("What happened", set, 3);
            }
            if (p.Profiles != null && p.Profiles.Count > 0)
            {
                r.Section("Intune profiles");
                foreach (ProfileRef pr in p.Profiles)
                    r.Line(pr.StateText ?? ProfileStates.Text(pr.State), StateTone(pr.State), pr.ProfileName + " · " + pr.Kind + (string.IsNullOrEmpty(pr.Value) ? "" : " = " + Txt.Short(pr.Value, 80)));
                if (ProfileMatcher.SetTwice(p))
                    r.Para(ProfileMatcher.ValuesDiffer(p) ? "These profiles give different values. Intune does not say which one wins, so check that they agree." : "More than one profile sets this. Remove one, so the setting has a single owner.", 1);
            }
            else if (p.Layer == Layers.Mdm && p.Source == Sources.Intune && !Governance.SignInOff && snap != null && snapFile == null)
            {
                r.Section("Intune profiles");
                r.Para(IntuneState.Has(snap)
                    ? "No profile that PolicyVice can read sets this. Template profiles and some endpoint security policies are not matched to single settings."
                    : "Sign in (top right) to see which Intune profile sets this.", 4);
            }
            r.Section("Setting");
            r.Kv("Value", p.Value, true);
            r.Kv("Meaning", p.ValueMeaning, false);
            r.Kv("Type", p.ValueKind, false);
            r.Kv("Source", p.Source + (string.IsNullOrEmpty(p.SourceDetail) ? "" : " · " + p.SourceDetail), false);
            r.Kv("Scope", p.Scope + (!string.IsNullOrEmpty(p.UserName) ? " · " + p.UserName : ""), false);
            r.Kv("Group Policy", string.IsNullOrEmpty(p.GroupPolicyName) ? null : p.GroupPolicyName + (string.IsNullOrEmpty(p.GroupPolicyPath) ? "" : "\n" + p.GroupPolicyPath), false);
            if (p.Contributions.Count > 0)
            {
                r.Section("Who sets it");
                foreach (Contribution c in p.Contributions)
                    r.Line(c.Wins ? "Wins" : "Also", c.Wins ? 3 : 4, c.Source + " · " + c.Detail + (string.IsNullOrEmpty(c.Value) ? "" : " = " + Txt.Short(c.Value, 200)));
            }
            if (!string.IsNullOrEmpty(p.Description))
            {
                r.Section("Description");
                r.Para(p.Description.Trim(), 0);
            }
            StringBuilder ev = new StringBuilder();
            AppendEvidence(ev, "Name", p.Area + (p.Layer == Layers.Mdm ? "/" : "\\") + p.Name);
            AppendEvidence(ev, "CSP URI", p.CspUri);
            AppendEvidence(ev, "Registry", Names.PathLabel(snap, p.RegistryPath));
            AppendEvidence(ev, "Winning provider", p.WinningProvider == null ? null : ProviderLabel(p.WinningProvider).Replace("\n", "  "));
            AppendEvidence(ev, "User SID", p.UserSid);
            r.Evidence("Evidence", ev.ToString());
            if (p.Layer == Layers.Mdm || p.Has(FindingKinds.Error))
            {
                DateTime? when = null;
                if (snap != null)
                    foreach (MdmError e in snap.Errors)
                        if (string.Equals(e.Area, p.Area, StringComparison.OrdinalIgnoreCase) && string.Equals(e.Name, p.Name, StringComparison.OrdinalIgnoreCase) && (!when.HasValue || e.Time > when.Value)) when = e.Time;
                string name = p.Name;
                DateTime? at = when;
                r.SetLogVice(delegate { OpenInLogViceAt(new string[] { LogViceLink.MdmAdmin }, name, at); });
            }
            r.Done();
        }

        static void AppendEvidence(StringBuilder b, string label, string value)
        {
            if (string.IsNullOrEmpty(value)) return;
            if (b.Length > 0) b.Append("\n");
            b.Append(label).Append(":  ").Append(value);
        }

        // ---------- an app, script or remediation ----------

        void ShowIme(ImeItem i)
        {
            UpdateCrumb();
            DetailView r = imeDetail;
            r.Reset();
            if (i == null)
            {
                r.Empty(snap != null && snap.Intune.Count == 0
                    ? "The Intune Management Extension has no apps or scripts on this device. Win32 apps, platform scripts and remediations appear here once Intune assigns them and the extension has run."
                    : "Select an app or script to see what happened and what to do.");
                r.Done();
                return;
            }
            long? code = ImeCodes.Parse(i.ErrorCode);
            bool gone = i.Deleted;
            r.Title(ImeName(i) ?? "", i.Failed ? "Failed" : "OK", i.Failed ? 2 : 3, Join(i.Kind, i.Status));
            if (i.Failed)
            {
                string said = (i.Kind ?? "This item") + " did not finish: " + (string.IsNullOrEmpty(i.Status) ? "failed" : i.Status.ToLowerInvariant()) + ".";
                if (code.HasValue && code.Value != 0) said += " Error " + ImeCodes.Format(code.Value) + ".";
                r.Story("What happened", said, 2);
                string why = code.HasValue ? ImeCodes.Hint(code.Value) ?? ImeCodes.Meaning(code.Value) : null;
                if (gone) why = "The " + (i.Kind ?? "item").ToLowerInvariant() + " no longer exists in Intune, but this device still remembers it.";
                if (why == null) why = "The extension reported a failure and no more detail. The log has the attempt.";
                r.Story("Likely why", why, 0);
                string what;
                if (gone) what = "Nothing to fix in Intune. It goes away when the extension cleans up its state.";
                else if (i.Kind == ImeKinds.Win32App) what = "In Intune, check the app's detection rule, install command and requirements. Open the log in LogVice to see the install attempt.";
                else if (i.Kind == ImeKinds.PlatformScript) what = "Run the script by hand in the same context (user or SYSTEM), look at its exit code and fix it in Intune.";
                else if (i.Kind == ImeKinds.Remediation) what = "Check the output of the detection script and of the remediation script, and fix the one that fails.";
                else what = "Open the log in LogVice to see what the extension did.";
                r.Story("What to do", what, 5);
            }
            else
                r.Story("What happened", (i.Kind ?? "This item") + (string.IsNullOrEmpty(i.Status) ? " reported success." : ": " + i.Status + "."), 3);
            r.Section("Details");
            r.Kv("Error code", i.ErrorCode, true);
            r.Kv("Time", ImeTime(i), false);
            r.Kv("User", i.User, false);
            r.Kv("Assignment", i.Assignment, false);
            StringBuilder ev = new StringBuilder();
            AppendEvidence(ev, "ID", i.Id);
            AppendEvidence(ev, "Registry", Names.PathLabel(snap, i.RegistryPath));
            if (!string.IsNullOrEmpty(i.Detail))
            {
                if (ev.Length > 0) ev.Append("\n\n");
                ev.Append(i.Detail.Trim());
            }
            r.Evidence("Evidence", ev.ToString());
            string find = i.Id;
            r.SetLogVice(delegate { OpenInLogViceAt(LogViceLink.ImeLogs(), find, null); });
            r.Done();
        }

        // ---------- an MDM event ----------

        void ShowEvent(MdmError e)
        {
            UpdateCrumb();
            DetailView r = eventDetail;
            r.Reset();
            if (e == null)
            {
                r.Empty("Select an event to see what it means and what to do.");
                r.Done();
                return;
            }
            bool err = e.Level == "Error";
            string setting = e.Setting;
            r.Title(string.IsNullOrEmpty(setting) ? "Event " + e.EventId : setting, e.Level, err ? 2 : e.Level == "Warning" ? 1 : 4, "Event " + e.EventId + " · " + e.Time.ToString("yyyy-MM-dd HH:mm:ss", Inv));
            string said = !string.IsNullOrEmpty(e.Result) ? e.Result : Txt.Short(e.Message, 200);
            r.Story("What happened", "Windows could not apply " + (string.IsNullOrEmpty(setting) ? "a setting" : setting) + ". " + said, err ? 2 : 1);
            r.Story("Likely why", "Intune sent a value or a setting that this device does not accept, or the setting needs something this Windows build does not have. The result text above says which.", 0);
            r.Story("What to do", "Check the value in the Intune profile that sets it, then press Sync. If the error comes back, open the event in LogVice to see the full text.", 5);
            if (snap != null && e.Area != null)
            {
                foreach (PolicySetting p in snap.Settings)
                    if (p.Layer == Layers.Mdm && p.Scope == e.Scope && string.Equals(p.Area, e.Area, StringComparison.OrdinalIgnoreCase) && string.Equals(p.Name, e.Name, StringComparison.OrdinalIgnoreCase))
                    {
                        r.Section("The setting now");
                        r.Kv("Value", p.Value, true);
                        r.Kv("Source", p.Source, false);
                    }
            }
            StringBuilder ev = new StringBuilder();
            AppendEvidence(ev, "CSP URI", e.CspUri);
            AppendEvidence(ev, "Result", e.Result);
            if (ev.Length > 0) ev.Append("\n\n");
            ev.Append((e.Message ?? "").Trim());
            r.Evidence("Event text", ev.ToString());
            string find = e.Name;
            DateTime at = e.Time;
            r.SetLogVice(delegate { OpenInLogViceAt(new string[] { LogViceLink.MdmAdmin }, find, at); });
            r.Done();
        }

        // ---------- a change ----------

        void ShowChange(Change c)
        {
            UpdateCrumb();
            DetailView r = changeDetail;
            r.Reset();
            if (c == null)
            {
                r.Empty(comparison == null
                    ? "Turn on Watch to record every change to the policy registry keys, with the MDM events around it. Or use Compare to compare with a saved snapshot."
                    : "Select a change to see the details.");
                r.Done();
                return;
            }
            int tone = c.Kind == Differ.Removed ? 2 : c.Kind == Differ.Added ? 3 : 1;
            r.Title(c.Setting, c.Kind, tone, c.Time.ToString("yyyy-MM-dd HH:mm:ss", Inv));
            string said;
            if (c.Kind == Differ.Added) said = "A new value appeared: " + c.NewValue + ".";
            else if (c.Kind == Differ.Removed) said = "The value " + c.OldValue + " is gone.";
            else if (c.Kind == Differ.Changed) said = "The value went from " + c.OldValue + " to " + c.NewValue + ".";
            else said = "The value is the same, but its source changed" + (c.OldSource != null && c.NewSource != null ? " from " + c.OldSource + " to " + c.NewSource : "") + ".";
            r.Story("What happened", said, tone);
            bool err = false;
            foreach (MdmError e in c.Events) if (e.Level == "Error") err = true;
            r.Story("Likely why", c.Events.Count > 0
                ? "MDM events were written within 2 minutes of the change, so a sync or a policy refresh probably caused it."
                : "No MDM event was written near this time. A person, a script or an app may have changed it.", 0);
            r.Story("What to do", err
                ? "Read the events below. An error means Windows refused part of what Intune sent."
                : "If this was expected, nothing to do. If not, look at what ran at this time.", 5);
            r.Section("Change");
            r.Kv("Before", Names.Named(snap, c.OldValue), true);
            r.Kv("After", Names.Named(snap, c.NewValue), true);
            r.Kv("Source", c.OldSource == c.NewSource || c.OldSource == null ? c.NewSource : c.NewSource == null ? c.OldSource : c.OldSource + " → " + c.NewSource, false);
            if (c.Events.Count > 0)
            {
                r.Section("MDM events within 2 minutes");
                foreach (MdmError e in c.Events)
                    r.Line(e.EventId + " " + e.Level, e.Level == "Error" ? 2 : 1, e.Time.ToString("HH:mm:ss", Inv) + " " + (e.CspUri ?? "") + " " + (e.Result ?? ""));
            }
            StringBuilder ev = new StringBuilder();
            AppendEvidence(ev, "Name", Names.Named(snap, c.Area + (c.Layer == Layers.Mdm ? "/" : "\\") + c.Name));
            AppendEvidence(ev, "Registry", Names.PathLabel(snap, c.RegistryPath));
            r.Evidence("Evidence", ev.ToString());
            DateTime at = c.Time;
            r.SetLogVice(delegate { OpenInLogViceAt(new string[] { LogViceLink.MdmAdmin }, null, at); });
            r.Done();
        }

        // ---------- an Intune profile ----------

        void ShowProfile(IntuneProfile p)
        {
            UpdateCrumb();
            DetailView r = profileDetail;
            bProfileShow.Enabled = p != null && p.MatchedSettings > 0;
            r.Reset();
            if (p == null)
            {
                r.Empty(snap != null && snap.IntuneProfiles.Count > 0
                    ? "Select a profile to see how it applies to this device."
                    : "These are the profiles Intune says apply to this device, with their state. PolicyVice matches the settings of each profile to the settings it reads here.");
                r.Done();
                return;
            }
            r.Title(p.Name ?? "", p.StateText ?? "", StateTone(p.State), p.Kind);
            if (p.State == ProfileStates.Error)
            {
                r.Story("What happened", "Intune says this profile failed on this device.", 2);
                r.Story("Likely why", "One or more settings in it could not be applied. The device reports which, but Intune shows it in the portal, not here.", 0);
                r.Story("What to do", "Open the profile in the Intune portal and look at the per-setting status. Show its settings lists what PolicyVice read from it.", 5);
            }
            else if (p.State == ProfileStates.Conflict)
            {
                r.Story("What happened", "Intune says this profile conflicts with another one on this device.", 1);
                r.Story("Likely why", "Two profiles set the same setting to different values.", 0);
                r.Story("What to do", "Find the other profile and keep the setting in one of them.", 5);
            }
            else if (p.State == ProfileStates.Succeeded)
                r.Story("What happened", "Intune says this profile applied.", 3);
            r.Section("Profile");
            r.Kv("Last report", ProfileView.LastReport(p), false);
            r.Kv("User", p.User, false);
            r.Section("Settings on this device");
            List<PolicySetting> mine = ProfileView.SettingsOf(snap, p.Id);
            if (mine.Count == 0)
                r.Para(p.Kind == ProfileKinds.Template
                    ? "PolicyVice does not match template profiles to single settings, so none are listed. Intune shows their settings."
                    : "No setting that PolicyVice read on this device is set by this profile. It may set things PolicyVice does not read.", 4);
            else
            {
                foreach (PolicySetting s in mine)
                {
                    string value = null;
                    foreach (ProfileRef pr in s.Profiles) if (string.Equals((pr.ProfileId ?? "").Trim('{', '}'), (p.Id ?? "").Trim('{', '}'), StringComparison.OrdinalIgnoreCase)) { value = pr.Value; break; }
                    r.Line(s.Has(FindingKinds.SetTwice) ? "Twice" : "Set", s.Has(FindingKinds.SetTwice) ? 1 : 4, s.DisplayName + (string.IsNullOrEmpty(value) ? "" : " = " + Txt.Short(value, 60)));
                }
            }
            r.Evidence("Evidence", "ID:  " + p.Id);
            r.Done();
        }

        // ---------- LogVice at the place that matters ----------

        // Opens LogVice on the targets. LogVice 2 and later also take --find and --time: it lands on the row with the text or the
        // time. An older LogVice only gets the targets.
        void OpenInLogViceAt(string[] targets, string find, DateTime? time)
        {
            if (targets == null || targets.Length == 0) return;
            if (remote != null) { Status(RemoteView.ReasonLogVice(remote.Computer)); return; }
            string exe = LogViceLink.Find();
            if (exe == null)
            {
                DialogResult r = MessageBox.Show(this, "LogVice was not found on this computer. Do you want to locate LogVice.exe?", "PolicyVice", MessageBoxButtons.YesNo, MessageBoxIcon.Question);
                if (r != DialogResult.Yes) return;
                exe = LocateLogVice();
                if (exe == null) return;
            }
            try
            {
                StringBuilder args = new StringBuilder();
                foreach (string t in targets)
                {
                    if (string.IsNullOrEmpty(t)) continue;
                    if (args.Length > 0) args.Append(' ');
                    args.Append(QuoteArg(t.TrimEnd('\\').StartsWith("-", StringComparison.Ordinal) ? ".\\" + t : t.TrimEnd('\\')));
                }
                if (LogViceKnowsJump(exe))
                {
                    if (time.HasValue) args.Append(" --time ").Append(QuoteArg(time.Value.ToString("yyyy-MM-dd HH:mm:ss", Inv)));
                    if (!string.IsNullOrEmpty(find) && find.IndexOfAny(new char[] { '\r', '\n' }) < 0) args.Append(" --find ").Append(QuoteArg(find));
                    string theme = Palettes.Find(Theme.SavedName()) == null ? null : Theme.SavedName().Trim().ToLowerInvariant();
                    if (theme != null) args.Append(" --theme ").Append(theme);
                }
                ProcessStartInfo psi = new ProcessStartInfo(exe, args.ToString());
                psi.UseShellExecute = false;
                Process.Start(psi);
                List<string> names = new List<string>();
                foreach (string t in targets) names.Add(t.StartsWith("evt:") ? t.Substring(4) : Path.GetFileName(t));
                Status("Opened in LogVice: " + string.Join(", ", names.ToArray()));
            }
            catch (Exception ex) { Fail(ex); }
        }

        // LogVice 2.0.0 is the first version with --line, --time, --find and --theme.
        static bool LogViceKnowsJump(string exe)
        {
            try { return FileVersionInfo.GetVersionInfo(exe).FileMajorPart >= 2; }
            catch (Exception) { return false; }
        }

        // One argument the way CommandLineToArgvW reads it back.
        static string QuoteArg(string value)
        {
            StringBuilder sb = new StringBuilder();
            sb.Append('"');
            int slashes = 0;
            foreach (char c in value ?? "")
            {
                if (c == '\\') { slashes++; continue; }
                if (c == '"') { sb.Append('\\', slashes * 2 + 1); sb.Append('"'); }
                else { sb.Append('\\', slashes); sb.Append(c); }
                slashes = 0;
            }
            sb.Append('\\', slashes * 2);
            sb.Append('"');
            return sb.ToString();
        }
    }
}
