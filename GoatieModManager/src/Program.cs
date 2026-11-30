using System;
using System.Windows.Forms;

namespace HornsModManager
{
    static class Program
    {
        [STAThread]
        static int Main(string[] args)
        {
            if (args.Length > 0 && args[0] == "--selftest") return SelfTest.Run(args.Length > 1 ? args[1] : null);
            if (args.Length > 2 && args[0] == "--shot") return Shot(args[1], args[2], args.Length > 3 ? args[3] : null);

            Updater.CleanUp();
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.Run(new MainForm());
            return 0;
        }

        // Dev check: renders the window for a given game folder to a PNG, off screen, without saving the folder choice.
        static int Shot(string gameDir, string png, string view)
        {
            Application.EnableVisualStyles();
            Form f = view == "maker" ? (Form)new MakeSpawnableForm() : new MainForm(gameDir, view == "spawnables" ? 1 : view == "mountains" ? 2 : 0);
            f.StartPosition = FormStartPosition.Manual; f.Location = new System.Drawing.Point(-3000, -3000); f.ShowInTaskbar = false;
            f.Shown += (s, e) =>
            {
                Application.DoEvents();
                using (var bmp = new System.Drawing.Bitmap(f.Width, f.Height))
                {
                    f.DrawToBitmap(bmp, new System.Drawing.Rectangle(0, 0, f.Width, f.Height));
                    bmp.Save(png, System.Drawing.Imaging.ImageFormat.Png);
                }
                f.Close();
            };
            Application.Run(f);
            return 0;
        }
    }
}
