using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

// Add, remove and update dictionary packs. Packs are shared with HoverDict.
public class PackManagerForm : Form
{
    readonly Action reload;
    readonly ListView installed = new ListView();
    readonly ListView catalog = new ListView();
    readonly Label status = new Label();
    readonly Label note = new Label();
    List<PackEntry> entries = new List<PackEntry>();

    public PackManagerForm(Action reloadDictionaries)
    {
        reload = reloadDictionaries;
        Text = "Dictionary packs";
        StartPosition = FormStartPosition.CenterParent;
        ClientSize = new Size(820, 560);
        MinimumSize = new Size(700, 480);
        BackColor = Th.Bg;
        ForeColor = Th.UiText;
        Font = new Font("Segoe UI", 10f);

        var head1 = new Label { Text = "Installed packs", Location = new Point(16, 12), AutoSize = true, ForeColor = Th.Head, Font = new Font("Segoe UI", 11f, FontStyle.Bold) };
        installed.Location = new Point(16, 38);
        installed.Size = new Size(788, 190);
        installed.View = View.Details;
        installed.FullRowSelect = true;
        installed.BackColor = Th.Field;
        installed.ForeColor = Th.UiText;
        installed.BorderStyle = BorderStyle.None;
        installed.Columns.Add("Pack", 260);
        installed.Columns.Add("Version", 90);
        installed.Columns.Add("Kinds", 220);
        installed.Columns.Add("Licence", 200);
        installed.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;

        var add = new Button { Text = "Add pack (zip)...", Location = new Point(16, 236), Size = new Size(150, 30) };
        add.Click += (o, e) => AddZip();
        var rem = new Button { Text = "Remove", Location = new Point(174, 236), Size = new Size(100, 30) };
        rem.Click += (o, e) => RemoveSelected();
        var open = new Button { Text = "Open folder", Location = new Point(282, 236), Size = new Size(120, 30) };
        open.Click += (o, e) => { try { System.Diagnostics.Process.Start("explorer.exe", Packs.Root); } catch { } };

        var head2 = new Label { Text = "Available packs", Location = new Point(16, 282), AutoSize = true, ForeColor = Th.Head, Font = new Font("Segoe UI", 11f, FontStyle.Bold) };
        catalog.Location = new Point(16, 308);
        catalog.Size = new Size(788, 132);
        catalog.View = View.Details;
        catalog.FullRowSelect = true;
        catalog.BackColor = Th.Field;
        catalog.ForeColor = Th.UiText;
        catalog.BorderStyle = BorderStyle.None;
        catalog.Columns.Add("Pack", 300);
        catalog.Columns.Add("Version", 90);
        catalog.Columns.Add("Size", 90);
        catalog.Columns.Add("Lang", 80);
        catalog.Columns.Add("Licence", 170);
        catalog.Columns.Add("Type", 110);
        catalog.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
        catalog.SelectedIndexChanged += (o, e) => ShowNote();

        note.Location = new Point(16, 444);
        note.Size = new Size(788, 40);
        note.ForeColor = Th.Dim;
        note.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;

        var inst = new Button { Text = "Install / update", Location = new Point(16, 486), Size = new Size(150, 30) };
        inst.Click += (o, e) => InstallSelected();
        var refresh = new Button { Text = "Refresh list", Location = new Point(174, 486), Size = new Size(120, 30) };
        refresh.Click += (o, e) => LoadCatalog();
        var close = new Button { Text = "Close", Location = new Point(704, 486), Size = new Size(100, 30), DialogResult = DialogResult.OK };

        status.Location = new Point(304, 490);
        status.Size = new Size(390, 24);
        status.ForeColor = Th.Dim;

        Controls.AddRange(new Control[] { head1, installed, add, rem, open, head2, catalog, note, inst, refresh, status, close });
        AcceptButton = close;
        CancelButton = close;

        Shown += (o, e) => { RefreshInstalled(); LoadCatalog(); };
    }

    void RefreshInstalled()
    {
        installed.Items.Clear();
        foreach (var p in Packs.Installed())
        {
            var it = new ListViewItem(p.Name);
            it.SubItems.Add(p.Version);
            var kinds = "";
            if (p.Manifest != null && p.Manifest.files != null)
                kinds = string.Join(", ", p.Manifest.files.Where(f => !string.IsNullOrWhiteSpace(f.kind)).Select(f => f.kind).Distinct());
            it.SubItems.Add(kinds);
            it.SubItems.Add(p.Manifest != null ? p.Manifest.licence : "");
            it.Tag = p;
            installed.Items.Add(it);
        }
    }

    void LoadCatalog()
    {
        status.Text = "Loading the catalog...";
        Task.Run(() =>
        {
            List<PackEntry> list = null; string err = null;
            try { list = Packs.Catalog(); } catch (Exception ex) { err = ex.Message; }
            try
            {
                BeginInvoke(new Action(() =>
                {
                    if (err != null) { status.Text = "Could not load the catalog: " + err; return; }
                    entries = list;
                    catalog.Items.Clear();
                    foreach (var e in entries)
                    {
                        var it = new ListViewItem(string.IsNullOrWhiteSpace(e.name) ? e.id : e.name);
                        it.SubItems.Add(e.version);
                        it.SubItems.Add(e.size > 0 ? (e.size / 1048576.0).ToString("0.0") + " MB" : "");
                        it.SubItems.Add(e.lang);
                        it.SubItems.Add(e.licence);
                        var kind = !string.IsNullOrWhiteSpace(e.type) ? e.type : (e.kinds != null ? string.Join(", ", e.kinds) : "");
                        it.SubItems.Add(kind == "upstream-zip" ? "upstream zip" : kind == "hoverdict-pack" ? "pack" : kind);
                        it.Tag = e;
                        catalog.Items.Add(it);
                    }
                    status.Text = entries.Count == 0 ? "The catalog is empty." : entries.Count + " packs available.";
                    if (entries.Count > 0) { catalog.Items[0].Selected = true; catalog.Select(); }
                    ShowNote();
                }));
            }
            catch { }
        });
    }

    void ShowNote()
    {
        var e = catalog.SelectedItems.Count > 0 ? catalog.SelectedItems[0].Tag as PackEntry : null;
        if (e == null) { note.Text = "Pick a pack to see its licence and what it contains. Packs are shared with HoverDict: a pack installed here also shows up there."; return; }
        var parts = new List<string>();
        if (!string.IsNullOrWhiteSpace(e.licence)) parts.Add("Licence: " + e.licence);
        if (e.kinds != null && e.kinds.Count > 0) parts.Add("Contains: " + string.Join(", ", e.kinds));
        if (!string.IsNullOrWhiteSpace(e.licence_note)) parts.Add(e.licence_note);
        var inst = Packs.Installed().FirstOrDefault(x => string.Equals(x.Id, e.id, StringComparison.OrdinalIgnoreCase));
        if (inst != null) parts.Add(Packs.IsNewer(inst.Version, e.version) ? "Installed: " + inst.Version + " (an update is available)" : "Installed: " + inst.Version);
        note.Text = string.Join("  ", parts);
    }

    void AddZip()
    {
        using (var d = new OpenFileDialog { Title = "Choose a dictionary pack", Filter = "Pack files (*.zip)|*.zip|All files (*.*)|*.*" })
        {
            if (d.ShowDialog(this) != DialogResult.OK) return;
            try
            {
                var p = Packs.InstallZip(d.FileName);
                status.Text = "Installed " + p.Name + " " + p.Version + ".";
                RefreshInstalled();
                if (reload != null) reload();
            }
            catch (Exception ex) { MessageBox.Show(this, ex.Message, "Install pack", MessageBoxButtons.OK, MessageBoxIcon.Warning); }
        }
    }

    void RemoveSelected()
    {
        if (installed.SelectedItems.Count == 0) return;
        var p = installed.SelectedItems[0].Tag as InstalledPack;
        if (p == null) return;
        if (MessageBox.Show(this, "Remove " + p.Name + "?\r\n\r\nThe pack files are deleted from the shared packs folder. Other packs are not touched.", "Remove pack", MessageBoxButtons.YesNo) != DialogResult.Yes) return;
        try
        {
            Packs.Remove(p);
            status.Text = "Removed " + p.Name + ".";
            RefreshInstalled();
            if (reload != null) reload();
        }
        catch (Exception ex) { MessageBox.Show(this, ex.Message, "Remove pack", MessageBoxButtons.OK, MessageBoxIcon.Warning); }
    }

    void InstallSelected()
    {
        if (catalog.SelectedItems.Count == 0) { status.Text = "Pick a pack in the list first."; return; }
        var e = catalog.SelectedItems[0].Tag as PackEntry;
        if (e == null) return;
        if (!string.IsNullOrWhiteSpace(e.licence_note) &&
            MessageBox.Show(this, e.licence_note + "\r\n\r\nInstall this pack?", "Licence", MessageBoxButtons.YesNo, MessageBoxIcon.Information) != DialogResult.Yes) return;

        using (var dlg = new Form())
        {
            dlg.Text = "Installing " + (string.IsNullOrWhiteSpace(e.name) ? e.id : e.name);
            dlg.FormBorderStyle = FormBorderStyle.FixedDialog;
            dlg.StartPosition = FormStartPosition.CenterParent;
            dlg.MinimizeBox = false; dlg.MaximizeBox = false;
            dlg.ClientSize = new Size(420, 110);
            dlg.BackColor = Th.Bg;
            var lbl = new Label { Text = "Downloading...", Location = new Point(14, 14), Size = new Size(390, 24), ForeColor = Th.UiText };
            var bar = new ProgressBar { Location = new Point(14, 44), Size = new Size(390, 18), Minimum = 0, Maximum = 100 };
            dlg.Controls.Add(lbl); dlg.Controls.Add(bar);
            var cts = new CancellationTokenSource();
            dlg.FormClosed += (o, ev) => { try { cts.Cancel(); } catch { } };
            var prog = new Progress<double>(p => { try { bar.Value = (int)Math.Round(Math.Max(0, Math.Min(1, p)) * 100); lbl.Text = p < 0.85 ? "Downloading... " + bar.Value + "%" : "Installing..."; } catch { } });
            string err = null;
            dlg.Shown += (o, ev) =>
            {
                Task.Run(() =>
                {
                    try { Packs.Download(e, prog, cts.Token); }
                    catch (Exception ex) { err = ex.Message; }
                    try { dlg.BeginInvoke(new Action(() => { dlg.DialogResult = err == null ? DialogResult.OK : DialogResult.Cancel; dlg.Close(); })); } catch { }
                });
            };
            dlg.ShowDialog(this);
            if (err != null) { MessageBox.Show(this, "The pack was not installed:\r\n\r\n" + err, "Install pack", MessageBoxButtons.OK, MessageBoxIcon.Warning); return; }
        }
        status.Text = "Installed " + (string.IsNullOrWhiteSpace(e.name) ? e.id : e.name) + " " + e.version + ".";
        RefreshInstalled();
        if (reload != null) reload();
    }
}
