namespace PolicyVice
{
    using System;
    using System.Diagnostics;
    using System.IO;
    using System.Threading;
    using System.Windows.Forms;

    // Signs in to Microsoft Entra ID with a device code. The sign-in is read-only: it asks for the four Intune read permissions
    // and nothing else. The window reads names, profiles and the Intune device after this closes with OK.
    public sealed class SignInDialog : PageForm
    {
        // The account that signed in, or null when the dialog was closed before.
        public Account Account;
        // Stay signed in was on when the sign-in finished.
        public bool Stay;

        readonly string tenant;
        readonly ManualResetEvent cancel = new ManualResetEvent(false);
        readonly SettingRow codeRow;
        readonly SettingRow statusRow;
        readonly FlatButton bOpen;
        readonly Toggle stay = new Toggle();
        DeviceCode code;

        public SignInDialog(Theme t, string tenant) : base("Sign in to Intune", t)
        {
            this.tenant = tenant;
            Size = new System.Drawing.Size(Dpi.S(680), Dpi.S(600));
            bOpen = SmallButton("Copy code and open the sign-in page", delegate { OpenPage(); });
            bOpen.Enabled = false;
            codeRow = new SettingRow(Glyphs.Shield, "Getting a sign-in code…", "", new ButtonStrip(bOpen));
            statusRow = new SettingRow(Glyphs2.Clock, "Status", "Waiting for the sign-in service.", null);
            Add(new SectionTitle("Sign in"));
            Add(codeRow);
            Add(statusRow);
            if (!Governance.StayForbidden)
            {
                stay.On = false;
                Add(new SettingRow(Glyphs2.Folder, "Stay signed in on this PC",
                    "Keeps the sign-in for your Windows user, encrypted, so PolicyVice signs in by itself next time. Sign out removes it. Off by default.", stay));
            }
            Add(new SectionTitle("About"));
            Add(new SettingRow(Glyphs.Info, "What this does",
                "PolicyVice signs in with the Microsoft Graph Command Line Tools app (or the client ID set in Settings) and asks for four read-only permissions: " +
                string.Join(", ", SignInConfig.Permissions) + ". " +
                "It reads the names of apps, scripts and remediations, the Intune profiles that apply to this device and the device itself. It changes nothing in Intune. " +
                "Names and profiles are saved on this PC for this tenant, so they show next time without signing in.", null));
            FormClosed += delegate { cancel.Set(); };
            Shown += delegate { Start(); };
        }

        void Start()
        {
            Account acc = Graph.NewAccount(tenant);
            Thread th = new Thread(delegate ()
            {
                try
                {
                    DeviceCode d = acc.Start();
                    Ui(delegate
                    {
                        code = d;
                        codeRow.Title = "Code: " + d.UserCode;
                        codeRow.Desc = "Open " + d.VerificationUri + ", enter the code and sign in with an account that can read Intune. The code works for " + (d.ExpiresIn / 60) + " minutes.";
                        bOpen.Enabled = true;
                        Show("Waiting for you to sign in…");
                    });
                    acc.Wait(d, cancel);
                    Ui(delegate
                    {
                        Account = acc;
                        Stay = stay.On && !Governance.StayForbidden;
                        DialogResult = DialogResult.OK;
                        Close();
                    });
                }
                catch (OperationCanceledException) { }
                catch (Exception ex)
                {
                    Ui(delegate { Show(ex.Message); });
                }
            });
            th.IsBackground = true;
            th.Start();
        }

        void Show(string text)
        {
            statusRow.Desc = text;
            Relayout();
        }

        void Ui(MethodInvoker a)
        {
            try
            {
                if (IsDisposed || cancel.WaitOne(0)) return;
                BeginInvoke((MethodInvoker)delegate
                {
                    try { a(); }
                    catch (Exception ex) { Safe.Report(ex); }
                });
            }
            catch (Exception) { }
        }

        void OpenPage()
        {
            if (code == null) return;
            try { Clipboard.SetText(code.UserCode); } catch (Exception) { }
            string url = code.VerificationUri.StartsWith("https://", StringComparison.OrdinalIgnoreCase) ? code.VerificationUri : "https://microsoft.com/devicelogin";
            try
            {
                // Through the signed-in user's shell, so the browser does not run as administrator.
                if (Program.IsAdmin) Process.Start(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "explorer.exe"), "\"" + url + "\"");
                else Process.Start(url);
            }
            catch (Exception ex) { Show("The browser could not be opened: " + ex.Message + ". Open " + url + " yourself."); }
        }
    }
}
