using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;

namespace OneClickExtract
{
    /// <summary>A failure whose message is written for the person using the app.</summary>
    public class ExtractException : Exception
    {
        public ExtractException(string message) : base(message) { }
    }

    /// <summary>Extracts one archive into a new folder beside it. Has no UI of its own.</summary>
    public class ArchiveJob
    {
        const string PasswordPrompt = "\nEnter password (will not be echoed):";
        static readonly Regex PartRar = new Regex(@"^(?<name>.+)\.part(?<n>\d+)\.rar$", RegexOptions.IgnoreCase);
        static readonly Regex Numbered = new Regex(@"^(?<name>.+)\.(?<n>\d{3})$");
        static readonly Regex TarInside = new Regex(@"(\.tar\.[^.]+|\.tgz|\.tbz2?|\.txz|\.tzst)$", RegexOptions.IgnoreCase);
        static readonly Regex Percent = new Regex(@"(\d{1,3})%");

        static ArchiveJob()
        {
            // In Windows' UTF-8 mode, .NET sends an invisible byte-order mark to every program it starts,
            // which would become part of the password. .NET Framework has no public setting for this
            // in a windowed app, so set the encoding it uses directly.
            FieldInfo field = typeof(Console).GetField("_inputEncoding", BindingFlags.NonPublic | BindingFlags.Static);
            if (field != null) field.SetValue(null, new UTF8Encoding(false));
        }

        readonly string archive;
        readonly string engine;
        readonly object gate = new object();
        Process running;
        volatile bool cancelled;

        /// <summary>Asked when a password is needed. The argument is true when the last one was wrong. Return null to cancel.</summary>
        public Func<bool, string> AskPassword = wrong => null;
        public Action<int> Progress = percent => { };

        /// <summary>Set when extraction worked but something minor was skipped.</summary>
        public string Warning { get; private set; }

        public ArchiveJob(string archivePath, string enginePath)
        {
            archive = FirstPart(Path.GetFullPath(archivePath));
            engine = enginePath;
        }

        public string ArchivePath { get { return archive; } }

        public void Cancel()
        {
            cancelled = true;
            lock (gate) { Kill(running); }
        }

        public string Run()
        {
            if (!File.Exists(archive))
                throw new ExtractException("The file \"" + Path.GetFileName(archive) + "\" can't be found.");
            if (!File.Exists(engine))
                throw new ExtractException("Part of this app is missing. Please install it again.");

            string parent = Path.GetDirectoryName(archive);
            string name = OutputName(archive);
            string work = Path.Combine(parent, ".extracting-" + Guid.NewGuid().ToString("N").Substring(0, 8));
            try
            {
                string files = Path.Combine(work, "1");
                CreateWorkFolder(work, files);
                Extract(archive, files);

                if (TarInside.IsMatch(archive))
                {
                    string[] entries = Directory.GetFileSystemEntries(files);
                    if (entries.Length == 1 && File.Exists(entries[0]))
                    {
                        string inner = Path.Combine(work, "2");
                        Directory.CreateDirectory(inner);
                        Extract(entries[0], inner);
                        files = inner;
                    }
                }

                // An archive holding just a "Games" folder should give Games, not Games\Games.
                string[] top = Directory.GetFileSystemEntries(files);
                if (top.Length == 1 && Directory.Exists(top[0]) &&
                    string.Equals(Path.GetFileName(top[0]), name, StringComparison.OrdinalIgnoreCase))
                    files = top[0];

                ThrowIfCancelled();
                return MoveToFreeName(files, parent, name);
            }
            finally
            {
                DeleteFolder(work);
            }
        }

        static void CreateWorkFolder(string work, string files)
        {
            try
            {
                Directory.CreateDirectory(files);
                File.SetAttributes(work, File.GetAttributes(work) | FileAttributes.Hidden);
            }
            catch (UnauthorizedAccessException)
            {
                throw new ExtractException("Windows doesn't allow saving files in this folder. Move the archive somewhere else, such as Downloads, and try again.");
            }
            catch (IOException e)
            {
                throw new ExtractException("Can't save files in this folder. " + e.Message);
            }
        }

        void Extract(string source, string destination)
        {
            for (bool wrong = false; ; wrong = true)
            {
                if (TryExtract(source, destination, wrong)) return;
                DeleteFolder(destination);
                Directory.CreateDirectory(destination);
            }
        }

        /// <summary>Returns false when the password was wrong.</summary>
        bool TryExtract(string source, string destination, bool previousWrong)
        {
            var info = new ProcessStartInfo(engine,
                "x \"" + source + "\" -o\"" + destination + "\" -y -spd -bsp1 -sccUTF-8 -snz")
            {
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardInput = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                StandardOutputEncoding = Encoding.UTF8,
                StandardErrorEncoding = Encoding.UTF8,
                WorkingDirectory = Path.GetDirectoryName(engine)
            };

            var errors = new List<string>();
            bool wrongPassword = false;
            using (var process = new Process { StartInfo = info })
            {
                process.ErrorDataReceived += (s, e) =>
                {
                    if (string.IsNullOrWhiteSpace(e.Data)) return;
                    lock (errors) errors.Add(e.Data.Trim());
                    if (e.Data.IndexOf("Wrong password", StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        // No point grinding through a big archive with a bad password.
                        wrongPassword = true;
                        Kill(process);
                    }
                };
                lock (gate)
                {
                    ThrowIfCancelled();
                    process.Start();
                    running = process;
                }
                try
                {
                    process.BeginErrorReadLine();
                    ReadOutput(process, previousWrong);
                    process.WaitForExit();
                }
                finally
                {
                    Kill(process);
                    lock (gate) running = null;
                }

                ThrowIfCancelled();
                if (wrongPassword) return false;
                // 0 is success, 1 is success with warnings.
                if (process.ExitCode > 1) CheckErrors(errors);
                return true;
            }
        }

        void ReadOutput(Process process, bool previousWrong)
        {
            var buffer = new char[4096];
            string tail = "";
            int read;
            while ((read = process.StandardOutput.Read(buffer, 0, buffer.Length)) > 0)
            {
                tail = (tail + new string(buffer, 0, read)).Replace("\r", "");
                int prompt = tail.IndexOf(PasswordPrompt, StringComparison.Ordinal);
                if (prompt >= 0)
                {
                    string password = AskPassword(previousWrong);
                    if (password == null) { cancelled = true; Kill(process); return; }
                    SendPassword(process, password);
                    tail = tail.Substring(prompt + PasswordPrompt.Length);
                }
                Match last = Percent.Matches(tail).Cast<Match>().LastOrDefault();
                if (last != null) Progress(Math.Min(100, int.Parse(last.Groups[1].Value)));
                if (tail.Length > 200) tail = tail.Substring(tail.Length - 200);
            }
        }

        static void SendPassword(Process process, string password)
        {
            byte[] line = new UTF8Encoding(false).GetBytes(password + "\n");
            try
            {
                process.StandardInput.BaseStream.Write(line, 0, line.Length);
                process.StandardInput.BaseStream.Flush();
            }
            catch (IOException) { } // The engine already stopped; its exit code says why.
        }

        void CheckErrors(List<string> errors)
        {
            string[] lines;
            lock (errors) lines = errors.ToArray();
            string[] problems = lines.Where(l => l.StartsWith("ERROR", StringComparison.OrdinalIgnoreCase)).ToArray();

            // Windows only lets administrators create these shortcuts, and Linux archives are full of them.
            if (problems.Length > 0 && problems.All(IsLinkProblem))
            {
                Warning = "Everything was extracted except " + problems.Length +
                    (problems.Length == 1 ? " link" : " links") + " that Windows didn't allow.";
                return;
            }
            throw new ExtractException(Explain(string.Join("\n", lines)));
        }

        static bool IsLinkProblem(string line)
        {
            return line.StartsWith("ERROR: Cannot create symbolic link", StringComparison.OrdinalIgnoreCase)
                || line.StartsWith("ERROR: Dangerous link path", StringComparison.OrdinalIgnoreCase);
        }

        static string Explain(string errors)
        {
            Func<string, bool> has = text => errors.IndexOf(text, StringComparison.OrdinalIgnoreCase) >= 0;
            if (has("Missing volume"))
                return "Part of this archive is missing. Put all of its parts in the same folder and try again.";
            if (has("not enough space") || has("disk is full"))
                return "There isn't enough free space on this drive.";
            if (has("Unsupported Method"))
                return "This archive uses a type of compression that isn't supported.";
            if (has("Access is denied"))
                return "Windows blocked access to one of the files.";
            if (has("as archive") || has("Is not archive"))
                return "This file is damaged or isn't really an archive. If you downloaded it, try downloading it again.";
            if (has("CRC Failed") || has("Data Error") || has("Unexpected end") || has("Headers Error"))
                return "This archive is damaged. If you downloaded it, try downloading it again.";
            return "The archive couldn't be extracted.\n\n" + errors;
        }

        static string MoveToFreeName(string source, string parent, string name)
        {
            int lockedTries = 0;
            for (int n = 1; ; )
            {
                string target = Path.Combine(parent, n == 1 ? name : name + " (" + n + ")");
                if (Directory.Exists(target) || File.Exists(target)) { n++; continue; }
                try
                {
                    Directory.Move(source, target);
                    return target;
                }
                catch (Exception e)
                {
                    if (!(e is IOException || e is UnauthorizedAccessException)) throw;
                    if (Directory.Exists(target)) continue; // Another extraction took the name.
                    // Antivirus often holds new files open for a moment.
                    if (++lockedTries > 40)
                        throw new ExtractException("The files were extracted but another program is using them. " + e.Message);
                    Thread.Sleep(250);
                }
            }
        }

        /// <summary>Any part of a split archive leads to its first part.</summary>
        public static string FirstPart(string path)
        {
            string folder = Path.GetDirectoryName(path);
            string file = Path.GetFileName(path);
            foreach (Regex pattern in new[] { PartRar, Numbered })
            {
                Match match = pattern.Match(file);
                if (!match.Success) continue;
                if (int.Parse(match.Groups["n"].Value) == 1 || !Directory.Exists(folder)) return path;
                string first = Directory.GetFiles(folder).FirstOrDefault(f =>
                {
                    Match other = pattern.Match(Path.GetFileName(f));
                    return other.Success && int.Parse(other.Groups["n"].Value) == 1 &&
                        string.Equals(other.Groups["name"].Value, match.Groups["name"].Value, StringComparison.OrdinalIgnoreCase);
                });
                if (first == null)
                    throw new ExtractException("The first part of this archive is missing. Put all of its parts in the same folder and try again.");
                return first;
            }
            return path;
        }

        public static string OutputName(string path)
        {
            string file = Path.GetFileName(path);
            Match part = PartRar.Match(file);
            string name;
            if (part.Success) name = part.Groups["name"].Value;
            else
            {
                Match numbered = Numbered.Match(file);
                name = Path.GetFileNameWithoutExtension(numbered.Success ? numbered.Groups["name"].Value : file);
                if (name.EndsWith(".tar", StringComparison.OrdinalIgnoreCase)) name = name.Substring(0, name.Length - 4);
            }
            name = name.TrimEnd(' ', '.');
            return name.Length == 0 ? "Extracted" : name;
        }

        void ThrowIfCancelled()
        {
            if (cancelled) throw new OperationCanceledException();
        }

        static void Kill(Process process)
        {
            if (process == null) return;
            try { if (!process.HasExited) process.Kill(); }
            catch (InvalidOperationException) { }
            catch (System.ComponentModel.Win32Exception) { }
        }

        static void DeleteFolder(string folder)
        {
            // The \\?\ form copes with very long paths inside archives.
            string path = folder.StartsWith(@"\\") ? folder : @"\\?\" + folder;
            for (int attempt = 0; attempt < 10 && Directory.Exists(path); attempt++)
            {
                try { DeleteTree(new DirectoryInfo(path)); return; }
                catch (IOException) { Thread.Sleep(200); }
                catch (UnauthorizedAccessException) { Thread.Sleep(200); }
            }
        }

        static void DeleteTree(DirectoryInfo folder)
        {
            // Never follow a link out of the folder: remove the link itself.
            if ((folder.Attributes & FileAttributes.ReparsePoint) == 0)
            {
                foreach (FileInfo file in folder.GetFiles())
                {
                    if (file.IsReadOnly) file.IsReadOnly = false;
                    file.Delete();
                }
                foreach (DirectoryInfo child in folder.GetDirectories()) DeleteTree(child);
            }
            folder.Attributes = FileAttributes.Directory;
            folder.Delete();
        }
    }
}
