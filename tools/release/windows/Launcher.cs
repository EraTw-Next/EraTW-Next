using System;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Threading;
using System.Windows.Forms;

internal static class Program
{
    private const string Title = "EraTW-Next";
    private const string StartupChannel = "ERATW_STARTUP_STATUS";

    [STAThread]
    private static int Main(string[] args)
    {
        if (args.Length > 1 || (args.Length == 1 && args[0] != "--check")) return 2;
        bool checkOnly = args.Length == 1;
        try
        {
            string root = AppDomain.CurrentDomain.BaseDirectory;
            string runtime = Path.Combine(root, "runtime");
            string python = Path.Combine(runtime, "python", "python.exe");
            string runner = Path.Combine(runtime, "tools", "run_mounted_trial.py");
            var start = new ProcessStartInfo(python,
                "-I -B -X utf8 \"" + runner + "\" --bundle ." + (checkOnly ? " --check" : ""));
            start.WorkingDirectory = root;
            start.UseShellExecute = false;
            start.CreateNoWindow = true;
            start.EnvironmentVariables["DOTNET_ROOT"] = Path.Combine(runtime, "dotnet");
            start.EnvironmentVariables["DOTNET_ROOT_X64"] = Path.Combine(runtime, "dotnet");
            start.EnvironmentVariables["DOTNET_MULTILEVEL_LOOKUP"] = "0";
            if (checkOnly)
            {
                using (Process process = Process.Start(start))
                {
                    process.WaitForExit();
                    return process.ExitCode;
                }
            }

            start.EnvironmentVariables[StartupChannel] = "1";
            start.RedirectStandardOutput = true;
            start.RedirectStandardError = true;
            start.StandardOutputEncoding = Encoding.UTF8;
            start.StandardErrorEncoding = Encoding.UTF8;
            Application.EnableVisualStyles();

            using (var process = new Process { StartInfo = start })
            using (var window = new Form())
            using (var status = new Label())
            using (var activity = new ProgressBar())
            using (var timer = new System.Windows.Forms.Timer())
            {
                window.Text = Title;
                window.StartPosition = FormStartPosition.CenterScreen;
                window.ClientSize = new System.Drawing.Size(420, 88);
                window.FormBorderStyle = FormBorderStyle.FixedDialog;
                window.MaximizeBox = false;
                status.Text = "正在检查试玩安装与运行组件…";
                status.Dock = DockStyle.Fill;
                status.TextAlign = System.Drawing.ContentAlignment.MiddleCenter;
                activity.Style = ProgressBarStyle.Marquee;
                activity.Dock = DockStyle.Bottom;
                window.Controls.Add(status);
                window.Controls.Add(activity);

                string phase = null;
                string errorDetail = null;
                process.OutputDataReceived += (sender, line) =>
                {
                    switch (line.Data)
                    {
                        case "ERATW_STARTUP:preparing-session":
                        case "ERATW_STARTUP:verifying-session":
                        case "ERATW_STARTUP:starting-godot":
                            Interlocked.Exchange(ref phase, line.Data);
                            break;
                    }
                };
                process.ErrorDataReceived += (sender, line) =>
                {
                    if (!string.IsNullOrWhiteSpace(line.Data))
                        Interlocked.Exchange(ref errorDetail, line.Data.Substring(0, Math.Min(500, line.Data.Length)));
                };
                window.FormClosing += (sender, closing) =>
                {
                    // Closing a status window must not terminate the child or its save publication.
                    if (closing.CloseReason == CloseReason.UserClosing && !process.HasExited)
                    {
                        closing.Cancel = true;
                        window.Hide();
                    }
                };
                timer.Interval = 125;
                timer.Tick += (sender, tick) =>
                {
                    if (process.HasExited)
                    {
                        timer.Stop();
                        window.Close();
                        return;
                    }
                    switch (Interlocked.Exchange(ref phase, null))
                    {
                        case "ERATW_STARTUP:preparing-session":
                            status.Text = "正在准备独立游戏会话…";
                            break;
                        case "ERATW_STARTUP:verifying-session":
                            status.Text = "正在核对会话内容与存档副本…";
                            break;
                        case "ERATW_STARTUP:starting-godot":
                            // Handoff, not a promise that the engine has painted a frame.
                            window.Hide();
                            break;
                    }
                };

                process.Start();
                process.BeginOutputReadLine();
                process.BeginErrorReadLine();
                timer.Start();
                Application.Run(window);
                process.WaitForExit();
                int code = process.ExitCode;
                if (code != 0)
                {
                    string detail = Interlocked.Exchange(ref errorDetail, null);
                    MessageBox.Show("游戏退出，代码 " + code + "。请检查安装目录和运行环境，并保留存档。" +
                        (detail == null ? "" : Environment.NewLine + Environment.NewLine + detail),
                        Title, MessageBoxButtons.OK, MessageBoxIcon.Error);
                }
                return code;
            }
        }
        catch (Exception error)
        {
            if (!checkOnly) MessageBox.Show(error.Message, Title, MessageBoxButtons.OK, MessageBoxIcon.Error);
            return 1;
        }
    }
}
