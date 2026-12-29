using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using Microsoft.Win32;

namespace WLOverlay
{
    static class Program
    {
        [STAThread]
        static void Main(string[] args)
        {
            bool updated = args.Contains("--updated");
            try { var old = Application.ExecutablePath + ".old"; if (File.Exists(old)) File.Delete(old); } catch { }
            using (var mutex = new Mutex(false, "WLOverlay_SingleInstance_v1"))
            {
                bool created;
                try { created = mutex.WaitOne(updated ? 20000 : 0); }
                catch (AbandonedMutexException) { created = true; }
                if (!created)
                {
                    MessageBox.Show("Weekend League Overlay zaten çalışıyor.\nSistem tepsisindeki simgesine çift tıklayarak açabilirsin.",
                        "Weekend League Overlay", MessageBoxButtons.OK, MessageBoxIcon.Information);
                    return;
                }
                ServicePointManager.SecurityProtocol |= (SecurityProtocolType)3072; // TLS 1.2
                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
                Application.Run(new MainForm(updated));
                try { mutex.ReleaseMutex(); } catch { }
            }
        }
    }

    static class Paths
    {
        public static readonly string Root = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "WLOverlay");
        public static readonly string App = Path.Combine(Root, "app");
        public static readonly string Venv = Path.Combine(Root, "venv");
        public static readonly string PrivatePython = Path.Combine(Root, "python");
        public static readonly string VenvPython = Path.Combine(Venv, "Scripts", "python.exe");
        public static readonly string InstallMarker = Path.Combine(Venv, ".wl_installed");
        public static readonly string ExeDir = AppDomain.CurrentDomain.BaseDirectory;
    }

    static class Theme
    {
        public static readonly Color Bg = Color.FromArgb(13, 19, 38);
        public static readonly Color Card = Color.FromArgb(22, 31, 59);
        public static readonly Color Line = Color.FromArgb(42, 54, 96);
        public static readonly Color Text = Color.FromArgb(232, 236, 247);
        public static readonly Color Muted = Color.FromArgb(143, 155, 189);
        public static readonly Color Gold = Color.FromArgb(242, 201, 76);
        public static readonly Color Green = Color.FromArgb(47, 216, 81);
        public static readonly Color Red = Color.FromArgb(255, 80, 70);
        public static readonly Font H1 = new Font("Segoe UI Semibold", 15f);
        public static readonly Font Body = new Font("Segoe UI", 9.75f);
        public static readonly Font Small = new Font("Segoe UI", 8.75f);
        public static readonly Font Mono = new Font("Consolas", 8.75f);
    }

    // Kills the server process if the launcher dies.
    static class Job
    {
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern IntPtr CreateJobObject(IntPtr a, string name);
        [DllImport("kernel32.dll")] static extern bool SetInformationJobObject(IntPtr job, int cls, IntPtr info, uint len);
        [DllImport("kernel32.dll")] static extern bool AssignProcessToJobObject(IntPtr job, IntPtr proc);

        [StructLayout(LayoutKind.Sequential)]
        struct BASIC { public long PerProcessUserTimeLimit, PerJobUserTimeLimit; public uint LimitFlags; public UIntPtr MinimumWorkingSetSize, MaximumWorkingSetSize; public uint ActiveProcessLimit; public UIntPtr Affinity; public uint PriorityClass, SchedulingClass; }
        [StructLayout(LayoutKind.Sequential)]
        struct IO { public ulong a, b, c, d, e, f; }
        [StructLayout(LayoutKind.Sequential)]
        struct EXT { public BASIC Basic; public IO Io; public UIntPtr ProcessMemoryLimit, JobMemoryLimit, PeakProcessMemoryUsed, PeakJobMemoryUsed; }

        static IntPtr handle = IntPtr.Zero;
        public static void Add(Process p)
        {
            try
            {
                if (handle == IntPtr.Zero)
                {
                    handle = CreateJobObject(IntPtr.Zero, null);
                    var info = new EXT(); info.Basic.LimitFlags = 0x2000; // KILL_ON_JOB_CLOSE
                    int len = Marshal.SizeOf(typeof(EXT));
                    IntPtr ptr = Marshal.AllocHGlobal(len);
                    Marshal.StructureToPtr(info, ptr, false);
                    SetInformationJobObject(handle, 9, ptr, (uint)len);
                    Marshal.FreeHGlobal(ptr);
                }
                AssignProcessToJobObject(handle, p.Handle);
            }
            catch { }
        }
    }

    class PyInfo { public string Exe; public string Version; public override string ToString() => $"Python {Version} ({Exe})"; }

    static class Py
    {
        public const int MinMinor = 10, MaxMinor = 14;
        public static readonly string[] PrivateVersions = { "3.13.17", "3.13.16", "3.13.12" };

        public static (int code, string output) Run(string exe, string args, int timeoutMs = 15000, string cwd = null)
        {
            try
            {
                var psi = new ProcessStartInfo(exe, args)
                {
                    UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true,
                    WorkingDirectory = cwd ?? Paths.Root, StandardOutputEncoding = Encoding.UTF8, StandardErrorEncoding = Encoding.UTF8
                };
                using (var p = Process.Start(psi))
                {
                    var o = p.StandardOutput.ReadToEndAsync(); var e = p.StandardError.ReadToEndAsync();
                    if (!p.WaitForExit(timeoutMs)) { try { p.Kill(); } catch { } return (-1, "timeout"); }
                    return (p.ExitCode, (o.Result + e.Result).Trim());
                }
            }
            catch (Exception ex) { return (-1, ex.Message); }
        }

        public static PyInfo Probe(string exe, string prefixArgs = "")
        {
            var (code, outp) = Run(exe, prefixArgs + " -c \"import sys,struct;print('%d.%d.%d|%d|%s'%(sys.version_info[:3]+(struct.calcsize('P')*8,sys.executable)))\"");
            if (code != 0) return null;
            var line = outp.Split('\n').Select(l => l.Trim()).LastOrDefault(l => l.Contains("|"));
            if (line == null) return null;
            var parts = line.Split('|');
            if (parts.Length < 3 || parts[1] != "64") return null;
            var v = parts[0].Split('.');
            if (v[0] != "3" || !int.TryParse(v[1], out int minor) || minor < MinMinor || minor > MaxMinor) return null;
            if (!File.Exists(parts[2])) return null;
            return new PyInfo { Exe = parts[2], Version = parts[0] };
        }

        public static PyInfo Find()
        {
            var candidates = new List<string>();
            candidates.Add(Path.Combine(Paths.PrivatePython, "python.exe"));
            foreach (var hive in new[] { Registry.CurrentUser, Registry.LocalMachine })
                foreach (var view in new[] { RegistryView.Registry64, RegistryView.Registry32 })
                {
                    try
                    {
                        using (var baseKey = RegistryKey.OpenBaseKey(hive == Registry.CurrentUser ? RegistryHive.CurrentUser : RegistryHive.LocalMachine, view))
                        using (var core = baseKey.OpenSubKey(@"Software\Python\PythonCore"))
                        {
                            if (core == null) continue;
                            foreach (var ver in core.GetSubKeyNames().OrderByDescending(x => x))
                                using (var ip = core.OpenSubKey(ver + @"\InstallPath"))
                                {
                                    var exe = ip?.GetValue("ExecutablePath") as string;
                                    if (string.IsNullOrEmpty(exe)) { var d = ip?.GetValue("") as string; if (!string.IsNullOrEmpty(d)) exe = Path.Combine(d, "python.exe"); }
                                    if (!string.IsNullOrEmpty(exe)) candidates.Add(exe);
                                }
                        }
                    }
                    catch { }
                }
            foreach (var c in candidates.Distinct(StringComparer.OrdinalIgnoreCase))
                if (File.Exists(c)) { var p = Probe(c); if (p != null) return p; }
            var viaPy = Probe("py", "-3"); if (viaPy != null) return viaPy;
            return Probe("python");
        }
    }

    class ReleaseInfo { public Version Version; public string Tag, Notes, PageUrl, ExeUrl; public long ExeSize; }

    static class Updater
    {
        public const string Repo = "firsth/auto-wl-overlay";
        public static readonly string SkipFile = Path.Combine(Paths.Root, "skip_version.txt");

        public static Version Current
        {
            get { var v = typeof(Updater).Assembly.GetName().Version; return new Version(v.Major, v.Minor, Math.Max(0, v.Build)); }
        }

        public static Version Parse(string tag)
        {
            var m = Regex.Match(tag ?? "", @"(\d+)(?:\.(\d+))?(?:\.(\d+))?");
            if (!m.Success) return null;
            int g(int i) => m.Groups[i].Success ? int.Parse(m.Groups[i].Value) : 0;
            return new Version(g(1), g(2), g(3));
        }

        public static async Task<ReleaseInfo> Latest()
        {
            using (var wc = new WebClient())
            {
                wc.Headers[HttpRequestHeader.UserAgent] = "WLOverlay-Updater/" + Current;
                wc.Headers[HttpRequestHeader.Accept] = "application/vnd.github+json";
                wc.Encoding = Encoding.UTF8;
                var json = await wc.DownloadStringTaskAsync($"https://api.github.com/repos/{Repo}/releases/latest");
                var ser = new System.Web.Script.Serialization.JavaScriptSerializer();
                var d = ser.Deserialize<Dictionary<string, object>>(json);
                var info = new ReleaseInfo
                {
                    Tag = d.TryGetValue("tag_name", out var t) ? t as string : null,
                    Notes = d.TryGetValue("body", out var b) ? b as string : "",
                    PageUrl = d.TryGetValue("html_url", out var h) ? h as string : $"https://github.com/{Repo}/releases/latest",
                };
                info.Version = Parse(info.Tag);
                if (d.TryGetValue("assets", out var a) && a is System.Collections.ArrayList list)
                    foreach (var o in list)
                        if (o is Dictionary<string, object> asset && (asset["name"] as string ?? "").EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
                        {
                            info.ExeUrl = asset["browser_download_url"] as string;
                            info.ExeSize = Convert.ToInt64(asset["size"]);
                            break;
                        }
                return info;
            }
        }

        public static bool IsSkipped(Version v)
        {
            try { return File.Exists(SkipFile) && File.ReadAllText(SkipFile).Trim() == v.ToString(); } catch { return false; }
        }
        public static void Skip(Version v) { try { Directory.CreateDirectory(Paths.Root); File.WriteAllText(SkipFile, v.ToString()); } catch { } }
    }

    class UpdateForm : Form
    {
        readonly ReleaseInfo rel;
        ProgressBar bar; Label status; Button now, later, skip;
        public string DownloadedExe;

        public UpdateForm(ReleaseInfo rel, Icon icon)
        {
            this.rel = rel;
            Text = "Güncelleme mevcut";
            AutoScaleMode = AutoScaleMode.Dpi; AutoScaleDimensions = new SizeF(96f, 96f);
            ClientSize = new Size(480, 330); FormBorderStyle = FormBorderStyle.FixedDialog; MaximizeBox = MinimizeBox = false;
            StartPosition = FormStartPosition.CenterParent; BackColor = Theme.Bg; ForeColor = Theme.Text; Font = Theme.Body;
            if (icon != null) Icon = icon;
            var h = new Label { Text = "Yeni bir sürüm var!", Font = new Font("Segoe UI Semibold", 13f), ForeColor = Theme.Gold, AutoSize = true, Location = new Point(18, 14) };
            var v = new Label { Text = $"v{rel.Version} yayınlandı. Sende v{Updater.Current} var. İndirmek ister misin?", AutoSize = false, Size = new Size(444, 40), Location = new Point(18, 46) };
            var notes = new TextBox { Text = (rel.Notes ?? "").Replace("\r\n", "\n").Replace("\n", "\r\n"), Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Vertical,
                Location = new Point(18, 88), Size = new Size(444, 130), BackColor = Theme.Card, ForeColor = Theme.Text, BorderStyle = BorderStyle.FixedSingle };
            bar = new ProgressBar { Location = new Point(18, 228), Size = new Size(444, 16), Maximum = 1000, Visible = false };
            status = new Label { Text = "", AutoSize = false, Size = new Size(444, 20), Location = new Point(18, 248), ForeColor = Theme.Muted, Font = Theme.Small };
            now = Btn("Şimdi güncelle", Theme.Green, 150); now.Location = new Point(312, 280);
            later = Btn("Daha sonra", Theme.Line, 110); later.Location = new Point(196, 280);
            skip = Btn("Bu sürümü atla", Theme.Line, 130); skip.Location = new Point(18, 280);
            now.Click += async (s, e) => await DoUpdate();
            later.Click += (s, e) => { DialogResult = DialogResult.Cancel; Close(); };
            skip.Click += (s, e) => { Updater.Skip(rel.Version); DialogResult = DialogResult.Ignore; Close(); };
            Controls.AddRange(new Control[] { h, v, notes, bar, status, now, later, skip });
            AcceptButton = now; CancelButton = later;
        }

        static Button Btn(string text, Color border, int w)
        {
            var b = new Button { Text = text, Width = w, Height = 34, FlatStyle = FlatStyle.Flat, BackColor = Theme.Card, ForeColor = Theme.Text, Cursor = Cursors.Hand };
            b.FlatAppearance.BorderColor = border; b.FlatAppearance.MouseOverBackColor = Theme.Line;
            return b;
        }

        async Task DoUpdate()
        {
            if (string.IsNullOrEmpty(rel.ExeUrl))
            {
                try { Process.Start(new ProcessStartInfo(rel.PageUrl) { UseShellExecute = true }); } catch { }
                DialogResult = DialogResult.Cancel; Close(); return;
            }
            now.Enabled = later.Enabled = skip.Enabled = false; bar.Visible = true;
            var target = Application.ExecutablePath + ".new";
            try
            {
                using (var wc = new WebClient())
                {
                    wc.Headers[HttpRequestHeader.UserAgent] = "WLOverlay-Updater/" + Updater.Current;
                    wc.DownloadProgressChanged += (s, e) =>
                    {
                        double total = e.TotalBytesToReceive > 0 ? e.TotalBytesToReceive : Math.Max(1, rel.ExeSize);
                        bar.Value = Math.Min(1000, (int)(1000.0 * e.BytesReceived / total));
                        status.Text = $"İndiriliyor… {e.BytesReceived / 1024} / {total / 1024:0} KB";
                    };
                    await wc.DownloadFileTaskAsync(new Uri(rel.ExeUrl), target);
                }
                var head = new byte[2];
                using (var f = File.OpenRead(target)) f.Read(head, 0, 2);
                if (head[0] != (byte)'M' || head[1] != (byte)'Z' || new FileInfo(target).Length < 50000)
                    throw new Exception("İndirilen dosya geçerli bir exe değil.");
                DownloadedExe = target;
                status.Text = "İndirildi, uygulama yeniden başlatılıyor…";
                DialogResult = DialogResult.OK; Close();
            }
            catch (Exception ex)
            {
                try { File.Delete(target); } catch { }
                status.Text = "Güncelleme indirilemedi: " + ex.Message; status.ForeColor = Theme.Red;
                bar.Visible = false; now.Enabled = later.Enabled = skip.Enabled = true;
                now.Text = "Sayfayı aç"; now.Click += (s, e) => { try { Process.Start(new ProcessStartInfo(rel.PageUrl) { UseShellExecute = true }); } catch { } };
            }
        }
    }

    class MainForm : Form
    {
        // shared
        Label title, subtitle;
        Panel body;
        NotifyIcon tray;
        Icon appIcon;
        bool balloonShown, exiting;

        // install view
        ProgressBar bar; Label stepLabel, detailLabel; TextBox log; Button actionBtn, secondaryBtn; LinkLabel toggleLog;

        // run view
        Process server; Label statusDot; TextBox overlayBox, panelBox; int port = 8765;

        readonly bool justUpdated;
        bool updateDialogOpen;

        public MainForm(bool updated = false)
        {
            justUpdated = updated;
            Text = "Weekend League Overlay v" + Updater.Current;
            AutoScaleMode = AutoScaleMode.Dpi; AutoScaleDimensions = new SizeF(96f, 96f);
            ClientSize = new Size(640, 470); MinimumSize = new Size(560, 420);
            BackColor = Theme.Bg; ForeColor = Theme.Text; Font = Theme.Body;
            StartPosition = FormStartPosition.CenterScreen;
            try { appIcon = new Icon(typeof(MainForm).Assembly.GetManifestResourceStream("app.ico")); Icon = appIcon; } catch { }

            var header = new Panel { Dock = DockStyle.Top, Height = 74, BackColor = Theme.Card };
            var pic = new PictureBox { Location = new Point(18, 13), Size = new Size(48, 48), SizeMode = PictureBoxSizeMode.Zoom };
            if (appIcon != null) pic.Image = new Icon(appIcon, 64, 64).ToBitmap();
            title = new Label { Text = "Weekend League Overlay", Font = Theme.H1, ForeColor = Theme.Gold, AutoSize = true, Location = new Point(76, 12) };
            subtitle = new Label { Text = "Hazırlanıyor…", ForeColor = Theme.Muted, AutoSize = true, Location = new Point(78, 44) };
            var ver = new Label { Text = "v" + Updater.Current, ForeColor = Theme.Muted, Font = Theme.Small, AutoSize = true, Anchor = AnchorStyles.Top | AnchorStyles.Right };
            var chk = new LinkLabel { Text = "Güncellemeleri denetle", AutoSize = true, LinkColor = Theme.Gold, ActiveLinkColor = Theme.Gold, Font = Theme.Small, Anchor = AnchorStyles.Top | AnchorStyles.Right };
            ver.Location = new Point(640 - 20 - 50, 16); chk.Location = new Point(640 - 20 - 136, 38);
            chk.LinkClicked += async (s, e) => await CheckForUpdate(true);
            var sig = new LinkLabel { Text = "by firsth", AutoSize = true, LinkColor = Theme.Muted, ActiveLinkColor = Theme.Gold, Font = Theme.Small, Anchor = AnchorStyles.Top | AnchorStyles.Right };
            sig.Location = new Point(640 - 20 - 56, 56);
            sig.LinkClicked += (s, e) => OpenUrl("https://github.com/firsth");
            header.Controls.AddRange(new Control[] { pic, title, subtitle, ver, chk, sig });
            body = new Panel { Dock = DockStyle.Fill, Padding = new Padding(20) };
            Controls.Add(body); Controls.Add(header);

            tray = new NotifyIcon { Icon = appIcon ?? SystemIcons.Application, Text = "Weekend League Overlay", Visible = true };
            var menu = new ContextMenuStrip();
            menu.Items.Add("Göster", null, (s, e) => RestoreFromTray());
            menu.Items.Add("Güncellemeleri denetle", null, async (s, e) => { RestoreFromTray(); await CheckForUpdate(true); });
            menu.Items.Add("Kontrol panelini aç", null, (s, e) => OpenUrl($"http://localhost:{port}/panel"));
            menu.Items.Add("Overlay linkini kopyala", null, (s, e) => Clipboard.SetText($"http://localhost:{port}/overlay"));
            menu.Items.Add("firsth · GitHub", null, (s, e) => OpenUrl("https://github.com/firsth"));
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add("Çıkış", null, (s, e) => { exiting = true; Close(); });
            tray.ContextMenuStrip = menu;
            tray.DoubleClick += (s, e) => RestoreFromTray();

            Resize += (s, e) =>
            {
                if (WindowState == FormWindowState.Minimized && server != null)
                {
                    Hide();
                    if (!balloonShown) { tray.ShowBalloonTip(3000, "Weekend League Overlay", "Arka planda çalışmaya devam ediyor. Açmak için simgeye çift tıkla.", ToolTipIcon.Info); balloonShown = true; }
                }
            };
            Shown += async (s, e) =>
            {
                if (justUpdated) tray.ShowBalloonTip(3000, "Weekend League Overlay", "v" + Updater.Current + " sürümüne güncellendi.", ToolTipIcon.Info);
                var _ = Task.Delay(4000).ContinueWith(t => UI(async () => await CheckForUpdate(false)));
                await StartFlow();
            };
        }

        void RestoreFromTray() { Show(); WindowState = FormWindowState.Normal; Activate(); }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            StopServer();
            tray.Visible = false;
            base.OnFormClosing(e);
        }

        // ------------------------------------------------------------ updates
        async Task CheckForUpdate(bool manual)
        {
            if (updateDialogOpen) return;
            ReleaseInfo rel;
            try { rel = await Updater.Latest(); }
            catch (Exception ex)
            {
                Log("Güncelleme kontrolü yapılamadı: " + ex.Message);
                if (manual) MessageBox.Show(this, "Güncelleme kontrolü yapılamadı. İnternet bağlantını kontrol et.", "Güncelleme", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }
            if (rel?.Version == null || rel.Version <= Updater.Current)
            {
                if (manual) MessageBox.Show(this, $"En güncel sürümü kullanıyorsun (v{Updater.Current}).", "Güncelleme", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            if (!manual && Updater.IsSkipped(rel.Version)) return;
            Log($"Yeni sürüm bulundu: v{rel.Version}");
            if (!Visible) RestoreFromTray();
            updateDialogOpen = true;
            using (var f = new UpdateForm(rel, appIcon))
            {
                var res = f.ShowDialog(this);
                updateDialogOpen = false;
                if (res == DialogResult.OK && f.DownloadedExe != null) ApplyUpdate(f.DownloadedExe, rel);
            }
        }

        void ApplyUpdate(string newExe, ReleaseInfo rel)
        {
            var exe = Application.ExecutablePath;
            var old = exe + ".old";
            try
            {
                if (File.Exists(old)) File.Delete(old);
                File.Move(exe, old);          // çalışan exe yeniden adlandırılabilir
                File.Move(newExe, exe);
            }
            catch (Exception ex)
            {
                Log("Güncelleme uygulanamadı: " + ex.Message);
                try { if (!File.Exists(exe) && File.Exists(old)) File.Move(old, exe); } catch { }
                MessageBox.Show(this, "Güncelleme uygulanamadı (" + ex.Message + ").\nYeni sürümü sürüm sayfasından elle indirebilirsin.",
                    "Güncelleme", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                OpenUrl(rel.PageUrl);
                return;
            }
            StopServer();
            try { Process.Start(new ProcessStartInfo(exe, "--updated") { UseShellExecute = false, WorkingDirectory = Path.GetDirectoryName(exe) }); } catch { }
            exiting = true;
            tray.Visible = false;
            Application.Exit();
        }

        // ------------------------------------------------------------ helpers
        static void OpenUrl(string url) { try { Process.Start(new ProcessStartInfo(url) { UseShellExecute = true }); } catch { } }

        void UI(Action a) { if (IsDisposed) return; if (InvokeRequired) BeginInvoke(a); else a(); }

        void Log(string line)
        {
            UI(() =>
            {
                if (log == null || log.IsDisposed) return;
                if (log.TextLength > 200000) log.Text = log.Text.Substring(100000);
                log.AppendText(line + Environment.NewLine);
            });
        }

        Button MakeButton(string text, Color border, int w = 150)
        {
            var b = new Button { Text = text, Width = w, Height = 34, FlatStyle = FlatStyle.Flat, BackColor = Theme.Card, ForeColor = Theme.Text, Cursor = Cursors.Hand };
            b.FlatAppearance.BorderColor = border; b.FlatAppearance.MouseOverBackColor = Theme.Line;
            return b;
        }

        void BuildProgressView(string heading)
        {
            body.Controls.Clear();
            var h = new Label { Text = heading, Font = new Font("Segoe UI Semibold", 11f), AutoSize = true, Location = new Point(20, 18) };
            stepLabel = new Label { Text = "", AutoSize = false, Location = new Point(20, 52), Size = new Size(590, 22), ForeColor = Theme.Text, Anchor = AnchorStyles.Left | AnchorStyles.Right | AnchorStyles.Top };
            bar = new ProgressBar { Location = new Point(20, 78), Size = new Size(598, 22), Style = ProgressBarStyle.Continuous, Maximum = 1000, Anchor = AnchorStyles.Left | AnchorStyles.Right | AnchorStyles.Top };
            detailLabel = new Label { Text = "", AutoSize = false, Location = new Point(20, 106), Size = new Size(598, 20), ForeColor = Theme.Muted, Font = Theme.Small, Anchor = AnchorStyles.Left | AnchorStyles.Right | AnchorStyles.Top };
            toggleLog = new LinkLabel { Text = "Ayrıntıları göster", AutoSize = true, Location = new Point(20, 134), LinkColor = Theme.Gold, ActiveLinkColor = Theme.Gold };
            log = new TextBox { Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Vertical, Location = new Point(20, 158), Size = new Size(598, 170), BackColor = Color.FromArgb(9, 13, 28), ForeColor = Theme.Muted, Font = Theme.Mono, BorderStyle = BorderStyle.FixedSingle, Visible = false, Anchor = AnchorStyles.Left | AnchorStyles.Right | AnchorStyles.Top | AnchorStyles.Bottom };
            toggleLog.LinkClicked += (s, e) => { log.Visible = !log.Visible; toggleLog.Text = log.Visible ? "Ayrıntıları gizle" : "Ayrıntıları göster"; };
            actionBtn = MakeButton("Tekrar dene", Theme.Gold); actionBtn.Location = new Point(468, 336); actionBtn.Visible = false; actionBtn.Anchor = AnchorStyles.Right | AnchorStyles.Bottom;
            secondaryBtn = MakeButton("", Theme.Line, 200); secondaryBtn.Location = new Point(20, 336); secondaryBtn.Visible = false; secondaryBtn.Anchor = AnchorStyles.Left | AnchorStyles.Bottom;
            body.Controls.AddRange(new Control[] { h, stepLabel, bar, detailLabel, toggleLog, log, actionBtn, secondaryBtn });
        }

        void SetProgress(double fraction, string step = null, string detail = null)
        {
            UI(() =>
            {
                if (bar == null || bar.IsDisposed) return;
                bar.Style = ProgressBarStyle.Continuous;
                bar.Value = Math.Max(0, Math.Min(1000, (int)(fraction * 1000)));
                if (step != null) stepLabel.Text = step;
                if (detail != null) detailLabel.Text = detail;
            });
        }

        void ShowError(string message, Func<Task> retry)
        {
            UI(() =>
            {
                subtitle.Text = "Bir sorun oluştu"; subtitle.ForeColor = Theme.Red;
                stepLabel.Text = message; stepLabel.ForeColor = Theme.Red;
                log.Visible = true; toggleLog.Text = "Ayrıntıları gizle";
                actionBtn.Visible = true;
                actionBtn.Click += async (s, e) => { actionBtn.Visible = false; stepLabel.ForeColor = Theme.Text; subtitle.ForeColor = Theme.Muted; await retry(); };
            });
        }

        // ------------------------------------------------------------ flow
        async Task StartFlow()
        {
            BuildProgressView("Hazırlanıyor");
            try
            {
                Directory.CreateDirectory(Paths.Root);
                SetProgress(0.02, "Uygulama dosyaları hazırlanıyor…");
                await Task.Run(() => ExtractApp());
                port = ReadPort();

                SetProgress(0.05, "Python kontrol ediliyor…");
                bool ready = File.Exists(Paths.VenvPython) && File.Exists(Paths.InstallMarker)
                             && File.ReadAllText(Paths.InstallMarker).Trim() == RequirementsHash()
                             && Py.Run(Paths.VenvPython, "-c \"import obsws_python, PIL, rapidocr\"", 30000).code == 0;
                if (ready) { StartServer(); return; }

                var py = await Task.Run(() => Py.Find());
                if (py == null) { ShowPythonSetup(); return; }
                Log("Bulunan: " + py);
                await InstallPackages(py);
            }
            catch (Exception ex) { Log(ex.ToString()); ShowError("Hazırlık başarısız: " + ex.Message, StartFlow); }
        }

        void ExtractApp()
        {
            var asm = typeof(MainForm).Assembly;
            byte[] zip;
            using (var s = asm.GetManifestResourceStream("app.zip")) using (var ms = new MemoryStream()) { s.CopyTo(ms); zip = ms.ToArray(); }
            string hash; using (var sha = SHA1.Create()) hash = BitConverter.ToString(sha.ComputeHash(zip)).Replace("-", "");
            var marker = Path.Combine(Paths.App, ".version");
            bool firstTime = !Directory.Exists(Paths.App);
            if (File.Exists(marker) && File.ReadAllText(marker).Trim() == hash) return;
            Directory.CreateDirectory(Paths.App);
            using (var za = new ZipArchive(new MemoryStream(zip), ZipArchiveMode.Read))
                foreach (var entry in za.Entries)
                {
                    if (string.IsNullOrEmpty(entry.Name)) continue;
                    var dest = Path.GetFullPath(Path.Combine(Paths.App, entry.FullName));
                    if (!dest.StartsWith(Path.GetFullPath(Paths.App), StringComparison.OrdinalIgnoreCase)) continue;
                    Directory.CreateDirectory(Path.GetDirectoryName(dest));
                    entry.ExtractToFile(dest, true);
                }
            // eski start.bat klasöründen ayarları ve skoru taşı
            if (firstTime)
            {
                var legacyCfg = Path.Combine(Paths.ExeDir, "config.json");
                if (File.Exists(legacyCfg) && !File.Exists(Path.Combine(Paths.App, "config.json"))) File.Copy(legacyCfg, Path.Combine(Paths.App, "config.json"));
                var legacyData = Path.Combine(Paths.ExeDir, "data");
                if (Directory.Exists(legacyData)) CopyDir(legacyData, Path.Combine(Paths.App, "data"));
            }
            File.WriteAllText(marker, hash);
        }

        static void CopyDir(string src, string dst)
        {
            Directory.CreateDirectory(dst);
            foreach (var f in Directory.GetFiles(src)) { var t = Path.Combine(dst, Path.GetFileName(f)); if (!File.Exists(t)) File.Copy(f, t); }
            foreach (var d in Directory.GetDirectories(src)) CopyDir(d, Path.Combine(dst, Path.GetFileName(d)));
        }

        int ReadPort()
        {
            try
            {
                var cfg = Path.Combine(Paths.App, "config.json");
                if (File.Exists(cfg)) { var m = Regex.Match(File.ReadAllText(cfg), "\"http_port\"\\s*:\\s*(\\d+)"); if (m.Success) return int.Parse(m.Groups[1].Value); }
            }
            catch { }
            return 8765;
        }

        static string[] Requirements() =>
            File.ReadAllLines(Path.Combine(Paths.App, "requirements.txt")).Select(l => l.Trim()).Where(l => l.Length > 0 && !l.StartsWith("#")).ToArray();

        static string RequirementsHash()
        {
            using (var sha = SHA1.Create())
                return BitConverter.ToString(sha.ComputeHash(Encoding.UTF8.GetBytes(string.Join("\n", Requirements())))).Replace("-", "");
        }

        // ------------------------------------------------------------ python setup
        void ShowPythonSetup()
        {
            UI(() =>
            {
                subtitle.Text = "Python gerekli";
                body.Controls.Clear();
                var h = new Label { Text = "Bilgisayarında Python bulunamadı", Font = new Font("Segoe UI Semibold", 12f), AutoSize = true, Location = new Point(20, 20), ForeColor = Theme.Gold };
                var t = new Label
                {
                    Text = "Overlay'in otomatik skor okuması Python ile çalışıyor. Şimdi python.org'dan Python " + Py.PrivateVersions[0] +
                           " indirilip yalnızca bu uygulama için kurulacak (yaklaşık 30 MB).\n\n" +
                           "• Yönetici izni gerekmez\n• Bilgisayarındaki diğer programları etkilemez\n• Kurulum klasörü: " + Paths.PrivatePython,
                    AutoSize = false, Size = new Size(598, 150), Location = new Point(20, 56), Anchor = AnchorStyles.Left | AnchorStyles.Right | AnchorStyles.Top
                };
                var go = MakeButton("Python'u kur ve devam et", Theme.Green, 220); go.Location = new Point(398, 336); go.Anchor = AnchorStyles.Right | AnchorStyles.Bottom;
                var manual = new LinkLabel { Text = "Kendim kurmak istiyorum (python.org)", AutoSize = true, Location = new Point(20, 345), LinkColor = Theme.Muted, Anchor = AnchorStyles.Left | AnchorStyles.Bottom };
                manual.LinkClicked += (s, e) => OpenUrl("https://www.python.org/downloads/windows/");
                go.Click += async (s, e) => await InstallPrivatePython();
                body.Controls.AddRange(new Control[] { h, t, go, manual });
            });
        }

        async Task InstallPrivatePython()
        {
            BuildProgressView("Python kuruluyor");
            subtitle.Text = "İlk kurulum"; subtitle.ForeColor = Theme.Muted;
            var tmp = Path.Combine(Path.GetTempPath(), "wl-python-setup.exe");
            Exception last = null;
            foreach (var ver in Py.PrivateVersions)
            {
                var url = $"https://www.python.org/ftp/python/{ver}/python-{ver}-amd64.exe";
                try
                {
                    Log("İndiriliyor: " + url);
                    SetProgress(0, $"Python {ver} indiriliyor…", "");
                    using (var wc = new WebClient())
                    {
                        wc.DownloadProgressChanged += (s, e) =>
                        {
                            double total = e.TotalBytesToReceive > 0 ? e.TotalBytesToReceive : 30e6;
                            SetProgress(0.8 * e.BytesReceived / total, null, $"{e.BytesReceived / 1048576.0:0.0} / {total / 1048576.0:0.0} MB");
                        };
                        await wc.DownloadFileTaskAsync(new Uri(url), tmp);
                    }
                    last = null; break;
                }
                catch (Exception ex) { last = ex; Log("Hata: " + ex.Message); }
            }
            if (last != null) { ShowError("Python indirilemedi. İnternet bağlantını kontrol et.", InstallPrivatePython); return; }

            SetProgress(0.82, "Python kuruluyor (1-2 dakika sürebilir)…", "Kurulum sessiz modda yapılıyor, pencere açılmayacak.");
            UI(() => { bar.Style = ProgressBarStyle.Marquee; bar.MarqueeAnimationSpeed = 30; });
            var args = $"/quiet InstallAllUsers=0 TargetDir=\"{Paths.PrivatePython}\" Include_launcher=0 Include_test=0 Include_doc=0 " +
                       "Include_tcltk=0 Shortcuts=0 AssociateFiles=0 PrependPath=0 CompileAll=0";
            var (code, outp) = await Task.Run(() => Py.Run(tmp, args, 15 * 60 * 1000));
            Log($"Python kurulum çıkış kodu: {code} {outp}");
            try { File.Delete(tmp); } catch { }
            var py = await Task.Run(() => Py.Find());
            if (py == null) { ShowError($"Python kurulamadı (kod {code}). 'Kendim kurmak istiyorum' ile python.org'dan kurup tekrar deneyebilirsin.", InstallPrivatePython); return; }
            Log("Kuruldu: " + py);
            await InstallPackages(py);
        }

        // ------------------------------------------------------------ packages
        Task<int> Stream(string exe, string args, Action<string> onLine)
        {
            return Task.Run(() =>
            {
                var psi = new ProcessStartInfo(exe, args)
                {
                    UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true,
                    WorkingDirectory = Paths.App, StandardOutputEncoding = Encoding.UTF8, StandardErrorEncoding = Encoding.UTF8
                };
                psi.EnvironmentVariables["PYTHONIOENCODING"] = "utf-8";
                psi.EnvironmentVariables["PIP_NO_INPUT"] = "1";
                using (var p = new Process { StartInfo = psi })
                {
                    p.OutputDataReceived += (s, e) => { if (e.Data != null) { Log(e.Data); onLine?.Invoke(e.Data); } };
                    p.ErrorDataReceived += (s, e) => { if (e.Data != null) { Log(e.Data); onLine?.Invoke(e.Data); } };
                    p.Start(); p.BeginOutputReadLine(); p.BeginErrorReadLine();
                    p.WaitForExit();
                    return p.ExitCode;
                }
            });
        }

        async Task InstallPackages(PyInfo py)
        {
            BuildProgressView("Gerekli bileşenler kuruluyor");
            subtitle.Text = "İlk kurulum · " + py.Version; subtitle.ForeColor = Theme.Muted;
            var reqs = Requirements();
            int steps = reqs.Length + 3; int i = 0;
            Func<double> frac = () => (double)i / steps;
            try
            {
                // 1) sanal ortam
                bool venvOk = File.Exists(Paths.VenvPython) && Py.Run(Paths.VenvPython, "-c \"pass\"").code == 0;
                if (!venvOk)
                {
                    if (Directory.Exists(Paths.Venv)) { try { Directory.Delete(Paths.Venv, true); } catch { } }
                    SetProgress(frac(), "Uygulama ortamı oluşturuluyor…", py.ToString());
                    int c = await Stream(py.Exe, $"-m venv \"{Paths.Venv}\"", null);
                    if (c != 0 || !File.Exists(Paths.VenvPython)) throw new Exception("Sanal ortam oluşturulamadı.");
                }
                i++;
                SetProgress(frac(), "pip güncelleniyor…", "");
                await Stream(Paths.VenvPython, "-m pip install --upgrade --disable-pip-version-check -q pip", null);
                i++;
                // 2) paketler tek tek
                foreach (var r in reqs)
                {
                    var name = Regex.Match(r, "^[A-Za-z0-9_.\\-]+").Value;
                    int idx = i - 1;
                    SetProgress(frac(), $"{name} kuruluyor ({idx}/{reqs.Length})…", "");
                    double baseF = frac(), span = 1.0 / steps;
                    int ticks = 0;
                    int code = await Stream(Paths.VenvPython, $"-m pip install --disable-pip-version-check --progress-bar off \"{r}\"", line =>
                    {
                        var m = Regex.Match(line, @"^\s*(Collecting|Downloading|Installing collected packages:|Successfully installed|Requirement already satisfied:)\s*(.*)");
                        if (!m.Success) return;
                        ticks++;
                        var shown = m.Groups[2].Value; if (shown.Length > 90) shown = shown.Substring(0, 90) + "…";
                        string verb = m.Groups[1].Value.StartsWith("Down") ? "İndiriliyor: " : m.Groups[1].Value.StartsWith("Coll") ? "Hazırlanıyor: " :
                                      m.Groups[1].Value.StartsWith("Inst") ? "Kuruluyor: " : m.Groups[1].Value.StartsWith("Succ") ? "Kuruldu: " : "Zaten var: ";
                        SetProgress(baseF + span * Math.Min(0.95, 1 - Math.Pow(0.8, ticks)), null, verb + shown);
                    });
                    if (code != 0) throw new Exception($"{name} kurulamadı.");
                    i++;
                }
                // 3) OCR modelleri
                SetProgress(frac(), "Yazı tanıma (OCR) modelleri indiriliyor…", "İlk seferde ~15 MB");
                int oc = await Stream(Paths.VenvPython, "-c \"import champions_ocr as c; c.engine(); print('OCR hazir')\"", null);
                if (oc != 0) Log("Uyarı: OCR modelleri şimdi indirilemedi, ilk kullanımda tekrar denenecek.");
                i++;
                File.WriteAllText(Paths.InstallMarker, RequirementsHash());
                SetProgress(1, "Kurulum tamamlandı ✓", "");
                await Task.Delay(700);
                StartServer();
            }
            catch (Exception ex)
            {
                Log(ex.ToString());
                ShowError(ex.Message + " İnternet bağlantını kontrol edip tekrar dene.", () => InstallPackages(py));
            }
        }

        // ------------------------------------------------------------ run view
        void StartServer()
        {
            UI(BuildRunView);
            try
            {
                var psi = new ProcessStartInfo(Paths.VenvPython, "-u wl_server.py")
                {
                    UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true,
                    WorkingDirectory = Paths.App, StandardOutputEncoding = Encoding.UTF8, StandardErrorEncoding = Encoding.UTF8
                };
                psi.EnvironmentVariables["PYTHONIOENCODING"] = "utf-8";
                server = new Process { StartInfo = psi, EnableRaisingEvents = true };
                server.OutputDataReceived += (s, e) => { if (e.Data != null) Log(e.Data); };
                server.ErrorDataReceived += (s, e) => { if (e.Data != null) Log(e.Data); };
                server.Exited += (s, e) => { if (!exiting && ReferenceEquals(s, server)) UI(() => SetStatus(false, "Durdu (ayrıntılar aşağıda)")); };
                server.Start(); server.BeginOutputReadLine(); server.BeginErrorReadLine();
                Job.Add(server);
                Task.Run(async () =>
                {
                    for (int k = 0; k < 60 && server != null && !server.HasExited; k++)
                    {
                        try
                        {
                            using (var wc = new WebClient()) { await wc.DownloadStringTaskAsync($"http://127.0.0.1:{port}/api/state"); }
                            UI(() => SetStatus(true, "Çalışıyor")); return;
                        }
                        catch { await Task.Delay(500); }
                    }
                });
            }
            catch (Exception ex) { Log(ex.ToString()); SetStatus(false, "Başlatılamadı: " + ex.Message); }
        }

        void StopServer()
        {
            exiting = true;
            try { if (server != null && !server.HasExited) { server.Kill(); server.WaitForExit(3000); } } catch { }
            server = null;
        }

        void SetStatus(bool ok, string text)
        {
            if (statusDot == null || statusDot.IsDisposed) return;
            statusDot.Text = "●  " + text; statusDot.ForeColor = ok ? Theme.Green : Theme.Red;
            subtitle.Text = ok ? "Çalışıyor · OBS'e ekleyebilirsin" : text; subtitle.ForeColor = ok ? Theme.Green : Theme.Red;
            tray.Text = "Weekend League Overlay · " + (ok ? "Çalışıyor" : "Durdu");
        }

        void BuildRunView()
        {
            body.Controls.Clear();
            subtitle.Text = "Başlatılıyor…"; subtitle.ForeColor = Theme.Muted;
            statusDot = new Label { Text = "●  Başlatılıyor…", ForeColor = Theme.Gold, AutoSize = true, Location = new Point(20, 14), Font = new Font("Segoe UI Semibold", 10f) };

            Control Row(int y, string label, string hint, string url, out TextBox box, bool openBtn)
            {
                var card = new Panel { Location = new Point(20, y), Size = new Size(598, 74), BackColor = Theme.Card, Anchor = AnchorStyles.Left | AnchorStyles.Right | AnchorStyles.Top };
                card.Controls.Add(new Label { Text = label, Location = new Point(12, 8), AutoSize = true, ForeColor = Theme.Gold, Font = new Font("Segoe UI Semibold", 9.5f) });
                card.Controls.Add(new Label { Text = hint, Location = new Point(12, 28), AutoSize = true, ForeColor = Theme.Muted, Font = Theme.Small });
                box = new TextBox { Text = url, ReadOnly = true, Location = new Point(12, 46), Width = openBtn ? 368 : 466, BackColor = Theme.Bg, ForeColor = Theme.Text, BorderStyle = BorderStyle.FixedSingle, Anchor = AnchorStyles.Left | AnchorStyles.Right | AnchorStyles.Top };
                var tb = box;
                var copy = MakeButton("Kopyala", Theme.Line, 96); copy.Height = 26; copy.Location = new Point(openBtn ? 388 : 488, 44); copy.Anchor = AnchorStyles.Right | AnchorStyles.Top;
                copy.Click += (s, e) => { Clipboard.SetText(tb.Text); copy.Text = "Kopyalandı ✓"; var t = new System.Windows.Forms.Timer { Interval = 1500 }; t.Tick += (a, b) => { copy.Text = "Kopyala"; t.Stop(); }; t.Start(); };
                card.Controls.Add(box); card.Controls.Add(copy);
                if (openBtn)
                {
                    var open = MakeButton("Aç", Theme.Gold, 96); open.Height = 26; open.Location = new Point(490, 44); open.Anchor = AnchorStyles.Right | AnchorStyles.Top;
                    open.Click += (s, e) => OpenUrl(tb.Text); card.Controls.Add(open);
                }
                return card;
            }

            var r1 = Row(44, "Overlay", "OBS → Kaynak ekle → Tarayıcı · Genişlik 800 · Yükseklik 180", $"http://localhost:{port}/overlay", out overlayBox, false);
            var r2 = Row(126, "Kontrol paneli", "OBS → Docklar → Özel Tarayıcı Dockları (veya tarayıcıda aç)", $"http://localhost:{port}/panel", out panelBox, true);

            var btnFolder = MakeButton("Veri klasörünü aç", Theme.Line, 150); btnFolder.Location = new Point(20, 210);
            btnFolder.Click += (s, e) => OpenUrl(Paths.App);
            var btnShortcut = MakeButton("Masaüstü kısayolu", Theme.Line, 150); btnShortcut.Location = new Point(178, 210);
            btnShortcut.Click += (s, e) => CreateShortcut(btnShortcut);
            var btnRestart = MakeButton("Yeniden başlat", Theme.Line, 130); btnRestart.Location = new Point(336, 210);
            btnRestart.Click += (s, e) => { StopServer(); exiting = false; StartServer(); };
            var btnHelp = MakeButton("Kurulum rehberi", Theme.Line, 140); btnHelp.Location = new Point(478, 210); btnHelp.Anchor = AnchorStyles.Right | AnchorStyles.Top;
            btnHelp.Click += (s, e) => { try { Process.Start("notepad.exe", "\"" + Path.Combine(Paths.App, "KURULUM.md") + "\""); } catch { } };

            var logLabel = new Label { Text = "Günlük", Location = new Point(20, 254), AutoSize = true, ForeColor = Theme.Muted, Font = Theme.Small };
            log = new TextBox { Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Vertical, Location = new Point(20, 272), Size = new Size(598, 100), BackColor = Color.FromArgb(9, 13, 28), ForeColor = Theme.Muted, Font = Theme.Mono, BorderStyle = BorderStyle.FixedSingle, Anchor = AnchorStyles.Left | AnchorStyles.Right | AnchorStyles.Top | AnchorStyles.Bottom };
            var tip = new Label { Text = "Pencereyi simge durumuna küçültürsen sistem tepsisinde çalışmaya devam eder. Kapatırsan overlay durur.", Location = new Point(20, 378), Size = new Size(598, 18), ForeColor = Theme.Muted, Font = Theme.Small, Anchor = AnchorStyles.Left | AnchorStyles.Right | AnchorStyles.Bottom };
            body.Controls.AddRange(new Control[] { statusDot, r1, r2, btnFolder, btnShortcut, btnRestart, btnHelp, logLabel, log, tip });
        }

        void CreateShortcut(Button b)
        {
            try
            {
                var exe = Application.ExecutablePath;
                var lnk = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), "Weekend League Overlay.lnk");
                var shellType = Type.GetTypeFromProgID("WScript.Shell");
                var shell = Activator.CreateInstance(shellType);
                var sc = shellType.InvokeMember("CreateShortcut", System.Reflection.BindingFlags.InvokeMethod, null, shell, new object[] { lnk });
                var t = sc.GetType();
                t.InvokeMember("TargetPath", System.Reflection.BindingFlags.SetProperty, null, sc, new object[] { exe });
                t.InvokeMember("WorkingDirectory", System.Reflection.BindingFlags.SetProperty, null, sc, new object[] { Path.GetDirectoryName(exe) });
                t.InvokeMember("IconLocation", System.Reflection.BindingFlags.SetProperty, null, sc, new object[] { exe + ",0" });
                t.InvokeMember("Save", System.Reflection.BindingFlags.InvokeMethod, null, sc, null);
                b.Text = "Oluşturuldu ✓";
            }
            catch (Exception ex) { Log("Kısayol oluşturulamadı: " + ex.Message); }
        }
    }
}
