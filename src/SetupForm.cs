using System;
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
        readonly Button defaults = new Button();
        readonly Button main = new Button();
        readonly Button cancel = new Button();
        bool installed;

        public SetupForm()
        {
            Ui.Setup(this, "Extract Setup", 460, 308);
            StartPosition = FormStartPosition.CenterScreen;
            ShowInTaskbar = true;
            MinimizeBox = true;

            var picture = new PictureBox { Image = Icon.ToBitmap(), SizeMode = PictureBoxSizeMode.Zoom };
            picture.SetBounds(20, 20, 40, 40);
            heading.Font = new Font("Segoe UI", 14);
            heading.SetBounds(72, 24, 370, 32);
            text.SetBounds(20, 76, 420, 56);
            icons.SetBounds(20, 138, 420, 24);
            updates.SetBounds(20, 166, 420, 24);
            fullMenu.SetBounds(20, 194, 420, 24);
            hideWinRar.SetBounds(20, 222, 420, 24);
            refresh.SetBounds(20, 138, 420, 24);
            defaults.SetBounds(20, 172, 220, 30);
            main.SetBounds(254, 262, 90, 30);
            cancel.SetBounds(350, 262, 90, 30);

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
            icons.Text = "Show the Extract icon on archives";
            icons.Checked = saved.ArchiveIcons;
            updates.Text = "Tell me when there's a new version (checks GitHub once a day)";
            updates.Checked = saved.CheckUpdates;
            refresh.Text = "Refresh the desktop now (closes open folder windows)";
            refresh.Checked = true;
            defaults.Text = "Set up double-click...";
            main.Text = update ? "Update" : "Install";
            cancel.Text = "Cancel";
            refresh.Visible = defaults.Visible = false;

            main.Click += (s, e) => { if (installed) Finish(); else Install(); };
            cancel.Click += (s, e) => Close();
            defaults.Click += (s, e) => Process.Start("ms-settings:defaultapps?registeredAppUser=OneClickExtract");
            AcceptButton = main;
            CancelButton = cancel;
            Controls.AddRange(new Control[] { picture, heading, text, icons, updates, fullMenu, hideWinRar, refresh, defaults, main, cancel });
        }

        void Install()
        {
            UseWaitCursor = true;
            main.Enabled = cancel.Enabled = false;
            try
            {
                Installer.Install(new InstallOptions { HideWinRar = hideWinRar.Checked, FullMenu = fullMenu.Checked, ArchiveIcons = icons.Checked, CheckUpdates = updates.Checked });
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
            icons.Visible = updates.Visible = hideWinRar.Visible = fullMenu.Visible = cancel.Visible = false;
            refresh.Visible = defaults.Visible = true;
            main.Left = cancel.Left;
            main.Text = "Finish";
            CancelButton = null;
            main.Focus();
        }

        void Finish()
        {
            if (refresh.Checked)
            {
                Enabled = false;
                Installer.RestartExplorer();
            }
            Close();
        }
    }
}
