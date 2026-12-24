using System;
using System.Buffers.Binary;
using System.IO;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

// What the server sends many times a second. These arrive as binary records, everything else
// as text lines (project-w-server docs/network-messages.md, internal/wire).
public interface IServerRecords
{
    void OnTick(uint tick);
    void OnTickEnd(uint tick);
    void OnPosition(uint id, float x, float z);
    void OnHealth(HealthSnapshot health);
    void OnShield(ShieldSnapshot shield);
    void OnMana(ManaSnapshot mana);
    void OnState(StateSnapshot state);
    void OnStats(StatsSnapshot stats);
    void OnControl(ControlSnapshot control);
    void OnProduction(ProductionSnapshot production);
}

// The opcodes of the server's internal/wire. They stay below 0x20, where no text line starts.
public enum ServerRecord : byte
{
    Tick = 1, TickEnd = 2, Position = 3, Health = 4, Shield = 5, Mana = 6, State = 7, Stats = 8, Control = 9, Queue = 10
}

// Walks through one packet's payload, one message per ReadNext.
public ref struct ServerPacket
{
    private const byte FirstTextByte = 0x20;
    private const int MaxPayload = 1 << 20; // A joining snapshot is about 8 KB.

    private ReadOnlySpan<byte> _rest;

    public ServerPacket(ReadOnlySpan<byte> payload) { _rest = payload; }

    // A packet is its payload's length (little-endian uint32) and the payload; null at the end of the stream.
    public static async Task<byte[]> ReceiveAsync(Stream stream, CancellationToken cancellation)
    {
        var header = new byte[4];
        int read = await stream.ReadAtLeastAsync(header, header.Length, false, cancellation).ConfigureAwait(false);
        if (read == 0) return null;
        if (read < header.Length) throw new EndOfStreamException();
        uint length = BinaryPrimitives.ReadUInt32LittleEndian(header);
        if (length > MaxPayload) throw new InvalidDataException($"packet of {length} bytes");
        var payload = new byte[length];
        await stream.ReadExactlyAsync(payload, cancellation).ConfigureAwait(false);
        return payload;
    }

    // Hands the next message to the matching receiver. False when the payload is used up.
    public bool ReadNext(Action<string> onLine, IServerRecords records)
    {
        if (_rest.IsEmpty) return false;
        if (_rest[0] >= FirstTextByte)
        {
            int end = _rest.IndexOf((byte)'\n');
            if (end < 0) throw new InvalidDataException("unterminated line");
            string line = Encoding.UTF8.GetString(_rest[..end]);
            _rest = _rest[(end + 1)..];
            onLine?.Invoke(line);
            return true;
        }
        var kind = (ServerRecord)Byte();
        switch (kind)
        {
            case ServerRecord.Tick: { uint tick = UInt(); records?.OnTick(tick); break; }
            case ServerRecord.TickEnd: { uint tick = UInt(); records?.OnTickEnd(tick); break; }
            case ServerRecord.Position:
            {
                uint id = 0;
                for (uint count = UInt(); count > 0; count--)
                {
                    uint step = UInt(); // Zigzag: the distance from the previous unit's ID, either way.
                    id = unchecked(id + ((step >> 1) ^ (0 - (step & 1))));
                    float x = Centimetres(), z = Centimetres();
                    records?.OnPosition(id, x, z);
                }
                break;
            }
            case ServerRecord.Health: { var health = new HealthSnapshot(UInt(), Float(), Float()); records?.OnHealth(health); break; }
            case ServerRecord.Shield: { var shield = new ShieldSnapshot(UInt(), Float()); records?.OnShield(shield); break; }
            case ServerRecord.Mana: { var mana = new ManaSnapshot(UInt(), (int)UInt(), (int)UInt()); records?.OnMana(mana); break; }
            case ServerRecord.State:
            {
                uint id = UInt();
                byte activity = Byte();
                if (activity >= StateSnapshot.Activities.Length) throw new InvalidDataException($"activity {activity}");
                var state = new StateSnapshot(id, new UnitState(StateSnapshot.Activities[activity], (int)UInt(), UInt(), UInt(), (ResourceType)UInt()));
                records?.OnState(state);
                break;
            }
            case ServerRecord.Stats:
            {
                var stats = new StatsSnapshot(UInt(), Float(), Float(), Float(), Float(), Float(), Float());
                records?.OnStats(stats);
                break;
            }
            case ServerRecord.Control: { var control = new ControlSnapshot(UInt(), (ControlRestrictions)UInt()); records?.OnControl(control); break; }
            case ServerRecord.Queue:
            {
                uint id = UInt();
                int percent = Byte();
                var jobs = new ProductionJob[Math.Min(UInt(), (uint)_rest.Length)];
                for (int i = 0; i < jobs.Length; i++) jobs[i] = new ProductionJob(UInt(), UInt(), UInt(), Byte() != 0);
                records?.OnProduction(new ProductionSnapshot(id, percent, jobs));
                break;
            }
            default: throw new InvalidDataException($"record {(byte)kind}");
        }
        return true;
    }

    private ReadOnlySpan<byte> Take(int count)
    {
        if (count > _rest.Length) throw new InvalidDataException("record cut short");
        var taken = _rest[..count];
        _rest = _rest[count..];
        return taken;
    }

    private byte Byte() => Take(1)[0];
    private float Float() => BinaryPrimitives.ReadSingleLittleEndian(Take(4));
    private float Centimetres() => BinaryPrimitives.ReadInt16LittleEndian(Take(2)) / 100f;

    // LEB128: seven bits at a time, the low ones first.
    private uint UInt()
    {
        uint value = 0;
        for (int shift = 0; shift < 35; shift += 7)
        {
            byte part = Byte();
            value |= (uint)(part & 0x7F) << shift;
            if (part < 0x80) return value;
        }
        throw new InvalidDataException("number too long");
    }
}
