namespace PolicyVice
{
    using System;
    using System.Collections.Generic;
    using System.Globalization;
    using System.IO;
    using System.IO.Compression;

    public sealed class HistoryEntry
    {
        public string Path;
        // When the snapshot was taken, UTC, from the file name.
        public DateTime TakenUtc;
    }

    // What changed between the newest read and the one before it.
    public sealed class HistorySummary
    {
        public bool HasPrevious;
        public DateTime SinceUtc;
        public DateTime NewestUtc;
        public int Added, Removed, Changed, SourceChanged;
        public List<Change> Changes = new List<Change>();

        public int Total
        {
            get { return Added + Removed + Changed + SourceChanged; }
        }

        // "3 changed, 1 added, 2 removed since 2026-11-20 08:14", or "No changes since 2026-11-20 08:14", or "No earlier read".
        public string Text
        {
            get
            {
                if (!HasPrevious) return "No earlier read to compare with.";
                string since = SinceUtc.ToLocalTime().ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture);
                if (Total == 0) return "No changes since " + since + ".";
                List<string> parts = new List<string>();
                if (Changed > 0) parts.Add(Changed + " changed");
                if (Added > 0) parts.Add(Added + " added");
                if (Removed > 0) parts.Add(Removed + " removed");
                if (SourceChanged > 0) parts.Add(SourceChanged + " with a new source");
                return string.Join(", ", parts.ToArray()) + " since " + since + ".";
            }
        }
    }

    // The automatic history of reads: one gzip-compressed snapshot per change in
    // %LOCALAPPDATA%\PolicyVice\History\yyyyMMdd-HHmmss.json.gz (UTC), 30 days and 200 files at most.
    // The caller does not save in demo mode, on the command line, or when the DisableHistory policy is set.
    public sealed class History
    {
        public const int KeepDays = 30;
        public const int KeepFiles = 200;
        const string Ext = ".json.gz";
        const string Stamp = "yyyyMMdd-HHmmss";

        readonly string folder;

        // When this PolicyVice started. "Since last time" compares with the newest read saved before this moment, so it says what
        // changed since the last session, not since a read a few minutes ago in this one. Set by the tests.
        public static DateTime SessionStartUtc = ProcessStartUtc();

        static DateTime ProcessStartUtc()
        {
            try { using (System.Diagnostics.Process p = System.Diagnostics.Process.GetCurrentProcess()) return p.StartTime.ToUniversalTime(); }
            catch (Exception) { return DateTime.UtcNow; }
        }

        // A read is saved only when it finished: it has settings, and no step of the collection failed or was cut short.
        public static bool IsComplete(Snapshot s)
        {
            if (s == null || s.Settings == null || s.Settings.Count == 0) return false;
            if (s.Notes != null)
                foreach (string n in s.Notes)
                    if (n != null && (n.IndexOf(" could not be read", StringComparison.Ordinal) >= 0 || n.StartsWith("Only the first", StringComparison.Ordinal))) return false;
            return true;
        }

        public History(string folder)
        {
            this.folder = folder;
        }

        public static History Default()
        {
            return new History(Path.Combine(NameCache.Folder, "History"));
        }

        public string Folder
        {
            get { return folder; }
        }

        // Newest first. Files that do not have the name of an entry are left alone.
        public List<HistoryEntry> List()
        {
            List<HistoryEntry> l = new List<HistoryEntry>();
            try
            {
                if (!Directory.Exists(folder)) return l;
                foreach (string f in Directory.GetFiles(folder, "*" + Ext))
                {
                    string n = System.IO.Path.GetFileName(f);
                    DateTime t;
                    if (n.Length < Stamp.Length + Ext.Length || !DateTime.TryParseExact(n.Substring(0, Stamp.Length), Stamp, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out t)) continue;
                    HistoryEntry e = new HistoryEntry();
                    e.Path = f;
                    e.TakenUtc = t;
                    l.Add(e);
                }
            }
            catch (Exception) { }
            l.Sort(delegate (HistoryEntry a, HistoryEntry b)
            {
                int c = b.TakenUtc.CompareTo(a.TakenUtc);
                if (c != 0) return c;
                // Same second: a name with a number after it (-1, -2) was saved later.
                string x = System.IO.Path.GetFileNameWithoutExtension(a.Path), y = System.IO.Path.GetFileNameWithoutExtension(b.Path);
                c = y.Length.CompareTo(x.Length);
                return c != 0 ? c : string.CompareOrdinal(y, x);
            });
            return l;
        }

        public Snapshot Load(HistoryEntry e)
        {
            if (new FileInfo(e.Path).Length > SafeIo.MaxSnapshotFile) throw new InvalidDataException("The saved read is too large.");
            using (FileStream fs = File.OpenRead(e.Path))
            using (GZipStream gz = new GZipStream(fs, CompressionMode.Decompress))
            using (Stream limited = SafeIo.Limit(gz, SafeIo.MaxSnapshotFile))
            {
                return Snapshot.Load(limited);
            }
        }

        // Saves the snapshot unless nothing changed since the newest one (no added, removed or changed setting, and no new source).
        // Returns the new entry, or null when it was not saved. Never throws.
        public HistoryEntry SaveIfChanged(Snapshot s, DateTime nowUtc)
        {
            try
            {
                if (!IsComplete(s)) return null;
                List<HistoryEntry> all = List();
                if (all.Count > 0)
                {
                    Snapshot last = null;
                    try { last = Load(all[0]); }
                    catch (Exception) { SafeIo.Quarantine(all[0].Path); }
                    if (last != null && Differ.Compare(last, s, true).Count == 0) return null;
                }
                Directory.CreateDirectory(folder);
                string name = nowUtc.ToUniversalTime().ToString(Stamp, CultureInfo.InvariantCulture);
                string path = System.IO.Path.Combine(folder, name + Ext);
                int n = 1;
                while (File.Exists(path)) path = System.IO.Path.Combine(folder, name + "-" + (n++) + Ext);
                string tmp = path + ".tmp";
                using (FileStream fs = File.Create(tmp))
                using (GZipStream gz = new GZipStream(fs, CompressionMode.Compress))
                {
                    s.Save(gz);
                }
                SafeIo.Commit(tmp, path);
                Prune(nowUtc);
                HistoryEntry e = new HistoryEntry();
                e.Path = path;
                e.TakenUtc = nowUtc.ToUniversalTime();
                return e;
            }
            catch (Exception) { return null; }
        }

        // Removes entries older than 30 days and all but the newest 200. The newest entry is always kept.
        public int Prune(DateTime nowUtc)
        {
            int removed = 0;
            List<HistoryEntry> all = List();
            for (int i = 1; i < all.Count; i++)
            {
                bool old = (nowUtc.ToUniversalTime() - all[i].TakenUtc).TotalDays > KeepDays;
                if (!old && i < KeepFiles) continue;
                try { File.Delete(all[i].Path); removed++; }
                catch (Exception) { }
            }
            return removed;
        }

        // The newest entry compared with the one before it.
        public HistorySummary Summary()
        {
            HistorySummary s = new HistorySummary();
            List<HistoryEntry> all = List();
            if (all.Count == 0) return s;
            s.NewestUtc = all[0].TakenUtc;
            if (all.Count < 2) return s;
            try
            {
                Snapshot newer = Load(all[0]);
                Snapshot older = Load(all[1]);
                s.HasPrevious = true;
                s.SinceUtc = all[1].TakenUtc;
                s.Changes = Differ.Compare(older, newer, true);
                foreach (Change c in s.Changes)
                {
                    if (c.Kind == Differ.Added) s.Added++;
                    else if (c.Kind == Differ.Removed) s.Removed++;
                    else if (c.Kind == Differ.Changed) s.Changed++;
                    else s.SourceChanged++;
                }
            }
            catch (Exception) { s.HasPrevious = false; }
            return s;
        }

        // The newest saved read, loaded, or null when there is none. Never throws.
        public Snapshot Newest(out HistoryEntry entry)
        {
            entry = null;
            List<HistoryEntry> all = List();
            if (all.Count == 0) return null;
            try
            {
                Snapshot s = Load(all[0]);
                entry = all[0];
                return s;
            }
            catch (Exception) { return null; }
        }

        // What changed between an earlier read and a read just made.
        public static HistorySummary Compare(Snapshot last, DateTime sinceUtc, Snapshot now)
        {
            HistorySummary s = new HistorySummary();
            if (last == null || now == null) return s;
            try
            {
                s.HasPrevious = true;
                s.SinceUtc = sinceUtc;
                s.NewestUtc = now.TakenUtc;
                s.Changes = Differ.Compare(last, now, true);
                foreach (Change c in s.Changes)
                {
                    if (c.Kind == Differ.Added) s.Added++;
                    else if (c.Kind == Differ.Removed) s.Removed++;
                    else if (c.Kind == Differ.Changed) s.Changed++;
                    else s.SourceChanged++;
                }
            }
            catch (Exception) { s = new HistorySummary(); }
            return s;
        }

        // The newest saved read from before the given moment, or null. A file that cannot be read is kept aside and the next one is tried.
        public Snapshot NewestBefore(DateTime beforeUtc, out HistoryEntry entry)
        {
            entry = null;
            foreach (HistoryEntry h in List())
            {
                if (h.TakenUtc >= beforeUtc.ToUniversalTime()) continue;
                try
                {
                    Snapshot s = Load(h);
                    entry = h;
                    return s;
                }
                catch (Exception) { SafeIo.Quarantine(h.Path); }
            }
            return null;
        }

        // The changes between the last read of an earlier session and a snapshot just read, for the Overview ("since last time").
        public HistorySummary SinceLast(Snapshot now)
        {
            HistoryEntry e;
            Snapshot last = NewestBefore(SessionStartUtc, out e);
            return last == null ? new HistorySummary() : Compare(last, e.TakenUtc, now);
        }
    }
}
