using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using OneClickExtract;

static class Tests
{
    static string engine, rar, root, dir;
    static int failed;

    static int Main(string[] args)
    {
        engine = args[0]; rar = args[1]; root = args[2];
        Test("zip, original kept", () => { Make("a.zip"); string o = Go("a.zip"); Is(Dir("a"), o); Content(o); True(File.Exists(Dir("a.zip"))); });
        Test("7z", () => { Make("a.7z"); Content(Go("a.7z")); });
        Test("tar", () => { Make("a.tar"); Content(Go("a.tar")); });
        foreach (string z in new[] { "gz", "bz2", "xz" })
        {
            string ext = z;
            Test("tar." + ext, () => { Make("a.tar"); Sz("a \"" + Dir("b.tar." + ext) + "\" \"" + Dir("a.tar") + "\""); string o = Go("b.tar." + ext); Is(Dir("b"), o); Content(o); });
        }
        Test("tgz", () => { Make("a.tar"); Sz("a -tgzip \"" + Dir("b.tgz") + "\" \"" + Dir("a.tar") + "\""); string o = Go("b.tgz"); Is(Dir("b"), o); Content(o); });
        Test("plain gz", () => { Sz("a \"" + Dir("x.txt.gz") + "\" \"" + Dir("src\\one.txt") + "\""); string o = Go("x.txt.gz"); Is(1, Directory.GetFiles(o).Length); });
        Test("rar", () => { MakeRar("a.rar", ""); Content(Go("a.rar")); });
        Test("existing folder is not touched", () =>
        {
            Make("a.zip"); Directory.CreateDirectory(Dir("a")); File.WriteAllText(Dir("a\\mine.txt"), "keep");
            Is(Dir("a (2)"), Go("a.zip")); Is(Dir("a (3)"), Go("a.zip"));
            Is("keep", File.ReadAllText(Dir("a\\mine.txt"))); Is(1, Directory.GetFiles(Dir("a")).Length);
        });
        Test("no doubled folder", () =>
        {
            Directory.Move(Dir("src"), Dir("Games")); Sz("a \"" + Dir("Games.zip") + "\" \"" + Dir("Games") + "\"");
            string o = Go("Games.zip"); Is(Dir("Games (2)"), o); Content(o);
        });
        foreach (string p in new[] { "simple", "two words", "quote's&%^!", "pässwörd-日本", " lead" })
        {
            string pw = p;
            Test("7z password [" + pw + "]", () => { Make("a.7z", "-mhe=on " + Quote("-p" + pw)); Content(Go("a.7z", pw)); });
            Test("rar password [" + pw + "]", () => { MakeRar("a.rar", Quote("-hp" + pw)); Content(Go("a.rar", pw)); });
        }
        Test("password with a double quote", () =>
        {
            // Typed into the engine, because its command line can't carry a quote.
            var i = new ProcessStartInfo(engine, "a \"" + Dir("a.7z") + "\" \"" + Dir("src") + "\\*\" -p -mhe=on") { UseShellExecute = false, CreateNoWindow = true, RedirectStandardInput = true, RedirectStandardOutput = true };
            using (var p = Process.Start(i)) { byte[] b = Encoding.ASCII.GetBytes("a\"b\"c\na\"b\"c\n"); p.StandardInput.BaseStream.Write(b, 0, b.Length); p.StandardInput.Close(); p.StandardOutput.ReadToEnd(); p.WaitForExit(); Is(0, p.ExitCode); }
            Content(Go("a.7z", "a\"b\"c"));
        });
        Test("zip password, ZipCrypto", () => { Make("a.zip", "-psecret"); Content(Go("a.zip", "secret")); });
        Test("zip password, AES", () => { Make("a.zip", "-psecret -mem=AES256"); Content(Go("a.zip", "secret")); });
        foreach (string n in new[] { "a.zip", "a.7z", "a.rar" })
        {
            string file = n;
            Test("wrong, empty, then right password " + file, () =>
            {
                if (file.EndsWith("rar")) MakeRar(file, "-psecret"); else Make(file, "-psecret");
                var asked = new List<bool>(); var answers = new Queue<string>(new[] { "nope", "", "secret" });
                var job = new ArchiveJob(Dir(file), engine); job.AskPassword = w => { asked.Add(w); return answers.Dequeue(); };
                Content(job.Run()); Is("False,True,True", string.Join(",", asked)); Clean();
            });
        }
        Test("no password asked when not needed", () => { Make("a.7z"); var j = new ArchiveJob(Dir("a.7z"), engine); j.AskPassword = w => { throw new Exception("asked"); }; Content(j.Run()); });
        Test("cancel at password", () =>
        {
            Make("a.7z", "-psecret");
            Throws<OperationCanceledException>(() => new ArchiveJob(Dir("a.7z"), engine).Run()); Clean(); True(!Directory.Exists(Dir("a")));
        });
        Test("split rar from part 2", () =>
        {
            Big(); MakeRar("b.rar", "-v300k"); string second = Directory.GetFiles(dir, "b.part*2.rar").First();
            string o = Go(Path.GetFileName(second)); Is(Dir("b"), o); Content(o); Is(1000000L, new FileInfo(Path.Combine(o, "big.bin")).Length);
        });
        Test("split 7z from part 2", () => { Big(); Make("c.7z", "-v300k"); string o = Go("c.7z.002"); Is(Dir("c"), o); Content(o); });
        Test("missing last part", () =>
        {
            Big(); MakeRar("b.rar", "-v300k"); File.Delete(Directory.GetFiles(dir, "b.part*.rar").OrderBy(f => f).Last());
            Message("missing", () => Go(Path.GetFileName(Directory.GetFiles(dir, "b.part*1.rar").First()))); Clean();
        });
        Test("missing first part", () => { File.WriteAllText(Dir("z.part2.rar"), "x"); Message("first part", () => Go("z.part2.rar")); });
        Test("damaged archives leave nothing", () =>
        {
            Big(); File.SetAttributes(Dir("src\\one.txt"), FileAttributes.ReadOnly);
            foreach (string f in new[] { "d.zip", "d.7z" })
            {
                Make(f); byte[] b = File.ReadAllBytes(Dir(f)); for (int i = b.Length / 2; i < b.Length / 2 + 500; i++) b[i] ^= 0x5A; File.WriteAllBytes(Dir(f), b);
                Message("damaged", () => Go(f)); Clean(); True(!Directory.Exists(Dir("d")));
            }
            File.SetAttributes(Dir("src\\one.txt"), FileAttributes.Normal);
        });
        Test("cut-off download", () => { Big(); Make("d.zip"); byte[] b = File.ReadAllBytes(Dir("d.zip")); File.WriteAllBytes(Dir("d.zip"), b.Take(b.Length / 2).ToArray()); Message("damaged", () => Go("d.zip")); Clean(); });
        Test("not an archive", () => { File.WriteAllText(Dir("n.zip"), "just text"); Message("damaged", () => Go("n.zip")); Clean(); });
        Test("same name at once", () =>
        {
            Make("a.zip"); Make("a.7z"); MakeRar("a.rar", "");
            var tasks = new[] { "a.zip", "a.7z", "a.rar" }.Select(f => Task.Run(() => Go(f))).ToArray(); Task.WaitAll(tasks);
            Is(3, tasks.Select(t => t.Result).Distinct().Count()); foreach (var t in tasks) Content(t.Result); Clean();
        });
        Test("cancel half way", () =>
        {
            Big(60000000); Make("h.7z", "-mx=1"); var j = new ArchiveJob(Dir("h.7z"), engine); j.Progress = p => j.Cancel();
            Throws<OperationCanceledException>(() => j.Run()); Clean(); True(!Directory.Exists(Dir("h")));
        });
        Test("internet mark is kept", () =>
        {
            Make("a.tar"); Sz("a \"" + Dir("m.tar.gz") + "\" \"" + Dir("a.tar") + "\"");
            Run("cmd.exe", "/c (echo [ZoneTransfer]& echo ZoneId=3)> \"" + Dir("m.tar.gz") + ":Zone.Identifier\"");
            string o = Go("m.tar.gz"); Run("cmd.exe", "/c more < \"" + Path.Combine(o, "one.txt") + ":Zone.Identifier\"");
        });
        Test("odd file names", () => { Make("a.zip"); foreach (string n in new[] { "dots. .zip", "日本 [1] & 100%.zip", "-dash.zip", "v1.2.3.zip" }) { File.Copy(Dir("a.zip"), Dir(n)); Content(Go(n)); } True(Directory.Exists(Dir("v1.2.3"))); });
        Test("very long paths inside", () =>
        {
            string deep = @"\\?\" + Dir("src"); for (int i = 0; i < 8; i++) deep += "\\" + new string('x', 45); Directory.CreateDirectory(deep); File.WriteAllText(deep + "\\f.txt", "deep");
            Make("l.zip"); string o = Go("l.zip"); True(File.Exists(@"\\?\" + o + deep.Substring((@"\\?\" + Dir("src")).Length) + "\\f.txt")); Clean();
        });
        Test("files trying to escape the folder", () => { File.WriteAllBytes(Dir("e.tar"), Tar("../../escaped.txt", '0', "").Concat(new byte[1024]).ToArray()); try { Go("e.tar"); } catch (ExtractException) { } True(!File.Exists(Path.Combine(root, "escaped.txt")) && !File.Exists(Dir("escaped.txt"))); Clean(); });
        Test("Linux links do not fail the whole archive", () =>
        {
            File.WriteAllBytes(Dir("k.tar"), Tar("good.txt", '0', "").Concat(Tar("link", '2', "good.txt")).Concat(new byte[1024]).ToArray());
            var j = new ArchiveJob(Dir("k.tar"), engine); string o = j.Run(); True(File.Exists(Path.Combine(o, "good.txt"))); Console.Write("[" + j.Warning + "] "); Clean();
        });
        Test("download: renamed when finished, like Chrome", () => Watching(got => { Make("a.zip"); Mark("a.zip"); File.Move(Dir("a.zip"), Down("a.zip.crdownload")); File.Move(Down("a.zip.crdownload"), Down("a.zip")); Got(got, "a.zip"); }));
        Test("download: empty file first, like Firefox", () => Watching(got =>
        {
            Make("a.7z"); Mark("a.7z"); File.WriteAllText(Down("a.7z"), ""); File.Move(Dir("a.7z"), Down("x.7z.part")); Thread.Sleep(400); Is(0, got.Count);
            File.Delete(Down("a.7z")); File.Move(Down("x.7z.part"), Down("a.7z")); Got(got, "a.7z");
        }));
        Test("download: waits while it is being written", () => Watching(got =>
        {
            Make("a.zip"); byte[] b = File.ReadAllBytes(Dir("a.zip"));
            using (var f = new FileStream(Down("a.zip"), FileMode.Create, FileAccess.Write, FileShare.ReadWrite)) { f.Write(b, 0, 20); f.Flush(); Mark("down\\a.zip"); Thread.Sleep(800); Is(0, got.Count); f.Write(b, 20, b.Length - 20); }
            Got(got, "a.zip");
        }));
        Test("download: mark arrives late", () => Watching(got => { Make("a.zip"); File.Move(Dir("a.zip"), Down("a.zip")); Thread.Sleep(250); Is(0, got.Count); Mark("down\\a.zip"); Got(got, "a.zip"); }));
        Test("download: ignores your own archives, renames, parts and other files", () =>
        {
            Make("a.zip"); Mark("a.zip"); Directory.CreateDirectory(Dir("down")); File.Copy(Dir("a.zip"), Down("old.zip"));
            Watching(got =>
            {
                Make("down\\mine.zip"); File.Move(Down("old.zip"), Down("renamed.zip"));
                foreach (string n in new[] { "b.part1.rar", "c.7z.001", "d.exe", "e.docx" }) File.Copy(Dir("a.zip"), Down(n));
                Directory.CreateDirectory(Down("folder.zip")); Thread.Sleep(1500); Is("", string.Join(",", got));
            });
        });
        Test("download: folder appears later", () =>
        {
            var got = new List<string>(); Make("a.zip"); Mark("a.zip");
            using (new DownloadWatcher(Dir("late"), p => got.Add(Path.GetFileName(p)), 50)) { Thread.Sleep(150); Directory.CreateDirectory(Dir("late")); Thread.Sleep(300); File.Copy(Dir("a.zip"), Dir("late\\a.zip")); Got(got, "a.zip"); }
        });
        Console.WriteLine(failed == 0 ? "ALL PASSED" : failed + " FAILED");
        return failed;
    }

    static string Down(string f) { return Dir("down\\" + f); }
    static void Mark(string f) { Run("cmd.exe", "/c (echo [ZoneTransfer]& echo ZoneId=3)> \"" + Dir(f) + ":Zone.Identifier\""); }
    static void Watching(Action<List<string>> body)
    {
        var got = new List<string>(); Directory.CreateDirectory(Dir("down"));
        using (new DownloadWatcher(Dir("down"), p => got.Add(Path.GetFileName(p)), 50)) body(got);
    }
    static void Got(List<string> got, string want)
    {
        for (int i = 0; i < 60 && got.Count == 0; i++) Thread.Sleep(50);
        Thread.Sleep(600); Is(want, string.Join(",", got)); // Once, not twice.
    }

    static byte[] Tar(string name, char type, string link)
    {
        var h = new byte[512]; Action<int, string> put = (at, s) => Encoding.ASCII.GetBytes(s).CopyTo(h, at);
        put(0, name); put(100, "0000644\0"); put(108, "0000000\0"); put(116, "0000000\0"); put(124, "00000000000\0"); put(136, "00000000000\0");
        put(148, "        "); h[156] = (byte)type; put(157, link); put(257, "ustar\0" + "00");
        put(148, Convert.ToString(h.Sum(b => (int)b), 8).PadLeft(6, '0') + "\0 "); return h;
    }
    static void Test(string name, Action body)
    {
        dir = Path.Combine(root, Guid.NewGuid().ToString("N").Substring(0, 6)); Directory.CreateDirectory(Dir("src\\sub"));
        File.WriteAllText(Dir("src\\one.txt"), "one"); File.WriteAllText(Dir("src\\sub\\zwei ü.txt"), "two");
        try { Console.Write(name + ": "); body(); Console.WriteLine("ok"); }
        catch (Exception e) { failed++; Console.WriteLine("FAIL " + e.GetType().Name + " " + e.Message); }
    }
    static string Dir(string f) { return Path.Combine(dir, f); }
    static string Quote(string a) { return "\"" + a.Replace("\"", "\\\"") + "\""; }
    static void Big(int size = 1000000) { var b = new byte[size]; new Random(1).NextBytes(b); File.WriteAllBytes(Dir("src\\big.bin"), b); }
    static void Make(string f, string extra = "") { Sz("a \"" + Dir(f) + "\" \"" + Dir("src") + "\\*\" " + extra); }
    static void Sz(string a) { Run(engine, a + " -bso0 -bsp0"); }
    static void MakeRar(string f, string extra) { Run(rar, "a -idq -r " + extra + " \"" + Dir(f) + "\" *", Dir("src")); }
    static void Run(string exe, string a, string wd = null)
    {
        using (var p = Process.Start(new ProcessStartInfo(exe, a) { UseShellExecute = false, CreateNoWindow = true, WorkingDirectory = wd ?? root }))
        { p.WaitForExit(); if (p.ExitCode != 0) throw new Exception(exe + " exit " + p.ExitCode); }
    }
    static string Go(string f, string pw = null)
    {
        bool asked = false; var j = new ArchiveJob(Dir(f), engine);
        j.AskPassword = w => { if (w) throw new Exception("password rejected"); asked = true; return pw; };
        string o = j.Run(); if (pw != null) True(asked); True((File.GetAttributes(o) & FileAttributes.Hidden) == 0); return o;
    }
    static void Content(string o) { Is("one", File.ReadAllText(Path.Combine(o, "one.txt"))); Is("two", File.ReadAllText(Path.Combine(o, "sub\\zwei ü.txt"))); }
    static void Clean() { Is(0, Directory.GetDirectories(dir, ".extracting-*").Length); }
    static void True(bool b) { if (!b) throw new Exception("expected true"); }
    static void Is(object want, object got) { if (!want.Equals(got)) throw new Exception("wanted <" + want + "> got <" + got + ">"); }
    static void Throws<T>(Action a) where T : Exception { try { a(); } catch (T) { return; } throw new Exception("did not throw " + typeof(T).Name); }
    static void Message(string part, Action a) { try { a(); } catch (ExtractException e) { if (e.Message.IndexOf(part, StringComparison.OrdinalIgnoreCase) < 0) throw new Exception("message was: " + e.Message); return; } throw new Exception("did not fail"); }
}
