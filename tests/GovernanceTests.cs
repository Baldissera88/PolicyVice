namespace PolicyVice.Tests
{
    using System;
    using System.Collections.Generic;

    public static class GovernanceTests
    {
        public static void Run()
        {
            Func<string, object> real = Governance.Read;
            try
            {
                Flags();
                Stay();
                Client();
                Updates();
                Active();
            }
            finally { Governance.Read = real; }
        }

        static void Set(Dictionary<string, object> values)
        {
            Governance.Read = delegate (string n) { object v; return values.TryGetValue(n, out v) ? v : null; };
        }

        static void Flags()
        {
            Set(new Dictionary<string, object>());
            T.Check(!Governance.UpdateCheckOff && !Governance.UpdateInstallOff && !Governance.SignInOff && !Governance.HistoryOff, "nothing set: nothing is turned off");
            T.Check(!Governance.StayForbidden, "nothing set: staying signed in is the user's choice");
            T.Check(Governance.PolicyClientId == null && !Governance.ClientIdInvalid, "nothing set: no client ID");
            T.Equal(0, Governance.Active().Count, "nothing set: no line for Settings");
            Set(new Dictionary<string, object> { { Governance.DisableSignIn, 1 }, { Governance.DisableHistory, 1 } });
            T.Check(Governance.SignInOff && Governance.HistoryOff, "DWORD 1 turns sign-in and history off");
            T.Check(!Governance.UpdateCheckOff, "the other values stay as they were");
            Set(new Dictionary<string, object> { { Governance.DisableSignIn, 0 } });
            T.Check(!Governance.SignInOff, "DWORD 0 is not a rule");
            Set(new Dictionary<string, object> { { Governance.DisableSignIn, "1" } });
            T.Check(Governance.SignInOff, "a value stored as text 1 still counts");
            Set(new Dictionary<string, object> { { Governance.DisableSignIn, "yes" } });
            T.Check(!Governance.SignInOff, "text that is not a number is not a rule");
            Set(new Dictionary<string, object> { { Governance.DisableSignIn, 5L } });
            T.Check(Governance.SignInOff, "any number that is not 0 counts");
            Governance.Read = delegate (string n) { throw new InvalidOperationException("no access"); };
            T.Check(!Governance.SignInOff && Governance.PolicyClientId == null, "a reader that fails means no rule");
        }

        static void Stay()
        {
            Set(new Dictionary<string, object> { { Governance.StaySignedIn, 0 } });
            T.Check(Governance.StayForbidden, "StaySignedIn 0 forbids keeping the sign-in");
            Set(new Dictionary<string, object> { { Governance.StaySignedIn, 1 } });
            T.Check(!Governance.StayForbidden, "StaySignedIn 1 is no rule: the user chooses");
        }

        static void Client()
        {
            string id = "14d82eec-204b-4c2f-b7e8-296a70dab67e";
            Set(new Dictionary<string, object> { { Governance.ClientId, " {" + id.ToUpperInvariant() + "} " } });
            T.Equal(id, Governance.PolicyClientId, "the client ID is trimmed, without braces, in lower case");
            Set(new Dictionary<string, object> { { Governance.ClientId, "not an id" } });
            T.Check(Governance.PolicyClientId == null && Governance.ClientIdInvalid, "text that is not an ID is ignored and reported");
            Set(new Dictionary<string, object> { { Governance.ClientId, "" } });
            T.Check(Governance.PolicyClientId == null && !Governance.ClientIdInvalid, "an empty value is no rule");
            Set(new Dictionary<string, object> { { Governance.ClientId, 7 } });
            T.Check(Governance.PolicyClientId == null, "a number is not an ID");
        }

        static void Updates()
        {
            Updater.Policy = Governance.Flag;
            Set(new Dictionary<string, object> { { Governance.DisableUpdateCheck, 1 } });
            T.Check(Governance.UpdateCheckOff && Governance.UpdateInstallOff, "no update check also means no install");
            T.Check(Updater.PolicyBlocksCheck && Updater.PolicyBlocksInstall, "the updater follows the policy");
            Set(new Dictionary<string, object> { { Governance.DisableUpdateInstall, 1 } });
            T.Check(!Governance.UpdateCheckOff && Governance.UpdateInstallOff, "DisableUpdateInstall leaves the check on");
            T.Check(!Updater.PolicyBlocksCheck && Updater.PolicyBlocksInstall, "the check runs, the install does not");
            T.Equal(@"SOFTWARE\Policies\PolicyVice", Governance.Key, "the key of the policy values");
            T.Equal(Governance.Key, Updater.PolicyKey, "the updater reads the same key");
        }

        static void Active()
        {
            Set(new Dictionary<string, object>
            {
                { Governance.DisableUpdateInstall, 1 }, { Governance.DisableSignIn, 1 }, { Governance.StaySignedIn, 0 },
                { Governance.ClientId, "14d82eec-204b-4c2f-b7e8-296a70dab67e" }, { Governance.DisableHistory, 1 }
            });
            List<string> l = Governance.Active();
            T.Equal(5, l.Count, "one line for each value that is set");
            foreach (string s in l) T.Check(s.EndsWith(".") && s.Contains("("), "each line is a sentence that names the value: " + s);
            Set(new Dictionary<string, object> { { Governance.ClientId, "junk" } });
            T.Check(Governance.Active().Count == 1 && Governance.Active()[0].Contains("ignored"), "a client ID that is not an ID is said to be ignored");
        }
    }
}
