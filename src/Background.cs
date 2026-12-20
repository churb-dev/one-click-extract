using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading;
using Microsoft.VisualBasic.FileIO;

namespace Zipwell
{
    /// <summary>The part that keeps running, only when someone chose to have downloads extracted automatically.</summary>
    static class Background
    {
        const string Running = "OneClickExtractWatch";
        const string StopSignal = "OneClickExtractWatchStop";

        public static void Run()
        {
            if (!Installer.SavedOptions.AutoExtract) return;
            bool first;
            using (var mutex = new Mutex(true, Running, out first))
            {
                if (!first) return;
                var waiting = new ConcurrentQueue<string>();
                using (var stop = new EventWaitHandle(false, EventResetMode.AutoReset, StopSignal))
                using (new DownloadWatcher(Folders.Downloads, waiting.Enqueue))
                    while (!stop.WaitOne(1000))
                    {
                        string path;
                        // A window opening now would throw someone out of their game or film.
                        while (!waiting.IsEmpty && !FullScreen && waiting.TryDequeue(out path))
                            if (File.Exists(path)) Process.Start(Assembly.GetExecutingAssembly().Location, "/auto \"" + path + "\"");
                    }
                mutex.ReleaseMutex();
            }
        }

        /// <summary>Must be stopped before updating, because Windows won't replace a running program.</summary>
        public static void Stop()
        {
            EventWaitHandle stop;
            if (!EventWaitHandle.TryOpenExisting(StopSignal, out stop)) return;
            using (stop)
            using (var mutex = new Mutex(false, Running))
            {
                stop.Set();
                try { if (mutex.WaitOne(10000)) mutex.ReleaseMutex(); }
                catch (AbandonedMutexException) { mutex.ReleaseMutex(); }
            }
        }

        /// <summary>Windows' own test for when not to show notifications: full-screen apps, games and presentations.</summary>
        static bool FullScreen
        {
            get
            {
                int state;
                return SHQueryUserNotificationState(out state) == 0 && state >= 2 && state <= 4;
            }
        }

        [DllImport("shell32.dll")]
        static extern int SHQueryUserNotificationState(out int state);
    }

    /// <summary>Finds installers left over from earlier versions. Updating already replaces the app itself.</summary>
    static class OldInstallers
    {
        public static List<string> Find()
        {
            var found = new List<string>();
            foreach (string folder in new[] { Folders.Downloads, Folders.Desktop }.Distinct())
            {
                try { found.AddRange(Directory.GetFiles(folder, "*Setup*.exe").Where(IsOld)); }
                catch (IOException) { }
                catch (UnauthorizedAccessException) { }
            }
            return found;
        }

        // Goes by what's written inside the file, so another program with a similar name is never touched.
        static bool IsOld(string file)
        {
            if (string.Equals(file, Assembly.GetExecutingAssembly().Location, StringComparison.OrdinalIgnoreCase)) return false;
            FileVersionInfo info = FileVersionInfo.GetVersionInfo(file);
            // Zipwell was called One-click Extract before 1.01, with version numbers of its own.
            return info.ProductName == "One-click Extract" || (info.ProductName == "Zipwell" &&
                new Version(info.FileMajorPart, info.FileMinorPart) < Installer.CurrentVersion);
        }

        public static string Describe(List<string> files)
        {
            return files.Count == 1 ? "Delete the old installer (" + Path.GetFileName(files[0]) + ")" : "Delete " + files.Count + " old installers";
        }

        /// <summary>Goes to the Recycle Bin, so it can be undone.</summary>
        public static void Delete(List<string> files)
        {
            foreach (string file in files)
                try { FileSystem.DeleteFile(file, UIOption.OnlyErrorDialogs, RecycleOption.SendToRecycleBin, UICancelOption.DoNothing); }
                catch (IOException) { } // Open or already gone. Leftovers do no harm.
                catch (UnauthorizedAccessException) { }
        }
    }

    static class Folders
    {
#if TEST
        public static string Downloads { get { return Environment.GetEnvironmentVariable("OCE_TEST_DOWNLOADS"); } }
        public static string Desktop { get { return Downloads; } }
#else
        public static string Desktop { get { return Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory); } }

        public static string Downloads
        {
            get
            {
                string path;
                var id = new Guid("374DE290-123F-4565-9164-39C4925E467B");
                return SHGetKnownFolderPath(ref id, 0, IntPtr.Zero, out path) == 0 ? path
                    : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads");
            }
        }

        [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
        static extern int SHGetKnownFolderPath(ref Guid id, uint flags, IntPtr token, out string path);
#endif
    }
}
