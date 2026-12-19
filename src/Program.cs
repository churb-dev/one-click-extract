using System;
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
                    Installer.Install(Installer.SavedOptions);
                    MessageBox.Show("Extract was updated to version " + Installer.CurrentVersion + ".", "Extract", MessageBoxButtons.OK, MessageBoxIcon.Information);
                    return 0;
                }
                if (first == "/check") { Updater.Check(); return 0; }
                if (first == "/uninstall") return Uninstall(quiet);
                if (first == "/install" || (first == null && !Installer.RunningInstalled))
                {
                    Application.Run(new SetupForm());
                    return 0;
                }
                if (first != null) return Extract(first);

                // Opening the app from the Start menu always looks for updates.
                Installer.NextUpdateCheck = DateTime.MinValue;
                Updater.CheckInBackground();
                using (var pick = new OpenFileDialog { Title = "Choose an archive to extract", Filter = "Archives|*.zip;*.rar;*.7z;*.tar;*.gz;*.tgz;*.bz2;*.tbz;*.tbz2;*.xz;*.txz;*.001|All files|*.*" })
                    return pick.ShowDialog() == DialogResult.OK ? Extract(pick.FileName) : 2;
            }
            catch (Exception e)
            {
                if (!quiet) MessageBox.Show(e.Message, "Extract", MessageBoxButtons.OK, MessageBoxIcon.Error);
                return 1;
            }
        }

        static int Extract(string path)
        {
            var form = new ProgressForm(new ArchiveJob(path, Installer.Engine));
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
