using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;

// Lets checks and previews write every server message as text and read the client's commands as
// text (project-w-server docs/network-messages.md). Messages are packed as the server packs them
// and go through the real ServerPacket reader. Two short forms exist only here: STATE may leave out
// the carried type, and a QUEUE job may be just its unit type.
public static class ServerLines
{
    private const byte FirstSized = 0x20;

    // Hands a message to the game as if it had arrived from the server.
    public static void Receive(Main main, string line)
    {
        var packet = new ServerPacket(Pack(line));
        while (packet.ReadNext(Handler(main), main)) { }
    }

    // The same for a node that has its own OnMessage, such as MatchSession.
    public static void Receive(object receiver, string line)
    {
        var packet = new ServerPacket(Pack(line));
        while (packet.ReadNext(Handler(receiver), null)) { }
    }

    private static ServerMessageHandler Handler(object receiver)
    {
        Type type = receiver is Main ? typeof(Main) : receiver.GetType();
        return type.GetMethod("OnMessage", BindingFlags.Instance | BindingFlags.NonPublic).CreateDelegate<ServerMessageHandler>(receiver);
    }

    // The message of a line, as it lies in a packet.
    public static byte[] Pack(string line)
    {
        string[] words = line.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var message = WireSchema.Server.Find(words[0]);
        if (message.Keyword == "POS") return Position(words);
        if (message.Keyword == "STATE" && words.Length == 6) words = words.Append("0").ToArray();
        if (message.Keyword == "QUEUE") for (int i = 3; i < words.Length; i++) if (!words[i].Contains(':')) words[i] = $"0:{words[i]}:0:1";
        byte[] fields = WireSchema.Write(message, words[1..]);
        IEnumerable<byte> length = message.Opcode >= FirstSized ? WireSchema.UInt((uint)fields.Length) : Array.Empty<byte>();
        return length.Prepend(message.Opcode).Concat(fields).ToArray();
    }

    // A line's fields, for what reads one message.
    public static MessageReader Fields(string line)
    {
        string[] words = line.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        return new MessageReader(WireSchema.Write(WireSchema.Server.Find(words[0]), words[1..]));
    }

    public static string Text(ClientCommand command) => Commands(command.Packet()).Single();

    // The commands of a client's stream, one text each.
    public static List<string> Commands(byte[] stream)
    {
        var commands = new List<string>();
        for (int at = 0; at < stream.Length;)
        {
            int length = (int)BinaryPrimitives.ReadUInt32LittleEndian(stream.AsSpan(at));
            if (length < 1 || length > stream.Length - at - 4) throw new InvalidDataException("command cut short");
            commands.Add(WireSchema.Read(WireSchema.Client.Find(stream[at + 4]), stream.AsSpan(at + 5, length - 1)));
            at += 4 + length;
        }
        return commands;
    }

    // What a check's wire holds from an offset on, one line per command.
    public static string Sent(MemoryStream wire, long offset = 0) => string.Concat(Commands(wire.ToArray()[(int)offset..]).Select(command => command + "\n"));

    private static byte[] Position(string[] words)
    {
        uint id = uint.Parse(words[1]);
        IEnumerable<byte> record = WireSchema.UInt(1).Prepend((byte)ServerRecord.Position).Concat(WireSchema.UInt(unchecked((id << 1) ^ (uint)((int)id >> 31))));
        foreach (string axis in words[2..])
            record = record.Concat(BitConverter.GetBytes(checked((short)MathF.Round(float.Parse(axis, CultureInfo.InvariantCulture) * 100))));
        return record.ToArray();
    }
}
