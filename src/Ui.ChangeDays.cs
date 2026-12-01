namespace PolicyVice
{
    using System;
    using System.Collections.Generic;
    using System.Threading;
    using System.Windows.Forms;

    // The small chart on the Overview: how many changes the saved reads show on each of the last 7 days.
    public sealed partial class MainForm
    {
        // Changes per day for the last 7 days, the oldest first. Null until counted, or when no history is kept.
        int[] changeDays;
        bool daysBusy;

        // Counts on a thread, from the saved reads: the changes between each read and the one before it, on the day of the newer one.
        // At most 14 reads are compared, so this stays cheap.
        void CountChangeDays()
        {
            if (demo || daysBusy || Governance.HistoryOff || Program.Start.Shot != null) return;
            daysBusy = true;
            ThreadPool.QueueUserWorkItem(delegate
            {
                int[] days = null;
                try { days = ChangeDayCounter.Count(History.Default(), DateTime.Now); }
                catch (Exception) { }
                try
                {
                    BeginInvoke((MethodInvoker)delegate
                    {
                        daysBusy = false;
                        changeDays = days;
                        overviewSignature = "";
                        RefreshOverview();
                    });
                }
                catch (Exception) { daysBusy = false; }
            });
        }
    }

    // Counting changes per day from the history. No window is needed.
    public static class ChangeDayCounter
    {
        public const int MaxReads = 14;

        public static int[] Count(History h, DateTime now)
        {
            List<HistoryEntry> all = h.List();
            if (all.Count == 0) return null;
            int[] days = new int[7];
            DateTime today = now.Date;
            int used = 0;
            for (int i = 0; i < all.Count - 1 && used < MaxReads; i++)
            {
                DateTime local = all[i].TakenUtc.ToLocalTime();
                int back = (int)(today - local.Date).TotalDays;
                if (back < 0 || back > 6) { if (back > 6) break; continue; }
                used++;
                try
                {
                    Snapshot newer = h.Load(all[i]);
                    Snapshot older = h.Load(all[i + 1]);
                    days[6 - back] += Differ.Compare(older, newer, true).Count;
                }
                catch (Exception) { }
            }
            return days;
        }
    }
}
