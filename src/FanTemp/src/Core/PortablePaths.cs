using System;
using System.IO;

namespace FanTemp;

internal static class PortablePaths
{
    private static string? _dataDirectory;
    internal static string DataDirectory => _dataDirectory ?? throw new InvalidOperationException("Data directory not initialized.");
    internal static string Settings => Path.Combine(DataDirectory, "settings.json");
    internal static string HardwareHistory => Path.Combine(DataDirectory, "HardwareHistory.json");
    internal static string TrafficHistory => Path.Combine(DataDirectory, "TrafficHistory.json");
    internal static string ErrorLog => Path.Combine(DataDirectory, "FanTemp_Error.log");

    // Set once at startup, before any service caches a file name.
    internal static void Initialize(string localAppData)
    {
        if (_dataDirectory != null) throw new InvalidOperationException("Data directory already initialized.");
        if (string.IsNullOrWhiteSpace(localAppData) || !Path.IsPathRooted(localAppData))
            throw new DirectoryNotFoundException("LocalApplicationData is unavailable.");
        _dataDirectory = Path.Combine(localAppData, "FanTemp");
        try { Directory.CreateDirectory(_dataDirectory); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            System.Diagnostics.Debug.WriteLine(ex.Message);
        }
    }

    internal static void CommitFile(string temporary, string destination)
    {
        if (File.Exists(destination)) File.Replace(temporary, destination, null);
        else File.Move(temporary, destination);
    }
}
