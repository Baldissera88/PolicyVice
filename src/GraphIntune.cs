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

        public GraphApi(Account account)
        {
            this.account = account;
        }

        static string Url(string pathOrUrl)
        {
            if (pathOrUrl.StartsWith("https://graph.microsoft.com/", StringComparison.OrdinalIgnoreCase)) return pathOrUrl;
            if (pathOrUrl.StartsWith("http", StringComparison.OrdinalIgnoreCase)) throw new GraphException("Refusing to send the sign-in to another host.");
            return Root + pathOrUrl;
        }

        public GraphReply Get(string pathOrUrl)
        {
            return Graph.Call("GET", Url(pathOrUrl), account.AccessToken(), null);
        }

        public GraphReply Post(string path, string jsonBody)
        {
            return Graph.Call("POST", Url(path), account.AccessToken(), jsonBody);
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
            IntuneResult r = IntuneReader.Read(new GraphApi(account), intuneId, entraId, cancel);
            IntuneReader.Apply(snap, r);
            try { IntuneCache.Save(NameCache.Folder, tenant ?? account.TenantId, r); }
            catch (Exception) { }
            return r;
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
