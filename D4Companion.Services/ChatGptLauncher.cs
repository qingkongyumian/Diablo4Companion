using System.Diagnostics;
using System.IO;
using System.Text.RegularExpressions;

namespace D4Companion.Services;

public static class ChatGptLauncher
{
    public static async Task<bool> OpenAsync()
    {
        string system = Environment.GetFolderPath(Environment.SpecialFolder.System);
        string powershell = Path.Combine(system, "WindowsPowerShell", "v1.0", "powershell.exe");
        var start = new ProcessStartInfo(powershell)
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true
        };
        foreach (string argument in new[]
        {
            "-NoProfile", "-NonInteractive", "-Command",
            "Get-StartApps | Where-Object { $_.AppID -match '^OpenAI\\.ChatGPT[^!]*!' } | Select-Object -First 1 -ExpandProperty AppID"
        })
            start.ArgumentList.Add(argument);

        string? id = null;
        try
        {
            using var lookup = Process.Start(start);
            if (lookup != null)
            {
                using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(8));
                try
                {
                    var output = lookup.StandardOutput.ReadToEndAsync(timeout.Token);
                    var errors = lookup.StandardError.ReadToEndAsync(timeout.Token);
                    await lookup.WaitForExitAsync(timeout.Token);
                    if (lookup.ExitCode == 0)
                        id = (await output).Trim();
                    await errors;
                }
                catch (OperationCanceledException)
                {
                    if (!lookup.HasExited)
                        lookup.Kill(entireProcessTree: true);
                }
            }
        }
        catch (System.ComponentModel.Win32Exception)
        {
            // If Windows app discovery is unavailable, the web client is still usable.
        }

        if (id != null && Regex.IsMatch(id, @"^OpenAI\.ChatGPT[\w.\-]*![\w.\-]+$", RegexOptions.IgnoreCase))
        {
            var launch = new ProcessStartInfo(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "explorer.exe"))
            {
                UseShellExecute = false,
                CreateNoWindow = true
            };
            launch.ArgumentList.Add("shell:AppsFolder\\" + id);
            Process.Start(launch)?.Dispose();
            return true;
        }

        Process.Start(new ProcessStartInfo("https://chatgpt.com/") { UseShellExecute = true })?.Dispose();
        return false;
    }
}
