using System;
using System.Diagnostics;
using System.IO;
using System.Windows.Forms;
class Launcher {
    [STAThread] static void Main() {
        try {
            string root = Path.GetFullPath(AppDomain.CurrentDomain.BaseDirectory);
            string expected = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86), "OrcaPersianHelpUniversal");
            if (!String.Equals(root.TrimEnd('\\'), expected, StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("Run the installed launcher from Program Files.");
            string script = Path.Combine(root, "Launch-Preview.ps1");
            var p = new ProcessStartInfo {
                FileName = Path.Combine(Environment.SystemDirectory, @"WindowsPowerShell\v1.0\powershell.exe"),
                Arguments = "-NoProfile -ExecutionPolicy Bypass -WindowStyle Hidden -STA -File \"" + script + "\"",
                WorkingDirectory = root, UseShellExecute = true, Verb = "runas"
            };
            Process.Start(p);
        } catch (System.ComponentModel.Win32Exception e) {
            if (e.NativeErrorCode != 1223) MessageBox.Show(e.Message, "Universal V4");
        } catch (Exception e) { MessageBox.Show(e.Message, "Universal V4"); }
    }
}
