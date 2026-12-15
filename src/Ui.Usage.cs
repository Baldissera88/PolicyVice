namespace PolicyVice
{
    // The usage data side of the main window. Package B owns this file.
    public sealed partial class MainForm
    {
        // Hook: called once when the window is shown, after StartUpdates(). Gate: never in a demo or screenshot run.
        // Package B fills this.
        void StartUsage()
        {
        }
    }
}
