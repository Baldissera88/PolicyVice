namespace PolicyVice
{
    using System;
    using System.Globalization;

    // One time range for the pages of the new layout. A rolling window that ends now.
    public sealed class TimeRange
    {
        public readonly string Id;
        public readonly int Hours;
        public readonly string Label;
        public readonly string Short;

        public static readonly TimeRange Day = new TimeRange("24h", 24, "Last 24 hours", "24 h");
        public static readonly TimeRange ThreeDays = new TimeRange("3d", 72, "Last 3 days", "3 d");
        public static readonly TimeRange Week = new TimeRange("7d", 168, "Last 7 days", "7 d");
        public static readonly TimeRange Month = new TimeRange("30d", 720, "Last 30 days", "30 d");
        public static readonly TimeRange Quarter = new TimeRange("90d", 2160, "Last 90 days", "90 d");
        public static readonly TimeRange[] All = { Day, ThreeDays, Week, Month, Quarter };

        TimeRange(string id, int hours, string label, string shortText)
        {
            Id = id;
            Hours = hours;
            Label = label;
            Short = shortText;
        }

        public static TimeRange Default { get { return Week; } }

        // The range with this id ("24h", "3d", "7d", "30d" or "90d", any case), or the default.
        public static TimeRange Parse(string id)
        {
            if (id != null)
            {
                string s = id.Trim();
                foreach (TimeRange r in All) if (string.Equals(r.Id, s, StringComparison.OrdinalIgnoreCase)) return r;
            }
            return Default;
        }

        public static bool IsKnown(string id)
        {
            if (id == null) return false;
            foreach (TimeRange r in All) if (string.Equals(r.Id, id.Trim(), StringComparison.OrdinalIgnoreCase)) return true;
            return false;
        }

        public DateTime FromUtc(DateTime nowUtc)
        {
            return nowUtc.AddHours(-Hours);
        }

        public bool Contains(DateTime utc, DateTime nowUtc)
        {
            return utc >= FromUtc(nowUtc) && utc <= nowUtc.AddMinutes(5);
        }

        // True when the days that were read cover the whole range.
        public bool CoveredBy(int readDays)
        {
            return readDays * 24 >= Hours;
        }

        // What the page says when the range is wider than the days that were read: "Read 7 days; the range is 30 days." Empty when
        // the read covers the range.
        public string CoverageNote(int readDays)
        {
            if (CoveredBy(readDays)) return "";
            return "Read " + readDays.ToString(CultureInfo.InvariantCulture) + (readDays == 1 ? " day" : " days") + ". Raise the days of events in Settings to see all of this range.";
        }

        // The number of days the Home chart shows for this range: the range in whole days, at least 3 and at most what is kept.
        public int ChartDays(int available)
        {
            int d = (Hours + 23) / 24;
            if (d < 3) d = 3;
            if (available > 0 && d > available) d = available;
            return d;
        }
    }

    // What the pages of the new layout share.
    public sealed class ViewState
    {
        public TimeRange Range = TimeRange.Default;
        public bool NewLayout, Folded;
        public event EventHandler RangeChanged;

        public void SetRange(TimeRange r)
        {
            if (r == null) r = TimeRange.Default;
            if (r == Range) return;
            Range = r;
            EventHandler h = RangeChanged;
            if (h != null) h(this, EventArgs.Empty);
        }
    }
}
