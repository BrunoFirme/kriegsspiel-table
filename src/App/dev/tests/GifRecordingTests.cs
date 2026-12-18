using System;
using System.IO;
using System.Threading.Tasks;
using Godot;

namespace KTable.App;

static class GifRecordingTests
{
    sealed class Frames : IGifFrames
    {
        readonly TestRunner _r;
        public Frames(TestRunner r) => _r = r;
        public bool Gone { get; set; }
        public bool Cutout => false;
        public bool Closed { get; private set; }
        public bool Opens { get; init; } = true;
        public bool Hurried { get; private set; }
        int _drawn;

        public async Task<Vector2I> Open(Func<bool> hurried)
        {
            ulong since = Time.GetTicksMsec();
            while (!Opens && !Hurried && Time.GetTicksMsec() - since < GiveUpMs)
            {
                await _r.Frames(1);
                Hurried = hurried();
            }
            return new Vector2I(16, 8);
        }

        public async Task Draw(bool grabbing)
        {
            _drawn++;
            await _r.Frames(1);
        }

        public Image Grab()
        {
            var img = Image.CreateEmpty(16, 8, false, Image.Format.Rgba8);
            img.Fill(_drawn % 2 == 0 ? Colors.Red : Colors.Blue);
            return img;
        }

        public void Close() => Closed = true;
    }

    const ulong GiveUpMs = 4 * GifRecording.MapWaitMs, PromptMs = GifRecording.MapWaitMs / 2;

    static string Temp(string name) => Path.Combine(Path.GetTempPath(), "ktable-nodetest-" + System.Guid.NewGuid().ToString("N") + name);

    static bool IsGif(string file)
    {
        var head = File.ReadAllBytes(file);
        return head.Length > 6 && System.Text.Encoding.ASCII.GetString(head, 0, 6) == "GIF89a";
    }

    [NodeTest]
    static async Task A_recording_stopped_while_its_source_still_waits_hurries_it_and_keeps_its_first_frame(TestRunner r)
    {
        var file = Temp(".gif");
        var frames = new Frames(r) { Opens = false };
        var rec = new GifRecording(frames, file);
        var run = rec.Run();
        await r.Frames(3);
        Check.That(!run.IsCompleted && rec.Frames == 0, "a source still waiting for the map has given no frame yet");
        rec.Stop();
        ulong since = Time.GetTicksMsec();
        var end = await run;
        Check.Equal(GifRecording.End.Stopped, end, "a stop ends it as stopped");
        Check.That(frames.Hurried && Time.GetTicksMsec() - since < PromptMs, "the stop hurried the source");
        Check.That(rec.Frames >= 1 && frames.Closed && IsGif(file), $"its first frame was still taken and kept: {rec.Frames}");
        var dropped = new Frames(r) { Opens = false };
        var gone = new GifRecording(dropped, Temp(".gif"));
        var going = gone.Run();
        await r.Frames(3);
        gone.Drop();
        since = Time.GetTicksMsec();
        Check.Equal(GifRecording.End.Dropped, await going, "dropped while its source waits, it ends as dropped");
        Check.That(dropped.Hurried && Time.GetTicksMsec() - since < PromptMs && gone.Frames == 0, "at once, with no frame taken");
    }

    [NodeTest]
    static async Task A_recording_starts_on_its_own_once_its_source_has_waited_long_enough_for_the_map(TestRunner r)
    {
        var file = Temp(".gif");
        var frames = new Frames(r) { Opens = false };
        var rec = new GifRecording(frames, file);
        ulong since = Time.GetTicksMsec();
        var run = rec.Run();
        while (rec.Frames == 0 && Time.GetTicksMsec() - since < GiveUpMs) await r.Frames(1);
        ulong took = Time.GetTicksMsec() - since;
        Check.That(rec.Frames >= 1 && took >= GifRecording.MapWaitMs, $"frames come once the wait for the map is over, and not before: {rec.Frames} frames after {took} ms");
        rec.Stop();
        Check.Equal(GifRecording.End.Stopped, await run, "and it stops as any other");
        Check.That(frames.Hurried && IsGif(file), "the source was hurried, and the GIF kept");
    }

    [NodeTest]
    static async Task Stopping_a_recording_keeps_a_gif_of_its_frames_and_a_source_that_goes_away_ends_it_as_dropped(TestRunner r)
    {
        var file = Temp(".gif");
        var frames = new Frames(r);
        var rec = new GifRecording(frames, file);
        var run = rec.Run();
        await r.Frames(5);
        rec.Stop();
        var end = await run;
        Check.Equal(GifRecording.End.Stopped, end, "a stop ends it as stopped");
        Check.That(rec.Frames >= 1 && frames.Closed, $"frames were written and the source closed: {rec.Frames}");
        Check.That(IsGif(file), "the file is a GIF");
        var gone = new Frames(r);
        var dropped = new GifRecording(gone, Temp(".gif"));
        var running = dropped.Run();
        await r.Frames(3);
        gone.Gone = true;
        Check.Equal(GifRecording.End.Dropped, await running, "a source that goes away drops the recording");
        Check.That(gone.Closed, "and is closed");
    }
}
