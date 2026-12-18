/*
 * AufBauWerk Erweiterungen für Vivendi
 * Copyright (C) 2024  Manuel Meitinger
 * 
 * This program is free software: you can redistribute it and/or modify
 * it under the terms of the GNU General Public License as published by
 * the Free Software Foundation, either version 3 of the License, or
 * (at your option) any later version.
 * 
 * This program is distributed in the hope that it will be useful,
 * but WITHOUT ANY WARRANTY; without even the implied warranty of
 * MERCHANTABILITY or FITNESS FOR A PARTICULAR PURPOSE.  See the
 * GNU General Public License for more details.
 * 
 * You should have received a copy of the GNU General Public License
 * along with this program.  If not, see <http://www.gnu.org/licenses/>.
 */

using System.IO.Pipes;
using System.Security.Principal;
using System.Text.Json;

namespace AufBauWerk.Vivendi.Gateway;

public class Backend(ILogger<Backend> logger)
{
    public const int MaxMessageSize = 64 * 1024;

    private static async Task<Stream> ReadMessageAsync(NamedPipeClientStream stream, CancellationToken cancellationToken)
    {
        using MemoryStream buffer = new();
        byte[] chunk = new byte[4096];
        do
        {
            int count = await stream.ReadAsync(chunk, cancellationToken);
            if (count is 0) { throw new EndOfStreamException("Incomplete message received."); }
            if (MaxMessageSize < (buffer.Length + count)) { throw new InvalidDataException("Message too large."); }
            buffer.Write(chunk, 0, count);
        }
        while (!stream.IsMessageComplete);
        return new MemoryStream(buffer.GetBuffer(), 0, checked((int)buffer.Length));
    }

    public async Task<Result?> TryGetCredentialsAsync(byte[] message, CancellationToken cancellationToken)
    {
        ArgumentOutOfRangeException.ThrowIfGreaterThan(message.Length, MaxMessageSize);
        try
        {
            using NamedPipeClientStream stream = new(".", "VivendiRemoteApp", PipeDirection.InOut, PipeOptions.Asynchronous, TokenImpersonationLevel.Identification, HandleInheritability.None);
            await stream.ConnectAsync(cancellationToken);
            if (stream.TransmissionMode is not PipeTransmissionMode.Message) { throw new InvalidOperationException($"Invalid named pipe transport mode: {stream.TransmissionMode}"); }
            stream.ReadMode = PipeTransmissionMode.Message;
            await stream.WriteAsync(message, cancellationToken);
            using Stream response = await ReadMessageAsync(stream, cancellationToken);
            return await JsonSerializer.DeserializeAsync(response, SerializerContext.Default.Result, cancellationToken) ?? throw new InvalidDataException("Returned null JSON value.");
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { throw; }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Getting credentials from backend failed.");
            return null;
        }
    }
}
