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

    internal static async Task<bool> ReadChoiceAsync(Stream stream, CancellationToken token)
    {
        var body = await SecureLoginClient.ReadFrame(stream, 109, token).ConfigureAwait(false);
        if (body.Length != 4 || body[3] > 1) throw new InvalidDataException("Invalid character selection response.");
        return body[3] == 0;
    }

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
