using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

// The opcodes of the commands a client sends, named as in the server's internal/wire/schema.txt.
public enum CommandKind : byte
{
    MapReady = 1, Loaded, Ping, Leave,
    Move = 10, AttackMove, Attack, Stop, Hold, Siege, Tunnel, Gather, Return, Follow, EscortRelease, GatherIdle,
    Build = 30, Construct, CancelBuild, TunnelExit, Train, CancelTrain, Rally, ArmyRally, CrewTarget, PumpCrews,
    JobCancel, LogZone, StoreZone,
    UpgradeTownhall = 50, UpgradeArmy, ResearchRammerPlate, ResearchItemDiscount, GearSet, GearAdd, GearMove,
    Skill = 60, UpgradeSkill = 62, Recall, BuyItem, SellItem, DeliverItem, PickupCrate, Tribute, Nugget, Signal
}

// One command as it goes to the server: a packet with the opcode and its fields. Protocol builds them.
public sealed class ClientCommand
{
    private readonly MemoryStream _packet = new();

    public CommandKind Kind { get; }

    public ClientCommand(CommandKind kind)
    {
        Kind = kind;
        _packet.Write(stackalloc byte[4]); // The length, filled in by Packet.
        _packet.WriteByte((byte)kind);
    }

    // The length of the rest (little-endian uint32), the opcode and the fields.
    public byte[] Packet()
    {
        byte[] packet = _packet.ToArray();
        BinaryPrimitives.WriteUInt32LittleEndian(packet, (uint)packet.Length - 4);
        return packet;
    }

    // Unsigned numbers: LEB128, seven bits at a time, the low ones first.
    public ClientCommand UInt(params uint[] values)
    {
        foreach (uint value in values)
        {
            uint rest = value;
            for (; rest >= 0x80; rest >>= 7) _packet.WriteByte((byte)(rest | 0x80));
            _packet.WriteByte((byte)rest);
        }
        return this;
    }

    // Numbers that may be negative: zigzag, the sign in the lowest bit.
    public ClientCommand Int(params int[] values) => UInt(values.Select(value => (uint)((value << 1) ^ (value >> 31))).ToArray());

    public ClientCommand Float(params float[] values)
    {
        Span<byte> bytes = stackalloc byte[4];
        foreach (float value in values)
        {
            BinaryPrimitives.WriteSingleLittleEndian(bytes, value);
            _packet.Write(bytes);
        }
        return this;
    }

    public ClientCommand Bool(bool value) => Word(value ? 1 : 0);

    // The position of a word in its schema list.
    public ClientCommand Word(int index)
    {
        _packet.WriteByte((byte)index);
        return this;
    }

    public ClientCommand Text(string text)
    {
        byte[] bytes = Encoding.UTF8.GetBytes(text);
        UInt((uint)bytes.Length);
        _packet.Write(bytes);
        return this;
    }

    public ClientCommand Ids(IEnumerable<uint> ids)
    {
        uint[] all = ids.ToArray();
        return UInt((uint)all.Length).UInt(all);
    }

    public override string ToString() => Kind.ToString();
}
