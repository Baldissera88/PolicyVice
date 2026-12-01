namespace PolicyVice
{
    using System;
    using System.Collections.Generic;
    using System.IO;
    using System.Net;
    using System.Text;
    using System.Threading;
    using Microsoft.Win32;

    // Microsoft Graph over HTTP. The sign-in token goes only to graph.microsoft.com and login.microsoftonline.com, over HTTPS,
    // and no call that carries a token follows a redirect.
    public static class Graph
    {
        // Microsoft Graph Command Line Tools, the app Microsoft Graph PowerShell signs in with.
        public const string DefaultClientId = SignInConfig.DefaultClientId;

        public static string ClientId
        {
            get
            {
                return SignInConfig.ResolveClientId(PolicyClientId(), Prefs.Get("GraphClientId", null));
            }
        }

        // The ClientId policy of an administrator, HKLM\SOFTWARE\Policies\PolicyVice.
        static string PolicyClientId()
        {
            try
            {
                using (RegistryKey k = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Policies\PolicyVice"))
                {
                    object v = k == null ? null : k.GetValue("ClientId");
                    return v as string;
                }
            }
            catch (Exception) { return null; }
        }

        // A new sign-in for this run: the device's tenant (or null for any), the client ID of the policy or Settings.
        public static Account NewAccount(string tenant)
        {
            return new Account(new GraphTokenEndpoint(), AccountStore.Default(), ClientId, tenant);
        }

        // The names of apps, platform scripts and remediations from the lists of Intune, through the account of this run.
        // Use GraphIntune.ReadNames to also look up the IDs the lists do not name.
        public static Dictionary<string, string> ReadNames(Account account, List<string> problems, WaitHandle cancel)
        {
            NameReadResult r = IntuneNameReader.Read(new GraphApi(account, cancel), null, null, DateTime.UtcNow, cancel);
            if (problems != null) problems.AddRange(r.Problems);
            return r.Names;
        }

        internal static string Str(Dictionary<string, object> d, string key)
        {
            if (d == null) return null;
            object v = ImeJson.Get(d, key);
            return v == null ? null : Convert.ToString(v, System.Globalization.CultureInfo.InvariantCulture);
        }

        static HttpWebRequest Request(string url)
        {
            // The sign-in token and the refresh token go only to Microsoft's own hosts.
            if (!NetSafety.IsTokenUrl(url)) throw new GraphException("PolicyVice sends the sign-in only to Microsoft Graph and the Microsoft sign-in service.");
            // .NET Framework 4.5 does not offer TLS 1.2 by default.
            try { ServicePointManager.SecurityProtocol |= (SecurityProtocolType)3072; } catch (Exception) { }
            HttpWebRequest req = (HttpWebRequest)WebRequest.Create(url);
            req.AllowAutoRedirect = false;
            req.Timeout = 60000;
            req.ReadWriteTimeout = 60000;
            req.UserAgent = "PolicyVice/" + Program.Version;
            try
            {
                req.Proxy = WebRequest.GetSystemWebProxy();
                req.Proxy.Credentials = CredentialCache.DefaultCredentials;
            }
            catch (Exception) { }
            return req;
        }

        // The sign-in service. Answers with the JSON body also for error responses, which carry the error code.
        internal static Dictionary<string, object> Post(string url, string form)
        {
            HttpWebRequest req = Request(url);
            req.Method = "POST";
            req.ContentType = "application/x-www-form-urlencoded";
            byte[] body = Encoding.UTF8.GetBytes(form);
            req.ContentLength = body.Length;
            using (Stream s = req.GetRequestStream()) s.Write(body, 0, body.Length);
            HttpWebResponse resp;
            try { resp = (HttpWebResponse)req.GetResponse(); }
            catch (WebException ex)
            {
                resp = ex.Response as HttpWebResponse;
                if (resp == null) throw new GraphException("Could not reach " + req.RequestUri.Host + ".");
            }
            using (resp)
            using (StreamReader r = new StreamReader(resp.GetResponseStream(), Encoding.UTF8))
            {
                Dictionary<string, object> d = ParseObject(ReadLimited(r));
                if (d == null) throw new GraphException("Unexpected answer from " + req.RequestUri.Host + " (HTTP " + (int)resp.StatusCode + ").");
                return d;
            }
        }

        // One call to Microsoft Graph with the status code, for GET and POST with a JSON body. A busy service (429, 503, 502, 504)
        // is asked again after the time it names in Retry-After, or after a growing wait, with a little random time added.
        // All the waiting of one call is at most Retry.BudgetSeconds; then the last answer is returned.
        internal static GraphReply Call(string method, string url, string token, string jsonBody, WaitHandle cancel)
        {
            DateTime started = DateTime.UtcNow;
            Random rng = new Random();
            for (int attempt = 0; ; attempt++)
            {
                HttpWebRequest req = Request(url);
                req.Method = method;
                req.Accept = "application/json";
                req.Headers[HttpRequestHeader.Authorization] = "Bearer " + token;
                if (jsonBody != null)
                {
                    req.ContentType = "application/json";
                    byte[] body = Encoding.UTF8.GetBytes(jsonBody);
                    req.ContentLength = body.Length;
                    using (Stream st = req.GetRequestStream()) st.Write(body, 0, body.Length);
                }
                HttpWebResponse resp;
                try { resp = (HttpWebResponse)req.GetResponse(); }
                catch (WebException ex)
                {
                    resp = ex.Response as HttpWebResponse;
                    if (resp == null) throw new GraphException("Could not reach " + req.RequestUri.Host + ". Check the network and try again.");
                }
                using (resp)
                {
                    int status = (int)resp.StatusCode;
                    if (Retry.IsRetryable(status))
                    {
                        TimeSpan? wait = Retry.Delay(attempt, Retry.ParseRetryAfter(resp.Headers["Retry-After"], DateTime.UtcNow), DateTime.UtcNow - started, rng);
                        if (wait.HasValue)
                        {
                            if (cancel != null) { if (cancel.WaitOne(wait.Value)) throw new OperationCanceledException(); }
                            else Thread.Sleep(wait.Value);
                            continue;
                        }
                    }
                    using (StreamReader r = new StreamReader(resp.GetResponseStream(), Encoding.UTF8))
                    {
                        GraphReply g = new GraphReply();
                        g.Status = status;
                        g.Json = ParseObject(ReadLimited(r));
                        return g;
                    }
                }
            }
        }

        // An answer larger than 16 MB is not read.
        static string ReadLimited(StreamReader r)
        {
            StringBuilder b = new StringBuilder();
            char[] buf = new char[8192];
            int n;
            while ((n = r.Read(buf, 0, buf.Length)) > 0)
            {
                b.Append(buf, 0, n);
                if (b.Length > 16 * 1024 * 1024) throw new GraphException("The answer of the service was too large to read.");
            }
            return b.ToString();
        }

        // A reply that is not a JSON object (an HTML error page, an empty body) gives null, never an exception.
        static Dictionary<string, object> ParseObject(string text)
        {
            try { return ImeJson.Parse(text) as Dictionary<string, object>; }
            catch (Exception) { return null; }
        }
    }
}
