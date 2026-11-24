namespace PolicyVice.Tests
{
    using System;
    using System.Collections.Generic;
    using System.IO;
    using System.Text;
    using System.Text.RegularExpressions;

    public static class FeedbackTests
    {
        public static void Run()
        {
            try
            {
                Encoding();
                IssueLinks();
                MailLinks();
                Scrubbing();
                Log();
                Templates();
                Narrow();
                Modes();
            }
            finally { ProblemLog.Clear(); }
        }

        static void Encoding()
        {
            T.Equal("a%20b%0Ac%26d%3De%2Bf", Feedback.Escape("a b\nc&d=e+f"), "spaces, new lines, & = and + are encoded");
            T.Equal("K%C3%B8benhavn", Feedback.Escape("København"), "non-ASCII is UTF-8, percent-encoded");
            T.Equal("A-z_0.9~", Feedback.Escape("A-z_0.9~"), "unreserved characters stay");
        }

        static Dictionary<string, string> Query(string url)
        {
            Dictionary<string, string> d = new Dictionary<string, string>();
            foreach (string p in url.Substring(url.IndexOf('?') + 1).Split('&'))
            {
                int eq = p.IndexOf('=');
                d[p.Substring(0, eq)] = Uri.UnescapeDataString(p.Substring(eq + 1));
            }
            return d;
        }

        static ProblemReport Sample()
        {
            ProblemReport r = ProblemReport.Make("0.4.0", "Windows 11 Enterprise 24H2", Feedback.ModeName(false, false), new List<string> { "2026-11-24 08:51:59  It failed" }, null);
            r.What = "The source says Unmanaged & Intune sets it.\nSecond line";
            r.Expected = "A reset";
            return r;
        }

        static void IssueLinks()
        {
            ProblemReport r = Sample();
            string url = r.IssueUrl();
            T.Check(url.StartsWith("https://github.com/Baldissera88/PolicyVice/issues/new?template=bug_report.yml&title="), "issue link goes to the new issue form of the repo");
            Dictionary<string, string> q = Query(url);
            T.Equal("[Bug]: The source says Unmanaged & Intune sets it.", q["title"], "title is the first line of what happened");
            T.Equal("The source says Unmanaged & Intune sets it.\nSecond line", q["what-happened"], "typed text is kept with its line break");
            T.Equal("0.4.0", q["version"], "version is filled in");
            T.Check(!q.ContainsKey("steps"), "an empty field is left out of the link");
            r.What = new string('x', 20000);
            T.Check(r.IssueUrl().Length <= Feedback.MaxIssueUrl, "a long text is cut so the link fits");
            T.Check(Query(r.IssueUrl())["what-happened"].Contains(Feedback.CutNote), "a cut text says so");
        }

        static void MailLinks()
        {
            string url = Feedback.MailUrl("PolicyVice problem", new string('y', 5000), Feedback.MaxMailUrl);
            T.Check(url.StartsWith("mailto:" + Feedback.Email + "?subject="), "mail link goes to the author");
            T.Check(url.Length <= Feedback.MaxMailUrl, "a long mail is cut to fit");
        }

        static void Scrubbing()
        {
            string s = Feedback.Scrub("Device CONTOSO-LT0417.contoso.com said 00:15:5D:23:21:3B and 74B241D3-5E0A-4380-B552-F350682ABD84 (tenant 3f2a9c1e-5b7d-4c10-8e21-0a6b9d4f7c33) at https://contoso.sharepoint.com/x for anna@contoso.com, CONTOSO\\anna", new string[] { "CONTOSO-LT0417", "CONTOSO-LT0417.contoso.com", "CONTOSO\\anna", "anna", "ab" });
            T.Check(!s.Contains("LT0417") && !s.Contains("contoso") && !s.Contains("00:15") && !s.Contains("74B241D3") && !s.Contains("3f2a9c1e") && !s.Contains("https://") && !s.Contains("anna@") && !s.Contains("CONTOSO"), "scrubbed text names nothing: " + s);
            T.Check(s.Contains("<mac>") && s.Contains("<id>") && s.Contains("<link>") && s.Contains("<e-mail>") && s.Contains("<name>"), "replacements say what was taken out");
            T.Equal("ab stays", Feedback.Scrub("ab stays", new string[] { "ab" }), "names shorter than three characters are not scrubbed");
        }

        static void Log()
        {
            ProblemLog.Clear();
            for (int i = 0; i < 15; i++) ProblemLog.Add(new DateTime(2026, 11, 24, 8, 0, i), "error " + i);
            List<string> l = ProblemLog.Recent();
            T.Equal(ProblemLog.Keep, l.Count, "the log keeps the newest ten");
            T.Check(l[0].EndsWith("error 14"), "newest first");
        }

        static void Narrow()
        {
            int[] w = { 100, 80, 60, 50, 40 };
            bool[] none = NarrowFit.Hidden(w, new int[] { 4, 3, 2 }, 70, 400);
            T.Check(!none[0] && !none[4], "everything fits: nothing folds");
            bool[] some = NarrowFit.Hidden(w, new int[] { 4, 3, 2 }, 70, 320);
            T.Check(some[4] && some[3] && !some[2] && !some[0], "the first to fold goes first, and only as many as needed (with More's room)");
            bool[] stay = NarrowFit.Hidden(w, new int[] { 4, 3 }, 70, 100);
            T.Check(stay[4] && stay[3] && !stay[0] && !stay[1] && !stay[2], "items that may not fold stay, even when they do not fit");
            T.Equal(300, NarrowFit.Capped(800, 300), "a dialog is capped to the screen");
            T.Equal(800, NarrowFit.Capped(800, 0), "no room known: unchanged");
            T.Equal(100, NarrowFit.Inside(500, 300, 0, 400), "a window is moved back inside the screen");
            T.Equal(0, NarrowFit.Inside(-50, 300, 0, 400), "and from the left");
        }

        static void Modes()
        {
            T.Equal("The demo data", Feedback.ModeName(true, false), "demo data is named");
            T.Equal("A saved snapshot", Feedback.ModeName(false, true), "a snapshot is named");
            T.Equal("This device", Feedback.ModeName(false, false), "a live read is this device");
            UsageNote n = new UsageNote();
            n.Name = "Anna";
            T.Check(n.MailUrl().StartsWith("mailto:" + Feedback.Email + "?subject="), "the note goes to the author by mail");
            T.Check(n.Text().Contains("I use PolicyVice."), "the note says what it is");
        }

        static void Templates()
        {
            // The issue forms are in .github; they are checked when the tests run from the repository.
            if (!File.Exists(".github/ISSUE_TEMPLATE/bug_report.yml") || !File.Exists(".github/ISSUE_TEMPLATE/feature_request.yml")) return;
            string bug = File.ReadAllText(".github/ISSUE_TEMPLATE/bug_report.yml");
            string feat = File.ReadAllText(".github/ISSUE_TEMPLATE/feature_request.yml");
            foreach (FeedbackField f in Sample().Fields()) T.Check(Regex.IsMatch(bug, @"id: " + Regex.Escape(f.Id) + @"\s"), "bug form has the field " + f.Id);
            foreach (FeedbackField f in new FeatureWish().Fields()) T.Check(Regex.IsMatch(feat, @"id: " + Regex.Escape(f.Id) + @"\s"), "feature form has the field " + f.Id);
            T.Check(!bug.Contains("PxeVice") && !feat.Contains("PxeVice") && !bug.Contains("TrackVice") && !feat.Contains("TrackVice"), "the forms say PolicyVice");
        }
    }
}
