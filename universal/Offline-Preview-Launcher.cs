using System;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Security.Principal;
using System.Windows.Forms;
[assembly: AssemblyTitle("OrcaSlicer Persian Help Launcher")]
[assembly: AssemblyCompany("Omid Taheri (coolboysalam)")]
[assembly: AssemblyProduct("OrcaSlicer Persian Help Universal")]
[assembly: AssemblyFileVersion("4.0.0.8")]
[assembly: AssemblyVersion("4.0.0.8")]
internal static class OfflinePreviewLauncher
{
    [STAThread]
    private static int Main(string[] args)
    {
        bool test = args.Length == 1 && args[0] == "--self-test";
        string root = AppDomain.CurrentDomain.BaseDirectory;
        string log = Path.Combine(root, "launcher.log");
        try
        {
            if (args.Length != 0 && !test) throw new ArgumentException("Unsupported argument.");
            using (var identity = WindowsIdentity.GetCurrent())
                if (!test && new WindowsPrincipal(identity).IsInRole(WindowsBuiltInRole.Administrator))
                    throw new InvalidOperationException("Run the launcher as a normal user, not as administrator.");
            string script = Path.Combine(root, "Offline-Preview-GUI.ps1");
            foreach (string file in new[] {"Offline-Preview-GUI.ps1", "Detect-OrcaSlicer.ps1", "Install-Universal.ps1", "manifest.json"})
                if (!File.Exists(Path.Combine(root,file))) throw new FileNotFoundException("Missing installed file: " + file);
            var info = new ProcessStartInfo {
                FileName = Path.Combine(Environment.SystemDirectory, @"WindowsPowerShell\v1.0\powershell.exe"),
                Arguments = "-NoLogo -NoProfile -NonInteractive -STA -File \"" + script + "\"" + (test ? " -SelfTest" : ""),
                WorkingDirectory = root, UseShellExecute = false, CreateNoWindow = true,
                RedirectStandardOutput = true, RedirectStandardError = true
            };
            using (var p = new Process())
            {
                p.StartInfo = info;
                var output = new System.Text.StringBuilder();
                p.OutputDataReceived += delegate(object sender, DataReceivedEventArgs e) { if(e.Data != null) lock(output) output.AppendLine(e.Data); };
                p.ErrorDataReceived += delegate(object sender, DataReceivedEventArgs e) { if(e.Data != null) lock(output) output.AppendLine(e.Data); };
                if (!p.Start()) throw new InvalidOperationException("PowerShell could not start.");
                p.BeginOutputReadLine();
                p.BeginErrorReadLine();
                if (test && !p.WaitForExit(60000)) { p.Kill(); throw new TimeoutException("GUI self-test timed out."); }
                p.WaitForExit();
                File.WriteAllText(log, DateTime.Now.ToString("o") + Environment.NewLine + output.ToString());
                if (p.ExitCode != 0 || (test && !output.ToString().Contains("Bilingual control smoke test passed.")))
                    throw new InvalidOperationException("GUI launch failed. Exit code: " + p.ExitCode + "\n" + output.ToString());
            }
            return 0;
        }
        catch (Exception ex)
        {
            try { File.AppendAllText(log, Environment.NewLine + ex.ToString()); } catch {}
            if (!test) MessageBox.Show(ex.Message + "\n\nLog: " + log, "OrcaSlicer Persian Help", MessageBoxButtons.OK, MessageBoxIcon.Error);
            return 1;
        }
    }
}
