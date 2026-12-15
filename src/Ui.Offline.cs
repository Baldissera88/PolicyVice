namespace PolicyVice
{
    using System;
    using System.Drawing;
    using System.Windows.Forms;

    // The line that says the connection is lost and what is shown instead: the text and a Retry button.
    public sealed class OfflineBar : FlatControl
    {
        readonly FlatButton retry = new FlatButton(OfflineText.Retry, "");
        string text = "";
        public event EventHandler RetryClicked;
        readonly int MinHeight;

        public OfflineBar()
        {
            Dock = DockStyle.Top;
            Height = Dpi.S(36);
            MinHeight = Height;
            Visible = false;
            AccessibleName = "Connection";
            AccessibleRole = AccessibleRole.StaticText;
            retry.Compact = true;
            retry.AutoWidth();
            retry.Click += delegate
            {
                EventHandler h = RetryClicked;
                if (h != null) h(this, EventArgs.Empty);
            };
            Controls.Add(retry);
            LayoutRetry();
        }

        public string Line
        {
            get { return text; }
            set
            {
                string t = value ?? "";
                if (t == text) return;
                text = t;
                AccessibleName = text.Length > 0 ? text : "Connection";
                FitHeight();
                Invalidate();
                // Announced to screen readers when the line appears or changes.
                if (text.Length > 0 && IsHandleCreated) AccessibilityNotifyClients(AccessibleEvents.NameChange, -1);
            }
        }

        public bool Trying
        {
            set
            {
                retry.Text = value ? OfflineText.Trying : OfflineText.Retry;
                retry.Enabled = !value;
                retry.AutoWidth();
                LayoutRetry();
            }
        }

        void LayoutRetry()
        {
            retry.Location = new Point(Math.Max(0, Width - retry.Width - Dpi.S(12)), (Height - retry.Height) / 2);
        }

        int TextWidth
        {
            get { return Math.Max(Dpi.S(80), Width - retry.Width - Dpi.S(40)); }
        }

        // A long line wraps and the bar grows, so no part of the message is cut off in a narrow window.
        void FitHeight()
        {
            if (Width <= 0 || text.Length == 0) return;
            int h = Math.Max(MinHeight, Draw.WrapHeight(text, Fonts.Ui, TextWidth) + Dpi.S(16));
            if (h != Height) Height = h;
        }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            FitHeight();
            LayoutRetry();
            Invalidate();
        }

        public override void ApplyTheme(Theme t)
        {
            base.ApplyTheme(t);
            retry.ApplyTheme(t);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            e.Graphics.Clear(T.WarnBg);
            Rectangle r = new Rectangle(Dpi.S(16), 0, TextWidth, Height);
            Draw.Text(e.Graphics, text, Fonts.Ui, r, T.WarnFg, Draw.Wrap | TextFormatFlags.VerticalCenter);
        }
    }

    // Keeps an OfflineBar in step with a ReadStatus: shows the line while it is offline, "Trying again…" while it reads,
    // and reads again on its own when the network is back (at most once per key in 10 s). One per window. Dispose it
    // with the window: it holds events of the status and of NetworkWatch.Shared.
    public sealed class OfflineBinding : IDisposable
    {
        static readonly RetryGate Gate = new RetryGate(TimeSpan.FromSeconds(10));
        readonly Control owner;
        readonly OfflineBar bar;
        readonly Action retry;
        readonly string key;
        ReadStatus status;
        bool disposed;
        // Set for a screenshot: this status is shown as it is, at this time.
        public Func<DateTime> Now = delegate { return DateTime.UtcNow; };

        public OfflineBinding(Control owner, OfflineBar bar, string key, Action retry)
        {
            this.owner = owner;
            this.bar = bar;
            this.key = key;
            this.retry = retry;
            bar.RetryClicked += Clicked;
            if (NetworkWatch.Shared != null) NetworkWatch.Shared.Back += Back;
        }

        public ReadStatus Status
        {
            get { return status; }
        }

        // Follows another status (null: none, the bar hides).
        public void Follow(ReadStatus s)
        {
            if (ReferenceEquals(s, status)) { Refresh(); return; }
            if (status != null) status.Changed -= Changed;
            status = s;
            if (status != null) status.Changed += Changed;
            Refresh();
        }

        void Changed(object sender, EventArgs e)
        {
            if (disposed || owner.IsDisposed) return;
            if (owner.InvokeRequired)
            {
                try { owner.BeginInvoke((MethodInvoker)delegate { Safe.Run(Refresh); }); } catch (Exception) { }
                return;
            }
            Refresh();
        }

        public void Refresh()
        {
            if (disposed || owner.IsDisposed) return;
            ReadStatus s = status;
            string line = OfflineText.Line(s, Now(), TimeZoneInfo.Local);
            bar.Trying = s != null && s.Reading;
            bar.Line = line ?? "";
            bool show = line != null;
            if (bar.Visible != show) bar.Visible = show;
        }

        void Clicked(object sender, EventArgs e)
        {
            Safe.Run(delegate
            {
                retry();
                Refresh();
            });
        }

        // The network is back (a pool thread): read again once, when this place is offline.
        void Back(object sender, EventArgs e)
        {
            if (disposed || owner.IsDisposed) return;
            try
            {
                owner.BeginInvoke((MethodInvoker)delegate
                {
                    Safe.Run(delegate
                    {
                        ReadStatus s = status;
                        if (disposed || s == null || !s.Offline || s.Reading) return;
                        if (!Gate.Allow(key, DateTime.UtcNow)) return;
                        retry();
                    });
                });
            }
            catch (Exception) { }
        }

        public void Dispose()
        {
            if (disposed) return;
            disposed = true;
            bar.RetryClicked -= Clicked;
            if (NetworkWatch.Shared != null) NetworkWatch.Shared.Back -= Back;
            if (status != null) status.Changed -= Changed;
            status = null;
        }
    }

    // The lost connection bar of the main window.
    public sealed partial class MainForm
    {
        OfflineBar offlineBar;
        OfflineBinding offlineBinding;
        System.Windows.Forms.Timer offlineTick;
        // Which status the bar follows. Null: Connections.Window (Intune over Graph and the other PC). Package A sets it
        // for the new layout, where the page shown decides. Return null for a page that reads nothing over a connection.
        internal Func<ReadStatus> offlineSource;
        // What Retry and the return of the network do. Null: reads again what is shown (Reload of the Graph reads). Package A
        // sets it for the new layout. Return true when a read was started.
        internal Func<bool> offlineRetry;

        // The bar of the window: above the page, hidden unless offline. Called once by the constructor.
        void WireOffline()
        {
            offlineBar = new OfflineBar();
            Controls.Add(offlineBar);
            themed.Add(offlineBar);
            Controls.SetChildIndex(offlineBar, Controls.GetChildIndex(chips) + 1);
            if (NetworkWatch.Shared == null && Program.Start.Shot == null)
                NetworkWatch.Shared = new NetworkWatch(NetworkWatch.System(), TimeSpan.FromSeconds(2));
            offlineBinding = new OfflineBinding(this, offlineBar, "window", delegate { RetryAll(); });
            // The place the bar follows changes with the page shown; a light check each second keeps it right without the
            // page code having to tell. The shell may also call UpdateOfflineBar.
            offlineTick = new System.Windows.Forms.Timer();
            offlineTick.Interval = 1000;
            offlineTick.Tick += Safe.Wrap(delegate { UpdateOfflineBar(); });
            offlineTick.Start();
            FormClosed += delegate
            {
                offlineTick.Stop();
                offlineBinding.Dispose();
                NetworkWatch w = NetworkWatch.Shared;
                NetworkWatch.Shared = null;
                if (w != null) w.Dispose();
            };
            UpdateOfflineBar();
        }

        ReadStatus shotStatus;

        // The status of the place shown now, or null.
        ReadStatus ShownConnection()
        {
            if (Connections.Simulate)
            {
                if (shotStatus == null) shotStatus = Connections.Shot();
                return shotStatus;
            }
            if (demo) return null;
            return offlineSource != null ? offlineSource() : Connections.Window;
        }

        // The bar shows the status of the place shown now. The window calls it when the page changes.
        internal void UpdateOfflineBar()
        {
            if (offlineBinding == null || IsDisposed) return;
            offlineBinding.Follow(ShownConnection());
        }

        // Retry, or the network is back: reads again what is shown offline. The binding has already checked the 10 s
        // gate for the automatic one.
        void RetryAll()
        {
            if (IsDisposed) return;
            if (offlineRetry != null) offlineRetry();
        }
    }
}
