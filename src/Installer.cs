using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using System.Threading;
using Microsoft.Win32;

namespace Zipwell
{
    class InstallOptions
    {
        public bool HideOthers = true;
        public bool FullMenu = true;
        public bool ArchiveIcons = true;
        public bool CheckUpdates = true;
        public bool AutoExtract = true;
    }

    /// <summary>Installs for the current user only, and can put everything back as it was.</summary>
    static class Installer
    {
        // Windows knows the app by its original name, so anyone who has that version is upgraded in place.
        const string ProgId = "OneClickExtract.Archive";
        const string Verb = "OneClickExtract";
        const string Settings = @"Software\OneClickExtract";
        const string Options = Settings + @"\Options";
        const string Classes = @"Software\Classes\";
        const string UninstallKey = @"Software\Microsoft\Windows\CurrentVersion\Uninstall\OneClickExtract";
        const string ClassicMenu = Classes + @"CLSID\{86ca1aa0-34aa-4e8b-a509-50c905bae2a2}";
        const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
        const string Blocked = @"Software\Microsoft\Windows\CurrentVersion\Shell Extensions\Blocked";
        // Blocking a menu extension hides its items without touching the program it belongs to.
        static readonly string[] KnownMenus =
        {
            "{B8CDCB65-B1BF-4B42-9428-1DFDB7EE92AF}", // Windows' own Extract All, for zip files
            "{EE07CEF5-3441-4CFB-870A-4002C724783A}", // and for rar, 7z and the rest
            "{B41DB860-64E4-11D2-9906-E49FADC173CA}", "{B41DB860-8EE4-11D2-9906-E49FADC173CA}" // WinRAR, 64-bit and 32-bit
        };
        static readonly Regex OtherTool = new Regex("WinRAR|7-?Zip|NanaZip|Bandizip|PeaZip|WinZip", RegexOptions.IgnoreCase);
        // The file types other archive apps and Windows register. Files keep these until Zipwell is made the default app.
        static readonly string[] OtherTypes = new[] { "CompressedFolder", "ArchiveFolder", "WinRAR", "WinRAR.ZIP" }
            .Concat(new[] { "zip", "rar", "7z", "tar", "gz", "tgz", "bz2", "tbz", "tbz2", "xz", "txz" }.Select(e => "7-Zip." + e)).ToArray();
        static readonly string StartMenu = Environment.GetFolderPath(Environment.SpecialFolder.Programs);
        static readonly string Shortcut = Path.Combine(StartMenu, "Zipwell.lnk");
        static readonly string[] EngineFiles = { "7z.exe", "7z.dll", "7-Zip License.txt" };
        static readonly string[] Types = DownloadWatcher.Types;
        // Numbered parts can belong to other programs, so these get the menu item but not double-click.
        static readonly string[] MenuOnly = { ".001", ".002", ".003" };

        static readonly string Folder = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs", "OneClickExtract");
        static readonly string App = Path.Combine(Folder, "Zipwell.exe");

        public static string Engine { get { return Path.Combine(Path.GetDirectoryName(Self), "7z.exe"); } }
        public static bool RunningInstalled { get { return string.Equals(Self, App, StringComparison.OrdinalIgnoreCase); } }
        public static bool IsInstalled { get { return File.Exists(App); } }
        public static bool HasShortMenu { get { return Environment.OSVersion.Version.Build >= 22000; } } // Windows 11
        public static Version CurrentVersion
        {
            get { return Version.Parse(Assembly.GetExecutingAssembly().GetName().Version.ToString(2)); }
        }

        /// <summary>1.1 is shown as 1.01, and 1.10 as 1.10.</summary>
        public static string Show(Version version) { return version.Major + "." + version.Minor.ToString("00"); }

        /// <summary>The choices made last time, so an update doesn't turn anything back on.</summary>
        public static InstallOptions SavedOptions
        {
            get
            {
                return new InstallOptions
                {
                    HideOthers = Get(Options, "HideWinRar") != "0", // It only hid WinRAR at first.
                    FullMenu = Get(Options, "FullMenu") != "0",
                    ArchiveIcons = Get(Options, "ArchiveIcons") != "0",
                    CheckUpdates = Get(Options, "CheckUpdates") != "0",
                    // Unlike the rest, this stays off until someone has said yes to it.
                    AutoExtract = Get(Options, "AutoExtract") == "1"
                };
            }
        }

        /// <summary>False for people updating from a version that didn't have it yet.</summary>
        public static bool AskedAutoExtract { get { return Get(Options, "AutoExtract") != null; } }

        public static bool UpdatesOn { get { return SavedOptions.CheckUpdates; } }

        public static DateTime NextUpdateCheck
        {
            get
            {
                long ticks;
                if (!long.TryParse(Get(Settings, "NextUpdateCheck"), out ticks) || ticks < 0) return DateTime.MinValue;
                // A date far ahead means the PC's clock was wrong at some point.
                return ticks > DateTime.UtcNow.AddDays(8).Ticks ? DateTime.MinValue : new DateTime(ticks, DateTimeKind.Utc);
            }
            set { Set(Settings, "NextUpdateCheck", value.Ticks.ToString()); }
        }
        static string Self { get { return Assembly.GetExecutingAssembly().Location; } }

        public static void Install(InstallOptions options)
        {
            Directory.CreateDirectory(Folder);
            Background.Stop();
            try
            {
                // Copying the contents, not the file, leaves behind the "downloaded from the internet" tag.
                // With it, Windows could show a security warning on every single extraction.
                if (!RunningInstalled) WriteApp(File.ReadAllBytes(Self));
                foreach (string name in EngineFiles)
                    using (Stream from = Assembly.GetExecutingAssembly().GetManifestResourceStream(name))
                    using (Stream to = File.Create(Path.Combine(Folder, name)))
                        from.CopyTo(to);
            }
            catch (IOException e)
            {
                if (SavedOptions.AutoExtract) StartWatching();
                throw new ExtractException("Zipwell is busy. Let any extraction finish, then try again.\n\n" + e.Message);
            }
            CreateShortcut();
            RemoveOldName();
            Set(Options, "HideWinRar", options.HideOthers ? "1" : "0");
            Set(Options, "FullMenu", options.FullMenu ? "1" : "0");
            Set(Options, "ArchiveIcons", options.ArchiveIcons ? "1" : "0");
            Set(Options, "CheckUpdates", options.CheckUpdates ? "1" : "0");

            string open = "\"" + App + "\" \"%1\"";
            string icon = "\"" + App + "\",0";
            Set(Classes + ProgId, null, "Archive");
            Set(Classes + ProgId + @"\DefaultIcon", null, icon);
            Set(Classes + ProgId + @"\shell\open", "MultiSelectModel", "Player");
            Set(Classes + ProgId + @"\shell\open\command", null, open);

            // Lets Windows list the app under Settings > Default apps.
            Set(Settings + @"\Capabilities", "ApplicationName", "Zipwell");
            Set(Settings + @"\Capabilities", "ApplicationDescription", "Extracts archives with one click.");
            Set(@"Software\RegisteredApplications", "OneClickExtract", Settings + @"\Capabilities");

            foreach (string type in Types)
            {
                string before = Get(Classes + type, null);
                if (before != ProgId)
                {
                    Set(Settings + @"\Before", type, before ?? "");
                    Set(Classes + type, null, ProgId);
                }
                Set(Classes + type + @"\OpenWithProgids", ProgId, "");
                Set(Settings + @"\Capabilities\FileAssociations", type, ProgId);
                AddMenu(type, open, icon);
            }
            foreach (string type in MenuOnly) AddMenu(type, open, icon);

            SetArchiveIcons(options.ArchiveIcons, icon);
            SetFullMenu(options.FullMenu && HasShortMenu);
            SetOthersHidden(options.HideOthers);

            SetAutoExtract(options.AutoExtract);

            Set(UninstallKey, "DisplayName", "Zipwell");
            Set(UninstallKey, "DisplayVersion", Show(CurrentVersion));
            Set(UninstallKey, "DisplayIcon", App);
            Set(UninstallKey, "InstallLocation", Folder);
            Set(UninstallKey, "UninstallString", "\"" + App + "\" /uninstall");
            NotifyExplorer();
        }

        /// <summary>Starts with Windows from now on, or stops doing so.</summary>
        public static void SetAutoExtract(bool on)
        {
            Set(Options, "AutoExtract", on ? "1" : "0");
            if (on)
            {
                Set(RunKey, "OneClickExtract", "\"" + App + "\" /watch");
                StartWatching();
            }
            else
            {
                Unset(RunKey, "OneClickExtract");
                Background.Stop();
            }
        }

        static void StartWatching()
        {
            // Started through Windows, so it doesn't hold on to anything that belongs to setup.
            Process.Start(new ProcessStartInfo(App, "/watch") { UseShellExecute = true, WorkingDirectory = Folder });
        }

        /// <summary>Waits a little, because an update starts while the old version is still closing.</summary>
        static void WriteApp(byte[] data)
        {
            for (int tries = 0; ; tries++)
            {
                try { File.WriteAllBytes(App, data); return; }
                catch (IOException) { if (tries == 20) throw; }
                Thread.Sleep(500);
            }
        }

        public static void Uninstall()
        {
            SetAutoExtract(false);
            foreach (string type in Types)
            {
                if (Get(Classes + type, null) == ProgId)
                {
                    string before = Get(Settings + @"\Before", type);
                    using (RegistryKey key = Registry.CurrentUser.OpenSubKey(Classes + type, true))
                        if (string.IsNullOrEmpty(before)) key.DeleteValue("", false);
                        else key.SetValue("", before);
                }
                using (RegistryKey key = Registry.CurrentUser.OpenSubKey(Classes + type + @"\OpenWithProgids", true))
                    if (key != null) key.DeleteValue(ProgId, false);
                RemoveMenu(type);
            }
            foreach (string type in MenuOnly) RemoveMenu(type);
            SetArchiveIcons(false, null);
            SetFullMenu(false);
            SetOthersHidden(false);
            File.Delete(Shortcut);
            using (RegistryKey key = Registry.CurrentUser.OpenSubKey(@"Software\RegisteredApplications", true))
                if (key != null) key.DeleteValue("OneClickExtract", false);
            Delete(Classes + ProgId);
            Delete(Settings);
            Delete(UninstallKey);
            NotifyExplorer();

            foreach (string name in EngineFiles) File.Delete(Path.Combine(Folder, name));
            // A program can't delete itself while running, so a short command does it just after exit.
            Process.Start(new ProcessStartInfo("cmd.exe",
                "/d /c ping -n 4 127.0.0.1 >nul & del \"" + App + "\" & rmdir \"" + Folder + "\"")
            { UseShellExecute = false, CreateNoWindow = true, WorkingDirectory = Path.GetTempPath() });
        }

        /// <summary>Only ever undoes what this app turned on itself.</summary>
        static void SetFullMenu(bool on)
        {
            bool ours = Get(Settings, "ClassicMenuAdded") == "1";
            if (on && Get(ClassicMenu + @"\InprocServer32", null) == null)
            {
                Set(ClassicMenu + @"\InprocServer32", null, "");
                Set(Settings, "ClassicMenuAdded", "1");
            }
            else if (!on && ours)
            {
                Delete(ClassicMenu);
                Unset(Settings, "ClassicMenuAdded");
            }
        }

        static void SetArchiveIcons(bool on, string icon)
        {
            const string saved = Settings + @"\BeforeIcons";
            // The extension's own icon is what shows while a type has no default app chosen yet.
            foreach (string type in OtherTypes.Concat(Types))
            {
                string key = Classes + type;
                string before = Get(saved, type);
                if (on)
                {
                    using (RegistryKey known = Registry.ClassesRoot.OpenSubKey(type)) if (known == null) continue;
                    if (before == null) Set(saved, type, Get(key + @"\DefaultIcon", null) ?? "");
                    Set(key + @"\DefaultIcon", null, icon);
                }
                else if (before != null)
                {
                    if (before != "") Set(key + @"\DefaultIcon", null, before);
                    else
                    {
                        Delete(key + @"\DefaultIcon");
                        bool empty;
                        using (RegistryKey k = Registry.CurrentUser.OpenSubKey(key)) empty = k != null && k.SubKeyCount == 0 && k.ValueCount == 0;
                        if (empty) Delete(key);
                    }
                    Unset(saved, type);
                }
            }
        }

        static void SetOthersHidden(bool on)
        {
            const string flag = "Hidden ";
            if (on)
            {
                foreach (string id in KnownMenus.Concat(FindOtherMenus()).Distinct(StringComparer.OrdinalIgnoreCase))
                    if (Get(Blocked, id) == null)
                    {
                        Set(Blocked, id, "Hidden by Zipwell");
                        Set(Settings, flag + id, "1");
                    }
                return;
            }
            string[] ours;
            using (RegistryKey k = Registry.CurrentUser.OpenSubKey(Settings))
                ours = k == null ? new string[0] : k.GetValueNames().Where(n => n.StartsWith(flag)).ToArray();
            foreach (string name in ours)
            {
                Unset(Blocked, name.Substring(flag.Length));
                Unset(Settings, name);
            }
        }

        /// <summary>The menu extensions of other archive apps on this PC, whichever way they were added.</summary>
        static List<string> FindOtherMenus()
        {
            var found = new List<string>();
            Guid id;
            foreach (string type in new[] { "*", "AllFileSystemObjects", "Directory", "Folder" }.Concat(OtherTypes).Concat(Types))
                using (RegistryKey handlers = Registry.ClassesRoot.OpenSubKey(type + @"\shellex\ContextMenuHandlers"))
                {
                    if (handlers == null) continue;
                    foreach (string name in handlers.GetSubKeyNames().Where(n => OtherTool.IsMatch(n)))
                        using (RegistryKey handler = handlers.OpenSubKey(name))
                            if (Guid.TryParse(handler.GetValue(null) as string, out id)) found.Add(id.ToString("B").ToUpperInvariant());
                }
            // Apps made for the Windows 11 menu are listed here instead.
            using (RegistryKey packages = Registry.ClassesRoot.OpenSubKey(@"PackagedCom\Package"))
                if (packages != null)
                    foreach (string name in packages.GetSubKeyNames().Where(n => OtherTool.IsMatch(n)))
                        using (RegistryKey classes = packages.OpenSubKey(name + @"\Class"))
                            if (classes != null)
                                foreach (string c in classes.GetSubKeyNames())
                                    if (Guid.TryParse(c, out id)) found.Add(id.ToString("B").ToUpperInvariant());
            return found;
        }

        /// <summary>Clears up after versions called Extract.</summary>
        static void RemoveOldName()
        {
            try
            {
                File.Delete(Path.Combine(StartMenu, "Extract.lnk"));
                File.Delete(Path.Combine(Folder, "Extract.exe"));
            }
            catch (IOException) { } // Still extracting something. It does no harm where it is.
            catch (UnauthorizedAccessException) { }
        }

        static void CreateShortcut()
        {
            dynamic shell = Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell"));
            dynamic link = shell.CreateShortcut(Shortcut);
            link.TargetPath = App;
            link.Description = "Extract an archive";
            link.Save();
        }

        /// <summary>Explorer reads its menu settings only when it starts. Windows normally brings it straight back.</summary>
        public static void RestartExplorer()
        {
            int session = Process.GetCurrentProcess().SessionId;
            foreach (Process p in Process.GetProcessesByName("explorer"))
                using (p)
                    if (p.SessionId == session)
                        try { p.Kill(); p.WaitForExit(5000); }
                        catch (InvalidOperationException) { }
                        catch (System.ComponentModel.Win32Exception) { }
            for (int i = 0; i < 20; i++)
            {
                Thread.Sleep(250);
                if (Process.GetProcessesByName("explorer").Any(p => p.SessionId == session)) return;
            }
            Process.Start(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "explorer.exe"));
        }

        static void AddMenu(string type, string command, string icon)
        {
            string key = MenuKey(type);
            Set(key, "MUIVerb", "Extract");
            Set(key, "Icon", icon);
            // With no position set, it sits just below Open, where WinRAR's items go. Version 1.1 pinned it to the top.
            Unset(key, "Position");
            Set(key, "MultiSelectModel", "Player");
            Set(key + @"\command", null, command);
        }

        static void RemoveMenu(string type) { Delete(MenuKey(type)); }

        static string MenuKey(string type) { return Classes + @"SystemFileAssociations\" + type + @"\shell\" + Verb; }

        static void Set(string key, string name, string value)
        {
            using (RegistryKey k = Registry.CurrentUser.CreateSubKey(key)) k.SetValue(name, value);
        }

        static string Get(string key, string name)
        {
            using (RegistryKey k = Registry.CurrentUser.OpenSubKey(key)) return k == null ? null : k.GetValue(name) as string;
        }

        static void Unset(string key, string name)
        {
            using (RegistryKey k = Registry.CurrentUser.OpenSubKey(key, true)) if (k != null) k.DeleteValue(name, false);
        }

        static void Delete(string key) { Registry.CurrentUser.DeleteSubKeyTree(key, false); }

        static void NotifyExplorer() { SHChangeNotify(0x08000000, 0, IntPtr.Zero, IntPtr.Zero); }

        [DllImport("shell32.dll")]
        static extern void SHChangeNotify(int eventId, int flags, IntPtr item1, IntPtr item2);
    }
}
