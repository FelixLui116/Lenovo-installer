using System;
using System.IO;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows.Forms;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;

internal static class BrowserDependencies
{
    public static void Initialize()
    {
        AppDomain.CurrentDomain.AssemblyResolve += delegate(object sender, ResolveEventArgs args)
        {
            string name = new AssemblyName(args.Name).Name;
            if (name != "Microsoft.Web.WebView2.Core" && name != "Microsoft.Web.WebView2.WinForms") return null;
            return Assembly.Load(ReadResource(name + ".dll"));
        };
    }

    internal static byte[] ReadResource(string name)
    {
        using (Stream stream = Assembly.GetExecutingAssembly().GetManifestResourceStream(name))
        {
            if (stream == null) throw new IOException("Missing browser component: " + name);
            using (var memory = new MemoryStream()) { stream.CopyTo(memory); return memory.ToArray(); }
        }
    }

    internal static string LoaderFolder()
    {
        string architecture = IntPtr.Size == 8 ? "x64" : "x86";
        string directory = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "CommercialVantageLauncher", "BrowserSDK-1.0.4370.26", architecture);
        Directory.CreateDirectory(directory);
        string target = Path.Combine(directory, "WebView2Loader.dll");
        if (!File.Exists(target))
        {
            string temporary = Path.Combine(directory, Guid.NewGuid().ToString("N") + ".tmp");
            try
            {
                File.WriteAllBytes(temporary, ReadResource("WebView2Loader." + architecture + ".dll"));
                try { File.Move(temporary, target); }
                catch (IOException) { if (!File.Exists(target)) throw; }
            }
            finally { if (File.Exists(temporary)) File.Delete(temporary); }
        }
        return directory;
    }
}

internal static class BrowserReader
{
    // Called on the UI thread so WebView2 uses its required STA message loop.
    public static async Task<PackageSource> ReadAsync(Form owner, CancellationToken token)
    {
        CoreWebView2Environment.SetLoaderDllFolderPath(BrowserDependencies.LoaderFolder());
        string profile = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "CommercialVantageLauncher", "BrowserProfile");
        using (var view = new WebView2 { Width = 1, Height = 1, TabStop = false })
        {
            owner.Controls.Add(view);
            view.SendToBack();
            try
            {
                var environment = await CoreWebView2Environment.CreateAsync(null, profile);
                token.ThrowIfCancellationRequested();
                await view.EnsureCoreWebView2Async(environment);
                view.CoreWebView2.NewWindowRequested += delegate(object sender, CoreWebView2NewWindowRequestedEventArgs e) { e.Handled = true; };
                view.CoreWebView2.DownloadStarting += delegate(object sender, CoreWebView2DownloadStartingEventArgs e) { e.Cancel = true; };
                view.CoreWebView2.PermissionRequested += delegate(object sender, CoreWebView2PermissionRequestedEventArgs e) { e.State = CoreWebView2PermissionState.Deny; };
                view.CoreWebView2.Settings.AreDefaultScriptDialogsEnabled = false;
                await view.CoreWebView2.CallDevToolsProtocolMethodAsync("Network.enable", "{}");
                await view.CoreWebView2.CallDevToolsProtocolMethodAsync("Network.setCacheDisabled", "{\"cacheDisabled\":true}");
                view.CoreWebView2.Navigate(PackageSource.PageUrl);
                for (int attempt = 0; attempt < 60; attempt++)
                {
                    await Task.Delay(1000, token);
                    Uri current;
                    if (!Uri.TryCreate(view.CoreWebView2.Source, UriKind.Absolute, out current) || current.Scheme != "https" || current.Host != "support.lenovo.com" || !current.AbsolutePath.Equals("/us/en/solutions/hf003321", StringComparison.OrdinalIgnoreCase)) continue;
                    string json = await view.ExecuteScriptAsync("Array.from(document.links).map(a => a.href).filter(h => h.startsWith('https://download.lenovo.com/') && h.includes('LenovoCommercialVantage_') && h.endsWith('.zip'))");
                    string[] links = new JavaScriptSerializer().Deserialize<string[]>(json);
                    if (links == null || links.Length == 0) continue;
                    if (await view.ExecuteScriptAsync("document.readyState") != "\"complete\"") continue;
                    return PackageSource.FindLatest(String.Join("\n", links));
                }
                throw new IOException("Lenovo's page did not provide a readable package link. Please try again later.");
            }
            finally { owner.Controls.Remove(view); }
        }
    }
}

internal sealed class ResolutionCheck : Form
{
    public ResolutionCheck(string report)
    {
        ShowInTaskbar = false;
        Opacity = 0;
        Shown += async delegate
        {
            try { File.WriteAllText(report, (await BrowserReader.ReadAsync(this, CancellationToken.None)).Url.AbsoluteUri); }
            catch (Exception ex) { File.WriteAllText(report, ex.ToString()); }
            finally { Close(); }
        };
    }
}
