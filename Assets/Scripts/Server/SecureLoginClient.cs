using System;
using System.Collections.Generic;
using System.IO;
using System.Net.Security;
using System.Net.Sockets;
using System.Security.Authentication;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

internal sealed class LoginWorld
{
    public ushort Id;
    public string Name;
    public string Status;
    public ushort Players;
    public ushort Capacity;
}

internal static class SecureLoginClient
{
    // SHA-256 of the public, loopback LoginServer development certificate.
    private const string CertificatePin = "rvyDslHQFwUcecn9I/qRllSnhS47RDr4HhNBP02YHlQ=";
    private static readonly UTF8Encoding Utf8 = new UTF8Encoding(false, true);

    internal static async Task<SecureTlsConnection> ConnectAsync(CancellationToken token)
    {
        return await SecureTlsConnection.OpenAsync("127.0.0.1", 2106, "localhost", ValidateCertificate, token).ConfigureAwait(false);
    }
    private static bool ValidateCertificate(object sender, X509Certificate certificate, X509Chain chain, SslPolicyErrors errors)
    {
        if (certificate == null || (errors & ~SslPolicyErrors.RemoteCertificateChainErrors) != 0) return false;
        using var leaf = new X509Certificate2(certificate);
        using var sha = SHA256.Create();
        var now = DateTime.UtcNow;
        return now >= leaf.NotBefore.ToUniversalTime() && now <= leaf.NotAfter.ToUniversalTime()
            && Convert.ToBase64String(sha.ComputeHash(leaf.RawData)) == CertificatePin;
    }

    internal static async Task<LoginWorld[]> ExchangeAsync(Stream stream, string username, string password, CancellationToken token)
    {
        int nameSize = FieldSize(username, 128);
        int passSize = FieldSize(password, 1024);
        var frame = new byte[9 + nameSize + passSize];
        try
        {
            WriteShort(frame, 0, frame.Length - 2);
            frame[2] = 9;
            frame[4] = 1;
            WriteShort(frame, 5, nameSize);
            WriteShort(frame, 7, passSize);
            Utf8.GetBytes(username, 0, username.Length, frame, 9);
            Utf8.GetBytes(password, 0, password.Length, frame, 9 + nameSize);
            await stream.WriteAsync(frame, 0, frame.Length, token).ConfigureAwait(false);
        }
        finally { Array.Clear(frame, 0, frame.Length); }

        var result = await ReadFrame(stream, 10, token).ConfigureAwait(false);
        if (result.Length != 4) throw InvalidPacket();
        switch (result[3])
        {
            case 0: break;
            case 1: throw new LoginRejectedException("Incorrect username or password.");
            case 2: throw new LoginRejectedException("LoginServer is temporarily unavailable.");
            case 3: throw new LoginRejectedException("Too many login attempts. Try again later.");
            default: throw InvalidPacket();
        }

        byte[] request = { 3, 0, 11, 0, 1 };
        await stream.WriteAsync(request, 0, request.Length, token).ConfigureAwait(false);
        var body = await ReadFrame(stream, 12, token).ConfigureAwait(false);
        if (body.Length < 4 || body[3] > 32) throw InvalidPacket();
        var worlds = new LoginWorld[body[3]];
        var ids = new HashSet<ushort>();
        int offset = 4;
        for (int i = 0; i < worlds.Length; i++)
        {
            if (offset + 8 > body.Length) throw InvalidPacket();
            ushort id = ReadShort(body, offset);
            int status = body[offset + 2];
            ushort players = ReadShort(body, offset + 3);
            ushort capacity = ReadShort(body, offset + 5);
            int size = body[offset + 7];
            offset += 8;
            if (id == 0 || !ids.Add(id) || status > 2 || capacity == 0 || players > capacity ||
                size == 0 || size > 96 || offset + size > body.Length) throw InvalidPacket();
            string name = Utf8.GetString(body, offset, size);
            if (string.IsNullOrWhiteSpace(name)) throw InvalidPacket();
            worlds[i] = new LoginWorld { Id = id, Name = name, Status = status == 0 ? "Online" : status == 1 ? "Offline" : "Full",
                Players = players, Capacity = capacity };
            offset += size;
        }
        if (offset != body.Length) throw InvalidPacket();
        return worlds;
    }

    private static int FieldSize(string value, int limit)
    {
        if (string.IsNullOrWhiteSpace(value) || value.Length > limit || Utf8.GetByteCount(value) > limit)
            throw new ArgumentException("Enter a valid username and password within the server limits.");
        return Utf8.GetByteCount(value);
    }

    internal static async Task<byte[]> ReadFrame(Stream stream, int? type, CancellationToken token, byte version=1)
    {
        var prefix = new byte[2];
        await Fill(stream, prefix, token).ConfigureAwait(false);
        int size = ReadShort(prefix, 0);
        if (size < 3 || size > 4096) throw InvalidPacket();
        var body = new byte[size];
        try
        {
            await Fill(stream, body, token).ConfigureAwait(false);
            if ((type.HasValue && ReadShort(body, 0) != type.Value) || (body[2] != version && !(type==137 && body.Length==44 && body[3]==2 && body[2]==1))) throw InvalidPacket();
            return body;
        }
        catch
        {
            Array.Clear(body, 0, body.Length);
            throw;
        }
    }

    private static async Task Fill(Stream stream, byte[] buffer, CancellationToken token)
    {
        int offset = 0;
        while (offset < buffer.Length)
        {
            int read = await stream.ReadAsync(buffer, offset, buffer.Length - offset, token).ConfigureAwait(false);
            if (read == 0) throw new EndOfStreamException();
            offset += read;
        }
    }

    internal static ushort ReadShort(byte[] bytes, int offset) => (ushort)(bytes[offset] | bytes[offset + 1] << 8);
    internal static void WriteShort(byte[] bytes, int offset, int value)
    {
        bytes[offset] = (byte)value;
        bytes[offset + 1] = (byte)(value >> 8);
    }
    private static InvalidDataException InvalidPacket() => new InvalidDataException("Unexpected LoginServer response.");
}

internal sealed class LoginRejectedException : Exception
{
    public LoginRejectedException(string message) : base(message) { }
}
