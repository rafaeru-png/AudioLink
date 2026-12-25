using System.Diagnostics;
using System.Security.Cryptography;
using System.Text;
using AudioLink.Core.Models;

namespace AudioLink.Windows;

/// <summary>
/// Descoberta de aplicativos para o seletor. Ela produz identidade e
/// agrupamento; não captura áudio e não substitui Process Loopback.
/// </summary>
public sealed class ProcessSourceCatalog
{
    private static readonly HashSet<string> ExcludedProcessNames = new(StringComparer.OrdinalIgnoreCase)
    {
        "audiodg",
        "backgroundtaskhost",
        "conhost",
        "crashpad_handler",
        "csrss",
        "dllhost",
        "dwm",
        "explorer",
        "fontdrvhost",
        "idle",
        "lsass",
        "msedgewebview2",
        "runtimebroker",
        "searchapp",
        "searchhost",
        "services",
        "sihost",
        "smss",
        "spoolsv",
        "startmenuexperiencehost",
        "svchost",
        "system",
        "taskhostw",
        "textinputhost",
        "werfault",
        "wermgr",
        "wininit",
        "winlogon",
    };

    private static readonly Dictionary<string, string> FriendlyNames = new(StringComparer.OrdinalIgnoreCase)
    {
        ["chrome"] = "Google Chrome",
        ["reaper"] = "REAPER",
        ["fl64"] = "FL Studio",
        ["fl"] = "FL Studio",
    };

    /// <summary>
    /// Descobre aplicativos do usuário na sessão atual.
    /// A opção windowless é deliberada: só deve ser usada por um fluxo manual
    /// ou avançado, pois o modo normal prioriza aplicativos com janela.
    /// </summary>
    public IReadOnlyList<SourceDescriptor> Discover(bool includeWindowless = false)
    {
        if (!OperatingSystem.IsWindows())
        {
            return Array.Empty<SourceDescriptor>();
        }

        using var currentProcess = Process.GetCurrentProcess();
        var currentPid = currentProcess.Id;
        var currentSession = currentProcess.SessionId;
        var grouped = new Dictionary<string, MutableSource>(StringComparer.OrdinalIgnoreCase);

        foreach (var process in Process.GetProcesses())
        {
            using (process)
            {
                try
                {
                    if (process.Id == currentPid || process.SessionId != currentSession)
                    {
                        continue;
                    }

                    var processName = process.ProcessName;
                    if (string.IsNullOrWhiteSpace(processName) ||
                        ExcludedProcessNames.Contains(processName))
                    {
                        continue;
                    }

                    var hasWindow = process.MainWindowHandle != IntPtr.Zero;
                    if (!includeWindowless && !hasWindow)
                    {
                        continue;
                    }

                    var executablePath = TryGetExecutablePath(process);
                    var startTimeUtc = TryGetStartTimeUtc(process);
                    var groupKey = BuildGroupKey(processName, executablePath);

                    if (!grouped.TryGetValue(groupKey, out var source))
                    {
                        source = new MutableSource(
                            groupKey,
                            FriendlyNames.GetValueOrDefault(processName, processName));
                        grouped.Add(groupKey, source);
                    }

                    source.ProcessIds.Add(process.Id);
                    source.ProcessInstances.Add(new ProcessInstanceIdentity(
                        process.Id,
                        startTimeUtc,
                        executablePath));
                    source.HasVisibleWindow |= hasWindow;
                }
                catch (Exception ex) when (IsTransientProcessError(ex))
                {
                    // Processos que terminam ou ficam protegidos durante a
                    // enumeração não podem derrubar o refresh.
                }
            }
        }

        return grouped.Values
            .OrderBy(source => source.DisplayName, StringComparer.CurrentCultureIgnoreCase)
            .Select(source => new SourceDescriptor(
                BuildStableId(source.Key),
                source.DisplayName,
                SourceKind.Application,
                source.ProcessIds.ToArray(),
                source.HasVisibleWindow,
                null,
                null,
                source.ProcessInstances.ToArray()))
            .ToArray();
    }

    private static string BuildGroupKey(string processName, string? executablePath)
    {
        var normalizedPath = NormalizePath(executablePath);
        return normalizedPath is null
            ? $"name:{processName.ToLowerInvariant()}"
            : $"path:{normalizedPath}";
    }

    private static string BuildStableId(string groupKey)
    {
        var digest = SHA256.HashData(Encoding.UTF8.GetBytes(groupKey));
        return $"process:{Convert.ToHexString(digest[..12]).ToLowerInvariant()}";
    }

    private static string? NormalizePath(string? path)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            return null;
        }

        try
        {
            return Path.GetFullPath(path)
                .TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)
                .ToLowerInvariant();
        }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException)
        {
            return path.Trim().ToLowerInvariant();
        }
    }

    private static string? TryGetExecutablePath(Process process)
    {
        try
        {
            var path = process.MainModule?.FileName;
            return string.IsNullOrWhiteSpace(path) ? null : path;
        }
        catch (Exception ex) when (IsTransientProcessError(ex))
        {
            return null;
        }
    }

    private static DateTime? TryGetStartTimeUtc(Process process)
    {
        try
        {
            return process.StartTime.ToUniversalTime();
        }
        catch (Exception ex) when (IsTransientProcessError(ex))
        {
            return null;
        }
    }

    private static bool IsTransientProcessError(Exception ex) =>
        ex is InvalidOperationException
            or System.ComponentModel.Win32Exception
            or NotSupportedException
            or System.Security.SecurityException;

    private sealed class MutableSource(string key, string displayName)
    {
        public string Key { get; } = key;
        public string DisplayName { get; } = displayName;
        public List<int> ProcessIds { get; } = [];
        public List<ProcessInstanceIdentity> ProcessInstances { get; } = [];
        public bool HasVisibleWindow { get; set; }
    }
}
