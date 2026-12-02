using System.Diagnostics;

namespace MiniAiAgent.Tools
{
    public class GitTool
    {
        private readonly string _workingDirectory;

        public GitTool(string workingDirectory)
        {
            _workingDirectory = workingDirectory;
        }

        // Haalt de huidige status van gewijzigde bestanden op (git status -s)
        public string GetStatus()
        {
            var output = RunGitCommand("status -s");
            return string.IsNullOrWhiteSpace(output)
                ? "De working directory is schoon. Er zijn geen gewijzigde of nieuwe bestanden."
                : output;
        }

        // Haalt de exacte codewijzigingen op (git diff)
        public string GetDiff()
        {
            var output = RunGitCommand("diff");
            if (string.IsNullOrWhiteSpace(output))
            {
                // Controleer staged wijzigingen als unstaged leeg is
                output = RunGitCommand("diff --cached");
            }

            if (string.IsNullOrWhiteSpace(output))
            {
                return "Geen codewijzigingen (diff) gevonden.";
            }

            // Beperk de lengte om de contextlimiet van het lokale model te beschermen
            const int maxLength = 4000;
            if (output.Length > maxLength)
            {
                return output.Substring(0, maxLength) + "\n... [Diff ingekort vanwege lengte]";
            }

            return output;
        }

        // Voert een veilig, alleen-lezen Git-commando uit via een achtergrondproces
        private string RunGitCommand(string arguments)
        {
            try
            {
                var processInfo = new ProcessStartInfo
                {
                    FileName = "git",
                    Arguments = arguments,
                    WorkingDirectory = _workingDirectory,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true,
                    UseShellExecute = false,
                    CreateNoWindow = true
                };

                using var process = Process.Start(processInfo);
                if (process == null)
                {
                    return "ERROR: Kan het Git-proces niet starten.";
                }

                var output = process.StandardOutput.ReadToEnd();
                var error = process.StandardError.ReadToEnd();

                // Wacht maximaal 5 seconden om vastlopen te voorkomen
                if (!process.WaitForExit(5000))
                {
                    process.Kill();
                    return "ERROR: Git-commando duurde te lang (timeout).";
                }

                if (process.ExitCode != 0 && !string.IsNullOrWhiteSpace(error))
                {
                    return $"ERROR: Git-fout: {error.Trim()}";
                }

                return output.Trim();
            }
            catch (Exception ex)
            {
                return $"ERROR: Fout bij uitvoeren van Git: {ex.Message}";
            }
        }
        // Voegt alle wijzigingen toe en maakt een commit aan met het opgegeven bericht
        public string StageAndCommit(string message)
        {
            var addResult = RunGitCommandWithArgs("add", ".");
            if (addResult.StartsWith("ERROR:"))
            {
                return addResult;
            }

            return RunGitCommandWithArgs("commit", "-m", message);
        }

        // Voert een veilig Git-commando uit met aparte argumenten (voorkomt command injection)
        private string RunGitCommandWithArgs(params string[] args)
        {
            try
            {
                var processInfo = new ProcessStartInfo
                {
                    FileName = "git",
                    WorkingDirectory = _workingDirectory,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true,
                    UseShellExecute = false,
                    CreateNoWindow = true
                };

                foreach (var arg in args)
                {
                    processInfo.ArgumentList.Add(arg);
                }

                using var process = Process.Start(processInfo);
                if (process == null)
                {
                    return "ERROR: Kan het Git-proces niet starten.";
                }

                var output = process.StandardOutput.ReadToEnd();
                var error = process.StandardError.ReadToEnd();

                if (!process.WaitForExit(5000))
                {
                    process.Kill();
                    return "ERROR: Git-commando duurde te lang (timeout).";
                }

                if (process.ExitCode != 0)
                {
                    var details = !string.IsNullOrWhiteSpace(error) ? error.Trim() : output.Trim();
                    return $"ERROR: Git-fout: {details}";
                }

                return string.IsNullOrWhiteSpace(output) ? "OK" : output.Trim();
            }
            catch (Exception ex)
            {
                return $"ERROR: Fout bij uitvoeren van Git: {ex.Message}";
            }
        }
    }
}