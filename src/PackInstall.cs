using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.IO.Compression;
using System.Net;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

// Downloads and installs the offline English-Arabic dictionary data (the same pack VidLingo uses).
public static class PackInstall
{
    public const string Asset = "vidlingo-dictionary-pack.zip";
    public const string Check = "dict.db";

    public static string Url
    {
        get { return "https://github.com/rhp-build-ssb3fb/vidlingo-dictionary/releases/download/v" + App.Ver + "/" + Asset; }
    }

    public static string TargetDir
    {
        get { return Path.Combine(VidPack.DataDir, "dicts"); }
    }

    public static string Target
    {
        get { return Path.Combine(TargetDir, Check); }
    }

    public static bool Installed
    {
        get { return File.Exists(Target) || VidPack.Available; }
    }

    public static void InstallFromZip(string zip, string sourceLabel)
    {
        Directory.CreateDirectory(TargetDir);
        using (var z = ZipFile.OpenRead(zip))
        {
            ZipArchiveEntry e = null;
            foreach (var x in z.Entries) if (x.Name.Equals(Check, StringComparison.OrdinalIgnoreCase)) { e = x; break; }
            if (e == null) throw new Exception("This zip does not contain " + Check + ".");
            e.ExtractToFile(Target, true);
        }
        VidPack.Reopen();
        if (!VidPack.Available) throw new Exception("Installed, but the dictionary file could not be opened.");
    }

    // Downloads the pack, reporting 0..1 progress. Throws on failure.
    public static async Task Download(IProgress<double> progress, CancellationToken ct)
    {
        try { ServicePointManager.SecurityProtocol |= (SecurityProtocolType)3072 | (SecurityProtocolType)12288; } catch { }
        Directory.CreateDirectory(VidPack.DataDir);
        string tmp = Path.Combine(VidPack.DataDir, Asset + ".download");
        try
        {
            using (var http = new HttpClient { Timeout = Timeout.InfiniteTimeSpan })
            {
                http.DefaultRequestHeaders.UserAgent.ParseAdd("VidLingoDictionary/" + App.Ver);
                using (var resp = await http.GetAsync(Url, HttpCompletionOption.ResponseHeadersRead, ct).ConfigureAwait(false))
                {
                    if (!resp.IsSuccessStatusCode)
                        throw new Exception("The server answered " + (int)resp.StatusCode + " " + resp.ReasonPhrase + " for " + Url);
                    long total = resp.Content.Headers.ContentLength ?? (26L * 1048576L);
                    using (var src = await resp.Content.ReadAsStreamAsync().ConfigureAwait(false))
                    using (var dst = File.Create(tmp))
                    {
                        var buf = new byte[81920];
                        long got = 0; int n;
                        while ((n = await src.ReadAsync(buf, 0, buf.Length, ct).ConfigureAwait(false)) > 0)
                        {
                            dst.Write(buf, 0, n); got += n;
                            progress?.Report(Math.Min(0.9, (double)got / Math.Max(1, total) * 0.9));
                        }
                    }
                }
            }
            progress?.Report(0.95);
            InstallFromZip(tmp, "download");
            progress?.Report(1.0);
        }
        finally
        {
            try { if (File.Exists(tmp)) File.Delete(tmp); } catch { }
        }
    }

    // Ask the user, then download with a progress dialog. Safe to call on the UI thread.
    public static bool AskAndInstall(IWin32Window owner)
    {
        if (VidPack.Available) return true;
        var r = MessageBox.Show(owner,
            "VidLingo Dictionary needs its offline English-Arabic data (about 26 MB) for meanings, definitions, examples and Arabic search.\r\n\r\nDownload it now?",
            "Offline dictionary data", MessageBoxButtons.YesNo, MessageBoxIcon.Question);
        if (r != DialogResult.Yes) return false;
        return InstallWithDialog(owner);
    }

    public static bool InstallWithDialog(IWin32Window owner)
    {
        using (var dlg = new Form())
        {
            dlg.Text = "Downloading the dictionary data";
            dlg.FormBorderStyle = FormBorderStyle.FixedDialog;
            dlg.StartPosition = FormStartPosition.CenterParent;
            dlg.MinimizeBox = false;
            dlg.MaximizeBox = false;
            dlg.ClientSize = new Size(460, 132);
            var lbl = new Label { Text = "Starting the download...", Location = new Point(16, 14), Size = new Size(428, 40) };
            var bar = new ProgressBar { Location = new Point(16, 58), Size = new Size(428, 20), Minimum = 0, Maximum = 100 };
            var cancel = new Button { Text = "Cancel", Location = new Point(356, 92), Size = new Size(88, 28), DialogResult = DialogResult.Cancel };
            dlg.Controls.Add(lbl); dlg.Controls.Add(bar); dlg.Controls.Add(cancel);
            dlg.CancelButton = cancel;
            bool ok = false; string err = null;
            var cts = new CancellationTokenSource();
            cancel.Click += (o, e) => { try { cts.Cancel(); } catch { } };
            var prog = new Progress<double>(p =>
            {
                try
                {
                    bar.Value = (int)Math.Round(Math.Max(0, Math.Min(1, p)) * 100);
                    if (p < 0.9) lbl.Text = "Downloading... " + bar.Value + "%";
                    else if (p < 1) lbl.Text = "Installing...";
                    else lbl.Text = "Done.";
                }
                catch { }
            });
            dlg.Shown += async (o, e) =>
            {
                try { await Download(prog, cts.Token); ok = true; }
                catch (OperationCanceledException) { err = "Cancelled."; }
                catch (Exception ex) { err = ex.Message; }
                try { dlg.DialogResult = ok ? DialogResult.OK : DialogResult.Cancel; dlg.Close(); } catch { }
            };
            dlg.ShowDialog(owner);
            if (!ok && err != null && err != "Cancelled.")
                MessageBox.Show(owner, "The download did not finish:\r\n\r\n" + err + "\r\n\r\nYou can also download the zip from the releases page and use \"Install from a zip file\".", "Dictionary data", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return ok;
        }
    }

    public static void InstallFromZipDialog(IWin32Window owner)
    {
        using (var d = new OpenFileDialog { Title = "Choose the dictionary data zip", Filter = "Zip files (*.zip)|*.zip|All files (*.*)|*.*" })
        {
            if (d.ShowDialog(owner) != DialogResult.OK) return;
            try
            {
                InstallFromZip(d.FileName, "zip");
                MessageBox.Show(owner, "The dictionary data is installed. " + VidPack.CountWords().ToString("N0") + " words are available.", "Dictionary data", MessageBoxButtons.OK, MessageBoxIcon.Information);
            }
            catch (Exception ex)
            {
                MessageBox.Show(owner, "Could not install this file:\r\n\r\n" + ex.Message, "Dictionary data", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        }
    }
}
