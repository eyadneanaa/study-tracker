// Study Tracker: a small native window around index.html.
// The page runs in WebView2 (already part of Windows). When the window is minimized the whole
// browser engine is shut down and this process keeps the timer going by itself.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Media;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;
using Microsoft.Win32;

[assembly: AssemblyTitle("Study Tracker")]
[assembly: AssemblyProduct("Study Tracker")]
[assembly: AssemblyVersion("1.0.0.0")]
[assembly: AssemblyFileVersion("1.0.0.0")]

static class Program
{
    public static readonly string DataDir = Path.Combine(
        Environment.GetEnvironmentVariable("LOCALAPPDATA") ?? Path.GetTempPath(), "StudyTracker");

    public static Stream Resource(string name)
    {
        return Assembly.GetExecutingAssembly().GetManifestResourceStream(name);
    }

    public static byte[] ResourceBytes(string name)
    {
        using (var s = Resource(name))
        {
            if (s == null) return null;
            var m = new MemoryStream();
            s.CopyTo(m);
            return m.ToArray();
        }
    }

    [STAThread]
    static void Main()
    {
        bool first;
        using (var show = new EventWaitHandle(false, EventResetMode.AutoReset, "StudyTracker.Show", out first))
        {
            if (!first) { show.Set(); return; } // already open: bring that window up instead
            // the WebView2 libraries are stored inside this exe
            AppDomain.CurrentDomain.AssemblyResolve += (o, e) =>
            {
                var bytes = ResourceBytes(new AssemblyName(e.Name).Name + ".dll");
                return bytes == null ? null : Assembly.Load(bytes);
            };
            Run(show);
        }
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    static void Run(EventWaitHandle show)
    {
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);
        Application.Run(new MainForm(show));
    }
}

// A copy of the page's timer rules, used while the page is unloaded.
class LightTimer
{
    const double Work = 25 * 60000, Break = 5 * 60000;
    public bool Running, Pomodoro, OnBreak;
    public double StudyMs, PhaseMs, TargetMs;
    public long Last;
    bool notified;

    public LightTimer(string[] p)
    {
        Running = p[0] == "running";
        Pomodoro = p[1] == "pomodoro";
        OnBreak = p[2] == "break";
        StudyMs = double.Parse(p[3], CultureInfo.InvariantCulture);
        PhaseMs = double.Parse(p[4], CultureInfo.InvariantCulture);
        TargetMs = double.Parse(p[5], CultureInfo.InvariantCulture);
        Last = Now();
        notified = TargetMs > 0 && StudyMs >= TargetMs;
    }

    public static long Now()
    {
        return (long)(DateTime.UtcNow - new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc)).TotalMilliseconds;
    }

    // Moves the timer to the present. Returns a message to show, or null.
    public string Tick()
    {
        long now = Now();
        double delta = Math.Max(0, now - Last);
        Last = now;
        string msg = null;
        if (!Pomodoro) StudyMs += delta;
        else while (delta > 0)
        {
            double len = OnBreak ? Break : Work, use = Math.Min(delta, len - PhaseMs);
            PhaseMs += use;
            if (!OnBreak) StudyMs += use;
            delta -= use;
            if (PhaseMs < len) continue;
            msg = OnBreak ? "انتهت الاستراحة! ابدأ جلسة جديدة." : "انتهت 25 دقيقة تركيز! خذ استراحة 5 دقائق.";
            OnBreak = !OnBreak;
            PhaseMs = 0;
        }
        if (TargetMs > 0 && StudyMs >= TargetMs && !notified)
        {
            notified = true;
            msg = "انتهت مدة الجلسة التي خططت لها. أحسنت!";
        }
        return msg;
    }

    public string Display()
    {
        long s = Pomodoro ? (long)Math.Ceiling(((OnBreak ? Break : Work) - PhaseMs) / 1000) : (long)(StudyMs / 1000);
        return string.Format("{0:00}:{1:00}:{2:00}", s / 3600, s % 3600 / 60, s % 60);
    }
}

class MainForm : Form
{
    const string AppName = "متتبع الدراسة";
    const string Origin = "https://studytracker.example/"; // saved data belongs to this address: never change it
    // fewer helper processes, a smaller cache, and full-speed timers if the page has to stay loaded
    const string BrowserArgs = "--in-process-gpu --renderer-process-limit=1 --disable-extensions --disk-cache-size=1048576 "
        + "--disable-background-timer-throttling --disable-background-networking --disable-component-update "
        + "--disable-features=SpareRendererForSitePerProcess,msSmartScreenProtection,Translate,OptimizationHints,MediaRouter";

    static readonly string AliveFile = Path.Combine(Program.DataDir, "alive.txt");

    readonly NotifyIcon tray = new NotifyIcon();
    readonly System.Windows.Forms.Timer unloadTimer = new System.Windows.Forms.Timer { Interval = 3000 };
    readonly System.Windows.Forms.Timer lightTicker = new System.Windows.Forms.Timer { Interval = 1000 };
    readonly RegisteredWaitHandle showWait;
    FormWindowState shownState = FormWindowState.Normal;
    WebView2 view;
    LightTimer light;     // set while the page is unloaded
    bool loading, ready;
    string bootState = ""; // open tab, subject and mode, handed to the page when it comes back
    int beats;

    public MainForm(EventWaitHandle show)
    {
        Text = AppName;
        Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath);
        BackColor = DarkMode() ? Color.FromArgb(10, 17, 40) : Color.FromArgb(244, 241, 233);
        AutoScaleDimensions = new SizeF(96, 96);
        AutoScaleMode = AutoScaleMode.Dpi;
        ClientSize = new Size(980, 840);
        MinimumSize = new Size(400, 500);
        StartPosition = FormStartPosition.CenterScreen;

        tray.Icon = Icon;
        tray.Text = AppName;
        tray.Visible = true;
        tray.MouseClick += (o, e) => ShowWindow();
        tray.BalloonTipClicked += (o, e) => ShowWindow();

        unloadTimer.Tick += async (o, e) => await TryUnload();
        lightTicker.Tick += (o, e) => LightTick();
        showWait = ThreadPool.RegisterWaitForSingleObject(show, (s, t) =>
        {
            try { BeginInvoke((Action)ShowWindow); } catch (InvalidOperationException) { }
        }, null, -1, false);
    }

    static bool DarkMode()
    {
        var v = Registry.GetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize", "AppsUseLightTheme", 1);
        return v is int && (int)v == 0;
    }

    protected override void OnLoad(EventArgs e)
    {
        base.OnLoad(e);
        var area = Screen.FromControl(this).WorkingArea;
        Size = new Size(Math.Min(Width, area.Width), Math.Min(Height, area.Height));
        Location = new Point(area.X + (area.Width - Width) / 2, area.Y + (area.Height - Height) / 2);
        LoadPage();
    }

    void ShowWindow()
    {
        if (WindowState == FormWindowState.Minimized) WindowState = shownState;
        Activate();
    }

    protected override void OnResize(EventArgs e)
    {
        base.OnResize(e);
        if (WindowState == FormWindowState.Minimized) { unloadTimer.Interval = 3000; unloadTimer.Start(); return; }
        shownState = WindowState;
        unloadTimer.Stop();
        if (light != null) LoadPage();
    }

    // ---------- page ----------
    async void LoadPage()
    {
        if (loading) return;
        loading = true;
        ready = false;
        try
        {
            string loader = Path.Combine(Program.DataDir, "bin");
            Directory.CreateDirectory(loader);
            string dll = Path.Combine(loader, "WebView2Loader.dll");
            var bytes = Program.ResourceBytes("WebView2Loader.dll");
            if (!File.Exists(dll) || new FileInfo(dll).Length != bytes.Length) File.WriteAllBytes(dll, bytes);
            if (light == null) CoreWebView2Environment.SetLoaderDllFolderPath(loader);

            var env = await CoreWebView2Environment.CreateAsync(null, Path.Combine(Program.DataDir, "data"),
                new CoreWebView2EnvironmentOptions(BrowserArgs));
            var v = new WebView2 { Dock = DockStyle.Fill, DefaultBackgroundColor = BackColor };
            view = v;
            Controls.Add(v);
            await v.EnsureCoreWebView2Async(env);

            var core = v.CoreWebView2;
            var set = core.Settings;
            set.AreDevToolsEnabled = false;
            set.AreBrowserAcceleratorKeysEnabled = false;
            set.IsStatusBarEnabled = false;
            set.IsGeneralAutofillEnabled = false;
            set.IsPasswordAutosaveEnabled = false;
            core.AddWebResourceRequestedFilter("*", CoreWebView2WebResourceContext.All);
            core.WebResourceRequested += (o, e) => Serve(env, e);
            core.DocumentTitleChanged += (o, e) => { if (light == null) Text = core.DocumentTitle; };
            core.WebMessageReceived += (o, e) => Notify(e.TryGetWebMessageAsString());
            core.ProcessFailed += (o, e) =>
            {
                if (e.ProcessFailedKind == CoreWebView2ProcessFailedKind.BrowserProcessExited
                    || e.ProcessFailedKind == CoreWebView2ProcessFailedKind.RenderProcessExited)
                    BeginInvoke((Action)(() => { if (view == v) { DropPage(); LoadPage(); } }));
            };
            core.NavigationCompleted += (o, e) => { ready = true; v.Focus(); };

            // hand the timer back: tell the page up to when this process kept counting
            if (light != null)
            {
                lightTicker.Stop();
                if (light.Running) SaveAlive();
                light = null;
            }
            core.Navigate(Origin + "index.html#alive=" + ReadAlive() + bootState);
        }
        catch (WebView2RuntimeNotFoundException)
        {
            MessageBox.Show("البرنامج محتاج Microsoft Edge WebView2 Runtime.\nهتتفتح صفحة التحميل دلوقتي.", AppName);
            Process.Start("https://go.microsoft.com/fwlink/p/?LinkId=2124703");
            Close();
        }
        catch (Exception ex)
        {
            if (IsDisposed || Disposing) return;
            MessageBox.Show(ex.Message, AppName);
            Close();
        }
        finally { loading = false; }
    }

    // Everything comes from inside the exe; nothing is requested from the internet.
    static void Serve(CoreWebView2Environment env, CoreWebView2WebResourceRequestedEventArgs e)
    {
        var uri = new Uri(e.Request.Uri);
        var body = e.Request.Uri.StartsWith(Origin) ? Program.Resource(uri.AbsolutePath.TrimStart('/')) : null;
        string type = uri.AbsolutePath.EndsWith(".woff2") ? "font/woff2" : "text/html; charset=utf-8";
        e.Response = body == null ? env.CreateWebResourceResponse(null, 404, "Not Found", "")
            : env.CreateWebResourceResponse(body, 200, "OK", "Content-Type: " + type);
    }

    void DropPage()
    {
        ready = false;
        var v = view;
        view = null;
        if (v == null) return;
        Controls.Remove(v);
        v.Dispose();
    }

    async Task TryUnload()
    {
        unloadTimer.Stop();
        if (light != null || WindowState != FormWindowState.Minimized) return;
        string snap = null;
        if (ready && !loading)
        {
            try { snap = (await view.CoreWebView2.ExecuteScriptAsync("window.appSnapshot()")).Trim('"'); }
            catch (Exception) { }
        }
        if (IsDisposed || WindowState != FormWindowState.Minimized) return;
        var p = (snap ?? "").Split('|');
        if (p.Length != 7) // still loading, or something half-typed would be lost: keep the page, look again later
        {
            unloadTimer.Interval = 15000;
            unloadTimer.Start();
            return;
        }
        light = new LightTimer(p);
        bootState = p[6];
        DropPage();
        if (light.Running) { SaveAlive(); beats = 0; lightTicker.Start(); }
        GC.Collect();
        GC.WaitForPendingFinalizers();
        SetProcessWorkingSetSize(Process.GetCurrentProcess().Handle, (IntPtr)(-1), (IntPtr)(-1));
    }

    [DllImport("kernel32.dll")]
    static extern bool SetProcessWorkingSetSize(IntPtr process, IntPtr min, IntPtr max);

    // ---------- while the page is unloaded ----------
    void LightTick()
    {
        if (light == null) return;
        string msg = light.Tick();
        Text = light.Display() + " • " + AppName;
        if (msg != null) Notify(msg);
        if (++beats % 60 == 0) SaveAlive(); // so a crash or shutdown loses a minute at most
    }

    static void SaveAlive()
    {
        try { File.WriteAllText(AliveFile, LightTimer.Now().ToString(CultureInfo.InvariantCulture)); }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }

    static long ReadAlive()
    {
        long v = 0;
        try { long.TryParse(File.ReadAllText(AliveFile), out v); }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
        return v;
    }

    void Notify(string msg)
    {
        ThreadPool.QueueUserWorkItem(s => { try { Console.Beep(520, 400); } catch (Exception) { SystemSounds.Asterisk.Play(); } });
        if (Form.ActiveForm == null) tray.ShowBalloonTip(5000, AppName, msg, ToolTipIcon.None); // the page shows its own toast
    }

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        if (light != null && light.Running) SaveAlive();
        tray.Visible = false;
        base.OnFormClosing(e);
    }

    protected override void OnFormClosed(FormClosedEventArgs e)
    {
        showWait.Unregister(null);
        unloadTimer.Stop();
        lightTicker.Stop();
        DropPage();
        tray.Dispose();
        base.OnFormClosed(e);
    }
}
