using System;
using System.Collections.Concurrent;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using Godot;
using KTable.Client.Gif;

namespace KTable.App;

interface IGifFrames
{
    Task<Vector2I> Open(Func<bool> hurried);
    Task Draw(bool grabbing);
    Image Grab();
    void Close();
    bool Gone { get; }
    bool Cutout { get; }
}

sealed class GifRecording
{
    public const int FramesPerSecond = 15;
    public const double MostSeconds = 60;
    public const long MostBytes = 20_000_000;
    public const float LargeTimes = 1.5f;
    const float Supersample = 2f;
    const int MostSampledSide = 4096;
    const int QueueDepth = 4, AbandonAfterMs = 30_000;
    const double MsPerSecond = 1000, FrameSeconds = 1.0 / FramesPerSecond;
    internal const ulong MapWaitMs = 2000;

    public enum End { Stopped, LongestTime, LargestFile, Dropped, Failed }

    readonly IGifFrames _source;
    readonly string _file;
    readonly BlockingCollection<(byte[] rgba, double at)> _frames = new(QueueDepth);
    long _bytes;
    int _written;
    volatile bool _stop, _drop, _full;
    volatile string? _failure;
    double _endAt;

    public GifRecording(IGifFrames source, string file)
    {
        _source = source;
        _file = file;
    }

    public double Seconds { get; private set; }
    public long Bytes => Interlocked.Read(ref _bytes);
    public int Frames => Volatile.Read(ref _written);
    public string? Failure => _failure;
    public event Action? Ticked;

    public void Stop() => _stop = true;

    public void Drop() => _drop = true;

    public static void Sharpen(SubViewport vp)
    {
        vp.Scaling3DMode = Viewport.Scaling3DModeEnum.Bilinear;
        vp.Scaling3DScale = Mathf.Clamp(MostSampledSide / (float)Math.Max(1, Math.Max(vp.Size.X, vp.Size.Y)), 1f, Supersample);
    }

    public async Task<End> Run()
    {
        ulong asked = Time.GetTicksMsec();
        var size = await _source.Open(() => _stop || _drop || Time.GetTicksMsec() - asked >= MapWaitMs);
        var worker = Task.Run(() => Encode(size.X, size.Y));
        ulong started = Time.GetTicksMsec();
        double due = 0;
        bool grabbed = false;
        End end;
        try
        {
            while (true)
            {
                if (Reason(grabbed) is { } why)
                {
                    end = why;
                    break;
                }
                bool grabbing = (Time.GetTicksMsec() - started) / MsPerSecond >= due;
                await _source.Draw(grabbing);
                Seconds = (Time.GetTicksMsec() - started) / MsPerSecond;
                if (grabbing) due = Grab(due);
                grabbed |= grabbing;
                Ticked?.Invoke();
            }
        }
        finally
        {
            _endAt = Seconds;
            _frames.CompleteAdding();
            _source.Close();
        }
        await worker;
        return _failure != null ? End.Failed : end;
    }

    End? Reason(bool grabbed)
    {
        if (_failure != null) return End.Failed;
        if (_source.Gone || _drop) return End.Dropped;
        if (_stop && grabbed) return End.Stopped;
        if (_full) return End.LargestFile;
        return Seconds >= MostSeconds ? End.LongestTime : null;
    }

    double Grab(double due)
    {
        var img = _source.Grab();
        if (img.GetFormat() != Image.Format.Rgba8) img.Convert(Image.Format.Rgba8);
        _frames.TryAdd((img.GetData(), Seconds));
        double next = due + FrameSeconds;
        return next < Seconds ? Seconds + FrameSeconds : next;
    }

    void Encode(int width, int height)
    {
        if (!Write(width, height)) KTable.Core.BestEffort.DeleteFile(_file);
    }

    bool Write(int width, int height)
    {
        try
        {
            using var file = new FileStream(_file, FileMode.Create, System.IO.FileAccess.Write, FileShare.Read);
            var gif = new GifWriter(file, width, height, MostBytes, _source.Cutout);
            double? until = null;
            while (!_frames.IsCompleted)
            {
                if (!_frames.TryTake(out var frame, AbandonAfterMs))
                {
                    if (_frames.IsCompleted) break;
                    _failure = "no picture came for " + AbandonAfterMs / 1000 + " s";
                    return false;
                }
                if (!gif.Add(frame.rgba, frame.at))
                {
                    until = frame.at;
                    _full = true;
                    break;
                }
                Volatile.Write(ref _written, gif.Frames);
                Interlocked.Exchange(ref _bytes, gif.Bytes);
            }
            gif.Finish(until ?? _endAt);
            file.Flush(flushToDisk: true);
            Interlocked.Exchange(ref _bytes, file.Position);
            return true;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            _failure = e.Message;
            return false;
        }
    }
}
