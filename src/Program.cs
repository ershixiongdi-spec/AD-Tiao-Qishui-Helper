using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Windows.Forms;
using System.Xml;

public class NodeInfo
{
    public string Text = "";
    public string Desc = "";
    public bool Clickable = false;
    public int X1, Y1, X2, Y2;
    public int CX { get { return (X1 + X2) / 2; } }
    public int CY { get { return (Y1 + Y2) / 2; } }
}

public class MainForm : Form
{
    private static readonly Color CBg = Color.FromArgb(244, 246, 251);
    private static readonly Color CCard = Color.White;
    private static readonly Color CAccent = Color.FromArgb(47, 107, 255);
    private static readonly Color CGray = Color.FromArgb(108, 117, 133);
    private static readonly Color CText = Color.FromArgb(27, 33, 48);
    private static readonly Color CGreen = Color.FromArgb(22, 163, 74);
    private static readonly Color CRed = Color.FromArgb(220, 38, 38);
    private static readonly Color CLogBg = Color.FromArgb(17, 21, 29);
    private static readonly Color CLogFg = Color.FromArgb(214, 224, 242);

    private Panel header, cardLeft, cardRight;
    private Label lblTitle, lblSub, lblDevice, lblLogTitle, lblPhoneTitle, lblPreview, lblInterval, lblRound;
    private Button btnRefresh, btnStart, btnStop;
    private CheckBox chkAuto, chkPreview;
    private NumericUpDown numInterval;
    private TextBox txtLog;
    private PictureBox picPhone;
    private CheckBox chkStopMirror;

    private Thread worker, previewThread, watchThread, keepThread;
    private volatile bool stopFlag = false;
    private volatile bool appQuit = false;
    private Process scrcpyProc = null;
    private IntPtr scrcpyHwnd = IntPtr.Zero;
    private volatile bool scrcpyOn = false;
    private long scrcpyRetryAt = 0;
    private string adbPath = "";
    private string packageName = "com.luna.music";
    private int maxIdleRounds = 10;
    private int intervalSec = 8;
    private int screenW = 1260;
    private int screenH = 2800;
    private bool muteAd = true;
    private int adVolume = 1;
    private bool stopMirror = true;
    private volatile bool mirrorPaused = false;
    private bool[] tplText = null;
    private int tplW = 0, tplH = 0, tplTextCount = 0;

    public MainForm()
    {
        this.Text = "AD跳汽水助手（win+android版）v5.1";
        this.ClientSize = new Size(1180, 720);
        this.StartPosition = FormStartPosition.CenterScreen;
        this.FormBorderStyle = FormBorderStyle.FixedSingle;
        this.MaximizeBox = false;
        this.BackColor = CBg;
        this.Font = new Font("Microsoft YaHei", 9F);
        this.DoubleBuffered = true;

        BuildUi();

        adbPath = ResolveAdb();
        LoadConfig();
        Log("程序已启动 · ADB：" + adbPath);
        Log("插数据线 → 手机点「允许 USB 调试」→ 画面自动出现在右侧 → 点「开始挂机」。");
        Log("v5.1：新增「挂机时停投屏（更快）」开关 —— 投屏一直在传 30 帧画面，会跟抓屏抢 USB 带宽，挂机时停掉、结束自动恢复；v5.0 还借鉴开源版做法 —— 启动清残留投屏进程、跳出外部页面自动返回、会员促销弹窗点遮罩关闭、点「免费听」后验证是否真进广告（没进再点一次），并继续保留：音量调 1、绿色弹窗自动点、直播间两次退出、右上角「领取成功」识别即领。");

        watchThread = new Thread(WatchDevice);
        watchThread.IsBackground = true;
        watchThread.Start();

        previewThread = new Thread(PreviewLoop);
        previewThread.IsBackground = true;
        previewThread.Start();

        keepThread = new Thread(KeepAliveLoop);
        keepThread.IsBackground = true;
        keepThread.Start();

        this.FormClosing += new FormClosingEventHandler(OnClosing);
    }

    private void BuildUi()
    {
        header = new Panel();
        header.SetBounds(0, 0, 1180, 64);
        header.BackColor = CCard;
        this.Controls.Add(header);

        lblTitle = new Label();
        lblTitle.Text = "AD跳汽水助手（win+android版）";
        lblTitle.Font = new Font("Microsoft YaHei", 12.5F, FontStyle.Bold);
        lblTitle.ForeColor = CText;
        lblTitle.SetBounds(22, 10, 480, 30);
        header.Controls.Add(lblTitle);

        lblSub = new Label();
        lblSub.Text = "安卓数据线 · 自动看广告领免费听时长";
        lblSub.ForeColor = CGray;
        lblSub.SetBounds(24, 38, 460, 20);
        header.Controls.Add(lblSub);

        lblDevice = new Label();
        lblDevice.Text = "● 检测设备中";
        lblDevice.ForeColor = CGray;
        lblDevice.Font = new Font("Microsoft YaHei", 10F, FontStyle.Bold);
        lblDevice.TextAlign = ContentAlignment.MiddleRight;
        lblDevice.SetBounds(700, 20, 458, 24);
        header.Controls.Add(lblDevice);

        cardLeft = new Panel();
        cardLeft.SetBounds(16, 80, 468, 624);
        cardLeft.BackColor = CCard;
        this.Controls.Add(cardLeft);

        lblLogTitle = new Label();
        lblLogTitle.Text = "运行面板";
        lblLogTitle.Font = new Font("Microsoft YaHei", 11F, FontStyle.Bold);
        lblLogTitle.ForeColor = CText;
        lblLogTitle.SetBounds(18, 14, 200, 24);
        cardLeft.Controls.Add(lblLogTitle);

        lblRound = new Label();
        lblRound.Text = "未启动";
        lblRound.ForeColor = CGray;
        lblRound.TextAlign = ContentAlignment.MiddleRight;
        lblRound.SetBounds(200, 16, 250, 22);
        cardLeft.Controls.Add(lblRound);

        btnRefresh = MakeButton("刷新设备", 18, 46, 96, 30, Color.FromArgb(238, 241, 248), CText);
        btnRefresh.Click += new EventHandler(OnRefresh);
        cardLeft.Controls.Add(btnRefresh);

        btnStart = MakeButton("开始挂机", 122, 46, 116, 30, CAccent, Color.White);
        btnStart.Click += new EventHandler(OnStart);
        cardLeft.Controls.Add(btnStart);

        btnStop = MakeButton("停止", 246, 46, 80, 30, Color.FromArgb(238, 241, 248), CText);
        btnStop.Enabled = false;
        btnStop.Click += new EventHandler(OnStop);
        cardLeft.Controls.Add(btnStop);

        chkAuto = new CheckBox();
        chkAuto.Text = "自动进入广告";
        chkAuto.ForeColor = CText;
        chkAuto.SetBounds(18, 88, 140, 24);
        chkAuto.Checked = true;
        cardLeft.Controls.Add(chkAuto);

        chkPreview = new CheckBox();
        chkPreview.Text = "内置画面（投屏失败时用）";
        chkPreview.ForeColor = CGray;
        chkPreview.SetBounds(160, 88, 250, 24);
        chkPreview.Checked = false;
        cardLeft.Controls.Add(chkPreview);

        chkStopMirror = new CheckBox();
        chkStopMirror.Text = "挂机时停投屏（更快）";
        chkStopMirror.ForeColor = CText;
        chkStopMirror.SetBounds(190, 118, 200, 24);
        chkStopMirror.Checked = true;
        cardLeft.Controls.Add(chkStopMirror);

        lblInterval = new Label();
        lblInterval.Text = "轮间隔（秒）";
        lblInterval.ForeColor = CGray;
        lblInterval.SetBounds(18, 120, 92, 22);
        cardLeft.Controls.Add(lblInterval);

        numInterval = new NumericUpDown();
        numInterval.SetBounds(110, 118, 62, 24);
        numInterval.Minimum = 1;
        numInterval.Maximum = 300;
        numInterval.Value = 8;
        numInterval.BackColor = Color.FromArgb(248, 249, 252);
        numInterval.BorderStyle = BorderStyle.FixedSingle;
        cardLeft.Controls.Add(numInterval);

        txtLog = new TextBox();
        txtLog.Multiline = true;
        txtLog.ReadOnly = true;
        txtLog.ScrollBars = ScrollBars.Vertical;
        txtLog.SetBounds(18, 152, 432, 454);
        txtLog.BackColor = CLogBg;
        txtLog.ForeColor = CLogFg;
        txtLog.BorderStyle = BorderStyle.None;
        txtLog.Font = new Font("Consolas", 9F);
        cardLeft.Controls.Add(txtLog);

        cardRight = new Panel();
        cardRight.SetBounds(500, 80, 664, 624);
        cardRight.BackColor = CCard;
        this.Controls.Add(cardRight);

        lblPhoneTitle = new Label();
        lblPhoneTitle.Text = "手机画面";
        lblPhoneTitle.Font = new Font("Microsoft YaHei", 11F, FontStyle.Bold);
        lblPhoneTitle.ForeColor = CText;
        lblPhoneTitle.SetBounds(18, 14, 200, 24);
        cardRight.Controls.Add(lblPhoneTitle);

        lblPreview = new Label();
        lblPreview.Text = "插入数据线后，画面出现在下面这块（点画面 = 点手机）";
        lblPreview.ForeColor = CGray;
        lblPreview.SetBounds(18, 40, 620, 20);
        cardRight.Controls.Add(lblPreview);

        picPhone = new PictureBox();
        picPhone.SetBounds(18, 66, 628, 542);
        picPhone.BackColor = Color.FromArgb(10, 12, 18);
        picPhone.SizeMode = PictureBoxSizeMode.Zoom;
        picPhone.Cursor = Cursors.Hand;
        picPhone.MouseClick += new MouseEventHandler(OnPhoneClick);
        picPhone.SizeChanged += new EventHandler(delegate (object s, EventArgs a) { ResizeEmbedded(); });
        cardRight.Controls.Add(picPhone);
    }

    private Button MakeButton(string text, int x, int y, int w, int h, Color bg, Color fg)
    {
        Button b = new Button();
        b.Text = text;
        b.SetBounds(x, y, w, h);
        b.FlatStyle = FlatStyle.Flat;
        b.FlatAppearance.BorderSize = 0;
        b.BackColor = bg;
        b.ForeColor = fg;
        b.Font = new Font("Microsoft YaHei", 9.5F, FontStyle.Bold);
        b.Cursor = Cursors.Hand;
        b.TabStop = false;
        return b;
    }

    private void Log(string msg)
    {
        if (this.IsDisposed) return;
        string line = "[" + DateTime.Now.ToString("HH:mm:ss") + "] " + msg + "\r\n";
        WriteFileLog(line);
        try
        {
            if (txtLog.InvokeRequired) txtLog.BeginInvoke(new Action(delegate { AppendLog(line); }));
            else AppendLog(line);
        }
        catch { }
    }

    // 同时写一份到 logs\run-yyyyMMdd.txt，方便事后核对（界面里只留最近 9 万字）
    private void WriteFileLog(string line)
    {
        try
        {
            string dir = Path.Combine(Path.GetDirectoryName(Application.ExecutablePath), "logs");
            if (!Directory.Exists(dir)) Directory.CreateDirectory(dir);
            File.AppendAllText(Path.Combine(dir, "run-" + DateTime.Now.ToString("yyyyMMdd") + ".txt"), line, Encoding.UTF8);
        }
        catch { }
    }

    private void AppendLog(string line)
    {
        if (txtLog.IsDisposed) return;
        if (txtLog.TextLength > 90000) txtLog.Clear();
        txtLog.AppendText(line);
        txtLog.SelectionStart = txtLog.TextLength;
        txtLog.ScrollToCaret();
    }

    private void SetStatus(string text, Color c)
    {
        try
        {
            if (lblDevice.InvokeRequired) { lblDevice.BeginInvoke(new Action(delegate { SetStatus(text, c); })); return; }
            lblDevice.Text = "● " + text;
            lblDevice.ForeColor = c;
        }
        catch { }
    }

    private void SetRound(string text)
    {
        try
        {
            if (lblRound.InvokeRequired) { lblRound.BeginInvoke(new Action(delegate { SetRound(text); })); return; }
            lblRound.Text = text;
        }
        catch { }
    }

    private string ResolveAdb()
    {
        string dir = Path.GetDirectoryName(Application.ExecutablePath);
        string p1 = Path.Combine(dir, "adb.exe");
        if (File.Exists(p1)) return p1;
        string p2 = @"D:\platform-tools\adb.exe";
        if (File.Exists(p2)) return p2;
        string pathVar = Environment.GetEnvironmentVariable("PATH");
        if (pathVar != null)
        {
            foreach (string d in pathVar.Split(';'))
            {
                try
                {
                    string cand = Path.Combine(d.Trim(), "adb.exe");
                    if (File.Exists(cand)) return cand;
                }
                catch { }
            }
        }
        return "adb";
    }

    // ===== 常驻 adb shell：省掉每条命令都新起进程的开销（实测 dumpsys 375ms → 31ms） =====
    private Process shellProc;
    private StringBuilder shellBuf = new StringBuilder();
    private readonly object shellBufLock = new object();
    private readonly object shellCmdLock = new object();
    private Thread shellReader;

    private bool EnsureShell()
    {
        try
        {
            if (shellProc != null && !shellProc.HasExited) return true;
        }
        catch { }
        try
        {
            ProcessStartInfo psi = new ProcessStartInfo(adbPath, "shell");
            psi.UseShellExecute = false;
            psi.CreateNoWindow = true;
            psi.RedirectStandardInput = true;
            psi.RedirectStandardOutput = true;
            psi.RedirectStandardError = true;
            psi.StandardOutputEncoding = Encoding.UTF8;
            shellProc = Process.Start(psi);
            if (shellProc == null) return false;
            lock (shellBufLock) { shellBuf.Length = 0; }
            shellReader = new Thread(ShellReadLoop);
            shellReader.IsBackground = true;
            shellReader.Start();
            Thread.Sleep(350);
            return true;
        }
        catch { shellProc = null; return false; }
    }

    private void ShellReadLoop()
    {
        try
        {
            StreamReader r = shellProc.StandardOutput;
            char[] tmp = new char[4096];
            while (true)
            {
                int n = r.Read(tmp, 0, tmp.Length);
                if (n <= 0) break;
                lock (shellBufLock) { shellBuf.Append(new string(tmp, 0, n)); }
            }
        }
        catch { }
    }

    private void KillShell()
    {
        try { if (shellProc != null && !shellProc.HasExited) shellProc.Kill(); } catch { }
        shellProc = null;
    }

    private string Shell(string cmd, int timeoutMs)
    {
        lock (shellCmdLock)
        {
            if (!EnsureShell()) return RunSpawn("shell " + cmd, timeoutMs);
            string mark = "__MK" + Guid.NewGuid().ToString("N").Substring(0, 8) + "__";
            lock (shellBufLock) { shellBuf.Length = 0; }
            try
            {
                shellProc.StandardInput.Write(cmd + "; echo " + mark + "\n");
                shellProc.StandardInput.Flush();
            }
            catch { KillShell(); return RunSpawn("shell " + cmd, timeoutMs); }

            int waited = 0;
            while (waited < timeoutMs)
            {
                string s;
                lock (shellBufLock) s = shellBuf.ToString();
                int i = s.IndexOf(mark, StringComparison.Ordinal);
                if (i >= 0)
                {
                    lock (shellBufLock) { if (shellBuf.Length >= i + mark.Length) shellBuf.Remove(0, i + mark.Length); }
                    return s.Substring(0, i);
                }
                if (stopFlag && waited > 3000) break;
                Thread.Sleep(8);
                waited += 8;
            }
            KillShell();
            return "";
        }
    }

    private string Run(string args, int timeoutMs)
    {
        if (args != null && args.StartsWith("shell ", StringComparison.Ordinal)) return Shell(args.Substring(6), timeoutMs);
        return RunSpawn(args, timeoutMs);
    }

    private string RunSpawn(string args, int timeoutMs)
    {
        try
        {
            ProcessStartInfo psi = new ProcessStartInfo(adbPath, args);
            psi.UseShellExecute = false;
            psi.CreateNoWindow = true;
            psi.RedirectStandardOutput = true;
            psi.RedirectStandardError = true;
            psi.StandardOutputEncoding = Encoding.UTF8;
            psi.StandardErrorEncoding = Encoding.UTF8;
            Process p = Process.Start(psi);
            if (p == null) return "";
            string[] outBuf = new string[1];
            outBuf[0] = "";
            Thread t1 = new Thread(delegate () { try { outBuf[0] = p.StandardOutput.ReadToEnd(); } catch { } });
            Thread t2 = new Thread(delegate () { try { p.StandardError.ReadToEnd(); } catch { } });
            t1.IsBackground = true;
            t2.IsBackground = true;
            t1.Start();
            t2.Start();
            if (!p.WaitForExit(timeoutMs)) { try { p.Kill(); } catch { } }
            t1.Join(600);
            t2.Join(600);
            return outBuf[0] == null ? "" : outBuf[0];
        }
        catch { return ""; }
    }

    private string GetFirstDevice()
    {
        string o = Run("devices", 8000);
        foreach (string line in o.Replace("\r", "").Split('\n'))
        {
            string l = line.Trim();
            if (l == "" || l.StartsWith("List of devices")) continue;
            if (l.EndsWith("device"))
            {
                string[] cols = l.Split('\t');
                if (cols.Length >= 1) return cols[0].Trim();
            }
        }
        return null;
    }

    private bool Sleep(int ms)
    {
        for (int t = 0; t < ms; t += 100)
        {
            if (stopFlag) return false;
            int remain = ms - t;
            Thread.Sleep(remain < 100 ? remain : 100);
        }
        return true;
    }

    private bool Contains(string s, string kw)
    {
        if (s == null) return false;
        return s.IndexOf(kw, StringComparison.OrdinalIgnoreCase) >= 0;
    }

    private byte[] ScreenCapBytes()
    {
        try
        {
            ProcessStartInfo psi = new ProcessStartInfo(adbPath, "exec-out screencap -p");
            psi.UseShellExecute = false;
            psi.CreateNoWindow = true;
            psi.RedirectStandardOutput = true;
            psi.RedirectStandardError = true;
            Process p = Process.Start(psi);
            if (p == null) return null;
            MemoryStream ms = new MemoryStream();
            try { p.StandardOutput.BaseStream.CopyTo(ms); } catch { }
            try { p.StandardError.ReadToEnd(); } catch { }
            if (!p.WaitForExit(8000)) { try { p.Kill(); } catch { } }
            return ms.ToArray();
        }
        catch { return null; }
    }

    private void PreviewLoop()
    {
        int fail = 0;
        while (!appQuit)
        {
            try
            {
                if (scrcpyOn || !chkPreview.Checked || !stopFlag) { Thread.Sleep(600); continue; }
                byte[] data = ScreenCapBytes();
                if (data == null || data.Length < 2000)
                {
                    fail++;
                    if (GetFirstDevice() == null) SetPreviewHint("等待手机连接（插线并允许 USB 调试）");
                    else if (fail == 3) SetPreviewHint("抓屏失败：请点亮手机屏幕");
                    Thread.Sleep(1200);
                    continue;
                }
                fail = 0;
                Image img = Image.FromStream(new MemoryStream(data));
                if (picPhone.IsDisposed) { img.Dispose(); continue; }
                if (picPhone.InvokeRequired) picPhone.BeginInvoke(new Action(delegate { SetPreview(img); }));
                else SetPreview(img);
            }
            catch { }
            Thread.Sleep(260);
        }
    }

    private void SetPreview(Image img)
    {
        if (picPhone.IsDisposed) { try { img.Dispose(); } catch { } return; }
        Image old = picPhone.Image;
        picPhone.Image = img;
        if (old != null) { try { old.Dispose(); } catch { } }
        SetPreviewHint("内置画面（慢）。点画面 = 点手机");
    }

    private void SetPreviewHint(string msg)
    {
        try
        {
            if (lblPreview.InvokeRequired) { lblPreview.BeginInvoke(new Action(delegate { SetPreviewHint(msg); })); return; }
            lblPreview.Text = msg;
        }
        catch { }
    }

    private void OnPhoneClick(object sender, MouseEventArgs e)
    {
        Image img = picPhone.Image;
        if (img == null) return;
        float iw = img.Width, ih = img.Height;
        float cw = picPhone.ClientSize.Width, ch = picPhone.ClientSize.Height;
        float scale = Math.Min(cw / iw, ch / ih);
        float offX = (cw - iw * scale) / 2f, offY = (ch - ih * scale) / 2f;
        int px = (int)((e.X - offX) / scale);
        int py = (int)((e.Y - offY) / scale);
        if (px < 0 || py < 0 || px > iw || py > ih) return;
        if (scrcpyOn) return;
        Run("shell input tap " + px + " " + py, 5000);
    }

    private void OnRefresh(object sender, EventArgs e)
    {
        Thread t = new Thread(delegate ()
        {
            string dev = GetFirstDevice();
            if (dev == null) { SetStatus("未连接：插线并在手机点「允许 USB 调试」", CRed); Log("未检测到设备"); }
            else { SetStatus("已连接 " + dev, CGreen); Log("设备已连接：" + dev); StartScrcpy(); }
        });
        t.IsBackground = true;
        t.Start();
    }

    private void WatchDevice()
    {
        string last = "?";
        while (!appQuit)
        {
            try
            {
                string dev = GetFirstDevice();
                string cur = dev == null ? "" : dev;
                if (cur != (last == null ? "" : last))
                {
                    last = dev;
                    if (dev == null)
                    {
                        SetStatus("未连接：插线并在手机点「允许 USB 调试」", CRed);
                        SetPreviewHint("等待手机连接…");
                    }
                    else
                    {
                        SetStatus("已连接 " + dev, CGreen);
                        Log("设备已连接：" + dev);
                    }
                }
                if (dev != null && !scrcpyOn && Environment.TickCount > scrcpyRetryAt) StartScrcpy();
            }
            catch { }
            Thread.Sleep(3000);
        }
    }

    private void StartScrcpy()
    {
        if (mirrorPaused) return;   // 挂机期间主动停投屏，别让看门狗又把它拉起来
        if (scrcpyProc != null)
        {
            bool alive = false;
            try { alive = !scrcpyProc.HasExited; } catch { }
            if (alive) return;
            scrcpyProc = null;
            scrcpyOn = false;
            scrcpyHwnd = IntPtr.Zero;
        }
        string dev = GetFirstDevice();
        if (dev == null) return;
        // 启动前清掉历次遗留的投屏进程（实测残留过 17 个，白占手机解码与 PC 内存）
        int killed = 0;
        foreach (Process old in Process.GetProcessesByName("scrcpy"))
        {
            try
            {
                if (scrcpyProc != null && old.Id == scrcpyProc.Id) continue;
                old.Kill();
                killed++;
            }
            catch { }
        }
        if (killed > 0) Log("已清理 " + killed + " 个残留的投屏进程");
        string dir = Path.GetDirectoryName(Application.ExecutablePath);
        string exe = Path.Combine(dir, "scrcpy", "scrcpy.exe");
        if (!File.Exists(exe)) { Log("缺少投屏组件：" + exe); return; }
        try
        {
            ProcessStartInfo psi = new ProcessStartInfo(exe,
                "--no-audio --max-size=720 --max-fps=30 --window-title=手机画面 --window-borderless -s " + dev);
            psi.WorkingDirectory = Path.Combine(dir, "scrcpy");
            psi.UseShellExecute = false;
            psi.CreateNoWindow = true;
            scrcpyProc = Process.Start(psi);
            scrcpyOn = true;
            SetPreviewHint("正在载入手机画面…");
            Thread et = new Thread(EmbedScrcpy);
            et.IsBackground = true;
            et.Start();
        }
        catch (Exception ex)
        {
            Log("打开投屏失败：" + ex.Message);
            scrcpyOn = false;
            scrcpyRetryAt = Environment.TickCount + 30000;
        }
    }

    private void EmbedScrcpy()
    {
        IntPtr h = IntPtr.Zero;
        for (int i = 0; i < 20; i++)
        {
            Thread.Sleep(200);
            if (scrcpyProc == null) return;
            bool exited = false;
            try { exited = scrcpyProc.HasExited; } catch { }
            if (exited) break;
            try { scrcpyProc.Refresh(); } catch { }
            h = scrcpyProc.MainWindowHandle;
            if (h != IntPtr.Zero) break;
        }
        if (h == IntPtr.Zero)
        {
            Log("投屏没起来，60 秒后自动重试（期间可用「内置画面」）");
            scrcpyOn = false;
            scrcpyRetryAt = Environment.TickCount + 60000;
            try { if (scrcpyProc != null && !scrcpyProc.HasExited) scrcpyProc.Kill(); } catch { }
            scrcpyProc = null;
            return;
        }
        try
        {
            SetParent(h, picPhone.Handle);
            int style = GetWindowLong(h, -16);
            style &= ~0x00C00000;
            style &= ~0x00040000;
            style &= unchecked((int)0x7FFFFFFF);
            style |= 0x40000000;
            SetWindowLong(h, -16, style);
            scrcpyHwnd = h;
            ResizeEmbedded();
            Log("手机画面已就绪（点画面 = 点手机）");
            SetPreviewHint("点画面 = 点手机，拖动鼠标 = 滑动");
        }
        catch (Exception ex)
        {
            Log("嵌入画面失败：" + ex.Message);
        }
    }

    private void ResizeEmbedded()
    {
        if (scrcpyHwnd == IntPtr.Zero) return;
        try
        {
            int w = picPhone.ClientSize.Width, h = picPhone.ClientSize.Height;
            if (w < 10 || h < 10) return;
            MoveWindow(scrcpyHwnd, 0, 0, w, h, true);
        }
        catch { }
    }

    private void StopScrcpy()
    {
        scrcpyOn = false;
        scrcpyHwnd = IntPtr.Zero;
        try { if (scrcpyProc != null && !scrcpyProc.HasExited) scrcpyProc.Kill(); } catch { }
        scrcpyProc = null;
        // 兜底：按名字再清一遍，确保真的不剩进程（否则画面还在传，抓屏照样被拖慢）
        foreach (Process old in Process.GetProcessesByName("scrcpy"))
        {
            try { old.Kill(); } catch { }
        }
    }

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern IntPtr SetParent(IntPtr hWndChild, IntPtr hWndNewParent);
    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern int GetWindowLong(IntPtr hWnd, int nIndex);
    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern int SetWindowLong(IntPtr hWnd, int nIndex, int dwNewLong);
    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern bool MoveWindow(IntPtr hWnd, int x, int y, int cx, int cy, bool repaint);

    private void KeepAliveLoop()
    {
        while (!appQuit)
        {
            try
            {
                if (!stopFlag)
                {
                    string p = Run("shell dumpsys power", 6000);
                    if (p.Length > 0 && p.IndexOf("mWakefulness=Awake", StringComparison.OrdinalIgnoreCase) < 0)
                    {
                        Run("shell input keyevent KEYCODE_WAKEUP", 5000);
                        Log("手机息屏了，已自动唤醒");
                    }
                }
            }
            catch { }
            Thread.Sleep(12000);
        }
    }

    private void TapToStayAwake()
    {
        Run("shell input tap " + (screenW / 2) + " " + (int)(screenH * 0.06), 5000);
    }

    private void OnStart(object sender, EventArgs e)
    {
        if (GetFirstDevice() == null)
        {
            MessageBox.Show("没检测到手机。\n\n1) 插好数据线\n2) 手机弹窗点「允许 USB 调试」\n3) 再点一次「开始挂机」", "需要连接手机");
            return;
        }
        btnStart.Enabled = false;
        btnStop.Enabled = true;
        try { intervalSec = (int)numInterval.Value; } catch { }
        // 投屏（scrcpy）一直在传 30 帧画面，会跟抓屏抢 USB 带宽和 CPU；挂机时停掉，一轮能省几秒
        if (chkStopMirror.Checked && scrcpyOn)
        {
            mirrorPaused = true;
            StopScrcpy();
            SetPreviewHint("已停投屏提速 · 挂机结束自动恢复画面");
            Log("已停掉投屏（勾了「挂机时停投屏」）：抓屏不用再和投屏抢带宽，看左边日志即可。");
        }
        stopFlag = false;
        Worker();
    }

    private void OnStop(object sender, EventArgs e)
    {
        stopFlag = true;
        btnStop.Enabled = false;
        Log("正在停止（当前步骤结束后退出）…");
    }

    private void OnClosing(object sender, FormClosingEventArgs e)
    {
        stopFlag = true;
        appQuit = true;
        KillShell();
        StopScrcpy();
        if (worker != null) { try { worker.Join(1500); } catch { } }
    }

    private void LoadConfig()
    {
        string dir = Path.GetDirectoryName(Application.ExecutablePath);
        string p = Path.Combine(dir, "config.ini");
        if (!File.Exists(p))
        {
            try { File.WriteAllText(p, "[app]\r\npackage=com.luna.music\r\nmaxIdleRounds=10\r\nintervalSeconds=3\r\nstopMirrorOnStart=1\r\n", Encoding.UTF8); }
            catch { }
            return;
        }
        try
        {
            foreach (string line in File.ReadAllLines(p))
            {
                string l = line.Trim();
                if (l.StartsWith("package=")) packageName = l.Substring(8).Trim();
                else if (l.StartsWith("maxIdleRounds="))
                {
                    int v = 0;
                    if (int.TryParse(l.Substring(14).Trim(), out v) && v > 0) maxIdleRounds = v;
                }
                else if (l.StartsWith("intervalSeconds="))
                {
                    int v = 0;
                    if (int.TryParse(l.Substring(16).Trim(), out v) && v >= 1) intervalSec = v;
                }
                else if (l.StartsWith("muteAd="))
                {
                    string v = l.Substring(7).Trim();
                    muteAd = !(v == "0" || v.Equals("false", StringComparison.OrdinalIgnoreCase));
                }
                else if (l.StartsWith("adVolume="))
                {
                    int vv = 0;
                    if (int.TryParse(l.Substring(9).Trim(), out vv) && vv >= 0 && vv <= 15) adVolume = vv;
                }
                else if (l.StartsWith("stopMirrorOnStart="))
                {
                    string v = l.Substring(18).Trim();
                    stopMirror = !(v == "0" || v.Equals("false", StringComparison.OrdinalIgnoreCase));
                }
            }
        }
        catch { }
        try
        {
            if (intervalSec >= (int)numInterval.Minimum && intervalSec <= (int)numInterval.Maximum) numInterval.Value = intervalSec;
            if (chkStopMirror != null) chkStopMirror.Checked = stopMirror;
        }
        catch { }
    }

    private List<NodeInfo> DumpUi()
    {
        string xml = Run("exec-out uiautomator dump --compressed /dev/tty", 10000);
        if (xml == null || xml.IndexOf("<hierarchy", StringComparison.OrdinalIgnoreCase) < 0)
        {
            string remote = "/sdcard/qishui_ui.xml";
            string local = Path.Combine(Path.GetTempPath(), "qishui_ui.xml");
            Run("shell uiautomator dump --compressed " + remote, 10000);
            try { if (File.Exists(local)) File.Delete(local); } catch { }
            Run("pull " + remote + " \"" + local + "\"", 10000);
            if (!File.Exists(local)) return null;
            try { xml = File.ReadAllText(local, Encoding.UTF8); } catch { return null; }
        }
        try
        {
            int s = xml.IndexOf("<hierarchy", StringComparison.OrdinalIgnoreCase);
            int t = xml.LastIndexOf('>');
            if (s < 0 || t <= s) return null;
            xml = xml.Substring(s, t - s + 1);

            List<NodeInfo> list = new List<NodeInfo>();
            XmlDocument doc = new XmlDocument();
            doc.LoadXml(xml);
            Regex re = new Regex(@"\[(\d+),(\d+)\]\[(\d+),(\d+)\]");
            foreach (XmlNode n in doc.SelectNodes("//node"))
            {
                NodeInfo info = new NodeInfo();
                if (n.Attributes["text"] != null) info.Text = n.Attributes["text"].Value;
                if (n.Attributes["content-desc"] != null) info.Desc = n.Attributes["content-desc"].Value;
                if (n.Attributes["clickable"] != null && n.Attributes["clickable"].Value == "true") info.Clickable = true;
                string b = n.Attributes["bounds"] != null ? n.Attributes["bounds"].Value : "";
                Match m = re.Match(b);
                if (m.Success)
                {
                    info.X1 = int.Parse(m.Groups[1].Value);
                    info.Y1 = int.Parse(m.Groups[2].Value);
                    info.X2 = int.Parse(m.Groups[3].Value);
                    info.Y2 = int.Parse(m.Groups[4].Value);
                }
                if (info.X2 > info.X1 && info.Y2 > info.Y1) list.Add(info);
            }
            return list;
        }
        catch { return null; }
    }

    private NodeInfo FindInRegion(List<NodeInfo> nodes, string[] kws, double rx1, double ry1, double rx2, double ry2)
    {
        if (nodes == null) return null;
        int minX = (int)(screenW * rx1), maxX = (int)(screenW * rx2);
        int minY = (int)(screenH * ry1), maxY = (int)(screenH * ry2);
        foreach (string kw in kws)
        {
            foreach (NodeInfo n in nodes)
            {
                if (n.CX < minX || n.CX > maxX) continue;
                if (n.CY < minY || n.CY > maxY) continue;
                if (Contains(n.Text, kw) || Contains(n.Desc, kw)) return n;
            }
        }
        return null;
    }

    private void Tap(NodeInfo n)
    {
        Log("  点 (" + n.CX + "," + n.CY + ")「" + (n.Text.Length > 0 ? n.Text : n.Desc) + "」");
        Run("shell input tap " + n.CX + " " + n.CY, 5000);
    }

    private void LoadScreenSize()
    {
        string o = Run("shell wm size", 8000);
        Match m = Regex.Match(o, @"(\d+)x(\d+)");
        if (m.Success)
        {
            screenW = int.Parse(m.Groups[1].Value);
            screenH = int.Parse(m.Groups[2].Value);
            if (screenW > screenH) { int t = screenW; screenW = screenH; screenH = t; }
        }
    }

    private void Worker()
    {
        worker = new Thread(delegate ()
        {
            try { RunWorker(); }
            catch (Exception ex) { Log("运行异常：" + ex.Message); }
            finally
            {
                try
                {
                    this.BeginInvoke(new Action(delegate
                    {
                        btnStart.Enabled = true;
                        btnStop.Enabled = false;
                        SetRound("已停止");
                        if (mirrorPaused)
                        {
                            mirrorPaused = false;
                            Log("挂机结束 → 恢复投屏画面");
                            StartScrcpy();
                        }
                    }));
                }
                catch { }
            }
        });
        worker.IsBackground = true;
        worker.Start();
    }

    private void RunWorker()
    {
        Log("========== 开始挂机 ==========");
        string dev = GetFirstDevice();
        if (dev == null) { Log("设备断开，停止。"); return; }
        Log("设备：" + dev);
        Run("shell input keyevent KEYCODE_WAKEUP", 5000);
        Run("shell svc power stayon true", 5000);
        Run("shell settings put system screen_off_timeout 1800000", 5000);
        LoadScreenSize();
        Log("已设置保持常亮（30 分钟息屏 + 自动唤醒）");
        ApplyAdVolume();

        if (!WaitUnlock())
        {
            Log("等待解锁超时，停止。");
            return;
        }

        Log("打开汽水音乐…");
        Run("shell monkey -p " + packageName + " -c android.intent.category.LAUNCHER 1", 15000);
        Sleep(1200);

        Log("检查登录状态…");
        if (!WaitLogin()) { Log("未登录，先按已登录继续。"); }
        if (stopFlag) return;

        SkipSplash(5);

        int success = 0, idle = 0, round = 0;
        while (!stopFlag)
        {
            round++;
            Log("---- 第 " + round + " 轮 ----");
            SetRound("第 " + round + " 轮 · 成功 " + success + " 次");

            if (chkAuto.Checked && (round == 1 || idle > 0))
            {
                BackToAppIfOutside();
                ClearPopups();
                TryCloseFollowPage();
                CloseVipPopup();
                if (IsAdPage())
                {
                    Log("  检测到仍停留在广告页，先把当前这条处理完，不再找「免费听」");
                }
                else
                {
                    EnterFreeListen();
                }
            }

            if (!WaitAdAndClaim(35))
            {
                idle++;
                Log("本轮没拿到「领取成功」（连续 " + idle + "/" + maxIdleRounds + "）");
                if (idle >= maxIdleRounds) { Log("连续 " + maxIdleRounds + " 轮拿不到奖励，可能今日额度已用完。"); break; }
                SleepKeepAwake(2000);
                continue;
            }

            success++;
            idle = 0;
            Log("累计成功 " + success + " 次");
            SetRound("第 " + round + " 轮 · 成功 " + success + " 次");
            Log("轮间隔 " + intervalSec + " 秒（期间自动点屏幕保持常亮）…");
            SleepKeepAwake(intervalSec * 1000);
        }
        Log("========== 挂机结束，共成功 " + success + " 次 ==========");
    }

    private void SleepKeepAwake(int ms)
    {
        int passed = 0;
        while (passed < ms && !stopFlag)
        {
            int step = 1000;
            if (ms - passed < step) step = ms - passed;
            Thread.Sleep(step);
            passed += step;
            if (passed % 15000 == 0) TapToStayAwake();
        }
    }

    private bool WaitLogin()
    {
        string[] kws = new string[] { "扫码登录", "手机号登录", "验证码登录", "其他方式登录", "一键登录" };
        long deadline = Environment.TickCount + 180000;
        long lastTip = 0;
        while (!stopFlag && Environment.TickCount < deadline)
        {
            List<NodeInfo> nodes = DumpUi();
            NodeInfo login = FindInRegion(nodes, kws, 0.0, 0.0, 1.0, 1.0);
            if (login == null) { Log("  已登录"); return true; }
            if (Environment.TickCount - lastTip > 25000)
            {
                Log("  在登录页 → 请在右侧画面里扫码登录（最多等 3 分钟）");
                lastTip = Environment.TickCount;
            }
            Sleep(2000);
        }
        return false;
    }

    private bool WaitUnlock()
    {
        long deadline = Environment.TickCount + 90000;
        long lastTip = 0;
        while (!stopFlag && Environment.TickCount < deadline)
        {
            string p = Run("shell dumpsys power", 6000);
            if (p.Length > 0 && p.IndexOf("mWakefulness=Awake", StringComparison.OrdinalIgnoreCase) < 0)
            {
                Run("shell input keyevent KEYCODE_WAKEUP", 5000);
                if (Environment.TickCount - lastTip > 12000)
                {
                    Log("  手机息屏了，正在唤醒…");
                    lastTip = Environment.TickCount;
                }
                Sleep(800);
                continue;
            }
            string w = Run("shell dumpsys window policy", 10000);
            bool locked = Contains(w, "isStatusBarKeyguard=true") || Contains(w, "showing=true");
            if (locked)
            {
                if (Environment.TickCount - lastTip > 12000)
                {
                    Log("  手机还锁着：请按一下电源键/指纹解锁，解开后自动继续");
                    lastTip = Environment.TickCount;
                }
                Sleep(1500);
                continue;
            }
            Log("  手机已解锁");
            return true;
        }
        return false;
    }

    private void SkipSplash(int timeoutSec)
    {
        long deadline = Environment.TickCount + timeoutSec * 1000;
        while (!stopFlag && Environment.TickCount < deadline)
        {
            List<NodeInfo> nodes = DumpUi();
            NodeInfo skip = FindInRegion(nodes, new string[] { "跳过", "跳过广告" }, 0.55, 0.0, 1.0, 0.2);
            if (skip != null) { Tap(skip); Sleep(300); return; }
            Sleep(300);
        }
    }

    private long adPageAt;
    private bool adPageCached;

    private bool IsAdPage()
    {
        // 1.2 秒内复用结果，避免动辄几千毫秒的 dumpsys 重跑
        if (adPageAt != 0 && Environment.TickCount - adPageAt < 1200) return adPageCached;
        string o = Run("shell dumpsys window | grep -m1 mCurrentFocus", 4000);
        bool r = false;
        if (!string.IsNullOrEmpty(o))
        {
            if (o.IndexOf("excitingvideo", StringComparison.OrdinalIgnoreCase) >= 0) r = true;
            else if (o.IndexOf("rewardvideo", StringComparison.OrdinalIgnoreCase) >= 0) r = true;
        }
        adPageAt = Environment.TickCount;
        adPageCached = r;
        return r;
    }

    private long liveChkAt;
    private bool liveChkVal;

    private bool IsLivePage()
    {
        if (liveChkAt != 0 && Environment.TickCount - liveChkAt < 800) return liveChkVal;
        string o = Run("shell dumpsys window | grep -m1 mCurrentFocus", 4000);
        bool r = false;
        if (!string.IsNullOrEmpty(o) && o.IndexOf("Live", StringComparison.OrdinalIgnoreCase) >= 0) r = true;
        liveChkAt = Environment.TickCount;
        liveChkVal = r;
        return r;
    }

    private long outsideChkAt;

    // 广告偶尔会把用户甩到应用商店/浏览器/系统设置/桌面：前台不是汽水音乐就按返回键回来。
    // 只认「明确是外部 App」的包名，避免把系统状态栏、输入法误判成跳出（那会误按返回键关掉广告）。
    private bool BackToAppIfOutside()
    {
        if (outsideChkAt != 0 && Environment.TickCount - outsideChkAt < 2500) return false;
        outsideChkAt = Environment.TickCount;
        string o = Run("shell dumpsys window | grep -m1 mCurrentFocus", 4000);
        if (string.IsNullOrEmpty(o)) return false;
        if (o.IndexOf(packageName, StringComparison.OrdinalIgnoreCase) >= 0) return false;
        string[] bad = new string[] { "launcher", "unihome", "vending", "appmarket", "browser",
                                      "packageinstaller", ".settings", "hwouc", "hiboard" };
        bool isBad = false;
        for (int i = 0; i < bad.Length; i++)
        {
            if (o.IndexOf(bad[i], StringComparison.OrdinalIgnoreCase) >= 0) { isBad = true; break; }
        }
        if (!isBad) return false;
        outsideChkAt = 0;
        Log("  跳出到外部页面（" + o.Trim() + "）→ 按返回键回来");
        for (int i = 0; i < 2; i++)
        {
            Run("shell input keyevent KEYCODE_BACK", 5000);
            Sleep(700);
        }
        string o2 = Run("shell dumpsys window | grep -m1 mCurrentFocus", 4000);
        if (!string.IsNullOrEmpty(o2) && o2.IndexOf(packageName, StringComparison.OrdinalIgnoreCase) < 0)
        {
            Log("  返回键没回到 App → 重新拉起汽水音乐");
            Run("shell monkey -p " + packageName + " -c android.intent.category.LAUNCHER 1", 15000);
            Sleep(1500);
        }
        else Log("  已回到汽水音乐");
        adPageAt = 0;
        return true;
    }

    // 底部会弹「续费会员 / 元开通」半屏促销弹窗，点它上方的遮罩关掉最稳（按返回会退到后台）
    private bool CloseVipPopup()
    {
        List<NodeInfo> nodes = DumpUi();
        if (nodes == null) return false;
        NodeInfo vip = FindInRegion(nodes, new string[] { "元开通", "续费", "开通会员", "会员专享", "连续包月", "首月" },
                                    0.0, 0.55, 1.0, 1.0);
        if (vip == null) return false;
        Log("  检测到会员促销弹窗（" + vip.Text + "）→ 点上方遮罩关闭");
        Run("shell input tap " + (screenW / 2) + " " + (int)(screenH * 0.30), 5000);
        Sleep(800);
        return true;
    }

    // 掉进直播间：右上角「×」连点两次（第一次关个人主页浮层，第二次关直播间）
    private void ExitLiveRoom()
    {
        Log("  检测到直播间页面 → 点右上角「×」两次退出");
        for (int i = 0; i < 2; i++)
        {
            Run("shell input tap " + (int)(screenW * 0.942) + " " + (int)(screenH * 0.055), 5000);
            Sleep(800);
        }
        liveChkAt = 0;
        if (IsLivePage())
        {
            Log("  还在直播间 → 按返回键");
            Run("shell input keyevent KEYCODE_BACK", 5000);
            Sleep(900);
            liveChkAt = 0;
        }
        Sleep(400);
    }

    // 左上角出现「关注」= 掉进直播间（常带半屏个人主页）→ 右上角「×」通常要点两次：
    // 第一次关掉个人主页浮层，第二次才关掉直播间
    private bool TryCloseFollowPage()
    {
        if (IsLivePage()) { ExitLiveRoom(); return true; }
        List<NodeInfo> nodes = DumpUi();
        if (nodes == null) return false;
        NodeInfo follow = FindInRegion(nodes, new string[] { "关注" }, 0.0, 0.0, 0.35, 0.15);
        if (follow == null) return false;
        NodeInfo live = FindInRegion(nodes, new string[] { "更多直播", "人气榜", "说点什么", "粉丝团", "礼物团" }, 0.0, 0.0, 1.0, 1.0);
        NodeInfo close = FindInRegion(nodes, new string[] { "×", "✕", "关闭" }, 0.80, 0.0, 1.0, 0.12);
        if (close == null) close = FindInRegion(nodes, new string[] { "×", "✕", "关闭" }, 0.60, 0.0, 1.0, 0.16);
        if (live == null && close == null) return false;
        if (live == null)
        {
            // 没有明显直播文案时，用当前 Activity 兜一层：还在汽水音乐主界面就不动它
            string focus = Run("shell dumpsys window | grep -m1 mCurrentFocus", 4000);
            if (!string.IsNullOrEmpty(focus) && focus.IndexOf("MainActivity", StringComparison.OrdinalIgnoreCase) >= 0) return false;
        }

        Log("  掉进直播间（左上角有「关注」）→ 点右上角「×」，连点两次退出");
        int cx = 1040, cy = 131;
        if (close != null) { cx = close.CX; cy = close.CY; }
        for (int i = 0; i < 2; i++)
        {
            Run("shell input tap " + cx + " " + cy, 5000);
            Sleep(800);
        }

        // 兜底确认：还看到「关注」就按返回键
        List<NodeInfo> after = DumpUi();
        if (after != null && FindInRegion(after, new string[] { "关注" }, 0.0, 0.0, 0.35, 0.15) != null)
        {
            Log("  还在直播间 → 按返回键");
            Run("shell input keyevent KEYCODE_BACK", 5000);
            Sleep(800);
        }
        return true;
    }

    private void ClearPopups()
    {
        for (int i = 0; i < 2; i++)
        {
            Bitmap shot = Shot();
            if (shot == null) return;
            Point cont = FindContinueWatch(shot);
            shot.Dispose();
            if (cont == Point.Empty) return;
            Log("  清理残留弹窗 → 点「继续观看/领取奖励」(" + cont.X + "," + cont.Y + ")");
            Run("shell input tap " + cont.X + " " + cont.Y, 5000);
            Sleep(500);
        }
    }

    private void EnterFreeListen()
    {
        if (IsLivePage()) { ExitLiveRoom(); return; }
        List<NodeInfo> nodes = DumpUi();

        NodeInfo unlock = FindInRegion(nodes, new string[] { "立即解锁", "立即领取", "确认领取" }, 0.02, 0.52, 0.99, 0.99);
        if (unlock != null) { Tap(unlock); Sleep(600); return; }

        NodeInfo free = FindInRegion(nodes, new string[] { "免费听", "看视频免费听", "免费领取", "剩余免费听" }, 0.5, 0.45, 1.0, 0.99);
        if (free == null) free = FindInRegion(nodes, new string[] { "免费听" }, 0.0, 0.0, 1.0, 1.0);
        if (free != null)
        {
            // 点了不一定生效（弹窗遮挡/坐标漂移）：点完立刻验证是否真的进了广告，没进就再点一次
            for (int i = 0; i < 2; i++)
            {
                Log("  点「免费听」(" + free.CX + "," + free.CY + ") 第 " + (i + 1) + " 次");
                Tap(free);
                Sleep(800);
                adPageAt = 0;
                if (IsAdPage()) { Log("  → 已进入广告"); return; }
            }
            return;
        }

        NodeInfo mian = FindInRegion(nodes, new string[] { "免" }, 0.62, 0.03, 0.95, 0.14);
        if (mian != null) { Tap(mian); Sleep(600); return; }

        // 按用户给定的判读顺序往下走：
        // ① 先找「入口文字」→ 有就点；
        // ② 再看是不是已经进了广告 → 是就交给画面模式，不点入口；
        // ③ 都没命中 → 点右上角 1 次；
        // ④ 右上角是「×」→ 就是退出当前页面。
        if (IsAdPage())
        {
            Log("  ② 已经在广告页 → 交给画面模式处理，不再找「入口文字」");
            return;
        }

        Log("  ① 没发现「入口文字」、② 也没发现广告 → ③ 点右上角一次");
        // 例外：确实在主界面上，只是文字没解析到时，按实测坐标点一次「免费听」，别乱点右上角
        string focusNow = Run("shell dumpsys window | grep -m1 mCurrentFocus", 4000);
        if (!string.IsNullOrEmpty(focusNow) && focusNow.IndexOf("MainActivity", StringComparison.OrdinalIgnoreCase) >= 0)
        {
            int fx = (int)(screenW * 0.795), fy = (int)(screenH * 0.781);
            Log("  例外：当前在主界面 → 按实测坐标点一次「免费听」(" + fx + "," + fy + ")");
            Run("shell input tap " + fx + " " + fy, 5000);
            Sleep(1200);
            return;
        }
        NodeInfo closeTop = FindInRegion(nodes, new string[] { "×", "✕", "关闭" }, 0.72, 0.0, 1.0, 0.14);
        int tx = closeTop != null ? closeTop.CX : (int)(screenW * 0.942);
        int ty = closeTop != null ? closeTop.CY : (int)(screenH * 0.055);
        Run("shell input tap " + tx + " " + ty, 5000);
        if (closeTop != null) Log("  ④ 右上角是「×」(" + tx + "," + ty + ") → 退出当前页面");
        else Log("  ④ 按右上角坐标 (" + tx + "," + ty + ") 退出当前页面");
        Sleep(900);
    }

    private NodeInfo FindClaimSuccess(List<NodeInfo> nodes)
    {
        NodeInfo n = FindInRegion(nodes, new string[] { "领取成功", "已领取成功" }, 0.40, 0.02, 1.0, 0.20);
        if (n == null) n = FindInRegion(nodes, new string[] { "领取成功", "已领取成功" }, 0.0, 0.0, 1.0, 1.0);
        return n;
    }

    private NodeInfo FindCountdown(List<NodeInfo> nodes, out int sec)
    {
        sec = -1;
        if (nodes == null) return null;
        Regex strict = new Regex(@"^\s*(\d{1,3})\s*(?:s|S|秒|″)?\s*$");
        Regex loose = new Regex(@"(\d{1,3})\s*(?:秒|s|S)");
        int minX = (int)(screenW * 0.45), maxX = screenW + 10;
        int minY = (int)(screenH * 0.01), maxY = (int)(screenH * 0.20);
        NodeInfo hit = null;
        int hitSec = -1;
        foreach (NodeInfo n in nodes)
        {
            if (n.CX < minX || n.CX > maxX) continue;
            if (n.CY < minY || n.CY > maxY) continue;
            string s = (n.Text + " " + n.Desc).Trim();
            if (s.Length == 0) continue;
            Match m = strict.Match(s);
            if (m.Success)
            {
                int v = int.Parse(m.Groups[1].Value);
                if (v > 0 && v <= 60) { sec = v; return n; }
                continue;
            }
            if (Contains(s, "秒") || Contains(s, "领取") || Contains(s, "跳过"))
            {
                Match m2 = loose.Match(s);
                if (m2.Success && hit == null)
                {
                    int v2 = int.Parse(m2.Groups[1].Value);
                    if (v2 > 0 && v2 <= 60) { hitSec = v2; hit = n; }
                }
            }
        }
        if (hit != null) sec = hitSec;
        return hit;
    }

    private int GetMediaVolume()
    {
        string o = Run("shell cmd media_session volume --stream 3 --get", 6000);
        Match m = Regex.Match(o == null ? "" : o, @"volume is (\d+)");
        if (m.Success) return int.Parse(m.Groups[1].Value);
        return -1;
    }

    private void ApplyAdVolume()
    {
        if (!muteAd) return;
        int target = adVolume;
        if (target < 0) target = 0;
        if (target > 15) target = 15;

        int cur = GetMediaVolume();
        if (cur < 0) { Log("  读不到手机音量，跳过音量设置"); return; }
        if (cur == target) return;

        int guard = 0;
        while (cur > target && guard < 20)
        {
            Run("shell input keyevent 25", 5000);
            guard++;
            int nv = GetMediaVolume();
            if (nv < 0 || nv == cur) break;
            cur = nv;
        }
        while (cur < target && guard < 40)
        {
            Run("shell input keyevent 24", 5000);
            guard++;
            int nv = GetMediaVolume();
            if (nv < 0 || nv == cur) break;
            cur = nv;
        }
        Log("  手机媒体音量已调到 " + cur + "（目标 " + target + "）");
    }

    // ===== 性能统计（每 10 帧往日志报一次，用来验证优化效果） =====
    private int statFrames;
    private long statCapMs;
    private long statDecMs;
    private long statMatchMs;

    private void ReportPerf()
    {
        if (statFrames < 6) return;
        Log("  [性能] 截图 " + (statCapMs / statFrames) + "ms / 解码 " + (statDecMs / statFrames) + "ms / 识别 " + (statMatchMs / statFrames) + "ms");
        statFrames = 0; statCapMs = 0; statDecMs = 0; statMatchMs = 0;
    }

    private Bitmap Shot()
    {
        long t0 = Environment.TickCount;
        byte[] data = ScreenCapBytes();
        if (data == null || data.Length < 2000) return null;
        long t1 = Environment.TickCount;
        Bitmap b;
        try { b = new Bitmap(new MemoryStream(data)); } catch { return null; }
        statCapMs += (t1 - t0);
        statDecMs += (Environment.TickCount - t1);
        statFrames++;
        if (statFrames >= 6) ReportPerf();
        return b;
    }

    private bool LoadClaimTemplate()
    {
        if (tplText != null) return true;
        string dir = Path.GetDirectoryName(Application.ExecutablePath);
        string p = Path.Combine(dir, "template_claim.png");
        if (!File.Exists(p)) { Log("  缺少 template_claim.png，自绘广告无法识别「领取成功」"); return false; }
        try
        {
            using (Bitmap b = new Bitmap(p))
            {
                tplW = b.Width / 2;
                tplH = b.Height / 2;
                if (tplW < 4 || tplH < 4) return false;
                tplText = new bool[tplW * tplH];
                int cnt = 0;
                for (int y = 0; y < tplH; y++)
                {
                    for (int x = 0; x < tplW; x++)
                    {
                        Color c = b.GetPixel(x * 2, y * 2);
                        int gv = (c.R * 30 + c.G * 59 + c.B * 11) / 100;
                        bool t = gv > 165;
                        tplText[y * tplW + x] = t;
                        if (t) cnt++;
                    }
                }
                tplTextCount = cnt;
                if (cnt < 60) { tplText = null; return false; }
            }
            Log("  已载入「领取成功」画面模板 " + (tplW * 2) + "x" + (tplH * 2));
            return true;
        }
        catch (Exception ex) { Log("  载入模板失败：" + ex.Message); return false; }
    }

    private byte[] GrayBytes(Bitmap b)
    {
        int w = b.Width, h = b.Height;
        byte[] g = new byte[w * h];
        BitmapData bd = b.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
        try
        {
            int stride = bd.Stride;
            byte[] buf = new byte[stride * h];
            System.Runtime.InteropServices.Marshal.Copy(bd.Scan0, buf, 0, buf.Length);
            for (int y = 0; y < h; y++)
            {
                int row = y * stride;
                int off = y * w;
                for (int x = 0; x < w; x++)
                {
                    int i = row + x * 4;
                    g[off + x] = (byte)((buf[i] * 30 + buf[i + 1] * 59 + buf[i + 2] * 11) / 100);
                }
            }
        }
        finally { b.UnlockBits(bd); }
        return g;
    }

    private Point FindContinueWatch(Bitmap shot)
    {
        if (shot == null) return Point.Empty;
        int W = shot.Width, H = shot.Height;
        BitmapData bd = shot.LockBits(new Rectangle(0, 0, W, H), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
        int stride = bd.Stride;
        byte[] buf = new byte[stride * H];
        try { System.Runtime.InteropServices.Marshal.Copy(bd.Scan0, buf, 0, buf.Length); }
        finally { shot.UnlockBits(bd); }

        int minX = (int)(W * 0.10), maxX = (int)(W * 0.90);
        int minY = (int)(H * 0.38), maxY = (int)(H * 0.74);
        int top = -1, bottom = -1, bl = 0, br = 0;
        int needW = (int)(W * 0.35);

        for (int y = minY; y <= maxY; y += 2)
        {
            int row = y * stride;
            int runStart = -1, runLen = 0, bestRun = 0, bestS = -1;
            for (int x = minX; x <= maxX; x += 2)
            {
                int i = row + x * 4;
                int bb = buf[i], gg = buf[i + 1], rr = buf[i + 2];
                bool green = gg >= 105 && gg - rr >= 45 && gg - bb >= 35;
                if (green)
                {
                    if (runStart < 0) runStart = x;
                    runLen += 2;
                }
                else
                {
                    if (runLen > bestRun) { bestRun = runLen; bestS = runStart; }
                    runStart = -1; runLen = 0;
                }
            }
            if (runLen > bestRun) { bestRun = runLen; bestS = runStart; }
            if (bestRun >= needW)
            {
                if (top < 0) { top = y; bl = bestS; br = bestS + bestRun; }
                bottom = y;
                if (bestS < bl) bl = bestS;
                if (bestS + bestRun > br) br = bestS + bestRun;
            }
        }
        if (top < 0) return Point.Empty;
        int hgt = bottom - top;
        if (hgt < (int)(H * 0.015) || hgt > (int)(H * 0.13)) return Point.Empty;
        return new Point((bl + br) / 2, (top + bottom) / 2);
    }

    private bool ClickGreenPopupIfAny()
    {
        Bitmap shot = Shot();
        if (shot == null) return false;
        Point cont = FindContinueWatch(shot);
        shot.Dispose();
        if (cont == Point.Empty) return false;
        Log("  发现弹窗绿色按钮（继续观看/领取奖励）→ 点击 (" + cont.X + "," + cont.Y + ")");
        Run("shell input tap " + cont.X + " " + cont.Y, 5000);
        Sleep(900);
        return true;
    }

    private byte[] GrayBand(Bitmap b, int y0, int y1)
    {
        int w = b.Width;
        int h = y1 - y0;
        byte[] g = new byte[w * h];
        BitmapData bd = b.LockBits(new Rectangle(0, y0, w, h), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
        try
        {
            int stride = bd.Stride;
            byte[] buf = new byte[stride * h];
            System.Runtime.InteropServices.Marshal.Copy(bd.Scan0, buf, 0, buf.Length);
            for (int y = 0; y < h; y++)
            {
                int row = y * stride;
                int off = y * w;
                for (int x = 0; x < w; x++)
                {
                    int i = row + x * 4;
                    g[off + x] = (byte)((buf[i] * 30 + buf[i + 1] * 59 + buf[i + 2] * 11) / 100);
                }
            }
        }
        finally { b.UnlockBits(bd); }
        return g;
    }

    private byte[] GrayHalfBand(Bitmap b, int y0dev, int y1dev)
    {
        int w = b.Width;
        int h = y1dev - y0dev;
        int w2 = w / 2, h2 = h / 2;
        byte[] g = new byte[w2 * h2];
        BitmapData bd = b.LockBits(new Rectangle(0, y0dev, w, h), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
        try
        {
            int stride = bd.Stride;
            byte[] buf = new byte[stride * h];
            System.Runtime.InteropServices.Marshal.Copy(bd.Scan0, buf, 0, buf.Length);
            for (int y = 0; y < h2; y++)
            {
                int row = (y * 2) * stride;
                int off = y * w2;
                for (int x = 0; x < w2; x++)
                {
                    int i = row + (x * 2) * 4;
                    g[off + x] = (byte)((buf[i] * 30 + buf[i + 1] * 59 + buf[i + 2] * 11) / 100);
                }
            }
        }
        finally { b.UnlockBits(bd); }
        return g;
    }

    private Point FindClaimOnScreen(Bitmap shot, bool wide)
    {
        if (shot == null || tplText == null || tplTextCount < 60) return Point.Empty;
        int W = shot.Width, H = shot.Height;
        int W2 = W / 2, H2 = H / 2;
        // 「领取成功」实测固定在右上 (985,128)≈0.84W/0.053H：默认只扫它附近一小块；
        // 每 15 帧才放开到整条顶部带兜一次，兼顾速度和“换版式”的意外。
        int minX, maxX, minY, maxY;
        if (wide)
        {
            minX = (int)(W2 * 0.52); maxX = W2 - tplW;
            minY = (int)(H2 * 0.008); maxY = (int)(H2 * 0.140);
        }
        else
        {
            minX = (int)(W2 * 0.68); maxX = (int)(W2 * 0.96);
            minY = (int)(H2 * 0.018); maxY = (int)(H2 * 0.100);
        }
        if (maxX > W2 - tplW) maxX = W2 - tplW;
        if (maxY > H2 - tplH) maxY = H2 - tplH;
        if (maxX <= minX || maxY <= minY) return Point.Empty;

        int bandY0 = minY - 1; if (bandY0 < 0) bandY0 = 0;
        int bandY1 = maxY + tplH + 2; if (bandY1 > H2) bandY1 = H2;
        // 半分辨率灰度：像素量降到 1/4，模板本身就是 1/2 尺寸，正好 1:1 对位
        byte[] g = GrayHalfBand(shot, bandY0 * 2, bandY1 * 2);

        int step = wide ? 2 : 1;
        int bestX = -1, bestY = -1, bestScore = 0;
        for (int y = minY; y <= maxY; y += step)
        {
            int gRow = (y - bandY0) * W2;
            for (int x = minX; x <= maxX; x += step)
            {
                // 先用 1/9 的稀疏点快速否掉大片空白，只有像「白色文字」的位置才做整模板比对
                int pre = 0, preN = 0;
                for (int ty = 0; ty < tplH; ty += 3)
                {
                    int prow0 = gRow + ty * W2;
                    int trow0 = ty * tplW;
                    for (int tx = 0; tx < tplW; tx += 3)
                    {
                        if (!tplText[trow0 + tx]) continue;
                        pre += g[prow0 + x + tx];
                        preN++;
                    }
                }
                if (preN < 10 || pre / preN < 165) continue;

                int sumT = 0, sumB = 0, nB = 0;
                int trow = 0;
                for (int ty = 0; ty < tplH; ty++)
                {
                    int prow = gRow + ty * W2;
                    for (int tx = 0; tx < tplW; tx++)
                    {
                        int v = g[prow + x + tx];
                        if (tplText[trow + tx]) sumT += v;
                        else { sumB += v; nB++; }
                    }
                    trow += tplW;
                }
                int avgT = sumT / tplTextCount;
                if (avgT < 165) continue;
                int avgB = nB > 0 ? sumB / nB : 0;
                int score = avgT - avgB;
                if (score > 60 && score > bestScore) { bestScore = score; bestX = x; bestY = y; }
            }
        }
        if (bestX < 0) return Point.Empty;
        return new Point(bestX * 2 + tplW, bestY * 2 + tplH);
    }

    private bool WaitAdAndClaim(int timeoutSec)
    {
        long deadline = Environment.TickCount + timeoutSec * 1000;
        long startedAt = Environment.TickCount;
        long lastLog = 0;
        int lastSec = -1;
        int lowNodes = 0;
        int idleFrames = 0;
        long lastFollowCheck = 0;
        bool pixelAd = false;
        bool claimed = false;
        ApplyAdVolume();

        while (!stopFlag && Environment.TickCount < deadline)
        {
            if (IsLivePage())
            {
                ExitLiveRoom();
                continue;
            }
            if (BackToAppIfOutside()) continue;
            if (pixelAd)
            {
                long tm = Environment.TickCount;
                Bitmap shot = Shot();
                if (shot == null) { Sleep(800); continue; }

                Point cont = FindContinueWatch(shot);
                if (cont != Point.Empty)
                {
                    statMatchMs += (Environment.TickCount - tm);
                    Log("  发现绿色大按钮（继续观看/领取奖励）→ 点击 (" + cont.X + "," + cont.Y + ")");
                    shot.Dispose();
                    Run("shell input tap " + cont.X + " " + cont.Y, 5000);
                    // 弹窗还在说明广告没播完：按弹窗再给 45 秒，避免长广告被超时判失败
                    long ext = Environment.TickCount + 45000;
                    if (ext > deadline) deadline = ext;
                    idleFrames = 0;
                    Sleep(300);
                    continue;
                }

                Point hit = FindClaimOnScreen(shot, (idleFrames % 30) == 0);
                statMatchMs += (Environment.TickCount - tm);
                shot.Dispose();
                if (hit != Point.Empty)
                {
                    Log("  画面识别到右上角「领取成功」(" + hit.X + "," + hit.Y + ") → 点击领取");
                    Run("shell input tap " + hit.X + " " + hit.Y, 5000);
                    Sleep(500);
                    // 点完还会蹦「领取奖励」弹窗：直接用画面检测绿色药丸，比 uiautomator dump（一两秒）快得多
                    for (int k = 0; k < 3; k++)
                    {
                        if (!ClickGreenPopupIfAny()) break;
                        Sleep(300);
                    }
                    Log("  已点击领取 ✓");
                    return true;
                }

                // 连续几帧什么都没有，可能是误入了活动页/直播间：查一次「关注 + ×」把它关掉
                if (idleFrames >= 6 && Environment.TickCount - lastFollowCheck > 7000)
                {
                    lastFollowCheck = Environment.TickCount;
                    if (TryCloseFollowPage()) { idleFrames = 0; continue; }
                }

                if (Environment.TickCount - lastLog > 6000)
                {
                    lastLog = Environment.TickCount;
                    Log("  广告播放中（画面模式），等右上角出现「领取成功」…");
                }
                // 一帧截图本身就要约 1 秒（设备端编码 PNG 的硬成本），所以帧间只睡很短：
                // 前面几帧保持 250ms 抢反应速度，连续扑空后再退到 1200ms 省资源。
                idleFrames++;
                Sleep(idleFrames > 6 ? 500 : 150);
                continue;
            }

            List<NodeInfo> nodes = DumpUi();
            if (nodes == null) { Sleep(500); continue; }

            // 新版广告会在一支广告里反复弹「继续观看」，靠文字节点判断太慢（uiautomator 一次就一两秒）。
            // 只要确认已经在广告页，立刻切画面模式，按约 1 秒一帧的节奏盯弹窗 + 领取成功。
            if (IsAdPage())
            {
                LoadClaimTemplate();
                Log("  已在广告页 → 切画面模式（约 1 秒一帧盯弹窗/领取成功）");
                pixelAd = true;
                continue;
            }

            if (nodes.Count < 8)
            {
                lowNodes++;
                if (lowNodes >= 2)
                {
                    LoadClaimTemplate();
                    Log("  广告是自绘界面（读不到文字）→ 改用画面识别");
                    pixelAd = true;
                }
                Sleep(500);
                continue;
            }
            lowNodes = 0;

            NodeInfo cont2 = FindInRegion(nodes, new string[] { "继续观看" }, 0.10, 0.35, 0.90, 0.78);
            if (cont2 != null)
            {
                Log("  发现弹窗绿色按钮（继续观看/领取奖励）→ 点击");
                Tap(cont2);
                Sleep(1000);
                continue;
            }

            NodeInfo done = FindClaimSuccess(nodes);
            if (done != null)
            {
                Log("  右上角出现「领取成功」→ 立即点击领取");
                Tap(done);
                claimed = ClaimReward(done);
                break;
            }

            NodeInfo live = FindInRegion(nodes, new string[] { "更多直播" }, 0.0, 0.0, 1.0, 1.0);
            if (live != null)
            {
                NodeInfo closeBtn = FindInRegion(nodes, new string[] { "关闭" }, 0.60, 0.04, 1.0, 0.11);
                if (closeBtn == null) closeBtn = FindInRegion(nodes, new string[] { "关闭", "×", "✕" }, 0.60, 0.03, 1.0, 0.35);
                if (closeBtn != null)
                {
                    Log("  掉进直播间，点右上角关闭");
                    Tap(closeBtn);
                    Sleep(1200);
                    continue;
                }
            }

            int sec = -1;
            NodeInfo cd = FindCountdown(nodes, out sec);
            if (cd != null && sec > 0 && sec <= 60)
            {
                // 顺序很重要：先看画面上有没有绿色大按钮（弹窗优先处理），确认没有之后才按倒计时安排等待
                if (ClickGreenPopupIfAny()) continue;
                if (sec != lastSec && Environment.TickCount - lastLog > 6000)
                {
                    Log("  右上角倒计时 " + sec + " 秒");
                    lastLog = Environment.TickCount;
                }
                lastSec = sec;
                // 广告已经在播：按它自己的倒计时延长等待，避免“加载慢的广告”被 35 秒窗口误判失败
                long need = Environment.TickCount + (sec + 12) * 1000;
                if (need > deadline) deadline = need;
                if (sec >= 5)
                {
                    // 分段等待：广告大约每 30 秒会弹出一次「继续观看」挽留窗（实测在倒计时 31 秒左右），
                    // 所以不再一口气睡到结束，改为每 2 秒巡检一次弹窗，弹出来就立刻点掉。
                    long wakeAt = Environment.TickCount + (sec - 3) * 1000;
                    long nextCheck = Environment.TickCount + 2000;
                    while (!stopFlag && Environment.TickCount < wakeAt)
                    {
                        Sleep(800);
                        if (stopFlag) break;
                        // 倒计时是一支广告里弹好几次「继续观看」，所以 2 秒就查一次，弹出来立刻点掉
                        if (Environment.TickCount >= nextCheck)
                        {
                            if (ClickGreenPopupIfAny()) break;
                            nextCheck = Environment.TickCount + 2000;
                        }
                    }
                    continue;
                }
                // 倒计时 10 秒左右还会再弹一次「继续观看」，剩余时间也要继续盯
                if (ClickGreenPopupIfAny()) continue;
                Sleep(300);
                continue;
            }

            // 页面上压根没有广告（入口冷却 / 今日已领完）时，别傻等满 35 秒：9 秒就撤，省下来的时间直接进下一轮
            if (!pixelAd && Environment.TickCount - startedAt > 9000 && !IsAdPage())
            {
                Log("  页面上暂时没有广告（入口冷却/已领完），本轮快速跳过");
                return false;
            }
            Sleep(500);
        }

        if (!claimed) Log("  " + timeoutSec + " 秒内没等到「领取成功」");
        return claimed;
    }

    private bool ClaimReward(NodeInfo done)
    {
        Sleep(700);
        List<NodeInfo> nodes = null;
        NodeInfo reward = null;
        string[] kws = new string[] { "领取奖励", "立即领取", "确认领取", "开心收下" };
        long dl = Environment.TickCount + 12000;
        while (!stopFlag && Environment.TickCount < dl && reward == null)
        {
            nodes = DumpUi();
            reward = FindInRegion(nodes, kws, 0.10, 0.20, 0.90, 0.82);
            if (reward == null) Sleep(350);
        }
        if (reward == null && done != null)
        {
            nodes = DumpUi();
            if (FindClaimSuccess(nodes) != null)
            {
                Log("  没弹「领取奖励」，再点一次右上角");
                Run("shell input tap " + done.CX + " " + done.CY, 5000);
                Sleep(1200);
                nodes = DumpUi();
                reward = FindInRegion(nodes, kws, 0.10, 0.20, 0.90, 0.82);
            }
        }
        if (reward == null) { Log("  没等到「领取奖励」弹窗，本轮失败"); return false; }

        Tap(reward);
        Sleep(1400);
        Log("  已领取奖励 ✓");
        return true;
    }

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern bool SetProcessDPIAware();

    [STAThread]
    public static void Main()
    {
        try { SetProcessDPIAware(); } catch { }
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);
        Application.Run(new MainForm());
    }
}
