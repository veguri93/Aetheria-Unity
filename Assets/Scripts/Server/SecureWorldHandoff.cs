using System;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Security;
using System.Net.Sockets;
using System.Security.Authentication;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

// Ownership spans the pauses between login, selection and admission.
internal sealed class SecureTlsConnection : IDisposable
{
    private readonly TcpClient client;
    private int disposed;
    internal SslStream Stream { get; }

    private SecureTlsConnection(TcpClient client, SslStream stream)
    {
        this.client = client;
        Stream = stream;
    }

    internal static async Task<SecureTlsConnection> OpenAsync(string host, int port, string identity,
        RemoteCertificateValidationCallback validate, CancellationToken token)
    {
        var client = new TcpClient();
        SslStream tls = null;
        try
        {
            using var cancellation = token.Register(client.Close);
            token.ThrowIfCancellationRequested();
            await client.ConnectAsync(host, port).ConfigureAwait(false);
            tls = new SslStream(client.GetStream(), false, validate);
            await tls.AuthenticateAsClientAsync(identity, null, SslProtocols.Tls12, false).ConfigureAwait(false);
            token.ThrowIfCancellationRequested();
            return new SecureTlsConnection(client, tls);
        }
        catch
        {
            client.Close();
            tls?.Dispose();
            throw;
        }
    }

    public void Dispose()
    {
        if (Interlocked.Exchange(ref disposed, 1) != 0) return;
        client.Close();
        Stream.Dispose();
    }
}

internal static class SecureWorldHandoff
{
    internal static async Task<SecureTlsConnection> EnterAsync(SecureTlsConnection login, LoginWorld world,
        byte[] trustedCertificate, CancellationToken token)
    {
        if (world == null || world.Status != "Online") throw new LoginRejectedException("Select an Online server.");
        if (trustedCertificate == null || trustedCertificate.Length == 0)
            throw new LoginRejectedException("GameServer player TLS certificate is not configured.");

        using var cancelLogin = token.Register(login.Dispose);
        byte[] handoff = await SelectAsync(login.Stream, world, token).ConfigureAwait(false);
        SecureTlsConnection game = null;
        try
        {
            var endpoint = DecodeEndpoint(handoff);
            game = await SecureTlsConnection.OpenAsync(endpoint.Host, endpoint.Port, endpoint.Host,
                (_, cert, chain, errors) => ValidatePlayerCertificate(cert, errors, trustedCertificate), token).ConfigureAwait(false);
            using var cancelGame = token.Register(game.Dispose);
            await PresentAsync(game.Stream, handoff, token).ConfigureAwait(false);
            token.ThrowIfCancellationRequested();
            return game;
        }
        catch
        {
            game?.Dispose();
            throw;
        }
        finally { Array.Clear(handoff, 0, handoff.Length); }
    }

    internal static bool ValidatePlayerCertificate(X509Certificate cert, SslPolicyErrors errors, byte[] trusted)
    {
        if (cert == null || trusted == null || (errors & ~SslPolicyErrors.RemoteCertificateChainErrors) != 0) return false;
        using var leaf = new X509Certificate2(cert);
        var now = DateTime.UtcNow;
        return now >= leaf.NotBefore.ToUniversalTime() && now <= leaf.NotAfter.ToUniversalTime()
            && leaf.RawData.SequenceEqual(trusted);
    }

    internal static async Task<byte[]> SelectAsync(Stream stream, LoginWorld world, CancellationToken token)
    {
        if (world == null || world.Id == 0 || world.Status != "Online")
            throw new LoginRejectedException("Select an Online server.");
        byte[] request = { 5, 0, 13, 0, 1, 0, 0 };
        SecureLoginClient.WriteShort(request, 5, world.Id);
        await stream.WriteAsync(request, 0, request.Length, token).ConfigureAwait(false);
        var response = await SecureLoginClient.ReadFrame(stream, 14, token).ConfigureAwait(false);
        if (response.Length != 6 || SecureLoginClient.ReadShort(response, 3) != world.Id)
            throw new InvalidDataException("Invalid server selection response.");
        switch (response[5])
        {
            case 0: return await SecureLoginClient.ReadFrame(stream, 15, token).ConfigureAwait(false);
            case 1: throw new LoginRejectedException("This server is Offline or Full.");
            case 2: throw new LoginRejectedException("LoginServer no longer lists this world.");
            case 3: throw new LoginRejectedException("LoginServer did not authorize entry.");
            default: throw new InvalidDataException("Unknown server selection result.");
        }
    }

    internal static (string Host, ushort Port) DecodeEndpoint(byte[] body)
    {
        // ReadFrame already consumed the length prefix and checked the ID and version.
        if (body.Length < 39 || body[35] == 0 || body[35] > 253 || body.Length != 38 + body[35])
            throw BadEndpoint();
        int length = body[35];
        for (int i = 36; i < 36 + length; i++)
        {
            char c = (char)body[i];
            if (!(Letter(c) || (c >= '0' && c <= '9') || c == '-' || c == '.' || c == ':')) throw BadEndpoint();
        }
        string host = Encoding.ASCII.GetString(body, 36, length);
        if (IPAddress.TryParse(host, out var ip))
        {
            if (ip.Equals(IPAddress.Any) || ip.Equals(IPAddress.IPv6Any) ||
                (!host.Contains(":") && host != ip.ToString())) throw BadEndpoint();
        }
        else if (!host.Any(Letter) || host.Contains(":") ||
            host.Split('.').Any(label => label.Length == 0 || label.Length > 63 || label[0] == '-' || label[label.Length - 1] == '-'))
            throw BadEndpoint();
        ushort port = SecureLoginClient.ReadShort(body, 36 + length);
        if (port == 0 || port == 7777) throw BadEndpoint();
        return (host, port);
    }

    private static bool Letter(char c) => (c >= 'A' && c <= 'Z') || (c >= 'a' && c <= 'z');
    private static InvalidDataException BadEndpoint() => new InvalidDataException("Invalid GameServer TLS destination.");

    internal static async Task PresentAsync(Stream tls, byte[] handoff, CancellationToken token)
    {
        var frame = new byte[37];
        frame[0] = 35;
        frame[2] = 104;
        frame[4] = 1;
        Buffer.BlockCopy(handoff, 3, frame, 5, 32);
        Array.Clear(handoff, 0, handoff.Length);
        try
        {
            token.ThrowIfCancellationRequested();
            await tls.WriteAsync(frame, 0, frame.Length, token).ConfigureAwait(false);
        }
        finally { Array.Clear(frame, 0, frame.Length); }
        var response = await SecureLoginClient.ReadFrame(tls, 105, token).ConfigureAwait(false);
        if (response.Length != 4 || response[3] > 1) throw new InvalidDataException("Invalid GameServer authentication result.");
        if (response[3] == 1) throw new LoginRejectedException("GameServer rejected authentication. Sign in for a new ticket.");
    }
}
