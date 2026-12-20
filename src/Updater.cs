using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Net;
using System.Security.Cryptography;
using System.Threading;
using System.Web.Script.Serialization;
using System.Windows.Forms;

namespace Zipwell
{
    class Update
    {
        public Version Version;
        public string Download, Sha256, Page;
    }

    /// <summary>Looks for a newer GitHub release once a day, and installs it only when the person agrees.</summary>
    static class Updater
    {
#if TEST
        static readonly string Feed = Environment.GetEnvironmentVariable("OCE_TEST_FEED");
        const string TrustedSite = "http://localhost:";
#else
        // Uses the repository's permanent number, so renaming it or the account can't hand updates to someone else.
        const string Feed = "https://api.github.com/repositories/1503152628/releases/latest";
        const string TrustedSite = "https://github.com/";
#endif
        const string FileName = "ZipwellSetup.exe";
        static readonly string TempRoot = Path.Combine(Path.GetTempPath(), "OneClickExtractUpdate");

        /// <summary>Starts a separate check, so extracting never waits for the internet.</summary>
        public static void CheckInBackground()
        {
            if (Installer.RunningInstalled && Installer.UpdatesOn && DateTime.UtcNow >= Installer.NextUpdateCheck)
                Process.Start(Application.ExecutablePath, "/check");
        }

        public static void Check()
        {
            bool first;
            using (new Mutex(true, "OneClickExtractUpdateCheck", out first))
            {
                if (!first) return;
                Installer.NextUpdateCheck = DateTime.UtcNow.AddDays(1);
                Update update;
                try
                {
                    if (Directory.Exists(TempRoot)) Directory.Delete(TempRoot, true);
                    update = Find();
                }
                // Being offline or GitHub being down is no reason to bother anyone. It tries again tomorrow.
                catch (Exception) { return; }
                if (update == null) return;
                Application.Run(new UpdateForm(update));
            }
        }

        static WebClient Client()
        {
            var client = new WebClient();
            client.Headers[HttpRequestHeader.UserAgent] = "Zipwell-Updater";
            return client;
        }

        /// <summary>Returns the latest release if it's newer than this one, otherwise null.</summary>
        static Update Find()
        {
            string json;
            using (WebClient client = Client()) json = client.DownloadString(Feed);
            var release = (Dictionary<string, object>)new JavaScriptSerializer().DeserializeObject(json);
            Version version;
            if (!Version.TryParse(((string)release["tag_name"]).TrimStart('v'), out version) || version <= Installer.CurrentVersion) return null;

            var file = ((object[])release["assets"]).Cast<Dictionary<string, object>>().FirstOrDefault(a => (string)a["name"] == FileName);
            if (file == null) return null;
            var update = new Update { Version = version, Download = (string)file["browser_download_url"], Page = (string)release["html_url"] };
            string digest = file.ContainsKey("digest") ? file["digest"] as string : null;
            if (digest == null || !digest.StartsWith("sha256:") || !Trusted(update.Download) || !Trusted(update.Page)) return null;
            update.Sha256 = digest.Substring(7);
            return update;
        }

        static bool Trusted(string url) { return url.StartsWith(TrustedSite, StringComparison.Ordinal); }

        /// <summary>Downloads the installer, checks it arrived intact, and starts it.</summary>
        public static void Install(Update update)
        {
            string folder = Path.Combine(TempRoot, Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(folder);
            string file = Path.Combine(folder, FileName);
            byte[] data;
            using (WebClient client = Client()) data = client.DownloadData(update.Download);
            using (SHA256 sha = SHA256.Create())
                if (!string.Equals(BitConverter.ToString(sha.ComputeHash(data)).Replace("-", ""), update.Sha256, StringComparison.OrdinalIgnoreCase))
                    throw new ExtractException("The download was damaged, so it wasn't installed. Try again later.");
            File.WriteAllBytes(file, data);
            Process.Start(new ProcessStartInfo(file, "/update") { UseShellExecute = false });
        }
    }

    class UpdateForm : Form
    {
        readonly Update update;
        readonly Button now = new Button();
        readonly Button later = new Button();
        readonly Label text = new Label();

        public UpdateForm(Update update)
        {
            this.update = update;
            Ui.Setup(this, "Zipwell update", 420, 168);
            StartPosition = FormStartPosition.CenterScreen;
            ShowInTaskbar = true;

            var heading = new Label { Text = "Zipwell " + Installer.Show(update.Version) + " is available", Font = new Font("Segoe UI", 13) };
            heading.SetBounds(16, 16, 388, 30);
            text.Text = "You have version " + Installer.Show(Installer.CurrentVersion) + ". Updating takes a few seconds.";
            text.SetBounds(16, 54, 388, 20);
            var notes = new LinkLabel { Text = "See what's new" };
            notes.SetBounds(16, 78, 200, 20);
            notes.LinkClicked += (s, e) => Process.Start(update.Page);
            now.Text = "Update";
            now.SetBounds(218, 124, 90, 28);
            now.Click += (s, e) => Start();
            later.Text = "Later";
            later.SetBounds(314, 124, 90, 28);
            later.Click += (s, e) =>
            {
                Installer.NextUpdateCheck = DateTime.UtcNow.AddDays(7);
                Close();
            };
            AcceptButton = now;
            CancelButton = later;
            Controls.AddRange(new Control[] { heading, text, notes, now, later });
        }

        void Start()
        {
            now.Enabled = later.Enabled = false;
            text.Text = "Downloading...";
            new Thread(() =>
            {
                string error = null;
                try { Updater.Install(update); }
                catch (ExtractException e) { error = e.Message; }
                catch (Exception e) { error = "The update couldn't be downloaded. " + e.Message; }
                BeginInvoke((Action)(() =>
                {
                    if (error != null) MessageBox.Show(this, error, "Zipwell update", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    Close();
                }));
            }) { IsBackground = true }.Start();
        }
    }
}
