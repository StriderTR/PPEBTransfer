// PPEB File Transfer Interface - main window.
// Created by Claude for "The Classic Geek".
// PicoPEB and the XFER tool are by JasonACT.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.IO.Compression;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Reflection;
using System.Windows.Forms;

[assembly: AssemblyTitle("PPEB File Transfer Interface")]
[assembly: AssemblyProduct("PPEB File Transfer Interface")]
[assembly: AssemblyCompany("The Classic Geek")]
[assembly: AssemblyVersion("1.0.0.0")]

namespace PPEBTransfer
{
    class MainForm : Form
    {
        readonly List<Job> queue = new List<Job>();
        Session session;

        string pcFolder;
        string sdFolder = "/";
        List<RemoteEntry> sdEntries;       // null until the current folder is listed
        // Files sent but not yet seen in a listing of their folder.
        readonly List<string> unconfirmed = new List<string>();
        int lastProgressTick;

        Button connectButton, sendButton, getButton;
        Label statusLabel, noteLabel;
        TextBox ipLine, pcPath, sdPath, logBox;
        ListView pcList, sdList;
        ListBox queueList;
        ProgressBar progress;
        CheckBox autoBox;

        readonly string settingsFile = Path.Combine(Application.StartupPath, "settings.txt");

        [STAThread]
        static void Main()
        {
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.Run(new MainForm());
        }

        MainForm()
        {
            Text = "PPEB File Transfer Interface";
            Font = new Font("Segoe UI", 9f);
            AutoScaleDimensions = new SizeF(96f, 96f);
            AutoScaleMode = AutoScaleMode.Dpi;
            ClientSize = new Size(960, 680);
            MinimumSize = new Size(760, 560);
            StartPosition = FormStartPosition.CenterScreen;
            using (Stream s = Assembly.GetExecutingAssembly().GetManifestResourceStream("app.ico"))
                if (s != null) Icon = new Icon(s);
            BuildLayout();
            LoadSettings();
            ShowPcFolder(pcFolder);
            ShowSdFolder();
            UpdateState();
            FormClosing += OnClosingForm;
        }

        // ---------- layout ----------

        static TableLayoutPanel Table(int columns, int rows)
        {
            TableLayoutPanel t = new TableLayoutPanel();
            t.Dock = DockStyle.Fill;
            t.ColumnCount = columns;
            t.RowCount = rows;
            t.Margin = new Padding(0);
            return t;
        }

        static Button MakeButton(string text, EventHandler click)
        {
            Button b = new Button();
            b.Text = text;
            b.AutoSize = true;
            b.MinimumSize = new Size(80, 28);
            b.Click += click;
            return b;
        }

        static ListView MakeList()
        {
            ListView v = new ListView();
            v.Dock = DockStyle.Fill;
            v.View = View.Details;
            v.FullRowSelect = true;
            v.HideSelection = false;
            v.Columns.Add("Name", 270);
            v.Columns.Add("Size / type", 100);
            return v;
        }

        static TextBox PathBox(Action go)
        {
            TextBox t = new TextBox();
            t.Anchor = AnchorStyles.Left | AnchorStyles.Right;
            t.KeyDown += delegate(object s, KeyEventArgs e)
            {
                if (e.KeyCode == Keys.Enter) { e.SuppressKeyPress = true; go(); }
            };
            return t;
        }

        GroupBox Pane(string title, TextBox path, ListView list, Button first, Button second)
        {
            TableLayoutPanel t = Table(3, 2);
            t.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            t.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            t.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            t.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            t.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            t.Controls.Add(path, 0, 0);
            t.Controls.Add(first, 1, 0);
            t.Controls.Add(second, 2, 0);
            t.Controls.Add(list, 0, 1);
            t.SetColumnSpan(list, 3);
            GroupBox g = new GroupBox();
            g.Text = title;
            g.Dock = DockStyle.Fill;
            g.Controls.Add(t);
            return g;
        }

        void BuildLayout()
        {
            TableLayoutPanel main = Table(1, 6);
            main.Padding = new Padding(8);
            main.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            main.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            main.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            main.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            main.RowStyles.Add(new RowStyle(SizeType.Percent, 65));
            main.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            main.RowStyles.Add(new RowStyle(SizeType.Percent, 35));

            TableLayoutPanel top = Table(4, 1);
            top.AutoSize = true;
            top.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            top.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            top.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            top.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            connectButton = MakeButton("Connect", ToggleConnection);
            statusLabel = new Label();
            statusLabel.AutoSize = true;
            statusLabel.Font = new Font(Font, FontStyle.Bold);
            statusLabel.Anchor = AnchorStyles.Left;
            statusLabel.Margin = new Padding(10, 3, 3, 3);
            top.Controls.Add(connectButton, 0, 0);
            top.Controls.Add(statusLabel, 1, 0);
            top.Controls.Add(MakeButton("Help", delegate { ShowHelp(); }), 2, 0);
            top.Controls.Add(MakeButton("About", delegate { ShowAbout(); }), 3, 0);
            main.Controls.Add(top, 0, 0);

            noteLabel = new Label();
            noteLabel.Text = "Note: the PPEB is unresponsive while connected. Click Disconnect to regain control of it.";
            noteLabel.AutoSize = true;
            noteLabel.Dock = DockStyle.Fill;
            noteLabel.Padding = new Padding(6, 4, 6, 4);
            noteLabel.Margin = new Padding(3);
            noteLabel.BorderStyle = BorderStyle.FixedSingle;
            main.Controls.Add(noteLabel, 0, 1);

            FlowLayoutPanel ipRow = new FlowLayoutPanel();
            ipRow.AutoSize = true;
            ipRow.Dock = DockStyle.Fill;
            ipRow.WrapContents = false;
            Label ipLabel = new Label();
            ipLabel.Text = "Line for autoload.cfg:";
            ipLabel.AutoSize = true;
            ipLabel.Margin = new Padding(3, 8, 3, 3);
            ipLine = new TextBox();
            ipLine.ReadOnly = true;
            ipLine.Width = 220;
            ipLine.Margin = new Padding(3, 5, 3, 3);
            ipLine.Text = AddressLines()[0];
            Button copy = MakeButton("Copy", delegate { try { Clipboard.SetText(ipLine.Text); } catch { } });
            Button others = MakeButton("All addresses", delegate
            {
                MessageBox.Show(this, "Use the one on the same network as the PicoPEB:\n\n" +
                    string.Join("\n", AddressLines().ToArray()), Text);
            });
            ipRow.Controls.AddRange(new Control[] { ipLabel, ipLine, copy, others });
            main.Controls.Add(ipRow, 0, 2);

            TableLayoutPanel panes = Table(3, 1);
            panes.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
            panes.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            panes.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
            panes.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

            pcList = MakeList();
            pcPath = PathBox(delegate { ShowPcFolder(pcPath.Text); });
            pcList.ItemActivate += delegate { OpenPcItem(); };
            pcList.ItemDrag += delegate
            {
                List<string> files = SelectedPcFiles();
                if (files.Count > 0) pcList.DoDragDrop(new DataObject(DataFormats.FileDrop, files.ToArray()), DragDropEffects.Copy);
            };
            panes.Controls.Add(Pane("This PC", pcPath, pcList,
                MakeButton("Up", delegate { PcUp(); }),
                MakeButton("Browse...", delegate { BrowsePc(); })), 0, 0);

            FlowLayoutPanel middle = new FlowLayoutPanel();
            middle.FlowDirection = FlowDirection.TopDown;
            middle.AutoSize = true;
            middle.Anchor = AnchorStyles.None;
            sendButton = MakeButton("Send  >>", delegate { QueueSends(SelectedPcFiles()); });
            getButton = MakeButton("<<  Get", delegate { QueueGets(); });
            middle.Controls.Add(sendButton);
            middle.Controls.Add(getButton);
            panes.Controls.Add(middle, 1, 0);

            sdList = MakeList();
            sdPath = PathBox(delegate { GoSd(sdPath.Text); });
            sdList.ItemActivate += delegate { OpenSdItem(); };
            sdList.AllowDrop = true;
            sdList.DragEnter += delegate(object s, DragEventArgs e)
            {
                e.Effect = e.Data.GetDataPresent(DataFormats.FileDrop) ? DragDropEffects.Copy : DragDropEffects.None;
            };
            sdList.DragDrop += delegate(object s, DragEventArgs e)
            {
                string[] files = e.Data.GetData(DataFormats.FileDrop) as string[];
                // Let the drag finish before any message box appears.
                if (files != null) BeginInvoke((Action)delegate { QueueSends(new List<string>(files)); });
            };
            panes.Controls.Add(Pane("PicoPEB SD card", sdPath, sdList,
                MakeButton("Up", delegate { SdUp(); }),
                MakeButton("Go / Refresh", delegate { GoSd(sdPath.Text); })), 2, 0);
            main.Controls.Add(panes, 0, 3);

            TableLayoutPanel bar = Table(4, 1);
            bar.AutoSize = true;
            bar.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            bar.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            bar.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            bar.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            progress = new ProgressBar();
            progress.Anchor = AnchorStyles.Left | AnchorStyles.Right;
            autoBox = new CheckBox();
            autoBox.Text = "Disconnect when queue finishes";
            autoBox.AutoSize = true;
            autoBox.Anchor = AnchorStyles.Left;
            autoBox.CheckedChanged += delegate { if (session != null) session.AutoDisconnect = autoBox.Checked; };
            bar.Controls.Add(progress, 0, 0);
            bar.Controls.Add(autoBox, 1, 0);
            bar.Controls.Add(MakeButton("Remove selected", delegate { RemoveQueued(false); }), 2, 0);
            bar.Controls.Add(MakeButton("Clear queue", delegate { RemoveQueued(true); }), 3, 0);
            main.Controls.Add(bar, 0, 4);

            TabControl tabs = new TabControl();
            tabs.Dock = DockStyle.Fill;
            TabPage queuePage = new TabPage("Queue");
            queueList = new ListBox();
            queueList.Dock = DockStyle.Fill;
            queueList.IntegralHeight = false;
            queueList.HorizontalScrollbar = true;
            queuePage.Controls.Add(queueList);
            TabPage logPage = new TabPage("Log");
            logBox = new TextBox();
            logBox.Multiline = true;
            logBox.ReadOnly = true;
            logBox.ScrollBars = ScrollBars.Both;
            logBox.WordWrap = false;
            logBox.MaxLength = 0;
            logBox.Dock = DockStyle.Fill;
            logPage.Controls.Add(logBox);
            tabs.TabPages.Add(queuePage);
            tabs.TabPages.Add(logPage);
            main.Controls.Add(tabs, 0, 5);

            Controls.Add(main);
        }

        static List<string> AddressLines()
        {
            List<string> first = new List<string>();
            List<string> rest = new List<string>();
            try
            {
                foreach (NetworkInterface n in NetworkInterface.GetAllNetworkInterfaces())
                {
                    if (n.OperationalStatus != OperationalStatus.Up || n.NetworkInterfaceType == NetworkInterfaceType.Loopback) continue;
                    IPInterfaceProperties p = n.GetIPProperties();
                    foreach (UnicastIPAddressInformation a in p.UnicastAddresses)
                    {
                        if (a.Address.AddressFamily != AddressFamily.InterNetwork) continue;
                        string line = "XFER=" + a.Address + ":" + Wire.Port;
                        if (p.GatewayAddresses.Count > 0) first.Add(line); else rest.Add(line);
                    }
                }
            }
            catch { }
            first.AddRange(rest);
            if (first.Count == 0) first.Add("(no network found)");
            return first;
        }

        // ---------- PC side ----------

        void ShowPcFolder(string folder)
        {
            try
            {
                DirectoryInfo dir = new DirectoryInfo(folder);
                DirectoryInfo[] folders = dir.GetDirectories();
                FileInfo[] files = dir.GetFiles();
                pcList.BeginUpdate();
                pcList.Items.Clear();
                foreach (DirectoryInfo d in folders)
                {
                    if ((d.Attributes & FileAttributes.Hidden) != 0) continue;
                    ListViewItem item = pcList.Items.Add("[" + d.Name + "]");
                    item.SubItems.Add("Folder");
                    item.Tag = d;
                }
                foreach (FileInfo f in files)
                {
                    if ((f.Attributes & FileAttributes.Hidden) != 0) continue;
                    ListViewItem item = pcList.Items.Add(f.Name);
                    item.SubItems.Add(f.Length.ToString("N0"));
                    item.Tag = f;
                }
                pcList.EndUpdate();
                pcFolder = dir.FullName;
                SaveSettings();     // remember it right away, not only on exit
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, "Can't open that folder.\n\n" + ex.Message, Text);
            }
            pcPath.Text = pcFolder;
        }

        void OpenPcItem()
        {
            if (pcList.SelectedItems.Count == 0) return;
            DirectoryInfo d = pcList.SelectedItems[0].Tag as DirectoryInfo;
            if (d != null) ShowPcFolder(d.FullName);
            else QueueSends(SelectedPcFiles());
        }

        void PcUp()
        {
            DirectoryInfo parent = Directory.GetParent(pcFolder);
            if (parent != null) ShowPcFolder(parent.FullName);
        }

        void BrowsePc()
        {
            using (FolderBrowserDialog d = new FolderBrowserDialog())
            {
                d.SelectedPath = pcFolder;
                if (d.ShowDialog(this) == DialogResult.OK) ShowPcFolder(d.SelectedPath);
            }
        }

        List<string> SelectedPcFiles()
        {
            List<string> result = new List<string>();
            foreach (ListViewItem item in pcList.SelectedItems)
            {
                FileInfo f = item.Tag as FileInfo;
                if (f != null) result.Add(f.FullName);
            }
            return result;
        }

        // ---------- SD card side ----------

        static string Normalize(string path)
        {
            string[] parts = path.Replace('\\', '/').Split(new char[] { '/' }, StringSplitOptions.RemoveEmptyEntries);
            return parts.Length == 0 ? "/" : "/" + string.Join("/", parts) + "/";
        }

        void GoSd(string folder)
        {
            string target = Normalize(folder.Trim());
            string problem = Wire.CheckPath(target);
            if (problem != null) { MessageBox.Show(this, problem, Text); return; }
            if (target != sdFolder) sdEntries = null;
            sdFolder = target;
            ShowSdFolder();
            RequestListing();
        }

        void SdUp()
        {
            string t = sdFolder.TrimEnd('/');
            int i = t.LastIndexOf('/');
            GoSd(i < 0 ? "/" : t.Substring(0, i + 1));
        }

        // Only one listing waits in the queue at a time, always at the end,
        // so it also shows the results of any sends ahead of it.
        void RequestListing()
        {
            lock (queue)
            {
                // The first job may be running, so it is left alone.
                int start = (session != null && session.Connected) ? 1 : 0;
                for (int i = queue.Count - 1; i >= start; i--)
                    if (queue[i].Kind == JobKind.List) queue.RemoveAt(i);
                Job job = new Job();
                job.Kind = JobKind.List;
                job.Remote = sdFolder;
                queue.Add(job);
                System.Threading.Monitor.PulseAll(queue);
            }
            RefreshQueue();
        }

        void ShowSdFolder()
        {
            sdPath.Text = sdFolder;
            sdList.BeginUpdate();
            sdList.Items.Clear();
            if (sdEntries == null)
            {
                sdList.Items.Add("(not listed yet - Connect, then press T on the TI)");
            }
            else
            {
                foreach (bool folders in new bool[] { true, false })
                    foreach (RemoteEntry e in sdEntries)
                    {
                        if (e.IsFolder != folders) continue;
                        ListViewItem item = sdList.Items.Add(e.IsFolder ? "[" + e.Name + "]" : e.Name);
                        item.SubItems.Add(e.IsFolder ? "Folder" : "File");
                        item.Tag = e;
                    }
            }
            sdList.EndUpdate();
        }

        void OpenSdItem()
        {
            if (sdList.SelectedItems.Count == 0) return;
            RemoteEntry e = sdList.SelectedItems[0].Tag as RemoteEntry;
            if (e == null) return;
            if (e.IsFolder) GoSd(sdFolder + e.Name + "/");
            else QueueGets();
        }

        bool OnCard(string name)
        {
            if (sdEntries == null) return false;
            foreach (RemoteEntry e in sdEntries)
                if (string.Equals(e.Name, name, StringComparison.OrdinalIgnoreCase)) return true;
            return false;
        }

        // ---------- queueing ----------

        bool Confirm(string message)
        {
            return MessageBox.Show(this, message, Text, MessageBoxButtons.YesNo, MessageBoxIcon.Warning) == DialogResult.Yes;
        }

        void QueueSends(List<string> files)
        {
            if (Normalize(sdPath.Text.Trim()) != sdFolder)
            {
                MessageBox.Show(this, "The SD card path was edited. Click Go / Refresh (or press Enter in it) first.", Text);
                return;
            }
            List<Job> jobs = new List<Job>();
            List<string> problems = new List<string>();
            foreach (string file in files)
            {
                if (!File.Exists(file)) { problems.Add(Path.GetFileName(file) + ": folders can't be sent."); continue; }
                string name = Path.GetFileName(file);
                string problem = Wire.CheckPath(sdFolder + name);
                if (problem != null) { problems.Add(name + ": " + problem); continue; }
                string warning = CartridgeWarning(file);
                if (warning != null && !Confirm(name + "\n\n" + warning + "\n\nSend it anyway?")) continue;
                if (OnCard(name) && !Confirm(name + " is already in " + sdFolder + " on the SD card.\n\nReplace it?")) continue;
                Job job = new Job();
                job.Kind = JobKind.Send;
                job.Local = file;
                job.Remote = sdFolder + name;
                jobs.Add(job);
            }
            if (problems.Count > 0) MessageBox.Show(this, string.Join("\n", problems.ToArray()), Text);
            if (jobs.Count == 0) return;
            lock (queue) queue.AddRange(jobs);
            RequestListing();
        }

        // RPK and ZIP cartridges load only if the files inside end in
        // C, D, G, 8 or 9 followed by .BIN.
        static string CartridgeWarning(string file)
        {
            string ext = Path.GetExtension(file).ToLowerInvariant();
            if (ext != ".rpk" && ext != ".zip") return null;
            try
            {
                using (FileStream s = File.OpenRead(file))
                using (ZipArchive zip = new ZipArchive(s, ZipArchiveMode.Read))
                {
                    foreach (ZipArchiveEntry e in zip.Entries)
                    {
                        string n = e.Name.ToUpperInvariant();
                        if (n.Length > 4 && n.EndsWith(".BIN") && "CDG89".IndexOf(n[n.Length - 5]) >= 0) return null;
                    }
                }
                return "The PicoPEB may not load this as a cartridge: no file inside ends in C, D, G, 8 or 9 followed by .BIN.";
            }
            catch (Exception)
            {
                return "This file could not be read as a ZIP or RPK archive.";
            }
        }

        void QueueGets()
        {
            List<Job> jobs = new List<Job>();
            foreach (ListViewItem item in sdList.SelectedItems)
            {
                RemoteEntry e = item.Tag as RemoteEntry;
                if (e == null || e.IsFolder) continue;
                // The name comes from the device, so make sure it is a plain file name.
                if (e.Name.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0)
                {
                    MessageBox.Show(this, "Windows can't use this file name:\n\n" + e.Name, Text);
                    continue;
                }
                string target = Path.Combine(pcFolder, e.Name);
                if (File.Exists(target) && !Confirm(e.Name + " is already in\n" + pcFolder + "\n\nReplace it?")) continue;
                Job job = new Job();
                job.Kind = JobKind.Get;
                job.Remote = sdFolder + e.Name;
                job.Local = target;
                jobs.Add(job);
            }
            if (jobs.Count == 0) return;
            lock (queue)
            {
                queue.AddRange(jobs);
                System.Threading.Monitor.PulseAll(queue);
            }
            RefreshQueue();
        }

        void RemoveQueued(bool all)
        {
            lock (queue)
            {
                // While connected the first job may be in progress.
                int start = (session != null && session.Connected) ? 1 : 0;
                if (all)
                {
                    if (queue.Count > start) queue.RemoveRange(start, queue.Count - start);
                }
                else
                {
                    // Match by object, in case the queue moved since it was drawn.
                    Job picked = queueList.SelectedItem as Job;
                    if (picked != null && queue.IndexOf(picked) >= start) queue.Remove(picked);
                }
            }
            RefreshQueue();
        }

        void RefreshQueue()
        {
            int selected = queueList.SelectedIndex;
            queueList.BeginUpdate();
            queueList.Items.Clear();
            lock (queue)
                foreach (Job j in queue) queueList.Items.Add(j);
            if (selected >= 0 && selected < queueList.Items.Count) queueList.SelectedIndex = selected;
            queueList.EndUpdate();
        }

        // ---------- session ----------

        void ToggleConnection(object sender, EventArgs args)
        {
            if (session != null)
            {
                session.Stop();
                connectButton.Enabled = false;
                statusLabel.Text = session.Connected ? "Disconnecting after the current item..." : "Stopping...";
                return;
            }
            bool needListing;
            lock (queue) needListing = !queue.Exists(delegate(Job j) { return j.Kind == JobKind.List; });
            if (needListing) RequestListing();

            Session s = new Session(queue);
            s.AutoDisconnect = autoBox.Checked;
            s.Log += delegate(string m) { OnUi(delegate { AddLog(m); }); };
            s.OnConnected += delegate { OnUi(UpdateState); };
            s.JobStarted += delegate(Job j) { OnUi(delegate { progress.Value = 0; statusLabel.Text = "Working: " + j.Kind + " " + j.Remote; }); };
            s.JobEnded += delegate(Job j, bool ok) { OnUi(delegate { Finished(j, ok); }); };
            s.Listed += delegate(string f, List<RemoteEntry> e) { OnUi(delegate { Listed(f, e); }); };
            s.Progress += ReportProgress;
            s.Ended += delegate { OnUi(delegate { session = null; progress.Value = 0; UpdateState(); RefreshQueue(); }); };
            try { s.Start(); }
            catch (Exception ex)
            {
                MessageBox.Show(this, "Can't open port " + Wire.Port + ". Is PPEB2_XFER or another copy of this program running?\n\n" + ex.Message, Text);
                return;
            }
            session = s;
            AddLog("Waiting for the PicoPEB on port " + Wire.Port + "...");
            UpdateState();
        }

        void OnUi(Action action)
        {
            if (IsDisposed || !IsHandleCreated) return;
            try { BeginInvoke(action); }
            catch (InvalidOperationException) { }
        }

        void ReportProgress(long done, long total)
        {
            int now = Environment.TickCount;
            if (done < total && unchecked(now - lastProgressTick) < 100) return;
            lastProgressTick = now;
            int percent = total == 0 ? 100 : (int)(done * 100 / total);
            OnUi(delegate { progress.Value = percent; });
        }

        void Finished(Job job, bool ok)
        {
            if (ok && job.Kind == JobKind.Send) unconfirmed.Add(job.Remote);
            // A folder that can't be listed must not be asked for again on the next connection.
            if (!ok && job.Kind == JobKind.List && job.Remote == sdFolder && sdFolder != "/")
            {
                sdFolder = "/";
                sdEntries = null;
                ShowSdFolder();
                AddLog("Went back to the top folder of the SD card.");
            }
            if (ok && job.Kind == JobKind.Get) ShowPcFolder(pcFolder);
            RefreshQueue();
            UpdateState();
        }

        // The protocol gives no reply to a send, so check the next listing.
        void Listed(string folder, List<RemoteEntry> entries)
        {
            for (int i = unconfirmed.Count - 1; i >= 0; i--)
            {
                string path = unconfirmed[i];
                int slash = path.LastIndexOf('/');
                if (path.Substring(0, slash + 1) != folder) continue;
                string name = path.Substring(slash + 1);
                bool found = entries.Exists(delegate(RemoteEntry e) { return string.Equals(e.Name, name, StringComparison.OrdinalIgnoreCase); });
                AddLog(found ? "Confirmed on the card: " + path : "WARNING: " + path + " is not in the folder listing.");
                if (!found) MessageBox.Show(this, path + " was sent but is not in the SD card folder listing.", Text);
                unconfirmed.RemoveAt(i);
            }
            if (folder != sdFolder) return;
            sdEntries = entries;
            ShowSdFolder();
        }

        void UpdateState()
        {
            bool connected = session != null && session.Connected;
            connectButton.Enabled = true;
            connectButton.Text = session == null ? "Connect" : connected ? "Disconnect" : "Cancel";
            if (session == null) statusLabel.Text = "Not connected";
            else if (!connected) statusLabel.Text = "Waiting - on the TI: CALL PPEB, then FCTN+7, then T";
            else statusLabel.Text = "Connected";
            // Highlight the note while it matters.
            noteLabel.BackColor = connected ? Color.Gold : SystemColors.Info;
            noteLabel.ForeColor = connected ? Color.Black : SystemColors.InfoText;
        }

        void AddLog(string message)
        {
            logBox.AppendText(DateTime.Now.ToString("HH:mm:ss") + "  " + message + Environment.NewLine);
        }

        // ---------- help and about ----------

        void ShowHelp()
        {
            string[] lines = new string[]
            {
                "FIRST-TIME SETUP",
                "1. Copy the \"XFER=...\" line shown in the main window. If your PC has more than one network, click All addresses and use the one on the same network as the PPEB.",
                "2. Put that line in autoload.cfg on the PPEB's SD card, replacing any old XFER line.",
                "3. Cold boot the TI so the change takes effect.",
                "4. If Windows Firewall asks, allow this program on your network.",
                "The PPEB must already be set up for your WiFi, with firmware dated 2025-12-16 or newer.",
                "",
                "CONNECTING",
                "1. Close PPEB2_XFER if it is running. Only one program can use port 10000.",
                "2. Click Connect.",
                "3. On the TI: CALL PPEB, then FCTN+7, then T.",
                "The top folder of the SD card appears on the right.",
                "",
                "IMPORTANT: The PPEB is unresponsive while connected. Click Disconnect to regain control of it.",
                "",
                "BROWSING",
                "Your PC is on the left and the SD card is on the right. Double-click a folder to open it, or click Up to go back. You can also type a path and press Enter. Browse picks a PC folder. Go / Refresh reloads the SD card folder.",
                "",
                "SENDING FILES (PC to SD card)",
                "Open the destination folder on the SD card, select one or more files on the PC, and click Send. You can also double-click a file, or drag files from Windows Explorer onto the SD card list. After sending, the folder is listed again and the Log tab shows whether each file appears there. This checks the name only, not the contents.",
                "",
                "GETTING FILES (SD card to PC)",
                "Open the destination folder on the PC, select one or more files on the SD card, and click Get. You can also double-click a file.",
                "",
                "QUEUE",
                "Transfers run one at a time, in order. You can queue sends before connecting; if that folder hasn't been listed yet, there is no warning before a file is replaced. Remove selected and Clear queue remove waiting items. If the connection drops, unfinished transfers stay in the queue; a transfer that fails twice is removed. The queue is not saved when you close the program.",
                "",
                "Tick \"Disconnect when queue finishes\" to disconnect automatically after your transfers are done.",
                "",
                "CARTRIDGE FILES",
                "For .rpk and .zip files, you are warned if no file inside ends in C, D, G, 8 or 9 followed by .BIN, because the PPEB may not load it.",
                "",
                "LIMITS",
                "Files can't be deleted or renamed, folders can't be created, and whole folders can't be sent. File names must use plain English letters, digits and symbols.",
                "",
                "TROUBLESHOOTING",
                "- Stuck on Waiting: check the XFER line in autoload.cfg, cold boot, and check Windows Firewall. Make sure the PC and PPEB are on the same network.",
                "- T does nothing on the TI: the PPEB firmware may be too old.",
                "- Can't open port 10000: close PPEB2_XFER or any other copy of this program.",
                "- Other problems: the Log tab records what happened."
            };
            using (Form f = new Form())
            {
                f.Text = "Help - PPEB File Transfer Interface";
                f.Font = Font;
                f.Icon = Icon;
                f.ClientSize = new Size(ClientSize.Width * 3 / 4, ClientSize.Height * 4 / 5);
                f.StartPosition = FormStartPosition.CenterParent;
                f.MinimizeBox = false;
                f.ShowInTaskbar = false;
                TextBox box = new TextBox();
                box.Multiline = true;
                box.ReadOnly = true;
                box.ScrollBars = ScrollBars.Vertical;
                box.Dock = DockStyle.Fill;
                box.BackColor = SystemColors.Window;
                box.Text = string.Join("\r\n", lines);
                box.Select(0, 0);
                Button close = MakeButton("Close", delegate { f.Close(); });
                close.Dock = DockStyle.Bottom;
                f.CancelButton = close;
                const string url = "https://github.com/hexbus/ppebcr-docs";
                LinkLabel link = new LinkLabel();
                link.Text = "PicoPEB on GitHub: " + url;
                link.LinkArea = new LinkArea(link.Text.Length - url.Length, url.Length);
                link.Dock = DockStyle.Bottom;
                link.Height = Font.Height * 2;
                link.TextAlign = ContentAlignment.MiddleCenter;
                link.LinkClicked += delegate
                {
                    try { System.Diagnostics.Process.Start(url); }
                    catch (Exception ex) { MessageBox.Show(f, "Couldn't open the browser. The address is:\n" + url + "\n\n" + ex.Message, Text); }
                };
                f.Controls.Add(box);
                f.Controls.Add(link);
                f.Controls.Add(close);
                f.ActiveControl = close;
                f.ShowDialog(this);
            }
        }

        void ShowAbout()
        {
            using (Form f = new Form())
            using (Stream s = Assembly.GetExecutingAssembly().GetManifestResourceStream("logo.png"))
            {
                f.Text = "About";
                f.Font = Font;
                f.Icon = Icon;
                f.FormBorderStyle = FormBorderStyle.FixedDialog;
                f.StartPosition = FormStartPosition.CenterParent;
                f.MinimizeBox = false;
                f.MaximizeBox = false;
                f.ShowInTaskbar = false;
                f.AutoSize = true;
                f.AutoSizeMode = AutoSizeMode.GrowAndShrink;

                FlowLayoutPanel column = new FlowLayoutPanel();
                column.FlowDirection = FlowDirection.TopDown;
                column.WrapContents = false;
                column.AutoSize = true;
                column.Padding = new Padding(20, 16, 20, 12);

                PictureBox logo = new PictureBox();
                logo.Size = new Size(128, 128);
                logo.SizeMode = PictureBoxSizeMode.Zoom;
                logo.Anchor = AnchorStyles.None;
                if (s != null) logo.Image = Image.FromStream(s);   // stream stays open while shown

                Label text = new Label();
                text.AutoSize = true;
                text.Anchor = AnchorStyles.None;
                text.TextAlign = ContentAlignment.MiddleCenter;
                text.Margin = new Padding(3, 12, 3, 12);
                text.Text = "PPEB File Transfer Interface\nVersion 1.0\n\n" +
                    "PicoPEB (PPEB) and the XFER file transfer tool by JasonACT.\n\n" +
                    "This front-end interface was created by Claude for The Classic Geek.";

                Button ok = MakeButton("OK", delegate { f.Close(); });
                ok.Anchor = AnchorStyles.None;
                f.AcceptButton = ok;
                f.CancelButton = ok;

                column.Controls.AddRange(new Control[] { logo, text, ok });
                f.Controls.Add(column);
                f.ActiveControl = ok;
                f.ShowDialog(this);
                if (logo.Image != null) logo.Image.Dispose();
            }
        }

        // ---------- settings ----------

        void LoadSettings()
        {
            pcFolder = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
            try
            {
                string[] lines = File.ReadAllLines(settingsFile);
                if (lines.Length > 0 && Directory.Exists(lines[0])) pcFolder = lines[0];
                if (lines.Length > 1 && lines[1].IndexOf(':') < 0 && Wire.CheckPath(Normalize(lines[1])) == null) sdFolder = Normalize(lines[1]);
                if (lines.Length > 2) autoBox.Checked = lines[2] == "auto";
            }
            catch { }
        }

        bool saveWarned;

        void SaveSettings()
        {
            try { File.WriteAllLines(settingsFile, new string[] { pcFolder, sdFolder, autoBox.Checked ? "auto" : "stay" }); }
            catch (Exception ex)
            {
                if (!saveWarned) AddLog("Settings can't be saved in the program folder: " + ex.Message);
                saveWarned = true;
            }
        }

        void OnClosingForm(object sender, FormClosingEventArgs e)
        {
            if (session != null)
            {
                if (session.Connected)
                {
                    bool busy;
                    lock (queue) busy = queue.Count > 0;
                    if (busy && !Confirm("Items are still in the queue and will be lost. A transfer in progress may be cut off.\n\nClose anyway?"))
                    {
                        e.Cancel = true;
                        return;
                    }
                }
                Session s = session;
                if (s != null)
                {
                    s.Stop();
                    s.WaitForExit(3000);
                }
            }
            SaveSettings();
        }
    }
}
