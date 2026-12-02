namespace PolicyVice
{
    using System;
    using System.Diagnostics;
    using System.IO;
    using System.Runtime.InteropServices;
    using System.Threading;
    using System.Windows.Forms;

    // Signs in to Microsoft Entra ID, by default through the browser (single sign-on on a PC joined to Entra ID), or with a
    // device code. The sign-in is read-only: it asks for the four Intune read permissions and nothing else. The window reads
    // names, profiles and the Intune device after this closes with OK.
    public sealed class SignInDialog : PageForm
    {
        const int BrowserTimeoutSeconds = 180;

        // The account that signed in, or null when the dialog was closed before.
        public Account Account;
        // Stay signed in was on when the sign-in finished.
        public bool Stay;

        readonly string tenant;
        readonly string loginHint;
        // Browser or DeviceCode when the policy fixes the method. DeviceCode takes away the browser; Browser keeps the code as a fallback.
        readonly string forced;
        readonly SettingRow codeRow;
        readonly SettingRow statusRow;
        readonly FlatButton bOpen;
        readonly FlatButton bAnother;
        readonly FlatButton bSwitch;
        readonly ButtonStrip strip;
        readonly Toggle stay = new Toggle();
        ManualResetEvent run;
        int gen;
        bool browserMode;
        string browserUrl;
        DeviceCode code;
        string note;

        public SignInDialog(Theme t, string tenant, string loginHint) : this(t, tenant, loginHint, false) { }

        // preview shows the dialog as it looks while it waits for the browser, and starts nothing. For screenshots.
        public SignInDialog(Theme t, string tenant, string loginHint, bool preview) : base("Sign in to Intune", t)
        {
            this.tenant = tenant;
            this.loginHint = loginHint;
            forced = Governance.PolicyMethod;
            Size = new System.Drawing.Size(Dpi.S(680), Dpi.S(640));
            bOpen = SmallButton("Open the browser again", delegate { OpenAgain(); });
            bAnother = SmallButton("Use another account", delegate { StartRun(true, true, null); });
            bSwitch = SmallButton("Sign in with a code instead", delegate { SwitchMethod(); });
            bOpen.Enabled = false;
            strip = new ButtonStrip(bOpen, bAnother, bSwitch);
            codeRow = new SettingRow(Glyphs.Shield, "Starting the sign-in…", "", strip);
            codeRow.WrapAccessory = true;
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
            Add(new SettingRow(Glyphs.Info, "Browser or code",
                "With the browser, PolicyVice opens the Microsoft sign-in page and your browser comes back to this PC on http://localhost. On a PC joined to Entra ID, with Microsoft Edge, it often signs you in by itself. " +
                "With a code, you type a code on a web page instead. Your own app registration needs the redirect address http://localhost under Mobile and desktop applications for the browser.", null));
            FormClosed += delegate { if (run != null) run.Set(); };
            Shown += delegate
            {
                if (preview)
                {
                    browserMode = true;
                    codeRow.Title = "Sign in with your browser";
                    codeRow.Desc = "PolicyVice opens your browser. Sign in there. On a PC joined to Entra ID it often signs you in by itself.";
                    bOpen.Enabled = true;
                    ShowButtons(true, true, true, "Sign in with a code instead");
                    Show("Waiting for you to sign in in the browser… It stops after " + (BrowserTimeoutSeconds / 60) + " minutes. Cancel closes this window.");
                    return;
                }
                string method = SignInMethods.Resolve(forced, Prefs.Get("SignInMethod", null));
                StartRun(method == SignInMethods.Browser, false, null);
            };
        }

        void ShowButtons(bool open, bool another, bool swap, string swapText)
        {
            bOpen.Visible = open;
            // The DeviceCode policy takes away the switch to the browser. With the Browser policy the code stays one click
            // away, as in TrackVice, for a PC where the browser cannot sign in. Use another account is the same method.
            bAnother.Visible = another;
            bSwitch.Visible = swap && (forced == null || (forced == SignInMethods.Browser && browserMode));
            bSwitch.Text = swapText;
            bSwitch.AutoWidth();
            bSwitch.Width += Dpi.S(8);
            strip.Fit();
            Relayout();
        }

        void SwitchMethod()
        {
            StartRun(!browserMode, false, null);
        }

        // Starts the sign-in again, in the browser or with a code. An earlier one that is still waiting is stopped.
        void StartRun(bool browser, bool another, string note)
        {
            if (run != null) run.Set();
            ManualResetEvent mine = new ManualResetEvent(false);
            run = mine;
            int g = ++gen;
            browserMode = browser;
            code = null;
            browserUrl = null;
            this.note = note;
            bOpen.Enabled = false;
            if (browser)
            {
                codeRow.Title = "Sign in with your browser";
                codeRow.Desc = "PolicyVice opens your browser. Sign in there. On a PC joined to Entra ID it often signs you in by itself.";
                bOpen.Text = "Open the browser again";
                ShowButtons(true, true, true, "Sign in with a code instead");
                Show("Starting…");
                StartBrowser(g, mine, another);
            }
            else
            {
                codeRow.Title = "Getting a sign-in code…";
                codeRow.Desc = note ?? "";
                bOpen.Text = "Copy code and open the sign-in page";
                ShowButtons(true, false, true, "Sign in with the browser instead");
                Show("Waiting for the sign-in service.");
                StartCode(g, mine);
            }
        }

        void StartBrowser(int g, ManualResetEvent mine, bool another)
        {
            Thread th = new Thread(delegate ()
            {
                Account acc = Graph.NewAccount(tenant);
                BrowserSession s = null;
                try
                {
                    s = acc.StartBrowser(loginHint, another);
                    try { OpenUrl(s.Url); }
                    catch (Exception ex)
                    {
                        s.Dispose();
                        throw new SignInFallbackException("PolicyVice could not start the browser (" + ex.Message + ").");
                    }
                    string url = s.Url;
                    Ui(g, delegate
                    {
                        browserUrl = url;
                        bOpen.Enabled = true;
                        Show("Waiting for you to sign in in the browser… It stops after " + (BrowserTimeoutSeconds / 60) + " minutes. Cancel closes this window.");
                    });
                    acc.WaitBrowser(s, mine, BrowserTimeoutSeconds);
                    Finished(g, acc);
                }
                catch (OperationCanceledException) { }
                catch (SignInFallbackException ex)
                {
                    if (s != null) s.Dispose();
                    Ui(g, delegate
                    {
                        StartRun(false, false, ex.Message + " Signing in with a code instead.");
                    });
                }
                catch (Exception ex)
                {
                    if (s != null) s.Dispose();
                    string m = ex.Message;
                    Ui(g, delegate { Show(m); });
                }
            });
            th.IsBackground = true;
            th.Start();
        }

        void StartCode(int g, ManualResetEvent mine)
        {
            Thread th = new Thread(delegate ()
            {
                Account acc = Graph.NewAccount(tenant);
                try
                {
                    DeviceCode d = acc.Start();
                    Ui(g, delegate
                    {
                        code = d;
                        codeRow.Title = "Code: " + d.UserCode;
                        codeRow.Desc = (note != null ? note + " " : "") + "Open " + d.VerificationUri + ", enter the code and sign in with an account that can read Intune. The code works for " + (d.ExpiresIn / 60) + " minutes.";
                        bOpen.Enabled = true;
                        Show("Waiting for you to sign in…");
                    });
                    acc.Wait(d, mine);
                    Finished(g, acc);
                }
                catch (OperationCanceledException) { }
                catch (Exception ex)
                {
                    string m = ex.Message;
                    Ui(g, delegate { Show(m); });
                }
            });
            th.IsBackground = true;
            th.Start();
        }

        void Finished(int g, Account acc)
        {
            Ui(g, delegate
            {
                Account = acc;
                Stay = stay.On && !Governance.StayForbidden;
                // The browser has the focus now. Bring PolicyVice back in front of it.
                Front.Bring(this);
                DialogResult = DialogResult.OK;
                Close();
            });
        }

        void Show(string text)
        {
            statusRow.Desc = text;
            Relayout();
        }

        void Ui(int g, MethodInvoker a)
        {
            try
            {
                if (IsDisposed || g != gen || (run != null && run.WaitOne(0))) return;
                BeginInvoke((MethodInvoker)delegate
                {
                    try { if (g == gen) a(); }
                    catch (Exception ex) { Safe.Report(ex); }
                });
            }
            catch (Exception) { }
        }

        void OpenAgain()
        {
            if (browserMode)
            {
                if (browserUrl == null) return;
                try { OpenUrl(browserUrl); }
                catch (Exception ex) { Show("The browser could not be opened: " + ex.Message + ". Use Sign in with a code instead."); }
                return;
            }
            if (code == null) return;
            try { Clipboard.SetText(code.UserCode); } catch (Exception) { }
            string url = code.VerificationUri.StartsWith("https://", StringComparison.OrdinalIgnoreCase) ? code.VerificationUri : "https://microsoft.com/devicelogin";
            try { OpenUrl(url); }
            catch (Exception ex) { Show("The browser could not be opened: " + ex.Message + ". Open " + url + " yourself."); }
        }

        // Opens an https address in the default browser.
        static void OpenUrl(string url)
        {
            if (!url.StartsWith("https://", StringComparison.OrdinalIgnoreCase)) throw new InvalidOperationException("not a sign-in address");
            // Through the signed-in user's shell, so the browser does not run as administrator.
            if (Program.IsAdmin) Process.Start(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "explorer.exe"), "\"" + url + "\"");
            else Process.Start(url);
        }
    }

    // Brings a window of PolicyVice in front of the browser.
    public static class Front
    {
        [DllImport("user32.dll")]
        static extern bool SetForegroundWindow(IntPtr hWnd);

        public static void Bring(Form f)
        {
            try
            {
                if (f == null || f.IsDisposed) return;
                if (f.WindowState == FormWindowState.Minimized) f.WindowState = FormWindowState.Normal;
                f.Activate();
                SetForegroundWindow(f.Handle);
            }
            catch (Exception) { }
        }
    }
}
