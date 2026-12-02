using System.ComponentModel;
using System.Diagnostics;
using System.Net;
using System.Security.Cryptography;
using System.Text.Json;
using HyperProsz;

internal static class UpdateAudit
{
    internal const string Notes = "## Polski\n- Nowy zasobnik\n\n## English\n- New notification area";

    internal static byte[] Metadata(string tag, long size, string sha, string? address = null, bool prerelease = false) =>
        JsonSerializer.SerializeToUtf8Bytes(new
        {
            tag_name = tag, draft = false, prerelease, body = Notes,
            assets = new[] { new { name = "hyperprosz.exe", state = "uploaded", size, digest = "sha256:" + sha,
                browser_download_url = address ?? $"{UpdateService.Repository}/releases/download/{tag}/hyperprosz.exe" } }
        });

    internal static async Task RunAsync(string previous, string candidate, string work, bool published, bool downloadOnly)
    {
        string folder = Path.GetFullPath(work);
        Directory.CreateDirectory(folder);
        string target = Path.Combine(folder, UpdateService.AssetName);
        string config = Path.Combine(folder, "config.ini");
        File.Copy(previous, target);
        var preferences = new AppSettings
        {
            Language = UiLanguage.English, Theme = AppTheme.Light, StartWithWindows = true,
            AutomaticUpdates = false, UpdateIntervalMinutes = 10080,
            LastUpdateCheck = DateTimeOffset.UtcNow.AddDays(-3),
            Announcements = new(enabled: false, excluded: [HardwareSignal.HeadsetVolume, HardwareSignal.QuadCastInput])
        };
        preferences.Save(config);
        File.WriteAllText(config, File.ReadAllText(config).Replace("IntervalMinutes=10080", "IntervalDays=7", StringComparison.Ordinal));
        string originalConfig = FileHash(config);
        var older = UpdateService.VersionOf(FileVersionInfo.GetVersionInfo(previous));
        var version = UpdateService.VersionOf(FileVersionInfo.GetVersionInfo(candidate));
        string digest = FileHash(candidate);
        const string cdn = "https://release-assets.githubusercontent.com/hyperprosz-test";
        string redirectTo = cdn;
        byte[] binary = await File.ReadAllBytesAsync(candidate);
        byte[] download = binary;
        string tag = $"v{version.ToString(version.Build == 0 ? 2 : 3)}";
        string asset = $"{UpdateService.Repository}/releases/download/{tag}/hyperprosz.exe";
        byte[] metadata = Metadata(tag, binary.Length, digest);

        using var http = published
            ? new HttpClient(new HttpClientHandler { AllowAutoRedirect = false, UseCookies = false })
            : new HttpClient(new Fixture(request =>
            {
                if (request.RequestUri?.Host == "api.github.com")
                    return new(HttpStatusCode.OK) { Content = new ByteArrayContent(metadata) };
                if (request.RequestUri?.AbsoluteUri == asset)
                    return new(HttpStatusCode.Found) { Headers = { Location = new(redirectTo) } };
                if (request.RequestUri?.AbsoluteUri == cdn)
                    return new(HttpStatusCode.OK) { Content = new ByteArrayContent(download) };
                throw new InvalidOperationException("Unexpected update request.");
            }));

        using var deadline = new CancellationTokenSource(TimeSpan.FromMinutes(4));
        var cancellation = deadline.Token;
        var service = new UpdateService(target, older, http);
        string rollbackTarget = Path.Combine(folder, "rollback", UpdateService.AssetName);
        try
        {
            var release = await service.CheckAsync(cancellation) ?? throw new InvalidOperationException("No update offered.");
            Require(release.Version == version && release.Sha256.Equals(digest, StringComparison.OrdinalIgnoreCase),
                "Offer matches the version and SHA-256 of the verified package.");
            if (published)
            {
                Require(await new UpdateService(target, version, http).CheckAsync(cancellation) is null,
                    "The latest version does not offer another update.");
                Require(release.NotesFor(false).Contains("hyperprosz", StringComparison.OrdinalIgnoreCase) &&
                    release.NotesFor(true).Contains("hyperprosz", StringComparison.OrdinalIgnoreCase),
                    "The public release includes update notes for both languages.");
            }
            else
            {
                redirectTo = "https://example.org/unexpected.exe";
                await ExpectInvalid(() => service.DownloadAsync(release, null, cancellation));
                redirectTo = cdn;
                download = binary[..^1];
                await ExpectInvalid(() => service.DownloadAsync(release, null, cancellation));
                download = (byte[])binary.Clone();
                download[^1] ^= 1;
                await ExpectInvalid(() => service.DownloadAsync(release, null, cancellation));
                download = binary;
                try
                {
                    await service.DownloadAsync(release, null, new CancellationToken(canceled: true));
                    throw new InvalidOperationException("Accepted a canceled download.");
                }
                catch (OperationCanceledException) { }
                Require(!Directory.EnumerateFiles(folder, ".hyperprosz-update-*").Any(),
                    "Rejected downloads leave no staging files.");
                Console.WriteLine("OK  Odrzucono podmieniony hash, rozmiar i obce przekierowanie. Anulowanie posprzątało pliki.");
            }

            var progress = new ProgressLog();
            string staged = await service.DownloadAsync(release, progress, cancellation);
            Require(progress.Values.SequenceEqual(Enumerable.Range(0, 101)) && FileHash(staged) == digest,
                "The downloaded executable matches the verified package and reports progress.");
            Console.WriteLine($"OK  {(published ? "GitHub publiczny" : "Serwer testowy")}: {release.Version}, {release.Size} bajtów, SHA-256 {digest}.");

            if (downloadOnly)
            {
                File.Delete(staged);
                Require(FileHash(target) == FileHash(previous) && FileHash(config) == originalConfig,
                    "The test download leaves the installed executable and INI intact.");
                Console.WriteLine("OK  Zweryfikowano pobieranie przy uruchomionej kopii użytkownika. Testowe EXE i INI pozostały bez zmian.");
                if (!published)
                    await CheckRollback(rollbackTarget, previous, config, originalConfig, release, cancellation);
                return;
            }

            using (var app = Process.Start(new ProcessStartInfo(target, WindowsStartup.Argument) { UseShellExecute = false })!)
            using (var worker = StartWorker(target, staged, release, app))
            {
                await Task.Delay(1600, cancellation);
                app.Refresh();
                Require(!app.HasExited && app.MainWindowHandle == 0, "Windows startup runs without a main window.");
                await CheckSecondCopyAsync(target, candidate, config, Path.Combine(folder, "legacy-startup"), cancellation);
                Require(!worker.HasExited && File.Exists(staged) && FileHash(target) == FileHash(previous),
                    "The updater waits for the running EXE before replacing it.");
                app.Kill();
                await app.WaitForExitAsync(cancellation);
                await worker.WaitForExitAsync(cancellation);
                Require(worker.ExitCode == 0, $"The replacement helper returned {worker.ExitCode}.");
            }

            var restarted = FindFixture(target);
            using (restarted)
            {
                Require(restarted is not null && FileHash(target) == digest && FileHash(config) == originalConfig &&
                    !Directory.EnumerateFiles(folder, ".hyperprosz-update-*").Any(),
                    "The replacement preserves the exact INI and removes staging files.");
                string caption = $"What's changed in hyperprosz {ProductInfo.FormatReleaseVersion(version)}";
                if (version >= new Version(1, 0, 4, 0))
                {
                    using var notesDeadline = CancellationTokenSource.CreateLinkedTokenSource(cancellation);
                    notesDeadline.CancelAfter(TimeSpan.FromSeconds(6));
                    while (restarted!.MainWindowTitle != caption && !restarted.HasExited)
                    {
                        await Task.Delay(150, notesDeadline.Token);
                        restarted.Refresh();
                    }
                    Require(!restarted!.HasExited && restarted.MainWindowTitle == caption,
                        "The updated process shows the release-notes dialog while the main window stays hidden.");
                }
                else
                    Require(restarted!.MainWindowHandle == 0, "The replacement starts in the notification area.");
            }
            Console.WriteLine($"OK  {ProductInfo.FormatReleaseVersion(older)} → {ProductInfo.FormatReleaseVersion(version)}. Potwierdzono ponowny start i zachowano config.ini bajt w bajt.");
            await CheckSecondCopyAsync(target, candidate, config, Path.Combine(folder, "second-copy"), cancellation);
            StopFixture(target);

            if (!published)
                await CheckRollback(rollbackTarget, previous, config, originalConfig, release, cancellation);
        }
        finally
        {
            StopFixture(rollbackTarget);
            StopFixture(target);
        }
    }

    internal static void RunBackgroundTimer()
    {
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);
        var clock = Stopwatch.StartNew();
        var requests = new List<TimeSpan>();
        byte[] current = Metadata($"v{ProductInfo.Version.ToString(3)}", 1, new string('0', 64));
        using var http = new HttpClient(new Fixture(request =>
        {
            Require(request.RequestUri?.Host == "api.github.com", "The timer checks the same release endpoint.");
            requests.Add(clock.Elapsed);
            if (requests.Count == 1)
                throw new HttpRequestException("Simulated offline connection.");
            return new(HttpStatusCode.OK) { Content = new ByteArrayContent(current) };
        }));
        var updates = new UpdateService(Path.Combine(AppContext.BaseDirectory, UpdateService.AssetName), ProductInfo.Version, http);
        using var form = new MainForm(startHardware: false, settings: new AppSettings { UpdateIntervalMinutes = 1 },
            updates: updates, checkAtStartup: true);
        using var context = new ApplicationContext();
        form.FormClosed += (_, _) => context.ExitThread();
        Exception? failure = null;
        form.StartInTray();
        form.BeginInvoke(async () =>
        {
            try
            {
                using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(78));
                while (form.Settings.LastUpdateCheck is null)
                    await Task.Delay(150, deadline.Token);
                Require(!form.Visible && requests.Count == 2 && requests[0] < TimeSpan.FromSeconds(6) &&
                    requests[1] - requests[0] >= TimeSpan.FromSeconds(59),
                    "The hidden form retries once at the interval after a connection failure.");
                Console.WriteLine($"OK  Ukryte okno ponowiło kontrolę po {(requests[1] - requests[0]).TotalSeconds:F1} s. Pierwsza próba była offline.");
            }
            catch (Exception error) { failure = error; }
            finally { form.Close(); }
        });
        Application.Run(context);
        if (failure is not null)
            throw new InvalidOperationException("Background update timer audit failed.", failure);
    }

    private static async Task CheckSecondCopyAsync(string installed, string candidate, string config,
        string folder, CancellationToken cancellation)
    {
        using var first = FindFixture(installed) ?? throw new InvalidOperationException("Pierwsza kopia przestała działać.");
        Directory.CreateDirectory(folder);
        string secondExe = Path.Combine(folder, UpdateService.AssetName);
        File.Copy(candidate, secondExe);
        File.Copy(config, Path.Combine(folder, "config.ini"));
        using var second = Process.Start(new ProcessStartInfo(secondExe, WindowsStartup.Argument) { UseShellExecute = false })!;
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(cancellation);
        deadline.CancelAfter(TimeSpan.FromSeconds(6));
        try
        {
            await second.WaitForExitAsync(deadline.Token);
            Require(second.ExitCode == 0 && !first.HasExited,
                "Windows startup must not launch a second copy from another folder.");
            Console.WriteLine("OK  Druga kopia z innego folderu zakończyła się bez otwarcia okna. Pierwsza działa dalej w zasobniku.");
        }
        finally
        {
            if (!second.HasExited)
            {
                second.Kill();
                Require(second.WaitForExit(6000), "Próbna druga kopia została zamknięta.");
            }
        }
    }

    private static async Task CheckRollback(string target, string previous, string config, string configHash,
        ReleaseUpdate release, CancellationToken cancellation)
    {
        string folder = Path.GetDirectoryName(target)!;
        Directory.CreateDirectory(folder);
        File.Copy(previous, target);
        string rollbackConfig = Path.Combine(folder, "config.ini");
        File.Copy(config, rollbackConfig);
        string staged = Path.Combine(folder, $".hyperprosz-update-{Guid.NewGuid():N}.exe");
        await File.WriteAllTextAsync(staged, "Simulated invalid executable.", cancellation);
        var invalid = release with { Size = new FileInfo(staged).Length, Sha256 = FileHash(staged) };

        using var worker = StartWorker(target, staged, invalid);
        await worker.WaitForExitAsync(cancellation);
        Require(worker.ExitCode == 1 && FileHash(target) == FileHash(previous) && FileHash(rollbackConfig) == configHash &&
            !Directory.EnumerateFiles(folder, ".hyperprosz-update-*").Any(),
            "A failed restart rolls back the previous executable and keeps the settings.");
        Console.WriteLine("OK  Błąd startu przywrócił poprzedni EXE i pozostawił identyczny INI.");
    }

    private static Process StartWorker(string target, string stage, ReleaseUpdate update, Process? parent = null) =>
        Process.Start(UpdateInstaller.CreateStartInfo(target, stage, update, parent?.Id ?? int.MaxValue,
            parent?.StartTime.ToUniversalTime().Ticks ?? 0, "HyperProsz update test."))!;

    private static Process? FindFixture(string executable)
    {
        foreach (var process in Process.GetProcessesByName(Path.GetFileNameWithoutExtension(executable)))
        {
            try
            {
                if (string.Equals(process.MainModule?.FileName, executable, StringComparison.OrdinalIgnoreCase))
                    return process;
            }
            catch (Exception error) when (error is Win32Exception or InvalidOperationException) { }
            process.Dispose();
        }
        return null;
    }

    private static void StopFixture(string executable)
    {
        using var process = FindFixture(executable);
        if (process is null || process.HasExited)
            return;
        process.Kill();
        Require(process.WaitForExit(6000), "The disposable test process stopped.");
    }

    private static string FileHash(string path)
    {
        using var source = File.OpenRead(path);
        return Convert.ToHexString(SHA256.HashData(source));
    }

    private static async Task ExpectInvalid(Func<Task<string>> download)
    {
        try { await download(); }
        catch (InvalidDataException) { return; }
        throw new InvalidOperationException("An invalid update file was accepted.");
    }

    private static void Require(bool result, string detail)
    {
        if (!result)
            throw new InvalidOperationException(detail);
    }

    private sealed class Fixture(Func<HttpRequestMessage, HttpResponseMessage> response) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            return Task.FromResult(response(request));
        }
    }

    private sealed class ProgressLog : IProgress<int>
    {
        public List<int> Values { get; } = [];
        public void Report(int value) => Values.Add(value);
    }
}
