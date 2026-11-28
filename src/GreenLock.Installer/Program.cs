using System;
using System.IO;
using System.Windows.Forms;

namespace GreenLock.Installer;

static class Program
{
    [STAThread]
    static void Main(string[] args)
    {
        System.Windows.Forms.Application.EnableVisualStyles();
        System.Windows.Forms.Application.SetCompatibleTextRenderingDefault(false);

        bool silent = false;
        foreach (string arg in args)
        {
            if (arg.Equals("/S", StringComparison.OrdinalIgnoreCase) ||
                arg.Equals("--silent", StringComparison.OrdinalIgnoreCase) ||
                arg.Equals("-s", StringComparison.OrdinalIgnoreCase))
            {
                silent = true;
            }
        }

        if (silent)
        {
            try
            {
                InstallEngine.ExecuteInstallAsync((_, _) => { }, launchWhenDone: false).GetAwaiter().GetResult();
            }
            catch (Exception ex)
            {
                try
                {
                    File.WriteAllText(Path.Combine(Path.GetTempPath(), "greenlock_install_error.log"), ex.ToString());
                }
                catch { }
            }
            return;
        }

        System.Windows.Forms.Application.Run(new InstallerForm());
    }
}
