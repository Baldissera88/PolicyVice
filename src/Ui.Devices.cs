namespace PolicyVice
{
    using System;
    using System.Collections.Generic;
    using System.Drawing;
    using System.Globalization;
    using System.IO;
    using System.Text;
    using System.Threading;
    using System.Windows.Forms;

    // The Devices tab: every Intune device of the tenant, and Intune's view of the one you select. Read-only, through Microsoft Graph.
    public sealed partial class MainForm
    {
        const string IdDevices = "devices";
        int TabDevices { get { return TabAt(IdDevices); } }

        readonly Table<DeviceRow> devices = new Table<DeviceRow>();
        readonly DetailView deviceDetail = new DetailView();
        readonly TextBox deviceSearch = new TextBox();
        readonly FlatButton bDevRefresh = new FlatButton("Refresh", Glyphs.Refresh);
        readonly FlatButton bDevSignIn = new FlatButton("Sign in", null);
        readonly FlatButton bDevNetwork = new FlatButton("Open full picture over the network", Glyphs3.Network);
        readonly FlatButton bDevPortal = new FlatButton("Open in Intune", null);
        readonly FlatButton bDevTicket = new FlatButton("Copy for ticket", Glyphs.Copy);
        readonly FlatButton bDevExport = new FlatButton("Export", Glyphs.Export);
        readonly Label deviceRead = new Label();
        readonly System.Windows.Forms.Timer deviceSearchTimer = new System.Windows.Forms.Timer();
        readonly System.Windows.Forms.Timer devicePickTimer = new System.Windows.Forms.Timer();

        List<DeviceRow> deviceAll = new List<DeviceRow>();
        DateTime deviceReadUtc;
        bool deviceTruncated, deviceListBusy, devicesStarted;
        string deviceListNote;
        // The answer of a server-side name search of a large tenant. It never replaces the saved list.
        DeviceListResult deviceFound;
        readonly Dictionary<string, RemoteIntuneDevice> deviceReads = new Dictionary<string, RemoteIntuneDevice>(StringComparer.OrdinalIgnoreCase);
        readonly Dictionary<string, string> deviceErrors = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        string deviceReading, deviceStep;
        ManualResetEvent deviceCancel = new ManualResetEvent(false);
        readonly ManualResetEvent deviceListCancel = new ManualResetEvent(false);

        void BuildDevices()
        {
            Panel bar = new Panel();
            bar.Dock = DockStyle.Top;
            bar.Height = Dpi.S(44);
            bar.Padding = new Padding(0, Dpi.S(2), 0, Dpi.S(10));
            FlowLayoutPanel dfl = new FlowLayoutPanel();
            dfl.Dock = DockStyle.Fill;
            dfl.WrapContents = false;
            deviceSearch.Width = Dpi.S(300);
            deviceSearch.BorderStyle = BorderStyle.FixedSingle;
            deviceSearch.Font = Fonts.Ui;
            deviceSearch.Margin = new Padding(0, Dpi.S(6), Dpi.S(10), 0);
            Cue(deviceSearch, "Search by device, user or serial number");
            deviceSearchTimer.Interval = 300;
            deviceSearchTimer.Tick += Safe.Wrap(delegate { deviceSearchTimer.Stop(); SearchDevices(); });
            deviceSearch.TextChanged += delegate { deviceSearchTimer.Stop(); deviceSearchTimer.Start(); };
            dfl.Controls.Add(deviceSearch);
            bDevRefresh.Compact = true;
            bDevRefresh.AutoWidth();
            bDevRefresh.Margin = new Padding(0, Dpi.S(2), Dpi.S(6), 0);
            bDevRefresh.Click += Safe.Wrap(delegate { ReadDeviceList(true); });
            Tip(bDevRefresh, "Read the list of Intune devices again");
            themed.Add(bDevRefresh);
            dfl.Controls.Add(bDevRefresh);
            bDevSignIn.Dock = DockStyle.Right;
            bDevSignIn.Click += Safe.Wrap(delegate { SignIn(); });
            themed.Add(bDevSignIn);
            deviceRead.Dock = DockStyle.Right;
            deviceRead.Width = Dpi.S(380);
            deviceRead.TextAlign = ContentAlignment.MiddleRight;
            deviceRead.AutoEllipsis = true;
            deviceRead.Font = Fonts.Small;
            bar.Controls.Add(dfl);
            bar.Controls.Add(deviceRead);
            bar.Controls.Add(bDevSignIn);
            bar.Resize += delegate { deviceRead.Visible = bar.Width > Dpi.S(1000); };
            filterBar.Add(bar);
            filterBar.Add(dfl);

            devices.Col("Device", 170, delegate (DeviceRow d) { return d.DeviceName; }).Fill = true;
            devices.Col("User", 190, delegate (DeviceRow d) { return DeviceUser(d); }).Fill = true;
            devices.Col("OS", 140, delegate (DeviceRow d) { return DeviceOs(d); });
            devices.Col("Compliance", 118, delegate (DeviceRow d) { return d.ComplianceText; }).Pill = delegate (DeviceRow d)
            {
                switch (d.ComplianceRank)
                {
                    case 0: return 2;
                    case 1: return 1;
                    case 3: return 3;
                    default: return 5;
                }
            };
            devices.Col("Last check-in", 140, delegate (DeviceRow d) { return d.LastSyncUtc == DateTime.MinValue ? "" : Times.Local(d.LastSyncUtc); });
            devices.Col("Join type", 150, delegate (DeviceRow d) { return d.JoinText; });
            devices.Col("Problems", 76, delegate (DeviceRow d) { return DeviceProblems(d).ToString(Inv); });
            devices.ForeColor = delegate (DeviceRow d) { return d.ComplianceRank == 0 ? theme.ErrFg : Color.Empty; };
            devices.SelectionChanged += delegate { devicePickTimer.Stop(); devicePickTimer.Start(); ShowDevice(devices.Current); };
            devices.MenuExtras = delegate (ContextMenuStrip m, DeviceRow d)
            {
                Menus.Add(m, "Copy device name", delegate { Menus.Copy(d.DeviceName); });
                if (!string.IsNullOrEmpty(d.UserPrincipalName)) Menus.Add(m, "Copy user", delegate { Menus.Copy(d.UserPrincipalName); });
                if (!string.IsNullOrEmpty(d.SerialNumber)) Menus.Add(m, "Copy serial number", delegate { Menus.Copy(d.SerialNumber); });
                Menus.Separator(m);
                Menus.Add(m, "Read this device in Intune again", delegate { deviceReads.Remove(d.Id); deviceErrors.Remove(d.Id); ReadSelectedDevice(); });
                Menus.Add(m, "Open full picture over the network…", delegate { OpenDeviceOverNetwork(d); }).Enabled = d.IsWindows;
            };
            devicePickTimer.Interval = 350;
            devicePickTimer.Tick += Safe.Wrap(delegate { devicePickTimer.Stop(); ReadSelectedDevice(); });
            devices.EmptyText = "";

            // The buttons sit above the details of the device.
            Panel right = new Panel();
            Panel actions = new Panel();
            actions.Dock = DockStyle.Top;
            actions.Height = Dpi.S(78);
            actions.Padding = new Padding(Dpi.S(10), Dpi.S(8), Dpi.S(10), Dpi.S(4));
            FlowLayoutPanel afl = new FlowLayoutPanel();
            afl.Dock = DockStyle.Fill;
            afl.WrapContents = true;
            foreach (FlatButton b in new FlatButton[] { bDevNetwork, bDevPortal, bDevTicket, bDevExport })
            {
                b.Compact = true;
                b.AutoWidth();
                b.Margin = new Padding(0, 0, Dpi.S(6), Dpi.S(4));
                themed.Add(b);
                afl.Controls.Add(b);
            }
            bDevNetwork.Click += Safe.Wrap(delegate { OpenDeviceOverNetwork(devices.Current); });
            bDevPortal.Click += Safe.Wrap(delegate { OpenDeviceInPortal(devices.Current); });
            bDevTicket.Click += Safe.Wrap(delegate { CopyDeviceTicket(devices.Current); });
            bDevExport.Click += Safe.Wrap(delegate { DeviceExportMenu().Show(bDevExport, new Point(0, bDevExport.Height)); });
            Tip(bDevNetwork, "Read this PC itself over the network, the full PolicyVice picture. Needs a PC you can reach and administrator rights on it.");
            Tip(bDevPortal, "Open this device in the Intune admin center");
            Tip(bDevTicket, "Copy a short text about this device for a mail or a ticket");
            Tip(bDevExport, "Save this device, or the whole list");
            actions.Controls.Add(afl);
            deviceDetail.Dock = DockStyle.Fill;
            right.Controls.Add(deviceDetail);
            right.Controls.Add(actions);
            filterBar.Add(actions);
            filterBar.Add(afl);
            themed.Add(deviceDetail);
            themed.Add(devices);
            Control view = Split(devices.Grid, right, bar);
            InsertView(IdOverview, IdDevices, "Devices", view);
            deviceDetail.Reset();
            ShowDevice(null);
        }

        // ---------- texts ----------

        static string DeviceUser(DeviceRow d)
        {
            return !string.IsNullOrEmpty(d.UserPrincipalName) ? d.UserPrincipalName : d.UserDisplayName;
        }

        // "Windows 11 (26100.2605)" from the version Intune gives, "iOS 18.1.1" for the others.
        static string DeviceOs(DeviceRow d)
        {
            string os = d.OperatingSystem ?? "";
            string v = d.OsVersion ?? "";
            if (os.StartsWith("Windows", StringComparison.OrdinalIgnoreCase))
            {
                string[] p = v.Split('.');
                int build;
                if (p.Length >= 3 && int.TryParse(p[2], NumberStyles.Integer, Inv, out build))
                    return (build >= 22000 ? "Windows 11" : "Windows 10") + " (" + build + ")";
            }
            return (os + " " + v).Trim();
        }

        // The problems that are known: from the read of the device when there is one, else what the list says.
        int DeviceProblems(DeviceRow d)
        {
            RemoteIntuneDevice r;
            if (d.Id != null && deviceReads.TryGetValue(d.Id, out r)) return r.ProblemCount;
            return d.ListProblems;
        }

        string DevicesTenant()
        {
            if (demo) return "demo";
            string t = snap == null ? null : snap.Device.Get("Tenant ID");
            if (Names.IsGuid(t)) return t;
            Account a = Account.Current;
            return a != null ? a.TenantId : null;
        }

        // ---------- the list ----------

        // Shows the saved list the first time the tab is opened, and reads it when there is none and the user is signed in.
        void EnsureDevices()
        {
            if (devicesStarted) { BindDevices(); return; }
            devicesStarted = true;
            Usage.Count("devices_open");
            if (demo)
            {
                // The demo shows the sign-in card when it starts signed out.
                if (SignedIn) SetDeviceList(DemoDevices.List(DateTime.UtcNow));
                BindDevices();
                if (SignedIn)
                {
                    string want = Program.Start.Select;
                    DeviceRow pick = null;
                    foreach (DeviceRow row in devices.Rows)
                        if (want != null ? (row.DeviceName ?? "").IndexOf(want, StringComparison.OrdinalIgnoreCase) >= 0 : row.DeviceName == DemoDevices.ProblemName) { pick = row; break; }
                    if (pick != null) { devices.Select(pick); ReadSelectedDevice(); }
                }
                return;
            }
            DeviceListCache c = null;
            try { c = GraphDevices.LoadCached(DevicesTenant()); }
            catch (Exception) { }
            if (c != null)
            {
                deviceAll = c.Devices;
                deviceReadUtc = c.ReadUtc;
                deviceTruncated = c.Truncated;
            }
            BindDevices();
            if (c == null && SignedIn) ReadDeviceList(false);
        }

        // Forget removed the saved list: the tab shows nothing until it is read again.
        void ClearDeviceList()
        {
            deviceAll = new List<DeviceRow>();
            deviceReads.Clear();
            deviceErrors.Clear();
            deviceFound = null;
            deviceReadUtc = DateTime.MinValue;
            deviceTruncated = false;
            BindDevices();
        }

        void SetDeviceList(DeviceListResult r)
        {
            deviceAll = r.Devices;
            deviceReadUtc = r.ReadUtc;
            deviceTruncated = r.Truncated;
            deviceListNote = r.Problems.Count > 0 ? r.Problems[0] : null;
            deviceFound = null;
        }

        void ReadDeviceList(bool user)
        {
            if (deviceListBusy) { Status("The device list is being read."); return; }
            if (demo)
            {
                if (!SignedIn) { SignIn(); return; }
                deviceReads.Clear();
                devicesStarted = true;
                SetDeviceList(DemoDevices.List(DateTime.UtcNow));
                BindDevices();
                Status("Read " + deviceAll.Count + " devices (demo).");
                return;
            }
            Account acc = Account.Current;
            if (!SignedIn || acc == null || !acc.SignedIn)
            {
                if (user) SignIn();
                return;
            }
            deviceListBusy = true;
            deviceListCancel.Reset();
            busyBar.Running = true;
            bDevRefresh.Enabled = false;
            Status("Reading the Intune devices…");
            string tenant = DevicesTenant();
            ThreadPool.QueueUserWorkItem(delegate
            {
                DeviceListResult res = null;
                string error = null, technical = null;
                try
                {
                    res = GraphDevices.ReadList(acc, tenant, delegate (int n)
                    {
                        try { BeginInvoke((MethodInvoker)delegate { if (deviceListBusy) Status("Reading the Intune devices… " + n); }); }
                        catch (Exception) { }
                    }, deviceListCancel);
                }
                catch (OperationCanceledException) { }
                catch (Exception ex)
                {
                    error = GraphErrors.Sentence(ex);
                    GraphException ge = ex as GraphException;
                    technical = ge != null && ge.Technical != null ? ge.Technical : ex.Message;
                }
                try { BeginInvoke((MethodInvoker)delegate { DeviceListDone(res, error, technical); }); }
                catch (Exception) { }
            });
        }

        void DeviceListDone(DeviceListResult res, string error, string technical)
        {
            deviceListBusy = false;
            bDevRefresh.Enabled = true;
            busyBar.Running = busy || syncing || intuneBusy;
            try
            {
                if (error != null)
                {
                    StatusProblem("The Intune devices could not be read: " + error, technical);
                }
                else if (res != null)
                {
                    deviceReads.Clear();
                    deviceErrors.Clear();
                    SetDeviceList(res);
                    BindDevices();
                    if (res.Problems.Count > 0) StatusProblem(string.Join(" ", res.Problems.ToArray()), null);
                    else Status("Read " + res.Devices.Count + (res.Devices.Count == 1 ? " device." : " devices."));
                }
                else BindDevices();
            }
            catch (Exception ex) { Safe.Report(ex); }
        }

        // The search box: the saved list is filtered here. A large tenant asks Intune for names that start with the text.
        void SearchDevices()
        {
            string q = deviceSearch.Text.Trim();
            if (!demo && SignedIn && Account.Current != null && DeviceList.UseServerSearch(deviceAll.Count, deviceTruncated, q))
            {
                Account acc = Account.Current;
                string prefix = q;
                Status("Asking Intune for devices that start with " + DeviceList.CleanPrefix(q) + "…");
                ThreadPool.QueueUserWorkItem(delegate
                {
                    DeviceListResult res = null;
                    string error = null;
                    try { res = GraphDevices.SearchPrefix(acc, prefix, null, deviceListCancel); }
                    catch (OperationCanceledException) { return; }
                    catch (Exception ex) { error = GraphErrors.Sentence(ex); }
                    try
                    {
                        BeginInvoke((MethodInvoker)delegate
                        {
                            // The box changed while Intune answered.
                            if (deviceSearch.Text.Trim() != prefix) return;
                            if (error != null) { Status("The search in Intune did not work: " + error); deviceFound = null; }
                            else { deviceFound = res; Status(res.Devices.Count + (res.Devices.Count == 1 ? " device found in Intune." : " devices found in Intune.")); }
                            BindDevices();
                        });
                    }
                    catch (Exception) { }
                });
                return;
            }
            deviceFound = null;
            BindDevices();
        }

        void BindDevices()
        {
            bool signed = SignedIn;
            string q = deviceSearch.Text.Trim();
            List<DeviceRow> list = deviceFound != null ? new List<DeviceRow>(deviceFound.Devices) : DeviceList.Filter(deviceAll, q);
            // Problems first: not compliant, then in grace period, then the rest by name.
            list = new List<DeviceRow>(list);
            DeviceList.SortProblemsFirst(list);
            bDevSignIn.Visible = !signed && !Governance.SignInOff;
            if (deviceAll.Count == 0)
                devices.EmptyText = Governance.SignInOff ? "Your organization has turned off sign-in, so the Intune devices are not read."
                    : signed ? (deviceListBusy ? "Reading the Intune devices…" : "No Intune devices were read. Press Refresh.")
                    : "Sign in (top right) to see all Intune devices.";
            else devices.EmptyText = "No device matches the search.";
            devices.SetRows(list);
            string tab = "Devices";
            if (deviceAll.Count > 0) tab += list.Count == deviceAll.Count || deviceFound != null ? " (" + list.Count + ")" : " (" + list.Count + " of " + deviceAll.Count + ")";
            TabText(TabDevices, tab);
            string read = deviceReadUtc == DateTime.MinValue ? "" : "Read " + Times.Local(deviceReadUtc) + ", " + deviceAll.Count + (deviceAll.Count == 1 ? " device" : " devices");
            if (deviceReadUtc != DateTime.MinValue && !signed) read += ". Saved list: sign in to read it again";
            else if (deviceTruncated) read += ". " + (deviceListNote ?? "The list is not complete");
            deviceRead.Text = read;
            bDevRefresh.Enabled = !deviceListBusy;
            ShowDevice(devices.Current);
        }

        // ---------- one device ----------

        void ReadSelectedDevice()
        {
            DeviceRow row = devices.Current;
            deviceCancel.Set();
            deviceCancel = new ManualResetEvent(false);
            deviceReading = null;
            if (row == null || row.Id == null) { ShowDevice(row); return; }
            if (deviceReads.ContainsKey(row.Id) || deviceErrors.ContainsKey(row.Id)) { ShowDevice(row); return; }
            if (demo)
            {
                if (!SignedIn) { ShowDevice(row); return; }
                RemoteIntuneDevice demoRead = DemoDevices.Read(row, DateTime.UtcNow);
                deviceReads[row.Id] = demoRead;
                devices.Grid.Invalidate();
                ShowDevice(row);
                Status(row.DeviceName + ": " + demoRead.AnswerLine() + ".");
                return;
            }
            Account acc = Account.Current;
            if (!SignedIn || acc == null || !acc.SignedIn) { ShowDevice(row); return; }
            string id = row.Id;
            string tenant = DevicesTenant();
            bool groups = SignInConfig.GroupsWanted;
            ManualResetEvent cancel = deviceCancel;
            deviceReading = id;
            deviceStep = "Starting";
            busyBar.Running = true;
            ShowDevice(row);
            ThreadPool.QueueUserWorkItem(delegate
            {
                RemoteIntuneDevice dev = null;
                string error = null;
                try
                {
                    dev = GraphDevices.ReadDevice(acc, tenant, id, groups, delegate (string step)
                    {
                        try { BeginInvoke((MethodInvoker)delegate { if (deviceReading == id) { deviceStep = step; ShowDevice(devices.Current); } }); }
                        catch (Exception) { }
                    }, cancel);
                }
                catch (OperationCanceledException) { return; }
                catch (Exception ex) { error = GraphErrors.Sentence(ex); }
                try { BeginInvoke((MethodInvoker)delegate { DeviceReadDone(id, dev, error); }); }
                catch (Exception) { }
            });
        }

        void DeviceReadDone(string id, RemoteIntuneDevice dev, string error)
        {
            if (deviceReading == id)
            {
                deviceReading = null;
                busyBar.Running = busy || syncing || intuneBusy || deviceListBusy;
            }
            if (dev != null && dev.Facts != null) deviceReads[id] = dev;
            else deviceErrors[id] = error ?? (dev != null && dev.Problems.Count > 0 ? dev.Problems[0] : "This device could not be read from Intune.");
            devices.Grid.Invalidate();
            DeviceRow cur = devices.Current;
            if (cur != null && cur.Id == id)
            {
                ShowDevice(cur);
                RemoteIntuneDevice d;
                if (deviceReads.TryGetValue(id, out d)) Status(cur.DeviceName + ": " + d.AnswerLine() + ".");
                else Status(deviceErrors[id]);
            }
        }

        static int ProfileTone(int state)
        {
            return StateTone(state);
        }

        static int ComplianceTone(string state)
        {
            switch (ComplianceStates.Rank(state))
            {
                case 0: return 2;
                case 1:
                case 2: return 1;
                case 6: return 3;
                default: return 4;
            }
        }

        static int AppTone(DeviceAppState a)
        {
            if (a.IsProblem) return 2;
            string s = (a.InstallState ?? "").ToLowerInvariant();
            if (s == "installed") return 3;
            if (s == "pendinginstall") return 1;
            return 4;
        }

        static int RemediationTone(RemediationState r)
        {
            if (r.Rank <= 1) return 2;
            if (r.Rank == 2) return 1;
            return r.Rank == 4 ? 3 : 4;
        }

        void ShowDevice(DeviceRow row)
        {
            UpdateCrumb();
            bool has = row != null;
            bDevNetwork.Enabled = has && row.IsWindows && !string.IsNullOrEmpty(row.DeviceName);
            bDevPortal.Enabled = has && DevicePortal.DeviceUrl(row.Id) != null;
            bDevTicket.Enabled = has;
            bDevExport.Enabled = deviceAll.Count > 0 || has;
            DetailView r = deviceDetail;
            r.Reset();
            if (row == null)
            {
                r.Empty(deviceAll.Count > 0
                    ? "Select a device to see what Intune says about it: its profiles, compliance, apps and remediations, problems first."
                    : "This is the list of every device in Intune, with its state. Select one to see what Intune says about it.");
                r.Done();
                return;
            }
            RemoteIntuneDevice d = null;
            string error = null;
            if (row.Id != null) { deviceReads.TryGetValue(row.Id, out d); deviceErrors.TryGetValue(row.Id, out error); }
            int tone = row.ComplianceRank == 0 ? 2 : row.ComplianceRank == 1 ? 1 : row.ComplianceRank == 3 ? 3 : 4;
            r.Title(row.DeviceName ?? "", row.ComplianceText, tone, Join(DeviceUser(row), DeviceOs(row)));
            if (d != null)
            {
                d.Normalize();
                r.Story("In short", d.AnswerLine() + ".", d.ProblemCount > 0 ? 2 : 3);
            }
            else if (deviceReading != null && row.Id == deviceReading)
                r.Story("Reading", "Reading this device in Intune: " + (deviceStep ?? "starting").ToLowerInvariant() + "…", 5);
            else if (error != null)
                r.Story("Not read", error, 1);
            else if (!SignedIn)
                r.Story("Sign in", "Sign in (top right) to read this device in Intune. The list above is the saved one.", 5);
            else if (row.ComplianceRank == 0)
                r.Story("In short", "Intune says this device is " + row.ComplianceText.ToLowerInvariant() + ". Select it again to read why.", 2);

            r.Section("Intune");
            r.Kv("User", Join(row.UserDisplayName, row.UserPrincipalName), false);
            r.Kv("Last check-in", row.LastSyncUtc == DateTime.MinValue ? null : Times.Local(row.LastSyncUtc) + " (" + Times.Ago(row.LastSyncUtc, DateTime.UtcNow) + ")", false);
            r.Kv("Enrolled", row.EnrolledUtc == DateTime.MinValue ? null : Times.Local(row.EnrolledUtc), false);
            r.Kv("Owner", row.Ownership, false);
            r.Kv("Join type", row.JoinText, false);
            r.Kv("Hardware", Join(row.Manufacturer, row.Model), false);
            r.Kv("Serial number", row.SerialNumber, false);
            r.Kv("Encrypted", row.IsEncrypted.HasValue ? (row.IsEncrypted.Value ? "Yes" : "No") : null, false);
            if (row.TotalStorage > 0) r.Kv("Storage", GbText(row.FreeStorage) + " free of " + GbText(row.TotalStorage), false);

            if (d != null)
            {
                if (d.WasRead(DeviceParts.Profiles) || d.Profiles.Count > 0) ShowDeviceProfiles(r, d);
                else NotRead(r, "Profiles", d, DeviceParts.Profiles);
                if (d.WasRead(DeviceParts.Compliance) || d.Compliance.Count > 0) ShowDeviceCompliance(r, d);
                else NotRead(r, "Compliance policies", d, DeviceParts.Compliance);
                if (d.WasRead(DeviceParts.Apps) || d.Apps.Count > 0) ShowDeviceApps(r, d);
                else NotRead(r, "Apps", d, DeviceParts.Apps);
                if (d.WasRead(DeviceParts.Remediations) || d.Remediations.Count > 0) ShowDeviceRemediations(r, d);
                else NotRead(r, "Remediations", d, DeviceParts.Remediations);
                if (d.Hardware != null)
                {
                    r.Section("Hardware");
                    foreach (InfoItem i in d.Hardware.ToItems()) r.Kv(i.Label.StartsWith("Virtualization", StringComparison.Ordinal) ? "VBS" : i.Label.Replace("TPM manufacturer", "TPM maker"), i.Value, false);
                }
                r.Section("Platform scripts");
                r.Para(d.ScriptsNote ?? "Platform scripts are not shown per device.", 4);
                if (d.GroupsRead && d.Groups.Count > 0)
                {
                    r.Section("Groups (" + d.Groups.Count + ")");
                    foreach (DeviceGroup g in d.Groups) r.Line(g.Dynamic ? "Dynamic" : "Group", 4, g.Name);
                    if (!string.IsNullOrEmpty(d.GroupsNote)) r.Para(d.GroupsNote, 4);
                }
                else if (SignInConfig.GroupsWanted && !string.IsNullOrEmpty(d.GroupsNote))
                {
                    r.Section("Groups");
                    r.Para("Not read. " + d.GroupsNote, 4);
                }
                if (d.Problems.Count > 0)
                {
                    r.Section("Not read");
                    foreach (string p in d.Problems) r.Para(p, 1);
                }
                string ev = "Intune device ID:  " + (d.IntuneDeviceId ?? row.Id);
                if (!string.IsNullOrEmpty(row.EntraDeviceId)) ev += "\r\nEntra device ID:   " + row.EntraDeviceId;
                ev += "\r\nRead:              " + Times.Local(d.ReadUtc);
                r.Evidence("Evidence", ev);
            }
            r.Done();
        }

        static void NotRead(DetailView r, string title, RemoteIntuneDevice d, string part)
        {
            r.Section(title);
            ReadPart p = d.Part(part);
            r.Para(p != null && !string.IsNullOrEmpty(p.Note) ? "Not read. " + p.Note : "Not read.", 1);
        }

        static void ShowDeviceProfiles(DetailView r, RemoteIntuneDevice d)
        {
            r.Section("Profiles (" + d.Profiles.Count + ")");
            if (d.Profiles.Count == 0) { r.Para("Intune sends no configuration profile to this device.", 4); return; }
            int shown = 0;
            foreach (DeviceProfileState p in d.Profiles)
            {
                if (shown++ >= 40) { r.Para("And " + (d.Profiles.Count - 40) + " more, all without a problem.", 4); break; }
                r.Line(p.StateText ?? "", ProfileTone(p.State), p.Name + (string.IsNullOrEmpty(p.Kind) ? "" : "  (" + p.Kind + ")"));
                foreach (SettingResult s in p.Settings)
                {
                    if (!s.IsProblem) continue;
                    string text = s.Name + (string.IsNullOrEmpty(s.ErrorText) ? "" : ": " + s.ErrorText);
                    if (s.OtherProfiles.Count > 0) text += ". Also set by " + string.Join(", ", s.OtherProfiles.ToArray());
                    r.Line("  " + (s.StateText ?? "Problem"), s.State == "conflict" ? 1 : 2, text);
                }
                if (!string.IsNullOrEmpty(p.SettingsNote)) r.Para("  " + p.SettingsNote, 4);
            }
        }

        static void ShowDeviceCompliance(DetailView r, RemoteIntuneDevice d)
        {
            r.Section("Compliance policies (" + d.Compliance.Count + ")");
            if (d.Compliance.Count == 0) { r.Para("No compliance policy applies to this device.", 4); return; }
            foreach (CompliancePolicyState c in d.Compliance)
            {
                r.Line(c.StateText ?? "", ComplianceTone(c.State), c.Name);
                foreach (SettingResult s in c.Settings)
                    if (s.IsProblem) r.Line("  " + (s.StateText ?? "Problem"), 2, s.Name + (string.IsNullOrEmpty(s.ErrorText) ? "" : ": " + s.ErrorText));
                if (!string.IsNullOrEmpty(c.SettingsNote)) r.Para("  " + c.SettingsNote, 4);
            }
        }

        static void ShowDeviceApps(DetailView r, RemoteIntuneDevice d)
        {
            r.Section("Apps (" + d.Apps.Count + ")");
            if (d.Apps.Count == 0) { r.Para("Intune has no app for this device.", 4); return; }
            int shown = 0;
            foreach (DeviceAppState a in d.Apps)
            {
                if (shown++ >= 40) { r.Para("And " + (d.Apps.Count - 40) + " more.", 4); break; }
                string text = a.Name + (string.IsNullOrEmpty(a.Version) ? "" : " " + a.Version);
                if (!string.IsNullOrEmpty(a.ErrorText)) text += ": " + a.ErrorText;
                r.Line(a.InstallStateText ?? "", AppTone(a), text);
            }
        }

        static void ShowDeviceRemediations(DetailView r, RemoteIntuneDevice d)
        {
            r.Section("Remediations (" + d.Remediations.Count + ")");
            if (d.Remediations.Count == 0) { r.Para("No remediation runs on this device.", 4); return; }
            foreach (RemediationState x in d.Remediations)
            {
                r.Line(x.IsProblem ? (x.Rank <= 1 ? "Failed" : "Issue") : "Fine", RemediationTone(x), x.Name + ": " + x.DetectionText + ", " + x.RemediationText.ToLowerInvariant());
                if (x.IsProblem && !string.IsNullOrEmpty(x.RemediationError)) r.Para("  " + x.RemediationError, 4);
            }
        }

        static string Join(string a, string b)
        {
            if (string.IsNullOrEmpty(a)) return b;
            if (string.IsNullOrEmpty(b) || a == b) return a;
            return a + " · " + b;
        }

        static string GbText(long bytes)
        {
            return (bytes / 1073741824.0).ToString("0.#", Inv) + " GB";
        }

        // ---------- the buttons ----------

        void OpenDeviceInPortal(DeviceRow row)
        {
            if (row == null) return;
            string url = DevicePortal.DeviceUrl(row.Id);
            if (url == null) { Status("This device has no Intune ID."); return; }
            try
            {
                System.Diagnostics.Process.Start(url);
                Status("Opened " + row.DeviceName + " in the Intune admin center.");
            }
            catch (Exception) { Status("The browser did not open. The page is " + url); }
        }

        void CopyDeviceTicket(DeviceRow row)
        {
            if (row == null) { Status("Select a device first."); return; }
            RemoteIntuneDevice d;
            if (row.Id != null && deviceReads.TryGetValue(row.Id, out d)) { Menus.Copy(d.ToTicketText()); return; }
            // Not read in full: what the list says.
            StringBuilder b = new StringBuilder();
            b.Append("Device: ").Append(row.DeviceName).Append("\r\n");
            b.Append("Source: ").Append(SnapshotSources.FromGraph(row.DeviceName)).Append("\r\n");
            if (!string.IsNullOrEmpty(DeviceUser(row))) b.Append("User: ").Append(DeviceUser(row)).Append("\r\n");
            b.Append("Compliance: ").Append(row.ComplianceText).Append("\r\n");
            if (row.LastSyncUtc != DateTime.MinValue) b.Append("Last check-in: ").Append(Times.Local(row.LastSyncUtc)).Append("\r\n");
            b.Append("OS: ").Append(DeviceOs(row)).Append("\r\n");
            b.Append("The device was not read in full from Intune.\r\n");
            Menus.Copy(b.ToString());
        }

        ContextMenuStrip DeviceExportMenu()
        {
            ContextMenuStrip m = NewMenu();
            DeviceRow row = devices.Current;
            RemoteIntuneDevice d = null;
            if (row != null && row.Id != null) deviceReads.TryGetValue(row.Id, out d);
            Item(m, "This device as a snapshot…", delegate { ExportDeviceSnapshot(row, d, false); }).Enabled = d != null;
            Item(m, "This device as an HTML report…", delegate { ExportDeviceSnapshot(row, d, true); }).Enabled = d != null;
            Item(m, "The device list as CSV…", delegate { ExportDeviceList(); }).Enabled = devices.Rows.Count > 0;
            return m;
        }

        void ExportDeviceSnapshot(DeviceRow row, RemoteIntuneDevice d, bool html)
        {
            if (row == null || d == null) return;
            Snapshot s = d.ToSnapshot();
            string name = "PolicyVice " + row.DeviceName + " Intune " + DateTime.Now.ToString("yyyy-MM-dd HHmm", Inv);
            string p = html ? SaveDialog("HTML report|*.html", name + ".html") : SaveDialog("PolicyVice snapshot|*.json", name + ".json");
            if (p == null) return;
            try
            {
                if (html) { File.WriteAllText(p, Report.Html(s), new UTF8Encoding(false)); OpenFile(p); }
                else s.Save(p);
                Prefs.Set("SnapshotFolder", Path.GetDirectoryName(p));
                Status("Saved " + Path.GetFileName(p));
            }
            catch (Exception ex) { Fail(ex); }
        }

        void ExportDeviceList()
        {
            string p = SaveDialog("CSV file|*.csv", "PolicyVice Intune devices " + DateTime.Now.ToString("yyyy-MM-dd HHmm", Inv) + ".csv");
            if (p == null) return;
            try
            {
                File.WriteAllText(p, DeviceExport.Csv(devices.Rows), new UTF8Encoding(true));
                Prefs.Set("SnapshotFolder", Path.GetDirectoryName(p));
                Status("Saved " + Path.GetFileName(p));
            }
            catch (Exception ex) { Fail(ex); }
        }

        void OpenDeviceOverNetwork(DeviceRow row)
        {
            if (row == null || string.IsNullOrEmpty(row.DeviceName)) { Status("Select a Windows device first."); return; }
            if (!row.IsWindows) { Status("Only Windows PCs can be read over the network."); return; }
            OpenConnect(row.DeviceName, false);
        }
    }
}
