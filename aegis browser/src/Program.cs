using System;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace AegisBrowser
{
    static class Program
    {
        [DllImport("user32.dll")]
        private static extern bool SetProcessDPIAware();

        [STAThread]
        static void Main(string[] args)
        {
            try { SetProcessDPIAware(); } catch { }
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);

            bool incognito = false;
            string initialUrl = null;
            if (args != null)
            {
                foreach (string a in args)
                {
                    if (a == "--incognito" || a == "--private") incognito = true;
                    else if (a.StartsWith("http://", StringComparison.OrdinalIgnoreCase) ||
                             a.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
                        initialUrl = a;
                }
            }

            Application.Run(new MainForm(incognito, initialUrl));
        }
    }
}
