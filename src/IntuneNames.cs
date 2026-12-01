namespace PolicyVice
{
    using System;
    using System.Collections.Generic;
    using System.Globalization;
    using System.Threading;

    // What a read of names found. Names holds the real names and the deleted marks (see NameCache), keyed by lower-case GUID.
    public sealed class NameReadResult
    {
        public Dictionary<string, string> Names = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        // Names from the lists, names found one by one, and IDs Intune says were deleted.
        public int FromLists, FromLookups, Deleted;
        // Plain sentences for what could not be read.
        public List<string> Problems = new List<string>();
        // The technical text behind each problem, for a Details link.
        public List<string> Details = new List<string>();
    }

    // Reads the names of Intune apps, platform scripts and remediations in two steps: the whole lists first, with paging, then one
    // call per ID that is still without a name. An ID that Intune does not know is a deleted object, and is remembered as that.
    public static class IntuneNameReader
    {
        // Every kind of app is in the one mobileApps list: win32LobApp, winGetApp, windowsMobileMSI, officeSuiteApp,
        // microsoftStoreForBusinessApp, win32CatalogApp and the others. Scripts and remediations have a list each.
        public static readonly string[,] Lists =
        {
            { "apps", "/beta/deviceAppManagement/mobileApps?$select=id,displayName" },
            { "platform scripts", "/beta/deviceManagement/deviceManagementScripts?$select=id,displayName" },
            { "remediations", "/beta/deviceManagement/deviceHealthScripts?$select=id,displayName" },
        };

        // One by one, own kind first.
        static readonly string[] AppOne = { "/beta/deviceAppManagement/mobileApps/", "/beta/deviceManagement/deviceManagementScripts/", "/beta/deviceManagement/deviceHealthScripts/" };
        static readonly string[] ScriptOne = { "/beta/deviceManagement/deviceManagementScripts/", "/beta/deviceManagement/deviceHealthScripts/", "/beta/deviceAppManagement/mobileApps/" };
        static readonly string[] RemediationOne = { "/beta/deviceManagement/deviceHealthScripts/", "/beta/deviceManagement/deviceManagementScripts/", "/beta/deviceAppManagement/mobileApps/" };

        public const int MaxPages = 200;
        public const int MaxLookups = 150;
        // A short pause between calls in a loop, so a long list of IDs does not trip the throttle. Tests set it to 0.
        public static int PauseMs = 120;

        public static NameReadResult Read(IGraphApi api, List<ImeItem> items, Dictionary<string, string> known, DateTime nowUtc, WaitHandle cancel)
        {
            NameReadResult res = new NameReadResult();
            if (known == null) known = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

            for (int i = 0; i < Lists.GetLength(0); i++)
            {
                try { ReadList(api, Lists[i, 0], Lists[i, 1], res, cancel); }
                catch (OperationCanceledException) { throw; }
                catch (Exception ex) { Problem(res, ex, "the names of " + Lists[i, 0]); }
            }

            // What the lists did not name, and what is not known to be deleted already.
            Dictionary<string, string> have = new Dictionary<string, string>(known, StringComparer.OrdinalIgnoreCase);
            foreach (KeyValuePair<string, string> kv in res.Names) have[kv.Key] = kv.Value;
            List<ImeItem> todo = NameCache.Unresolved(items, have, nowUtc);
            // A name from the log counts as known only when Graph confirms it, so IDs with a log name are asked too.
            int asked = 0;
            bool throttled = false;
            foreach (ImeItem it in todo)
            {
                if (asked >= MaxLookups) { res.Problems.Add("More than " + MaxLookups + " apps and scripts have no name yet. The rest are asked next time."); break; }
                Check(cancel);
                string id = IdKey.Normalize(it.Id);
                if (id == null) continue;
                if (asked > 0) Pause(cancel);
                asked++;
                try
                {
                    string name;
                    bool deleted;
                    LookUp(api, it, id, out name, out deleted, cancel);
                    if (name != null)
                    {
                        res.Names[id] = name;
                        res.FromLookups++;
                    }
                    else if (deleted)
                    {
                        res.Names[id] = NameCache.DeletedMark(nowUtc);
                        res.Deleted++;
                    }
                }
                catch (OperationCanceledException) { throw; }
                catch (Exception ex)
                {
                    GraphException ge = ex as GraphException;
                    Problem(res, ex, "some names");
                    if (ge != null && ge.Throttled) { throttled = true; break; }
                }
            }
            if (throttled) res.Problems.Add("The rest of the names are asked next time.");
            return res;
        }

        static void ReadList(IGraphApi api, string what, string url, NameReadResult res, WaitHandle cancel)
        {
            int pages = 0;
            while (!string.IsNullOrEmpty(url) && pages++ < MaxPages)
            {
                Check(cancel);
                if (pages > 1) Pause(cancel);
                GraphReply r = api.Get(url);
                IntuneReader.Fail(r, "the names of " + what, "DeviceManagementApps.Read.All, DeviceManagementScripts.Read.All or DeviceManagementConfiguration.Read.All");
                List<object> value = ImeJson.Get(r.Json, "value") as List<object>;
                if (value != null)
                {
                    foreach (object o in value)
                    {
                        Dictionary<string, object> item = o as Dictionary<string, object>;
                        string id = IdKey.Normalize(IntuneDeviceInfo.S(item, "id"));
                        string name = IntuneDeviceInfo.S(item, "displayName");
                        if (id == null || string.IsNullOrEmpty(name)) continue;
                        res.Names[id] = name;
                        res.FromLists++;
                    }
                }
                string next = ProfileParser.Next(r.Json);
                // The next page is read only from Microsoft Graph, because the sign-in goes with every call.
                if (next != null && !NetSafety.IsGraphUrl(next)) throw new GraphException("The list of " + what + " pointed to an address outside Microsoft Graph, so it was not followed.");
                url = next;
            }
        }

        // Asks for one ID, in its own kind first. A 404 everywhere means it was deleted. Any other error is thrown.
        static void LookUp(IGraphApi api, ImeItem it, string id, out string name, out bool deleted, WaitHandle cancel)
        {
            name = null;
            deleted = false;
            string[] order = it.Kind == ImeKinds.Win32App ? AppOne : it.Kind == ImeKinds.Remediation ? RemediationOne : ScriptOne;
            int notFound = 0;
            for (int i = 0; i < order.Length; i++)
            {
                Check(cancel);
                if (i > 0) Pause(cancel);
                GraphReply r = api.Get(order[i] + id);
                if (r.Status == 200)
                {
                    name = IntuneDeviceInfo.S(r.Json, "displayName");
                    if (!string.IsNullOrEmpty(name)) return;
                    name = null;
                    return;
                }
                if (IsNotFound(r)) { notFound++; continue; }
                IntuneReader.Fail(r, "the name of an app or script", null);
            }
            deleted = notFound == order.Length;
        }

        // Intune answers 404 for an ID it does not have. For an ID of another kind it can also answer 400 with a text that says
        // the resource was not found, so that is read the same way.
        public static bool IsNotFound(GraphReply r)
        {
            if (r == null) return false;
            if (r.Status == 404) return true;
            if (r.Status != 400) return false;
            Dictionary<string, object> e = ImeJson.Get(r.Json, "error") as Dictionary<string, object>;
            string code = IntuneDeviceInfo.S(e, "code") ?? "";
            string msg = IntuneDeviceInfo.S(e, "message") ?? "";
            return code.IndexOf("NotFound", StringComparison.OrdinalIgnoreCase) >= 0 || msg.IndexOf("not found", StringComparison.OrdinalIgnoreCase) >= 0;
        }

        static void Problem(NameReadResult res, Exception ex, string what)
        {
            string text = GraphErrors.Sentence(ex);
            if (!res.Problems.Contains(text)) res.Problems.Add(text);
            GraphException ge = ex as GraphException;
            res.Details.Add(what + ": " + (ge != null && ge.Technical != null ? ge.Technical : ex.Message));
        }

        static void Pause(WaitHandle cancel)
        {
            if (PauseMs <= 0) return;
            if (cancel != null) { if (cancel.WaitOne(PauseMs)) throw new OperationCanceledException(); }
            else Thread.Sleep(PauseMs);
        }

        static void Check(WaitHandle cancel)
        {
            if (cancel != null && cancel.WaitOne(0)) throw new OperationCanceledException();
        }
    }
}
