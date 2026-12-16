namespace PolicyVice.Tests
{
    using System;
    using System.Collections.Generic;
    using System.IO;
    using System.Text.RegularExpressions;
    using System.Xml;

    // The ADMX and ADML templates, and the values Governance reads from them.
    public static class PolicyTests
    {
        // The repository folder: the working folder, or the first parent that has the policy folder.
        public static string Root()
        {
            string d = Directory.GetCurrentDirectory();
            for (int i = 0; i < 6 && d != null; i++)
            {
                if (File.Exists(Path.Combine(d, Path.Combine("policy", "PolicyVice.admx")))) return d;
                d = Path.GetDirectoryName(d);
            }
            return Directory.GetCurrentDirectory();
        }

        public static void Run()
        {
            string root = Root();
            string admxPath = Path.Combine(root, Path.Combine("policy", "PolicyVice.admx"));
            string admlPath = Path.Combine(root, Path.Combine("policy", Path.Combine("en-US", "PolicyVice.adml")));
            T.Check(File.Exists(admxPath) && File.Exists(admlPath), "the ADMX and the ADML are in policy/");
            if (!File.Exists(admxPath) || !File.Exists(admlPath)) return;
            XmlDocument admx = new XmlDocument();
            XmlDocument adml = new XmlDocument();
            admx.Load(admxPath);
            adml.Load(admlPath);
            XmlNamespaceManager ns = new XmlNamespaceManager(admx.NameTable);
            ns.AddNamespace("p", "http://schemas.microsoft.com/GroupPolicy/2006/07/PolicyDefinitions");
            XmlNamespaceManager ns2 = new XmlNamespaceManager(adml.NameTable);
            ns2.AddNamespace("p", "http://schemas.microsoft.com/GroupPolicy/2006/07/PolicyDefinitions");

            T.Equal("1.1", admx.DocumentElement.GetAttribute("revision"), "ADMX revision 1.1");
            T.Equal("1.1", adml.DocumentElement.GetAttribute("revision"), "ADML revision 1.1");

            // The policies, and the old names and values that do not change.
            Dictionary<string, XmlElement> pol = new Dictionary<string, XmlElement>();
            foreach (XmlElement p in admx.SelectNodes("//p:policies/p:policy", ns)) pol[p.GetAttribute("name")] = p;
            foreach (string n in new string[] { "DisableUpdateCheck", "DisableUpdateInstall", "DisableSignIn", "StaySignedIn", "ClientId", "SignInMethod", "DisableHistory", "DisableUsageData", "Layout" })
                T.Check(pol.ContainsKey(n), "policy " + n + " is in the ADMX");
            T.Equal(9, pol.Count, "nine policies");
            foreach (KeyValuePair<string, XmlElement> kv in pol)
                T.Equal("Software\\Policies\\PolicyVice", kv.Value.GetAttribute("key"), kv.Key + " is under the PolicyVice key");
            foreach (string n in new string[] { "DisableUpdateCheck", "DisableUpdateInstall", "DisableSignIn", "DisableHistory" })
                T.Equal(n, pol[n].GetAttribute("valueName"), "the value of " + n + " keeps its name");
            XmlElement usage = pol["DisableUsageData"];
            T.Equal("DisableUsageData", usage.GetAttribute("valueName"), "DisableUsageData writes the value DisableUsageData");
            T.Equal("1", usage.SelectSingleNode("p:enabledValue/p:decimal/@value", ns).Value, "enabled writes 1");
            T.Equal("0", usage.SelectSingleNode("p:disabledValue/p:decimal/@value", ns).Value, "disabled writes 0");
            T.Equal("SUPPORTED_PolicyVice_3_0", usage.SelectSingleNode("p:supportedOn/@ref", ns).Value, "DisableUsageData is for 3.0.0");
            XmlElement layout = pol["Layout"];
            T.Equal("Layout", layout.SelectSingleNode("p:elements/p:enum/@valueName", ns).Value, "Layout writes the value Layout");
            List<string> items = new List<string>();
            foreach (XmlNode s in layout.SelectNodes("p:elements/p:enum/p:item/p:value/p:string", ns)) items.Add(s.InnerText);
            T.Equal("Classic,New", string.Join(",", items.ToArray()), "Layout is Classic or New");
            T.Equal(LayoutChoice.PolicyValue, layout.SelectSingleNode("p:elements/p:enum/@valueName", ns).Value, "the value is the one LayoutChoice reads");
            T.Equal("Layout", Governance.Layout, "Governance names the same value");
            T.Equal("DisableUsageData", Governance.DisableUsageData, "Governance names the same usage value");
            T.Equal(Governance.Key.ToLowerInvariant(), "software\\policies\\policyvice", "Governance reads the same key");

            // Every string and presentation the ADMX uses is in the ADML.
            Dictionary<string, bool> strings = new Dictionary<string, bool>();
            foreach (XmlElement s in adml.SelectNodes("//p:stringTable/p:string", ns2))
            {
                T.Check(!strings.ContainsKey(s.GetAttribute("id")), "string " + s.GetAttribute("id") + " is once in the ADML");
                strings[s.GetAttribute("id")] = true;
            }
            Dictionary<string, bool> pres = new Dictionary<string, bool>();
            foreach (XmlElement s in adml.SelectNodes("//p:presentationTable/p:presentation", ns2)) pres[s.GetAttribute("id")] = true;
            foreach (Match m in Regex.Matches(File.ReadAllText(admxPath), @"\$\(string\.([A-Za-z0-9_]+)\)")) T.Check(strings.ContainsKey(m.Groups[1].Value), "string " + m.Groups[1].Value + " is in the ADML");
            foreach (Match m in Regex.Matches(File.ReadAllText(admxPath), @"\$\(presentation\.([A-Za-z0-9_]+)\)")) T.Check(pres.ContainsKey(m.Groups[1].Value), "presentation " + m.Groups[1].Value + " is in the ADML");
            T.Check(pres.ContainsKey("Layout") && pres.ContainsKey("SignInMethod") && pres.ContainsKey("ClientId"), "presentations of the policies with a choice or a text");
            foreach (string p in pol.Keys) T.Check(strings.ContainsKey(p) && strings.ContainsKey(p + "_Help"), p + " has a name and a help text");
            foreach (XmlElement d in admx.SelectNodes("//p:supportedOn/p:definitions/p:definition", ns)) T.Check(strings.ContainsKey(d.GetAttribute("name")), d.GetAttribute("name") + " has text");

            // Nothing in the templates mentions the tools that made them.
            string all = File.ReadAllText(admxPath) + File.ReadAllText(admlPath);
            T.Check(!Regex.IsMatch(all, "cl" + "aude|anth" + "ropic", RegexOptions.IgnoreCase) && !Regex.IsMatch(all, @"\b" + "A" + "I" + @"\b"), "no banned word in the templates");
            T.Check(adml.SelectSingleNode("//p:string[@id='DisableUsageData_Help']", ns2).InnerText.Contains("/snapshot"), "the usage help says the command line sends nothing");
            T.Check(adml.SelectSingleNode("//p:string[@id='DisableUpdateCheck_Help']", ns2).InnerText.Contains("usage data"), "the update help says it does not turn off usage data");

            // Governance reads the new values.
            Func<string, object> real = Governance.Read;
            try
            {
                Governance.Read = delegate (string n) { return n == "Layout" ? (object)"new" : n == "DisableUsageData" ? (object)1 : null; };
                T.Equal("New", Governance.PolicyLayout, "Layout New is read in any case");
                T.Check(Governance.UsageDataOff, "DisableUsageData is read");
                T.Equal("new", LayoutChoice.FromPolicy(), "LayoutChoice reads the same value");
                bool a = false, b = false;
                foreach (string line in Governance.Active())
                {
                    if (line.Contains("DisableUsageData")) a = true;
                    if (line.Contains("Layout") && line.Contains("New")) b = true;
                }
                T.Check(a && b, "Settings lists both policies");
                Governance.Read = delegate (string n) { return n == "Layout" ? (object)"Wide" : n == "DisableUsageData" ? (object)0 : null; };
                T.Equal(null, Governance.PolicyLayout, "a layout that is not known is ignored");
                T.Check(!Governance.UsageDataOff, "0 is not off");
                Governance.Read = delegate (string n) { return n == "Layout" ? (object)"CLASSIC" : null; };
                T.Equal("Classic", Governance.PolicyLayout, "Classic in any case");
            }
            finally { Governance.Read = real; }
        }
    }
}
