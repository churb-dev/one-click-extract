using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using System.Threading;
using Microsoft.Win32.SafeHandles;

namespace OneClickExtract
{
    /// <summary>Watches one folder and reports each archive once, when it has finished downloading.</summary>
    public class DownloadWatcher : IDisposable
    {
        public static readonly string[] Types = { ".zip", ".rar", ".7z", ".tar", ".gz", ".tgz", ".bz2", ".tbz", ".tbz2", ".xz", ".txz" };
        static readonly Regex Part = new Regex(@"\.part\d+\.rar$", RegexOptions.IgnoreCase);

        const int SteadyChecks = 2; // Unchanged for this many checks means the download is done.
        const int MarkChecks = 10;  // Browsers add the "from the internet" mark a moment after the file appears.
        const int EmptyChecks = 60; // Firefox reserves the name with an empty file, then renames the real one over it.

        class Pending
        {
            public long Size = -1;
            public int Steady, Empty;
        }

        readonly string folder;
        readonly Action<string> ready;
        readonly Dictionary<string, Pending> files = new Dictionary<string, Pending>(StringComparer.OrdinalIgnoreCase);
        readonly Timer timer;
        readonly int interval;
        FileSystemWatcher watcher;
        bool disposed;

        public DownloadWatcher(string folder, Action<string> ready, int interval = 1000)
        {
            this.folder = folder;
            this.ready = ready;
            this.interval = interval;
            Watch();
            timer = new Timer(state => Check());
            timer.Change(interval, Timeout.Infinite);
        }

        /// <summary>Parts of a split archive are left alone, because the rest may still be downloading.</summary>
        public static bool IsArchive(string path)
        {
            return Types.Contains(Path.GetExtension(path), StringComparer.OrdinalIgnoreCase) && !Part.IsMatch(path);
        }

        void Watch()
        {
            FileSystemWatcher next = null;
            try
            {
                next = new FileSystemWatcher(folder) { NotifyFilter = NotifyFilters.FileName, InternalBufferSize = 65536 };
                next.Created += (s, e) => Add(e.FullPath);
                // Browsers download under a temporary name and rename at the end.
                // Going from one archive name to another is just someone renaming their file.
                next.Renamed += (s, e) => { if (e.OldFullPath == null || !IsArchive(e.OldFullPath)) Add(e.FullPath); };
                next.Error += (s, e) => { lock (files) Drop(); };
                next.EnableRaisingEvents = true;
                watcher = next;
            }
            catch (Exception e)
            {
                // The folder is missing, perhaps on a drive that's unplugged. Check() keeps trying.
                if (next != null) next.Dispose();
                if (!(e is ArgumentException || e is IOException || e is UnauthorizedAccessException)) throw;
            }
        }

        void Drop()
        {
            if (watcher != null) watcher.Dispose();
            watcher = null;
        }

        void Add(string path)
        {
            if (IsArchive(path)) lock (files) files[path] = new Pending();
        }

        void Check()
        {
            var done = new List<string>();
            lock (files)
            {
                if (disposed) return;
                if (watcher == null) Watch();
                foreach (string path in files.Keys.ToArray())
                {
                    Pending file = files[path];
                    if (!File.Exists(path)) { files.Remove(path); continue; }
                    long size;
                    if (!TrySize(path, out size)) { file.Steady = 0; continue; } // Still being written.
                    if (size == 0) { if (++file.Empty >= EmptyChecks) files.Remove(path); continue; }
                    if (size != file.Size) { file.Size = size; file.Steady = 0; continue; }
                    if (++file.Steady < SteadyChecks) continue;
                    if (FromInternet(path)) { files.Remove(path); done.Add(path); }
                    else if (file.Steady >= MarkChecks) files.Remove(path); // Made or copied here, not downloaded.
                }
            }
            foreach (string path in done) ready(path);
            lock (files) if (!disposed) timer.Change(interval, Timeout.Infinite);
        }

        /// <summary>False while another program is writing the file. Never stops a browser renaming it.</summary>
        static bool TrySize(string path, out long size)
        {
            size = 0;
            try
            {
                using (var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete)) size = file.Length;
                return true;
            }
            catch (IOException) { return false; }
            catch (UnauthorizedAccessException) { return false; }
        }

        /// <summary>Windows browsers mark every file they download.</summary>
        static bool FromInternet(string path)
        {
            using (SafeFileHandle mark = CreateFile(path + ":Zone.Identifier", 0x80000000, 7, IntPtr.Zero, 3, 0, IntPtr.Zero))
            {
                if (mark.IsInvalid) return false;
                using (var text = new StreamReader(new FileStream(mark, FileAccess.Read)))
                    return Regex.IsMatch(text.ReadToEnd(), @"^ZoneId=[34]\s*$", RegexOptions.Multiline);
            }
        }

        public void Dispose()
        {
            lock (files)
            {
                disposed = true;
                timer.Dispose();
                Drop();
            }
        }

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        static extern SafeFileHandle CreateFile(string name, uint access, uint share, IntPtr security, uint creation, uint flags, IntPtr template);
    }
}
