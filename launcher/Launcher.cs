using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.IO.Compression;
using System.Net;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security.Cryptography.X509Certificates;
using System.ServiceProcess;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows.Forms;

[assembly: AssemblyTitle("Commercial Vantage 安裝啟動器")]
[assembly: AssemblyDescription("Downloads the official Lenovo package and runs Install -Vantage.")]
[assembly: AssemblyVersion("1.3.0.0")]
[assembly: AssemblyFileVersion("1.3.0.0")]
[assembly: System.Runtime.Versioning.TargetFramework(".NETFramework,Version=v4.6.2")]

internal static class Program
{
    [STAThread]
    private static int Main(string[] args)
    {
        AppContext.SetSwitch("Switch.System.IO.UseLegacyPathHandling", false);
        AppContext.SetSwitch("Switch.System.IO.BlockLongPaths", false);
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);
        try
        {
            if (args.Length == 2 && args[0] == "--self-test")
                return LauncherChecks.Run(args[1]);
            if (args.Length == 2 && args[0] == "--check")
            {
                string root = PackageManager.DownloadsFolder();
                string package = Path.Combine(root, PackageManager.TestPackageName);
                PackageManager.ValidatePackage(package);
                File.WriteAllText(args[1], "PASS: package files and trusted Lenovo signature verified.\r\n" + package + "\r\nCommand: VantageInstaller.exe Install -Vantage\r\nInstallation was NOT started.");
                return 0;
            }
            if (args.Length == 2 && args[0] == "--preview")
            {
                using (LauncherForm form = new LauncherForm(true))
                using (Bitmap bitmap = new Bitmap(form.Width, form.Height))
                {
                    form.Show();
                    Application.DoEvents();
                    form.DrawToBitmap(bitmap, new Rectangle(Point.Empty, bitmap.Size));
                    bitmap.Save(args[1]);
                }
                return 0;
            }
            using (Mutex mutex = new Mutex(false, @"Local\CommercialVantageLauncher20260624"))
            {
                bool held;
                try { held = mutex.WaitOne(0); } catch (AbandonedMutexException) { held = true; }
                if (!held) { MessageBox.Show("安裝啟動器已在執行中。", "Commercial Vantage"); return 1; }
                try { Application.Run(new LauncherForm(false)); }
                finally { mutex.ReleaseMutex(); }
            }
            return 0;
        }
        catch (Exception ex)
        {
            if (args.Length == 2) File.WriteAllText(args[1], ex.ToString());
            else MessageBox.Show(ex.Message, "無法啟動 Commercial Vantage 安裝", MessageBoxButtons.OK, MessageBoxIcon.Error);
            return 1;
        }
    }
}

internal sealed class Update
{
    public string Message;
    public int Percent;
    public Update(string message, int percent) { Message = message; Percent = percent; }
}

internal sealed class LauncherForm : Form
{
    private readonly Label state = new Label();
    private readonly ProgressBar progress = new ProgressBar();
    private readonly TextBox history = new TextBox();
    private readonly Button action = new Button();
    private readonly CancellationTokenSource cancellation = new CancellationTokenSource();
    private bool busy, installing, closeAfterCancel;
    private string logPath;
    private string lastMessage;

    public LauncherForm(bool preview)
    {
        Text = "Commercial Vantage 安裝啟動器";
        Font = new Font("Microsoft JhengHei UI", 10F);
        ClientSize = new Size(660, 455);
        FormBorderStyle = FormBorderStyle.FixedSingle;
        MaximizeBox = false;
        StartPosition = FormStartPosition.CenterScreen;
        BackColor = Color.FromArgb(246, 248, 251);
        AutoScaleMode = AutoScaleMode.Dpi;
        Label title = new Label { Text = "Commercial Vantage", Location = new Point(28, 24), AutoSize = true, Font = new Font(Font.FontFamily, 23F, FontStyle.Bold), ForeColor = Color.FromArgb(155, 24, 38) };
        Label subtitle = new Label { Text = "下載官方套件  →  解壓縮  →  安裝", Location = new Point(30, 76), AutoSize = true, ForeColor = Color.FromArgb(65, 78, 98) };
        state.SetBounds(30, 124, 598, 28);
        state.Text = "正在準備安裝…";
        progress.SetBounds(30, 164, 598, 18);
        progress.Style = ProgressBarStyle.Marquee;
        history.SetBounds(30, 202, 598, 158);
        history.Multiline = true;
        history.ReadOnly = true;
        history.ScrollBars = ScrollBars.Vertical;
        history.BackColor = Color.White;
        Label note = new Label { Text = "安裝需要系統管理員權限；完成後請依結果提示操作。", Location = new Point(30, 380), Size = new Size(448, 50), ForeColor = Color.FromArgb(82, 96, 117), Font = new Font(Font.FontFamily, 9F) };
        action.Text = "取消";
        action.SetBounds(520, 386, 108, 35);
        action.Click += delegate { if (busy) cancellation.Cancel(); else Close(); };
        Controls.AddRange(new Control[] { title, subtitle, state, progress, history, note, action });
        FormClosing += delegate(object sender, FormClosingEventArgs e)
        {
            if (!busy) return;
            e.Cancel = true;
            if (installing) { MessageBox.Show(this, "安裝程式正在執行，請等待結果。", Text); return; }
            closeAfterCancel = true;
            cancellation.Cancel();
        };
        if (preview)
        {
            state.Text = "正在下載 Lenovo 官方套件…";
            progress.Style = ProgressBarStyle.Continuous;
            progress.Value = 42;
            history.Text = "安裝來源：download.lenovo.com\r\n完整套件不存在，準備下載 ZIP。\r\n下載進度：42%\r\n下載後將檢查套件及 Lenovo 安裝程式簽章。";
        }
        else Shown += async delegate { await RunAsync(); };
    }

    private void Display(Update update)
    {
        state.Text = update.Message;
        if (update.Percent < 0) progress.Style = ProgressBarStyle.Marquee;
        else { progress.Style = ProgressBarStyle.Continuous; progress.Value = Math.Max(0, Math.Min(100, update.Percent)); }
        if (lastMessage == update.Message) return;
        lastMessage = update.Message;
        string line = DateTime.Now.ToString("HH:mm:ss") + "  " + update.Message + Environment.NewLine;
        history.AppendText(line);
        if (logPath != null) { try { File.AppendAllText(logPath, line); } catch (IOException) { } }
    }

    private async Task RunAsync()
    {
        busy = true;
        try
        {
            string downloads = PackageManager.DownloadsFolder();
            Directory.CreateDirectory(downloads);
            logPath = Path.Combine(downloads, "CommercialVantage-" + DateTime.Now.ToString("yyyyMMdd-HHmmss") + ".log");
            IProgress<Update> updates = new Progress<Update>(Display);
            Display(new Update("正在查詢 Lenovo 官方版本…", -1));
            PackageSource source = await Task.Run(() => PackageSource.Discover(cancellation.Token));
            Display(new Update("選用套件：" + source.Name, -1));
            string package = await Task.Run(() => PackageManager.PrepareAsync(downloads, source, updates, cancellation.Token));
            cancellation.Token.ThrowIfCancellationRequested();
            installing = true;
            action.Enabled = false;
            Display(new Update("請在 Windows 權限提示選擇「是」。", -1));
            ProcessStartInfo info = new ProcessStartInfo(Path.Combine(package, "VantageInstaller.exe"), "Install -Vantage");
            info.WorkingDirectory = package;
            info.UseShellExecute = true;
            info.Verb = "runas";
            int code;
            using (Process process = Process.Start(info))
            {
                if (process == null) throw new IOException("無法啟動 Lenovo 安裝程式。");
                Display(new Update("正在安裝 Commercial Vantage、Vantage Service 與 Add-ins…", -1));
                await Task.Run(() => process.WaitForExit());
                code = process.ExitCode;
            }
            if (code == 0)
            {
                Display(new Update("安裝完成，正在等待 Lenovo 背景安裝及服務初始化…", -1));
                try { await CommercialVantageApp.WaitForInstallationAsync(updates); }
                catch (System.TimeoutException ex)
                {
                    Display(new Update(ex.Message, 100));
                    return;
                }
                Display(new Update("Lenovo 服務已穩定執行，正在開啟 Commercial Vantage…", 100));
                try
                {
                    await CommercialVantageApp.OpenAsync();
                    Display(new Update("已開啟 Commercial Vantage。", 100));
                }
                catch (COMException ex)
                {
                    Display(new Update("安裝完成。請從「開始」開啟 Commercial Vantage。", 100));
                    history.AppendText("App 啟動代碼：0x" + ex.ErrorCode.ToString("X8") + Environment.NewLine);
                }
            }
            else if (code == 3010 || code == 1641) Display(new Update("安裝完成。請重新啟動 Windows 後開啟 App。", 100));
            else throw new IOException("Lenovo 安裝程式回傳代碼 " + code + "。請查看安裝視窗及記錄。");
        }
        catch (OperationCanceledException) { Display(new Update("已取消準備作業，未啟動安裝。", 0)); }
        catch (Win32Exception ex)
        {
            Display(new Update(ex.NativeErrorCode == 1223 ? "管理員權限要求已取消，未啟動安裝。" : "安裝失敗：" + ex.Message, 0));
        }
        catch (Exception ex) { Display(new Update("作業失敗：" + ex.Message, 0)); }
        finally
        {
            busy = false;
            installing = false;
            action.Enabled = true;
            action.Text = "關閉";
            if (logPath != null) history.AppendText(Environment.NewLine + "記錄檔：" + logPath);
            if (closeAfterCancel) Close();
        }
    }

}

internal sealed class PackageSource
{
    public const string PageUrl = "https://support.lenovo.com/us/en/solutions/hf003321";
    private const string PcSupportPageUrl = "https://pcsupport.lenovo.com/us/en/solutions/hf003321";
    private const string PackagePath = "/pccbbs/thinkvantage_en/metroapps/Vantage/";
    private const string FilePattern = @"(?<name>LenovoCommercialVantage_(?<version>\d+\.\d+\.\d+\.\d+)\.(?<build>\d{14}))\.zip";
    public Uri Url { get; private set; }
    public string Name { get; private set; }
    private Version Version { get; set; }
    private string Build { get; set; }

    public static bool TryParse(string address, out PackageSource source)
    {
        source = null;
        Uri uri;
        if (!Uri.TryCreate(address, UriKind.Absolute, out uri) || uri.Scheme != Uri.UriSchemeHttps ||
            uri.IdnHost != "download.lenovo.com" || uri.Port != 443 || uri.UserInfo.Length != 0 ||
            uri.Query.Length != 0 || uri.Fragment.Length != 0) return false;
        Match match = Regex.Match(uri.AbsolutePath, "^" + PackagePath + FilePattern + "$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        Version version;
        if (!match.Success || !Version.TryParse(match.Groups["version"].Value, out version)) return false;
        source = new PackageSource { Url = uri, Name = match.Groups["name"].Value, Version = version, Build = match.Groups["build"].Value };
        return true;
    }

    internal static PackageSource FindLatest(string html)
    {
        string decoded = WebUtility.HtmlDecode(html).Replace(@"\/", "/");
        string pattern = @"https://download\.lenovo\.com" + PackagePath + FilePattern + @"(?=[\s'""<>\\]|$)";
        PackageSource latest = null;
        foreach (Match match in Regex.Matches(decoded, pattern, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant))
        {
            PackageSource candidate;
            if (!TryParse(match.Value, out candidate)) continue;
            if (latest == null || candidate.Version > latest.Version ||
                (candidate.Version == latest.Version && String.CompareOrdinal(candidate.Build, latest.Build) > 0)) latest = candidate;
        }
        if (latest == null) throw new InvalidDataException("官方頁面未提供可讀取的套件連結。");
        return latest;
    }

    public static PackageSource Discover(CancellationToken token)
    {
        ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
        try { return ReadArticle(new Uri(PageUrl), token); }
        catch (Exception ex)
        {
            token.ThrowIfCancellationRequested();
            if (!IsLookupFailure(ex)) throw;
        }

        // Lenovo PC Support serves the same HF003321 article and its referenced content.
        try { return ReadArticle(new Uri(PcSupportPageUrl), token); }
        catch (Exception ex)
        {
            token.ThrowIfCancellationRequested();
            if (!IsLookupFailure(ex)) throw;
            throw new IOException("無法從 Lenovo 確認最新套件。請稍後重試。" + Environment.NewLine + ex.Message, ex);
        }
    }

    private static bool IsLookupFailure(Exception ex)
    {
        return ex is WebException || ex is IOException || ex is InvalidDataException;
    }

    private static PackageSource ReadArticle(Uri article, CancellationToken token)
    {
        string html = ReadText(article, token);
        // The article changes this filename when Lenovo publishes a new revision.
        Match feed = Regex.Match(html, @"\bsrc\s*=\s*['""](?<path>/us/en/api/v4/contents/cdn/hf003321_\d+\.js)['""]", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        return FindLatest(feed.Success ? ReadText(new Uri(article, feed.Groups["path"].Value), token) : html);
    }

    private static string ReadText(Uri address, CancellationToken token)
    {
        HttpWebRequest request = (HttpWebRequest)WebRequest.Create(address);
        request.AllowAutoRedirect = false;
        request.Timeout = 15000;
        request.ReadWriteTimeout = 15000;
        request.AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate;
        request.CachePolicy = new System.Net.Cache.RequestCachePolicy(System.Net.Cache.RequestCacheLevel.Reload);
        request.UserAgent = "CommercialVantageLauncher/1.2";
        if (request.Proxy != null) request.Proxy.Credentials = CredentialCache.DefaultNetworkCredentials;
        using (token.Register(request.Abort))
        using (HttpWebResponse response = (HttpWebResponse)request.GetResponse())
        {
            if (response.StatusCode != HttpStatusCode.OK) throw new IOException("官方頁面回傳 HTTP " + (int)response.StatusCode + "。");
            using (StreamReader reader = new StreamReader(response.GetResponseStream()))
            {
                var html = new System.Text.StringBuilder();
                var buffer = new char[8192];
                int read;
                while ((read = reader.Read(buffer, 0, buffer.Length)) > 0)
                {
                    token.ThrowIfCancellationRequested();
                    html.Append(buffer, 0, read);
                    if (html.Length > 8 * 1024 * 1024) throw new InvalidDataException("官方頁面超出可讀取的大小。");
                }
                return html.ToString();
            }
        }
    }
}

internal static class CommercialVantageApp
{
    private const string AppId = "E046963F.LenovoSettingsforEnterprise_k1h2ywk1493x8!App";

    public static async Task WaitForInstallationAsync(IProgress<Update> progress)
    {
        var elapsed = Stopwatch.StartNew();
        var stable = new Stopwatch();
        int session = Process.GetCurrentProcess().SessionId;
        while (elapsed.Elapsed < TimeSpan.FromMinutes(3))
        {
            bool helperRunning = false;
            foreach (Process helper in Process.GetProcessesByName("Lenovo.Vantage.InstallerHelper"))
            {
                using (helper)
                {
                    try { if (helper.SessionId == session && !helper.HasExited) helperRunning = true; }
                    catch (InvalidOperationException) { }
                }
            }
            bool serviceRunning = false;
            using (var service = new ServiceController("VantageService"))
            {
                try { serviceRunning = service.Status == ServiceControllerStatus.Running; }
                catch (InvalidOperationException) { } // Service registration can lag behind installer exit.
            }
            if (helperRunning || !serviceRunning) stable.Reset();
            else if (!stable.IsRunning) stable.Start();
            if (stable.Elapsed >= TimeSpan.FromSeconds(10)) return;
            progress.Report(new Update(helperRunning ? "正在等待 Lenovo 背景安裝完成…" : "正在等待 Vantage Service 初始化…", -1));
            await Task.Delay(1000);
        }
        throw new System.TimeoutException("安裝程式已結束，Lenovo 背景元件仍未就緒。請稍後從「開始」開啟 Vantage，並查看記錄檔。");
    }

    [ComImport, Guid("2E941141-7F97-4756-BA1D-9DECDE894A3D"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IApplicationActivationManager
    {
        [PreserveSig]
        int ActivateApplication([MarshalAs(UnmanagedType.LPWStr)] string appUserModelId,
            [MarshalAs(UnmanagedType.LPWStr)] string arguments, uint options, out uint processId);
    }

    public static async Task OpenAsync()
    {
        Type type = Type.GetTypeFromCLSID(new Guid("45BA127D-10A8-46EA-8AB7-56EA9078943C"), true);
        var manager = (IApplicationActivationManager)Activator.CreateInstance(type);
        try
        {
            for (int attempt = 0; ; attempt++)
            {
                uint processId;
                int result = manager.ActivateApplication(AppId, null, 2, out processId);
                if (result >= 0) return;
                if (attempt == 7) throw new COMException("無法開啟 Commercial Vantage。", result);
                await Task.Delay(2000);
            }
        }
        finally { Marshal.ReleaseComObject(manager); }
    }
}

internal static class PackageManager
{
    internal const string TestPackageName = "LenovoCommercialVantage_20.2606.24.0.20260917014203";

    [DllImport("shell32.dll")]
    private static extern int SHGetKnownFolderPath([MarshalAs(UnmanagedType.LPStruct)] Guid id, uint flags, IntPtr token, out IntPtr path);

    public static string DownloadsFolder()
    {
        IntPtr pointer;
        int result = SHGetKnownFolderPath(new Guid("374DE290-123F-4565-9164-39C4925E467B"), 0, IntPtr.Zero, out pointer);
        if (result != 0) Marshal.ThrowExceptionForHR(result);
        try { return Path.GetFullPath(Marshal.PtrToStringUni(pointer)); }
        finally { Marshal.FreeCoTaskMem(pointer); }
    }

    public static string Inside(string root, string relative)
    {
        string prefix = Path.GetFullPath(root).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
        string result = Path.GetFullPath(Path.Combine(prefix, relative.Replace('/', Path.DirectorySeparatorChar)));
        if (!result.StartsWith(prefix, StringComparison.OrdinalIgnoreCase) || relative.IndexOf(':') >= 0)
            throw new InvalidDataException("套件包含超出目標資料夾的路徑。");
        return result;
    }

    public static void ValidatePackage(string root)
    {
        if (!Directory.Exists(root)) throw new DirectoryNotFoundException("找不到完整安裝套件。");
        string installer = Inside(root, "VantageInstaller.exe");
        foreach (string file in new[] { "VantageInstaller.exe", "config.json", "Lenovo.CertificateValidation.Native.dll" })
            if (!File.Exists(Inside(root, file))) throw new InvalidDataException("安裝套件缺少 " + file);
        object parsed = new JavaScriptSerializer().DeserializeObject(File.ReadAllText(Inside(root, "config.json")));
        Dictionary<string, object> config = parsed as Dictionary<string, object>;
        if (config == null) throw new InvalidDataException("無效的安裝設定檔。");
        foreach (string key in new[] { "bundle", "license", "suhelper" })
        {
            if (!config.ContainsKey(key) || !File.Exists(Inside(root, Convert.ToString(config[key]))))
                throw new InvalidDataException("安裝套件缺少 " + key);
        }
        foreach (string key in new[] { "addins", "system_data" })
        {
            if (!config.ContainsKey(key) || !Directory.Exists(Inside(root, Convert.ToString(config[key]))))
                throw new InvalidDataException("安裝套件缺少 " + key);
        }
        object value;
        object[] dependencies = config.TryGetValue("dependencies", out value) ? value as object[] : null;
        if (dependencies == null || dependencies.Length == 0) throw new InvalidDataException("安裝套件缺少相依套件清單。");
        foreach (object dependency in dependencies)
            if (!File.Exists(Inside(root, Convert.ToString(dependency)))) throw new InvalidDataException("安裝套件缺少相依套件。");
        Signature.VerifyLenovo(installer);
    }

    public static async Task<string> PrepareAsync(string downloads, PackageSource source, IProgress<Update> progress, CancellationToken token)
    {
        string packageName = source.Name;
        string target = Inside(downloads, packageName);
        progress.Report(new Update("正在檢查「下載」資料夾內的套件…", -1));
        try { ValidatePackage(target); progress.Report(new Update("已找到完整套件，Lenovo 安裝程式簽章有效。", 100)); return target; }
        catch (Exception ex)
        {
            if (!(ex is IOException || ex is InvalidDataException || ex is System.Security.Cryptography.CryptographicException || ex is InvalidOperationException || ex is ArgumentException)) throw;
            progress.Report(new Update("需要準備完整官方套件。", -1));
        }
        token.ThrowIfCancellationRequested();
        string zip = Inside(downloads, packageName + ".zip");
        bool cached = false;
        if (File.Exists(zip))
        {
            try { using (ZipArchive archive = ZipFile.OpenRead(zip)) { cached = archive.GetEntry("VantageInstaller.exe") != null; } }
            catch (InvalidDataException) { }
        }
        if (!cached)
        {
            string partial = Inside(downloads, packageName + "." + Guid.NewGuid().ToString("N") + ".partial");
            try
            {
                await DownloadAsync(source.Url, partial, progress, token);
                using (ZipArchive archive = ZipFile.OpenRead(partial))
                    if (archive.GetEntry("VantageInstaller.exe") == null) throw new InvalidDataException("下載的 ZIP 缺少 Lenovo 安裝程式。");
                if (File.Exists(zip)) File.Move(zip, Inside(downloads, packageName + ".previous-" + Guid.NewGuid().ToString("N") + ".zip"));
                File.Move(partial, zip);
            }
            finally { if (File.Exists(partial)) File.Delete(partial); }
        }
        else progress.Report(new Update("使用已下載的 ZIP，無需重複下載。", 100));
        const string stagePrefix = ".cv-";
        string stage = Inside(downloads, stagePrefix + Guid.NewGuid().ToString("N").Substring(0, 16));
        Directory.CreateDirectory(stage);
        bool installed = false;
        try
        {
            Extract(zip, stage, progress, token);
            progress.Report(new Update("正在檢查套件檔案與 Lenovo 安裝程式簽章…", -1));
            ValidatePackage(stage);
            token.ThrowIfCancellationRequested();
            // Both move targets are canonical children of the user's Downloads folder.
            if (Directory.Exists(target))
            {
                string backup = Inside(downloads, packageName + ".backup-" + Guid.NewGuid().ToString("N"));
                Directory.Move(target, backup);
                progress.Report(new Update("原有不完整套件已保留為備份資料夾。", -1));
                try { Directory.Move(stage, target); }
                catch { Directory.Move(backup, target); throw; }
            }
            else Directory.Move(stage, target);
            installed = true;
            progress.Report(new Update("套件已就緒，Lenovo 安裝程式簽章有效。", 100));
            return target;
        }
        finally
        {
            // Delete only the unique staging directory created by this operation.
            string expectedStage = Inside(downloads, Path.GetFileName(stage));
            if (!installed && stage == expectedStage && Path.GetFileName(stage).StartsWith(stagePrefix, StringComparison.Ordinal) && Directory.Exists(stage))
                Directory.Delete(stage, true);
        }
    }

    private static async Task DownloadAsync(Uri url, string destination, IProgress<Update> progress, CancellationToken token)
    {
        const string message = "正在下載 Lenovo 官方套件…";
        const long maximumZipBytes = 4L * 1024 * 1024 * 1024;
        progress.Report(new Update(message, -1));
        ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
        HttpWebRequest request = (HttpWebRequest)WebRequest.Create(url);
        request.AllowAutoRedirect = false;
        request.Timeout = 30000;
        request.ReadWriteTimeout = 60000;
        request.UserAgent = "CommercialVantageLauncher/1.0";
        if (request.Proxy != null) request.Proxy.Credentials = CredentialCache.DefaultNetworkCredentials;
        using (token.Register(request.Abort))
        {
            try
            {
                using (HttpWebResponse response = (HttpWebResponse)await request.GetResponseAsync())
                {
                    if (response.StatusCode != HttpStatusCode.OK) throw new IOException("下載伺服器未回傳 ZIP（HTTP " + (int)response.StatusCode + "）。");
                    long length = response.ContentLength;
                    if (length == 0 || length > maximumZipBytes) throw new InvalidDataException("下載回應大小不符合套件格式。");
                    using (Stream source = response.GetResponseStream())
                    using (FileStream output = new FileStream(destination, FileMode.CreateNew, FileAccess.Write, FileShare.None, 131072, true))
                    {
                        byte[] buffer = new byte[131072];
                        long written = 0;
                        int previous = -1, count;
                        while ((count = await source.ReadAsync(buffer, 0, buffer.Length, token)) > 0)
                        {
                            await output.WriteAsync(buffer, 0, count, token);
                            written += count;
                            if (written > maximumZipBytes || (length > 0 && written > length)) throw new InvalidDataException("下載檔案大小超出預期。");
                            int percent = length > 0 ? (int)(written * 100 / length) : -1;
                            if (percent != previous) { progress.Report(new Update(message, percent)); previous = percent; }
                        }
                        if (written == 0 || (length > 0 && written != length)) throw new InvalidDataException("下載未完成，請確認網路後重新執行。");
                    }
                }
            }
            catch (WebException) { token.ThrowIfCancellationRequested(); throw; }
        }
    }

    internal static void Extract(string zip, string destination, IProgress<Update> progress, CancellationToken token)
    {
        progress.Report(new Update("正在解壓縮官方套件…", 0));
        using (ZipArchive archive = ZipFile.OpenRead(zip))
        {
            long size = 0;
            foreach (ZipArchiveEntry entry in archive.Entries) size = checked(size + entry.Length);
            if (size > 4L * 1024 * 1024 * 1024) throw new InvalidDataException("解壓縮後的套件大小不合理。");
            long copied = 0;
            byte[] buffer = new byte[131072];
            foreach (ZipArchiveEntry entry in archive.Entries)
            {
                token.ThrowIfCancellationRequested();
                string path = Inside(destination, entry.FullName);
                if (String.IsNullOrEmpty(entry.Name)) { Directory.CreateDirectory(path); continue; }
                Directory.CreateDirectory(Path.GetDirectoryName(path));
                using (Stream source = entry.Open())
                using (FileStream output = new FileStream(path, FileMode.CreateNew))
                {
                    int count;
                    while ((count = source.Read(buffer, 0, buffer.Length)) > 0)
                    { token.ThrowIfCancellationRequested(); output.Write(buffer, 0, count); copied += count; }
                }
                progress.Report(new Update("正在解壓縮官方套件…", size == 0 ? 100 : (int)(copied * 100 / size)));
            }
        }
    }
}

internal static class Signature
{
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct FileInfo { public uint Size; [MarshalAs(UnmanagedType.LPWStr)] public string Path; public IntPtr Handle, Subject; }
    [StructLayout(LayoutKind.Sequential)]
    private struct TrustData
    {
        public uint Size; public IntPtr Callback, Sip; public uint Ui, Revocation, Choice;
        public IntPtr File; public uint Action; public IntPtr State, Url; public uint Flags, Context; public IntPtr Settings;
    }
    [DllImport("wintrust.dll", ExactSpelling = true)]
    private static extern uint WinVerifyTrust(IntPtr window, ref Guid action, ref TrustData data);

    public static void VerifyLenovo(string path)
    {
        FileInfo file = new FileInfo { Size = (uint)Marshal.SizeOf(typeof(FileInfo)), Path = path };
        IntPtr memory = Marshal.AllocHGlobal(Marshal.SizeOf(typeof(FileInfo)));
        Marshal.StructureToPtr(file, memory, false);
        Guid action = new Guid("00AAC56B-CD44-11D0-8CC2-00C04FC295EE");
        TrustData data = new TrustData { Size = (uint)Marshal.SizeOf(typeof(TrustData)), Ui = 2, Choice = 1, File = memory, Action = 1 };
        try
        {
            uint result = WinVerifyTrust(new IntPtr(-1), ref action, ref data);
            if (result != 0) throw new InvalidDataException("Lenovo 安裝程式數位簽章驗證失敗（0x" + result.ToString("X8") + "）。");
            using (X509Certificate2 certificate = new X509Certificate2(X509Certificate.CreateFromSignedFile(path)))
            {
                if (!String.Equals(certificate.GetNameInfo(X509NameType.SimpleName, false), "Lenovo", StringComparison.OrdinalIgnoreCase))
                    throw new InvalidDataException("安裝程式的簽章發行者不是 Lenovo。");
            }
        }
        finally
        {
            data.Action = 2;
            WinVerifyTrust(new IntPtr(-1), ref action, ref data);
            Marshal.DestroyStructure(memory, typeof(FileInfo));
            Marshal.FreeHGlobal(memory);
        }
    }
}

internal static class LauncherChecks
{
    public static int Run(string reportPath)
    {
        string root = Path.Combine(Path.GetDirectoryName(Path.GetFullPath(reportPath)), "launcher-test-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        List<string> results = new List<string>();
        try
        {
            string output = Path.Combine(root, "中文 space");
            Directory.CreateDirectory(output);
            string zip = Path.Combine(root, "valid.zip");
            using (ZipArchive archive = ZipFile.Open(zip, ZipArchiveMode.Create))
            using (StreamWriter writer = new StreamWriter(archive.CreateEntry("folder/中文.txt").Open())) writer.Write("round trip");
            PackageManager.Extract(zip, output, new Progress<Update>(), CancellationToken.None);
            if (File.ReadAllText(Path.Combine(output, "folder", "中文.txt")) != "round trip") throw new Exception("Unicode extraction failed");
            results.Add("PASS: ZIP extraction with spaces and Unicode paths.");
            string malicious = Path.Combine(root, "traversal.zip");
            using (ZipArchive archive = ZipFile.Open(malicious, ZipArchiveMode.Create)) archive.CreateEntry("../escaped.txt");
            bool rejected = false;
            try { PackageManager.Extract(malicious, output, new Progress<Update>(), CancellationToken.None); }
            catch (InvalidDataException) { rejected = true; }
            if (!rejected || File.Exists(Path.Combine(root, "escaped.txt"))) throw new Exception("ZIP traversal was not rejected");
            results.Add("PASS: ZIP traversal rejected before writing outside destination.");
            using (CancellationTokenSource cancelled = new CancellationTokenSource())
            {
                cancelled.Cancel(); rejected = false;
                try { PackageManager.Extract(zip, output, new Progress<Update>(), cancelled.Token); }
                catch (OperationCanceledException) { rejected = true; }
                if (!rejected) throw new Exception("Cancellation failed");
            }
            results.Add("PASS: Cancelled extraction writes no further files.");
            rejected = false;
            try { Signature.VerifyLenovo(Assembly.GetExecutingAssembly().Location); }
            catch (InvalidDataException) { rejected = true; }
            if (!rejected) throw new Exception("Unsigned executable was accepted");
            results.Add("PASS: Unsigned installer rejected.");
            rejected = false;
            try { PackageManager.ValidatePackage(output); } catch (InvalidDataException) { rejected = true; }
            if (!rejected) throw new Exception("Incomplete package was accepted");
            results.Add("PASS: Incomplete package rejected.");
            const string prefix = "https://download.lenovo.com/pccbbs/thinkvantage_en/metroapps/Vantage/LenovoCommercialVantage_";
            string oldUrl = prefix + "20.9.1.0.20260917014203.zip";
            string newestUrl = prefix + "20.10.1.0.20261110000000.zip";
            string html = "<a href=\"" + newestUrl + "\">new</a><a href=\"" + oldUrl + "\">old</a>";
            if (PackageSource.FindLatest(html).Url.AbsoluteUri != newestUrl) throw new Exception("Newest official package was not selected");
            PackageSource candidate;
            if (PackageSource.TryParse(newestUrl.Replace("download.lenovo.com", "download.lenovo.com.example.test"), out candidate)) throw new Exception("Non-Lenovo source accepted");
            rejected = false;
            try { PackageSource.FindLatest("<html>Access Denied</html>"); } catch (InvalidDataException) { rejected = true; }
            if (!rejected) throw new Exception("Unavailable page selected a package");
            results.Add("PASS: Latest numeric version selected; foreign URL and unavailable official page rejected.");
            string officialZip = Path.Combine(PackageManager.DownloadsFolder(), PackageManager.TestPackageName + ".zip");
            if (File.Exists(officialZip))
            {
                string officialOutput = Path.Combine(root, "official-package");
                Directory.CreateDirectory(officialOutput);
                PackageManager.Extract(officialZip, officialOutput, new Progress<Update>(), CancellationToken.None);
                PackageManager.ValidatePackage(officialOutput);
                results.Add("PASS: Full official 626 MB ZIP extracted; package files and trusted Lenovo signature verified.");
            }
            File.WriteAllLines(reportPath, results);
            return 0;
        }
        finally
        {
            string parent = Path.GetFullPath(Path.GetDirectoryName(reportPath)).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
            if (Path.GetFullPath(root).StartsWith(parent, StringComparison.OrdinalIgnoreCase) && Path.GetFileName(root).StartsWith("launcher-test-", StringComparison.Ordinal))
                Directory.Delete(root, true);
        }
    }
}
