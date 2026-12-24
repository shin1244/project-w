using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;

// Turns messages into the text form of the server's schema and back, so checks can be read and
// written as text. The game itself never uses the text form. tests/fixtures/wire-schema.txt is a
// copy of project-w-server internal/wire/schema.txt, which explains the field types.
public sealed class WireSchema
{
    public sealed record Message(byte Opcode, string Keyword, Field[] Fields);
    public sealed record Field(string Type, Field[] Inner = null, Option[] Options = null, bool Optional = false);
    public sealed record Option(string Word, bool Hidden, Field[] Fields);

    // The server's samples hold Korean and + as they are.
    private static readonly JsonSerializerOptions PlainKorean = new() { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    public static readonly WireSchema Server = Load("[server]"), Client = Load("[client]");

    public IReadOnlyList<Message> Messages { get; }
    private WireSchema(List<Message> messages) { Messages = messages; }

    public Message Find(string keyword) => Messages.FirstOrDefault(m => m.Keyword == keyword) ?? throw new FormatException($"unknown message {keyword}");
    public Message Find(byte opcode) => Messages.FirstOrDefault(m => m.Opcode == opcode) ?? throw new FormatException($"unknown opcode {opcode}");

    // The fields of a line. A FormatException when the words are not the message's fields.
    public static byte[] Write(Message message, IEnumerable<string> words) => Write(message.Fields, words.ToArray()).ToArray();

    // The line of a message's fields.
    public static string Read(Message message, ReadOnlySpan<byte> fields)
    {
        var words = new List<string> { message.Keyword };
        var reader = new MessageReader(fields);
        Read(message.Fields, ref reader, words);
        if (!reader.Done) throw new InvalidDataException($"{message.Keyword} does not fit its layout");
        return string.Join(" ", words);
    }

    private static IEnumerable<byte> Write(Field[] fields, string[] words)
    {
        if (fields.Length == 0) return words.Length == 0 ? Array.Empty<byte>() : throw new FormatException("too many words");
        Field field = fields[0];
        Field[] rest = fields[1..];
        switch (field.Type)
        {
            case "{":
                for (int i = 0; i < field.Options.Length; i++)
                {
                    Option option = field.Options[i];
                    if (!option.Hidden && words.FirstOrDefault() != option.Word) continue;
                    try { return Write(option.Fields.Concat(rest).ToArray(), option.Hidden ? words : words[1..]).Prepend((byte)i); }
                    catch (FormatException) { /* The words may fit another option. */ }
                }
                throw new FormatException("no word fits: " + string.Join(" ", words));
            case "#[":
                int count = int.Parse(First(words), CultureInfo.InvariantCulture);
                return UInt((uint)count).Concat(Write(Enumerable.Repeat(field.Inner, count).SelectMany(f => f).Concat(rest).ToArray(), words[1..]));
            case "[": // At the end of the message.
                int entries = words.Length / field.Inner.Length;
                return UInt((uint)entries).Concat(Write(Enumerable.Repeat(field.Inner, entries).SelectMany(f => f).ToArray(), words));
            case "<":
                return UInt((uint)words.Length).Concat(words.SelectMany(word => Write(field.Inner, word.Split(':'))));
            case "s" when rest.Length == 0:
                return Text(string.Join(" ", words));
        }
        if (words.Length == 0 && field.Optional) words = new[] { "0" };
        string first = First(words);
        IEnumerable<byte> value = field.Type switch
        {
            "u" => UInt(uint.Parse(first, NumberStyles.None, CultureInfo.InvariantCulture)),
            "i" => ZigZag(long.Parse(first, CultureInfo.InvariantCulture)),
            "f" => BitConverter.GetBytes(float.Parse(first, NumberStyles.Float, CultureInfo.InvariantCulture)),
            "b" => new[] { first is "0" or "1" ? (byte)(first[0] - '0') : throw new FormatException(first) },
            "u8" => new[] { byte.Parse(first, CultureInfo.InvariantCulture) },
            "s" => Text(first),
            "q" => Text(JsonSerializer.Deserialize<string>(first)),
            _ => throw new FormatException("unknown type " + field.Type)
        };
        return value.Concat(Write(rest, words[1..])).ToArray();
    }

    private static string First(string[] words) => words.Length > 0 ? words[0] : throw new FormatException("a field is missing");
    private static IEnumerable<byte> ZigZag(long value) => Varint((ulong)((value << 1) ^ (value >> 63)));
    private static IEnumerable<byte> Text(string text)
    {
        byte[] bytes = Encoding.UTF8.GetBytes(text);
        return UInt((uint)bytes.Length).Concat(bytes);
    }

    public static IEnumerable<byte> UInt(uint value) => Varint(value);

    private static IEnumerable<byte> Varint(ulong value)
    {
        for (; value >= 0x80; value >>= 7) yield return (byte)(value | 0x80);
        yield return (byte)value;
    }

    private static void Read(Field[] fields, ref MessageReader reader, List<string> words)
    {
        foreach (Field field in fields)
        {
            switch (field.Type)
            {
                case "u":
                    uint number = reader.UInt();
                    if (number != 0 || !field.Optional) words.Add(number.ToString(CultureInfo.InvariantCulture));
                    break;
                case "i": words.Add(reader.Long().ToString(CultureInfo.InvariantCulture)); break;
                case "f": words.Add(BinaryPrimitives.ReadSingleLittleEndian(reader.Bytes(4)).ToString(CultureInfo.InvariantCulture)); break;
                case "b": words.Add(reader.Bool() ? "1" : "0"); break;
                case "u8": words.Add(reader.Byte().ToString(CultureInfo.InvariantCulture)); break;
                case "s": words.Add(reader.Text()); break;
                case "q": words.Add(JsonSerializer.Serialize(reader.Text(), PlainKorean).Replace(" ", "\\u0020")); break;
                case "{":
                    Option option = field.Options[reader.Word(field.Options.Length)];
                    if (!option.Hidden) words.Add(option.Word);
                    Read(option.Fields, ref reader, words);
                    break;
                default: // A list.
                    int count = reader.Entries();
                    if (field.Type == "#[") words.Add(count.ToString(CultureInfo.InvariantCulture));
                    for (int i = 0; i < count; i++)
                    {
                        var entry = new List<string>();
                        Read(field.Inner, ref reader, entry);
                        if (field.Type == "<") words.Add(string.Join(":", entry));
                        else words.AddRange(entry);
                    }
                    break;
            }
        }
    }

    private static WireSchema Load(string section)
    {
        var messages = new List<Message>();
        string current = null;
        foreach (string line in Godot.FileAccess.GetFileAsString("res://tests/fixtures/wire-schema.txt").Replace("\r", "").Split('\n'))
        {
            if (line.StartsWith('[')) current = line;
            else if (current == section && line.Length > 0 && line[0] != '#')
            {
                string[] parts = line.Split(' ', 3);
                int at = 0;
                messages.Add(new Message(byte.Parse(parts[0]), parts[1], parts.Length > 2 ? ParseFields(parts[2], ref at, "") : Array.Empty<Field>()));
            }
        }
        return new WireSchema(messages);
    }

    // The fields up to a closing character, which stays at `at`.
    private static Field[] ParseFields(string text, ref int at, string closing)
    {
        var fields = new List<Field>();
        while (true)
        {
            while (at < text.Length && text[at] == ' ') at++;
            if (at == text.Length || closing.Contains(text[at])) return fields.ToArray();
            at = text.IndexOf(':', at) + 1; // The name is for people.
            if (text[at] == '{')
            {
                var options = new List<Option>();
                while (text[at] != '}')
                {
                    string word = Until(text, ref at, at + 1, " |}");
                    options.Add(new Option(word.TrimStart('~'), word.StartsWith('~'), ParseFields(text, ref at, "|}")));
                }
                at++;
                fields.Add(new Field("{", Options: options.ToArray()));
                continue;
            }
            string list = new[] { "#[", "[", "<" }.FirstOrDefault(text[at..].StartsWith);
            if (list != null)
            {
                at += list.Length;
                fields.Add(new Field(list, ParseFields(text, ref at, "]>")));
                at++;
                continue;
            }
            string type = Until(text, ref at, at, " |}]>");
            fields.Add(new Field(type.TrimEnd('?'), Optional: type.EndsWith('?')));
        }
    }

    private static string Until(string text, ref int at, int start, string ends)
    {
        at = start;
        while (at < text.Length && !ends.Contains(text[at])) at++;
        return text[start..at];
    }
}
