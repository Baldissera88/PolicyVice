namespace PolicyVice
{
    using System;
    using System.IO;
    using System.Text;
    using System.Threading;
    using System.Windows.Forms;

    public sealed partial class MainForm
    {
        // Export > Device report: one page about this device as HTML, and as a PDF when Microsoft Edge is on the PC.
        void ExportDeviceReport()
        {
            if (snap == null) return;
            string p = SaveDialog("HTML page|*.html", "PolicyVice device report " + snap.Computer + " " + snap.TakenUtc.ToLocalTime().ToString("yyyy-MM-dd", Inv) + ".html");
            if (p == null) return;
            try
            {
                File.WriteAllText(p, DeviceReport.Html(snap), new UTF8Encoding(false));
                Usage.Count("export_report");
            }
            catch (Exception ex) { Fail(ex); return; }
            string pdf = Path.ChangeExtension(p, ".pdf");
            Status("Saved " + Path.GetFileName(p) + ". Making the PDF…");
            string html = p;
            ThreadPool.QueueUserWorkItem(delegate
            {
                string error;
                bool ok = DeviceReport.TryPdf(html, pdf, out error);
                try
                {
                    BeginInvoke((MethodInvoker)delegate
                    {
                        if (ok) { Status("Saved " + Path.GetFileName(html) + " and " + Path.GetFileName(pdf)); OpenFile(pdf); }
                        else { Status(error ?? "Saved " + Path.GetFileName(html)); OpenFile(html); }
                    });
                }
                catch (Exception) { }
            });
        }
    }
}
