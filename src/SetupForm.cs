using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Windows.Forms;

namespace OneClickExtract
{
    /// <summary>The installer window: choose options, then finish.</summary>
    class SetupForm : Form
    {
        readonly Label heading = new Label();
        readonly Label text = new Label();
        readonly CheckBox hideWinRar = new CheckBox();
        readonly CheckBox fullMenu = new CheckBox();
        readonly CheckBox icons = new CheckBox();
        readonly CheckBox updates = new CheckBox();
        readonly CheckBox refresh = new CheckBox();
        readonly CheckBox auto = new CheckBox();
        readonly CheckBox deleteOld = new CheckBox();
        readonly List<string> oldInstallers = OldInstallers.Find();
        readonly Button defaults = new Button();
        readonly Button main = new Button();
        readonly Button cancel = new Button();
        bool installed;

        public SetupForm()
        {
            Ui.Setup(this, "Extract Setup", 460, 336);
            StartPosition = FormStartPosition.CenterScreen;
            ShowInTaskbar = true;
            MinimizeBox = true;

            var picture = new PictureBox { Image = Icon.ToBitmap(), SizeMode = PictureBoxSizeMode.Zoom };
            picture.SetBounds(20, 20, 40, 40);
            heading.Font = new Font("Segoe UI", 14);
            heading.SetBounds(72, 24, 370, 32);
            text.SetBounds(20, 76, 420, 56);
            auto.SetBounds(20, 138, 420, 24);
            icons.SetBounds(20, 166, 420, 24);
            updates.SetBounds(20, 194, 420, 24);
            fullMenu.SetBounds(20, 222, 420, 24);
            hideWinRar.SetBounds(20, 250, 420, 24);
            refresh.SetBounds(20, 138, 420, 24);
            deleteOld.SetBounds(20, 166, 420, 24);
            defaults.SetBounds(20, oldInstallers.Count > 0 ? 200 : 172, 220, 30);
            main.SetBounds(254, 290, 90, 30);
            cancel.SetBounds(350, 290, 90, 30);

            bool update = Installer.IsInstalled;
            InstallOptions saved = Installer.SavedOptions;
            heading.Text = update ? "Update Extract" : "Install Extract";
            text.Text = "Right-click an archive and choose Extract to unpack it into a folder next to it.\nInstalls just for you. You can remove it any time in Settings > Apps.";
            hideWinRar.Text = "Replace WinRAR in the right-click menu";
            hideWinRar.Checked = saved.HideWinRar;
            hideWinRar.Visible = Installer.WinRarFound;
            fullMenu.Text = "Always show the full right-click menu (recommended)";
            fullMenu.Checked = saved.FullMenu;
            fullMenu.Visible = Installer.HasShortMenu;
            auto.Text = "Automatically extract archives I download";
            auto.Checked = saved.AutoExtract || !Installer.AskedAutoExtract;
            deleteOld.Text = OldInstallers.Describe(oldInstallers);
            deleteOld.Checked = true;
            deleteOld.AutoEllipsis = true;
            icons.Text = "Show the Extract icon on archives";
            icons.Checked = saved.ArchiveIcons;
            updates.Text = "Tell me when there's a new version (checks GitHub once a day)";
            updates.Checked = saved.CheckUpdates;
            refresh.Text = "Refresh the desktop now (closes open folder windows)";
            refresh.Checked = true;
            defaults.Text = "Set up double-click...";
            main.Text = update ? "Update" : "Install";
            cancel.Text = "Cancel";
            refresh.Visible = deleteOld.Visible = defaults.Visible = false;

            main.Click += (s, e) => { if (installed) Finish(); else Install(); };
            cancel.Click += (s, e) => Close();
            defaults.Click += (s, e) => Process.Start("ms-settings:defaultapps?registeredAppUser=OneClickExtract");
            AcceptButton = main;
            CancelButton = cancel;
            Controls.AddRange(new Control[] { picture, heading, text, auto, icons, updates, fullMenu, hideWinRar, refresh, deleteOld, defaults, main, cancel });
        }

        void Install()
        {
            UseWaitCursor = true;
            main.Enabled = cancel.Enabled = false;
            try
            {
                Installer.Install(new InstallOptions { HideWinRar = hideWinRar.Checked, FullMenu = fullMenu.Checked, ArchiveIcons = icons.Checked, CheckUpdates = updates.Checked, AutoExtract = auto.Checked });
            }
            catch (Exception e)
            {
                MessageBox.Show(this, e.Message, "Couldn't install", MessageBoxButtons.OK, MessageBoxIcon.Error);
                return;
            }
            finally
            {
                UseWaitCursor = false;
                main.Enabled = cancel.Enabled = true;
            }

            installed = true;
            heading.Text = "Extract is ready";
            text.Text = "The new right-click menu appears once the desktop refreshes.\nTo extract by double-clicking too, click the button below and\nchoose Extract for each file type.";
            auto.Visible = icons.Visible = updates.Visible = hideWinRar.Visible = fullMenu.Visible = cancel.Visible = false;
            refresh.Visible = defaults.Visible = true;
            deleteOld.Visible = oldInstallers.Count > 0;
            main.Left = cancel.Left;
            main.Text = "Finish";
            CancelButton = null;
            main.Focus();
        }

        void Finish()
        {
            if (oldInstallers.Count > 0 && deleteOld.Checked) OldInstallers.Delete(oldInstallers);
            if (refresh.Checked)
            {
                Enabled = false;
                Installer.RestartExplorer();
            }
            Close();
        }
    }

    /// <summary>Shown after an update: offers to clear out old installers, and anything new that needs a yes.</summary>
    class UpdatedForm : Form
    {
        public UpdatedForm(bool askAutoExtract)
        {
            List<string> old = OldInstallers.Find();
            int rows = (askAutoExtract ? 1 : 0) + (old.Count > 0 ? 1 : 0);
            Ui.Setup(this, "Extract", 420, 136 + rows * 28);
            StartPosition = FormStartPosition.CenterScreen;
            ShowInTaskbar = true;

            var heading = new Label { Text = "Extract was updated to " + Installer.CurrentVersion, Font = new Font("Segoe UI", 13) };
            heading.SetBounds(16, 16, 388, 30);
            var text = new Label { Text = "The old version was replaced and your settings were kept." };
            text.SetBounds(16, 54, 388, 20);
            var auto = new CheckBox { Text = "New: automatically extract archives I download", Checked = true, Visible = askAutoExtract };
            auto.SetBounds(16, 82, 388, 24);
            var delete = new CheckBox { Text = OldInstallers.Describe(old), Checked = true, Visible = old.Count > 0, AutoEllipsis = true };
            delete.SetBounds(16, askAutoExtract ? 110 : 82, 388, 24);
            var done = new Button { Text = "Done" };
            done.SetBounds(314, 92 + rows * 28, 90, 28);
            done.Click += (s, e) =>
            {
                if (askAutoExtract && auto.Checked) Installer.SetAutoExtract(true);
                if (old.Count > 0 && delete.Checked) OldInstallers.Delete(old);
                Close();
            };
            AcceptButton = done;
            Controls.AddRange(new Control[] { heading, text, auto, delete, done });
        }
    }
}
