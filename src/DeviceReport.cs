namespace PolicyVice
{
    using System;
    using System.Collections.Generic;
    using System.Diagnostics;
    using System.Globalization;
    using System.IO;
    using System.Net;
    using System.Text;

    // Export > Device report: one clean page to hand to a customer or attach to a ticket. The answer first, the key figures, the
    // findings, the Intune profiles with problems, the failed apps and scripts, and the settings by area.
    // IDs, links and e-mail addresses are masked as in Copy for ticket. The page holds no script and loads nothing from the network.
    public static class DeviceReport
    {
        const int MaxRows = 40;
        const int MaxAreas = 60;
        static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

        // One sentence that says how the device stands.
        public static string Answer(Snapshot s)
        {
            int conflicts = s.Count(FindingKinds.Conflict), errors = s.Count(FindingKinds.Error), orphans = s.Count(FindingKinds.Orphan);
            int failed = 0, badProfiles = 0;
            foreach (ImeItem i in s.Intune) if (i != null && i.Failed) failed++;
            foreach (IntuneProfile p in s.IntuneProfiles) if (p != null && p.IsProblem) badProfiles++;
            List<string> parts = new List<string>();
            if (conflicts > 0) parts.Add(Plural(conflicts, "conflict"));
            if (errors > 0) parts.Add(Plural(errors, "setting with an error", "settings with errors"));
            if (failed > 0) parts.Add(Plural(failed, "failed app or script", "failed apps and scripts"));
            if (badProfiles > 0) parts.Add(Plural(badProfiles, "Intune profile with a problem", "Intune profiles with problems"));
            if (orphans > 0) parts.Add(Plural(orphans, "setting left behind", "settings left behind"));
            if (parts.Count == 0) return "Nothing needs attention on this device.";
            return string.Join(", ", parts.ToArray()) + (parts.Count == 1 ? " needs" : " need") + " attention.";
        }

        public static string Html(Snapshot s)
        {
            if (s == null) throw new ArgumentNullException("s");
            StringBuilder b = new StringBuilder();
            b.Append("<!doctype html><html lang=\"en\"><head><meta charset=\"utf-8\">").Append(Report.Csp);
            b.Append("<title>").Append(T("Device report - " + s.Computer)).Append("</title><style>");
            b.Append("body{margin:0;color:#111418;font:13px/1.45 'Segoe UI',system-ui,sans-serif}main{max-width:900px;margin:0 auto;padding:28px 24px}");
            b.Append("h1{font-size:22px;margin:0 0 2px}h2{font-size:15px;margin:24px 0 8px;border-bottom:1px solid #DCE1E8;padding-bottom:4px}");
            b.Append(".answer{font-size:17px;margin:14px 0}.meta{color:#6E7580}.figs{display:flex;flex-wrap:wrap;gap:8px}.fig{border:1px solid #DCE1E8;border-radius:6px;padding:6px 12px;min-width:90px}");
            b.Append(".fig b{display:block;font-size:20px}.fig span{color:#6E7580;font-size:11px}.bad b{color:#C42B1C}table{border-collapse:collapse;width:100%;font-size:12px}");
            b.Append("th,td{text-align:left;padding:4px 8px;border-bottom:1px solid #E6E9EE;vertical-align:top}th{color:#454B54}footer{margin-top:28px;color:#6E7580;font-size:11px}");
            b.Append("@media print{main{padding:0}h2{break-after:avoid}tr{break-inside:avoid}}</style></head><body><main>");

            b.Append("<h1>Device report</h1><div class=\"meta\">").Append(T(s.Computer)).Append(" &middot; ").Append(T(s.OsVersion))
             .Append(" &middot; ").Append(H(s.TakenUtc.ToLocalTime().ToString("yyyy-MM-dd HH:mm", Inv))).Append("</div>");
            b.Append("<p class=\"answer\">").Append(H(Answer(s))).Append("</p>");

            int failed = 0;
            foreach (ImeItem i in s.Intune) if (i != null && i.Failed) failed++;
            b.Append("<div class=\"figs\">");
            Fig(b, s.CountLayer(Layers.Mdm), "MDM settings", false);
            Fig(b, s.CountSource(Sources.GroupPolicy), "Group Policy values", false);
            Fig(b, s.IntuneProfiles.Count, "Intune profiles", false);
            Fig(b, s.Count(FindingKinds.Conflict), "Conflicts", true);
            Fig(b, s.Count(FindingKinds.Error), "Errors", true);
            Fig(b, failed, "Failed apps and scripts", true);
            Fig(b, s.Count(FindingKinds.Orphan), "Left behind", false);
            b.Append("</div>");

            string[] keys = { "Join type", "Last successful sync", "Windows" };
            b.Append("<h2>The device</h2><table>");
            Row(b, "Computer", s.Computer);
            Row(b, "Windows", s.Device == null ? s.OsVersion : (s.Device.Get("Windows") ?? s.OsVersion));
            foreach (string k in keys) if (k != "Windows" && s.Device != null) Row(b, k, s.Device.Get(k));
            if (s.IntuneDevice != null)
            {
                Row(b, "Compliance (Intune)", s.IntuneDevice.ComplianceText);
                if (s.IntuneDevice.LastSyncUtc != DateTime.MinValue) Row(b, "Last check-in (Intune)", s.IntuneDevice.LastSyncUtc.ToLocalTime().ToString("yyyy-MM-dd HH:mm", Inv));
            }
            b.Append("</table>");

            List<string[]> findings = new List<string[]>();
            foreach (PolicySetting p in s.Settings)
                foreach (Finding f in p.Findings)
                    if (f.Kind != FindingKinds.Overlap) findings.Add(new string[] { f.Kind, p.DisplayName, Txt.Short(f.Message, 220) });
            if (findings.Count > 0)
            {
                b.Append("<h2>Findings</h2><table><tr><th>Kind</th><th>Setting</th><th>What</th></tr>");
                for (int i = 0; i < findings.Count && i < MaxRows; i++)
                    b.Append("<tr><td>").Append(T(findings[i][0])).Append("</td><td>").Append(T(findings[i][1])).Append("</td><td>").Append(T(findings[i][2])).Append("</td></tr>");
                b.Append("</table>");
                More(b, findings.Count);
            }

            List<IntuneProfile> bad = new List<IntuneProfile>();
            foreach (IntuneProfile p in s.IntuneProfiles) if (p.IsProblem) bad.Add(p);
            if (bad.Count > 0)
            {
                b.Append("<h2>Intune profiles with problems</h2><table><tr><th>Profile</th><th>Kind</th><th>State</th></tr>");
                for (int i = 0; i < bad.Count && i < MaxRows; i++)
                    b.Append("<tr><td>").Append(T(bad[i].Name)).Append("</td><td>").Append(T(bad[i].Kind)).Append("</td><td>").Append(T(bad[i].StateText)).Append("</td></tr>");
                b.Append("</table>");
                More(b, bad.Count);
            }

            List<ImeItem> fails = new List<ImeItem>();
            foreach (ImeItem i in s.Intune) if (i != null && i.Failed) fails.Add(i);
            if (fails.Count > 0)
            {
                b.Append("<h2>Failed apps and scripts</h2><table><tr><th>Name</th><th>Kind</th><th>Status</th><th>Code</th></tr>");
                for (int i = 0; i < fails.Count && i < MaxRows; i++)
                    b.Append("<tr><td>").Append(T(fails[i].DisplayName)).Append("</td><td>").Append(T(fails[i].Kind)).Append("</td><td>").Append(T(fails[i].Status)).Append("</td><td>").Append(T(fails[i].ErrorCode)).Append("</td></tr>");
                b.Append("</table>");
                More(b, fails.Count);
            }

            SortedDictionary<string, int[]> areas = new SortedDictionary<string, int[]>(StringComparer.OrdinalIgnoreCase);
            foreach (PolicySetting p in s.Settings)
            {
                string a = string.IsNullOrEmpty(p.AreaName) ? "(none)" : p.AreaName;
                int[] n;
                if (!areas.TryGetValue(a, out n)) { n = new int[2]; areas[a] = n; }
                n[0]++;
                if (p.Findings.Count > 0) n[1]++;
            }
            if (areas.Count > 0)
            {
                b.Append("<h2>Settings by area</h2><table><tr><th>Area</th><th>Settings</th><th>With findings</th></tr>");
                int shown = 0;
                foreach (KeyValuePair<string, int[]> kv in areas)
                {
                    if (shown++ >= MaxAreas) break;
                    b.Append("<tr><td>").Append(T(kv.Key)).Append("</td><td>").Append(kv.Value[0]).Append("</td><td>").Append(kv.Value[1] == 0 ? "" : kv.Value[1].ToString(Inv)).Append("</td></tr>");
                }
                b.Append("</table>");
                More(b, areas.Count, MaxAreas);
            }

            b.Append("<footer>Made with PolicyVice ").Append(H(s.ToolVersion ?? "")).Append(" by Daniel L. Baldissera. IDs, links and e-mail addresses are left out of this report.</footer></main></body></html>");
            return b.ToString();
        }

        // ---- PDF with Microsoft Edge ----

        static readonly string[] EdgePaths =
        {
            @"%ProgramFiles(x86)%\Microsoft\Edge\Application\msedge.exe",
            @"%ProgramFiles%\Microsoft\Edge\Application\msedge.exe",
        };

        // The path of msedge.exe, or null when Microsoft Edge is not on this PC. exists is replaced in the tests.
        public static string FindEdge(Func<string, bool> exists)
        {
            foreach (string p in EdgePaths)
            {
                string full = Environment.ExpandEnvironmentVariables(p);
                if (full.IndexOf('%') < 0 && exists(full)) return full;
            }
            return null;
        }

        // The command line of msedge.exe that prints a local page to a PDF file.
        public static string PdfArguments(string htmlPath, string pdfPath)
        {
            Uri page = new Uri(Path.GetFullPath(htmlPath));
            return "--headless --disable-gpu --no-pdf-header-footer --print-to-pdf=\"" + Path.GetFullPath(pdfPath).Replace("\"", "") + "\" \"" + page.AbsoluteUri + "\"";
        }

        // Prints the saved HTML page to a PDF with Edge. False with a plain reason when Edge is missing or does not finish in 60 seconds.
        public static bool TryPdf(string htmlPath, string pdfPath, out string error)
        {
            error = null;
            string edge = FindEdge(File.Exists);
            if (edge == null) { error = "Microsoft Edge was not found, so only the HTML page was saved."; return false; }
            try
            {
                ProcessStartInfo psi = new ProcessStartInfo(edge, PdfArguments(htmlPath, pdfPath));
                psi.UseShellExecute = false;
                psi.CreateNoWindow = true;
                if (File.Exists(pdfPath)) File.Delete(pdfPath);
                using (Process p = Process.Start(psi))
                {
                    if (!p.WaitForExit(60000))
                    {
                        try { p.Kill(); } catch (Exception) { }
                        error = "Microsoft Edge did not finish the PDF in 60 seconds.";
                        return false;
                    }
                }
                if (!File.Exists(pdfPath)) { error = "Microsoft Edge did not write the PDF."; return false; }
                return true;
            }
            catch (Exception ex)
            {
                error = "The PDF could not be made: " + Txt.Short(ex.Message, 120);
                return false;
            }
        }

        static void Fig(StringBuilder b, int n, string label, bool bad)
        {
            b.Append("<div class=\"fig").Append(bad && n > 0 ? " bad" : "").Append("\"><b>").Append(n.ToString(Inv)).Append("</b><span>").Append(H(label)).Append("</span></div>");
        }

        static void Row(StringBuilder b, string label, string value)
        {
            if (string.IsNullOrEmpty(value)) return;
            b.Append("<tr><th>").Append(H(label)).Append("</th><td>").Append(T(value)).Append("</td></tr>");
        }

        static void More(StringBuilder b, int total)
        {
            More(b, total, MaxRows);
        }

        static void More(StringBuilder b, int total, int shown)
        {
            if (total > shown) b.Append("<p class=\"meta\">").Append(total - shown).Append(" more are in the PolicyVice window.</p>");
        }

        static string H(string v)
        {
            return WebUtility.HtmlEncode(v ?? "");
        }

        // Text from the device or from Intune: IDs, links and addresses masked, then escaped.
        static string T(string v)
        {
            return H(Feedback.Scrub(v ?? "", null));
        }

        static string Plural(int n, string one)
        {
            return Plural(n, one, one + "s");
        }

        static string Plural(int n, string one, string many)
        {
            return n.ToString(Inv) + " " + (n == 1 ? one : many);
        }
    }
}
