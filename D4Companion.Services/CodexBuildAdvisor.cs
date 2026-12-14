using System.Diagnostics;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;

namespace D4Companion.Services;

public static class CodexBuildAdvisor
{
    public sealed record Installation(string Launcher, IReadOnlyList<string> PrefixArguments);

    public static Installation? FindInstallation()
    {
        string? distro = Environment.GetEnvironmentVariable("D4COMPANION_CODEX_WSL_DISTRO");
        string? linuxPath = Environment.GetEnvironmentVariable("D4COMPANION_CODEX_WSL_PATH");
        if (!string.IsNullOrWhiteSpace(distro) && linuxPath?.StartsWith('/') == true)
        {
            string wsl = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), "wsl.exe");
            if (IsExecutable(wsl))
                return new Installation(wsl, ["--distribution", distro, "--cd", "/tmp", "--exec", linuxPath]);
        }

        string? native = FindExecutable();
        if (native != null)
            return new Installation(native, []);

        // WSL non-interactive shells do not load nvm. Resolve the native binary there.
        string launcher = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), "wsl.exe");
        if (!IsExecutable(launcher) || !string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("D4COMPANION_CODEX_EXE")))
            return null;
        const string run = """
            if command -v codex >/dev/null 2>&1; then exec codex "$@"; fi
            for cli in "$HOME"/.nvm/versions/node/*/lib/node_modules/@openai/codex/node_modules/@openai/codex-linux-*/vendor/*/bin/codex; do
              if [ -x "$cli" ]; then exec "$cli" "$@"; fi
            done
            exit 127
            """;
        return new Installation(launcher, ["--cd", "/tmp", "--exec", "/bin/sh", "-c", run.ReplaceLineEndings("\n"), "codex"]);
    }

    private static string? FindExecutable()
    {
        string? configured = Environment.GetEnvironmentVariable("D4COMPANION_CODEX_EXE");
        if (!string.IsNullOrWhiteSpace(configured))
            return IsExecutable(configured) ? configured : null;

        foreach (var directory in (Environment.GetEnvironmentVariable("PATH") ?? "").Split(Path.PathSeparator))
        {
            if (!Path.IsPathFullyQualified(directory))
                continue;
            string path = Path.Combine(directory, "codex.exe");
            if (IsExecutable(path))
                return path;
        }
        return null;
    }

    private static bool IsExecutable(string path) => Path.IsPathFullyQualified(path)
        && string.Equals(Path.GetExtension(path), ".exe", StringComparison.OrdinalIgnoreCase) && File.Exists(path);

    private static string FormatStderrSummary(string stderr)
    {
        if (string.IsNullOrWhiteSpace(stderr))
            return string.Empty;
        string singleLine = Regex.Replace(stderr, @"\s+", " ").Trim();
        singleLine = Regex.Replace(singleLine, @"[A-Za-z]:\\[^\s]+|/home/[^\s]+|/mnt/[^\s]+", "[path]");
        return singleLine.Length <= 220 ? singleLine : singleLine[..220] + "...";
    }

    public static async Task<BuildAdviceAnswer> AskAsync(Installation installation, string prompt, CancellationToken cancellationToken)
    {
        if (!IsExecutable(installation.Launcher))
            throw new FileNotFoundException("Codex executable is unavailable.");

        var workspace = Directory.CreateTempSubdirectory("d4-advice-");
        try
        {
            var start = new ProcessStartInfo(installation.Launcher)
            {
                WorkingDirectory = workspace.FullName,
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardInput = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                StandardInputEncoding = new UTF8Encoding(false),
                StandardOutputEncoding = Encoding.UTF8,
                StandardErrorEncoding = Encoding.UTF8
            };
            foreach (string argument in installation.PrefixArguments)
                start.ArgumentList.Add(argument);
            foreach (string argument in new[]
            {
                "exec", "--ephemeral", "--ignore-user-config", "--skip-git-repo-check", "--sandbox", "read-only",
                "--disable", "shell_tool", "--disable", "hooks", "-c", "approval_policy=\"never\"", "-c", "web_search=\"live\"", "-"
            })
                start.ArgumentList.Add(argument);

            using var process = Process.Start(start) ?? throw new InvalidOperationException("Could not start Codex.");
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeout.CancelAfter(TimeSpan.FromMinutes(6));
            try
            {
                var output = process.StandardOutput.ReadToEndAsync(timeout.Token);
                var errors = process.StandardError.ReadToEndAsync(timeout.Token);
                await process.StandardInput.WriteAsync(prompt.AsMemory(), timeout.Token);
                process.StandardInput.Close();
                await process.WaitForExitAsync(timeout.Token);
                string answer = (await output).Trim();
                string stderr = (await errors).Trim();
                if (process.ExitCode != 0 || answer.Length == 0)
                {
                    string reason = FormatStderrSummary(stderr);
                    throw new InvalidOperationException(string.IsNullOrEmpty(reason)
                        ? $"Codex exited with code {process.ExitCode}. Check the CLI login and configuration."
                        : $"Codex exited with code {process.ExitCode}: {reason}");
                }

                var sources = Regex.Matches(answer, @"https://[^\s\])>]+")
                    .Select(match => match.Value.TrimEnd('.', ',', '。'))
                    .Where(url => Uri.TryCreate(url, UriKind.Absolute, out var uri) && uri.Scheme == Uri.UriSchemeHttps)
                    .Distinct(StringComparer.Ordinal)
                    .Select(url => new BuildAdviceSource(url, url)).ToArray();
                return new BuildAdviceAnswer(answer, sources);
            }
            finally
            {
                if (!process.HasExited)
                {
                    try { process.Kill(entireProcessTree: true); }
                    catch (InvalidOperationException) { }
                    catch (System.ComponentModel.Win32Exception) { }
                }
            }
        }
        finally
        {
            try { workspace.Delete(recursive: false); }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }
    }
}
