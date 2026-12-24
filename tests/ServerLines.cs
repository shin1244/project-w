using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Reflection;

// Lets checks and previews write every server message as text. The ones the server sends as
// binary records are packed here and go through the real ServerPacket reader.
//   TICK n · TICK_END n · POS id x z · HP id current maximum · SHIELD id amount · MANA id current maximum
//   STATE id ACTIVITY carrying focus sequence [carryType] · STATS id damage range interval speed sight armor
//   CONTROL id flags · QUEUE building percent [job:type:owner:inside | type]...
public static class ServerLines
{
    private static readonly MethodInfo OnMessage = typeof(Main).GetMethod("OnMessage", BindingFlags.Instance | BindingFlags.NonPublic);

    public static void Receive(Main main, string line)
    {
        if (Pack(line) is not { } record) { OnMessage.Invoke(main, new object[] { line }); return; }
        var packet = new ServerPacket(record);
        while (packet.ReadNext(null, main)) { }
    }

    // The record for a line, or null when the server sends that line as text.
    public static byte[] Pack(string line)
    {
        string[] parts = line.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var bytes = new List<byte>();
        switch (parts.FirstOrDefault())
        {
            case "TICK": Start(ServerRecord.Tick, 2); break;
            case "TICK_END": Start(ServerRecord.TickEnd, 2); break;
            case "POS":
                bytes.Add((byte)ServerRecord.Position);
                UInt(1);
                uint id = uint.Parse(parts[1]);
                UInt(unchecked((id << 1) ^ (uint)((int)id >> 31)));
                for (int i = 2; i < 4; i++) Append(2, span => BinaryPrimitives.WriteInt16LittleEndian(span, checked((short)MathF.Round(Number(parts[i]) * 100))));
                break;
            case "HP": Start(ServerRecord.Health, 2); Floats(2, 2); break;
            case "SHIELD": Start(ServerRecord.Shield, 2); Floats(2, 1); break;
            case "MANA": Start(ServerRecord.Mana, 4); break;
            case "STATE":
                Start(ServerRecord.State, 2);
                int activity = Array.FindIndex(StateSnapshot.Activities, a => a.ToString().ToUpperInvariant() == parts[2]);
                bytes.Add(checked((byte)activity));
                for (int i = 3; i < 7; i++) UInt(i < parts.Length ? uint.Parse(parts[i]) : 0);
                break;
            case "STATS": Start(ServerRecord.Stats, 2); Floats(2, 6); break;
            case "CONTROL": Start(ServerRecord.Control, 3); break;
            case "QUEUE":
                Start(ServerRecord.Queue, 2);
                bytes.Add(byte.Parse(parts[2]));
                UInt((uint)parts.Length - 3);
                foreach (string token in parts.Skip(3))
                {
                    uint[] job = token.Contains(':') ? token.Split(':').Select(uint.Parse).ToArray() : new[] { 0u, uint.Parse(token), 0u, 1u };
                    UInt(job[0]); UInt(job[1]); UInt(job[2]);
                    bytes.Add((byte)job[3]);
                }
                break;
            default: return null;
        }
        return bytes.ToArray();

        // The opcode and the whole numbers up to parts[end - 1].
        void Start(ServerRecord record, int end)
        {
            bytes.Add((byte)record);
            for (int i = 1; i < end; i++) UInt(uint.Parse(parts[i]));
        }
        void UInt(uint value)
        {
            for (; value >= 0x80; value >>= 7) bytes.Add((byte)(value | 0x80));
            bytes.Add((byte)value);
        }
        void Floats(int start, int count)
        {
            for (int i = start; i < start + count; i++) Append(4, span => BinaryPrimitives.WriteSingleLittleEndian(span, Number(parts[i])));
        }
        void Append(int size, Action<byte[]> write)
        {
            var buffer = new byte[size];
            write(buffer);
            bytes.AddRange(buffer);
        }
    }

    private static float Number(string text) => float.Parse(text, NumberStyles.Float, CultureInfo.InvariantCulture);
}
