using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

internal sealed class CharacterSummary
{
    internal int Id, Level, ClassId;
    internal string Name, Race, Gender;
}

internal sealed class CharacterDraft
{
    internal readonly byte Race, Gender;
    internal readonly int ClassId;
    internal readonly string Name;

    internal CharacterDraft(byte race, byte gender, int classId, string name)
    {
        Race = race;
        Gender = gender;
        ClassId = classId;
        Name = name;
    }

    internal static bool ValidName(string name)
    {
        if (name == null || name.Length < 3 || name.Length > 32) return false;
        foreach (char c in name)
            if (!(c >= 'A' && c <= 'Z' || c >= 'a' && c <= 'z')) return false;
        return true;
    }
}

internal static class SecureCharacterClient
{
    private static readonly UTF8Encoding Utf8 = new UTF8Encoding(false, true);

    internal static async Task<CharacterSummary[]> ListAsync(Stream stream, CancellationToken token)
    {
        byte[] request = { 3, 0, 106, 0, 1 };
        await stream.WriteAsync(request, 0, request.Length, token).ConfigureAwait(false);
        var body = await SecureLoginClient.ReadFrame(stream, 107, token).ConfigureAwait(false);
        if (body.Length < 4 || body[3] > 32) throw InvalidList();
        var characters = new CharacterSummary[body[3]];
        var ids = new HashSet<int>();
        using var input = new MemoryStream(body, false);
        using var reader = new BinaryReader(input, Utf8);
        input.Position = 4;
        for (int i = 0; i < characters.Length; i++)
        {
            int id = reader.ReadInt32();
            if (id <= 0 || !ids.Add(id)) throw InvalidList();
            characters[i] = new CharacterSummary
            {
                Id = id, Level = reader.ReadInt32(), ClassId = reader.ReadInt32(),
                Name = ReadText(reader, 64), Race = ReadText(reader, 32), Gender = ReadText(reader, 16)
            };
        }
        if (input.Position != input.Length) throw InvalidList();
        return characters;
    }

    internal static Task SendChoiceAsync(Stream stream, int id, CancellationToken token)
    {
        if (id <= 0) throw new ArgumentOutOfRangeException(nameof(id));
        byte[] frame = { 7, 0, 108, 0, 1, (byte)id, (byte)(id >> 8), (byte)(id >> 16), (byte)(id >> 24) };
        return stream.WriteAsync(frame, 0, frame.Length, token);
    }

    internal static Task SendCreationAsync(Stream stream, CharacterDraft draft, CancellationToken token)
    {
        if (!CharacterDraft.ValidName(draft.Name) || draft.Gender > 1 ||
            !(draft.Race == 0 && (draft.ClassId == 0 || draft.ClassId == 9) || draft.Race == 1 && draft.ClassId == 16))
            throw new ArgumentException("Invalid character creation request.");
        byte[] name = Utf8.GetBytes(draft.Name);
        using var buffer = new MemoryStream();
        using var writer = new BinaryWriter(buffer, Utf8, true);
        writer.Write((ushort)(10 + name.Length));
        writer.Write((ushort)112);
        writer.Write((byte)1);
        writer.Write(draft.Race);
        writer.Write(draft.Gender);
        writer.Write(draft.ClassId);
        writer.Write((byte)name.Length);
        writer.Write(name);
        byte[] frame = buffer.ToArray();
        return stream.WriteAsync(frame, 0, frame.Length, token);
    }

    internal static byte Result(byte[] body, bool creating)
    {
        if (body.Length != 4 || SecureLoginClient.ReadShort(body, 0) != (creating ? 113 : 109) ||
            body[2] != 1 || body[3] > (creating ? 8 : 1))
            throw new InvalidDataException("Invalid character response.");
        return body[3];
    }

    internal static string CreationFailure(byte result) => result switch
    {
        1 => "Use 3–32 letters (A–Z) for the name.",
        2 => "That name is taken. Choose another.",
        3 => "This account already has five characters.",
        4 => "GameServer declined this race.",
        5 => "This starting class is unavailable for that race.",
        6 => "GameServer declined this gender.",
        7 => "GameServer could not create the character. Try again.",
        8 => "A character is already selected. Sign in again.",
        _ => throw new InvalidDataException("Unknown creation result.")
    };

    private static string ReadText(BinaryReader reader, int limit)
    {
        int length = reader.ReadByte();
        if (length == 0 || length > limit) throw InvalidList();
        var bytes = reader.ReadBytes(length);
        if (bytes.Length != length) throw InvalidList();
        string value = Utf8.GetString(bytes);
        if (string.IsNullOrWhiteSpace(value)) throw InvalidList();
        return value;
    }

    private static InvalidDataException InvalidList() => new InvalidDataException("Invalid character list.");
}
