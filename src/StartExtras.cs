namespace PolicyVice
{
    // Command line options that only the window uses (--layout, --fold, --range, --scale). Package A owns this file.
    public static class StartExtras
    {
        // Hook: called by Program.Main for every argument no other option took. When args[i] is an option of this
        // class, read it (and its value, moving i to the value) and return true so it is not passed on. Otherwise
        // return false. Package A fills this.
        public static bool Take(string[] args, ref int i)
        {
            return false;
        }
    }
}
