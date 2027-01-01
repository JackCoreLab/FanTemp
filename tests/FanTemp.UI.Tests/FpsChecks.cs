// SPDX-License-Identifier: GPL-3.0-only
using FanTemp.src.SystemServices;
using System.Security.Cryptography;

internal static class FpsChecks
{
    public static void Run(Action<bool, string> check)
    {
        CheckCollector(check);
        // Feed the same ten-column format used by the bundled console collector.
        // No native windows, subprocesses or tracing sessions are needed.
        var samples = new FpsSamples();
        void Frames(string name, int pid, ulong chain, int fps, int second = 0, long tick = 1000)
        {
            for (int i = 0; i <= fps; i++)
            {
                string row = FormattableString.Invariant(
                    $"{name},{pid},0x{chain:X16},DXGI,0,0,0,{second + (double)i / fps:F6},0.01,{1000d / fps:F3}");
                samples.Add(row, tick); // stdout may deliver all these events in a burst
            }
        }

        samples.Add("Application,ProcessID,SwapChainAddress,Runtime,SyncInterval,PresentFlags,Dropped,TimeInSeconds,msInPresentAPI,msBetweenPresents", 1000);
        samples.Add("Game.exe,12,0x1", 1000);
        samples.Add("Game.exe,12,0x1,DXGI,0,0,0,NaN,0,16", 1000);
        samples.Add("Game.exe,12,0x1,DXGI,0,0,0,Infinity,0,16", 1000);
        samples.Add("Game.exe,12,0x1,DXGI,0,0,0,0.1,0,16", 1000);
        check(samples.GetFps(12, 0, 1000) == null, "invalid rows and isolated frames yield no FPS");

        Frames("Racing, Deluxe.exe", 108, 0xA6, 72);
        check(samples.GetFps(108, 0, 1000) == 72, "commas in an application name preserve the PID and frame time");
        Frames("Arcade.exe", 100, 0xA5, 60);
        Frames("Arcade.exe", 100, 0xB6, 30);
        Frames("background.exe", 101, 0xA5, 240);
        Frames("FanTemp.exe", 104, 0xE9, 60);
        check(samples.GetFps(100, 0, 1000) == 60, "A-prefixed foreground process, no chain or background summation");
        using var self = System.Diagnostics.Process.GetCurrentProcess();
        check(samples.GetFps(self.Id, 0, 1000) == 60, "settings keep the live foreground target");
        check(samples.GetFps(101, 0, 1000) == 240, "switching foreground selects the new PID");
        check(samples.GetFps(105, 0, 1000) == null && samples.GetFps(0, 101, 1000) == null,
            "no matching active application never falls back to the fastest background task");
        check(samples.GetFps(104, 0, 1000) == null, "the monitor never counts itself");
        check(samples.GetFps(105, 100, 1000) == 60 && samples.GetFps(100, 101, 1000) == 60,
            "focused child supplies frames only if active window lacks them");
        Frames("DWM.exe", 102, 0xC7, 75);
        Frames("explorer.exe", 103, 0xD8, 30);
        check(samples.GetFps(103, 0, 1000) == 30 && samples.GetFps(100, 0, 1000) == 60,
            "foreground desktop applications and games precede the compositor");
        check(samples.GetFps(105, 0, 1000) == 75 && samples.GetFps(0, 0, 1000) == 75,
            "DWM actual frame events cover document windows and the desktop");
        check(samples.GetFps(105, 0, 2501) == null, "do not retain stale desktop frames");

        Frames("Arcade.exe", 100, 0xA5, 90, second: 1, tick: 2000);
        check(samples.GetFps(100, 0, 2000) == 90, "latest second uses present times, not pipe throughput");
        check(samples.GetFps(100, 0, 3501) == null, "idle application has no stale FPS");
        samples.Expire(8000);
        Frames("New.exe", 100, 0xA5, 75, tick: 8001);
        check(samples.GetFps(100, 0, 8001) == 75, "expired identifiers can be reused");
        samples.Clear();
        check(samples.GetFps(100, 0, 8002) == null, "stopped session clears its samples");
    }

    private static void CheckCollector(Action<bool, string> check)
    {
        string root = Path.Combine(AppContext.BaseDirectory, $"fps-test-{Guid.NewGuid():N}");
        string folder = Path.Combine(root, "PresentMon");
        string path = Path.Combine(folder, "PresentMon.exe");
        try
        {
            using var image = typeof(FpsCounter).Assembly.GetManifestResourceStream("FanTemp.PresentMon.exe")
                ?? throw new InvalidOperationException("PresentMon must be embedded in FanTemp.");
            using var sha = SHA256.Create();
            var expected = sha.ComputeHash(image);
            using (var first = FpsCounter.OpenPresentMon(root))
            {
                check(first.Name == path && sha.ComputeHash(first).SequenceEqual(expected),
                    "the collector is extracted from the embedded image into the requested directory");
                using var second = FpsCounter.OpenPresentMon(root);
                check(second.Name == path, "reuse a verified collector while another reader holds it open");
                bool protectedFile = false;
                try { using var write = File.Open(path, FileMode.Open, FileAccess.Write, FileShare.ReadWrite); }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { protectedFile = true; }
                check(protectedFile, "the verified collector stays protected against concurrent changes");
            }

            // Preserve the byte count so only the checksum reveals the change.
            using (var edit = File.Open(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
            {
                int firstByte = edit.ReadByte();
                edit.Position = 0;
                edit.WriteByte((byte)(firstByte ^ 1));
            }
            using (var locked = File.OpenRead(path))
            {
                bool refused = false;
                try { using var invalid = FpsCounter.OpenPresentMon(root); }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { refused = true; }
                check(refused && Directory.GetFiles(folder).Length == 1,
                    "a locked corrupt collector is never returned and no partial file remains");
            }
            using var repaired = FpsCounter.OpenPresentMon(root);
            check(sha.ComputeHash(repaired).SequenceEqual(expected), "restore a corrupt collector after it is unlocked");
        }
        finally
        {
            if (File.Exists(path)) File.Delete(path);
            if (Directory.Exists(folder)) Directory.Delete(folder);
            if (Directory.Exists(root)) Directory.Delete(root);
        }
    }
}
