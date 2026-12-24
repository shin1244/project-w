using Godot;
using System;
using System.Collections.Generic;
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
            CheckServerMessages();
            CheckCommands();
            GD.Print("PASS: server packets, message and command layouts, nonblocking ordered writes, session cancellation, bounded queue, write timeout, main-thread errors, farewell before close");
            GetTree().Quit();
        }
        catch (Exception error) { GD.PushError(error.ToString()); GetTree().Quit(1); }
    }

    private static void Attach(NetClient net, Stream stream) => typeof(NetClient).GetField("_stream", Private).SetValue(net, stream);

    // Commands told apart by their number.
    private static ClientCommand Order(uint number) => Protocol.BuildRecall(number);

    private static object Queue(NetClient net) => typeof(NetClient).GetField("_sendQueue", Private).GetValue(net);
    private static Task Tail(NetClient net) => (Task)Queue(net).GetType().GetField("Tail").GetValue(Queue(net));
    private static void Check(bool value, string reason)
    { if (!value) throw new InvalidOperationException(reason); }

    private static async Task CheckOrderedWrites()
    {
        using var net = new NetClient();
        using var stream = new StalledStream();
        Attach(net, stream);
        int closed = 0;
        net.ConnectionClosed += _ => closed++;
        net.Send(Order(1));
        net.Send(Order(2));
        Task pending = Tail(net);
        Check(!pending.IsCompleted && stream.WriteStarts == 1 && closed == 0,
            "Send must return while a write is blocked and serialize the next write");
        stream.Release();
        await pending.WaitAsync(TimeSpan.FromSeconds(2));
        Check(stream.Sent == "RECALL 1\nRECALL 2\n", "Commands must reach the stream exactly once in order");
        net.Disconnect();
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
        int messages = 0;
        string closed = null;
        net.ConnectionClosed += reason => closed = reason;
        void Stop(ServerMessage kind, MessageReader fields) { messages++; net.Disconnect(); }
        net.MessageReceived += Stop;
        deliver.Invoke(net, new object[] { ServerLines.Pack("WORLD_READY").Concat(ServerLines.Pack("WORLD_READY")).ToArray() });
        Check(messages == 1 && closed == null, "Nothing of a packet is delivered after the connection it came from ended");
        net.MessageReceived -= Stop;
        deliver.Invoke(net, new object[] { new byte[] { 31 } });
        Check(closed != null, "An unreadable packet must close the connection with a reason");
    }

    private static string[] Fixture(string name) =>
        Godot.FileAccess.GetFileAsString("res://tests/fixtures/" + name).Replace("\r", "").Split('\n', StringSplitOptions.RemoveEmptyEntries);

    // SNAKE_CASE as the enums write it.
    private static string Name(string keyword) => string.Concat(keyword.Split('_').Select(word => word[0] + word[1..].ToLowerInvariant()));

    // The server's samples hold every message and command, so the numbers and layouts here cannot drift apart from them.
    private static void CheckServerMessages()
    {
        foreach (string sample in Fixture("server-messages.txt"))
        {
            string[] parts = sample.Split(' ', 2);
            Check(Convert.ToHexString(ServerLines.Pack(parts[1])).Equals(parts[0], StringComparison.OrdinalIgnoreCase), "Message differs from the server's: " + parts[1]);
            var log = new RecordLog();
            Read(Convert.FromHexString(parts[0]), log);
            Check(log.Text.ToString() == parts[1] + "\n", $"Read {log.Text} for {parts[1]}");
        }
        var sized = WireSchema.Server.Messages.Where(m => m.Opcode >= 0x20).Select(m => $"{m.Opcode} {Name(m.Keyword)}");
        Check(Enum.GetValues<ServerMessage>().Select(kind => $"{(byte)kind} {kind}").SequenceEqual(sized), "ServerMessage must list the server's opcodes");
    }

    private static void CheckCommands()
    {
        // The game never sends these: STEP and CAST are for bots.
        var known = WireSchema.Client.Messages.Where(m => m.Keyword is not ("STEP" or "CAST")).Select(m => $"{m.Opcode} {Name(m.Keyword)}");
        Check(Enum.GetValues<CommandKind>().Select(kind => $"{(byte)kind} {kind}").SequenceEqual(known), "CommandKind must list the server's opcodes");
        var samples = Fixture("client-commands.txt").Select(line => line.Split(' ', 2)).ToDictionary(parts => parts[1], parts => parts[0]);
        string hash = string.Concat(Enumerable.Repeat("ab", 32));
        uint[] unit = { 25501 };
        var commands = new[]
        {
            Protocol.BuildMapReady(hash, PlayerRole.Commander, 0), Protocol.BuildMapReady(hash, PlayerRole.Pilot, 201),
            Protocol.BuildMapReady(hash, string.Concat(Enumerable.Repeat("0f", 16))),
            Protocol.BuildLoaded(), Protocol.BuildPing(), Protocol.BuildLeave(),
            Protocol.BuildMove(new uint[] { 25501, 300 }, -40.5f, 12.25f), Protocol.BuildAttackMove(unit, 1, 2),
            Protocol.BuildAttack(300, new uint[] { 25501, 25502 }), Protocol.BuildStop(unit), Protocol.BuildHold(unit),
            Protocol.BuildSiege(true, unit), Protocol.BuildTunnel(9001, unit), Protocol.BuildGather(40, unit), Protocol.BuildReturn(9001, unit),
            Protocol.BuildFollow(200, unit), Protocol.BuildEscortRelease(), Protocol.BuildGatherIdle(),
            Protocol.BuildConstruction(4, 10.5f, -3, 0), Protocol.BuildConstruction(4, 10.5f, -3, 25501), Protocol.BuildConstruct(9001, 25501),
            Protocol.BuildCancelConstruction(9001), Protocol.BuildTunnelExit(9001, 4, 5), Protocol.BuildTrain(9001, 1), Protocol.BuildCancelTrain(9001, 12),
            Protocol.BuildRallyClear(9001), Protocol.BuildRallyMove(9001, 1.5f, -2), Protocol.BuildRallyGather(9001, 40),
            Protocol.BuildArmyRally(5, 12), Protocol.BuildArmyRallyFollow(3), Protocol.BuildCrewTarget(20), Protocol.BuildPumpCrews(9001, 3),
            Protocol.BuildCancelJob(12), Protocol.BuildZone(ZoneKind.Gather, true, new(-4, 0), new(30, 12)),
            Protocol.BuildZone(ZoneKind.Store, false, new(4, 6), new(5, 7)), Protocol.BuildUpgradeTownHall(9001),
            Protocol.BuildUpgradeArmy(9001, true), Protocol.BuildUpgradeArmy(9001, false), Protocol.BuildRammerPlateResearch(9001),
            Protocol.BuildItemDiscountResearch(9001), Protocol.BuildGearSet(0, 3, 2, 102), Protocol.BuildGearAdd(1, 3, 102), Protocol.BuildGearMove(1, 3, 4, 0),
            Protocol.BuildSelfSkill(0), Protocol.BuildTargetSkill(1, 300), Protocol.BuildPointSkill(2, -1.5f, 20), Protocol.BuildUpgradeSkill(3),
            Protocol.BuildRecall(25501), Protocol.BuildBuyItem(11), Protocol.BuildSellItem(2), Protocol.BuildPickupCrate(25501, 95),
            Protocol.BuildTribute(25501, 23), Protocol.BuildCollectGold(25501, 80), Protocol.BuildSignal(TeamSignalKind.Attack, 10, -20.5f, 0),
            Protocol.BuildSignal(TeamSignalKind.Crate, 10, -20.5f, 300)
        };
        foreach (ClientCommand command in commands)
        {
            string text = ServerLines.Text(command);
            Check(samples.TryGetValue(text, out string hex) && Convert.ToHexString(command.Packet()[4..]).Equals(hex, StringComparison.OrdinalIgnoreCase),
                "Command differs from the server's: " + text);
        }
        Check(ServerLines.Text(Protocol.BuildDeliverItem(95, 25501)) == "DELIVER_ITEM 95 25501", "A crate goes with one crew");
        var untested = Enum.GetValues<CommandKind>().Except(commands.Select(command => command.Kind)).ToArray();
        Check(untested.SequenceEqual(new[] { CommandKind.DeliverItem }), "Every command needs a sample: " + string.Join(", ", untested));
    }

    private static void Read(byte[] payload, RecordLog log)
    {
        var packet = new ServerPacket(payload);
        while (packet.ReadNext(log.OnMessage, log)) { }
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
        public void OnMessage(ServerMessage kind, MessageReader fields)
        {
            var bytes = new List<byte>();
            while (!fields.AtEnd) bytes.Add(fields.Byte());
            Text.Append(WireSchema.Read(WireSchema.Server.Find((byte)kind), bytes.ToArray())).Append('\n');
        }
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
        Attach(net, oldStream);
        int closed = 0;
        net.ConnectionClosed += _ => closed++;
        net.Send(Order(1));
        net.Send(Order(2));
        Task oldPending = Tail(net);
        net.Disconnect();
        using var fresh = new MemoryStream();
        Attach(net, fresh);
        net.Send(Order(3));
        await Tail(net).WaitAsync(TimeSpan.FromSeconds(2));
        oldStream.Release();
        await oldPending.WaitAsync(TimeSpan.FromSeconds(2));
        net._Process(0);
        Check(closed == 0 && oldStream.WriteStarts == 1 && ServerLines.Sent(fresh) == "RECALL 3\n",
            "Cancelled commands and late errors must not affect a replacement connection");
        net.Disconnect();
    }

    private static async Task CheckQueueLimit()
    {
        using var net = new NetClient();
        using var stream = new StalledStream();
        Attach(net, stream);
        int closed = 0, callbackThread = 0;
        net.ConnectionClosed += _ => { closed++; callbackThread = System.Environment.CurrentManagedThreadId; };
        int capacity = (int)typeof(NetClient).GetField("MaxPendingWrites", BindingFlags.Static | BindingFlags.NonPublic).GetRawConstantValue();
        for (int i = 0; i < capacity + 100; i++) net.Send(Order(1));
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
    }

    private static async Task CheckWriteTimeout()
    {
        using var net = new NetClient();
        using var stream = new StalledStream();
        Attach(net, stream);
        string reason = null;
        net.ConnectionClosed += message => reason = message;
        net.Send(Order(1));
        await Tail(net).WaitAsync(TimeSpan.FromSeconds(8));
        Check(reason == null, "Background write failure must not invoke scene callbacks");
        net._Process(0);
        Check(reason == Lang.T("전송 시간이 초과되었습니다. 서버 연결을 확인해 주세요."), "A stalled write must time out and close the connection");
        stream.Release();
    }

    private static async Task CheckLeaveWritesFarewell()
    {
        using var net = new NetClient();
        using var stream = new StalledStream();
        Attach(net, stream);
        int closed = 0;
        net.ConnectionClosed += _ => closed++;
        net.Send(Order(1));
        Task pending = Tail(net);
        net.Leave(Protocol.BuildLeave());
        Check(Queue(net) == null, "Leave must free the client for a new connection at once");
        using var fresh = new MemoryStream();
        Attach(net, fresh);
        net.Send(Order(3));
        await Tail(net).WaitAsync(TimeSpan.FromSeconds(2));
        stream.Release();
        await pending.WaitAsync(TimeSpan.FromSeconds(2));
        for (int i = 0; i < 100 && !stream.Sent.Contains("LEAVE"); i++) await Task.Delay(10);
        net._Process(0);
        Check(stream.Sent == "RECALL 1\nLEAVE\n" && ServerLines.Sent(fresh) == "RECALL 3\n" && closed == 0,
            "Leave must write its farewell after queued commands without touching the next connection");
        net.Disconnect();
    }

    private sealed class StalledStream : MemoryStream
    {
        private readonly TaskCompletionSource _release = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public bool IgnoreCancellation, FailAfterRelease;
        public int WriteStarts;
        public string Sent => ServerLines.Sent(this);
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
