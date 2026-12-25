using System.Diagnostics;
using System.Text;

namespace Calcium.Services;

public record CommandResult(bool Success, string Output, string Error, int ExitCode);

public class PowerShellService
{
    public async Task<CommandResult> RunAsync(string script, int timeoutSeconds = 60)
    {
        if (string.IsNullOrWhiteSpace(script))
            return new CommandResult(false, "", "Empty command.", -1);

        // Suppress PowerShell progress CLIXML noise on stderr when using -EncodedCommand
        var wrapped = "$ProgressPreference = 'SilentlyContinue'\n" + script;
        var encoded = Convert.ToBase64String(Encoding.Unicode.GetBytes(wrapped));

        var psi = new ProcessStartInfo
        {
            FileName = "powershell.exe",
            Arguments = $"-NoProfile -NonInteractive -ExecutionPolicy Bypass -EncodedCommand {encoded}",
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            CreateNoWindow = true,
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8
        };

        using var process = new Process { StartInfo = psi };
        try
        {
            process.Start();
            var outputTask = process.StandardOutput.ReadToEndAsync();
            var errorTask = process.StandardError.ReadToEndAsync();

            using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(timeoutSeconds));
            await process.WaitForExitAsync(cts.Token);

            var output = (await outputTask).Trim();
            var error = (await errorTask).Trim();

            return new CommandResult(process.ExitCode == 0, output, error, process.ExitCode);
        }
        catch (OperationCanceledException)
        {
            try { process.Kill(true); } catch { }
            return new CommandResult(false, "", $"Command timed out after {timeoutSeconds}s.", -1);
        }
        catch (Exception ex)
        {
            return new CommandResult(false, "", ex.Message, -1);
        }
    }

    public async Task<bool> CheckBoolAsync(string script)
    {
        var wrapped = $"if ({script}) {{ 'TRUE' }} else {{ 'FALSE' }}";
        var res = await RunAsync(wrapped, 20);
        return res.Success && res.Output.Contains("TRUE", StringComparison.OrdinalIgnoreCase);
    }

    public Task<CommandResult> CreateRestorePointAsync(string description = "Calcium Backup")
    {
        var script = $"Enable-ComputerRestore -Drive 'C:\\' -ErrorAction SilentlyContinue; Checkpoint-Computer -Description '{description}' -RestorePointType 'MODIFY_SETTINGS'";
        return RunAsync(script, 120);
    }
}
