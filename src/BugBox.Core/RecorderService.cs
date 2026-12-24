namespace BugBox.Core;

public sealed class RecorderService : IDisposable
{
    private readonly BugBoxSettings _settings;
    private readonly TimedRingBuffer<TimelineSample> _samples;
    private readonly TimedRingBuffer<ProcessChange> _changes;
    private readonly TimedRingBuffer<ScreenFrame> _screens;
    private readonly ProcessSampler _sampler = new();
    private readonly IScreenRecorder _screenRecorder;
    private readonly object _gate = new();
    private CancellationTokenSource? _cts;
    private Task? _loop;
    private bool _screenEnabled;

    public RecorderService(BugBoxSettings? settings = null, IScreenRecorder? screenRecorder = null)
    {
        _settings = settings ?? SettingsStore.Load();
        var window = TimeSpan.FromSeconds(Math.Max(5, _settings.WindowSeconds));
        _samples = new TimedRingBuffer<TimelineSample>(window);
        _changes = new TimedRingBuffer<ProcessChange>(window);
        _screens = new TimedRingBuffer<ScreenFrame>(window);
        _screenRecorder = screenRecorder ?? new ScreenRecorder();
        _screenEnabled = _settings.ScreenCaptureEnabled;
    }

    public bool IsRecording => _loop != null && !_loop.IsCompleted;
    public int WindowSeconds => _settings.WindowSeconds;
    public bool ScreenCaptureSupported => _screenRecorder.IsSupported;

    public bool ScreenCaptureEnabled
    {
        get { lock (_gate) return _screenEnabled; }
        set
        {
            lock (_gate)
            {
                _screenEnabled = value && _screenRecorder.IsSupported;
                _settings.ScreenCaptureEnabled = _screenEnabled;
            }
            SettingsStore.Save(_settings);
        }
    }

    public event Action? Updated;

    public void Start()
    {
        if (IsRecording) return;
        _cts = new CancellationTokenSource();
        File.WriteAllText(BugBoxPaths.RecorderPidPath, Environment.ProcessId.ToString());
        _loop = Task.Run(() => LoopAsync(_cts.Token));
    }

    public void Stop()
    {
        try { _cts?.Cancel(); } catch { /* ignore */ }
        try { _loop?.Wait(TimeSpan.FromSeconds(2)); } catch { /* ignore */ }
        _loop = null;
        try
        {
            if (File.Exists(BugBoxPaths.RecorderPidPath))
                File.Delete(BugBoxPaths.RecorderPidPath);
        }
        catch { /* ignore */ }

        try { PersistSnapshot(); } catch { /* ignore */ }
    }

    public BufferSnapshot GetBuffer()
    {
        var now = IsRecording ? DateTimeOffset.UtcNow : (_samples.LatestAt() ?? DateTimeOffset.UtcNow);
        var samples = _samples.Snapshot(now);
        var screens = _screens.Snapshot(now);
        return new BufferSnapshot
        {
            RecordedAt = DateTimeOffset.UtcNow,
            WindowSeconds = _settings.WindowSeconds,
            Recording = IsRecording,
            ScreenCaptureEnabled = ScreenCaptureEnabled,
            Samples = samples.ToList(),
            ProcessChanges = _changes.Snapshot(now).ToList(),
            ScreenChanges = screens.Select(ToInfo).ToList(),
            Notes = BuildNotes()
        };
    }

    public void ImportSnapshot(BufferSnapshot snapshot)
    {
        foreach (var sample in snapshot.Samples)
            _samples.Add(sample.At, sample);
        foreach (var change in snapshot.ProcessChanges)
            _changes.Add(change.At, change);
        lock (_gate)
        {
            _screenEnabled = snapshot.ScreenCaptureEnabled && _screenRecorder.IsSupported;
        }
    }

    public IReadOnlyList<ScreenFrame> GetScreenFrames()
    {
        var now = IsRecording ? DateTimeOffset.UtcNow : (_screens.LatestAt() ?? DateTimeOffset.UtcNow);
        return _screens.Snapshot(now);
    }

    public IncidentDocument AssembleIncident()
    {
        var buffer = GetBuffer();
        var notes = new List<string>(buffer.Notes);
        var lookback = TimeSpan.FromSeconds(_settings.WindowSeconds) + TimeSpan.FromMinutes(2);
        var events = DiagnosticCollectors.CollectEvents(lookback, notes);
        var crashes = DiagnosticCollectors.CollectCrashes(lookback, notes);
        var timeline = buffer.Samples;
        var capturedAt = DateTimeOffset.UtcNow;

        return new IncidentDocument
        {
            CapturedAt = capturedAt,
            WindowSeconds = _settings.WindowSeconds,
            Machine = new MachineInfo
            {
                Os = Environment.OSVersion.ToString(),
                ProcessorCount = Environment.ProcessorCount,
                Runtime = Environment.Version.ToString()
            },
            Summary = new IncidentSummary
            {
                WindowStart = timeline.FirstOrDefault()?.At ?? capturedAt,
                WindowEnd = timeline.LastOrDefault()?.At ?? capturedAt,
                SampleCount = timeline.Count,
                PeakCpuPercent = timeline.Count == 0 ? 0 : timeline.Max(s => s.CpuPercent),
                PeakMemoryUsedBytes = timeline.Count == 0 ? 0 : timeline.Max(s => s.MemoryUsedBytes),
                EventCount = events.Count,
                CrashCount = crashes.Count,
                ScreenChangeCount = buffer.ScreenChanges.Count
            },
            Timeline = timeline,
            ProcessChanges = buffer.ProcessChanges,
            Events = events,
            Crashes = crashes,
            ScreenChanges = buffer.ScreenChanges,
            Notes = notes
        };
    }

    public RedactionPreview CreatePreview() => IncidentExport.BuildPreview(AssembleIncident());

    public void PersistSnapshot()
    {
        var snapshot = GetBuffer();
        JsonUtil.WriteAtomic(BugBoxPaths.BufferSnapshotPath, JsonUtil.Serialize(snapshot));
    }

    public static BufferSnapshot? TryLoadPersistedSnapshot()
    {
        try
        {
            if (!File.Exists(BugBoxPaths.BufferSnapshotPath))
                return null;
            return JsonUtil.Deserialize<BufferSnapshot>(File.ReadAllText(BugBoxPaths.BufferSnapshotPath));
        }
        catch
        {
            return null;
        }
    }

    public void Dispose() => Stop();

    private async Task LoopAsync(CancellationToken token)
    {
        while (!token.IsCancellationRequested)
        {
            try
            {
                Tick();
            }
            catch
            {
                // Keep recording even if one sample fails.
            }

            try
            {
                await Task.Delay(_settings.SampleIntervalMs, token).ConfigureAwait(false);
            }
            catch (TaskCanceledException)
            {
                break;
            }
        }
    }

    private void Tick()
    {
        var sample = _sampler.Sample(out var changes);
        _samples.Add(sample.At, sample);
        foreach (var change in changes)
            _changes.Add(change.At, change);

        if (ScreenCaptureEnabled)
        {
            var frame = _screenRecorder.CaptureIfChanged();
            if (frame != null)
                _screens.Add(frame.At, frame);
        }

        PersistSnapshot();
        Updated?.Invoke();
    }

    private List<string> BuildNotes()
    {
        var notes = new List<string>
        {
            "BugBox records this machine only. Nothing is uploaded."
        };
        if (!OperatingSystem.IsWindows())
            notes.Add("This process is not running on Windows, so event logs, crash dumps, global hotkeys, and screen capture are unavailable.");
        if (!ScreenCaptureEnabled)
            notes.Add("Screen recording is off.");
        return notes;
    }

    private static ScreenFrameInfo ToInfo(ScreenFrame frame) => new()
    {
        At = frame.At,
        WindowTitle = frame.WindowTitle,
        ProcessName = frame.ProcessName,
        Width = frame.Width,
        Height = frame.Height,
        Sha256 = frame.Sha256,
        FileName = frame.FileName
    };
}
