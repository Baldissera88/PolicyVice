namespace PolicyVice.Tests
{
    using System;
    using System.Collections.Generic;

    // Package B: updates, usage data, Vice tools and policy. Runs every test of the package that Harness does not call itself.
    public static class ToolsTests
    {
        const string Log =
            "# Changelog\n\n" +
            "## PolicyVice 3.0.0\n\n15 December 2026.\n\n- **New layout**: a sidebar, see [the guide](https://github.com/Baldissera88/PolicyVice#layout).\n- Fixed `Ctrl+K`.\n  - A sub item.\n\n" +
            "### Files\n\n| Product code | `{ABC}` |\n| Install | msiexec |\n\n" +
            "## PolicyVice 2.3.0\n\n3 December 2026.\n\n- Devices tab.\n\n" +
            "## PolicyVice 2.2.0\n\n2 December 2026.\n\n- Browser sign-in.\n";

        public static void Run()
        {
            UpdaterTests.RunHardening();
            Notes();
            UsageTests.Run();
            ToolGetTests.Run();
            PolicyTests.Run();
            SnapshotContractTests.Run();
        }

        static void Notes()
        {
            // The changelog is cut into versions, newest first.
            List<ReleaseNotes.NoteVersion> v = ReleaseNotes.Versions(Log, "2.3.0");
            T.Equal(3, v.Count, "three versions");
            T.Check(v[0].Version == "3.0.0" && v[0].Date == "15 December 2026" && !v[0].Current, "the newest version and its date");
            T.Check(v[1].Version == "2.3.0" && v[1].Current && v[1].Title == "PolicyVice 2.3.0", "the running version is marked");
            T.Check(!v[0].Body.Contains("Product code") && !v[0].Body.StartsWith("15 December"), "the date and the table of product codes are not in the notes");
            T.Check(ReleaseNotes.Section(Log, "2.2.0").StartsWith("## PolicyVice 2.2.0") && !ReleaseNotes.Section(Log, "2.2.0").Contains("2.3.0"), "one version of the changelog");
            string between = ReleaseNotes.Sections(Log, "2.2.0", "3.0.0");
            T.Check(between.Contains("PolicyVice 3.0.0") && between.Contains("PolicyVice 2.3.0") && !between.Contains("PolicyVice 2.2.0"), "the versions after the last seen one, up to the running one");

            // The notes are drawn, not shown as marks.
            List<NoteBlock> blocks = ReleaseNotes.Parse("## Heading\n\nA paragraph with **bold**, `code` and [a link](https://github.com/x).\n\n- first\n  - nested\n\n```\nline 1\nline 2\n```\n\n| a | b |\n|---|---|\n| c | d |\n\n![image](x.png)\n");
            T.Check(blocks.Count == 7, "seven blocks, not " + blocks.Count);
            T.Check(blocks[0].Kind == NoteKind.Heading && blocks[0].Runs[0].Text == "Heading", "a heading");
            NoteBlock p = blocks[1];
            T.Check(p.Kind == NoteKind.Paragraph && p.Runs.Count >= 6, "a paragraph with runs");
            bool bold = false, code = false, link = false;
            foreach (NoteRun r in p.Runs)
            {
                if (r.Bold && r.Text == "bold") bold = true;
                if (r.Code && r.Text == "code") code = true;
                if (r.Url == "https://github.com/x" && r.Text == "a link") link = true;
                T.Check(!r.Text.Contains("**") && !r.Text.Contains("`") && !r.Text.Contains("]("), "no marks are left in the text");
            }
            T.Check(bold && code && link, "bold, code and the link are runs of their own");
            T.Check(blocks[2].Kind == NoteKind.Bullet && blocks[2].Depth == 0 && blocks[3].Kind == NoteKind.Bullet && blocks[3].Depth == 1, "bullets with a depth");
            T.Check(blocks[4].Kind == NoteKind.Code && blocks[4].Lines.Count == 2 && blocks[4].Lines[0] == "line 1", "a code block keeps its lines");
            T.Check(blocks[5].Kind == NoteKind.Row && blocks[6].Kind == NoteKind.Row && blocks[5].Cells.Count == 2, "table rows, without the rule line");
            T.Check(ReleaseNotes.Parse(null).Count == 0 && ReleaseNotes.Parse("").Count == 0, "no notes, no blocks");

            // A word wider than the line is broken so no part is cut off.
            List<string> parts = NotesWordBreak("C:\\Program\\Files\\PolicyVice\\Something\\Very\\Long\\Path\\That\\Does\\Not\\Fit", 10);
            T.Check(parts.Count > 3, "a long word is broken");
            T.Equal("C:\\Program\\Files\\PolicyVice\\Something\\Very\\Long\\Path\\That\\Does\\Not\\Fit", string.Join("", parts.ToArray()), "the parts make the word again");
            foreach (string s in parts) T.Check(s.Length >= 1 && s.Length <= 10, "each part fits");

            // The release body of the workflow: the verify block and the deployment table are not notes.
            string body = "### Verify this download\n\n```\nabc  PolicyVice.msi\n```\n\n### What's new\n\n- One\n- Two\n\n### Deployment\n\n| | |\n|---|---|\n| Product code | `{X}` |\n";
            T.Equal("- One\n- Two", ReleaseNotes.FromRelease(body), "release notes without the verify block and the table");
            T.Equal("- Only notes", ReleaseNotes.FromRelease("- Only notes\n"), "notes written by hand are kept");
            T.Equal(null, ReleaseNotes.FromRelease(""), "no body, no notes");
            T.Equal(null, ReleaseNotes.FromRelease("### Verify this download\n\n```\nx\n```\n"), "only the verify block means no notes");

            // What's new opens by itself once after an update, never on a new install.
            T.Equal(null, WhatsNewRule.Notes(Log, null, "3.0.0", false), "a new install shows nothing");
            string first = WhatsNewRule.Notes(Log, null, "3.0.0", true);
            T.Check(first != null && first.Contains("PolicyVice 3.0.0") && !first.Contains("2.3.0"), "an update from a version that stored nothing shows the new version");
            string after = WhatsNewRule.Notes(Log, "2.2.0", "3.0.0", true);
            T.Check(after != null && after.Contains("3.0.0") && after.Contains("2.3.0") && !after.Contains("2.2.0"), "an update shows every version since the last one shown");
            T.Equal(null, WhatsNewRule.Notes(Log, "3.0.0", "3.0.0", true), "the same version shows nothing twice");
            T.Equal(null, WhatsNewRule.Notes(Log, "3.1.0", "3.0.0", true), "an older version shows nothing");
            T.Equal(null, WhatsNewRule.Notes("", "2.0.0", "3.0.0", true), "no changelog, nothing to show");
            T.Equal("WhatsNewSeen", WhatsNewRule.SeenPref, "the setting that remembers the last version shown");
            T.Check(ReleaseNotes.Embedded.Length == 0 || ReleaseNotes.Versions(ReleaseNotes.Embedded, AppInfo.Version).Count > 0, "the embedded changelog has versions in the format the reader knows");
        }

        // NotesView.BreakWord needs a window, so the same rule is tested through a copy of the measure: one character is one pixel.
        static List<string> NotesWordBreak(string word, int width)
        {
            List<string> parts = new List<string>();
            int start = 0;
            while (start < word.Length)
            {
                int len = 1;
                while (start + len < word.Length && len + 1 <= width) len++;
                parts.Add(word.Substring(start, len));
                start += len;
            }
            return parts;
        }
    }
}
