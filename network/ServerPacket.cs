using System;
using System.Buffers.Binary;
using System.IO;
using System.Threading;
using System.Threading.Tasks;

// What the server sends many times a second. ServerPacket reads these itself; every other message
// goes to a ServerMessageHandler (project-w-server docs/network-messages.md, internal/wire).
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

// The opcodes below 0x20: the fields follow the opcode directly.
public enum ServerRecord : byte
{
    Tick = 1, TickEnd = 2, Position = 3, Health = 4, Shield = 5, Mana = 6, State = 7, Stats = 8, Control = 9, Queue = 10
}

// The opcodes from 0x20: the length of the fields comes first, so a message this client does not
// know is skipped. The names follow the server's internal/wire/schema.txt.
public enum ServerMessage : byte
{
    Map = 32, WorldReady, Welcome, MatchStart, MatchEnd, Err, Away,
    Body = 40, Sight, Ability, PilotAbility, ManaCost, TrainDef, BuildDef, Requires, RequiresTier,
    GearRules = 50, GearXpRule, GearAddCost, GearOption, GearUpgradeStep, GearUpgrade, GearLane, GearWave,
    Unit = 60, Hide, Remove, Death, SiegeState, Healing, Golem, Wolf, Marshal, Recall, Skill, Cooldown, SkillActive,
    GearHeal, GearArc, RamImpact, Signal,
    Building = 80, BuildingHide, BuildingVision, Construction, TrainTime, Rally, ArmyRally, TunnelLink, PumpStaff,
    CrewTarget, Escort, Stock, Tree, LogZoneRow, StoreZoneRow, Pile, PileHit, StoreFull, Job, Nugget, NuggetRemove,
    Ether, EtherRemove, Tribute, ItemCrate, ItemCrateRemove, ItemCatalog, PilotItems, PilotSkills, Exp, Respawn,
    TeamRespawn, TeamLevel, TeamExp, TeamTier, ArmyUpgrade, RammerPlate, ItemResearch
}

public delegate void ServerMessageHandler(ServerMessage kind, MessageReader fields);

// Walks through one packet's payload, one message per ReadNext.
public ref struct ServerPacket
{
    private const byte FirstSized = 0x20;
    private const int MaxPayload = 1 << 20; // A joining snapshot is about 8 KB.

    private MessageReader _rest;

    public ServerPacket(ReadOnlySpan<byte> payload) { _rest = new MessageReader(payload); }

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
    public bool ReadNext(ServerMessageHandler onMessage, IServerRecords records)
    {
        if (_rest.AtEnd) return false;
        byte opcode = _rest.Byte();
        if (opcode >= FirstSized)
        {
            var fields = new MessageReader(_rest.Bytes(_rest.UInt()));
            onMessage?.Invoke((ServerMessage)opcode, fields);
            return true;
        }
        switch ((ServerRecord)opcode)
        {
            case ServerRecord.Tick: { uint tick = _rest.UInt(); records?.OnTick(tick); break; }
            case ServerRecord.TickEnd: { uint tick = _rest.UInt(); records?.OnTickEnd(tick); break; }
            case ServerRecord.Position:
            {
                uint id = 0;
                for (uint count = _rest.UInt(); count > 0; count--)
                {
                    uint step = _rest.UInt(); // Zigzag: the distance from the previous unit's ID, either way.
                    id = unchecked(id + ((step >> 1) ^ (0 - (step & 1))));
                    float x = Centimetres(), z = Centimetres();
                    records?.OnPosition(id, x, z);
                }
                break;
            }
            case ServerRecord.Health: { var health = new HealthSnapshot(_rest.UInt(), _rest.Float(), _rest.Float()); records?.OnHealth(health); break; }
            case ServerRecord.Shield: { var shield = new ShieldSnapshot(_rest.UInt(), _rest.Float()); records?.OnShield(shield); break; }
            case ServerRecord.Mana: { var mana = new ManaSnapshot(_rest.UInt(), (int)_rest.UInt(), (int)_rest.UInt()); records?.OnMana(mana); break; }
            case ServerRecord.State:
            {
                uint id = _rest.UInt();
                byte activity = _rest.Byte();
                if (activity >= StateSnapshot.Activities.Length) throw new InvalidDataException($"activity {activity}");
                var state = new StateSnapshot(id, new UnitState(StateSnapshot.Activities[activity], (int)_rest.UInt(), _rest.UInt(), _rest.UInt(), (ResourceType)_rest.UInt()));
                records?.OnState(state);
                break;
            }
            case ServerRecord.Stats:
            {
                var stats = new StatsSnapshot(_rest.UInt(), _rest.Float(), _rest.Float(), _rest.Float(), _rest.Float(), _rest.Float(), _rest.Float());
                records?.OnStats(stats);
                break;
            }
            case ServerRecord.Control: { var control = new ControlSnapshot(_rest.UInt(), (ControlRestrictions)_rest.UInt()); records?.OnControl(control); break; }
            case ServerRecord.Queue:
            {
                uint id = _rest.UInt();
                int percent = _rest.Byte();
                var jobs = new ProductionJob[_rest.Entries()];
                for (int i = 0; i < jobs.Length; i++) jobs[i] = new ProductionJob(_rest.UInt(), _rest.UInt(), _rest.UInt(), _rest.Byte() != 0);
                records?.OnProduction(new ProductionSnapshot(id, percent, jobs));
                break;
            }
            default: throw new InvalidDataException($"record {opcode}");
        }
        return true;
    }

    private float Centimetres() => BinaryPrimitives.ReadInt16LittleEndian(_rest.Bytes(2)) / 100f;
}
