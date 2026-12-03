namespace PolicyVice
{
    using System;
    using System.Collections.Generic;
    using System.Threading;

    // The Intune device reads of the app over HTTP. Run each on a background thread. Everything that can be tested is in IntuneDevices.cs.
    public static class GraphDevices
    {
        static string Tenant(Account account, string tenant)
        {
            return Names.IsGuid(tenant) ? tenant : account.TenantId;
        }

        // The saved list of the tenant, or null. Does not need a sign-in.
        public static DeviceListCache LoadCached(string tenant)
        {
            return DeviceListCache.Load(NameCache.Folder, tenant);
        }

        // Reads every Intune device, saves the list for this tenant and returns it. progress gets the number of devices read so far.
        public static DeviceListResult ReadList(Account account, string tenant, Action<int> progress, WaitHandle cancel)
        {
            DeviceListResult r = DeviceListReader.ReadAll(new GraphApi(account, cancel), progress, cancel);
            try { DeviceListCache.Save(NameCache.Folder, Tenant(account, tenant), r); }
            catch (Exception) { }
            return r;
        }

        // Devices whose name starts with the text, for a large tenant. Not saved.
        public static DeviceListResult SearchPrefix(Account account, string prefix, Action<int> progress, WaitHandle cancel)
        {
            return DeviceListReader.SearchPrefix(new GraphApi(account, cancel), prefix, progress, cancel);
        }

        // Reads one device. The saved names of apps, scripts and remediations of the tenant (NameCache) name a remediation that Intune does not name.
        public static RemoteIntuneDevice ReadDevice(Account account, string tenant, string intuneDeviceId, bool groups, Action<string> progress, WaitHandle cancel)
        {
            DeviceReadOptions o = new DeviceReadOptions();
            o.Groups = groups;
            o.Names = NameCache.Load(Tenant(account, tenant));
            return RemoteIntuneReader.Read(new GraphApi(account, cancel), intuneDeviceId, o, progress, cancel);
        }

        // Forget removes the saved list.
        public static void ForgetList(string tenant)
        {
            DeviceListCache.Delete(NameCache.Folder, tenant);
        }
    }
}
