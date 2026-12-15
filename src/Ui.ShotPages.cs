namespace PolicyVice
{
    using System.Windows.Forms;

    // Screenshot pages of the new layout. Package A owns this file.
    public sealed partial class MainForm
    {
        // Hook: called by Shot() for a --page name it does not know. Return the dialog to show, or null when the page is
        // shown in the main window (or is not known). Package A fills this.
        Form ShotPage(string page, string select)
        {
            return null;
        }
    }
}
