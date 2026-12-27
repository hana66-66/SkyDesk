using System;
using System.Drawing;
using System.Windows.Forms;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Threading.Tasks;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;

[assembly: AssemblyTitle("坎公资源库")]
[assembly: AssemblyDescription("crystal203 的坎公资源库桌面浏览窗口")]
[assembly: AssemblyProduct("坎公资源库 · 桌面客户端")]
[assembly: AssemblyVersion("1.0.0.0")]
[assembly: AssemblyFileVersion("1.0.0.0")]

namespace SkyDesk.Library
{
    internal static class Program
    {
        internal const string Home = "https://crystal203.github.io/gtlibrary/";
        internal static bool IsLibrary(string raw)
        {
            Uri u;
            return Uri.TryCreate(raw, UriKind.Absolute, out u) && u.Scheme == "https" && u.IsDefaultPort &&
                u.UserInfo == "" && u.Host == "crystal203.github.io" &&
                u.AbsolutePath.StartsWith("/gtlibrary/", StringComparison.Ordinal);
        }
        internal static void External(string address)
        {
            Uri target;
            if (!Uri.TryCreate(address, UriKind.Absolute, out target) ||
                (target.Scheme != "https" && target.Scheme != "http") || target.UserInfo != "") return;
            try { Process.Start(new ProcessStartInfo(target.AbsoluteUri) { UseShellExecute = true }); }
            catch { MessageBox.Show("请在浏览器中打开以下网址。\r\n" + target.AbsoluteUri,
                "坎公资源库", MessageBoxButtons.OK, MessageBoxIcon.Information); }
        }
        [STAThread]
        public static int Main(string[] args)
        {
            string start = args.Length == 1 && IsLibrary(args[0]) ? args[0] : Home;
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            try { return ShowClient(start); }
            catch (Exception ex)
            {
                Debug.WriteLine(ex);
#if VERIFY
                Console.WriteLine(ex);
#else
                if (MessageBox.Show("客户端暂时无法启动。请确认程序和附带的 DLL 文件放在同一文件夹。\r\n\r\n要改用浏览器打开资源库吗？",
                    "坎公资源库", MessageBoxButtons.YesNo, MessageBoxIcon.Information) == DialogResult.Yes)
                    External(start);
#endif
                return 1;
            }
        }
        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
        static int ShowClient(string start)
        {
            using(var host = new LibraryWindow(start))
            {
                Application.Run(host);
                return host.Result;
            }
        }
    }

    internal sealed class LibraryWindow : Form
    {
        internal int Result = 0;
        readonly ToolStrip strip = new ToolStrip();
        readonly ToolStripButton back, next, refresh, home, external;
        readonly ToolStripLabel state = new ToolStripLabel();
        readonly Panel body = new Panel();
        readonly Panel failure = new Panel();
        readonly Label problem = new Label();
        readonly Timer timeout = new Timer { Interval = 40000 };
        readonly int scale;
        string address;
        WebView2 view;
        CoreWebView2 core;
        bool rebuilding, loading;
        ulong latestId;
        public LibraryWindow(string initial)
        {
            address = initial;
            Text = "坎公资源库";
            Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath);
            AutoScaleMode = AutoScaleMode.None;
            using(var gr = CreateGraphics()) scale = (int)gr.DpiX;
            Font = new Font("Microsoft YaHei UI", 9f);
            BackColor = Color.FromArgb(244, 247, 252);
            StartPosition = FormStartPosition.CenterScreen;
            Rectangle area = Screen.FromControl(this).WorkingArea;
            Size = new Size(Math.Min(area.Width, U(1340)), Math.Min(area.Height, U(864)));
            MinimumSize = new Size(Math.Min(U(700),area.Width),Math.Min(U(440),area.Height));
            strip.Dock = DockStyle.Top;
            strip.GripStyle = ToolStripGripStyle.Hidden;
            strip.AutoSize = false;
            strip.Padding = new Padding(U(10),0,U(10),0);
            strip.BackColor = Color.White;
            strip.RenderMode = ToolStripRenderMode.System;
            strip.Height = U(39);
            strip.Font = Font;
            back = Tool("返回", "返回  Alt + ←", delegate { if(core!=null && core.CanGoBack)core.GoBack(); });
            next = Tool("前进", "前进  Alt + →", delegate { if(core!=null && core.CanGoForward)core.GoForward(); });
            refresh = Tool("刷新", "重新加载当前页面  F5", delegate { Reload(); });
            home = Tool("首页", "返回资源库首页", delegate { Navigate(Program.Home); });
            back.Enabled = next.Enabled = false;
            strip.Items.Add(new ToolStripSeparator());
            state.Margin = new Padding(U(14),0,0,0);
            state.Text = "正在连接资源库…";
            state.ForeColor = Color.FromArgb(91,107,138);
            strip.Items.Add(state);
            external = Tool("在浏览器中打开  ↗", "使用默认浏览器查看当前页面", delegate { Program.External(address); });
            external.Alignment = ToolStripItemAlignment.Right;
            external.ForeColor = Color.FromArgb(43,79,172);
            body.Dock=DockStyle.Fill;
            Controls.Add(body);
            Controls.Add(strip);
            SetupError();
            timeout.Tick += delegate {
                timeout.Stop();
                if(!loading)return;
                Fail("连接等待时间过长。请检查网络后重试。");
            };
            Shown += delegate { OpenClient(); };
            FormClosing += delegate { timeout.Stop(); };
            FormClosed += delegate { timeout.Dispose(); };
#if VERIFY
            Result = 3;
            ShowInTaskbar = false;
            Opacity = 0;
            if (!Program.IsLibrary(Program.Home + "#view=spine&resource=princess&name=princess&folder=character") ||
                Program.IsLibrary("https://crystal203.github.io.other.com/gtlibrary/") ||
                Program.IsLibrary("file:///C:/") || Program.IsLibrary("https://crystal203.github.io/other"))
                throw new InvalidOperationException("URL test failed");
            var deadline = new Timer { Interval = 55000 };
            deadline.Tick += delegate { deadline.Stop(); Console.WriteLine("Timed out"); Close(); };
            deadline.Start();
#endif
        }
#if VERIFY
        protected override bool ShowWithoutActivation { get { return true; } }
#endif
        int U(int px) { return (px * scale + 48) / 96; }
        ToolStripButton Tool(string label,string tooltip,EventHandler action)
        {
            var item=new ToolStripButton(label) { AutoToolTip=false, ToolTipText=tooltip, DisplayStyle=ToolStripItemDisplayStyle.Text,
              Padding=new Padding(U(8),0,U(8),0), Margin=new Padding(0,U(4),U(2),U(4)),
              ForeColor=Color.FromArgb(44,58,89), AccessibleName=label };
            item.Click+=action;
            strip.Items.Add(item);
            return item;
        }
        void SetupError()
        {
            failure.Size=new Size(U(492),U(208));
            failure.Visible=false;
            failure.BackColor=Color.White;
            var heading = new Label { Text="暂时无法打开资源库", Font=new Font(Font.FontFamily,14f,FontStyle.Bold),
                ForeColor=Color.FromArgb(33,45,75), TextAlign=ContentAlignment.MiddleCenter };
            heading.SetBounds(0,U(24),failure.Width,U(38));
            problem.TextAlign=ContentAlignment.MiddleCenter;
            problem.ForeColor=Color.FromArgb(76,91,119);
            problem.SetBounds(U(20),U(65),failure.Width-U(40),U(50));
            var retry=new Button { Text="重新连接", FlatStyle=FlatStyle.Flat, ForeColor=Color.White, BackColor=Color.FromArgb(47,83,181) };
            retry.FlatAppearance.BorderSize=0;
            retry.SetBounds(U(98),U(133),U(130),U(39));
            retry.Click+=delegate { Reload(); };
            var browser=new Button { Text="在浏览器中打开", FlatStyle=FlatStyle.Flat, ForeColor=Color.FromArgb(47,83,181) };
            browser.SetBounds(U(243),U(133),U(151),U(39));
            browser.Click+=delegate { Program.External(address); };
            failure.Controls.AddRange(new Control[] { heading, problem, retry, browser });
            body.Controls.Add(failure);
            body.Resize+=delegate { failure.Location=new Point((body.Width-failure.Width)/2,(body.Height-failure.Height)/2); };
        }
        void Pending()
        {
            loading=true;
            failure.Hide();
            if(view!=null) view.Visible=true;
            state.Text="正在连接资源库…";
            timeout.Stop();
            timeout.Start();
        }
        void Fail(string message)
        {
            if(IsDisposed || Disposing)return;
            timeout.Stop();
            loading=false;
            if(view!=null)view.Hide();
            state.Text="连接中断";
            problem.Text=message;
            failure.Show();
            failure.BringToFront();
#if VERIFY
            Console.WriteLine("FAIL " + message);
            BeginInvoke(new Action(Close));
#endif
        }
        void Reload()
        {
            if(rebuilding) return;
            if(core==null){OpenClient();return;}
            Pending();
            try { core.Reload(); }
            catch { OpenClient(); }
        }
        void Navigate(string url)
        {
            if(!Program.IsLibrary(url))return;
            address=url;
            if(core==null){ OpenClient(); return; }
            try { core.Navigate(url); }
            catch { OpenClient(); }
        }
        async void OpenClient()
        {
            if(rebuilding)return;
            rebuilding=true;
            core=null;
            back.Enabled=next.Enabled=false;
            try
            {
                if(view!=null){view.Dispose();view=null;}
                Pending();
                string folder=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                    "SkyDesk","GTLibrary","WebView2");
#if VERIFY
                folder=Path.Combine(Environment.CurrentDirectory,"profile-test");
#endif
                var browser = new WebView2 { Dock=DockStyle.Fill, DefaultBackgroundColor=BackColor,
                    AllowExternalDrop=false };
                view=browser;
                body.Controls.Add(view);
                var env=await CoreWebView2Environment.CreateAsync(null,folder,null);
                if(IsDisposed || Disposing)return;
                await browser.EnsureCoreWebView2Async(env);
                if(IsDisposed || Disposing)return;
                var engine=browser.CoreWebView2;
                core=engine;
                engine.Settings.AreHostObjectsAllowed=false;
                engine.Settings.IsWebMessageEnabled=false;
                engine.Settings.IsBuiltInErrorPageEnabled=false;
                engine.Settings.IsPasswordAutosaveEnabled=false;
                engine.Settings.IsGeneralAutofillEnabled=false;
                engine.Settings.IsStatusBarEnabled=false;
                engine.HistoryChanged += delegate {
                    if(engine!=core)return;
                    back.Enabled=engine.CanGoBack;next.Enabled=engine.CanGoForward;
                };
                engine.SourceChanged += delegate {
                    if(engine==core && Program.IsLibrary(engine.Source))address=engine.Source;
                };
                engine.NavigationStarting += delegate(object sender, CoreWebView2NavigationStartingEventArgs ev) {
                    if(!Program.IsLibrary(ev.Uri))
                    {
                        ev.Cancel=true;
                        if(ev.IsUserInitiated)Program.External(ev.Uri);
                        return;
                    }
                    if(engine!=core)return;
                    latestId=ev.NavigationId;
                    address=ev.Uri;
                    Pending();
                };
                engine.NewWindowRequested += delegate(object sender, CoreWebView2NewWindowRequestedEventArgs ev) {
                    ev.Handled=true;
                    if(ev.IsUserInitiated)Program.External(ev.Uri);
                };
                engine.NavigationCompleted += delegate(object sender, CoreWebView2NavigationCompletedEventArgs ev) {
                    if(engine!=core || latestId!=ev.NavigationId || IsDisposed)return;
                    timeout.Stop();
                    loading=false;
                    if(!ev.IsSuccess || ev.HttpStatusCode>=400)
                    {
                        if(ev.WebErrorStatus==CoreWebView2WebErrorStatus.OperationCanceled)return;
                        Fail(ev.HttpStatusCode>=400
                            ? "网站暂时不可用（HTTP " + ev.HttpStatusCode + "）。请稍后重试。"
                            : "请检查网络连接。你也可以通过默认浏览器访问原站。");
                        return;
                    }
                    failure.Hide();view.Show();
                    state.Text="crystal203.github.io";
#if VERIFY
                    Console.WriteLine("WebView2 " + env.BrowserVersionString + " / HTTP " + ev.HttpStatusCode +
                        " / " + engine.DocumentTitle + " / " + engine.Source);
                    if (!Program.IsLibrary(engine.Source) || !engine.DocumentTitle.Contains("坎公资源库"))
                    {
                        Fail("Unexpected page");return;
                    }
                    using (var surface=new Bitmap(strip.Width,strip.Height))
                    {
                        strip.DrawToBitmap(surface,new Rectangle(0,0,surface.Width,surface.Height));
                        surface.Save("toolbar-test.png",System.Drawing.Imaging.ImageFormat.Png);
                    }
                    if(Result!=2)
                    {
                        Result=2;
                        BeginInvoke(new Action(Reload));return;
                    }
                    Result=0;BeginInvoke(new Action(Close));
#endif
                };
                engine.ProcessFailed+=delegate(object sender, CoreWebView2ProcessFailedEventArgs ev) {
                    if(engine!=core)return;
                    if(ev.ProcessFailedKind==CoreWebView2ProcessFailedKind.BrowserProcessExited ||
                       ev.ProcessFailedKind==CoreWebView2ProcessFailedKind.RenderProcessExited)
                    {
                        core=null;
                        Fail("网页显示组件已关闭。重新连接即可恢复。");
                    }
                };
                engine.Navigate(address);
            }
            catch(Exception ex)
            {
                core=null;
                if(IsDisposed || Disposing)return;
#if VERIFY
                Console.WriteLine(ex);
#endif
                Fail(ex is WebView2RuntimeNotFoundException
                    ? "未检测到 Microsoft Edge WebView2 运行时。请使用浏览器访问原站。"
                    : "网页显示组件无法启动。请确认 WebView2 已安装并且本地缓存可写。");
            }
            finally { rebuilding=false; }
        }
    }
}
