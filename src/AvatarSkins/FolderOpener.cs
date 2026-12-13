using System;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;

namespace AvatarSkins
{
    /// <summary>
    /// Opens a folder in the file manager. Windows: Application.OpenURL(file:///…).
    /// Under Wine/Proton: winebrowser.exe with the Unix path, which hands it to xdg-open on the host
    /// (system file manager instead of the Wine explorer). If that fails, OpenURL as before.
    /// The way taken is logged ("Open folder: …").
    /// </summary>
    internal static class FolderOpener
    {
        [DllImport("kernel32.dll", CharSet = CharSet.Ansi)]
        private static extern IntPtr GetModuleHandleA(string name);

        [DllImport("kernel32.dll", CharSet = CharSet.Ansi)]
        private static extern IntPtr GetProcAddress(IntPtr module, string name);

        [DllImport("ntdll.dll", CallingConvention = CallingConvention.Cdecl)]
        private static extern IntPtr wine_get_version();

        private static string _fallback; // set by the worker thread, opened on the main thread in Tick
        private static bool? _wine;

        internal static bool UnderWine
        {
            get
            {
                if (_wine == null)
                {
                    try
                    {
                        IntPtr ntdll = GetModuleHandleA("ntdll.dll");
                        _wine = ntdll != IntPtr.Zero && GetProcAddress(ntdll, "wine_get_version") != IntPtr.Zero;
                    }
                    catch { _wine = false; }
                }
                return _wine.Value;
            }
        }

        private static string WineVersion()
        {
            try { return Marshal.PtrToStringAnsi(wine_get_version()); } catch { return "?"; }
        }

        internal static void Open(string dir)
        {
            string url = FolderLink.Url(dir);
            string unix = UnderWine ? FolderLink.WineUnixPath(dir) : null;
            if (unix == null)
            {
                Plugin.Log.LogInfo(UnderWine
                    ? $"Open folder: Wine, but no Z: path, OpenURL {url}"
                    : $"Open folder: OpenURL {url}");
                UnityEngine.Application.OpenURL(url);
                return;
            }
            string hostUrl = FolderLink.Url(unix);
            Plugin.Log.LogInfo($"Open folder: Wine {WineVersion()}, winebrowser {hostUrl}");
            // winebrowser waits for xdg-open: run it off the main thread
            new Thread(() =>
            {
                string error = null;
                try
                {
                    var psi = new ProcessStartInfo("winebrowser.exe", "\"" + hostUrl + "\"") { UseShellExecute = false, CreateNoWindow = true };
                    using (var p = Process.Start(psi))
                    {
                        if (p == null)
                            error = "not started";
                        else if (!p.WaitForExit(15000))
                            error = null; // still running: xdg-open has it, no fallback
                        else if (p.ExitCode != 0)
                            error = "exit code " + p.ExitCode;
                    }
                }
                catch (Exception e) { error = e.Message; }
                if (error != null)
                {
                    Plugin.Log.LogWarning($"Open folder: winebrowser failed ({error}), falling back to OpenURL {url}");
                    _fallback = url;
                }
                else
                    Plugin.Log.LogInfo("Open folder: winebrowser done");
            }) { IsBackground = true, Name = "AvatarSkins.OpenFolder" }.Start();
        }

        /// <summary>Main thread: opens the fallback URL if winebrowser failed.</summary>
        internal static void Tick()
        {
            string url = Interlocked.Exchange(ref _fallback, null);
            if (url != null)
                UnityEngine.Application.OpenURL(url);
        }
    }
}
