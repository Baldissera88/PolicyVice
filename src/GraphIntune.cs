namespace PolicyVice
{
    using System;
    using System.Collections.Generic;
    using System.Threading;

    // The sign-in service over HTTP, for Account.
    public sealed class GraphTokenEndpoint : ITokenEndpoint
    {
        public Dictionary<string, object> Post(string url, string form)
        {
            return Graph.Post(url, form);
        }
    }

    // Microsoft Graph over HTTP for IntuneReader, with the token of an Account (renewed when needed).
    public sealed class GraphApi : IGraphApi
    {
        const string Root = "https://graph.microsoft.com";
        readonly Account account;
        readonly WaitHandle cancel;

        public GraphApi(Account account) : this(account, null) { }

        // cancel ends a wait between two tries of a busy service.
        public GraphApi(Account account, WaitHandle cancel)
        {
            this.account = account;
            this.cancel = cancel;
        }

        static string Url(string pathOrUrl)
        {
            if (pathOrUrl == null) throw new GraphException("No address.");
            // A full address (the next page of a list) is followed only when it is on Microsoft Graph.
            if (pathOrUrl.StartsWith("http", StringComparison.OrdinalIgnoreCase))
            {
                if (!NetSafety.IsGraphUrl(pathOrUrl)) throw new GraphException("Refusing to send the sign-in to another host.");
                return pathOrUrl;
            }
            if (!pathOrUrl.StartsWith("/", StringComparison.Ordinal)) throw new GraphException("Refusing an address that is not a Microsoft Graph path.");
            return Root + pathOrUrl;
        }

        public GraphReply Get(string pathOrUrl)
        {
            return Graph.Call("GET", Url(pathOrUrl), account.AccessToken(), null, cancel);
        }

        public GraphReply Post(string path, string jsonBody)
        {
            return Graph.Call("POST", Url(path), account.AccessToken(), jsonBody, cancel);
        }
    }

    // The Intune reads of the app. Run it on a background thread.
    public static class GraphIntune
    {
        // Reads the Intune device, its profiles and their settings, and puts them on the snapshot. Problems are in
        // snapshot.IntuneProblems. The result is also saved for this tenant (IntuneProfiles-<tenant>.json) so it shows next time
        // without signing in. Tenant and the device IDs come from snapshot.Device ("Tenant ID", "Intune device ID", "Device ID").
        public static IntuneResult Read(Account account, Snapshot snap, WaitHandle cancel)
        {
            string tenant = snap.Device == null ? null : snap.Device.Get("Tenant ID");
            string intuneId = snap.Device == null ? null : snap.Device.Get("Intune device ID");
            string entraId = snap.Device == null ? null : snap.Device.Get("Device ID");
            IntuneResult r = IntuneReader.Read(new GraphApi(account, cancel), intuneId, entraId, cancel);
            IntuneReader.Apply(snap, r);
            try { IntuneCache.Save(NameCache.Folder, tenant ?? account.TenantId, r); }
            catch (Exception) { }
            return r;
        }

        // The names of apps, platform scripts and remediations: the whole lists, then one call for each ID the lists do not name.
        // An ID that Intune does not have any more comes back as a deleted mark (see NameCache). The result is merged with the saved
        // names of this tenant and saved, so the next start shows them without signing in. problems gets plain sentences.
        // Apply the result with NameCache.Apply(snap.Intune, result). Run it on a background thread.
        public static Dictionary<string, string> ReadNames(Account account, List<ImeItem> items, string tenant, List<string> problems, WaitHandle cancel)
        {
            string t = Names.IsGuid(tenant) ? tenant : account.TenantId;
            Dictionary<string, string> known = NameCache.Load(t);
            List<ImeItem> copy = new List<ImeItem>();
            if (items != null) lock (items) copy.AddRange(items);
            NameReadResult r = IntuneNameReader.Read(new GraphApi(account, cancel), copy, known, DateTime.UtcNow, cancel);
            if (problems != null) problems.AddRange(r.Problems);
            Dictionary<string, string> merged = new Dictionary<string, string>(known, StringComparer.OrdinalIgnoreCase);
            foreach (KeyValuePair<string, string> kv in r.Names) merged[kv.Key] = kv.Value;
            if (r.Names.Count > 0)
            {
                try { NameCache.Save(t, merged); }
                catch (Exception) { }
            }
            return merged;
        }

        // The saved read for this device, applied to the snapshot. False when there is none.
        public static bool ApplyCached(Snapshot snap)
        {
            string tenant = snap.Device == null ? null : snap.Device.Get("Tenant ID");
            string intuneId = snap.Device == null ? null : snap.Device.Get("Intune device ID");
            IntuneCache c = IntuneCache.Load(NameCache.Folder, tenant, intuneId);
            return c != null && IntuneCache.Apply(snap, c);
        }
    }
}
