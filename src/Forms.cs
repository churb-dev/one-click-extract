using System;
using System.ComponentModel;
using System.Drawing;
using System.IO;
using System.Threading;
using System.Windows.Forms;

namespace Zipwell
{
    class ProgressForm : Form
    {
        readonly ArchiveJob job;
        readonly Placement placement;
        readonly bool automatic;
        readonly ProgressBar bar = new ProgressBar();
        readonly Label status = new Label();
        readonly Button cancel = new Button();
        bool finished;

        public int ExitCode = 1;

        // Downloads that extract themselves shouldn't interrupt typing.
        protected override bool ShowWithoutActivation { get { return automatic; } }

        public ProgressForm(ArchiveJob job, Placement placement, bool automatic)
        {
            this.job = job;
            this.placement = placement;
            this.automatic = automatic;
            string file = Path.GetFileName(job.ArchivePath);
            Ui.Setup(this, "Zipwell", 420, 128);
            MinimizeBox = true;
            ShowInTaskbar = true;
            StartPosition = FormStartPosition.Manual;

            var title = new Label { Text = "Extracting " + file, AutoEllipsis = true, UseMnemonic = false };
            title.SetBounds(16, 16, 388, 20);
            bar.SetBounds(16, 44, 388, 18);
            bar.Style = ProgressBarStyle.Marquee;
            status.SetBounds(16, 90, 280, 20);
            status.Text = "Starting...";
            cancel.Text = "Cancel";
            cancel.SetBounds(314, 84, 90, 28);
            cancel.Click += (s, e) => Stop();
            CancelButton = cancel;
            Controls.AddRange(new Control[] { title, bar, status, cancel });

            job.Progress = percent => Post(() => ShowProgress(percent));
            job.AskPassword = AskPassword;
        }

        protected override void OnLoad(EventArgs e)
        {
            base.OnLoad(e);
            placement.Center(this);
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            new Thread(Work) { IsBackground = true }.Start();
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            if (!finished)
            {
                // Stay open until the partial files are gone.
                e.Cancel = true;
                Stop();
            }
            base.OnFormClosing(e);
        }

        void Work()
        {
            string error = null;
            try
            {
                job.Run();
                ExitCode = 0;
            }
            catch (OperationCanceledException) { ExitCode = 2; }
            catch (ExtractException e) { error = e.Message; }
            catch (Exception e) { error = "Something went wrong: " + e.Message; }

            BeginInvoke((Action)(() =>
            {
                finished = true;
                if (error != null)
                    MessageBox.Show(this, error, "Couldn't extract " + Path.GetFileName(job.ArchivePath), MessageBoxButtons.OK, MessageBoxIcon.Error);
                else if (ExitCode == 0 && job.Warning != null)
                    MessageBox.Show(this, job.Warning, "Zipwell", MessageBoxButtons.OK, MessageBoxIcon.Information);
                Close();
            }));
        }

        string AskPassword(bool previousWrong)
        {
            return (string)Invoke((Func<string>)(() =>
            {
                // Windows hides a window's questions while the window itself is minimized.
                if (WindowState == FormWindowState.Minimized) WindowState = FormWindowState.Normal;
                using (var form = new PasswordForm(Path.GetFileName(job.ArchivePath), previousWrong, placement))
                    return form.ShowDialog(this) == DialogResult.OK ? form.Password : null;
            }));
        }

        void ShowProgress(int percent)
        {
            if (!cancel.Enabled) return;
            bar.Style = ProgressBarStyle.Continuous;
            bar.Value = percent;
            status.Text = percent + "%";
        }

        void Stop()
        {
            if (!cancel.Enabled) return;
            cancel.Enabled = false;
            status.Text = "Cancelling...";
            job.Cancel();
        }

        void Post(Action action)
        {
            try { BeginInvoke(action); }
            catch (InvalidOperationException) { } // The window is closing.
        }
    }

    class PasswordForm : Form
    {
        readonly TextBox box = new TextBox();
        readonly Placement placement;

        public string Password { get { return box.Text; } }

        public PasswordForm(string file, bool previousWrong, Placement placement)
        {
            this.placement = placement;
            Ui.Setup(this, "Password needed", 380, 168);
            StartPosition = FormStartPosition.Manual;
            TopMost = true;

            var label = new Label { AutoEllipsis = true, UseMnemonic = false };
            label.SetBounds(16, 16, 348, 20);
            label.Text = previousWrong ? "That password didn't work. Try again:" : "Enter the password for " + file + ":";
            if (previousWrong) label.ForeColor = Color.Firebrick;
            box.SetBounds(16, 44, 348, 24);
            box.UseSystemPasswordChar = true;
            box.AccessibleName = "Password";
            var show = new CheckBox { Text = "Show password" };
            show.SetBounds(16, 76, 200, 24);
            show.CheckedChanged += (s, e) => box.UseSystemPasswordChar = !show.Checked;
            var ok = new Button { Text = "Extract", DialogResult = DialogResult.OK };
            ok.SetBounds(178, 124, 90, 28);
            var cancel = new Button { Text = "Cancel", DialogResult = DialogResult.Cancel };
            cancel.SetBounds(274, 124, 90, 28);
            AcceptButton = ok;
            CancelButton = cancel;
            Controls.AddRange(new Control[] { label, box, show, ok, cancel });
        }

        protected override void OnLoad(EventArgs e)
        {
            base.OnLoad(e);
            placement.Center(this);
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            Placement.BringToFront(this);
            box.Focus();
        }
    }

    static class Ui
    {
        /// <summary>The icon drawn for this size. Windows' own copy is small, and looks blurry when stretched.</summary>
        public static Icon AppIcon(int size)
        {
            using (Stream file = System.Reflection.Assembly.GetExecutingAssembly().GetManifestResourceStream("app.ico")) return new Icon(file, size, size);
        }

        public static void Setup(Form form, string title, int width, int height)
        {
            form.AutoScaleDimensions = new SizeF(96, 96);
            form.AutoScaleMode = AutoScaleMode.Dpi;
            form.Font = new Font("Segoe UI", 9);
            form.Text = title;
            form.ClientSize = new Size(width, height);
            form.FormBorderStyle = FormBorderStyle.FixedDialog;
            form.MaximizeBox = false;
            form.MinimizeBox = false;
            form.ShowInTaskbar = false;
            form.BackColor = SystemColors.Window;
            form.Icon = AppIcon(32);
        }
    }
}
