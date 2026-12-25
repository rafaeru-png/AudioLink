namespace AudioLink.Windows;

public readonly record struct ProcessLoopbackCapability(bool IsSupported, string Message);

public static class ProcessLoopbackCapabilityDetector
{
    public static ProcessLoopbackCapability Detect(int? buildNumber = null)
    {
        if (!OperatingSystem.IsWindows())
        {
            return new(false, "Process Loopback só pode ser validado em Windows.");
        }

        var build = buildNumber ?? Environment.OSVersion.Version.Build;
        return build >= 20348
            ? new(true, $"Windows build {build}: a API pode ser investigada em runtime.")
            : new(false, $"Windows build {build}: inferior ao mínimo documentado 20348 para Process Loopback.");
    }
}
