using System;
using System.IO;
using System.Linq;
using System.Windows.Forms;

namespace OneClickExtract
{
    static class Program
    {
        [STAThread]
        static int Main(string[] args)
        {
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            bool quiet = args.Contains("/quiet");
            string first = args.FirstOrDefault(a => a != "/quiet");
            try
            {
                if (first == "/install" && quiet) { Installer.Install(Installer.SavedOptions); return 0; }
                if (first == "/update")
                {
                    bool askAutoExtract = !Installer.AskedAutoExtract;
                    Installer.Install(Installer.SavedOptions);
                    Application.Run(new UpdatedForm(askAutoExtract));
                    return 0;
                }
                if (first == "/check") { Updater.Check(); return 0; }
                if (first == "/watch") { Background.Run(); return 0; }
                if (first == "/auto") return Extract(args.Last(), true);
                if (first == "/uninstall") return Uninstall(quiet);
                if (first == "/install" || (first == null && !Installer.RunningInstalled))
                {
                    Application.Run(new SetupForm());
                    return 0;
                }
                if (first != null) return Extract(first, false);

                // Opening the app from the Start menu always looks for updates.
                Installer.NextUpdateCheck = DateTime.MinValue;
                Updater.CheckInBackground();
                using (var pick = new OpenFileDialog { Title = "Choose an archive to extract", Filter = "Archives|*.zip;*.rar;*.7z;*.tar;*.gz;*.tgz;*.bz2;*.tbz;*.tbz2;*.xz;*.txz;*.001|All files|*.*" })
                    return pick.ShowDialog() == DialogResult.OK ? Extract(pick.FileName, false) : 2;
            }
            catch (Exception e)
            {
                if (!quiet) MessageBox.Show(e.Message, "Extract", MessageBoxButtons.OK, MessageBoxIcon.Error);
                return 1;
            }
        }

        static int Extract(string path, bool automatic)
        {
            var job = new ArchiveJob(path, Installer.Engine);
            var form = new ProgressForm(job, new Placement(Path.GetDirectoryName(job.ArchivePath)), automatic);
            Application.Run(form);
            if (form.ExitCode == 0) Updater.CheckInBackground();
            return form.ExitCode;
        }

        static int Uninstall(bool quiet)
        {
            if (!quiet && !Ask("Uninstall Extract and put your previous settings back?")) return 2;
            Installer.Uninstall();
            if (!quiet) MessageBox.Show("Extract was uninstalled.", "Extract", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return 0;
        }

        static bool Ask(string text)
        {
            return MessageBox.Show(text, "Extract", MessageBoxButtons.YesNo, MessageBoxIcon.Question) == DialogResult.Yes;
        }
    }
}
