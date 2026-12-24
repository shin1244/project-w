using Godot;
using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

// Standalone transport regression check: no live server or socket permissions needed.
public partial class NetClientChecks : Node
{
    private const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;

    public override async void _Ready()
    {
        try
        {
            await CheckOrderedWrites();
            await CheckSessionIsolation();
            await CheckQueueLimit();
            await CheckWriteTimeout();
            await CheckLeaveWritesFarewell();
            await CheckPackets();
            GD.Print("PASS: server packets, nonblocking ordered writes, session cancellation, bounded queue, write timeout, main-thread errors, farewell before close");
            GetTree().Quit();
        }
        catch (Exception error) { GD.PushError(error.ToString()); GetTree().Quit(1); }
    }

    private static StreamWriter Attach(NetClient net, Stream stream)
    {
        var writer = new StreamWriter(stream, new UTF8Encoding(false), 1024, true) { AutoFlush = true };
        typeof(NetClient).GetField("_writer", Private).SetValue(net, writer);
        return writer;
    }

    private static object Queue(NetClient net) => typeof(NetClient).GetField("_sendQueue", Private).GetValue(net);
    private static Task Tail(NetClient net) => (Task)Queue(net).GetType().GetField("Tail").GetValue(Queue(net));
    private static void Check(bool value, string reason)
    { if (!value) throw new InvalidOperationException(reason); }

    private static async Task CheckOrderedWrites()
    {
        using var net = new NetClient();
        using var stream = new StalledStream();
        var writer = Attach(net, stream);
        int closed = 0;
        net.ConnectionClosed += _ => closed++;
        net.Send("FIRST");
        net.Send("SECOND");
        Task pending = Tail(net);
        Check(!pending.IsCompleted && stream.WriteStarts == 1 && closed == 0,
            "Send must return while a write is blocked and serialize the next write");
        stream.Release();
        await pending.WaitAsync(TimeSpan.FromSeconds(2));
        Check(stream.Text.Replace("\r", "") == "FIRST\nSECOND\n", "Commands must reach the stream exactly once in order");
        net.Disconnect();
        await writer.DisposeAsync();
    }

    // The sample is the server's own (project-w-server internal/wire/testdata): both ends read the same bytes.
    private static async Task CheckPackets()
    {
        byte[] sample = Convert.FromHexString(Godot.FileAccess.GetFileAsString("res://tests/fixtures/server-packet.hex").Trim());
        string expected = Godot.FileAccess.GetFileAsString("res://tests/fixtures/server-packet.txt").Replace("\r", "");
        byte[] length = BitConverter.GetBytes(sample.Length);
        using var stream = new MemoryStream(length.Concat(sample).Concat(length).Concat(sample).Concat(new byte[] { 9, 0 }).ToArray());
        for (int i = 0; i < 2; i++)
        {
            byte[] payload = await ServerPacket.ReceiveAsync(stream, CancellationToken.None);
            var log = new RecordLog();
            Read(payload, log);
            Check(log.Text.ToString() == expected, $"The server's sample packet must read as written, got:\n{log.Text}");
        }
        await Fails<EndOfStreamException>(() => ServerPacket.ReceiveAsync(stream, CancellationToken.None), "A cut header must be reported");
        Check(await ServerPacket.ReceiveAsync(new MemoryStream(), CancellationToken.None) == null, "A closed stream ends quietly");
        await Fails<InvalidDataException>(() => ServerPacket.ReceiveAsync(new MemoryStream(Encoding.UTF8.GetBytes("MAP 2 hash\n")), CancellationToken.None),
            "A server that speaks plain lines must be refused");
        for (int cut = 1; cut < sample.Length; cut++)
        {
            // Every cut either falls between two messages or is reported; none may hang or read past the end.
            try { Read(sample[..cut], new RecordLog()); } catch (InvalidDataException) { }
        }
        await Fails<InvalidDataException>(() => { Read(new byte[] { 31 }, new RecordLog()); return Task.CompletedTask; }, "An unknown record must be reported");

        // The packet stops where a message ends the session, and a bad packet closes the connection.
        using var net = new NetClient();
        var deliver = typeof(NetClient).GetMethod("Deliver", Private);
        int lines = 0;
        string closed = null;
        net.ConnectionClosed += reason => closed = reason;
        void Stop(string _) { lines++; net.Disconnect(); }
        net.MessageReceived += Stop;
        deliver.Invoke(net, new object[] { Encoding.UTF8.GetBytes("ONE\nTWO\n") });
        Check(lines == 1 && closed == null, "Nothing of a packet is delivered after the connection it came from ended");
        net.MessageReceived -= Stop;
        deliver.Invoke(net, new object[] { new byte[] { 31 } });
        Check(closed != null, "An unreadable packet must close the connection with a reason");
    }

    private static void Read(byte[] payload, RecordLog log)
    {
        var packet = new ServerPacket(payload);
        while (packet.ReadNext(line => log.Text.Append(line).Append('\n'), log)) { }
    }

    private static async Task Fails<T>(Func<Task> action, string reason) where T : Exception
    {
        try { await action(); }
        catch (T) { return; }
        throw new InvalidOperationException(reason);
    }

    // Writes records back as the server's sample does.
    private sealed class RecordLog : IServerRecords
    {
        public readonly StringBuilder Text = new();
        private void Line(FormattableString line) => Text.Append(FormattableString.Invariant(line)).Append('\n');
        public void OnTick(uint tick) => Line($"TICK {tick}");
        public void OnTickEnd(uint tick) => Line($"TICK_END {tick}");
        public void OnPosition(uint id, float x, float z) => Line($"POS {id} {x:F2} {z:F2}");
        public void OnHealth(HealthSnapshot h) => Line($"HP {h.Id} {h.Current} {h.Maximum}");
        public void OnShield(ShieldSnapshot s) => Line($"SHIELD {s.Id} {s.Amount}");
        public void OnMana(ManaSnapshot m) => Line($"MANA {m.Id} {m.Current} {m.Maximum}");
        public void OnState(StateSnapshot s) =>
            Line($"STATE {s.Id} {s.State.Activity.ToString().ToUpperInvariant()} {s.State.Carrying} {s.State.FocusId} {s.State.SwingSequence} {(int)s.State.CarryType}");
        public void OnStats(StatsSnapshot s) => Line($"STATS {s.Id} {s.Damage} {s.Range} {s.Interval} {s.Speed} {s.Sight} {s.Armor}");
        public void OnControl(ControlSnapshot c) => Line($"CONTROL {c.Id} {(uint)c.Flags}");
        public void OnProduction(ProductionSnapshot q) =>
            Line($"QUEUE {q.BuildingId} {q.Percent}{string.Concat(q.Jobs.Select(j => $" {j.Id}:{j.UnitType}:{j.OwnerId}:{(j.Inside ? 1 : 0)}"))}");
    }

    private static async Task CheckSessionIsolation()
    {
        using var net = new NetClient();
        using var oldStream = new StalledStream { IgnoreCancellation = true, FailAfterRelease = true };
        var oldWriter = Attach(net, oldStream);
        int closed = 0;
        net.ConnectionClosed += _ => closed++;
        net.Send("OLD_FIRST");
        net.Send("OLD_QUEUED");
        Task oldPending = Tail(net);
        net.Disconnect();
        using var fresh = new MemoryStream();
        var freshWriter = Attach(net, fresh);
        net.Send("NEW");
        await Tail(net).WaitAsync(TimeSpan.FromSeconds(2));
        oldStream.Release();
        await oldPending.WaitAsync(TimeSpan.FromSeconds(2));
        net._Process(0);
        Check(closed == 0 && oldStream.WriteStarts == 1 && Encoding.UTF8.GetString(fresh.ToArray()).Trim() == "NEW",
            "Cancelled commands and late errors must not affect a replacement connection");
        net.Disconnect();
        try { await oldWriter.DisposeAsync(); } catch (IOException) { }
        await freshWriter.DisposeAsync();
    }

    private static async Task CheckQueueLimit()
    {
        using var net = new NetClient();
        using var stream = new StalledStream();
        var writer = Attach(net, stream);
        int closed = 0, callbackThread = 0;
        net.ConnectionClosed += _ => { closed++; callbackThread = System.Environment.CurrentManagedThreadId; };
        int capacity = (int)typeof(NetClient).GetField("MaxPendingWrites", BindingFlags.Static | BindingFlags.NonPublic).GetRawConstantValue();
        for (int i = 0; i < capacity + 100; i++) net.Send("QUEUED");
        Task pending = Tail(net);
        Check(closed == 0 && (int)Queue(net).GetType().GetField("Pending").GetValue(Queue(net)) <= capacity,
            "Backpressure must cap pending commands and defer error delivery");
        int mainThread = System.Environment.CurrentManagedThreadId;
        net._Process(0);
        await pending.WaitAsync(TimeSpan.FromSeconds(2));
        net._Process(0);
        Check(closed == 1 && callbackThread == mainThread && stream.WriteStarts == 1,
            "Queue overflow must close once on the main thread and cancel queued writes");
        stream.Release();
        await writer.DisposeAsync();
    }

    private static async Task CheckWriteTimeout()
    {
        using var net = new NetClient();
        using var stream = new StalledStream();
        var writer = Attach(net, stream);
        string reason = null;
        net.ConnectionClosed += message => reason = message;
        net.Send("TIMEOUT");
        await Tail(net).WaitAsync(TimeSpan.FromSeconds(8));
        Check(reason == null, "Background write failure must not invoke scene callbacks");
        net._Process(0);
        Check(reason == Lang.T("전송 시간이 초과되었습니다. 서버 연결을 확인해 주세요."), "A stalled write must time out and close the connection");
        stream.Release();
        await writer.DisposeAsync();
    }

    private static async Task CheckLeaveWritesFarewell()
    {
        using var net = new NetClient();
        using var stream = new StalledStream();
        var writer = Attach(net, stream);
        int closed = 0;
        net.ConnectionClosed += _ => closed++;
        net.Send("LAST_ORDER");
        Task pending = Tail(net);
        net.Leave("LEAVE");
        Check(Queue(net) == null, "Leave must free the client for a new connection at once");
        using var fresh = new MemoryStream();
        var freshWriter = Attach(net, fresh);
        net.Send("NEW");
        await Tail(net).WaitAsync(TimeSpan.FromSeconds(2));
        stream.Release();
        await pending.WaitAsync(TimeSpan.FromSeconds(2));
        for (int i = 0; i < 100 && !stream.Text.Contains("LEAVE"); i++) await Task.Delay(10);
        net._Process(0);
        Check(stream.Text.Replace("\r", "") == "LAST_ORDER\nLEAVE\n" && Encoding.UTF8.GetString(fresh.ToArray()).Trim() == "NEW" && closed == 0,
            "Leave must write its farewell after queued commands without touching the next connection");
        net.Disconnect();
        await writer.DisposeAsync();
        await freshWriter.DisposeAsync();
    }

    private sealed class StalledStream : MemoryStream
    {
        private readonly TaskCompletionSource _release = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public bool IgnoreCancellation, FailAfterRelease;
        public int WriteStarts;
        public string Text => Encoding.UTF8.GetString(ToArray());
        public void Release() => _release.TrySetResult();
        public override void Write(byte[] buffer, int offset, int count) => throw new InvalidOperationException("Synchronous network write");
        public override void Write(ReadOnlySpan<byte> buffer) => throw new InvalidOperationException("Synchronous network write");
        public override async ValueTask WriteAsync(ReadOnlyMemory<byte> buffer, CancellationToken cancellation = default)
        {
            Interlocked.Increment(ref WriteStarts);
            if (IgnoreCancellation) await _release.Task.ConfigureAwait(false);
            else await _release.Task.WaitAsync(cancellation).ConfigureAwait(false);
            if (FailAfterRelease) throw new IOException("Old connection failed");
            byte[] bytes = buffer.ToArray();
            base.Write(bytes, 0, bytes.Length);
        }
    }
}
